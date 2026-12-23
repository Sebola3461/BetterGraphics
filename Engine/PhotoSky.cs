using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using Il2Cpp;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Hora e clima da foto. O estado do jogo é guardado antes da primeira mudança e devolvido inteiro ao sair.
    internal sealed class PhotoSky
    {
        // A Utils lê o céu 4 vezes por segundo: antes disso os módulos ainda veem a hora anterior.
        const float SettleSeconds = 0.6f;

        static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
        {
            ["Clear Sky"] = "Céu limpo", ["Foggy 1"] = "Neblina", ["Light Rain"] = "Chuva leve", ["Heavy Rain"] = "Chuva forte", ["Storm"] = "Tempestade",
        };

        sealed class Original
        {
            internal EnviroSky Sky;
            internal int Year, Day, Hour, Minute, Second, Weather;
            internal float Wetness, CurrentWetness;
            internal bool Raining, RollsWeather, WeatherChanged;
            internal EnviroTime.TimeProgressMode Clock;
            internal SkyValues Values;
        }

        Original _original;
        float _lampsAt, _rollsAt;
        EnviroSky _heldSky;

        // Força da chuva escolhida na foto; null fora dela.
        internal static float? Rain { get; private set; }
        // Muda a cada troca de clima feita pela foto, inclusive na volta.
        internal static int WeatherChanges { get; private set; }
        internal static bool Available => EnviroSun.Sky != null;
        internal IReadOnlyList<string> Weathers => Clima.Presets;
        internal static string DisplayName(string preset) =>
            Names.TryGetValue(preset, out var name) ? name : preset.Replace("Cloudy", "Nuvens");

        internal float Hour
        {
            get
            {
                var time = EnviroSun.Sky?.GameTime;
                return time == null ? 0f : time.Hours + time.Minutes / 60f;
            }
            set
            {
                var sky = Begin();
                if (sky == null) return;
                int minutes = Mathf.Clamp(Mathf.RoundToInt(value * 60f), 0, 24 * 60 - 1);
                sky.SetTime(_original.Year, _original.Day, minutes / 60, minutes % 60, 0);
                _lampsAt = Time.unscaledTime + SettleSeconds;
            }
        }

        internal string Weather => Current(EnviroSun.Sky)?.weatherPreset?.Name ?? "";

        internal string Describe()
        {
            var sky = EnviroSun.Sky;
            return sky == null ? "" : FormattableString.Invariant(
                $"nuvens {sky.cloudsConfig.coverage:0.000}/{sky.cloudsConfig.density:0.000} névoa {RenderSettings.fogDensity:0.00000} no céu {sky.fogSettings.skyFogIntensity:0.000} tom {sky.currentWeatherSkyMod.a:0.00}/{sky.currentWeatherLightMod.a:0.00} sorteio {sky.Weather.updateWeather} relógio {sky.GameTime.ProgressTime} força {Rain ?? -1f:0.00}");
        }

        internal void SetWeather(string preset)
        {
            var sky = Begin();
            if (sky == null) return;
            int index = Find(sky, preset);
            if (index < 0) return;
            float wetness = sky.Weather.WeatherPrefabs[index].weatherPreset.wetnessLevel;
            _original.WeatherChanged = true;
            Rain = PhotoRain.Intensity(preset, wetness);
            WeatherChanges++;
            Apply(sky, index, wetness, wetness);
            MepMobileControls.TahChovendo = wetness > 0f;
            _lampsAt = Time.unscaledTime + SettleSeconds;
        }

        internal void Restore()
        {
            var original = _original;
            _original = null;
            if (original == null) return;
            // Primeiro o que não depende do céu, que pode ter sido destruído com a partida.
            SceneClock.Hold = false;
            SceneClock.SnapFor(SettleSeconds);
            Rain = null;
            if (original.WeatherChanged) WeatherChanges++;
            MepMobileControls.TahChovendo = original.Raining;
            _lampsAt = Time.unscaledTime + SettleSeconds;
            var sky = original.Sky;
            if (sky == null) return;
            _heldSky = original.RollsWeather ? sky : null;
            _rollsAt = Time.unscaledTime + SettleSeconds;
            sky.GameTime.ProgressTime = original.Clock;
            sky.SetTime(original.Year, original.Day, original.Hour, original.Minute, original.Second);
            if (original.Weather >= 0) Apply(sky, original.Weather, original.Wetness, original.CurrentWetness);
            original.Values.WriteTo(sky, original.Weather >= 0 ? sky.Weather.WeatherPrefabs[original.Weather].weatherPreset : null);
        }

        internal void Update()
        {
            if (_original != null) SettleWeather();
            if (_heldSky != null && Time.unscaledTime >= _rollsAt) ReleaseWeatherRoll();
            LightLamps();
        }

        // A cada quadro: os tons dependem da altura do sol, que o Enviro só recalcula no quadro seguinte ao da hora nova.
        static void SettleWeather()
        {
            var sky = EnviroSun.Sky;
            var preset = Current(sky)?.weatherPreset;
            if (preset != null) SkyValues.Settle(sky, preset);
        }

        // O relógio do Enviro ainda mostra a hora da foto no quadro da volta; soltar o sorteio ali trocaria o clima do jogo.
        void ReleaseWeatherRoll()
        {
            if (_heldSky != null && _heldSky.Weather != null) _heldSky.Weather.updateWeather = true;
            _heldSky = null;
        }

        // Os postes acendem por um agendamento do jogo, que para junto com o tempo.
        void LightLamps()
        {
            if (_lampsAt <= 0f || Time.unscaledTime < _lampsAt) return;
            _lampsAt = 0f;
            foreach (var lamp in UnityEngine.Object.FindObjectsOfType<luzDaRua>()) lamp.LigaDesligaLuz();
        }

        EnviroSky Begin()
        {
            var sky = EnviroSun.Sky;
            if (sky == null || _original != null) return sky;
            ReleaseWeatherRoll();
            var time = sky.GameTime;
            var weather = sky.Weather;
            _original = new Original
            {
                Sky = sky, Year = time.Years, Day = time.Days, Hour = time.Hours, Minute = time.Minutes, Second = time.Seconds,
                Weather = Find(sky, Current(sky)?.weatherPreset?.Name), Wetness = weather.wetness, CurrentWetness = weather.curWetness,
                Raining = MepMobileControls.TahChovendo, RollsWeather = weather.updateWeather, Clock = time.ProgressTime, Values = SkyValues.Read(sky),
            };
            // O Enviro sorteia outro clima quando o relógio passa da hora marcada, e adiantar a hora da foto passaria.
            weather.updateWeather = false;
            // Neste modo o Enviro copia o relógio do computador a cada quadro, mesmo com o jogo congelado.
            if (time.ProgressTime == EnviroTime.TimeProgressMode.SystemTime) time.ProgressTime = EnviroTime.TimeProgressMode.Simulated;
            SceneClock.Hold = true;
            return sky;
        }

        // ChangeWeather só troca o clima ao fim de uma transição, que não anda com o jogo congelado.
        static void Apply(EnviroSky sky, int index, float wetness, float currentWetness)
        {
            sky.SetWeatherOverwrite(index);
            sky.Weather.wetness = wetness;
            sky.Weather.curWetness = currentWetness;
        }

        // A zona guarda o clima escolhido; o "ativo" do céu só a acompanha no quadro seguinte.
        static EnviroWeatherPrefab Current(EnviroSky sky) => sky?.Weather?.currentActiveZone?.currentActiveZoneWeatherPrefab;

        static int Find(EnviroSky sky, string preset)
        {
            var prefabs = sky.Weather?.WeatherPrefabs;
            if (prefabs == null || string.IsNullOrEmpty(preset)) return -1;
            for (int i = 0; i < prefabs.Count; i++)
                if (prefabs[i]?.weatherPreset != null && prefabs[i].weatherPreset.Name == preset) return i;
            return -1;
        }
    }
}
