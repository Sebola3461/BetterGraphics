using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Névoa por perspectiva aérea (shader AerialFog da 2.0, passe 1) na câmera do jogo, antes dos efeitos de imagem
    // opacos: as nuvens e a luz volumétrica do Enviro ficam por cima. A tabela (passe 0) sai da PhysicalSky.
    // As nuvens do Enviro entram nos efeitos opacos; o passe 2 roda depois deles e trata só os pixels de céu.
    internal sealed class AerialFog
    {
        const CameraEvent Event = CameraEvent.BeforeImageEffectsOpaque;
        const CameraEvent CloudEvent = CameraEvent.AfterImageEffectsOpaque;
        const float CloudBaseKm = 1.5f;
        static readonly int CloudSourceId = Shader.PropertyToID("_BG_CloudSource");
        static readonly int CloudParamsId = Shader.PropertyToID("_BG_CloudParams");

        Material _material;
        Mesh _screen;
        CommandBuffer _buffer, _cloudBuffer;
        Camera _camera, _cloudCamera;
        Camera.CameraCallback _preRender;

        internal Material Material => _material;

        internal bool Prepare()
        {
            if (_material != null) return true;
            var shader = ShaderPackage.Load("AerialFog");
            if (shader == null) return false;
            _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            return true;
        }

        // Só em deferred: o passe lê a profundidade do G-buffer.
        // day: 1 de dia, 0 de noite; à noite as nuvens ficam como o Enviro as deixa.
        internal void Frame(bool on, Camera camera, float cloudLight, float cloudHaze, float day)
        {
            if (!on || _material == null || camera == null || camera.actualRenderingPath != RenderingPath.DeferredShading) { Remove(); return; }
            Attach(camera);
            UpdateMatrix(camera);
            if (day * Mathf.Max(cloudLight, cloudHaze) <= 0.001f) { RemoveClouds(); return; }
            _material.SetVector(CloudParamsId, new Vector4(cloudLight, cloudHaze, CloudBaseKm, day));
            AttachClouds(camera);
        }

        void UpdateMatrix(Camera camera)
        {
            var viewProjection = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
            _material.SetMatrix("_BG_FogInvViewProj", viewProjection.inverse);
        }

        void OnPreRender(Camera camera)
        {
            // No OnPreRender a matriz de projeção já inclui o jitter do TAA aplicado no OnPreCull do PPv2.
            if (camera == _camera && _material != null) UpdateMatrix(camera);
        }

        void Attach(Camera camera)
        {
            if (camera == _camera && _buffer != null) return;
            Remove();
            _screen ??= FullScreenTriangle();
            _buffer = new CommandBuffer { name = "BetterGraphics AerialFog" };
            _buffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            _buffer.DrawMesh(_screen, Matrix4x4.identity, _material, 0, 1);
            camera.AddCommandBuffer(Event, _buffer);
            _camera = camera;
            _preRender ??= (Camera.CameraCallback)OnPreRender;
            try { Camera.onPreRender += _preRender; } catch { }
        }

        void AttachClouds(Camera camera)
        {
            if (camera == _cloudCamera && _cloudBuffer != null) return;
            RemoveClouds();
            _cloudBuffer = new CommandBuffer { name = "BetterGraphics Clouds" };
            _cloudBuffer.GetTemporaryRT(CloudSourceId, -1, -1, 0, FilterMode.Point, RenderTextureFormat.DefaultHDR);
            _cloudBuffer.Blit(BuiltinRenderTextureType.CameraTarget, CloudSourceId);
            _cloudBuffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            _cloudBuffer.DrawMesh(_screen, Matrix4x4.identity, _material, 0, 2);
            _cloudBuffer.ReleaseTemporaryRT(CloudSourceId);
            camera.AddCommandBuffer(CloudEvent, _cloudBuffer);
            _cloudCamera = camera;
        }

        static Mesh FullScreenTriangle()
        {
            var mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(3f, -1f, 0f), new Vector3(-1f, 3f, 0f) };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            return mesh;
        }

        void RemoveClouds()
        {
            if (_cloudBuffer != null && _cloudCamera != null) _cloudCamera.RemoveCommandBuffer(CloudEvent, _cloudBuffer);
            _cloudBuffer?.Release();
            _cloudBuffer = null;
            _cloudCamera = null;
        }

        internal void Remove()
        {
            RemoveClouds();
            if (_preRender != null) try { Camera.onPreRender -= _preRender; } catch { }
            // A câmera pode ter sido destruída na troca de cena; aí o buffer já foi junto.
            if (_buffer != null && _camera != null) _camera.RemoveCommandBuffer(Event, _buffer);
            // Sem Release a memória nativa de cada buffer ficava para trás a cada troca de câmera ou de cena.
            _buffer?.Release();
            _buffer = null;
            _camera = null;
        }
    }
}
