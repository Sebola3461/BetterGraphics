using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;

namespace BetterGraphics.Engine
{
    // Luz ambiente do salão e da cabine vinda das janelas (shader Hidden/BetterGraphics/Interior).
    // Calcula um mapa 3D de visibilidade dos vidros em segundo plano (uma vez por ônibus) e modula a luz ambiente
    // dentro da carroceria (claro perto das janelas, fundo escuro sob os bancos e no piso).
    internal sealed unsafe class InteriorModule : IGraphicsModule
    {
        [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
        delegate void GetAmbientProbe(float* sh);

        const int Directions = 192;
        const float CellSize = 0.15f, GridStep = 0.2f;

        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.Interior };
        static readonly Vector3[] _dirs = BuildDirs();

        readonly InteriorTuning _tuning;
        GetAmbientProbe _getProbe;
        bool _probeResolved, _noShader;

        Transform _bus;
        int _busGen = -1;
        Texture3D _vis;
        Bounds _grade;
        Vector4 _shell, _shellEnds;
        float _nextBuild, _openness;
        int _glassTriangles;
        Task<MapResult> _pending;

        Material _material;
        Mesh _screen;
        CommandBuffer _buffer;
        Camera.CameraCallback _preRender;
        Camera _camera;
        ModuleTier _tier;

        static InteriorModule _active;

        sealed class MapResult
        {
            public int Gx, Gy, Gz, Triangles, GlassPct;
            public float[] Colors;
            public float Openness;
            public long Ms;
        }

        internal sealed class InteriorTuning
        {
            readonly MelonLoader.MelonPreferences_Entry<float> _strength, _bounce, _glassTone, _crevice, _nightFill;

            internal InteriorTuning(Settings s)
            {
                _strength = s.Tune("InteriorLightStrength", 0.9f, "Luz das janelas no salão", "Intensidade do contraste entre perto das janelas e fundo do salão", 0f, 1.5f, 0.05f);
                _bounce = s.Tune("InteriorBounce", 0.22f, "Rebate interno no salão", "Quanto teto, piso e bancos devolvem de luz indireta", 0f, 0.6f, 0.02f);
                _glassTone = s.Tune("InteriorGlassTone", 0.85f, "Transmissão das janelas (salão)", "Quanto da luz externa atravessa os vidros para o salão", 0.2f, 1f, 0.05f);
                _crevice = s.Tune("InteriorCrevice", 0.7f, "Vincos da cabine", "Oclusão métrica nos cantos do painel, difusores, volante e colunas (0 desliga)", 0f, 1.5f, 0.05f);
                _nightFill = s.Tune("CabinNightFill", 0.21f, "Luz da cabine à noite", "Preenchimento do painel, bancos e salão à noite, além da luz que entra pelas janelas (0 desliga)", 0f, 1f, 0.01f);
            }

            internal float Strength => Math.Clamp(_strength.Value, 0f, 1.5f);
            internal float Bounce => Math.Clamp(_bounce.Value, 0f, 0.6f);
            internal float GlassTone => Math.Clamp(_glassTone.Value, 0.2f, 1f);
            internal float Crevice => Math.Clamp(_crevice.Value, 0f, 1.5f);
            internal float NightFill => Math.Clamp(_nightFill.Value, 0f, 1f);
        }

        internal InteriorModule(Settings settings) => _tuning = new InteriorTuning(settings);

        public string Id => ModuleIds.Interior;
        public IReadOnlyList<string> Effects => Owned;

        // O passe que escurece o salão pelas janelas está desenhando (fora dele: Fase Extra, módulo desligado, sem mapa).
        internal static bool Darkening => _active != null && _active._buffer != null;

        internal static bool TryGetSaloonGrade(out Matrix4x4 matrix)
        {
            if (_active != null && _active.SaloonGrade(out matrix)) return true;
            var bus = Veiculo.Raiz;
            if (bus == null) { matrix = Matrix4x4.identity; return false; }
            var c = VehicleBody.LocalBounds();
            var gmin = c.min + new Vector3(0.08f, 0.3f, 0.08f);
            var gmax = c.max - new Vector3(0.08f, 0.05f, 0.08f);
            var size = gmax - gmin;
            if (size.x < 0.2f || size.y < 0.2f || size.z < 0.2f) { matrix = Matrix4x4.identity; return false; }
            var inv = new Vector3(1f / size.x, 1f / size.y, 1f / size.z);
            matrix = Matrix4x4.TRS(-Vector3.Scale(gmin, inv), Quaternion.identity, inv) * bus.worldToLocalMatrix;
            return true;
        }

