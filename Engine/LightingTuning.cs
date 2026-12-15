using System;
using MelonLoader;

namespace BetterGraphics.Engine
{
    // Ajustes da luz e das sombras (seção Avançado e "set" do Lab). Metas: FH6 na noite urbana e fotos sp_noite_*
    // (chão sob poste lum 60–90 neutro, entre postes 30–50, LED branco neutro/frio, sombra de poste e farol nítida).
    internal sealed class LightingTuning
    {
        readonly MelonPreferences_Entry<float> _lampKelvin, _lampIntensity, _lampRange, _lampShadowStrength, _lampShadowDistance;
        readonly MelonPreferences_Entry<float> _headlightIntensity, _headlightRange, _signalIntensity;
        readonly MelonPreferences_Entry<float> _shadowDistanceScale, _deferredFalloff, _lampRadius, _sunSpecularRadius;

        internal LightingTuning(Settings s)
        {
            _lampKelvin = s.Tune("LampKelvin", 5600f, "Cor dos postes (K)", "Temperatura do LED dos postes (o jogo usa sódio amarelado; foto: LED branco neutro a frio)", 2500f, 8000f, 100f);
            _lampIntensity = s.Tune("LampIntensity", 1.1f, "Força dos postes", "Multiplica a intensidade que o jogo dá a cada poste", 0.2f, 6f, 0.05f);
            _lampRange = s.Tune("LampRange", 2.4f, "Alcance dos postes", "Multiplica o alcance da luz de cada poste", 0.5f, 3f, 0.05f);
            _lampShadowStrength = s.Tune("LampShadowStrength", 0.85f, "Sombra dos postes", "Força da sombra dos postes mais próximos", 0f, 1f, 0.01f);
            _lampShadowDistance = s.Tune("LampShadowDistance", 65f, "Distância das sombras de poste (m)", "Só postes até esta distância da câmera projetam sombra", 10f, 200f, 5f);
            _headlightIntensity = s.Tune("HeadlightIntensity", 1.15f, "Força dos faróis", "Multiplica a intensidade dos faróis do ônibus e do tráfego", 0.2f, 6f, 0.05f);
            _signalIntensity = s.Tune("SignalIntensity", 0.35f, "Luz dos semáforos", "Multiplica a luz colorida que os semáforos jogam no chão", 0f, 1f, 0.05f);
            _headlightRange = s.Tune("HeadlightRange", 1.1f, "Alcance dos faróis", "Multiplica o alcance dos faróis", 0.5f, 3f, 0.05f);
            _shadowDistanceScale = s.Tune("ShadowDistanceScale", 1f, "Escala da distância de sombra", "Multiplica o alcance das sombras do sol/lua no preset", 0.5f, 1.5f, 0.05f);
            _deferredFalloff = s.Tune("DeferredPhysicalFalloff", 0.4f, "Queda física das luzes", "1 = inverso do quadrado com suavização no fim; 0 = curva da Unity", 0f, 1f, 0.05f);
            _lampRadius = s.Tune("DeferredLampRadius", 0.18f, "Tamanho das lâmpadas (m)", "Raio aparente das lâmpadas nos reflexos do chão molhado", 0.02f, 0.6f, 0.01f);
            _sunSpecularRadius = s.Tune("DeferredSunRadius", 0.0047f, "Tamanho do disco do sol", "Alargamento angular do brilho do sol em superfícies lisas", 0.001f, 0.02f, 0.0005f);
        }

        internal float LampKelvin => Math.Clamp(_lampKelvin.Value, 2500f, 8000f);
        internal float LampIntensity => Math.Clamp(_lampIntensity.Value, 0.2f, 6f);
        internal float LampRange => Math.Clamp(_lampRange.Value, 0.5f, 3f);
        internal float LampShadowStrength => Math.Clamp(_lampShadowStrength.Value, 0f, 1f);
        internal float LampShadowDistance => Math.Clamp(_lampShadowDistance.Value, 10f, 200f);
        internal float HeadlightIntensity => Math.Clamp(_headlightIntensity.Value, 0.2f, 6f);
        internal float SignalIntensity => Math.Clamp(_signalIntensity.Value, 0f, 1f);
        internal float HeadlightRange => Math.Clamp(_headlightRange.Value, 0.5f, 3f);
        internal float ShadowDistanceScale => Math.Clamp(_shadowDistanceScale.Value, 0.5f, 1.5f);
        internal float DeferredFalloff => Math.Clamp(_deferredFalloff.Value, 0f, 1f);
        internal float LampRadius => Math.Clamp(_lampRadius.Value, 0.02f, 0.6f);
        internal float SunSpecularRadius => Math.Clamp(_sunSpecularRadius.Value, 0.001f, 0.02f);
    }
}
