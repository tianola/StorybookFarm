using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Draws what the server says is on the property: each placed decoration where it stands, and the
    // property line as a ring of gold-capped posts while the farmer is in build mode. It mirrors the
    // snapshot and never decides anything; ids that vanish from the snapshot are taken down.
    public sealed class FarmDecor
    {
        // The boundary is a circle in grid cells around (0, 0.5) cells, the same test the server's
        // FarmUpgrades.InsideLand uses, so the posts sit exactly on the line the rules enforce.
        public const float CenterZ = 1.5f;
        public const float PostSpacing = 2f;

        private readonly FarmShapes s;
        private readonly StorybookPalette p;
        private readonly ModelLibrary models;
        private readonly Transform root;
        private readonly Dictionary<int, Placed> placed = new Dictionary<int, Placed>();
        private Transform container, line;
        private float lineRadius = -1f;

        private sealed class Placed
        {
            public string Kind; public float X, Z; public GameObject Object;
        }

        public FarmDecor(FarmShapes shapes, StorybookPalette palette, ModelLibrary library, Transform root)
        {
            s = shapes; p = palette; models = library; this.root = root;
        }

        public int Count => placed.Count;

        // Which ids to build and which to take down to match the snapshot. A decoration whose kind or
        // place changed under the same id counts as both, so a stale model never lingers.
        public static void Diff(IDictionary<int, (string Kind, float X, float Z)> have, DecorSnapshot[] want,
            List<DecorSnapshot> add, List<int> remove)
        {
            var wanted = new HashSet<int>();
            if (want != null)
            {
                foreach (var d in want)
                {
                    wanted.Add(d.id);
                    if (!have.TryGetValue(d.id, out var now) || now.Kind != d.kind ||
                        Mathf.Abs(now.X - d.x) > .01f || Mathf.Abs(now.Z - d.z) > .01f)
                        add.Add(d);
                }
            }
            foreach (var pair in have)
                if (!wanted.Contains(pair.Key) || add.Exists(a => a.id == pair.Key)) remove.Add(pair.Key);
        }

        // Posts on the circle, evenly spaced, at least four so a tiny radius still reads as a ring.
        public static Vector2[] BoundaryPosts(float radius, float centerZ = CenterZ)
        {
            if (radius <= 0f) return new Vector2[0];
            var count = Mathf.Max(4, Mathf.RoundToInt(2f * Mathf.PI * radius / PostSpacing));
            var posts = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var angle = i * Mathf.PI * 2f / count;
                posts[i] = new Vector2(Mathf.Cos(angle) * radius, centerZ + Mathf.Sin(angle) * radius);
            }
            return posts;
        }

        public void Apply(PropertySnapshot property)
        {
            if (property == null) return;
            var have = new Dictionary<int, (string, float, float)>();
            foreach (var pair in placed) have[pair.Key] = (pair.Value.Kind, pair.Value.X, pair.Value.Z);
            var add = new List<DecorSnapshot>(); var remove = new List<int>();
            Diff(have, property.decor, add, remove);
            foreach (var id in remove)
            {
                if (placed.TryGetValue(id, out var gone)) Gone(gone.Object);
                placed.Remove(id);
            }
            foreach (var d in add) Build(d);
        }

        // The ring is built once per radius and only shown while placing, so the open farm stays clean.
        public void SetBoundary(PropertySnapshot property, bool visible)
        {
            if (property == null || property.landRadius <= 0f) visible = false;
            if (visible && !Mathf.Approximately(lineRadius, property.landRadius)) BuildLine(property.landRadius);
            if (line != null && line.gameObject.activeSelf != visible) line.gameObject.SetActive(visible);
        }

        // Tooling and edit-mode tests run outside play mode, where Destroy is an error.
        private static void Gone(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }

        private Transform Container()
        {
            if (container == null)
            {
                container = new GameObject("Property decor").transform;
                container.SetParent(root, false);
            }
            return container;
        }

        private void BuildLine(float radius)
        {
            if (line != null) Gone(line.gameObject);
            line = new GameObject("Property line").transform;
            line.SetParent(Container(), false);
            foreach (var post in BoundaryPosts(radius))
            {
                s.Cylinder("Boundary post", new Vector3(post.x, .6f, post.y), new Vector3(.18f, .6f, .18f), p.Wood, line);
                s.Ball("Boundary cap", new Vector3(post.x, 1.32f, post.y), new Vector3(.32f, .32f, .32f), p.Ivory, line);
            }
            s.CombineBranch(line);
            lineRadius = radius;
        }

        private void Build(DecorSnapshot d)
        {
            var group = new GameObject("Decor " + d.kind + " " + d.id).transform;
            group.SetParent(Container(), false);
            group.localPosition = new Vector3(d.x, 0f, d.z);
            switch (d.kind)
            {
                case "hedge": Hedge(group); break;
                case "lantern": Lantern(group); break;
                case "flowerbed": FlowerBed(group); break;
                case "scarecrow": Scarecrow(group); break;
                case "bench": Bench(group); break;
                case "fountain": Fountain(group); break;
                default: s.Box("Decoration", new Vector3(0, .3f, 0), new Vector3(.6f, .6f, .6f), p.Gold, group); break;
            }
            s.CombineBranch(group);
            if (placed.TryGetValue(d.id, out var old)) Gone(old.Object);
            placed[d.id] = new Placed { Kind = d.kind, X = d.x, Z = d.z, Object = group.gameObject };
        }

        private void Hedge(Transform g)
        {
            if (models != null && models.Has("Town/hedge")) { models.Fit("Town/hedge", g, Vector3.zero, 0f, new Vector3(2.2f, .9f, .9f)); return; }
            s.Box("Hedge", new Vector3(0, .4f, 0), new Vector3(2.2f, .8f, .8f), p.LeafDeep, g);
        }

        private void Lantern(Transform g)
        {
            if (models != null && models.Has("Town/lantern")) { models.Spawn("Town/lantern", g, Vector3.zero, 0f, 2.1f); return; }
            s.Cylinder("Lantern post", new Vector3(0, .8f, 0), new Vector3(.12f, .8f, .12f), p.Wood, g);
            s.Ball("Lantern glow", new Vector3(0, 1.75f, 0), new Vector3(.34f, .44f, .34f), p.Gold, g);
        }

        private void FlowerBed(Transform g)
        {
            s.Box("Flower bed soil", new Vector3(0, .12f, 0), new Vector3(1.9f, .24f, 1.0f), p.Soil, g);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Flower bed edge", new Vector3(0, .16f, side * .52f), new Vector3(2.0f, .2f, .1f), p.Wood, g);
            var kit = new[] { "Nature/flower_redA", "Nature/flower_yellowA", "Nature/flower_purpleA" };
            if (models != null && models.Has(kit[0]))
            {
                // Kit flowers, scaled to the same height the cottage window boxes use.
                for (int i = 0; i < 5; i++)
                    models.Spawn(kit[i % kit.Length], g, new Vector3(-.76f + i * .38f, .22f, i % 2 == 0 ? -.18f : .18f), i * 70f, .38f);
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                var x = -.76f + i * .38f;
                var z = (i % 2 == 0 ? -.18f : .18f);
                s.Cylinder("Flower stem", new Vector3(x, .38f, z), new Vector3(.04f, .15f, .04f), p.Leaf, g);
                s.Diamond("Flower head", new Vector3(x, .56f, z), new Vector3(.24f, .14f, .24f), i % 2 == 0 ? p.Flower : p.Gold, g);
            }
        }

        private void Scarecrow(Transform g)
        {
            s.Cylinder("Scarecrow pole", new Vector3(0, .9f, 0), new Vector3(.1f, .9f, .1f), p.Wood, g);
            s.Box("Scarecrow arms", new Vector3(0, 1.3f, 0), new Vector3(1.3f, .1f, .1f), p.Wood, g);
            s.Box("Scarecrow coat", new Vector3(0, 1.1f, 0), new Vector3(.5f, .6f, .3f), p.Denim, g);
            s.Ball("Scarecrow head", new Vector3(0, 1.72f, 0), new Vector3(.36f, .36f, .36f), p.Gold, g);
            s.Cylinder("Scarecrow hat brim", new Vector3(0, 1.88f, 0), new Vector3(.6f, .03f, .6f), p.Hat, g);
            s.Cone("Scarecrow hat", new Vector3(0, 2.02f, 0), new Vector3(.4f, .26f, .4f), p.Hat, g);
        }

        private void Bench(Transform g)
        {
            s.Box("Bench seat", new Vector3(0, .5f, 0), new Vector3(1.7f, .12f, .55f), p.Wood, g);
            s.Box("Bench back", new Vector3(0, .85f, -.24f), new Vector3(1.7f, .5f, .1f), p.Wood, g);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Bench leg", new Vector3(side * .72f, .25f, 0), new Vector3(.12f, .5f, .5f), p.Timber, g);
        }

        private void Fountain(Transform g)
        {
            s.Cylinder("Fountain basin", new Vector3(0, .25f, 0), new Vector3(2.4f, .25f, 2.4f), p.Ivory, g);
            s.Cylinder("Fountain water", new Vector3(0, .52f, 0), new Vector3(2.1f, .02f, 2.1f), p.Water, g);
            s.Cylinder("Fountain pillar", new Vector3(0, .85f, 0), new Vector3(.4f, .6f, .4f), p.Ivory, g);
            s.Cylinder("Fountain dish", new Vector3(0, 1.5f, 0), new Vector3(1.1f, .08f, 1.1f), p.Ivory, g);
            s.Ball("Fountain spout", new Vector3(0, 1.75f, 0), new Vector3(.36f, .5f, .36f), p.Water, g);
        }
    }
}
