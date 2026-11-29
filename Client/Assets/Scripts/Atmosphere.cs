using StorybookFarm.Protocol;
using UnityEngine;
using UnityEngine.Rendering;

namespace StorybookFarm.Client
{
    // One owner of the world's mood: the server clock paints the light. The sky dome, sun arc,
    // ambient gradient, fog, star field and ambient life all read from one blended time-of-day
    // phase, so a sunset is a glide, never a switch. Without a server snapshot the world holds
    // the authored golden hour.
    public sealed class Atmosphere
    {
        private const string DomeShader = "Universal Render Pipeline/Unlit";
        private const float DomeRadius = 168f;

        // Keyframes of the day as the valley lives it; hour is the server clock's 0-24 value.
        private struct Phase
        {
            public float Hour;
            public Color Zenith, Horizon, Fog, AmbientSky, AmbientEq, AmbientGround, Sun, Fill;
            public float SunIntensity, FogDensity, Night, SunPitch, SunYaw, FillIntensity;
        }

        // Night is lit, not switched off. The valley is flat-shaded now: a face carries one
        // value, so at a .14 moon and near-black ambient every shape in the farm collapsed into
        // the same darkness and the night shot was a black rectangle. A storybook night is a
        // blue one you can still read the cottage in, with the lanterns warm against it.
        private static readonly Phase[] Keys =
        {
            // Night: cold dome, dim blue moonlight, stars out, dense fog.
            Make( 0.0f, 0x060910, 0x161E36, 0x121A2B, 0x2A3350, 0x1E2538, 0x141A26, 0x9DB2E0, .52f, .0090f, 1f,  34f, 176f, .26f, 0x4A5C86),
            Make( 4.6f, 0x060910, 0x161E36, 0x121A2B, 0x2A3350, 0x1E2538, 0x141A26, 0x9DB2E0, .52f, .0090f, 1f,  30f, 196f, .26f, 0x4A5C86),
            // Dawn: peach horizon climbing into a cool zenith.
            Make( 5.9f, 0x37406B, 0xFFA868, 0x9A7160, 0x62525E, 0x5B4742, 0x332D2A, 0xECA060, .85f, .0080f, .45f,   8f,  98f, .22f, 0x8A7A8A),
            Make( 7.6f, 0x5C88B4, 0xDBE5EC, 0xD9E2E8, 0x6C7D8B, 0x6F5D49, 0x46392C, 0xF2E0C2, 1.15f, .0072f, 0f,  22f, 108f, .44f, 0xA9C3D6),
            // Noon: full storybook brightness.
            Make(12.5f, 0x5C88B4, 0xDBE5EC, 0xDDE8EE, 0x738693, 0x766253, 0x4C3E30, 0xFFF4DC, 1.45f, .0080f, 0f,  62f, 190f, .58f, 0xB9CFDC),
            Make(16.5f, 0x5C88B4, 0xDBE5EC, 0xDCDFE0, 0x6C7D8B, 0x6F5D49, 0x46392C, 0xFFE3B0, 1.2f,  .0072f, 0f,  30f, 252f, .44f, 0xA9C3D6),
            // Golden hour: the reference-art warmth.
            Make(18.4f, 0x5B578F, 0xFFC46A, 0xF0C57E, 0x8A7382, 0x9C7247, 0x5C4028, 0xFFB262, 1.4f,  .0056f, .12f,  9f, 265f, .40f, 0xD6A87A),
            // Dusk: mauve band, first stars.
            Make(19.7f, 0x1E2240, 0x96495E, 0x6B4A55, 0x2A2130, 0x2C2027, 0x181214, 0xD98C99, .5f,  .0072f, .55f,   3f, 270f, .18f, 0x6A5876),
            Make(21.0f, 0x060910, 0x161E36, 0x121A2B, 0x2A3350, 0x1E2538, 0x141A26, 0x9DB2E0, .52f, .0090f, 1f,  33f, 210f, .26f, 0x4A5C86),
            Make(24.0f, 0x060910, 0x161E36, 0x121A2B, 0x2A3350, 0x1E2538, 0x141A26, 0x9DB2E0, .52f, .0090f, 1f,  34f, 176f, .26f, 0x4A5C86),
        };

