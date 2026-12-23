using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoSizeTests
    {
        [Theory]
        [InlineData(1920, 1080, 16384, false, 4)]
        [InlineData(1920, 1080, 16384, true, 2)]
        [InlineData(5120, 1440, 16384, false, 3)]
        [InlineData(1080, 5120, 16384, false, 3)]
        [InlineData(3840, 2160, 4096, true, 1)]
        [InlineData(5120, 1440, 4096, false, 1)]
        public void Largest_photo_fits_the_largest_texture_and_the_room(int width, int height, int maxTextureSize, bool inRoom, int expected) =>
            Assert.Equal(expected, PhotoSize.LargestScale(width, height, maxTextureSize, inRoom));

        [Theory]
        [InlineData(1920, 1080, 4055, false)]
        [InlineData(3840, 2160, 4055, false)]
        [InlineData(5760, 3240, 4055, true)]
        [InlineData(7680, 4320, 4055, true)]
        [InlineData(7680, 4320, 8192, false)]
        [InlineData(3840, 2160, 2048, true)]
        public void Player_is_warned_when_the_photo_passes_the_graphics_memory(int width, int height, int memoryMb, bool expected) =>
            Assert.Equal(expected, PhotoSize.ExceedsGraphicsMemory(width, height, memoryMb));
    }
}
