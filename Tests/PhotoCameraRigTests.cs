using System.Numerics;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoCameraRigTests
    {
        static PhotoCameraRig Orbit(float yaw = 0f, float pitch = 0f, float distance = 10f, float fieldOfView = 60f)
        {
            var rig = new PhotoCameraRig();
            rig.StartOrbit(yaw, pitch, distance, fieldOfView);
            return rig;
        }

        static PhotoCameraRig Free(Vector3 offset = default, float yaw = 0f, float pitch = 0f, float fieldOfView = 60f)
        {
            var rig = new PhotoCameraRig();
            rig.StartFree(offset, yaw, pitch, fieldOfView);
            return rig;
        }

        static void AssertClose(Vector3 expected, Vector3 actual, float tolerance = 0.01f) =>
            Assert.True((expected - actual).Length() <= tolerance, $"esperado {expected}, veio {actual}");

        [Fact]
        public void Orbit_with_zero_yaw_stays_behind_and_above_when_looking_down() =>
            AssertClose(new Vector3(0f, 5f, -8.66f), Orbit(pitch: 30f).Offset);

        [Fact]
        public void Orbit_turning_keeps_the_distance_to_the_bus()
        {
            var rig = Orbit(distance: 12f);
            for (int i = 0; i < 20; i++) rig.Turn(new Vector2(0.06f, -0.01f));
            Assert.Equal(12f, rig.Offset.Length(), 2);
        }

        [Theory]
        [InlineData(-10f, PhotoCameraRig.MaxOrbitPitch)]
        [InlineData(10f, PhotoCameraRig.MinOrbitPitch)]
        public void Orbit_pitch_stops_at_its_limits(float drag, float expected)
        {
            var rig = Orbit();
            rig.Turn(new Vector2(0f, drag));
            Assert.Equal(expected, rig.Pitch);
        }

        [Theory]
        [InlineData(500f, PhotoCameraRig.MinOrbitDistance)]
        [InlineData(-500f, PhotoCameraRig.MaxOrbitDistance)]
        public void Orbit_distance_stops_at_its_limits(float steps, float expected)
        {
            var rig = Orbit();
            rig.Dolly(steps);
            Assert.Equal(expected, rig.Distance);
        }

        [Fact]
        public void Orbit_target_shift_is_limited()
        {
            var rig = Orbit();
            rig.Pan(new Vector2(-50f, 0f));
            AssertClose(new Vector3(PhotoCameraRig.MaxTargetShift, 0f, -10f), rig.Offset);
        }

        [Fact]
        public void Panning_one_screen_moves_what_the_screen_shows_at_the_bus()
        {
            var rig = Orbit(distance: 5f, fieldOfView: 60f);
            rig.Pan(new Vector2(-1f, 0f));
            AssertClose(new Vector3(5.77f, 0f, -5f), rig.Offset);
        }

        [Fact]
        public void Panning_from_above_slides_along_the_ground()
        {
            var rig = Free(new Vector3(0f, 10f, 0f), pitch: 89f);
            rig.Pan(new Vector2(0f, -0.5f));
            Assert.Equal(10f, rig.Offset.Y, 0);
            Assert.True(rig.Offset.Z > 5f);
        }

        [Fact]
        public void A_tilted_camera_turns_along_the_screen()
        {
            var rig = Free(yaw: 90f);
            rig.Roll = 90f;
            rig.Turn(new Vector2(0.1f, 0f));
            Assert.Equal(90f, rig.Yaw, 3);
            Assert.Equal(-12f, rig.Pitch, 3);
        }

        [Fact]
        public void Free_camera_moves_where_it_looks()
        {
            var rig = Free(new Vector3(0f, 2f, 0f), yaw: 90f);
            rig.Dolly(4f);
            AssertClose(new Vector3(3f, 2f, 0f), rig.Offset);
        }

        [Fact]
        public void Free_camera_does_not_leave_the_radius_around_the_bus()
        {
            var rig = Free();
            rig.Dolly(500f);
            Assert.Equal(PhotoCameraRig.MaxFreeDistance, rig.Offset.Length(), 2);
        }

        [Fact]
        public void Free_camera_starting_too_far_is_brought_into_the_radius() =>
            AssertClose(new Vector3(0f, 0f, PhotoCameraRig.MaxFreeDistance), Free(new Vector3(0f, 0f, 500f)).Offset);

        [Fact]
        public void Switching_to_free_does_not_move_the_picture()
        {
            var rig = Orbit(yaw: 40f, pitch: 15f);
            var before = rig.Offset;
            rig.SwitchTo(PhotoCameraMode.Free);
            Assert.Equal(PhotoCameraMode.Free, rig.Mode);
            AssertClose(before, rig.Offset);
            Assert.Equal(40f, rig.Yaw, 3);
            Assert.Equal(15f, rig.Pitch, 3);
        }

        [Fact]
        public void Switching_back_to_orbit_keeps_the_place_and_faces_the_bus()
        {
            var rig = Free(new Vector3(10f, 4f, 0f));
            rig.SwitchTo(PhotoCameraMode.Orbit);
            Assert.Equal(PhotoCameraMode.Orbit, rig.Mode);
            AssertClose(new Vector3(10f, 4f, 0f), rig.Offset);
            Assert.Equal(270f, rig.Yaw, 2);
        }

        [Fact]
        public void Choosing_the_current_mode_again_keeps_the_framing()
        {
            var rig = Orbit();
            rig.Pan(new Vector2(-0.2f, 0f));
            var before = rig.Offset;
            rig.SwitchTo(PhotoCameraMode.Orbit);
            Assert.Equal(before, rig.Offset);
        }

        [Fact]
        public void Orbit_from_a_point_passes_through_it()
        {
            var rig = new PhotoCameraRig();
            rig.StartOrbitFrom(new Vector3(-6f, 3f, 9f), 50f);
            AssertClose(new Vector3(-6f, 3f, 9f), rig.Offset);
            Assert.Equal(50f, rig.FieldOfView);
        }

        [Fact]
        public void Orbit_from_the_centre_of_the_bus_still_gives_a_valid_camera()
        {
            var rig = new PhotoCameraRig();
            rig.StartOrbitFrom(Vector3.Zero, 60f);
            Assert.Equal(PhotoCameraRig.MinOrbitDistance, rig.Offset.Length(), 2);
        }

        [Theory]
        [InlineData(1f, PhotoCameraRig.MinFieldOfView)]
        [InlineData(170f, PhotoCameraRig.MaxFieldOfView)]
        public void Field_of_view_stops_at_its_limits(float asked, float expected)
        {
            var rig = Orbit();
            rig.FieldOfView = asked;
            Assert.Equal(expected, rig.FieldOfView);
        }

        [Fact]
        public void Closed_zoom_turns_slower()
        {
            var rig = Free(fieldOfView: 30f);
            rig.Turn(new Vector2(0.1f, 0f));
            Assert.Equal(6f, rig.Yaw, 3);
        }

        [Theory]
        [InlineData(200f, PhotoCameraRig.MaxRoll)]
        [InlineData(-200f, -PhotoCameraRig.MaxRoll)]
        public void Roll_is_limited(float asked, float expected)
        {
            var rig = Orbit();
            rig.Roll = asked;
            Assert.Equal(expected, rig.Roll);
        }

        [Fact]
        public void Position_follows_the_axes_of_the_bus()
        {
            var rig = Free();
            rig.Slide(PhotoAxis.Side, 2f, 90f);
            rig.Slide(PhotoAxis.Up, 1f, 90f);
            rig.Slide(PhotoAxis.Along, 5f, 90f);
            AssertClose(new Vector3(5f, 1f, -2f), rig.Offset);
            AssertClose(new Vector3(2f, 1f, 5f), rig.PositionAlong(90f));
        }

        [Fact]
        public void In_orbit_the_position_is_the_point_looked_at()
        {
            var rig = Orbit();
            rig.Slide(PhotoAxis.Along, 6f, 0f);
            AssertClose(new Vector3(0f, 0f, -4f), rig.Offset);
            AssertClose(new Vector3(0f, 0f, 6f), rig.PositionAlong(0f));
        }

        [Fact]
        public void Sliding_one_axis_to_the_end_leaves_the_others_alone()
        {
            var rig = Orbit();
            rig.Slide(PhotoAxis.Side, 5f, 30f);
            rig.Slide(PhotoAxis.Up, 2f, 30f);
            rig.Slide(PhotoAxis.Along, 100f, 30f);
            AssertClose(new Vector3(5f, 2f, 5.92f), rig.PositionAlong(30f));
        }

        [Fact]
        public void Restarting_an_orbit_brings_back_the_first_framing()
        {
            var rig = new PhotoCameraRig();
            rig.StartOrbitFrom(new Vector3(-6f, 3f, 9f), 50f);
            float yaw = rig.Yaw;
            rig.SwitchTo(PhotoCameraMode.Free);
            rig.Dolly(10f);
            rig.Turn(new Vector2(0.3f, 0.2f));
            rig.FieldOfView = 8f;
            rig.Roll = 30f;
            rig.Restart();
            Assert.Equal(PhotoCameraMode.Orbit, rig.Mode);
            AssertClose(new Vector3(-6f, 3f, 9f), rig.Offset);
            Assert.Equal(yaw, rig.Yaw, 3);
            Assert.Equal(50f, rig.FieldOfView);
            Assert.Equal(0f, rig.Roll);
        }

        [Fact]
        public void Restarting_a_free_camera_brings_back_its_place()
        {
            var rig = Free(new Vector3(4f, 2f, 1f), yaw: 70f, pitch: -30f);
            rig.SwitchTo(PhotoCameraMode.Orbit);
            rig.Pan(new Vector2(0.4f, 0f));
            rig.Restart();
            Assert.Equal(PhotoCameraMode.Free, rig.Mode);
            AssertClose(new Vector3(4f, 2f, 1f), rig.Offset);
            Assert.Equal(-30f, rig.Pitch, 3);
        }

        [Fact]
        public void Free_camera_is_lifted_to_the_ground()
        {
            var rig = Free(new Vector3(3f, -5f, 1f));
            rig.KeepAbove(-1.5f);
            AssertClose(new Vector3(3f, -1.5f, 1f), rig.Offset);
        }

        [Fact]
        public void Orbit_over_the_ground_limits_the_angle_and_keeps_the_distance()
        {
            var rig = Orbit(pitch: -20f);
            rig.KeepAbove(-1.5f);
            Assert.Equal(-1.5f, rig.Offset.Y, 3);
            Assert.Equal(10f, rig.Offset.Length(), 2);
        }

        [Fact]
        public void Orbit_in_front_of_a_wall_of_ground_goes_to_the_highest_angle()
        {
            var rig = Orbit(distance: 5f);
            rig.KeepAbove(40f);
            Assert.Equal(PhotoCameraRig.MaxOrbitPitch, rig.Pitch);
        }

        [Fact]
        public void Camera_already_above_the_ground_is_left_alone()
        {
            var rig = Orbit(pitch: 25f);
            rig.KeepAbove(-1.5f);
            Assert.Equal(25f, rig.Pitch);
        }

        [Fact]
        public void Starting_again_forgets_the_previous_photo()
        {
            var rig = Orbit();
            rig.Pan(new Vector2(-0.3f, 0f));
            rig.Roll = 20f;
            rig.StartOrbit(-90f, 0f, 12f, 60f);
            Assert.Equal(0f, rig.Roll);
            Assert.Equal(270f, rig.Yaw);
            AssertClose(new Vector3(12f, 0f, 0f), rig.Offset);
        }
    }
}
