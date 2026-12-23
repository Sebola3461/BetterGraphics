using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Câmera principal em deferred + HDR (decisão do DESENHO-3.0): os módulos mexem no G-buffer, milhares de postes
    // não viram um passe por objeto, e sem HDR não há exposição nem curva de tom. Medido na E0: na qualidade 6 o
    // próprio jogo já roda a câmera da partida em deferred + HDR; numa qualidade em que não rode, o mod liga. O nível
    // Low mantém o caminho do jogo (preset Muito Baixo, orçamento de 2 fps) e só garante o HDR.
    // As câmeras dos retrovisores também passam a HDR (MirrorSurfaces); a do GPS não é tocada.
    internal sealed class CameraModule : IGraphicsModule
    {
        const float CheckIntervalS = 1f;

        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.RenderPath, Core.Effects.HdrBuffer };

        Camera _camera;
        RenderingPath _originalPath, _appliedPath;
        bool _originalHdr;
        ModuleTier _tier;
        float _nextCheck;
        bool _reportedOverride;
        readonly MirrorSurfaces _mirrors = new();

        public string Id => ModuleIds.Camera;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            _tier = tier;
            Retarget();
        }

        public void Disable()
        {
            Release();
            _mirrors.Release();
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & (GameStateChange.Camera | GameStateChange.Scene | GameStateChange.Phase)) != 0) Retarget();
        }

        // Vigia barata. Se o jogo trocar caminho ou HDR com o mod ligado (o jogador mudou a qualidade gráfica, por
        // exemplo), o valor novo passa a ser o original: desligar tem de devolver o que o jogo pediu por último.
        public void Tick()
        {
            if (Sdk.Fase == Fase.Dirigindo && GameplayCamera.Current != null) _mirrors.Tick();
            else _mirrors.Release();
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + CheckIntervalS;
            if (_camera == null || Sdk.Fase != Fase.Dirigindo) { Retarget(); return; }
            if (_camera.renderingPath == _appliedPath && _camera.allowHDR) return;
            if (_camera.renderingPath != _appliedPath) _originalPath = _camera.renderingPath;
            if (!_camera.allowHDR) _originalHdr = false;
            if (!_reportedOverride) { _reportedOverride = true; ModLog.Info($"Câmera {_camera.name}: o jogo trocou caminho/HDR (agora {_originalPath}, HDR {_originalHdr}); reaplicado"); }
            ApplyTo(_camera);
        }

        RenderingPath DesiredPath => _tier >= ModuleTier.Medium ? RenderingPath.DeferredShading : _originalPath;

        void Retarget()
        {
            var camera = GameplayCamera.Current;
            if (camera == null) Release();
            else Attach(camera);
        }

        void Attach(Camera camera)
        {
            if (_camera != camera)
            {
                Release();
                _camera = camera;
                _originalPath = camera.renderingPath;
                _originalHdr = camera.allowHDR;
                ModLog.Info($"Câmera: {camera.name} (original {_originalPath}, HDR {_originalHdr})");
            }
            ApplyTo(camera);
        }

        void ApplyTo(Camera camera)
        {
            _appliedPath = DesiredPath;
            if (camera.renderingPath != _appliedPath) camera.renderingPath = _appliedPath;
            if (!camera.allowHDR) camera.allowHDR = true;
        }

        void Release()
        {
            if (_camera != null)
            {
                _camera.renderingPath = _originalPath;
                _camera.allowHDR = _originalHdr;
            }
            _camera = null;
        }

        public string Describe() => _camera == null
            ? "sem câmera"
            : $"{_camera.name}: {_camera.actualRenderingPath}, HDR {_camera.allowHDR} (original {_originalPath}, HDR {_originalHdr}), espelhos {_mirrors.Count}";
    }
}
