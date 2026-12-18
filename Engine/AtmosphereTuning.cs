using MelonLoader;

namespace BetterGraphics.Engine
{
    // Ajustes do céu físico (seção Avançado e "set" do Lab). Os padrões são os do perfil "Cidade brasileira", calibrado no
    // olho dentro do jogo: ar de cidade com névoa, chão sem lilás, nuvens com base clara.
    internal sealed class AtmosphereTuning
    {
        readonly MelonPreferences_Entry<float> _aerosol, _mieG, _groundAlbedo, _sunIntensity, _sunDiskMax, _cityGlow;
        readonly MelonPreferences_Entry<float> _hazeHeight, _fogMatch, _moonAngle, _moonGlow, _ambient, _skyBrightness, _skyBrightnessLowSun, _enviroSkyFog, _cloudExposure, _daySkyBlue, _horizonNeutral, _nightCloudExposure, _nightAmbient, _moonLight, _godRays, _godRaysGlow, _cloudBaseLight, _cloudHaze, _topNeutral, _morningSun;

        internal AtmosphereTuning(Settings s)
        {
            _aerosol = s.Tune("SkyAerosol", 1.6f, "Aerossol do céu", "Poeira e umidade em relação ao ar limpo: 1 montanha, 3 a 5 cidade grande; mais deixa o céu esbranquiçado", 0f, 10f, 0.1f);
            _mieG = s.Tune("SkyMieG", 0.8f, "Brilho em volta do sol", "Concentração do halo do sol (0 a 0,95)", 0f, 0.95f, 0.01f);
            _groundAlbedo = s.Tune("SkyGroundAlbedo", 0.26f, "Albedo do chão", "Média do chão visto de cima (cidade ~0,15 a 0,2)", 0f, 1f, 0.01f);
            _sunIntensity = s.Tune("SkySunIntensity", 3f, "Sol no topo da atmosfera", "Força do sol antes de atravessar o ar; o do chão é este vezes o que passa", 0f, 5f, 0.05f);
            _sunDiskMax = s.Tune("SkySunDiskMax", 400f, "Teto do disco do sol", "O disco real estoura o bloom e pisca", 0f, 2000f, 10f);
            _cityGlow = s.Tune("SkyCityGlow", 0.015f, "Brilho da cidade no céu", "Poluição luminosa à noite: o céu da cidade não é preto", 0f, 0.2f, 0.001f);
            _hazeHeight = s.Tune("SkyHazeHeight", 0.5f, "Altura da neblina (km)", "Camada de neblina da cidade e do clima", 0.01f, 3f, 0.01f);
            _fogMatch = s.Tune("SkyFogMatch", 0.8f, "Névoa do clima", "Multiplica a densidade da névoa do Enviro (1 = mesma visibilidade)", 0f, 5f, 0.05f);
            _moonAngle = s.Tune("SkyMoonAngle", 0.035f, "Tamanho da lua", "Meio ângulo do disco (rad); a real é 0,0045, o Enviro exagera para ela aparecer", 0.001f, 0.2f, 0.001f);
            _moonGlow = s.Tune("SkyMoonGlow", 0.001f, "Halo da lua", "Luz da lua espalhada no ar", 0f, 0.05f, 0.0005f);
            _skyBrightness = s.Tune("SkyBrightness", 7.5f, "Brilho do céu com sol alto", "Multiplica só o céu e a névoa, não a luz do sol na cena: acerta a razão céu/chão", 0.1f, 10f, 0.05f);
            _skyBrightnessLowSun = s.Tune("SkyBrightnessLowSun", 3.65f, "Brilho do céu com sol baixo", "Abaixo de 5° de sol; entre 5° e 30° anda até o de sol alto", 0.1f, 10f, 0.05f);
            _enviroSkyFog = s.Tune("SkyEnviroFog", 55f, "Névoa do Enviro no céu (%)", "Quanto da névoa que o Enviro pinta no céu e nas nuvens fica junto com o céu físico", 0f, 100f, 1f);
            _cloudExposure = s.Tune("CloudExposure", 2.8f, "Exposição das nuvens", "Multiplica a exposição das nuvens do Enviro: ao lado do céu físico, mais claro, elas ficavam escuras", 0.2f, 5f, 0.05f);
            _daySkyBlue = s.Tune("DaySkyBlue", 0.15f, "Azul da luz de cima de dia", "Quanto a luz ambiente de cima puxa para o azul do céu de dia (sombra fria)", 0f, 0.8f, 0.01f);
            _nightCloudExposure = s.Tune("NightCloudExposure", 0.4f, "Exposição das nuvens à noite", "Multiplica a exposição das nuvens do Enviro à noite (1 = a do jogo; nuvem clara de noite parecia fim de tarde nublado)", 0.1f, 3f, 0.05f);
            _moonLight = s.Tune("MoonLight", 0.5f, "Luz da lua", "Multiplica a luz da lua do Enviro: perto do poste o luar é fraco", 0.05f, 1.5f, 0.01f);
            _nightAmbient = s.Tune("NightAmbient", 0.5f, "Luz ambiente à noite", "Multiplica o ambiente do jogo à noite: ele iluminava tudo por igual e deixava a noite cinza", 0.1f, 1.5f, 0.01f);
            _horizonNeutral = s.Tune("DayHorizonNeutral", 0.6f, "Neutralidade da luz lateral de dia", "Tira o azul da luz que chega pelos lados e de baixo (lataria branca ao sol ficava azulada)", 0f, 1f, 0.01f);
            _topNeutral = s.Tune("DayTopNeutral", 0.7f, "Neutralidade da luz de cima de dia", "Tira a cor crua do Enviro da luz que vem do céu e ilumina o chão (asfalto e calçada arroxeados); o azul do céu volta pelo ajuste acima", 0f, 1f, 0.01f);
            _morningSun = s.Tune("MorningSun", 0.45f, "Força do sol às 7h", "Multiplica o sol até as 7h e chega a 1 às 8h: manhã clara, mas sem sol forte", 0f, 1f, 0.05f);
            _ambient = s.Tune("SkyAmbient", 3f, "Luz ambiente de dia", "Escala da luz ambiente do Enviro de dia (preenchimento da sombra)", 0f, 5f, 0.05f);
            _godRays = s.Tune("GodRays", 0.55f, "Raios de sol (God Rays)", "Intensidade dos raios solares passando por árvores, nuvens e teto (0 desliga)", 0f, 1.5f, 0.05f);
            _godRaysGlow = s.Tune("GodRaysGlow", 1.25f, "Brilho do contraluz", "Ar dourado em volta do sol, mais forte ao longe; não clareia o ônibus perto da câmera (0 desliga)", 0f, 2f, 0.05f);
            _cloudBaseLight = s.Tune("CloudBaseLight", 0.6f, "Luz na base das nuvens", "Piso de brilho da nuvem em relação ao céu ao lado dela, de dia (0 = base do Enviro, quase preta)", 0f, 1.5f, 0.05f);
            _cloudHaze = s.Tune("CloudHaze", 0.5f, "Névoa nas nuvens", "Quanto as nuvens perto do horizonte se misturam ao céu, de dia (0 desliga)", 0f, 1f, 0.05f);
        }

