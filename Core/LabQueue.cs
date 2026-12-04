using System;
using System.Collections.Generic;
using System.Globalization;

namespace BetterGraphics.Core
{
    public sealed class LabCommand
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly string[] _parts;

        LabCommand(string raw, string[] parts) { Raw = raw; _parts = parts; }

        public string Raw { get; }
        public string Name => _parts.Length > 0 ? _parts[0] : "";
        public int ArgCount => Math.Max(0, _parts.Length - 1);

        public static LabCommand Parse(string line)
        {
            string raw = (line ?? "").Trim();
            return new LabCommand(raw, raw.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public string Arg(int index) => index + 1 < _parts.Length ? _parts[index + 1] : throw new ArgumentException($"falta o argumento {index + 1}");
        public string ArgOr(int index, string fallback) => index + 1 < _parts.Length ? _parts[index + 1] : fallback;
        public float Float(int index) => float.Parse(Arg(index), NumberStyles.Float, Inv);
        public float FloatOr(int index, float fallback) => index + 1 < _parts.Length ? Float(index) : fallback;
        public int Int(int index) => int.Parse(Arg(index), NumberStyles.Integer, Inv);
        public string Rest(int index) => index + 1 < _parts.Length ? string.Join(" ", _parts, index + 1, _parts.Length - index - 1) : "";
    }

    // Fila do laboratório com o protocolo da 2.0 (lab\lab.py depende dele): "id N" marca o lote, "esperar S" pausa,
    // e quando a fila esvazia sem nada pendente sai "fim N". Um comando pode devolver uma condição de espera
    // (print gravando, janela de medida) que segura a fila até valer.
    public sealed class LabQueue
    {
        readonly Queue<string> _pending = new();
        double _waitUntil;
        Func<bool> _blocker;
        string _batch;

        public int Pending => _pending.Count;

        public void Load(IEnumerable<string> lines)
        {
            foreach (var line in lines)
                if (!string.IsNullOrWhiteSpace(line)) _pending.Enqueue(line.Trim());
        }

        public void Pump(double now, Func<LabCommand, Func<bool>> execute, Action<string> respond)
        {
            while (Ready(now, respond))
            {
                if (_pending.Count == 0)
                {
                    if (_batch != null) { respond("fim " + _batch); _batch = null; }
                    return;
                }
                RunNext(now, execute, respond);
            }
        }

        // Condição de espera que lança exceção é descartada: presa, ela travaria a fila e o lab.py esperaria para sempre.
        bool Ready(double now, Action<string> respond)
        {
            if (_blocker != null)
            {
                bool done;
                try { done = _blocker(); }
                catch (Exception error) { done = true; respond("erro na espera: " + error.Message); }
                if (!done) return false;
                _blocker = null;
            }
            return now >= _waitUntil;
        }

        void RunNext(double now, Func<LabCommand, Func<bool>> execute, Action<string> respond)
        {
            var command = LabCommand.Parse(_pending.Dequeue());
            try
            {
                switch (command.Name)
                {
                    case "id": _batch = command.Arg(0); break;
                    case "esperar": _waitUntil = now + command.Float(0); break;
                    default: _blocker = execute(command); break;
                }
            }
            catch (Exception error) { respond($"erro {command.Raw}: {error.Message}"); }
        }
    }
}
