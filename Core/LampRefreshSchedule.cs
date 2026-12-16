using System;
using System.Collections.Generic;

namespace BetterGraphics.Core
{
    // Postes só são reescritos quando algo mudou. A ronda revisa alguns por quadro para devolver o valor do mod a um poste
    // que o jogo tenha alterado por um caminho sem patch.
    public sealed class LampRefreshSchedule
    {
        readonly int _sweepPerFrame;
        int _cursor;
        bool _refreshAll = true;

        public LampRefreshSchedule(int sweepPerFrame)
        {
            if (sweepPerFrame <= 0) throw new ArgumentOutOfRangeException(nameof(sweepPerFrame));
            _sweepPerFrame = sweepPerFrame;
        }

        public void RefreshAll() => _refreshAll = true;

        // Devolve true uma vez depois de RefreshAll: todos os postes do quadro devem ser reaplicados.
        public bool BeginFrame()
        {
            bool all = _refreshAll;
            _refreshAll = false;
            return all;
        }

        // As luzes de um poste podem ainda não existir quando o jogo o ativa; só vai para o cache o poste com todas achadas.
        public static bool CanCacheLampLights(bool realFound, bool hasSecondLight, bool secondFound) =>
            realFound && (!hasSecondLight || secondFound);

        public static bool NeedsApply(bool refreshAll, bool applied, bool appliedShadow, bool shadowNow) =>
            refreshAll || !applied || appliedShadow != shadowNow;

        // Índices da ronda deste quadro numa lista de "count" postes; a lista pode mudar de tamanho entre quadros.
        public void Sweep(int count, List<int> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (count <= 0)
            {
                _cursor = 0;
                return;
            }
            if (_cursor >= count) _cursor = 0;
            int take = Math.Min(_sweepPerFrame, count);
            for (int i = 0; i < take; i++)
            {
                into.Add(_cursor);
                _cursor = (_cursor + 1) % count;
            }
        }
    }
}
