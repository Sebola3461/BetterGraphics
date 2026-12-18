using System;

namespace BetterGraphics.Core
{
    // Curva do dia calibrada na mão, por hora do relógio do jogo: exposição somada em pontos fixos (5h, 7h, 8h, 12h, 15h
    // e 18h) e força do sol de manhã. Entre os pontos a curva é linear; antes das 4h e depois das 19h vale zero, para a
    // calibração da noite continuar a mesma.
    public static class DayCurve
    {
        public static readonly float[] Hours = { 5f, 7f, 8f, 12f, 15f, 18f };
        const float FadeInHour = 4f, FadeOutHour = 19f;
        const float MorningSunFullHour = 8f, MorningSunStartHour = 7f;

        // ev: um valor por hora de Hours, na mesma ordem.
        public static float Exposure(float hour, float[] ev)
        {
            if (ev == null || ev.Length != Hours.Length || float.IsNaN(hour)) return 0f;
            if (hour <= FadeInHour || hour >= FadeOutHour) return 0f;
            if (hour < Hours[0]) return ev[0] * (hour - FadeInHour) / (Hours[0] - FadeInHour);
            int last = Hours.Length - 1;
            if (hour >= Hours[last]) return ev[last] * (FadeOutHour - hour) / (FadeOutHour - Hours[last]);
            for (int i = 0; i < last; i++)
            {
                if (hour > Hours[i + 1]) continue;
                float t = (hour - Hours[i]) / (Hours[i + 1] - Hours[i]);
                return ev[i] + (ev[i + 1] - ev[i]) * t;
            }
            return 0f;
        }

        // Multiplicador do sol: "morning" até as 7h, chegando a 1 às 8h; o resto do dia, 1.
        public static float MorningSun(float hour, float morning)
        {
            if (float.IsNaN(hour) || hour >= MorningSunFullHour || hour < FadeInHour) return 1f;
            if (hour <= MorningSunStartHour) return morning;
            float t = (hour - MorningSunStartHour) / (MorningSunFullHour - MorningSunStartHour);
            return morning + (1f - morning) * t;
        }
    }
}
