namespace BetterGraphics.Core
{
    // Preferências de efeitos do jogo (MepPrefs) que a 3.1 gravava ao ligar o mod. Com elas o jogo fica sem o pós dele
    // mesmo depois de o mod desligar, porque MepMobileControls.CarregaEfeitoEscolhido só age com usarEfeitos = 2.
    public readonly struct GameEffectPrefs
    {
        public readonly int UsarEfeitos;
        public readonly int Categoria;
        public readonly int UsarAmpBloom;
        public readonly bool Bloom, AmbientOcclusion, MotionBlur, Ssr;

        public GameEffectPrefs(int usarEfeitos, int categoria, int usarAmpBloom, bool bloom, bool ambientOcclusion, bool motionBlur, bool ssr)
        {
            UsarEfeitos = usarEfeitos;
            Categoria = categoria;
            UsarAmpBloom = usarAmpBloom;
            Bloom = bloom;
            AmbientOcclusion = ambientOcclusion;
            MotionBlur = motionBlur;
            Ssr = ssr;
        }
    }

    public static class GameEffectsMigration
    {
        // tiposEfeios.PostProcessingV2 e categoriasEfeitos.padrao: o que o preset alto do jogo (MEPCanvasStart.OpcoesAltas)
        // grava e o que o jogo lê quando a categoria nunca foi salva.
        public const int GameEffectsPostProcessingV2 = 2;
        public const int GameEffectsDefaultCategory = 0;

        const int NoEffects = 0;
        const int NoCategory = -1;

        // Só a assinatura exata da 3.1. A categoria -1 não existe numa instalação nova (sem a chave o jogo lê 0); quem
        // escolheu "Nenhum efeito" à mão também tem -1, por isso a migração exige que o BetterGraphics 3 já tenha rodado.
        public static bool ShouldRestore(GameEffectPrefs prefs, bool betterGraphics3RanBefore, bool alreadyMigrated) =>
            betterGraphics3RanBefore && !alreadyMigrated
            && prefs.UsarEfeitos == NoEffects && prefs.Categoria == NoCategory && prefs.UsarAmpBloom == 0
            && !prefs.Bloom && !prefs.AmbientOcclusion && !prefs.MotionBlur && !prefs.Ssr;
    }
}
