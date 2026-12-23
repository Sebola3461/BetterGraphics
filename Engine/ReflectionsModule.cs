using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Reflexos: único dono de Core.Effects.Reflections.
    //  - DeferredReflections próprio: projeção em caixa, compensação de energia GGX nos múltiplos espalhamentos,
    //    oclusão especular (Lagarde) e bloqueio do reflexo do céu embaixo de marquises/túneis pelo mapa de abrigo;
    //  - SkyReflection: sonda leve só do skybox (_BG_SkyCube) para vidros e fallback;
    //  - Sonda do entorno (Medium+): cubo HDR em tempo real com projeção em caixa em volta do ônibus;
    //  - Sonda do salão (Medium+): cubo interno quando a câmera está dentro do ônibus clássico, evitando que o painel
    //    e o piso reflitam o céu aberto;
    //  - Fase Extra: coopera com o BusReflection nativo do Extra (reduz resolução da sonda de entorno e equilibra
    //    _ExtraReflectionIntensity em túneis).
    internal sealed class ReflectionsModule : IGraphicsModule
    {
        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.Reflections };

        readonly ReflectionsTuning _tuning;
        readonly SkyReflection _sky = new();
        Shader _reflShader;
        bool _reflApplied, _noReflShader;

        GameObject _outerGo, _innerGo;
        ReflectionProbe _outerProbe, _innerProbe;
        int _outerRenderId = -1, _innerRenderId = -1;
        float _nextOuterRender, _nextInnerRender;
        Vector3 _lastOuterPos = Vector3.positiveInfinity;
        float _lastOuterTime = -100f;
        ModuleTier _tier;

        internal ReflectionsModule(Settings settings) => _tuning = new ReflectionsTuning(settings);

        public string Id => ModuleIds.Reflections;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            _tier = tier;
            NativeConflictPatches.SuppressEnviroReflections = true;
            ApplyDeferredShader();
        }

        public void Disable()
        {
            NativeConflictPatches.SuppressEnviroReflections = false;
            RestoreDeferredShader();
            _sky.Disable();
            ExtraBus.RestoreReflectionBalance();
            StopOuterProbe();
            if (_innerGo != null) _innerGo.SetActive(false);
            _outerRenderId = _innerRenderId = -1;
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & GameStateChange.Scene) != 0)
            {
                _outerRenderId = _innerRenderId = -1;
                _nextOuterRender = _nextInnerRender = 0f;
                _lastOuterPos = Vector3.positiveInfinity;
            }
            if ((change & (GameStateChange.Weather | GameStateChange.Hour | GameStateChange.Vehicle)) != 0)
            {
                _nextOuterRender = 0f;
                _nextInnerRender = 0f;
            }
        }

        public void Tick()
        {
            var camera = GameplayCamera.Current;
            if (camera == null)
            {
                _sky.Disable();
                if (_outerGo != null) _outerGo.SetActive(false);
                if (_innerGo != null) _innerGo.SetActive(false);
                return;
            }

            _sky.Frame(camera);
            SetDeferredGlobals();

            var sky = EnviroSun.Sky;
            bool interiorZone = sky != null && sky.interiorMode;
            ExtraBus.ApplyReflectionBalance(interiorZone);

            bool probes = _tier >= ModuleTier.Medium || PhotoDetail;
            if (probes || MirroredBus) UpdateOuterProbe(camera, interiorZone);
            else StopOuterProbe();
            if (probes) UpdateInnerProbe(camera, interiorZone);
            else if (_innerGo != null) _innerGo.SetActive(false);
        }

        void StopOuterProbe()
        {
            Shader.SetGlobalFloat(ProbeCutId, 0f);
            if (_outerGo != null) _outerGo.SetActive(false);
        }

        void ApplyDeferredShader()
        {
            if (_reflApplied || _noReflShader) return;
            if (_reflShader == null)
            {
                _reflShader = ShaderPackage.Load("DeferredReflections");
                if (_reflShader == null) { _noReflShader = true; return; }
            }
            GraphicsSettings.SetCustomShader(BuiltinShaderType.DeferredReflections, _reflShader);
            GraphicsSettings.SetShaderMode(BuiltinShaderType.DeferredReflections, BuiltinShaderMode.UseCustom);
            _reflApplied = true;
        }

        void RestoreDeferredShader()
        {
            if (!_reflApplied) return;
            GraphicsSettings.SetShaderMode(BuiltinShaderType.DeferredReflections, BuiltinShaderMode.UseBuiltin);
            _reflApplied = false;
        }

        static void SetDeferredGlobals()
        {
            // A sonda de céu (sem caixa) captura o skybox físico multiplicado por SkyBrightness (~4x): compensa parte
            // desse ganho no passe deferred para não deixar superfícies distantes ou foscas com véu brilhante.
            Shader.SetGlobalFloat("_BG_ReflSkyUndo", 0.35f);
            if (!RainModule.ShelterActive) Shader.SetGlobalVector("_BG_ReflShelterArea", Vector4.zero);
        }

        const int PhotoResolution = 1024;
        const float PhotoInterval = 0.5f;
        const float TunnelProbeCut = 0.75f;
        // O ClearCoat espelhado desfaz o corte: com ele, o reflexo cobriria a tinta de cinza-escuro.
        static readonly int ProbeCutId = Shader.PropertyToID("_BG_ReflProbeCut");

        // A lataria mexida no modo foto mostra o entorno de perto: pede a sonda mesmo no nível baixo, e com mais detalhe.
        internal bool PhotoDetail { get; set; }

        // Sem a sonda do nível baixo, a lataria espelhada mostraria céu onde devia haver rua.
        internal bool MirroredBus { get; set; }

        void UpdateOuterProbe(Camera camera, bool interiorZone)
        {
            if (_outerGo == null)
            {
                _outerGo = new GameObject("BetterGraphics_BusProbe") { hideFlags = HideFlags.DontSave };
                UnityEngine.Object.DontDestroyOnLoad(_outerGo);
                _outerProbe = _outerGo.AddComponent<ReflectionProbe>();
                _outerProbe.mode = ReflectionProbeMode.Realtime;
                _outerProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                _outerProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                _outerProbe.hdr = true;
                _outerProbe.boxProjection = true;
                _outerProbe.importance = 100;
                _outerProbe.size = new Vector3(80f, 40f, 80f);
                _outerProbe.blendDistance = 15f;
                _outerProbe.nearClipPlane = 0.3f;
                _outerProbe.farClipPlane = 350f;
                _outerProbe.shadowDistance = 0f;
                _outerProbe.clearFlags = ReflectionProbeClearFlags.Skybox;
            }

            // Com ônibus Extra ativo o Extra já renderiza uma sonda de 512 px; reduzimos esta para poupar CPU mantendo
            // reflexos de entorno no asfalto molhado e no tráfego.
            int res = ExtraBus.IsActive
                ? (_tier >= ModuleTier.High ? 128 : 64)
                : _tier switch { ModuleTier.Ultra => 512, ModuleTier.High => 256, _ => 128 };
            if (PhotoDetail) res = Math.Max(res, PhotoResolution);
            if (_outerProbe.resolution != res)
            {
                _outerProbe.resolution = res;
                _outerRenderId = -1;
                _nextOuterRender = 0f;
                _lastOuterPos = Vector3.positiveInfinity;
            }

            int mask = camera.cullingMask & ~(1 << 5);
            if (_outerProbe.cullingMask != mask) { _outerProbe.cullingMask = mask; _outerRenderId = -1; }
            _outerProbe.intensity = _tuning.ProbeIntensity * (interiorZone ? 1f - TunnelProbeCut : 1f);
            Shader.SetGlobalFloat(ProbeCutId, interiorZone ? TunnelProbeCut : 0f);
            if (!_outerGo.activeSelf) { _outerGo.SetActive(true); _outerRenderId = -1; _nextOuterRender = 0f; }

            var bus = Veiculo.Raiz;
            if (bus != null)
            {
                var b = VehicleBody.LocalBounds();
                _outerGo.transform.position = bus.TransformPoint(new Vector3(b.center.x, b.max.y + 1f, b.center.z));
            }
            else
            {
                _outerGo.transform.position = camera.transform.position + Vector3.up * 3f;
            }

            if (Time.unscaledTime < _nextOuterRender) return;
            if (_outerRenderId != -1 && !_outerProbe.IsFinishedRendering(_outerRenderId)) return;

            var pos = _outerGo.transform.position;
            // Na foto a hora e o clima mudam de uma vez, e a lataria mostraria o céu anterior.
            float stationaryInterval = PhotoDetail ? PhotoInterval : _tuning.StationaryInterval;
            if ((pos - _lastOuterPos).sqrMagnitude < 4f && Time.unscaledTime < _lastOuterTime + stationaryInterval) return;

            _lastOuterPos = pos;
            _lastOuterTime = Time.unscaledTime;
            // Refazer 1024 px num quadro só trava a câmera da foto. A primeira vez sai inteira, senão a lataria piscaria preta.
            _outerProbe.timeSlicingMode = PhotoDetail && _outerRenderId != -1 ? ReflectionProbeTimeSlicingMode.IndividualFaces : ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            _outerRenderId = _outerProbe.RenderProbe();
            float moveInterval = ExtraBus.IsActive ? Math.Max(_tuning.ProbeInterval, 0.8f) : _tuning.ProbeInterval;
            _nextOuterRender = Time.unscaledTime + moveInterval;
        }

        void UpdateInnerProbe(Camera camera, bool interiorZone)
        {
            var bus = Veiculo.Raiz;
            bool inside = _tuning.InteriorProbe && !ExtraBus.IsActive && bus != null && VehicleBody.Contains(camera.transform.position);
            if (!inside)
            {
                if (_innerGo != null && _innerGo.activeSelf) _innerGo.SetActive(false);
                return;
            }

            if (_innerGo == null)
            {
                _innerGo = new GameObject("BetterGraphics_SaloonProbe") { hideFlags = HideFlags.DontSave };
                UnityEngine.Object.DontDestroyOnLoad(_innerGo);
                _innerProbe = _innerGo.AddComponent<ReflectionProbe>();
                _innerProbe.mode = ReflectionProbeMode.Realtime;
                _innerProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                _innerProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                _innerProbe.hdr = true;
                _innerProbe.boxProjection = true;
                _innerProbe.importance = 101;
                _innerProbe.blendDistance = 0.12f;
                _innerProbe.nearClipPlane = 0.05f;
                _innerProbe.farClipPlane = 40f;
                _innerProbe.shadowDistance = 0f;
                _innerProbe.clearFlags = ReflectionProbeClearFlags.SolidColor;
                _innerProbe.backgroundColor = new Color(0.04f, 0.04f, 0.05f, 1f);
            }
            int innerRes = _tier >= ModuleTier.High ? 256 : 128;
            if (_innerProbe.resolution != innerRes) { _innerProbe.resolution = innerRes; _innerRenderId = -1; }
            if (!_innerGo.activeSelf) { _innerGo.SetActive(true); _innerRenderId = -1; _nextInnerRender = 0f; }
            if (_outerProbe != null && _innerProbe.cullingMask != _outerProbe.cullingMask)
                _innerProbe.cullingMask = _outerProbe.cullingMask;
            _innerProbe.intensity = _tuning.ProbeIntensity * (interiorZone ? 0.5f : 1f);

            var c = VehicleBody.LocalBounds();
            var min = new Vector3(c.min.x - 0.02f, c.min.y - 0.02f, c.min.z - 0.02f);
            var max = new Vector3(c.max.x + 0.02f, c.max.y + 0.10f, c.max.z + 0.02f);
            var wmin = Vector3.positiveInfinity;
            var wmax = Vector3.negativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                var p = bus.TransformPoint(new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z));
                wmin = Vector3.Min(wmin, p);
                wmax = Vector3.Max(wmax, p);
            }
            var local = bus.InverseTransformPoint(camera.transform.position);
            var origin = bus.TransformPoint(new Vector3(c.center.x, Mathf.Clamp(local.y, min.y + 0.3f, max.y - 0.3f), Mathf.Clamp(local.z, min.z + 0.5f, max.z - 0.5f)));
            _innerGo.transform.position = origin;
            var center = (wmin + wmax) * 0.5f;
            _innerProbe.center = center - origin;
            _innerProbe.size = wmax - wmin;

            if (Time.unscaledTime < _nextInnerRender) return;
            if (_innerRenderId != -1 && !_innerProbe.IsFinishedRendering(_innerRenderId)) return;
            _innerRenderId = _innerProbe.RenderProbe();
            _nextInnerRender = Time.unscaledTime + Math.Max(2f, _tuning.StationaryInterval);
        }

        public string Describe() => _tier == ModuleTier.Off
            ? "desligado"
            : $"{_tier}: deferred {(_reflApplied ? "próprio" : _noReflShader ? "falhou" : "Unity")}, céu {(_sky.Active ? "ok" : "-")}, sonda entorno {(_outerGo != null && _outerGo.activeSelf ? _outerProbe.resolution + "px" : "-")}, salão {(_innerGo != null && _innerGo.activeSelf ? "ativa" : "-")}{(ExtraBus.IsActive ? " (Extra)" : "")}";
    }
}
