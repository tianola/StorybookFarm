#nullable enable

namespace StorybookFarm.Server;

// Enemy behaviour is server-owned, and it lives beside the save rather than inside it: a chase is
// presentation-level state a restart is allowed to forget, while health, respawn timers and loot
// stay in FarmData. Every step is a pure function of (brain, world, live sessions, elapsed time),
// so a test that drives the same clock sees exactly the same hunt.
public static class EnemyAi
{
    // A beast notices a player inside this radius — but only inside its front arc while it is
    // still grazing, which is what lets a careful hunter close in from behind. A beast already
    // hunting has no blind side.
    public const float PerceptionRadius = 12f;
    public const float BossPerceptionRadius = 16f;
    public const float FrontArcCos = .5f;          // 120° of vision, centred on the beast's gaze
    // A howl carries between beasts of the same kind: a pack mate within earshot joins the hunt
    // instead of waiting to see the player itself.
    public const float PackAlertRadius = 16f;
    // Losing sight is not forgetting. The hunt keeps pressing towards the last known position for
    // this long, then the beast looks around the spot before walking home.
    public const long MemoryMs = 6_000;
    public const float ChaseSpeed = 2.2f;
    public const float ReturnSpeed = 1.6f;
    public const float StopRadius = 1.8f;          // it threatens from here; it does not crowd
    public const float LeashRadius = 22f;          // it never wanders further from its post
    public const float LastKnownRadius = .6f;
    public const float HomeRadius = .3f;
    // A beast whose memory expires while it is almost standing on the trail finishes the approach
    // and looks around instead of forgetting the prey on its doorstep.
    public const float ForgetGraceRadius = 2.4f;
    // Losing the trail is not giving up on it: the beast quarters the ground around the last
    // known position before walking home. One compass leg per second, at a pace slower than a
    // chase, so the sweep reads as sniffing around rather than as a second pursuit.
    public const long SearchMs = 3_000;
    public const long SearchLegMs = 1_000;
    public const float SearchRadius = 3.2f;
    public const float SearchSpeed = 1.7f;
    public const float SearchPointRadius = .3f;
    // A poll can be a second late; it must never turn into a teleport.
    public const double MaxStepSeconds = 1.0;
    // A hunting beast that reaches its prey bites on its own. It needs the prey in sight and in
    // reach, waits a wind-up after first noticing them, and then bites on a fixed cadence, so a
    // player who keeps moving can always break away and one who stands still is not shredded.
    public const float BiteReach = .6f;            // beyond StopRadius, so a beast at bay can bite
    public const long BiteCooldownMs = 1_600;
    public const long BiteWindupMs = 600;
    public const long BossBiteCooldownMs = 1_200;

    public static long BiteCooldown(EnemyDef def) => def.Boss ? BossBiteCooldownMs : BiteCooldownMs;

    // Courage: below this share of its health a beast stops hunting and runs from its prey. Prey
    // animals break first, wolves hold longer, golems and bosses never break. A fleeing beast runs
    // a little slower than a player walks, so a determined hunter can still run it down.
    public const float FleeSpeed = 2.8f;
    public const long FleeMs = 4_000;
    public static float Courage(EnemyDef def) => def.Boss ? 0f : def.Kind switch
    {
        "boar" => .40f,
        "wolf" => .25f,
        "bandit" => .20f,
        _ => 0f
    };

    // Pack hunters pick off the weakest: a wolf switches to a visible player with clearly less
    // health than its current prey. The margin stops it dithering between two similar targets.
    public const int WeakerPreyMargin = 20;
    public static bool HuntsTheWeakest(EnemyDef def) => def.Kind == "wolf";

    public const string Idle = "idle";
    public const string Chasing = "chasing";
    public const string Searching = "searching";
    public const string Returning = "returning";
    public const string Fleeing = "fleeing";

    public static float Perception(EnemyDef def) => def.Boss ? BossPerceptionRadius : PerceptionRadius;
}

// One beast's memory of the hunt: who it is after, where it last saw them, and what it is doing
// about it. Mutable on purpose — it is stepped under the world lock and never leaves the server.
public sealed class EnemyBrain
{
    private readonly float gazeX;
    private readonly float gazeZ;

