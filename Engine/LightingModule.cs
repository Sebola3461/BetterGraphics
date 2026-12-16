using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Luz, sombras e shading deferred próprio (Hidden/BetterGraphics/DeferredShading):
    //  - postes (luzDaRua) em LED branco com queda física pelo inverso do quadrado e sombra nos postes próximos;
    //  - faróis do ônibus (clássico e Fase Extra "ExtraLuz") com sombra suave e alcance calibrado;
    //  - controle de cascatas, distância, resolução e projeção StableFit de sombras (inclusive à noite).
    internal sealed class LightingModule : IGraphicsModule
    {
        enum Kind { Lamp, PlayerHeadlight, Headlight, Signal }

        sealed class Entry
        {
            internal Light Light;
            internal IntPtr Key;
            internal Kind Kind;
            internal bool Applied, AppliedShadow;
            internal float Distance;
            internal Color BaseColor, WrittenColor;
            internal float BaseIntensity, WrittenIntensity = float.NaN, BaseRange, WrittenRange = float.NaN, BaseStrength;
            internal float BaseBias, BaseNormalBias;
            internal LightShadows BaseShadows, WrittenShadows;
            internal bool ColorWritten, ShadowsWritten, BiasWritten;
        }

        const float BaseK = 0.0325f;
        const float ListIntervalS = 2f;
        const float ShadowSortIntervalS = 0.5f;
        const int LampSweepPerFrame = 16;
        const int NearLampsPerFrame = 12;

        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.LocalLights };

        readonly Settings _settings;
        readonly LightingTuning _tuning;
        readonly ShadowController _shadows = new();
        readonly Dictionary<IntPtr, Entry> _lights = new();
        // Par gerenciado + nativo (m_CachedPtr, 0x10): o endereço de uma luz destruída volta para outra, e só ele como
        // chave deixaria um farol de tráfego novo ignorado até a troca de cena.
        readonly HashSet<(IntPtr Managed, IntPtr Native)> _ignored = new();
        readonly HashSet<IntPtr> _shadowed = new();
        readonly HashSet<IntPtr> _signalLights = new();
        readonly Dictionary<IntPtr, (IntPtr Real, IntPtr Real2)> _lampLights = new();
        readonly Dictionary<IntPtr, IntPtr[]> _signalLightsBySignal = new();
        readonly HashSet<IntPtr> _signalsSeen = new();
        readonly List<IntPtr> _signalsGone = new();
        readonly List<IntPtr> _scan = new();
        readonly List<Entry> _lamps = new();
        readonly HashSet<IntPtr> _keepShadowed = new();
        readonly LampRefreshSchedule _lampRefresh = new(LampSweepPerFrame);
        readonly List<int> _lampSweep = new();
        Color _lampColor;
        float _lampColorKelvin = float.NaN;
        Shader _deferredShader;
        bool _deferredApplied, _noDeferredShader;
        ModuleTier _tier;
        float _nextList, _nextSort;
        int _appliedTuning = -1;

        // Lab: como o módulo vê uma luz (pelo ponteiro).
        internal static Func<IntPtr, string> LabDescribe;

        internal LightingModule(Settings settings)
        {
            LabDescribe = pointer => _lights.TryGetValue(pointer, out var e) ? e.Kind.ToString()
                : _ignored.Contains(Il2CppArrays.NativeKey(pointer)) ? "ignorada" : "não vista";
            _settings = settings;
            _tuning = new LightingTuning(settings);
        }

        public string Id => ModuleIds.Lighting;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            if (_tier != ModuleTier.Off && tier != _tier) RestoreAll();
            _tier = tier;
            _appliedTuning = -1;
            ApplyDeferredShader();
            _shadows.Apply(tier, _tuning.ShadowDistanceScale);
            NativeConflictPatches.OnStreetLightUpdated = OnStreetLightUpdated;
        }

        public void Disable()
        {
            NativeConflictPatches.OnStreetLightUpdated = null;
            RestoreDeferredShader();
            _shadows.Restore();
            RestoreAll();
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & GameStateChange.Scene) != 0)
            {
                RestoreAll();
                _shadows.Apply(_tier, _tuning.ShadowDistanceScale);
            }
            else if ((change & GameStateChange.Vehicle) != 0)
            {
                _nextList = 0f;
            }
        }

        public void Tick()
        {
            var camera = GameplayCamera.Current;
            if (camera == null) return;
            if (_appliedTuning != _settings.TuningVersion)
            {
                _appliedTuning = _settings.TuningVersion;
                _shadows.Apply(_tier, _tuning.ShadowDistanceScale);
                _lampRefresh.RefreshAll();
            }
            else
            {
                _shadows.Maintain(_tier, _tuning.ShadowDistanceScale);
            }
            SetDeferredGlobals();

            if (Time.unscaledTime >= _nextList)
            {
                _nextList = Time.unscaledTime + ListIntervalS;
                Discover();
            }
            if (Time.unscaledTime >= _nextSort)
            {
                _nextSort = Time.unscaledTime + ShadowSortIntervalS;
                SortLamps(camera.transform.position);
            }
            ChooseShadowed();
            RefreshLamps();
            foreach (var entry in _lights.Values)
            {
                if (entry.Kind == Kind.Lamp || entry.Light == null) continue;
                if (entry.Kind == Kind.Signal) WriteIntensity(entry, _tuning.SignalIntensity);
                else ApplyHeadlight(entry);
            }
        }

        void ApplyDeferredShader()
        {
            if (_deferredApplied || _noDeferredShader) return;
            if (_deferredShader == null)
            {
                _deferredShader = ShaderPackage.Load("DeferredShading");
                if (_deferredShader == null) { _noDeferredShader = true; return; }
            }
            GraphicsSettings.SetCustomShader(BuiltinShaderType.DeferredShading, _deferredShader);
            GraphicsSettings.SetShaderMode(BuiltinShaderType.DeferredShading, BuiltinShaderMode.UseCustom);
            _deferredApplied = true;
        }

        void RestoreDeferredShader()
        {
            if (!_deferredApplied) return;
            GraphicsSettings.SetShaderMode(BuiltinShaderType.DeferredShading, BuiltinShaderMode.UseBuiltin);
            _deferredApplied = false;
        }

        void SetDeferredGlobals()
        {
            if (!_deferredApplied) return;
            float range = Mathf.Max(_tuning.LampRange, 1f);
            Shader.SetGlobalFloat("_BG_PhysicalFalloff", _tuning.DeferredFalloff);
            Shader.SetGlobalFloat("_BG_LightK", BaseK / (range * range));
            Shader.SetGlobalFloat("_BG_LampRadius", _tuning.LampRadius);
            Shader.SetGlobalFloat("_BG_SunRadius", _tuning.SunSpecularRadius);
        }

        // O jogo chama o LigaDesligaLuz de cada poste a cada 1-2 s: as luzes dele são lidas na primeira vez e depois achadas
        // pelo ponteiro, sem criar wrappers a cada chamada.
        void OnStreetLightUpdated(Il2Cpp.luzDaRua lamp)
        {
            if (_tier == ModuleTier.Off || lamp == null) return;
            if (_lampLights.TryGetValue(lamp.Pointer, out var known) && IsLiveLamp(known.Real) && IsLiveLamp(known.Real2))
            {
                ApplyKnownLamp(known.Real);
                ApplyKnownLamp(known.Real2);
                return;
            }
            var real = lamp.luzReal;
            var real2 = lamp.luzReal2;
            ApplyStreetLight(real);
            ApplyStreetLight(real2);
            bool hasReal = real != null, hasReal2 = real2 != null;
            if (LampRefreshSchedule.CanCacheLampLights(hasReal, lamp.temLuzReal2, hasReal2))
                _lampLights[lamp.Pointer] = (real.Pointer, hasReal2 ? real2.Pointer : IntPtr.Zero);
        }

        // Ponteiro zero quer dizer que o poste não tem segunda luz.
        bool IsLiveLamp(IntPtr light) =>
            light == IntPtr.Zero || (_lights.TryGetValue(light, out var entry) && entry.Kind == Kind.Lamp && entry.Light != null);

        void ApplyKnownLamp(IntPtr light)
        {
            if (light != IntPtr.Zero && _lights.TryGetValue(light, out var entry)) ApplyLamp(entry, _shadowed.Contains(entry.Key));
        }

        // Um poste ativado pela primeira vez ainda não passou pela descoberta: é registrado aqui, sem esperar por ela.
        void ApplyStreetLight(Light light)
        {
            if (light == null) return;
            if (!_lights.TryGetValue(light.Pointer, out var entry) || entry.Kind != Kind.Lamp)
            {
                // A luz que o luzDaRua aponta é poste, mesmo que a varredura a tenha descartado ou classificado antes.
                _lights.Remove(light.Pointer);
                _ignored.Remove(Il2CppArrays.NativeKey(light.Pointer));
                TryRegisterLight(light, Kind.Lamp);
                if (!_lights.TryGetValue(light.Pointer, out entry)) return;
            }
            if (entry.Light != null) ApplyLamp(entry, _shadowed.Contains(entry.Key));
        }

        // Cada poste custa cerca de 14 chamadas Il2Cpp: só passam os novos, os que ganharam ou perderam sombra e todos depois
        // de um ajuste. As escritas do luzDaRua já reaplicam pelos patches; a ronda e os postes mais próximos cobrem outro
        // código do jogo que mexa na luz.
        void RefreshLamps()
        {
            bool all = _lampRefresh.BeginFrame();
            for (int i = 0; i < _lamps.Count; i++)
            {
                var entry = _lamps[i];
                bool shadow = _shadowed.Contains(entry.Key);
                bool near = i < NearLampsPerFrame;
                if ((near || LampRefreshSchedule.NeedsApply(all, entry.Applied, entry.AppliedShadow, shadow)) && entry.Light != null)
                    ApplyLamp(entry, shadow);
            }
            if (all) return;
            _lampRefresh.Sweep(_lamps.Count, _lampSweep);
            foreach (int index in _lampSweep)
            {
                var entry = _lamps[index];
                if (entry.Light != null) ApplyLamp(entry, _shadowed.Contains(entry.Key));
            }
        }

        // Histerese: quem já tem sombra só perde ao sair dos N+1 mais próximos ou passar 5 m do limite; dirigindo, a troca
        // do N-ésimo com o seguinte ligava e desligava a sombra dura de um poste num quadro.
        void ChooseShadowed()
        {
            int budget = ShadowBudget();
            float limit = _tuning.LampShadowDistance;
            var keep = _keepShadowed;
            keep.Clear();
            for (int i = 0; i < _lamps.Count && i <= budget; i++)
            {
                var e = _lamps[i];
                if (e.Light != null && _shadowed.Contains(e.Key) && e.Distance <= limit + 5f && e.Light.isActiveAndEnabled && keep.Count < budget)
                    keep.Add(e.Key);
            }
            for (int i = 0; i < _lamps.Count && i < budget && keep.Count < budget; i++)
            {
                var e = _lamps[i];
                if (e.Light != null && e.Distance <= limit && e.Light.isActiveAndEnabled) keep.Add(e.Key);
            }
            _shadowed.Clear();
            _shadowed.UnionWith(keep);
        }

        int ShadowBudget() => _tier switch { ModuleTier.Ultra => 8, ModuleTier.High => 4, ModuleTier.Medium => 2, _ => 0 };

        // Luzes novas da cena (poste que acendeu, ônibus trocado); inclui faróis do veículo mesmo se começarem desligados.
        void Discover()
        {
            Prune();
            CollectSignalLights();
            RegisterNewLights(UnityEngine.Object.FindObjectsOfType<Light>());
            if (Veiculo.Raiz != null) RegisterNewLights(Veiculo.Raiz.GetComponentsInChildren<Light>(true));
        }

        void RegisterNewLights(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<Light> lights)
        {
            if (!Il2CppArrays.TryReadPointers(lights, _scan))
            {
                foreach (var light in lights) TryRegisterLight(light);
                return;
            }
            foreach (var pointer in _scan)
            {
                if (pointer == IntPtr.Zero || _lights.ContainsKey(pointer)) continue;
                if (_ignored.Contains(Il2CppArrays.NativeKey(pointer)) && !_signalLights.Contains(pointer)) continue;
                TryRegisterLight(new Light(pointer));
            }
            GC.KeepAlive(lights);
        }

        void TryRegisterLight(Light light, Kind? knownKind = null)
        {
            if (light == null) return;
            var key = Il2CppArrays.NativeKey(light.Pointer);
            if (_lights.ContainsKey(light.Pointer) || (_ignored.Contains(key) && !_signalLights.Contains(light.Pointer))) return;
            var kind = knownKind ?? (_signalLights.Contains(light.Pointer) ? Kind.Signal : Classify(light));
            if (kind == null) { _ignored.Add(key); return; }
            var entry = new Entry
            {
                Light = light, Key = light.Pointer, Kind = kind.Value, BaseColor = light.color, BaseIntensity = light.intensity, BaseRange = light.range,
                BaseShadows = light.shadows, BaseStrength = light.shadowStrength,
                BaseBias = light.shadowBias, BaseNormalBias = light.shadowNormalBias,
            };
            _lights[light.Pointer] = entry;
            if (entry.Kind == Kind.Lamp) _lamps.Add(entry);
        }

        // Faróis e postes que sumiram (tráfego): o Tick percorre a lista inteira a cada quadro.
        void Prune()
        {
            var dead = new List<IntPtr>();
            foreach (var (key, e) in _lights)
                if (e.Light == null) dead.Add(key);
            foreach (var key in dead) _lights.Remove(key);
            _lamps.RemoveAll(e => e.Light == null);
        }

        static Kind? Classify(Light light)
        {
            if (light.type == LightType.Point && light.GetComponentInParent<Il2Cpp.luzDaRua>() != null) return Kind.Lamp;
            // Semáforo, pelas classes de semáforo do jogo. Sob o sódio o vermelho dele virava laranja; sob o LED branco
            // pintava faixa e poste de rosa (E4). Pela cor pegava também freio, lanterna e seta dos veículos.
            if (light.type == LightType.Point && (IsTrafficSignal(light) || IsLooseColoredLight(light))) return Kind.Signal;
            if (light.type != LightType.Spot) return null;
            var root = light.transform.root;
            // Farol: aponta para a frente do veículo e fica na metade da frente. Spot de salão ou cabine (comum em mod de
            // ônibus) não é farol.
            if (Vector3.Dot(light.transform.forward, root.forward) < 0.7f || root.InverseTransformPoint(light.transform.position).z <= 0f) return null;
            if (root.GetComponentsInChildren<Il2CppMep.MEPControlesBus>(true).Length > 0 || (Veiculo.Raiz != null && root == Veiculo.Raiz))
                return Kind.PlayerHeadlight;
            return light.GetComponentInParent<Il2Cpp.NovoAI_SegueWaypoint>() != null ? Kind.Headlight : null;
        }

        // O TrafficLightsEU cria as luzes dele soltas na raiz da cena ("New Game Object", sem pai): só os campos dele
        // dizem quais são.
        // As luzes de cada semáforo são lidas uma vez, quando ele aparece; as varreduras seguintes só comparam ponteiros.
        void CollectSignalLights()
        {
            var signals = UnityEngine.Object.FindObjectsOfType<Il2Cpp.TrafficLightsEU>();
            if (!Il2CppArrays.TryReadPointers(signals, _scan))
            {
                _scan.Clear();
                foreach (var signal in signals) _scan.Add(signal.Pointer);
            }
            _signalsSeen.Clear();
            foreach (var pointer in _scan)
            {
                if (pointer == IntPtr.Zero) continue;
                _signalsSeen.Add(pointer);
                if (!_signalLightsBySignal.ContainsKey(pointer)) _signalLightsBySignal[pointer] = SignalLightPointers(new Il2Cpp.TrafficLightsEU(pointer));
            }
            GC.KeepAlive(signals);
            _signalsGone.Clear();
            foreach (var pointer in _signalLightsBySignal.Keys) if (!_signalsSeen.Contains(pointer)) _signalsGone.Add(pointer);
            foreach (var pointer in _signalsGone) _signalLightsBySignal.Remove(pointer);
            _signalLights.Clear();
            foreach (var lights in _signalLightsBySignal.Values)
                foreach (var light in lights) if (light != IntPtr.Zero) _signalLights.Add(light);
        }

        static IntPtr[] SignalLightPointers(Il2Cpp.TrafficLightsEU signal)
        {
            var lights = new[] { signal.lightsource_red1, signal.lightsource_yellow1, signal.lightsource_green1,
                signal.lightsource_red2, signal.lightsource_yellow2, signal.lightsource_green2 };
            var pointers = new IntPtr[lights.Length];
            for (int i = 0; i < lights.Length; i++) pointers[i] = lights[i] != null ? lights[i].Pointer : IntPtr.Zero;
            return pointers;
        }

        // Luz colorida avulsa do mapa: cor pura, solta na raiz da cena, só Transform e Light (o mapa do CCS cria assim as
        // de semáforo, "New Game Object" vermelha e verde). Luz de veículo (freio, lanterna, seta) sempre tem pai.
        static bool IsLooseColoredLight(Light light)
        {
            if (light.transform.parent != null || light.GetComponents<Component>().Length > 2) return false;
            var c = light.color;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            return max > 0f && (max - min) / max > 0.8f;
        }

        static bool IsTrafficSignal(Light light) =>
            light.GetComponentInParent<Il2Cpp.MEPAI_TrafficLights>() != null || light.GetComponentInParent<Il2Cpp.MEPAI_TrafficLights2>() != null
            || light.GetComponentInParent<Il2Cpp.MEPAI_TrafficLightsV3_4fases>() != null || light.GetComponentInParent<Il2Cpp.SemaforosModMapa>() != null
            || light.GetComponentInParent<Il2Cpp.TrafficLightsEU>() != null || light.GetComponentInParent<Il2CppFCG.TrafficLight>() != null
            || light.GetComponentInParent<Il2CppFCG.TrafficLights2>() != null;

        void SortLamps(Vector3 eye)
        {
            _lamps.RemoveAll(e => e.Light == null);
            foreach (var e in _lamps) e.Distance = (e.Light.transform.position - eye).magnitude;
            _lamps.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        }

        void ApplyLamp(Entry e, bool shadow)
        {
            WriteColor(e, LampColor());
            WriteIntensity(e, _tuning.LampIntensity);
            WriteRange(e, _tuning.LampRange);
            var mode = shadow ? (_tier >= ModuleTier.Ultra ? LightShadows.Soft : LightShadows.Hard) : e.BaseShadows;
            WriteShadows(e, mode, shadow ? _tuning.LampShadowStrength : e.BaseStrength);
            e.Applied = true;
            e.AppliedShadow = shadow;
        }

        Color LampColor()
        {
            float kelvin = _tuning.LampKelvin;
            if (kelvin != _lampColorKelvin)
            {
                _lampColorKelvin = kelvin;
                _lampColor = KelvinToColor(kelvin);
            }
            return _lampColor;
        }

        // Cor de corpo negro em sRGB (aproximação de Tanner Helland), normalizada pelo canal maior. O
        // Mathf.CorrelatedColorTemperatureToRGB dava 5000 K = (1,00; 0,78; 0,62), mais quente que o sódio do jogo.
        internal static Color KelvinToColor(float kelvin)
        {
            float t = kelvin / 100f;
            float r = t <= 66f ? 255f : 329.698727f * Mathf.Pow(t - 60f, -0.1332047592f);
            float g = t <= 66f ? 99.4708025861f * Mathf.Log(t) - 161.1195681661f : 288.1221695283f * Mathf.Pow(t - 60f, -0.0755148492f);
            float b = t >= 66f ? 255f : t <= 19f ? 0f : 138.5177312231f * Mathf.Log(t - 10f) - 305.0447927307f;
            r = Mathf.Clamp(r, 0f, 255f); g = Mathf.Clamp(g, 0f, 255f); b = Mathf.Clamp(b, 0f, 255f);
            float max = Mathf.Max(r, Mathf.Max(g, b));
            return new Color(r / max, g / max, b / max, 1f);
        }

        void ApplyHeadlight(Entry e)
        {
            WriteIntensity(e, _tuning.HeadlightIntensity);
            WriteRange(e, _tuning.HeadlightRange);
            bool shadow = e.Kind == Kind.PlayerHeadlight && _tier >= ModuleTier.Medium;
            WriteShadows(e, shadow ? LightShadows.Soft : e.BaseShadows, shadow ? 0.92f : e.BaseStrength);
            if (shadow) WriteBias(e, 0.03f, 0.25f);
        }

        static void WriteColor(Entry e, Color color)
        {
            var light = e.Light;
            if (e.ColorWritten && light.color != e.WrittenColor) e.BaseColor = light.color;
            if (light.color != color) light.color = color;
            e.WrittenColor = color;
            e.ColorWritten = true;
        }

        static void WriteIntensity(Entry e, float scale)
        {
            var light = e.Light;
            // O ExtraInteraction atualiza a intensidade de ExtraLuz todo quadro (Base * factor): quando factor = 0,
            // preservamos a BaseIntensity positiva anterior e só repassamos 0 sem perder a referência.
            if (!float.IsNaN(e.WrittenIntensity) && !Mathf.Approximately(light.intensity, e.WrittenIntensity))
            {
                if (light.intensity > 0.0001f) e.BaseIntensity = light.intensity;
                else { e.WrittenIntensity = 0f; return; }
            }
            float value = e.BaseIntensity * scale;
            if (!Mathf.Approximately(light.intensity, value)) light.intensity = value;
            e.WrittenIntensity = value;
        }

        static void WriteRange(Entry e, float scale)
        {
            var light = e.Light;
            if (!float.IsNaN(e.WrittenRange) && light.range != e.WrittenRange) e.BaseRange = light.range;
            float value = e.BaseRange * scale;
            if (light.range != value) light.range = value;
            e.WrittenRange = value;
        }

        static void WriteShadows(Entry e, LightShadows shadows, float strength)
        {
            var light = e.Light;
            if (e.ShadowsWritten && light.shadows != e.WrittenShadows)
            {
                e.BaseShadows = light.shadows;
                e.BaseStrength = light.shadowStrength;
            }
            if (light.shadows != shadows) light.shadows = shadows;
            if (light.shadowStrength != strength) light.shadowStrength = strength;
            e.WrittenShadows = shadows;
            e.ShadowsWritten = true;
        }

        static void WriteBias(Entry e, float bias, float normalBias)
        {
            var light = e.Light;
            if (!e.BiasWritten)
            {
                e.BaseBias = light.shadowBias;
                e.BaseNormalBias = light.shadowNormalBias;
                e.BiasWritten = true;
            }
            if (!Mathf.Approximately(light.shadowBias, bias)) light.shadowBias = bias;
            if (!Mathf.Approximately(light.shadowNormalBias, normalBias)) light.shadowNormalBias = normalBias;
        }

        void RestoreAll()
        {
            foreach (var e in _lights.Values)
            {
                var light = e.Light;
                if (light == null) continue;
                if (e.ColorWritten && light.color == e.WrittenColor) light.color = e.BaseColor;
                if (!float.IsNaN(e.WrittenIntensity) && Mathf.Approximately(light.intensity, e.WrittenIntensity)) light.intensity = e.BaseIntensity;
                if (!float.IsNaN(e.WrittenRange) && Mathf.Approximately(light.range, e.WrittenRange)) light.range = e.BaseRange;
                if (e.ShadowsWritten && light.shadows == e.WrittenShadows)
                {
                    light.shadows = e.BaseShadows;
                    light.shadowStrength = e.BaseStrength;
                }
                if (e.BiasWritten)
                {
                    light.shadowBias = e.BaseBias;
                    light.shadowNormalBias = e.BaseNormalBias;
                }
            }
            _lights.Clear();
            _ignored.Clear();
            _signalLightsBySignal.Clear();
            _lampLights.Clear();
            _lamps.Clear();
            _shadowed.Clear();
            _lampRefresh.RefreshAll();
            _nextList = 0f;
        }

        public string Describe()
        {
            if (_tier == ModuleTier.Off) return "desligado";
            int lamps = 0, players = 0, traffic = 0, shadows = 0;
            foreach (var e in _lights.Values)
            {
                if (e.Light == null) continue;
                if (e.Kind == Kind.Lamp) lamps++; else if (e.Kind == Kind.PlayerHeadlight) players++; else traffic++;
                if (e.Light.isActiveAndEnabled && e.Light.shadows != LightShadows.None) shadows++;
            }
            return $"{_tier}: deferred {(_deferredApplied ? "próprio" : _noDeferredShader ? "falhou" : "Unity")}, sombras {QualitySettings.shadows} {QualitySettings.shadowResolution} {QualitySettings.shadowDistance:0}m, postes {lamps}, faróis do jogador {players}, tráfego/semáforos {traffic}, com sombra agora {shadows}";
        }
    }
}
