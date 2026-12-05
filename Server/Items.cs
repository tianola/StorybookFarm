#nullable enable
namespace StorybookFarm.Server;

// One definition per item the world can hold. Everything a player carries is one of these ids,
// so the inventory, crafting, shops and loot tables all speak the same vocabulary.
public sealed record ItemDef(
    string Id,
    string Name,
    string Category,
    float Weight,
    int Value,
    float Nutrition = 0,
    float Hydration = 0,
    float Hygiene = 0,
    float Rest = 0,
    int Damage = 0,
    float Armor = 0,
    float ToolPower = 0,
    string? Tool = null,
    int Heal = 0);

public static class ItemCatalog
{
    public const string Fists = "fists";
    public const string None = "none";
    public const float DefaultCapacity = 24f;

    public static ItemDef[] All { get; private set; } =
    {
        // Raw materials
        new("fiber", "Wild fiber", "material", .05f, 1),
        new("wood", "Timber", "material", .6f, 3),
        new("stone", "Stone", "material", .8f, 2),
        new("ironOre", "Iron ore", "material", 1.2f, 7),
        new("crystal", "Cave crystal", "material", .3f, 18),
        new("hide", "Beast hide", "material", .5f, 6),
        new("relic", "Ruined relic", "material", .4f, 40),
        new("ruinKey", "Warden's key", "material", .1f, 0),
        new("emberKey", "Ember key", "material", .1f, 0),
        new("wool", "Soft wool", "material", .2f, 5),
        // Food
        new("crop", "Garden produce", "food", .3f, 8, Nutrition: 15),
        new("berry", "Wild berries", "food", .1f, 2, Nutrition: 8, Hydration: 4),
        new("mushroom", "Cave mushroom", "food", .15f, 3, Nutrition: 10),
        new("fish", "Fresh fish", "food", .5f, 6, Nutrition: 12),
        new("bread", "Baked bread", "food", .2f, 10, Nutrition: 45),
        new("stew", "Hearth stew", "food", .4f, 18, Nutrition: 70, Hydration: 15),
        new("grilledFish", "Grilled fish", "food", .4f, 12, Nutrition: 40),
        new("tea", "Herbal tea", "food", .3f, 6, Hydration: 35),
        new("egg", "Fresh egg", "food", .1f, 4, Nutrition: 12),
        new("honey", "Wild honey", "food", .2f, 9, Nutrition: 18, Hydration: 6),
        new("omelette", "Field omelette", "food", .3f, 16, Nutrition: 55),
        // Tools and weapons
        new("axe", "Wood axe", "tool", 1.5f, 25, ToolPower: 1, Tool: "tree"),
        new("pickaxe", "Iron pickaxe", "tool", 1.8f, 28, ToolPower: 1, Tool: "ore"),
        new("rod", "Fishing rod", "tool", .8f, 18, ToolPower: 1, Tool: "fish"),
        new("hoe", "Garden hoe", "tool", 1.4f, 22, ToolPower: 1, Tool: "farm"),
        new("sword", "Longsword", "weapon", 2f, 45, Damage: 12),
        new("greatsword", "Greatsword", "weapon", 4f, 90, Damage: 24),
        new("bow", "Hunting bow", "weapon", 1.2f, 60, Damage: 14),
        new("leatherVest", "Explorer vest", "armor", 3f, 55, Armor: .18f),
        new("woolCoat", "Woollen coat", "armor", 2.2f, 48, Armor: .1f),
        new("plateArmor", "Knight plate", "armor", 9f, 160, Armor: .45f),
        new("shield", "Heraldic shield", "armor", 3.5f, 80, Armor: .12f),
        // Medical
        new("bandage", "Linen bandage", "medical", .1f, 5, Heal: 20),
        new("splint", "Wooden splint", "medical", .3f, 8, Heal: 30),
        new("antibiotic", "Herbal antibiotic", "medical", .1f, 12, Heal: 25),
        // Vehicle parts
        new("engine", "Rebuilt engine", "part", 6f, 70),
        new("tires", "All-terrain tires", "part", 4f, 35)
    };

    private static readonly Dictionary<string, ItemDef> Index =
        All.ToDictionary(item => item.Id, StringComparer.Ordinal);

    // Content packs extend the catalog once at boot. The array is replaced rather than resized so
    // any code holding a snapshot of All keeps working and no reader sees a half-written entry.
    internal static bool Register(ItemDef def)
    {
        if (Index.ContainsKey(def.Id)) return false;
        var grown = new ItemDef[All.Length + 1];
        All.CopyTo(grown, 0);
        grown[All.Length] = def;
        All = grown;
        Index[def.Id] = def;
        return true;
    }

