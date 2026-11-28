using UnityEngine;

namespace StorybookFarm.Client
{
    // The painted surface set. Each kind is written once into Resources/Storybook/Painted by
    // StorybookPaintPass (editor) and loaded by StorybookPalette at runtime.
    public enum SurfaceKind
    {
        Meadow, Soil, Path, Stone, Foliage, Cloth, Water, Produce
    }

    // Deterministic hand-painted surface generator: tileable value noise, brush mottling and
    // baked shade, colourised with the locked storybook palette. Pure function of
    // (kind, size, seed) so the same texture comes back on every machine and every rebuild,
    // and so a look regression fails a test instead of shipping quietly.
    public static class PaintedSurface
    {
        public const int DefaultSeed = 20261023;
        public const int DefaultSize = 512;

        public static Texture2D Create(SurfaceKind kind, int size = DefaultSize, int seed = DefaultSeed)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Painted " + kind,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            texture.SetPixels32(Paint(kind, size, seed));
            texture.Apply(true, false);
            return texture;
        }

        public static Color32[] Paint(SurfaceKind kind, int size, int seed)
        {
            if (size < 8) throw new System.ArgumentOutOfRangeException(nameof(size));
            var pixels = new Color32[size * size];
            var bits = unchecked((uint)seed);
            for (int y = 0; y < size; y++)
            {
                float v = (y + .5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size;
                    Color color;
                    switch (kind)
                    {
                        case SurfaceKind.Meadow: color = Meadow(u, v, x, y, bits); break;
                        case SurfaceKind.Soil: color = Soil(u, v, x, y, bits); break;
                        case SurfaceKind.Path: color = Path(u, v, x, y, bits); break;
                        case SurfaceKind.Stone: color = Stone(u, v, x, y, bits); break;
                        case SurfaceKind.Foliage: color = Foliage(u, v, x, y, bits); break;
                        case SurfaceKind.Cloth: color = Cloth(u, v, x, y, bits); break;
                        case SurfaceKind.Water: color = WaterSurface(u, v, x, y, bits); break;
                        default: color = Produce(u, v, x, y, bits); break;
                    }
                    pixels[y * size + x] = ToByte(color);
                }
            }
            return pixels;
        }

        // ---- recipes ----

        private static Color Meadow(float u, float v, int x, int y, uint seed)
        {
            // Locked GDD grass swatches (brightened for the chibi pass); ACES + the lowered
            // ambient carry the value now.
            Color deep = Hex(0x6E9448), mid = Hex(0x93BB6A), light = Hex(0xB5D081), sun = Hex(0xC9DA92);
            float patches = Fbm(u, v, 3, 3, 4, seed);
            float clumps = Fbm(u, v, 22, 22, 3, seed + 7u);
            float blades = Value(u * 160f, v * 58f, 160, 58, seed + 13u);
            Color color = Lerp(deep, mid, Saturate(patches * .85f + clumps * .45f));
            color = Lerp(color, light, Saturate((clumps - .55f) * 2.4f) * .6f);
            if (blades > .66f) color = Lerp(color, sun, Saturate((blades - .66f) * 2.2f) * .65f);
            if (clumps < .30f) color *= .93f;
            return Grain(color, x, y, seed);
        }

        private static Color Soil(float u, float v, int x, int y, uint seed)
        {
            Color deep = Hex(0x553A26), mid = Hex(0x77543A), light = Hex(0x9A7449);
            float warp = Fbm(u, v, 4, 4, 3, seed);
            float clods = Fbm(u, v, 18, 18, 3, seed + 3u);
            float furrow = .5f + .5f * Mathf.Sin((v * 5f + warp * 1.6f) * Mathf.PI * 2f);
            Color color = Lerp(deep, mid, Saturate(furrow * .8f + clods * .4f));
            color = Lerp(color, light, Saturate((furrow - .72f) * 3f) * .45f);
            float grit = Hash(x / 2, y / 2, seed + 17u);
            if (grit > .94f) color = Lerp(color, Hex(0xAD8C63), .4f);
            if (clods < .32f) color *= .9f;
            return Grain(color, x, y, seed + 5u);
        }

