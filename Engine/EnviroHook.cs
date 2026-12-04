using System;
using HarmonyLib;

namespace BetterGraphics.Engine
{
    // Harmony temporário: o SDK ainda não tem o gancho "depois do céu" (pedido ao Ferrolho registrado na nota
    // contrato-api, Ganchos.DepoisDoCeu). O Enviro reescreve skybox, sol e ambiente no Update e no LateUpdate; a
    // atmosfera do mod roda logo depois dos dois. O MelonLoader aplica estes patches ao carregar o mod.
    [HarmonyPatch(typeof(Il2Cpp.EnviroSky), "Update")]
    internal static class EnviroUpdatePatch
    {
        static void Postfix(Il2Cpp.EnviroSky __instance) => EnviroHook.Run(__instance);
    }

    [HarmonyPatch(typeof(Il2Cpp.EnviroSky), "LateUpdate")]
    internal static class EnviroLateUpdatePatch
    {
        static void Postfix(Il2Cpp.EnviroSky __instance) => EnviroHook.Run(__instance);
    }

    internal static class EnviroHook
    {
        internal static void Run(Il2Cpp.EnviroSky sky) => AtmosphereModule.Active?.Run(sky);
    }
}
