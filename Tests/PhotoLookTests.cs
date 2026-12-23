using System.Linq;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PhotoLookTests
    {
        static readonly GradeSettings Day = new() { Saturation = 12f, Contrast = 14f, Temperature = 5f, Toe = 0.86f, Slope = 1f, HueKeep = 0.7f, ShadowCool = 5f };

        static PhotoFilter Named(string name) => PhotoFilter.All.Single(filter => filter.Name == name);

        static float[] Bake(PhotoLook look) => look.Color.Finish(ToneCurve.Bake(look.Color.ApplyTo(Day)));

        [Fact]
        public void An_untouched_look_gives_the_picture_the_mod_already_had()
        {
            var look = new PhotoLook();
            Assert.Equal(ToneCurve.Bake(Day), Bake(look));
        }

        [Fact]
        public void An_empty_colour_changes_nothing()
        {
            var lut = new[] { 0.1f, 0.2f, 0.3f, 1f };
            Assert.Equal(Day, default(PhotoColor).ApplyTo(Day));
            Assert.Same(lut, default(PhotoColor).Finish(lut));
        }

        [Fact]
        public void Bars_add_to_the_grade_and_stay_in_range()
        {
            var look = new PhotoLook { Contrast = 20f, Saturation = -30f, Temperature = 10f, Tint = -5f };
            var grade = look.Color.ApplyTo(Day);
            Assert.Equal(34f, grade.Contrast, 3);
            Assert.Equal(-18f, grade.Saturation, 3);
            Assert.Equal(15f, grade.Temperature, 3);
            Assert.Equal(-5f, grade.Tint, 3);
            look.Saturation = 500f;
            Assert.Equal(PhotoLook.MaxColor, look.Saturation);
            Assert.Equal(100f, look.Color.ApplyTo(new GradeSettings { Saturation = 90f }).Saturation);
        }

        [Fact]
        public void Black_and_white_has_no_colour_left()
        {
            var lut = Bake(new PhotoLook { Filter = Named("Preto e branco"), Saturation = 40f });
            for (int i = 0; i < lut.Length; i += 4)
            {
                Assert.Equal(lut[i], lut[i + 1], 3);
                Assert.Equal(lut[i], lut[i + 2], 3);
            }
        }

        [Fact]
        public void Sepia_is_warm_in_the_mid_tones()
        {
            var lut = Bake(new PhotoLook { Filter = Named("Sépia") });
            int grey = 4 * (16 + 16 * ToneCurve.LutSize + 16 * ToneCurve.LutSize * ToneCurve.LutSize);
            Assert.True(lut[grey] > lut[grey + 1] && lut[grey + 1] > lut[grey + 2]);
        }

        [Fact]
        public void Faded_lifts_the_blacks_and_never_passes_white()
        {
            var lut = Bake(new PhotoLook { Filter = Named("Desbotado") });
            Assert.Equal(0.05f, lut[0], 3);
            Assert.True(lut.Max() <= 1f);
        }

        [Fact]
        public void Filter_strength_goes_from_nothing_to_the_whole_filter()
        {
            var look = new PhotoLook { Filter = Named("Quente"), FilterStrength = 0f };
            Assert.Equal(Day, look.Color.ApplyTo(Day));
            Assert.Equal(ToneCurve.Bake(Day), Bake(look));
            look.FilterStrength = 0.5f;
            Assert.Equal(24f, look.Color.ApplyTo(Day).Temperature, 3);
        }

        [Fact]
        public void Only_a_real_change_asks_for_new_work()
        {
            var look = new PhotoLook();
            look.Contrast = 0f;
            look.Blur = 0f;
            look.Filter = PhotoFilter.All[0];
            look.Filter = null;
            look.Exposure = 1f;
            Assert.Equal((0, 0), (look.ColorVersion, look.EffectsVersion));
            look.Tint = 3f;
            look.Vignette = 0.4f;
            Assert.Equal((1, 1), (look.ColorVersion, look.EffectsVersion));
        }

        [Fact]
        public void Reset_goes_back_to_an_untouched_look()
        {
            var look = new PhotoLook { Filter = Named("Cinema"), FilterStrength = 0.3f, Exposure = 9f, Contrast = 5f, Blur = 2f, Grain = 0.5f, Bloom = 0.5f, Vignette = 0.5f };
            Assert.Equal(PhotoLook.MaxExposure, look.Exposure);
            Assert.Equal(1f, look.Blur);
            look.ResetColor();
            look.ResetEffects();
            Assert.Equal(ToneCurve.Bake(Day), Bake(look));
            Assert.Equal((0f, 0f, 0f, 0f, 0f), (look.Exposure, look.Blur, look.Grain, look.Bloom, look.Vignette));
        }

        [Theory]
        [InlineData(2f, 1080f)]
        [InlineData(20f, 1080f)]
        [InlineData(20f, 1440f)]
        [InlineData(20f, 4320f)]
        [InlineData(60f, 1080f)]
        public void Far_background_blurs_the_same_at_any_focus_distance_and_image_size(float focus, float height)
        {
            const float focal = PhotoLens.FocalLengthMm / 1000f;
            float farBlur = focal * focal / (PhotoLens.Aperture(0.5f, focus, height) * (focus - focal) * 0.048f * height / 1080f);
            Assert.Equal(0.025f, farBlur, 4);
        }

        [Fact]
        public void Focus_right_at_the_lens_still_gives_a_valid_aperture()
        {
            float aperture = PhotoLens.Aperture(0f, -3f, 1080f);
            Assert.True(aperture > 0f && float.IsFinite(aperture));
            Assert.Equal(0.2f, PhotoLens.FocusDistance(-3f));
        }
    }
}
