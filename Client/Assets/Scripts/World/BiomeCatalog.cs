using UnityEngine;

namespace StorybookFarm.Client.World
{
    // One row per playable region: what it is called, who you become there and how it plays.
    public sealed class BiomeInfo
    {
        public BiomeId Id;
        public RoleId Role;
        public string Name;
        public string Character;
        public string Mode;
        public Color Ground;
        public Color Accent;
    }

    public static class BiomeCatalog
    {
        public static readonly BiomeInfo[] All =
        {
            Row(BiomeId.Homestead, RoleId.Farmer, "Storybook Farm", "Farmer",
                "Plant, water and harvest the beds", new Color(.86f, .94f, .78f), new Color(.97f, 1f, .70f)),
            Row(BiomeId.Village, RoleId.Villager, "Willowbrook Village", "Villager",
                "Trade, take requests and meet neighbours", new Color(.92f, .85f, .65f), new Color(1f, .49f, .42f)),
            Row(BiomeId.Meadow, RoleId.Wanderer, "Golden Meadow", "Wanderer",
                "Forage flowers and follow the wind", new Color(.87f, .93f, .62f), new Color(1f, .65f, .19f)),
            Row(BiomeId.Wood, RoleId.Ranger, "Whisperwood", "Ranger",
                "Track game, gather timber, uncover paths", new Color(.57f, .77f, .49f), new Color(.24f, .40f, .26f)),
            Row(BiomeId.Grotto, RoleId.Delver, "Sunken Grotto", "Delver",
                "Mine crystal, light the dark, find secrets", new Color(.42f, .42f, .48f), new Color(.35f, .66f, .84f)),
            Row(BiomeId.Coast, RoleId.Angler, "Tideflats", "Angler",
                "Fish the shallows, salvage and sail", new Color(.93f, .87f, .66f), new Color(.35f, .66f, .72f)),
            Row(BiomeId.Highlands, RoleId.Shepherd, "Highlands", "Shepherd",
                "Tend herds, brave the wind, mine stone", new Color(.78f, .82f, .72f), new Color(.95f, .88f, .72f)),
            Row(BiomeId.Ruins, RoleId.Archaeologist, "Old Ruins", "Archaeologist",
                "Uncover relics, read the past, brave traps", new Color(.72f, .7f, .66f), new Color(.88f, .76f, .52f)),
            Row(BiomeId.Pinewood, RoleId.Woodcutter, "Blackneedle Pines", "Woodcutter",
                "Fell pine, follow deer trails, keep warm", new Color(.38f, .55f, .42f), new Color(.22f, .34f, .28f)),
            Row(BiomeId.Marsh, RoleId.Trapper, "Lilyfen", "Trapper",
                "Wade the shallows, net frogs, cut reed", new Color(.56f, .66f, .52f), new Color(.46f, .70f, .62f)),
            Row(BiomeId.Badlands, RoleId.Prospector, "Dustbreak", "Prospector",
                "Split stone, chase veins, mind the heat", new Color(.80f, .66f, .50f), new Color(.86f, .52f, .33f))
        };

        private static BiomeInfo Row(BiomeId id, RoleId role, string name, string character, string mode,
            Color ground, Color accent) => new BiomeInfo
        {
            Id = id, Role = role, Name = name, Character = character, Mode = mode, Ground = ground, Accent = accent
        };

        public static BiomeInfo Get(BiomeId id)
        {
            foreach (var info in All) if (info.Id == id) return info;
            return All[0];
        }

        public static BiomeInfo OfRole(RoleId role)
        {
            foreach (var info in All) if (info.Role == role) return info;
            return All[0];
        }

        public static string RoleName(RoleId role) => OfRole(role).Character;
    }
}
