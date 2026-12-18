using System;

namespace BetterGraphics.Core
{
    // Força da chuva suavizada no tempo. O jogo liga e desliga a chuva de uma vez; o céu do Enviro troca aos poucos.
    // Subir mais rápido que descer: a chuva chega em segundos e o tempo abre devagar.
    public sealed class WeatherFade
    {
        readonly float _riseS, _fallS;
        float _value = -1f;

        // Mesmos tempos na chuva, na exposição e no céu, para os três andarem juntos.
        public static WeatherFade ForRain() => new(RainRiseS, RainFallS);
        public const float RainRiseS = 6f, RainFallS = 20f;

        public WeatherFade(float riseS, float fallS)
        {
            _riseS = riseS;
            _fallS = fallS;
        }

        public float Value => Math.Max(_value, 0f);

        // Primeira leitura vale direto: entrar num mapa já chovendo não faz a chuva crescer na frente do jogador.
        public float Update(float target, float dt)
        {
            target = Math.Clamp(target, 0f, 1f);
            if (_value < 0f) return _value = target;
            float tau = target > _value ? _riseS : _fallS;
            _value += (target - _value) * (1f - MathF.Exp(-Math.Max(dt, 0f) / tau));
            return _value;
        }

        public void Reset() => _value = -1f;
    }
}
