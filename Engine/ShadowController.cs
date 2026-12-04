using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Controla a qualidade, distância, cascatas e projeção das sombras da Unity e o bias do sol/lua, devolvendo tudo
    // ao estado original ao desligar. Junto com NativeConflictPatches.SuppressShadows, impede que o jogo apague as
    // sombras à noite (usarSombrasDeNoite) ou reduza a distância ao trocar opções.
    internal sealed class ShadowController
    {
        bool _savedQuality;
        ShadowQuality _origShadows;
        ShadowResolution _origResolution;
        ShadowProjection _origProjection;
        int _origCascades;
        Vector3 _origSplits;
        float _origDistance;

        Light _dirLight;
        LightShadows _origDirShadows;
        float _origBias, _origNormalBias;
        bool _dirSaved;

        internal void Apply(ModuleTier tier, float distanceScale)
        {
            if (!_savedQuality)
            {
                _origShadows = QualitySettings.shadows;
                _origResolution = QualitySettings.shadowResolution;
                _origProjection = QualitySettings.shadowProjection;
                _origCascades = QualitySettings.shadowCascades;
                _origSplits = QualitySettings.shadowCascade4Split;
                _origDistance = QualitySettings.shadowDistance;
                _savedQuality = true;
            }

            NativeConflictPatches.SuppressShadows = true;

            switch (tier)
            {
                case ModuleTier.Ultra:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
                    QualitySettings.shadowCascades = 4;
                    QualitySettings.shadowCascade4Split = new Vector3(0.045f, 0.14f, 0.38f);
                    QualitySettings.shadowDistance = 220f * distanceScale;
                    break;
                case ModuleTier.High:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = ShadowResolution.High;
                    QualitySettings.shadowCascades = 4;
                    QualitySettings.shadowCascade4Split = new Vector3(0.055f, 0.17f, 0.43f);
                    QualitySettings.shadowDistance = 160f * distanceScale;
                    break;
                case ModuleTier.Medium:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowResolution = ShadowResolution.Medium;
                    QualitySettings.shadowCascades = 2;
                    QualitySettings.shadowCascade2Split = 0.25f;
                    QualitySettings.shadowDistance = 105f * distanceScale;
                    break;
                default:
                    QualitySettings.shadows = ShadowQuality.HardOnly;
                    QualitySettings.shadowResolution = ShadowResolution.Low;
                    QualitySettings.shadowCascades = 2;
                    QualitySettings.shadowCascade2Split = 0.25f;
                    QualitySettings.shadowDistance = 65f * distanceScale;
                    break;
            }
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            ApplyDirectional(tier);
        }

        internal void Maintain(ModuleTier tier, float distanceScale)
        {
            ApplyDirectional(tier);
            if (_savedQuality && QualitySettings.shadowProjection != ShadowProjection.StableFit)
                Apply(tier, distanceScale);
        }

        void ApplyDirectional(ModuleTier tier)
        {
            var sky = EnviroSun.Sky;
            var sun = sky != null && sky.Components != null && sky.Components.DirectLight != null
                ? sky.Components.DirectLight.GetComponent<Light>()
                : RenderSettings.sun;
            if (sun == null) return;
            if (_dirLight != sun)
            {
                RestoreDirectional();
                _dirLight = sun;
                _origDirShadows = sun.shadows;
                _origBias = sun.shadowBias;
                _origNormalBias = sun.shadowNormalBias;
                _dirSaved = true;
            }
            var targetShadows = tier >= ModuleTier.Medium ? LightShadows.Soft : LightShadows.Hard;
            if (sun.shadows != targetShadows) sun.shadows = targetShadows;
            sun.shadowBias = 0.025f;
            sun.shadowNormalBias = 0.35f;
        }

        internal void Restore()
        {
            NativeConflictPatches.SuppressShadows = false;
            RestoreDirectional();
            if (!_savedQuality) return;
            QualitySettings.shadows = _origShadows;
            QualitySettings.shadowResolution = _origResolution;
            QualitySettings.shadowProjection = _origProjection;
            QualitySettings.shadowCascades = _origCascades;
            QualitySettings.shadowCascade4Split = _origSplits;
            QualitySettings.shadowDistance = _origDistance;
            _savedQuality = false;
        }

        void RestoreDirectional()
        {
            if (_dirSaved && _dirLight != null)
            {
                _dirLight.shadows = _origDirShadows;
                _dirLight.shadowBias = _origBias;
                _dirLight.shadowNormalBias = _origNormalBias;
            }
            _dirLight = null;
            _dirSaved = false;
        }
    }
}