    public static ItemDef Get(string id) =>
        Index.TryGetValue(id ?? string.Empty, out var item)
            ? item
            : new ItemDef(id ?? "?", id ?? "?", "material", .1f, 1);

    public static bool Exists(string id) => Index.ContainsKey(id ?? string.Empty);

    public static bool IsFood(string id) => Get(id).Category == "food";
    public static bool IsTool(string id) => Get(id).Category == "tool";
    public static bool IsWeapon(string id) => Get(id).Category == "weapon";
    public static bool IsArmor(string id) => Get(id).Category == "armor";
    public static bool IsMedical(string id) => Get(id).Category == "medical";
    public static bool IsSellable(string id) => Get(id).Value > 0 && Get(id).Category != "vehicle";

    // M4: what the market stall stocks is data, not client code. The shelf travels to the client
    // on /api/content, so the shop is built from the same ids the server actually sells.
    public static class ShopCatalog
    {
        public static readonly string[] All =
        {
            "axe", "pickaxe", "rod", "hoe", "bread", "bandage", "tea", "stew"
        };

        // The shelf never lists a good nobody can define: an unknown id is dropped at boot.
        public static string[] Stocked() => All.Where(Index.ContainsKey).ToArray();
    }
}

public static class Inventory
{
    public static int Count(Dictionary<string, int> items, string id) =>
        items.TryGetValue(id, out var count) ? count : 0;

    public static float Weight(Dictionary<string, int> items)
    {
        var total = 0f;
        foreach (var pair in items) total += ItemCatalog.Get(pair.Key).Weight * pair.Value;
        return total;
    }

    public static Dictionary<string, int> Add(Dictionary<string, int> items, string id, int amount)
    {
        var copy = new Dictionary<string, int>(items, StringComparer.Ordinal);
        var next = Count(copy, id) + amount;
        if (next <= 0) copy.Remove(id);
        else copy[id] = next;
        return copy;
    }

    public static bool Has(Dictionary<string, int> items, string id, int amount = 1) =>
        Count(items, id) >= amount;

    public static bool HasAll(Dictionary<string, int> items, IReadOnlyDictionary<string, int> cost)
    {
        foreach (var pair in cost) if (!Has(items, pair.Key, pair.Value)) return false;
        return true;
    }

    public static Dictionary<string, int> Take(Dictionary<string, int> items, IReadOnlyDictionary<string, int> cost)
    {
        var copy = new Dictionary<string, int>(items, StringComparer.Ordinal);
        foreach (var pair in cost)
        {
            var next = Count(copy, pair.Key) - pair.Value;
            if (next <= 0) copy.Remove(pair.Key);
            else copy[pair.Key] = next;
        }
        return copy;
    }

    // The equipped tool is the one that gates gathering: a tree needs an axe in hand.
    public static bool HasTool(Dictionary<string, int> items, string toolKind)
    {
        foreach (var pair in items)
        {
            if (pair.Value <= 0) continue;
            var def = ItemCatalog.Get(pair.Key);
            if (def.Tool == toolKind || (toolKind == "rock" && def.Tool == "ore")) return true;
        }
        return false;
    }

    public static string? BestTool(Dictionary<string, int> items, string toolKind)
    {
        string? best = null;
        var power = 0f;
        foreach (var pair in items)
        {
            if (pair.Value <= 0) continue;
            var def = ItemCatalog.Get(pair.Key);
            if (def.Tool != toolKind) continue;
            if (def.ToolPower > power) { power = def.ToolPower; best = def.Id; }
        }
        return best;
    }

    public static string? BestWeapon(Dictionary<string, int> items)
    {
        string? best = null;
        var damage = 0;
        foreach (var pair in items)
        {
            if (pair.Value <= 0) continue;
            var def = ItemCatalog.Get(pair.Key);
            if (def.Damage > damage) { damage = def.Damage; best = def.Id; }
        }
        return best;
    }
}

// Quality is the payoff of the manual crafting minigame: the client reports how close the
// player's strike landed to the sweet spot and the server turns that into a grade.
public static class Quality
{
    public const string Poor = "poor";
    public const string Common = "common";
    public const string Rare = "rare";
    public const string Masterwork = "masterwork";