    public int Id { get; }
    public float HomeX { get; }
    public float HomeZ { get; }
    public float X { get; private set; }
    public float Z { get; private set; }
    public string Phase { get; private set; } = EnemyAi.Idle;
    public string Target { get; private set; } = string.Empty;
    public long TargetSeenUnixMs { get; private set; }
    // When the beast started searching; the sweep has its own short budget so a late arrival at
    // the trail cannot leave it no time to look around.
    public long SearchStartedUnixMs { get; private set; }
    // Where the sweep is centred. Usually the last known position, but a hunt the tether cuts
    // short sweeps around the point where it was stopped instead: the prey was last seen ahead
    // of the beast, not behind it.
    public float SearchX { get; private set; }
    public float SearchZ { get; private set; }
    public float LastKnownX { get; private set; }
    public float LastKnownZ { get; private set; }
    // True when the prey is in sight on this tick; a memory-driven chase follows LastKnown instead.
    public bool Visible { get; private set; }
    public float PreyX { get; private set; }
    public float PreyZ { get; private set; }
    // The last bite, or the moment the hunt began: a beast never bites on the tick it notices you.
    public long LastBiteUnixMs { get; private set; }
    public long AttackAtUnixMs { get; private set; }
    // The attack being wound up: its style, and for a committed (non-bite) attack the aim locked
    // when the wind-up began. Rotation counts landed attacks, so a boss alternates its styles.
    public AttackStyle Style { get; private set; } = CombatRules.BiteStyle;
    public bool Committed => AttackAtUnixMs > 0 && Style.Id != CombatRules.Bite;
    public float AimX { get; private set; }
    public float AimZ { get; private set; }
    public int Rotation { get; private set; }
    // Hit-stop: the beast freezes until this moment after a player's blow lands.
    public long FrozenUntilUnixMs { get; private set; }
    public long HitAtUnixMs { get; private set; }
    public void CancelAttack() => AttackAtUnixMs = 0;
    public void PrepareAttack(long now, EnemyDef def) =>
        PrepareAttack(now, CombatRules.BiteStyle, EnemyAi.BiteCooldown(def), PreyX, PreyZ);
    public void PrepareAttack(long now, AttackStyle style, long cooldownMs, float aimX, float aimZ)
    {
        if (AttackAtUnixMs != 0) return;
        Style = style;
        AimX = aimX;
        AimZ = aimZ;
        AttackAtUnixMs = Math.Max(now + style.WindupMs, LastBiteUnixMs + cooldownMs);
    }
    public void HitStop(long now)
    {
        HitAtUnixMs = now;
        FrozenUntilUnixMs = now + CombatRules.HitStopMs;
        if (AttackAtUnixMs > 0) AttackAtUnixMs += CombatRules.HitStopMs;
    }
    // A committed attack resolved: a charge carries the beast to the end of its lane.
    public void Struck(long now)
    {
        if (Style.Id == CombatRules.Charge)
            (X, Z) = CombatRules.LaneEnd(X, Z, AimX, AimZ, Style.Length);
        Bit(now);
    }
    public long FleeStartedUnixMs { get; private set; }
    // True from the moment the tether cuts a hunt short until the beast is back at its post. A
    // tethered beast ignores prey, which is what makes the leash read as "this is my ground"
    // instead of leaving the beast twitching at the edge of it while the player stands just
    // outside and watches it flip between chasing and walking home.
    public bool Tethered { get; private set; }

    public EnemyBrain(EnemyDef def)
    {
        Id = def.Id;
        HomeX = X = def.X;
        HomeZ = Z = def.Z;
        // Grazing beasts watch the village road. That fixed gaze is what makes circling behind a
        // pack a real approach rather than a dice roll.
        var dx = GameWorld.Village.X - def.X;
        var dz = GameWorld.Village.Z - def.Z;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        gazeX = length < .001f ? 0f : dx / length;
        gazeZ = length < .001f ? 1f : dz / length;
    }

