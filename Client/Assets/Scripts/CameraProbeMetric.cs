using UnityEngine;

namespace StorybookFarm.Client
{
    // The camera probe's pass/fail rules, kept pure so EditMode tests can feed them synthetic
    // frames: the authority-teleport scenario and a clean sprint must stay distinguishable, and a
    // future change to the bounds has to break a test instead of quietly passing every run.
    public static class CameraProbeMetric
    {
        public const float StepLimit = .5f;       // degrees of camera yaw/pitch in one frame
        public const float JerkLimit = 120f;      // deg/s change between neighbouring frames
        public const float PosStepLimit = 1.5f;   // metres in one frame: a teleport, not motion
        public const float HitchSeconds = .05f;   // longer frames are capture stalls, counted apart
        // While sprinting, the camera closes its own damped follow lag faster than the player moves
        // (9.2 m/s against a 6.65 m/s sprint), so the translational bound scales with the intended
        // ground speed. Baseline stays at walk-speed camera travel.
        public const float BaselinePosSpeed = 9f;
        public const float SprintHeadroom = 1.75f;
        // Clamp: an absurd or buggy phase speed must not lift the bound enough to hide a jump.
        public const float MaxScaledGroundSpeed = 20f;

        public static float PosSpeedLimit(float groundSpeed)
        {
            // Floor for missing/negative/NaN speeds: the bound never drops below walk speed, so a
            // broken phase-speed reading cannot make the translational test disappear. (Any value
            // that fails "greater than zero", including NaN, reads as stationary.)
            if (!(groundSpeed > 0f)) groundSpeed = 0f;
            groundSpeed = Mathf.Min(groundSpeed, MaxScaledGroundSpeed);
            return Mathf.Max(BaselinePosSpeed, groundSpeed * SprintHeadroom);
        }

        public static bool IsHitch(float dt) => dt > HitchSeconds;

        public static bool IsSpike(float dt, float step, float jerk, float posStep, float groundSpeed)
        {
            if (dt <= 0f) return false;
            return step > StepLimit || jerk > JerkLimit ||
                posStep / dt > PosSpeedLimit(groundSpeed) || posStep > PosStepLimit;
        }
    }
}
