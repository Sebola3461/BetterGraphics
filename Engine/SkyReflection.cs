using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterGraphics.Engine
{
    // Reflexo do céu para toda a cena: uma sonda só do skybox (máscara vazia, sem objetos), que segue a câmera e é refeita
    // a cada poucos segundos. Sem ela o vidro não refletia nada (lum 1 com transmissão zero, E3): o cubemap padrão da cena
    // não é refeito em execução, e a sonda global do Enviro (GlobalReflections, tempo real) nunca é renderizada no jogo e
    // sai preta. Essa sonda, e qualquer outra em tempo real por script sem textura, fica desligada enquanto esta estiver ativa. A
    // importância é a mesma das sondas do jogo: a sonda do ônibus e sonda local de túnel ou garagem de outro mapa continuam
    // valendo. O vidro do mod lê o céu desta sonda direto (_BG_SkyCube). A sonda do ônibus com o entorno (prédios, rua) é
    // da E5.
    internal sealed class SkyReflection
    {
        const float RefreshS = 4f;
        const int Resolution = 64;
        const float Size = 100000f;
        const float InteriorIntensity = 0.15f;
        const int Importance = 1;

        GameObject _object;
        ReflectionProbe _probe;
        float _nextRender;
        readonly List<ReflectionProbe> _silenced = new();

        internal bool Active => _object != null && _object.activeSelf;

        internal void Frame(Camera camera)
        {
            if (_object == null) Create();
            // Zona de interior do Enviro (túnel, garagem): o céu aberto quase não chega ao reflexo.
            var sky = EnviroSun.Sky;
            float scale = sky != null && sky.interiorMode ? InteriorIntensity : 1f;
            _probe.intensity = scale;
            Shader.SetGlobalFloat("_BG_SkyCubeScale", scale);
            if (!_object.activeSelf) _object.SetActive(true);
            _object.transform.position = camera.transform.position;
            if (Time.unscaledTime < _nextRender) return;
            _nextRender = Time.unscaledTime + RefreshS;
            SilenceBlackProbes();
            _probe.RenderProbe();
            if (_probe.texture != null) Shader.SetGlobalTexture("_BG_SkyCube", _probe.texture);
        }

        void Create()
        {
            _object = new GameObject("BetterGraphics_SkyReflection") { hideFlags = HideFlags.DontSave };
            Object.DontDestroyOnLoad(_object);
            _probe = _object.AddComponent<ReflectionProbe>();
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            _probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            _probe.cullingMask = 0;
            _probe.resolution = Resolution;
            _probe.hdr = true;
            _probe.boxProjection = false;
            _probe.size = Vector3.one * Size;
            _probe.importance = Importance;
            _nextRender = 0f;
        }

        // Sonda nova do jogo (troca de ônibus ou de cena) entra na próxima renovação.
        void SilenceBlackProbes()
        {
            foreach (var probe in Object.FindObjectsOfType<ReflectionProbe>())
            {
                // Só as atualizadas por script (como a do Enviro): uma sonda de quadro a quadro ou de início que ainda não
                // renderizou é legítima.
                if (probe == _probe || !probe.enabled || probe.mode != ReflectionProbeMode.Realtime
                    || probe.refreshMode != ReflectionProbeRefreshMode.ViaScripting || probe.texture != null) continue;
                probe.enabled = false;
                _silenced.Add(probe);
            }
        }

        internal void Disable()
        {
            if (_object != null) _object.SetActive(false);
            // Só devolve o que ainda está como o mod deixou.
            foreach (var probe in _silenced)
                if (probe != null && !probe.enabled) probe.enabled = true;
            _silenced.Clear();
            _nextRender = 0f;
        }
    }
}
