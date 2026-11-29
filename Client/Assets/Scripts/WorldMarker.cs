using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace StorybookFarm.Client
{
    // World feedback that sits in the picture instead of hovering over it.
    //
    // Interaction used to be signalled by octahedrons floating two and a half metres above every
    // node, fixture and door, which read as loose orange and blue shards drifting over the farm.
    // A halo lies flat on the ground under the thing it belongs to, so it points at a place the
    // player can walk to, and the only thing left above head height is a quest glyph, which the
    // genre has already taught everyone to read.
    public sealed class MarkerKit
    {
        private readonly Mesh ring;
        private readonly Material haloMaterial;
        private readonly Font glyphFont;
        private readonly List<Object> owned = new List<Object>();

        public MarkerKit(Shader unlit)
        {
            ring = Annulus(.62f, 1f, 40);
            owned.Add(ring);
            haloMaterial = new Material(unlit) { name = "Marker halo", enableInstancing = true };
            haloMaterial.SetColor("_BaseColor", Color.white);
            haloMaterial.SetFloat("_Surface", 1f);
            haloMaterial.SetFloat("_Blend", 0f);
            haloMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            haloMaterial.SetFloat("_DstBlend", (float)BlendMode.One); // additive: a glow, not a decal
            haloMaterial.SetFloat("_ZWrite", 0f);
            haloMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            haloMaterial.EnableKeyword("_ALPHABLEND_ON");
            haloMaterial.renderQueue = (int)RenderQueue.Transparent;
            owned.Add(haloMaterial);
            glyphFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // Each halo gets its own material. A shared one plus a per-renderer property block is the
        // cheaper build, but the SRP Batcher does not honour per-instance overrides of a material
        // property, so every halo in the valley would have come out the same colour.
        public Halo Halo(Transform parent, Color color, float radius)
        {
            var material = new Material(haloMaterial) { name = "Marker halo" };
            owned.Add(material);
            return new Halo(parent, ring, material, color, radius);
        }

        public Glyph Glyph(Transform parent, string text, Color color, float height) =>
            new Glyph(parent, glyphFont, text, color, height);

        public void Dispose()
        {
            foreach (var value in owned) StorybookPalette.DestroyNow(value);
            owned.Clear();
        }

        // A flat ring, not a filled disc: the grass and the path stay visible through the middle,
        // so the halo lights the ground instead of hiding it.
        private static Mesh Annulus(float inner, float outer, int segments)
        {
            var vertices = new Vector3[segments * 2 + 2];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = direction * inner;
                vertices[i * 2 + 1] = direction * outer;
                // The outer edge fades to nothing, which is what keeps the ring from reading as a
                // hard decal pasted on the meadow.
                colors[i * 2] = Color.white;
                colors[i * 2 + 1] = new Color(1f, 1f, 1f, 0f);
                uv[i * 2] = new Vector2(i / (float)segments, 0f);
                uv[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
            }
            for (int i = 0; i < segments; i++)
            {
                int v = i * 2, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 3;
                triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
            }
            var mesh = new Mesh { name = "Marker ring" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // A glowing ring on the ground. One material is shared by every halo, so the tint is pushed
    // per renderer and the whole set still batches.
    public sealed class Halo
    {
        private readonly Transform at;
        private readonly Material material;
        private readonly float radius;
        private Color color;

        internal Halo(Transform parent, Mesh mesh, Material material, Color color, float radius)
        {
            var go = new GameObject("Halo", typeof(MeshFilter), typeof(MeshRenderer));
            at = go.transform;
            at.SetParent(parent, false);
            at.localPosition = new Vector3(0f, .035f, 0f); // just clear of the ground mesh
            at.localScale = Vector3.one * radius;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = go.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            this.material = material;
            this.radius = radius;
            SetColor(color);
        }

        // Exposed so a builder working in room space can move the ring to the floor spot in
        // front of a fixture instead of under the room's origin.
        public Transform Root => at;

        public bool Visible
        {
            get => at.gameObject.activeSelf;
            set { if (at.gameObject.activeSelf != value) at.gameObject.SetActive(value); }
        }

        public void SetColor(Color value)
        {
            color = value;
            Push(1f);
        }

        // A slow breathe at a third of the ring's own width: enough to catch the eye in motion,
        // not enough to pulse at the player while they are reading the journal.
        public void Tick(float time, float phase = 0f)
        {
            if (!at.gameObject.activeSelf) return;
            var swell = 1f + Mathf.Sin(time * 1.7f + phase) * .07f;
            at.localScale = Vector3.one * (radius * swell);
            Push(.72f + Mathf.Sin(time * 1.7f + phase) * .28f);
        }

        private void Push(float strength) =>
            material.SetColor("_BaseColor", new Color(color.r, color.g, color.b, color.a * strength));

        public void Dispose()
        {
            if (at != null) Object.Destroy(at.gameObject);
        }
    }

    // One character of world-space text: the "!" and "?" the genre already taught players to
    // read, turned to face the camera so it stays legible from any diorama angle.
    public sealed class Glyph
    {
        private static Camera viewer;
        private readonly Transform at;
        private readonly TextMesh text;
        private readonly float height;

        internal Glyph(Transform parent, Font font, string value, Color color, float height)
        {
            var go = new GameObject("Glyph " + value);
            at = go.transform;
            at.SetParent(parent, false);
            at.localPosition = new Vector3(0f, height, 0f);
            text = go.AddComponent<TextMesh>();
            text.font = font;
            text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            text.text = value;
            text.fontSize = 76;
            text.fontStyle = FontStyle.Bold;
            text.characterSize = .09f;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.color = color;
            this.height = height;
            go.SetActive(false);
        }

        public bool Visible
        {
            get => at.gameObject.activeSelf;
            set { if (at.gameObject.activeSelf != value) at.gameObject.SetActive(value); }
        }

        public void SetColor(Color color) => text.color = color;

        public void Tick(float time, float phase = 0f)
        {
            if (!at.gameObject.activeSelf) return;
            at.localPosition = new Vector3(0f, height + Mathf.Sin(time * 2.1f + phase) * .07f, 0f);
            if (viewer == null) viewer = Camera.main;
            if (viewer != null)
            {
                // Yaw only: a glyph tipped back by the camera's pitch stops reading as flat text.
                var toCamera = viewer.transform.position - at.position;
                toCamera.y = 0f;
                if (toCamera.sqrMagnitude > .0001f)
                    at.rotation = Quaternion.LookRotation(-toCamera.normalized, Vector3.up);
            }
        }

        public void Dispose()
        {
            if (at != null) Object.Destroy(at.gameObject);
        }
    }
}
