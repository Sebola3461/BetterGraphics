using Il2Cpp;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Como o jogo estava antes da foto. Tempo e câmera voltam por métodos separados: se a câmera falhar, o jogo já voltou
    // a andar.
    internal sealed class PhotoRestorePoint
    {
        readonly MouseOrbitCSHARP.ZipoCamera _view;
        readonly float _fieldOfView, _nearClip, _timeScale;
        readonly Transform _parent;
        readonly Vector3 _fromBus, _localPosition;
        readonly Quaternion _rotation, _localRotation;
        readonly int _buttonView;
        bool _frozen;

        internal PhotoRestorePoint(Camera camera)
        {
            Camera = camera;
            _view = MouseOrbitCSHARP.MEP_SelCamera;
            _fieldOfView = camera.fieldOfView;
            _nearClip = camera.nearClipPlane;
            _parent = camera.transform.parent;
            _fromBus = camera.transform.position - VehicleBody.Center();
            _rotation = camera.transform.rotation;
            _localPosition = camera.transform.localPosition;
            _localRotation = camera.transform.localRotation;
            _buttonView = MouseOrbitCSHARP.instance.posCameraBotoesPainel;
            _timeScale = Time.timeScale;
        }

        internal Camera Camera { get; }
        internal bool Frozen => _frozen;

        // taPausado junto: é por ele que o SDK, o som da Fase Extra e os outros mods sabem que o jogo parou.
        internal void Freeze()
        {
            _frozen = true;
            if (Time.timeScale != 0f) Time.timeScale = 0f;
            if (!MepMobileControls.taPausado) MepMobileControls.taPausado = true;
        }

        internal void RestoreTime()
        {
            if (!_frozen) return;
            _frozen = false;
            MepMobileControls.taPausado = false;
            // Uma troca de cena já pode ter posto o tempo dela.
            if (Time.timeScale == 0f) Time.timeScale = _timeScale > 0f ? _timeScale : 1f;
        }

        internal void RestoreCamera()
        {
            var orbit = MouseOrbitCSHARP.instance;
            if (Camera == null || orbit == null) return;
            SelectView(orbit);
            // Só a câmera livre guarda o lugar em si mesma; as outras o jogo recalcula. A origem do mundo pode ter andado
            // durante a foto, por isso a posição é relativa ao ônibus.
            if (WasFree)
            {
                // O jogador pode ter soltado a câmera do ônibus, e a vista externa a prende de novo.
                Camera.transform.SetParent(_parent, true);
                Camera.transform.position = VehicleBody.Center() + _fromBus;
                Camera.transform.rotation = _rotation;
            }
            Camera.fieldOfView = _fieldOfView;
            Camera.nearClipPlane = _nearClip;
        }

        // As funções F1 a F4 do jogo repõem carroceria, motorista e o pai da câmera de cada vista.
        void SelectView(MouseOrbitCSHARP orbit)
        {
            switch (_view)
            {
                case MouseOrbitCSHARP.ZipoCamera.camSalao:
                    orbit.CameraF2();
                    break;
                case MouseOrbitCSHARP.ZipoCamera.camExternaGiro:
                    orbit.CameraF3();
                    break;
                case MouseOrbitCSHARP.ZipoCamera.camExternaLivre:
                case MouseOrbitCSHARP.ZipoCamera.camExternaMouseLivre:
                    orbit.CameraF4();
                    MouseOrbitCSHARP.MEP_SelCamera = _view;
                    break;
                case MouseOrbitCSHARP.ZipoCamera.camBotoesPainel:
                    SelectButtonView(orbit);
                    break;
                default:
                    orbit.CameraF1();
                    break;
            }
        }

        // Aberta pelos números, a vista não guarda o índice (fica -1): quem diz o botão é o pai da câmera.
        void SelectButtonView(MouseOrbitCSHARP orbit)
        {
            orbit.CameraBotoesPainel(Mathf.Max(0, _buttonView));
            orbit.posCameraBotoesPainel = _buttonView;
            Camera.transform.SetParent(_parent, false);
            Camera.transform.localPosition = _localPosition;
            Camera.transform.localRotation = _localRotation;
        }

        internal bool WasFree => _view is MouseOrbitCSHARP.ZipoCamera.camExternaLivre or MouseOrbitCSHARP.ZipoCamera.camExternaMouseLivre;
        internal bool WasInside => _view is MouseOrbitCSHARP.ZipoCamera.camInterna or MouseOrbitCSHARP.ZipoCamera.camSalao or MouseOrbitCSHARP.ZipoCamera.camBotoesPainel;
    }
}
