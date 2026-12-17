using System;
using System.Collections.Generic;
using System.Threading;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class FrameBudgetTests
    {
        sealed class RecordingLog : ILog
        {
            public readonly List<string> Infos = new();
            public readonly List<string> Errors = new();
            public void Info(string message) => Infos.Add(message);
            public void Warn(string message) { }
            public void Error(string where, Exception error) => Errors.Add(where + ": " + error.Message);
        }

        [Fact]
        public void Window_counts_runs_and_allocation_per_section()
        {
            var budget = new FrameBudget(new RecordingLog());
            budget.StartWindow();
            object kept = null;
            budget.Run("aloca", () => kept = new byte[4096]);
            budget.Run("aloca", () => kept = new byte[4096]);
            budget.Run("nada", () => { });
            var window = budget.StopWindow();

            Assert.NotNull(kept);
            Assert.Equal(2, window["aloca"].Count);
            Assert.InRange(window["aloca"].MeanKilobytes, 4.0, 5.0);
            Assert.Equal(1, window["nada"].Count);
            Assert.InRange(window["nada"].MeanKilobytes, 0.0, 0.5);
        }

        [Fact]
        public void Window_counts_wrappers_when_a_counter_is_given()
        {
            long counter = 0;
            var budget = new FrameBudget(new RecordingLog(), () => counter);
            budget.StartWindow();
            budget.Run("cria", () => counter += 3);
            budget.Run("cria", () => counter += 5);
            var stats = budget.StopWindow()["cria"];

            Assert.Equal(4.0, stats.MeanWrappers);
            Assert.Equal(5, stats.MaxWrappers);
        }

        [Fact]
        public void Runs_outside_a_window_are_not_recorded()
        {
            var budget = new FrameBudget(new RecordingLog());
            budget.Run("fora", () => { });
            budget.StartWindow();
            Assert.Empty(budget.StopWindow());
        }

        [Fact]
        public void Failing_section_returns_false_and_logs_the_error_once_per_interval()
        {
            var log = new RecordingLog();
            var budget = new FrameBudget(log);

            Assert.False(budget.Run("quebra", () => throw new InvalidOperationException("falhou")));
            Assert.False(budget.Run("quebra", () => throw new InvalidOperationException("falhou")));
            Assert.True(budget.Run("ok", () => { }));
            Assert.Equal(new[] { "quebra: falhou" }, log.Errors);
        }

        [Fact]
        public void Slow_section_is_logged_once_per_interval()
        {
            var log = new RecordingLog();
            var budget = new FrameBudget(log);
            budget.Run("rapida", () => Thread.Sleep(2));
            budget.Run("lenta", () => Thread.Sleep(20));
            budget.Run("lenta", () => Thread.Sleep(20));
            Assert.Single(log.Infos);
            Assert.StartsWith("[lento] lenta: ", log.Infos[0]);
        }

        [Fact]
        public void Empty_stats_have_zero_means()
        {
            var stats = default(SectionStats);
            Assert.Equal(0, stats.MeanMs);
            Assert.Equal(0, stats.MeanKilobytes);
            Assert.Equal(0, stats.MeanWrappers);
        }

        [Fact]
        public void Report_lists_frames_spikes_and_section_allocation()
        {
            var frames = new List<float> { 10, 10, 10, 10, 40 };
            var sections = new Dictionary<string, SectionStats> { ["lighting"] = default(SectionStats).Add(2, 2048) };

            string report = FrameReport.Format(frames, sections);

            Assert.StartsWith("quadros n 5 p50 10.0 ms p99 40.0 max 40.0 picos 1 | ", report);
            Assert.Contains("lighting max 2.00 méd 2.000 ms aloc 2.00 KB wr 0.0 pior 0; ", report);
        }

        [Fact]
        public void Report_without_frames_says_so()
        {
            Assert.Equal("quadros n 0", FrameReport.Format(new List<float>(), new Dictionary<string, SectionStats>()));
        }
    }
}
