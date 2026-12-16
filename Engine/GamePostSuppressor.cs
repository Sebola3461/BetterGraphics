using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // Desliga a pilha de efeitos do próprio jogo para o pós do mod ser o único (dono do PostStack):
    //  - volumes PPv2 do jogo (perfis com MotionBlur, Grain, ChromaticAberration, Vignette, AO, SSR, DoF);
    //  - o trocador de perfis por qualidade e o que liga efeito só na chuva, que religariam os volumes;
    //  - filtros de imagem na câmera (SleekRender, SunShafts e os legados).
    // O jogo religa coisas ao mudar opção, clima ou câmera, por isso a vigia; as buscas na cena inteira são
    // espaçadas e uma por vez (na 2.0, varrer tudo a cada segundo custava ~13 ms).
    internal sealed class GamePostSuppressor
    {
        const float CameraCheckIntervalS = 1f;
        const float SceneScanIntervalS = 3f;

        // Nomes exatos dos filtros que existem no jogo (Assembly-CSharp, Standard Assets e RadiantGI, conferidos no
        // dump.cs): comparar por pedaço do nome desligaria componente de outro mod na mesma câmera.
        static readonly HashSet<string> CameraFilters = new(StringComparer.Ordinal)
        {
            "SleekRenderPostProcess", "Beautify", "PostFrameCompositor", "RadiantGlobalIllumination",
            "RadiantGlobalIlluminationComparer", "EnviroLightShafts", "EnviroFog",
            "Grayscale", "SimpleLUT", "SunShafts", "Bloom", "BloomAndFlares", "BloomOptimized",
            "VignetteAndChromaticAberration", "Antialiasing", "MotionBlur", "CameraMotionBlur", "BlurOptimized",
            "ScreenSpaceAmbientOcclusion", "ScreenSpaceAmbientObscurance", "CreaseShading",
            "DepthOfField", "DepthOfFieldDeprecated", "TiltShift", "Tonemapping", "Fisheye", "Twirl", "Vortex",
            "ContrastEnhance", "ColorCorrectionCurves", "ColorCorrectionLookup", "ColorCorrectionRamp",
            "SepiaTone", "NoiseAndGrain", "GlobalFog", "ScreenOverlay", "EdgeDetection",
        };

        readonly Dictionary<IntPtr, Behaviour> _disabled = new();
        UnityEngine.UI.Image _darkCanvas;
        bool _darkCanvasWasEnabled;
        PostProcessVolume _own;
        float _nextCameraCheck, _nextSceneScan;
        int _scanStep;

        internal int DisabledCount => _disabled.Count;

        internal void Begin(PostProcessVolume own)
        {
            _own = own;
            NativeConflictPatches.SuppressPost = true;
            EnforceNoGameVisualEffects();
            _nextCameraCheck = _nextSceneScan = 0f;
            for (int step = 0; step < 3; step++) ScanScene(step);
            SuppressDarkCanvas();
        }

        internal void Maintain(Camera camera)
        {
            float now = Time.unscaledTime;
            if (now >= _nextCameraCheck)
            {
                _nextCameraCheck = now + CameraCheckIntervalS;
                EnforceNoGameVisualEffects();
                if (camera != null) DisableCameraFilters(camera);
                SuppressDarkCanvas();
                KeepDisabled();
            }
            if (now < _nextSceneScan) return;
            _nextSceneScan = now + SceneScanIntervalS;
            ScanScene(_scanStep);
            _scanStep = (_scanStep + 1) % 3;
        }

        // O mod segura os efeitos do jogo só em memória: as preferências do jogador (MepPrefs) não são tocadas, e ao desligar
        // o jogo relê delas a escolha dele.
        static bool _holdingGameEffects;
        static bool _warnedEnforceFailure;
        static Settings _settings;
        static readonly Dictionary<IntPtr, Behaviour> _gameDisabled = new();

        internal static void UseSettings(Settings settings) => _settings = settings;

        // Mantém o sistema nativo de efeitos visuais do jogo (perfil PPv2 em partida, Beautify, Sleek) sem efeito enquanto o
        // mod estiver ligado. Os prefixos de NativeConflictPatches impedem o jogo de reaplicar a escolha até o mod desligar.
        internal static void EnforceNoGameVisualEffects()
        {
            try
            {
                RestoreOldVersionPrefsOnce();
                _holdingGameEffects = true;
                if (Il2Cpp.MepMobileControls.usarEfeitos != Il2Cpp.MepMobileControls.tiposEfeios.Nenhum)
                    Il2Cpp.MepMobileControls.usarEfeitos = Il2Cpp.MepMobileControls.tiposEfeios.Nenhum;
                var ctrl = Il2Cpp.MepMobileControls.instance;
                if (ctrl == null) return;
                ctrl.categoriaEfeitoAplicada = (Il2Cpp.MepMobileControls.categoriasEfeitos)(-1);
                DisableGame(ctrl.volumeEfeitosV2);
                DisableGame(ctrl.scriptBeautify);
                DisableGame(ctrl.scriptSleek);
            }
            catch (Exception e)
            {
                if (_warnedEnforceFailure) return;
                _warnedEnforceFailure = true;
                ModLog.Warn("Pós: falha ao segurar os efeitos do jogo: " + e.Message);
            }
        }

        static void DisableGame(Behaviour behaviour)
        {
            if (behaviour == null || !behaviour.enabled) return;
            behaviour.enabled = false;
            _gameDisabled[behaviour.Pointer] = behaviour;
        }

        // Uma vez por instalação: quem rodou a 3.1 ficou com "Nenhum efeito" gravado, e sem a escolha original não há o
        // que devolver; volta ao pós padrão do jogo.
        static void RestoreOldVersionPrefsOnce()
        {
            if (_settings == null || _settings.GameEffectsMigrated.Value || !Il2Cpp.MepPrefs.hasInitialized) return;
            var prefs = new GameEffectPrefs(
                Il2Cpp.MepPrefs.GetInt("usarEfeitos", 0),
                Il2Cpp.MepPrefs.GetInt("categoriaEfeitoAplicada", GameEffectsMigration.GameEffectsDefaultCategory),
                Il2Cpp.MepPrefs.GetInt("usarAmpBloom", 0),
                Il2Cpp.MepPrefs.GetBool("AATgEfeitoBloom", false),
                Il2Cpp.MepPrefs.GetBool("AATgEfeitoAO", false),
                Il2Cpp.MepPrefs.GetBool("AATgEfeitoMotionBlur", false),
                Il2Cpp.MepPrefs.GetBool("AATgEfeitoSSR", false));
            if (GameEffectsMigration.ShouldRestore(prefs, _settings.RanBefore, alreadyMigrated: false))
            {
                Il2Cpp.MepPrefs.SetInt("usarEfeitos", GameEffectsMigration.GameEffectsPostProcessingV2);
                Il2Cpp.MepPrefs.SetInt("categoriaEfeitoAplicada", GameEffectsMigration.GameEffectsDefaultCategory);
                Il2Cpp.MepPrefs.SaveNow();
                ModLog.Info("Pós: efeitos do jogo voltaram ao padrão (a versão 3.1 tinha gravado 'Nenhum efeito')");
            }
            _settings.GameEffectsMigrated.Value = true;
        }

        // Ao desligar o mod: religa o que EnforceNoGameVisualEffects desligou e pede ao jogo para reaplicar o efeito
        // escolhido nas opções (perfil, filtros da câmera, bloom), o que ficou pulado enquanto o mod estava ligado.
        internal static void RestoreGameEffects()
        {
            if (!_holdingGameEffects) return;
            _holdingGameEffects = false;
            try
            {
                foreach (var behaviour in _gameDisabled.Values)
                    if (behaviour != null) behaviour.enabled = true;
                _gameDisabled.Clear();
                // O jogo guarda a escolha só no MepPrefs; CarregaEfeitoEscolhido lê dele a categoria e só age com PPv2.
                Il2Cpp.MepMobileControls.usarEfeitos = (Il2Cpp.MepMobileControls.tiposEfeios)Il2Cpp.MepPrefs.GetInt("usarEfeitos", 0);
                var ctrl = Il2Cpp.MepMobileControls.instance;
                if (ctrl != null) ctrl.CarregaEfeitoEscolhido();
                ModLog.Info("Pós: efeitos do jogo devolvidos");
            }
            catch (Exception e) { ModLog.Warn("Pós: falha ao devolver os efeitos do jogo: " + e.Message); }
        }

        internal void RestoreAll()
        {
            NativeConflictPatches.SuppressPost = false;
            foreach (var behaviour in _disabled.Values)
                if (behaviour != null) behaviour.enabled = true;
            _disabled.Clear();
            if (_darkCanvas != null)
            {
                _darkCanvas.enabled = _darkCanvasWasEnabled;
                _darkCanvas = null;
            }
        }

        void SuppressDarkCanvas()
        {
            var ctrl = Il2Cpp.MepMobileControls.instance;
            var img = ctrl != null ? ctrl.imgCanvasEscuridao : null;
            if (img == null) return;
            if (_darkCanvas != img)
            {
                _darkCanvas = img;
                _darkCanvasWasEnabled = img.enabled;
            }
            if (img.enabled) img.enabled = false;
        }

        void ScanScene(int step)
        {
            switch (step)
            {
                case 0:
                    // Inativos também: um volume que o jogo ativa depois já nasce desligado, sem vazar o que o volume
                    // do mod não sobrescreve (sujeira do bloom, distorção de lente).
                    foreach (var volume in UnityEngine.Object.FindObjectsOfType<PostProcessVolume>(true))
                        if (volume != _own) Disable(volume);
                    break;
                case 1:
                    foreach (var swapper in UnityEngine.Object.FindObjectsOfType<Il2Cpp.TrocaPostProcessingRuntime>()) Disable(swapper);
                    break;
                default:
                    foreach (var rainOnly in UnityEngine.Object.FindObjectsOfType<Il2Cpp.AtivaPostProcessSoComChuva>()) Disable(rainOnly);
                    break;
            }
        }

        void DisableCameraFilters(Camera camera)
        {
            foreach (var behaviour in camera.GetComponents<Behaviour>())
            {
                if (behaviour == null || !behaviour.enabled) continue;
                if (CameraFilters.Contains(behaviour.GetIl2CppType().Name)) Disable(behaviour);
            }
        }

        void Disable(Behaviour behaviour)
        {
            if (behaviour == null || !behaviour.enabled) return;
            behaviour.enabled = false;
            _disabled[behaviour.Pointer] = behaviour;
        }

        void KeepDisabled()
        {
            foreach (var behaviour in _disabled.Values)
                if (behaviour != null && behaviour.enabled) behaviour.enabled = false;
        }
    }
}
