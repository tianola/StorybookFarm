#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// The homestead cottage as something a farm owns and improves. The cottage belongs to the farm,
// so its tier lives on FarmData and its upgrades are paid from the farm's coins, like the barn.
// Every number is here so the home is tuned in one place. A tier changes what the cottage does:
// the home chest holds more, and a night in the cottage bed heals more.
public static class HomeRules
{
    public const string CottageId = "cottage";
    public const string ChestId = "chest:cottage";

    private static readonly string[] Names = { "Bare cottage", "Furnished cottage", "Cosy cottage" };
    private static readonly int[] Cost = { 120, 320 };
    private static readonly float[] ChestKg = { 60f, 100f, 160f };
    private static readonly int[] SleepHealth = { 15, 25, 35 };

    // Cooking at the cottage hearth: a quality bonus on the cook's precision, and at the top
    // level one extra portion per batch. Other hearths (the inn's) never get either.
    private static readonly float[] CookBonus = { 0f, .08f, .16f };
    private static readonly int[] CookPortions = { 0, 0, 1 };

    // A second home that one player owns: the hillside cabin. The deed is bought with the farm's
    // coins at the cabin door and recorded under the buyer's name; only that player can go in,
    // so the cabin chest is theirs alone. Its bed heals a fixed amount and its hearth cooks.
    public const string CabinId = "cabin";
    public const int CabinCost = 400;
    public const int CabinSleepHealing = 25;

    public static string? Owner(FarmData farm, string roomId) =>
        farm.Deeds is not null && farm.Deeds.TryGetValue(roomId, out var owner) && !string.IsNullOrWhiteSpace(owner)
            ? owner : null;

    // Keeps only deeds for rooms that can be deeded, so a hand-edited save cannot own the inn.
    public static Dictionary<string, string> CleanDeeds(Dictionary<string, string>? deeds)
    {
        var clean = new Dictionary<string, string>(StringComparer.Ordinal);
        if (deeds is null) return clean;
        foreach (var pair in deeds)
            if (pair.Key == CabinId && !string.IsNullOrWhiteSpace(pair.Value)) clean[pair.Key] = pair.Value;
        return clean;
    }

    // Null when the player may go through the door, otherwise what to tell them.
    public static string? EntryRefusal(FarmData farm, InteriorDef room, string player)
    {
        if (room.Id != CabinId) return null;
        var owner = Owner(farm, room.Id);
        if (owner is null) return "The cabin is for sale: " + CabinCost + " coins at its door.";
        return owner == player ? null : "The cabin belongs to " + owner + ".";
    }

    public static bool TryBuyCabin(FarmData farm, string player, float x, float z, ref int coins,
        out FarmData updated, out string message)
    {
        updated = farm;
        var room = InteriorCatalog.Find(CabinId)!;
        if (GameWorld.Distance(x, z, room.DoorX, room.DoorZ) > room.DoorRadius)
        {
            message = "Walk up to the cabin door to buy it.";
            return false;
        }
        var owner = Owner(farm, CabinId);
        if (owner is not null)
        {
            message = owner == player ? "The cabin is already yours." : "The cabin belongs to " + owner + ".";
            return false;
        }
        if (coins < CabinCost)
        {
            message = "The cabin costs " + CabinCost + " coins.";
            return false;
        }
        coins -= CabinCost;
        var deeds = CleanDeeds(farm.Deeds);
        deeds[CabinId] = player;
        updated = farm with { Deeds = deeds };
        message = "You bought the cabin for " + CabinCost + " coins. Its chest and bed are yours alone.";
        return true;
    }

    public static int MaxTier => Names.Length - 1;
    public static float CookQuality(int tier) => CookBonus[Math.Clamp(tier, 0, MaxTier)];
    public static int ExtraPortions(int tier) => CookPortions[Math.Clamp(tier, 0, MaxTier)];
    public static string Name(int tier) => Names[Math.Clamp(tier, 0, MaxTier)];
    public static int? NextCost(int tier) => tier < MaxTier ? Cost[Math.Max(0, tier)] : null;
    public static float ChestCapacity(int tier) => ChestKg[Math.Clamp(tier, 0, MaxTier)];
    public static int SleepHealing(int tier) => SleepHealth[Math.Clamp(tier, 0, MaxTier)];

    // The chest never holds less than the tier promises. Saves and upgrades both go through this.
    public static FarmData WithChestCapacity(FarmData farm)
    {
        var containers = farm.Containers ?? new Dictionary<string, ContainerData>(StringComparer.Ordinal);
        if (!containers.TryGetValue(ChestId, out var chest)) return farm;
        var wanted = ChestCapacity(farm.HomeTier);
        if (chest.CapacityKg >= wanted) return farm;
        var next = new Dictionary<string, ContainerData>(containers, StringComparer.Ordinal)
        {
            [ChestId] = chest with { CapacityKg = wanted }
        };
        return farm with { Containers = next };
    }

    // Improving the cottage is done from inside it: the farm pays, the cottage gets better.
    public static CommandOutcome Upgrade(FarmData current, float x, float z, out FarmData candidate)
    {
        candidate = current;
        var room = InteriorCatalog.Find(CottageId)!;
        if (!InteriorCatalog.Inside(room, x, z))
            return new(false, "Step inside the cottage to improve it.");
        var cost = NextCost(current.HomeTier);
        if (cost is null) return new(false, "Your cottage is already as cosy as it gets.");
        if (current.Coins < cost) return new(false, "You need " + cost + " coins to improve the cottage.");
        var upgraded = current.Copy() with
        {
            HomeTier = current.HomeTier + 1,
            Coins = current.Coins - cost.Value,
            Revision = checked(current.Revision + 1)
        };
        candidate = WithChestCapacity(upgraded);
        return new(true, "The cottage is now a " + Name(candidate.HomeTier).ToLowerInvariant() + " for " + cost +
                         " coins: the chest holds " + ChestCapacity(candidate.HomeTier) + " kg and a night's sleep heals " +
                         SleepHealing(candidate.HomeTier) + ".");
    }
}