        internal float Aerosol => System.Math.Max(0f, _aerosol.Value);
        internal float MieG => System.Math.Clamp(_mieG.Value, 0f, 0.95f);
        internal float GroundAlbedo => System.Math.Clamp(_groundAlbedo.Value, 0f, 1f);
        internal float SunIntensity => System.Math.Max(0f, _sunIntensity.Value);
        internal float SunDiskMax => System.Math.Max(0f, _sunDiskMax.Value);
        internal float CityGlow => System.Math.Max(0f, _cityGlow.Value);
        internal float HazeHeight => System.Math.Max(0.01f, _hazeHeight.Value);
        internal float FogMatch => System.Math.Max(0f, _fogMatch.Value);
        internal float MoonAngle => System.Math.Clamp(_moonAngle.Value, 0.001f, 0.2f);
        internal float MoonGlow => System.Math.Max(0f, _moonGlow.Value);
        internal float SkyBrightness => System.Math.Max(0.1f, _skyBrightness.Value);
        internal float SkyBrightnessLowSun => System.Math.Max(0.1f, _skyBrightnessLowSun.Value);
        internal float EnviroSkyFog => System.Math.Clamp(_enviroSkyFog.Value / 100f, 0f, 1f);
        internal float CloudExposure => System.Math.Max(0.2f, _cloudExposure.Value);
        internal float DaySkyBlue => System.Math.Clamp(_daySkyBlue.Value, 0f, 0.8f);
        internal float NightCloudExposure => System.Math.Max(0.1f, _nightCloudExposure.Value);
        internal float MoonLight => System.Math.Clamp(_moonLight.Value, 0.05f, 1.5f);
        internal float NightAmbient => System.Math.Clamp(_nightAmbient.Value, 0.1f, 1.5f);
        internal float DayHorizonNeutral => System.Math.Clamp(_horizonNeutral.Value, 0f, 1f);
        internal float DayTopNeutral => System.Math.Clamp(_topNeutral.Value, 0f, 1f);
        internal float MorningSun => System.Math.Clamp(_morningSun.Value, 0f, 1f);
        internal float Ambient => System.Math.Max(0f, _ambient.Value);
        internal float GodRays => System.Math.Clamp(_godRays.Value, 0f, 1.5f);
        internal float GodRaysGlow => System.Math.Clamp(_godRaysGlow.Value, 0f, 2f);
        internal float CloudBaseLight => System.Math.Clamp(_cloudBaseLight.Value, 0f, 1.5f);
        internal float CloudHaze => System.Math.Clamp(_cloudHaze.Value, 0f, 1f);
    }
}
