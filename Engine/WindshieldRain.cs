using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;

namespace BetterGraphics.Engine
{
    // Chuva simulada no para-brisa e película procedural nas janelas laterais dos ônibus clássicos.
    //  - Troca "OneClick Glass/Steamy Refract" por RainGlass (película que embaça e é limpa pela palheta real);
    //  - Simula até 24 mil gotas em grade 256x256 (RainDropSim) em thread separada e desenha lentes em 3D (RainDrops);
    //  - Ônibus sem malha "Steamy Refract" ainda ganham gotas simuladas no para-brisa extraído da malha do vidro.
    internal sealed unsafe class WindshieldRain
    {
        const string GameShader = "OneClick Glass/Steamy Refract";
        const string CloneName = "RainGlass (BetterGraphics)";
        const int Capacity = 24576, DataWidth = 256, DataHeight = Capacity / DataWidth, GridSize = 256;
        const float VisualScale = 3f;

        readonly Dictionary<IntPtr, Material> _cloneOf = new();
        readonly Dictionary<IntPtr, Material> _originalOf = new();
        readonly Dictionary<IntPtr, Renderer> _renderers = new();
        readonly List<RainDropSim.Blade> _blades = new();

        Shader _glassShader;
        Material _dropMat;
        bool _noShader;
        Transform _bus;
        int _busGen = -1;
        int _layer;
        GlassMap _map;
        const float MaxStepS = 0.1f, CatchUpSeconds = 8f;
        RainDropSim _sim;
        int _photoWeather;
        float _catchUpS;
        Texture2D _dropTex, _filmTex, _glassTex;
        float[] _dropBuf;
        Il2CppStructArray<byte> _dropBytes, _filmBytes;
        Mesh _quads;
        System.Threading.Tasks.Task _step;
        Vector3 _prevPos;
        float _speed, _pendingDt, _nextScan, _drySince = -1f;

        internal float Speed => _speed;

        internal void OnSceneChanged()
        {
            Wait();
            RestoreRenderers();
            _bus = null;
            _busGen = -1;
            _sim = null;
            _map = null;
            WiperTracker.Clear();
            Shader.SetGlobalFloat("_BG_RainHasZone", 0f);
        }

        internal void Disable()
        {
            Restore();
            Shader.SetGlobalFloat("_BG_Rain", 0f);
        }

        internal void TriggerRescan() => _nextScan = 0f;

