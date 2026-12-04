using UnityEngine;

namespace BetterGraphics.Engine
{
    internal static class GameplayCamera
    {
        // Só a câmera da direção. A da partida nasce como cópia da câmera do menu: se o mod mexesse no menu, o
        // "original" guardado já viria alterado e desligar não devolveria o jogo.
        internal static Camera Current => Sdk.Fase == Fase.Dirigindo ? Vista.Camera : null;
    }
}
