using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // Building a room is geometry, not simulation, but a typo in a fixture would only show up
    // when a player steps inside. This drives the same builder the game uses.
    public sealed class InteriorViewTests
    {
        private GameObject root;

        [TearDown]
        public void Cleanup()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        [Test]
        public void A_room_is_built_at_its_server_coordinates_and_can_be_hidden_again()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.That(shader, Is.Not.Null, "URP Lit must be available; run StorybookBuild.Prepare");

            root = new GameObject("Interior test root");
            var palette = new StorybookPalette(shader);
            var shapes = new FarmShapes(root.transform);
            // The real library and marker kit: a room built with the Kenney fixtures is what the
            // player walks into, and a mis-scaled model would escape the room bounds asserted
            // below exactly the way a typo in the authored geometry would.
            var models = new ModelLibrary(shader, palette);
            var markers = new MarkerKit(Shader.Find("Universal Render Pipeline/Unlit") ?? shader);
            var view = new InteriorView(shapes, palette, root.transform, models, markers);
            var def = new InteriorSnapshot
            {
                id = "cottage", name = "Homestead cottage", kind = "home",
                baseX = 400, baseZ = 0, halfWidth = 3.8f, halfDepth = 3.2f, open = true,
                fixtures = new[]
                {
                    new FixtureSnapshot { id = "door", kind = "door", label = "Door", x = 400, z = -2.85f, radius = 1.6f },
                    new FixtureSnapshot { id = "bed", kind = "bed", label = "Bed", x = 398.4f, z = -1.2f, radius = 2.2f },
                    new FixtureSnapshot { id = "chest", kind = "chest", label = "Chest", x = 402.2f, z = -2, radius = 1.8f, containerId = "chest:cottage" },
                    new FixtureSnapshot { id = "hearth", kind = "hearth", label = "Hearth", x = 402.2f, z = 2, radius = 2f }
                }
            };

            view.Show(def);
            Assert.That(view.Active, Is.True);
            var built = GameObject.Find("Interior cottage");
            Assert.That(built, Is.Not.Null);
            var renderers = built.GetComponentsInChildren<MeshRenderer>();
            Assert.That(renderers.Length, Is.GreaterThan(40), "the shell, floor, beams and fixtures should be built");
            for (int i = 0; i < renderers.Length; i++)
            {
                var position = renderers[i].transform.position;
                Assert.That(position.x, Is.InRange(390f, 410f), renderers[i].name + " left the room");
                Assert.That(position.z, Is.InRange(-10f, 10f), renderers[i].name + " left the room");
            }

            // Showing the same room again must not stack a second copy.
            var before = built.transform.childCount;
            view.Show(def);
            var again = GameObject.Find("Interior cottage");
            Assert.That(again, Is.EqualTo(built), "Showing the same room twice rebuilt it");
            Assert.That(again.transform.childCount, Is.EqualTo(before));

            view.Hide();
            Assert.That(view.Active, Is.False);
            Assert.That(GameObject.Find("Interior cottage"), Is.Null);
            markers.Dispose();
            models.Dispose();
            shapes.Dispose();
            palette.Dispose();
        }
    }
}
