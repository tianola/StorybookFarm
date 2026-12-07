using UnityEngine;

namespace StorybookFarm.Client
{
    // Tiny one-off texture helpers so the HUD is soft-edged like the world, not UI-default.
    //
    // Every shape ships with a nine-slice border and is drawn sliced. Without one, Unity
    // stretches the whole bitmap: a corner radius authored for a 72 px button grew with the
    // rect until the field journal was a blurry 540 px ellipse that cropped its own text.
    // Sliced, the corners keep the radius they were painted at whatever size the panel is.
    public static class UiArt
    {
        public static Sprite Circle(int diameter = 96) =>
            Rounded(diameter, diameter, diameter * 0.5f - 1);

        // A button-sized capsule: the radius is half its height, so a short wide button is a
        // pill and a tall one is a rounded rectangle.
        public static Sprite Pill(int width = 180, int height = 72) =>
            Rounded(width, height, height * 0.5f - 1);

        // A page: a big panel with a corner a reader would call a corner. Used for the journal,
        // the map and anything else that should look like paper rather than a lozenge.
        public static Sprite Page(int corner = 22) =>
            Rounded(corner * 3, corner * 3, corner - 1);


        // ---- Paper and wood -------------------------------------------------------------
        // Textured, framed shapes painted in greys so a tint still picks the material: white
        // interior becomes the tint, the dark rim becomes a deeper shade of it. Grain is a few
        // percent of brightness so text on top stays readable.

        public static Sprite Plaque() => Framed(96, 48, 12, 3, false);
        public static Sprite Card() => Framed(90, 90, 16, 4, true);
        public static Sprite Chip() => Framed(64, 24, 11, 2, false);

