using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // The wild-region beasts: every kind the server can send gets a body, and each announced
    // attack shape (charge lane, volley spot, slam ring) is drawn where the server says it lands.
    public sealed class BeastViewTests
    {
        private static readonly string[] Kinds =
            { "ram", "toad", "brute", "stag", "matriarch", "crab", "briar", "frostmane", "wyrm", "mire", "tyrant" };

        private static void WithView(System.Action<GameplayView, Transform> body)
        {
            var root = new GameObject("Beast view regression");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var palette = new StorybookPalette(shader);
            var shapes = new FarmShapes(root.transform);
            var models = new ModelLibrary(shader, palette);
            var markers = new MarkerKit(Shader.Find("Universal Render Pipeline/Unlit") ?? shader);
            try { body(new GameplayView(shapes, palette, root.transform, models, markers), root.transform); }
            finally
            {
                Object.DestroyImmediate(root);
                markers.Dispose(); models.Dispose(); shapes.Dispose(); palette.Dispose();
            }
        }

        private static int ActiveHalos(Transform beast)
        {
            var count = 0;
            foreach (Transform child in beast)
                if (child.name == "Halo" && child.gameObject.activeSelf) count++;
            return count;
        }

        [Test] public void Every_new_kind_gets_a_body_and_a_health_bar()
        {
            WithView((view, root) =>
            {
                var beasts = new EnemySnapshot[Kinds.Length];
                for (var i = 0; i < Kinds.Length; i++)
                    beasts[i] = new EnemySnapshot { id = 11 + i, kind = Kinds[i], x = i * 8, z = 10, alive = true,
                        health = 100, maxHealth = 100, boss = i >= 3 };
                view.Apply(new FarmSnapshot { enemies = beasts }, null);
                foreach (var beast in beasts)
                {
                    var drawn = root.Find("Gameplay markers/Enemy " + beast.id + " " + beast.kind);
                    Assert.That(drawn, Is.Not.Null, beast.kind);
                    Assert.That(drawn.Find("Enemy status/Health fill"), Is.Not.Null, beast.kind);
                    Assert.That(drawn.childCount, Is.GreaterThan(3), beast.kind + " has no body.");
                }
            });
        }

        [Test] public void A_charge_draws_a_lane_and_a_volley_draws_one_spot_where_it_will_land()
        {
            WithView((view, root) =>
            {
                var ram = new EnemySnapshot { id = 11, kind = "ram", x = 0, z = 0, alive = true, health = 90,
                    maxHealth = 90, state = "chasing", attackAtUnixMs = 10000, attackKind = "charge",
                    attackLength = 7f, aimX = 0, aimZ = 5 };
                var farm = new FarmSnapshot { enemies = new[] { ram } };
                view.Apply(farm, null);
                var drawn = root.Find("Gameplay markers/Enemy 11 ram");
                // Five lane marks, and neither the bite ring nor the spot ring.
                Assert.That(ActiveHalos(drawn), Is.EqualTo(5));
                var far = 0f;
                foreach (Transform child in drawn)
                    if (child.name == "Halo" && child.gameObject.activeSelf) far = Mathf.Max(far, child.position.z);
                Assert.That(far, Is.EqualTo(7f).Within(.05f), "The lane must reach its full length.");

                ram.kind = "ram"; ram.attackKind = "volley"; ram.aimX = 4; ram.aimZ = 6;
                view.Apply(farm, null);
                Assert.That(ActiveHalos(drawn), Is.EqualTo(1));
                foreach (Transform child in drawn)
                    if (child.name == "Halo" && child.gameObject.activeSelf)
                        Assert.That(Vector2.Distance(new Vector2(child.position.x, child.position.z), new Vector2(4, 6)),
                            Is.LessThan(.05f));

                ram.attackKind = "slam";
                view.Apply(farm, null);
                Assert.That(ActiveHalos(drawn), Is.EqualTo(1));
                ram.attackAtUnixMs = 0;
                view.Apply(farm, null);
                Assert.That(ActiveHalos(drawn), Is.EqualTo(0));
            });
        }
    }
}
