using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    internal static class GameStateSource
    {
        internal static GameSnapshot Read()
        {
            var camera = Vista.Camera;
            return new GameSnapshot((int)Sdk.Fase, Sdk.Cena, Mapa.Geracao, Veiculo.Geracao, (int)Vista.Modo,
                camera != null ? camera.Pointer.ToInt64() : 0, Clima.Chovendo, Clima.Nome, Tempo.Hora);
        }
    }
}
