#nullable enable
using System.Text.Json.Serialization;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

public sealed record DecorData
{
    [JsonRequired] public int Id { get; init; }
    [JsonRequired] public string Kind { get; init; } = string.Empty;
    public float X { get; init; }
    public float Z { get; init; }
}

public readonly record struct DecorDef(string Kind, int Cost, int Charm, int LandTier, string Label);

// Property boundary, barn and well upgrades, and decorations. Every number lives here so the
// economy is tuned in one place. The land tier bounds how far beds and decor may go, the barn
// tier caps stored crates, the well tier shortens growth, and decor unlocks with the land.
public static class FarmUpgrades
{
    public const int MaxDecor = 24;
    // Grid-cell radius of the owned land per tier (cells are 3 world units). Tier 3 is the full
    // 10-cell expansion area that ValidPlotLayout has always allowed.
    private static readonly int[] LandRadius = { 4, 6, 8, 10 };
    private static readonly int[] LandCost = { 80, 200, 450 };
    private static readonly int[] BarnCapacity = { 60, 120, 240, 480 };
    private static readonly int[] BarnCost = { 50, 150, 400 };
    private static readonly int[] WellPercent = { 100, 90, 80 };
    private static readonly int[] WellCost = { 60, 180 };

    public static readonly DecorDef[] Decor =
    {
        new("hedge", 15, 1, 0, "Hedge"),
        new("lantern", 30, 2, 0, "Lantern"),
        new("flowerbed", 45, 3, 1, "Flower bed"),
        new("scarecrow", 80, 5, 1, "Scarecrow"),
        new("bench", 120, 6, 2, "Garden bench"),
        new("fountain", 300, 15, 3, "Fountain")
    };

    public static int MaxLandTier => LandRadius.Length - 1;
    public static int MaxBarnTier => BarnCapacity.Length - 1;
    public static int MaxWellTier => WellPercent.Length - 1;
    public static int Radius(int tier) => LandRadius[Math.Clamp(tier, 0, MaxLandTier)];
    public static int Capacity(int tier) => BarnCapacity[Math.Clamp(tier, 0, MaxBarnTier)];
    public static int GrowPercent(int tier) => WellPercent[Math.Clamp(tier, 0, MaxWellTier)];
    public static int? NextLandCost(int tier) => tier < MaxLandTier ? LandCost[tier] : null;
    public static int? NextBarnCost(int tier) => tier < MaxBarnTier ? BarnCost[tier] : null;
    public static int? NextWellCost(int tier) => tier < MaxWellTier ? WellCost[tier] : null;
    public static DecorDef? Find(string? kind) => Decor.Cast<DecorDef?>().FirstOrDefault(d => d!.Value.Kind == kind);
    public static int Charm(FarmData farm) =>
        (farm.Decor ?? Array.Empty<DecorData>()).Sum(d => Find(d.Kind)?.Charm ?? 0);

    // A handsome farm sells its crates a little dearer: one percent per CharmPerPercent charm, never
    // more than MaxCharmBonusPercent. A fountain alone is worth 3 %; the cap is reached at charm 40.
    public const int CharmPerPercent = 4;
    public const int MaxCharmBonusPercent = 10;
    public static int CharmBonusPercent(FarmData farm) =>
        Math.Min(MaxCharmBonusPercent, Charm(farm) / CharmPerPercent);

    public static bool InsideLand(float gx, float gz, int tier)
    {
        var r = Radius(tier);
        return gx * gx + (gz - .5f) * (gz - .5f) <= r * r;
    }

    // The smallest land tier whose boundary holds every bed and decoration already placed.
    public static int TierCovering(PlotData[] plots, DecorData[]? decor)
    {
        for (var tier = 0; tier <= MaxLandTier; tier++)
        {
            bool Fits(float x, float z) => InsideLand(MathF.Round(x / 3f), MathF.Round(z / 3f), tier);
            if (plots.All(p => Fits(p.X, p.Z)) && (decor ?? Array.Empty<DecorData>()).All(d => Fits(d.X, d.Z)))
                return tier;
        }
        return MaxLandTier;
    }

    public static bool ValidState(FarmData farm)
    {
        var decor = farm.Decor ?? Array.Empty<DecorData>();
        if (farm.LandTier < 0 || farm.LandTier > MaxLandTier || farm.BarnTier < 0 || farm.BarnTier > MaxBarnTier ||
            farm.WellTier < 0 || farm.WellTier > MaxWellTier || decor.Length > MaxDecor) return false;
        var ids = new HashSet<int>(); var cells = new HashSet<(int, int)>();
        foreach (var d in decor)
        {
            if (d is null || Find(d.Kind) is null || !ids.Add(d.Id) || !float.IsFinite(d.X) || !float.IsFinite(d.Z)) return false;
            var gx = MathF.Round(d.X / 3f); var gz = MathF.Round(d.Z / 3f);
            if (MathF.Abs(d.X - gx * 3f) > .01f || MathF.Abs(d.Z - gz * 3f) > .01f ||
                !InsideLand(gx, gz, farm.LandTier) || !cells.Add(((int)gx, (int)gz)) ||
                farm.Plots.Any(p => MathF.Abs(p.X - d.X) < .01f && MathF.Abs(p.Z - d.Z) < .01f)) return false;
        }
        return farm.Plots.All(p => InsideLand(MathF.Round(p.X / 3f), MathF.Round(p.Z / 3f), farm.LandTier));
    }

