using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace BetterGraphics.Engine
{
    // Funções internas do motor (icalls). O IL2CPP do jogo tirou do C# várias APIs da Unity (AssetBundle,
    // Material.renderQueue para leitura), mas o motor continua com elas.
    internal static class Native
    {
        internal static T Resolve<T>(string name) where T : Delegate
        {
            var pointer = IL2CPP.il2cpp_resolve_icall(name);
            if (pointer == IntPtr.Zero) { ModLog.Warn("Função nativa não encontrada: " + name); return null; }
            return Marshal.GetDelegateForFunctionPointer<T>(pointer);
        }
    }
}
