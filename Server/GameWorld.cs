#nullable enable
namespace StorybookFarm.Server;

// A game day lasts 24 real minutes (one game hour per real minute) and a season lasts six days,
// so a session sees the light change without the world feeling like a time-lapse.
public readonly struct WorldTime
{
    public readonly int Day;
    public readonly float Hour;
    public readonly int Season;
    public readonly string SeasonName;
    public readonly bool Night;

    public WorldTime(int day, float hour, int season, string seasonName, bool night)
    {
        Day = day; Hour = hour; Season = season; SeasonName = seasonName; Night = night;
    }
}

public static class WorldClock
{
    public const double DaySeconds = 1440;
    public const int DaysPerSeason = 6;
    public static readonly string[] Seasons = { "Spring", "Summer", "Autumn", "Winter" };

    public static WorldTime At(long worldStartUnixMs, long nowUnixMs)
    {
        var elapsed = Math.Max(0, nowUnixMs - worldStartUnixMs) / 1000.0;
        var days = (int)(elapsed / DaySeconds);
        var hour = (float)((elapsed % DaySeconds) / DaySeconds * 24.0);
        var season = (days / DaysPerSeason) % 4;
        return new WorldTime(days, hour, season, Seasons[season], hour < 6 || hour >= 20);
    }
}

public sealed record GatherNodeDef(int Id, string Kind, float X, float Z, string Item, int Min, int Max,
    string? Tool, long RespawnMs, string Label);

public sealed record EnemyDef(int Id, string Kind, string Name, float X, float Z, int Health, int Damage,
    long RespawnMs, string Loot, int LootCount, int Coins, int Xp, bool Boss, float Radius);

public sealed record PointOfInterest(string Id, string Label, float X, float Z, float Radius);

public sealed record VehicleDef(string Id, string Name, int Price, float Speed, float FuelPerMeter, int Capacity);

// The authoritative layout of everything interactive. It is deliberately hand-placed: the client
// streams seeded scenery around it, and these fixed anchors are what both sides agree on.
public static class GameWorld
{
    public const float GatherRadius = 3.2f;
    public const float EnemyRadius = 4.5f;
    public const float PoiRadius = 3.2f;
    public const float SafeZoneRadius = 18f;             // Village green: no PvP, no crime tolerated
    public static readonly (float X, float Z) Village = (0f, 34f);
    public static readonly (float X, float Z) Spawn = (0f, -8f);