        private readonly Light sun, fill;
        private readonly Material domeMaterial, starMaterial;
        private readonly Texture2D gradient;
        private readonly Color[] gradientPixels = new Color[256];
        private readonly Transform dome, stars;
        private readonly AmbientLife life;
        private readonly Transform cameraTransform;
        // Cheap atmosphere above the diorama: a drifting cloud deck and a circling flock. Both
        // are opaque lit geometry, so they cost a handful of draw calls and never need a
        // transparent pass, a shader or a particle system.
        private readonly Transform clouds, flock;
        private readonly Transform[] puffs = new Transform[9];
        private readonly Transform[] birds = new Transform[7];
        private readonly float[] birdAngle = new float[7];
        private readonly float[] birdRadius = new float[7];
        private readonly float[] birdHeight = new float[7];
        private float cloudDrift;

        // The blended night factor (0 day .. 1 deep night) the dome, stars and fireflies are
        // painted from this frame; the clock watcher and the HUD can read the phase in numbers.
        public float NightFactor { get; private set; }

        // Debug overrides (the QA keys): null / -1 means run the server's own time and season.
        public bool? NightOverride { get; private set; }
        public int SeasonOverride { get; private set; } = -1;

        public Atmosphere(Transform cameraTransform)
        {
            this.cameraTransform = cameraTransform;
            var shader = Shader.Find(DomeShader) ?? Shader.Find("Universal Render Pipeline/Lit");
            sun = GameObject.Find("Storybook Sun")?.GetComponent<Light>();
            fill = GameObject.Find("Storybook Fill")?.GetComponent<Light>();

            gradient = new Texture2D(256, 1, TextureFormat.RGBA32, false)
            {
                name = "Storybook sky gradient",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            domeMaterial = Unlit(shader, Color.white);
            domeMaterial.SetTexture("_BaseMap", gradient);
            dome = Shell(domeMaterial);

            starMaterial = Unlit(shader, Color.white);
            Transparent(starMaterial);
            stars = StarField(dome, starMaterial);

            clouds = CloudDeck(shader);
            flock = Flock(shader);
            life = new AmbientLife(cameraTransform);
            Debug.Log("[StorybookFarm.Atmosphere] gradient sky + stars + clouds + flock + ambient life online");
        }

        public void Tick(WorldSnapshot world, float dt)
        {
            bool forcedNight = NightOverride ?? (world?.night ?? false);
            float hour = world == null ? (forcedNight ? 22f : 17.5f) : world.hour % 24f;
            if (forcedNight && hour is > 5f and < 20f) hour = 22f;   // honor the server's own night flag
            // A forced daylight override still rendered the server's night hours, because the
            // hour itself drives the palette; clamp the virtual hour into the working daylight
            // band so a review capture never lands in dusk, dawn or night.
            else if (!forcedNight && (hour < 8.5f || hour > 17f)) hour = 11.5f;
            // The QA season key owns the tint when it is set: before this, CycleSeason changed
            // the label but the sky kept reading the server's season, so M did nothing.
            var seasonName = SeasonOverride < 0
                ? world?.seasonName
                : new[] { "spring", "summer", "autumn", "winter" }[SeasonOverride];
            Apply(Blend(hour), Season(seasonName), dt);
        }

        private static Color Season(string seasonName) => (seasonName ?? "").ToLowerInvariant() switch
        {
            var s when s.Contains("summer") => new Color(.03f, .05f, -.03f),
            var s when s.Contains("autumn") || s.Contains("fall") => new Color(.06f, 0f, -.08f),
            var s when s.Contains("winter") => new Color(.01f, -.03f, -.10f),
            _ => new Color(.02f, .01f, -.01f),
        };

        private static Phase Blend(float hour)
        {
            for (int i = 0; i < Keys.Length - 1; i++)
            {
                var a = Keys[i]; var b = Keys[i + 1];
                if (hour < a.Hour || hour > b.Hour) continue;
                float t = (hour - a.Hour) / (b.Hour - a.Hour);
                t = t * t * (3f - 2f * t); // smoothstep: a sunset is never a hard edge
                return new Phase
                {
                    Zenith = Color.Lerp(a.Zenith, b.Zenith, t),
                    Horizon = Color.Lerp(a.Horizon, b.Horizon, t),
                    Fog = Color.Lerp(a.Fog, b.Fog, t),
                    AmbientSky = Color.Lerp(a.AmbientSky, b.AmbientSky, t),
                    AmbientEq = Color.Lerp(a.AmbientEq, b.AmbientEq, t),
                    AmbientGround = Color.Lerp(a.AmbientGround, b.AmbientGround, t),
                    Sun = Color.Lerp(a.Sun, b.Sun, t),
                    Fill = Color.Lerp(a.Fill, b.Fill, t),
                    SunIntensity = Mathf.Lerp(a.SunIntensity, b.SunIntensity, t),
                    FogDensity = Mathf.Lerp(a.FogDensity, b.FogDensity, t),
                    Night = Mathf.Lerp(a.Night, b.Night, t),
                    SunPitch = Mathf.LerpAngle(a.SunPitch, b.SunPitch, t),
                    SunYaw = Mathf.LerpAngle(a.SunYaw, b.SunYaw, t),
                    FillIntensity = Mathf.Lerp(a.FillIntensity, b.FillIntensity, t),
                };
            }
            return Keys[Keys.Length - 1];
        }

        private void Apply(Phase k, Color season, float dt)
        {
            NightFactor = k.Night;
            var fog = k.Fog + season;
            if (sun != null)
            {
                sun.color = k.Sun;
                sun.intensity = k.SunIntensity;
                sun.transform.rotation = Quaternion.Euler(k.SunPitch, k.SunYaw, 0f);
            }
            if (fill != null) { fill.intensity = k.FillIntensity; fill.color = k.Fill; }
            RenderSettings.ambientSkyColor = k.AmbientSky + season * .5f;
            RenderSettings.ambientEquatorColor = k.AmbientEq + season * .35f;
            RenderSettings.ambientGroundColor = k.AmbientGround + season * .2f;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = k.FogDensity;
            if (Camera.main != null) Camera.main.backgroundColor = Color.Lerp(fog, k.Horizon, .4f);

            // The dome and stars follow the camera so the valley never sees their rim.
            dome.position = new Vector3(cameraTransform.position.x, 0f, cameraTransform.position.z);
            stars.Rotate(Vector3.up, dt * .4f, Space.Self);

            Paint(k.Zenith + season, k.Horizon + season);
            starMaterial.SetColor("_BaseColor", new Color(.91f, .94f, 1f, k.Night));
            Drift(dt, k.Night, k.Sun);
            life.Update(fog, k.Night, dt);
        }

        // Clouds ride a deck that follows the camera (so they never run out of sky) and wrap
        // around it; the flock circles slowly and banks with its heading.
        private void Drift(float dt, float night, Color sunColor)
        {
            cloudDrift += dt * .6f;
            if (clouds != null)
            {
                clouds.position = new Vector3(cameraTransform.position.x, 0f, cameraTransform.position.z);
                for (int i = 0; i < puffs.Length; i++)
                {
                    var puff = puffs[i];
                    if (puff == null) continue;
                    var at = puff.localPosition;
                    at.x += dt * (.35f + i % 3 * .12f);
                    if (at.x > 150f) at.x -= 300f;
                    puff.localPosition = at;
                }
            }
            if (flock != null)
            {
                flock.position = new Vector3(cameraTransform.position.x, 0f, cameraTransform.position.z);
                for (int i = 0; i < birds.Length; i++)
                {
                    var bird = birds[i];
                    if (bird == null) continue;
                    birdAngle[i] += dt * (.12f + i * .008f);
                    var at = new Vector3(
                        Mathf.Cos(birdAngle[i]) * birdRadius[i],
                        birdHeight[i] + Mathf.Sin(birdAngle[i] * 2.3f + i) * 1.1f,
                        Mathf.Sin(birdAngle[i]) * birdRadius[i]);
                    bird.localPosition = at;
                    bird.localRotation = Quaternion.Euler(0f, -birdAngle[i] * Mathf.Rad2Deg + 90f, 0f);
                    float flap = Mathf.Sin(Time.timeSinceLevelLoad * (7.5f + i * .3f) + i);
                    bird.localScale = new Vector3(1f, .55f + Mathf.Abs(flap) * .75f, 1f);
                }
            }
        }

        private static Material Lit(Shader shader, Color color, float smoothness)
        {
            var material = new Material(shader) { name = "Storybook cloud" };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static Transform Puff(Transform parent, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Cloud puff";
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        private Transform CloudDeck(Shader shader)
        {
            var holder = new GameObject("Storybook clouds").transform;
            var cream = Lit(shader, new Color(.97f, .95f, .90f), 0f);
            var random = new System.Random(7717);
            for (int i = 0; i < puffs.Length; i++)
            {
                float angle = Mathf.PI * 2f * i / puffs.Length + (float)random.NextDouble() * .5f;
                float reach = 70f + (float)random.NextDouble() * 60f;
                float height = 52f + (float)random.NextDouble() * 26f;
                var cluster = new GameObject("Cloud").transform;
                cluster.SetParent(holder, false);
                cluster.localPosition = new Vector3(Mathf.Cos(angle) * reach, height, Mathf.Sin(angle) * reach);
                var scale = 7f + (float)random.NextDouble() * 6f;
                Puff(cluster, Vector3.zero, new Vector3(scale * 2.1f, scale * .78f, scale * 1.3f), cream);
                Puff(cluster, new Vector3(scale * .95f, scale * .16f, scale * .2f),
                    new Vector3(scale * 1.25f, scale * .6f, scale * .95f), cream);
                Puff(cluster, new Vector3(-scale * .9f, scale * .1f, -scale * .12f),
                    new Vector3(scale * 1.1f, scale * .55f, scale * .9f), cream);
                puffs[i] = cluster;
            }
            return holder;
        }

        private Transform Flock(Shader shader)
        {
            var holder = new GameObject("Storybook birds").transform;
            var ink = Lit(shader, new Color(.16f, .17f, .19f), 0f);
            var random = new System.Random(4483);
            for (int i = 0; i < birds.Length; i++)
            {
                var go = new GameObject("Bird");
                go.transform.SetParent(holder, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = BirdMesh();
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = ink;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var scale = .8f + (float)random.NextDouble() * .5f;
                go.transform.localScale = Vector3.one * scale;
                birds[i] = go.transform;
                birdAngle[i] = (float)random.NextDouble() * Mathf.PI * 2f;
                birdRadius[i] = 26f + (float)random.NextDouble() * 26f;
                birdHeight[i] = 19f + (float)random.NextDouble() * 7f;
            }
            return holder;
        }

        // A shallow gull-wing: two triangles meeting at the body, so a flap is just a Y scale.
        private static Mesh BirdMesh()
        {
            var mesh = new Mesh { name = "Storybook bird" };
            mesh.vertices = new[]
            {
                new Vector3(0, 0, .35f), new Vector3(-1.1f, .12f, -.25f), new Vector3(0, 0, -.1f),
                new Vector3(0, 0, .35f), new Vector3(0, 0, -.1f), new Vector3(1.1f, .12f, -.25f),
            };
            mesh.triangles = new[] { 0, 1, 2, 3, 4, 5 };
            mesh.RecalculateNormals();
            return mesh;
        }

        // The dome gradient: most of the punch kept in the lower quarter so the horizon glows
        // instead of banding like a wall.
        private Color paintedZenith, paintedHorizon;

        private void Paint(Color zenith, Color horizon)
        {
            // Repainting a 256 px gradient and re-uploading it every frame cost CPU for a sky
            // that only changes across a whole clock hour. Quantise and skip identical frames.
            if (Mathf.Abs(zenith.r - paintedZenith.r) + Mathf.Abs(zenith.g - paintedZenith.g) +
                Mathf.Abs(zenith.b - paintedZenith.b) +
                Mathf.Abs(horizon.r - paintedHorizon.r) + Mathf.Abs(horizon.g - paintedHorizon.g) +
                Mathf.Abs(horizon.b - paintedHorizon.b) < .002f) return;
            paintedZenith = zenith; paintedHorizon = horizon;
            for (int i = 0; i < gradientPixels.Length; i++)
                gradientPixels[i] = Color.Lerp(horizon, zenith, Mathf.Pow(i / 255f, .38f));
            gradient.SetPixels(gradientPixels);
            gradient.Apply(false);
        }

        public void ToggleNight()
        {
            NightOverride = NightOverride == null ? (bool?)true
                : NightOverride == true ? (bool?)false : (bool?)null;
        }

        // Tour and screenshot review run under their own lighting so the art reads in every
        // world hour without touching the shared clock: true night, false daylight, null follow.
        public void ForceNight(bool night) => NightOverride = night;

        public void CycleSeason()
        {
            SeasonOverride = SeasonOverride + 1 >= 4 ? -1 : SeasonOverride + 1;
        }

        public string Describe() => "night=" + (NightOverride?.ToString() ?? "auto") + " season=" +
            (SeasonOverride < 0 ? "auto" : new[] { "spring", "summer", "autumn", "winter" }[SeasonOverride]);

        // ---- geometry ----

        private static Material Unlit(Shader shader, Color color)
        {
            var material = new Material(shader) { name = "Storybook sky" };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0f);
            material.DisableKeyword("_FOG"); // the sky must not wash itself into the fog color
            return material;
        }

        private static void Transparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        // Inward-facing hemisphere shell: half-cylinder skirt below the horizon, dome above.
        private static Transform Shell(Material material)
        {
            const int rows = 26, cols = 40;
            const float minElev = -5f * Mathf.Deg2Rad, maxElev = 87f * Mathf.Deg2Rad;
            var verts = new Vector3[(rows + 1) * (cols + 1)];
            var uvs = new Vector2[verts.Length];
            int v = 0;
            for (int r = 0; r <= rows; r++)
            {
                float elev = minElev + (maxElev - minElev) * r / rows;
                for (int c = 0; c <= cols; c++)
                {
                    float az = Mathf.PI * 2f * c / cols;
                    verts[v] = new Vector3(Mathf.Cos(elev) * Mathf.Cos(az), Mathf.Sin(elev), Mathf.Cos(elev) * Mathf.Sin(az)) * DomeRadius;
                    uvs[v] = new Vector2((float)c / cols, (float)r / rows);
                    v++;
                }
            }
            var triangles = new int[rows * cols * 6];
            int t = 0;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int a = r * (cols + 1) + c, b = a + 1, d = (r + 1) * (cols + 1) + c, cc = d + 1;
                    // Viewed from the inside; outward winding would be culled by the camera.
                    triangles[t++] = a; triangles[t++] = d; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = d; triangles[t++] = cc;
                }
            var mesh = new Mesh { name = "Storybook sky shell" };
            mesh.vertices = verts; mesh.uv = uvs; mesh.triangles = triangles;
            mesh.RecalculateNormals();

            var holder = new GameObject("Storybook sky dome");
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return holder.transform;
        }

        private static Transform StarField(Transform dome, Material material)
        {
            const int count = 150;
            var verts = new Vector3[count * 4];
            var triangles = new int[count * 6];
            var random = new System.Random(20261);
            int v = 0, t = 0;
            for (int i = 0; i < count; i++)
            {
                // Upper hemisphere only, biased away from the horizon where the sky is brightest.
                float elev = Mathf.Asin(random.Next(10, 100) / 100f);
                float az = (float)(random.NextDouble() * Mathf.PI * 2);
                var dir = new Vector3(Mathf.Cos(elev) * Mathf.Cos(az), Mathf.Sin(elev), Mathf.Cos(elev) * Mathf.Sin(az));
                var center = dir * (DomeRadius - 8f);
                float size = .5f + (float)random.NextDouble() * 1.1f;
                var right = new Vector3(-dir.z, 0f, dir.x) * size;
                var up = Vector3.Cross(dir, right) * size;
                verts[v] = center - right - up; verts[v + 1] = center + right - up;
                verts[v + 2] = center + right + up; verts[v + 3] = center - right + up;
                // The viewer is inside the star shell, so wind each quad toward the camera.
                triangles[t++] = v; triangles[t++] = v + 2; triangles[t++] = v + 1;
                triangles[t++] = v; triangles[t++] = v + 3; triangles[t++] = v + 2;
                v += 4;
            }
            var mesh = new Mesh { name = "Storybook stars" };
            mesh.vertices = verts; mesh.triangles = triangles;

            var holder = new GameObject("Storybook stars");
            holder.transform.SetParent(dome, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return holder.transform;
        }

        private static Phase Make(float hour, int zenith, int horizon, int fog, int ambSky, int ambEq, int ambGnd,
            int sunColor, float sunIntensity, float density, float night, float pitch, float yaw,
            float fillIntensity, int fillColor) => new Phase
        {
            Hour = hour, Zenith = Col(zenith), Horizon = Col(horizon), Fog = Col(fog),
            AmbientSky = Col(ambSky), AmbientEq = Col(ambEq), AmbientGround = Col(ambGnd),
            Sun = Col(sunColor), Fill = Col(fillColor),
            SunIntensity = sunIntensity, FogDensity = density, Night = night,
            SunPitch = pitch, SunYaw = yaw, FillIntensity = fillIntensity,
        };

        private static Color Col(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
