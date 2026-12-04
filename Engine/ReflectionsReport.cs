using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Lab (E5): inventário de quem reflete o quê. Sondas da cena e a do mod, reflexo padrão, Radiant GI da câmera e o
    // mapa de sombra dele, SSR do pós do jogo e o uso de sonda pelos renderers.
    internal static class ReflectionsReport
    {
        internal static string Describe(Camera camera)
        {
            var inv = CultureInfo.InvariantCulture;
            var text = new StringBuilder();
            text.Append(string.Format(inv, "reflexo padrão {0} res {1} intensidade {2:0.00} rebatidas {3}", RenderSettings.defaultReflectionMode,
                RenderSettings.defaultReflectionResolution, RenderSettings.reflectionIntensity, RenderSettings.reflectionBounces));
            foreach (var probe in Resources.FindObjectsOfTypeAll<ReflectionProbe>())
            {
                if (!probe.gameObject.scene.IsValid()) continue; // prefab ou asset, fora da cena
                text.Append(string.Format(inv, " | sonda '{0}' ativa {1} modo {2} atualização {3} fatias {4} res {5} importância {6} tamanho {7} caixa {8} máscara {9} textura {10}",
                    probe.name, probe.isActiveAndEnabled, probe.mode, probe.refreshMode, probe.timeSlicingMode, probe.resolution, probe.importance,
                    probe.size, probe.boxProjection, probe.cullingMask, probe.texture != null ? probe.texture.name : "-"));
            }
            if (camera != null)
            {
                var rgi = camera.GetComponent<Il2CppRadiantGI.RadiantGlobalIllumination>();
                text.Append(rgi == null ? " | Radiant GI: ausente na câmera" : string.Format(inv,
                    " | Radiant GI: ligado {0} intensidade {1:0.00} raios {2} alcance {3:0.0} amostras {4} rebote {5} sondas {6} ({7:0.00}) mapa refletivo {8} ({9:0.00}) obscurância {10:0.00} redução {11:0.0} forward {12}",
                    rgi.enabled, rgi.indirectIntensity, rgi.rayCount, rgi.rayMaxLength, rgi.rayMaxSamples, rgi.rayBounce, rgi.fallbackReflectionProbes,
                    rgi.probesIntensity, rgi.fallbackReflectiveShadowMap, rgi.reflectiveShadowMapIntensity, rgi.nearFieldObscurance, rgi.downsampling, rgi.includeForward));
                text.Append(string.Format(inv, " | câmera {0} caminho {1}", camera.name, camera.actualRenderingPath));
            }
            foreach (var rsm in Object.FindObjectsOfType<Il2CppRadiantGI.RadiantShadowMap>())
                text.Append(string.Format(inv, " | mapa refletivo do Radiant em '{0}' ligado {1}", rsm.name, rsm.enabled));
            foreach (var volume in Object.FindObjectsOfType<UnityEngine.Rendering.PostProcessing.PostProcessVolume>())
            {
                var profile = volume.sharedProfile;
                if (profile == null) continue;
                var ssr = profile.GetSetting<UnityEngine.Rendering.PostProcessing.ScreenSpaceReflections>();
                if (ssr != null) text.Append(string.Format(inv, " | SSR no volume '{0}' (prioridade {1:0}, volume ativo {2}, peso {3:0.0}) ajuste ativo {4} ligado {5} (override {6})", volume.name, volume.priority, volume.isActiveAndEnabled, volume.weight, ssr.active, ssr.enabled.value, ssr.enabled.overrideState));
            }
            int blend = 0, simple = 0, off = 0;
            foreach (var r in Object.FindObjectsOfType<Renderer>())
            {
                if (r.reflectionProbeUsage == ReflectionProbeUsage.Off) off++;
                else if (r.reflectionProbeUsage == ReflectionProbeUsage.Simple) simple++;
                else blend++;
            }
            text.Append(string.Format(inv, " | renderers: misturam sondas {0}, uma sonda {1}, sem sonda {2}", blend, simple, off));
            return text.ToString();
        }
    }
}
