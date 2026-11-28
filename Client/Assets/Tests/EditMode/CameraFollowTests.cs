using NUnit.Framework;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // The camera probe found the gap: braking from a car left ~3 m of follow lag, and the damped
    // follow closed it faster than the player had ever moved — 0.9–1.1 m camera steps and six
    // "spikes" in the stop phase. The ceiling below is what keeps that catch-up a settle.
    public sealed class CameraFollowTests
    {
        private const float Frame = 1f / 60f;
        private const float CameraRate = 5f;
        private const float CarSpeed = 14.7f;
        // Follow lag built at car speed: v / rate.
        private const float CarLag = CarSpeed / CameraRate;

        [Test]
        public void Braking_from_car_speed_never_moves_the_camera_faster_than_the_ceiling()
        {
            var current = Vector3.zero;
            var wanted = new Vector3(0f, 0f, CarLag);
            for (var frame = 0; frame < 90; frame++)
            {
                var next = CameraFollow.Step(current, wanted, CameraRate, 0f, Frame);
                Assert.LessOrEqual(Vector3.Distance(current, next),
                    CameraFollow.CatchUpSpeed * Frame + .0001f,
                    "stopped camera moved too far in frame " + frame);
                current = next;
            }
            // The lag still closes completely: the ceiling must not leave a permanent offset.
            Assert.Less(Vector3.Distance(current, wanted), .01f);
        }

        [Test]
        public void A_walking_player_is_never_throttled_and_small_lag_closes_immediately()
        {
            // At walk speed the damped step is far below the ceiling, so the camera keeps the
            // authored follow feel: the ceiling only ever catches a hard stop.
            var current = Vector3.zero;
            var wanted = new Vector3(0f, 0f, .6f);
            var damped = Vector3.Lerp(current, wanted, 1f - Mathf.Exp(-CameraRate * Frame));
            Assert.AreEqual(damped, CameraFollow.Step(current, wanted, CameraRate, 3.5f, Frame));

            // The usual per-snapshot jitter (a few centimetres) stays under the ceiling, so steady
            // play keeps the authored damping and no rubbery offset can build up.
            var small = new Vector3(0f, 0f, .04f);
            var plain = Vector3.Lerp(Vector3.zero, small, 1f - Mathf.Exp(-CameraRate * Frame));
            var settled = CameraFollow.Step(Vector3.zero, small, CameraRate, 3.5f, Frame);
            Assert.AreEqual(plain, settled);
            Assert.Less(settled.z, CameraFollow.CatchUpSpeed * Frame);
        }

        [Test]
        public void A_car_ride_keeps_full_player_speed_plus_the_ceiling()
        {
            // The camera has to keep up with the car: the ceiling must never be below the player's
            // own speed, or a long drive would leave the avatar permanently ahead of the camera.
            var step = CameraFollow.Step(Vector3.zero, new Vector3(0f, 0f, 100f), CameraRate, CarSpeed, Frame);
            Assert.AreEqual((CarSpeed + CameraFollow.CatchUpSpeed) * Frame, step.z, .0001f);
            Assert.Greater(step.z, CarSpeed * Frame);
        }

        [Test]
        public void The_ceiling_scales_with_the_frame_so_a_hitch_is_not_a_jump()
        {
            // A 47 ms frame is legitimate at 14.7 m/s: the same per-second ceiling applies, so the
            // probe's rate check (position step / dt) stays under its walking bound after a stop.
            const float longFrame = .047f;
            var step = CameraFollow.Step(Vector3.zero, new Vector3(0f, 0f, 3f), CameraRate, 0f, longFrame);
            Assert.AreEqual(CameraFollow.CatchUpSpeed * longFrame, step.z, .0001f);
            Assert.Less(step.z / longFrame, 9f);
        }
    }
}
