using System;

namespace StorybookFarm.Protocol
{
    public static class WorldCollision
    {
        public const float PondX = 29f;
        public const float PondZ = 28f;
        public const float PondRadius = 7.5f;
        public const float PlayerClearance = .35f;
        public const float PondWalkRadius = PondRadius + PlayerClearance;

        public static void WalkAroundPond(float x, float z, float dx, float dz,
            out float nextX, out float nextZ)
        {
            nextX = x + dx;
            nextZ = z + dz;
            var startX = x - PondX;
            var startZ = z - PondZ;
            var radiusSquared = PondWalkRadius * PondWalkRadius;
            var startSquared = startX * startX + startZ * startZ;
            if (startSquared < radiusSquared)
            {
                // A position inherited from an old client can still walk toward the shore.
                if ((nextX - PondX) * (nextX - PondX) +
                    (nextZ - PondZ) * (nextZ - PondZ) < startSquared)
                {
                    nextX = x;
                    nextZ = z;
                }
                return;
            }
            var a = dx * dx + dz * dz;
            var b = 2f * (startX * dx + startZ * dz);
            if (a <= 0f || b >= 0f) return;
            var c = startSquared - radiusSquared;
            var discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return;
            var hit = (-b - MathF.Sqrt(discriminant)) / (2f * a);
            if (hit < 0f || hit > 1f) return;

            var contactX = x + dx * hit;
            var contactZ = z + dz * hit;
            var normalX = (contactX - PondX) / PondWalkRadius;
            var normalZ = (contactZ - PondZ) / PondWalkRadius;
            var remainingX = dx * (1f - hit);
            var remainingZ = dz * (1f - hit);
            var inward = MathF.Min(0f, remainingX * normalX + remainingZ * normalZ);
            nextX = contactX + remainingX - inward * normalX + normalX * .001f;
            nextZ = contactZ + remainingZ - inward * normalZ + normalZ * .001f;
        }
    }
}