    public bool Sees(PlayerSession player, EnemyDef def)
    {
        // Rooms are a separate coordinate space; a beast outdoors cannot see into one.
        if (player.InteriorId is not null) return false;
        var dx = player.X - X;
        var dz = player.Z - Z;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance > EnemyAi.Perception(def)) return false;
        if (Phase != EnemyAi.Idle || distance <= .001f) return true;
        return (dx / distance) * gazeX + (dz / distance) * gazeZ >= EnemyAi.FrontArcCos;
    }

    public void Notice(PlayerSession prey, long now)
    {
        if (Phase != EnemyAi.Chasing || !string.Equals(Target, prey.Name, StringComparison.Ordinal))
        {
            LastBiteUnixMs = now;
            CancelAttack();
        }
        Phase = EnemyAi.Chasing;
        // A blow provokes a beast the tether had pulled off a hunt: it fights back on its own
        // ground rather than walking home while being hit. The leash still bounds where it goes.
        Tethered = false;
        Target = prey.Name;
        TargetSeenUnixMs = now;
        LastKnownX = PreyX = prey.X;
        LastKnownZ = PreyZ = prey.Z;
        Visible = true;
    }

    // A pack mate answering a howl: it knows who the prey is and where it was, but has not seen
    // the prey itself, so it runs to the last known position exactly like a memory-driven chase.
    public void Hear(PlayerSession prey, long now)
    {
        Notice(prey, now);
        Visible = false;
    }

    // Called on a tick where nobody is in sight. The chase's budget is decided in
    // EnemySimulation.Move, which needs the beast's position to tell "the trail went cold" from
    // "I am one step away from it"; the search has its own budget there too.
    public void Forget() => Visible = false;

    public void BeginSearch(long nowUnixMs) => BeginSearch(nowUnixMs, LastKnownX, LastKnownZ);

    public void BeginSearch(long nowUnixMs, float centreX, float centreZ)
    {
        Phase = EnemyAi.Searching;
        SearchStartedUnixMs = nowUnixMs;
        SearchX = centreX;
        SearchZ = centreZ;
    }

    // The tether pulled it off the hunt. The prey was last seen ahead of it, so it quarters the
    // ground where it was stopped, then walks home — and ignores prey until it gets there.
    public void Leashed(long nowUnixMs)
    {
        BeginSearch(nowUnixMs, X, Z);
        Target = string.Empty;
        Visible = false;
        Tethered = true;
    }

    // Run from the prey: the hunt is over, but the beast keeps the prey's position to run away from.
    public void Flee(PlayerSession prey, long nowUnixMs)
    {
        Phase = EnemyAi.Fleeing;
        Target = string.Empty;
        Visible = false;
        PreyX = prey.X;
        PreyZ = prey.Z;
        FleeStartedUnixMs = nowUnixMs;
    }

    public void GiveUp()
    {
        Phase = EnemyAi.Returning;
        Target = string.Empty;
        Visible = false;
    }

    public void Rest()
    {
        Phase = EnemyAi.Idle;
        Target = string.Empty;
        Visible = false;
        Tethered = false;  // Back on its own ground: it hunts again from here.
        X = HomeX;
        Z = HomeZ;
    }

    public void Reset()
    {
        Phase = EnemyAi.Idle;
        Target = string.Empty;
        Visible = false;
        Tethered = false;
        TargetSeenUnixMs = 0;
        SearchStartedUnixMs = 0;
        LastBiteUnixMs = 0;
        CancelAttack();
        Rotation = 0;
        FrozenUntilUnixMs = HitAtUnixMs = 0;
        FleeStartedUnixMs = 0;
        LastKnownX = LastKnownZ = 0;
        SearchX = SearchZ = 0;
        X = HomeX;
        Z = HomeZ;
    }

    public void Bit(long now) { LastBiteUnixMs = now; CancelAttack(); Rotation++; }

    public void StepAway(float fromX, float fromZ, float speed, float dt)
    {
        var dx = X - fromX;
        var dz = Z - fromZ;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        // Cornered on the exact spot: bolt for home rather than freezing.
        if (distance < .001f) { dx = HomeX - X; dz = HomeZ - Z; distance = MathF.Max(.001f, MathF.Sqrt(dx * dx + dz * dz)); }
        X += dx / distance * speed * dt;
        Z += dz / distance * speed * dt;
    }

    public void StepToward(float goalX, float goalZ, float speed, float dt, float stopAt)
    {
        var dx = goalX - X;
        var dz = goalZ - Z;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance <= MathF.Max(stopAt, .0001f)) return;
        var step = MathF.Min(speed * dt, distance);
        X += dx / distance * step;
        Z += dz / distance * step;
    }
}

// One autonomous bite decided by the simulation. FarmService applies it as a transaction.
// Damage 0 means the beast's base damage (a plain bite).
public readonly record struct EnemyBite(int EnemyId, string Prey, int Damage = 0);

// Where the beasts actually are, for the combat rules that have to reach the one that moved.
public interface IEnemyPositions
{
    (float X, float Z) Position(int enemyId);
    // Turns a beast onto the player who just hit it, so a struck wolf stops grazing.
    void Alert(int enemyId, PlayerSession prey, long nowUnixMs);
}

