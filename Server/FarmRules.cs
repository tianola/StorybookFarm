#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// Commits marks a refused command whose candidate must still be saved: a collapse revives the
// player whatever the command asked for, and rolling that back left them collapsing on every
// later command.
public sealed record CommandOutcome(bool Ok, string Message, bool Commits = false);

// What one season does to the beds. GrowthRate multiplies growth progress per second (so 1.5
// ripens a 60 s crop in 40 s, 0.55 takes 109 s), and HarvestYield is produce per harvested bed.
public readonly record struct SeasonFarming(double GrowthRate, int HarvestYield, string Label);

// What one season does to the stall and to the crop itself. QualityShift moves the quality of a
// harvested crate up or down from what the soil gave (sun-ripened in summer, frost-touched in
// winter). Prices are in whole percent so every payout is integer arithmetic.
public readonly record struct SeasonMarket(int QualityShift, string Ripeness, string Label);

public static class FarmRules
{
    public const int BasePlotCount = 6;
    public const int MaxPlotCount = 256;
    public const int PlotBuildBaseCost = 24;
    public const int PlotBuildStep = 6;
    public const int StartingCoins = 30;
    public const int StartingSeeds = 6;
    public const int SeedPrice = 3;
    public const int HarvestPrice = 8;
    public const double DefaultGrowSeconds = 60;
    // ---- soil ----
    // A bed is not an infinite tap. Every harvest takes something out of the ground, a bare bed
    // recovers slowly on its own, and composting a crate of your own produce puts it back at
    // once. The market pays for what the soil gave, so the farm that is worked thoughtfully is
    // worth more than the one that is strip-mined — and the choice is a real one, because the
    // crate that feeds the soil is the crate you did not sell.
    public const int MaxRichness = 100;
    public const int StartingRichness = 55;
    public const int HarvestDrain = 14;
    public const int CompostRichness = 20;
    public const int FallowRichnessPerMinute = 6;
    // Below this the ground is worth feeding before sowing again; the client offers composting
    // instead of planting on a bed this thin.
    public const int PoorSoil = 40;
    // What a crate of top-quality produce is worth over the flat price, at full richness.
    public const int QualityBonusDivisor = 10;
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

    // Spring is the reference season for the crop: its crate price and quality are the plain
    // values, so every other season reads as a departure from it.
    public static SeasonMarket Market(int season) => Normalize(season) switch
    {
        0 => new SeasonMarket(0, "fresh", "eggs wanted for the spring table"),
        1 => new SeasonMarket(10, "sun-ripened", "honey sought, berries cheap"),
        2 => new SeasonMarket(5, "full", "produce glut, wool and hide rising"),
        _ => new SeasonMarket(-20, "frost-touched", "fresh produce, wool and hide scarce")
    };

    // What the stall pays for an item this season, in percent of its catalogue price. Autumn's
    // three-crate harvests flood the market and winter has almost none, so a farmer who keeps
    // crates in the barn through the cold sells them for twice the autumn price.
    public static int DemandPercent(int season, string? item) => (Normalize(season), item) switch
    {
        (0, "egg") => 125,
        (0, "honey") => 90,
        (1, "honey") => 125,
        (1, "berry") => 75,
        (1, "crop") => 90,
        (1, "wool") => 80,
        (2, "crop") => 75,
        (2, "wool") => 110,
        (2, "hide") => 110,
        (2, "mushroom") => 120,
        (3, "crop") => 150,
        (3, "egg") => 125,
        (3, "wool") => 140,
        (3, "hide") => 130,
        (3, "honey") => 110,
        (3, "berry") => 50,
        _ => 100
    };

    // Rounds half up so the same sale always pays the same coin.
    public static int ApplyDemand(int baseCoins, int season, string? item) =>
        baseCoins <= 0 ? baseCoins : checked((int)(((long)baseCoins * DemandPercent(season, item) + 50) / 100));

    // The quality of a crate harvested now: what the soil gave, moved by the season's weather.
    public static int CropQuality(int richness, int season) =>
        Math.Clamp(richness + Market(season).QualityShift, 0, MaxRichness);

    // Wrapped rather than trusted, so a bad day count can never index a missing season.
    private static int Normalize(int season) => (season % 4 + 4) % 4;

    public static long GrowMilliseconds(long baseMilliseconds, int season) =>
        Math.Max(1, (long)Math.Round(baseMilliseconds / Farming(season).GrowthRate));

    public static (float X, float Z) PlotPosition(int id) => ((id % 3 - 1) * 3, id / 3 * 3);
    public static (float X, float Z) PlotPosition(PlotData plot) => (plot.X, plot.Z);
    public static int PlotBuildCost(int count) => PlotBuildBaseCost + Math.Max(0, (count - BasePlotCount) / 4) * PlotBuildStep;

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

