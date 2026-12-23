using System;
using System.Collections.Generic;

namespace BetterGraphics.Core
{
    // Seções do Avançado, pelo que o jogador vê na tela e não pelo módulo do código. Ajuste fora da tabela cai em "Outros".
    public static class TuningSections
    {
        public const string Other = "Outros";
        // Fica à vista no painel, fora do Avançado.
        public const string Paint = "Lataria do ônibus";

        public static readonly IReadOnlyList<(string Title, string[] Ids)> All = new (string, string[])[]
        {
            ("Brilho e exposição", new[] { "ExposureDayEv", "ExposureNightEv", "ExposureOvercastEv", "ExposureCabinEv", "ExposureCabinNightEv", "ExposureMinEv", "ExposureMaxEv", "CabinMeteringPercent" }),
            ("Curva do dia", new[] { "DayCurveEv05", "DayCurveEv07", "DayCurveEv08", "DayCurveEv12", "DayCurveEv15", "DayCurveEv18", "MorningSun" }),
            ("Cor da imagem", new[] { "Saturation", "SaturationOvercast", "Contrast", "ContrastCabin", "Temperature", "Tint", "CurveToe", "CurveSlope", "HighlightColor", "ShadowCool", "Bloom", "BloomThreshold" }),
            ("Hora dourada", new[] { "ExposureGoldenEv", "GoldenMeteringTop", "GoldenTemperature", "GoldenSaturation", "GoldenTint", "SkyBrightnessLowSun" }),
            ("Céu e sol", new[] { "SkyAerosol", "SkyMieG", "SkyGroundAlbedo", "SkySunIntensity", "SkySunDiskMax", "SkyBrightness", "GodRays", "GodRaysGlow" }),
            ("Nuvens", new[] { "CloudExposure", "NightCloudExposure", "CloudBaseLight", "CloudHaze" }),
            ("Névoa", new[] { "SkyFogMatch", "SkyHazeHeight", "SkyEnviroFog" }),
            ("Luz ambiente", new[] { "SkyAmbient", "DaySkyBlue", "DayTopNeutral", "DayHorizonNeutral" }),
            ("Noite", new[] { "NightAmbient", "MoonLight", "SkyMoonAngle", "SkyMoonGlow", "SkyCityGlow", "SaturationNight", "TemperatureNight", "CurveToeNight", "CurveToeNightCabin" }),
            ("Postes e faróis", new[] { "LampKelvin", "LampIntensity", "LampRange", "LampShadowStrength", "LampShadowDistance", "HeadlightIntensity", "HeadlightRange", "SignalIntensity", "DeferredPhysicalFalloff", "DeferredLampRadius" }),
            ("Sombras, AO e reflexos", new[] { "ShadowDistanceScale", "DeferredSunRadius", "AmbientOcclusion", "ScreenSpaceReflections", "ReflectionProbeIntensity", "ReflectionProbeInterval", "ReflectionStationaryInterval", "InteriorReflectionProbe" }),
            (Paint, new[] { "CoatStrength", "CoatSmoothness", "CoatMirror" }),
            ("Materiais e vidros", new[] { "MapGloss", "MapMetalGloss", "AsphaltDryGloss", "PaintBaseSmoothness", "GlassSideTransmission", "GlassFrontTransmission", "GlassInsideTransmission", "GlassInsideReflection", "GlassHorizonReflection", "MaterialScanMs" }),
            ("Cabine", new[] { "InteriorLightStrength", "InteriorBounce", "InteriorGlassTone", "InteriorCrevice", "CabinNightFill" }),
            ("Chuva", new[] { "RainGlobalWetness", "RainIntensity", "RainParticleDensity", "RainTerminalVelocity", "RainMotionBlurStretch", "RainDropVisibility", "RainWindshieldDrops", "RainBodyDrops" }),
        };

        static Dictionary<string, string> _byId;

        public static string Of(string id)
        {
            if (_byId == null)
            {
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (title, ids) in All)
                    foreach (var key in ids) map[key] = title;
                _byId = map;
            }
            return id != null && _byId.TryGetValue(id, out var section) ? section : Other;
        }
    }
}
