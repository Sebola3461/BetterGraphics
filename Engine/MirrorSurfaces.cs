using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Retrovisores e tela da câmera de ré. O jogo grava a imagem deles em 8 bits, cortada em 1, e a mostra num material
    // iluminado, o que não serve ao céu e ao sol na escala física do mod. A câmera do espelho passa a gravar em HDR e a
    // superfície só emite a imagem: a exposição e a curva da câmera principal agem sobre ela como no resto da cena.
    // A textura do jogo é a fonte do espelho virtual do HUD e recebe a imagem já revelada.
    internal sealed class MirrorSurfaces
    {
        sealed class Mirror
        {
            internal Camera Camera;
            internal bool OriginalHdr;
            internal RenderTexture GameTexture, HdrTexture;
            internal readonly List<(Material Material, Shader OriginalShader)> Surfaces = new();
            internal readonly List<Renderer> Renderers = new();
        }

        const float CheckIntervalS = 1f;
        // Procurar a superfície percorre todas as peças do ônibus; num que não tem espelho no modelo, a busca para.
        const int MaxSurfaceSearches = 15;
        const int FramesBetweenRenders = 6;
        // Fração da tela além da borda: o centro do vidro pode estar fora do quadro com parte dele ainda visível.
        const float ScreenMargin = 0.1f;
        const string DevelopShader = "MirrorDevelop";
        const string SurfaceShader = "MirrorSurface";

        static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        readonly List<Mirror> _mirrors = new();
        Shader _surface;
        Material _develop;
        bool _unavailable;
        float _nextCheck;
        int _searchedGeneration = -1, _searches, _nextIdle;

        internal int Count => _mirrors.Count;

        internal void Tick()
        {
            if (_unavailable) return;
            if (Time.unscaledTime >= _nextCheck)
            {
                _nextCheck = Time.unscaledTime + CheckIntervalS;
                Refresh();
            }
            foreach (var mirror in _mirrors)
                if (mirror.Camera != null && mirror.Camera.isActiveAndEnabled && mirror.GameTexture != null) Graphics.Blit(mirror.HdrTexture, mirror.GameTexture, _develop);
            if (_mirrors.Count > 0 && Time.frameCount % FramesBetweenRenders == 0) RenderNextIdle();
        }

        // O jogo só liga a câmera de um espelho quando o objeto dela cai dentro da tela. Em ônibus em que ela fica longe do
        // vidro, o espelho aparece preto ou parado na última imagem; esses são desenhados aqui, um por vez.
        void RenderNextIdle()
        {
            var view = GameplayCamera.Current;
            if (view == null || !Vista.Interna) return;
            for (int i = 0; i < _mirrors.Count; i++)
            {
                _nextIdle = (_nextIdle + 1) % _mirrors.Count;
                var mirror = _mirrors[_nextIdle];
                if (mirror.Camera == null || mirror.Camera.gameObject.activeInHierarchy) continue;
                if (!IsAllowedByPlayer(mirror.Camera) || !mirror.Renderers.Exists(surface => IsOnScreen(surface, view))) continue;
                RenderIdle(mirror.Camera);
                return;
            }
        }

        static void RenderIdle(Camera camera)
        {
            var owner = camera.gameObject;
            owner.SetActive(true);
            camera.Render();
            owner.SetActive(false);
        }

        static bool IsAllowedByPlayer(Camera camera)
        {
            foreach (var mirror in Veiculo.Espelhos.Todos)
            {
                if (mirror.Camera != camera) continue;
                return mirror.Posicao switch
                {
                    PosicaoEspelho.Esquerdo => Il2Cpp.MepMobileControls.usarEspelhoEsq,
                    PosicaoEspelho.Direito => Il2Cpp.MepMobileControls.usarEspelhoDir,
                    _ => Il2Cpp.MepMobileControls.usarEspelhoMeio,
                };
            }
            return false;
        }

        static bool IsOnScreen(Renderer surface, Camera view)
        {
            if (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy) return false;
            var point = view.WorldToViewportPoint(surface.bounds.center);
            return point.z > 0f && point.x > -ScreenMargin && point.x < 1f + ScreenMargin && point.y > -ScreenMargin && point.y < 1f + ScreenMargin;
        }

        void Refresh()
        {
            for (int i = _mirrors.Count - 1; i >= 0; i--)
            {
                if (IsIntact(_mirrors[i])) continue;
                Restore(_mirrors[i]);
                _mirrors.RemoveAt(i);
                _searches = 0;
            }
            var pending = PendingCameras();
            if (pending.Count == 0 || !MaySearch() || !LoadShaders()) return;
            foreach (var renderer in Veiculo.Objetos.Renderizadores())
                foreach (var material in renderer.sharedMaterials) AdoptSurface(renderer, material, pending);
        }

        List<Camera> PendingCameras()
        {
            var pending = new List<Camera>();
            foreach (var mirror in Veiculo.Espelhos.Todos) AddIfPending(mirror.Camera, pending);
            var controls = Avancado.Controles;
            if (controls != null && controls.camEspRe != null) AddIfPending(controls.camEspRe.GetComponentInChildren<Camera>(true), pending);
            return pending;
        }

        void AddIfPending(Camera camera, List<Camera> pending)
        {
            if (camera != null && camera.targetTexture != null && !_mirrors.Exists(m => m.Camera == camera)) pending.Add(camera);
        }

        bool MaySearch()
        {
            if (_searchedGeneration != Veiculo.Geracao)
            {
                _searchedGeneration = Veiculo.Geracao;
                _searches = 0;
            }
            return _searches++ < MaxSurfaceSearches;
        }

        static bool IsIntact(Mirror mirror) =>
            mirror.Camera != null && mirror.GameTexture != null && mirror.HdrTexture != null
            && mirror.Camera.targetTexture == mirror.HdrTexture
            && mirror.Surfaces.TrueForAll(s => s.Material != null && s.Material.mainTexture == mirror.HdrTexture)
            && mirror.GameTexture.width == mirror.HdrTexture.width && mirror.GameTexture.height == mirror.HdrTexture.height;

        // Ônibus de mod não preenche os materiais de espelho do MEPControlesBus; o que liga a superfície à câmera é a textura.
        void AdoptSurface(Renderer renderer, Material material, List<Camera> pending)
        {
            if (material == null || !material.HasProperty(MainTexId)) return;
            var texture = material.mainTexture;
            if (texture == null) return;
            var adopted = _mirrors.Find(m => m.HdrTexture == texture);
            if (adopted != null)
            {
                if (!adopted.Renderers.Contains(renderer)) adopted.Renderers.Add(renderer);
                return;
            }
            var mirror = _mirrors.Find(m => m.GameTexture == texture);
            if (mirror == null)
            {
                var camera = pending.Find(c => c.targetTexture == texture);
                if (camera == null) return;
                mirror = Adopt(camera);
            }
            mirror.Surfaces.Add((material, material.shader));
            mirror.Renderers.Add(renderer);
            material.shader = _surface;
            material.mainTexture = mirror.HdrTexture;
        }

        Mirror Adopt(Camera camera)
        {
            var gameTexture = camera.targetTexture;
            var mirror = new Mirror { Camera = camera, OriginalHdr = camera.allowHDR, GameTexture = gameTexture, HdrTexture = CreateHdrCopy(gameTexture) };
            camera.targetTexture = mirror.HdrTexture;
            camera.allowHDR = true;
            _mirrors.Add(mirror);
            return mirror;
        }

        bool LoadShaders()
        {
            if (_surface != null && _develop != null) return true;
            _surface = ShaderPackage.Load(SurfaceShader);
            var develop = ShaderPackage.Load(DevelopShader);
            if (_surface == null || develop == null)
            {
                _unavailable = true;
                ModLog.Warn("Espelhos: sem os shaders do mod, ficam como no jogo");
                return false;
            }
            _develop = new Material(develop) { name = "BetterGraphics_MirrorDevelop", hideFlags = HideFlags.DontUnloadUnusedAsset };
            return true;
        }

        static RenderTexture CreateHdrCopy(RenderTexture source)
        {
            var copy = new RenderTexture(source.width, source.height, source.depth, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "BetterGraphics_" + source.name,
                filterMode = source.filterMode,
                wrapMode = source.wrapMode,
                anisoLevel = source.anisoLevel,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            copy.Create();
            return copy;
        }

        internal void Release()
        {
            foreach (var mirror in _mirrors) Restore(mirror);
            _mirrors.Clear();
            _nextCheck = 0f;
            _searches = 0;
        }

        // Quem lê renderer.materials faz a Unity trocar o material por uma cópia, que não está na lista do espelho.
        static void RestoreCopies(Mirror mirror)
        {
            if (mirror.Surfaces.Count == 0) return;
            foreach (var renderer in Veiculo.Objetos.Renderizadores())
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.HasProperty(MainTexId) && material.mainTexture == mirror.HdrTexture)
                        RestoreSurface(material, mirror.Surfaces[0].OriginalShader, mirror);
        }

        static void RestoreSurface(Material material, Shader originalShader, Mirror mirror)
        {
            if (material == null) return;
            if (material.mainTexture == mirror.HdrTexture) material.mainTexture = mirror.GameTexture;
            material.shader = originalShader;
        }

        // Só devolve o que ainda é do mod: se o jogo já trocou a textura por conta própria, vale a dele.
        static void Restore(Mirror mirror)
        {
            if (mirror.Camera != null)
            {
                if (mirror.Camera.targetTexture == mirror.HdrTexture) mirror.Camera.targetTexture = mirror.GameTexture;
                mirror.Camera.allowHDR = mirror.OriginalHdr;
            }
            foreach (var (material, originalShader) in mirror.Surfaces) RestoreSurface(material, originalShader, mirror);
            if (mirror.HdrTexture == null) return;
            RestoreCopies(mirror);
            mirror.HdrTexture.Release();
            UnityEngine.Object.Destroy(mirror.HdrTexture);
        }
    }
}
