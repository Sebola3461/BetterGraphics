namespace BetterGraphics.Core
{
    public enum PhotoDenial { None, ModOff, NotDriving, Paused, MapEditor, CameraTaken, MovingInRoom }

    public enum PhotoEnd { None, Player, ModOff, LeftTrip, BusChanged, CameraChanged, RoomChanged, BusMoved, PausedInRoom, Failure }

    public readonly struct PhotoEntryState
    {
        public bool ModActive { get; init; }
        public bool Driving { get; init; }
        public bool Paused { get; init; }
        public bool MapEditor { get; init; }
        public bool CameraTaken { get; init; }
        public bool InRoom { get; init; }
        public float SpeedKmh { get; init; }
    }

    public readonly struct PhotoStayState
    {
        public bool ModActive { get; init; }
        public bool Driving { get; init; }
        public bool SameBus { get; init; }
        // A mesma câmera e ainda na vista externa: volante e controle não são bloqueados e podem trocar a vista por baixo.
        public bool SameCamera { get; init; }
        public bool StartedInRoom { get; init; }
        public bool InRoom { get; init; }
        public bool Paused { get; init; }
        public float SpeedKmh { get; init; }
    }

    // Quando a foto pode começar e quando tem de acabar sozinha. Em sala o tempo não congela: o servidor e os outros
    // jogadores seguem andando, então o ônibus precisa estar parado e continuar parado.
    public static class PhotoSessionRules
    {
        public const float StoppedKmh = 1f;
        // Folga sobre StoppedKmh: o balanço da suspensão com o ônibus parado não pode encerrar a foto.
        public const float MovedKmh = 5f;

        public static bool FreezesTime(bool inRoom) => !inRoom;

        public static PhotoDenial DenyEntry(in PhotoEntryState state)
        {
            if (!state.ModActive) return PhotoDenial.ModOff;
            if (!state.Driving) return PhotoDenial.NotDriving;
            if (state.Paused) return PhotoDenial.Paused;
            if (state.MapEditor) return PhotoDenial.MapEditor;
            if (state.CameraTaken) return PhotoDenial.CameraTaken;
            return state.InRoom && state.SpeedKmh > StoppedKmh ? PhotoDenial.MovingInRoom : PhotoDenial.None;
        }

        public static PhotoEnd ShouldEnd(in PhotoStayState state)
        {
            if (!state.ModActive) return PhotoEnd.ModOff;
            if (!state.Driving) return PhotoEnd.LeftTrip;
            if (!state.SameBus) return PhotoEnd.BusChanged;
            if (!state.SameCamera) return PhotoEnd.CameraChanged;
            if (state.InRoom != state.StartedInRoom) return PhotoEnd.RoomChanged;
            // Fora de sala a própria foto é que deixa o jogo pausado e com a velocidade de antes.
            if (!state.InRoom) return PhotoEnd.None;
            if (state.Paused) return PhotoEnd.PausedInRoom;
            return state.SpeedKmh > MovedKmh ? PhotoEnd.BusMoved : PhotoEnd.None;
        }
    }
}
