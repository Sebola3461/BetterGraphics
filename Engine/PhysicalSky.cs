using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Céu físico da 2.0 (shaders AtmosphereLut e PhysicalSky, validados lá contra as fotos) no lugar do skybox do Enviro:
    // Rayleigh dá o azul em cima e o rosa/laranja no horizonte do fim de tarde, o que o céu do Enviro (uma cor só) não tem.
    // Roda logo depois do Update e do LateUpdate do Enviro (EnviroHook), que reescreve o skybox a cada quadro.
    // A transmitância e o espalhamento múltiplo só mudam com aerossol, neblina, Mie e albedo; a vista do céu depende do
    // sol e é refeita uma vez por quadro (192x108, barata).
    internal sealed unsafe class PhysicalSky
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void GetProbe(float* sh);

        // Mesmas constantes do Atmosphere.cginc (km).
        static readonly Vector3 RayleighScattering = new(5.802e-3f, 13.558e-3f, 33.1e-3f);
        static readonly Vector3 OzoneAbsorption = new(1.30e-3f, 1.90e-3f, 0.12e-3f);
        const float RGround = 6360f, RTop = 6460f, MieExtinction = 4.44e-3f, CameraHeightKm = 0.05f;
        const int TransmittanceSteps = 48;
        // Fração do sol que o ar devolve no contraluz com GodRaysGlow = 1: cerca de 1,3 de luminância junto ao sol baixo.
        const float GlowScatter = 0.012f;

        readonly AtmosphereTuning _tuning;
        readonly AerialFog _fog = new();
        readonly GodRays _godRays = new();
        readonly float[] _probe = new float[27];
        GetProbe _getProbe;
        bool _noProbe, _noShader;
        Material _lutMaterial, _skyMaterial, _enviroSky;
        RenderTexture _transmittance, _multiScattering, _skyView, _aerial;
        float _builtAerosol = -1f, _builtMieG = -1f, _builtAlbedo = -1f, _builtHaze = -1f, _haze;
        bool _fogSaved, _origDistanceFog, _origHeightFog, _origVolumeLighting, _origDirVolumeLighting;
        IntPtr _fogOwner;
        float _origSkyFog, _origCloudExposure, _writtenSkyFog = float.NaN;
        int _frame = -1;
        Vector3 _sunColor = Vector3.one, _sunTint = Vector3.one;
        float _skyBrightness = 1f;
        float _sunIntensity;

        internal PhysicalSky(AtmosphereTuning tuning) => _tuning = tuning;

        internal bool Available => !_noShader;

        bool Ensure()
        {
            if (_noShader) return false;
            if (_skyMaterial != null) return true;
            var lut = ShaderPackage.Load("AtmosphereLut");
            var sky = ShaderPackage.Load("PhysicalSky");
            if (lut == null || sky == null || !_fog.Prepare()) { _noShader = true; return false; }
            _godRays.Prepare();
            _lutMaterial = new Material(lut) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            _skyMaterial = new Material(sky) { name = "BetterGraphics_PhysicalSky", hideFlags = HideFlags.DontUnloadUnusedAsset };
            _transmittance = Lut(256, 64, "BetterGraphics_AtmTransmittance");
            _multiScattering = Lut(32, 32, "BetterGraphics_AtmMultiScat");
            _skyView = Lut(192, 108, "BetterGraphics_AtmSkyView");
            _aerial = Lut(2048, 32, "BetterGraphics_AtmAerial");
            return true;
        }

        static RenderTexture Lut(int width, int height, string name)
        {
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            texture.Create();
            return texture;
        }

        // cover: 0 céu limpo, 1 céu fechado ou chuva (corta o sol que ilumina o ar e a cena).
        internal void AfterEnviro(Il2Cpp.EnviroSky sky, float cover, bool aerialFog, Camera camera)
        {
            if (sky == null || !Ensure()) return;
            // Depois do Update e do LateUpdate: as tabelas uma vez por quadro, o skybox nas duas vezes.
            if (Time.frameCount == _frame) { KeepSkybox(); return; }
            _frame = Time.frameCount;
            if (!_transmittance.IsCreated()) { _transmittance.Create(); _multiScattering.Create(); _skyView.Create(); _aerial.Create(); _builtAerosol = -1f; }
            var current = RenderSettings.skybox;
            if (current != null && current != _skyMaterial) _enviroSky = current;

            _skyBrightness = SkyBrightness(SunDirection(sky).y);
            SetAtmosphereGlobals(sky, cover);
            RebuildFixedTables();
            Graphics.Blit(null, _skyView, _lutMaterial, 2);
            SetSkyMaterial(sky, cover);
            KeepSkybox();
            ApplyFog(sky, aerialFog, camera);
            _godRays.Frame(aerialFog, camera, SunDirection(sky), _sunColor, _sunTint * (SunScale(cover) * GlowScatter), cover, _tuning.GodRays, _tuning.GodRaysGlow, sky.interiorMode);
        }

        void KeepSkybox()
        {
            if (RenderSettings.skybox != _skyMaterial) RenderSettings.skybox = _skyMaterial;
        }

        void SetAtmosphereGlobals(Il2Cpp.EnviroSky sky, float cover)
        {
            Shader.SetGlobalFloat("_BG_AtmAerosol", _tuning.Aerosol);
            Shader.SetGlobalFloat("_BG_AtmMieG", _tuning.MieG);
            Shader.SetGlobalFloat("_BG_AtmGroundAlbedo", _tuning.GroundAlbedo);
            Shader.SetGlobalFloat("_BG_AtmCameraHeight", CameraHeightKm);
            Shader.SetGlobalVector("_BG_AtmSunDir", SunDirection(sky));
            // A neblina é a do clima do Enviro: cada clima mantém a visibilidade dele, e a cor passa a sair da atmosfera.
            _haze = Mathf.Max(0f, RenderSettings.fogDensity * sky.fogSettings.distanceFogIntensity * 1000f * _tuning.FogMatch);
            Shader.SetGlobalFloat("_BG_AtmHaze", _haze);
            Shader.SetGlobalFloat("_BG_AtmHazeHeight", _tuning.HazeHeight);
            Shader.SetGlobalFloat("_BG_AtmSunScale", SunScale(cover));
            Shader.SetGlobalTexture("_BG_TransmittanceLut", _transmittance);
            Shader.SetGlobalTexture("_BG_MultiScatLut", _multiScattering);
            Shader.SetGlobalTexture("_BG_SkyViewLut", _skyView);
        }

        // A neblina muda devagar com o clima: refaz as tabelas fixas quando ela anda mais de 1%.
        void RebuildFixedTables()
        {
            bool hazeMoved = Mathf.Abs(_haze - _builtHaze) > 0.01f * Mathf.Max(_builtHaze, 0.01f);
            if (!hazeMoved && _builtAerosol == _tuning.Aerosol && _builtMieG == _tuning.MieG && _builtAlbedo == _tuning.GroundAlbedo) return;
            Graphics.Blit(null, _transmittance, _lutMaterial, 0);
            Graphics.Blit(null, _multiScattering, _lutMaterial, 1);
            (_builtAerosol, _builtMieG, _builtAlbedo, _builtHaze) = (_tuning.Aerosol, _tuning.MieG, _tuning.GroundAlbedo, _haze);
        }

        void ApplyFog(Il2Cpp.EnviroSky sky, bool aerialFog, Camera camera)
        {
            var settings = sky.fogSettings;
            // Instância nova do Enviro (troca de cena) pode chegar aqui antes do aviso de cena: recaptura antes de gravar,
            // senão o "original" dela seria o valor do mod.
            if (_fogSaved && sky.Pointer != _fogOwner) _fogSaved = false;
            if (!_fogSaved)
            {
                _fogSaved = true;
                _fogOwner = sky.Pointer;
                _origSkyFog = settings.skyFogIntensity;
                _origDistanceFog = settings.distanceFog;
                _origHeightFog = settings.heightFog;
                _origCloudExposure = sky.cloudsSettings.cloudsExposure;
                _origVolumeLighting = sky.volumeLighting;
                _origDirVolumeLighting = sky.volumeLightSettings != null && sky.volumeLightSettings.dirVolumeLighting;
                _writtenSkyFog = float.NaN;
            }
            // Parte da névoa que o Enviro pinta no céu fica (SkyEnviroFog): ela dá às nuvens perto do sol o dourado do
            // horizonte, que o céu físico sozinho não dá. As nuvens ganham exposição própria pelo mesmo motivo.
            // O Enviro muda a névoa do céu com o clima (1,23 limpo, 1,06 Cloudy 4, 2,0 Foggy): o que não é o valor que o
            // mod escreveu vira a base, como no sol.
            if (!float.IsNaN(_writtenSkyFog) && !Mathf.Approximately(settings.skyFogIntensity, _writtenSkyFog)) _origSkyFog = settings.skyFogIntensity;
            settings.skyFogIntensity = _origSkyFog * _tuning.EnviroSkyFog;
            _writtenSkyFog = settings.skyFogIntensity;
            // À noite o reforço de dia deixava as nuvens cinza-claras e o céu a lum 103 contra 12 do jogo, "entardecer
            // nublado" (E4b): a exposição delas vai para a de noite junto com o sol.
            float night = Core.ExposureContext.NightFromSun(EnviroSun.ElevationDegrees());
            sky.cloudsSettings.cloudsExposure = _origCloudExposure * Mathf.Lerp(_tuning.CloudExposure, _tuning.NightCloudExposure, night);
            if (aerialFog)
            {
                Graphics.Blit(null, _aerial, _fog.Material, 0);
                Shader.SetGlobalTexture("_BG_AerialLut", _aerial);
                SetFogAmbient();
            }
            settings.distanceFog = !aerialFog && _origDistanceFog;
            settings.heightFog = !aerialFog && _origHeightFog;
            // O dirVolumeLighting do Enviro roda em [ImageEffectOpaque] (1/4 de resolução + blur bilateral) antes dos
            // vidros transparentes: em contraluz ele lava peças pretas, caixas de roda e pneus sombreados com um véu
            // laranja mais claro que as próprias janelas. As nuvens volumétricas continuam independentes e intactas.
            sky.volumeLighting = false;
            if (sky.volumeLightSettings != null) sky.volumeLightSettings.dirVolumeLighting = false;
            var esr = camera != null ? camera.GetComponent<Il2Cpp.EnviroSkyRendering>() : null;
            if (esr != null) { esr.volumeLighting = false; esr.dirVolumeLighting = false; }
            _fog.Frame(aerialFog, camera, _tuning.CloudBaseLight, _tuning.CloudHaze, sky.interiorMode ? 0f : 1f - night);
        }

        // Média da sonda ambiente em todas as direções (só o termo constante sobrevive à média) e a fração da extinção
        // perto do chão que é neblina. RenderSettings.ambientProbe saiu do C# no IL2CPP; a função nativa ficou.
        void SetFogAmbient()
        {
            var ambient = Vector3.zero;
            if (!_noProbe)
            {
                _getProbe ??= Native.Resolve<GetProbe>("UnityEngine.RenderSettings::get_ambientProbe_Injected");
                if (_getProbe == null) _noProbe = true;
                else
                {
                    fixed (float* f = _probe) _getProbe(f);
                    ambient = new Vector3(_probe[0], _probe[9], _probe[18]);
                }
            }
            Shader.SetGlobalVector("_BG_FogAmbient", ambient);
            float clean = 0.0331f + MieExtinction * _tuning.Aerosol;
            Shader.SetGlobalFloat("_BG_FogHazeShare", _haze / (_haze + clean));
        }

        // Sol que ilumina o ar: o do topo, cortado pelo céu fechado como a luz direcional.
        // O brilho do céu tem ajuste próprio: com o sol da cena mais forte (asfalto ao sol), o céu do mesmo sol ficava escuro
        // perto do chão e o meio-dia parecia fim de tarde.
        float SunScale(float cover) => Mathf.PI * _tuning.SunIntensity * _skyBrightness * (1f - 0.35f * cover);

        // Com o sol baixo o céu claro fazia a exposição fechar e apagava o dourado das fachadas (medido às 18h30).
        float SkyBrightness(float sunY)
        {
            float elevation = Mathf.Asin(Mathf.Clamp(sunY, -1f, 1f)) * Mathf.Rad2Deg;
            float high = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 30f, elevation));
            return Mathf.Lerp(_tuning.SkyBrightnessLowSun, _tuning.SkyBrightness, high);
        }

        void SetSkyMaterial(Il2Cpp.EnviroSky sky, float cover)
        {
            var m = _skyMaterial;
            m.SetFloat("_BG_SkyScale", SunScale(cover));
            m.SetFloat("_BG_SunDiskMax", _tuning.SunDiskMax);
            float glow = _tuning.CityGlow;
            // Azulado como nas fotos de São Paulo à noite (B/R ~1,5).
            var glowColor = new Vector4(glow * 0.8f, glow * 0.95f, glow * 1.2f, 0f);
            m.SetVector("_BG_SkyCityGlow", glowColor);
            Shader.SetGlobalVector("_BG_SkyCityGlow", glowColor);
            var w = sky.currentWeatherSkyMod;
            var weather = new Vector4(w.r, w.g, w.b, w.a);
            m.SetVector("_BG_SkyWeather", weather);
            Shader.SetGlobalVector("_BG_SkyWeather", weather);
            SetNightSky(sky, m);
        }

        // Estrelas, galáxia e lua do Enviro: texturas do material dele e valores que ele põe nos globais.
        void SetNightSky(Il2Cpp.EnviroSky sky, Material m)
        {
            var e = _enviroSky;
            if (e != null)
            {
                if (e.HasProperty("_Stars")) m.SetTexture("_Stars", e.GetTexture("_Stars"));
                if (e.HasProperty("_Galaxy")) m.SetTexture("_Galaxy", e.GetTexture("_Galaxy"));
                if (e.HasProperty("_MoonTex")) m.SetTexture("_MoonTex", e.GetTexture("_MoonTex"));
            }
            m.SetMatrix("_BG_StarsMatrix", PickMatrix(e, "_StarsMatrix"));
            m.SetFloat("_BG_StarsIntensity", PickFloat(e, "_StarsIntensity"));
            m.SetFloat("_BG_GalaxyIntensity", PickFloat(e, "_GalaxyIntensity"));
            float moonBrightness = Mathf.Max(PickFloat(e, "_MoonBrightness"), 0f);
            m.SetFloat("_BG_MoonBrightness", moonBrightness);
            m.SetFloat("_BG_MoonAngle", _tuning.MoonAngle);
            var components = sky.Components;
            var moonDir = components != null && components.Moon != null ? (components.Moon.transform.position - sky.transform.position).normalized : Vector3.down;
            m.SetVector("_BG_MoonDir", moonDir);
            // Halo só com a lua acima do horizonte; a força acompanha o brilho que o Enviro dá à lua (fase).
            float halo = _tuning.MoonGlow * Mathf.Clamp01(moonDir.y * 5f) * moonBrightness;
            m.SetVector("_BG_MoonGlow", new Vector4(halo * 0.9f, halo * 0.95f, halo, 0f));
        }

        static Matrix4x4 PickMatrix(Material e, string name)
        {
            if (e != null)
            {
                var value = e.GetMatrix(name);
                if (value != Matrix4x4.zero) return value;
            }
            var global = Shader.GetGlobalMatrix(name);
            return global != Matrix4x4.zero ? global : Matrix4x4.identity;
        }

        // O Enviro põe alguns valores no material e outros como globais: vale o que estiver preenchido.
        static float PickFloat(Material e, string name)
        {
            if (e != null)
            {
                float value = e.GetFloat(name);
                if (value != 0f) return value;
            }
            return Shader.GetGlobalFloat(name);
        }

        // Luz do sol com a cor e a força que sobram depois da atmosfera: branca ao meio-dia, dourada e fraca no fim da
        // tarde. À noite a luz direcional do Enviro é a lua e fica com ele.
        // enviroIntensity: a força que o Enviro tinha dado à luz neste quadro. golden: 0 a 1, sol baixo.
        internal void DriveSun(Il2Cpp.EnviroSky sky, Light light, float cover, float enviroIntensity, float golden)
        {
            if (_noShader || sky == null || light == null) return;
            if (sky.isNight)
            {
                // À noite a direcional é a lua. Com a exposição que faz os postes brilharem, o luar do Enviro deixava rua
                // sem poste cinza-clara (fachada às 21h p50 79 contra 31 do jogo, E4b): a lua fica fraca perto do poste.
                // Cresce com a noite: o Enviro passa do sol à lua com o sol a ~-5° e a direcional ia de 0 a 0,57 em seis
                // minutos de jogo (E4b); assim o degrau cai para ~0,13 e a noite plena fica igual.
                light.intensity = enviroIntensity * _tuning.MoonLight * Core.ExposureContext.NightFromSun(EnviroSun.ElevationDegrees());
                return;
            }
            var dir = SunDirection(sky);
            var transmittance = SunTransmittance(dir.y, _tuning.Aerosol);
            // O disco (0,27°) entra no horizonte aos poucos.
            transmittance *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.0047f, 0.0047f, dir.y));
            float rawMax = Mathf.Max(transmittance.x, Mathf.Max(transmittance.y, transmittance.z));
            // O brilho do contraluz no ar fica com a cor da atmosfera, sem a adaptação de luz do dia: é ele que dá o dourado.
            _sunTint = rawMax > 1e-6f ? transmittance / rawMax : Vector3.one;
            // Adaptação cromática diurna (D65): sem referência do zênite, a extinção Rayleigh deixava o sol
            // amarelado/marrom mesmo ao meio-dia (~0,75 de azul). Normalizando pela transmitância de sol alto,
            // o meio-dia fica luz diurna limpa/neutra e o pôr do sol continua naturalmente dourado.
            var dayRef = SunTransmittance(0.85f, _tuning.Aerosol);
            var adapted = new Vector3(
                transmittance.x / Mathf.Max(dayRef.x, 1e-4f),
                transmittance.y / Mathf.Max(dayRef.y, 1e-4f),
                transmittance.z / Mathf.Max(dayRef.z, 1e-4f));
            float max = Mathf.Max(adapted.x, Mathf.Max(adapted.y, adapted.z));
            _sunColor = max > 1e-6f ? adapted / max : Vector3.one;
            // Debaixo de céu fechado quase não há sol direto: a luz chega espalhada pelo céu.
            _sunIntensity = _tuning.SunIntensity * rawMax * (1f - 0.9f * cover);
            // Com o sol baixo o ar tira quase toda a força dele: na hora dourada a luz nunca fica abaixo da que o Enviro
            // dá, e o que está no sol não fica mais apagado que no jogo. A cor continua a da atmosfera.
            _sunIntensity = Mathf.Lerp(_sunIntensity, Mathf.Max(_sunIntensity, enviroIntensity * (1f - 0.9f * cover)), golden);
            _sunIntensity *= Core.DayCurve.MorningSun(Tempo.HoraDecimal, _tuning.MorningSun);
            light.color = new Color(_sunColor.x, _sunColor.y, _sunColor.z, 1f);
            light.intensity = _sunIntensity;
        }

        // Transmitância do topo da atmosfera até a câmera na direção do sol (0 com o sol atrás da Terra).
        Vector3 SunTransmittance(float mu, float aerosol)
        {
            float r = RGround + CameraHeightKm;
            float b = r * mu, disc = b * b - (r * r - RGround * RGround);
            if (disc > 0f && -b - Mathf.Sqrt(disc) > 0f) return Vector3.zero;
            float t = -b + Mathf.Sqrt(b * b - (r * r - RTop * RTop));
            float dt = t / TransmittanceSteps;
            var depth = Vector3.zero;
            for (int i = 0; i < TransmittanceSteps; i++)
            {
                float s = (i + 0.5f) * dt;
                float h = Mathf.Sqrt(r * r + s * s + 2f * r * mu * s) - RGround;
                float ozone = Mathf.Max(0f, 1f - Mathf.Abs(h - 25f) / 15f);
                float mie = MieExtinction * aerosol * Mathf.Exp(-h / 1.2f) + _haze * Mathf.Exp(-h / _tuning.HazeHeight);
                depth += (RayleighScattering * Mathf.Exp(-h / 8f) + Vector3.one * mie + OzoneAbsorption * ozone) * dt;
            }
            return new Vector3(Mathf.Exp(-depth.x), Mathf.Exp(-depth.y), Mathf.Exp(-depth.z));
        }

        // Objeto Sun do Enviro: segue o sol também à noite (a luz direcional vira a lua).
        internal static Vector3 SunDirection(Il2Cpp.EnviroSky sky)
        {
            var components = sky.Components;
            if (components != null && components.Sun != null) return (components.Sun.transform.position - sky.transform.position).normalized;
            var sun = RenderSettings.sun;
            return sun != null ? -sun.transform.forward : Vector3.up;
        }

        internal void Restore(Il2Cpp.EnviroSky sky)
        {
            if (_enviroSky != null && RenderSettings.skybox == _skyMaterial) RenderSettings.skybox = _enviroSky;
            // Só devolve a névoa ao Enviro de onde ela foi lida: depois de uma troca de cena pode ser outra instância.
            if (_fogSaved && sky != null && sky.Pointer == _fogOwner)
            {
                sky.fogSettings.skyFogIntensity = _origSkyFog;
                sky.fogSettings.distanceFog = _origDistanceFog;
                sky.fogSettings.heightFog = _origHeightFog;
                sky.cloudsSettings.cloudsExposure = _origCloudExposure;
                sky.volumeLighting = _origVolumeLighting;
                if (sky.volumeLightSettings != null) sky.volumeLightSettings.dirVolumeLighting = _origDirVolumeLighting;
                var cam = GameplayCamera.Current;
                var esr = cam != null ? cam.GetComponent<Il2Cpp.EnviroSkyRendering>() : null;
                if (esr != null) { esr.volumeLighting = _origVolumeLighting; esr.dirVolumeLighting = _origDirVolumeLighting; }
            }
            _fogSaved = false;
            _writtenSkyFog = float.NaN;
            // Vetor zero: o reflexo diferido (que segue ligado sem o céu) entende como "sem sol" e não atenua o contraluz.
            Shader.SetGlobalVector("_BG_AtmSunDir", Vector4.zero);
            _fog.Remove();
            _godRays.Remove();
        }

        internal void SceneChanged(Il2Cpp.EnviroSky sky)
        {
            Restore(sky);
            _enviroSky = null;
        }

        internal string Describe() => _noShader
            ? "céu: sem shader"
            : FormattableString.Invariant($"céu {(RenderSettings.skybox == _skyMaterial && _skyMaterial != null ? "físico" : "Enviro")}, neblina {_haze:0.000}/km, brilho {_skyBrightness:0.00}, sol na cena {_sunIntensity:0.000} cor ({_sunColor.x:0.00}, {_sunColor.y:0.00}, {_sunColor.z:0.00}), ambiente médio ({_probe[0]:0.000}, {_probe[9]:0.000}, {_probe[18]:0.000})");
    }
}
