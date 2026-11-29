using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace StorybookFarm.Client
{
    // The locked storybook material set. Every surface is either a hand-painted atlas quadrant
    // (plaster, terracotta, timber) or a generated painted tile (meadow, soil, path, stone,
    // foliage, water, cloth). Colours are the GDD §1.6.2 swatches; tints are converted to linear
    // space so the linear-colour project renders them as authored instead of washed out.
    public sealed class StorybookPalette
    {
        private readonly List<Material> owned = new List<Material>();

        public Material Grass, GrassLight, Leaf, LeafDeep, LeafLight, LightLeaf, Moss, Bark;
        public Material Ivory, Wood, Timber, Roof, Soil, Path, Rock;
        public Material Skin, Hair, Denim, Hat, Dark, Flower, Gold, Water, White;
        public Material WaterBody;

        public StorybookPalette(Shader shader)
        {
            Texture2D atlas = Resources.Load<Texture2D>("Storybook/MaterialAtlas");
            if (!atlas) throw new System.InvalidOperationException("Storybook/MaterialAtlas texture is missing.");

                        // Tints are deliberately under 1: the painted tiles already carry the hue, and the
            // ACES grade plus a 1.35 sun clips anything brighter into neon plastic.
            // The meadow is deliberately duller and warmer than the foliage above it. Kit canopies
            // carry their own green, and when the ground matched them a forest read as one flat
            // sheet of lime with tree shapes cut out of it.
            Grass = Painted(shader, SurfaceKind.Meadow, "Storybook meadow", new Color(.66f, .74f, .45f), 7f);
            GrassLight = Painted(shader, SurfaceKind.Meadow, "Sunlit meadow", new Color(.76f, .81f, .50f), 6f);
            Leaf = Painted(shader, SurfaceKind.Foliage, "Leaf mid", new Color(.94f, .98f, .88f), 1.1f);
            LeafDeep = Painted(shader, SurfaceKind.Foliage, "Leaf shade", new Color(.68f, .75f, .60f), 1f);
            LeafLight = Painted(shader, SurfaceKind.Foliage, "Leaf sunlit", new Color(.96f, 1.0f, .84f), 1.2f);
            LightLeaf = LeafLight;
            Moss = Painted(shader, SurfaceKind.Foliage, "Moss", new Color(.42f, .50f, .30f), 2.4f);
            // Light enough to stay brown in shade: at the old value every kit trunk went to
            // near-black against the canopy and the wood lost its verticals.
            Bark = Painted(shader, SurfaceKind.Stone, "Bark", new Color(.72f, .54f, .38f), 2f);
            Soil = Painted(shader, SurfaceKind.Soil, "Tilled earth", Color.white, 1.4f);
            Path = Painted(shader, SurfaceKind.Path, "Cream stone path", new Color(.96f, .93f, .86f), 3f);
            Rock = Painted(shader, SurfaceKind.Stone, "Warm stone", Color.white, 1f);
            Water = Painted(shader, SurfaceKind.Water, "Slow water", new Color(.78f, .88f, .92f), 6f);
            // The open water (the pond) is the one material that behaves like water: an extra
            // smooth lit surface that catches the sun and the sky's ambient probe. Glass keeps
            // its own neutral cool material.
            WaterBody = Painted(shader, SurfaceKind.Water, "Pond water", new Color(.60f, .78f, .86f), 9f);
            WaterBody.SetFloat("_Smoothness", .94f);
            WaterBody.SetFloat("_Metallic", .04f);
            Gold = Painted(shader, SurfaceKind.Produce, "Golden produce", new Color(.95f, .68f, .22f), 1.2f);

            Ivory = Atlas(shader, atlas, 1, "Limewash plaster", Color.white);
            Wood = Atlas(shader, atlas, 3, "Honey timber", new Color(1f, .97f, .93f));
            Timber = Wood;
            Roof = Atlas(shader, atlas, 2, "Terracotta tiles", new Color(1f, .98f, .96f));
            Skin = Atlas(shader, atlas, 1, "Painted skin", new Color(.98f, .78f, .64f));
            Flower = Atlas(shader, atlas, 1, "Rose petals", new Color(1f, .45f, .42f));
            Hair = Atlas(shader, atlas, 3, "Chestnut hair", new Color(.34f, .25f, .19f));

            Denim = Cloth(shader, "Denim", new Color(.34f, .58f, .71f), 2f);
            Hat = Cloth(shader, "Straw hat", new Color(1f, .93f, .60f), 3f);
            White = Cloth(shader, "Linen", new Color(1f, .99f, .95f), 2f);
            Dark = Cloth(shader, "Ink", new Color(.24f, .27f, .26f), 1f);
        }

        private Material Painted(Shader shader, SurfaceKind kind, string name, Color tint, float tile)
        {
            string resource = "Storybook/Painted/" + kind.ToString().ToLowerInvariant();
            var texture = Resources.Load<Texture2D>(resource);
            if (!texture)
                throw new System.InvalidOperationException(resource +
                    " is missing - run -executeMethod StorybookFarm.EditorBuild.StorybookPaintPass.Generate");
            var material = Make(shader, texture, name, tint, new Vector2(tile, tile), Vector2.zero);
            return material;
        }

        private Material Cloth(Shader shader, string name, Color tint, float tile) =>
            Painted(shader, SurfaceKind.Cloth, name, tint, tile);

        private Material Atlas(Shader shader, Texture2D atlas, int quadrant, string name, Color tint) =>
            Make(shader, atlas, name, tint, new Vector2(.498f, .498f),
                new Vector2(quadrant % 2 == 0 ? .001f : .501f, quadrant < 2 ? .501f : .001f));

        private Material Make(Shader shader, Texture2D texture, string name, Color tint, Vector2 scale, Vector2 offset)
        {
            var material = new Material(shader) { name = name, enableInstancing = true };
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", scale);
            material.SetTextureOffset("_BaseMap", offset);
            material.SetColor("_BaseColor", Linear(tint));
            material.SetFloat("_Smoothness", .06f);
            material.SetFloat("_Metallic", 0f);
            owned.Add(material);
            return material;
        }

        // Material colours are consumed as linear values; authoring them in sRGB keeps the
        // swatches on screen the same as the swatches in the document.
        private static Color Linear(Color color)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear) return color;
            var linear = color.linear;
            linear.a = color.a;
            return linear;
        }

        public void Dispose() { foreach (var material in owned) DestroyNow(material); }

        // The palette is also built by editor tests and tooling, where Destroy is an error.
        internal static void DestroyNow(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
    }

    // Shared meshes and materials; only static scenery is combined, once, at startup.
    public sealed class FarmShapes
    {
        private readonly Dictionary<PrimitiveType, Mesh> primitives = new Dictionary<PrimitiveType, Mesh>();
        private readonly List<Mesh> ownedMeshes = new List<Mesh>();
        private readonly Dictionary<Material, List<CombineInstance>> batches = new Dictionary<Material, List<CombineInstance>>();
        private readonly List<GameObject> sources = new List<GameObject>();
        private readonly Transform root;
        // Builders that own a subtree can route every default-parent prop into it, which is what
        // lets the authored world be batched instead of leaving hundreds of single-prop meshes.
        private Transform fallback;
        private readonly Mesh rounded, diamond, cone, shard;
        private readonly Mesh[] facets;

        public FarmShapes(Transform root)
        {
            this.root = root;
            rounded = RoundedBox(); ownedMeshes.Add(rounded);
            diamond = Octahedron(); ownedMeshes.Add(diamond);
            cone = Cone(10); ownedMeshes.Add(cone);
            shard = CrystalShard(); ownedMeshes.Add(shard);
            // Three deterministic facet variants: foliage, rock and a lumpier rock. Shared
            // meshes keep the canopy cost flat no matter how many trees a chunk streams in.
            facets = new[] { FacetedBall(17, .11f), FacetedBall(41, .15f), FacetedBall(73, .21f) };
            foreach (var facet in facets) ownedMeshes.Add(facet);
            foreach (var type in new[] { PrimitiveType.Sphere, PrimitiveType.Cylinder, PrimitiveType.Capsule, PrimitiveType.Cube })
            {
                var source = GameObject.CreatePrimitive(type);
                source.SetActive(false);
                primitives.Add(type, source.GetComponent<MeshFilter>().sharedMesh);
                // Tooling and edit-mode tests build shapes outside play mode, where Destroy is an
                // error; the primitive is only needed for its mesh, never as a scene object.
                if (Application.isPlaying) Object.Destroy(source);
                else Object.DestroyImmediate(source);
            }
        }

        public Transform Box(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, rounded, position, size, Quaternion.identity, material, parent, combine);
        public Transform Ball(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, primitives[PrimitiveType.Sphere], position, size, Quaternion.identity, material, parent, combine);
        public Transform Cylinder(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, primitives[PrimitiveType.Cylinder], position, size, Quaternion.identity, material, parent, combine);
        // Eight-triangle prop (pebbles, petals, leaf cards, berries): the cheap workhorse that
        // keeps a dense homestead inside the triangle budget.
        public Transform Diamond(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, diamond, position, size, Quaternion.identity, material, parent, combine);
        // Paving, not a prop: the rounded box softens its corners by a fraction of its own size,
        // so a four-metre-wide road came out as a pillow with half-metre shoulders floating over
        // the grass. Ground that the player walks on gets crisp edges.
        public Transform Slab(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, primitives[PrimitiveType.Cube], position, size, Quaternion.identity, material, parent, combine);
        public Transform Cone(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, cone, position, size, Quaternion.identity, material, parent, combine);
        // Faceted crystal shard: a six-sided prism with a cut shoulder and a pointed tip. Flat
        // normals per triangle keep every facet readable; a rounded box scaled thin read as a
        // leaning plank instead of stone.
        public Transform Crystal(string name, Vector3 position, Vector3 size, Material material, Transform parent = null, bool combine = false) =>
            MeshObject(name, shard, position, size, Quaternion.identity, material, parent, combine);
        // Flat-shaded low-poly ball. Variant 0 is the mild foliage facet, 1 a leaf clump with a
        // little more break-up, 2 the lumpy rock. Never use a smooth sphere for a canopy or a
        // boulder: the soft normals are exactly what made them read as plastic blobs.
        public Transform Facet(string name, Vector3 position, Vector3 size, Material material,
            Transform parent = null, bool combine = false, int variant = 0) =>
            MeshObject(name, facets[variant % facets.Length], position, size, Quaternion.identity, material, parent, combine);

        public Transform Beam(string name, Vector3 start, Vector3 end, float width, Material material, Transform parent = null, bool combine = false)
        {
            var delta = end - start;
            return MeshObject(name, rounded, (start + end) * .5f, new Vector3(width, delta.magnitude, width),
                Quaternion.FromToRotation(Vector3.up, delta), material, parent, combine);
        }

        public Transform MeshObject(string name, Mesh mesh, Vector3 position, Vector3 size, Quaternion rotation, Material material,
            Transform parent = null, bool combine = false)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            var transform = go.transform; transform.SetParent(parent ? parent : (fallback ? fallback : root), false);
            transform.localPosition = position; transform.localScale = size; transform.localRotation = rotation;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (combine)
            {
                if (!batches.TryGetValue(material, out var batch)) { batch = new List<CombineInstance>(); batches.Add(material, batch); }
                batch.Add(new CombineInstance { mesh = mesh, transform = root.worldToLocalMatrix * transform.localToWorldMatrix });
                sources.Add(go);
            }
            return transform;
        }

        // Collapses a finished prop subtree into one mesh per material. A tree is built from ten
        // clump renderers, so a 25-chunk view submits thousands of draw calls before this; the
        // combined meshes still share the exact same materials and flat normals.
        public void UseParent(Transform parent) => fallback = parent;

        // Where a prop lands when a builder names no parent. Model spawns read it so a kit prop
        // joins the same branch the primitives around it are batched into.
        public Transform Parent => fallback ? fallback : root;

        public void CombineBranch(Transform group, params Transform[] keep)
        {
            if (group == null) return;
            var filters = group.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length < 2) return;
            var byMaterial = new Dictionary<Material, List<CombineInstance>>();
            var originals = new List<GameObject>();
            foreach (var filter in filters)
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || filter.sharedMesh == null) continue;
                if (Under(filter.transform, keep)) continue;
                // One batch entry per submesh, not per renderer: a kit model carries bark and
                // leaves in one mesh under two materials, and merging it whole under the first
                // one would paint the whole tree green.
                var slots = renderer.sharedMaterials;
                var matrix = group.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var count = Mathf.Min(slots.Length, filter.sharedMesh.subMeshCount);
                for (int slot = 0; slot < count; slot++)
                {
                    var material = slots[slot];
                    if (material == null) continue;
                    if (!byMaterial.TryGetValue(material, out var batch))
                    {
                        batch = new List<CombineInstance>();
                        byMaterial.Add(material, batch);
                    }
                    batch.Add(new CombineInstance
                    {
                        mesh = filter.sharedMesh,
                        subMeshIndex = slot,
                        transform = matrix,
                    });
                }
                originals.Add(filter.gameObject);
            }
            foreach (var batch in byMaterial)
            {
                if (batch.Value.Count == 0) continue;
                var mesh = new Mesh { name = "Branch " + batch.Key.name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(batch.Value.ToArray(), true, true);
                ownedMeshes.Add(mesh);
                MeshObject(mesh.name, mesh, Vector3.zero, Vector3.one, Quaternion.identity, batch.Key, group);
            }
            foreach (var go in originals) { go.SetActive(false); StorybookPalette.DestroyNow(go); }
        }

        // Animated props (pond foam, floating pads) carry their motion on the transform, so they
        // must stay out of a merged mesh or the bob/rotation would be baked away.
        private static bool Under(Transform child, Transform[] keep)
        {
            if (keep == null) return false;
            foreach (var root in keep)
                if (root != null && (child == root || child.IsChildOf(root))) return true;
            return false;
        }

        public void CombineScenery()
        {
            foreach (var batch in batches)
            {
                var mesh = new Mesh { name = "Scenery " + batch.Key.name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(batch.Value.ToArray()); ownedMeshes.Add(mesh);
                MeshObject(mesh.name, mesh, Vector3.zero, Vector3.one, Quaternion.identity, batch.Key);
            }
            foreach (var go in sources) { go.SetActive(false); StorybookPalette.DestroyNow(go); }
            sources.Clear(); batches.Clear();
        }

        // Flat foam torus for the pond's shoreline read: a ring standing on the water, a
        // flattened cross-section baked in so the drawn edge melts into the water surface.
        public Mesh Torus(float diameter, float tube, int segments)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            float radius = diameter * .5f;
            const int cross = 8;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var outward = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = new Vector3(-outward.z, 0, outward.x);
                for (int j = 0; j < cross; j++)
                {
                    float b = j * Mathf.PI * 2f / cross;
                    vertices.Add(outward * radius + side * (Mathf.Cos(b) * tube) + Vector3.up * (Mathf.Sin(b) * tube * .34f));
                }
            }
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < cross; j++)
            {
                int a0 = i * cross + j, a1 = i * cross + (j + 1) % cross;
                int b0 = ((i + 1) % segments) * cross + j, b1 = ((i + 1) % segments) * cross + (j + 1) % cross;
                triangles.Add(a0); triangles.Add(b0); triangles.Add(a1);
                triangles.Add(a1); triangles.Add(b0); triangles.Add(b1);
            }
            var mesh = new Mesh { name = "Pond foam torus" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ownedMeshes.Add(mesh); return mesh;
        }

        public Mesh GableRoof()
        {
            // Two thick roof panels meeting at a ridge, with full-quadrant UVs on each slope.
            var vertices = new List<Vector3>(); var triangles = new List<int>(); var uv = new List<Vector2>();
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a = new Vector3(side * 2.35f, 2.8f, -1.95f);
                Vector3 b = new Vector3(0, 4.5f, -1.95f);
                Vector3 c = new Vector3(0, 4.5f, 1.95f);
                Vector3 d = new Vector3(side * 2.35f, 2.8f, 1.95f);
                Vector3 drop = Vector3.down * .24f;
                if (side < 0) { var swap = a; a = d; d = swap; swap = b; b = c; c = swap; }
                Quad(vertices, triangles, uv, a, b, c, d);
                Quad(vertices, triangles, uv, d + drop, c + drop, b + drop, a + drop);
                Quad(vertices, triangles, uv, a + drop, b + drop, b, a);
                Quad(vertices, triangles, uv, b + drop, c + drop, c, b);
                Quad(vertices, triangles, uv, c + drop, d + drop, d, c);
                Quad(vertices, triangles, uv, d + drop, a + drop, a, d);
            }
            var mesh = new Mesh { name = "Chunky storybook gable roof" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetUVs(0, uv); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ownedMeshes.Add(mesh); return mesh;
        }

        private static void Quad(List<Vector3> vertices, List<int> indices, List<Vector2> uv, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int start = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.one); uv.Add(Vector2.up);
            indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
            indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
        }

        private static Mesh Octahedron()
        {
            var vertices = new List<Vector3>
            {
                new Vector3(0, .5f, 0), new Vector3(0, -.5f, 0),
                new Vector3(.5f, 0, 0), new Vector3(0, 0, .5f), new Vector3(-.5f, 0, 0), new Vector3(0, 0, -.5f)
            };
            int[] triangles =
            {
                0, 2, 3, 0, 3, 4, 0, 4, 5, 0, 5, 2,
                1, 3, 2, 1, 4, 3, 1, 5, 4, 1, 2, 5
            };
            var uv = new List<Vector2>();
            foreach (var vertex in vertices) uv.Add(new Vector2(vertex.x + .5f, vertex.z + .5f));
            var mesh = new Mesh { name = "Chunky prop diamond" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetUVs(0, uv);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CrystalShard()
        {
            const int sides = 6;
            const float foot = .30f, shoulderRadius = .5f, shoulderY = .12f;
            var vertices = new List<Vector3>(); var triangles = new List<int>(); var uv = new List<Vector2>();
            var tip = new Vector3(0, .5f, 0);
            Vector3 Ring(int i, float radius, float y)
            {
                float a = i * Mathf.PI * 2f / sides;
                return new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int start = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                uv.Add(Vector2.zero); uv.Add(Vector2.right); uv.Add(Vector2.up);
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            }
            for (int i = 0; i < sides; i++)
            {
                var b0 = Ring(i, foot, -.5f); var b1 = Ring(i + 1, foot, -.5f);
                var s0 = Ring(i, shoulderRadius, shoulderY); var s1 = Ring(i + 1, shoulderRadius, shoulderY);
                // Duplicated vertices per triangle give flat facet normals in every direction.
                Tri(b0, s0, s1); Tri(b0, s1, b1);
                Tri(s0, tip, s1);
                Tri(new Vector3(0, -.5f, 0), b1, b0);
            }
            var mesh = new Mesh { name = "Faceted crystal shard" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetUVs(0, uv);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Cone(int sides)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>(); var uv = new List<Vector2>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                int start = vertices.Count;
                vertices.Add(new Vector3(0, .5f, 0)); uv.Add(new Vector2(.5f, 1f));
                vertices.Add(new Vector3(Mathf.Cos(a0) * .5f, -.5f, Mathf.Sin(a0) * .5f)); uv.Add(new Vector2(i / (float)sides, 0));
                vertices.Add(new Vector3(Mathf.Cos(a1) * .5f, -.5f, Mathf.Sin(a1) * .5f)); uv.Add(new Vector2((i + 1) / (float)sides, 0));
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            }
            var mesh = new Mesh { name = "Chunky prop cone" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetUVs(0, uv);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        // Icosphere, radially nudged per vertex, emitted as unindexed triangles carrying one flat
        // normal per face. The displacement is a pure function of the direction, so shared
        // vertices stay welded while the silhouette breaks into uneven, authored-looking planes.
        private static Mesh FacetedBall(int seed, float jitter, int levels = 1)
        {
            float t = (1f + Mathf.Sqrt(5f)) * .5f;
            var points = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
            var faces = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int level = 0; level < levels; level++)
            {
                var split = new List<int>();
                var shared = new Dictionary<long, int>();
                for (int f = 0; f < faces.Count; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                    int ab = Mid(shared, points, a, b);
                    int bc = Mid(shared, points, b, c);
                    int ca = Mid(shared, points, c, a);
                    split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = split;
            }
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int f = 0; f < faces.Count; f += 3)
            {
                var a = Nudge(points[faces[f]], seed, jitter);
                var b = Nudge(points[faces[f + 1]], seed, jitter);
                var c = Nudge(points[faces[f + 2]], seed, jitter);
                var normal = Vector3.Cross(b - a, c - a).normalized;
                int start = vertices.Count;
                vertices.Add(a * .5f); vertices.Add(b * .5f); vertices.Add(c * .5f);
                normals.Add(normal); normals.Add(normal); normals.Add(normal);
                uv.Add(Spherical(a)); uv.Add(Spherical(b)); uv.Add(Spherical(c));
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            }
            var mesh = new Mesh { name = "Faceted ball " + seed };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            return mesh;
        }

        private static int Mid(Dictionary<long, int> shared, List<Vector3> points, int a, int b)
        {
            long key = Mathf.Min(a, b) * 100000L + Mathf.Max(a, b);
            if (shared.TryGetValue(key, out int found)) return found;
            points.Add(((points[a] + points[b]) * .5f).normalized);
            int index = points.Count - 1; shared.Add(key, index);
            return index;
        }

        private static Vector3 Nudge(Vector3 direction, int seed, float jitter)
        {
            float noise = Mathf.PerlinNoise(direction.x * 1.9f + seed * .137f,
                direction.z * 1.9f + direction.y * 1.4f + seed * .311f);
            return direction * (1f + (noise - .5f) * 2f * jitter);
        }

        private static Vector2 Spherical(Vector3 direction)
        {
            float u = Mathf.Atan2(direction.z, direction.x) / (Mathf.PI * 2f) + .5f;
            float v = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) / Mathf.PI + .5f;
            return new Vector2(u, v);
        }

        private static Mesh RoundedBox()
        {
            const int divisions = 6; const float radius = .12f;
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uv = new List<Vector2>(); var indices = new List<int>();
            Vector3[] faces = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (Vector3 normal in faces)
            {
                Vector3 u = Vector3.Cross(normal, Mathf.Abs(normal.y) > .5f ? Vector3.forward : Vector3.up);
                Vector3 v = Vector3.Cross(normal, u); int start = vertices.Count;
                for (int y = 0; y <= divisions; y++) for (int x = 0; x <= divisions; x++)
                {
                    Vector3 point = normal * .5f + u * (x / (float)divisions - .5f) + v * (y / (float)divisions - .5f);
                    Vector3 inner = new Vector3(Mathf.Clamp(point.x, -.5f + radius, .5f - radius),
                        Mathf.Clamp(point.y, -.5f + radius, .5f - radius), Mathf.Clamp(point.z, -.5f + radius, .5f - radius));
                    Vector3 n = (point - inner).normalized;
                    vertices.Add(inner + n * radius); normals.Add(n); uv.Add(new Vector2(x / (float)divisions, y / (float)divisions));
                }
                for (int y = 0; y < divisions; y++) for (int x = 0; x < divisions; x++)
                {
                    int a = start + y * (divisions + 1) + x;
                    indices.Add(a); indices.Add(a + 1); indices.Add(a + divisions + 2);
                    indices.Add(a); indices.Add(a + divisions + 2); indices.Add(a + divisions + 1);
                }
            }
            var mesh = new Mesh { name = "Soft-edged timber and plaster" };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose() { foreach (var mesh in ownedMeshes) StorybookPalette.DestroyNow(mesh); }
    }
}
