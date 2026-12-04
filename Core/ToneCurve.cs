using System;

namespace BetterGraphics.Core
{
    public struct GradeSettings
    {
        public float Saturation;   // -100 a 100
        public float Contrast;     // -100 a 100, em log ao redor do cinza médio
        public float Temperature;  // -100 frio a 100 quente
        public float Tint;         // -100 verde a 100 magenta
        public float Toe;          // curvatura do pé (1 = reto; maior = pretos mais fundos)
        public float Slope;        // inclinação do trecho linear (contraste da curva)
        public float HueKeep;      // 0 a 1: quanto os claros guardam a cor de entrada em vez de desbotar no ombro
        public float ShadowCool;   // 0 a 100: azul nos tons escuros (sombra fria do FH6)

        public static GradeSettings Lerp(GradeSettings a, GradeSettings b, float t) => new()
        {
            Saturation = a.Saturation + (b.Saturation - a.Saturation) * t,
            Contrast = a.Contrast + (b.Contrast - a.Contrast) * t,
            Temperature = a.Temperature + (b.Temperature - a.Temperature) * t,
            Tint = a.Tint + (b.Tint - a.Tint) * t,
            Toe = a.Toe + (b.Toe - a.Toe) * t,
            Slope = a.Slope + (b.Slope - a.Slope) * t,
            HueKeep = a.HueKeep + (b.HueKeep - a.HueKeep) * t,
            ShadowCool = a.ShadowCool + (b.ShadowCool - a.ShadowCool) * t,
        };
    }

    // LUT 3D externa do PPv2: a entrada é a cor da cena já com a exposição, codificada em LogC (ALEXA, a mesma
    // aproximação que o PPv2 usa no uber shader), e a saída é a cor linear final. A curva é a do Gran Turismo
    // (Uchimura): pé ajustável, trecho linear longo e ombro suave, que segura céu e nuvem sem estourar. Calibrada
    // contra o Forza Horizon 6: contraste alto, pretos que não esmagam, branco neutro.
    public static class ToneCurve
    {
        public const int LutSize = 32;

        const float LogCA = 5.555556f, LogCB = 0.047996f, LogCC = 0.244161f, LogCD = 0.386036f;
        const float MidGrey = 0.18f;
        // ShadowCool 100 leva ±25% a vermelho e azul no fundo do escuro; a curva vai a zero no cinza médio.
        const float ShadowCoolRange = 0.25f, ShadowCoolFloor = 0.01f;
        const float LinearStart = 0.22f, LinearLength = 0.4f, MaxBrightness = 1f;

        public static float LogCToLinear(float x) => (MathF.Pow(10f, (x - LogCD) / LogCC) - LogCB) / LogCA;

        // Constantes da curva para uma inclinação: calculadas uma vez por bake, não por canal de cada célula.
        readonly struct Curve
        {
            readonly float _slope, _toe, _s0, _s1, _c2;

            public Curve(float slope, float toe)
            {
                float l0 = (MaxBrightness - LinearStart) * LinearLength / slope;
                _slope = slope;
                _toe = toe;
                _s0 = LinearStart + l0;
                _s1 = LinearStart + slope * l0;
                _c2 = slope * MaxBrightness / (MaxBrightness - _s1);
            }

            // Linear -> curva, por canal. Pé e ombro só entram onde pesam (o pé abaixo de LinearStart, o ombro de s0
            // em diante), o que corta a maior parte dos Pow e Exp.
            public float Apply(float x)
            {
                float linear = LinearStart + _slope * (x - LinearStart);
                if (x >= _s0) return MaxBrightness - (MaxBrightness - _s1) * MathF.Exp(-_c2 / MaxBrightness * (x - _s0));
                if (x >= LinearStart) return linear;
                float w0 = 1f - SmoothStep(0f, LinearStart, x);
                float toeValue = LinearStart * MathF.Pow(MathF.Max(x, 0f) / LinearStart, _toe);
                return toeValue * w0 + linear * (1f - w0);
            }
        }

        // Tabela RGBA (r varia mais rápido, depois g, depois b), no formato que Texture3D.SetPixels espera. Roda fora
        // da thread principal (PostModule): só aloca e calcula, sem tocar em objeto da Unity.
        public static float[] Bake(in GradeSettings grade)
        {
            var data = new float[LutSize * LutSize * LutSize * 4];
            WhiteBalance(grade.Temperature, out float gainR, out float gainB);
            float saturation = 1f + grade.Saturation / 100f;
            float contrast = 1f + grade.Contrast / 100f;
            float cool = grade.ShadowCool / 100f * ShadowCoolRange;
            // Decodificação e balanço dependem de um canal só: tabelas 1D em vez de 3 x 32³ chamadas.
            // Magenta tira verde: é o que leva o céu do fim de tarde de bege a rosado (FH6, R/G ~1,3). O verde pesa 71,5% da
            // luma, então o tint também escurece (GoldenTint 50: ~7%); a calibração do fim de tarde foi feita com isso.
            float gainG = 1f - 0.2f * Math.Clamp(grade.Tint, -100f, 100f) / 100f;
            float[] red = ChannelTable(gainR), green = ChannelTable(gainG), blue = ChannelTable(gainB);
            var curve = new Curve(grade.Slope, grade.Toe);
            int i = 0;
            for (int b = 0; b < LutSize; b++)
                for (int g = 0; g < LutSize; g++)
                    for (int r = 0; r < LutSize; r++)
                    {
                        Grade(red[r], green[g], blue[b], saturation, contrast, out float cr, out float cg, out float cb);
                        CoolShadows(ref cr, cg, ref cb, cool);
                        float limit = Saturation(cr, cg, cb);
                        float or = curve.Apply(cr), og = curve.Apply(cg), ob = curve.Apply(cb);
                        KeepHue(cr, cg, cb, ref or, ref og, ref ob, grade.HueKeep);
                        LimitSaturation(ref or, ref og, ref ob, limit);
                        data[i++] = or;
                        data[i++] = og;
                        data[i++] = ob;
                        data[i++] = 1f;
                    }
            return data;
        }

