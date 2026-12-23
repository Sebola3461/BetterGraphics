using System;

namespace BetterGraphics.Core
{
    // Lataria do ônibus na foto. Parte da que o jogador já vê no jogo, para nada mudar até ele mexer.
    public sealed class PhotoPaint
    {
        BusPaint _inGame;

        public BusPaint Current { get; private set; }
        public bool Changed => Current != _inGame;

        public float Coat { get => Current.Coat; set => Current = Current with { Coat = Clamp(value) }; }
        public float Polish { get => Current.Polish; set => Current = Current with { Polish = Clamp(value) }; }
        public float Mirror { get => Current.Mirror; set => Current = Current with { Mirror = Clamp(value) }; }

        public void Start(BusPaint inGame) => Current = _inGame = inGame;

        public void Reset() => Current = _inGame;

        static float Clamp(float value) => Math.Clamp(value, 0f, 1f);
    }
}
