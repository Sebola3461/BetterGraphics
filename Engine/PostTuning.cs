using BetterGraphics.Core;
using System;
using MelonLoader;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Ajustes finos do pós (seção Avançado e "set" do Lab). Os padrões de dia são os do perfil "Cidade brasileira"
    // (cor neutra e um pouco quente, sombra quase sem azul); os da noite e da cabine vêm da calibração da E1.
    internal sealed class PostTuning
    {
        readonly MelonPreferences_Entry<float> _dayEv, _nightEv, _goldenEv, _goldenMeteringTop, _overcastEv, _cabinEv, _cabinNightEv, _minEv, _maxEv, _cabinMetering;
        readonly MelonPreferences_Entry<float> _saturation, _saturationNight, _saturationOvercast, _contrastCabin, _goldenTemperature, _goldenSaturation, _goldenTint, _contrast, _temperature, _temperatureNight, _tint;
        readonly MelonPreferences_Entry<float> _toe, _toeNight, _toeNightCabin, _slope, _hueKeep, _shadowCool, _bloom, _bloomThreshold;
        readonly MelonPreferences_Entry<float> _aoIntensity, _ssrEnabled;
        readonly MelonPreferences_Entry<float>[] _dayCurve;
        // Reaproveitado a cada quadro: o Offsets roda no Update e não pode alocar.
        readonly float[] _dayCurveEv = new float[DayCurve.Hours.Length];

        // Curva do perfil Cidade brasileira, na ordem de DayCurve.Hours.
        static readonly float[] DayCurveDefaults = { -0.8f, -0.2f, 0f, 0.15f, 0f, -0.35f };

        internal PostTuning(Settings s)
        {
            _dayEv = s.Tune("ExposureDayEv", -2.05f, "Exposição de dia (EV)", "Compensação somada à adaptação automática", -3f, 3f, 0.05f);
            _nightEv = s.Tune("ExposureNightEv", -1.75f, "Exposição à noite (EV)", "Noite fechada", -5f, 3f, 0.05f);
            _goldenEv = s.Tune("ExposureGoldenEv", -0.7f, "Exposição na hora dourada (EV)", "A mais com o sol baixo, fora da cabine: segura a cor do céu", -3f, 1f, 0.05f);
            _goldenMeteringTop = s.Tune("GoldenMeteringTop", 75f, "Medição na hora dourada (%)", "Com o sol baixo a exposição ignora os tons acima deste percentil (o céu)", 50f, 95f, 1f);
            _overcastEv = s.Tune("ExposureOvercastEv", -0.7f, "Exposição com chuva (EV)", "A mais quando chove de dia: dia sombrio", -3f, 1f, 0.05f);
            _cabinEv = s.Tune("ExposureCabinEv", -0.75f, "Exposição na cabine de dia (EV)", "A mais com a câmera dentro do ônibus, de dia", -1f, 2f, 0.05f);
            _cabinNightEv = s.Tune("ExposureCabinNightEv", -0.9f, "Exposição na cabine à noite (EV)", "A mais com a câmera dentro do ônibus, à noite", -3f, 2f, 0.05f);
            _minEv = s.Tune("ExposureMinEv", -2.9f, "Adaptação mínima (EV100)", "Abaixo disso a cena fica escura de verdade", -6f, 2f, 0.1f);
            _maxEv = s.Tune("ExposureMaxEv", 5f, "Adaptação máxima (EV100)", "Sol do meio-dia fica perto de +3,5", 0f, 10f, 0.1f);
            _cabinMetering = s.Tune("CabinMeteringPercent", 48f, "Medição na cabine (%)", "Parte mais escura da tela ignorada lá dentro", 20f, 90f, 1f);
            _saturation = s.Tune("Saturation", 12f, "Saturação", "-100 a 100", -100f, 100f, 1f);
            _saturationNight = s.Tune("SaturationNight", -2f, "Saturação à noite", "O olho perde cor no escuro", -100f, 100f, 1f);
            _saturationOvercast = s.Tune("SaturationOvercast", -25f, "Saturação com céu fechado", "Somada à saturação de dia quando chove: chuva tira cor", -100f, 100f, 1f);
            _contrast = s.Tune("Contrast", 14f, "Contraste", "-100 a 100, ao redor do cinza médio", -100f, 100f, 1f);
            _contrastCabin = s.Tune("ContrastCabin", 16f, "Contraste na cabine", "Profundidade nos plásticos escuros e painel dentro da cabine", -100f, 100f, 1f);
            _goldenTemperature = s.Tune("GoldenTemperature", 26f, "Calor da hora dourada", "Somado à temperatura com o sol baixo (até 12° acima do horizonte)", -100f, 100f, 1f);
            _goldenSaturation = s.Tune("GoldenSaturation", 16f, "Cor da hora dourada", "Somado à saturação com o sol baixo", -100f, 100f, 1f);
            _goldenTint = s.Tune("GoldenTint", 14f, "Rosa da hora dourada", "Magenta somado com o sol baixo: céu rosado em vez de bege", -100f, 100f, 1f);
            _temperature = s.Tune("Temperature", 5f, "Temperatura de dia", "-100 frio a 100 quente", -100f, 100f, 1f);
            _tint = s.Tune("Tint", 0f, "Matiz de dia", "-100 verde a 100 magenta; negativo tira o lilás do asfalto e da calçada", -100f, 100f, 1f);
            _temperatureNight = s.Tune("TemperatureNight", -25f, "Temperatura à noite", "-100 frio a 100 quente", -100f, 100f, 1f);
            _toe = s.Tune("CurveToe", 0.86f, "Pé da curva", "1 = reto; maior = pretos mais fundos; menor levanta os escuros", 0.5f, 2.5f, 0.01f);
            _toeNightCabin = s.Tune("CurveToeNightCabin", 1.1f, "Pé da curva na cabine à noite", "O pé da rua à noite esmagava o interior (preto 31%); a cabine usa o seu", 0.5f, 2.5f, 0.01f);
            _toeNight = s.Tune("CurveToeNight", 1.12f, "Pé da curva à noite", "Acima de 1 aprofunda os pretos da noite (abaixo de 1 a noite ficava lavada, E4b)", 0.5f, 2.5f, 0.01f);
            _slope = s.Tune("CurveSlope", 1f, "Contraste da curva", "Inclinação do trecho do meio", 0.6f, 1.6f, 0.01f);
            _hueKeep = s.Tune("HighlightColor", 70f, "Cor nos claros (%)", "Quanto o céu claro e o sol guardam a cor em vez de desbotar para o branco", 0f, 100f, 1f);
            _shadowCool = s.Tune("ShadowCool", 5f, "Sombra fria", "Azul nos tons escuros (desligado dentro da cabine)", 0f, 100f, 1f);
            _bloom = s.Tune("Bloom", 0.18f, "Bloom", "Intensidade (0 desliga)", 0f, 1f, 0.01f);
            _bloomThreshold = s.Tune("BloomThreshold", 1.6f, "Limiar do bloom", "Brilho a partir do qual há bloom", 0.5f, 5f, 0.05f);
            _aoIntensity = s.Tune("AmbientOcclusion", 1.25f, "Oclusão de ambiente (AO)", "Sombra de contato sob ônibus, meios-fios, painel e bancos (0 desliga)", 0f, 1.5f, 0.05f);
            _dayCurve = new MelonPreferences_Entry<float>[DayCurve.Hours.Length];
            for (int i = 0; i < _dayCurve.Length; i++)
            {
                int h = (int)DayCurve.Hours[i];
                _dayCurve[i] = s.Tune($"DayCurveEv{h:00}", DayCurveDefaults[i], $"Brilho às {h}h (EV)", "Curva do dia: somado à exposição nesta hora, linear até a hora vizinha; some antes das 4h e depois das 19h", -3f, 3f, 0.05f);
            }
            _ssrEnabled = s.Tune("ScreenSpaceReflections", 1f, "Reflexos em tela (SSR)", "1 = reflexos em tempo real no asfalto molhado e superfícies lisas (Alto/Ultra); 0 = desliga", 0f, 1f, 1f);
        }

        internal float MinEv => _minEv.Value;
        internal float MaxEv => _maxEv.Value;
        internal float CabinMetering => _cabinMetering.Value;
        // Faixa de percentis medidos com o sol baixo: o de baixo acompanha o topo para a janela não ficar estreita.
        internal Vector2 GoldenMetering => new(Math.Max(10f, _goldenMeteringTop.Value - 45f), _goldenMeteringTop.Value);
        internal float Bloom => _bloom.Value;
        internal float BloomThreshold => _bloomThreshold.Value;
        internal float AoIntensity => Math.Clamp(_aoIntensity.Value, 0f, 1.5f);
        internal bool SsrEnabled => _ssrEnabled.Value >= 0.5f;

        internal ExposureOffsets Offsets()
        {
            for (int i = 0; i < _dayCurve.Length; i++) _dayCurveEv[i] = _dayCurve[i].Value;
            return new()
            {
                DayEv = _dayEv.Value, NightEv = _nightEv.Value, GoldenEv = _goldenEv.Value, OvercastEv = _overcastEv.Value, CabinEv = _cabinEv.Value, CabinNightEv = _cabinNightEv.Value,
                DayCurveEv = _dayCurveEv,
            };
        }

        internal GradeSettings DayGrade() => new()
        {
            Saturation = _saturation.Value, Contrast = _contrast.Value, Temperature = _temperature.Value, Tint = _tint.Value, Toe = _toe.Value, Slope = _slope.Value, HueKeep = _hueKeep.Value / 100f, ShadowCool = _shadowCool.Value,
        };

        internal float OvercastSaturation => _saturationOvercast.Value;
        internal float CabinContrast => _contrastCabin.Value;
        internal float CabinNightToe => _toeNightCabin.Value;
        internal float DayToe => _toe.Value;
        internal float GoldenTemperature => _goldenTemperature.Value;
        internal float GoldenSaturation => _goldenSaturation.Value;
        internal float GoldenTint => _goldenTint.Value;

        internal GradeSettings NightGrade() => new()
        {
            Saturation = _saturationNight.Value, Contrast = _contrast.Value, Temperature = _temperatureNight.Value, Toe = _toeNight.Value, Slope = _slope.Value, HueKeep = _hueKeep.Value / 100f, ShadowCool = _shadowCool.Value,
        };
    }
}