public sealed class EnemySimulation : IEnemyPositions
{
    private readonly EnemyBrain[] brains = GameWorld.Enemies.Select(def => new EnemyBrain(def)).ToArray();
    private readonly List<EnemyBite> bites = new();
    private long lastStepUnixMs;

    public EnemyBrain Brain(int enemyId) =>
        enemyId >= 0 && enemyId < brains.Length
            ? brains[enemyId]
            : throw new ArgumentOutOfRangeException(nameof(enemyId));

    public (float X, float Z) Position(int enemyId) =>
        enemyId >= 0 && enemyId < brains.Length ? (brains[enemyId].X, brains[enemyId].Z) : (0f, 0f);

    // A knocked-out player is carried home; every beast hunting them walks back to its post.
    public void ForgetPrey(string name)
    {
        foreach (var brain in brains)
            if (string.Equals(brain.Target, name, StringComparison.Ordinal)) brain.GiveUp();
    }

    public void Alert(int enemyId, PlayerSession prey, long nowUnixMs)
    {
        if (enemyId < 0 || enemyId >= brains.Length) return;
        brains[enemyId].Notice(prey, nowUnixMs);
        brains[enemyId].HitStop(nowUnixMs);
    }

    // Stepped by the server's world tick (or, without one, by client polls). Returns the bites
    // that landed this step; the list is reused, so callers must consume it before stepping again.
    public IReadOnlyList<EnemyBite> Step(FarmData world, ICollection<PlayerSession> sessions, long nowUnixMs)
    {
        bites.Clear();
        var elapsed = lastStepUnixMs == 0 ? 0 : nowUnixMs - lastStepUnixMs;
        lastStepUnixMs = nowUnixMs;
        var dt = (float)Math.Clamp(elapsed / 1000.0, 0, EnemyAi.MaxStepSeconds);

        foreach (var brain in brains)
        {
            var def = GameWorld.Enemy(brain.Id);
            if (!Alive(world, def, nowUnixMs))
            {
                brain.Reset();
                continue;
            }
            // A fleeing beast is done with the fight until it has run its course, and a beast the
            // tether pulled off a hunt is done with prey until it is back on its own ground.
            if (brain.Phase == EnemyAi.Fleeing || brain.Tethered) continue;
            var prey = Perceive(brain, def, world, sessions);
            if (prey is null) { brain.Forget(); continue; }
            if (Wounded(world, def)) brain.Flee(prey, nowUnixMs);
            else brain.Notice(prey, nowUnixMs);
        }

        AlertPack(sessions, nowUnixMs);

        foreach (var brain in brains) Move(brain, nowUnixMs, dt);

        foreach (var brain in brains)
        {
            var def = GameWorld.Enemy(brain.Id);
            // A committed attack ignores where the prey went: it lands on whoever is still inside
            // the announced shape, and is only called off if the beast stops fighting.
            if (brain.Committed)
            {
                if (brain.Phase != EnemyAi.Chasing) { brain.CancelAttack(); continue; }
                if (nowUnixMs < brain.AttackAtUnixMs) continue;
                var style = brain.Style;
                foreach (var player in sessions)
                {
                    if (player.InteriorId is not null || GameWorld.InSafeZone(player.X, player.Z)) continue;
                    if (CombatRules.Inside(style, brain.X, brain.Z, brain.AimX, brain.AimZ, player.X, player.Z))
                        bites.Add(new EnemyBite(brain.Id, player.Name, CombatRules.Damage(def, style)));
                }
                brain.Struck(nowUnixMs);
                continue;
            }
            if (brain.Phase != EnemyAi.Chasing || !brain.Visible) { brain.CancelAttack(); continue; }
            var prey = Find(sessions, brain.Target);
            var enraged = CombatRules.Enraged(def, world);
            var next = CombatRules.Current(def, brain.Rotation, enraged);
            // Never through a door, never inside the village's safe ring.
            if (prey is null || prey.InteriorId is not null || GameWorld.InSafeZone(prey.X, prey.Z) ||
                GameWorld.Distance(brain.X, brain.Z, prey.X, prey.Z) > next.Reach)
            { brain.CancelAttack(); continue; }
            brain.PrepareAttack(nowUnixMs, next, CombatRules.Cooldown(def, next, enraged),
                prey.X, prey.Z);
            if (brain.Committed || nowUnixMs < brain.AttackAtUnixMs) continue;
            brain.Bit(nowUnixMs);
            bites.Add(new EnemyBite(brain.Id, prey.Name, CombatRules.Damage(def, next)));
        }
        return bites;
    }

