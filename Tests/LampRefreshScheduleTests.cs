using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class LampRefreshScheduleTests
    {
        [Fact]
        public void BeginFrame_reports_refresh_all_once_at_start_and_after_request()
        {
            var schedule = new LampRefreshSchedule(4);

            Assert.True(schedule.BeginFrame());
            Assert.False(schedule.BeginFrame());
            schedule.RefreshAll();
            Assert.True(schedule.BeginFrame());
            Assert.False(schedule.BeginFrame());
        }

        [Theory]
        [InlineData(true, true, false, false, true)]
        [InlineData(false, false, false, false, true)]
        [InlineData(false, true, false, true, true)]
        [InlineData(false, true, true, false, true)]
        [InlineData(false, true, true, true, false)]
        [InlineData(false, true, false, false, false)]
        public void NeedsApply_only_for_refresh_new_or_shadow_change(bool all, bool applied, bool appliedShadow, bool shadowNow, bool expected) =>
            Assert.Equal(expected, LampRefreshSchedule.NeedsApply(all, applied, appliedShadow, shadowNow));

        [Fact]
        public void Sweep_walks_the_list_in_rounds_and_wraps()
        {
            var schedule = new LampRefreshSchedule(3);
            var picked = new List<int>();

            schedule.Sweep(5, picked);
            Assert.Equal(new[] { 0, 1, 2 }, picked);
            schedule.Sweep(5, picked);
            Assert.Equal(new[] { 3, 4, 0 }, picked);
        }

        [Fact]
        public void Sweep_handles_lists_smaller_than_round_shrinking_and_empty()
        {
            var schedule = new LampRefreshSchedule(4);
            var picked = new List<int>();

            schedule.Sweep(2, picked);
            Assert.Equal(new[] { 0, 1 }, picked);
            schedule.Sweep(10, picked);
            schedule.Sweep(3, picked);
            Assert.Equal(new[] { 0, 1, 2 }, picked);
            schedule.Sweep(0, picked);
            Assert.Empty(picked);
            schedule.Sweep(1, picked);
            Assert.Equal(new[] { 0 }, picked);
        }

        [Fact]
        public void Invalid_arguments_throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LampRefreshSchedule(0));
            Assert.Throws<ArgumentNullException>(() => new LampRefreshSchedule(1).Sweep(1, null));
        }

        [Theory]
        [InlineData(true, false, false, true)]
        [InlineData(true, true, true, true)]
        [InlineData(true, true, false, false)]
        [InlineData(false, false, false, false)]
        [InlineData(false, true, true, false)]
        public void CanCacheLampLights_only_when_every_light_of_the_lamp_was_found(bool realFound, bool hasSecond, bool secondFound, bool expected)
        {
            Assert.Equal(expected, LampRefreshSchedule.CanCacheLampLights(realFound, hasSecond, secondFound));
        }
    }
}
