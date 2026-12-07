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

        // Pixel art: every shape is drawn at a few texels and enlarged with hard edges, so the
        // UI reads as chunky game pixels instead of soft vector paper.
        public static Sprite Plaque() => PixelFrame(9, 3, 0, 2);     // raised button
        public static Sprite Card() => PixelFrame(13, 4, 1, 3);      // framed paper panel
        public static Sprite Chip() => PixelFrame(7, 2, 0, 2);       // small raised tag
        public static Sprite Hud() => PixelFrame(7, 2, 2, 2);        // flat dark overlay plate

        private static Sprite PixelFrame(int size, int border, int kind, int scale)
        {
            int px = size * scale;
            var texture = new Texture2D(px, px, TextureFormat.RGBA32, false)
            { name = "Pixel plate", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color32[px * px];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x), dy = Mathf.Min(y, size - 1 - y), d = Mathf.Min(dx, dy);
                bool top = size - 1 - y == d, left = x == d, bottom = y == d, right = size - 1 - x == d;
                bool notch = dx == 0 && dy == 0 || (kind == 1 && dx + dy <= 1);
                float shade; float alpha = 1f;
                if (notch) { shade = 0; alpha = 0; }
                else if (d == 0) shade = kind == 2 ? 0f : .16f;                               // outline
                else if (kind == 2) shade = 1f;                                               // flat plate
                else if (kind == 0)
                {
                    if (d == 1) shade = (top || left) ? 1f : .66f;                            // raised bevel
                    else if (d == 2 && (bottom || right)) shade = .76f;                       // thicker underside
                    else shade = .93f;
                }
                else
                {
                    if (d < border - 1) shade = .52f;                                         // wood rim
                    else if (d == border - 1) shade = (top || left) ? .74f : 1f;              // sunk paper edge
                    else shade = .94f;
                }
                byte g = (byte)Mathf.RoundToInt(shade * 255f);
                for (int j = 0; j < scale; j++) for (int i = 0; i < scale; i++)
                    pixels[(y * scale + j) * px + x * scale + i] = new Color32(g, g, g, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            texture.SetPixels32(pixels); texture.Apply(false);
            float edge = border * scale;
            return Sprite.Create(texture, new Rect(0, 0, px, px), Vector2.zero, 100f, 0,
                SpriteMeshType.FullRect, new Vector4(edge, edge, edge, edge));
        }

        public static Sprite Square()
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Pixel square", filterMode = FilterMode.Point };
            texture.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) });
            texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, 2, 2), new Vector2(.5f, .5f), 100f);
        }

        // A hard-edged disc, for the joystick and map dots.
        public static Sprite PixelCircle(int diameter = 24)
        {
            var texture = new Texture2D(diameter, diameter, TextureFormat.RGBA32, false)
            { name = "Pixel disc", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color32[diameter * diameter];
            float r = diameter * .5f;
            for (int y = 0; y < diameter; y++) for (int x = 0; x < diameter; x++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(r, r));
                pixels[y * diameter + x] = new Color32(255, 255, 255, (byte)(d <= r - .2f ? 255 : 0));
            }
            texture.SetPixels32(pixels); texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, diameter, diameter), new Vector2(.5f, .5f), 100f);
        }

        // Ten hearts in one strip, either full red or dark empty; a horizontal fill reveals the red.
        public static Sprite HeartStrip(bool full, int hearts = 10)
        {
            string[] shape = { ".XX.XX.", "XXXXXXX", "XXXXXXX", ".XXXXX.", "..XXX..", "...X..." };
            int cell = 10, scale = 2, w = hearts * cell, h = 9;
            var texture = new Texture2D(w * scale, h * scale, TextureFormat.RGBA32, false)
            { name = full ? "Hearts full" : "Hearts empty", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color32[w * scale * h * scale];
            bool Fill(int x, int y)
            {
                int cx = x % cell - 1, cy = y - 1;                       // heart sits 1px in
                if (x % cell == 9) return false;
                int row = 5 - cy;                                         // y is up
                return cx >= 0 && cx < 7 && row >= 0 && row < 6 && shape[row][cx] == 'X';
            }
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                Color32 c = new Color32(0, 0, 0, 0);
                if (Fill(x, y))
                {
                    int row = 5 - (y - 1); bool shine = (x % cell == 2 || x % cell == 3) && row == 1;
                    c = full ? (shine ? new Color32(255, 170, 160, 255) : new Color32(214, 56, 52, 255))
                             : new Color32(72, 44, 42, 255);
                }
                else if (Fill(x - 1, y) || Fill(x + 1, y) || Fill(x, y - 1) || Fill(x, y + 1)) c = new Color32(26, 12, 12, 255);
                for (int j = 0; j < scale; j++) for (int i = 0; i < scale; i++)
                    pixels[(y * scale + j) * w * scale + x * scale + i] = c;
            }
            texture.SetPixels32(pixels); texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, w * scale, h * scale), Vector2.zero, 100f);
        }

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

        // Stroke icons: white on transparent, tinted by the Image. Each is a list of polylines
        // on a 64 grid, drawn with round caps.
        public enum Icon { Map, Journal, Build, Property, Menu, Speaker, Coin, Seed, Apple, Drumstick, Drop, Rest, Clean }

        public static Sprite IconSprite(Icon icon)
        {
            const int size = 16; const float k = size / 64f;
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
                case Icon.Drumstick:
                    for (int i = 0; i < 24; i++) strokes.Add((new[] { Pt(40, 24, 14f, i), Pt(40, 24, 14f, i + 1) }, 8f, false));
                    S(7f, false, 32, 32, 12, 52); S(8f, false, 10, 48, 16, 54);
                    break;
                case Icon.Drop:
                    S(7f, true, 32, 6, 48, 34, 46, 48, 32, 58, 18, 48, 16, 34);
                    break;
                case Icon.Rest:
                    S(7f, false, 12, 14, 36, 14, 12, 38, 36, 38);
                    S(6f, false, 40, 34, 56, 34, 40, 52, 56, 52);
                    break;
                case Icon.Clean:
                    S(6f, false, 32, 6, 32, 58); S(6f, false, 6, 32, 58, 32);
                    S(5f, false, 14, 14, 50, 50); S(5f, false, 50, 14, 14, 50);
                    break;
                case Icon.Apple:
                    for (int i = 0; i < 24; i++) strokes.Add((new[] { Pt(32, 36, 20f, i), Pt(32, 36, 20f, i + 1) }, 6f, false));
                    S(5f, false, 32, 16, 34, 6); S(5f, false, 34, 10, 46, 8);
                    break;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "UI icon " + icon, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + .5f) / k, (y + .5f) / k);
                float best = 99f;
                foreach (var (pts, width, closed) in strokes)
                {
                    int count = closed ? pts.Length : pts.Length - 1;
                    for (int i = 0; i < count; i++)
                    {
                        var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                        // Icons are authored y-down; the texture is y-up.
                        var aa = new Vector2(a.x, 64 - a.y); var bb = new Vector2(b.x, 64 - b.y);
                        float d = SegDistance(p, aa, bb) - Mathf.Max(width, 6.5f) * .5f;
                        if (d < best) best = d;
                    }
                }
                pixels[y * size + x] = new Color(1, 1, 1, best <= 0f ? 1f : 0f);
            }
            texture.SetPixels32(pixels); texture.Apply(false);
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