    // An engaged beast keeps the prey it can still see instead of switching to whoever wandered
    // closest, and otherwise takes the nearest player it can actually perceive.
    private static PlayerSession? Perceive(EnemyBrain brain, EnemyDef def, FarmData world,
        ICollection<PlayerSession> sessions)
    {
        if (!string.IsNullOrEmpty(brain.Target))
        {
            var current = Find(sessions, brain.Target);
            if (current is not null && brain.Sees(current, def))
                return EnemyAi.HuntsTheWeakest(def) ? Weakest(brain, def, world, sessions, current) : current;
        }
        PlayerSession? nearest = null;
        var best = float.MaxValue;
        foreach (var session in sessions)
        {
            if (!brain.Sees(session, def)) continue;
            var distance = (float)GameWorld.Distance(brain.X, brain.Z, session.X, session.Z);
            // Ties break by name so the choice never depends on dictionary order.
            if (distance < best - .0001f ||
                (MathF.Abs(distance - best) <= .0001f && nearest is not null &&
                 string.CompareOrdinal(session.Name, nearest.Name) < 0))
            {
                best = distance;
                nearest = session;
            }
        }
        return nearest;
    }

    // The visible player with clearly less health than the current prey, or the current prey.
    // Ties break by name, never by dictionary order.
    private static PlayerSession Weakest(EnemyBrain brain, EnemyDef def, FarmData world,
        ICollection<PlayerSession> sessions, PlayerSession current)
    {
        var best = current;
        var bestHealth = Health(world, current.Name);
        foreach (var session in sessions)
        {
            if (ReferenceEquals(session, current) || !brain.Sees(session, def)) continue;
            var health = Health(world, session.Name);
            if (health > Health(world, current.Name) - EnemyAi.WeakerPreyMargin) continue;
            if (health < bestHealth || (health == bestHealth && string.CompareOrdinal(session.Name, best.Name) < 0))
            {
                best = session;
                bestHealth = health;
            }
        }
        return best;
    }

    private static int Health(FarmData world, string name) =>
        world.Profiles.TryGetValue(name, out var profile) ? profile.Health : 100;

    private static bool Wounded(FarmData world, EnemyDef def)
    {
        var courage = EnemyAi.Courage(def);
        if (courage <= 0f) return false;
        var saved = world.Enemies.FirstOrDefault(enemy => enemy.Id == def.Id);
        if (saved is null || saved.Health <= 0) return false;
        return saved.Health <= def.Health * courage;
    }

    // A pack shares the hunt: any beast that can see its prey wakes same-kind neighbours within
    // earshot, even if those neighbours are well outside their own sight radius.
    private void AlertPack(ICollection<PlayerSession> sessions, long nowUnixMs)
    {
        foreach (var caller in brains)
        {
            if (caller.Phase != EnemyAi.Chasing || !caller.Visible) continue;
            var prey = Find(sessions, caller.Target);
            if (prey is null) continue;
            var kind = GameWorld.Enemy(caller.Id).Kind;
            foreach (var other in brains)
            {
                if (ReferenceEquals(other, caller) || other.Phase != EnemyAi.Idle) continue;
                if (GameWorld.Enemy(other.Id).Kind != kind) continue;
                if (GameWorld.Distance(caller.X, caller.Z, other.X, other.Z) > EnemyAi.PackAlertRadius) continue;
                other.Hear(prey, nowUnixMs);
            }
        }
    }

