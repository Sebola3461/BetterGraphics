using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoPaintTests
    {
        static PhotoPaint Paint()
        {
            var paint = new PhotoPaint();
            paint.Start(new BusPaint(Coat: 0.5f, Polish: 0.9f, Mirror: 0.3f));
            return paint;
        }

        [Fact]
        public void Paint_starts_as_the_mod_already_shows_it()
        {
            var paint = Paint();
            Assert.False(paint.Changed);
            Assert.Equal(0.5f, paint.Coat);
            Assert.Equal(0.9f, paint.Polish);
            Assert.Equal(0.3f, paint.Mirror);
        }

        [Fact]
        public void Reset_returns_to_the_starting_paint()
        {
            var paint = Paint();
            paint.Coat = 1f;
            paint.Polish = 1f;
            paint.Mirror = 1f;
            Assert.True(paint.Changed);
            paint.Reset();
            Assert.False(paint.Changed);
            Assert.Equal(new BusPaint(0.5f, 0.9f, 0.3f), paint.Current);
        }

        [Fact]
        public void Each_slider_alone_changes_the_paint()
        {
            var coat = Paint();
            coat.Coat = 0.2f;
            var polish = Paint();
            polish.Polish = 0.7f;
            var mirror = Paint();
            mirror.Mirror = 0.1f;
            Assert.True(coat.Changed && polish.Changed && mirror.Changed);
        }

        [Fact]
        public void Values_stay_in_range()
        {
            var paint = Paint();
            paint.Coat = 3f;
            paint.Polish = -2f;
            paint.Mirror = -1f;
            Assert.Equal((1f, 0f, 0f), (paint.Coat, paint.Polish, paint.Mirror));
        }

        [Fact]
        public void Moving_a_slider_back_is_not_a_change()
        {
            var paint = Paint();
            paint.Mirror = 0f;
            Assert.True(paint.Changed);
            paint.Mirror = 0.3f;
            Assert.False(paint.Changed);
        }
    }
}
