using UnityEngine;

namespace StorybookFarm.Client
{
    // Tiny one-off texture helpers so the HUD is soft-edged like the world, not UI-default.
    public static class UiArt
    {
        public static Sprite Circle(int diameter = 96) =>
            Rounded(diameter, diameter, diameter * 0.5f - 1);

        public static Sprite Pill(int width = 180, int height = 72) =>
            Rounded(width, height, height * 0.5f - 1);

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
            return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.zero);
        }
    }
}
