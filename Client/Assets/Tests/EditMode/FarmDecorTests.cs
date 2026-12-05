using System.Collections.Generic;
using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    public sealed class FarmDecorTests
    {
        private static DecorSnapshot D(int id, string kind, float x, float z) =>
            new DecorSnapshot { id = id, kind = kind, x = x, z = z };

        [Test] public void NewDecorationsAreBuiltAndNothingIsRemovedFromAnEmptyFarm()
        {
            var add = new List<DecorSnapshot>(); var remove = new List<int>();
            FarmDecor.Diff(new Dictionary<int, (string, float, float)>(), new[] { D(0, "hedge", 3, 0), D(1, "bench", 6, 3) }, add, remove);
            Assert.That(add.Count, Is.EqualTo(2));
            Assert.That(remove, Is.Empty);
        }

        [Test] public void AnUnchangedDecorationIsLeftAlone()
        {
            var have = new Dictionary<int, (string, float, float)> { { 0, ("hedge", 3f, 0f) } };
            var add = new List<DecorSnapshot>(); var remove = new List<int>();
            FarmDecor.Diff(have, new[] { D(0, "hedge", 3, 0) }, add, remove);
            Assert.That(add, Is.Empty);
            Assert.That(remove, Is.Empty);
        }

        [Test] public void ATakenDownDecorationIsRemoved()
        {
            var have = new Dictionary<int, (string, float, float)> { { 0, ("hedge", 3f, 0f) }, { 1, ("bench", 6f, 3f) } };
            var add = new List<DecorSnapshot>(); var remove = new List<int>();
            FarmDecor.Diff(have, new[] { D(1, "bench", 6, 3) }, add, remove);
            Assert.That(add, Is.Empty);
            Assert.That(remove, Is.EqualTo(new[] { 0 }));
        }

        [Test] public void ADecorationThatChangedKindUnderTheSameIdIsRebuilt()
        {
            var have = new Dictionary<int, (string, float, float)> { { 2, ("hedge", 3f, 0f) } };
            var add = new List<DecorSnapshot>(); var remove = new List<int>();
            FarmDecor.Diff(have, new[] { D(2, "lantern", 3, 0) }, add, remove);
            Assert.That(add.Count, Is.EqualTo(1));
            Assert.That(remove, Is.EqualTo(new[] { 2 }));
        }

        [Test] public void NoDecorListTakesEverythingDown()
        {
            var have = new Dictionary<int, (string, float, float)> { { 0, ("hedge", 3f, 0f) } };
            var add = new List<DecorSnapshot>(); var remove = new List<int>();
            FarmDecor.Diff(have, null, add, remove);
            Assert.That(remove, Is.EqualTo(new[] { 0 }));
        }

        [Test] public void BoundaryPostsSitOnTheCircleTheServerEnforces()
        {
            foreach (var radius in new[] { 12f, 18f, 24f, 30f })
            {
                var posts = FarmDecor.BoundaryPosts(radius);
                Assert.That(posts.Length, Is.GreaterThanOrEqualTo(Mathf.FloorToInt(2f * Mathf.PI * radius / FarmDecor.PostSpacing)));
                foreach (var post in posts)
                {
                    var dx = post.x; var dz = post.y - FarmDecor.CenterZ;
                    Assert.That(Mathf.Sqrt(dx * dx + dz * dz), Is.EqualTo(radius).Within(.01f));
                }
            }
        }

        [Test] public void PostsAreEvenlySpaced()
        {
            var posts = FarmDecor.BoundaryPosts(12f);
            var gap = Vector2.Distance(posts[0], posts[1]);
            for (int i = 1; i < posts.Length; i++)
                Assert.That(Vector2.Distance(posts[i], posts[(i + 1) % posts.Length]), Is.EqualTo(gap).Within(.01f));
            Assert.That(gap, Is.LessThanOrEqualTo(FarmDecor.PostSpacing * 1.1f));
        }

        [Test] public void NoRadiusMeansNoPosts() => Assert.That(FarmDecor.BoundaryPosts(0f), Is.Empty);
    }
}