        internal void Tick(Camera cam, float rain)
        {
            if (_noShader || ExtraBus.IsActive)
            {
                if (_renderers.Count > 0 || _sim != null) Restore();
                return;
            }
            if (_glassShader == null)
            {
                _glassShader = ShaderPackage.Load("RainGlass");
                var drops = ShaderPackage.Load("RainDrops");
                if (_glassShader == null || drops == null) { _noShader = true; return; }
                _dropMat = new Material(drops) { name = "BetterGraphics_RainDrops", hideFlags = HideFlags.DontUnloadUnusedAsset };
            }

            var bus = Veiculo.Raiz;
            if (bus != _bus || Veiculo.Geracao != _busGen)
            {
                Restore();
                _bus = bus;
                _busGen = Veiculo.Geracao;
                _nextScan = 0f;
                if (bus != null) _prevPos = bus.position;
            }
            if (bus == null) return;

            float dt = Mathf.Clamp(Time.deltaTime, 1e-3f, 0.05f);
            var p = _bus.position;
            float v = Vector3.Dot(p - _prevPos, _bus.forward) / Mathf.Max(Time.deltaTime, 1e-3f);
            _prevPos = p;
            if (Mathf.Abs(v) < 60f) _speed = Mathf.Lerp(_speed, Mathf.Max(v, 0f), 1f - Mathf.Exp(-dt * 2f));

            if (_sim == null || Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + (_sim == null ? 1.5f : 8f);
                if (Swap(bus) || _sim == null) { Wait(); Build(bus); }
            }

            foreach (var (game, clone) in Pairs())
                if (game.HasProperty("_Color"))
                {
                    var c = game.GetColor("_Color");
                    if (clone.GetColor("_Color") != c) clone.SetColor("_Color", c);
                }

            Shader.SetGlobalFloat("_BG_Rain", rain);
            Shader.SetGlobalFloat("_BG_DropScale", 1f);
            Shader.SetGlobalFloat("_BG_RainSpeed", _speed);
            Shader.SetGlobalMatrix("_BG_WorldToBus", _bus.worldToLocalMatrix);
            Shader.SetGlobalFloat("_BG_RainCamInside", cam != null && VehicleBody.Contains(cam.transform.position) ? 1f : 0f);
            Shader.SetGlobalFloat("_BG_Ior", 1.33f);
            Shader.SetGlobalFloat("_BG_RainRoughness", 0.05f);
            Shader.SetGlobalFloat("_BG_ContactAngle", 75f * Mathf.Deg2Rad);
            if (_sim == null) return;

            bool dry = rain <= 0.01f && _sim.Count == 0;
            if (!dry) _drySince = -1f;
            else if (_drySince < 0f) _drySince = Time.unscaledTime;
            if (dry && Time.unscaledTime - _drySince > 60f)
            {
                if (_step != null && _step.IsCompleted) Wait();
                return;
            }

            _pendingDt = Mathf.Min(_pendingDt + dt, MaxStepS);
            bool ready = _step == null || _step.IsCompleted;
            if (ready)
            {
                Wait();
                FollowPhotoWeather();
                Upload();
            }

            if (cam != null && (cam.transform.position - _bus.position).sqrMagnitude < 900f)
            {
                int drawLayer = (cam.cullingMask & (1 << _layer)) != 0 ? _layer : 0;
                Graphics.DrawMesh(_quads, _bus.localToWorldMatrix, _dropMat, drawLayer, cam, 0, null, false, false);
            }

            if (!ready) return;
            _blades.Clear();
            var vs = new WiperTracker.VirtualSettings
            {
                Active = true,
                Switch = WiperSwitch(),
                SweepSpeed = 1.5f,
                MinAngle = -5f,
                MaxAngle = 82f,
            };
            float stepDt = _pendingDt;
            _pendingDt = 0f;
            WiperTracker.Update(_bus, _map, 0.0125f, vs, stepDt, _blades);
            float angle = 75f * Mathf.Deg2Rad;
            var settings = new RainDropSim.Settings
            {
                Rain = rain,
                Speed = _speed,
                GravityWeight = 0.5f,
                WindWeight = 0.8f,
                Adhesion = Mathf.Clamp((1f + Mathf.Cos(angle)) / (1f + Mathf.Cos(75f * Mathf.Deg2Rad)), 0.3f, 2f),
                Evaporation = 0.08f,
                Accumulation = 1f,
            };
            var sim = _sim;
            var blades = _blades.ToArray();
            _step = System.Threading.Tasks.Task.Run(() => sim.Step(settings, stepDt, blades));
        }

        // Clima trocado de uma vez pela foto: o vidro recomeça seco e adianta alguns segundos de chuva.
        void FollowPhotoWeather()
        {
            if (_photoWeather != PhotoSky.WeatherChanges)
            {
                _photoWeather = PhotoSky.WeatherChanges;
                _sim.Clear();
                _catchUpS = CatchUpSeconds;
            }
            if (_catchUpS <= 0f) return;
            _catchUpS -= MaxStepS;
            _pendingDt = MaxStepS;
        }

        static bool IsGameGlass(Material m) => m != null && m.shader != null && m.shader.name == GameShader;

