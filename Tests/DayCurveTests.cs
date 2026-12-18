using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class DayCurveTests
    {
        static readonly float[] Ev = { -0.8f, -0.2f, 0f, 0.2f, 0f, -0.4f };

        [Theory]
        [InlineData(5f, -0.8f)]
        [InlineData(7f, -0.2f)]
        [InlineData(10f, 0.1f)]
        [InlineData(12f, 0.2f)]
        [InlineData(18f, -0.4f)]
        [InlineData(4.5f, -0.4f)]
        [InlineData(18.5f, -0.2f)]
        [InlineData(3f, 0f)]
        [InlineData(19f, 0f)]
        [InlineData(23f, 0f)]
        public void ExposureFollowsKeysAndFadesAtNight(float hour, float expected) =>
            Assert.Equal(expected, DayCurve.Exposure(hour, Ev), 3);

        [Fact]
        public void ExposureIsZeroWithoutValidKeys()
        {
            Assert.Equal(0f, DayCurve.Exposure(12f, null));
            Assert.Equal(0f, DayCurve.Exposure(12f, new float[2]));
            Assert.Equal(0f, DayCurve.Exposure(float.NaN, Ev));
        }

        [Theory]
        [InlineData(6f, 0.5f)]
        [InlineData(7f, 0.5f)]
        [InlineData(7.5f, 0.75f)]
        [InlineData(8f, 1f)]
        [InlineData(14f, 1f)]
        [InlineData(2f, 1f)]
        public void MorningSunRampsToFullAtEight(float hour, float expected) =>
            Assert.Equal(expected, DayCurve.MorningSun(hour, 0.5f), 3);

        [Fact]
        public void MorningSunIsFullWithoutHour() => Assert.Equal(1f, DayCurve.MorningSun(float.NaN, 0.5f));

        [Fact]
        public void ExposureContextAddsTheDayCurve()
        {
            var offsets = new ExposureOffsets { DayCurveEv = Ev };
            float withCurve = new ExposureContext().Update(12f, 60f, false, "Clear Sky", false, offsets, 0f);
            float without = new ExposureContext().Update(12f, 60f, false, "Clear Sky", false, new ExposureOffsets(), 0f);
            Assert.Equal(0.2f, withCurve - without, 3);
        }
    }
}
