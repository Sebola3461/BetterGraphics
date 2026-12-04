using System;

namespace BetterGraphics.Core
{
    [Flags]
    public enum GameStateChange
    {
        None = 0,
        Phase = 1 << 0,
        Scene = 1 << 1,
        Map = 1 << 2,
        Vehicle = 1 << 3,
        View = 1 << 4,
        Camera = 1 << 5,
        Weather = 1 << 6,
        Hour = 1 << 7,
        All = Phase | Scene | Map | Vehicle | View | Camera | Weather | Hour,
    }

    // Retrato do que o SDK lê do jogo num quadro. CameraId é o ponteiro nativo da câmera principal: o SDK avisa
    // troca de modo da vista, mas não troca do objeto câmera, e é nela que o caminho e o HDR ficam.
    public readonly struct GameSnapshot
    {
        public readonly int Phase;
        public readonly string Scene;
        public readonly int MapGeneration;
        public readonly int VehicleGeneration;
        public readonly int ViewMode;
        public readonly long CameraId;
        public readonly bool Raining;
        public readonly string Weather;
        public readonly int Hour;

        public GameSnapshot(int phase, string scene, int mapGeneration, int vehicleGeneration, int viewMode, long cameraId,
            bool raining, string weather, int hour)
        {
            Phase = phase; Scene = scene ?? ""; MapGeneration = mapGeneration; VehicleGeneration = vehicleGeneration;
            ViewMode = viewMode; CameraId = cameraId; Raining = raining; Weather = weather ?? ""; Hour = hour;
        }
    }

    public sealed class GameStateWatcher
    {
        GameSnapshot _last;
        bool _hasLast;

        public GameSnapshot Current => _last;

        public GameStateChange Update(in GameSnapshot now)
        {
            var change = _hasLast ? Diff(_last, now) : GameStateChange.All;
            _last = now;
            _hasLast = true;
            return change;
        }

        public void Reset() => _hasLast = false;

        static GameStateChange Diff(in GameSnapshot a, in GameSnapshot b)
        {
            var change = GameStateChange.None;
            if (a.Phase != b.Phase) change |= GameStateChange.Phase;
            if (a.Scene != b.Scene) change |= GameStateChange.Scene;
            if (a.MapGeneration != b.MapGeneration) change |= GameStateChange.Map;
            if (a.VehicleGeneration != b.VehicleGeneration) change |= GameStateChange.Vehicle;
            if (a.ViewMode != b.ViewMode) change |= GameStateChange.View;
            if (a.CameraId != b.CameraId) change |= GameStateChange.Camera;
            if (a.Raining != b.Raining || a.Weather != b.Weather) change |= GameStateChange.Weather;
            if (a.Hour != b.Hour) change |= GameStateChange.Hour;
            return change;
        }
    }
}
