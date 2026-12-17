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
        // Os módulos gastam de 3 a 10 ms a cada poucos segundos, sempre os mesmos; logar isso dava duas linhas por segundo.
        // Fica no log só o trecho que come quase um quadro de 60 FPS, e no máximo uma vez a cada 30 s.
        const double SlowMs = 12.0;
        const double SlowReportIntervalS = 30.0;
        const double ErrorReportIntervalS = 10.0;

        readonly ILog _log;
        readonly Func<long> _wrapperCount;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Dictionary<string, double> _lastSlowReport = new();
        readonly Dictionary<string, double> _lastErrorReport = new();
        readonly Dictionary<string, SectionStats> _window = new();
        bool _recording;

        // wrapperCount: contador de wrappers Il2Cpp da thread principal, ligado só no Lab.
        public FrameBudget(ILog log, Func<long> wrapperCount = null) { _log = log; _wrapperCount = wrapperCount; }

        // Marca de tempo local, não um cronômetro do objeto: os trechos se aninham (o passo do mod contém os módulos).
        public bool Run(string section, Action action)
        {
            long start = Stopwatch.GetTimestamp();
            long bytesStart = _recording ? GC.GetAllocatedBytesForCurrentThread() : 0;
            long wrappersStart = _recording && _wrapperCount != null ? _wrapperCount() : 0;
            bool ok = true;
            try { action(); }
            catch (Exception error)
            {
                ok = false;
                if (Due(_lastErrorReport, section, ErrorReportIntervalS)) _log.Error(section, error);
            }
            long bytes = _recording ? GC.GetAllocatedBytesForCurrentThread() - bytesStart : 0;
            long wrappers = _recording && _wrapperCount != null ? _wrapperCount() - wrappersStart : 0;
            Record(section, (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency, bytes, wrappers);
            return ok;
        }

        public void StartWindow() { _window.Clear(); _recording = true; }

        public IReadOnlyDictionary<string, SectionStats> StopWindow()
        {
            _recording = false;
            return new Dictionary<string, SectionStats>(_window);
        }

        void Record(string section, double ms, long bytes, long wrappers)
        {
            if (_recording)
            {
                _window.TryGetValue(section, out var stats);
                _window[section] = stats.Add(ms, bytes, wrappers);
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
        public readonly long TotalBytes, TotalWrappers, MaxWrappers;
        public readonly int Count;

        SectionStats(double maxMs, double totalMs, long totalBytes, long totalWrappers, long maxWrappers, int count)
        {
            MaxMs = maxMs; TotalMs = totalMs; TotalBytes = totalBytes; TotalWrappers = totalWrappers; MaxWrappers = maxWrappers; Count = count;
        }

        public SectionStats Add(double ms, long bytes = 0, long wrappers = 0) =>
            new(Math.Max(MaxMs, ms), TotalMs + ms, TotalBytes + bytes, TotalWrappers + wrappers, Math.Max(MaxWrappers, wrappers), Count + 1);
        public double MeanMs => Count == 0 ? 0 : TotalMs / Count;
        // Memória .NET por execução do trecho: cada coleta do GC .NET pausa o jogo.
        public double MeanKilobytes => Count == 0 ? 0 : TotalBytes / 1024.0 / Count;
        public double MeanWrappers => Count == 0 ? 0 : (double)TotalWrappers / Count;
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
                text.Append(string.Format(Inv, "{0} max {1:0.00} méd {2:0.000} ms aloc {3:0.00} KB wr {4:0.0} pior {5}; ",
                    pair.Key, pair.Value.MaxMs, pair.Value.MeanMs, pair.Value.MeanKilobytes, pair.Value.MeanWrappers, pair.Value.MaxWrappers));
            return text.ToString();
        }
    }
}
