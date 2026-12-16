using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class GameEffectsMigrationTests
    {
        static GameEffectPrefs ForcedByOldVersion() => new(0, -1, 0, false, false, false, false);

        [Fact]
        public void ShouldRestore_ExactOldVersionSignature_AfterBetterGraphics3Ran()
        {
            Assert.True(GameEffectsMigration.ShouldRestore(ForcedByOldVersion(), betterGraphics3RanBefore: true, alreadyMigrated: false));
        }

        [Fact]
        public void ShouldRestore_FirstInstall_KeepsPlayerChoice()
        {
            Assert.False(GameEffectsMigration.ShouldRestore(ForcedByOldVersion(), betterGraphics3RanBefore: false, alreadyMigrated: false));
        }

        [Fact]
        public void ShouldRestore_AlreadyMigrated_RunsOnlyOnce()
        {
            Assert.False(GameEffectsMigration.ShouldRestore(ForcedByOldVersion(), betterGraphics3RanBefore: true, alreadyMigrated: true));
        }

        [Theory]
        [InlineData(2, -1, 0, false, false, false, false)]
        [InlineData(0, 0, 0, false, false, false, false)]
        [InlineData(0, -1, 1, false, false, false, false)]
        [InlineData(0, -1, 0, true, false, false, false)]
        [InlineData(0, -1, 0, false, true, false, false)]
        [InlineData(0, -1, 0, false, false, true, false)]
        [InlineData(0, -1, 0, false, false, false, true)]
        public void ShouldRestore_AnyDifferenceFromOldVersion_KeepsPrefs(int usarEfeitos, int categoria, int ampBloom, bool bloom, bool ao, bool motionBlur, bool ssr)
        {
            var prefs = new GameEffectPrefs(usarEfeitos, categoria, ampBloom, bloom, ao, motionBlur, ssr);

            Assert.False(GameEffectsMigration.ShouldRestore(prefs, betterGraphics3RanBefore: true, alreadyMigrated: false));
        }

        [Fact]
        public void Constructor_KeepsValues()
        {
            var prefs = new GameEffectPrefs(2, 3, 1, true, true, true, true);

            Assert.Equal(2, prefs.UsarEfeitos);
            Assert.Equal(3, prefs.Categoria);
            Assert.Equal(1, prefs.UsarAmpBloom);
            Assert.True(prefs.Bloom && prefs.AmbientOcclusion && prefs.MotionBlur && prefs.Ssr);
        }
    }
}
