using Il2Cpp;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Nuvens, névoa e tons que o Enviro aproxima do clima multiplicando por Time.deltaTime. Com o tempo parado ele nunca
    // chega lá, nem com SetWeatherOverwrite, e os valores precisam ser escritos direto.
    internal sealed class SkyValues
    {
        readonly EnviroWeatherCloudsConfig _clouds = new();
        Color _skyTint, _lightTint, _fogTint;
        float _fogDensity, _fogStart, _fogEnd, _heightDensity, _skyFogHeight, _skyFogStrength, _scattering, _sunBlocking;

        internal static SkyValues Read(EnviroSky sky)
        {
            var values = new SkyValues
            {
                _skyTint = sky.currentWeatherSkyMod, _lightTint = sky.currentWeatherLightMod, _fogTint = sky.currentWeatherFogMod,
                _fogDensity = RenderSettings.fogDensity, _fogStart = RenderSettings.fogStartDistance, _fogEnd = RenderSettings.fogEndDistance,
                _heightDensity = sky.fogSettings.heightDensity, _skyFogHeight = sky.Fog.skyFogHeight, _skyFogStrength = sky.Fog.skyFogStrength,
                _scattering = sky.Fog.scatteringStrenght, _sunBlocking = sky.Fog.sunBlocking,
            };
            CopyClouds(sky.cloudsConfig, values._clouds);
            return values;
        }

        internal static void Settle(EnviroSky sky, EnviroWeatherPreset preset)
        {
            float solarTime = sky.GameTime.solarTime;
            CopyClouds(preset.cloudsConfig, sky.cloudsConfig);
            sky.currentWeatherSkyMod = preset.weatherSkyMod.Evaluate(solarTime);
            sky.currentWeatherLightMod = preset.weatherLightMod.Evaluate(solarTime);
            sky.currentWeatherFogMod = preset.weatherFogMod.Evaluate(solarTime);
            WriteDistanceFog(sky, preset.fogDensity * sky.currentInteriorFogMod, preset.fogStartDistance, preset.fogDistance);
            sky.fogSettings.heightDensity = preset.heightFogDensity;
            sky.Fog.skyFogHeight = preset.SkyFogHeight;
            sky.Fog.skyFogStrength = preset.SkyFogIntensity;
            sky.Fog.scatteringStrenght = preset.FogScatteringIntensity;
            sky.Fog.sunBlocking = preset.fogSunBlocking;
            WriteSkyFog(sky, preset);
        }

        internal void WriteTo(EnviroSky sky, EnviroWeatherPreset preset)
        {
            CopyClouds(_clouds, sky.cloudsConfig);
            sky.currentWeatherSkyMod = _skyTint;
            sky.currentWeatherLightMod = _lightTint;
            sky.currentWeatherFogMod = _fogTint;
            WriteDistanceFog(sky, _fogDensity, _fogStart, _fogEnd);
            sky.fogSettings.heightDensity = _heightDensity;
            sky.Fog.skyFogHeight = _skyFogHeight;
            sky.Fog.skyFogStrength = _skyFogStrength;
            sky.Fog.scatteringStrenght = _scattering;
            sky.Fog.sunBlocking = _sunBlocking;
            if (preset != null) WriteSkyFog(sky, preset);
        }

        // O PhysicalSky multiplica este campo e toma qualquer valor escrito por fora como o do jogo: vai sempre o do clima,
        // nunca o lido do céu, que pode já estar multiplicado.
        static void WriteSkyFog(EnviroSky sky, EnviroWeatherPreset preset) => sky.fogSettings.skyFogIntensity = preset.SkyFogIntensity;

        static void WriteDistanceFog(EnviroSky sky, float density, float start, float end)
        {
            if (sky.fogSettings.Fogmode == FogMode.Linear)
            {
                RenderSettings.fogStartDistance = start;
                RenderSettings.fogEndDistance = end;
            }
            else if (sky.updateFogDensity) RenderSettings.fogDensity = density;
        }

        static void CopyClouds(EnviroWeatherCloudsConfig from, EnviroWeatherCloudsConfig to)
        {
            to.topColor = from.topColor;
            to.bottomColor = from.bottomColor;
            to.skyBlending = from.skyBlending;
            to.alphaCoef = from.alphaCoef;
            to.scatteringCoef = from.scatteringCoef;
            to.density = from.density;
            to.coverage = from.coverage;
            to.coverageHeight = from.coverageHeight;
            to.raymarchingScale = from.raymarchingScale;
            to.cloudType = from.cloudType;
            to.cirrusAlpha = from.cirrusAlpha;
            to.cirrusCoverage = from.cirrusCoverage;
            to.cirrusColorPow = from.cirrusColorPow;
            to.flatAlpha = from.flatAlpha;
            to.flatCoverage = from.flatCoverage;
            to.flatSoftness = from.flatSoftness;
            to.flatBrightness = from.flatBrightness;
            to.flatColorPow = from.flatColorPow;
        }
    }
}
