using System;
using System.Collections.Generic;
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

        // Garante que o sistema nativo de efeitos visuais do jogo (opção "Pós-processamento -> Nenhum efeito",
        // perfil do Unity PPv2 em partida e AmplifyBloom) fique sempre sem nenhum efeito enquanto o mod estiver ligado.
        internal static void EnforceNoGameVisualEffects()
        {
            try
            {
                bool changedPrefs = false;
                if (Il2Cpp.MepPrefs.hasInitialized)
                {
                    if (Il2Cpp.MepPrefs.GetInt("usarEfeitos", 0) != 0)
                    {
                        Il2Cpp.MepPrefs.SetInt("usarEfeitos", 0);
                        changedPrefs = true;
                    }
                    if (Il2Cpp.MepPrefs.GetInt("categoriaEfeitoAplicada", -1) != -1)
                    {
                        Il2Cpp.MepPrefs.SetInt("categoriaEfeitoAplicada", -1);
                        changedPrefs = true;
                    }
                    if (Il2Cpp.MepPrefs.GetInt("usarAmpBloom", 0) != 0)
                    {
                        Il2Cpp.MepPrefs.SetInt("usarAmpBloom", 0);
                        changedPrefs = true;
                    }
                    if (Il2Cpp.MepPrefs.GetBool("AATgEfeitoBloom", false))
                    {
                        Il2Cpp.MepPrefs.SetBool("AATgEfeitoBloom", false);
                        changedPrefs = true;
                    }
                    if (Il2Cpp.MepPrefs.GetBool("AATgEfeitoAO", false))
                    {
                        Il2Cpp.MepPrefs.SetBool("AATgEfeitoAO", false);
                        changedPrefs = true;
                    }
                    if (Il2Cpp.MepPrefs.GetBool("AATgEfeitoMotionBlur", false))
                    {
                        Il2Cpp.MepPrefs.SetBool("AATgEfeitoMotionBlur", false);
                        changedPrefs = true;
                    }
                    if (Il2Cpp.MepPrefs.GetBool("AATgEfeitoSSR", false))
                    {
                        Il2Cpp.MepPrefs.SetBool("AATgEfeitoSSR", false);
                        changedPrefs = true;
                    }
                    if (changedPrefs)
                    {
                        Il2Cpp.MepPrefs.SaveNow();
                        SyncOptionsToggleToNone();
                        ModLog.Info("Pós: efeitos visuais nativos do jogo ajustados para 'Nenhum efeito'");
                    }
                }

                if (Il2Cpp.MepMobileControls.usarEfeitos != Il2Cpp.MepMobileControls.tiposEfeios.Nenhum)
                    Il2Cpp.MepMobileControls.usarEfeitos = Il2Cpp.MepMobileControls.tiposEfeios.Nenhum;

                var ctrl = Il2Cpp.MepMobileControls.instance;
                if (ctrl != null)
                {
                    ctrl.categoriaEfeitoAplicada = (Il2Cpp.MepMobileControls.categoriasEfeitos)(-1);
                    if (ctrl.volumeEfeitosV2 != null && ctrl.volumeEfeitosV2.enabled)
                        ctrl.volumeEfeitosV2.enabled = false;
                    if (ctrl.scriptBeautify != null && ctrl.scriptBeautify.enabled)
                        ctrl.scriptBeautify.enabled = false;
                    if (ctrl.scriptSleek != null && ctrl.scriptSleek.enabled)
                        ctrl.scriptSleek.enabled = false;
                    if (ctrl.toggleEfeitoNenhum != null && !ctrl.toggleEfeitoNenhum.isOn)
                    {
                        if (ctrl.toggleEfeitoDefault != null) ctrl.toggleEfeitoDefault.SetIsOnWithoutNotify(false);
                        if (ctrl.toggleEfeitoLow != null) ctrl.toggleEfeitoLow.SetIsOnWithoutNotify(false);
                        if (ctrl.toggleEfeitoMedium != null) ctrl.toggleEfeitoMedium.SetIsOnWithoutNotify(false);
                        if (ctrl.toggleEfeitoHigh != null) ctrl.toggleEfeitoHigh.SetIsOnWithoutNotify(false);
                        if (ctrl.toggleEfeitoMobile != null) ctrl.toggleEfeitoMobile.SetIsOnWithoutNotify(false);
                        ctrl.toggleEfeitoNenhum.SetIsOnWithoutNotify(true);
                    }
                }
            }
            catch { }
        }

        // Se a tela de opções do jogo estiver aberta (ex.: usuário clicou em predefinição PC Alto/Ultra), sincroniza os
        // toggles originais para "tg nenhum efeito" para refletir imediatamente na interface.
        static void SyncOptionsToggleToNone()
        {
            var noneObj = GameObject.Find("tg nenhum efeito");
            if (noneObj == null) return;
            var noneToggle = noneObj.GetComponent<UnityEngine.UI.Toggle>();
            if (noneToggle != null && !noneToggle.isOn) noneToggle.isOn = true;
            var bloomObj = GameObject.Find("tg bloom glares flares");
            var bloomToggle = bloomObj != null ? bloomObj.GetComponent<UnityEngine.UI.Toggle>() : null;
            if (bloomToggle != null && bloomToggle.isOn) bloomToggle.isOn = false;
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
