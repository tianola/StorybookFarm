using System;
using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.World
{
    public enum BiomeId { Homestead, Village, Meadow, Wood, Grotto, Coast, Highlands, Ruins }

    public enum RoleId { Farmer, Villager, Wanderer, Ranger, Delver, Angler, Shepherd, Archaeologist }

    public enum PropKind { Tree, Rock, Flower, Crystal, Reed, Mushroom, Stump }

    // A generated biome region: one seeded centre, one radius, one play mode.
    public readonly struct BiomeSite
    {
        public readonly BiomeId Biome;
        public readonly Vector2 Center;
        public readonly float Radius;
        public BiomeSite(BiomeId biome, Vector2 center, float radius)
        {
            Biome = biome; Center = center; Radius = radius;
        }
    }

    public readonly struct ChunkKey : IEquatable<ChunkKey>
    {
        public readonly int X, Z;
        public ChunkKey(int x, int z) { X = x; Z = z; }
        public bool Equals(ChunkKey other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is ChunkKey other && Equals(other);
        public override int GetHashCode() => unchecked(X * 73856093 ^ Z * 19349663);
        public override string ToString() => X + ":" + Z;
    }

    public readonly struct PropSpec
    {
        public readonly PropKind Kind;
        public readonly Vector2 Position;
        public readonly float Scale;
        public PropSpec(PropKind kind, Vector2 position, float scale)
        {
            Kind = kind; Position = position; Scale = scale;
        }
    }

    // Everything the open world is made of is a pure function of the seed and a position,
    // so the same world comes back on every machine and can be tested without a scene.
    public static class WorldGen
    {
        private static int cachedSeed;
        private static BiomeSite[] cachedSites = Array.Empty<BiomeSite>();
        private static bool hasCachedSites;
        public const float ChunkSize = 12f;
        public const int StreamRadius = 2;
        // Matches the authoritative server bounds in PlayerSession.
        public const float WorldHalf = WorldBounds.Half;
        public static readonly Vector2 VillageCenter = new Vector2(0, 34);
        public const float VillageRadius = 15f;
        public const float HubHalfX = 17f, HubHalfZ = 16f;
        // The authored pond sits east of the homestead near the village bounds; seeded
        // scenery keeps off the water (PondRadius) and off the bank sand ring (PondRadius + 2).
        public static readonly Vector2 PondCenter = new Vector2(29f, 28f);
        public const float PondRadius = 7.5f;

        public static uint Hash(int seed, int x, int y)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u;
                h ^= (uint)x * 0x85EBCA6Bu;
                h = (h << 13) | (h >> 19);
                h ^= (uint)y * 0xC2B2AE35u;
                h = (h << 17) | (h >> 15);
                h ^= h >> 16;
                h *= 0x7FEB352Du;
                h ^= h >> 15;
                h *= 0x846CA68Bu;
                h ^= h >> 16;
                return h;
            }
        }

        public static float Unit(int seed, int x, int y, int salt) =>
            (Hash(seed, x + salt * 7919, y - salt * 104729) & 0xFFFFFF) / 16777216f;

        // Wild regions always exist; only their placement and size follow the seed.
        public static BiomeSite[] Sites(int seed)
        {
            return (BiomeSite[])GetSites(seed).Clone();
        }

        private static BiomeSite[] GetSites(int seed)
        {
            if (hasCachedSites && cachedSeed == seed) return cachedSites;
            var sites = new List<BiomeSite>(6);
            sites.Add(Site(BiomeId.Wood, seed, 208f, 108f, 54f, 34f, sites));
            sites.Add(Site(BiomeId.Grotto, seed, 58f, 114f, 52f, 30f, sites));
            sites.Add(Site(BiomeId.Coast, seed, 316f, 110f, 50f, 36f, sites));
            sites.Add(Site(BiomeId.Meadow, seed, 118f, 118f, 50f, 32f, sites));
            sites.Add(Site(BiomeId.Highlands, seed, 268f, 122f, 56f, 38f, sites));
            sites.Add(Site(BiomeId.Ruins, seed, 8f, 116f, 48f, 34f, sites));
            cachedSeed = seed;
            cachedSites = sites.ToArray();
            hasCachedSites = true;
            return cachedSites;
        }

        private static BiomeSite Site(BiomeId id, int seed, float angleDegrees, float distance, float spread,
            float radius, IReadOnlyList<BiomeSite> placed)
        {
            var code = (int)id;
            float baseAngle = (angleDegrees + (Unit(seed, code, 7, 3) - .5f) * 18f) * Mathf.Deg2Rad;
            float wantedReach = distance + (Unit(seed, code, 11, 5) - .5f) * 12f;
            float wantedSize = radius + (Unit(seed, code, 13, 9) - .5f) * spread * .25f;
            BiomeSite best = default;
            float bestScore = float.MaxValue;

            // Keep the authored bearing when it fits; search nearby bearings only when a seed
            // would clip the world, overlap Willowbrook, or merge two generated biome regions.
            for (int offset = 0; offset <= 180; offset += 5)
            {
                int directions = offset == 0 ? 1 : 2;
                for (int side = 0; side < directions; side++)
                {
                    float signedOffset = side == 0 ? offset : -offset;
                    float angle = baseAngle + signedOffset * Mathf.Deg2Rad;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float directionExtent = Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y));
                    float maxSize = (WorldHalf - 1f - 24f * directionExtent) / (1f + directionExtent);
                    float size = Mathf.Min(wantedSize, maxSize);

                    for (; size >= 14.49f; size -= .5f)
                    {
                        float maxReach = (WorldHalf - 1f - size) / directionExtent;
                        float minReach = Mathf.Max(24f + size, ReachBeyondVillage(direction, size));
                        if (minReach > maxReach) continue;

                        float preferredReach = Mathf.Clamp(wantedReach, minReach, maxReach);
                        var reaches = new[] { preferredReach, minReach, maxReach, (minReach + maxReach) * .5f };
                        foreach (float reach in reaches)
                        {
                            var center = direction * reach;
                            bool overlaps = false;
                            for (int i = 0; i < placed.Count; i++)
                                if ((center - placed[i].Center).magnitude <= size + placed[i].Radius + 1f)
                                { overlaps = true; break; }
                            if (overlaps) continue;

                            float score = Mathf.Abs(signedOffset) * 8f + Mathf.Abs(reach - wantedReach) * 2f +
                                          Mathf.Abs(size - wantedSize) * 10f;
                            if (score >= bestScore) continue;
                            bestScore = score;
                            best = new BiomeSite(id, center, size);
                        }
                    }
                }
            }
            if (bestScore == float.MaxValue)
                throw new InvalidOperationException("Could not fit " + id + " inside the playable world for seed " + seed + ".");
            return best;
        }

        private static float ReachBeyondVillage(Vector2 direction, float biomeRadius)
        {
            float separation = VillageRadius + biomeRadius + 1f;
            float projection = Vector2.Dot(VillageCenter, direction);
            float discriminant = projection * projection - (VillageCenter.sqrMagnitude - separation * separation);
            return discriminant <= 0f ? 0f : Mathf.Max(0f, projection + Mathf.Sqrt(discriminant));
        }

        public static BiomeId BiomeAt(int seed, Vector2 point)
        {
            if (Mathf.Abs(point.x) <= HubHalfX && Mathf.Abs(point.y) <= HubHalfZ) return BiomeId.Homestead;
            if ((point - VillageCenter).sqrMagnitude <= VillageRadius * VillageRadius) return BiomeId.Village;
            var sites = GetSites(seed);
            BiomeSite nearest = default;
            float best = float.MaxValue;
            foreach (var site in sites)
            {
                float distance = (point - site.Center).sqrMagnitude;
                if (distance < best) { best = distance; nearest = site; }
            }
            return best <= nearest.Radius * nearest.Radius ? nearest.Biome : BiomeId.Meadow;
        }

        public static BiomeSite Site(int seed, BiomeId biome)
        {
            foreach (var site in GetSites(seed)) if (site.Biome == biome) return site;
            throw new ArgumentOutOfRangeException(nameof(biome), biome, "No generated site for this biome.");
        }

        public static ChunkKey ChunkOf(Vector2 point) =>
            new ChunkKey(Mathf.FloorToInt(point.x / ChunkSize), Mathf.FloorToInt(point.y / ChunkSize));

        public static Vector2 ChunkCenter(ChunkKey key) =>
            new Vector2((key.X + .5f) * ChunkSize, (key.Z + .5f) * ChunkSize);

        public static void Window(Vector2 point, int radius, List<ChunkKey> into)
        {
            into.Clear();
            var center = ChunkOf(point);
            for (int z = -radius; z <= radius; z++)
                for (int x = -radius; x <= radius; x++)
                    into.Add(new ChunkKey(center.X + x, center.Z + z));
        }

        // The authored hub and village are hand-built; every wild chunk is seeded scenery.
        public static List<PropSpec> Props(int seed, ChunkKey key)
        {
            var props = new List<PropSpec>();
            var center = ChunkCenter(key);
            var biome = BiomeAt(seed, center);
            if (biome == BiomeId.Homestead || biome == BiomeId.Village) return props;
            int count = 2 + (int)(Unit(seed, key.X, key.Z, 1) * 4f);
            for (int i = 0; i < count; i++)
            {
                float x = center.x + (Unit(seed, key.X * 31 + i, key.Z, 2) - .5f) * (ChunkSize - 2.5f);
                float z = center.y + (Unit(seed, key.X, key.Z * 31 + i, 4) - .5f) * (ChunkSize - 2.5f);
                // A chunk whose centre is outside the hub can still reach into it; the farm yard
                // and the village green are hand-dressed, so seeded scenery must never land there.
                if (Mathf.Abs(x) <= HubHalfX && Mathf.Abs(z) <= HubHalfZ) continue;
                if ((new Vector2(x, z) - VillageCenter).sqrMagnitude <= VillageRadius * VillageRadius) continue;
                if ((new Vector2(x, z) - PondCenter).sqrMagnitude <= (PondRadius + 2f) * (PondRadius + 2f)) continue;
                float pick = Unit(seed, key.X + i * 13, key.Z - i * 7, 3);
                props.Add(new PropSpec(KindFor(biome, pick), new Vector2(x, z),
                    .8f + Unit(seed, key.X + i, key.Z, 9) * .7f));
            }
            return props;
        }

        private static PropKind KindFor(BiomeId biome, float pick)
        {
            switch (biome)
            {
                case BiomeId.Wood: return pick < .58f ? PropKind.Tree : pick < .8f ? PropKind.Mushroom : PropKind.Rock;
                case BiomeId.Grotto: return pick < .55f ? PropKind.Crystal : PropKind.Rock;
                case BiomeId.Coast: return pick < .6f ? PropKind.Reed : pick < .85f ? PropKind.Rock : PropKind.Flower;
                case BiomeId.Meadow: return pick < .45f ? PropKind.Flower : pick < .75f ? PropKind.Tree : PropKind.Stump;
                case BiomeId.Highlands: return pick < .5f ? PropKind.Rock : pick < .75f ? PropKind.Tree : PropKind.Stump;
                case BiomeId.Ruins: return pick < .4f ? PropKind.Rock : pick < .7f ? PropKind.Flower : PropKind.Stump;
                default: return PropKind.Flower;
            }
        }
    }
}
