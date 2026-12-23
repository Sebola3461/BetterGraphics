using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Some com a interface por cima da imagem desligando o componente Canvas. O jogo e os mods escondem as telas deles por
    // GameObject e CanvasGroup, então a volta não atropela o que eles decidiram enquanto isso.
    internal sealed class PhotoOverlays
    {
        const float RescanSeconds = 0.25f;
        const string Interface = "PBSLoaderCommonInterface";

        // Pedem resposta do jogador ou cobrem a tela inteira de propósito: escondidos, o jogo pareceria travado.
        static readonly HashSet<string> AlwaysKept = new(StringComparer.Ordinal)
        {
            Interface + "_Telas", Interface + "_Permissao", Interface + "_Transicao", Interface + "_Carregando",
        };

        static readonly HashSet<string> KeptWhileComposing = new(StringComparer.Ordinal)
        {
            Interface + "_Paineis", Interface + "_Avisos", Interface + "_Mods", Interface + "_AvisoComunidade",
            "PBSLoaderCommonMultiplayer_Chat", PhotoGrid.ObjectName,
        };

        readonly List<Canvas> _hidden = new();
        float _nextScan;
        bool _all;

        internal void Hide(bool all)
        {
            if (all == _all && Time.unscaledTime < _nextScan) return;
            if (_all && !all) Restore();
            _all = all;
            _nextScan = Time.unscaledTime + RescanSeconds;
            foreach (var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
            {
                if (!canvas.enabled) continue;
                var root = canvas.rootCanvas;
                if (root.renderMode == RenderMode.WorldSpace || AlwaysKept.Contains(root.name) || (!all && KeptWhileComposing.Contains(root.name))) continue;
                canvas.enabled = false;
                _hidden.Add(canvas);
            }
        }

        internal void Restore()
        {
            foreach (var canvas in _hidden)
                if (canvas != null) canvas.enabled = true;
            _hidden.Clear();
            _all = false;
            _nextScan = 0f;
        }
    }
}