    public static string? Validate(FarmAction request) => request.action switch
    {
        "upgrade" when request.item is not ("land" or "barn" or "well") => "Choose land, barn or well to upgrade.",
        "placeDecor" when !float.IsFinite(request.plotX) || !float.IsFinite(request.plotZ) => "Decor placement must use finite coordinates.",
        "placeDecor" when Find(request.item) is null => "Unknown decoration.",
        _ => null
    };

    public static CommandOutcome Apply(FarmData current, FarmAction request, float x, float z, out FarmData candidate)
    {
        candidate = current;
        switch (request.action)
        {
            case "upgrade":
            {
                var (tier, max, cost, name) = request.item switch
                {
                    "land" => (current.LandTier, MaxLandTier, NextLandCost(current.LandTier), "property"),
                    "barn" => (current.BarnTier, MaxBarnTier, NextBarnCost(current.BarnTier), "barn"),
                    _ => (current.WellTier, MaxWellTier, NextWellCost(current.WellTier), "well")
                };
                if (cost is null) return new(false, "Your " + name + " is already at its best.");
                if (current.Coins < cost) return new(false, "You need " + cost + " coins to upgrade the " + name + ".");
                candidate = request.item switch
                {
                    "land" => current.Copy() with { LandTier = tier + 1 },
                    "barn" => current.Copy() with { BarnTier = tier + 1 },
                    _ => current.Copy() with { WellTier = tier + 1 }
                };
                candidate = candidate with { Coins = current.Coins - cost.Value, Revision = checked(current.Revision + 1) };
                var detail = request.item switch
                {
                    "land" => "boundary now " + Radius(tier + 1) * 3 + " m",
                    "barn" => "holds " + Capacity(tier + 1) + " crates",
                    _ => "crops grow in " + GrowPercent(tier + 1) + "% of the time"
                };
                return new(true, "Upgraded the " + name + " for " + cost + " coins: " + detail + ".");
            }
            case "placeDecor":
            {
                var def = Find(request.item)!.Value;
                var gx = MathF.Round(request.plotX / 3f); var gz = MathF.Round(request.plotZ / 3f);
                var px = gx * 3f; var pz = gz * 3f;
                var decor = current.Decor ?? Array.Empty<DecorData>();
                if (MathF.Abs(request.plotX - px) > .01f || MathF.Abs(request.plotZ - pz) > .01f || !InsideLand(gx, gz, current.LandTier))
                    return new(false, "That spot is outside your property.");
                if (def.LandTier > current.LandTier) return new(false, def.Label + " needs a larger property.");
                if (MathF.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) > 3f) return new(false, "Walk closer to the placement marker.");
                if (MathF.Sqrt((px + 7f) * (px + 7f) + (pz - 6f) * (pz - 6f)) < 5.2f ||
                    MathF.Sqrt((px - 6f) * (px - 6f) + (pz + 3f) * (pz + 3f)) < 4f)
                    return new(false, "That spot needs to stay clear for the cottage or market.");
                if (current.Plots.Any(p => MathF.Abs(p.X - px) < .01f && MathF.Abs(p.Z - pz) < .01f) ||
                    decor.Any(d => MathF.Abs(d.X - px) < .01f && MathF.Abs(d.Z - pz) < .01f))
                    return new(false, "Something already stands there.");
                if (decor.Length >= MaxDecor) return new(false, "The garden has no room for more decorations.");
                if (current.Coins < def.Cost) return new(false, "You need " + def.Cost + " coins for the " + def.Label.ToLowerInvariant() + ".");
                var id = decor.Length == 0 ? 0 : checked(decor.Max(d => d.Id) + 1);
                candidate = current.Copy() with
                {
                    Coins = current.Coins - def.Cost,
                    Decor = decor.Append(new DecorData { Id = id, Kind = def.Kind, X = px, Z = pz }).ToArray(),
                    Revision = checked(current.Revision + 1)
                };
                return new(true, def.Label + " placed for " + def.Cost + " coins. Charm " + Charm(candidate) + ".");
            }
            default: // removeDecor: refunds half the price, rounded down
            {
                var decor = current.Decor ?? Array.Empty<DecorData>();
                var found = decor.FirstOrDefault(d => d.Id == request.plotId);
                if (found is null) return new(false, "That decoration is not there.");
                var refund = (Find(found.Kind)?.Cost ?? 0) / 2;
                candidate = current.Copy() with
                {
                    Coins = checked(current.Coins + refund),
                    Decor = decor.Where(d => d.Id != found.Id).ToArray(),
                    Revision = checked(current.Revision + 1)
                };
                return new(true, "Decoration removed; " + refund + " coins returned.");
            }
        }
    }
}
