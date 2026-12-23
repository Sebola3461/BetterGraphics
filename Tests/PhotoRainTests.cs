using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoRainTests
    {
        [Theory]
        [InlineData("Clear Sky", 0f, 0f)]
        [InlineData("Foggy 1", 0f, 0f)]
        [InlineData("Light Rain", 1f, PhotoRain.Light)]
        [InlineData("Heavy Rain", 1f, PhotoRain.Heavy)]
        [InlineData("Storm", 1f, PhotoRain.Storm)]
        [InlineData(null, 1f, PhotoRain.Heavy)]
        public void Each_weather_rains_with_its_own_strength(string preset, float wetnessLevel, float expected) =>
            Assert.Equal(expected, PhotoRain.Intensity(preset, wetnessLevel));

        [Fact]
        public void Cleared_glass_has_no_drops_nor_water_film()
        {
            var glass = new RainDropSim(1f, 1f, 16, 16, 256);
            var pouring = new RainDropSim.Settings { Rain = 1f, GravityWeight = 0.5f, WindWeight = 0.8f, Adhesion = 1f, Evaporation = 0.08f, Accumulation = 1f };
            for (int i = 0; i < 20; i++) glass.Step(pouring, 0.1f, System.Array.Empty<RainDropSim.Blade>());
            Assert.True(glass.Count > 0);

            glass.Clear();

            Assert.Equal(0, glass.Count);
            Assert.All(glass.Film, water => Assert.Equal(0f, water));
        }
    }
}
