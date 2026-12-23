using System;
using System.Numerics;

namespace BetterGraphics.Core
{
    public enum PhotoCameraMode { Orbit, Free }

    // Eixos do ônibus: lado direito, altura e frente.
    public enum PhotoAxis { Side, Up, Along }

    // Câmera da foto, em eixos do mundo e relativa ao centro do ônibus: o jogo desloca o mundo inteiro (origem flutuante),
    // e uma posição absoluta pularia junto. Ângulos na convenção da Unity: guinada 0 olha para +Z, arfagem positiva olha
    // para baixo. Os arrastos do mouse vêm em alturas de tela, para a mesma mão render igual em qualquer resolução.
    public sealed class PhotoCameraRig
    {
        public const float MaxFreeDistance = 60f;
        public const float MinOrbitDistance = 2f, MaxOrbitDistance = 50f;
        public const float MaxTargetShift = 8f;
        public const float MinFieldOfView = 8f, MaxFieldOfView = 100f;
        public const float MaxRoll = 90f;
        public const float MinOrbitPitch = -20f, MaxOrbitPitch = 85f, MaxFreePitch = 89f;

        const float TurnDegreesPerScreen = 120f;
        const float ReferenceFieldOfView = 60f;
        const float OrbitDollyFactor = 0.92f, FreeDollyMeters = 0.75f;

        Vector3 _target, _freeOffset;
        float _yaw, _pitch, _roll, _distance = 14f, _fieldOfView = ReferenceFieldOfView;
        (PhotoCameraMode Mode, Vector3 FreeOffset, float Yaw, float Pitch, float Distance, float FieldOfView) _start;

        public PhotoCameraMode Mode { get; private set; }

        public float Yaw { get => _yaw; set => _yaw = WrapDegrees(value); }

        public float Pitch
        {
            get => _pitch;
            set => _pitch = Mode == PhotoCameraMode.Orbit
                ? Math.Clamp(value, MinOrbitPitch, MaxOrbitPitch)
                : Math.Clamp(value, -MaxFreePitch, MaxFreePitch);
        }

        public float Roll { get => _roll; set => _roll = Math.Clamp(value, -MaxRoll, MaxRoll); }
        public float Distance { get => _distance; set => _distance = Math.Clamp(value, MinOrbitDistance, MaxOrbitDistance); }
        public float FieldOfView { get => _fieldOfView; set => _fieldOfView = Math.Clamp(value, MinFieldOfView, MaxFieldOfView); }

        public Vector3 Offset => Mode == PhotoCameraMode.Free ? _freeOffset : _target - Forward * Distance;

        Vector3 Forward => new(MathF.Sin(YawRadians) * MathF.Cos(PitchRadians), -MathF.Sin(PitchRadians), MathF.Cos(YawRadians) * MathF.Cos(PitchRadians));
        Vector3 Up => new(MathF.Sin(YawRadians) * MathF.Sin(PitchRadians), MathF.Cos(PitchRadians), MathF.Cos(YawRadians) * MathF.Sin(PitchRadians));
        Vector3 Right => HeadingRight(Yaw);
        float YawRadians => Radians(Yaw);
        float PitchRadians => Radians(Pitch);

        public void StartOrbit(float yaw, float pitch, float distance, float fieldOfView)
        {
            Reset(PhotoCameraMode.Orbit, fieldOfView);
            Yaw = yaw;
            Pitch = pitch;
            Distance = distance;
            RememberStart();
        }

        public void StartOrbitFrom(Vector3 offset, float fieldOfView)
        {
            Reset(PhotoCameraMode.Orbit, fieldOfView);
            OrbitThrough(offset);
            RememberStart();
        }

        public void StartFree(Vector3 offset, float yaw, float pitch, float fieldOfView)
        {
            Reset(PhotoCameraMode.Free, fieldOfView);
            Yaw = yaw;
            Pitch = pitch;
            _freeOffset = ClampLength(offset, MaxFreeDistance);
            RememberStart();
        }

        public void Restart()
        {
            Reset(_start.Mode, _start.FieldOfView);
            Yaw = _start.Yaw;
            Pitch = _start.Pitch;
            Distance = _start.Distance;
            _freeOffset = _start.FreeOffset;
        }

        public void SwitchTo(PhotoCameraMode mode)
        {
            if (mode == Mode) return;
            var offset = Offset;
            Mode = mode;
            if (mode == PhotoCameraMode.Free)
            {
                _freeOffset = offset;
                return;
            }
            _target = Vector3.Zero;
            OrbitThrough(offset);
        }

