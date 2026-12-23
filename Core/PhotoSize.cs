using System;

namespace BetterGraphics.Core
{
    public static class PhotoSize
    {
        public const int MaxScale = 4;
        // O jogo para enquanto a foto é desenhada: quase 2 s em 3x e uns 7 s em 4x numa RX 5500 XT. Em sala os outros jogadores não esperam.
        public const int MaxScaleInRoom = 2;
        // Medido nessa placa a 1920x1080, com chuva e todos os efeitos: o jogo ocupa uns 1,9 GB e cada pixel da foto pede uns
        // 150 bytes.
        const float GameMegabytes = 1900f, BytesPerPixel = 150f;

        public static int LargestScale(int windowWidth, int windowHeight, int maxTextureSize, bool inRoom) =>
            Math.Clamp(maxTextureSize / Math.Max(windowWidth, windowHeight), 1, inRoom ? MaxScaleInRoom : MaxScale);

        // O que não cabe vai para a memória do sistema: a foto ainda sai, mais devagar e com risco de o driver falhar.
        public static bool ExceedsGraphicsMemory(int width, int height, int graphicsMemoryMb) =>
            GameMegabytes + (float)width * height * BytesPerPixel / (1024f * 1024f) > graphicsMemoryMb;
    }
}
