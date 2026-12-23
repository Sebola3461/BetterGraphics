using UnityEngine;

namespace BetterGraphics.Engine
{
    // Passo de tempo das transições de luz, exposição e chuva. Quando a foto muda a hora ou o clima, o tempo do jogo está
    // parado e elas têm de chegar ao fim no mesmo quadro.
    internal static class SceneClock
    {
        const float SnapSeconds = 1000f;
        static float _snapUntil;

        internal static bool Hold { get; set; }
        internal static bool Snapping => Hold || Time.unscaledTime < _snapUntil;
        internal static float RealStep => Snapping ? SnapSeconds : Time.unscaledDeltaTime;
        internal static float GameStep => Snapping ? SnapSeconds : Time.deltaTime;

        internal static void SnapFor(float seconds) => _snapUntil = Time.unscaledTime + seconds;
    }
}