        private static float Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        private static float Noise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(xi, yi), Hash(xi + 1, yi), fx),
                Mathf.Lerp(Hash(xi, yi + 1), Hash(xi + 1, yi + 1), fx), fy);
        }

        private static Sprite Framed(int width, int height, float radius, int border, bool nails)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            { name = "Paper plate", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[width * height];
            Vector2 center = new Vector2(width * .5f, height * .5f);
            Vector2 half = new Vector2(width * .5f - radius, height * .5f - radius);
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                Vector2 point = new Vector2(x + .5f, y + .5f) - center;
                Vector2 closest = new Vector2(Mathf.Clamp(point.x, -half.x, half.x), Mathf.Clamp(point.y, -half.y, half.y));
                float outside = Vector2.Distance(point, closest) - radius;
                float alpha = Mathf.Clamp01(.5f - outside);
                float depth = -outside;            // pixels in from the edge
                float shade;
                if (depth < border) shade = .46f + .10f * Noise(x * .35f, y * .9f);          // dark wood rim
                else if (depth < border + 1.2f) shade = point.y > 0 ? .98f : .80f;           // lit top, shaded bottom bevel
                else
                {
                    float fibre = Noise(x * .06f, y * 1.4f);                                 // long horizontal fibres
                    float cloud = Noise(x * .11f, y * .11f);
                    shade = .93f + .045f * fibre + .03f * cloud + .012f * (Hash(x, y) - .5f);
                }
                if (nails)
                {
                    float inset = radius * .62f;
                    Vector2 corner = new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.y));
                    float dn = Vector2.Distance(corner, new Vector2(width * .5f - inset, height * .5f - inset));
                    if (dn < 2.4f) shade = Mathf.Min(shade, .50f + .12f * dn);
                }
                byte g = (byte)Mathf.RoundToInt(Mathf.Clamp01(shade) * 255f);
                pixels[y * width + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            texture.SetPixels32(pixels); texture.Apply();
            float edge = Mathf.Min(radius + 1f, Mathf.Min(width, height) * .5f - 1f);
            return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.zero, 100f, 0,
                SpriteMeshType.FullRect, new Vector4(edge, edge, edge, edge));
        }

        // Stroke icons: white on transparent, tinted by the Image. Each is a list of polylines
        // on a 64 grid, drawn with round caps.
        public enum Icon { Map, Journal, Build, Property, Menu, Speaker, Coin, Seed, Apple }

        public static Sprite IconSprite(Icon icon)
        {
            const int size = 64;
            var strokes = new System.Collections.Generic.List<(Vector2[] pts, float width, bool closed)>();
            void S(float w, bool closed, params float[] c)
            {
                var pts = new Vector2[c.Length / 2];
                for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(c[i * 2], c[i * 2 + 1]);
                strokes.Add((pts, w, closed));
            }
            switch (icon)
            {
                case Icon.Map:
                    S(4.5f, true, 8, 50, 8, 12, 24, 18, 40, 10, 56, 16, 56, 54, 40, 48, 24, 56);
                    S(3.5f, false, 24, 18, 24, 56); S(3.5f, false, 40, 10, 40, 48);
                    break;
                case Icon.Journal:
                    S(4.5f, true, 6, 14, 32, 20, 58, 14, 58, 52, 32, 58, 6, 52);
                    S(4f, false, 32, 20, 32, 58);
                    break;
                case Icon.Build:
                    S(7f, false, 18, 52, 40, 26);
                    S(13f, false, 33, 12, 55, 30);
                    break;
                case Icon.Property:
                    S(5f, false, 6, 34, 32, 10, 58, 34);
                    S(4.5f, false, 14, 30, 14, 56, 50, 56, 50, 30);
                    S(4f, false, 28, 56, 28, 40, 38, 40, 38, 56);
                    break;
                case Icon.Menu:
                    S(5f, false, 10, 18, 54, 18); S(5f, false, 10, 32, 54, 32); S(5f, false, 10, 46, 54, 46);
                    break;
                case Icon.Speaker:
                    S(4.5f, true, 8, 25, 20, 25, 34, 13, 34, 51, 20, 39, 8, 39);
                    S(4f, false, 43, 23, 49, 32, 43, 41); S(4f, false, 50, 15, 59, 32, 50, 49);
                    break;
                case Icon.Coin:
                    for (int i = 0; i < 24; i++) strokes.Add((new[] { Pt(32, 32, 24f, i), Pt(32, 32, 24f, i + 1) }, 6f, false));
                    S(5f, false, 32, 20, 32, 44); S(4f, false, 25, 25, 39, 25);
                    break;
                case Icon.Seed:
                    S(6f, true, 32, 8, 50, 30, 32, 56, 14, 30);
                    S(4f, false, 32, 18, 32, 50);
                    break;
                case Icon.Apple:
                    for (int i = 0; i < 24; i++) strokes.Add((new[] { Pt(32, 36, 20f, i), Pt(32, 36, 20f, i + 1) }, 6f, false));
                    S(5f, false, 32, 16, 34, 6); S(5f, false, 34, 10, 46, 8);
                    break;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "UI icon " + icon, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + .5f, y + .5f);
                float best = 99f;
                foreach (var (pts, width, closed) in strokes)
                {
                    int count = closed ? pts.Length : pts.Length - 1;
                    for (int i = 0; i < count; i++)
                    {
                        var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                        // Icons are authored y-down; the texture is y-up.
                        var aa = new Vector2(a.x, size - a.y); var bb = new Vector2(b.x, size - b.y);
                        float d = SegDistance(p, aa, bb) - width * .5f;
                        if (d < best) best = d;
                    }
                }
                pixels[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01(.5f - best));
            }
            texture.SetPixels32(pixels); texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f);
        }

        private static Vector2 Pt(float cx, float cy, float r, int step)
        {
            float a = step / 24f * Mathf.PI * 2f;
            return new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
        }

        private static float SegDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector2.Distance(p, a + ab * t);
        }

        private static Sprite Rounded(int width, int height, float radius)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            { name = "Soft UI shape", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[width * height];
            Vector2 center = new Vector2(width * .5f, height * .5f);
            Vector2 half = new Vector2(width * .5f - radius, height * .5f - radius);
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                Vector2 point = new Vector2(x + .5f, y + .5f) - center;
                Vector2 closest = new Vector2(Mathf.Clamp(point.x, -half.x, half.x), Mathf.Clamp(point.y, -half.y, half.y));
                float outside = Vector2.Distance(point, closest) - radius;
                pixels[y * width + x] = new Color(1, 1, 1, Mathf.Clamp01(.5f - outside));
            }
            texture.SetPixels32(pixels); texture.Apply();
            // The border is the painted corner plus a pixel, so the stretched middle never eats
            // into the curve.
            float edge = Mathf.Min(radius + 1f, Mathf.Min(width, height) * .5f - 1f);
            return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.zero, 100f, 0,
                SpriteMeshType.FullRect, new Vector4(edge, edge, edge, edge));
        }
    }
}
