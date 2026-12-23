using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class ExposureContextTests
    {
        const float Noon = 12f, Midnight = 0f, HighSun = 60f, SunBelowHorizon = -30f;

        static readonly ExposureOffsets Offsets = new()
        {
            DayEv = 0.5f, NightEv = -1f, GoldenEv = 0.4f, OvercastEv = -0.8f, CabinEv = -2f, CabinNightEv = 1.5f,
        };

        [Theory]
        [InlineData(Noon, HighSun, "Clear Sky")]
        [InlineData(Noon, HighSun, "Heavy Rain")]
        [InlineData(17f, 3f, "Clear Sky")]
        [InlineData(Midnight, SunBelowHorizon, "Clear Sky")]
        public void StreetExposureIsTheSameFromInsideAndOutside(float hour, float sun, string weather)
        {
            var inside = new ExposureContext();
            var outside = new ExposureContext();
            inside.Update(hour, sun, false, weather, true, Offsets, 0f);
            float outsideEv = outside.Update(hour, sun, false, weather, false, Offsets, 0f);
            Assert.Equal(outsideEv, outside.StreetEv, 4);
            Assert.Equal(outside.StreetEv, inside.StreetEv, 4);
        }

        [Theory]
        [InlineData(Noon, HighSun, 0.5f, -1.5f)]
        [InlineData(Midnight, SunBelowHorizon, -1f, 0.5f)]
        public void CabinCompensationOnlyReachesTheReturnedExposure(float hour, float sun, float streetEv, float cabinEv)
        {
            var context = new ExposureContext();
            float ev = context.Update(hour, sun, false, "Clear Sky", true, Offsets, 0f);
            Assert.Equal(streetEv, context.StreetEv, 4);
            Assert.Equal(cabinEv, ev, 4);
        }

        [Fact]
        public void RainDarkensTheStreetSeenFromTheCabin()
        {
            var context = new ExposureContext();
            context.Update(Noon, HighSun, true, "Clear Sky", true, Offsets, 0f);
            Assert.Equal(-0.3f, context.StreetEv, 4);
        }

        [Theory]
        [InlineData(3f, 1f)]
        [InlineData(5.75f, 0.5f)]
        [InlineData(12f, 0f)]
        [InlineData(18.5f, 0.5f)]
        [InlineData(22f, 1f)]
        public void WithoutSkyTheClockDecidesTheNight(float hour, float night)
        {
            var context = new ExposureContext();
            context.Update(hour, float.NaN, false, null, false, Offsets, 0f);
            Assert.Equal(night, context.Night, 3);
            Assert.Equal(0f, context.Golden);
        }

        [Fact]
        public void EnteringTheCabinFadesInsteadOfJumping()
        {
            var context = new ExposureContext();
            context.Update(Noon, HighSun, false, "Clear Sky", false, Offsets, 0f);
            context.Update(Noon, HighSun, false, "Clear Sky", true, Offsets, 0.1f);
            Assert.InRange(context.Cabin, 0.1f, 0.5f);
            Assert.Equal(0f, context.Overcast);
        }
    }
}
