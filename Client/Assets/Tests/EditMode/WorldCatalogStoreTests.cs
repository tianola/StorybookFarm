using NUnit.Framework;
using StorybookFarm.Protocol;

namespace StorybookFarm.Client.Tests
{
    // The client takes the authored valley once at join and the server stops repeating it. These
    // tests pin the merge that makes that invisible to every view downstream.
    public sealed class WorldCatalogStoreTests
    {
        private static WorldCatalog Catalog()
        {
            return new WorldCatalog
            {
                hash = "abc",
                nodes = new[] { new NodeSnapshot { id = 7, kind = "wood", label = "Old pine stand", x = -12, z = 200 } },
                wildlife = new[] { new WildlifeSnapshot { id = 3, kind = "deer", name = "Red deer", gift = "wool" } },
                npcs = new[] { new NpcSnapshot { id = "mira", name = "Mira", role = "Steward", place = "Market", greeting = "Morning.", interiorId = "hall" } },
                interiors = new[]
                {
                    new InteriorSnapshot
                    {
                        id = "hall", name = "Village hall", kind = "hall", doorLabel = "Hall",
                        baseX = 4, baseZ = 5, halfWidth = 3, halfDepth = 2, openHour = 8, closeHour = 18,
                        hours = "8-18", open = true, fixtures = new FixtureSnapshot[0]
                    }
                }
            };
        }

        private static FarmSnapshot StateOnly()
        {
            return new FarmSnapshot
            {
                revision = 2, serverUnixMs = 1000,
                plots = new PlotSnapshot[0],
                players = new[] { new PlayerSnapshot { id = "me" } },
                nodes = new[] { new NodeSnapshot { id = 7, ready = true, secondsRemaining = 0 } },
                wildlife = new[] { new WildlifeSnapshot { id = 3, x = 5, z = 6, posture = "grazing" } },
                npcs = new[] { new NpcSnapshot { id = "mira", x = 1, z = 2, posture = "walking", hasQuest = true, questTitle = "Fetch the reeds" } },
                interiorStates = new[] { new InteriorStateSnapshot { id = "hall", open = false } }
            };
        }

        [Test] public void FillRestoresEveryAuthoredFieldTheServerLeftOut()
        {
            var store = new WorldCatalogStore();
            store.Take(Catalog());
            Assert.That(store.Ready, Is.True);
            var farm = StateOnly();
            store.Fill(farm);

            Assert.That(farm.nodes[0].kind, Is.EqualTo("wood"));
            Assert.That(farm.nodes[0].label, Is.EqualTo("Old pine stand"));
            Assert.That(farm.nodes[0].x, Is.EqualTo(-12f));
            Assert.That(farm.nodes[0].ready, Is.True);
            Assert.That(farm.wildlife[0].kind, Is.EqualTo("deer"));
            Assert.That(farm.wildlife[0].gift, Is.EqualTo("wool"));
            Assert.That(farm.wildlife[0].posture, Is.EqualTo("grazing"));
            Assert.That(farm.wildlife[0].x, Is.EqualTo(5f));
            Assert.That(farm.npcs[0].name, Is.EqualTo("Mira"));
            Assert.That(farm.npcs[0].greeting, Is.EqualTo("Morning."));
            Assert.That(farm.npcs[0].questTitle, Is.EqualTo("Fetch the reeds"));
            Assert.That(farm.interiors, Is.Not.Null);
            Assert.That(farm.interiors[0].name, Is.EqualTo("Village hall"));
            Assert.That(farm.interiors[0].halfWidth, Is.EqualTo(3f));
        }

        // The door state is the server's answer, not the geometry's: a room the catalogue was
        // given as open must close when the snapshot says it is shut, and the catalogue entry
        // must survive for the next snapshot to build on.
        [Test] public void DoorStateFollowsTheSnapshotAndNeverTheCatalogue()
        {
            var store = new WorldCatalogStore();
            store.Take(Catalog());
            var shut = StateOnly();
            store.Fill(shut);
            Assert.That(shut.interiors[0].open, Is.False);

            var open = StateOnly();
            open.interiorStates = new[] { new InteriorStateSnapshot { id = "hall", open = true } };
            store.Fill(open);
            Assert.That(open.interiors[0].open, Is.True);
            Assert.That(shut.interiors[0].open, Is.False);
        }

        [Test] public void AWholeSnapshotIsLeftExactlyAsItArrived()
        {
            var store = new WorldCatalogStore();
            store.Take(Catalog());
            var farm = StateOnly();
            farm.nodes = new[] { new NodeSnapshot { id = 7, kind = "ore", label = "Iron seam", x = 1, z = 2 } };
            farm.interiorStates = null;
            farm.interiors = new[] { new InteriorSnapshot { id = "hall", name = "Somewhere else" } };
            store.Fill(farm);

            Assert.That(farm.nodes[0].kind, Is.EqualTo("ore"));
            Assert.That(farm.nodes[0].label, Is.EqualTo("Iron seam"));
            Assert.That(farm.interiors[0].name, Is.EqualTo("Somewhere else"));
        }

        [Test] public void WithoutACatalogueNothingIsTouched()
        {
            var store = new WorldCatalogStore();
            store.Take(null);
            Assert.That(store.Ready, Is.False);
            var farm = StateOnly();
            store.Fill(farm);
            Assert.That(farm.nodes[0].kind, Is.Null);
            Assert.That(farm.interiors, Is.Null);
        }

        [Test] public void TheStoreMergesEverySnapshotTheSessionApplies()
        {
            var store = new SnapshotStore();
            store.Catalog.Take(Catalog());
            var farm = StateOnly();
            Assert.That(store.Apply(farm, "me"), Is.True);
            Assert.That(store.Current.nodes[0].label, Is.EqualTo("Old pine stand"));
            Assert.That(store.Current.interiors[0].name, Is.EqualTo("Village hall"));
        }
    }
}
