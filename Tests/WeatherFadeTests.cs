using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class WeatherFadeTests
    {
        [Fact]
        public void FirstReadingIsTakenAsIs()
        {
            var fade = new WeatherFade(6f, 20f);
            Assert.Equal(1f, fade.Update(1f, 0.016f));
        }

        [Fact]
        public void RisesFasterThanItFalls()
        {
            var rising = new WeatherFade(6f, 20f);
            rising.Update(0f, 0f);
            float up = rising.Update(1f, 6f);
            var falling = new WeatherFade(6f, 20f);
            falling.Update(1f, 0f);
            float down = 1f - falling.Update(0f, 6f);
            Assert.Equal(0.632f, up, 3);
            Assert.True(down < up);
            Assert.Equal(1f - System.MathF.Exp(-0.3f), down, 3);
        }

        [Fact]
        public void ClampsTargetAndIgnoresNegativeTime()
        {
            var fade = new WeatherFade(6f, 20f);
            Assert.Equal(1f, fade.Update(5f, 0f));
            Assert.Equal(1f, fade.Update(0f, -3f));
        }

        [Fact]
        public void ResetStartsOver()
        {
            var fade = new WeatherFade(6f, 20f);
            fade.Update(1f, 0f);
            fade.Reset();
            Assert.Equal(0f, fade.Value);
            Assert.Equal(0f, fade.Update(0f, 1f));
        }

        [Fact]
        public void OvercastExposureFadesInsteadOfJumping()
        {
            var offsets = new ExposureOffsets { OvercastEv = -1f };
            var context = new ExposureContext();
            float dry = context.Update(12f, 60f, false, "Clear Sky", false, offsets, 0f);
            float oneSecond = context.Update(12f, 60f, true, "Light Rain", false, offsets, 1f);
            Assert.InRange(oneSecond - dry, -0.2f, -0.1f);
        }
    }
}
