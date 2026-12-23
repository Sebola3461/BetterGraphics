using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Comandos do Lab (mesmos nomes e respostas da 2.0; os de módulos que ainda não voltaram ficam de fora):
    //   hora H | clima NOME | climas            hora congelada (14.5 = 14h30) e clima pelo SDK
    //   orbita YAW PITCH DIST [ALTURA] | interno X Y Z YAW PITCH | livre X Y Z YAW PITCH | cam f1..f4|soltar
    //   mapa X Y Z YAW PITCH (coordenadas do mapa GraficosLab, relativas ao chão dele)
    //   ui 0|1 | fx 0|1 | set NOME VALOR | preset NOME
    //   print NOME | diag [NOME] | quadros S | fps | gpu | cameras | info
    //   passes (materiais do ônibus sem passe deferred) | shaders (o mesmo na cena toda)
    //   camcru CAMINHO 0|1 (caminho e HDR crus da câmera principal, para testar a restauração com o mod desligado)
    //   post (estado do pós do mod e da pilha do jogo) | modulos (nível e estado de cada módulo) | painel 0|1 (fecha/abre o painel de gráficos) | qualidade N (nível da Unity, teste de custo)
    //   foto 1|0|info | foto x (fecha pelo painel) | foto reenquadrar | foto modo 0|1 | foto girar DX DY | foto mover DX DY (em alturas de tela) | foto aproximar CLIQUES | foto lente FOV INCLINACAO | foto sobre X Y (há interface nesse ponto da tela?)
    //   foto aba N | foto filtro N FORCA | foto cor EV CONTRASTE SATURACAO TEMPERATURA MATIZ | foto efeitos DESFOQUE VINHETA GRAO BLOOM | foto lataria VERNIZ POLIMENTO ESPELHADO | foto foco X Y | foto hora H | foto clima PRESET | foto tirar TAMANHO | foto esconder 0|1 | foto grade 0|1
    //   paradas | irparada N | sair
    internal sealed class LabCommands
    {
        const float PrintTimeoutS = 6f;
        const float FpsWindowS = 3f;

        readonly BetterGraphicsMod _mod;
        readonly Lab _lab;
        readonly Dictionary<string, Func<LabCommand, Func<bool>>> _handlers;
        readonly List<Canvas> _hiddenCanvases = new();
        bool _uiHidden;

        internal LabCommands(BetterGraphicsMod mod, Lab lab)
        {
            _mod = mod;
            _lab = lab;
            _handlers = new()
            {
                ["hora"] = SetHour,
                ["clima"] = c => Reply(Clima.Definir(c.Rest(0)) ? "ok clima " + c.Rest(0) : "erro clima " + c.Rest(0)),
                ["climas"] = _ => Reply("climas: " + string.Join(" | ", Clima.Presets)),
                ["orbita"] = c => Reply(_lab.Camera.Orbit(c)),
                ["interno"] = c => Reply(_lab.Camera.Inside(c)),
                ["livre"] = c => Reply(_lab.Camera.Free(c)),
                ["poste"] = c => Reply(_lab.Camera.LookAtLamp(c.Int(0))),
                ["mapa"] = c => Reply(_lab.Camera.Map(c)),
                ["cam"] = c => Reply(_lab.Camera.Game(c)),
                ["ui"] = c => { ShowUi(c.Arg(0) == "1"); return Reply("ok " + c.Raw); },
                ["cambotao"] = c => { Il2Cpp.MouseOrbitCSHARP.instance.CameraBotoesPainel(c.Int(0)); return Reply("ok " + c.Raw); },
                ["fx"] = c => { _mod.Settings.Enabled.Value = c.Arg(0) == "1"; return Reply("ok " + c.Raw); },
                ["set"] = c => Reply(_mod.Settings.TrySet(c.Arg(0), c.Arg(1)) ? "ok " + c.Raw : "erro preferência desconhecida ou valor inválido: " + c.Raw),
                ["perfil"] = Profile,
                ["preset"] = c => Reply(_mod.Settings.TrySet("Preset", c.Rest(0)) ? "ok " + c.Raw : "erro preset " + c.Rest(0)),
                ["print"] = Print,
                ["diag"] = Diag,
                ["quadros"] = Frames,
                ["fps"] = Fps,
                ["gpu"] = _ => Reply(Gpu()),
                ["cameras"] = _ => Reply(Cameras()),
                ["info"] = _ => Reply(Info()),
                ["passes"] = _ => Reply(ShaderPassProbe.Vehicle()),
                ["vidros"] = _ => Reply(ShaderPassProbe.Glass()),
                ["shaders"] = _ => Reply(ShaderPassProbe.Scene()),
                ["camcru"] = SetRawCamera,
                ["painel"] = TogglePanel,
                ["post"] = _ => Reply("post: " + _mod.Post.Describe() + " | " + Diagnostics.GamePostState()),
                ["modulos"] = _ => Reply($"modulos: memória {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576} MB | " + _mod.Host.Describe().Replace("\r", "").Replace("\n", " | ")),
                ["aa"] = SetAntialiasing,
                ["taa"] = ProbeTemporalAntialiasing,
                ["piscar"] = ProbeLampFlicker,
                ["qualidade"] = c => { QualitySettings.SetQualityLevel(c.Int(0), true); return Reply($"ok qualidade {QualitySettings.GetQualityLevel()}"); },
                ["foto"] = c => Reply(_mod.Photo == null ? "erro modo foto indisponível" : _mod.Photo.Lab(c)),
                ["paradas"] = _ => Reply(Stops()),
                ["luzes"] = _ => Reply(LightsReport.Describe(GameplayCamera.Current)),
                ["reflexos"] = _ => Reply(ReflectionsReport.Describe(GameplayCamera.Current)),
                // Lab: liga o farol baixo do ônibus do jogador pela fachada do SDK (só alterna se ainda não estiver nele).
                ["farol"] = _ =>
                {
                    if (PBSLoaderCommonUtils.Veiculos.Veiculo.Luzes.Farol != PBSLoaderCommonUtils.Veiculos.Farol.Baixo) PBSLoaderCommonUtils.Veiculos.Comandos.FarolBaixo();
                    return Reply("ok farol " + PBSLoaderCommonUtils.Veiculos.Veiculo.Luzes.Farol);
                },
                ["irparada"] = c => Reply(_lab.Camera.GoToStop(c.Int(0))),
                ["sair"] = _ => { Reply("saindo"); Application.Quit(); return null; },
            };
        }

        internal Func<bool> Execute(LabCommand command)
        {
            if (_handlers.TryGetValue(command.Name, out var handler)) return handler(command);
            return Reply("erro comando desconhecido: " + command.Raw);
        }

        Func<bool> Reply(string line)
        {
            _lab.Respond(line);
            return null;
        }

        Func<bool> SetHour(LabCommand command)
        {
            int minutes = (int)Math.Round(command.Float(0) * 60f) % (24 * 60);
            if (minutes < 0) return Reply("erro hora " + command.Arg(0));
            bool ok = Tempo.Definir(minutes / 60, minutes % 60);
            if (ok) Tempo.Pausar(true);
            return Reply(ok ? "ok hora " + command.Arg(0) : "erro o relógio do jogo recusou " + command.Arg(0));
        }

        Func<bool> SetRawCamera(LabCommand command)
        {
            var camera = Vista.Camera;
            if (camera == null || !Enum.TryParse(command.Arg(0), true, out RenderingPath path)) return Reply("erro camcru " + command.Raw);
            camera.renderingPath = path;
            camera.allowHDR = command.Arg(1) == "1";
            return Reply($"ok camcru {camera.name} {camera.renderingPath} HDR {camera.allowHDR}");
        }

        Func<bool> TogglePanel(LabCommand command)
        {
            var panel = MenuIntegration.Panel;
            if (panel == null) return Reply("erro painel não criado");
            if (command.Arg(0) == "1") panel.Abrir();
            else panel.Fechar();
            return Reply("ok " + command.Raw);
        }

        Func<bool> Print(LabCommand command)
        {
            string file = Path.Combine(_lab.PrintsFolder, command.Arg(0) + ".png");
            if (File.Exists(file)) File.Delete(file);
            ScreenCapture.CaptureScreenshot(file);
            float limit = Time.unscaledTime + PrintTimeoutS;
            return () =>
            {
                bool saved = File.Exists(file);
                if (!saved && Time.unscaledTime < limit) return false;
                _lab.Respond(saved ? "ok print " + Path.GetFileName(file) : "erro print sem arquivo");
                return true;
            };
        }

        // perfil estado | lista | carregar NOME | salvar NOME | gravar | padrao | excluir
        Func<bool> Profile(LabCommand command)
        {
            var profiles = _mod.Profiles;
            string name = command.Rest(1);
            switch (command.ArgOr(0, "estado"))
            {
                case "lista": return Reply("perfis: " + string.Join(" | ", profiles.Names()));
                case "carregar": profiles.Load(name); break;
                case "salvar":
                    string error = profiles.ValidateNew(name);
                    if (error != null) return Reply("erro perfil " + error);
                    profiles.SaveAs(name);
                    break;
                case "gravar": profiles.SaveActive(); break;
                case "padrao": profiles.MakeActiveDefault(); break;
                case "excluir": profiles.DeleteActive(); break;
                case "estado": break;
                default: return Reply("erro perfil: estado, lista, carregar, salvar, gravar, padrao ou excluir");
            }
            return Reply($"perfil {profiles.Describe()} | {profiles.Message}");
        }

        Func<bool> Diag(LabCommand command)
        {
            string name = command.ArgOr(0, null);
            string path = name == null ? Diagnostics.DefaultPath : Path.Combine(_lab.Folder, name + ".txt");
            Diagnostics.Write(_mod, path);
            return Reply("ok diag " + path);
        }

        Func<bool> Frames(LabCommand command)
        {
            float seconds = command.Float(0);
            _mod.Budget.StartWindow();
            return _lab.MeasureFrames(seconds, frames => _lab.Respond(FrameReport.Format(frames, _mod.Budget.StopWindow())));
        }

        Func<bool> Fps(LabCommand command)
        {
            return _lab.MeasureFrames(FpsWindowS, frames =>
            {
                float total = 0f;
                foreach (var ms in frames) total += ms;
                _lab.Respond(FormattableString.Invariant($"fps {frames.Count / Math.Max(total / 1000f, 1e-3f):0.0}"));
            });
        }

        // Outros mods (a PBSLoaderCommonInterface) religam a própria interface; enquanto pedido, fica escondida.
        internal void KeepUiHidden()
        {
            if (_uiHidden && Time.frameCount % 15 == 0) ShowUi(false);
        }

        void ShowUi(bool show)
        {
            _uiHidden = !show;
            if (show)
            {
                foreach (var canvas in _hiddenCanvases) if (canvas != null) canvas.enabled = true;
                _hiddenCanvases.Clear();
                return;
            }
            foreach (var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
                if (canvas.enabled && canvas.isRootCanvas) { canvas.enabled = false; _hiddenCanvases.Add(canvas); }
        }

        static string Gpu() =>
            $"gpu: {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsMemorySize} MB {SystemInfo.graphicsDeviceType} | cpu {SystemInfo.processorType} x{SystemInfo.processorCount} | " +
            $"tela {Screen.width}x{Screen.height} {Screen.fullScreenMode} | vsync {QualitySettings.vSyncCount} alvo {Application.targetFrameRate} | qualidade {QualitySettings.GetQualityLevel()} " +
            $"sombras {QualitySettings.shadows} {QualitySettings.shadowResolution} dist {QualitySettings.shadowDistance} cascatas {QualitySettings.shadowCascades} luzes {QualitySettings.pixelLightCount} msaa {QualitySettings.antiAliasing}";

        // Lab: aa <none|fxaa|smaa|taa> [msaa 0|2|4|8] [aniso 0|1]. Só para comparar prints; o pós do mod reaplica o
        // AA do preset quando a configuração dele muda.
        Func<bool> SetAntialiasing(LabCommand command)
        {
            var camera = GameplayCamera.Current;
            var layer = camera != null ? camera.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>() : null;
            if (layer == null) return Reply("erro aa sem PostProcessLayer");
            switch (command.Arg(0))
            {
                case "none": layer.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.None; break;
                case "fxaa":
                    layer.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.FastApproximateAntialiasing;
                    layer.fastApproximateAntialiasing.fastMode = false;
                    break;
                case "smaa":
                    layer.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
                    layer.subpixelMorphologicalAntialiasing.quality = UnityEngine.Rendering.PostProcessing.SubpixelMorphologicalAntialiasing.Quality.High;
                    break;
                case "taa": layer.antialiasingMode = UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing.TemporalAntialiasing; break;
                default: return Reply("erro aa modo " + command.Arg(0));
            }
            for (int i = 1; i < command.ArgCount; i += 2)
            {
                string key = command.Arg(i), value = command.ArgOr(i + 1, "");
                if (key == "msaa" && int.TryParse(value, out int samples))
                {
                    QualitySettings.antiAliasing = samples;
                    camera.allowMSAA = samples > 0;
                }
                else if (key == "aniso")
                    QualitySettings.anisotropicFiltering = value == "1" ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
            }
            return Reply($"ok aa {layer.antialiasingMode} msaa {QualitySettings.antiAliasing} (câmera {camera.allowMSAA}, efetivo {camera.actualRenderingPath}) aniso {QualitySettings.anisotropicFiltering} resolução {Screen.width}x{Screen.height}");
        }

        // Lab: amostra por 10 quadros o jitter do TAA (definido no OnPreCull do PostProcessLayer) e a matriz de projeção.
        Func<bool> ProbeTemporalAntialiasing(LabCommand command)
        {
            var camera = GameplayCamera.Current;
            var layer = camera != null ? camera.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>() : null;
            if (layer == null) return Reply("erro taa sem PostProcessLayer");
            var samples = new StringBuilder();
            int frames = 0;
            return () =>
            {
                var taa = layer.temporalAntialiasing;
                var projection = camera.projectionMatrix;
                samples.Append(FormattableString.Invariant($"[{taa.jitter.x:0.000},{taa.jitter.y:0.000} i{taa.sampleIndex} p{projection.m02:0.0000},{projection.m12:0.0000}] "));
                if (++frames < 10) return false;
                _lab.Respond($"taa modo {layer.antialiasingMode} suportado {taa.IsSupported()} depth {camera.depthTextureMode} spread {taa.jitterSpread} " +
                    $"nitidez {taa.sharpness} parado {taa.stationaryBlending} movendo {taa.motionBlending} | {samples}");
                return true;
            };
        }

        // Lab: piscar [segundos]. Acompanha quadro a quadro os 16 postes (luzReal) mais próximos da câmera e conta as
        // trocas de intensidade, de ligado e de sombra; lista os que mais trocaram com a sequência de valores.
        Func<bool> ProbeLampFlicker(LabCommand command)
        {
            var camera = GameplayCamera.Current;
            if (camera == null) return Reply("erro piscar sem câmera");
            var eye = camera.transform.position;
            var lamps = new List<(float Distance, Light Light, GameObject Fake)>();
            foreach (var lamp in UnityEngine.Object.FindObjectsOfType<Il2Cpp.luzDaRua>())
            {
                var light = lamp.luzReal;
                if (light != null) lamps.Add(((light.transform.position - eye).magnitude, light, lamp.temLuzFake1 ? lamp.luzFake1 : null));
            }
            lamps.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            if (lamps.Count > 16) lamps.RemoveRange(16, lamps.Count - 16);
            int n = lamps.Count;
            var last = new (float Intensity, bool Enabled, LightShadows Shadows, bool Fake)[n];
            var changes = new int[n];
            var history = new StringBuilder[n];
            for (int i = 0; i < n; i++) history[i] = new StringBuilder();
            float end = Time.unscaledTime + command.FloatOr(0, 5f);
            int frames = 0;
            long callsAtStart = NativeConflictPatches.StreetLightCalls;
            var trace = new Dictionary<IntPtr, (int Frame, float Before, float After)>();
            foreach (var lamp in lamps) trace[lamp.Light.Pointer] = (-1, 0f, 0f);
            NativeConflictPatches.StreetLightTrace = trace;
            var postfixSeen = new StringBuilder[n];
            var lastTraceFrame = new int[n];
            for (int i = 0; i < n; i++) { postfixSeen[i] = new StringBuilder(); lastTraceFrame[i] = -1; }
            return () =>
            {
                for (int i = 0; i < n; i++)
                {
                    var light = lamps[i].Light;
                    if (light == null) continue;
                    var fake = lamps[i].Fake;
                    var now = (light.intensity, light.enabled, light.shadows, fake != null && fake.activeSelf);
                    if (frames > 0 && (Math.Abs(now.intensity - last[i].Intensity) > 0.001f || now.enabled != last[i].Enabled
                        || now.shadows != last[i].Shadows || now.Item4 != last[i].Fake))
                    {
                        changes[i]++;
                        if (history[i].Length < 400)
                            history[i].Append(FormattableString.Invariant($" q{frames}:{now.intensity:0.00}/{(now.enabled ? "on" : "off")}/{now.shadows}/falsa {(now.Item4 ? "on" : "off")}"));
                    }
                    last[i] = now;
                    var t = trace[light.Pointer];
                    if (t.Frame != lastTraceFrame[i] && postfixSeen[i].Length < 300)
                    {
                        lastTraceFrame[i] = t.Frame;
                        postfixSeen[i].Append(FormattableString.Invariant($" pf q{frames}(f{t.Frame} agora f{Time.frameCount}) {t.Before:0.00}->{t.After:0.00}"));
                    }
                }
                frames++;
                if (Time.unscaledTime < end) return false;
                NativeConflictPatches.StreetLightTrace = null;
                var text = new StringBuilder($"piscar {frames} quadros, {n} postes, postfix do luzDaRua {NativeConflictPatches.StreetLightCalls - callsAtStart}x |");
                for (int i = 0; i < n; i++)
                    text.Append(FormattableString.Invariant($" [{lamps[i].Distance:0}m {LightingModule.LabDescribe?.Invoke(lamps[i].Light.Pointer)} {lamps[i].Light.type} pai-poste {lamps[i].Light.GetComponentInParent<Il2Cpp.luzDaRua>() != null} trocas {changes[i]}{history[i]} |{postfixSeen[i]}]"));
                _lab.Respond(text.ToString());
                return true;
            };
        }

        static string Cameras()
        {
            var text = new StringBuilder("cameras:\n");
            foreach (var camera in UnityEngine.Camera.allCameras)
                text.AppendLine($"  {camera.transform.root.name}/{camera.name} | prof {camera.depth} | alvo {(camera.targetTexture != null ? camera.targetTexture.width + "x" + camera.targetTexture.height : "tela")} | far {camera.farClipPlane} | {camera.actualRenderingPath} HDR {camera.allowHDR}");
            return text.ToString();
        }

        string Info()
        {
            var camera = Vista.Camera;
            string where = camera != null ? $"{camera.transform.position} {camera.transform.eulerAngles}" : "-";
            return $"info hora {Tempo.Texto} clima {Clima.Nome} molhado {Clima.Molhado:0.00} | cam {where} vista {Vista.Modo} | onibus {Veiculo.Nome} | fx {_mod.Settings.Enabled.Value} preset {_mod.Settings.Preset.Value} | cena {Sdk.Cena}";
        }

        static string Stops()
        {
            var text = new StringBuilder("paradas:\n");
            var bus = Veiculo.Raiz;
            var stops = Mapa.Paradas;
            for (int i = 0; i < stops.Count; i++)
                text.AppendLine($"  {i} {stops[i]} a {(bus != null ? Vector3.Distance(stops[i].Posicao, bus.position) : -1f):0} m");
            return text.ToString();
        }
    }
}
