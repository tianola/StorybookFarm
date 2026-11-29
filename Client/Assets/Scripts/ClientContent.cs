using System;
using System.Collections.Generic;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Wire shapes for GET /api/content. The server is the catalog: the client renders whatever it
    // sends, which is what makes data-only content packs playable without touching the executable.
    [Serializable]
    public sealed class ContentItem
    {
        public string id;
        public string name;
        public string category;
        public float weight;
        public int value;
    }

    [Serializable]
    public sealed class ContentCostEntry
    {
        public string item;
        public int count;
    }

    [Serializable]
    public sealed class ContentRecipe
    {
        public string id;
        public string name;
        public string output;
        public int count;
        public string station;
        public float difficulty;
        public ContentCostEntry[] cost;
    }

    [Serializable]
    public sealed class ContentPayload
    {
        public string hash;
        public string[] packs;
        public string[] shop;
        public ContentItem[] items;
        public ContentRecipe[] recipes;
    }

    // The resolved catalogs, cached by content hash. Until a payload arrives the client falls back
    // to its built-in list, so a hand-started server still gives a complete shop and recipe book.
    public static class ClientContent
    {
        public const int ShopSlots = 8;

        public static string Hash { get; private set; } = "";
        // Bumped whenever the lists are replaced, so panels can notice without polling a compare.
        public static int Version { get; private set; }
        public static string[] Packs { get; private set; } = new string[0];
        public static bool Loaded { get; private set; }
        public static RecipeView[] Recipes { get; private set; } = ClientCatalog.Recipes;
        public static string[][] Shop { get; private set; } = ClientCatalog.Shop;
        private static Dictionary<string, string> itemNames = new Dictionary<string, string>(StringComparer.Ordinal);

        // What to call an item the player is not carrying, so snapshots can speak in ids.
        public static string ItemName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            return itemNames.TryGetValue(id, out var name) && !string.IsNullOrEmpty(name) ? name : id;
        }

        // Raised on the Unity thread after a payload replaces the lists, so panels that were built
        // from the old data can rebuild their entries.
        public static event Action Changed;

        public static bool Apply(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            ContentPayload payload;
            try { payload = JsonUtility.FromJson<ContentPayload>(json); }
            catch (ArgumentException) { return false; }
            if (payload == null || string.IsNullOrEmpty(payload.hash) ||
                payload.items == null || payload.recipes == null) return false;
            // Cached by hash: a client that already resolved this content set does no work twice.
            if (Loaded && string.Equals(Hash, payload.hash, StringComparison.Ordinal)) return true;

            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in payload.items)
                if (!string.IsNullOrEmpty(item.id)) names[item.id] = item.name;

            var recipes = new List<RecipeView>(payload.recipes.Length);
            foreach (var recipe in payload.recipes)
            {
                if (string.IsNullOrEmpty(recipe.id)) continue;
                recipes.Add(new RecipeView
                {
                    id = recipe.id,
                    name = string.IsNullOrEmpty(recipe.name) ? recipe.id : recipe.name,
                    cost = CostLine(recipe, names),
                    station = string.IsNullOrEmpty(recipe.station) ? "hand" : recipe.station
                });
            }

            var shop = new List<string[]>();
            foreach (var id in payload.shop ?? new string[0])
            {
                if (string.IsNullOrEmpty(id)) continue;
                var name = names.TryGetValue(id, out var label) ? label : id;
                var value = ItemCost(payload, id);
                shop.Add(new[] { id, name, value.ToString() });
            }

            Hash = payload.hash;
            Packs = payload.packs ?? new string[0];
            itemNames = names;
            Recipes = recipes.Count > 0 ? recipes.ToArray() : ClientCatalog.Recipes;
            Shop = shop.Count > 0 ? shop.ToArray() : ClientCatalog.Shop;
            Loaded = true;
            Version++;
            Debug.Log("[StorybookFarm.Content] hash=" + Hash + " recipes=" + Recipes.Length +
                      " shop=" + Shop.Length + " packs=" + (Packs.Length == 0 ? "none" : string.Join(",", Packs)));
            Changed?.Invoke();
            return true;
        }

        // "2 Timber + 3 Stone" from the recipe's own cost pairs, so a mod's recipe reads like the
        // base game's without the client knowing its ids.
        private static string CostLine(ContentRecipe recipe, Dictionary<string, string> names)
        {
            if (recipe.cost == null || recipe.cost.Length == 0) return "free to make";
            var parts = new List<string>(recipe.cost.Length);
            foreach (var entry in recipe.cost)
            {
                if (entry == null || string.IsNullOrEmpty(entry.item)) continue;
                var name = names.TryGetValue(entry.item, out var label) ? label : entry.item;
                parts.Add((entry.count > 1 ? entry.count + " " : "") + name);
            }
            return string.Join(" + ", parts);
        }

        private static int ItemCost(ContentPayload payload, string id)
        {
            foreach (var item in payload.items)
                if (item.id == id) return item.value;
            return 0;
        }
    }
}
