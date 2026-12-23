using System;

namespace BetterGraphics.Core
{
    public struct ExposureOffsets
    {
        public float DayEv, NightEv, GoldenEv, OvercastEv, CabinEv, CabinNightEv;
        // Um valor por hora de DayCurve.Hours; null desliga a curva.
        public float[] DayCurveEv;
    }

    // Compensação de exposição por contexto, somada à adaptação automática do PPv2. A adaptação leva qualquer cena ao
    // cinza médio; a câmera de verdade não: o dia de chuva fica sombrio, a noite fica escura, e de dentro da cabine o
    // olho abre para o interior. Cada fator anda suave no tempo para a troca não piscar.
    public sealed class ExposureContext
    {
        const float SceneTimeConstantS = 2f;
        const float CabinTimeConstantS = 0.4f;

        float _night = -1f, _golden, _cabin;
        readonly WeatherFade _overcast = WeatherFade.ForRain();

        public float Night => Math.Max(_night, 0f);
        public float Golden => _golden;
        public float Overcast => _overcast.Value;
        public float Cabin => _cabin;
        // A mesma compensação vista de fora do ônibus, esteja a câmera onde estiver.
        public float StreetEv { get; private set; }

        // sunElevation em graus (NaN sem céu, nos menus: vale a hora do relógio).
        public float Update(float hour, float sunElevation, bool raining, string weather, bool inside, in ExposureOffsets offsets, float dt)
        {
            float night = float.IsNaN(sunElevation) ? NightTarget(hour) : NightFromSun(sunElevation);
            float golden = float.IsNaN(sunElevation) ? 0f : GoldenFromSun(sunElevation);
            if (_night < 0f) { _night = night; _golden = golden; _cabin = inside ? 1f : 0f; }
            _night = Approach(_night, night, dt, SceneTimeConstantS);
            _golden = Approach(_golden, golden, dt, SceneTimeConstantS);
            float overcast = _overcast.Update(OvercastTarget(raining, weather), dt);
            _cabin = Approach(_cabin, inside ? 1f : 0f, dt, CabinTimeConstantS);

            float hourEv = DayCurve.Exposure(hour, offsets.DayCurveEv);
            StreetEv = SceneEv(offsets, overcast, 0f) + hourEv;
            // De dia a cabine segura a exposição pelo para-brisa; à noite o interior é que precisa abrir.
            float cabinEv = offsets.CabinEv + (offsets.CabinNightEv - offsets.CabinEv) * _night;
            return SceneEv(offsets, overcast, _cabin) + hourEv + cabinEv * _cabin;
        }

        float SceneEv(in ExposureOffsets offsets, float overcast, float cabin)
        {
            float ev = offsets.DayEv + (offsets.NightEv - offsets.DayEv) * _night;
            // Sol baixo: mantém a exposição da hora dourada consistente entre câmera externa e interna (apenas suavizada
            // um pouco dentro da cabine para preservar a legibilidade do painel).
            ev += offsets.GoldenEv * _golden * (1f - 0.30f * cabin);
            // A chuva escurece a rua; dentro da cabine quem manda é o interior, e somar as duas apagava o salão.
            ev += offsets.OvercastEv * overcast * (1f - _night) * (1f - cabin);
            return ev;
        }

        // Noite pela altura do sol: 0 até o sol 2° abaixo do horizonte, 1 com ele 10° abaixo; a hora azul fica entre os
        // dois. Pelo relógio (17h30 a 19h30), às 18h30 a LUT já era meia noite: o pôr do sol saía cinza (E1b).
        public static float NightFromSun(float elevation) => SmoothStep(-2f, -10f, elevation);

        // Hora dourada: sol baixo, entre 12° e o horizonte, apagando até 2° abaixo dele.
        public static float GoldenFromSun(float elevation) =>
            (1f - SmoothStep(0f, 12f, elevation)) * (1f - SmoothStep(0f, -2f, elevation));

        // Sem céu: 0 de dia, 1 de noite fechada; entardecer das 17h30 às 19h30 e amanhecer das 5h às 6h30.
        public static float NightTarget(float hour)
        {
            if (hour >= 17.5f) return SmoothStep(17.5f, 19.5f, hour);
            if (hour <= 5f) return 1f;
            return 1f - SmoothStep(5f, 6.5f, hour);
        }

        // Presets do Enviro no jogo: "Clear Sky", "Cloudy 1".."4", "Foggy 1", "Light Rain", "Heavy Rain", "Storm".
        // Medido no CCS às 12h (E1): Cloudy 2, Cloudy 4 e Foggy 1 saem com o mesmo sol e a mesma luminância do céu
        // limpo; só os de chuva fecham o céu. Escurecer os "cloudy" deixaria um dia de sol sombrio.
        public static float OvercastTarget(bool raining, string weather)
        {
            if (raining) return 1f;
            string name = (weather ?? "").ToLowerInvariant();
            return name.Contains("rain") || name.Contains("storm") ? 1f : 0f;
        }

        static float Approach(float current, float target, float dt, float timeConstant) =>
            current + (target - current) * (1f - MathF.Exp(-Math.Max(dt, 0f) / timeConstant));

        // Aceita edge0 > edge1 (rampa descendo), como o Mathf.InverseLerp.
        static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