    public static string Tier(float precision) =>
        precision >= .92f ? Masterwork : precision >= .74f ? Rare : precision >= .45f ? Common : Poor;

    public static float Multiplier(string tier) => tier switch
    {
        Masterwork => 1.6f,
        Rare => 1.28f,
        Common => 1f,
        _ => .7f
    };

    public static string Label(string tier) => tier switch
    {
        Masterwork => "Masterwork",
        Rare => "Rare",
        Common => "Common",
        _ => "Poor"
    };
}

public sealed record RecipeDef(
    string Id,
    string Name,
    string Output,
    int OutputCount,
    string Station,
    float Difficulty,
    IReadOnlyDictionary<string, int> Cost);

public static class RecipeCatalog
{
    public static RecipeDef[] All { get; private set; } =
    {
        Recipe("axe", "Wood axe", "axe", 1, "hand", .25f, ("wood", 2), ("stone", 3)),
        Recipe("pickaxe", "Iron pickaxe", "pickaxe", 1, "hand", .35f, ("wood", 2), ("stone", 4)),
        Recipe("rod", "Fishing rod", "rod", 1, "hand", .3f, ("wood", 2), ("fiber", 2)),
        Recipe("hoe", "Garden hoe", "hoe", 1, "workbench", .4f, ("wood", 3), ("ironOre", 1)),
        Recipe("bow", "Hunting bow", "bow", 1, "workbench", .5f, ("wood", 4), ("fiber", 4)),
        Recipe("shield", "Heraldic shield", "shield", 1, "workbench", .55f, ("wood", 4), ("ironOre", 2)),
        Recipe("leatherVest", "Explorer vest", "leatherVest", 1, "workbench", .5f, ("hide", 3), ("fiber", 3)),
        Recipe("tires", "All-terrain tires", "tires", 1, "workbench", .6f, ("hide", 3), ("ironOre", 1)),
        Recipe("sword", "Longsword", "sword", 1, "forge", .6f, ("ironOre", 3), ("wood", 1)),
        Recipe("greatsword", "Greatsword", "greatsword", 1, "forge", .78f, ("ironOre", 6), ("hide", 1)),
        Recipe("plateArmor", "Knight plate", "plateArmor", 1, "forge", .85f, ("ironOre", 7), ("hide", 2)),
        Recipe("engine", "Rebuilt engine", "engine", 1, "forge", .8f, ("ironOre", 5), ("crystal", 2)),
        Recipe("bandage", "Linen bandages", "bandage", 2, "hand", .2f, ("fiber", 3)),
        Recipe("splint", "Wooden splint", "splint", 1, "hand", .25f, ("wood", 2), ("fiber", 1)),
        Recipe("antibiotic", "Herbal antibiotic", "antibiotic", 1, "workbench", .45f, ("mushroom", 3), ("crystal", 1)),
        Recipe("bread", "Baked bread", "bread", 1, "hearth", .2f, ("crop", 2)),
        Recipe("stew", "Hearth stew", "stew", 1, "hearth", .45f, ("crop", 2), ("mushroom", 1), ("fish", 1)),
        Recipe("grilledFish", "Grilled fish", "grilledFish", 1, "hearth", .2f, ("fish", 1), ("wood", 1)),
        Recipe("tea", "Herbal tea", "tea", 1, "hearth", .2f, ("berry", 3)),
        Recipe("omelette", "Field omelette", "omelette", 1, "hearth", .3f, ("egg", 2), ("mushroom", 1)),
        Recipe("woolCoat", "Woollen coat", "woolCoat", 1, "workbench", .5f, ("wool", 4), ("fiber", 2))
    };

    private static readonly Dictionary<string, RecipeDef> Index =
        All.ToDictionary(recipe => recipe.Id, StringComparer.Ordinal);

    internal static bool Register(RecipeDef def)
    {
        if (Index.ContainsKey(def.Id)) return false;
        var grown = new RecipeDef[All.Length + 1];
        All.CopyTo(grown, 0);
        grown[All.Length] = def;
        All = grown;
        Index[def.Id] = def;
        return true;
    }

    public static RecipeDef? Find(string? id) =>
        id is not null && Index.TryGetValue(id, out var recipe) ? recipe : null;

    private static RecipeDef Recipe(string id, string name, string output, int count, string station,
        float difficulty, params (string Item, int Count)[] cost) =>
        new(id, name, output, count, station, difficulty,
            cost.ToDictionary(entry => entry.Item, entry => entry.Count, StringComparer.Ordinal));
}