    public static readonly GatherNodeDef[] Nodes =
    {
        new(0, "berry", -9f, 10f, "berry", 2, 3, null, 45_000, "Wild berries"),
        new(1, "fiber", 8f, 10f, "fiber", 2, 3, null, 45_000, "Wild fiber"),
        new(2, "tree", -13f, -4f, "wood", 2, 3, "tree", 60_000, "Homestead oak"),
        new(3, "rock", 11f, 2f, "stone", 2, 3, null, 60_000, "Stone outcrop"),
        new(4, "mushroom", -12f, 14f, "mushroom", 1, 2, null, 90_000, "Mushroom patch"),
        new(5, "fiber", 13f, 14f, "fiber", 2, 2, null, 45_000, "Flax patch"),
        new(6, "berry", -8f, 28f, "berry", 2, 3, null, 45_000, "Village berries"),
        new(7, "tree", -14f, 40f, "wood", 2, 3, "tree", 60_000, "Village oak"),
        new(8, "rock", 12f, 38f, "stone", 2, 3, null, 60_000, "Village quarry stone"),
        new(9, "tree", -178f, -88f, "wood", 3, 4, "tree", 75_000, "Whisperwood pine"),
        new(10, "tree", -173f, -96f, "wood", 3, 4, "tree", 75_000, "Whisperwood pine"),
        new(11, "mushroom", -168f, -83f, "mushroom", 2, 3, null, 90_000, "Forest mushrooms"),
        new(12, "ore", -184f, -91f, "ironOre", 1, 2, "ore", 120_000, "Iron seam"),
        new(13, "crystal", 110f, 172f, "crystal", 1, 2, "ore", 180_000, "Grotto crystal"),
        new(14, "crystal", 116f, 178f, "crystal", 1, 2, "ore", 180_000, "Grotto crystal"),
        new(15, "ore", -6f, -220f, "ironOre", 1, 2, "ore", 120_000, "Mountain iron"),
        new(16, "fish", 141f, -143f, "fish", 1, 2, "fish", 75_000, "Tideflats fishing spot"),
        new(17, "fish", 149f, -138f, "fish", 1, 2, "fish", 75_000, "River bend"),
        new(18, "rock", -1f, -226f, "stone", 2, 3, null, 60_000, "Highland boulder"),
        new(19, "tree", -13f, -218f, "wood", 3, 4, "tree", 75_000, "Highland pine"),
        new(20, "mushroom", 4f, -217f, "mushroom", 2, 3, null, 90_000, "Highland fungus"),
        new(21, "berry", -96f, 169f, "berry", 2, 3, null, 45_000, "Meadow berries"),
        new(22, "fiber", 205f, 31f, "fiber", 2, 3, null, 45_000, "Ruined flax"),
        new(23, "ore", 213f, 26f, "ironOre", 1, 2, "ore", 120_000, "Ruined mine seam"),
        new(24, "tree", -181f, -101f, "wood", 3, 4, "tree", 75_000, "Old growth"),
        new(25, "crystal", 104f, 180f, "crystal", 1, 2, "ore", 180_000, "Sunken crystal"),
        new(26, "rock", -88f, 178f, "stone", 2, 3, null, 60_000, "Roadside stone"),
        new(27, "berry", 2.5f, -5.5f, "berry", 2, 3, null, 45_000, "Arrival berries"),
        // The far regions, 2026-11-29. They are a walk from the village and they pay for it: the
        // yields are the best in the valley and the respawns are the slowest, so a trip out here
        // is worth planning rather than repeating.
        // North pines
        new(28, "tree", -24f, 196f, "wood", 4, 6, "tree", 150_000, "Old pine stand"),
        new(29, "tree", -12f, 212f, "wood", 4, 6, "tree", 150_000, "Old pine stand"),
        new(30, "tree", -34f, 220f, "wood", 5, 7, "tree", 180_000, "Heartwood pine"),
        new(31, "mushroom", -20f, 206f, "mushroom", 3, 4, null, 150_000, "Pine-floor fungus"),
        new(32, "berry", -6f, 190f, "berry", 3, 5, null, 90_000, "Pine clearing berries"),
        // Lily marsh
        new(33, "fish", 196f, 112f, "fish", 2, 3, "fish", 120_000, "Lily-pad shallows"),
        new(34, "fish", 214f, 126f, "fish", 2, 4, "fish", 150_000, "Marsh channel"),
        new(35, "fiber", 202f, 134f, "fiber", 4, 6, null, 90_000, "Marsh reeds"),
        new(36, "mushroom", 188f, 124f, "mushroom", 2, 4, null, 120_000, "Bog caps"),
        // Rocky badland
        new(37, "ore", 186f, -146f, "ironOre", 2, 3, "ore", 210_000, "Badland iron seam"),
        new(38, "ore", 204f, -162f, "ironOre", 2, 4, "ore", 240_000, "Deep iron seam"),
        new(39, "crystal", 196f, -176f, "crystal", 2, 3, "ore", 300_000, "Badland geode"),
        new(40, "rock", 178f, -158f, "stone", 4, 6, null, 90_000, "Shattered scree"),
        // The road out: something to work on the way, so the distance is never empty walking.
        new(41, "tree", -18f, 104f, "wood", 3, 4, "tree", 90_000, "Roadside pine"),
        new(42, "berry", 108f, 72f, "berry", 2, 4, null, 60_000, "Hedgerow on the east road"),
        new(43, "rock", 112f, -86f, "stone", 3, 4, null, 75_000, "Milestone outcrop")
    };