        private static Color Path(float u, float v, int x, int y, uint seed)
        {
            // Packed earth, not flagstones: broad wear, fine grit, a few half-buried pebbles.
            Color deep = Hex(0xBCA379), mid = Hex(0xD8C39B), light = Hex(0xE9D8B2);
            float wear = Fbm(u, v, 5, 5, 4, seed);
            float grit = Fbm(u, v, 26, 26, 3, seed + 2u);
            Color color = Lerp(deep, mid, Saturate(wear * 1.2f));
            color = Lerp(color, light, Saturate((grit - .56f) * 2.2f) * .5f);
            float pebble = Hash(x / 2, y / 2, seed + 9u);
            if (pebble > .962f) color = Lerp(color, Hex(0xB2A58B), .5f);
            if (grit < .30f) color *= .95f;
            return Grain(color, x, y, seed + 11u);
        }

        private static Color Stone(float u, float v, int x, int y, uint seed)
        {
            Color deep = Hex(0x8C8574), mid = Hex(0xB7AE9B), light = Hex(0xD6CFC0), moss = Hex(0x7A9B4E);
            float body = Fbm(u, v, 5, 5, 4, seed);
            float cracks = 1f - Mathf.Abs(2f * Fbm(u, v, 7, 7, 3, seed + 6u) - 1f);
            Color color = Lerp(deep, mid, Saturate(body * 1.15f));
            color = Lerp(color, light, Saturate((body - .62f) * 2.6f) * .55f);
            if (cracks < .10f) color = Lerp(color, deep * .74f, Saturate((.10f - cracks) * 7f));
            float lichen = Fbm(u, v, 4, 4, 2, seed + 21u);
            if (lichen > .70f) color = Lerp(color, moss, Saturate((lichen - .70f) * 2.4f) * .35f);
            return Grain(color, x, y, seed + 31u);
        }

        private static Color Foliage(float u, float v, int x, int y, uint seed)
        {
            // Soft chibi-look foliage: brighter base, lower contrast between the mid and sunlit
            // tones, and finer clusters so a leaf-clump sphere never reads as one glossy melon.
            Color deep = Hex(0x3E5C30), mid = Hex(0x6B9143), light = Hex(0xA0B855);
            float shadow = Fbm(u, v, 4, 4, 3, seed + 4u);
            Color color = Lerp(deep, deep * 1.14f, shadow);
            for (int layer = 0; layer < 2; layer++)
            {
                float highlight;
                float cover = LeafBlobs(u, v, 5 + layer * 3, seed + (uint)(layer * 47), out highlight);
                if (cover <= 0f) continue;
                Color leaf = Lerp(deep, mid, Saturate(cover * 1.5f));
                leaf = Lerp(leaf, light, Saturate((cover - .55f) * 2.2f) * (.3f + highlight * .25f));
                color = Lerp(color, leaf, Saturate(cover * 1.35f));
            }
            return Grain(color, x, y, seed + 57u);
        }

        private static Color Cloth(float u, float v, int x, int y, uint seed)
        {
            // Near-white weave so the palette tint decides the garment colour.
            float mottle = Fbm(u, v, 6, 6, 3, seed);
            float weave = (Mathf.Sin(x * Mathf.PI * .5f) + Mathf.Sin(y * Mathf.PI * .5f)) * .5f;
            float value = Saturate(.90f + mottle * .08f + weave * .03f);
            return new Color(value, value, value, 1f);
        }

        private static Color WaterSurface(float u, float v, int x, int y, uint seed)
        {
            Color deep = Hex(0x467B7D), mid = Hex(0x5E9C9A), light = Hex(0x9FD0C8);
            float warp = Fbm(u, v, 3, 3, 3, seed);
            float swell = .5f + .5f * Mathf.Sin((v * 3f + warp * 1.8f) * Mathf.PI * 2f);
            float ripple = .5f + .5f * Mathf.Sin((u * 7f - v * 2f + warp * 2.2f) * Mathf.PI * 2f);
            Color color = Lerp(deep, mid, Saturate(swell * .8f + ripple * .3f));
            if (ripple > .86f) color = Lerp(color, light, Saturate((ripple - .86f) * 5f) * .55f);
            float foam = Hash(x / 3, y / 3, seed + 19u);
            if (foam > .975f) color = Lerp(color, light, .35f);
            return Grain(color, x, y, seed + 41u);
        }

