using BetterGraphics.Core;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace BetterGraphics.Engine
{
    // Volume global do mod, com prioridade acima dos volumes do jogo. Os efeitos que o mod não quer ficam no perfil
    // com override de desligado: um volume do jogo religado por um script dele não traz MotionBlur ou Grain de volta.
    internal sealed class PostVolume
    {
        const float Priority = 1000f;

        readonly GameObject _object;
        readonly AutoExposure _exposure;
        readonly ColorGrading _grading;
        readonly Bloom _bloom;
        readonly AmbientOcclusion _ao;
        readonly ScreenSpaceReflections _ssr;
        readonly Grain _grain;
        readonly Vignette _vignette;
        readonly DepthOfField _depthOfField;
        const float GrainSize = 1.2f;
        float _blur;

        internal PostProcessVolume Volume { get; }

        PostVolume(GameObject gameObject, PostProcessVolume volume, AutoExposure exposure, ColorGrading grading, Bloom bloom,
            AmbientOcclusion ao, ScreenSpaceReflections ssr, Grain grain, Vignette vignette, DepthOfField depthOfField)
        {
            _grain = grain; _vignette = vignette; _depthOfField = depthOfField;
            _object = gameObject; Volume = volume; _exposure = exposure; _grading = grading; _bloom = bloom; _ao = ao; _ssr = ssr;
        }

        internal static PostVolume Create()
        {
            var gameObject = new GameObject("BetterGraphics_PostVolume");
            Object.DontDestroyOnLoad(gameObject);
            gameObject.SetActive(false);
            var profile = ScriptableObject.CreateInstance<PostProcessProfile>();
            profile.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var exposure = Add<AutoExposure>(profile);
            var grading = Add<ColorGrading>(profile);
            var bloom = Add<Bloom>(profile);
            var ao = Add<AmbientOcclusion>(profile);
            var ssr = Add<ScreenSpaceReflections>(profile);
            PostParameters.Enable(Add<MotionBlur>(profile), false);
            var grain = Add<Grain>(profile);
            PostParameters.Enable(grain, false);
            PostParameters.Enable(Add<ChromaticAberration>(profile), false);
            var vignette = Add<Vignette>(profile);
            PostParameters.Enable(vignette, false);
            var depthOfField = Add<DepthOfField>(profile);
            PostParameters.Enable(depthOfField, false);
            var volume = gameObject.AddComponent<PostProcessVolume>();
            volume.isGlobal = true;
            volume.priority = Priority;
            volume.weight = 1f;
            volume.sharedProfile = profile;
            return new PostVolume(gameObject, volume, exposure, grading, bloom, ao, ssr, grain, vignette, depthOfField);
        }

        static T Add<T>(PostProcessProfile profile) where T : PostProcessEffectSettings =>
            profile.AddSettings(Il2CppType.Of<T>()).Cast<T>();

        internal void Attach(PostProcessLayer layer)
        {
            KeepActive(layer);
        }

        internal void Detach()
        {
            if (_object != null) _object.SetActive(false);
        }

        // O volume só vale para a câmera se estiver numa camada da máscara do PostProcessLayer. Máscara vazia ganha a
        // camada 0 (LayerState devolve a máscara original ao desligar).
        internal void KeepActive(PostProcessLayer layer)
        {
            int mask = layer.volumeLayer.value;
            if (mask == 0) { mask = 1; layer.volumeLayer = mask; }
            int target = FirstLayer(mask);
            if (_object.layer != target) _object.layer = target;
            if (!_object.activeSelf) _object.SetActive(true);
        }

        static int FirstLayer(int mask)
        {
            for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) return i;
            return 0;
        }

        internal void Configure(ModuleTier tier, PostTuning tuning)
        {
            PostParameters.Enable(_exposure, true);
            PostParameters.Set(_exposure.minLuminance, tuning.MinEv);
            PostParameters.Set(_exposure.maxLuminance, tuning.MaxEv);
            PostParameters.Set(_exposure.keyValue, 1f);
            // Para o claro rápido (saindo do túnel), para o escuro mais lento, como o olho.
            PostParameters.Set(_exposure.speedUp, 2.5f);
            PostParameters.Set(_exposure.speedDown, 1f);

            PostParameters.Enable(_grading, true);
            PostParameters.Set(_grading.gradingMode, GradingMode.External);

            bool bloom = tier >= ModuleTier.Medium && tuning.Bloom > 0f;
            PostParameters.Enable(_bloom, bloom);
            PostParameters.Set(_bloom.intensity, tuning.Bloom);
            PostParameters.Set(_bloom.threshold, tuning.BloomThreshold);
            PostParameters.Set(_bloom.softKnee, 0.55f);
            PostParameters.Set(_bloom.diffusion, 6f);
            PostParameters.Set(_bloom.fastMode, tier == ModuleTier.Medium);

            bool ao = tier >= ModuleTier.Medium && tuning.AoIntensity > 0.01f;
            PostParameters.Enable(_ao, ao);
            if (ao)
            {
                // ScalableAO usa pixel shader (Hidden/PostProcessing/ScalableAO) e aceita raio curto para vincos finos
                // do painel, difusores e colunas sem depender de compute shaders externos.
                PostParameters.Set(_ao.mode, AmbientOcclusionMode.ScalableAmbientObscurance);
                PostParameters.Set(_ao.intensity, tuning.AoIntensity);
                PostParameters.Set(_ao.color, new Color(0.02f, 0.03f, 0.05f, 1f));
                PostParameters.Set(_ao.ambientOnly, false);
                PostParameters.Set(_ao.radius, 0.36f);
                PostParameters.Set(_ao.directLightingStrength, 0.25f);
                PostParameters.Set(_ao.quality, tier >= ModuleTier.High ? AmbientOcclusionQuality.High : AmbientOcclusionQuality.Medium);
            }

            bool ssr = tier >= ModuleTier.High && tuning.SsrEnabled;
            PostParameters.Enable(_ssr, ssr);
            if (ssr)
            {
                PostParameters.Set(_ssr.preset, tier >= ModuleTier.Ultra ? ScreenSpaceReflectionPreset.High : ScreenSpaceReflectionPreset.Medium);
                PostParameters.Set(_ssr.resolution, ScreenSpaceReflectionResolution.Downsampled);
                PostParameters.Set(_ssr.maximumMarchDistance, tier >= ModuleTier.Ultra ? 60f : 42f);
                PostParameters.Set(_ssr.distanceFade, 0.6f);
                PostParameters.Set(_ssr.vignette, 0.5f);
                PostParameters.Set(_ssr.thickness, 2f);
            }
        }

        // O bloom da foto se soma ao do perfil, já posto pelo Configure.
        internal void SetPhotoEffects(PhotoLook look, ModuleTier tier, PostTuning tuning)
        {
            float bloom = (tier >= ModuleTier.Medium ? tuning.Bloom : 0f) + (look?.Bloom ?? 0f);
            PostParameters.Enable(_bloom, bloom > 0f);
            PostParameters.Set(_bloom.intensity, bloom);
            float vignette = look?.Vignette ?? 0f;
            PostParameters.Enable(_vignette, vignette > 0f);
            PostParameters.Set(_vignette.intensity, vignette * 0.6f);
            PostParameters.Set(_vignette.smoothness, 0.45f);
            PostParameters.Set(_vignette.color, Color.black);
            float grain = look?.Grain ?? 0f;
            PostParameters.Enable(_grain, grain > 0f);
            PostParameters.Set(_grain.intensity, grain);
            PostParameters.Set(_grain.size, GrainSize);
            PostParameters.Set(_grain.colored, false);
            _blur = look?.Blur ?? 0f;
            PostParameters.Enable(_depthOfField, _blur > 0f);
            PostParameters.Set(_depthOfField.kernelSize, KernelSize.VeryLarge);
            PostParameters.Set(_depthOfField.focalLength, PhotoLens.FocalLengthMm);
        }

        internal void SetGrainScale(int imageScale) => PostParameters.Set(_grain.size, GrainSize * imageScale);

        internal void SetFocus(float distance)
        {
            if (_blur <= 0f) return;
            PostParameters.Set(_depthOfField.focusDistance, distance);
            PostParameters.Set(_depthOfField.aperture, PhotoLens.Aperture(_blur, distance, Screen.height));
        }

        // A adaptação progressiva anda com o deltaTime do jogo: com o tempo congelado a exposição ficaria presa no valor da
        // câmera anterior.
        internal void SetInstantAdaptation(bool instant) =>
            PostParameters.Set(_exposure.eyeAdaptation, instant ? EyeAdaptation.Fixed : EyeAdaptation.Progressive);

        internal void SetPostExposure(float ev) => PostParameters.Set(_grading.postExposure, ev);

        // Na cabine metade da tela é interior escuro e puxava a exposição para cima, estourando a rua pelo para-brisa:
        // lá dentro a medição ignora mais das áreas escuras. Com o sol baixo é o contrário: o céu claro ocupa boa parte
        // da tela e fechava a exposição (céu cinza e primeiro plano apagado, E2b); a medição deixa de fora os claros.
        internal Vector2 StreetMetering { get; private set; } = new(50f, 95f);

        internal void SetMetering(bool inside, float golden, PostTuning tuning)
        {
            StreetMetering = Vector2.Lerp(new Vector2(50f, 95f), tuning.GoldenMetering, golden);
            // Dentro da cabine também limita o topo na hora dourada para o sol visto pela janela não fechar demais a exposição.
            var insideRange = Vector2.Lerp(
                new Vector2(tuning.CabinMetering, 94f),
                new Vector2(Mathf.Max(35f, tuning.GoldenMetering.x), Mathf.Min(82f, tuning.GoldenMetering.y + 7f)),
                golden);
            PostParameters.Set(_exposure.filtering, inside ? insideRange : StreetMetering);
            PostParameters.Set(_ao.radius, inside ? 0.24f : 0.40f);
            PostParameters.Set(_ao.intensity, inside ? Mathf.Min(1.2f, tuning.AoIntensity * 1.1f) : tuning.AoIntensity);
        }

        internal void SetLut(Texture3D lut) => PostParameters.Set(_grading.externalLut, lut);
    }
}
