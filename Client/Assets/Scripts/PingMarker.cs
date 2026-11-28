using UnityEngine;

namespace StorybookFarm.Client
{
    // A co-op waypoint: a soft ground ring and a thin beam, drawn exactly as long as the server
    // says the ping lives. Position, lifetime and cooldown all come from the server; this class
    // only paints them, so a client cannot keep a marker alive past its window.
    public sealed class PingMarker
    {
        // Mirrors the server's rule for the local countdown between snapshots.
        public const int LifetimeSeconds = 3;
        private readonly Transform root;
        private readonly Transform ring;
        private readonly Transform beam;
        private readonly Material ringMaterial;
        private readonly Material beamMaterial;
        private long expiresAtUnixMs;

        public PingMarker(Transform parent, string name, Color color)
        {
            var go = new GameObject("Ping " + name);
            go.transform.SetParent(parent, false);
            root = go.transform;
            ring = Primitive(PrimitiveType.Cylinder, root, "ring", new Color(color.r, color.g, color.b, .55f),
                out ringMaterial);
            ring.localScale = new Vector3(2.6f, .015f, 2.6f);
            ring.localPosition = new Vector3(0f, .05f, 0f);
            beam = Primitive(PrimitiveType.Cylinder, root, "beam", new Color(color.r, color.g, color.b, .7f),
                out beamMaterial);
            beam.localScale = new Vector3(.07f, 1.1f, .07f);
            beam.localPosition = new Vector3(0f, 1.15f, 0f);
            go.SetActive(false);
        }

        private static Transform Primitive(PrimitiveType type, Transform parent, string name, Color color,
            out Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<Renderer>();
            // A per-marker instance: the tint is the only difference between two players' pings.
            material = renderer.material;
            material.color = color;
            return go.transform;
        }

        public void Show(float x, float z, long expiresAt)
        {
            root.position = new Vector3(x, 0f, z);
            expiresAtUnixMs = expiresAt;
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        }

        // Returns false once the marker is over, so the caller can recycle it.
        public bool Tick(long nowUnixMs, float time)
        {
            if (!root.gameObject.activeSelf) return true;
            if (nowUnixMs >= expiresAtUnixMs)
            {
                root.gameObject.SetActive(false);
                return false;
            }
            // A slow pulse reads as "look here" without competing with the emote bubbles.
            var pulse = 1f + .12f * Mathf.Sin(time * 6f);
            ring.localScale = new Vector3(2.6f * pulse, .015f, 2.6f * pulse);
            ring.Rotate(0f, 40f * Time.deltaTime, 0f, Space.Self);
            beam.localScale = new Vector3(.07f, 1.1f, .07f);
            return true;
        }

        public void Hide()
        {
            if (root != null) root.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (ringMaterial != null) Object.Destroy(ringMaterial);
            if (beamMaterial != null) Object.Destroy(beamMaterial);
            if (root != null) Object.Destroy(root.gameObject);
        }
    }
}
