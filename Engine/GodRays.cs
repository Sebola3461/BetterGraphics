using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Contraluz (GodRays.shader) na câmera principal em AfterForwardAlpha: feixes em meia resolução e brilho Mie do ar.
    // Substitui o dirVolumeLighting do Enviro, que clareava peças do ônibus de costas para o sol; aqui nada é somado
    // nos primeiros metros da câmera.
    internal sealed class GodRays
    {
        const CameraEvent Event = CameraEvent.AfterForwardAlpha;
        // Distância em que o ar acende 63% do brilho e faixa (m) em que o corte perto da câmera abre.
        const float AirDistanceM = 350f, NearCutStartM = 15f, NearCutEndM = 45f;
        static readonly int SourceId = Shader.PropertyToID("_BG_GR_Source");
        static readonly int MaskId = Shader.PropertyToID("_BG_GR_Mask");
        static readonly int ShaftsId = Shader.PropertyToID("_BG_GR_Shafts");
        static readonly int SunPosId = Shader.PropertyToID("_BG_GR_SunPos");
        static readonly int InvViewProjId = Shader.PropertyToID("_BG_GR_InvViewProj");

        Material _material;
        Mesh _screen;
        CommandBuffer _buffer;
        Camera _camera;
        Camera.CameraCallback _preRender;
        Vector3 _sunDir;
        int _builtW, _builtH;

        internal bool Prepare()
        {
            if (_material != null) return true;
            var shader = ShaderPackage.Load("GodRays");
            if (shader == null) return false;
            _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            _material.SetVector("_BG_GR_Distance", new Vector4(AirDistanceM, NearCutStartM, NearCutEndM, 0f));
            return true;
        }

        // sunColor: cor da luz do sol na cena; glowColor: cor do sol atravessando o ar, já na escala do céu.
        internal void Frame(bool on, Camera camera, Vector3 sunDir, Vector3 sunColor, Vector3 glowColor, float cover, float rays, float glow, bool interiorZone)
        {
            if (!on || _material == null || camera == null || (rays <= 0.005f && glow <= 0.005f) || interiorZone)
            {
                Remove();
                return;
            }

            // Sol abaixo do horizonte, atrás da câmera ou coberto por tempestade: sem custo de GPU.
            float sunElev = Mathf.Asin(Mathf.Clamp(sunDir.y, -1f, 1f)) * Mathf.Rad2Deg;
            float elevVis = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.5f, 3.5f, sunElev));
            float facing = Vector3.Dot(camera.transform.forward, sunDir);
            float facingVis = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.45f, facing));
            float skyOpen = Mathf.Clamp01(1f - cover * 0.92f);
            float visible = elevVis * facingVis * skyOpen;
            if (visible * Mathf.Max(rays, glow) <= 0.004f)
            {
                Remove();
                return;
            }

            // Mais expressivo na hora dourada / sol baixo e mais discreto ao meio-dia.
            float lowSun = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 35f, sunElev));
            float lowSunBoost = Mathf.Lerp(0.55f, 1.35f, lowSun);
            float threshold = Mathf.Lerp(0.45f, 0.18f, lowSun);
            float aspect = camera.pixelHeight > 0 ? (float)camera.pixelWidth / camera.pixelHeight : camera.aspect;

            _sunDir = sunDir;
            _material.SetVector("_BG_GR_Params", new Vector4(rays * visible * lowSunBoost, glow * visible * lowSunBoost, aspect, threshold));
            _material.SetVector("_BG_GR_Color", new Vector4(sunColor.x, sunColor.y, sunColor.z, 1f));
            _material.SetVector("_BG_GR_GlowColor", new Vector4(glowColor.x, glowColor.y, glowColor.z, 0f));

            Attach(camera);
            UpdateView(camera);
        }

        void UpdateView(Camera camera)
        {
            var vp = camera.WorldToViewportPoint(camera.transform.position + _sunDir * 1000f);
            _material.SetVector(SunPosId, new Vector4(vp.x, vp.y, vp.z > 0f ? 1f : 0f, 0f));
            var viewProjection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            _material.SetMatrix(InvViewProjId, viewProjection.inverse);
        }

        // Frame roda no gancho do Enviro, antes de a câmera do jogo terminar de andar no quadro: a posição do sol e a
        // matriz se repetem aqui, com a câmera já no lugar.
        void OnPreRender(Camera camera)
        {
            if (camera == _camera && _material != null) UpdateView(camera);
        }

        void Attach(Camera camera)
        {
            int w = Mathf.Max(64, camera.pixelWidth / 2);
            int h = Mathf.Max(64, camera.pixelHeight / 2);
            if (camera == _camera && _buffer != null && _builtW == w && _builtH == h) return;
            Remove();

            _screen ??= FullScreenTriangle();
            _buffer = new CommandBuffer { name = "BetterGraphics GodRays" };
            _buffer.GetTemporaryRT(SourceId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            _buffer.GetTemporaryRT(MaskId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            _buffer.GetTemporaryRT(ShaftsId, w, h, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);

            _buffer.Blit(BuiltinRenderTextureType.CameraTarget, SourceId);

            _buffer.SetRenderTarget(MaskId);
            _buffer.DrawMesh(_screen, Matrix4x4.identity, _material, 0, 0);

            _buffer.SetRenderTarget(ShaftsId);
            _buffer.DrawMesh(_screen, Matrix4x4.identity, _material, 0, 1);

            _buffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            _buffer.DrawMesh(_screen, Matrix4x4.identity, _material, 0, 2);

            _buffer.ReleaseTemporaryRT(SourceId);
            _buffer.ReleaseTemporaryRT(MaskId);
            _buffer.ReleaseTemporaryRT(ShaftsId);

            camera.AddCommandBuffer(Event, _buffer);
            _camera = camera;
            _builtW = w;
            _builtH = h;
            _preRender ??= (Camera.CameraCallback)OnPreRender;
            try { Camera.onPreRender += _preRender; } catch { }
        }

        static Mesh FullScreenTriangle()
        {
            var mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return mesh;
        }

        internal void Remove()
        {
            if (_preRender != null) try { Camera.onPreRender -= _preRender; } catch { }
            if (_buffer != null && _camera != null) _camera.RemoveCommandBuffer(Event, _buffer);
            _buffer?.Release();
            _buffer = null;
            _camera = null;
            _builtW = _builtH = 0;
        }
    }
}
