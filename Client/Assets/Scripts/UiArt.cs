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
