using System.Collections.Generic;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Loads the CC0 Kenney models from Resources/Kenney and hands back instances that already
    // sit in the Storybook palette. Ids are "<Kit>/<model>", e.g. "Nature/tree_oak".
    //
    // Two things make this safe to call from every view:
    //
    // 1. Height normalisation. Each template is measured once and scaled so its silhouette hits
    //    the height the caller asks for, so a kit exported in centimetres and one exported in
    //    metres both land at the size the scene needs, and the GDD's metre rules keep holding.
    // 2. Has() is honest. A missing or unimported model returns false instead of spawning an
    //    invisible hole, so each view can keep its primitive build as the fallback.
    public sealed class ModelLibrary
    {
        private const string Root = "Kenney/";

        private readonly StorybookPalette palette;
        private readonly Shader shader;
        private readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, float> heights = new Dictionary<string, float>();
        private readonly Dictionary<string, Material> kitMaterials = new Dictionary<string, Material>();
        private readonly Dictionary<string, Material> natureMaterials;
        private readonly List<Material> owned = new List<Material>();

        public ModelLibrary(Shader shader, StorybookPalette palette)
        {
            this.shader = shader;
            this.palette = palette;
            // The nature kit ships untextured, with one flat material per surface name. Routing
            // those names through the painted palette is what keeps a kit tree and an authored
            // cottage in the same picture book instead of two art styles side by side.
            natureMaterials = new Dictionary<string, Material>
            {
                { "grass", palette.Grass }, { "dirt", palette.Soil }, { "dirtDark", palette.Soil },
                { "stone", palette.Rock }, { "stoneDark", palette.Rock },
                { "wood", palette.Wood }, { "woodDark", palette.Bark }, { "woodInner", palette.Wood },
                { "woodBark", palette.Bark }, { "woodBarkDark", palette.Bark }, { "woodBirch", palette.Ivory },
                { "leafsGreen", palette.Leaf }, { "leafsDark", palette.LeafDeep }, { "leafsFall", palette.Gold },
                { "corn", palette.Gold }, { "water", palette.Water },
                { "colorRed", palette.Flower }, { "colorRedDark", palette.Flower },
                { "colorYellow", palette.Gold }, { "colorPurple", palette.Flower },
                { "colorTan", palette.Hat }, { "_defaultMat", palette.Ivory },
            };
        }

        public bool Has(string id) => Template(id) != null;

        // position is local to parent; height is the finished silhouette height in metres, or 0
        // to keep whatever the model was authored at.
        public Transform Spawn(string id, Transform parent, Vector3 position, float yaw = 0f, float height = 0f)
        {
            var template = Template(id);
            if (template == null) return null;
            var instance = Object.Instantiate(template);
            instance.name = id.Substring(id.IndexOf('/') + 1);
            var at = instance.transform;
            at.SetParent(parent, false);
            at.localPosition = position;
            at.localRotation = Quaternion.Euler(0f, yaw, 0f);
            at.localScale = Vector3.one * (height > 0f ? height / Height(id) : 1f);
            Paint(id, instance);
            return at;
        }

        // The authored height of a model, in its own units: callers that place several models
        // against each other (a stall next to its stools) can keep one shared scale.
        public float Height(string id)
        {
            if (heights.TryGetValue(id, out var found)) return found;
            var template = Template(id);
            var height = template == null ? 1f : Measure(template);
            heights[id] = height;
            return height;
        }

        private GameObject Template(string id)
        {
            if (templates.TryGetValue(id, out var found)) return found;
            var loaded = Resources.Load<GameObject>(Root + id);
            templates[id] = loaded;
            if (loaded == null) Debug.LogWarning("[StorybookFarm.Models] " + Root + id + " is not in Resources");
            return loaded;
        }

        // Walks the template's meshes and returns the tallest point, so a model can be scaled by
        // the silhouette the player sees rather than by a unit guess. Prefab assets hold valid
        // local transforms but no world ones, so the matrices are accumulated by hand.
        private static float Measure(GameObject template)
        {
            float low = float.MaxValue, high = float.MinValue;
            Span(template.transform, Matrix4x4.identity, ref low, ref high);
            var height = high - low;
            return height > .0001f ? height : 1f;
        }

        private static void Span(Transform at, Matrix4x4 parentToRoot, ref float low, ref float high)
        {
            var local = parentToRoot * Matrix4x4.TRS(at.localPosition, at.localRotation, at.localScale);
            var mesh = Mesh(at);
            if (mesh != null)
            {
                var bounds = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                        (corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f,
                        (corner & 4) == 0 ? -1f : 1f));
                    var y = local.MultiplyPoint3x4(point).y;
                    if (y < low) low = y;
                    if (y > high) high = y;
                }
            }
            for (int child = 0; child < at.childCount; child++)
                Span(at.GetChild(child), local, ref low, ref high);
        }

        private static Mesh Mesh(Transform at)
        {
            var filter = at.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null) return filter.sharedMesh;
            var skinned = at.GetComponent<SkinnedMeshRenderer>();
            return skinned != null ? skinned.sharedMesh : null;
        }

        private void Paint(string id, GameObject instance)
        {
            var kit = id.Substring(0, id.IndexOf('/'));
            var shared = kit == "Nature" ? null : KitMaterial(kit);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (shared != null)
                {
                    var slots = new Material[renderer.sharedMaterials.Length == 0 ? 1 : renderer.sharedMaterials.Length];
                    for (int slot = 0; slot < slots.Length; slot++) slots[slot] = shared;
                    renderer.sharedMaterials = slots;
                    continue;
                }
                var mapped = renderer.sharedMaterials;
                for (int slot = 0; slot < mapped.Length; slot++)
                {
                    var name = mapped[slot] == null ? null : mapped[slot].name;
                    if (name != null && natureMaterials.TryGetValue(Trim(name), out var painted)) mapped[slot] = painted;
                }
                renderer.sharedMaterials = mapped;
            }
        }

        // Unity appends " (Instance)" to a material it clones and " 1" to a name collision.
        private static string Trim(string name)
        {
            var space = name.IndexOf(' ');
            return space < 0 ? name : name.Substring(0, space);
        }

        // The textured kits all sample one flat-colour atlas, so each kit needs exactly one
        // material for every model in it - the whole kit batches as a single draw per mesh.
        private Material KitMaterial(string kit)
        {
            if (kitMaterials.TryGetValue(kit, out var found)) return found;
            var texture = Resources.Load<Texture2D>(Root + kit + "/Textures/colormap");
            Material material;
            if (texture == null)
            {
                Debug.LogWarning("[StorybookFarm.Models] " + kit + " has no colormap; falling back to plaster");
                material = palette.Ivory;
            }
            else
            {
                material = new Material(shader) { name = "Kenney " + kit, enableInstancing = true };
                material.SetTexture("_BaseMap", texture);
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_Smoothness", .08f);
                material.SetFloat("_Metallic", 0f);
                owned.Add(material);
            }
            kitMaterials[kit] = material;
            return material;
        }

        public void Dispose()
        {
            foreach (var material in owned) StorybookPalette.DestroyNow(material);
            owned.Clear();
        }
    }
}
