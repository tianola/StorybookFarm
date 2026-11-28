using UnityEngine;

namespace StorybookFarm.Client
{
    // Living particles around the camera: butterflies by day, fireflies at night, drifting
    // leaves that the season tint calls out. One pooled population whose sizes, counts and
    // colors shift with the day phase — no new lights, no post-processing pass.
    public sealed class AmbientLife
    {
        private const int Butterflies = 10;
        private const int Fireflies = 26;
        private const int Leaves = 14;

        private struct Critter
        {
            public Transform Transform;
            public Renderer Renderer;
            public MaterialPropertyBlock Properties;
            public Vector3 Seed;
            public float Phase;
        }

        private readonly Critter[] butterflies = new Critter[Butterflies];
        private readonly Critter[] fireflies = new Critter[Fireflies];
        private readonly Critter[] leaves = new Critter[Leaves];
        private readonly Transform player;
        private readonly Material material;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private static readonly Color ButterflyA = new Color(1f, .62f, .18f);
        private static readonly Color ButterflyB = new Color(.35f, .68f, 1f);
        private static readonly Color Firefly = new Color(.95f, 1f, .55f);
        private static readonly Color Leaf = new Color(.86f, .45f, .18f);

        public AmbientLife(Transform playerTransform)
        {
            player = playerTransform;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader) { name = "Storybook ambient life" };
            // Ambient life is transparent, so its colour can fade in smoothly at dawn and pulse
            // at night instead of popping on as hard opaque cards.
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            for (int i = 0; i < Butterflies; i++) butterflies[i] = One();
            for (int i = 0; i < Fireflies; i++) fireflies[i] = One();
            for (int i = 0; i < Leaves; i++) leaves[i] = One();

            Critter One()
            {
                var go = new GameObject("Ambient critter");
                go.AddComponent<MeshFilter>().sharedMesh = Quad();
                var meshRenderer = go.AddComponent<MeshRenderer>();
                // All critters share one material; their per-instance tint is a property block,
                // avoiding fifty hidden material allocations and preserving dynamic batching.
                meshRenderer.sharedMaterial = material;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                return new Critter
                {
                    Transform = go.transform,
                    Renderer = meshRenderer,
                    Properties = new MaterialPropertyBlock(),
                    Seed = new Vector3(Random.value * 99f, Random.value * 99f, Random.value * 99f),
                    Phase = Random.value * 10f,
                };
            }
        }

        // night: 0 bright day .. 1 deep night; fogColor drives ground haze for the fireflies.
        public void Update(Color fogColor, float night, float dt)
        {
            if (player == null) return;
            float day = 1f - night;

            for (int i = 0; i < butterflies.Length; i++)
            {
                var fly = butterflies[i];
                float visibility = Mathf.Clamp01(day * 2f - 1f); // only butterflies in full day
                float t = Time.timeSinceLevelLoad;
                float hover = Mathf.Sin(t * 1.1f + fly.Phase) * .5f;
                var pos = new Vector3(
                    Mathf.Sin(t * .19f + fly.Seed.x) * 14f,
                    1.1f + hover + Mathf.Sin(t * 2.3f + fly.Seed.y) * .25f,
                    Mathf.Sin(t * .17f + fly.Seed.z) * 14f) + player.position;
                pos.y = Mathf.Max(.8f, pos.y);
                fly.Transform.position = pos;
                float flutter = 1f + Mathf.Sin(t * 18f + fly.Phase) * .5f;
                fly.Transform.rotation = Quaternion.LookRotation(-player.forward, player.up) *
                                         Quaternion.Euler(0f, 0f, Mathf.Sin(t * .9f + fly.Phase) * 24f);
                fly.Transform.localScale = new Vector3(.32f, .22f * flutter, 1f);
                Show(fly, visibility, Color.Lerp(ButterflyA, ButterflyB, fly.Seed.x / 99f));
            }

            for (int i = 0; i < fireflies.Length; i++)
            {
                var fly = fireflies[i];
                float t = Time.timeSinceLevelLoad;
                float pulse = .5f + .5f * Mathf.Sin(t * 2.6f + fly.Phase);
                var pos = new Vector3(
                    Mathf.Sin(t * .13f + fly.Seed.y) * 16f,
                    .5f + Mathf.Sin(t * 1.4f + fly.Phase) * .6f,
                    Mathf.Cos(t * .11f + fly.Seed.x) * 16f) + player.position;
                pos.y = Mathf.Max(.3f, pos.y);
                fly.Transform.position = pos;
                fly.Transform.localScale = Vector3.one * .16f;
                Show(fly, night * pulse, Firefly);
            }

            for (int i = 0; i < leaves.Length; i++)
            {
                var leaf = leaves[i];
                float t = Time.timeSinceLevelLoad;
                var pos = new Vector3(
                    Mathf.Sin(t * .09f + leaf.Seed.x) * 18f,
                    Mathf.Repeat(t * .55f + leaf.Seed.y * 30f, 7f),
                    Mathf.Sin(t * .12f + leaf.Seed.z) * 18f) + player.position;
                leaf.Transform.position = pos;
                float sway = Mathf.Sin(t * 2.2f + leaf.Phase) * 160f;
                leaf.Transform.rotation = Quaternion.LookRotation(-player.forward, player.up) * Quaternion.Euler(0f, 0f, sway);
                leaf.Transform.localScale = new Vector3(.22f, .22f, 1f);
                Show(leaf, 1f, Color.Lerp(Leaf, fogColor * .8f, Mathf.SmoothStep(0f, 1f, pos.y / 7f)));
            }
        }

        private void Show(Critter critter, float alpha, Color tint)
        {
            var meshRenderer = critter.Renderer;
            if (meshRenderer == null) return;
            var color = Color.Lerp(tint, tint * .6f, 1f - alpha * .5f);
            color.a = alpha;
            critter.Properties.SetColor(BaseColor, color);
            meshRenderer.SetPropertyBlock(critter.Properties);
            meshRenderer.enabled = alpha > .02f;
        }

        private static Mesh Quad()
        {
            var mesh = new Mesh { name = "Ambient quad" };
            mesh.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
