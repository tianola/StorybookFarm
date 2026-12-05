using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The combat brush-up: every wild region has a boss, three archetype beasts attack in a shape the
// player can read and leave, hit-stop delays a struck beast and i-frames cap how fast damage can
// land. Driven through EnemySimulation with a fake clock, like WorldTickTests.
public sealed class CombatTests
{
    private static readonly string[] Archetypes = { "ram", "toad", "brute" };

    private static PlayerSession PlayerAt(float x, float z, string name = "Ada")
    {
        var player = new PlayerSession(name, 0);
        player.RestoreMutableState(player.CaptureMutableState() with { X = x, Z = z });
        return player;
    }

    // A spot in front of the beast (towards the village, which is where a grazing beast looks).
    private static (float X, float Z) InFront(EnemyDef def, float distance)
    {
        var dx = GameWorld.Village.X - def.X;
        var dz = GameWorld.Village.Z - def.Z;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        return (def.X + dx / length * distance, def.Z + dz / length * distance);
    }

    private static void Move(PlayerSession player, float x, float z) =>
        player.RestoreMutableState(player.CaptureMutableState() with { X = x, Z = z });

    // Steps until the beast has a pending attack, then returns the step's time.
    private static long UntilAnnounced(EnemySimulation simulation, TestWorld w, PlayerSession[] sessions,
        EnemyBrain brain, long from)
    {
        var now = from;
        for (var i = 0; i < 100 && brain.AttackAtUnixMs == 0; i++, now += 50)
            simulation.Step(w.Farm.StateSnapshot(), sessions, now);
        Assert.True(brain.AttackAtUnixMs > 0, "the beast never announced an attack.");
        return now;
    }

    [Fact]
    public void Every_wild_region_has_exactly_one_boss_near_its_centre()
    {
        foreach (var region in WorldRegionAnchors.All)
        {
            var bosses = GameWorld.Enemies.Where(def => def.Boss &&
                GameWorld.Distance(def.X, def.Z, region.X, region.Z) <= region.Radius).ToArray();
            Assert.True(bosses.Length == 1, $"{region.Id} has {bosses.Length} bosses.");
        }
    }

    [Fact]
    public void Enemy_ids_run_without_gaps_and_every_beast_stands_inside_the_world()
    {
        for (var i = 0; i < GameWorld.Enemies.Length; i++) Assert.Equal(i, GameWorld.Enemies[i].Id);
        foreach (var def in GameWorld.Enemies)
            if (def.X < 500f) { Assert.InRange(def.X, -WorldBounds.Half, WorldBounds.Half); Assert.InRange(def.Z, -WorldBounds.Half, WorldBounds.Half); }
    }

    [Fact]
    public void The_three_archetypes_each_hold_more_than_one_post_and_loot_exists()
    {
        foreach (var kind in Archetypes)
            Assert.True(GameWorld.Enemies.Count(def => def.Kind == kind) >= 2, $"{kind} is too rare.");
        foreach (var def in GameWorld.Enemies) Assert.True(ItemCatalog.Exists(def.Loot), def.Loot);
    }

    [Fact]
    public void New_bosses_rotate_at_least_two_attack_styles_and_archetypes_use_their_own()
    {
        foreach (var def in GameWorld.Enemies.Where(def => def.Boss && def.Kind != "keeper"))
            Assert.True(CombatRules.Styles(def).Length >= 2, $"{def.Name} only has one style.");
        Assert.Equal(CombatRules.Charge, CombatRules.Styles(GameWorld.Enemies.First(d => d.Kind == "ram"))[0].Id);
        Assert.Equal(CombatRules.Volley, CombatRules.Styles(GameWorld.Enemies.First(d => d.Kind == "toad"))[0].Id);
        Assert.Equal(CombatRules.Slam, CombatRules.Styles(GameWorld.Enemies.First(d => d.Kind == "brute"))[0].Id);
    }

