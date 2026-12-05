#nullable enable
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace StorybookFarm.Server;

public sealed record PlotData
{
    [JsonRequired] public int Id { get; init; }
    public float X { get; init; }
    public float Z { get; init; }
    [JsonRequired] public string Stage { get; init; } = "empty";
    [JsonRequired] public long ReadyAtUnixMs { get; init; }
    // The soil's standing, 0-100, as of RichnessAtUnixMs. A bare bed keeps recovering after that
    // instant, so the live value is `FarmRules.Richness(plot, now)` and never this field alone.
    public int Richness { get; init; } = FarmRules.StartingRichness;
    public long RichnessAtUnixMs { get; init; }
}

public sealed record NodeData
{
    [JsonRequired] public int Id { get; init; }
    public long ReadyAtUnixMs { get; init; }
}

public sealed record EnemyData
{
    [JsonRequired] public int Id { get; init; }
    public int Health { get; init; }
    public long RespawnAtUnixMs { get; init; }
}

// When each wild animal will have something to give again, and for the homestead's own animals
// when their feed runs out. Nothing else about wildlife is stored: where they are is a function of the clock and the players (see WildlifeCatalog).
public sealed record WildlifeData
{
    [JsonRequired] public int Id { get; init; }
    public long ReadyAtUnixMs { get; init; }
    // Livestock only: until when the animal is fed. Zero (an older save) means hungry.
    public long FedUntilUnixMs { get; init; }
}

// One storage unit the world owns: an interior chest or a vehicle trunk. Keys are item ids, the
// same vocabulary the profile uses, so a transfer is a plain move between two dictionaries.
public sealed record ContainerData
{
    [JsonRequired] public string Id { get; init; } = string.Empty;
    public string OwnerName { get; init; } = string.Empty;
    public float CapacityKg { get; init; } = 60f;
    public Dictionary<string, int> Items { get; init; } = new(StringComparer.Ordinal);
    public int Coins { get; init; }

    public ContainerData Copy() => this with
    {
        Items = Items is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(Items, StringComparer.Ordinal)
    };
}

// Only world-owned values are ever persisted. Sessions are deliberately separate; player
// progression lives in Profiles keyed by name so it survives a reconnect.
public sealed record FarmData
{
    public const int CurrentVersion = 8;
    [JsonRequired] public int Version { get; init; } = CurrentVersion;
    [JsonRequired] public long Revision { get; init; }
    [JsonRequired] public int Coins { get; init; } = FarmRules.StartingCoins;
    [JsonRequired] public int Seeds { get; init; } = FarmRules.StartingSeeds;
    [JsonRequired] public int Harvest { get; init; }
    // The soil quality behind the stored produce, summed crate by crate. Divided by Harvest it
    // is the barn's average quality; kept as a sum so the average never drifts on rounding.
    public int HarvestPoints { get; init; }
    public int WorldSeed { get; init; } = RandomNumberGenerator.GetInt32(1, int.MaxValue);
    [JsonRequired] public PlotData[] Plots { get; init; } = Enumerable.Range(0, FarmRules.BasePlotCount)
        .Select(id => { var point = FarmRules.PlotPosition(id); return new PlotData { Id = id, X = point.X, Z = point.Z }; }).ToArray();
    public Dictionary<string, ProfileData> Profiles { get; init; } = new(StringComparer.Ordinal);
    public NodeData[] Nodes { get; init; } = GameWorld.Nodes
        .Select(node => new NodeData { Id = node.Id }).ToArray();
    public EnemyData[] Enemies { get; init; } = GameWorld.Enemies
        .Select(enemy => new EnemyData { Id = enemy.Id, Health = enemy.Health }).ToArray();
    public WildlifeData[] Wildlife { get; init; } = WildlifeCatalog.All
        .Select(animal => new WildlifeData { Id = animal.Id }).ToArray();
    public long WorldStartUnixMs { get; init; }
    // Property boundary, barn and well levels, and placed decorations (version 8). A save from
    // before them reads as tier 0 and is then raised to cover whatever it already built.
    public int LandTier { get; init; }
    public int BarnTier { get; init; }
    public int WellTier { get; init; }
    // The cottage's level (HomeRules). Additive: a save without it reads as the bare cottage.
    public int HomeTier { get; init; }
    // Deeded rooms and who owns them (HomeRules.CabinId). Additive: an older save owns none.
    public Dictionary<string, string> Deeds { get; init; } = new(StringComparer.Ordinal);
    public DecorData[] Decor { get; init; } = Array.Empty<DecorData>();
    public Dictionary<string, ContainerData> Containers { get; init; } = new(StringComparer.Ordinal);

