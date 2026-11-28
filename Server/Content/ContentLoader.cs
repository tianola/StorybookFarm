#nullable enable
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace StorybookFarm.Server;

// A bad pack must never half-load a world, so every problem is reported as one readable exception
// and startup is refused instead. Content is data only: no code, no assemblies, no scripts.
public sealed class ContentException : Exception
{
    public ContentException(string message) : base(message) { }
}

public sealed record ContentManifest(string Hash, string[] Packs, int Items, int Recipes);

// Data-only content packs (plan §7): one folder per pack under Mods/ with mod.json plus optional
// items.json and recipes.json. The server is the only loader; clients receive the resolved
// catalogs and the manifest hash.
public static class ContentLoader
{
    public const int MaxPacks = 16;
    public const int MaxEntriesPerPack = 200;
    private static readonly string[] Categories =
        { "material", "food", "tool", "weapon", "armor", "medical", "part", "vehicle" };
    private static readonly string[] Stations = { "hand", "workbench", "forge" };
    // Catalog ids are camelCase (leatherVest, ironOre), so packs may use the same shape.
    private static readonly Regex IdPattern = new("^[A-Za-z][A-Za-z0-9_.-]{1,48}$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static ContentManifest Current { get; private set; } =
        new(HashOf(), Array.Empty<string>(), ItemCatalog.All.Length, RecipeCatalog.All.Length);

    // Loads, validates and registers. Throws ContentException for any problem; a throw leaves the
    // catalogs untouched because registration only starts after every pack has validated.
    public static ContentManifest Load(string modsPath)
    {
        var (packs, items, recipes) = ReadPacks(modsPath);
        foreach (var item in items)
            if (!ItemCatalog.Register(item))
                throw new ContentException("Item '" + item.Id + "' was registered twice.");
        foreach (var recipe in recipes)
            if (!RecipeCatalog.Register(recipe))
                throw new ContentException("Recipe '" + recipe.Id + "' was registered twice.");
        Current = new ContentManifest(HashOf(), packs, ItemCatalog.All.Length, RecipeCatalog.All.Length);
        return Current;
    }

    // Validation without touching the catalogs, used by tests and by tooling that only wants to
    // know whether a pack folder is acceptable.
    public static ContentManifest Validate(string modsPath)
    {
        var (packs, _, _) = ReadPacks(modsPath);
        return new ContentManifest(HashOf(), packs, ItemCatalog.All.Length, RecipeCatalog.All.Length);
    }

    // Order-independent identity of the resolved content: adding, removing or renaming a
    // definition changes the hash, so a mismatched client can be refused at join.
    public static string HashOf()
    {
        var text = new StringBuilder();
        foreach (var item in ItemCatalog.All.OrderBy(item => item.Id, StringComparer.Ordinal))
            text.Append("item:").Append(item.Id).Append('\n');
        foreach (var recipe in RecipeCatalog.All.OrderBy(recipe => recipe.Id, StringComparer.Ordinal))
            text.Append("recipe:").Append(recipe.Id).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))
            .Substring(0, 16).ToLowerInvariant();
    }

    private static (string[] Packs, List<ItemDef> Items, List<RecipeDef> Recipes) ReadPacks(string modsPath)
    {
        var items = new List<ItemDef>();
        var recipes = new List<RecipeDef>();
        if (string.IsNullOrWhiteSpace(modsPath) || !Directory.Exists(modsPath))
            return (Array.Empty<string>(), items, recipes);

        var folders = Directory.GetDirectories(modsPath).OrderBy(path => path, StringComparer.Ordinal).ToArray();
        if (folders.Length > MaxPacks)
            throw new ContentException("At most " + MaxPacks + " content packs are supported.");

        var packs = new List<string>();
        var itemIds = new HashSet<string>(ItemCatalog.All.Select(item => item.Id), StringComparer.Ordinal);
        var recipeIds = new HashSet<string>(RecipeCatalog.All.Select(recipe => recipe.Id), StringComparer.Ordinal);
        var pendingRecipes = new List<(string Pack, RecipeJson Json)>();

        foreach (var folder in folders)
        {
            var folderName = Path.GetFileName(folder);
            var mod = ReadOrThrow<ModFile>(Path.Combine(folder, "mod.json"), folderName, "mod.json");
            if (string.IsNullOrWhiteSpace(mod.Id) || !IdPattern.IsMatch(mod.Id))
                throw new ContentException("Pack '" + folderName + "': id must be letters, digits, dot, dash or underscore, starting with a letter.");
            if (packs.Contains(mod.Id, StringComparer.Ordinal))
                throw new ContentException("Pack '" + folderName + "': duplicate pack id '" + mod.Id + "'.");
            if (string.IsNullOrWhiteSpace(mod.GameVersion))
                throw new ContentException("Pack '" + folderName + "': gameVersion is required so the pack can refuse an incompatible build.");
            packs.Add(mod.Id);

            var itemFile = Path.Combine(folder, "items.json");
            if (File.Exists(itemFile))
            {
                var entries = ReadOrThrow<ItemJson[]>(itemFile, folderName, "items.json");
                if (entries.Length > MaxEntriesPerPack)
                    throw new ContentException("Pack '" + folderName + "': at most " + MaxEntriesPerPack + " items per pack.");
                foreach (var entry in entries)
                {
                    var item = ToItem(entry, folderName);
                    if (!itemIds.Add(item.Id))
                        throw new ContentException("Pack '" + folderName + "': item id '" + item.Id + "' already exists.");
                    items.Add(item);
                }
            }

            var recipeFile = Path.Combine(folder, "recipes.json");
            if (File.Exists(recipeFile))
            {
                var entries = ReadOrThrow<RecipeJson[]>(recipeFile, folderName, "recipes.json");
                if (entries.Length > MaxEntriesPerPack)
                    throw new ContentException("Pack '" + folderName + "': at most " + MaxEntriesPerPack + " recipes per pack.");
                foreach (var entry in entries)
                {
                    if (entry.Id is null || !IdPattern.IsMatch(entry.Id))
                        throw new ContentException("Pack '" + folderName + "': recipe id must be letters, digits, dot, dash or underscore, starting with a letter.");
                    if (!recipeIds.Add(entry.Id))
                        throw new ContentException("Pack '" + folderName + "': recipe id '" + entry.Id + "' already exists.");
                    pendingRecipes.Add((folderName, entry));
                }
            }
        }

        // Recipes resolve after every pack's items are known, so a pack may use its own items and
        // ones from a pack that sorts after it.
        foreach (var (pack, entry) in pendingRecipes)
        {
            var station = entry.Station ?? "hand";
            if (!Stations.Contains(station, StringComparer.Ordinal))
                throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' uses unknown station '" + station + "'.");
            if (string.IsNullOrWhiteSpace(entry.Name))
                throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' needs a name.");
            if (entry.Output is null || !itemIds.Contains(entry.Output))
                throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' outputs unknown item '" + entry.Output + "'.");
            var count = entry.OutputCount <= 0 ? 1 : entry.OutputCount;
            if (count > 20)
                throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' produces too many at once.");
            if (entry.Difficulty < 0 || entry.Difficulty > 1)
                throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' difficulty must be between 0 and 1.");
            if (entry.Cost is null || entry.Cost.Count == 0)
                throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' needs a cost.");
            var cost = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in entry.Cost)
            {
                if (!itemIds.Contains(pair.Key))
                    throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' costs unknown item '" + pair.Key + "'.");
                if (pair.Value <= 0 || pair.Value > 999)
                    throw new ContentException("Pack '" + pack + "': recipe '" + entry.Id + "' has an invalid count for '" + pair.Key + "'.");
                cost[pair.Key] = pair.Value;
            }
            recipes.Add(new RecipeDef(entry.Id!, entry.Name!, entry.Output!, count, station, entry.Difficulty, cost));
        }
        return (packs.ToArray(), items, recipes);
    }

    private static ItemDef ToItem(ItemJson entry, string pack)
    {
        if (entry.Id is null || !IdPattern.IsMatch(entry.Id))
            throw new ContentException("Pack '" + pack + "': item id must be letters, digits, dot, dash or underscore, starting with a letter.");
        if (string.IsNullOrWhiteSpace(entry.Name))
            throw new ContentException("Pack '" + pack + "': item '" + entry.Id + "' needs a name.");
        if (entry.Category is null || !Categories.Contains(entry.Category, StringComparer.Ordinal))
            throw new ContentException("Pack '" + pack + "': item '" + entry.Id + "' has unknown category '" + entry.Category + "'.");
        if (!float.IsFinite(entry.Weight) || entry.Weight < 0 || entry.Weight > 50)
            throw new ContentException("Pack '" + pack + "': item '" + entry.Id + "' weight must be between 0 and 50 kg.");
        if (entry.Value < 0 || entry.Value > 100_000)
            throw new ContentException("Pack '" + pack + "': item '" + entry.Id + "' value is out of range.");
        if (entry.Heal < 0 || entry.Heal > 100 || entry.Damage < 0 || entry.Damage > 200 ||
            entry.Armor < 0 || entry.Armor > .9f || entry.ToolPower < 0 || entry.ToolPower > 5)
            throw new ContentException("Pack '" + pack + "': item '" + entry.Id + "' has a stat outside the supported range.");
        return new ItemDef(entry.Id, entry.Name!, entry.Category, entry.Weight, entry.Value,
            entry.Nutrition, entry.Hydration, entry.Hygiene, entry.Rest,
            entry.Damage, entry.Armor, entry.ToolPower, entry.Tool, entry.Heal);
    }

    private static T ReadOrThrow<T>(string path, string pack, string file) where T : class
    {
        if (!File.Exists(path))
            throw new ContentException("Pack '" + pack + "': " + file + " is missing.");
        try
        {
            var parsed = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json);
            return parsed ?? throw new ContentException("Pack '" + pack + "': " + file + " is empty.");
        }
        catch (JsonException error)
        {
            throw new ContentException("Pack '" + pack + "': " + file + " is not valid: " + error.Message);
        }
    }

    private sealed class ModFile
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Version { get; set; }
        public string? Author { get; set; }
        public string? GameVersion { get; set; }
        public string[]? LoadAfter { get; set; }
    }

    private sealed class ItemJson
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Category { get; set; }
        public float Weight { get; set; }
        public int Value { get; set; }
        public float Nutrition { get; set; }
        public float Hydration { get; set; }
        public float Hygiene { get; set; }
        public float Rest { get; set; }
        public int Damage { get; set; }
        public float Armor { get; set; }
        public float ToolPower { get; set; }
        public string? Tool { get; set; }
        public int Heal { get; set; }
    }

    private sealed class RecipeJson
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Output { get; set; }
        public int OutputCount { get; set; } = 1;
        public string? Station { get; set; }
        public float Difficulty { get; set; }
        public Dictionary<string, int>? Cost { get; set; }
    }
}
