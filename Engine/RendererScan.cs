using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Varredura única e incremental dos renderers da cena (a Varredura da 2.0): cada renderer é visto uma vez, os novos
    // entram pela lista refeita de tempos em tempos, e o trabalho fica num orçamento por quadro. Na 2.0, cada módulo varrer a
    // cena inteira de tempos em tempos travava até 1,3 s num quadro.
    internal sealed class RendererScan
    {
        // A lista inteira da cena custa 5 a 12 ms (FindObjectsOfType com ~11 mil renderers, medido na E3): refeita a cada
        // 6 s (só com a fila vazia) para bairros novos e tráfego não ficarem com basicwhite brilhante por meio minuto.
        const float ListIntervalS = 6f;
        // Elementos do Il2CppArray começam depois de classe, monitor, limites e tamanho.
        static readonly int ArrayHeader = 4 * IntPtr.Size;
        // UnityEngine.Object.m_CachedPtr (o objeto nativo), primeiro campo depois do cabeçalho (0x10 no dump.cs).
        static readonly int CachedPtrOffset = 2 * IntPtr.Size;

        // Par gerenciado + nativo: o endereço gerenciado de um renderer destruído volta para outro objeto (visto no diag
        // da E3), e só ele como chave pularia o ônibus novo que caísse no mesmo endereço.
        HashSet<(IntPtr Managed, IntPtr Native)> _seen = new();
        // O wrapper segura uma referência ao objeto IL2CPP: só o ponteiro na fila deixaria o coletor liberá-lo antes.
        readonly Queue<Renderer> _queue = new();
        readonly Stopwatch _clock = new();
        readonly Action<Renderer> _visit;
        float _nextList;

        internal RendererScan(Action<Renderer> visit) => _visit = visit;

        internal int Seen => _seen.Count;
        internal int Pending => _queue.Count;

        internal void Reset()
        {
            _seen.Clear();
            _queue.Clear();
            _nextList = 0f;
        }

        internal void Step(double budgetMs)
        {
            if (_queue.Count == 0 && Time.unscaledTime >= _nextList)
            {
                _nextList = Time.unscaledTime + ListIntervalS;
                // O conjunto de vistos é refeito com a lista da cena: o tráfego que sumiu sai dele, senão cresce a viagem
                // toda. Peça inativa de veículo que sai e volta é vista de novo; as regras não aplicam duas vezes.
                var previous = _seen;
                _seen = new HashSet<(IntPtr Managed, IntPtr Native)>(previous.Count);
                Enqueue(UnityEngine.Object.FindObjectsOfType<Renderer>(), previous);
            }
            _clock.Restart();
            while (_queue.Count > 0 && _clock.Elapsed.TotalMilliseconds < budgetMs)
            {
                var renderer = _queue.Dequeue();
                if (renderer != null) _visit(renderer);
            }
        }

        // Inclui os inativos de um veículo (versões seca e molhada das janelas aparecem depois).
        internal void EnqueueHierarchy(Transform root) => Enqueue(root.GetComponentsInChildren<Renderer>(true), null);

        // Ponteiros crus do array: percorrer com foreach cria um objeto de interop por elemento (~6000 na cena), e isso
        // sozinho custava 15-25 ms na 2.0. Só os novos viram Renderer.
        void Enqueue(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<Renderer> renderers, HashSet<(IntPtr Managed, IntPtr Native)> previous)
        {
            IntPtr data = renderers.Pointer + ArrayHeader;
            int count = renderers.Length;
            for (int i = 0; i < count; i++)
            {
                IntPtr element = Marshal.ReadIntPtr(data, i * IntPtr.Size);
                if (element == IntPtr.Zero) continue;
                IntPtr native = Marshal.ReadIntPtr(element, CachedPtrOffset);
                if (native == IntPtr.Zero || !_seen.Add((element, native))) continue;
                if (previous == null || !previous.Contains((element, native))) _queue.Enqueue(new Renderer(element));
            }
        }
    }
}
