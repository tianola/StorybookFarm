using System.Collections.Generic;
using StorybookFarm.Client.World;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Builds the open world around the existing farm: a large meadow, four seeded wild regions,
    // an authored village, and only the chunks near the viewer. Every prop is a pure function
    // of the world seed, so the same world reappears on every run.
    public sealed class OpenWorldView
    {
        private readonly FarmShapes s;
        private readonly StorybookPalette p;
        private readonly ModelLibrary models;
        private readonly Transform root;
        private readonly Dictionary<ChunkKey, GameObject> chunks = new Dictionary<ChunkKey, GameObject>();
        private readonly List<ChunkKey> wanted = new List<ChunkKey>();
        private readonly List<ChunkKey> loaded = new List<ChunkKey>();
        private readonly List<ChunkKey> stale = new List<ChunkKey>();
        private Vector2 focus;
        // Live pond surfaces: bank foam ring, floating pads. Water drift is material-level.
        private Transform foam, pads;
        // Flag bunting is the one authored decoration that moves, so it is built outside the
        // batched clusters and swayed from Tick.
        private readonly List<Transform> bunting = new List<Transform>();
        // Authored props build against the active cluster so they can be batched per region
        // instead of one world-wide mesh; null means "use the world root".
        private Transform cluster;
        private float waterTime;

        // Authored trees that are not part of the seeded prop stream: the meadow treeline lives
        // here so the tour's clearance solver and its frame-coverage measurement can see it.
        public struct LandmarkTree { public Vector3 At; public float Scale; }
        public readonly List<LandmarkTree> LandmarkTrees = new List<LandmarkTree>();

        public int Seed { get; private set; }
        public BiomeSite[] Sites { get; private set; }

        public OpenWorldView(FarmShapes shapes, StorybookPalette palette, Transform parent, int seed,
            ModelLibrary library)
        {
            s = shapes; p = palette; root = parent; Seed = seed; models = library;
            BuildWorld(seed);
        }

        public void Rebuild(int seed)
        {
            if (seed == Seed) return;
            foreach (Transform child in root)
                if (Application.isPlaying) Object.Destroy(child.gameObject);
                else Object.DestroyImmediate(child.gameObject);
            chunks.Clear(); wanted.Clear(); loaded.Clear(); stale.Clear(); bunting.Clear(); LandmarkTrees.Clear();
            foam = null; pads = null; cluster = null; focus = Vector2.zero; waterTime = 0f;
            BuildWorld(seed);
        }

        private void BuildWorld(int seed)
        {
            Seed = seed;
            Sites = WorldGen.Sites(seed);
            s.UseParent(root);
            Ground();
            WildRegions();
            // The plaza is batched as its own cluster: one mesh per material keeps the draw-call
            // count low while the village stays cullable as a unit, unlike one world-wide mesh.
            var plaza = new GameObject("Village plaza").transform;
            plaza.SetParent(root, false);
            s.UseParent(plaza);
            Village();
            s.UseParent(null);
            if (!PerformanceProfile.Baseline) s.CombineBranch(plaza);
            cluster = new GameObject("City block").transform;
            cluster.SetParent(root, false);
            CityBlock(new Vector3(60f, 0, -60f));
            if (!PerformanceProfile.Baseline) s.CombineBranch(cluster);
            cluster = null;
            var cabin = new GameObject("Hillside cabin").transform;
            cabin.SetParent(root, false);
            s.UseParent(cabin);
            HillsideCabin();
            s.UseParent(null);
            if (!PerformanceProfile.Baseline) s.CombineBranch(cabin);
            Pond();
            Stream(Vector2.zero);
            s.UseParent(null);
        }

        public BiomeId BiomeAt(Vector2 point) => WorldGen.BiomeAt(Seed, point);
        public BiomeInfo InfoAt(Vector2 point) => BiomeCatalog.Get(BiomeAt(point));

        // The authored ground layers, named once so the tour camera and the builders cannot
        // drift apart: the meadow box top, then the raised plate each wild region sits on.
        public const float MeadowTop = -.06f;
        public const float RegionTop = .05f;

        // Height a camera or a subject stands on, sampled from the authored plates rather than
        // a constant: a tour stop on a region plate must not be framed from the meadow level.
        public float GroundHeight(Vector2 point)
        {
            foreach (var site in Sites)
            {
                var reach = site.Radius * 1.075f;
                if ((point - site.Center).sqrMagnitude <= reach * reach) return RegionTop;
            }
            return MeadowTop;
        }

        public void Tick(Vector2 point, float dt)
        {
            waterTime += dt;
            // Slow, small texture orbit: water moves without ever looking like a conveyor belt.
            p.WaterBody.mainTextureOffset = new Vector2(
                Mathf.Sin(waterTime * .13f) * .018f, Mathf.Cos(waterTime * .11f) * .018f);
            if (foam != null)
                foam.localRotation = Quaternion.Euler(0, waterTime * 9f + 40f * Mathf.Sin(waterTime * .7f), 0);
            if (pads != null)
                pads.localPosition = new Vector3(0, .006f * Mathf.Sin(waterTime * 1.9f), 0);
            for (int i = 0; i < bunting.Count; i++)
                bunting[i].localRotation = Quaternion.Euler(
                    Mathf.Sin(waterTime * 1.7f + i * .6f) * 7f, 0f,
                    Mathf.Sin(waterTime * 2.1f + i * .9f) * 11f);
            if ((point - focus).sqrMagnitude < 4f) return;
            Stream(point);
        }

        private void Stream(Vector2 point)
        {
            focus = point;
            WorldGen.Window(point, WorldGen.StreamRadius, wanted);
            loaded.Clear();
            foreach (var key in chunks.Keys) loaded.Add(key);
            stale.Clear();
            foreach (var key in loaded) if (!wanted.Contains(key)) stale.Add(key);
            foreach (var key in stale) { Object.Destroy(chunks[key]); chunks.Remove(key); }
            foreach (var key in wanted) if (!chunks.ContainsKey(key)) chunks.Add(key, BuildChunk(key));
        }

        private GameObject BuildChunk(ChunkKey key)
        {
            var group = new GameObject("Chunk " + key);
            group.transform.SetParent(root, false);
            foreach (var prop in WorldGen.Props(Seed, key)) Place(group.transform, prop);
            // One mesh per material for the whole chunk: the biggest single draw-call win in the
            // open world, since every tree otherwise submits ten clump renderers of its own.
            if (!PerformanceProfile.Baseline) s.CombineBranch(group.transform);
            return group;
        }

        private void Place(Transform parent, PropSpec prop)
        {
            var at = new Vector3(prop.Position.x, 0, prop.Position.y);
            switch (prop.Kind)
            {
                case PropKind.Tree: Tree(parent, at, prop.Scale); break;
                case PropKind.Rock: Rock(parent, at, prop.Scale); break;
                case PropKind.Flower: Flower(parent, at, prop.Scale); break;
                case PropKind.Crystal: Crystal(parent, at, prop.Scale); break;
                case PropKind.Reed: Reed(parent, at, prop.Scale); break;
                case PropKind.Mushroom: Mushroom(parent, at, prop.Scale); break;
                case PropKind.Stump: Stump(parent, at, prop.Scale); break;
            }
        }

        // ---- authored ground and landmarks ----

        private void Ground()
        {
            // Sits just under the authored farm meadow so the two never z-fight at the seam.
            s.Box("Open world meadow", new Vector3(0, MeadowTop - .3f, 0),
                new Vector3(WorldGen.WorldHalf * 2.2f, .6f, WorldGen.WorldHalf * 2.2f), p.Grass);
            foreach (var site in Sites) Region(site);
            Backdrop();
        }

        // Painted hills and a distant treeline close the horizon, so the meadow never ends in a
        // hard edge against the sky. They sit outside every playable region.
        private void Backdrop()
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = Mathf.PI * (.1f + i * .16f);
                float horizon = WorldGen.WorldHalf + 22f;
                var at = new Vector3(Mathf.Cos(angle) * horizon, -9f, Mathf.Sin(angle) * horizon);
                s.Ball("Distant hill", at, new Vector3(66f, 34f, 58f), p.GrassLight);
            }
            for (int i = 0; i < 22; i++)
            {
                float angle = Mathf.PI * (.05f + i * .043f);
                float radius = WorldGen.WorldHalf - 4f + (i % 3) * 5f;
                var at = new Vector3(Mathf.Cos(angle) * radius, 1.2f, Mathf.Sin(angle) * radius);
                float size = 5f + (i % 3) * 1.7f;
                s.Ball("Distant treeline", at, new Vector3(size, size * .8f, size), p.LeafDeep);
                s.Ball("Distant treeline", at + new Vector3(.8f, 1.3f, .4f),
                    new Vector3(size * .8f, size * .68f, size * .8f), p.Leaf);
            }
        }

        // ---- the pond: an authored landmark between homestead and village ----

        private void Pond()
        {
            var at = WorldGen.PondCenter;
            // Same stacked-disc language as the Coast: a sand shelf sinks slightly into the
            // meadow and the reflective water plate sits on top of it, just high enough that
            // no band ever z-fights the bank or the grass.
            s.Cylinder("Pond sand shelf", new Vector3(at.x, .01f, at.y),
                new Vector3((WorldGen.PondRadius + 2.1f) * 2f, .42f, (WorldGen.PondRadius + 1.9f) * 2f), p.Path);
            s.Cylinder("Pond water", new Vector3(at.x, .30f, at.y),
                new Vector3(WorldGen.PondRadius * 2f, .05f, WorldGen.PondRadius * 1.86f), p.WaterBody);

            // Rim: boulders varied enough that no two vantage points see the same edge.
            for (int i = 0; i < 9; i++)
            {
                float angle = i * Mathf.PI * 2f / 9f + .22f;
                float radius = WorldGen.PondRadius + 2.6f;
                var edge = new Vector3(at.x + Mathf.Cos(angle) * radius, -.1f, at.y + Mathf.Sin(angle) * radius * .92f);
                Rock(root, edge, .8f + (i % 3) * .33f);
            }
            Rock(root, new Vector3(at.x - WorldGen.PondRadius - 2.2f, -.12f, at.y - 2.8f), 1.5f);

            // Reeds rooted on the sand shelf, so stems emerge from the bank, not from the grass.
            for (int i = 0; i < 12; i++)
            {
                float angle = .4f + i * .54f;
                float radius = WorldGen.PondRadius + (i % 2 == 0 ? .6f : 1.9f);
                var spot = new Vector3(at.x + Mathf.Cos(angle) * radius, .1f, at.y + Mathf.Sin(angle) * radius * .9f);
                Reed(root, spot, .85f + (i % 4) * .18f);
            }

            // Two trees to shelter the water; passing skiers of the wild regions keep off the bank.
            Tree(root, new Vector3(at.x - WorldGen.PondRadius - 3.4f, 0, at.y + 2.2f), 1.25f);
            Tree(root, new Vector3(at.x + WorldGen.PondRadius + 3.2f, 0, at.y - 1.8f), 1.05f);

            FoamRing(at);
            LilyPads(at);
            Jetty(at);
        }

        // A thin ivory ring drifting just above the waterline: the shoreline read.
        private void FoamRing(Vector2 at)
        {
            var go = new GameObject("Pond foam ring", typeof(MeshFilter), typeof(MeshRenderer));
            foam = go.transform; foam.SetParent(root, false);
            foam.localPosition = new Vector3(at.x, .335f, at.y);
            foam.localScale = new Vector3(1f, 1f, .92f);
            foam.GetComponent<MeshFilter>().sharedMesh = s.Torus(WorldGen.PondRadius * 2f, .26f, 22);
            go.GetComponent<MeshRenderer>().sharedMaterial = p.White;
        }

        // Lily pads float in loose rafts; the whole raft bobs as one, reading as plants on
        // moving water while animating at transform cost instead of per-pad cost.
        private void LilyPads(Vector2 at)
        {
            pads = new GameObject("Pond lily pads").transform; pads.SetParent(root, false);
            for (int i = 0; i < 15; i++)
            {
                float angle = i * 2.39996f;
                float radius = 1.9f + (i % 5) * 1.15f;
                var spot = new Vector3(at.x + Mathf.Cos(angle) * radius, .34f,
                    at.y + Mathf.Sin(angle) * radius * .88f);
                var pad = s.Cylinder("Lily pad", spot, new Vector3(.9f + (i % 3) * .35f, .022f, .84f + (i % 2) * .3f), p.Leaf, pads);
                pad.localRotation = Quaternion.Euler(0, i * 58f, 0);
                if (i % 4 == 0) s.Ball("Pad blossom", spot + Vector3.up * .1f, new Vector3(.2f, .14f, .2f), p.Flower, pads);
            }
        }

        // Weathered-plank jetty reaching over the water on the homestead side.
        private void Jetty(Vector2 at)
        {
            var dock = new Vector3(at.x - WorldGen.PondRadius - 1.1f, .06f, at.y + 3.1f);
            s.Box("Jetty deck", dock + Vector3.up * .32f, new Vector3(3.4f, .09f, 1.5f), p.Wood);
            s.Beam("Jetty rail A", dock + new Vector3(-1.55f, .62f, -.68f), dock + new Vector3(1.55f, .62f, -.68f), .07f, p.Timber);
            s.Beam("Jetty rail B", dock + new Vector3(-1.55f, .62f, .68f), dock + new Vector3(1.55f, .62f, .68f), .07f, p.Timber);
            s.Cylinder("Jetty leg front", dock + new Vector3(-1.4f, .18f, .62f), new Vector3(.17f, .5f, .17f), p.Timber);
            s.Cylinder("Jetty leg back", dock + new Vector3(1.4f, .18f, -.62f), new Vector3(.17f, .5f, .17f), p.Timber);
            s.Cylinder("Jetty lantern", dock + new Vector3(1.3f, .95f, -.55f), new Vector3(.22f, .3f, .22f), p.Gold);
        }

        private void Region(BiomeSite site)
        {
            var material = Plate(site.Biome);
            s.Cylinder("Biome ground " + site.Biome, new Vector3(site.Center.x, RegionTop - .07f, site.Center.y),
                new Vector3(site.Radius * 2.15f, .07f, site.Radius * 2.15f), material);
            if (site.Biome == BiomeId.Coast)
                s.Cylinder("Salt water", new Vector3(site.Center.x, .03f, site.Center.y),
                    new Vector3(site.Radius * 1.55f, .06f, site.Radius * 1.35f), p.Water);
            if (site.Biome == BiomeId.Grotto)
                s.Cylinder("Grotto shadow", new Vector3(site.Center.x, .02f, site.Center.y),
                    new Vector3(site.Radius * 1.2f, .05f, site.Radius * 1.2f), p.LeafDeep);
        }

        private Material Plate(BiomeId biome)
        {
            switch (biome)
            {
                case BiomeId.Wood: return p.Leaf;
                // LeafDeep and Moss are shade swatches, painted dark on purpose for a small cap
                // or an underside. Spread across a whole region floor they read as a hard black
                // sheet next to anything lit, which is what the Pinewood capture showed: a floor
                // this dark needs direct sun to read as ground instead of as a shadow.
                case BiomeId.Pinewood: return p.Leaf;
                case BiomeId.Marsh: return p.Soil;
                case BiomeId.Badlands: return p.Soil;
                case BiomeId.Grotto: return p.Rock;
                case BiomeId.Coast: return p.Path;
                case BiomeId.Meadow: return p.LightLeaf;
                case BiomeId.Highlands: return p.Rock;
                case BiomeId.Ruins: return p.Rock;
                default: return p.Grass;
            }
        }

        private void WildRegions()
        {
            foreach (var site in Sites)
            {
                Vector3 center = new Vector3(site.Center.x, 0, site.Center.y);
                cluster = new GameObject("Region " + site.Biome).transform;
                cluster.SetParent(root, false);
                switch (site.Biome)
                {
                    case BiomeId.Wood: Woodland(center, site.Radius); break;
                    case BiomeId.Grotto: Grotto(center); break;
                    case BiomeId.Coast: Coast(center, site.Radius); break;
                    case BiomeId.Meadow: Meadow(center, site.Radius); break;
                    case BiomeId.Highlands: Highlands(center, site.Radius); break;
                    case BiomeId.Ruins: Ruins(center, site.Radius); break;
                    case BiomeId.Pinewood: Pinewood(center, site.Radius); break;
                    case BiomeId.Marsh: Marsh(center, site.Radius); break;
                    case BiomeId.Badlands: Badlands(center, site.Radius); break;
                }
                if (!PerformanceProfile.Baseline) s.CombineBranch(cluster);
                cluster = null;
            }
        }

        private void Woodland(Vector3 center, float radius)
        {
            for (int i = 0; i < 18; i++)
            {
                float angle = i * Mathf.PI * 2f / 18f + (i % 3) * .11f;
                float distance = radius * (.35f + .55f * ((i * 7 % 13) / 13f));
                var at = center + new Vector3(Mathf.Cos(angle) * distance, 0, Mathf.Sin(angle) * distance);
                Tree(cluster, at, .9f + (i % 4) * .1f);
            }
            Rock(cluster, center + new Vector3(2, 0, -2), 1.1f);
            Mushroom(cluster, center + new Vector3(-3, 0, 3), 1f);
        }

        // A dark stand of pines on a needle floor, with a woodcutter's camp in a clearing:
        // the one place in the valley where the canopy closes over the player.
        private void Pinewood(Vector3 center, float radius)
        {
            for (int i = 0; i < 26; i++)
            {
                float angle = i * 2.39996f;
                float distance = radius * (.2f + .72f * ((i * 11 % 17) / 17f));
                var at = center + new Vector3(Mathf.Cos(angle) * distance, 0, Mathf.Sin(angle) * distance);
                var pine = i % 3 == 0 ? "Nature/tree_pineTallA" : i % 3 == 1 ? "Nature/tree_thin" : "Nature/tree_blocks";
                if (models.Spawn(pine, cluster, at, (at.x * 23f + at.z * 7f) % 360f, 7f + (i % 4) * .9f) == null)
                    Tree(cluster, at, 1.1f + (i % 3) * .12f);
            }
            var camp = center + new Vector3(radius * .22f, 0, -radius * .18f);
            models.Spawn("Nature/tent_detailedOpen", cluster, camp, 150f, 2.6f);
            models.Fit("Nature/campfire_logs", cluster, camp + new Vector3(3.1f, 0, 1.4f), 20f,
                new Vector3(1.6f, .7f, 1.6f));
            models.Fit("Nature/log_stack", cluster, camp + new Vector3(-2.6f, 0, 2.2f), 70f,
                new Vector3(2.2f, 1f, 1.6f));
            for (int i = 0; i < 5; i++)
                models.Fit("Nature/mushroom_tanGroup", cluster,
                    center + new Vector3(-radius * .35f + i * 2.1f, 0, radius * .3f - (i % 2) * 1.6f),
                    i * 57f, new Vector3(.9f, .6f, .9f));
        }

        // Standing water under a low mist of reeds: lily pads, rotten stumps, frog-sized rocks.
        private void Marsh(Vector3 center, float radius)
        {
            s.Cylinder("Fen water", new Vector3(center.x, .035f, center.z),
                new Vector3(radius * 1.25f, .05f, radius * 1.05f), p.WaterBody);
            for (int i = 0; i < 16; i++)
            {
                float angle = i * 2.39996f;
                float distance = radius * (.25f + .6f * ((i * 5 % 11) / 11f));
                var at = center + new Vector3(Mathf.Cos(angle) * distance, 0, Mathf.Sin(angle) * distance * .85f);
                models.Fit(i % 2 == 0 ? "Nature/lily_large" : "Nature/lily_small", cluster,
                    at + new Vector3(0, .05f, 0), i * 41f, new Vector3(1.4f, .25f, 1.4f));
                if (i % 3 == 0)
                    models.Fit("Nature/grass_leafsLarge", cluster, at + new Vector3(1.6f, 0, .9f), i * 29f,
                        new Vector3(1.6f, 1.8f, 1.6f));
            }
            for (int i = 0; i < 6; i++)
            {
                var at = center + new Vector3(-radius * .5f + i * radius * .2f, 0, radius * (.55f - (i % 2) * .15f));
                models.Fit(i % 2 == 0 ? "Nature/stump_old" : "Nature/log", cluster, at, i * 63f,
                    new Vector3(1.8f, 1.2f, 1.8f));
            }
            models.Spawn("Nature/canoe", cluster, center + new Vector3(radius * .35f, .06f, radius * .1f), 115f, .8f);
            models.Spawn("Nature/bridge_wood", cluster, center + new Vector3(-radius * .1f, 0, -radius * .35f), 90f, 1.6f);
        }

        // Cracked dry ground, split boulders and a seam of crystal: the valley's hard country.
        private void Badlands(Vector3 center, float radius)
        {
            for (int i = 0; i < 14; i++)
            {
                float angle = i * 2.39996f;
                float distance = radius * (.2f + .68f * ((i * 7 % 13) / 13f));
                var at = center + new Vector3(Mathf.Cos(angle) * distance, 0, Mathf.Sin(angle) * distance);
                var stone = i % 3 == 0 ? "Nature/rock_tallA" : i % 3 == 1 ? "Nature/rock_largeB" : "Nature/stone_tallA";
                if (models.Fit(stone, cluster, at, (at.x * 17f) % 360f,
                        new Vector3(4f, 5.5f, 4f) * (.6f + (i % 4) * .18f)) == null)
                    Rock(cluster, at, 1.4f);
            }
            for (int i = 0; i < 4; i++)
                models.Fit("Nature/cactus_tall", cluster,
                    center + new Vector3(radius * .4f - i * 2.4f, 0, -radius * .3f + (i % 2) * 3f), i * 73f,
                    new Vector3(1.2f, 2.6f, 1.2f));
            // One worked seam so the region reads as somewhere people dig, not just dry rock.
            for (int i = 0; i < 4; i++)
                Crystal(cluster, center + new Vector3(-radius * .25f + i * 1.3f, 0, radius * .22f), .8f + (i % 2) * .3f);
            models.Fit("Survival/tool-pickaxe", cluster, center + new Vector3(-radius * .25f + 4.2f, 0, radius * .22f + 1f),
                40f, new Vector3(.4f, 1.1f, .4f));
        }

        private void Grotto(Vector3 center)
        {
            // A rock arch, a ring of boulders, and glowing crystal clusters.
            for (int side = -1; side <= 1; side += 2)
                s.Box("Grotto pillar", center + new Vector3(side * 3.2f, 2.1f, 0),
                    new Vector3(1.7f, 4.2f, 1.7f), p.Rock);
            s.Beam("Grotto lintel", center + new Vector3(-4f, 4.2f, 0), center + new Vector3(4f, 4.2f, 0), 1.7f, p.Rock);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 2f / 8f;
                var at = center + new Vector3(Mathf.Cos(angle) * 7f, .6f, Mathf.Sin(angle) * 7f);
                s.Facet("Grotto boulder", at, Vector3.one * (1.2f + (i % 3) * .5f), p.Rock, null, false, i % 3);
            }
            for (int i = 0; i < 5; i++)
            {
                var at = center + new Vector3(-2.4f + i * 1.2f, 0, 1.1f + (i % 2) * .9f);
                Crystal(cluster, at, .9f + (i % 3) * .2f);
            }
        }

        private void Coast(Vector3 center, float radius)
        {
            // Dock reaching into the water, reeds along the shore, and a beached rowing boat.
            var dockStart = center + new Vector3(-2.4f, .1f, -radius * .45f);
            for (int i = 0; i < 7; i++)
            {
                var at = dockStart + new Vector3(0, 0, i * 1.4f);
                s.Box("Dock plank", at, new Vector3(2.6f, .18f, 1.4f), p.Wood);
            }
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 5; i++)
                    s.Box("Dock post", dockStart + new Vector3(side * 1.2f, -.5f, i * 2.0f),
                        new Vector3(.26f, 1.8f, .26f), p.Wood);
            s.Box("Rowing boat hull", center + new Vector3(4.5f, .4f, -2.2f), new Vector3(1.6f, .8f, 3.6f), p.Wood);
            s.Ball("Rowing boat prow", center + new Vector3(4.5f, .6f, -4.2f), new Vector3(1.5f, .55f, 1.3f), p.Wood);
            s.Box("Boat seat", center + new Vector3(4.5f, .9f, -2.2f), new Vector3(1.4f, .12f, 2f), p.Timber, cluster);
            for (int i = 0; i < 18; i++)
            {
                float angle = i * Mathf.PI * 2f / 18f;
                var at = center + new Vector3(Mathf.Cos(angle) * radius * .82f, 0, Mathf.Sin(angle) * radius * .7f);
                Reed(cluster, at, 1f + (i % 3) * .18f);
            }
            // Lobster pots on shore
            for (int i = 0; i < 3; i++)
            {
                var at = center + new Vector3(-5f + i * 2f, 0, -radius * .3f);
                s.Cylinder("Lobster pot", at + Vector3.up * .4f, new Vector3(1f, .8f, 1f), p.Wood, cluster);
                s.Cylinder("Pot rim", at + Vector3.up * .85f, new Vector3(1.05f, .08f, 1.05f), p.Rock, cluster);
            }
            // Small lighthouse
            var light = center + new Vector3(radius * .6f, 0, -radius * .2f);
            s.Cylinder("Lighthouse base", light + Vector3.up * 1.5f, new Vector3(2.2f, 3f, 2.2f), p.Rock, cluster);
            s.Cylinder("Lighthouse tower", light + Vector3.up * 4.5f, new Vector3(1.6f, 6f, 1.6f), p.White, cluster);
            s.Cylinder("Lighthouse gallery", light + Vector3.up * 7.8f, new Vector3(1.8f, .4f, 1.8f), p.Rock, cluster);
            s.Cylinder("Lighthouse lantern", light + Vector3.up * 8.4f, new Vector3(1.2f, 1f, 1.2f), p.Gold, cluster);
            s.Cylinder("Lantern glass", light + Vector3.up * 8.4f, new Vector3(1.25f, 1.05f, 1.25f), p.Water, cluster);
        }

        private void Meadow(Vector3 center, float radius)
        {
            // A clearing reads as a clearing only when it has an edge. The far rim gets a
            // two-row treeline: a staggered near row and a taller row set back, so the horizon
            // is a layered wood edge instead of empty green. The 07 stop stands against it.
            var outward = new Vector2(center.x, center.z).normalized;
            float facing = Mathf.Atan2(outward.y, outward.x);
            var grove = new GameObject("Meadow treeline").transform;
            grove.SetParent(root, false);
            // -meadowBefore exists so the QA tour can capture the pre-treeline frame from this
            // same build: same grade, same lighting, only the wood edge is absent.
            bool before = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-meadowBefore") >= 0;
            for (int row = 0; !before && row < 2; row++)
            {
                int count = row == 0 ? 13 : 10;
                for (int i = 0; i < count; i++)
                {
                    float t = (i + .5f) / count;
                    float angle = facing + Mathf.Lerp(-1.02f, 1.02f, t);
                    float reach = radius * (row == 0 ? .68f : .80f)
                                  + Mathf.Sin(i * 2.3f + row) * radius * .022f;
                    // The tour approaches the meadow from the hub side (avatar on the -outward rim),
                    // so the wood edge has to stand between the avatar and the biome centre.
                    var at = center - new Vector3(Mathf.Cos(angle) * reach, 0, Mathf.Sin(angle) * reach);
                    float scale = row == 0 ? 1.05f + (i % 3) * .09f : 1.3f + (i % 4) * .08f;
                    Tree(grove, at, scale);
                    LandmarkTrees.Add(new LandmarkTree { At = at, Scale = scale });
                    // A sapling between the big trunks breaks the canopy line's rhythm.
                    if (i % 4 == 1)
                    {
                        var sapling = at - new Vector3(Mathf.Cos(angle + 1.7f), 0, Mathf.Sin(angle + 1.7f))
                                      * (2.1f + (i % 3) * .4f);
                        Tree(grove, sapling, .72f);
                        LandmarkTrees.Add(new LandmarkTree { At = sapling, Scale = .72f });
                    }
                }
            }
            if (!PerformanceProfile.Baseline) s.CombineBranch(grove);
            for (int i = 0; i < 10; i++)
            {
                float angle = i * Mathf.PI * 2f / 10f + .2f;
                var at = center + new Vector3(Mathf.Cos(angle) * radius * .6f, 0, Mathf.Sin(angle) * radius * .6f);
                Flower(root, at, 1f + (i % 3) * .3f);
            }
            for (int i = 0; i < 4; i++)
            {
                var at = center + new Vector3(-4 + i * 2.6f, 0, 4 - (i % 2) * 1.4f);
                s.Cylinder("Hay bale", at + new Vector3(0, .8f, 0), new Vector3(1.5f, 1.6f, 1.5f), p.Gold);
                s.Box("Hay bale band", at + new Vector3(0, .8f, 0), new Vector3(1.56f, .12f, 1.56f), p.Wood);
            }
        }

        private void Highlands(Vector3 center, float radius)
        {
            // A highland needs a wall: a broken ridge of faceted crags closes the far side of the
            // plateau, with pines on its shoulders so the skyline is rock and wood, not empty tan.
            // -highlandsBefore captures the pass without it from this same build.
            bool before = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-highlandsBefore") >= 0;
            if (!before)
            {
                var outward = new Vector2(center.x, center.z).normalized;
                float facing = Mathf.Atan2(outward.y, outward.x);
                var ridge = new GameObject("Highland ridge").transform;
                ridge.SetParent(root, false);
                for (int i = 0; i < 7; i++)
                {
                    float t = (i + .5f) / 7f;
                    float angle = facing + Mathf.Lerp(-.62f, .62f, t);
                    float reach = radius * (.55f + (i % 3) * .04f);
                    // The tour approaches from the hub side (avatar on -outward), so the ridge sits
                    // between the avatar and the biome centre, not on the far rim 70 m away.
                    var at = center - new Vector3(Mathf.Cos(angle) * reach, 0, Mathf.Sin(angle) * reach);
                    float height = 2.4f + (i % 3) * .7f;
                    s.Facet("Highland ridge crag", at + Vector3.up * (height * .34f),
                        new Vector3(3.6f + (i % 2) * 1.0f, height, 3.1f + (i % 3) * .6f), p.Rock, ridge, false, 2);
                    s.Facet("Ridge moss shoulder", at + new Vector3(.6f, height * .70f, -.4f),
                        new Vector3(1.8f, .7f, 1.6f), p.LeafDeep, ridge, false, 1);
                    if (i % 2 == 0)
                    {
                        var pine = at + new Vector3(Mathf.Cos(angle + 1.9f), 0, Mathf.Sin(angle + 1.9f))
                                   * (2.4f + (i % 3) * .5f) + Vector3.up * (height * .82f);
                        Tree(ridge, pine, 1.2f + (i % 3) * .1f);
                        LandmarkTrees.Add(new LandmarkTree { At = pine, Scale = 1.2f + (i % 3) * .1f });
                    }
                }
                if (!PerformanceProfile.Baseline) s.CombineBranch(ridge);
            }
            for (int i = 0; i < 16; i++)
            {
                float angle = i * 2.2f;
                float r = radius * (.25f + (i % 5) * .14f);
                var o = center + new Vector3(Mathf.Cos(angle) * r, 0, Mathf.Sin(angle) * r);
                if (i % 4 == 0)
                {
                    s.Facet("Highland crag", o + Vector3.up * .7f, new Vector3(2.4f, 1.4f, 2f) * (1f + (i%3)*.15f), p.Rock, root, false, 2);
                    s.Facet("Crag cap", o + new Vector3(.5f, 1.4f, -.3f), new Vector3(1.3f, .9f, 1.1f), p.LeafDeep, root, false, 1);
                }
                else if (i % 6 == 0) Tree(root, o, .7f);
                else if (i % 3 == 0) Rock(root, o, .9f + (i%2)*.2f);
                else { Tuft(o, .7f); }
            }
            s.Beam("Cairn", center + new Vector3(radius*.65f, 0, 0), center + new Vector3(radius*.65f, 2f, 0), .44f, p.Rock);
            s.Ball("Cairn cap", center + new Vector3(radius*.65f, 2.2f, 0), new Vector3(1.1f, .7f, 1.1f), p.Ivory);
        }

        private void Ruins(Vector3 center, float radius)
        {
            for (int i = 0; i < 18; i++)
            {
                float angle = i * 2.4f;
                float r = radius * (.2f + (i % 4) * .16f);
                var o = center + new Vector3(Mathf.Cos(angle) * r, 0, Mathf.Sin(angle) * r);
                if (i % 5 == 0)
                {
                    s.Beam("Ruins pillar", o, o + Vector3.up * (2.6f + (i%2)*.6f), .4f, p.Rock, cluster);
                    s.Ball("Pillar cap", o + Vector3.up * (3f + (i%2)*.6f), new Vector3(.52f, .28f, .52f), p.Ivory, cluster);
                }
                else if (i % 6 == 0)
                {
                    s.Beam("Fallen wall", o, o + new Vector3((i%2)*1.8f, 1f, (i%3)*.8f), .34f, p.Rock, cluster);
                }
                else if (i % 4 == 0) Flower(cluster, o, .95f);
                else { Tuft(o, .8f); }
            }
            s.Beam("Arch left", center + new Vector3(-1.6f, 0, 0), center + new Vector3(-1.6f, 3.2f, 0), .42f, p.Rock);
            s.Beam("Arch right", center + new Vector3(1.6f, 0, 0), center + new Vector3(1.6f, 3.2f, 0), .42f, p.Rock);
            s.Beam("Arch top", center + new Vector3(-1.6f, 3.2f, 0), center + new Vector3(1.6f, 3.2f, 0), .42f, p.Rock);
        }

        private void CityBlock(Vector3 center)
        {
            // Painted city block test - asphalt, brick buildings, glass windows
            s.Cylinder("Asphalt road", center, new Vector3(12f, .04f, 12f), p.Rock, cluster);
            // Building 1 - brick with glass
            var b1 = center + new Vector3(-3.5f, 0, -3.5f);
            s.Box("Brick building 1", b1 + Vector3.up * 3f, new Vector3(4f, 6f, 4f), p.Timber, cluster);
            s.Box("Building 1 trim", b1 + new Vector3(0, 6.1f, 0), new Vector3(4.2f, .2f, 4.2f), p.Rock, cluster);
            s.Box("Window glass 1a", b1 + new Vector3(-1f, 4f, -2.05f), new Vector3(1.2f, 1.6f, .05f), p.Water, cluster);
            s.Box("Window glass 1b", b1 + new Vector3(1f, 4f, -2.05f), new Vector3(1.2f, 1.6f, .05f), p.Water, cluster);
            s.Box("Door 1", b1 + new Vector3(0, 1.5f, -2.05f), new Vector3(1.2f, 3f, .05f), p.Wood, cluster);
            // Building 2
            var b2 = center + new Vector3(3.5f, 0, -3.5f);
            s.Box("Brick building 2", b2 + Vector3.up * 2.5f, new Vector3(4f, 5f, 4f), p.Timber, cluster);
            s.Box("Window glass 2a", b2 + new Vector3(0, 3f, -2.05f), new Vector3(2f, 1.8f, .05f), p.Water, cluster);
            // Street furniture
            s.Beam("Lamp post", center + new Vector3(0, 0, -6f), center + new Vector3(0, 3.2f, -6f), .18f, p.Rock, cluster);
            s.Ball("Lamp globe", center + new Vector3(0, 3.4f, -6f), new Vector3(.4f, .4f, .4f), p.Gold, cluster);
            s.Box("Bench", center + new Vector3(-5f, .3f, 0), new Vector3(2f, .6f, .8f), p.Wood, cluster);
            // Planters
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * .5f;
                var at = center + new Vector3(Mathf.Cos(angle) * 5.5f, 0, Mathf.Sin(angle) * 5.5f);
                s.Box("Planter", at + Vector3.up * .4f, new Vector3(1.2f, .8f, 1.2f), p.Rock, cluster);
                Flower(cluster, at, .8f);
            }
        }

        // ---- authored village (Willowbrook) ----

        private void Village()
        {
            Vector3 center = new Vector3(WorldGen.VillageCenter.x, 0, WorldGen.VillageCenter.y);
            // The village green carries the same painted grass as the farm, plus a seeded scatter
            // of tufts, daisies and pebbles so the plaza reads as a lived-in square rather than a
            // flat stage. Scatter is seeded so the same world reappears on every run.
            s.Cylinder("Village green", center + new Vector3(0, .02f, 0), new Vector3(30, .07f, 30), p.Grass);
            // A wide cream-stone road through the square, plus a side lane to the west gate.
            s.Slab("Village main road", center + new Vector3(0, .04f, -15f), new Vector3(4, .06f, 30), p.Path);
            s.Slab("Village side road", center + new Vector3(-12f, .04f, 0), new Vector3(18, .06f, 3), p.Path);
            // Stone kerbing along the main road so it reads as paved rather than painted dirt.
            s.Slab("Road kerb N", center + new Vector3(0, .07f, -29f), new Vector3(4, .05f, .4f), p.Rock);
            s.Slab("Road kerb S", center + new Vector3(0, .07f, 15f), new Vector3(4, .05f, .4f), p.Rock);

            // Three cottages around the square, dressed to the homestead standard: stone
            // foundation, gable braces, shutters, flower boxes, chimney with cap, ivy on the
            // front corner. Each cottage sits a little off the road so the kerbing reads.
            Cottage(center + new Vector3(-9f, 0, 5f), 1.25f);
            CottageDressing(center + new Vector3(-9f, 0, 5f), 1.25f);
            Cottage(center + new Vector3(8f, 0, 7f), .95f);
            CottageDressing(center + new Vector3(8f, 0, 7f), .95f);
            Cottage(center + new Vector3(-7f, 0, -7f), .85f);
            CottageDressing(center + new Vector3(-7f, 0, -7f), .85f);

            // A village well dressed like the homestead well: stone wall, water, posts, gable
            // roof, crank, bucket.
            Well(center + new Vector3(0f, 0, 1f));
            // The quest board: two posts, a notice board, pinned notices (one red, two cream),
            // and a little roof so it reads as a board rather than a floating plank.
            QuestBoard(center + new Vector3(6f, 0, -4f));
            // Six lantern posts around the green, each with a warm glow so the square has
            // foreground interest at dusk even before the night repaint.
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI * 2f / 6f;
                var at = center + new Vector3(Mathf.Cos(angle) * 11f, 0, Mathf.Sin(angle) * 11f);
                LanternPost(at);
            }
            // A signpost at the east edge of the square pointing in from the road.
            // Center-relative: absolute coordinates used to drop this signpost in the homestead.
            if (models.Spawn("Survival/signpost", s.Parent, center + new Vector3(0, 0, 17.5f), 180f, 2.8f) == null)
            {
                s.Box("Village signpost", center + new Vector3(0, 1.4f, 17.5f), new Vector3(.2f, 2.8f, .2f), p.Wood);
                s.Box("Village sign board", center + new Vector3(0, 2.5f, 17.5f), new Vector3(2.6f, .7f, .16f), p.Wood);
            }
            // Flower border along the south kerb, like the homestead path border.
            for (int i = 0; i < 14; i++)
            {
                float t = i / 13f;
                var at = new Vector3(-15f + t * 30f, 0, 14.2f);
                float jitterX = WorldGen.Unit(Seed, i, 577, 13) * 1.2f - .6f;
                float jitterZ = WorldGen.Unit(Seed, i, 911, 17) * .5f - .25f;
                Flowers(at + new Vector3(jitterX, 0, jitterZ),
                    i % 3 == 0 ? p.Flower : p.White);
            }
            // A few trees at the four corners of the square so the plaza is framed, not open.
            // The south-west tree stands clear of the hillside cabin's door and path, where the
            // follow camera looks at the cabin from.
            VillageTree(center + new Vector3(-18.5f, 0, -12.5f), 1.1f);
            VillageTree(center + new Vector3(14f, 0, -14f), 1f);
            VillageTree(center + new Vector3(-14f, 0, 14f), 1.05f);
            VillageTree(center + new Vector3(14f, 0, 14f), .95f);
            // Dressed scatter on the green: tufts, daisies and pebbles that avoid the cottages
            // and the board — the same seeded density the homestead gets on the meadow.
            VillageScatter(center);
            VillageStalls(center);
            VillageBunting(center);
            VillageHedges(center);
        }

        // Two market stalls on the square: the hub reads as a place people trade, not just a
        // green with cottages around it. Built inside the plaza cluster, so they cost no draw
        // calls of their own.
        private void VillageStalls(Vector3 center)
        {
            for (int stall = 0; stall < 2; stall++)
            {
                var o = center + new Vector3(-5.4f + stall * 10.8f, 0, -12.2f);
                if (models.Spawn(stall == 0 ? "Town/stall-red" : "Town/stall-green", s.Parent, o, 180f, 2.5f) != null)
                {
                    models.Spawn("Town/stall-stool", s.Parent, o + new Vector3(1.6f, 0, -1.1f), 24f, .7f);
                    // Goods on the board, so the stall is a shop and not a frame.
                    var goods = stall == 0
                        ? new[] { "Food/apple", "Food/pear", "Food/grapes", "Food/bread" }
                        : new[] { "Food/cabbage", "Food/carrot", "Food/leek", "Food/paprika" };
                    for (int i = 0; i < goods.Length; i++)
                        models.Spawn(goods[i], s.Parent, o + new Vector3(-.55f + i * .36f, .78f, -.1f), i * 43f, .22f);
                    continue;
                }
                s.Box("Stall counter", o + new Vector3(0, .55f, 0), new Vector3(2.2f, .9f, .8f), p.Wood);
                s.Box("Stall cloth", o + new Vector3(0, 1.02f, 0), new Vector3(2.3f, .06f, .9f), stall == 0 ? p.Ivory : p.Flower);
                for (int side = -1; side <= 1; side += 2)
                    s.Beam("Stall post", o + new Vector3(side * 1.05f, 0, .3f), o + new Vector3(side * 1.05f, 2.4f, .3f), .12f, p.Wood);
                for (int i = 0; i < 6; i++)
                    s.Box("Stall awning", o + new Vector3(-1.05f + i * .42f, 2.34f, 0),
                        new Vector3(.44f, .14f, 1.7f), i % 2 == 0 ? p.Ivory : p.Leaf);
                for (int i = 0; i < 4; i++)
                    s.Ball("Stall produce", o + new Vector3(-.7f + i * .46f, 1.16f, 0), Vector3.one * .3f,
                        i % 2 == 0 ? p.Gold : p.LeafLight);
                s.Box("Stall crate", o + new Vector3(-1.6f, .3f, -.7f), new Vector3(.7f, .6f, .7f), p.Wood);
            }
        }

        // A clipped hedge around the green, with gaps at the roads: it frames the square so the
        // cottage fronts read against foliage instead of against more lawn.
        private void VillageHedges(Vector3 center)
        {
            for (int side = 0; side < 4; side++)
            {
                for (int i = 0; i < 7; i++)
                {
                    // Two gaps per side, kept where the roads and the signpost enter.
                    if (i == 3 || (side == 2 && i == 1)) continue;
                    float t = -12f + i * 4f;
                    var at = side switch
                    {
                        0 => center + new Vector3(t, .55f, 15.4f),
                        1 => center + new Vector3(t, .55f, -15.4f),
                        2 => center + new Vector3(-15.4f, .55f, t * .95f),
                        _ => center + new Vector3(15.4f, .55f, t * .95f),
                    };
                    var size = new Vector3(4.2f, 1.1f, 1.15f);
                    if (side > 1) size = new Vector3(1.15f, 1.1f, 4.2f);
                    if (models.Fit("Town/hedge-large", s.Parent, at + Vector3.down * .55f,
                            side > 1 ? 90f : 0f, new Vector3(4.2f, 1.3f, 1.3f)) != null)
                        continue;
                    s.Box("Clipped hedge", at, size, p.LeafDeep);
                    s.Box("Hedge top", at + new Vector3(0, .58f, 0), size + new Vector3(.16f, .06f, .16f), p.Leaf);
                }
            }
        }

        // Flag lines strung across the square. Deliberately unbatched: the sway is the point.
        private void VillageBunting(Vector3 center)
        {
            var root = new GameObject("Village bunting").transform;
            root.SetParent(this.root, false);
            // Short spans over each market stall instead of lines across the whole square: a
            // long rope at four metres is a horizontal laser through every gameplay shot.
            for (int stall = 0; stall < 2; stall++)
            {
                float x = -5.4f + stall * 10.8f;
                var a = center + new Vector3(x - 1.7f, 2.9f, -12.2f);
                var b = center + new Vector3(x + 1.7f, 2.9f, -12.2f);
                s.Beam("Bunting line", a, b, .04f, p.Ivory, root);
                for (int i = 0; i < 6; i++)
                {
                    float t = (i + .5f) / 6f;
                    var at = Vector3.Lerp(a, b, t) + Vector3.down * (.18f * Mathf.Sin(t * Mathf.PI));
                    var pivot = new GameObject("Flag").transform;
                    pivot.SetParent(root, false);
                    pivot.localPosition = at;
                    // A flat cone read upside down is the cheapest pennant: wide at the rope,
                    // tapering to a point, and it keeps the cloth silhouette at any angle.
                    var flag = s.Cone("Flag cloth", Vector3.down * .2f,
                        new Vector3(.26f, .42f, .05f), i % 3 == 0 ? p.Flower : i % 3 == 1 ? p.Gold : p.LeafLight, pivot);
                    flag.localRotation = Quaternion.Euler(0f, 0f, 180f);
                    bunting.Add(pivot);
                }
            }
            // Flags are tiny and high up: casting their shadow put a hard diagonal line across
            // the square that read as a rendering bug. Bunting never casts.
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void Cottage(Vector3 o, float scale)
        {
            // Stone foundation so the cottage sits on the ground like the homestead, not on a
            // bare box.
            s.Box("Cottage foundation", o + new Vector3(0, .3f * scale, 0),
                new Vector3(3.55f, .5f, 3.05f) * scale, p.Rock);
            // The roof mesh is authored with its eaves at y 2.8 and its ridge at 4.5, half-width
            // 2.35 and half-depth 1.95. Everything above the windows is positioned off those
            // numbers rather than hand-tuned, because the two drifted apart: the roof was being
            // squashed to .62 of its height while the walls and the stepped gable kept their
            // full one, so a village cottage wore its plaster on top of its tiles like a
            // staircase. Keep the roof's scale uniform and the wall will meet the eaves.
            const float roofScale = .78f, roofLift = .1f;
            float eaves = 2.8f * roofScale + roofLift;
            float ridge = 4.5f * roofScale + roofLift;
            float halfWidth = 2.35f * roofScale, halfDepth = 1.95f * roofScale;

            s.Box("Cottage plaster", o + new Vector3(0, eaves * .5f, 0) * scale,
                new Vector3(3.4f, eaves, 2.9f) * scale, p.Ivory);
            s.MeshObject("Cottage gable", s.GableRoof(), o + new Vector3(0, roofLift, 0) * scale,
                Vector3.one * (roofScale * scale), Quaternion.identity, p.Roof);
            // Solid gable plaster filling the triangle between the eaves and the ridge, narrowing
            // with the pitch so no step ever pokes out through the tiles.
            for (int step = 0; step < 6; step++)
            {
                float t = (step + .5f) / 6f;
                // Width follows the pitch at the TOP of each band, so no corner of a step ever
                // cuts back out through the slope above it.
                float top = Mathf.Min(t + 1f / 12f, .98f);
                s.Box("Gable plaster", o + new Vector3(0, Mathf.Lerp(eaves, ridge, t), 0) * scale,
                    new Vector3(halfWidth * 2f * (1f - top) * .92f, (ridge - eaves) / 6f,
                        halfDepth * 2f - .5f) * scale, p.Ivory);
            }
            // Corner timber framing the cottage, plus gable fascia and braces along the pitch.
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box("Cottage corner timber", o + new Vector3(side * 1.6f, eaves * .5f, -1.47f) * scale,
                    new Vector3(.16f, eaves, .16f) * scale, p.Wood);
                s.Box("Cottage corner timber", o + new Vector3(side * 1.6f, eaves * .5f, 1.47f) * scale,
                    new Vector3(.16f, eaves, .16f) * scale, p.Wood);
                s.Beam("Gable fascia", o + new Vector3(side * halfWidth, eaves, -halfDepth - .05f) * scale,
                    o + new Vector3(0, ridge, -halfDepth - .05f) * scale, .22f * scale, p.Wood);
                s.Beam("Gable brace", o + new Vector3(side * (halfWidth - .35f), eaves + .08f, -halfDepth + .2f) * scale,
                    o + new Vector3(side * .25f, ridge - .3f, -halfDepth + .2f) * scale, .15f * scale, p.Wood);
                s.Box("Window shutter", o + new Vector3(side * 1.5f, 1.55f, -1.7f * scale),
                    new Vector3(.34f, .88f, .1f), p.Leaf);
            }
            s.Box("Cross timber", o + new Vector3(0, eaves - .12f, -halfDepth + .25f) * scale,
                new Vector3(halfWidth * 2f - .2f, .2f, .2f) * scale, p.Wood);
            s.Box("Gable king post", o + new Vector3(0, (eaves + ridge) * .5f, -halfDepth + .28f) * scale,
                new Vector3(.15f, ridge - eaves, .16f) * scale, p.Wood);
            // The door keeps its own metre height whatever the cottage does: a 1.25 cottage with
            // a 1.25 door would read as a giant's house, and the villagers have to fit through it.
            s.Box("Arched door frame", o + new Vector3(0, 1.0f, -1.57f * scale), new Vector3(1.2f, 1.92f, .2f), p.Wood);
            s.Box("Door", o + new Vector3(0, .88f, -1.7f * scale), new Vector3(.84f, 1.68f, .1f), p.Leaf);
            s.Ball("Doorknob", o + new Vector3(.26f, .85f, -1.8f * scale), Vector3.one * .1f, p.Gold);
            s.Box("Doorstep", o + new Vector3(0, .1f, -1.9f * scale), new Vector3(1.5f, .2f, .6f), p.Rock);
            for (int side = -1; side <= 1; side += 2)
            {
                var window = o + new Vector3(side * 1.05f * scale, 1.45f, -1.6f * scale);
                s.Ball("Window timber rim", window, new Vector3(.8f, .8f, .14f), p.Wood);
                s.Ball("Window glass", window + new Vector3(0, 0, -.1f), new Vector3(.6f, .6f, .08f), p.Water);
                s.Box("Window mullion", window + new Vector3(0, 0, -.18f), new Vector3(.06f, .58f, .05f), p.Ivory);
                s.Box("Window crossbar", window + new Vector3(0, 0, -.18f), new Vector3(.58f, .06f, .05f), p.Ivory);
            }
            // Flower boxes under the windows, same as the homestead.
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box("Flower box", o + new Vector3(side * 1.2f * scale, .6f, -1.88f * scale), new Vector3(.8f, .3f, .4f), p.Wood);
                Flowers(o + new Vector3(side * 1.2f * scale, .72f, -1.88f * scale), p.Flower);
            }
            // Chimney with a terracotta cap, plus a lantern glow beside the front door.
            s.Box("Chimney", o + new Vector3(.9f, ridge * .72f, .5f) * scale,
                new Vector3(.6f, ridge * .9f, .5f) * scale, p.Ivory);
            s.Box("Chimney cap", o + new Vector3(.9f, ridge * 1.17f, .5f) * scale,
                new Vector3(.74f, .18f, .64f) * scale, p.Roof);
            s.Ball("Lantern glow", o + new Vector3(.7f * scale, 1.7f, -1.75f * scale), new Vector3(.22f, .3f, .18f), p.Gold);
            // Ivy climbing the front-left corner, same rhythm as the homestead.
            for (int i = 0; i < 8; i++)
                s.Diamond("Ivy leaf",
                    o + new Vector3((-1.7f + Mathf.Sin(i * 1.6f) * .16f) * scale, .6f + i * .24f, -1.58f * scale),
                    new Vector3(.2f, .14f, .04f), i % 3 == 0 ? p.LeafLight : p.Leaf);
        }

        private void CottageDressing(Vector3 o, float scale)
        {
            // A wooden bench by the cottage door, facing the square.
            var bench = o + new Vector3(1.8f, 0, -.1f);
            s.Box("Bench seat", bench + Vector3.up * .4f, new Vector3(1.5f, .14f, .46f) * scale, p.Wood);
            s.Box("Bench back", bench + new Vector3(0, .7f, -.18f) * scale, new Vector3(1.5f, .44f, .1f) * scale, p.Wood);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Bench leg", bench + new Vector3(side * .6f, .2f, 0) * scale, new Vector3(.14f, .4f, .38f) * scale, p.Wood);
            // A water butt beside the cottage, same shape as the homestead water butt.
            s.Cylinder("Water butt", o + new Vector3(-1.6f, .55f, 1.1f) * scale, new Vector3(.8f, 1.1f, .8f) * scale, p.Wood);
            s.Cylinder("Water butt lid", o + new Vector3(-1.6f, 1.1f, 1.1f) * scale, new Vector3(.86f, .08f, .86f) * scale, p.Rock);
            s.Ball("Butt water", o + new Vector3(-1.6f, 1.16f, 1.1f) * scale, new Vector3(.66f, .05f, .66f) * scale, p.Water);
            // A barrel near the corner.
            Barrel(o + new Vector3(-2.1f, 0, 1.4f) * scale, .45f * scale);
            // Hanging herbs beside the door, same as the homestead.
            for (int i = 0; i < 4; i++)
                s.Diamond("Hanging herb", o + new Vector3(-.5f, 1.85f - i * .09f, -1.85f) + new Vector3((i % 2) * .06f, 0, 0),
                    new Vector3(.08f, .26f, .08f), i % 2 == 0 ? p.Moss : p.LeafDeep);
            s.Beam("Herb string", o + new Vector3(-.5f, 2f, -1.85f), o + new Vector3(-.5f, 2.18f, -1.85f), .025f, p.White);
        }

        // The hillside cabin a player can buy: a log house backed into a grassy slope under a
        // turf roof, so it reads as a different home from the plaster cottages at a glance. It
        // faces the farm. The server puts a player leaving the cabin 1.8 m north of the door
        // point, so the front wall stands just past that, and the door point is on the flagstones
        // in front of it, where GameplayView marks the door (it skips its kit door panel here).
        private void HillsideCabin()
        {
            var door = WorldGen.CabinDoor;
            var o = new Vector3(door.x, 0, door.y + 4f);
            const float halfW = 2f, halfD = 1.7f, wallTop = 2.35f, doorTop = 2.05f;

            // The slope the cabin is dug into, with a stone outcrop and a tree on its crown.
            // It stops short of the village side road to the north and the village cottage to the
            // east.
            s.Facet("Cabin hillside", o + new Vector3(-1f, -1.4f, 2.2f), new Vector3(13f, 6f, 4.8f), p.GrassLight);
            s.Facet("Cabin hillside shoulder", o + new Vector3(-4.6f, -1f, .4f), new Vector3(4.4f, 3.6f, 5.4f), p.GrassLight);
            s.Facet("Hillside outcrop", o + new Vector3(-3.4f, .9f, 2.4f), new Vector3(1.8f, 1.3f, 1.5f), p.Rock, null, false, 2);
            s.Facet("Hillside outcrop", o + new Vector3(-4.8f, .5f, 1.2f), new Vector3(1.1f, .8f, 1f), p.Rock, null, false, 2);
            Tree(s.Parent, o + new Vector3(2.6f, .7f, 2.6f), .9f);

            s.Slab("Cabin terrace", o + new Vector3(0, .1f, -.3f), new Vector3(halfW * 2f + 1.6f, .2f, halfD * 2f + 1.6f), p.Rock);
            s.Box("Cabin footing", o + new Vector3(0, .38f, 0), new Vector3(halfW * 2f + .2f, .36f, halfD * 2f + .2f), p.Rock);

            // Log courses, honey and bark in turn. The side logs ride half a course higher than
            // the front and back ones, the way notched corners interlock, and every log runs
            // past the corner. The front breaks for the doorway below the lintel log.
            const int courses = 7;
            float course = (wallTop - .62f) / courses;
            float reach = halfW + .2f;
            for (int i = 0; i < courses; i++)
            {
                float y = .68f + i * course;
                var log = i % 2 == 0 ? p.Wood : p.Bark;
                s.Beam("Cabin log", o + new Vector3(-reach, y, halfD), o + new Vector3(reach, y, halfD), course, log);
                for (int side = -1; side <= 1; side += 2)
                    s.Beam("Cabin log", o + new Vector3(side * halfW, y + course * .5f, -halfD - .2f),
                        o + new Vector3(side * halfW, y + course * .5f, halfD + .2f), course, log);
                if (y - course * .5f >= doorTop - .01f)
                    s.Beam("Cabin lintel log", o + new Vector3(-reach, y, -halfD), o + new Vector3(reach, y, -halfD), course, log);
                else
                    for (int side = -1; side <= 1; side += 2)
                        s.Beam("Cabin log", o + new Vector3(side * reach, y, -halfD), o + new Vector3(side * .62f, y, -halfD), course, log);
            }

            // A plank door with iron straps and a ring pull, and a step up to it.
            s.Box("Cabin door frame", o + new Vector3(0, (.56f + doorTop) * .5f, -halfD), new Vector3(1.3f, doorTop - .56f, .3f), p.Bark);
            s.Box("Cabin door", o + new Vector3(0, (.56f + doorTop) * .5f - .02f, -halfD - .17f), new Vector3(.98f, doorTop - .62f, .1f), p.Wood);
            for (int i = 0; i < 2; i++)
                s.Box("Door strap", o + new Vector3(0, .85f + i * .85f, -halfD - .23f), new Vector3(1f, .09f, .04f), p.Dark);
            s.Ball("Door ring", o + new Vector3(.3f, 1.25f, -halfD - .26f), Vector3.one * .12f, p.Gold);
            s.Box("Cabin doorstep", o + new Vector3(0, .3f, -halfD - .5f), new Vector3(1.5f, .2f, .62f), p.Rock);

            // Square windows either side, with terracotta shutters as the one warm accent
            // against the logs and the turf.
            for (int side = -1; side <= 1; side += 2)
            {
                var window = o + new Vector3(side * 1.25f, 1.45f, -halfD - .15f);
                s.Box("Cabin window frame", window, new Vector3(.78f, .74f, .1f), p.Bark);
                s.Box("Cabin window glass", window + new Vector3(0, 0, -.04f), new Vector3(.58f, .54f, .06f), p.Water);
                s.Box("Window mullion", window + new Vector3(0, 0, -.08f), new Vector3(.06f, .54f, .04f), p.Wood);
                s.Box("Cabin shutter", window + new Vector3(side * .54f, 0, -.02f), new Vector3(.28f, .78f, .08f), p.Roof);
            }

            // The kit gable has its eaves at 2.8 and its ridge at 4.5 (half 2.35 by 1.95). Every
            // number above the walls comes from the per-axis scale, so the eaves land on the top
            // log and the gable boards never poke out through the turf.
            var roofScale = new Vector3((halfW + .5f) / 2.35f, .72f, (halfD + .45f) / 1.95f);
            float lift = wallTop - 2.8f * roofScale.y;
            float ridge = 4.5f * roofScale.y + lift;
            float roofHalfW = 2.35f * roofScale.x, roofHalfD = 1.95f * roofScale.z;
            s.MeshObject("Cabin turf roof", s.GableRoof(), o + Vector3.up * lift, roofScale, Quaternion.identity, p.Leaf);
            for (int step = 0; step < 5; step++)
            {
                float t = (step + .5f) / 5f;
                float top = Mathf.Min(t + .1f, .98f);
                s.Box("Cabin gable boards", o + new Vector3(0, Mathf.Lerp(wallTop, ridge, t), 0),
                    new Vector3(Mathf.Min(halfW * 2f, roofHalfW * 2f * (1f - top) * .94f), (ridge - wallTop) / 5f, halfD * 2f), p.Wood);
            }
            for (int side = -1; side <= 1; side += 2)
                s.Beam("Cabin barge board", o + new Vector3(side * roofHalfW, wallTop, -roofHalfD - .04f),
                    o + new Vector3(0, ridge, -roofHalfD - .04f), .2f, p.Bark);
            s.Beam("Cabin ridge log", o + new Vector3(0, ridge + .02f, -roofHalfD), o + new Vector3(0, ridge + .02f, roofHalfD), .22f, p.Bark);
            // Grass grows on a turf roof: a few tufts and daisies along the ridge.
            for (int i = 0; i < 4; i++)
            {
                var at = o + new Vector3((i % 2 == 0 ? -.35f : .3f), ridge - .12f, -roofHalfD + .5f + i * .95f);
                if (i == 2) Daisy(at, .9f); else Tuft(at, 1.3f);
            }

            // A fieldstone chimney up the east wall.
            s.Box("Cabin chimney", o + new Vector3(halfW + .32f, 1.85f, .4f), new Vector3(.75f, 3.7f, .9f), p.Rock);
            s.Box("Cabin chimney cap", o + new Vector3(halfW + .32f, 3.75f, .4f), new Vector3(.9f, .18f, 1.05f), p.Bark);

            // Firewood stacked against the west wall and a chopping block with its axe: the
            // cabin is the one home here that heats itself.
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 4 - row; i++)
                {
                    var end = o + new Vector3(-reach - .05f, .33f + row * .25f, -1.05f + (i + row * .5f) * .3f);
                    s.Beam("Firewood", end, end + new Vector3(-.7f, 0, 0), .26f, (i + row) % 2 == 0 ? p.Wood : p.Bark);
                }
            var block = o + new Vector3(-2.5f, 0, -2.4f);
            s.Cylinder("Chopping block", block + new Vector3(0, .42f, 0), new Vector3(.62f, .22f, .62f), p.Bark);
            s.Beam("Axe handle", block + new Vector3(.05f, .62f, 0), block + new Vector3(.32f, 1.25f, .05f), .07f, p.Wood);
            s.Box("Axe head", block + new Vector3(.02f, .66f, 0), new Vector3(.12f, .2f, .3f), p.Rock);
            Flowers(o + new Vector3(1.9f, .2f, -halfD - .55f), p.Flower);

            // Flagstones from the doorstep to the door point, then stepping stones down toward the
            // farm, round the corner tree of the village green.
            s.Slab("Cabin flagstones", new Vector3(door.x, .06f, (door.y - .8f + o.z - halfD - .8f) * .5f),
                new Vector3(1.9f, .12f, o.z - halfD - door.y), p.Path);
            for (int i = 0; i < 6; i++)
            {
                var at = new Vector3(door.x + .8f * i, .035f, door.y - 1.3f - i * 1.05f);
                s.Slab("Cabin path stone", at, new Vector3(.9f - (i % 2) * .15f, .07f, .7f), i % 3 == 1 ? p.Rock : p.Path);
            }
        }

        private void Well(Vector3 o)
        {
            // Chibi proportions: a stubby stone wall, a big friendly roof, and visible water.
            // The authored gable mesh spans y 2.8-4.5 in mesh space, so its eaves sit
            // ~1.456 m above the placement origin at .52 scale; placing at .54 lands them on
            // the post tops instead of in the sky.
            s.Cylinder("Well wall", o + new Vector3(0, .36f, 0), new Vector3(2.1f, .72f, 2.1f), p.Rock);
            s.Cylinder("Well water", o + new Vector3(0, .76f, 0), new Vector3(1.7f, .12f, 1.7f), p.WaterBody);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Well post", o + new Vector3(side * .78f, 1.34f, 0), new Vector3(.18f, 1.32f, .18f), p.Wood);
            s.MeshObject("Well roof", s.GableRoof(), o + new Vector3(0, .54f, 0),
                new Vector3(.52f, .52f, .52f), Quaternion.identity, p.Roof);
            s.Beam("Well crank", o + new Vector3(-.8f, 1.98f, 0), o + new Vector3(.8f, 1.98f, 0), .1f, p.Wood);
            s.Beam("Well rope", o + new Vector3(0, 1.98f, 0), o + new Vector3(.42f, 1.5f, 0), .035f, p.White);
            if (models.Spawn("Survival/bucket", s.Parent, o + new Vector3(.42f, 1.18f, 0), 0f, .4f) == null)
                s.Ball("Well bucket", o + new Vector3(.42f, 1.32f, 0), Vector3.one * .34f, p.Wood);
            // Pots and a spilled barrel at the foot of the well: the square's water point is
            // where the village leaves its vessels.
            models.Fit("Nature/pot_large", s.Parent, o + new Vector3(-1.75f, 0, -1.05f), 35f,
                new Vector3(.7f, .6f, .7f));
            models.Spawn("Survival/barrel", s.Parent, o + new Vector3(1.85f, 0, 1.15f), -18f, .95f);
        }

        private void QuestBoard(Vector3 o)
        {
            for (int side = -1; side <= 1; side += 2)
                s.Box("Quest board post", o + new Vector3(side * 1.1f, .95f, 0), new Vector3(.2f, 1.9f, .2f), p.Wood);
            s.Box("Quest board", o + new Vector3(0, 1.8f, 0), new Vector3(2.6f, 1.2f, .14f), p.Wood);
            for (int i = 0; i < 3; i++)
                s.Box("Pinned notice", o + new Vector3(-.8f + i * .8f, 1.85f, -.1f),
                    new Vector3(.5f, .6f, .03f), i == 1 ? p.Flower : p.White);
            s.Box("Board roof", o + new Vector3(0, 2.45f, 0), new Vector3(3f, .14f, .84f), p.Roof);
        }

        private void LanternPost(Vector3 o)
        {
            if (models.Spawn("Town/lantern", s.Parent, o, (o.x * 31f + o.z * 17f) % 360f, 2.3f) != null)
            {
                // The glow is the valley's own: the kit lantern is unlit geometry, and a warm
                // ball inside the housing is what makes the square read as lived in at dusk.
                s.Ball("Lantern glow", o + Vector3.up * 1.95f, Vector3.one * .22f, p.Gold);
                return;
            }
            s.Box("Lantern post", o + Vector3.up * .9f, new Vector3(.16f, 1.7f, .16f), p.Wood);
            s.Ball("Lantern glow", o + Vector3.up * 1.8f, Vector3.one * .3f, p.Gold);
            s.Box("Lantern post cap", o + Vector3.up * 1.75f, new Vector3(.2f, .08f, .2f), p.Wood);
        }

        private void VillageTree(Vector3 o, float scale)
        {
            // Town trees are the kit's own clipped ones: a square's trees are planted and
            // pruned, and they should not look like the wild ones on the ridge.
            var pick = Mathf.Abs(Mathf.RoundToInt(o.x * 7f + o.z * 13f)) % 3;
            var model = pick == 0 ? "Town/tree-high-round" : pick == 1 ? "Town/tree" : "Town/tree-crooked";
            if (models.Spawn(model, s.Parent, o, (o.x * 23f + o.z * 11f) % 360f, 5.2f * scale) != null) return;
            s.Beam("Tree trunk", o, o + new Vector3(.1f, 2.5f, 0) * scale, .32f * scale, p.Bark);
            Vector3 crown = o + Vector3.up * 2.8f * scale;
            s.Facet("Canopy underside", crown + Vector3.down * .4f * scale, new Vector3(1.8f, 1.1f, 1.75f) * scale,
                p.LeafDeep, null, false, 1);
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 2.39996f;
                float ring = i == 0 ? 0f : .8f;
                var at = crown + new Vector3(Mathf.Cos(angle) * ring, (i % 3) * .2f - .2f, Mathf.Sin(angle) * ring) * scale;
                float size = (i == 0 ? 1.4f : 1f + (i % 3) * .1f) * scale;
                var tone = i % 3 == 0 ? p.LeafDeep : i % 3 == 1 ? p.Leaf : p.LeafLight;
                var clump = s.Facet("Leaf clump", at,
                    new Vector3(size * 1.02f, size * (.76f + (i % 3) * .08f), size * .97f), tone, null, false, i % 3);
                clump.localRotation = Quaternion.Euler(0f, i * 71f, 0f);
            }
            s.Facet("Sunlit crown", crown + new Vector3(.4f, .8f, .15f) * scale,
                new Vector3(1.1f, .75f, 1f) * scale, p.LeafLight, null, false, 0);
        }

        private void VillageScatter(Vector3 center)
        {
            // Seeded scatter so the village green has the same foreground busy-ness as the
            // homestead meadow, without blocking the cottages or the board.
            uint seed = 20261023u;
            var rng = new VillageScatterRng(seed);
            for (int i = 0; i < 260; i++)
            {
                var at = new Vector3(rng.Range(-13f, 13f), 0, rng.Range(-12f, 13f));
                // Keep scatter off the cottages, the well and the board.
                if (at.y > 3f && at.x > -4f && at.x < 4f) continue;
                if ((at - new Vector3(-9f, 0, 5f)).sqrMagnitude < 6f) continue;
                if ((at - new Vector3(8f, 0, 7f)).sqrMagnitude < 5f) continue;
                if ((at - new Vector3(-7f, 0, -7f)).sqrMagnitude < 4.5f) continue;
                if ((at - new Vector3(0f, 0, 1f)).sqrMagnitude < 4f) continue;
                if ((at - new Vector3(6f, 0, -4f)).sqrMagnitude < 4f) continue;
                if (rng.Next() < .15f) continue;
                Tuft(at, rng.Range(.4f, .7f));
            }
            for (int i = 0; i < 50; i++)
            {
                var at = new Vector3(rng.Range(-13f, 13f), 0, rng.Range(-12f, 13f));
                if (at.y > 3f && at.x > -4f && at.x < 4f) continue;
                if ((at - new Vector3(-9f, 0, 5f)).sqrMagnitude < 6f) continue;
                if ((at - new Vector3(8f, 0, 7f)).sqrMagnitude < 5f) continue;
                if ((at - new Vector3(-7f, 0, -7f)).sqrMagnitude < 4.5f) continue;
                if ((at - new Vector3(0f, 0, 1f)).sqrMagnitude < 4f) continue;
                if ((at - new Vector3(6f, 0, -4f)).sqrMagnitude < 4f) continue;
                Daisy(at, rng.Range(.8f, 1.2f));
            }
            for (int i = 0; i < 60; i++)
            {
                var at = new Vector3(rng.Range(-13f, 13f), 0, rng.Range(-12f, 13f));
                if (at.y > 3f && at.x > -4f && at.x < 4f) continue;
                if ((at - new Vector3(-9f, 0, 5f)).sqrMagnitude < 6f) continue;
                if ((at - new Vector3(8f, 0, 7f)).sqrMagnitude < 5f) continue;
                if ((at - new Vector3(-7f, 0, -7f)).sqrMagnitude < 4.5f) continue;
                if ((at - new Vector3(0f, 0, 1f)).sqrMagnitude < 4f) continue;
                if ((at - new Vector3(6f, 0, -4f)).sqrMagnitude < 4f) continue;
                if (rng.Next() < .55f) continue;
                s.Diamond("Pebble", at + Vector3.up * .04f, new Vector3(rng.Range(.14f, .36f), rng.Range(.08f, .18f), rng.Range(.14f, .3f)),
                    rng.Next() < .3f ? p.Ivory : p.Rock);
            }
        }

        private void Flowers(Vector3 o, Material petals)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector3 stem = o + new Vector3((i - 1) * .22f, .24f + .05f * (i % 2), .1f * (i % 2));
                s.Beam("Flower stem", o + new Vector3(stem.x - o.x, 0, stem.z - o.z), stem, .045f, p.Leaf);
                for (int petal = 0; petal < 5; petal++)
                {
                    float angle = petal * Mathf.PI * 2f / 5f + i;
                    var petalTransform = s.Diamond("Flower petals", stem + new Vector3(Mathf.Cos(angle) * .1f, .02f, Mathf.Sin(angle) * .1f),
                        new Vector3(.13f, .03f, .09f), petals);
                    petalTransform.localRotation = Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0);
                }
                s.Diamond("Flower heart", stem + Vector3.up * .04f, Vector3.one * .06f, p.Gold);
            }
        }

        private void Tuft(Vector3 o, float scale)
        {
            for (int i = 0; i < 4; i++)
            {
                var blade = s.Diamond("Grass blade", o + new Vector3((i - 1.5f) * .07f * scale, .1f * scale, (i % 2) * .06f),
                    new Vector3(.07f, .22f, .03f) * scale, p.LeafLight);
                int x = Mathf.RoundToInt(o.x * 32f), z = Mathf.RoundToInt(o.z * 32f);
                float rotation = WorldGen.Unit(Seed, x + i * 31, z - i * 17, 23) * 360f;
                blade.localRotation = Quaternion.Euler(0, rotation, (i - 1.5f) * 12f);
            }
        }

        private void Daisy(Vector3 o, float scale)
        {
            s.Beam("Daisy stem", o, o + Vector3.up * .22f * scale, .028f, p.Leaf);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * Mathf.PI * 2f / 5f;
                var petal = s.Diamond("Daisy petal", o + new Vector3(Mathf.Cos(angle) * .09f, .24f, Mathf.Sin(angle) * .09f) * scale,
                    new Vector3(.1f, .026f, .07f) * scale, p.White);
                petal.localRotation = Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0);
            }
            s.Diamond("Daisy heart", o + Vector3.up * .25f * scale, new Vector3(.07f, .05f, .07f) * scale, p.Gold);
        }

        private void Barrel(Vector3 o, float size)
        {
            s.Cylinder("Barrel", o + Vector3.up * size, Vector3.one * size * 2f, p.Wood);
            for (int band = 0; band < 2; band++)
                s.Cylinder("Barrel band", o + Vector3.up * (size * (.55f + band * .9f)), new Vector3(size * 2.08f, size * .08f, size * 2.08f), p.Dark);
            s.Ball("Barrel lid", o + Vector3.up * (size * 2.02f), new Vector3(size * 1.9f, size * .1f, size * 1.9f), p.Wood);
        }

        // A tiny seeded RNG so the village scatter is deterministic and the same world
        // reappears on every run.
        private struct VillageScatterRng
        {
            private uint state;
            public VillageScatterRng(uint seed) { state = seed == 0 ? 1u : seed; }
            public float Next()
            {
                state = unchecked(state * 1664525u + 1013904223u);
                return (state >> 8) / 16777215f;
            }
            public float Range(float min, float max) => min + (max - min) * Next();
        }

        // ---- streamed props ----

        private void Tree(Transform parent, Vector3 o, float scale)
        {
            // Seven silhouettes keyed off the position: a ridge of woodland needs variety more
            // than it needs any one perfect tree, and the chunk merges them all into one mesh.
            var pick = Mathf.Abs(Mathf.RoundToInt(o.x * 13f + o.z * 7f)) % 7;
            var model = pick == 0 ? "Nature/tree_default" : pick == 1 ? "Nature/tree_oak"
                : pick == 2 ? "Nature/tree_detailed" : pick == 3 ? "Nature/tree_thin"
                : pick == 4 ? "Nature/tree_fat" : pick == 5 ? "Nature/tree_pineTallA" : "Nature/tree_blocks";
            if (models.Spawn(model, parent, o, (o.x * 29f + o.z * 17f) % 360f, 5.6f * scale) != null) return;

            // Painted diorama style: dark underside, layered clumps, sunlit crown with more character
            s.Beam("Tree trunk", o, o + new Vector3(.08f, 2.8f, 0) * scale, .36f * scale, p.Bark, parent);
            Vector3 crown = o + Vector3.up * 3.2f * scale;
            // Faceted clumps: flat normals give every plane its own value, and the per-clump
            // rotation varies the outline so the canopy is a lumpy mass, not a smooth ball.
            s.Facet("Canopy underside", crown + Vector3.down * .5f * scale, new Vector3(2.2f, 1.3f, 2.1f) * scale,
                p.LeafDeep, parent, false, 1);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 1.2566f;
                float ring = i == 0 ? 0f : .9f;
                var at = crown + new Vector3(Mathf.Cos(angle) * ring, (i % 3) * .25f - .25f, Mathf.Sin(angle) * ring) * scale;
                float size = (i == 0 ? 1.7f : 1.1f + (i % 3) * .15f) * scale;
                // Three leaf shades only: the olive swatch went black in shade and punched holes
                // in the canopy silhouette instead of reading as a deeper leaf.
                var tone = i % 3 == 0 ? p.LeafDeep : i % 3 == 1 ? p.Leaf : p.LeafLight;
                var clump = s.Facet("Leaf clump", at,
                    new Vector3(size * 1.02f, size * (.78f + (i % 3) * .07f), size * .96f), tone, parent, false, i % 3);
                clump.localRotation = Quaternion.Euler(0f, i * 61f, 0f);
            }
            var sunlit = s.Facet("Sunlit crown", crown + new Vector3(.5f, 1.0f, .2f) * scale,
                new Vector3(1.3f, .95f, 1.2f) * scale, p.LeafLight, parent, false, 0);
            sunlit.localRotation = Quaternion.Euler(0f, 23f, 0f);
            var tuft = s.Facet("Crown tuft", crown + new Vector3(-.3f, .8f, .4f) * scale,
                new Vector3(.9f, .7f, .85f) * scale, p.Leaf, parent, false, 2);
            tuft.localRotation = Quaternion.Euler(0f, 148f, 0f);
        }

        private void Rock(Transform parent, Vector3 o, float scale)
        {
            var pick = Mathf.Abs(Mathf.RoundToInt(o.x * 11f + o.z * 5f)) % 4;
            var model = pick == 0 ? "Nature/rock_largeA" : pick == 1 ? "Nature/rock_largeB"
                : pick == 2 ? "Nature/stone_largeA" : "Nature/rock_tallA";
            if (models.Fit(model, parent, o, (o.x * 37f + o.z * 13f) % 360f,
                    new Vector3(2.6f, 1.5f, 2.6f) * scale) != null) return;

            var boulder = s.Facet("Boulder", o + Vector3.up * .28f * scale,
                new Vector3(1.3f, .8f, 1.1f) * scale, p.Rock, parent, false, 2);
            boulder.localRotation = Quaternion.Euler(0f, scale * 53f, 0f);
            // Moss, not cream: an ivory cap on a tan egg read as furniture in every capture.
            var moss = s.Facet("Boulder moss", o + new Vector3(.35f, .58f, -.2f) * scale,
                new Vector3(.66f, .38f, .56f) * scale, p.LeafDeep, parent, false, 1);
            moss.localRotation = Quaternion.Euler(0f, 97f + scale * 20f, 0f);
        }

        private void Flower(Transform parent, Vector3 o, float scale)
        {
            var pick = Mathf.Abs(Mathf.RoundToInt(o.x * 7f + o.z * 3f)) % 3;
            var model = pick == 0 ? "Nature/flower_redA" : pick == 1 ? "Nature/flower_yellowA"
                : "Nature/flower_purpleA";
            if (models.Fit(model, parent, o, (o.x * 41f) % 360f, new Vector3(.7f, .6f, .7f) * scale) != null)
            {
                models.Fit("Nature/grass", parent, o + new Vector3(.3f, 0, .22f) * scale,
                    (o.z * 53f) % 360f, new Vector3(.5f, .35f, .5f));
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * 2f / 4f;
                var at = o + new Vector3(Mathf.Cos(angle) * .45f, 0, Mathf.Sin(angle) * .45f) * scale;
                s.Beam("Flower stem", o, at + Vector3.up * .55f, .06f, p.Leaf, parent);
                s.Ball("Flower head", at + Vector3.up * .58f, new Vector3(.26f, .18f, .26f) * scale,
                    i % 2 == 0 ? p.Flower : p.Gold, parent);
            }
        }

        private void Crystal(Transform parent, Vector3 o, float scale)
        {
            // One tall spike with shorter shards leaning away from the root: a formation, not a
            // row of plates. The faceted mesh carries the silhouette; the cluster stays inside
            // roughly one and a half metres so it can never straddle the avatar or the lens.
            for (int i = 0; i < 5; i++)
            {
                bool spine = i == 0;
                float spin = i * 71f;
                float lean = spine ? 0f : 16f + i * 3f;
                float height = (spine ? 1.45f : .95f - (i - 1) * .1f) * scale;
                float spread = spine ? 0f : .27f * scale;
                var at = o + new Vector3(Mathf.Sin(spin * Mathf.Deg2Rad) * spread, height * .5f,
                    Mathf.Cos(spin * Mathf.Deg2Rad) * spread);
                var shard = s.Crystal("Crystal shard", at, new Vector3(.55f * scale, height, .55f * scale),
                    i % 2 == 0 ? p.Water : p.Gold, parent);
                shard.localRotation = Quaternion.Euler(lean, spin, lean * .4f);
            }
        }

        private void Reed(Transform parent, Vector3 o, float scale)
        {
            if (models.Fit("Nature/grass_leafsLarge", parent, o, (o.x * 23f + o.z * 31f) % 360f,
                    new Vector3(1.1f, 1.3f, 1.1f) * scale) != null)
                return;
            for (int i = 0; i < 3; i++)
            {
                var at = o + new Vector3((i - 1) * .28f, 0, (i % 2) * .22f) * scale;
                s.Beam("Reed stalk", at, at + Vector3.up * (1.5f - i * .15f) * scale, .06f, p.Leaf, parent);
                s.Ball("Reed plume", at + Vector3.up * (1.55f - i * .15f) * scale, new Vector3(.16f, .42f, .16f),
                    p.Hat, parent);
            }
        }

        private void Mushroom(Transform parent, Vector3 o, float scale)
        {
            var tan = Mathf.Abs(Mathf.RoundToInt(o.x * 5f + o.z * 9f)) % 2 == 0;
            if (models.Fit(tan ? "Nature/mushroom_tanGroup" : "Nature/mushroom_redGroup", parent, o,
                    (o.x * 61f) % 360f, new Vector3(.8f, .55f, .8f) * scale) != null)
                return;
            s.Cylinder("Mushroom stem", o + Vector3.up * .22f * scale, new Vector3(.16f, .44f, .16f), p.Ivory, parent);
            s.Ball("Mushroom cap", o + Vector3.up * .5f * scale, new Vector3(.55f, .3f, .55f) * scale, p.Flower, parent);
        }

        private void Stump(Transform parent, Vector3 o, float scale)
        {
            var mossy = Mathf.Abs(Mathf.RoundToInt(o.x * 3f + o.z * 11f)) % 3;
            var model = mossy == 0 ? "Nature/stump_round" : mossy == 1 ? "Nature/stump_old" : "Nature/log";
            if (models.Fit(model, parent, o, (o.x * 19f + o.z * 43f) % 360f,
                    new Vector3(1.5f, .9f, 1.5f) * scale) != null) return;
            s.Cylinder("Stump", o + Vector3.up * .3f * scale, new Vector3(.9f, .6f, .9f) * scale, p.Wood, parent);
            s.Cylinder("Stump rings", o + Vector3.up * .62f * scale, new Vector3(.82f, .04f, .82f) * scale, p.Hat, parent);
        }

        public void Dispose()
        {
            foreach (var chunk in chunks.Values) Object.Destroy(chunk);
            chunks.Clear();
        }
    }
}
