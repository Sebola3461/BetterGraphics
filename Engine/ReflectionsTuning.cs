using System;
using MelonLoader;

namespace BetterGraphics.Engine
{
    // Ajustes finos dos reflexos (seção Avançado e "set" do Lab).
    internal sealed class ReflectionsTuning
    {
        readonly MelonPreferences_Entry<float> _probeIntensity, _probeInterval, _stationaryInterval, _interiorProbe;

        internal ReflectionsTuning(Settings s)
        {
            _probeIntensity = s.Tune("ReflectionProbeIntensity", 0.65f, "Força dos reflexos", "Intensidade da sonda de reflexo em volta do ônibus", 0.1f, 2f, 0.05f);
            _probeInterval = s.Tune("ReflectionProbeInterval", 0.35f, "Intervalo da sonda (s)", "Cadência de atualização da sonda quando o ônibus anda (maior = menos CPU)", 0.1f, 3f, 0.05f);
            _stationaryInterval = s.Tune("ReflectionStationaryInterval", 2f, "Intervalo parado (s)", "Cadência da sonda com o ônibus parado", 0.5f, 6f, 0.25f);
            _interiorProbe = s.Tune("InteriorReflectionProbe", 1f, "Sonda do salão", "1 = sonda própria dentro do ônibus (evita reflexo do céu no painel e piso à noite); 0 = desliga", 0f, 1f, 1f);
        }

        internal float ProbeIntensity => Math.Clamp(_probeIntensity.Value, 0.1f, 2f);
        internal float ProbeInterval => Math.Clamp(_probeInterval.Value, 0.1f, 3f);
        internal float StationaryInterval => Math.Clamp(_stationaryInterval.Value, 0.5f, 6f);
        internal bool InteriorProbe => _interiorProbe.Value >= 0.5f;
    }
}
