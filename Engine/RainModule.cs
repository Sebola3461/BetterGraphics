using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Chuva e umidade em toda a cena (shaders Molhado, Altura, RainFall e RainSplash):
    //  - Molhado: escurece materiais porosos, forma poças e ondulações de gotas no G-buffer antes dos reflexos;
    //  - Altura: mapa de abrigo visto de cima (túnel, marquise, viaduto, interior do ônibus não molham), também
    //    compartilhado com DeferredReflections (_BG_ReflShelter);
    //  - RainFall + RainSplash (Medium+): chuva na GPU iluminada pelos postes e faróis próximos, com oclusão pelo
    //    mapa de abrigo e pela carroceria do ônibus (funciona em ônibus clássicos e da Fase Extra).
    internal sealed class RainModule : IGraphicsModule
    {
        const float ShelterSideM = 160f;
        const int MaxNear = 65536, MaxFar = 32768;
        static readonly Vector3 NearBox = new(30f, 30f, 30f), FarBox = new(90f, 90f, 90f);
        const int SplashCells = 48, SplashParts = 6, Splashes = SplashCells * SplashCells * SplashParts;
        const float SplashCell = 0.5f;
        const int LightCount = 8;
        // Fração da densidade na camada de longe: a câmera de fora, a 10-15 m do ônibus, vê quase só esta camada.
        const float FarShare = 0.25f;

        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.Wetness, Core.Effects.RainFall };
        static readonly int G0 = Shader.PropertyToID("_BG_G0");
        static readonly int G1 = Shader.PropertyToID("_BG_G1");
        static readonly int G2 = Shader.PropertyToID("_BG_G2");
        static readonly int L = Shader.PropertyToID("_BG_L");

        internal static bool ShelterActive { get; private set; }

        readonly RainTuning _tuning;
        readonly WindshieldRain _windshield = new();
        readonly WeatherFade _rainFade = WeatherFade.ForRain();
        readonly RendererScan _shelterScan;
        readonly HashSet<IntPtr> _seenShelter = new();
        readonly List<ShelterCandidate> _candidates = new();
        bool _candidatesDirty;

        Material _wetMat, _heightMat, _rainMat, _splashMat;
        Mesh _screen, _rainMesh, _splashMesh;
        CommandBuffer _wetBuffer, _heightBuffer;
        Camera _wetCamera;
        Camera.CameraCallback _wetPreRender;
        RenderTexture _shelterMap;
        Vector2 _shelterCenter;
        bool _shelterReady, _noWetShader, _noRainShader, _hasPrevCam, _nativeHidden;
        float _nextShelterDraw, _nextNativeScan, _nextLightScan, _nextLightPick, _wetFallback;
        int _shelterResolution = 1024;
        Vector3 _prevCam, _camVel;
        ModuleTier _tier;

        readonly List<ParticleSystemRenderer> _nativeRain = new();
        // Partículas já examinadas, chuva ou não, para a varredura não reler nome e material de todas as do mapa. Zerado a
        // cada NativeExaminedResetScans varreduras: pega a partícula que só recebe o material de chuva depois de criada e
        // descarta as que sumiram. Par gerenciado + nativo pelo mesmo motivo das luzes ignoradas no LightingModule.
        readonly HashSet<(IntPtr Managed, IntPtr Native)> _nativeExamined = new();
        const int NativeExaminedResetScans = 6;
        int _nativeScans;
        readonly Vector4[] _lightPos = new Vector4[LightCount], _lightCol = new Vector4[LightCount], _lightDir = new Vector4[LightCount];
        // Luz pontual ou spot do mapa com os wrappers guardados: a escolha das mais próximas roda 5 vezes por segundo e
        // cada gameObject ou transform pedido ao Il2Cpp criaria um wrapper novo.
        sealed class RainLight
        {
            internal Light Light;
            internal GameObject Go;
            internal Transform Transform;
        }

        readonly List<RainLight> _allLights = new();
        readonly Dictionary<IntPtr, RainLight> _rainLightsByPointer = new();
        readonly HashSet<(IntPtr Managed, IntPtr Native)> _rainLightsIgnored = new();
        readonly HashSet<IntPtr> _scanSeen = new();
        readonly List<IntPtr> _scanGone = new();
        readonly List<IntPtr> _scan = new();
        readonly RainLight[] _pickedLights = new RainLight[LightCount];

        struct ShelterCandidate { public Renderer Renderer; public float X0, X1, Z0, Z1; public int SubMeshes; }

        internal sealed class RainTuning
        {
            readonly MelonLoader.MelonPreferences_Entry<float> _wetness, _rainIntensity, _density, _terminalVel, _stretch, _windshieldDrops, _bodyDrops, _dropVisibility;

            internal RainTuning(Settings s)
            {
                _wetness = s.Tune("RainGlobalWetness", 1f, "Umidade no chão", "Força das poças e do escurecimento molhado", 0f, 1f, 0.05f);
                _rainIntensity = s.Tune("RainIntensity", 1f, "Força da chuva", "Multiplica a densidade e os respingos da chuva", 0f, 2f, 0.05f);
                _density = s.Tune("RainParticleDensity", 220f, "Densidade da chuva (gotas/1000m³)", "Quantidade de gotas na GPU ao redor da câmera", 10f, 500f, 10f);
                _terminalVel = s.Tune("RainTerminalVelocity", 9f, "Velocidade das gotas (m/s)", "Velocidade vertical de queda da chuva", 3f, 20f, 0.5f);
                _stretch = s.Tune("RainMotionBlurStretch", 1.6f, "Rastro das gotas", "Comprimento do risco da chuva em movimento", 0.2f, 4f, 0.1f);
                _dropVisibility = s.Tune("RainDropVisibility", 1f, "Visibilidade das gotas", "Multiplica a opacidade dos riscos de chuva", 0.2f, 3f, 0.05f);
                _windshieldDrops = s.Tune("RainWindshieldDrops", 1f, "Gotas no para-brisa", "Simula gotas escorrendo no para-brisa e janelas (0 desliga)", 0f, 1f, 1f);
                _bodyDrops = s.Tune("RainBodyDrops", 1f, "Água na lataria", "Gotas e filetes de água escorrendo na pintura do ônibus (0 desliga)", 0f, 1f, 1f);
            }

            internal float Wetness => Math.Clamp(_wetness.Value, 0f, 1f);
            internal float RainIntensity => Math.Clamp(_rainIntensity.Value, 0f, 2f);
            internal float Density => Math.Clamp(_density.Value, 10f, 500f);
            internal float TerminalVelocity => Math.Clamp(_terminalVel.Value, 3f, 20f);
            internal float Stretch => Math.Clamp(_stretch.Value, 0.2f, 4f);
            internal float DropVisibility => Math.Clamp(_dropVisibility.Value, 0.2f, 3f);
            internal bool WindshieldDrops => _windshieldDrops.Value >= 0.5f;
            internal bool BodyDrops => _bodyDrops.Value >= 0.5f;
        }

        internal RainModule(Settings settings)
        {
            _tuning = new RainTuning(settings);
            _shelterScan = new RendererScan(VisitShelter);
        }

        public string Id => ModuleIds.Rain;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            _tier = tier;
            _shelterResolution = tier >= ModuleTier.High ? 1024 : 512;
        }

        public void Disable()
        {
            RemoveWetBuffer();
            HideNativeRain(false);
            _windshield.Disable();
            ClearBodyCoatGlobals();
            ShelterActive = false;
            _shelterReady = false;
            _wetFallback = 0f;
            _rainFade.Reset();
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & GameStateChange.Weather) != 0) _windshield.TriggerRescan();
            if ((change & GameStateChange.Scene) == 0) return;
            RemoveWetBuffer();
            HideNativeRain(false);
            _windshield.OnSceneChanged();
            ClearBodyCoatGlobals();
            _nativeRain.Clear();
            _nativeExamined.Clear();
            _candidates.Clear();
            _seenShelter.Clear();
            _shelterScan.Reset();
            ShelterActive = false;
            _shelterReady = false;
            _hasPrevCam = false;
            _wetFallback = 0f;
            _rainFade.Reset();
            _nextShelterDraw = 0f;
            _allLights.Clear();
            _rainLightsByPointer.Clear();
            _rainLightsIgnored.Clear();
        }

        public void Tick()
        {
            var camera = GameplayCamera.Current;
            if (camera == null)
            {
                RemoveWetBuffer();
                HideNativeRain(false);
                _windshield.Disable();
                ClearBodyCoatGlobals();
                return;
            }

            float rawRain = _rainFade.Update(RainIntensity(), SceneClock.GameStep);
            float effectiveRain = Mathf.Clamp01(rawRain * _tuning.RainIntensity);
            float wetness = CurrentWetness(rawRain);
            bool needWet = wetness >= 0.01f && _tuning.Wetness > 0.01f;
            bool needRain = _tier >= ModuleTier.Medium && effectiveRain >= 0.01f;
            bool needWindshield = _tier >= ModuleTier.Medium && _tuning.WindshieldDrops;

            if (!needWet && !needRain)
            {
                RemoveWetBuffer();
                HideNativeRain(VehicleBody.Contains(camera.transform.position));
                ShelterActive = false;
                if (needWindshield) _windshield.Tick(camera, 0f);
                else _windshield.Disable();
                UpdateBodyCoatGlobals(0f, 0f);
                return;
            }

            UpdateShelter(camera);
            if (needWet) UpdateWetness(camera, wetness, effectiveRain);
            else RemoveWetBuffer();

            bool rainDrawn = needRain && DrawGpuRain(camera, rawRain);
            if (needWindshield) _windshield.Tick(camera, effectiveRain);
            else _windshield.Disable();
            UpdateBodyCoatGlobals(_tuning.BodyDrops ? wetness * _tuning.Wetness : 0f, _tuning.BodyDrops ? effectiveRain : 0f);
            HideNativeRain(rainDrawn || VehicleBody.Contains(camera.transform.position));
        }

        float CurrentWetness(float rain)
        {
            float env = Clima.Molhado;
            var sky = EnviroSun.Sky;
            if (sky != null)
            {
                try { env = Mathf.Max(env, sky.Weather.curWetness); } catch { }
            }
            float dt = SceneClock.Snapping ? SceneClock.GameStep : Mathf.Clamp(Time.deltaTime, 0f, 0.1f);
            float targetFallback = rain > 0.05f ? Mathf.Clamp01(rain * 0.85f + 0.15f) : 0f;
            float rate = targetFallback > _wetFallback ? 0.18f : 0.04f;
            _wetFallback = Mathf.MoveTowards(_wetFallback, targetFallback, dt * rate);
            return Mathf.Clamp01(Mathf.Max(env, _wetFallback));
        }

        static float RainIntensity()
        {
            if (PhotoSky.Rain.HasValue) return PhotoSky.Rain.Value;
            float env = 0f;
            var sky = EnviroSun.Sky;
            if (sky != null)
            {
                try
                {
                    var preset = sky.Weather.currentActiveWeatherPreset;
                    if (preset != null) env = Mathf.Clamp01(preset.wetnessLevel);
                }
                catch { }
            }
            float sdk = Clima.Chuva switch
            {
                Chuva.Pesada => 1f,
                Chuva.Media => 0.65f,
                Chuva.Leve => 0.35f,
                _ => Clima.Chovendo ? 0.55f : 0f,
            };
            float native = 0f;
            try
            {
                if (Il2Cpp.MepMobileControls.TahChovendo)
                    native = Il2Cpp.MepMobileControls.usarChuvaPesada ? 1f : 0.6f;
            }
            catch { }
            return Mathf.Max(env, Mathf.Max(sdk, native));
        }

        void UpdateBodyCoatGlobals(float wetness, float rain)
        {
            Shader.SetGlobalFloat("_BG_CoatWetness", Mathf.Clamp01(wetness));
            Shader.SetGlobalFloat("_BG_CoatRain", Mathf.Clamp01(rain));
            var bus = Veiculo.Raiz;
            if (bus != null)
            {
                Shader.SetGlobalFloat("_BG_CoatHasBus", 1f);
                Shader.SetGlobalMatrix("_BG_WorldToBus", bus.worldToLocalMatrix);
                Shader.SetGlobalFloat("_BG_CoatSpeed", _windshield.Speed);
            }
            else
            {
                Shader.SetGlobalFloat("_BG_CoatHasBus", 0f);
                Shader.SetGlobalFloat("_BG_CoatSpeed", 0f);
            }
        }

        static void ClearBodyCoatGlobals()
        {
            Shader.SetGlobalFloat("_BG_CoatWetness", 0f);
            Shader.SetGlobalFloat("_BG_CoatRain", 0f);
            Shader.SetGlobalFloat("_BG_CoatHasBus", 0f);
            Shader.SetGlobalFloat("_BG_CoatSpeed", 0f);
        }

        // ---- Molhado (G-buffer) ----

        void UpdateWetness(Camera camera, float wetness, float rain)
        {
            if (_noWetShader) return;
            if (_wetMat == null)
            {
                var shader = ShaderPackage.Load("Molhado");
                if (shader == null) { _noWetShader = true; return; }
                _wetMat = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            }

            AttachWetBuffer(camera);
            if (_wetBuffer == null) return;

            UpdateWetView(camera);
            _wetMat.SetFloat("_BG_Umidade", Mathf.Sqrt(wetness * _tuning.Wetness));
            _wetMat.SetFloat("_BG_Chuva", rain);
            _wetMat.SetFloat("_BG_Debug", 0f);

            var area = CurrentShelterArea;
            _wetMat.SetVector("_BG_AlturaArea", area);
            if (_shelterReady && _shelterMap != null) _wetMat.SetTexture("_BG_Altura", _shelterMap);
        }

        // Câmera e ônibus como serão desenhados: o módulo roda antes de a câmera do jogo andar no quadro, então isto se
        // repete no pré-render.
        void UpdateWetView(Camera camera)
        {
            var vp = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            _wetMat.SetMatrix("_BG_InvVP", vp.inverse);
            bool hasBus = InteriorModule.TryGetSaloonGrade(out var grade);
            _wetMat.SetFloat("_BG_TemOnibus", hasBus ? 1f : 0f);
            if (hasBus) _wetMat.SetMatrix("_BG_OnibusGrade", grade);
        }

        void OnWetPreRender(Camera camera)
        {
            if (camera == _wetCamera && _wetBuffer != null && _wetMat != null) UpdateWetView(camera);
        }

        void AttachWetBuffer(Camera camera)
        {
            if (camera == _wetCamera && _wetBuffer != null) return;
            RemoveWetBuffer();
            if (camera == null || camera.actualRenderingPath != RenderingPath.DeferredShading) return;
            _screen ??= FullScreenTriangle();
            _wetBuffer = new CommandBuffer { name = "BetterGraphics Molhado" };
            _wetBuffer.GetTemporaryRT(G0, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            _wetBuffer.GetTemporaryRT(G1, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            _wetBuffer.GetTemporaryRT(G2, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGB2101010, RenderTextureReadWrite.Linear);
            _wetBuffer.GetTemporaryRT(L, -1, -1, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            _wetBuffer.Blit(BuiltinRenderTextureType.GBuffer0, G0);
            _wetBuffer.Blit(BuiltinRenderTextureType.GBuffer1, G1);
            _wetBuffer.Blit(BuiltinRenderTextureType.GBuffer2, G2);
            _wetBuffer.Blit(BuiltinRenderTextureType.CameraTarget, L);
            RenderTargetIdentifier[] targets = { BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.GBuffer1, BuiltinRenderTextureType.GBuffer2, BuiltinRenderTextureType.CameraTarget };
            _wetBuffer.SetRenderTarget(targets, BuiltinRenderTextureType.CameraTarget);
            _wetBuffer.DrawMesh(_screen, Matrix4x4.identity, _wetMat, 0, 0);
            _wetBuffer.ReleaseTemporaryRT(G0);
            _wetBuffer.ReleaseTemporaryRT(G1);
            _wetBuffer.ReleaseTemporaryRT(G2);
            _wetBuffer.ReleaseTemporaryRT(L);
            camera.AddCommandBuffer(CameraEvent.BeforeReflections, _wetBuffer);
            _wetCamera = camera;
            _wetPreRender ??= (Camera.CameraCallback)OnWetPreRender;
            try { Camera.onPreRender += _wetPreRender; } catch { }
        }

        void RemoveWetBuffer()
        {
            if (_wetPreRender != null) try { Camera.onPreRender -= _wetPreRender; } catch { }
            if (_wetBuffer != null && _wetCamera != null) _wetCamera.RemoveCommandBuffer(CameraEvent.BeforeReflections, _wetBuffer);
            _wetBuffer?.Release();
            _wetBuffer = null;
            _wetCamera = null;
        }

        // ---- Mapa de abrigo (Altura.shader) ----

        void UpdateShelter(Camera camera)
        {
            if (_heightMat == null)
            {
                var shader = ShaderPackage.Load("Altura");
                if (shader == null) return;
                _heightMat = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            }

            _shelterScan.Step(0.4);
            if (_shelterScan.Pending == 0 && _candidatesDirty)
            {
                _candidatesDirty = false;
                _nextShelterDraw = 0f;
            }

            if (_shelterMap != null && _shelterMap.width != _shelterResolution)
            {
                _shelterMap.Release();
                UnityEngine.Object.Destroy(_shelterMap);
                _shelterMap = null;
                _shelterReady = false;
            }
            if (_shelterMap == null)
            {
                _shelterMap = new RenderTexture(_shelterResolution, _shelterResolution, 16, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
                {
                    name = "BetterGraphics_Shelter", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontUnloadUnusedAsset,
                };
                _shelterMap.Create();
            }
            _heightBuffer ??= new CommandBuffer { name = "BetterGraphics Altura" };

            var pos = camera.transform.position;
            if (_shelterReady && Time.unscaledTime < _nextShelterDraw && (new Vector2(pos.x, pos.z) - _shelterCenter).sqrMagnitude < 400f)
                return;
            _nextShelterDraw = Time.unscaledTime + 3f;

            float texel = ShelterSideM / _shelterResolution;
            _shelterCenter = new Vector2(Mathf.Round(pos.x / texel) * texel, Mathf.Round(pos.z / texel) * texel);
            var eye = new Vector3(_shelterCenter.x, pos.y + 60f, _shelterCenter.y);
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, Quaternion.Euler(90f, 0f, 0f), Vector3.one).inverse;
            var proj = Matrix4x4.Ortho(-ShelterSideM / 2f, ShelterSideM / 2f, -ShelterSideM / 2f, ShelterSideM / 2f, 1f, 160f);
            float x0 = _shelterCenter.x - ShelterSideM / 2f, x1 = _shelterCenter.x + ShelterSideM / 2f;
            float z0 = _shelterCenter.y - ShelterSideM / 2f, z1 = _shelterCenter.y + ShelterSideM / 2f;

            _heightBuffer.Clear();
            _heightBuffer.SetRenderTarget(_shelterMap);
            _heightBuffer.ClearRenderTarget(true, true, new Color(-10000f, 0f, 0f, 0f));
            _heightBuffer.SetViewProjectionMatrices(view, proj);
            _candidates.RemoveAll(c => c.Renderer == null);
            foreach (var c in _candidates)
            {
                if (c.X1 < x0 || c.X0 > x1 || c.Z1 < z0 || c.Z0 > z1) continue;
                for (int k = 0; k < c.SubMeshes; k++) _heightBuffer.DrawRenderer(c.Renderer, _heightMat, k, 0);
            }
            Graphics.ExecuteCommandBuffer(_heightBuffer);
            _shelterReady = true;
            ShelterActive = true;

            Shader.SetGlobalTexture("_BG_ReflShelter", _shelterMap);
            Shader.SetGlobalVector("_BG_ReflShelterArea", CurrentShelterArea);
        }

        Vector4 CurrentShelterArea => new(_shelterCenter.x, _shelterCenter.y, 1f / ShelterSideM, _shelterReady ? 1f : 0f);

        void VisitShelter(Renderer r)
        {
            if (r == null || !_seenShelter.Add(r.Pointer)) return;
            if (!r.enabled || !r.gameObject.activeInHierarchy) { _seenShelter.Remove(r.Pointer); return; }
            var cam = GameplayCamera.Current;
            if (cam != null && (cam.cullingMask & (1 << r.gameObject.layer)) == 0) return;
            if (r.TryCast<ParticleSystemRenderer>() != null || r.TryCast<TrailRenderer>() != null || r.TryCast<LineRenderer>() != null) return;
            var b = r.bounds;
            if (b.size.x > 1000f || b.size.z > 1000f) return;
            var mats = r.sharedMaterials;
            var m = mats.Length > 0 ? mats[0] : null;
            if (m == null || m.shader == null) return;
            string sname = m.shader.name ?? "";
            if (m.renderQueue >= 2500 && (!m.HasProperty("_Color") || m.HasProperty("_TintColor") || sname.Contains("Particle", StringComparison.OrdinalIgnoreCase))) return;
            if ((m.renderQueue >= 2450 && m.renderQueue < 2500) || m.IsKeywordEnabled("_ALPHATEST_ON")
                || sname.Contains("Cutout", StringComparison.OrdinalIgnoreCase) || sname.Contains("Tree", StringComparison.OrdinalIgnoreCase)
                || sname.Contains("Leaves", StringComparison.OrdinalIgnoreCase))
                return;
            if (IsDynamicVehicle(r, sname)) return;

            int sub = 1;
            if (r.TryCast<SkinnedMeshRenderer>() is { } sk && sk.sharedMesh != null) sub = sk.sharedMesh.subMeshCount;
            else if (r.GetComponent<MeshFilter>() is { } mf && mf.sharedMesh != null) sub = mf.sharedMesh.subMeshCount;

            _candidates.Add(new ShelterCandidate { Renderer = r, X0 = b.min.x, X1 = b.max.x, Z0 = b.min.z, Z1 = b.max.z, SubMeshes = sub });
            _candidatesDirty = true;
        }

        static bool IsDynamicVehicle(Renderer r, string shaderName)
        {
            var root = r.transform.root;
            if (root.name.Contains(".ini", StringComparison.OrdinalIgnoreCase) || (Veiculo.Raiz != null && root == Veiculo.Raiz)) return true;
            if (ExtraBus.IsExtraShader(shaderName) || ExtraBus.IsPigletShader(shaderName)) return true;
            return r.GetComponentInParent<Rigidbody>() != null;
        }

        // ---- Chuva na GPU (RainFall + RainSplash) ----

        bool DrawGpuRain(Camera camera, float rawRain)
        {
            if (_noRainShader) return false;
            if (_rainMat == null)
            {
                var rs = ShaderPackage.Load("RainFall");
                var ss = ShaderPackage.Load("RainSplash");
                if (rs == null || ss == null) { _noRainShader = true; return false; }
                _rainMat = new Material(rs) { name = "BetterGraphics_RainFall", hideFlags = HideFlags.DontUnloadUnusedAsset };
                _splashMat = new Material(ss) { name = "BetterGraphics_RainSplash", hideFlags = HideFlags.DontUnloadUnusedAsset };
                _rainMesh = Quads(MaxNear + MaxFar);
                _splashMesh = Quads(Splashes);
            }

            float rain = Mathf.Clamp01(rawRain * _tuning.RainIntensity);
            float dt = Mathf.Max(Time.deltaTime, 1e-3f);
            var pos = camera.transform.position;
            if (_hasPrevCam)
            {
                var vel = (pos - _prevCam) / dt;
                if (vel.magnitude < 60f) _camVel = Vector3.Lerp(_camVel, vel, 1f - Mathf.Exp(-dt * 8f));
            }
            _prevCam = pos;
            _hasPrevCam = true;

            float time = (float)(Time.timeAsDouble % 1000.0);
            var wind = Wind(time, out float turbulence);
            float tierScale = _tier switch { ModuleTier.Ultra => 1.35f, ModuleTier.High => 1f, _ => 0.55f };
            float density = (_tuning.Density * tierScale) / 1000f;
            int near = Mathf.Min(MaxNear, Mathf.RoundToInt(density * NearBox.x * NearBox.y * NearBox.z));
            int far = Mathf.Min(MaxFar, Mathf.RoundToInt(density * FarShare * FarBox.x * FarBox.y * FarBox.z));
            float fog = 0f;
            var sky = EnviroSun.Sky;
            if (sky != null) { try { fog = sky.Weather.currentActiveWeatherPreset.fogDensity; } catch { } }

            bool hasBus = InteriorModule.TryGetSaloonGrade(out var busGrade);
            UpdateLights(pos);

            foreach (var mat in new[] { _rainMat, _splashMat })
            {
                mat.SetVectorArray("_BG_RF_LightPos", _lightPos);
                mat.SetVectorArray("_BG_RF_LightCol", _lightCol);
                mat.SetVectorArray("_BG_RF_LightDir", _lightDir);
                mat.SetVector("_BG_RF_Near", new Vector4(NearBox.x, NearBox.y, NearBox.z, near));
                mat.SetVector("_BG_RF_Far", new Vector4(FarBox.x, FarBox.y, FarBox.z, near + far));
                mat.SetVector("_BG_RF_Wind", new Vector4(wind.x, wind.y, turbulence, time));
                mat.SetVector("_BG_RF_Fall", new Vector4(_tuning.TerminalVelocity, _tuning.Stretch, Mathf.Pow(rain, 1.15f), fog));
                mat.SetVector("_BG_RF_CamVel", new Vector4(_camVel.x, _camVel.y, _camVel.z, _tuning.DropVisibility));
                mat.SetVector("_BG_RF_Splash", new Vector4(SplashCells, SplashCell, 0.5f, rain));
                if (_shelterReady && _shelterMap != null) mat.SetTexture("_BG_RF_Shelter", _shelterMap);
                mat.SetVector("_BG_RF_ShelterArea", CurrentShelterArea);
                mat.SetFloat("_BG_RF_HasBus", hasBus ? 1f : 0f);
                if (hasBus) mat.SetMatrix("_BG_RF_Bus", busGrade);
            }

            if (near + far > 0) Graphics.DrawMesh(_rainMesh, Matrix4x4.identity, _rainMat, 0, camera, 0, null, false, false);
            if (_tier >= ModuleTier.High) Graphics.DrawMesh(_splashMesh, Matrix4x4.identity, _splashMat, 0, camera, 0, null, false, false);
            return true;
        }

        void UpdateLights(Vector3 cam)
        {
            if (Time.unscaledTime >= _nextLightScan)
            {
                _nextLightScan = Time.unscaledTime + 5f;
                ScanRainLights();
            }
            if (Time.unscaledTime >= _nextLightPick)
            {
                _nextLightPick = Time.unscaledTime + 0.2f;
                Array.Clear(_pickedLights, 0, LightCount);
                var score = new float[LightCount];
                for (int k = 0; k < LightCount; k++) score[k] = float.MaxValue;
                foreach (var rl in _allLights)
                {
                    var l = rl.Light;
                    if (l == null || !l.enabled || rl.Go == null || !rl.Go.activeInHierarchy || l.intensity <= 0.01f) continue;
                    float d = Vector3.Distance(rl.Transform.position, cam) - l.range;
                    if (d > 30f) continue;
                    int worst = 0;
                    for (int k = 1; k < LightCount; k++) if (score[k] > score[worst]) worst = k;
                    if (d < score[worst]) { score[worst] = d; _pickedLights[worst] = rl; }
                }
            }
            for (int k = 0; k < LightCount; k++)
            {
                var rl = _pickedLights[k];
                var l = rl?.Light;
                if (l == null || !l.enabled || rl.Transform == null) { _lightPos[k] = Vector4.zero; continue; }
                var t = rl.Transform;
                var p = t.position;
                _lightPos[k] = new Vector4(p.x, p.y, p.z, Mathf.Max(l.range, 0.1f));
                var col = l.color * l.intensity;
                bool spot = l.type == LightType.Spot;
                float half = l.spotAngle * 0.5f * Mathf.Deg2Rad;
                _lightCol[k] = new Vector4(col.r, col.g, col.b, spot ? Mathf.Cos(half) : -2f);
                var f = t.forward;
                _lightDir[k] = new Vector4(f.x, f.y, f.z, spot ? Mathf.Cos(half * 0.7f) : 1f);
            }
        }

        // Só as luzes que apareceram desde a última varredura viram wrapper; as que sumiram saem da lista.
        void ScanRainLights()
        {
            var lights = UnityEngine.Object.FindObjectsOfType<Light>();
            if (!Il2CppArrays.TryReadPointers(lights, _scan))
            {
                _scan.Clear();
                foreach (var l in lights) _scan.Add(l.Pointer);
            }
            _scanSeen.Clear();
            foreach (var pointer in _scan)
            {
                if (pointer == IntPtr.Zero) continue;
                _scanSeen.Add(pointer);
                if (_rainLightsByPointer.ContainsKey(pointer)) continue;
                var key = Il2CppArrays.NativeKey(pointer);
                if (_rainLightsIgnored.Contains(key)) continue;
                var light = new Light(pointer);
                if (light.type != LightType.Point && light.type != LightType.Spot) { _rainLightsIgnored.Add(key); continue; }
                _rainLightsByPointer[pointer] = new RainLight { Light = light, Go = light.gameObject, Transform = light.transform };
            }
            GC.KeepAlive(lights);
            _scanGone.Clear();
            foreach (var (pointer, rl) in _rainLightsByPointer)
                if (!_scanSeen.Contains(pointer) || rl.Light == null) _scanGone.Add(pointer);
            foreach (var pointer in _scanGone) _rainLightsByPointer.Remove(pointer);
            _allLights.Clear();
            _allLights.AddRange(_rainLightsByPointer.Values);
        }

        static Vector2 Wind(float t, out float turbulence)
        {
            float strength = 0.25f;
            var sky = EnviroSun.Sky;
            if (sky != null) { try { strength = Mathf.Clamp01(sky.Weather.currentActiveWeatherPreset.WindStrenght); } catch { } }
            var baseWind = new Vector2(2.5f, 4.1f);
            float gust = 1f + 0.35f * (Mathf.Sin(t * 0.31f) * 0.6f + Mathf.Sin(t * 0.73f + 1.7f) * 0.4f);
            float turn = 35f * Mathf.Sin(t * 0.11f + 2f);
            var w = (Vector2)(Quaternion.Euler(0f, 0f, turn) * baseWind) * ((0.4f + strength) * gust);
            turbulence = 0.25f + 0.9f * strength;
            return w;
        }

        void HideNativeRain(bool hide)
        {
            if (Time.unscaledTime >= _nextNativeScan)
            {
                _nextNativeScan = Time.unscaledTime + 5f;
                if (++_nativeScans % NativeExaminedResetScans == 0) ResetNativeExamined();
                var renderers = UnityEngine.Object.FindObjectsOfType<ParticleSystemRenderer>();
                if (!Il2CppArrays.TryReadPointers(renderers, _scan))
                {
                    _scan.Clear();
                    foreach (var each in renderers) _scan.Add(each.Pointer);
                }
                foreach (var pointer in _scan)
                {
                    if (pointer == IntPtr.Zero || !_nativeExamined.Add(Il2CppArrays.NativeKey(pointer))) continue;
                    var r = new ParticleSystemRenderer(pointer);
                    if (r.name.StartsWith("BetterGraphics_", StringComparison.Ordinal)) continue;
                    var m = r.sharedMaterial;
                    if (r.name.IndexOf("Rain", StringComparison.OrdinalIgnoreCase) >= 0
                        || (m != null && m.name.IndexOf("Rain", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        _nativeRain.Add(r);
                        if (_nativeHidden) r.enabled = false;
                    }
                }
                GC.KeepAlive(renderers);
            }
            if (hide == _nativeHidden) return;
            _nativeHidden = hide;
            foreach (var r in _nativeRain)
                if (r != null) r.enabled = !hide;
        }

        // As partículas de chuva já conhecidas continuam examinadas: só as outras são relidas.
        void ResetNativeExamined()
        {
            _nativeExamined.Clear();
            _nativeRain.RemoveAll(r => r == null);
            foreach (var r in _nativeRain) _nativeExamined.Add(NativeKey(r));
        }

        static (IntPtr Managed, IntPtr Native) NativeKey(UnityEngine.Object o) => Il2CppArrays.NativeKey(o.Pointer);

        static Mesh FullScreenTriangle()
        {
            var mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return mesh;
        }

        static Mesh Quads(int count)
        {
            var v = new Vector3[count * 4];
            var uv = new Vector2[count * 4];
            var uv2 = new Vector2[count * 4];
            var t = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                for (int k = 0; k < 4; k++) { uv[i * 4 + k] = new Vector2(k & 1, k >> 1); uv2[i * 4 + k] = new Vector2(i, 0f); }
                t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 1; t[i * 6 + 2] = i * 4 + 2;
                t[i * 6 + 3] = i * 4 + 2; t[i * 6 + 4] = i * 4 + 1; t[i * 6 + 5] = i * 4 + 3;
            }
            var m = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, indexFormat = IndexFormat.UInt32 };
            m.vertices = v; m.uv = uv; m.uv2 = uv2; m.triangles = t;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        public string Describe() => _tier == ModuleTier.Off
            ? "desligado"
            : $"{_tier}: molhado {(_wetBuffer != null ? "ativo" : "seco")}, abrigo {(_shelterReady ? _shelterResolution + "px" : "-")}, chuva GPU {(_tier >= ModuleTier.Medium ? "habilitada" : "desligada")}";
    }
}