        // Contraste aplicado à luminância e repassado aos canais pela mesma razão: muda o brilho, não a cor. Por canal,
        // ele separava os canais nos escuros e a folhagem saía mais saturada que no jogo.
        static void Grade(float r, float g, float b, float saturation, float contrast, out float cr, out float cg, out float cb)
        {
            float luma = Luma(r, g, b);
            float scale = luma > 0f ? Contrast(luma, contrast) / luma : 0f;
            luma *= scale;
            cr = MathF.Max(0f, luma + (r * scale - luma) * saturation);
            cg = MathF.Max(0f, luma + (g * scale - luma) * saturation);
            cb = MathF.Max(0f, luma + (b * scale - luma) * saturation);
        }

        // Por canal, o ombro leva cada canal ao branco no seu ritmo: o laranja do céu perto do sol virava amarelo claro,
        // e o jogo sem mod (corte em 255) guardava o laranja. A versão que guarda o matiz tem a luminância da curva e as
        // proporções de cor da entrada, reduzida por inteiro se algum canal passar de 1.
        static void KeepHue(float r, float g, float b, ref float or, ref float og, ref float ob, float keep)
        {
            float inLuma = Luma(r, g, b);
            if (keep <= 0f || inLuma <= 0f) return;
            float scale = Luma(or, og, ob) / inLuma;
            float hr = r * scale, hg = g * scale, hb = b * scale;
            float max = MathF.Max(hr, MathF.Max(hg, hb));
            if (max > 1f) { hr /= max; hg /= max; hb /= max; }
            or += (hr - or) * keep;
            og += (hg - og) * keep;
            ob += (hb - ob) * keep;
        }

        // A curva por canal satura os escuros (o canal menor afunda mais no pé). A saturação que sai não passa da que
        // entrou: só o ajuste "Saturação" muda a cor, a curva não. Escalar o croma em volta da luma por k também baixa o
        // máximo, então k sai de S = k(max-min) / (luma + k(max-luma)) resolvido para S = limite, e não de limite/atual.
        static void LimitSaturation(ref float r, ref float g, ref float b, float limit)
        {
            float max = MathF.Max(r, MathF.Max(g, b)), min = MathF.Min(r, MathF.Min(g, b));
            if (max <= 0f || (max - min) <= limit * max) return;
            float luma = Luma(r, g, b);
            float k = limit * luma / ((max - min) - limit * (max - luma));
            r = MathF.Max(0f, luma + (r - luma) * k);
            g = MathF.Max(0f, luma + (g - luma) * k);
            b = MathF.Max(0f, luma + (b - luma) * k);
        }

        static float Saturation(float r, float g, float b)
        {
            float max = MathF.Max(r, MathF.Max(g, b));
            return max > 0f ? (max - MathF.Min(r, MathF.Min(g, b))) / max : 0f;
        }

        static float Luma(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;

        // A luz do céu já é azul (B/R ~1,5 na sonda), mas o asfalto do jogo é quente e a sombra saía neutra (B/R ~0,9);
        // no FH6 ela fica em ~1,26. O azul entra só abaixo do cinza médio e some até ele, sem mexer nos claros.
        static void CoolShadows(ref float r, float g, ref float b, float amount)
        {
            if (amount <= 0f) return;
            float luma = Luma(r, g, b);
            float weight = 1f - SmoothStep(ShadowCoolFloor, MidGrey, MathF.Max(luma, 0f));
            r *= 1f - amount * weight;
            b *= 1f + amount * weight;
        }

        static float[] ChannelTable(float gain)
        {
            var table = new float[LutSize];
            for (int i = 0; i < LutSize; i++) table[i] = Decode(i) * gain;
            return table;
        }

        static float Decode(int index) => MathF.Max(0f, LogCToLinear(index / (float)(LutSize - 1)));

        // Contraste em log2 ao redor do cinza médio: não mexe na exposição.
        static float Contrast(float x, float contrast) =>
            x <= 0f ? 0f : MidGrey * MathF.Pow(2f, MathF.Log2(x / MidGrey) * contrast);

        // Balanço simples em vermelho/azul: 100 equivale a ~±20% nos dois canais, sem mudar o verde (luminância).
        static void WhiteBalance(float temperature, out float gainR, out float gainB)
        {
            float t = Math.Clamp(temperature, -100f, 100f) / 100f;
            gainR = 1f + 0.2f * t;
            gainB = 1f - 0.2f * t;
        }

        static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
