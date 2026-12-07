using NUnit.Framework;
using StorybookFarm.Client.World;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // The hillside cabin is a server room whose door stood on bare grass: these drive the same
    // builders the game uses, outside and in, so the building cannot drift off its door again.
    public sealed class CabinViewTests
    {
        private GameObject root;
        private StorybookPalette palette;
        private FarmShapes shapes;
        private ModelLibrary models;

        [SetUp]
        public void Build()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.That(shader, Is.Not.Null, "URP Lit must be available; run StorybookBuild.Prepare");
            root = new GameObject("Cabin test root");
            palette = new StorybookPalette(shader);
            shapes = new FarmShapes(root.transform);
            models = new ModelLibrary(shader, palette);
        }

        [TearDown]
        public void Cleanup()
        {
            if (root != null) Object.DestroyImmediate(root);
            models.Dispose();
            shapes.Dispose();
            palette.Dispose();
        }

        [Test]
        public void TheOpenWorldDrawsTheCabinBehindItsDoor()
        {
            // Built and left to the root: OpenWorldView.Dispose uses Destroy, which edit mode refuses.
            new OpenWorldView(shapes, palette, root.transform, 20261023, models);
            var cabin = root.transform.Find("Hillside cabin");
            Assert.That(cabin, Is.Not.Null, "the world builds no cabin");
            var renderers = cabin.GetComponentsInChildren<MeshRenderer>();
            Assert.That(renderers, Is.Not.Empty);
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);

            var door = WorldGen.CabinDoor;
            // The house stands just north of the door point and faces it.
            Assert.That(bounds.Contains(new Vector3(door.x, 1.5f, door.y + 3f)), Is.True, "no building behind the door: " + bounds);
            Assert.That(bounds.max.y, Is.GreaterThan(3f), "the cabin should stand taller than its footing");
            // Nothing of the cabin reaches into the village green or the farm yard.
            Assert.That(bounds.max.z, Is.LessThan(WorldGen.VillageCenter.y + 2f));
            Assert.That(bounds.min.z, Is.GreaterThan(WorldGen.HubHalfZ));
        }

        [Test]
        public void TheCabinInteriorIsBuiltWithTimberWalls()
        {
            var markers = new MarkerKit(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit"));
            var view = new InteriorView(shapes, palette, root.transform, models, markers);
            var def = new InteriorSnapshot
            {
                id = HomeFocus.CabinId, name = "Hillside cabin", kind = "home",
                baseX = 660, baseZ = 0, halfWidth = 3.4f, halfDepth = 3f, open = true,
                fixtures = new[]
                {
                    new FixtureSnapshot { id = "door", kind = "door", label = "Door", x = 660, z = -2.65f, radius = 1.6f },
                    new FixtureSnapshot { id = "bed", kind = "bed", label = "Cabin bed", x = 658.6f, z = -1f, radius = 2.2f },
                    new FixtureSnapshot { id = "chest", kind = "chest", label = "Cabin chest", x = 662.2f, z = -1.8f, radius = 1.6f, containerId = "chest:cabin" },
                    new FixtureSnapshot { id = "hearth", kind = "hearth", label = "Cabin hearth", x = 662f, z = 1.8f, radius = 2f }
                }
            };

            view.Show(def);
            var built = GameObject.Find("Interior cabin");
            Assert.That(built, Is.Not.Null);
            int walls = 0;
            foreach (var renderer in built.GetComponentsInChildren<MeshRenderer>())
            {
                var position = renderer.transform.position;
                Assert.That(position.x, Is.InRange(650f, 670f), renderer.name + " left the room");
                Assert.That(position.z, Is.InRange(-10f, 10f), renderer.name + " left the room");
                if (renderer.name != "Wall") continue;
                walls++;
                Assert.That(renderer.sharedMaterial, Is.SameAs(palette.Wood), "the cabin's walls are logs, not plaster");
            }
            Assert.That(walls, Is.GreaterThanOrEqualTo(4), "back, sides and the south wall");
            Assert.That(GameObject.Find("Fire"), Is.Not.Null, "the cabin hearth is drawn");

            view.Hide();
            Assert.That(GameObject.Find("Interior cabin"), Is.Null);
            markers.Dispose();
        }
    }
}
