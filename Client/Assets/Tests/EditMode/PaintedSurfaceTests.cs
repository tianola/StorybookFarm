using System;
using NUnit.Framework;
using StorybookFarm.Client;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // Pins the art pass: the painted texture set must stay deterministic, tileable, opaque and
    // tintable. A look regression should fail here rather than only being visible on screen.
    public sealed class PaintedSurfaceTests
    {
        private const int Size = 48;

        [Test]
        public void EverySurfaceIsFullyOpaqueAndSized()
        {
            foreach (SurfaceKind kind in Enum.GetValues(typeof(SurfaceKind)))
            {
                var pixels = PaintedSurface.Paint(kind, Size, PaintedSurface.DefaultSeed);
                Assert.That(pixels.Length, Is.EqualTo(Size * Size), kind.ToString());
                foreach (var pixel in pixels)
                    Assert.That(pixel.a, Is.EqualTo(255), kind + " has a transparent texel");
            }
        }

        [Test]
        public void PaintIsDeterministicForTheSameSeed()
        {
            foreach (SurfaceKind kind in Enum.GetValues(typeof(SurfaceKind)))
            {
                var first = PaintedSurface.Paint(kind, Size, 12345);
                var second = PaintedSurface.Paint(kind, Size, 12345);
                CollectionAssert.AreEqual(first, second, kind + " is not deterministic");
            }
        }

        [Test]
        public void DifferentSeedsChangeTheGrain()
        {
            var first = PaintedSurface.Paint(SurfaceKind.Meadow, Size, 1);
            var second = PaintedSurface.Paint(SurfaceKind.Meadow, Size, 2);
            int changed = 0;
            for (int i = 0; i < first.Length; i++) if (!first[i].Equals(second[i])) changed++;
            Assert.That(changed, Is.GreaterThan(first.Length / 2));
        }

        [Test]
        public void EachSurfaceKindPaintsItsOwnLook()
        {
            var meadow = PaintedSurface.Paint(SurfaceKind.Meadow, Size, PaintedSurface.DefaultSeed);
            var soil = PaintedSurface.Paint(SurfaceKind.Soil, Size, PaintedSurface.DefaultSeed);
            int changed = 0;
            for (int i = 0; i < meadow.Length; i++) if (!meadow[i].Equals(soil[i])) changed++;
            Assert.That(changed, Is.GreaterThan(meadow.Length * 3 / 4), "meadow and soil painted the same surface");
        }

        [Test]
        public void EdgesContinueAcrossTheWrapSeam()
        {
            // A repeat-wrapped tile is only seamless if the last column is a continuous step from
            // the first one. Mean colour step across both seams must stay under 6%.
            foreach (SurfaceKind kind in Enum.GetValues(typeof(SurfaceKind)))
            {
                var pixels = PaintedSurface.Paint(kind, Size, PaintedSurface.DefaultSeed);
                double horizontal = 0, vertical = 0;
                for (int i = 0; i < Size; i++)
                {
                    horizontal += Step(pixels[i * Size], pixels[i * Size + Size - 1]);
                    vertical += Step(pixels[i], pixels[Size * (Size - 1) + i]);
                }
                Assert.That(horizontal / Size, Is.LessThan(.06), kind + " left/right seam");
                Assert.That(vertical / Size, Is.LessThan(.06), kind + " top/bottom seam");
            }
        }

        [Test]
        public void TintableSurfacesAreNeutral()
        {
            // Cloth and produce are multiplied by palette swatches at runtime, so the texture
            // itself must not carry colour or every garment and crop would be shifted.
            foreach (var kind in new[] { SurfaceKind.Cloth, SurfaceKind.Produce })
            {
                foreach (var pixel in PaintedSurface.Paint(kind, Size, PaintedSurface.DefaultSeed))
                {
                    int max = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
                    int min = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
                    Assert.That(max - min, Is.LessThanOrEqualTo(5), kind + " is not neutral");
                }
            }
        }

        private static double Step(Color32 a, Color32 b) =>
            (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)) / (3d * 255d);
    }
}
