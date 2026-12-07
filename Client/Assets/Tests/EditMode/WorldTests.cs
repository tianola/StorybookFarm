using System.Collections.Generic;
using NUnit.Framework;
using StorybookFarm.Client.World;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    public sealed class WorldTests
    {
        private const int Seed = 20261023;

        [Test]
        public void FarmAndVillageAreTheAuthoredHub()
        {
            Assert.That(WorldGen.BiomeAt(Seed, new Vector2(0, -8)), Is.EqualTo(BiomeId.Homestead));
            Assert.That(WorldGen.BiomeAt(Seed, new Vector2(WorldGen.HubHalfX, -WorldGen.HubHalfZ)), Is.EqualTo(BiomeId.Homestead));
            Assert.That(WorldGen.BiomeAt(Seed, new Vector2(-WorldGen.HubHalfX, WorldGen.HubHalfZ)), Is.EqualTo(BiomeId.Homestead));
            Assert.That(WorldGen.BiomeAt(Seed, new Vector2(WorldGen.HubHalfX + 1, 0)), Is.Not.EqualTo(BiomeId.Homestead));
            Assert.That(WorldGen.BiomeAt(Seed, WorldGen.VillageCenter), Is.EqualTo(BiomeId.Village));
        }

        [Test]
        public void EveryGeneratedSiteIsFoundAtItsOwnCentre()
        {
            foreach (var site in WorldGen.Sites(Seed))
                Assert.That(WorldGen.BiomeAt(Seed, site.Center), Is.EqualTo(site.Biome),
                    site.Biome + " centre should resolve to itself");
        }

        [Test]
        public void WildRegionsNeverOverlapTheHub()
        {
            foreach (var site in WorldGen.Sites(Seed))
            {
                Assert.That(site.Center.magnitude, Is.GreaterThan(WorldGen.HubHalfX + site.Radius),
                    site.Biome + " region overlaps the authored farm");
                Assert.That(site.Radius, Is.GreaterThan(18f));
            }
        }

        [Test]
        public void EveryWildRegionFitsInsideThePlayableWorldForManySeeds()
        {
            for (int seed = 0; seed < 128; seed++)
            {
                var sites = WorldGen.Sites(seed);
                foreach (var site in sites)
                {
                    Assert.That(Mathf.Abs(site.Center.x) + site.Radius,
                        Is.LessThanOrEqualTo(WorldGen.WorldHalf), site.Biome + " extends past the east/west world edge at seed " + seed);
                    Assert.That(Mathf.Abs(site.Center.y) + site.Radius,
                        Is.LessThanOrEqualTo(WorldGen.WorldHalf), site.Biome + " extends past the north/south world edge at seed " + seed);
                    Assert.That(site.Center.magnitude - site.Radius,
                        Is.GreaterThan(Mathf.Max(WorldGen.HubHalfX, WorldGen.HubHalfZ)),
                        site.Biome + " overlaps the authored farm at seed " + seed);
                    Assert.That((site.Center - WorldGen.VillageCenter).magnitude,
                        Is.GreaterThan(WorldGen.VillageRadius + site.Radius),
                        site.Biome + " overlaps the village at seed " + seed);
                }
                for (int i = 0; i < sites.Length; i++)
                    for (int j = i + 1; j < sites.Length; j++)
                        Assert.That((sites[i].Center - sites[j].Center).magnitude,
                            Is.GreaterThan(sites[i].Radius + sites[j].Radius),
                            sites[i].Biome + " overlaps " + sites[j].Biome + " at seed " + seed);
            }
        }

        [Test]
        public void SeededRegionCentersStayNearTheirSharedGameplayAnchors()
        {
            for (int seed = 0; seed < 128; seed++)
            {
                foreach (var anchor in WorldRegionAnchors.All)
                {
                    var site = WorldGen.Site(seed, (BiomeId)System.Enum.Parse(typeof(BiomeId), anchor.Id));
                    var nominal = new Vector2(anchor.X, anchor.Z);
                    Assert.That((site.Center - nominal).magnitude, Is.LessThanOrEqualTo(45f),
                        anchor.Id + " scenery detached from its gameplay anchor at seed " + seed);
                }
            }
        }

        [Test]
        public void QuestPostsAndRareResourcesStayInsideTheirNamedRegions()
        {
            var content = new[]
            {
                (BiomeId.Wood, new Vector2(-177, -89)),
                (BiomeId.Grotto, new Vector2(110, 172)),
                (BiomeId.Coast, new Vector2(149, -138)),
                (BiomeId.Meadow, new Vector2(-96, 169)),
                (BiomeId.Highlands, new Vector2(-8, -222)),
                (BiomeId.Ruins, new Vector2(210, 29)),
                (BiomeId.Pinewood, new Vector2(-34, 220)),
                (BiomeId.Marsh, new Vector2(214, 126)),
                (BiomeId.Badlands, new Vector2(204, -162)),
                // The four regional quest givers added for the regions that had none.
                (BiomeId.Coast, new Vector2(145, -141)),
                (BiomeId.Meadow, new Vector2(-94, 171)),
                (BiomeId.Highlands, new Vector2(-4, -220)),
                (BiomeId.Grotto, new Vector2(113, 176))
            };
            for (int seed = 0; seed < 128; seed++)
                foreach (var point in content)
                    Assert.That(WorldGen.BiomeAt(seed, point.Item2), Is.EqualTo(point.Item1),
                        point.Item1 + " content detached from scenery at seed " + seed + " position " + point.Item2);
        }

        [Test]
        public void SameSeedRebuildsTheSameWorld()
        {
            var first = WorldGen.Sites(Seed);
            var second = WorldGen.Sites(Seed);
            for (int i = 0; i < first.Length; i++)
            {
                Assert.That(second[i].Biome, Is.EqualTo(first[i].Biome));
                Assert.That(second[i].Center, Is.EqualTo(first[i].Center));
                Assert.That(second[i].Radius, Is.EqualTo(first[i].Radius));
            }
        }

        [Test]
        public void MutatingReturnedSiteArrayCannotCorruptCachedWorldData()
        {
            var first = WorldGen.Site(Seed, BiomeId.Wood);
            var exposed = WorldGen.Sites(Seed);
            exposed[0] = default;

            Assert.That(WorldGen.Site(Seed, BiomeId.Wood).Center, Is.EqualTo(first.Center));
            Assert.That(WorldGen.BiomeAt(Seed, first.Center), Is.EqualTo(BiomeId.Wood));
        }

        [Test]
        public void DifferentSeedsMoveTheWorld()
        {
            bool moved = false;
            var a = WorldGen.Sites(Seed);
            var b = WorldGen.Sites(Seed + 1);
            for (int i = 0; i < a.Length; i++)
                if ((a[i].Center - b[i].Center).sqrMagnitude > .01f) moved = true;
            Assert.That(moved, Is.True);
        }

        [TestCase(0f, 0f, 0, 0)]
        [TestCase(11.99f, 11.99f, 0, 0)]
        [TestCase(12f, -0.01f, 1, -1)]
        [TestCase(-0.01f, 12.5f, -1, 1)]
        public void ChunksUseFloorOfWorldOverSize(float x, float z, int expectedX, int expectedZ)
        {
            var key = WorldGen.ChunkOf(new Vector2(x, z));
            Assert.That(key.X, Is.EqualTo(expectedX));
            Assert.That(key.Z, Is.EqualTo(expectedZ));
        }

        [Test]
        public void StreamingWindowIsSquareAroundThePlayer()
        {
            var keys = new List<ChunkKey>();
            WorldGen.Window(Vector2.zero, WorldGen.StreamRadius, keys);
            Assert.That(keys, Has.Count.EqualTo((WorldGen.StreamRadius * 2 + 1) * (WorldGen.StreamRadius * 2 + 1)));
            Assert.That(keys, Has.Member(new ChunkKey(0, 0)));
            Assert.That(keys, Has.Member(new ChunkKey(WorldGen.StreamRadius, -WorldGen.StreamRadius)));
            Assert.That(keys, Has.No.Member(new ChunkKey(WorldGen.StreamRadius + 1, 0)));
        }

        [Test]
        public void SeededPropsAreStableAndStayInsideTheirChunk()
        {
            var key = new ChunkKey(4, -3);
            var first = WorldGen.Props(Seed, key);
            var second = WorldGen.Props(Seed, key);
            Assert.That(first, Has.Count.GreaterThanOrEqualTo(2));
            Assert.That(second, Has.Count.EqualTo(first.Count));
            var center = WorldGen.ChunkCenter(key);
            for (int i = 0; i < first.Count; i++)
            {
                Assert.That(second[i].Kind, Is.EqualTo(first[i].Kind));
                Assert.That(second[i].Position, Is.EqualTo(first[i].Position));
                Assert.That(Mathf.Abs(first[i].Position.x - center.x), Is.LessThanOrEqualTo(WorldGen.ChunkSize * .5f));
                Assert.That(Mathf.Abs(first[i].Position.y - center.y), Is.LessThanOrEqualTo(WorldGen.ChunkSize * .5f));
            }
        }

        [Test]
        public void AuthoredHubHasNoProceduralProps()
        {
            Assert.That(WorldGen.Props(Seed, WorldGen.ChunkOf(Vector2.zero)), Is.Empty);
            Assert.That(WorldGen.Props(Seed, WorldGen.ChunkOf(WorldGen.VillageCenter)), Is.Empty);
        }

        [Test]
        public void SeededPropsKeepOffTheCabinLot()
        {
            Assert.That((WorldGen.CabinDoor - WorldGen.CabinLot).magnitude, Is.LessThan(WorldGen.CabinLotRadius),
                "the cabin door must stand on its own lot");
            var around = new List<ChunkKey>();
            WorldGen.Window(WorldGen.CabinLot, 2, around);
            foreach (var key in around)
                foreach (var prop in WorldGen.Props(Seed, key))
                    Assert.That((prop.Position - WorldGen.CabinLot).magnitude, Is.GreaterThan(WorldGen.CabinLotRadius),
                        "seeded " + prop.Kind + " on the cabin lot at " + prop.Position);
        }

        [Test]
        public void ThePondSitsOutsideTheHubAndTheVillage()
        {
            // Outside the fenced yard plus some standing room, in every direction.
            Assert.That(WorldGen.PondCenter.magnitude - WorldGen.PondRadius - 2.1f,
                Is.GreaterThan(Mathf.Max(WorldGen.HubHalfX, WorldGen.HubHalfZ) + 1f));
            var relative = WorldGen.PondCenter - WorldGen.VillageCenter;
            Assert.That(Mathf.Abs(relative.x) - WorldGen.PondRadius - 2.1f,
                Is.GreaterThan(WorldGen.VillageRadius));
            Assert.That(WorldGen.BiomeAt(Seed, WorldGen.PondCenter), Is.EqualTo(BiomeId.Meadow),
                "the pond belongs in open meadow, not inside a wild region");
        }

        [Test]
        public void ProceduralPropsNeverLandInsideTheAuthoredHub()
        {
            // Chunks whose centre is outside the hub still reach metres into the fenced yard.
            var aroundFarm = new List<ChunkKey>();
            var aroundVillage = new List<ChunkKey>();
            WorldGen.Window(Vector2.zero, 3, aroundFarm);
            WorldGen.Window(WorldGen.VillageCenter, 2, aroundVillage);
            foreach (var key in aroundFarm)
                foreach (var prop in WorldGen.Props(Seed, key))
                {
                    bool insideHub = Mathf.Abs(prop.Position.x) <= WorldGen.HubHalfX && Mathf.Abs(prop.Position.y) <= WorldGen.HubHalfZ;
                    Assert.That(insideHub, Is.False, "seeded " + prop.Kind + " inside the authored hub at " + prop.Position);
                }
            foreach (var key in aroundVillage)
                foreach (var prop in WorldGen.Props(Seed, key))
                    Assert.That((prop.Position - WorldGen.VillageCenter).magnitude, Is.GreaterThan(WorldGen.VillageRadius),
                        "seeded " + prop.Kind + " inside the village green at " + prop.Position);
        }

        [Test]
        public void SeededPropsKeepOffThePondAndItsBank()
        {
            var around = new List<ChunkKey>();
            WorldGen.Window(WorldGen.PondCenter, 2, around);
            foreach (var key in around)
                foreach (var prop in WorldGen.Props(Seed, key))
                    Assert.That((prop.Position - WorldGen.PondCenter).magnitude,
                        Is.GreaterThan(WorldGen.PondRadius + 2.1f),
                        "seeded " + prop.Kind + " inside the pond bank at " + prop.Position);
        }

        [Test]
        public void WildBiomesGrowTheirOwnScenery()
        {
            var wood = WorldGen.Site(Seed, BiomeId.Wood);
            var grotto = WorldGen.Site(Seed, BiomeId.Grotto);
            var coast = WorldGen.Site(Seed, BiomeId.Coast);
            Assert.That(KindsAround(wood.Center), Does.Contain(PropKind.Tree));
            Assert.That(KindsAround(grotto.Center), Does.Contain(PropKind.Crystal));
            Assert.That(KindsAround(coast.Center), Does.Contain(PropKind.Reed));
        }

        private static HashSet<PropKind> KindsAround(Vector2 point)
        {
            var kinds = new HashSet<PropKind>();
            var keys = new List<ChunkKey>();
            WorldGen.Window(point, 1, keys);
            foreach (var key in keys)
                foreach (var prop in WorldGen.Props(Seed, key))
                    kinds.Add(prop.Kind);
            return kinds;
        }

        [Test]
        public void CatalogGivesEveryBiomeItsOwnCharacterAndPlayMode()
        {
            var roles = new HashSet<RoleId>();
            foreach (BiomeId id in System.Enum.GetValues(typeof(BiomeId)))
            {
                var info = BiomeCatalog.Get(id);
                Assert.That(info.Id, Is.EqualTo(id));
                Assert.That(info.Character, Is.Not.Empty);
                Assert.That(info.Mode, Is.Not.Empty);
                Assert.That(info.Name, Is.Not.Empty);
                Assert.That(roles.Add(info.Role), Is.True, "Two biomes share the role " + info.Role);
            }
            Assert.That(roles, Has.Count.EqualTo(System.Enum.GetValues(typeof(BiomeId)).Length));
        }
    }
}
