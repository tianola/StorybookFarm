#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

public sealed record CommandOutcome(bool Ok, string Message);

// What one season does to the beds. GrowthRate multiplies growth progress per second (so 1.5
// ripens a 60 s crop in 40 s, 0.55 takes 109 s), and HarvestYield is produce per harvested bed.
public readonly record struct SeasonFarming(double GrowthRate, int HarvestYield, string Label);

public static class FarmRules
{
    public const int BasePlotCount = 6;
    public const int MaxPlotCount = 256;
    public const int PlotBuildBaseCost = 12;
    public const int StartingCoins = 30;
    public const int StartingSeeds = 6;
    public const int SeedPrice = 3;
    public const int HarvestPrice = 8;
    public const double DefaultGrowSeconds = 60;
    public const double PlotRadius = 2.6;
    public const double MarketRadius = 3;
    public const float MarketX = 6;
    public const float MarketZ = -3;

    // Seasons are not only a sky tint: the same bed ripens in 40 s in summer and 109 s in winter,
    // and autumn pays three crates where spring pays one. Values follow the GDD's seasonal table
    // (spring rain quickens growth, summer peaks, autumn is the harvest, winter is dormant).
    public static SeasonFarming Farming(int season) => Normalize(season) switch
    {
        0 => new SeasonFarming(1.25, 1, "spring rains"),
        1 => new SeasonFarming(1.5, 2, "summer sun"),
        2 => new SeasonFarming(1.0, 3, "autumn harvest"),
        _ => new SeasonFarming(0.55, 1, "winter dormancy")
    };

    // Wrapped rather than trusted, so a bad day count can never index a missing season.
    private static int Normalize(int season) => (season % 4 + 4) % 4;

    public static long GrowMilliseconds(long baseMilliseconds, int season) =>
        Math.Max(1, (long)Math.Round(baseMilliseconds / Farming(season).GrowthRate));

    public static (float X, float Z) PlotPosition(int id) => ((id % 3 - 1) * 3, id / 3 * 3);
    public static (float X, float Z) PlotPosition(PlotData plot) => (plot.X, plot.Z);
    public static int PlotBuildCost(int count) => PlotBuildBaseCost + Math.Max(0, (count - BasePlotCount) / 4) * 4;

    public static bool ValidPlotLayout(PlotData[]? plots)
    {
        if (plots is null || plots.Length < BasePlotCount || plots.Length > MaxPlotCount) return false;
        var ids = new HashSet<int>();
        var cells = new HashSet<(int X, int Z)>();
        foreach (var plot in plots)
        {
            if (plot is null || plot.Id < 0 || !ids.Add(plot.Id) || !float.IsFinite(plot.X) || !float.IsFinite(plot.Z)) return false;
            var gx = MathF.Round(plot.X / 3f); var gz = MathF.Round(plot.Z / 3f);
            if (MathF.Abs(plot.X - gx * 3f) > .01f || MathF.Abs(plot.Z - gz * 3f) > .01f ||
                MathF.Abs(gx) > 9 || gz < -6 || gz > 9 || gx * gx + (gz - .5f) * (gz - .5f) > 100 ||
                !cells.Add(((int)gx, (int)gz))) return false;
            // Keep the first farm clear of the cottage, its porch and the market fixture.
            if (plot.Id >= BasePlotCount &&
                (Distance(plot.X, plot.Z, -7f, 6f) < 5.2f || Distance(plot.X, plot.Z, 6f, -3f) < 4f)) return false;
        }
        if (!ids.SetEquals(Enumerable.Range(0, plots.Length))) return false;
        for (var id = 0; id < BasePlotCount; id++)
        {
            var expected = PlotPosition(id);
            if (!plots.Any(plot => plot.Id == id && MathF.Abs(plot.X - expected.X) < .01f && MathF.Abs(plot.Z - expected.Z) < .01f))
                return false;
        }
        foreach (var plot in plots.Where(plot => plot.Id >= BasePlotCount))
            if (!plots.Any(other => other.Id < plot.Id && MathF.Abs(other.X - plot.X) + MathF.Abs(other.Z - plot.Z) == 3f))
                return false;
        return true;
    }
    public static string Stage(PlotData plot, long now) =>
        plot.Stage == "watered" && now >= plot.ReadyAtUnixMs ? "ready" : plot.Stage;

    public static string? Validate(FarmAction? request)
    {
        if (request is null || !Guid.TryParse(request.commandId, out var id) || id == Guid.Empty)
            return "A nonempty GUID commandId is required.";
        if (request.action is not ("plant" or "water" or "harvest" or "sell" or "buySeeds" or "buildPlot"))
            return "Unknown action.";
        if (request.action is "plant" or "water" or "harvest" && request.plotId < 0)
            return "Unknown plot ID.";
        if (request.action == "buildPlot" && (!float.IsFinite(request.plotX) || !float.IsFinite(request.plotZ)))
            return "Plot placement must use finite coordinates.";
        return null;
    }