        // Com o zoom fechado, o mesmo arrasto varre mais da imagem: o giro acompanha o campo de visão.
        public void Turn(Vector2 drag)
        {
            var degrees = Unroll(drag) * TurnDegreesPerScreen * (FieldOfView / ReferenceFieldOfView);
            Yaw += degrees.X;
            Pitch -= degrees.Y;
        }

        // A imagem segue o cursor: o que está à distância do ônibus anda junto com o mouse.
        public void Pan(Vector2 drag)
        {
            float depth = Mode == PhotoCameraMode.Orbit ? Distance : MathF.Max(_freeOffset.Length(), MinOrbitDistance);
            var meters = Unroll(drag) * 2f * MathF.Tan(Radians(FieldOfView) / 2f) * depth;
            Anchor -= Right * meters.X + Up * meters.Y;
        }

        public void Dolly(float steps)
        {
            if (Mode == PhotoCameraMode.Orbit) Distance *= MathF.Pow(OrbitDollyFactor, steps);
            else Anchor += Forward * FreeDollyMeters * steps;
        }

        // Posição nos eixos do ônibus (X à direita dele, Z à frente): da câmera na livre, do ponto olhado na órbita.
        public Vector3 PositionAlong(float busHeading) =>
            new(Vector3.Dot(Anchor, HeadingRight(busHeading)), Anchor.Y, Vector3.Dot(Anchor, HeadingForward(busHeading)));

        // Um eixo por vez, até onde o raio deixa: os outros dois ficam onde o jogador pôs.
        public void Slide(PhotoAxis axis, float value, float busHeading)
        {
            var direction = axis switch
            {
                PhotoAxis.Side => HeadingRight(busHeading),
                PhotoAxis.Up => Vector3.UnitY,
                _ => HeadingForward(busHeading),
            };
            var others = Anchor - direction * Vector3.Dot(Anchor, direction);
            float reach = Mode == PhotoCameraMode.Free ? MaxFreeDistance : MaxTargetShift;
            float room = MathF.Sqrt(MathF.Max(0f, reach * reach - others.LengthSquared()));
            Anchor = others + direction * Math.Clamp(value, -room, room);
        }

        // Altura mínima da câmera, na mesma referência do Offset. A órbita sobe pelo ângulo: mexer no ponto olhado deixaria o
        // enquadramento torto depois que o chão ficasse para trás.
        public void KeepAbove(float floor)
        {
            if (Offset.Y >= floor) return;
            if (Mode == PhotoCameraMode.Free)
            {
                _freeOffset.Y = floor;
                return;
            }
            Pitch = Degrees(MathF.Asin(Math.Clamp((floor - _target.Y) / Distance, -1f, 1f)));
        }

        Vector3 Anchor
        {
            get => Mode == PhotoCameraMode.Free ? _freeOffset : _target;
            set
            {
                if (Mode == PhotoCameraMode.Free) _freeOffset = ClampLength(value, MaxFreeDistance);
                else _target = ClampLength(value, MaxTargetShift);
            }
        }

        void RememberStart() => _start = (Mode, _freeOffset, Yaw, Pitch, Distance, FieldOfView);

        void Reset(PhotoCameraMode mode, float fieldOfView)
        {
            Mode = mode;
            Roll = 0f;
            FieldOfView = fieldOfView;
            _target = _freeOffset = Vector3.Zero;
        }

        void OrbitThrough(Vector3 offset)
        {
            var toTarget = _target - offset;
            float length = toTarget.Length();
            Distance = length;
            if (length < 0.01f) return;
            Yaw = Degrees(MathF.Atan2(toTarget.X, toTarget.Z));
            Pitch = Degrees(-MathF.Asin(Math.Clamp(toTarget.Y / length, -1f, 1f)));
        }

        // Com a câmera inclinada, "para o lado" na tela não é o lado do mundo.
        Vector2 Unroll(Vector2 drag)
        {
            float sine = MathF.Sin(Radians(Roll)), cosine = MathF.Cos(Radians(Roll));
            return new Vector2(drag.X * cosine - drag.Y * sine, drag.X * sine + drag.Y * cosine);
        }

        static Vector3 HeadingForward(float heading) => new(MathF.Sin(Radians(heading)), 0f, MathF.Cos(Radians(heading)));
        static Vector3 HeadingRight(float heading) => new(MathF.Cos(Radians(heading)), 0f, -MathF.Sin(Radians(heading)));

        static Vector3 ClampLength(Vector3 value, float max)
        {
            float length = value.Length();
            return length > max ? value * (max / length) : value;
        }

        static float WrapDegrees(float degrees) => degrees - 360f * MathF.Floor(degrees / 360f);
        static float Radians(float degrees) => degrees * (MathF.PI / 180f);
        static float Degrees(float radians) => radians * (180f / MathF.PI);
    }
}