    [Fact]
    public void A_ram_announces_its_charge_and_a_player_who_leaves_the_lane_is_not_hit()
    {
        var w = new TestWorld();
        var simulation = new EnemySimulation();
        var def = GameWorld.Enemy(11);
        var spot = InFront(def, 5f);
        var prey = PlayerAt(spot.X, spot.Z);
        var sessions = new[] { prey };
        var brain = simulation.Brain(11);
        var now = UntilAnnounced(simulation, w, sessions, brain, 1000);
        Assert.True(brain.Committed);
        Assert.Equal(CombatRules.Charge, brain.Style.Id);
        Assert.True(brain.AttackAtUnixMs >= 1000 + CombatRules.ChargeStyle.WindupMs);

        // Step sideways out of the lane, well before the wind-up ends.
        Move(prey, spot.X + 6f, spot.Z + 6f);
        var hit = new List<EnemyBite>();
        for (; now <= brain.AttackAtUnixMs + 100; now += 50)
            hit.AddRange(simulation.Step(w.Farm.StateSnapshot(), sessions, now).ToArray());
        Assert.DoesNotContain(hit, bite => bite.EnemyId == 11);
    }

    [Fact]
    public void A_ram_charge_hits_a_player_who_stays_in_the_lane_for_scaled_damage()
    {
        var w = new TestWorld();
        var simulation = new EnemySimulation();
        var def = GameWorld.Enemy(11);
        var spot = InFront(def, 5f);
        var prey = PlayerAt(spot.X, spot.Z);
        var sessions = new[] { prey };
        var brain = simulation.Brain(11);
        var now = UntilAnnounced(simulation, w, sessions, brain, 1000);
        var hit = new List<EnemyBite>();
        for (; now <= brain.AttackAtUnixMs + 100 && hit.Count == 0; now += 50)
            hit.AddRange(simulation.Step(w.Farm.StateSnapshot(), sessions, now).ToArray());
        var bite = Assert.Single(hit);
        Assert.Equal(CombatRules.Damage(def, CombatRules.ChargeStyle), bite.Damage);
        Assert.True(bite.Damage > def.Damage);
    }

    [Fact]
    public void A_brute_slam_is_a_ring_around_the_brute()
    {
        var def = GameWorld.Enemy(17);
        var style = CombatRules.SlamStyle;
        Assert.True(CombatRules.Inside(style, def.X, def.Z, def.X, def.Z, def.X + style.Radius - .1f, def.Z));
        Assert.False(CombatRules.Inside(style, def.X, def.Z, def.X, def.Z, def.X + style.Radius + .1f, def.Z));
    }

    [Fact]
    public void A_toad_volley_lands_on_the_spot_the_prey_stood_when_it_began()
    {
        var w = new TestWorld();
        var simulation = new EnemySimulation();
        var def = GameWorld.Enemy(14);
        var spot = InFront(def, 7f);
        var prey = PlayerAt(spot.X, spot.Z);
        var sessions = new[] { prey };
        var brain = simulation.Brain(14);
        var now = UntilAnnounced(simulation, w, sessions, brain, 1000);
        Assert.Equal(CombatRules.Volley, brain.Style.Id);
        Assert.Equal(spot.X, brain.AimX, 2);
        Assert.Equal(spot.Z, brain.AimZ, 2);
        // The prey runs on; the spit still lands on the old spot, so nobody is hit.
        Move(prey, spot.X + 5f, spot.Z + 5f);
        var hit = new List<EnemyBite>();
        for (; now <= brain.AttackAtUnixMs + 100; now += 50)
            hit.AddRange(simulation.Step(w.Farm.StateSnapshot(), sessions, now).ToArray());
        Assert.DoesNotContain(hit, bite => bite.EnemyId == 14);
        Assert.True(CombatRules.Inside(CombatRules.VolleyStyle, brain.X, brain.Z, spot.X, spot.Z, spot.X, spot.Z));
    }

    [Fact]
    public void A_landed_blow_freezes_the_beast_and_pushes_its_pending_attack_back()
    {
        var w = new TestWorld();
        var simulation = new EnemySimulation();
        var def = GameWorld.Enemy(0);
        var prey = PlayerAt(def.X, def.Z);
        var sessions = new[] { prey };
        var brain = simulation.Brain(0);
        simulation.Step(w.Farm.StateSnapshot(), sessions, 1000);
        Assert.True(brain.AttackAtUnixMs > 0);
        var before = brain.AttackAtUnixMs;
        simulation.Alert(0, prey, 1100);
        Assert.Equal(before + CombatRules.HitStopMs, brain.AttackAtUnixMs);
        Assert.Equal(1100 + CombatRules.HitStopMs, brain.FrozenUntilUnixMs);
        Assert.Equal(1100, brain.HitAtUnixMs);
    }

