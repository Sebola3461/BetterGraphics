using System;
using BetterGraphics.Core;
using Il2Cpp;
using UnityEngine;

namespace BetterGraphics.Engine
{
    internal sealed class PhotoMode
    {
        const string RequiredSdk = "2.7.0";
        const string Owner = "BetterGraphics.Foto";
        const string NoticeId = "foto";
        const float MenuRequestSeconds = 20f;
        const float NearClip = 0.1f;
        const float GroundClearance = 0.25f, GroundProbeHeight = 0.3f, GroundProbeLength = 200f, HillProbeHeight = 60f;
        const float DefaultYawFromFront = 35f, DefaultPitch = 8f;

        readonly BetterGraphicsMod _mod;
        readonly PhotoControls _controls;
        readonly PhotoCameraRig _rig = new();
        readonly PhotoPanel _panel;
        readonly PhotoLook _look = new();
        readonly PhotoPaint _paint = new();
        readonly PhotoFocus _focus = new();
        readonly PhotoSky _sky = new();
        readonly PhotoOverlays _overlays = new();
        readonly PhotoGrid _grid = new();
        readonly PhotoCapture _capture;

        PhotoRestorePoint _before;
        bool _requested, _startedInRoom, _shotRequested;
        float _requestExpires;
        int _busGeneration, _placedFrame;
        float _lastHeight;

        PhotoMode(BetterGraphicsMod mod)
        {
            _mod = mod;
            _panel = new PhotoPanel(_rig, _look, _paint, _focus, _sky, () => _before?.Frozen == true, () => mod.Post.Enabled, () => mod.Materials.HasBusPaint, Reframe, RequestShot);
            _capture = new PhotoCapture(
                path => Notify(Gravidade.Info, "Foto salva", path),
                reason => Notify(Gravidade.Aviso, "A foto não foi salva", reason));
            _controls = new PhotoControls(Toggle);
            EnviroHook.Finished = ShootWhenReady;
        }

        internal static PhotoMode Create(BetterGraphicsMod mod)
        {
            if (!Sdk.Requer(RequiredSdk, "Modo foto do BetterGraphics")) return null;
            try { return new PhotoMode(mod); }
            catch (Exception error)
            {
                ModLog.Warn("Modo foto indisponível, atualize a PBSLoaderCommonInterface: " + error.Message);
                return null;
            }
        }

        internal bool Active => _before != null;

        internal Atalho Shortcut => _controls.Shortcut;

        internal bool ModActive => _mod.Blocker == null && !Sdk.ModoSeguro && _mod.Settings.Enabled.Value;

        // Começa no Update: aberta aqui, a foto leria neste mesmo quadro o atalho que a abriu, como ordem de sair.
        void Toggle()
        {
            if (Active) End(PhotoEnd.Player);
            else _requested = true;
        }

        // A foto espera o menu Mods fechar, senão ele apareceria na frente dela.
        internal void RequestFromMenu()
        {
            if (Active) return;
            _requestExpires = Time.unscaledTime + MenuRequestSeconds;
            Notify(Gravidade.Info, PhotoPanel.Title, "Feche o menu e os painéis abertos para começar");
        }

        void CancelRequest()
        {
            _requested = false;
            _requestExpires = 0f;
        }

        void Reframe()
        {
            _rig.Restart();
            _lastHeight = _rig.Offset.Y;
        }

        internal void Update()
        {
            _sky.Update();
            _capture.Update();
            if (!Active)
            {
                if (_requested || (Time.unscaledTime < _requestExpires && !Mouse.Solto)) TryBegin();
                return;
            }
            var end = PhotoSessionRules.ShouldEnd(ReadStayState());
            if (end == PhotoEnd.None && AsksToLeave()) end = PhotoEnd.Player;
            if (end != PhotoEnd.None) { End(end); return; }
            Hold();
            _controls.Apply(_rig);
            if (_controls.Clicked.HasValue) Click(_controls.Clicked.Value);
            _mod.Reflections.PhotoDetail = (_paint.Changed || _paint.Mirror > 0f) && _mod.Materials.HasBusPaint;
            ShowOverlays();
        }

        // Com o painel escondido, Esc e clique trazem o painel de volta em vez de sair ou focar.
        bool AsksToLeave()
        {
            var key = _controls.ReadExit();
            if (!_panel.IsOpen || key == PhotoExitKey.Shortcut) return true;
            if (key == PhotoExitKey.None) return false;
            if (!_panel.Hidden) return true;
            _panel.Hidden = false;
            return false;
        }

        void Click(Vector2 screen)
        {
            if (_panel.Hidden) _panel.Hidden = false;
            else if (_look.Blur > 0f) _focus.Pick(_before.Camera, screen, VehicleBody.Center());
        }

