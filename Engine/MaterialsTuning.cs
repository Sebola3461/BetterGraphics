using System;
using MelonLoader;

namespace BetterGraphics.Engine
{
    // Ajustes dos materiais (seção Avançado e "set" do Lab). Padrões da 2.0, recalibrados na E3 contra o FH6 (verniz,
    // asfalto, vidro) e contra as fotos (cor do ônibus, janela lateral).
    internal sealed class MaterialsTuning
    {
        readonly MelonPreferences_Entry<float> _mapGloss, _metalGloss, _asphaltGloss, _coatStrength, _coatSmoothness, _coatMirror;
        readonly MelonPreferences_Entry<float> _paintBase, _glassSide, _glassFront, _glassInside, _glassInsideReflect, _glassHorizon, _scanMs;

        internal MaterialsTuning(Settings s)
        {
            _mapGloss = s.Tune("MapGloss", 0.01f, "Lisura do mapa", "Concreto, reboco e parede do mapa (mais baixo = mais fosco)", 0f, 1f, 0.01f);
            _metalGloss = s.Tune("MapMetalGloss", 0.55f, "Lisura do metal do mapa", "Peças cujo nome diz metal (inox, aço, alumínio)", 0f, 1f, 0.01f);
            _asphaltGloss = s.Tune("AsphaltDryGloss", 0.26f, "Brilho do asfalto seco", "Asfalto e calçada secos (fosco no seco; na chuva o molhado sobe sozinho)", 0f, 1f, 0.01f);
            _coatStrength = s.Tune("CoatStrength", 0.50f, "Verniz", "0 = tinta sem verniz", 0f, 1f, 0.01f);
            _coatSmoothness = s.Tune("CoatSmoothness", 0.90f, "Polimento", "Nitidez do reflexo; verniz novo ~0,92, gasto ~0,8", 0f, 1f, 0.01f);
            _coatMirror = s.Tune("CoatMirror", 0f, "Espelhado", "Só no ônibus do jogador; 0 = reflexo de um verniz de verdade", 0f, 1f, 0.01f);
            _paintBase = s.Tune("PaintBaseSmoothness", 0.30f, "Lisura da tinta", "Tinta embaixo do verniz", 0f, 1f, 0.01f);
            _glassSide = s.Tune("GlassSideTransmission", 0.9f, "Janelas laterais", "Luz que atravessa o fumê das janelas (1 = vidro incolor). O vidro nunca fica mais escuro que o do jogo abaixo da meta da foto (lum 45)", 0f, 1f, 0.01f);
            _glassFront = s.Tune("GlassFrontTransmission", 0.85f, "Para-brisa", "Luz que atravessa o para-brisa e os vidros de frente e trás", 0f, 1f, 0.01f);
            _glassInside = s.Tune("GlassInsideTransmission", 0.9f, "Vidro visto de dentro", "O fumê quase não escurece a vista de dentro do ônibus", 0f, 1f, 0.01f);
            _glassInsideReflect = s.Tune("GlassInsideReflection", 0.1f, "Reflexo visto de dentro", "Menos = para-brisa mais limpo visto da cabine", 0f, 1f, 0.01f);
            _glassHorizon = s.Tune("GlassHorizonReflection", 0.35f, "Reflexo do entorno no vidro", "Quanto do céu aparece no reflexo horizontal das janelas (o entorno real é mais escuro que o céu)", 0f, 1f, 0.01f);
            _scanMs = s.Tune("MaterialScanMs", 1f, "Varredura por quadro (ms)", "Tempo por quadro para achar materiais novos", 0.2f, 5f, 0.1f);
        }

        internal float MapGloss => Math.Clamp(_mapGloss.Value, 0f, 1f);
        internal float MetalGloss => Math.Clamp(_metalGloss.Value, 0f, 1f);
        internal float AsphaltGloss => Math.Clamp(_asphaltGloss.Value, 0f, 1f);
        internal float CoatSmoothness => Math.Clamp(_coatSmoothness.Value, 0f, 1f);
        internal float CoatStrength => Math.Clamp(_coatStrength.Value, 0f, 1f);
        internal float CoatMirror => Math.Clamp(_coatMirror.Value, 0f, 1f);
        internal float PaintBase => Math.Clamp(_paintBase.Value, 0f, 1f);
        internal float GlassSide => Math.Clamp(_glassSide.Value, 0f, 1f);
        internal float GlassFront => Math.Clamp(_glassFront.Value, 0f, 1f);
        internal float GlassInside => Math.Clamp(_glassInside.Value, 0f, 1f);
        internal float GlassInsideReflect => Math.Clamp(_glassInsideReflect.Value, 0f, 1f);
        internal float GlassHorizon => Math.Clamp(_glassHorizon.Value, 0f, 1f);
        internal double ScanMs => Math.Clamp(_scanMs.Value, 0.2f, 5f);
    }
}
