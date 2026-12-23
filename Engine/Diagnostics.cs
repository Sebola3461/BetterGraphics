using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // Estado da renderização num arquivo de texto. Depois da primeira linha (data), o conteúdo é determinístico, para
    // comparar "antes de ligar" com "depois de desligar" e provar que o mod devolve o original.
    internal static class Diagnostics
    {
        internal static string DefaultPath => Path.Combine(MelonEnvironment.UserDataDirectory, "BetterGraphics_diagnostico.txt");

        internal static void Write(BetterGraphicsMod mod, string path)
        {
            var text = new StringBuilder();
            text.AppendLine($"BetterGraphics {mod.Info.Version} diagnóstico {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            text.AppendLine($"bloqueio: {mod.Blocker ?? "nenhum"} | modo seguro do SDK: {Sdk.ModoSeguro}");
            text.AppendLine($"veículo: {Veiculo.Nome} | Fase Extra: {ExtraBus.IsActive} | cubo Extra: {ExtraBus.HasReflectionCube}");
            text.AppendLine($"configuração: {mod.Settings.Describe()}");
            if (mod.Profiles != null) text.AppendLine(mod.Profiles.Describe());
            text.AppendLine("módulos:");
            text.AppendLine(mod.Host.Describe());
            AppendCameras(text);
            AppendQuality(text);
            AppendWorld(text);
            MaterialsFingerprint.Append(text, Path.ChangeExtension(path, ".materiais.txt"));
            text.AppendLine("pós do jogo: " + GamePostState());
            text.AppendLine($"pacote de shaders: embutido {ShaderPackage.Embedded}, aberto {ShaderPackage.Opened}");
            text.Append("mods carregados:");
            foreach (var melon in MelonMod.RegisteredMelons) text.Append($" {melon.Info.Name} {melon.Info.Version};");
            text.AppendLine();
            File.WriteAllText(path, text.ToString());
            ModLog.Info("Diagnóstico gravado em " + path);
        }

        // Céu, ambiente, sol e névoa: o que a atmosfera troca e tem de voltar ao desligar. Invariant e 3 casas: o
        // diagnóstico é comparado linha a linha.
        static void AppendWorld(StringBuilder text)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string C(Color c) => string.Format(inv, "({0:0.000}, {1:0.000}, {2:0.000})", c.r, c.g, c.b);
            text.AppendLine($"céu: skybox {(RenderSettings.skybox != null ? RenderSettings.skybox.name : "-")}");
            text.AppendLine(string.Format(inv, "ambiente: {0} céu {1} horizonte {2} chão {3} intensidade {4:0.000} reflexo {5:0.000}",
                RenderSettings.ambientMode, C(RenderSettings.ambientSkyColor), C(RenderSettings.ambientEquatorColor),
                C(RenderSettings.ambientGroundColor), RenderSettings.ambientIntensity, RenderSettings.reflectionIntensity));
            text.AppendLine(string.Format(inv, "reflexo padrão: {0} resolução {1} cubemap {2} | sondas na cena {3}", RenderSettings.defaultReflectionMode,
                RenderSettings.defaultReflectionResolution, RenderSettings.customReflection != null ? RenderSettings.customReflection.name : "-",
                UnityEngine.Object.FindObjectsOfType<ReflectionProbe>().Length));
            foreach (var probe in UnityEngine.Object.FindObjectsOfType<ReflectionProbe>())
                text.AppendLine(string.Format(inv, "  sonda {0} (raiz {1}) ligada {8}: modo {2} atualização {3} importância {4} tamanho {5} caixa {6} textura {7}",
                    probe.name, probe.transform.root.name, probe.mode, probe.refreshMode, probe.importance, probe.size, probe.boxProjection,
                    probe.texture != null ? probe.texture.name : "-", probe.enabled));
            var sky = EnviroSun.Sky;
            if (sky == null) { text.AppendLine("Enviro: ausente"); return; }
            var components = sky.Components;
            var light = components != null && components.DirectLight != null ? components.DirectLight.GetComponent<Light>() : null;
            if (light != null) text.AppendLine(string.Format(inv, "sol do Enviro: intensidade {0:0.000} cor {1}", light.intensity, C(light.color)));
            var fog = sky.fogSettings;
            text.AppendLine(string.Format(inv, "névoa do Enviro: distância {0} altura {1} no céu {2:0.000} | nuvens exposição {3:0.000}", fog.distanceFog, fog.heightFog, fog.skyFogIntensity, sky.cloudsSettings.cloudsExposure));
            var camera = Vista.Camera;
            if (camera != null) text.AppendLine($"buffers na câmera (antes dos efeitos opacos): {camera.GetCommandBuffers(UnityEngine.Rendering.CameraEvent.BeforeImageEffectsOpaque).Length}");
        }

        static void AppendCameras(StringBuilder text)
        {
            // Ordenadas por nome: a ordem de Camera.allCameras não é garantida, e o diagnóstico é comparado linha a linha.
            text.AppendLine("câmeras:");
            var lines = new List<string>();
            foreach (var camera in Camera.allCameras)
            {
                if (camera.targetTexture != null) continue;
                var layer = camera.GetComponent<PostProcessLayer>();
                string post = layer != null ? $"PPv2 {(layer.enabled ? "ligado" : "desligado")} AA {layer.antialiasingMode}" : "sem PPv2";
                lines.Add($"  {camera.transform.root.name}/{camera.name} | alvo tela | caminho {camera.renderingPath} (efetivo {camera.actualRenderingPath}) | HDR {camera.allowHDR} | MSAA {camera.allowMSAA} | {post}");
            }
            lines.Sort(StringComparer.Ordinal);
            foreach (var line in lines) text.AppendLine(line);
            // Espelhos e GPS ligam e desligam pela visibilidade: entram também as desligadas, para a comparação
            // antes/depois continuar mecânica.
            var targets = new List<string>();
            foreach (var camera in UnityEngine.Object.FindObjectsOfType<Camera>(true))
                if (camera.targetTexture != null) targets.Add($"{camera.transform.root.name}/{camera.name} ({camera.targetTexture.format}, HDR {camera.allowHDR})");
            targets.Sort(StringComparer.Ordinal);
            text.AppendLine("câmeras com textura: " + string.Join(", ", targets));
        }

        // Quantos componentes da pilha do jogo estão ligados: depois de desligar o mod, tem de voltar ao que era antes.
        internal static string GamePostState()
        {
            int volumes = 0, volumesOn = 0;
            foreach (var volume in UnityEngine.Object.FindObjectsOfType<PostProcessVolume>(true))
            {
                if (volume.gameObject.name.StartsWith("BetterGraphics", StringComparison.Ordinal)) continue;
                volumes++;
                if (volume.enabled) volumesOn++;
            }
            int swappersOn = CountEnabled(UnityEngine.Object.FindObjectsOfType<Il2Cpp.TrocaPostProcessingRuntime>(true));
            int rainOnlyOn = CountEnabled(UnityEngine.Object.FindObjectsOfType<Il2Cpp.AtivaPostProcessSoComChuva>(true));
            var filters = new List<string>();
            var camera = Vista.Camera;
            if (camera != null)
                foreach (var behaviour in camera.GetComponents<Behaviour>())
                    if (behaviour != null) filters.Add($"{behaviour.GetIl2CppType().Name}={(behaviour.enabled ? 1 : 0)}");
            filters.Sort(StringComparer.Ordinal);
            return $"volumes ligados {volumesOn} de {volumes} | trocador {swappersOn} | só chuva {rainOnlyOn} | câmera: {string.Join(" ", filters)}";
        }

        static int CountEnabled<T>(IEnumerable<T> behaviours) where T : Behaviour
        {
            int on = 0;
            foreach (var behaviour in behaviours) if (behaviour.enabled) on++;
            return on;
        }

        static void AppendQuality(StringBuilder text)
        {
            text.AppendLine($"qualidade {QualitySettings.GetQualityLevel()} | sombras {QualitySettings.shadows} {QualitySettings.shadowResolution} {QualitySettings.shadowDistance} m {QualitySettings.shadowCascades} cascatas | luzes por pixel {QualitySettings.pixelLightCount} | MSAA {QualitySettings.antiAliasing} | espaço de cor {QualitySettings.activeColorSpace}");
            text.AppendLine($"ambiente {RenderSettings.ambientMode} intensidade {RenderSettings.ambientIntensity:0.###} | reflexo {RenderSettings.reflectionIntensity:0.###} | névoa {RenderSettings.fog} {RenderSettings.fogMode}");
        }
    }
}