        void ShowOverlays()
        {
            _grid.Show(_panel.ShowsGrid);
            _overlays.Hide(all: _panel.Hidden);
        }

        void RequestShot()
        {
            if (_capture.Busy) Notify(Gravidade.Aviso, "A foto anterior ainda está sendo salva", "Tente de novo em alguns segundos");
            else _shotRequested = Active;
        }

        // No LateUpdate, depois dos scripts do jogo.
        internal void Place()
        {
            if (!Active || _before.Camera == null) return;
            Vista.Assumir(Owner);
            var center = VehicleBody.Center();
            KeepAboveGround(center);
            var transform = _before.Camera.transform;
            transform.position = center + RigOffset();
            transform.rotation = Quaternion.Euler(_rig.Pitch, _rig.Yaw, _rig.Roll);
            _lastHeight = _rig.Offset.Y;
            _before.Camera.fieldOfView = _rig.FieldOfView;
            if (_look.Blur > 0f) _mod.Post.SetFocus(_focus.Distance(_before.Camera, center));
            // O jogo regrava o plano de corte a cada quadro.
            if (_before.Camera.nearClipPlane != NearClip) _before.Camera.nearClipPlane = NearClip;
            _placedFrame = Time.frameCount;
            ShootWhenReady();
        }

        // O LateUpdate do mod e o do Enviro não têm ordem garantida, e a foto precisa dos dois: câmera no lugar e céu pronto.
        // Sem céu neste quadro nem no anterior, ele está parado e a foto não tem o que esperar.
        void ShootWhenReady()
        {
            if (!_shotRequested || !Active || _placedFrame != Time.frameCount) return;
            if (EnviroHook.FinishedFrame == Time.frameCount - 1) return;
            Shoot(_panel.Scale);
        }

        void Shoot(int scale)
        {
            _shotRequested = false;
            _mod.Post.SetImageScale(scale);
            _capture.Shoot(_before.Camera, scale);
            _mod.Post.SetImageScale(1);
        }

        internal void FinishBeforeQuit() => _capture.FinishBeforeQuit();

        Vector3 RigOffset() => new(_rig.Offset.X, _rig.Offset.Y, _rig.Offset.Z);

        // O raio parte de cima do ponto mais alto entre a câmera agora, a câmera do quadro anterior e o ônibus: um movimento
        // brusco do mouse já pode ter posto a câmera embaixo da terra. O que tem Rigidbody (ônibus, trânsito) não é chão.
        void KeepAboveGround(Vector3 center)
        {
            var offset = RigOffset();
            float top = Mathf.Max(offset.y, _lastHeight, 0f) + GroundProbeHeight;
            var start = center + new Vector3(offset.x, top, offset.z);
            // Sem chão embaixo, a câmera entrou num morro: vale a superfície mais próxima acima dela.
            float? ground = Surface(start, highest: true) ?? Surface(start + Vector3.up * HillProbeHeight, highest: false);
            if (ground.HasValue) _rig.KeepAbove(ground.Value - center.y + GroundClearance);
        }

        static float? Surface(Vector3 start, bool highest)
        {
            float? found = null;
            foreach (var hit in Physics.RaycastAll(start, Vector3.down, GroundProbeLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.attachedRigidbody != null) continue;
                float height = hit.point.y;
                if (found == null || (highest ? height > found : height < found)) found = height;
            }
            return found;
        }

        void TryBegin()
        {
            CancelRequest();
            var denial = PhotoSessionRules.DenyEntry(ReadEntryState());
            if (denial != PhotoDenial.None)
            {
                Notify(Gravidade.Aviso, DenialText(denial), null);
                return;
            }
            var camera = Vista.Camera;
            var orbit = MouseOrbitCSHARP.instance;
            if (camera == null || orbit == null || Veiculo.Raiz == null)
            {
                Notify(Gravidade.Aviso, DenialText(PhotoDenial.NotDriving), null);
                return;
            }
            Begin(camera, orbit);
        }

        void Begin(Camera camera, MouseOrbitCSHARP orbit)
        {
            _startedInRoom = Sessao.EmSala;
            _busGeneration = Veiculo.Geracao;
            _before = new PhotoRestorePoint(camera);
            var offset = camera.transform.position - VehicleBody.Center();
            var angles = camera.transform.eulerAngles;
            // A vista externa do jogo é a que mostra a carroceria inteira e o motorista.
            orbit.CameraF3();
            Frame(new System.Numerics.Vector3(offset.x, offset.y, offset.z), angles, camera.fieldOfView);
            _lastHeight = _rig.Offset.Y;
            if (PhotoSessionRules.FreezesTime(_startedInRoom)) _mod.Post.InstantExposure = true;
            _look.ResetColor();
            _look.ResetEffects();
            _focus.FollowBus();
            _mod.Post.Photo = _look;
            _mod.Materials.PhotoPaint = _paint;
            Hold();
            _controls.Release();
            _panel.Open();
            ModLog.Info($"Modo foto: aberto, {(_before.Frozen ? "tempo congelado" : "em sala, sem congelar")}");
        }

