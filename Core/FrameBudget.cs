using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace BetterGraphics.Core
{
    // Executa cada trecho do mod isolando exceções e medindo o tempo de CPU. O jogo é limitado pelo processador,
    // então o custo do mod é visto por aqui (log de trecho lento e estatística do comando "quadros" do Lab).
    public sealed class FrameBudget
    {
        const double SlowMs = 3.0;
        const double SlowReportIntervalS = 5.0;
        const double ErrorReportIntervalS = 10.0;

        readonly ILog _log;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Dictionary<string, double> _lastSlowReport = new();
        readonly Dictionary<string, double> _lastErrorReport = new();
        readonly Dictionary<string, SectionStats> _window = new();
        bool _recording;

        public FrameBudget(ILog log) { _log = log; }

        // Marca de tempo local, não um cronômetro do objeto: os trechos se aninham (o passo do mod contém os módulos).
        public bool Run(string section, Action action)
        {
            long start = Stopwatch.GetTimestamp();
            bool ok = true;
            try { action(); }
            catch (Exception error)
            {
                ok = false;
                if (Due(_lastErrorReport, section, ErrorReportIntervalS)) _log.Error(section, error);
            }
            Record(section, (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
            return ok;
        }

        public void StartWindow() { _window.Clear(); _recording = true; }

        public IReadOnlyDictionary<string, SectionStats> StopWindow()
        {
            _recording = false;
            return new Dictionary<string, SectionStats>(_window);
        }

        void Record(string section, double ms)
        {
            if (_recording)
            {
                _window.TryGetValue(section, out var stats);
                _window[section] = stats.Add(ms);
            }
            if (ms > SlowMs && Due(_lastSlowReport, section, SlowReportIntervalS))
                _log.Info($"[lento] {section}: {ms.ToString("0.0", CultureInfo.InvariantCulture)} ms");
        }

        bool Due(Dictionary<string, double> last, string section, double intervalS)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (last.TryGetValue(section, out var when) && now - when < intervalS) return false;
            last[section] = now;
            return true;
        }
    }

    public readonly struct SectionStats
    {
        public readonly double MaxMs, TotalMs;
        public readonly int Count;

        SectionStats(double maxMs, double totalMs, int count) { MaxMs = maxMs; TotalMs = totalMs; Count = count; }

        public SectionStats Add(double ms) => new(Math.Max(MaxMs, ms), TotalMs + ms, Count + 1);
        public double MeanMs => Count == 0 ? 0 : TotalMs / Count;
    }

    // Resumo no formato que lab\bench.py lê: "quadros n N p50 X ms p99 Y max Z".
    public static class FrameReport
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Format(List<float> frameMs, IReadOnlyDictionary<string, SectionStats> sections)
        {
            if (frameMs.Count == 0) return "quadros n 0";
            var sorted = new List<float>(frameMs);
            sorted.Sort();
            float p50 = sorted[sorted.Count / 2];
            float p99 = sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
            float max = sorted[sorted.Count - 1];
            int spikes = 0;
            foreach (var ms in frameMs) if (ms > p50 * 2.5f && ms > 25f) spikes++;

            var text = new StringBuilder();
            text.Append(string.Format(Inv, "quadros n {0} p50 {1:0.0} ms p99 {2:0.0} max {3:0.0} picos {4} | ", sorted.Count, p50, p99, max, spikes));
            foreach (var pair in sections)
                text.Append(string.Format(Inv, "{0} max {1:0.00} méd {2:0.000} ms; ", pair.Key, pair.Value.MaxMs, pair.Value.MeanMs));
            return text.ToString();
        }
    }
}
