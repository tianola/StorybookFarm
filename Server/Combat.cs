#nullable enable

namespace StorybookFarm.Server;

// How a beast attacks, as data. Every attack is announced: the beast locks an aim, holds still for
// a wind-up the client draws on the ground, and only then resolves against whoever is still inside
// the shape. The bite is the original close-range attack and keeps its old rule (it follows its
// prey and is called off when the prey steps out of reach). The other three commit: once the
// wind-up starts, the shape is fixed, so the answer is to leave it rather than to outrun the beast.
//   charge - a lane from the beast towards the aim, Length long and 2 x Radius wide; the beast
//            ends the attack at the far end of the lane.
//   slam   - a ring of Radius around the beast itself.
//   volley - a circle of Radius on the spot the prey stood when the wind-up began.
public sealed record AttackStyle(string Id, long WindupMs, long CooldownMs, float Reach, float Radius,
    float Length, float DamageScale);

public static class CombatRules
{
    public const string Bite = "bite";
    public const string Charge = "charge";
    public const string Slam = "slam";
    public const string Volley = "volley";

    // A landed blow freezes the struck beast for two frames at 60 fps. The server delays the
    // beast's movement and any pending attack by the same amount the client holds the pose.
    public const long HitStopMs = 33;
    // After any beast hurts a player, further beast damage is ignored for this long, so a pack or
    // a boss combo cannot land two hits on the same frame of the player's reaction.
    public const long InvulnerableMs = 500;
    // One swing per this long. Before it, the only limit was the request rate (60 a second), so a
    // player could out-hit any telegraph by mashing the key.
    public const long SwingMs = 600;
    // A beast's flinch when it is struck. It used to answer every blow with a full counter, which
    // was most of the damage a player took and made every beast above a wolf too costly to kill;
    // now the telegraphed attacks are what hurts and a blow only draws a short one back.
    public const float RetaliationShare = .25f;
    // Below this share of health a boss is enraged: it recovers faster between attacks. Wind-ups
    // never shrink, so the warning a player learned in the first half still holds in the second.
    public const float EnrageShare = .5f;
    public const float EnrageCooldownScale = .7f;
    // A spitter keeps this far from its prey instead of closing to StopRadius.
    public const float SpitterStandOff = 6f;

    public static readonly AttackStyle BiteStyle =
        new(Bite, EnemyAi.BiteWindupMs, EnemyAi.BiteCooldownMs, EnemyAi.StopRadius + EnemyAi.BiteReach,
            EnemyAi.StopRadius + EnemyAi.BiteReach, 0f, 1f);
    public static readonly AttackStyle ChargeStyle = new(Charge, 900, 2_600, 7f, .7f, 7f, 1.2f);
    public static readonly AttackStyle SlamStyle = new(Slam, 1_100, 3_000, 3f, 3.2f, 0f, 1.4f);
    public static readonly AttackStyle VolleyStyle = new(Volley, 1_000, 2_400, 9f, 1.6f, 0f, .9f);

    // The second phase's ring: it is a slam (so the client draws it as one) with a much wider
    // reach and a longer wind-up, which is the warning to get clear of the boss, not to dodge in.
    public static readonly AttackStyle NovaStyle = new(Slam, 1_400, 3_500, 6f, 5.5f, 0f, 1.6f);

    // Second-phase attacks of the other bosses. Each keeps one of the four shapes the client
    // already draws and changes what the player has to do about it: how far, how wide, how fast.
    //   stag      a long, quick rush        crab    a close, fast pincer ring
    //   briar     small, rapid thorn spits  frostmane a wide glacier lane
    //   wyrm      a big, far shard burst    mire    the largest, slowest ring
    //   tyrant    a quick wide stomp and a long-range decree
    public static readonly AttackStyle RushStyle = new(Charge, 800, 2_000, 10f, .9f, 10f, 1.3f);
    public static readonly AttackStyle PincerStyle = new(Slam, 900, 2_200, 4.5f, 4.2f, 0f, 1.3f);
    public static readonly AttackStyle ThornStyle = new(Volley, 700, 1_300, 9f, 1.1f, 0f, .8f);
    public static readonly AttackStyle GlacierStyle = new(Charge, 1_000, 2_800, 8f, 1.7f, 8f, 1.3f);
    public static readonly AttackStyle ShardStyle = new(Volley, 1_300, 3_000, 13f, 2.8f, 0f, 1.5f);
    public static readonly AttackStyle UndertowStyle = new(Slam, 2_000, 4_000, 7f, 6.5f, 0f, 1.7f);
    public static readonly AttackStyle StompStyle = new(Slam, 800, 2_600, 3.5f, 4.8f, 0f, 1.7f);
    public static readonly AttackStyle DecreeStyle = new(Volley, 1_100, 3_000, 14f, 2f, 0f, 1.3f);

