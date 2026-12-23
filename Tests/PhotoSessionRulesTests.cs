using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoSessionRulesTests
    {
        static readonly PhotoEntryState Ready = new() { ModActive = true, Driving = true };
        static readonly PhotoStayState Running = new() { ModActive = true, Driving = true, SameBus = true, SameCamera = true };

        [Fact]
        public void Time_freezes_only_outside_a_room()
        {
            Assert.True(PhotoSessionRules.FreezesTime(inRoom: false));
            Assert.False(PhotoSessionRules.FreezesTime(inRoom: true));
        }

        [Fact]
        public void Single_player_can_start_with_the_bus_moving() =>
            Assert.Equal(PhotoDenial.None, PhotoSessionRules.DenyEntry(Ready with { SpeedKmh = 60f }));

        [Theory]
        [InlineData(0f, PhotoDenial.None)]
        [InlineData(PhotoSessionRules.StoppedKmh, PhotoDenial.None)]
        [InlineData(1.5f, PhotoDenial.MovingInRoom)]
        public void In_a_room_the_bus_must_be_stopped(float speed, PhotoDenial expected) =>
            Assert.Equal(expected, PhotoSessionRules.DenyEntry(Ready with { InRoom = true, SpeedKmh = speed }));

        [Fact]
        public void Entry_is_denied_with_the_reason()
        {
            Assert.Equal(PhotoDenial.ModOff, PhotoSessionRules.DenyEntry(Ready with { ModActive = false }));
            Assert.Equal(PhotoDenial.NotDriving, PhotoSessionRules.DenyEntry(Ready with { Driving = false }));
            Assert.Equal(PhotoDenial.Paused, PhotoSessionRules.DenyEntry(Ready with { Paused = true }));
            Assert.Equal(PhotoDenial.MapEditor, PhotoSessionRules.DenyEntry(Ready with { MapEditor = true }));
            Assert.Equal(PhotoDenial.CameraTaken, PhotoSessionRules.DenyEntry(Ready with { CameraTaken = true }));
        }

        [Fact]
        public void A_running_photo_continues() => Assert.Equal(PhotoEnd.None, PhotoSessionRules.ShouldEnd(Running));

        [Fact]
        public void A_photo_ends_when_what_it_depends_on_goes_away()
        {
            Assert.Equal(PhotoEnd.ModOff, PhotoSessionRules.ShouldEnd(Running with { ModActive = false }));
            Assert.Equal(PhotoEnd.LeftTrip, PhotoSessionRules.ShouldEnd(Running with { Driving = false }));
            Assert.Equal(PhotoEnd.BusChanged, PhotoSessionRules.ShouldEnd(Running with { SameBus = false }));
            Assert.Equal(PhotoEnd.CameraChanged, PhotoSessionRules.ShouldEnd(Running with { SameCamera = false }));
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void Entering_or_leaving_a_room_ends_the_photo(bool started, bool now) =>
            Assert.Equal(PhotoEnd.RoomChanged, PhotoSessionRules.ShouldEnd(Running with { StartedInRoom = started, InRoom = now }));

        [Theory]
        [InlineData(3f, PhotoEnd.None)]
        [InlineData(6f, PhotoEnd.BusMoved)]
        public void In_a_room_the_photo_ends_if_the_bus_rolls_away(float speed, PhotoEnd expected) =>
            Assert.Equal(expected, PhotoSessionRules.ShouldEnd(Running with { StartedInRoom = true, InRoom = true, SpeedKmh = speed }));

        [Fact]
        public void Opening_the_pause_menu_ends_the_photo_only_in_a_room()
        {
            Assert.Equal(PhotoEnd.None, PhotoSessionRules.ShouldEnd(Running with { Paused = true }));
            Assert.Equal(PhotoEnd.PausedInRoom, PhotoSessionRules.ShouldEnd(Running with { StartedInRoom = true, InRoom = true, Paused = true }));
        }

        [Fact]
        public void The_speed_kept_while_frozen_does_not_end_the_photo() =>
            Assert.Equal(PhotoEnd.None, PhotoSessionRules.ShouldEnd(Running with { SpeedKmh = 60f }));
    }
}
