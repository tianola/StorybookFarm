using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // The client may only offer what the snapshot says exists. A doorway is a focus outdoors; a
    // room's own door, storage and fixtures are focuses indoors, and nothing else is reachable.
    public sealed class InteriorFocusTests
    {
        private static FarmSnapshot Farm(bool open = true)
        {
            return new FarmSnapshot
            {
                revision = 5,
                coins = 30, seeds = 6, harvest = 0,
                plots = new PlotSnapshot[0],
                players = new[] { new PlayerSnapshot { id = "me", x = -7, z = 3 } },
                interiors = new[]
                {
                    new InteriorSnapshot
                    {
                        id = "cottage", name = "Homestead cottage", kind = "home", doorLabel = "Cottage door",
                        doorX = -7, doorZ = 3, doorRadius = 2.4f,
                        baseX = 400, baseZ = 0, halfWidth = 3.8f, halfDepth = 3.2f,
                        spawnX = 400, spawnZ = -2, openHour = 0, closeHour = 24, open = open,
                        fixtures = new[]
                        {
                            new FixtureSnapshot { id = "door", kind = "door", label = "Door", x = 400, z = -2.85f, radius = 1.6f },
                            new FixtureSnapshot { id = "bed", kind = "bed", label = "Cottage bed", x = 398.4f, z = -1.2f, radius = 2.2f },
                            new FixtureSnapshot
                            {
                                id = "chest", kind = "chest", label = "Home chest", x = 402.2f, z = -2, radius = 1.8f,
                                containerId = "chest:cottage"
                            }
                        }
                    }
                },
                containers = new[]
                {
                    new ContainerSnapshot
                    {
                        id = "chest:cottage", label = "Home chest", kind = "chest", interiorId = "cottage",
                        x = 402.2f, z = -2, radius = 1.8f, capacityKg = 60, weight = 9,
                        items = new[] { new ItemSlot { item = "plateArmor", name = "Knight plate", count = 1, weight = 9 } }
                    }
                }
            };
        }

        [Test]
        public void A_doorway_outdoors_offers_entry_with_the_room_id()
        {
            var focus = FocusResolver.Resolve(Farm(), new Vector2(-7, 3), true);
            Assert.That(focus, Is.Not.Null);
            Assert.That(focus.Primary.action, Is.EqualTo("enter"));
            Assert.That(focus.Primary.interiorId, Is.EqualTo("cottage"));
            Assert.That(focus.title, Does.Not.Contain("locked"));

            var locked = FocusResolver.Resolve(Farm(open: false), new Vector2(-7, 3), true);
            Assert.That(locked.Primary.action, Is.EqualTo("enter"));
            Assert.That(locked.Primary.label, Does.Contain("Locked"));
        }

        [Test]
        public void Inside_only_the_room_fixtures_are_reachable()
        {
            var chest = FocusResolver.Resolve(Farm(), new Vector2(402.2f, -2), true, "cottage");
            Assert.That(chest.Primary.action, Is.EqualTo("openContainer"));
            Assert.That(chest.Primary.containerId, Is.EqualTo("chest:cottage"));
            Assert.That(chest.title, Does.Contain("/60 kg"));

            var bed = FocusResolver.Resolve(Farm(), new Vector2(398.4f, -1.2f), true, "cottage");
            Assert.That(bed.Primary.action, Is.EqualTo("sleep"));

            var door = FocusResolver.Resolve(Farm(), new Vector2(400, -2.85f), true, "cottage");
            Assert.That(door.Primary.action, Is.EqualTo("exitInterior"));

            // The middle of the room has nothing to do; outdoor nodes and doors must not leak in.
            Assert.That(FocusResolver.Resolve(Farm(), new Vector2(400, 1.4f), true, "cottage"), Is.Null);
            Assert.That(FocusResolver.Resolve(Farm(), new Vector2(-7, 3), true, "cottage"), Is.Null);
        }

        [Test]
        public void A_trunk_is_a_focus_next_to_the_vehicle()
        {
            var farm = Farm();
            farm.containers = new[]
            {
                new ContainerSnapshot
                {
                    id = "trunk:Iris", label = "Compact car trunk", kind = "trunk", interiorId = "",
                    x = 20, z = 20, radius = 3, capacityKg = 60, weight = 0,
                    items = new ItemSlot[0]
                }
            };
            var focus = FocusResolver.Resolve(farm, new Vector2(20, 20), true);
            Assert.That(focus.Primary.action, Is.EqualTo("openContainer"));
            Assert.That(focus.Primary.containerId, Is.EqualTo("trunk:Iris"));
            Assert.That(FocusResolver.Resolve(farm, new Vector2(20, 30), true), Is.Null);
        }
    }
}