        // Quem já estava do lado de fora continua com o mesmo enquadramento.
        void Frame(System.Numerics.Vector3 offset, Vector3 angles, float fieldOfView)
        {
            if (_before.WasFree)
            {
                _rig.StartFree(offset, angles.y, SignedDegrees(angles.x), fieldOfView);
                return;
            }
            if (!_before.WasInside)
            {
                _rig.StartOrbitFrom(offset, fieldOfView);
                return;
            }
            // Três quartos da frente pelo lado da rua: a calçada costuma ter árvore e poste.
            float length = VehicleBody.LocalBounds().size.z;
            _rig.StartOrbit(PhotoPanel.BusHeading + 180f - DefaultYawFromFront, DefaultPitch, length * 0.9f + 4f, fieldOfView);
        }

        // Os pedidos ao SDK vencem no quadro seguinte: são renovados enquanto a foto durar.
        void Hold()
        {
            Vista.Assumir(Owner);
            Teclado.BloquearTeclasDiretas(Owner);
            // Quem mantém este sinal é o Update da câmera do jogo, parado durante a foto; o som e as gotas no vidro o leem.
            MouseOrbitCSHARP.tahNaCameraInterna = false;
            if (PhotoSessionRules.FreezesTime(_startedInRoom)) _before.Freeze();
        }

        // O bloqueio do teclado vence sozinho no quadro seguinte. Soltá-lo aqui entregaria ao jogo o mesmo Esc que fechou a foto.
        internal void End(PhotoEnd reason)
        {
            CancelRequest();
            if (!Active) return;
            var before = _before;
            _before = null;
            // Antes do tempo voltar a andar, para o jogo não rodar nem um quadro na hora da foto.
            try { _sky.Restore(); }
            catch (Exception error) { ModLog.Warn("Modo foto: a hora e o clima do jogo não voltaram: " + error.Message); }
            before.RestoreTime();
            _panel.Close();
            _panel.Hidden = _shotRequested = false;
            _grid.Show(false);
            _overlays.Restore();
            _mod.Post.Photo = null;
            _mod.Materials.PhotoPaint = null;
            _mod.Reflections.PhotoDetail = false;
            _mod.Post.InstantExposure = false;
            Vista.Assumir(Owner, false);
            try
            {
                if (Sdk.Fase == Fase.Dirigindo) before.RestoreCamera();
            }
            catch (Exception error) { ModLog.Warn("Modo foto: a câmera do jogo não voltou: " + error.Message); }
            ModLog.Info("Modo foto: fechado (" + reason + ")");
            var text = EndText(reason);
            if (text != null) Notify(Gravidade.Aviso, "Modo foto fechado", text);
        }

        PhotoEntryState ReadEntryState() => new()
        {
            ModActive = ModActive,
            Driving = Sdk.Fase == Fase.Dirigindo,
            Paused = Sessao.Pausado || Time.timeScale == 0f,
            MapEditor = Vista.Modo == ModoDaVista.Editor,
            CameraTaken = Vista.Assumida,
            InRoom = Sessao.EmSala,
            SpeedKmh = Veiculo.VelocidadeKmh,
        };

        PhotoStayState ReadStayState()
        {
            var camera = Vista.Camera;
            return new()
            {
                ModActive = ModActive,
                Driving = Sdk.Fase == Fase.Dirigindo,
                SameBus = Veiculo.Geracao == _busGeneration && Veiculo.Raiz != null,
                SameCamera = camera != null && camera == _before.Camera && Vista.Modo == ModoDaVista.Externa,
                StartedInRoom = _startedInRoom,
                InRoom = Sessao.EmSala,
                Paused = Sessao.Pausado,
                SpeedKmh = Veiculo.VelocidadeKmh,
            };
        }

        static string DenialText(PhotoDenial denial) => denial switch
        {
            PhotoDenial.ModOff => "Ligue o BetterGraphics para usar o modo foto",
            PhotoDenial.Paused => "Feche a pausa para abrir o modo foto",
            PhotoDenial.MapEditor => "O modo foto não abre no editor de mapa",
            PhotoDenial.CameraTaken => "Volte para o ônibus para abrir o modo foto",
            PhotoDenial.MovingInRoom => "Em sala, pare o ônibus para abrir o modo foto",
            _ => "O modo foto só abre durante a viagem",
        };