    private static readonly AttackStyle[] BiteOnly = { BiteStyle };

    // Kinds the plan calls archetypes use one style; a boss rotates through two or three.
    public static AttackStyle[] Styles(EnemyDef def) => def.Kind switch
    {
        "ram" => new[] { ChargeStyle },
        "toad" => new[] { VolleyStyle },
        "brute" => new[] { SlamStyle },
        "warden" => new[] { BiteStyle, SlamStyle, ChargeStyle },
        "stag" => new[] { ChargeStyle, SlamStyle },
        "matriarch" => new[] { SlamStyle, VolleyStyle },
        "crab" => new[] { BiteStyle, SlamStyle },
        "briar" => new[] { VolleyStyle, BiteStyle },
        "frostmane" => new[] { BiteStyle, ChargeStyle },
        "wyrm" => new[] { ChargeStyle, VolleyStyle },
        "mire" => new[] { VolleyStyle, SlamStyle },
        "tyrant" => new[] { ChargeStyle, VolleyStyle, SlamStyle },
        _ => BiteOnly
    };

    // What a boss adds once it is enraged: the first phase's rotation is learned, the second
    // phase asks for something new. Every region boss has one; the vault keeper does not.
    public static AttackStyle[] PhaseTwo(EnemyDef def) => def.Kind switch
    {
        "warden" => new[] { NovaStyle },
        "matriarch" => new[] { ChargeStyle },
        "stag" => new[] { RushStyle },
        "crab" => new[] { PincerStyle },
        "briar" => new[] { ThornStyle },
        "frostmane" => new[] { GlacierStyle },
        "wyrm" => new[] { ShardStyle },
        "mire" => new[] { UndertowStyle },
        "tyrant" => new[] { StompStyle, DecreeStyle },
        _ => Array.Empty<AttackStyle>()
    };

    public static AttackStyle Current(EnemyDef def, int rotation, bool enraged = false)
    {
        var styles = enraged ? Styles(def).Concat(PhaseTwo(def)).ToArray() : Styles(def);
        return styles[rotation % styles.Length];
    }

    public static long Cooldown(EnemyDef def, AttackStyle style, bool enraged)
    {
        var cooldown = style.Id == Bite ? EnemyAi.BiteCooldown(def) : style.CooldownMs;
        return enraged ? (long)(cooldown * EnrageCooldownScale) : cooldown;
    }

    public static int Damage(EnemyDef def, AttackStyle style) =>
        Math.Max(1, (int)MathF.Round(def.Damage * style.DamageScale));

    public static bool Enraged(EnemyDef def, FarmData world)
    {
        if (!def.Boss) return false;
        var saved = world.Enemies.FirstOrDefault(enemy => enemy.Id == def.Id);
        return saved is not null && saved.Health > 0 && saved.Health <= def.Health * EnrageShare;
    }

    public static float StandOff(EnemyDef def) =>
        def.Kind == "toad" ? SpitterStandOff : EnemyAi.StopRadius;

    public static bool Invulnerable(PlayerSession player, long nowUnixMs) =>
        player.HurtAtUnixMs > 0 && nowUnixMs - player.HurtAtUnixMs < InvulnerableMs;

    // Where a committed charge ends: Length along the line from the start towards the aim.
    public static (float X, float Z) LaneEnd(float fromX, float fromZ, float aimX, float aimZ, float length)
    {
        var dx = aimX - fromX;
        var dz = aimZ - fromZ;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance < .001f) return (fromX, fromZ);
        return (fromX + dx / distance * length, fromZ + dz / distance * length);
    }

    // True when a point is inside a committed attack's shape. The beast's position is where it
    // stood during the wind-up (it does not move while winding up a committed attack).
    public static bool Inside(AttackStyle style, float beastX, float beastZ, float aimX, float aimZ,
        float x, float z)
    {
        switch (style.Id)
        {
            case Slam:
                return GameWorld.Distance(beastX, beastZ, x, z) <= style.Radius;
            case Volley:
                return GameWorld.Distance(aimX, aimZ, x, z) <= style.Radius;
            case Charge:
            {
                var (endX, endZ) = LaneEnd(beastX, beastZ, aimX, aimZ, style.Length);
                double sx = endX - beastX, sz = endZ - beastZ;
                var lengthSquared = sx * sx + sz * sz;
                if (lengthSquared < 1e-6) return GameWorld.Distance(beastX, beastZ, x, z) <= style.Radius;
                var t = Math.Clamp(((x - beastX) * sx + (z - beastZ) * sz) / lengthSquared, 0, 1);
                double px = beastX + sx * t - x, pz = beastZ + sz * t - z;
                return Math.Sqrt(px * px + pz * pz) <= style.Radius;
            }
            default:
                return GameWorld.Distance(beastX, beastZ, x, z) <= style.Radius;
        }
    }
}
