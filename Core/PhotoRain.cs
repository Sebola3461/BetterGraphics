namespace BetterGraphics.Core
{
    public static class PhotoRain
    {
        public const float Light = 0.35f, Heavy = 0.75f, Storm = 1f;

        // Pelo nome do clima: o jogo só sabe se chove ou não, e com a flag dele ligada a chuva leve sai igual à forte.
        public static float Intensity(string preset, float wetnessLevel)
        {
            if (wetnessLevel <= 0f) return 0f;
            if (Mentions(preset, "Light")) return Light;
            return Mentions(preset, "Storm") ? Storm : Heavy;
        }

        static bool Mentions(string preset, string word) => preset != null && preset.Contains(word, System.StringComparison.OrdinalIgnoreCase);
    }
}
