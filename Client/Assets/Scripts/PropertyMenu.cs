using System;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // One line of the property screen: an upgrade the farm can buy, already worded and priced
    // from the snapshot, so the panel only has to draw it.
    public readonly struct PropertyRow
    {
        public readonly string Item;     // "land", "barn" or "well": what the server's upgrade action takes
        public readonly string Label;
        public readonly string Detail;
        public readonly int Cost;        // -1 once the upgrade is at its best
        public readonly bool Enabled;

        public PropertyRow(string item, string label, string detail, int cost, bool enabled)
        {
            Item = item; Label = label; Detail = detail; Cost = cost; Enabled = enabled;
        }

        public string ButtonText => Cost < 0 ? Label + "  ·  best" : Label + "  ·  " + Cost + "c";
    }

    public readonly struct DecorRow
    {
        public readonly string Kind;
        public readonly string Label;
        public readonly int Cost;
        public readonly int Charm;
        public readonly int LandTier;
        public readonly bool Enabled;
        public readonly string Why;      // empty when Enabled

        public DecorRow(string kind, string label, int cost, int charm, int landTier, bool enabled, string why)
        {
            Kind = kind; Label = label; Cost = cost; Charm = charm; LandTier = landTier; Enabled = enabled; Why = why;
        }

        public string ButtonText => Label + "  ·  " + Cost + "c  ·  charm " + Charm;
    }

    // What the property screen offers and how a tap becomes a server action. Every price and tier
    // comes from the snapshot; only the decoration shelf is listed here, because the server does not
    // send its catalogue. It mirrors FarmUpgrades.Decor, and PropertyMenuTests pins the same numbers
    // as FarmUpgradeTests.Decoration_shelf_matches_the_client_menu does on the server side.
    public static class PropertyMenu
    {
        public const float PlaceReach = 3f;
        public const int MaxDecor = 24;

        private static readonly (string Kind, string Label, int Cost, int Charm, int LandTier)[] Shelf =
        {
            ("hedge", "Hedge", 15, 1, 0),
            ("lantern", "Lantern", 30, 2, 0),
            ("flowerbed", "Flower bed", 45, 3, 1),
            ("scarecrow", "Scarecrow", 80, 5, 1),
            ("bench", "Garden bench", 120, 6, 2),
            ("fountain", "Fountain", 300, 15, 3)
        };

        public static int ShelfCount => Shelf.Length;

        public static string ShelfSignature()
        {
            var parts = new string[Shelf.Length];
            for (int i = 0; i < Shelf.Length; i++)
            {
                var d = Shelf[i];
                parts[i] = d.Kind + ":" + d.Cost + ":" + d.Charm + ":" + d.LandTier;
            }
            return string.Join(",", parts);
        }

        public static PropertyRow[] Upgrades(PropertySnapshot property, int coins)
        {
            if (property == null) return Array.Empty<PropertyRow>();
            return new[]
            {
                Row("land", "Land", "Boundary " + Mathf.RoundToInt(property.landRadius) + " m, tier " + property.landTier,
                    property.nextLandCost, coins),
                Row("barn", "Barn", "Holds " + property.barnCapacity + " crates, tier " + property.barnTier,
                    property.nextBarnCost, coins),
                Row("well", "Well", "Crops grow in " + property.growPercent + "% of the time, tier " + property.wellTier,
                    property.nextWellCost, coins)
            };
        }

        private static PropertyRow Row(string item, string label, string detail, int cost, int coins) =>
            new PropertyRow(item, label, detail, cost, cost >= 0 && coins >= cost);

        public static DecorRow[] DecorShelf(PropertySnapshot property, int coins)
        {
            var rows = new DecorRow[Shelf.Length];
            var placed = property?.decor?.Length ?? 0;
            var tier = property?.landTier ?? 0;
            for (int i = 0; i < Shelf.Length; i++)
            {
                var d = Shelf[i];
                string why = "";
                if (property == null) why = "Not connected.";
                else if (d.LandTier > tier) why = "Needs land tier " + d.LandTier + ".";
                else if (placed >= MaxDecor) why = "The garden is full.";
                else if (coins < d.Cost) why = "Needs " + d.Cost + " coins.";
                rows[i] = new DecorRow(d.Kind, d.Label, d.Cost, d.Charm, d.LandTier, why.Length == 0, why);
            }
            return rows;
        }

        // The decoration standing nearest to a point, within reach; null when none is close enough.
        public static DecorSnapshot NearestDecor(PropertySnapshot property, Vector2 position, float reach = PlaceReach)
        {
            DecorSnapshot best = null;
            var bestSqr = reach * reach;
            if (property?.decor == null) return null;
            foreach (var d in property.decor)
            {
                var dx = d.x - position.x; var dz = d.z - position.y;
                var sqr = dx * dx + dz * dz;
                if (sqr <= bestSqr) { best = d; bestSqr = sqr; }
            }
            return best;
        }

        public static string Summary(PropertySnapshot property, int coins) =>
            property == null ? "Connect to the valley to manage your property."
            : coins + " coins  ·  " + (property.decor?.Length ?? 0) + " decorations  ·  charm " + property.charm +
              (property.charmBonusPercent > 0 ? " (+" + property.charmBonusPercent + "% on crops)" : "");

        public static FocusAction Upgrade(string item) =>
            new FocusAction { action = "upgrade", item = item, label = "Upgrade " + item };

        public static FocusAction PlaceDecor(string kind, Vector2 cell) =>
            new FocusAction { action = "placeDecor", item = kind, label = "Place " + kind, plotX = cell.x, plotZ = cell.y };

        public static FocusAction RemoveDecor(int id) =>
            new FocusAction { action = "removeDecor", plotId = id, label = "Remove decoration" };
    }
}
