using System;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;

namespace BetterGraphics.Engine
{
    // Só no Lab: conta os wrappers do Il2CppInterop criados na thread principal, para o comando "quadros" mostrar quanto
    // cada módulo cria. Cada wrapper tem um finalizador que trava o jogo depois da coleta .NET.
    internal static class WrapperCounter
    {
        [ThreadStatic] static long _created;

        internal static long Read() => _created;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                var target = AccessTools.Method(typeof(Il2CppObjectBase), "CreateGCHandle");
                if (target == null) { ModLog.Warn("Lab: Il2CppObjectBase.CreateGCHandle não encontrado; wrappers não contados"); return; }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(WrapperCounter).GetMethod(nameof(Count), BindingFlags.NonPublic | BindingFlags.Static)));
            }
            catch (Exception e) { ModLog.Warn($"Lab: contador de wrappers falhou: {e.Message}"); }
        }

        static void Count() => _created++;
    }
}