    // Coins are the 11th field. Every non-boss beast pays double since the played-week pass
    // (PlayedWeekTests, 2026-12-05): at the old rates a wolf paid 6 coins for a minute of fighting
    // and about 8 coins of bandages, so hunting lost money next to picking berries.
    public static readonly EnemyDef[] Enemies =
    {
        new(0, "wolf", "Grey wolf", -177f, -89f, 60, 8, 90_000, "hide", 2, 12, 25, false, 3.2f),
        new(1, "wolf", "Grey wolf", -164f, -82f, 60, 8, 90_000, "hide", 2, 12, 25, false, 3.2f),
        new(2, "bandit", "Roadside bandit", 30f, 50f, 90, 12, 120_000, "ironOre", 1, 36, 40, false, 3.4f),
        new(3, "bandit", "Roadside bandit", 55f, 15f, 90, 12, 120_000, "ironOre", 1, 36, 40, false, 3.4f),
        new(4, "golem", "Crystal golem", 112f, 175f, 160, 20, 180_000, "crystal", 2, 60, 70, false, 3.8f),
        new(5, "wolf", "Highland wolf", -8f, -222f, 70, 9, 90_000, "hide", 2, 16, 28, false, 3.2f),
        new(6, "boar", "Wild boar", -92f, 166f, 80, 10, 100_000, "hide", 3, 20, 30, false, 3.4f),
        new(7, "warden", "The Ruined Warden", 210f, 29f, 420, 28, 240_000, "relic", 3, 120, 220, true, 4.5f),
        // Inside the ruin vaults (room bases x = 608 and 634): the first level's mini-boss and the
        // second level's two shades. They fight back when struck; they do not leave their room.
        new(8, "keeper", "Vault Keeper", 608f, 2f, 260, 18, 300_000, "emberKey", 1, 60, 120, true, 3.8f),
        new(9, "shade", "Ember shade", 631.5f, 0f, 90, 12, 150_000, "relic", 1, 50, 50, false, 3.2f),
        new(10, "shade", "Ember shade", 636.5f, 0f, 90, 12, 150_000, "relic", 1, 50, 50, false, 3.2f),
        // The wild regions, 2026-12-05. Three beasts that attack in a shape the player can read
        // and leave (ram charges, toad spits, brute slams), then one boss per region that
        // rotates two or three of those shapes. Ids only ever grow: a save made earlier gains
        // them through Normalize.
        new(11, "ram", "Meadow ram", -80f, 178f, 90, 11, 100_000, "hide", 2, 18, 32, false, 3.4f),
        new(12, "ram", "Highland ram", 4f, -232f, 100, 12, 100_000, "hide", 2, 20, 34, false, 3.4f),
        new(13, "ram", "Pine ram", -4f, 196f, 100, 12, 100_000, "hide", 2, 20, 34, false, 3.4f),
        new(14, "toad", "Marsh toad", 190f, 104f, 70, 10, 100_000, "fiber", 3, 20, 30, false, 3f),
        new(15, "toad", "Bog toad", 208f, 136f, 70, 10, 100_000, "fiber", 3, 20, 30, false, 3f),
        new(16, "toad", "Tide toad", 150f, -128f, 70, 10, 100_000, "fiber", 3, 20, 30, false, 3f),
        new(17, "brute", "Badland brute", 172f, -170f, 180, 22, 150_000, "ironOre", 2, 40, 60, false, 3.8f),
        new(18, "brute", "Grotto brute", 98f, 168f, 170, 20, 150_000, "crystal", 1, 40, 60, false, 3.8f),
        new(19, "brute", "Pine brute", -40f, 212f, 150, 18, 150_000, "wood", 4, 32, 50, false, 3.8f),
        new(20, "stag", "The Antlered Stag", -192f, -106f, 380, 24, 300_000, "relic", 2, 100, 180, true, 4.2f),
        new(21, "matriarch", "The Meadow Matriarch", -104f, 182f, 360, 22, 300_000, "relic", 2, 100, 180, true, 4.4f),
        new(22, "crab", "The Tide Crab", 130f, -150f, 400, 24, 300_000, "relic", 2, 110, 190, true, 4.4f),
        new(23, "briar", "The Briar Heart", -8f, 226f, 380, 22, 300_000, "relic", 2, 110, 190, true, 4.2f),
        new(24, "frostmane", "Frostmane", -22f, -236f, 460, 26, 300_000, "relic", 3, 130, 210, true, 4.4f),
        new(25, "wyrm", "The Crystal Wyrm", 122f, 188f, 480, 28, 300_000, "crystal", 4, 140, 220, true, 4.6f),
        new(26, "mire", "The Mire Horror", 216f, 142f, 440, 26, 300_000, "relic", 3, 130, 210, true, 4.4f),
        new(27, "tyrant", "The Badland Tyrant", 210f, -178f, 520, 30, 360_000, "relic", 4, 160, 260, true, 4.8f)
    };

    public static readonly PointOfInterest[] Points =
    {
        new("bed", "Cottage bed", -7f, 4.2f, 3.4f),
        new("well", "Village well", 0f, 30f, 3.2f),
        new("market", "Market stall", FarmRules.MarketX, FarmRules.MarketZ, (float)FarmRules.MarketRadius),
        new("workbench", "Homestead workbench", -5f, 2f, 3.2f),
        new("forge", "City forge", 62f, -58f, 3.4f),
        new("office", "City office tower", 60f, -57f, 3.6f),
        new("gas", "Gas station", 53f, -55f, 3.4f),
        new("dealer", "Vehicle dealership", 68f, -60f, 3.6f),
        new("police", "Police station", 52f, -60f, 3.4f)
    };

    public static readonly VehicleDef[] Vehicles =
    {
        new("bicycle", "Bicycle", 80, 1.9f, 0f, 0),
        new("scooter", "Scooter", 260, 2.6f, .004f, 0),
        new("car", "Compact car", 1400, 4.2f, .012f, 60),
        new("suv", "SUV", 2400, 3.9f, .016f, 110),
        new("truck", "Pick-up truck", 3000, 3.4f, .02f, 160)
    };

    public static GatherNodeDef Node(int id) => Nodes.First(node => node.Id == id);
    public static EnemyDef Enemy(int id) => Enemies.First(enemy => enemy.Id == id);
    public static PointOfInterest Point(string id) => Points.First(point => point.Id == id);
    public static VehicleDef? Vehicle(string? id) => id is null ? null : Vehicles.FirstOrDefault(v => v.Id == id);

    public static bool InSafeZone(float x, float z)
    {
        double dx = x - Village.X, dz = z - Village.Z;
        return dx * dx + dz * dz <= (double)SafeZoneRadius * SafeZoneRadius;
    }

    public static double Distance(float ax, float az, float bx, float bz)
    {
        double dx = ax - bx, dz = az - bz;
        return Math.Sqrt(dx * dx + dz * dz);
    }
}