        public void Enable(ModuleTier tier)
        {
            _tier = tier;
            _active = this;
        }

        public void Disable()
        {
            _active = null;
            RemoveBuffer();
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & (GameStateChange.Scene | GameStateChange.Vehicle)) != 0)
            {
                RemoveBuffer();
                _bus = null;
                _busGen = -1;
                _pending = null;
                _nextBuild = 0f;
            }
        }

        public void Tick()
        {
            if (!_probeResolved)
            {
                _probeResolved = true;
                _getProbe = Native.Resolve<GetAmbientProbe>("UnityEngine.RenderSettings::get_ambientProbe_Injected");
            }
            if (_getProbe == null || _noShader) return;
            if (_material == null)
            {
                var shader = ShaderPackage.Load("Interior");
                if (shader == null) { _noShader = true; return; }
                _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            }

            var bus = Veiculo.Raiz;
            var cam = GameplayCamera.Current;
            if (bus == null || cam == null) { RemoveBuffer(); return; }

            if (bus != _bus || Veiculo.Geracao != _busGen)
            {
                _bus = bus;
                _busGen = Veiculo.Geracao;
                // Aguarda um pouco para modelos glTF da Fase Extra terminarem de montar.
                _nextBuild = Time.unscaledTime + (ExtraBus.IsActive ? 2.5f : 1.5f);
            }
            if (_nextBuild > 0f && Time.unscaledTime >= _nextBuild)
            {
                _nextBuild = 0f;
                StartBuild(bus);
            }
            ReceiveMap();
            if (_vis == null) { RemoveBuffer(); return; }

            // Os materiais do ônibus Extra rodam em forward (exclude_path:deferred), então o passe G-buffer é para os
            // ônibus clássicos; mesmo assim mantemos _grade atualizado para TryGetSaloonGrade() (chuva/abrigo).
            if (ExtraBus.IsActive) { RemoveBuffer(); return; }

            AttachBuffer(cam);
            UpdateUniforms(cam, bus);
        }

        void UpdateUniforms(Camera cam, Transform bus)
        {
            if (_buffer == null || _material == null) return;
            UpdateView(cam, bus);
            _material.SetVector("_BG_GradeTam", _grade.size);
            _material.SetVector("_BG_GradeMin", _grade.min);
            _material.SetVector("_BG_Shell", _shell);
            _material.SetVector("_BG_ShellEnds", _shellEnds);

            float* sh = stackalloc float[27];
            _getProbe(sh);
            for (int ch = 0; ch < 3; ch++)
            {
                float* c = sh + ch * 9;
                _material.SetVector(ch == 0 ? "_BG_SHAr" : ch == 1 ? "_BG_SHAg" : "_BG_SHAb", new Vector4(c[3], c[1], c[2], c[0] - c[6]));
                _material.SetVector(ch == 0 ? "_BG_SHBr" : ch == 1 ? "_BG_SHBg" : "_BG_SHBb", new Vector4(c[4], c[5], c[6] * 3f, c[7]));
            }
            _material.SetVector("_BG_SHC", new Vector4(sh[8], sh[17], sh[26], 1f));
            float bounce = _tuning.Bounce * Mathf.Clamp01(_openness * 4f);
            _material.SetVector("_BG_Rebate", new Vector4(sh[0] * bounce, sh[9] * bounce, sh[18] * bounce, 0f));
            // Levemente frio, como a luz da cidade e do painel azulado vista à noite.
            float elevation = EnviroSun.ElevationDegrees();
            float fill = float.IsNaN(elevation) ? 0f : _tuning.NightFill * Core.ExposureContext.NightFromSun(elevation);
            _material.SetVector("_BG_NightFill", new Vector4(fill * 0.92f, fill * 0.96f, fill * 1.08f, 0f));
            float tierScale = _tier >= ModuleTier.High ? 1f : _tier == ModuleTier.Medium ? 0.85f : 0.7f;
            _material.SetFloat("_BG_Forca", _tuning.Strength * tierScale);
            _material.SetFloat("_BG_Cavidade", _tier >= ModuleTier.Medium ? _tuning.Crevice * tierScale : 0f);
            _material.SetFloat("_BG_Debug", 0f);
        }

        // Câmera e ônibus como serão desenhados: o módulo roda antes de a câmera do jogo andar no quadro, então isto se
        // repete no pré-render.
        void UpdateView(Camera cam, Transform bus)
        {
            var vp = GL.GetGPUProjectionMatrix(cam.projectionMatrix, true) * cam.worldToCameraMatrix;
            _material.SetMatrix("_BG_InvVP", vp.inverse);
            SaloonGrade(out var grade);
            _material.SetMatrix("_BG_MundoGrade", grade);
            _material.SetMatrix("_BG_MundoBus", Matrix4x4.Rotate(Quaternion.Inverse(bus.rotation)));
        }

        void OnPreRender(Camera cam)
        {
            if (cam == _camera && _buffer != null && _material != null && _bus != null) UpdateView(cam, _bus);
        }

        bool SaloonGrade(out Matrix4x4 matrix)
        {
            matrix = Matrix4x4.identity;
            if (_bus == null || _vis == null) return false;
            var s = _grade.size;
            if (s.x < 0.1f || s.y < 0.1f || s.z < 0.1f) return false;
            var inv = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            matrix = Matrix4x4.TRS(-Vector3.Scale(_grade.min, inv), Quaternion.identity, inv) * _bus.worldToLocalMatrix;
            return true;
        }

        void AttachBuffer(Camera cam)
        {
            if (cam == _camera && _buffer != null) return;
            RemoveBuffer();
            if (cam == null || cam.actualRenderingPath != RenderingPath.DeferredShading) return;
            if (_screen == null)
            {
                _screen = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset };
                _screen.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) };
                _screen.triangles = new[] { 0, 1, 2 };
                _screen.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            }
            _buffer = new CommandBuffer { name = "BetterGraphics Interior" };
            _buffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            _buffer.DrawMesh(_screen, Matrix4x4.identity, _material, 0, 0);
            cam.AddCommandBuffer(CameraEvent.BeforeReflections, _buffer);
            _camera = cam;
            _preRender ??= (Camera.CameraCallback)OnPreRender;
            try { Camera.onPreRender += _preRender; } catch { }
        }

        void RemoveBuffer()
        {
            if (_preRender != null) try { Camera.onPreRender -= _preRender; } catch { }
            if (_buffer != null && _camera != null) _camera.RemoveCommandBuffer(CameraEvent.BeforeReflections, _buffer);
            _buffer?.Release();
            _buffer = null;
            _camera = null;
        }

        void StartBuild(Transform bus)
        {
            var c = VehicleBody.LocalBounds();
            var cmin = new N3(c.min.x, c.min.y, c.min.z);
            var cmax = new N3(c.max.x, c.max.y, c.max.z);
            var tris = new List<N3>();
            foreach (var r in bus.GetComponentsInChildren<Renderer>(true))
                if (r != null && r.TryCast<ParticleSystemRenderer>() == null && IsGlass(r)) CollectTriangles(r, bus, tris);

            float tone = _tuning.GlassTone;
            var dirs = new N3[Directions];
            for (int i = 0; i < Directions; i++) dirs[i] = new N3(_dirs[i].x, _dirs[i].y, _dirs[i].z);
            var gmin = cmin + new N3(0.08f, 0.3f, 0.08f);
            var gmax = cmax - new N3(0.08f, 0.05f, 0.08f);
            _grade = new Bounds(new Vector3((gmin.X + gmax.X) / 2f, (gmin.Y + gmax.Y) / 2f, (gmin.Z + gmax.Z) / 2f),
                new Vector3(gmax.X - gmin.X, gmax.Y - gmin.Y, gmax.Z - gmin.Z));
            var shell = Core.SaloonShell.Measure(tris, cmin, cmax);
            _shell = new Vector4(shell.Left, shell.Right, shell.WindowTop, 0f);
            _shellEnds = new Vector4(c.min.z, c.max.z, c.max.y, 0f);
            _pending = Task.Run(() => ComputeMap(cmin, cmax, gmin, gmax, tris, dirs, tone));
        }

        void ReceiveMap()
        {
            if (_pending == null || !_pending.IsCompleted) return;
            var task = _pending;
            _pending = null;
            if (task.IsFaulted) { ModLog.Warn("Interior: falha no mapa: " + task.Exception?.GetBaseException().Message); return; }
            var m = task.Result;
            var colors = new Color[m.Gx * m.Gy * m.Gz];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = new Color(m.Colors[i * 4], m.Colors[i * 4 + 1], m.Colors[i * 4 + 2], m.Colors[i * 4 + 3]);
            if (_vis != null) UnityEngine.Object.Destroy(_vis);
            _vis = new Texture3D(m.Gx, m.Gy, m.Gz, TextureFormat.RGBAHalf, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            _vis.SetPixels(colors);
            _vis.Apply(false, true);
            _material.SetTexture("_BG_Vis", _vis);
            _openness = m.Openness;
            _glassTriangles = m.Triangles;
            ModLog.Info($"Interior: mapa {m.Gx}x{m.Gy}x{m.Gz}, {m.Triangles} triângulos de vidro, {m.GlassPct}% da caixa é vidro, abertura {m.Openness:0.00} ({m.Ms} ms)");
        }

        static bool IsGlass(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                string sh = m.shader.name;
                if (sh == "Glass Reflective" || sh == "BetterGraphics/VehicleGlass" || sh == "Extra/Glass"
                    || sh == "Piglet/MetallicRoughnessBlend" || sh.StartsWith("OneClick Glass", StringComparison.Ordinal))
                    return true;
                if (!sh.Contains("Transparent", StringComparison.OrdinalIgnoreCase)) continue;
                string n = (m.name + " " + r.name).ToLowerInvariant();
                if (n.Contains("vidro") || n.Contains("glass") || n.Contains("window") || n.Contains("janela")) return true;
            }
            return false;
        }

        static void CollectTriangles(Renderer r, Transform bus, List<N3> output)
        {
            Mesh mesh = null;
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null) mesh = mf.sharedMesh;
            else if (r.TryCast<SkinnedMeshRenderer>() is { } sk) mesh = sk.sharedMesh;
            if (mesh == null) return;
            var m = bus.worldToLocalMatrix * r.transform.localToWorldMatrix;
            if (!mesh.isReadable)
            {
                var b = mesh.bounds;
                Vector3 mn = b.min, mx = b.max, ce = b.center, sz = b.size;
                N3[] q;
                if (sz.x <= sz.y && sz.x <= sz.z) q = new[] { Mult(m, ce.x, mn.y, mn.z), Mult(m, ce.x, mx.y, mn.z), Mult(m, ce.x, mx.y, mx.z), Mult(m, ce.x, mn.y, mx.z) };
                else if (sz.z <= sz.y) q = new[] { Mult(m, mn.x, mn.y, ce.z), Mult(m, mx.x, mn.y, ce.z), Mult(m, mx.x, mx.y, ce.z), Mult(m, mn.x, mx.y, ce.z) };
                else q = new[] { Mult(m, mn.x, ce.y, mn.z), Mult(m, mx.x, ce.y, mn.z), Mult(m, mx.x, ce.y, mx.z), Mult(m, mn.x, ce.y, mx.z) };
                output.Add(q[0]); output.Add(q[1]); output.Add(q[2]);
                output.Add(q[0]); output.Add(q[2]); output.Add(q[3]);
                return;
            }
            var v = mesh.vertices;
            var t = mesh.triangles;
            var lv = new N3[v.Length];
            for (int i = 0; i < v.Length; i++) { var p = v[i]; lv[i] = Mult(m, p.x, p.y, p.z); }
            for (int i = 0; i + 2 < t.Length; i += 3) { output.Add(lv[t[i]]); output.Add(lv[t[i + 1]]); output.Add(lv[t[i + 2]]); }
        }

        static N3 Mult(Matrix4x4 m, float x, float y, float z) =>
            new(m.m00 * x + m.m01 * y + m.m02 * z + m.m03, m.m10 * x + m.m11 * y + m.m12 * z + m.m13, m.m20 * x + m.m21 * y + m.m22 * z + m.m23);

        static Vector3[] BuildDirs()
        {
            var dirs = new Vector3[Directions];
            float gold = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < Directions; i++)
            {
                float y = 1f - (i + 0.5f) * 2f / Directions;
                float r = Mathf.Sqrt(1f - y * y);
                dirs[i] = new Vector3(Mathf.Cos(gold * i) * r, y, Mathf.Sin(gold * i) * r);
            }
            return dirs;
        }

        static MapResult ComputeMap(N3 cmin, N3 cmax, N3 gmin, N3 gmax, List<N3> tris, N3[] dirs, float tone)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var tam = cmax - cmin;
            int nx = Math.Max(1, (int)MathF.Ceiling(tam.X / CellSize)), ny = Math.Max(1, (int)MathF.Ceiling(tam.Y / CellSize)), nz = Math.Max(1, (int)MathF.Ceiling(tam.Z / CellSize));
            var faces = new bool[6][];
            faces[0] = new bool[nz * ny]; faces[1] = new bool[nz * ny];
            faces[2] = new bool[nx * nz]; faces[3] = new bool[nx * nz];
            faces[4] = new bool[nx * ny]; faces[5] = new bool[nx * ny];
            int[] width = { nz, nz, nx, nx, nx, nx };
            var center = (cmin + cmax) * 0.5f;
            int nTri = 0;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                N3 a = tris[i], b = tris[i + 1], d = tris[i + 2];
                var n = N3.Cross(b - a, d - a);
                if (n.LengthSquared() < 1e-10f) continue;
                nTri++;
                var mid = (a + b + d) / 3f;
                float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z);
                int axis = ax >= ay && ax >= az ? 0 : ay >= az ? 1 : 2;
                int face = axis * 2 + (Comp(mid, axis) > Comp(center, axis) ? 1 : 0);
                RasterizeTri(Uv(a, face, cmin), Uv(b, face, cmin), Uv(d, face, cmin), faces[face], width[face]);
            }

            var gt = gmax - gmin;
            int gx = Math.Max(2, (int)MathF.Ceiling(gt.X / GridStep)), gy = Math.Max(2, (int)MathF.Ceiling(gt.Y / GridStep)), gz = Math.Max(2, (int)MathF.Ceiling(gt.Z / GridStep));
            var colors = new float[gx * gy * gz * 4];
            double sum = 0;
            for (int z = 0; z < gz; z++)
                for (int y = 0; y < gy; y++)
                    for (int x = 0; x < gx; x++)
                    {
                        var p = gmin + gt * new N3((x + 0.5f) / gx, (y + 0.5f) / gy, (z + 0.5f) / gz);
                        float mean = 0f;
                        var vec = N3.Zero;
                        for (int k = 0; k < dirs.Length; k++)
                            if (HitsGlass(p, dirs[k], cmin, cmax, faces, width)) { mean += 1f; vec += dirs[k]; }
                        mean *= tone / dirs.Length;
                        vec *= 2f * tone / dirs.Length;
                        int o = ((z * gy + y) * gx + x) * 4;
                        colors[o] = vec.X; colors[o + 1] = vec.Y; colors[o + 2] = vec.Z; colors[o + 3] = mean;
                        sum += mean;
                    }
            int glass = 0, total = 0;
            foreach (var f in faces) { total += f.Length; foreach (var b in f) if (b) glass++; }
            return new MapResult
            {
                Gx = gx, Gy = gy, Gz = gz, Triangles = nTri, Colors = colors,
                Openness = (float)(sum / (gx * gy * gz)), GlassPct = 100 * glass / Math.Max(1, total), Ms = sw.ElapsedMilliseconds,
            };
        }

        static float Comp(N3 v, int e) => e == 0 ? v.X : e == 1 ? v.Y : v.Z;

        static N2 Uv(N3 p, int face, N3 cmin)
        {
            var q = (p - cmin) / CellSize;
            return (face >> 1) switch
            {
                0 => new(q.Z, q.Y),
                1 => new(q.X, q.Z),
                _ => new(q.X, q.Y),
            };
        }

        static void RasterizeTri(N2 a, N2 b, N2 d, bool[] f, int w)
        {
            int h = f.Length / w;
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, d.X)))), x1 = Math.Min(w - 1, (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, d.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, d.Y)))), y1 = Math.Min(h - 1, (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, d.Y))));
            float area = Cross2(b - a, d - a);
            if (MathF.Abs(area) < 1e-6f) return;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new N2(x + 0.5f, y + 0.5f);
                    float w0 = Cross2(b - p, d - p) / area, w1 = Cross2(d - p, a - p) / area;
                    if (w0 >= -0.15f && w1 >= -0.15f && 1f - w0 - w1 >= -0.15f) f[y * w + x] = true;
                }
        }

        static float Cross2(N2 a, N2 b) => a.X * b.Y - a.Y * b.X;

        static bool HitsGlass(N3 p, N3 d, N3 cmin, N3 cmax, bool[][] faces, int[] width)
        {
            float best = float.MaxValue;
            int face = -1;
            for (int e = 0; e < 3; e++)
            {
                float de = Comp(d, e);
                if (MathF.Abs(de) < 1e-6f) continue;
                float t = ((de > 0f ? Comp(cmax, e) : Comp(cmin, e)) - Comp(p, e)) / de;
                if (t >= 0f && t < best) { best = t; face = e * 2 + (de > 0f ? 1 : 0); }
            }
            if (face < 0) return false;
            var uv = Uv(p + d * best, face, cmin);
            var f = faces[face];
            int w = width[face], h = f.Length / w;
            int x = Math.Clamp((int)uv.X, 0, w - 1), y = Math.Clamp((int)uv.Y, 0, h - 1);
            return f[y * w + x];
        }

        public string Describe() => _tier == ModuleTier.Off
            ? "desligado"
            : $"{_tier}: {(ExtraBus.IsActive ? "Extra (grade ativa)" : _buffer != null ? "ativo" : "sem passe")}, mapa {(_vis != null ? $"{_vis.width}x{_vis.height}x{_vis.depth}" : "-")}, {_glassTriangles} triângulos, abertura {_openness:0.00}";
    }
}
