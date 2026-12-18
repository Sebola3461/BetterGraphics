using System;
using System.Collections.Generic;
using BetterGraphics.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Atmosfera: céu físico, sol pela atmosfera e luz ambiente vinda do céu. O Enviro reescreve skybox, sol e ambiente
    // a cada quadro, então tudo é aplicado logo depois dele (EnviroHook) e não por vigia.
    // Níveis: Low = céu físico e sol; Medium e acima = mais a névoa por perspectiva aérea e o ambiente do céu.
    internal sealed class AtmosphereModule : IGraphicsModule
    {
        const float CoverTimeConstantS = 3f;
        // Histerese: devolve ao Enviro com o céu 55% fechado e retoma abaixo de 45%; num limite só, um clima parado
        // perto dele alternava os dois céus a cada quadro.
        const float HandBackCover = 0.55f, ResumeCover = 0.45f;
        // Sol e ambiente passam aos do Enviro entre estes dois níveis de céu fechado, antes da troca de céu: na troca e na
        // volta os dois já são os dele, e a luz não salta.
        const float BlendStartCover = 0.2f;
        const float DenseHazeStart = 0.5f, DenseHazeFull = 2f;
        const float SkyShare = 1.15f, EquatorShare = 1.05f, GroundShare = 0.85f;

        static readonly IReadOnlyList<string> Owned = new[] { Core.Effects.Sky, Core.Effects.SunLight, Core.Effects.AmbientLight };

        // O gancho do Enviro é estático (Harmony); o módulo ligado se registra aqui.
        internal static AtmosphereModule Active { get; private set; }

        readonly FrameBudget _budget;
        readonly Action _afterEnviro;
        readonly AtmosphereTuning _tuning;
        readonly PhysicalSky _sky;
        readonly WeatherFade _rainFade = WeatherFade.ForRain();
        ModuleTier _tier;
        Light _sun;
        Color _sunBaseColor, _sunWrittenColor;
        float _sunBaseIntensity, _sunWrittenIntensity = float.NaN;
        bool _ambientSaved;
        AmbientMode _baseAmbientMode;
        Color _baseAmbientColor, _baseEquatorColor, _baseGroundColor, _writtenAmbientColor;
        float _baseAmbientIntensity, _ambientScale, _cover;
        bool _handedBack, _failed;
        int _ambientScene = -1;
        int _coverFrame = -1;
        Il2Cpp.EnviroSky _pendingSky;

        internal AtmosphereModule(Settings settings, FrameBudget budget)
        {
            _budget = budget;
            _afterEnviro = AfterEnviro;
            _tuning = new AtmosphereTuning(settings);
            _sky = new PhysicalSky(_tuning);
        }

        public string Id => ModuleIds.Atmosphere;
        public IReadOnlyList<string> Effects => Owned;

        public void Enable(ModuleTier tier)
        {
            _tier = tier;
            Active = this;
            NativeConflictPatches.SuppressAtmosphere = true;
        }

        public void Disable()
        {
            NativeConflictPatches.SuppressAtmosphere = false;
            Active = null;
            var sky = EnviroSun.Sky;
            _sky.Restore(sky);
            RestoreSun();
            RestoreAmbient();
            _tier = ModuleTier.Off;
        }

        public void OnGameStateChanged(GameStateChange change)
        {
            if ((change & GameStateChange.Scene) == 0) return;
            // Com o Enviro persistente entre cenas, a névoa dele ainda tem o valor do mod: devolve antes de esquecer, senão
            // o "original" da cena seguinte seria o do mod. Skybox, sol e ambiente são da cena nova ou o Enviro reescreve.
            _sky.SceneChanged(EnviroSun.Sky);
            _sun = null;
            _sunWrittenIntensity = float.NaN;
            _ambientSaved = false;
        }

        // Erro depois do Enviro: o Tick lança, e o host tira o módulo de cena e devolve o original pelo Disable.
        public void Tick()
        {
            if (!_failed) return;
            _failed = false;
            throw new InvalidOperationException("a atmosfera falhou depois do Enviro");
        }

        // Chamado pelo gancho do Enviro, no Update e no LateUpdate. Dentro do orçamento: o custo aparece no "quadros".
        internal void Run(Il2Cpp.EnviroSky sky)
        {
            _pendingSky = sky;
            if (_budget.Run(ModuleIds.Atmosphere + ".enviro", _afterEnviro)) return;
            _failed = true;
            Active = null;
        }

        void AfterEnviro()
        {
            var sky = _pendingSky;
            var camera = GameplayCamera.Current;
            if (camera == null || sky == null) return;
            // O gancho roda duas vezes por quadro: a suavização anda uma vez só.
            if (Time.frameCount != _coverFrame)
            {
                _coverFrame = Time.frameCount;
                _rainFade.Update(Clima.Chovendo ? 1f : 0f, Time.unscaledDeltaTime);
                _cover = Approach(_cover, CoverTarget(sky), Time.unscaledDeltaTime, CoverTimeConstantS);
            }
            // Céu fechado (chuva): o céu físico, validado na 2.0 só para céu aberto, saía preto e sem névoa, e o nublado
            // branco do Enviro fica mais perto do FH6. Céu, névoa, sol e ambiente voltam a ele; a chuva é da E7.
            if (_handedBack ? _cover > ResumeCover : _cover >= HandBackCover)
            {
                if (!_handedBack) HandBack(sky);
                return;
            }
            _handedBack = false;
            bool full = _tier >= ModuleTier.Medium;
            _sky.AfterEnviro(sky, _cover, full, camera);
            float own = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BlendStartCover, ResumeCover, _cover));
            DriveSun(sky, own);
            if (full) DriveAmbient(sky, camera, own);
            // Preset trocado para um nível sem ambiente do céu com o jogo rodando: devolve o do Enviro.
            else RestoreAmbient();
        }

        // Céu fechado: cobertura que o Enviro dá ao céu no clima, chuva caindo ou neblina densa. Com neblina acima de
        // ~1/km (Foggy 1 dá 7/km) o céu físico apagava o sol no ar e ficava marrom-oliva no fim de tarde, quando a neblina
        // de verdade é clara; aí vale a do Enviro. Os "cloudy" saem com sol (E1).
        float CoverTarget(Il2Cpp.EnviroSky sky)
        {
            float clouds = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, sky.currentWeatherSkyMod.a));
            float haze = RenderSettings.fogDensity * sky.fogSettings.distanceFogIntensity * 1000f * _tuning.FogMatch;
            float fog = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DenseHazeStart, DenseHazeFull, haze));
            return Mathf.Max(Mathf.Max(clouds, fog), _rainFade.Value);
        }

        void HandBack(Il2Cpp.EnviroSky sky)
        {
            _sky.Restore(sky);
            RestoreSun();
            RestoreAmbient();
            _handedBack = true;
        }

        // own: 1 = sol do mod, 0 = o do Enviro.
        void DriveSun(Il2Cpp.EnviroSky sky, float own)
        {
            if (_sun == null)
            {
                var components = sky.Components;
                _sun = components != null && components.DirectLight != null ? components.DirectLight.GetComponent<Light>() : null;
                if (_sun == null) return;
            }
            // O que não é o valor que o mod escreveu foi o Enviro: vira a base a devolver ao desligar.
            if (float.IsNaN(_sunWrittenIntensity) || !Mathf.Approximately(_sun.intensity, _sunWrittenIntensity) || _sun.color != _sunWrittenColor)
            {
                _sunBaseIntensity = _sun.intensity;
                _sunBaseColor = _sun.color;
            }
            float golden = ExposureContext.GoldenFromSun(EnviroSun.ElevationDegrees());
            _sky.DriveSun(sky, _sun, _cover, _sunBaseIntensity, float.IsNaN(golden) ? 0f : golden);
            _sun.intensity = Mathf.Lerp(_sunBaseIntensity, _sun.intensity, own);
            _sun.color = Color.Lerp(_sunBaseColor, _sun.color, own);
            _sunWrittenIntensity = _sun.intensity;
            _sunWrittenColor = _sun.color;
        }

        // O ambiente é a cor que o Enviro calcula para a hora (azulada de dia, laranja no fim de tarde), em três faixas:
        // de cima, do horizonte e mais fraca de baixo (o Flat dele iluminava a sombra igual de todos os lados). Pelo céu
        // físico (Skybox + DynamicGI) o chão do fim de tarde ficava azul: com o sol a 5° a luz direta quase não chega no
        // chão e só sobrava o azul do alto (E2b, asfalto B/R 1,19). De dia, fora da cabine, a escala compensa a exposição
        // mais baixa do mod; à noite e na cabine fica a cor do jogo (calibradas na E2), com transição contínua.
        void DriveAmbient(Il2Cpp.EnviroSky sky, Camera camera, float own)
        {
            var current = RenderSettings.ambientSkyColor;
            // RenderSettings são da cena: com cena nova o original é outro, mesmo que o aviso de cena ainda não tenha vindo.
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (_ambientSaved && scene != _ambientScene) _ambientSaved = false;
            if (!_ambientSaved)
            {
                // Modo e cores de antes do mod: é o que desligar devolve.
                _baseAmbientMode = RenderSettings.ambientMode;
                _baseEquatorColor = RenderSettings.ambientEquatorColor;
                _baseGroundColor = RenderSettings.ambientGroundColor;
                _baseAmbientIntensity = RenderSettings.ambientIntensity;
                _baseAmbientColor = current;
                _ambientScene = scene;
                _ambientSaved = true;
            }
            else if (current != _writtenAmbientColor) _baseAmbientColor = current;
            // Zona de interior do Enviro (túnel, garagem): a cor dele já vem escurecida, e a escala de dia clarearia o
            // túnel; lá vale a luz do jogo. Na cabine a luz de fora fica igual à da F1 quando o InteriorModule escurece o
            // salão pelas janelas; sem esse passe, a cabine volta à luz do jogo.
            bool inside = !InteriorModule.Darkening && camera != null && VehicleBody.Contains(camera.transform.position);
            float gameShare = inside || sky.interiorMode ? 1f : ExposureContext.NightFromSun(EnviroSun.ElevationDegrees());
            float scale = Mathf.Lerp(_tuning.Ambient, 1f, gameShare);
            // À noite o ambiente do jogo iluminava rua e salão por igual: pretos levantados e teto da cabine cinza claro,
            // "entardecer nublado" (E4b). Fica o que os postes, os faróis e o painel acendem. Zona de interior do Enviro
            // (túnel) fica com a luz do jogo.
            float night = sky.interiorMode ? 0f : ExposureContext.NightFromSun(EnviroSun.ElevationDegrees());
            scale *= Mathf.Lerp(1f, _tuning.NightAmbient, night);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // De dia a luz de cima é a do céu azul: a sombra do meio-dia fica fria (FH6 B/R ~1,26). Some com o sol baixo,
            // para o chão do fim de tarde continuar quente, e à noite e na cabine.
            float golden = ExposureContext.GoldenFromSun(EnviroSun.ElevationDegrees());
            float blue = _tuning.DaySkyBlue * (1f - gameShare) * (1f - (float.IsNaN(golden) ? 0f : golden));
            var skyTint = new Color(1f - blue, 1f, 1f + blue, 1f);
            // A cor de cima do Enviro puxa para o lilás, e é ela que ilumina o chão.
            float topNeutral = _tuning.DayTopNeutral * (1f - gameShare) * (1f - (float.IsNaN(golden) ? 0f : golden));
            var top = Color.Lerp(_baseAmbientColor, Gray(_baseAmbientColor), topNeutral);
            RenderSettings.ambientSkyColor = top * skyTint * (SkyShare * scale);
            // Dos lados e de baixo a luz é o horizonte, mais pálido que o zênite, e o rebote do chão: de dia a cor sai do azul
            // cru do Enviro para o cinza de mesma luminância. Sem isso a lataria branca ao sol ficava sat 0,10 (foto: 0,04).
            // Some com o sol baixo, como o azul de cima: o rebote quente do fim de tarde é o que dá o chão dourado.
            float neutral = _tuning.DayHorizonNeutral * (1f - gameShare) * (1f - (float.IsNaN(golden) ? 0f : golden));
            var side = Color.Lerp(_baseAmbientColor, Gray(_baseAmbientColor), neutral);
            RenderSettings.ambientEquatorColor = side * (EquatorShare * scale);
            RenderSettings.ambientGroundColor = side * (GroundShare * scale);
            if (own < 1f) BlendAmbientToEnviro(own);
            _writtenAmbientColor = RenderSettings.ambientSkyColor;
            _ambientScale = scale;
        }

        // Mesmas cores que o RestoreAmbient devolve: no Flat as três faixas são a cor de cima do Enviro.
        void BlendAmbientToEnviro(float own)
        {
            bool flat = _baseAmbientMode != AmbientMode.Trilight;
            var equator = flat ? _baseAmbientColor : _baseEquatorColor;
            var ground = flat ? _baseAmbientColor : _baseGroundColor;
            RenderSettings.ambientSkyColor = Color.Lerp(_baseAmbientColor, RenderSettings.ambientSkyColor, own);
            RenderSettings.ambientEquatorColor = Color.Lerp(equator, RenderSettings.ambientEquatorColor, own);
            RenderSettings.ambientGroundColor = Color.Lerp(ground, RenderSettings.ambientGroundColor, own);
        }

        static Color Gray(Color c)
        {
            float luma = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            return new Color(luma, luma, luma, c.a);
        }

        void RestoreSun()
        {
            if (_sun != null && !float.IsNaN(_sunWrittenIntensity))
            {
                _sun.intensity = _sunBaseIntensity;
                _sun.color = _sunBaseColor;
            }
            _sunWrittenIntensity = float.NaN;
        }

        void RestoreAmbient()
        {
            if (!_ambientSaved) return;
            RenderSettings.ambientMode = _baseAmbientMode;
            RenderSettings.ambientSkyColor = _baseAmbientColor;
            RenderSettings.ambientEquatorColor = _baseEquatorColor;
            RenderSettings.ambientGroundColor = _baseGroundColor;
            RenderSettings.ambientIntensity = _baseAmbientIntensity;
            _ambientSaved = false;
        }

        static float Approach(float current, float target, float dt, float timeConstant) =>
            current + (target - current) * (1f - Mathf.Exp(-Mathf.Max(dt, 0f) / timeConstant));

        public string Describe() => _tier == ModuleTier.Off ? "desligado" : FormattableString.Invariant(
            $"{_tier}: {_sky.Describe()}, céu fechado {_cover:0.00}{(_handedBack ? " (céu do Enviro)" : "")}, ambiente {RenderSettings.ambientMode} x{_ambientScale:0.00}");
    }
}
