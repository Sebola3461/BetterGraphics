using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class TuningSectionsTests
    {
        static string EngineFolder([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here)!, "..", "Engine");

        // Lê os Tune("Id", ...) do código: ajuste novo sem seção iria parar em "Outros".
        static IEnumerable<string> TuneIds()
        {
            var pattern = new Regex("Tune\\(\"([A-Za-z0-9]+)\"");
            foreach (var file in Directory.GetFiles(EngineFolder(), "*.cs"))
                foreach (Match m in pattern.Matches(File.ReadAllText(file)))
                    yield return m.Groups[1].Value;
            foreach (var hour in DayCurve.Hours) yield return $"DayCurveEv{(int)hour:00}";
        }

        [Fact]
        public void EveryTuningHasASection()
        {
            var ids = TuneIds().ToList();
            Assert.True(ids.Count > 90);
            Assert.DoesNotContain(ids, id => TuningSections.Of(id) == TuningSections.Other);
        }

        [Fact]
        public void NoIdIsListedTwiceOrIsStale()
        {
            var listed = TuningSections.All.SelectMany(s => s.Ids).ToList();
            Assert.Equal(listed.Count, listed.Distinct().Count());
            var known = TuneIds().ToHashSet();
            Assert.DoesNotContain(listed, id => !known.Contains(id));
        }

        [Fact]
        public void UnknownIdGoesToOther()
        {
            Assert.Equal(TuningSections.Other, TuningSections.Of("Nope"));
            Assert.Equal(TuningSections.Other, TuningSections.Of(null));
        }
    }

    public class ProfileImportNameTests
    {
        [Fact]
        public void KeepsFreeName() => Assert.Equal("Chuva forte", ProfileFormat.UniqueName("Chuva forte", _ => false));

        [Fact]
        public void AddsSuffixWhenTaken()
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Cidade", "Cidade 2" };
            Assert.Equal("Cidade 3", ProfileFormat.UniqueName("Cidade", taken.Contains));
        }

        [Fact]
        public void NeverReplacesTheBuiltIn() => Assert.Equal("original 2", ProfileFormat.UniqueName("original", _ => false));

        [Fact]
        public void InvalidNameBecomesImported()
        {
            Assert.Equal("Importado", ProfileFormat.UniqueName("../../x", _ => false));
            Assert.Equal("Importado", ProfileFormat.UniqueName("", _ => false));
        }

        [Fact]
        public void SuffixFitsTheLengthLimit()
        {
            string longName = new string('a', ProfileFormat.MaxNameLength);
            string result = ProfileFormat.UniqueName(longName, n => n == longName);
            Assert.Equal(ProfileFormat.MaxNameLength, result.Length);
            Assert.EndsWith(" 2", result);
        }

        [Fact]
        public void GivesUpAfterManyCopies() => Assert.Null(ProfileFormat.UniqueName("x", _ => true));
    }
}
