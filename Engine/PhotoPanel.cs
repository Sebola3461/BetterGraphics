using System;
using BetterGraphics.Core;
using PBSLoaderCommonInterface;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // O painel é a própria sessão: aberto enquanto a foto dura, e fechá-lo no X sai da foto.
    internal sealed class PhotoPanel
    {
        internal const string Title = "Modo foto";
        const string Meters = "0.0' m'", Degrees = "0'°'";
        const float FreeLowest = -3f, FreeHighest = 40f;

        readonly PhotoCameraRig _rig;
        readonly Painel _panel;

        internal PhotoPanel(PhotoCameraRig rig, Func<bool> frozen, Action reframe)
        {
            _rig = rig;
            Func<bool> orbiting = () => _rig.Mode == PhotoCameraMode.Orbit, flying = () => _rig.Mode == PhotoCameraMode.Free;
            _panel = Paineis.Criar(Settings.MainCategory, "Foto", Title);
            _panel.Direita = true;
            _panel.Alerta(() => "Arraste na imagem para girar e com o botão direito para deslocar. A roda aproxima.", () => NivelAlerta.Info,
                    () => frozen() ? "Jogo congelado" : "Em sala, o jogo continua")
                .Abas(() => (int)_rig.Mode, index => _rig.SwitchTo((PhotoCameraMode)index), () => "Em volta do ônibus", () => "Câmera livre")
                .Secao("Câmera")
                .Faixa("Girar", () => Mathf.DeltaAngle(BusHeading, _rig.Yaw), v => _rig.Yaw = BusHeading + v, -180f, 180f, 1f, Degrees)
                .Se(orbiting)
                .Faixa("Ver de cima", () => _rig.Pitch, v => _rig.Pitch = v, PhotoCameraRig.MinOrbitPitch, PhotoCameraRig.MaxOrbitPitch, 1f, Degrees)
                .Faixa("Distância", () => _rig.Distance, v => _rig.Distance = v, PhotoCameraRig.MinOrbitDistance, PhotoCameraRig.MaxOrbitDistance, 0f, Meters)
                .Secao("Ponto olhado");
            AddPosition(PhotoCameraRig.MaxTargetShift, -PhotoCameraRig.MaxTargetShift, PhotoCameraRig.MaxTargetShift);
            _panel.Se(flying)
                .Faixa("Olhar para baixo", () => _rig.Pitch, v => _rig.Pitch = v, -PhotoCameraRig.MaxFreePitch, PhotoCameraRig.MaxFreePitch, 1f, Degrees)
                .Secao("Posição");
            AddPosition(PhotoCameraRig.MaxFreeDistance, FreeLowest, FreeHighest);
            _panel.FimSe()
                .Secao("Lente")
                .Faixa("Campo de visão", () => _rig.FieldOfView, v => _rig.FieldOfView = v, PhotoCameraRig.MinFieldOfView, PhotoCameraRig.MaxFieldOfView, 1f, Degrees)
                .Faixa("Inclinação", () => _rig.Roll, v => _rig.Roll = v, -PhotoCameraRig.MaxRoll, PhotoCameraRig.MaxRoll, 1f, Degrees)
                .Botoes(("Nivelar", () => _rig.Roll = 0f), ("Enquadrar de novo", reframe))
                .BotaoAcao("Sair do modo foto", Close, destaque: true);
        }

        internal bool IsOpen => _panel.Aberto;
        internal void Open() => _panel.Abrir();
        internal void Close() => _panel.Fechar();

        internal static float BusHeading => Veiculo.Raiz.eulerAngles.y;

        void AddPosition(float reach, float lowest, float highest) => _panel
            .Faixa("Lados", () => Position.X, v => Slide(PhotoAxis.Side, v), -reach, reach, 0f, Meters)
            .Faixa("Altura", () => Position.Y, v => Slide(PhotoAxis.Up, v), lowest, highest, 0f, Meters)
            .Faixa("Frente e trás", () => Position.Z, v => Slide(PhotoAxis.Along, v), -reach, reach, 0f, Meters);

        System.Numerics.Vector3 Position => _rig.PositionAlong(BusHeading);
        void Slide(PhotoAxis axis, float value) => _rig.Slide(axis, value, BusHeading);
    }
}