    // The live standing of the soil: what was last written down, plus whatever a bare bed has
    // recovered since. A planted bed holds its value, so resting the ground is a choice between
    // sowing now and sowing better later.
    public static int Richness(PlotData plot, long now)
    {
        var value = plot.Richness;
        if (plot.Stage == "empty" && plot.RichnessAtUnixMs > 0 && now > plot.RichnessAtUnixMs)
            value += (int)Math.Min(MaxRichness, (now - plot.RichnessAtUnixMs) / 60_000 * FallowRichnessPerMinute);
        return Math.Clamp(value, 0, MaxRichness);
    }

    // Writes the recovered value down, so every later reading counts from this instant. Called
    // on any change to a bed: the recovery must never be banked twice.
    public static PlotData Settle(PlotData plot, long now) =>
        plot with { Richness = Richness(plot, now), RichnessAtUnixMs = now };

    public static string SoilName(int richness) => richness switch
    {
        < 25 => "spent",
        < 50 => "thin",
        < 75 => "good",
        _ => "rich"
    };

    // The average quality behind the stored produce, and the word the market uses for it.
    public static int HarvestQuality(FarmData farm) =>
        farm.Harvest <= 0 ? 0 : Math.Clamp(farm.HarvestPoints / farm.Harvest, 0, MaxRichness);

    // Flat price per crate plus a bonus for what the soil gave. Integer throughout: the sum of
    // the crates' quality is stored, so the payout never depends on rounding an average.
    // The season's demand for produce applies to the whole sale.
    // A farm's charm (decorations) adds a small capped percentage on top, rounded half up like demand.
    public static int HarvestValue(FarmData farm, int season)
    {
        var demanded = ApplyDemand(farm.Harvest * HarvestPrice + Math.Max(0, farm.HarvestPoints) / QualityBonusDivisor, season, "crop");
        var bonus = FarmUpgrades.CharmBonusPercent(farm);
        return bonus <= 0 || demanded <= 0 ? demanded : checked((int)(((long)demanded * (100 + bonus) + 50) / 100));
    }

    public static string? Validate(FarmAction? request)
    {
        if (request is null || !Guid.TryParse(request.commandId, out var id) || id == Guid.Empty)
            return "A nonempty GUID commandId is required.";
        if (request.action is not ("plant" or "water" or "harvest" or "tend" or "sell" or "buySeeds" or "buildPlot" or "upgrade" or "placeDecor" or "removeDecor"))
            return "Unknown action.";
        if (request.action is "plant" or "water" or "harvest" or "tend" && request.plotId < 0)
            return "Unknown plot ID.";
        if (request.action == "buildPlot" && (!float.IsFinite(request.plotX) || !float.IsFinite(request.plotZ)))
            return "Plot placement must use finite coordinates.";
        if (request.action == "upgrade" && request.item == "home") return null;
        return FarmUpgrades.Validate(request);
    }