        static string EndText(PhotoEnd reason) => reason switch
        {
            PhotoEnd.ModOff => "O BetterGraphics foi desligado",
            PhotoEnd.BusChanged => "O ônibus mudou",
            PhotoEnd.CameraChanged => "O jogo trocou de câmera",
            PhotoEnd.RoomChanged => "Você entrou ou saiu de uma sala",
            PhotoEnd.BusMoved => "O ônibus começou a andar",
            PhotoEnd.Failure => "Aconteceu um erro; os detalhes estão no log",
            _ => null,
        };

        static void Notify(Gravidade severity, string title, string detail) =>
            Avisos.Notificar(Settings.MainCategory, NoticeId, severity, title, detail);

        static float SignedDegrees(float degrees) => degrees > 180f ? degrees - 360f : degrees;

        internal string Lab(LabCommand command)
        {
            switch (command.Arg(0))
            {
                case "1": if (!Active) TryBegin(); break;
                case "0": End(PhotoEnd.Player); break;
                case "reenquadrar": Reframe(); break;
                case "x": _panel.Close(); break;
                case "modo": _rig.SwitchTo((PhotoCameraMode)command.Int(1)); break;
                case "girar": _rig.Turn(new(command.Float(1), command.Float(2))); break;
                case "mover": _rig.Pan(new(command.Float(1), command.Float(2))); break;
                case "aproximar": _rig.Dolly(command.Float(1)); break;
                case "tirar":
                    _panel.Scale = command.Int(1);
                    RequestShot();
                    break;
                case "esconder": _panel.Hidden = command.Arg(1) == "1"; break;
                case "grade": _panel.ShowsGrid = command.Arg(1) == "1"; break;
                case "aba": _panel.Tab = command.Int(1); break;
                case "filtro":
                    _look.Filter = PhotoFilter.All[command.Int(1)];
                    _look.FilterStrength = command.FloatOr(2, 1f);
                    break;
                case "cor":
                    _look.Exposure = command.Float(1);
                    _look.Contrast = command.Float(2);
                    _look.Saturation = command.Float(3);
                    _look.Temperature = command.Float(4);
                    _look.Tint = command.Float(5);
                    break;
                case "efeitos":
                    _look.Blur = command.Float(1);
                    _look.Vignette = command.Float(2);
                    _look.Grain = command.Float(3);
                    _look.Bloom = command.Float(4);
                    break;
                case "lataria":
                    _paint.Coat = command.Float(1);
                    _paint.Polish = command.Float(2);
                    _paint.Mirror = command.Float(3);
                    break;
                case "foco":
                    if (Active) _focus.Pick(_before.Camera, new Vector2(command.Float(1), command.Float(2)), VehicleBody.Center());
                    break;
                case "hora": if (_before?.Frozen == true) _sky.Hour = command.Float(1); break;
                case "relogio": EnviroSun.Sky.GameTime.ProgressTime = (EnviroTime.TimeProgressMode)command.Int(1); break;
                case "clima": if (_before?.Frozen == true) _sky.SetWeather(command.Rest(1)); break;
                case "sobre": return "foto: interface sob o cursor " + PhotoPointer.OverInterface(new Vector2(command.Float(1), command.Float(2)));
                case "lente":
                    _rig.FieldOfView = command.Float(1);
                    _rig.Roll = command.Float(2);
                    break;
            }
            return Describe();
        }

        string Describe()
        {
            var camera = Vista.Camera;
            string view = camera == null ? "sem câmera" : FormattableString.Invariant($"{camera.transform.position} fov {camera.fieldOfView:0.0} near {camera.nearClipPlane:0.00}");
            return FormattableString.Invariant($"foto: ativa {Active}, painel {_panel.IsOpen}, foco {Application.isFocused}, sala {Sessao.EmSala}, tempo {Time.timeScale:0.00}, pausado {Sessao.Pausado}, vista {Vista.Modo}, ")
                + FormattableString.Invariant($"{_rig.Mode} yaw {_rig.Yaw:0.0} pitch {_rig.Pitch:0.0} roll {_rig.Roll:0.0} dist {_rig.Distance:0.0}, câmera {view}, ")
                + FormattableString.Invariant($"placa {SystemInfo.graphicsMemorySize} MB, foco {(Active ? _focus.Distance(camera, VehicleBody.Center()) : 0f):0.0}, céu {_sky.Hour:0.00} {_sky.Weather} {_sky.Describe()} molhado {EnviroSun.Sky?.Weather?.curWetness ?? 0f:0.00} chove {MepMobileControls.TahChovendo}");
        }
    }
}
