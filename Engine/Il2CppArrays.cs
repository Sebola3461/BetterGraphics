using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace BetterGraphics.Engine
{
    // Lê os ponteiros nativos de um array do Il2Cpp sem criar um wrapper por elemento. Cada wrapper tem um finalizador
    // que libera um handle no Il2Cpp depois da coleta .NET; com milhares deles a fila trava o jogo por centenas de ms.
    internal static class Il2CppArrays
    {
        // Cabeçalho de Il2CppArray no x64: klass, monitor, bounds e max_length, um ponteiro cada.
        internal static readonly int ElementsOffset = 4 * IntPtr.Size;
        // UnityEngine.Object.m_CachedPtr (o objeto nativo), primeiro campo depois do cabeçalho (0x10 no dump.cs).
        internal static readonly int CachedPtrOffset = 2 * IntPtr.Size;
        static bool _layoutChecked, _layoutMatches;

        // Par gerenciado + nativo: o endereço gerenciado de um objeto destruído volta para outro objeto, e só ele como chave
        // confundiria os dois.
        internal static (IntPtr Managed, IntPtr Native) NativeKey(IntPtr managed) =>
            (managed, Marshal.ReadIntPtr(managed, CachedPtrOffset));

        // Devolve false se o layout não bateu com o do Il2CppInterop: aí quem chamou usa o caminho com wrappers.
        internal static bool TryReadPointers<T>(Il2CppArrayBase<T> array, List<IntPtr> into) where T : Il2CppObjectBase
        {
            into.Clear();
            if (array == null) return true;
            int count = array.Length;
            if (count == 0) return true;
            IntPtr start = array.Pointer + ElementsOffset;
            if (!_layoutChecked)
            {
                var first = array[0];
                _layoutMatches = first != null && first.Pointer == Marshal.ReadIntPtr(start);
                _layoutChecked = true;
                if (!_layoutMatches) ModLog.Warn("Il2CppArrays: layout do array diferente do esperado; varredura volta a criar wrappers");
            }
            if (!_layoutMatches) return false;
            for (int i = 0; i < count; i++) into.Add(Marshal.ReadIntPtr(start, i * IntPtr.Size));
            GC.KeepAlive(array);
            return true;
        }
    }
}