        private static Color Produce(float u, float v, int x, int y, uint seed)
        {
            // Near-white body with soft ribs, tinted per crop by the palette.
            float ribs = .5f + .5f * Mathf.Cos(u * Mathf.PI * 2f * 9f);
            float mottle = Fbm(u, v, 8, 8, 3, seed);
            float value = Saturate(.90f + ribs * .05f + mottle * .07f);
            return new Color(value, value, value, 1f);
        }

        // ---- helpers ----

        private static Color Grain(Color color, int x, int y, uint seed)
        {
            float grain = .965f + Hash(x, y, seed) * .07f;
            return new Color(Saturate(color.r * grain), Saturate(color.g * grain), Saturate(color.b * grain), 1f);
        }

        private static float LeafBlobs(float u, float v, int cells, uint seed, out float highlight)
        {
            float inv = 1f / cells;
            int cx = Mathf.FloorToInt(u * cells), cy = Mathf.FloorToInt(v * cells);
            float cover = 0f;
            highlight = 0f;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int gx = Wrap(cx + dx, cells), gy = Wrap(cy + dy, cells);
                    float jx = (gx + .15f + Hash(gx, gy, seed) * .7f) * inv;
                    float jy = (gy + .15f + Hash(gx, gy, seed + 11u) * .7f) * inv;
                    float px = WrapDelta(u - jx) * cells, py = WrapDelta(v - jy) * cells;
                    float angle = Hash(gx, gy, seed + 23u) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
                    float rx = px * ca + py * sa, ry = -px * sa + py * ca;
                    float radius = .52f + Hash(gx, gy, seed + 31u) * .34f;
                    float d = Mathf.Sqrt(rx * rx + ry * ry / 1.45f) / radius;
                    float blob = Saturate(1.08f - d * 1.15f);
                    if (blob > cover) { cover = blob; highlight = Hash(gx, gy, seed + 37u); }
                }
            }
            return cover;
        }

        private static float StoneCells(float u, float v, int cells, uint seed, out float joint)
        {
            float inv = 1f / cells;
            int cx = Mathf.FloorToInt(u * cells), cy = Mathf.FloorToInt(v * cells);
            float best = 9f;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int gx = Wrap(cx + dx, cells), gy = Wrap(cy + dy, cells);
                    float jx = (gx + .2f + Hash(gx, gy, seed) * .6f) * inv;
                    float jy = (gy + .2f + Hash(gx, gy, seed + 5u) * .6f) * inv;
                    float px = WrapDelta(u - jx) * cells, py = WrapDelta(v - jy) * cells;
                    best = Mathf.Min(best, Mathf.Sqrt(px * px + py * py) / (.55f + Hash(gx, gy, seed + 13u) * .25f));
                }
            }
            joint = best;
            return Saturate(1f - best * .72f);
        }

        private static float Value(float x, float y, int periodX, int periodY, uint seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float tx = x - x0, ty = y - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            int xa = Wrap(x0, periodX), xb = Wrap(x0 + 1, periodX);
            int ya = Wrap(y0, periodY), yb = Wrap(y0 + 1, periodY);
            float a = Hash(xa, ya, seed), b = Hash(xb, ya, seed);
            float c = Hash(xa, yb, seed), d = Hash(xb, yb, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        private static float Fbm(float u, float v, int periodX, int periodY, int octaves, uint seed)
        {
            float sum = 0f, amplitude = 1f, total = 0f;
            for (int octave = 0; octave < octaves; octave++)
            {
                sum += Value(u * periodX, v * periodY, periodX, periodY, seed + (uint)(octave * 131)) * amplitude;
                total += amplitude;
                amplitude *= .5f;
                periodX *= 2;
                periodY *= 2;
            }
            return sum / total;
        }

        private static float Hash(int x, int y, uint seed)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (seed * 83492791u);
                h ^= h >> 13;
                h *= 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static int Wrap(int value, int period)
        {
            int wrapped = value % period;
            return wrapped < 0 ? wrapped + period : wrapped;
        }

        private static float WrapDelta(float delta) => delta - Mathf.Floor(delta + .5f);

        private static float Saturate(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static Color Lerp(Color a, Color b, float t)
        {
            t = Saturate(t);
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);
        }

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        private static Color32 ToByte(Color color) => new Color32(
            (byte)Mathf.RoundToInt(Saturate(color.r) * 255f),
            (byte)Mathf.RoundToInt(Saturate(color.g) * 255f),
            (byte)Mathf.RoundToInt(Saturate(color.b) * 255f), 255);
    }
}