    [Fact]
    public void Damage_inside_the_invulnerable_window_is_ignored_and_the_window_ends()
    {
        var player = PlayerAt(0, 0);
        Assert.False(CombatRules.Invulnerable(player, 10_000));
        player.HurtAtUnixMs = 10_000;
        Assert.True(CombatRules.Invulnerable(player, 10_000 + CombatRules.InvulnerableMs - 1));
        Assert.False(CombatRules.Invulnerable(player, 10_000 + CombatRules.InvulnerableMs));
    }

    [Fact]
    public void An_enraged_boss_recovers_faster_but_its_warning_never_shrinks()
    {
        var boss = GameWorld.Enemy(20);
        var style = CombatRules.Styles(boss)[0];
        var calm = CombatRules.Cooldown(boss, style, false);
        var angry = CombatRules.Cooldown(boss, style, true);
        Assert.True(angry < calm);
        Assert.Equal(style.WindupMs, CombatRules.Styles(boss)[0].WindupMs);
    }

    [Fact]
    public void A_farm_saved_before_the_new_beasts_gains_them_at_full_health()
    {
        var w = new TestWorld();
        var old = w.Store.Peek()!;
        w.Store.Save(old with { Enemies = old.Enemies.Where(enemy => enemy.Id < 11).ToArray() });
        w.Restart();
        var enemies = w.Snapshot(w.Player("Ada").token).enemies;
        Assert.Equal(GameWorld.Enemies.Length, enemies.Length);
        Assert.All(enemies.Where(enemy => enemy.id >= 11), enemy => Assert.True(enemy.alive));
    }

    [Fact]
    public void An_enraged_warden_adds_a_wide_nova_to_its_rotation_and_a_calm_one_never_shows_it()
    {
        var warden = GameWorld.Enemy(7);
        var calm = Enumerable.Range(0, 12).Select(i => CombatRules.Current(warden, i)).ToArray();
        Assert.DoesNotContain(CombatRules.NovaStyle, calm);
        var angry = Enumerable.Range(0, 12).Select(i => CombatRules.Current(warden, i, true)).ToArray();
        Assert.Contains(CombatRules.NovaStyle, angry);
        // The first phase is still all there: the new attack is added, nothing is taken away.
        foreach (var style in CombatRules.Styles(warden)) Assert.Contains(style, angry);
    }

    [Fact]
    public void The_nova_is_a_ring_wider_than_a_slam_with_a_longer_warning()
    {
        var nova = CombatRules.NovaStyle;
        Assert.Equal(CombatRules.Slam, nova.Id);   // the client draws it as a ring on the beast
        Assert.True(nova.Radius > CombatRules.SlamStyle.Radius + 2f);
        Assert.True(nova.WindupMs > CombatRules.SlamStyle.WindupMs);
        var warden = GameWorld.Enemy(7);
        Assert.True(CombatRules.Inside(nova, warden.X, warden.Z, warden.X, warden.Z, warden.X + 5f, warden.Z));
        Assert.False(CombatRules.Inside(nova, warden.X, warden.Z, warden.X, warden.Z, warden.X + 6f, warden.Z));
        // A slam's ring would not have reached that far, which is what the new attack is for.
        Assert.False(CombatRules.Inside(CombatRules.SlamStyle, warden.X, warden.Z, warden.X, warden.Z, warden.X + 5f, warden.Z));
    }

    [Fact]
    public void An_enraged_matriarch_starts_to_charge_and_the_other_bosses_have_no_second_phase_yet()
    {
        var matriarch = GameWorld.Enemy(21);
        Assert.DoesNotContain(CombatRules.ChargeStyle, CombatRules.Styles(matriarch));
        Assert.Contains(CombatRules.ChargeStyle,
            Enumerable.Range(0, 6).Select(i => CombatRules.Current(matriarch, i, true)));
        var keeper = GameWorld.Enemy(8);
        Assert.Empty(CombatRules.PhaseTwo(keeper));
        Assert.Equal(CombatRules.Current(keeper, 3), CombatRules.Current(keeper, 3, true));
    }

