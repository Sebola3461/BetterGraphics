using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Neutraliza funções nativas do jogo que conflitam com o BetterGraphics (descobertas na revisão do código
    // descompilado). Todos os prefixos são condicionais às bandeiras abaixo: ao desligar o mod (Ctrl+Alt+F8 ou
    // modo seguro), o jogo volta a rodar 100% da lógica original sem precisar reiniciar.
    internal static class NativeConflictPatches
    {
        internal static bool SuppressPost { get; set; }
        internal static bool SuppressAtmosphere { get; set; }
        internal static bool SuppressShadows { get; set; }
        internal static bool SuppressEnviroReflections { get; set; }
        internal static bool SuppressNativeGlassRain { get; set; }
        internal static Action<Il2Cpp.luzDaRua> OnStreetLightUpdated;

        static bool _installed;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            if (_installed || harmony == null) return;
            _installed = true;

            // Pós-processamento nativo e trocadores automáticos por qualidade/chuva.
            TryPrefix(harmony, typeof(TrocaPostProcessingRuntime), "LateUpdate", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(TrocaPostProcessingRuntime), "TrocaEfeito", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(AtivaPostProcessSoComChuva), "Update", nameof(SkipIfPost));

            TryPrefix(harmony, typeof(MepMobileControls), "AplicaEfeitosCamera", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(MepMobileControls), "CarregaEfeitoEscolhido", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaAntialiasingViaEfeito", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(MepMobileControls), "TrocaEfeitoAgoraPorra", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaBagaceirasDosEfeitosAgora", nameof(SkipIfPost));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaEscuridaoNoCanvasGambiarra", nameof(SkipIfPost));

            // Luz solar/lunar, cor ambiente noturna/diurna e neblina do MepMobileControls.
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaCorNoiteDinamica", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "RestauraCorDefaultDuranteODia", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "RestauraCorDefaultDuranteANoiteClara", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "RestauraCorDefaultDuranteANoiteEscura", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "RestauraCorDefaultDuranteANoiteDinamica", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaIntensidadeIluminacao", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaIntensidadeIluminacaoBrancoDia", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaToggleLuzDirectionalLight", nameof(SkipIfAtmosphere));
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaFog", nameof(SkipIfAtmosphere));

            // Sombras nativas (evita desligar sombras à noite ou reduzir distância/cascatas).
            TryPrefix(harmony, typeof(MepMobileControls), "AplicaSombras", nameof(SkipIfShadows));
            TryPrefix(harmony, typeof(MepMobileControls), "AlteraQualidadeSombras", nameof(SkipIfShadows));

            // Sonda preta do Enviro e LightShafts legado.
            TryPrefix(harmony, typeof(EnviroReflections), "Update", nameof(SkipIfReflections));
            TryPrefix(harmony, typeof(EnviroReflections), "UpdateProbe", nameof(SkipIfReflections));
            TryPrefix(harmony, typeof(EnviroLightShafts), "OnRenderImage", nameof(SkipIfPost));

            // Chuva animada nos vidros nativos (conflita com VehicleGlass/RainDrops e Extra/Glass).
            TryPrefix(harmony, typeof(MepChuvaVidrosJogadorUltra), "Update", nameof(SkipIfGlassRain));

            // Postes da rua: o jogo escreve na luz no Start, e no LigaDesligaLuz que o OnEnable agenda a cada 1-2 s. A grade
            // do mapa ativa o poste ao chegar perto; o OnEnable aplica o visual do mod já no quadro em que ele aparece.
            TryPostfix(harmony, typeof(luzDaRua), "LigaDesligaLuz", nameof(AfterStreetLight));
            TryPostfix(harmony, typeof(luzDaRua), "OnEnable", nameof(AfterStreetLight));
            TryPostfix(harmony, typeof(luzDaRua), "Start", nameof(AfterStreetLight));
        }

        static void TryPrefix(HarmonyLib.Harmony harmony, Type type, string methodName, string patchMethod)
        {
            try
            {
                var target = AccessTools.Method(type, methodName);
                if (target == null) { ModLog.Warn($"Conflitos: método não encontrado {type.Name}.{methodName}"); return; }
                var prefix = new HarmonyMethod(typeof(NativeConflictPatches).GetMethod(patchMethod, BindingFlags.Static | BindingFlags.NonPublic));
                harmony.Patch(target, prefix: prefix);
            }
            catch (Exception e) { ModLog.Warn($"Conflitos: falha ao patchear {type.Name}.{methodName}: {e.Message}"); }
        }

        static void TryPostfix(HarmonyLib.Harmony harmony, Type type, string methodName, string patchMethod)
        {
            try
            {
                var target = AccessTools.Method(type, methodName);
                if (target == null) { ModLog.Warn($"Conflitos: método não encontrado {type.Name}.{methodName}"); return; }
                var postfix = new HarmonyMethod(typeof(NativeConflictPatches).GetMethod(patchMethod, BindingFlags.Static | BindingFlags.NonPublic));
                harmony.Patch(target, postfix: postfix);
            }
            catch (Exception e) { ModLog.Warn($"Conflitos: falha ao patchear {type.Name}.{methodName}: {e.Message}"); }
        }

        static bool SkipIfPost() => !SuppressPost;
        static bool SkipIfAtmosphere() => !SuppressAtmosphere;
        static bool SkipIfShadows() => !SuppressShadows;
        static bool SkipIfReflections() => !SuppressEnviroReflections;
        static bool SkipIfGlassRain() => !SuppressNativeGlassRain && !ExtraBus.IsActive;
        // Lab: quantas vezes o postfix dos postes rodou.
        internal static long StreetLightCalls;
        // Lab: por poste (ponteiro da luzReal), o último quadro em que o postfix rodou e a intensidade antes e depois dele.
        internal static Dictionary<IntPtr, (int Frame, float Before, float After)> StreetLightTrace;
        static void AfterStreetLight(luzDaRua __instance)
        {
            StreetLightCalls++;
            var trace = StreetLightTrace;
            var light = trace != null ? __instance.luzReal : null;
            float before = light != null ? light.intensity : 0f;
            OnStreetLightUpdated?.Invoke(__instance);
            if (light != null && trace.ContainsKey(light.Pointer)) trace[light.Pointer] = (Time.frameCount, before, light.intensity);
        }
    }
}
