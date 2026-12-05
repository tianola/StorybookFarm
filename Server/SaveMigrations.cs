#nullable enable
namespace StorybookFarm.Server;

// Forward-only save migrations. A save stamped with an older `Version` is walked up one version
// at a time, so a content update never needs to know every shape a save once had. Adding a
// schema version means bumping `FarmData.CurrentVersion` and registering the step that leaves the
// previous one here (an identity step when the change is purely additive); the coverage test
// fails while a version has no step.
public static class SaveMigrations
{
    private static readonly Func<FarmData, long, FarmData> Additive = (data, _) => data;

    private static readonly Dictionary<int, Func<FarmData, long, FarmData>> Steps = new()
    {
        [1] = Additive,   // v2 added nodes, enemies and profiles; Normalize fills them in.
        [2] = Additive,   // v3 added containers; Normalize creates them on demand.
        // v4 moved plot positions into the save (they used to be implied by the plot id).
        [3] = (data, _) => data with
        {
            Plots = (data.Plots ?? Array.Empty<PlotData>()).Select(plot =>
            {
                var point = FarmRules.PlotPosition(plot.Id);
                return plot with { X = point.X, Z = point.Z };
            }).ToArray()
        },
        // v5 stored the world seed; a farm saved earlier keeps the valley it was played in.
        [4] = (data, _) => data with { WorldSeed = 20261023 },
        [5] = Additive,   // v6 added wildlife; Normalize fills it in by id.
        // v7 made the soil matter: ground in good heart rather than dead beds, and produce
        // already in the barn counts as middling rather than worthless.
        [6] = (data, now) => data with
        {
            Plots = (data.Plots ?? Array.Empty<PlotData>()).Select(plot => plot with
            {
                Richness = FarmRules.StartingRichness,
                RichnessAtUnixMs = now
            }).ToArray(),
            HarvestPoints = data.Harvest * FarmRules.StartingRichness
        },
        // v8 added land, barn and well tiers and decor; Normalize raises the land tier to cover
        // whatever the farm already built.
        [7] = Additive
    };

    // Versions that have a step, for the coverage test.
    public static IReadOnlyCollection<int> CoveredVersions => Steps.Keys;

    public static FarmData Upgrade(FarmData data, long now)
    {
        for (var version = data.Version; version < FarmData.CurrentVersion; version++)
        {
            if (!Steps.TryGetValue(version, out var step))
                throw new InvalidDataException("No migration from farm save version " + version + ".");
            data = step(data, now) with { Version = version + 1 };
        }
        return data;
    }
}
