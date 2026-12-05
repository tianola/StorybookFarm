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
    public const int CurrentVersion = 7;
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
    public Dictionary<string, ContainerData> Containers { get; init; } = new(StringComparer.Ordinal);

    public FarmData Copy() => this with
    {
        Plots = Plots.Select(plot => plot with { }).ToArray(),
        Nodes = Nodes.Select(node => node with { }).ToArray(),
        Enemies = Enemies.Select(enemy => enemy with { }).ToArray(),
        Wildlife = (Wildlife ?? Array.Empty<WildlifeData>()).Select(animal => animal with { }).ToArray(),
        Containers = (Containers ?? new Dictionary<string, ContainerData>(StringComparer.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value.Copy(), StringComparer.Ordinal),
        Profiles = Profiles.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.Copy(),
            StringComparer.Ordinal)
    };

    // Fills in anything a save created before this schema version could not know about.
    public FarmData Normalize(long now)
    {
        var savedVersion = Version;
        var plots = Plots ?? Array.Empty<PlotData>();
        if (savedVersion < 4)
            plots = plots.Select(plot =>
            {
                var point = FarmRules.PlotPosition(plot.Id);
                return plot with { X = point.X, Z = point.Z };
            }).ToArray();
        // A farm saved before the soil mattered gets ground in good heart rather than dead beds:
        // the field defaults to 0 on the wire, which would read as spent soil nobody earned.
        if (savedVersion < 7)
            plots = plots.Select(plot => plot with
            {
                Richness = FarmRules.StartingRichness,
                RichnessAtUnixMs = now
            }).ToArray();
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
        return this with
        {
            Version = CurrentVersion,
            // Produce already in the barn when the soil arrived counts as middling, not worthless.
            HarvestPoints = savedVersion < 7 ? Harvest * FarmRules.StartingRichness : HarvestPoints,
            WorldSeed = savedVersion < 5 ? 20261023 : (WorldSeed == 0 ? RandomNumberGenerator.GetInt32(1, int.MaxValue) : WorldSeed),
            Plots = plots,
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