        static bool IsAnyWindshieldCandidate(Renderer r)
        {
            if (r == null || r.bounds.size.magnitude < 0.35f) return false;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                string s = m.shader.name ?? "";
                if (ExtraBus.IsExtraShader(s)) return false;
                if (s == GameShader || s == "Glass Reflective" || s.StartsWith("OneClick Glass", StringComparison.Ordinal)
                    || s == "BetterGraphics/VehicleGlass" || m.name.StartsWith("BetterGraphics_VehicleGlass", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        bool Swap(Transform bus)
        {
            bool added = false;
            foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                bool has = false;
                foreach (var m in mats) if (IsGameGlass(m)) { has = true; break; }
                if (!has) continue;
                var swapped = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++) swapped[i] = IsGameGlass(mats[i]) ? Clone(mats[i]) : mats[i];
                r.sharedMaterials = swapped;
                if (!_renderers.ContainsKey(r.Pointer)) { _renderers[r.Pointer] = r; added = true; }
            }
            return added;
        }

        Material Clone(Material game)
        {
            if (_cloneOf.TryGetValue(game.Pointer, out var c) && c != null) return c;
            c = new Material(_glassShader) { name = CloneName, renderQueue = game.renderQueue, hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (game.HasProperty("_Color")) c.SetColor("_Color", game.GetColor("_Color"));
            _cloneOf[game.Pointer] = c;
            _originalOf[c.Pointer] = game;
            return c;
        }

        void Build(Transform bus)
        {
            _sim = null;
            _map = null;
            float middle = VehicleBody.LocalBounds().center.z;
            if (Mathf.Abs(middle) < 0.01f && Veiculo.Caixa.size.sqrMagnitude > 1f) middle = Veiculo.Caixa.center.z;
            var toBus = WiperTracker.ToNumerics(bus.worldToLocalMatrix);

            var tris = CollectFrontTriangles(_renderers.Values, toBus, middle);
            if (tris.Count == 0)
            {
                var candidates = new List<Renderer>();
                foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
                    if (IsAnyWindshieldCandidate(r)) candidates.Add(r);
                tris = CollectFrontTriangles(candidates, toBus, middle);
            }

            if (tris.Count == 0)
            {
                Shader.SetGlobalFloat("_BG_RainHasZone", 0f);
                return;
            }

            _map = GlassMap.Build(tris, GridSize, GridSize);
            _sim = new RainDropSim(_map.Width, _map.Height, GridSize, GridSize, Capacity, VisualScale);
            _sim.SetGlass(_map.Covered, _map.Gravity());

            _glassTex = NewTexture(GridSize, GridSize, TextureFormat.RGBAFloat, FilterMode.Bilinear);
            var gt = _map.Texture();
            var gb = new byte[gt.Length * 4];
            Buffer.BlockCopy(gt, 0, gb, 0, gb.Length);
            _glassTex.LoadRawTextureData(gb);
            _glassTex.Apply(false, false);
            _filmTex = NewTexture(GridSize, GridSize, TextureFormat.RFloat, FilterMode.Bilinear);
            _filmBytes = new Il2CppStructArray<byte>(GridSize * GridSize * 4);
            _dropTex ??= NewTexture(DataWidth, DataHeight, TextureFormat.RGBAFloat, FilterMode.Point);
            _dropBuf ??= new float[Capacity * 4];
            _dropBytes ??= new Il2CppStructArray<byte>(Capacity * 16);
            _quads ??= Quads();

            Shader.SetGlobalTexture("_BG_RainGlassMap", _glassTex);
            Shader.SetGlobalTexture("_BG_RainFilm", _filmTex);
            Shader.SetGlobalVector("_BG_RainZone", new Vector4(_map.X0, _map.Y0, _map.Width, _map.Height));
            Shader.SetGlobalFloat("_BG_RainMiddleZ", middle);
            Shader.SetGlobalFloat("_BG_RainHasZone", 1f);
            _dropMat.SetTexture("_BG_Drops", _dropTex);
            WiperTracker.Find(bus);
            int covered = 0;
            foreach (var c in _map.Covered) if (c) covered++;
            ModLog.Info($"Chuva no para-brisa: {_map.Width:0.00} x {_map.Height:0.00} m ({covered * 100 / (GridSize * GridSize)}% vidro, {_renderers.Count} camadas Steamy)");
        }

        List<(N3, N3, N3)> CollectFrontTriangles(IEnumerable<Renderer> source, System.Numerics.Matrix4x4 toBus, float middle)
        {
            var tris = new List<(N3, N3, N3)>();
            foreach (var r in source)
            {
                if (r == null) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var m = WiperTracker.ToNumerics(r.transform.localToWorldMatrix) * toBus;
                var v = mesh.vertices;
                var t = mesh.triangles;
                var p = new N3[v.Length];
                for (int i = 0; i < v.Length; i++) p[i] = N3.Transform(new N3(v[i].x, v[i].y, v[i].z), m);
                bool front = false;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    N3 a = p[t[i]], b = p[t[i + 1]], c = p[t[i + 2]];
                    var n = N3.Cross(b - a, c - a);
                    if (n.LengthSquared() < 1e-12f || MathF.Abs(N3.Normalize(n).Z) < 0.5f || (a.Z + b.Z + c.Z) / 3f < middle) continue;
                    tris.Add((a, b, c));
                    front = true;
                }
                if (front) _layer = r.gameObject.layer;
            }
            return tris;
        }

        static Texture2D NewTexture(int w, int h, TextureFormat f, FilterMode filter) =>
            new(w, h, f, false, true) { filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };

        static Mesh Quads()
        {
            var v = new Vector3[Capacity * 4];
            var uv = new Vector2[Capacity * 4];
            var uv2 = new Vector2[Capacity * 4];
            var t = new int[Capacity * 6];
            for (int i = 0; i < Capacity; i++)
            {
                var idx = new Vector2(i % DataWidth, i / DataWidth);
                for (int k = 0; k < 4; k++) { uv[i * 4 + k] = new Vector2(k & 1, k >> 1); uv2[i * 4 + k] = idx; }
                t[i * 6] = i * 4; t[i * 6 + 1] = i * 4 + 1; t[i * 6 + 2] = i * 4 + 2;
                t[i * 6 + 3] = i * 4 + 2; t[i * 6 + 4] = i * 4 + 1; t[i * 6 + 5] = i * 4 + 3;
            }
            var m = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.vertices = v; m.uv = uv; m.uv2 = uv2; m.triangles = t;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return m;
        }

        static int WiperSwitch()
        {
            try { return PBSLoaderCommonUtils.Veiculos.Veiculo.Cabine.Limpadores; } catch { return 0; }
        }

        IEnumerable<(Material game, Material clone)> Pairs()
        {
            foreach (var kv in _originalOf)
            {
                var game = kv.Value;
                if (game == null || !_cloneOf.TryGetValue(game.Pointer, out var clone) || clone == null) continue;
                yield return (game, clone);
            }
        }

        void Upload()
        {
            _sim.Encode(_dropBuf);
            Copy(_dropBuf, _dropBytes);
            _dropTex.LoadRawTextureData(_dropBytes);
            _dropTex.Apply(false, false);
            Copy(_sim.Film, _filmBytes);
            _filmTex.LoadRawTextureData(_filmBytes);
            _filmTex.Apply(false, false);
        }

        static void Copy(float[] src, Il2CppStructArray<byte> dst)
        {
            long bytes = Math.Min((long)src.Length * 4, dst.Length);
            fixed (float* s = src) Buffer.MemoryCopy(s, (byte*)dst.Pointer + 4 * IntPtr.Size, dst.Length, bytes);
        }

        void Wait()
        {
            try { _step?.Wait(); } catch (Exception e) { ModLog.Warn("Chuva no vidro: " + (e.InnerException?.Message ?? e.Message)); }
            _step = null;
        }

        void Restore()
        {
            Wait();
            RestoreRenderers();
            _sim = null;
            _map = null;
            WiperTracker.Clear();
            Shader.SetGlobalFloat("_BG_RainHasZone", 0f);
        }

        void RestoreRenderers()
        {
            foreach (var r in _renderers.Values)
            {
                try
                {
                    if (r == null) continue;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null && _originalOf.TryGetValue(mats[i].Pointer, out var game) && game != null) mats[i] = game;
                    r.sharedMaterials = mats;
                }
                catch { }
            }
            _renderers.Clear();
        }
    }
}