    public static CommandOutcome Apply(FarmData current, FarmAction request, float x, float z,
        long now, long growMilliseconds, int season, out FarmData candidate)
    {
        candidate = current;
        var farming = Farming(season);
        var market = Market(season);
        var marketAction = request.action is "sell" or "buySeeds";
        if (request.action == "upgrade" && request.item == "home")
            return HomeRules.Upgrade(current, x, z, out candidate);
        if (request.action is "upgrade" or "placeDecor" or "removeDecor")
            return FarmUpgrades.Apply(current, request, x, z, out candidate);
        if (request.action == "buildPlot")
            return BuildPlot(current, request, x, z, out candidate);
        var plotIndex = request.action is "plant" or "water" or "harvest" or "tend"
            ? Array.FindIndex(current.Plots, plot => plot.Id == request.plotId) : -1;
        if (request.action is "plant" or "water" or "harvest" or "tend" && plotIndex < 0)
            return new(false, "That plot no longer exists.");
        var target = marketAction ? (MarketX, MarketZ) : PlotPosition(current.Plots[Math.Max(0, plotIndex)]);
        var radius = marketAction ? MarketRadius : PlotRadius;
        if (Distance(x, z, target.Item1, target.Item2) > radius)
            return new(false, marketAction ? "Move closer to the market." : "Move closer to the plot.");

        // The daily rhythm: the open-world stall trades during farmer hours only.
        if (marketAction && !Rhythm.MarketOpen(WorldClock.At(current.WorldStartUnixMs, now).Hour))
            return new(false, "The market stall is closed; it trades " + Rhythm.MarketHoursLabel + ".");

        var plot = marketAction ? null : current.Plots[plotIndex];
        string message;
        switch (request.action)
        {
            case "plant":
                if (plot!.Stage != "empty") return new(false, "This plot is not empty.");
                if (current.Seeds < 1) return new(false, "No seeds left. Buy seeds at the market.");
                // mutate only after Copy() invariant
                candidate = current.Copy() with { Seeds = checked(current.Seeds - 1) };
                var sown = Settle(plot, now);
                candidate.Plots[plotIndex] = sown with { Stage = "planted", ReadyAtUnixMs = 0 };
                message = "Seed planted in " + SoilName(sown.Richness) + " soil.";
                break;
            case "water":
                if (plot!.Stage != "planted") return new(false, "Only a planted crop needs water.");
                candidate = current.Copy();
                var grow = Math.Max(1, GrowMilliseconds(growMilliseconds, season) * FarmUpgrades.GrowPercent(current.WellTier) / 100);
                candidate.Plots[plotIndex] = plot with
                {
                    Stage = "watered",
                    ReadyAtUnixMs = checked(now + grow)
                };
                message = "Crop watered. Ready in " +
                          Math.Max(1, (int)Math.Round(grow / 1000.0)) +
                          "s (" + farming.Label + ").";
                break;
            case "harvest":
                if (Stage(plot!, now) != "ready") return new(false, "This crop is not ready.");
                // What the ground gave travels with the crates: the market pays for it, and the
                // bed is poorer for it until it is fed or rested.
                if (current.Harvest + farming.HarvestYield > FarmUpgrades.Capacity(current.BarnTier))
                    return new(false, "The barn is full (" + FarmUpgrades.Capacity(current.BarnTier) + " crates). Sell produce or upgrade the barn.");
                var gave = Richness(plot!, now);
                var quality = CropQuality(gave, season);
                candidate = current.Copy() with
                {
                    Harvest = checked(current.Harvest + farming.HarvestYield),
                    HarvestPoints = checked(current.HarvestPoints + farming.HarvestYield * quality)
                };
                candidate.Plots[plotIndex] = plot! with
                {
                    Stage = "empty",
                    ReadyAtUnixMs = 0,
                    Richness = Math.Max(0, gave - HarvestDrain),
                    RichnessAtUnixMs = now
                };
                message = "Harvest collected: " + farming.HarvestYield + " produce, " + market.Ripeness + ", from " +
                          SoilName(gave) + " soil (" + farming.Label + "), quality " + quality + ". The bed is " +
                          SoilName(Math.Max(0, gave - HarvestDrain)) + " now.";
                break;
            case "tend":
                if (plot!.Stage != "empty") return new(false, "Compost goes into a bare bed.");
                if (current.Harvest < 1) return new(false, "You need a crate of produce to compost.");
                var fed = Settle(plot, now);
                if (fed.Richness >= MaxRichness) return new(false, "This bed is already in the best heart it can be.");
                // One crate of your own produce, of the barn's average quality, goes back into
                // the ground. Spending the average leaves what is left worth the same per crate.
                var spent = HarvestQuality(current);
                candidate = current.Copy() with
                {
                    Harvest = current.Harvest - 1,
                    HarvestPoints = Math.Max(0, current.HarvestPoints - spent)
                };
                var richer = Math.Min(MaxRichness, fed.Richness + CompostRichness);
                candidate.Plots[plotIndex] = fed with { Richness = richer };
                message = "Composted a crate into the bed: soil is " + SoilName(richer) + " (" + richer + "/100).";
                break;
            case "sell":
                if (current.Harvest == 0) return new(false, "There is no harvest to sell.");
                var paid = HarvestValue(current, season);
                var average = HarvestQuality(current);
                candidate = current with
                {
                    Coins = checked(current.Coins + paid),
                    Harvest = 0,
                    HarvestPoints = 0
                };
                message = "Sold " + current.Harvest + " crates of " + SoilName(average) + "-soil produce for " +
                          paid + " coins (" + DemandPercent(season, "crop") + "% of list: " + market.Label +
                          (FarmUpgrades.CharmBonusPercent(current) > 0 ? ", +" + FarmUpgrades.CharmBonusPercent(current) + "% charm" : "") + ").";
                break;
            default:
                if (current.Coins < SeedPrice) return new(false, "Not enough coins for a seed.");
                candidate = current with { Coins = current.Coins - SeedPrice, Seeds = checked(current.Seeds + 1) };
                message = "Seed purchased.";
                break;
        }
        candidate = candidate with { Revision = checked(current.Revision + 1) };
        return new(true, message);
    }

    private static CommandOutcome BuildPlot(FarmData current, FarmAction request, float x, float z, out FarmData candidate)
    {
        candidate = current;
        var gx = MathF.Round(request.plotX / 3f); var gz = MathF.Round(request.plotZ / 3f);
        var px = gx * 3f; var pz = gz * 3f;
        if (MathF.Abs(request.plotX - px) > .01f || MathF.Abs(request.plotZ - pz) > .01f ||
            MathF.Abs(gx) > 9 || gz < -6 || gz > 9 || gx * gx + (gz - .5f) * (gz - .5f) > 100)
            return new(false, "That land is outside your farm expansion area.");
        if (!FarmUpgrades.InsideLand(gx, gz, current.LandTier))
            return new(false, "That land is beyond your property line. Upgrade the property first.");
        if ((current.Decor ?? Array.Empty<DecorData>()).Any(d => MathF.Abs(d.X - px) < .01f && MathF.Abs(d.Z - pz) < .01f))
            return new(false, "A decoration stands there.");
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
