using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using BetterGraphics.Core;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // Pós-processamento do mod, único dono do PostStack: volume PPv2 próprio com exposição automática compensada por
    // contexto (dia, noite, nublado, cabine), LUT 3D externa com a curva e a cor (ToneCurve), bloom contido e o
    // anti-aliasing do preset. Os efeitos do jogo que sujam a imagem (MotionBlur, Grain, ChromaticAberration,
    // Vignette, DoF) ficam desligados por override no volume e pelo GamePostSuppressor.
    // Níveis: Ultra = TAA e bloom completo; High = SMAA alto e bloom; Medium = SMAA médio e bloom rápido;
    // Low = FXAA rápido, sem bloom.
    internal sealed class PostModule : IGraphicsModule
    {
        const float RetargetIntervalS = 1f;
        const float LayerCheckIntervalS = 1f;
        const float RebakeStep = 0.05f;
        // O jogador troca de câmera a toda hora e o fator de cabine anda em 0,4 s: passo largo dá ~4 bakes por troca.
        const float CabinRebakeStep = 0.25f;
        const float ExposureEpsilonEv = 0.005f;

        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.PostStack };
        static readonly int ToneLutId = Shader.PropertyToID("_BG_ToneLut"), ToneExposureId = Shader.PropertyToID("_BG_ToneExposure"),
            ToneMeteringId = Shader.PropertyToID("_BG_ToneMetering");

        readonly ExposureContext _context = new();
        readonly GamePostSuppressor _suppressor = new();
        readonly PostTuning _tuning;
        readonly Settings _settings;

        ModuleTier _tier;
        Camera _camera;
        PostProcessLayer _layer, _addedLayer;
        LayerState _layerOriginal;
        PostVolume _volume;
        Texture3D _lut;
        Il2CppStructArray<Color> _pixels;
        Task<float[]> _pendingBake;
        float _bakedNight = -1f, _bakedGolden = -1f, _bakedOvercast = -1f, _bakedCabin = -1f, _appliedEv = float.NaN, _nextRetarget, _nextLayerCheck;
        int _appliedTuning = -1;
        bool _appliedInside, _warnedMissingLayer;
        float _meteredGolden = -1f;
        bool _instantExposure;
        PhotoLook _photo;
        int _bakedPhotoColor, _appliedPhotoEffects;

        internal PostModule(Settings settings)
        {
            _settings = settings;
            GamePostSuppressor.UseSettings(settings);
            _tuning = new PostTuning(settings);
        }

        // Ligado pelo modo foto enquanto o tempo do jogo está congelado.
        internal bool InstantExposure
        {
            set
            {
                _instantExposure = value;
                _volume?.SetInstantAdaptation(value);
            }
        }

        // Imagem do modo foto por cima do perfil do jogador; null fora da foto.
        internal PhotoLook Photo
        {
            set
            {
                _photo = value;
                _appliedTuning = -1;
            }
        }

        internal void SetFocus(float distance) => _volume?.SetFocus(distance);

        // Prepara o pós para uma imagem maior que a janela, desenhada num quadro só. O grão é medido em pixels e sumiria nela; o
        // TAA precisa de vários quadros do mesmo tamanho e a deixaria serrilhada.
        internal void SetImageScale(int scale)
        {
            if (_layer == null || _volume == null) return;
            _volume.SetGrainScale(scale);
            if (scale > 1 && _layer.antialiasingMode == PostProcessLayer.Antialiasing.TemporalAntialiasing) UseMorphologicalAntialiasing(SubpixelMorphologicalAntialiasing.Quality.High);
            else ApplyAntialiasing();
        }

        internal bool Enabled => _tier != ModuleTier.Off;

        public string Id => ModuleIds.Post;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            _tier = tier;
            _appliedTuning = -1;
            NativeConflictPatches.SuppressPost = true;
            GamePostSuppressor.EnforceNoGameVisualEffects();
            Retarget();
        }

        // Nível Off antes do Release: é ele que diz ao Release que o mod está saindo (sem religar a supressão) e que o
        // jogo pode reaplicar os efeitos dele.
        public void Disable()
        {
            _tier = ModuleTier.Off;
            Release();
            NativeConflictPatches.SuppressPost = false;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & (GameStateChange.Scene | GameStateChange.Phase)) != 0)
                GamePostSuppressor.EnforceNoGameVisualEffects();
            if ((change & (GameStateChange.Camera | GameStateChange.Scene | GameStateChange.Phase)) != 0) Retarget();
        }

        public void Tick()
        {
            if (_layer == null || Sdk.Fase != Fase.Dirigindo)
            {
                if (Time.unscaledTime < _nextRetarget) return;
                _nextRetarget = Time.unscaledTime + RetargetIntervalS;
                GamePostSuppressor.EnforceNoGameVisualEffects();
                Retarget();
                return;
            }
            UpdateExposure();
            if (_photo != null && _photo.EffectsVersion != _appliedPhotoEffects) ApplyPhotoEffects();
            if (_appliedTuning != _settings.TuningVersion) Configure();
            else if (_pendingBake != null) { if (_pendingBake.IsCompleted) FinishBake(); }
            else if (Math.Abs(_context.Night - _bakedNight) >= RebakeStep || Math.Abs(_context.Golden - _bakedGolden) >= RebakeStep || Math.Abs(EffectiveOvercast - _bakedOvercast) >= RebakeStep
                || CabinNeedsRebake || (_photo != null && _photo.ColorVersion != _bakedPhotoColor)) StartBake();
            _suppressor.Maintain(_camera);
            KeepLayer();
        }

        void Retarget()
        {
            var camera = GameplayCamera.Current;
            if (camera == _camera && _layer != null) return;
            Release();
            if (camera == null) return;
            var layer = camera.GetComponent<PostProcessLayer>();
            bool added = false;
            if (layer == null)
            {
                var res = FindPostProcessResources();
                if (res == null)
                {
                    if (!_warnedMissingLayer)
                    {
                        _warnedMissingLayer = true;
                        ModLog.Warn($"Câmera {camera.name} sem PostProcessLayer e sem PostProcessResources: pós do mod desligado");
                    }
                    return;
                }
                layer = camera.gameObject.AddComponent<PostProcessLayer>();
                layer.Init(res);
                layer.volumeTrigger = camera.transform;
                layer.volumeLayer = 1;
                layer.stopNaNPropagation = true;
                _addedLayer = layer;
                added = true;
            }
            _warnedMissingLayer = false;
            _camera = camera;
            _layer = layer;
            _layerOriginal = LayerState.Read(layer);
            _volume ??= PostVolume.Create();
            _volume.Attach(layer);
            _suppressor.Begin(_volume.Volume);
            _appliedTuning = -1;
            _appliedEv = float.NaN;
            ModLog.Info(added
                ? $"Pós: câmera {camera.name} sem PPv2 nativo; PostProcessLayer adicionado pelo mod"
                : $"Pós: câmera {camera.name} (PPv2 original {(_layerOriginal.Enabled ? "ligado" : "desligado")}, AA {_layerOriginal.Antialiasing})");
        }

        void Release()
        {
            _suppressor.RestoreAll();
            if (_tier != ModuleTier.Off) NativeConflictPatches.SuppressPost = true;
            _volume?.Detach();
            if (_addedLayer != null)
            {
                UnityEngine.Object.Destroy(_addedLayer);
                _addedLayer = null;
            }
            else if (_layer != null)
            {
                _layerOriginal.Restore(_layer);
            }
            _layer = null;
            _camera = null;
            Shader.SetGlobalVector(ToneExposureId, Vector4.zero);
            // Troca de câmera com o mod ligado também passa por aqui: só devolve os efeitos do jogo ao desligar.
            if (_tier == ModuleTier.Off) GamePostSuppressor.RestoreGameEffects();
        }

        static PostProcessResources FindPostProcessResources()
        {
            foreach (var r in Resources.FindObjectsOfTypeAll<PostProcessResources>())
                if (r != null && r.shaders != null && r.shaders.uber != null) return r;
            var loaded = Resources.Load<PostProcessResources>("PostProcessResources");
            if (loaded != null && loaded.shaders != null && loaded.shaders.uber != null) return loaded;

            var uber = Shader.Find("Hidden/PostProcessing/Uber");
            var copy = Shader.Find("Hidden/PostProcessing/Copy");
            if (uber == null || copy == null) return null;

            var res = ScriptableObject.CreateInstance<PostProcessResources>();
            res.hideFlags = HideFlags.DontUnloadUnusedAsset;
            res.shaders = new PostProcessResources.Shaders
            {
                bloom = Shader.Find("Hidden/PostProcessing/Bloom"),
                copy = copy,
                copyStd = Shader.Find("Hidden/PostProcessing/CopyStd"),
                copyStdFromTexArray = Shader.Find("Hidden/PostProcessing/CopyStdFromTexArray"),
                copyStdFromDoubleWide = Shader.Find("Hidden/PostProcessing/CopyStdFromDoubleWide"),
                discardAlpha = Shader.Find("Hidden/PostProcessing/DiscardAlpha"),
                depthOfField = Shader.Find("Hidden/PostProcessing/DepthOfField"),
                finalPass = Shader.Find("Hidden/PostProcessing/FinalPass"),
                grainBaker = Shader.Find("Hidden/PostProcessing/GrainBaker"),
                motionBlur = Shader.Find("Hidden/PostProcessing/MotionBlur"),
                temporalAntialiasing = Shader.Find("Hidden/PostProcessing/TemporalAntialiasing"),
                subpixelMorphologicalAntialiasing = Shader.Find("Hidden/PostProcessing/SubpixelMorphologicalAntialiasing"),
                texture2dLerp = Shader.Find("Hidden/PostProcessing/Texture2DLerp"),
                uber = uber,
                lut2DBaker = Shader.Find("Hidden/PostProcessing/Lut2DBaker"),
                lightMeter = Shader.Find("Hidden/PostProcessing/Debug/LightMeter"),
                gammaHistogram = Shader.Find("Hidden/PostProcessing/Debug/Histogram"),
                waveform = Shader.Find("Hidden/PostProcessing/Debug/Waveform"),
                vectorscope = Shader.Find("Hidden/PostProcessing/Debug/Vectorscope"),
                debugOverlays = Shader.Find("Hidden/PostProcessing/Debug/Overlays"),
                deferredFog = Shader.Find("Hidden/PostProcessing/DeferredFog"),
                scalableAO = Shader.Find("Hidden/PostProcessing/ScalableAO"),
                multiScaleAO = Shader.Find("Hidden/PostProcessing/MultiScaleAO"),
                screenSpaceReflections = Shader.Find("Hidden/PostProcessing/ScreenSpaceReflections"),
            };

            var computes = new PostProcessResources.ComputeShaders();
            foreach (var cs in Resources.FindObjectsOfTypeAll<ComputeShader>())
            {
                if (cs == null) continue;
                switch (cs.name)
                {
                    case "AutoExposure": computes.autoExposure = cs; break;
                    case "ExposureHistogram": computes.exposureHistogram = cs; break;
                    case "Lut3DBaker": computes.lut3DBaker = cs; break;
                    case "Texture3DLerp": computes.texture3dLerp = cs; break;
                    case "MultiScaleAODownsample1": computes.multiScaleAODownsample1 = cs; break;
                    case "MultiScaleAODownsample2": computes.multiScaleAODownsample2 = cs; break;
                    case "MultiScaleAORender": computes.multiScaleAORender = cs; break;
                    case "MultiScaleAOUpsample": computes.multiScaleAOUpsample = cs; break;
                    case "GaussianDownsample": computes.gaussianDownsample = cs; break;
                }
            }
            res.computeShaders = computes;

            var smaa = new PostProcessResources.SMAALuts();
            var bn64 = new List<Texture2D>();
            var bn256 = new List<Texture2D>();
            foreach (var tex in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (tex == null) continue;
                if (tex.name == "AreaTex") smaa.area = tex;
                else if (tex.name == "SearchTex") smaa.search = tex;
                else if (tex.name.StartsWith("LDR_LLL1_", StringComparison.Ordinal))
                {
                    if (tex.width == 64) bn64.Add(tex);
                    else if (tex.width == 256) bn256.Add(tex);
                }
            }
            res.smaaLuts = smaa;
            if (bn64.Count > 0) res.blueNoise64 = bn64.ToArray();
            if (bn256.Count > 0) res.blueNoise256 = bn256.ToArray();
            return res;
        }

        void Configure()
        {
            _appliedTuning = _settings.TuningVersion;
            _volume.Configure(_tier, _tuning);
            _volume.SetInstantAdaptation(_instantExposure);
            ApplyPhotoEffects();
            _volume.SetMetering(_appliedInside, Math.Max(0f, _meteredGolden), _tuning);
            ApplyAntialiasing();
            // Na troca de ajuste o bake é síncrono: um quadro mais lento, mas a LUT nunca fica vazia nem velha.
            _pendingBake = null;
            var (grade, photo) = NextGrade();
            UploadLut(photo.Finish(ToneCurve.Bake(grade)));
        }

        void ApplyPhotoEffects()
        {
            _appliedPhotoEffects = _photo?.EffectsVersion ?? 0;
            _volume.SetPhotoEffects(_photo, _tier, _tuning);
        }

        // Exposição para o que é revelado fora do pós (MirrorDevelop): o espelho mostra a rua, então a compensação da cabine
        // fica de fora.
        void PublishStreetExposure()
        {
            Shader.SetGlobalVector(ToneExposureId, new Vector4(Mathf.Pow(2f, _context.StreetEv), Mathf.Pow(2f, _tuning.MinEv), Mathf.Pow(2f, _tuning.MaxEv), 1f));
            Shader.SetGlobalVector(ToneMeteringId, _volume.StreetMetering / 100f);
        }

        void UpdateExposure()
        {
            bool inside = VehicleBody.Contains(_camera.transform.position);
            float ev = _context.Update(Tempo.HoraDecimal, EnviroSun.ElevationDegrees(), Clima.Chovendo, Clima.Nome, inside, _tuning.Offsets(), SceneClock.RealStep) + (_photo?.Exposure ?? 0f);
            if (float.IsNaN(_appliedEv) || Math.Abs(ev - _appliedEv) > ExposureEpsilonEv)
            {
                _appliedEv = ev;
                _volume.SetPostExposure(ev);
            }
            PublishStreetExposure();
            if (inside == _appliedInside && Math.Abs(_context.Golden - _meteredGolden) < RebakeStep) return;
            _appliedInside = inside;
            _meteredGolden = _context.Golden;
            _volume.SetMetering(inside, _meteredGolden, _tuning);
        }

        // Passo largo no caminho, e sempre um bake ao chegar dentro ou fora, para a LUT não parar num meio-termo.
        bool CabinNeedsRebake
        {
            get
            {
                float delta = Math.Abs(_context.Cabin - _bakedCabin);
                bool settled = _context.Cabin < 0.01f || _context.Cabin > 0.99f;
                return delta >= CabinRebakeStep || (settled && delta > 0.01f);
            }
        }

        // Céu fechado tira cor só de dia: à noite a saturação já é a da noite, e mudar de clima não refaz a LUT.
        float EffectiveOvercast => _context.Overcast * (1f - _context.Night);

        (GradeSettings Grade, PhotoColor Photo) NextGrade()
        {
            _bakedNight = _context.Night;
            _bakedOvercast = EffectiveOvercast;
            var grade = GradeSettings.Lerp(_tuning.DayGrade(), _tuning.NightGrade(), _bakedNight);
            grade.Saturation += _tuning.OvercastSaturation * _bakedOvercast;
            // Sol baixo: luz quente e cor viva. É o que segura o dourado do fim de tarde, que o céu do jogo já tem.
            _bakedGolden = _context.Golden;
            grade.Temperature += _tuning.GoldenTemperature * _bakedGolden;
            grade.Saturation += _tuning.GoldenSaturation * _bakedGolden;
            grade.Tint += _tuning.GoldenTint * _bakedGolden;
            _bakedCabin = _context.Cabin;
            float cabinContrast = Math.Max(grade.Contrast * 0.85f, _tuning.CabinContrast);
            grade.Contrast += (cabinContrast - grade.Contrast) * _bakedCabin;
            // À noite a rua quer pretos fundos (pé alto) e o interior quer o painel e o salão legíveis: a cabine tem o seu pé.
            float cabinToe = _tuning.DayToe + (_tuning.CabinNightToe - _tuning.DayToe) * _bakedNight;
            grade.Toe += (cabinToe - grade.Toe) * _bakedCabin;
            // Mantém grande parte do tom frio das sombras externas vistas pelas janelas para não destoar da câmera F1.
            grade.ShadowCool *= 1f - 0.35f * _bakedCabin;
            _bakedPhotoColor = _photo?.ColorVersion ?? 0;
            var photo = _photo?.Color ?? default;
            return (photo.ApplyTo(grade), photo);
        }

        // O bake (~6 ms) roda numa thread de trabalho durante as transições de hora e de clima; a thread principal só
        // copia o resultado para a textura quando ele fica pronto.
        void StartBake()
        {
            var (grade, photo) = NextGrade();
            _pendingBake = Task.Run(() => photo.Finish(ToneCurve.Bake(grade)));
        }

        void FinishBake()
        {
            var bake = _pendingBake;
            _pendingBake = null;
            if (bake.IsCompletedSuccessfully) UploadLut(bake.Result);
            else ModLog.Warn("LUT: o bake falhou, mantida a anterior: " + bake.Exception?.GetBaseException().Message);
        }

        // O array IL2CPP é reaproveitado e preenchido por cópia direta: os floats RGBA do bake têm o layout de Color.
        void UploadLut(float[] data)
        {
            _lut ??= CreateLut();
            _pixels ??= new Il2CppStructArray<Color>(data.Length / 4);
            // Os elementos começam depois do cabeçalho do Il2CppArray (classe, monitor, limites, tamanho); o acessor
            // ArrayStartPointer do Il2CppInterop é protegido.
            Marshal.Copy(data, 0, _pixels.Pointer + 4 * IntPtr.Size, data.Length);
            _lut.SetPixels(_pixels);
            _lut.Apply(false);
            _volume.SetLut(_lut);
            Shader.SetGlobalTexture(ToneLutId, _lut);
        }

        static Texture3D CreateLut()
        {
            int size = ToneCurve.LutSize;
            var lut = new Texture3D(size, size, size, TextureFormat.RGBAHalf, false)
            {
                name = "BetterGraphics_Lut",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            // O PPv2 guarda só o ponteiro (PostParameters.Set): a trava impede o coletor do IL2CPP de liberar a textura.
            IL2CPP.il2cpp_gchandle_new(lut.Pointer, false);
            return lut;
        }

        void ApplyAntialiasing()
        {
            switch (_tier)
            {
                case ModuleTier.Ultra:
                    _layer.antialiasingMode = PostProcessLayer.Antialiasing.TemporalAntialiasing;
                    break;
                case ModuleTier.High:
                case ModuleTier.Medium:
                    UseMorphologicalAntialiasing(_tier == ModuleTier.High ? SubpixelMorphologicalAntialiasing.Quality.High : SubpixelMorphologicalAntialiasing.Quality.Medium);
                    break;
                default:
                    _layer.antialiasingMode = PostProcessLayer.Antialiasing.FastApproximateAntialiasing;
                    _layer.fastApproximateAntialiasing.fastMode = true;
                    break;
            }
        }

        void UseMorphologicalAntialiasing(SubpixelMorphologicalAntialiasing.Quality quality)
        {
            _layer.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
            _layer.subpixelMorphologicalAntialiasing.quality = quality;
        }

        // O jogo desliga o PostProcessLayer pela opção de pós do menu; sem ele nada do volume do mod roda e o HDR sai
        // cortado em 1.
        void KeepLayer()
        {
            if (Time.unscaledTime < _nextLayerCheck) return;
            _nextLayerCheck = Time.unscaledTime + LayerCheckIntervalS;
            if (!_layer.enabled) _layer.enabled = true;
            if (_layer.breakBeforeColorGrading) _layer.breakBeforeColorGrading = false;
            _volume.KeepActive(_layer);
        }

        public string Describe() => _layer == null
            ? "sem câmera"
            : FormattableString.Invariant($"{_camera.name}: AA {_layer.antialiasingMode}, EV {_appliedEv:0.00} (noite {_context.Night:0.00}, dourado {_context.Golden:0.00}, sol {EnviroSun.ElevationDegrees():0.0}°, nublado {_context.Overcast:0.00}, cabine {_context.Cabin:0.00}), LUT na noite {_bakedNight:0.00} e nublado {_bakedOvercast:0.00}, efeitos do jogo desligados {_suppressor.DisabledCount}");
    }
}
