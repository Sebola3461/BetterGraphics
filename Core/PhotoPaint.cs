using System;

namespace BetterGraphics.Core
{
    // Lataria do ônibus na foto. Parte dos valores que o BetterGraphics já usa, para nada mudar até o jogador mexer.
    public sealed class PhotoPaint
    {
        float _defaultCoat, _defaultPolish, _coat, _polish, _mirror;

        public int Version { get; private set; }
        public bool Changed => _coat != _defaultCoat || _polish != _defaultPolish || _mirror != 0f;

        public float Coat { get => _coat; set => Set(ref _coat, value); }
        public float Polish { get => _polish; set => Set(ref _polish, value); }
        // Zero é o verniz de verdade, que visto de frente quase não reflete.
        public float Mirror { get => _mirror; set => Set(ref _mirror, value); }

        public void Start(float coat, float polish)
        {
            _defaultCoat = coat;
            _defaultPolish = polish;
            Reset();
        }

        public void Reset()
        {
            _coat = _defaultCoat;
            _polish = _defaultPolish;
            _mirror = 0f;
            Version++;
        }

        void Set(ref float field, float value)
        {
            value = Math.Clamp(value, 0f, 1f);
            if (value == field) return;
            field = value;
            Version++;
        }
    }
}
