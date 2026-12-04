using System;
using BetterGraphics.Core;
using MelonLoader;

namespace BetterGraphics.Engine
{
    internal sealed class ModLog : ILog
    {
        internal static readonly ModLog Instance = new();

        static MelonLogger.Instance Logger => Melon<BetterGraphicsMod>.Logger;

        internal static void Info(string message) => Logger.Msg(message);
        internal static void Warn(string message) => Logger.Warning(message);

        void ILog.Info(string message) => Info(message);
        void ILog.Warn(string message) => Warn(message);

        // As primeiras linhas da pilha costumam ser do Il2CppInterop; a que interessa é a primeira do mod.
        void ILog.Error(string where, Exception error)
        {
            string origin = "";
            foreach (var line in (error.StackTrace ?? "").Split('\n'))
                if (line.Contains("BetterGraphics.", StringComparison.Ordinal)) { origin = line.Trim(); break; }
            Logger.Warning($"{where}: {error.GetType().Name}: {error.Message} | {origin}");
        }
    }
}