    public static CommandOutcome Apply(FarmData current, FarmAction request, float x, float z,
        long now, long growMilliseconds, int season, out FarmData candidate)
    {
        candidate = current;
        var farming = Farming(season);
        var marketAction = request.action is "sell" or "buySeeds";
        if (request.action == "buildPlot")
            return BuildPlot(current, request, x, z, out candidate);
        var plotIndex = request.action is "plant" or "water" or "harvest"
            ? Array.FindIndex(current.Plots, plot => plot.Id == request.plotId) : -1;
        if (request.action is "plant" or "water" or "harvest" && plotIndex < 0)
            return new(false, "That plot no longer exists.");
        var target = marketAction ? (MarketX, MarketZ) : PlotPosition(current.Plots[Math.Max(0, plotIndex)]);
        var radius = marketAction ? MarketRadius : PlotRadius;
        if (Distance(x, z, target.Item1, target.Item2) > radius)
            return new(false, marketAction ? "Move closer to the market." : "Move closer to the plot.");

        // The daily rhythm: the open-world stall trades during farmer hours only.
        if (marketAction && !Rhythm.MarketOpen(WorldClock.At(current.WorldStartUnixMs, now).Hour))
            return new(false, "The market stall is closed; it trades " + Rhythm.MarketHoursLabel + ".");

        var plot = marketAction ? null : current.Plots[plotIndex];
        switch (request.action)
        {
            case "plant":
                if (plot!.Stage != "empty") return new(false, "This plot is not empty.");
                if (current.Seeds < 1) return new(false, "No seeds left. Buy seeds at the market.");
                // mutate only after Copy() invariant
                candidate = current.Copy() with { Seeds = checked(current.Seeds - 1) };
                candidate.Plots[plotIndex] = plot with { Stage = "planted", ReadyAtUnixMs = 0 };
                break;
            case "water":
                if (plot!.Stage != "planted") return new(false, "Only a planted crop needs water.");
                candidate = current.Copy();
                candidate.Plots[plotIndex] = plot with
                {
                    Stage = "watered",
                    ReadyAtUnixMs = checked(now + GrowMilliseconds(growMilliseconds, season))
                };
                break;
            case "harvest":
                if (Stage(plot!, now) != "ready") return new(false, "This crop is not ready.");
                candidate = current.Copy() with { Harvest = checked(current.Harvest + farming.HarvestYield) };
                candidate.Plots[plotIndex] = plot! with { Stage = "empty", ReadyAtUnixMs = 0 };
                break;
            case "sell":
                if (current.Harvest == 0) return new(false, "There is no harvest to sell.");
                candidate = current with { Coins = checked(current.Coins + current.Harvest * HarvestPrice), Harvest = 0 };
                break;
            case "buySeeds":
                if (current.Coins < SeedPrice) return new(false, "Not enough coins for a seed.");
                candidate = current with { Coins = current.Coins - SeedPrice, Seeds = checked(current.Seeds + 1) };
                break;
        }
        candidate = candidate with { Revision = checked(current.Revision + 1) };
        return new(true, request.action switch
        {
            "plant" => "Seed planted.",
            "water" => "Crop watered. Ready in " +
                       Math.Max(1, (int)Math.Round(GrowMilliseconds(growMilliseconds, season) / 1000.0)) +
                       "s (" + farming.Label + ").",
            "harvest" => "Harvest collected: " + farming.HarvestYield + " produce (" + farming.Label + ").",
            "sell" => "Harvest sold.", _ => "Seed purchased."
        });
    }

    private static CommandOutcome BuildPlot(FarmData current, FarmAction request, float x, float z, out FarmData candidate)
    {
        candidate = current;
        var gx = MathF.Round(request.plotX / 3f); var gz = MathF.Round(request.plotZ / 3f);
        var px = gx * 3f; var pz = gz * 3f;
        if (MathF.Abs(request.plotX - px) > .01f || MathF.Abs(request.plotZ - pz) > .01f ||
            MathF.Abs(gx) > 9 || gz < -6 || gz > 9 || gx * gx + (gz - .5f) * (gz - .5f) > 100)
            return new(false, "That land is outside your farm expansion area.");
        if (Distance(x, z, px, pz) > 3f) return new(false, "Walk closer to the placement marker.");
        if (Distance(px, pz, -7f, 6f) < 5.2f || Distance(px, pz, 6f, -3f) < 4f)
            return new(false, "That spot needs to stay clear for the cottage or market.");
        if (current.Plots.Any(plot => MathF.Abs(plot.X - px) < .01f && MathF.Abs(plot.Z - pz) < .01f))
            return new(false, "A garden plot is already there.");
        if (!current.Plots.Any(plot => MathF.Abs(plot.X - px) + MathF.Abs(plot.Z - pz) == 3f))
            return new(false, "Build beside an existing plot to expand your farm.");
        if (current.Plots.Length >= MaxPlotCount) return new(false, "Your farm has reached its current land limit.");
        var cost = PlotBuildCost(current.Plots.Length);
        if (current.Coins < cost) return new(false, "You need " + cost + " coins to prepare this bed.");
        var id = checked(current.Plots.Max(plot => plot.Id) + 1);
        candidate = current.Copy() with
        {
            Coins = current.Coins - cost,
            Plots = current.Plots.Append(new PlotData { Id = id, X = px, Z = pz }).ToArray(),
            Revision = checked(current.Revision + 1)
        };
        return new(true, "Garden bed built for " + cost + " coins.");
    }

    private static float Distance(float x, float z, float otherX, float otherZ) =>
        MathF.Sqrt((x - otherX) * (x - otherX) + (z - otherZ) * (z - otherZ));
}
