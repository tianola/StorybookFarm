using System;
using System.IO;
using StorybookFarm.Client;
using UnityEditor;
using UnityEngine;

namespace StorybookFarm.EditorBuild
{
    // Writes the painted surface set into Resources so the palette loads real texture assets
    // (repeat wrap, mipmaps, sRGB) instead of generating them at startup on the player.
    // Deterministic: rerunning produces the same pixels, so the assets do not churn.
    public static class StorybookPaintPass
    {
        private const string Folder = "Assets/Resources/Storybook/Painted";
        private const int Size = 512;

        public static void Generate()
        {
            Directory.CreateDirectory(Folder);
            foreach (SurfaceKind kind in Enum.GetValues(typeof(SurfaceKind)))
            {
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Painted " + kind };
                texture.SetPixels32(PaintedSurface.Paint(kind, Size, PaintedSurface.DefaultSeed));
                texture.Apply(false, false);
                File.WriteAllBytes(PathFor(kind), texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
            }
            AssetDatabase.Refresh();
            foreach (SurfaceKind kind in Enum.GetValues(typeof(SurfaceKind)))
            {
                var importer = AssetImporter.GetAtPath(PathFor(kind)) as TextureImporter;
                if (importer == null) continue;
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = false;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.maxTextureSize = Size;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            Debug.Log("StorybookPaintPass: wrote " + Enum.GetValues(typeof(SurfaceKind)).Length + " painted surfaces to " + Folder);
        }

        public static void Ensure()
        {
            foreach (SurfaceKind kind in Enum.GetValues(typeof(SurfaceKind)))
                if (!File.Exists(PathFor(kind))) { Generate(); return; }
        }

        private static string PathFor(SurfaceKind kind) => Folder + "/" + kind.ToString().ToLowerInvariant() + ".png";
    }
}