    [Fact]
    public void Every_region_boss_has_a_second_phase_of_its_own_that_no_other_boss_shares()
    {
        var bosses = GameWorld.Enemies.Where(def => def.Boss && def.Kind != "keeper").ToArray();
        Assert.Equal(9, bosses.Length);
        var seen = new List<AttackStyle>();
        foreach (var boss in bosses)
        {
            var second = CombatRules.PhaseTwo(boss);
            Assert.True(second.Length >= 1, $"{boss.Name} has no second phase.");
            foreach (var style in second)
            {
                Assert.DoesNotContain(style, CombatRules.Styles(boss));
                Assert.DoesNotContain(style, seen);
                seen.Add(style);
                // The client draws four shapes, and a wind-up under 0.7 s is not a warning.
                Assert.Contains(style.Id, new[] { CombatRules.Bite, CombatRules.Charge, CombatRules.Slam, CombatRules.Volley });
                Assert.True(style.WindupMs >= 700, $"{boss.Name}: wind-up {style.WindupMs} ms is too short to read.");
                Assert.True(style.DamageScale > 0 && style.Reach > 0 && style.Radius > 0);
                if (style.Id == CombatRules.Charge) Assert.True(style.Length >= style.Reach - 3f);
            }
        }
    }

    [Fact]
    public void The_second_phases_differ_in_what_the_player_must_do()
    {
        // Same shape, different demand: the long rush against the wide glacier lane, the close
        // pincer against the largest ring, the thorn spit against the far shard burst.
        Assert.True(CombatRules.RushStyle.Length > CombatRules.GlacierStyle.Length);
        Assert.True(CombatRules.GlacierStyle.Radius > CombatRules.RushStyle.Radius + .5f);
        Assert.True(CombatRules.UndertowStyle.Radius > CombatRules.NovaStyle.Radius);
        Assert.True(CombatRules.UndertowStyle.WindupMs > CombatRules.PincerStyle.WindupMs + 800);
        Assert.True(CombatRules.ShardStyle.Radius > CombatRules.ThornStyle.Radius * 2f);
        Assert.True(CombatRules.ShardStyle.Reach > CombatRules.ThornStyle.Reach);
        var tyrant = GameWorld.Enemy(27);
        Assert.Equal(2, CombatRules.PhaseTwo(tyrant).Length);
        var angry = Enumerable.Range(0, 20).Select(i => CombatRules.Current(tyrant, i, true)).Distinct().Count();
        Assert.Equal(CombatRules.Styles(tyrant).Length + 2, angry);
    }

    [Fact]
    public void A_glacier_lane_is_wider_than_a_rush_lane_and_a_player_beside_it_is_missed()
    {
        var boss = GameWorld.Enemy(24);
        // Lane along +x from the boss. One metre off the line: inside the glacier, outside the rush.
        Assert.True(CombatRules.Inside(CombatRules.GlacierStyle, boss.X, boss.Z, boss.X + 8f, boss.Z, boss.X + 4f, boss.Z + 1.2f));
        Assert.False(CombatRules.Inside(CombatRules.RushStyle, boss.X, boss.Z, boss.X + 10f, boss.Z, boss.X + 4f, boss.Z + 1.2f));
        Assert.False(CombatRules.Inside(CombatRules.GlacierStyle, boss.X, boss.Z, boss.X + 8f, boss.Z, boss.X + 4f, boss.Z + 2.2f));
    }

    [Fact]
    public void A_warden_below_half_health_is_enraged_and_the_saved_health_decides_it()
    {
        var w = new TestWorld();
        var warden = GameWorld.Enemy(7);
        var data = w.Farm.StateSnapshot();
        Assert.False(CombatRules.Enraged(warden, data));
        var hurt = data with
        {
            Enemies = data.Enemies.Select(enemy => enemy.Id == 7 ? enemy with { Health = warden.Health / 2 } : enemy).ToArray()
        };
        Assert.True(CombatRules.Enraged(warden, hurt));
    }
}
