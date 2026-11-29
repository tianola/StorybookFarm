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
        private const string KayKitPrefix = "KayKit/";

        private readonly StorybookPalette palette;
        private readonly Shader shader;
        private readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Bounds> sizes = new Dictionary<string, Bounds>();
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
            var span = Size(id);
            var scale = height > 0f ? height / Mathf.Max(span.size.y, .0001f) : 1f;
            Settle(at, instance, id, scale, position);
            return at;
        }

        // Scale a model to fit inside a box instead of to a height.
        //
        // Height alone is the wrong measure for anything low and wide: asking a flat stone slab
        // for 1.2 m of height scaled it until it was eight metres across and hung over the
        // village square like a table. Fitting takes whichever dimension runs out first, so a
        // prop keeps its proportions and still lands inside the space it was given.
        public Transform Fit(string id, Transform parent, Vector3 position, float yaw, Vector3 box)
        {
            var template = Template(id);
            if (template == null) return null;
            var instance = Object.Instantiate(template);
            instance.name = id.Substring(id.IndexOf('/') + 1);
            var at = instance.transform;
            at.SetParent(parent, false);
            at.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var span = Size(id);
            var scale = Mathf.Min(
                box.x / Mathf.Max(span.size.x, .0001f),
                box.y / Mathf.Max(span.size.y, .0001f),
                box.z / Mathf.Max(span.size.z, .0001f));
            Settle(at, instance, id, scale, position);
            return at;
        }

        private void Settle(Transform at, GameObject instance, string id, float scale, Vector3 position)
        {
            var span = Size(id);
            at.localScale = Vector3.one * scale;
            // Sit the model on the point it was given instead of straddling it. Most kit models
            // are authored with the pivot at the base, but a bed, a lily pad and a few props are
            // not, and a floating bed is the kind of thing nobody notices until a screenshot.
            at.localPosition = position - Vector3.up * (span.min.y * scale);
            Paint(id, instance);
        }

        // The authored height of a model, in its own units: callers that place several models
        // against each other (a stall next to its stools) can keep one shared scale.
        public float Height(string id) => Mathf.Max(Size(id).size.y, .0001f);

        // The template's own bounding box, measured once.
        private Bounds Size(string id)
        {
            if (sizes.TryGetValue(id, out var found)) return found;
            var template = Template(id);
            var box = template == null ? new Bounds(new Vector3(0f, .5f, 0f), Vector3.one) : Measure(template);
            sizes[id] = box;
            return box;
        }

        private GameObject Template(string id)
        {
            if (templates.TryGetValue(id, out var found)) return found;
            // KayKit characters sit outside the Kenney folder - a different source, under its
            // own licence file, and painted already, so it was never going to share Kenney's
            // kit-atlas Resources layout.
            var path = (id.StartsWith(KayKitPrefix) ? string.Empty : Root) + id;
            var loaded = Resources.Load<GameObject>(path);
            templates[id] = loaded;
            if (loaded == null) Debug.LogWarning("[StorybookFarm.Models] " + path + " is not in Resources");
            return loaded;
        }

        // Walks the template's meshes and returns the tallest point, so a model can be scaled by
        // the silhouette the player sees rather than by a unit guess. Prefab assets hold valid
        // local transforms but no world ones, so the matrices are accumulated by hand.
        private static Bounds Measure(GameObject template)
        {
            var box = new Bounds();
            var any = false;
            Walk(template.transform, Matrix4x4.identity, ref box, ref any);
            return any && box.size.y > .0001f ? box : new Bounds(new Vector3(0f, .5f, 0f), Vector3.one);
        }

        private static void Walk(Transform at, Matrix4x4 parentToRoot, ref Bounds box, ref bool any)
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
                    var world = local.MultiplyPoint3x4(point);
                    if (!any) { box = new Bounds(world, Vector3.zero); any = true; }
                    else box.Encapsulate(world);
                }
            }
            for (int child = 0; child < at.childCount; child++)
                Walk(at.GetChild(child), local, ref box, ref any);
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
            // KayKit ships its own baked materials per mesh (armour, cloth, skin); unlike the
            // Kenney kits, there is no shared flat-colour atlas to swap in, and nothing in
            // natureMaterials names what it uses. Leave it exactly as imported.
            if (id.StartsWith(KayKitPrefix)) return;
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
