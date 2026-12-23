using System;
using System.Collections.Generic;

namespace BetterGraphics.Core
{
    // Filtro da foto: somas sobre o grade do mod (-100 a 100) e um acabamento aplicado à LUT pronta.
    public sealed class PhotoFilter
    {
        public string Name { get; init; }
        public float Saturation { get; init; }
        public float Contrast { get; init; }
        public float Temperature { get; init; }
        public float Tint { get; init; }
        public float ShadowCool { get; init; }
        // Preto levantado (0 a 1), o aspecto desbotado de foto antiga.
        public float Lift { get; init; }
        public bool Monochrome { get; init; }
        public (float R, float G, float B) Tone { get; init; } = (1f, 1f, 1f);

        public static readonly IReadOnlyList<PhotoFilter> All = new[]
        {
            new PhotoFilter { Name = "Sem filtro" },
            new PhotoFilter { Name = "Vívido", Saturation = 28f, Contrast = 10f },
            new PhotoFilter { Name = "Quente", Temperature = 38f, Tint = 6f, Saturation = 6f },
            new PhotoFilter { Name = "Frio", Temperature = -38f, Saturation = -4f },
            new PhotoFilter { Name = "Cinema", Temperature = 14f, ShadowCool = 45f, Contrast = 12f, Saturation = -10f },
            new PhotoFilter { Name = "Desbotado", Lift = 0.05f, Contrast = -14f, Saturation = -22f, Temperature = 8f },
            new PhotoFilter { Name = "Preto e branco", Monochrome = true, Contrast = 12f },
            new PhotoFilter { Name = "Sépia", Monochrome = true, Lift = 0.02f, Tone = (1.12f, 0.96f, 0.72f) },
        };
    }

    // Cor da foto num instante. Valor imutável: o bake da LUT roda em outra thread enquanto o jogador mexe nas barras.
    public readonly struct PhotoColor
    {
        readonly PhotoFilter _filter;
        readonly float _strength, _contrast, _saturation, _temperature, _tint;

        public PhotoColor(PhotoFilter filter, float strength, float contrast, float saturation, float temperature, float tint)
        {
            _filter = filter; _strength = strength; _contrast = contrast; _saturation = saturation; _temperature = temperature; _tint = tint;
        }

        public GradeSettings ApplyTo(GradeSettings grade)
        {
            if (_filter == null) return grade;
            grade.Contrast = Limit(grade.Contrast + _contrast + _filter.Contrast * _strength);
            grade.Temperature = Limit(grade.Temperature + _temperature + _filter.Temperature * _strength);
            grade.Tint = Limit(grade.Tint + _tint + _filter.Tint * _strength);
            grade.ShadowCool = Math.Clamp(grade.ShadowCool + _filter.ShadowCool * _strength, 0f, 100f);
            grade.Saturation = Limit(grade.Saturation + _saturation + _filter.Saturation * _strength);
            if (!_filter.Monochrome) return grade;
            grade.Saturation += (-100f - grade.Saturation) * _strength;
            // O azul das sombras entra depois da saturação e pintaria o preto e branco.
            grade.ShadowCool *= 1f - _strength;
            return grade;
        }

        // Sobre a tabela RGBA linear do ToneCurve.Bake.
        public float[] Finish(float[] lut)
        {
            if (_filter == null || _strength <= 0f) return lut;
            var tone = _filter.Tone;
            float lift = _filter.Lift * _strength;
            if (lift <= 0f && tone == (1f, 1f, 1f)) return lut;
            float r = 1f + (tone.R - 1f) * _strength, g = 1f + (tone.G - 1f) * _strength, b = 1f + (tone.B - 1f) * _strength;
            for (int i = 0; i + 3 < lut.Length; i += 4)
            {
                lut[i] = lift + MathF.Min(1f, lut[i] * r) * (1f - lift);
                lut[i + 1] = lift + MathF.Min(1f, lut[i + 1] * g) * (1f - lift);
                lut[i + 2] = lift + MathF.Min(1f, lut[i + 2] * b) * (1f - lift);
            }
            return lut;
        }

        static float Limit(float value) => Math.Clamp(value, -100f, 100f);
    }

    public sealed class PhotoLook
    {
        public const float MaxExposure = 3f, MaxColor = 60f;

        PhotoFilter _filter = PhotoFilter.All[0];
        float _strength = 1f, _exposure, _contrast, _saturation, _temperature, _tint, _blur, _vignette, _grain, _bloom;

        // Muda quando a LUT precisa ser refeita, e quando os efeitos do volume precisam ser reaplicados.
        public int ColorVersion { get; private set; }
        public int EffectsVersion { get; private set; }

        public PhotoFilter Filter
        {
            get => _filter;
            set
            {
                if (value == null || value == _filter) return;
                _filter = value;
                ColorVersion++;
            }
        }

        public float FilterStrength { get => _strength; set => SetColor(ref _strength, value, 0f, 1f); }
        public float Exposure { get => _exposure; set => _exposure = Math.Clamp(value, -MaxExposure, MaxExposure); }
        public float Contrast { get => _contrast; set => SetColor(ref _contrast, value, -MaxColor, MaxColor); }
        public float Saturation { get => _saturation; set => SetColor(ref _saturation, value, -MaxColor, MaxColor); }
        public float Temperature { get => _temperature; set => SetColor(ref _temperature, value, -MaxColor, MaxColor); }
        public float Tint { get => _tint; set => SetColor(ref _tint, value, -MaxColor, MaxColor); }
        public float Blur { get => _blur; set => SetEffect(ref _blur, value); }
        public float Vignette { get => _vignette; set => SetEffect(ref _vignette, value); }
        public float Grain { get => _grain; set => SetEffect(ref _grain, value); }
        public float Bloom { get => _bloom; set => SetEffect(ref _bloom, value); }

        public PhotoColor Color => new(_filter, _strength, _contrast, _saturation, _temperature, _tint);

        public void ResetColor()
        {
            Filter = PhotoFilter.All[0];
            FilterStrength = 1f;
            Exposure = Contrast = Saturation = Temperature = Tint = 0f;
        }

        public void ResetEffects() => Blur = Vignette = Grain = Bloom = 0f;

        void SetColor(ref float field, float value, float min, float max)
        {
            value = Math.Clamp(value, min, max);
            if (value == field) return;
            field = value;
            ColorVersion++;
        }

        void SetEffect(ref float field, float value)
        {
            value = Math.Clamp(value, 0f, 1f);
            if (value == field) return;
            field = value;
            EffectsVersion++;
        }
    }

    // O desfoque do PPv2 é o de uma lente de verdade: a 20 m do ônibus, com a abertura fixa, o fundo quase não borra. Aqui o
    // jogador escolhe quanto o fundo distante borra, e a abertura sai disso para qualquer distância de foco.
    public static class PhotoLens
    {
        public const float FocalLengthMm = 50f;
        const float FilmHeight = 0.024f, ReferenceHeight = 1080f, MaxBlurOfScreen = 0.05f, MinFocus = 0.2f;

        public static float FocusDistance(float depth) => MathF.Max(depth, MinFocus);

        // O PPv2 cresce o filme com a altura da imagem em relação a 1080 linhas; sem compensar, a imagem maior borraria menos.
        public static float Aperture(float blur, float focusDistance, float imageHeight)
        {
            const float focal = FocalLengthMm / 1000f;
            float wanted = MathF.Max(blur, 0.001f) * MaxBlurOfScreen;
            return focal * focal / (wanted * (FocusDistance(focusDistance) - focal) * FilmHeight * (imageHeight / ReferenceHeight) * 2f);
        }
    }
}