    public FarmData Copy() => this with
    {
        Plots = Plots.Select(plot => plot with { }).ToArray(),
        Decor = (Decor ?? Array.Empty<DecorData>()).Select(d => d with { }).ToArray(),
        Nodes = Nodes.Select(node => node with { }).ToArray(),
        Enemies = Enemies.Select(enemy => enemy with { }).ToArray(),
        Wildlife = (Wildlife ?? Array.Empty<WildlifeData>()).Select(animal => animal with { }).ToArray(),
        Containers = (Containers ?? new Dictionary<string, ContainerData>(StringComparer.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value.Copy(), StringComparer.Ordinal),
        Deeds = HomeRules.CleanDeeds(Deeds),
        Profiles = Profiles.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.Copy(),
            StringComparer.Ordinal)
    };

    // Fills in anything a save created before this schema version could not know about.
    public FarmData Normalize(long now)
    {
        // Older saves are walked forward by SaveMigrations; what follows only fills in content
        // the save could not know about and applies to every version alike.
        var migrated = SaveMigrations.Upgrade(this, now);
        var plots = migrated.Plots ?? Array.Empty<PlotData>();
        var nodes = GameWorld.Nodes.Select(def =>
        {
            var saved = Nodes?.FirstOrDefault(node => node.Id == def.Id);
            return saved ?? new NodeData { Id = def.Id };
        }).ToArray();
        var enemies = GameWorld.Enemies.Select(def =>
        {
            var saved = Enemies?.FirstOrDefault(enemy => enemy.Id == def.Id);
            return saved ?? new EnemyData { Id = def.Id, Health = def.Health };
        }).ToArray();
        var wildlife = WildlifeCatalog.All.Select(def =>
        {
            var saved = Wildlife?.FirstOrDefault(animal => animal.Id == def.Id);
            return saved ?? new WildlifeData { Id = def.Id };
        }).ToArray();
        var profiles = Profiles is null
            ? new Dictionary<string, ProfileData>(StringComparer.Ordinal)
            : Profiles.ToDictionary(pair => pair.Key, pair => pair.Value.Copy(), StringComparer.Ordinal);
        // Interior storage is created on demand so an old save gains its chests fully furnished
        // (empty) instead of being rejected for missing world state.
        var containers = Containers is null
            ? new Dictionary<string, ContainerData>(StringComparer.Ordinal)
            : Containers.ToDictionary(pair => pair.Key, pair => pair.Value.Copy(), StringComparer.Ordinal);
        foreach (var room in InteriorCatalog.All)
            foreach (var fixture in room.Fixtures)
                if (fixture.ContainerId is not null && !containers.ContainsKey(fixture.ContainerId))
                    containers[fixture.ContainerId] = new ContainerData
                    {
                        Id = fixture.ContainerId,
                        CapacityKg = fixture.CapacityKg > 0 ? fixture.CapacityKg : 60f
                    };
        var normalized = this with
        {
            Version = CurrentVersion,
            HomeTier = Math.Clamp(HomeTier, 0, HomeRules.MaxTier),
            Deeds = HomeRules.CleanDeeds(Deeds),
            HarvestPoints = migrated.HarvestPoints,
            WorldSeed = migrated.WorldSeed == 0 ? RandomNumberGenerator.GetInt32(1, int.MaxValue) : migrated.WorldSeed,
            Plots = plots,
            Decor = Decor ?? Array.Empty<DecorData>(),
            LandTier = Math.Max(Math.Clamp(LandTier, 0, FarmUpgrades.MaxLandTier), FarmUpgrades.TierCovering(plots, Decor)),
            BarnTier = Math.Clamp(BarnTier, 0, FarmUpgrades.MaxBarnTier),
            WellTier = Math.Clamp(WellTier, 0, FarmUpgrades.MaxWellTier),
            Nodes = nodes,
            Enemies = enemies,
            Wildlife = wildlife,
            Profiles = profiles,
            Containers = containers,
            // A fresh valley wakes at 10:00 rather than the raw boot instant, so the very first
            // session starts in daylight with shops and stations open instead of midnight.
            WorldStartUnixMs = WorldStartUnixMs > 0
                ? WorldStartUnixMs
                : now - (long)(WorldClock.DaySeconds * 1000 * 10.0 / 24.0)
        };
        return HomeRules.WithChestCapacity(normalized);
    }
}

public interface IFarmStore
{
    FarmData? Load();
    void Save(FarmData data);
    // Keeps a copy of the committed farm before a new one replaces it and returns where it went,
    // or null when there was nothing on disk to keep. Stores without files keep nothing.
    string? Archive(string stamp) => null;
}
