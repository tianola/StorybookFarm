using NUnit.Framework;

namespace StorybookFarm.Client.Tests
{
    // Regression guard for the camera probe's spike detector. The sprint run closes its own
    // damped follow lag faster than the player moves, so the translational bound scales with the
    // phase speed — these tests pin down that the scaling still catches the failure it was added
    // for (the ~13.8 m authority teleport seen when a probe profile respawned mid-sprint) and that
    // it cannot be deflated by a missing, negative or absurd phase-speed reading.
    public sealed class CameraProbeMetricTests
    {
        private const float Frame = 1f / 60f;
        private const float SprintSpeed = 6.65f;   // 3.5 m/s walk × 1.9 bicycle
        private const float CarSpeed = 14.7f;      // 3.5 m/s walk × 4.2 car
        // Camera translation during a clean sprint, including closing its own follow lag.
        private const float SprintCameraStep = 9.2f * Frame;
        // Climbing from sprint to car: the camera closes ~8 m of follow lag at 14.7 m/s.
        private const float CarCameraStep = 20f * Frame;
        // The respawn teleport observed in the networked run: ~13.8 m in a single frame.
        private const float AuthorityTeleport = 13.8f;

        [Test]
        public void Noiseless_walk_sprint_and_drive_stay_clean_while_a_jump_is_flagged()
        {
            Assert.False(CameraProbeMetric.IsSpike(Frame, .05f, 6f, 4.2f * Frame, 3.5f), "clean walk frame");
            Assert.False(CameraProbeMetric.IsSpike(Frame, 0f, 0f, SprintCameraStep, SprintSpeed), "clean sprint frame");
            Assert.False(CameraProbeMetric.IsSpike(Frame, 0f, 0f, CarCameraStep, CarSpeed), "clean car frame");
            // 2 m in one 60 Hz frame is 120 m/s: an authority jump, not camera smoothing.
            Assert.True(CameraProbeMetric.IsSpike(Frame, 0f, 0f, 2f, SprintSpeed), "2 m frame at sprint speed");
            // The bound must stay tight at car speed too: .6 m per frame is 36 m/s, well above the
            // 25.7 m/s the scaled bound allows, so a car-speed reconciliation jump cannot hide.
            Assert.True(CameraProbeMetric.IsSpike(Frame, 0f, 0f, .6f, CarSpeed), ".6 m frame at car speed");
            Assert.True(CameraProbeMetric.IsSpike(Frame, 0f, 0f, AuthorityTeleport, CarSpeed),
                "the real respawn teleport must be flagged at car speed");
        }

        [TestCase(0f)]
        [TestCase(-4f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(1e9f)]
        public void Authority_teleport_is_a_spike_even_with_a_broken_phase_speed(float groundSpeed)
        {
            Assert.True(CameraProbeMetric.IsSpike(Frame, 0f, 0f, AuthorityTeleport, groundSpeed),
                "a missing or absurd phase speed must not hide a teleport");
        }

        [TestCase(0f, CameraProbeMetric.BaselinePosSpeed)]
        [TestCase(-9f, CameraProbeMetric.BaselinePosSpeed)]
        [TestCase(float.NaN, CameraProbeMetric.BaselinePosSpeed)]
        [TestCase(SprintSpeed, SprintSpeed * CameraProbeMetric.SprintHeadroom)]
        [TestCase(CarSpeed, CarSpeed * CameraProbeMetric.SprintHeadroom)]
        [TestCase(1e9f, CameraProbeMetric.MaxScaledGroundSpeed * CameraProbeMetric.SprintHeadroom)]
        public void Pos_speed_limit_floors_at_walk_speed_and_caps_absurd_speeds(float groundSpeed, float expected)
        {
            Assert.AreEqual(expected, CameraProbeMetric.PosSpeedLimit(groundSpeed), .001f);
        }

        [Test]
        public void Rotation_jerk_and_hitch_rules_ignore_the_speed_scaling()
        {
            Assert.True(CameraProbeMetric.IsSpike(Frame, .6f, 0f, 0f, SprintSpeed), "yaw step");
            Assert.True(CameraProbeMetric.IsSpike(Frame, 0f, 130f, 0f, SprintSpeed), "jerk");
            // The screenshot capture itself stalls a frame and legitimately covers ground; hitches
            // are counted apart so a 300 ms frame cannot pass as camera jitter.
            Assert.True(CameraProbeMetric.IsHitch(.3f));
            Assert.False(CameraProbeMetric.IsHitch(Frame));
        }
    }
}