    private static void Move(EnemyBrain brain, long nowUnixMs, float dt)
    {
        if (brain.Phase == EnemyAi.Idle) return;
        // Hit-stop: a struck beast holds for two frames. It also holds still while winding up a
        // committed attack, so the ground warning stays where it was drawn.
        if (nowUnixMs < brain.FrozenUntilUnixMs) return;
        if (brain.Committed && brain.Phase == EnemyAi.Chasing) return;
        // The leash breaks a hunt that has strayed too far — but it must not also block the walk
        // home, or a beast that chased past its tether would be stranded there for good. The
        // sweep is exempt too: its legs are clamped inside the tether below, so a search that
        // began at the tether's edge walks inwards instead of being cancelled on the next tick.
        if (brain.Phase is EnemyAi.Chasing or EnemyAi.Fleeing &&
            GameWorld.Distance(brain.X, brain.Z, brain.HomeX, brain.HomeZ) > EnemyAi.LeashRadius)
        {
            // A hunt the tether cuts short does not simply turn around: the prey was last seen
            // ahead of the beast, so it quarters the ground where it was stopped before walking
            // home. A flight has no trail to read, so it just ends.
            if (brain.Phase == EnemyAi.Chasing) brain.Leashed(nowUnixMs);
            else brain.GiveUp();
            return;
        }
        switch (brain.Phase)
        {
            case EnemyAi.Chasing:
                var trailDistance = GameWorld.Distance(brain.X, brain.Z, brain.LastKnownX, brain.LastKnownZ);
                // Reaching the spot always turns the hunt into a search, even on the tick the sight
                // memory ran out: the beast is standing where the prey vanished.
                if (!brain.Visible && trailDistance <= EnemyAi.LastKnownRadius)
                {
                    brain.BeginSearch(nowUnixMs);
                    return;
                }
                // Otherwise the memory bound ends the chase — unless the beast is close enough that
                // the next step reaches the trail, in which case it finishes the approach.
                if (nowUnixMs - brain.TargetSeenUnixMs >= EnemyAi.MemoryMs &&
                    trailDistance > EnemyAi.ForgetGraceRadius)
                {
                    brain.GiveUp();
                    return;
                }
                var goalX = brain.Visible ? brain.PreyX : brain.LastKnownX;
                var goalZ = brain.Visible ? brain.PreyZ : brain.LastKnownZ;
                brain.StepToward(goalX, goalZ, EnemyAi.ChaseSpeed, dt,
                    brain.Visible ? CombatRules.StandOff(GameWorld.Enemy(brain.Id)) : EnemyAi.LastKnownRadius);
                break;
            case EnemyAi.Fleeing:
                if (nowUnixMs - brain.FleeStartedUnixMs >= EnemyAi.FleeMs)
                {
                    brain.GiveUp();
                    return;
                }
                brain.StepAway(brain.PreyX, brain.PreyZ, EnemyAi.FleeSpeed, dt);
                break;
            case EnemyAi.Searching:
                if (nowUnixMs - brain.SearchStartedUnixMs >= EnemyAi.SearchMs)
                {
                    brain.GiveUp();
                    return;
                }
                // Quarter the ground: one leg of a small compass rose per second around the last
                // known position. Standing on that spot was indistinguishable from having given
                // up, and it let a player who broke line of sight simply wait the hunt out.
                var leg = (int)(Math.Max(0, nowUnixMs - brain.SearchStartedUnixMs) / EnemyAi.SearchLegMs) % 4;
                var angle = leg * (MathF.PI / 2f);
                var (sweepX, sweepZ) = Tethered(brain,
                    brain.SearchX + MathF.Cos(angle) * EnemyAi.SearchRadius,
                    brain.SearchZ + MathF.Sin(angle) * EnemyAi.SearchRadius);
                brain.StepToward(sweepX, sweepZ, EnemyAi.SearchSpeed, dt, EnemyAi.SearchPointRadius);
                break;
            default: // returning
                brain.StepToward(brain.HomeX, brain.HomeZ, EnemyAi.ReturnSpeed, dt, EnemyAi.HomeRadius);
                if (GameWorld.Distance(brain.X, brain.Z, brain.HomeX, brain.HomeZ) <= EnemyAi.HomeRadius)
                    brain.Rest();
                break;
        }
    }

    // Pulls a goal back onto the tether: the same point if it is already inside the leash,
    // otherwise the point on the line from the beast's post at exactly the leash radius. The
    // sweep uses it so quartering the ground at the tether's edge cannot walk the beast further
    // out, which would make the leash cancel the very search it just started.
    private static (float X, float Z) Tethered(EnemyBrain brain, float goalX, float goalZ)
    {
        var dx = goalX - brain.HomeX;
        var dz = goalZ - brain.HomeZ;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance <= EnemyAi.LeashRadius || distance < .001f) return (goalX, goalZ);
        var scale = EnemyAi.LeashRadius / distance;
        return (brain.HomeX + dx * scale, brain.HomeZ + dz * scale);
    }

    private static bool Alive(FarmData world, EnemyDef def, long nowUnixMs)
    {
        var saved = world.Enemies.FirstOrDefault(enemy => enemy.Id == def.Id);
        if (saved is null) return true;
        if (saved.Health > 0) return true;
        return saved.RespawnAtUnixMs > 0 && saved.RespawnAtUnixMs <= nowUnixMs;
    }

    private static PlayerSession? Find(ICollection<PlayerSession> sessions, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var session in sessions)
            if (string.Equals(session.Name, name, StringComparison.Ordinal)) return session;
        return null;
    }
}
