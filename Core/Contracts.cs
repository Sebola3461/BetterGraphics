using System;
using System.Collections.Generic;

namespace BetterGraphics.Core
{
    public enum ModuleTier { Off, Low, Medium, High, Ultra }

    public interface ILog
    {
        void Info(string message);
        void Warn(string message);
        void Error(string where, Exception error);
    }

    // Um módulo é dono de efeitos (EffectRegistry) e precisa saber se desfazer: Disable devolve o jogo ao estado
    // de antes do Enable, porque desligar o mod tem de mostrar o visual original.
    public interface IGraphicsModule
    {
        string Id { get; }
        IReadOnlyList<string> Effects { get; }
        void Enable(ModuleTier tier);
        void Disable();
        void OnGameStateChanged(GameStateChange change);
        void Tick();
        string Describe();
    }
}
