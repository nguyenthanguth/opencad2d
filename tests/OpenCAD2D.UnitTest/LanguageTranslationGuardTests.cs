using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a file of a language may not change: the patterns of a file filter, the marks of the access letters, the
    /// keywords in brackets and the line breaks. Placeholders and keys are the other guards'.
    /// </summary>
    public class LanguageTranslationGuardTests
    {
        private const string Prefix = "OpenCAD2D.Languages.";

        private static Dictionary<string, string> Read(string name)
        {
            using Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream(name);
            var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return CadTexts.ReadTable(bytes.ToArray(), null);
        }

        private static string Found(string text, string pattern) =>
            string.Join(
                " ",
                Regex.Matches(text, pattern).Cast<Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal)
            );

        // The patterns of a file filter, "Drawings|*.dwg|All files|*.*": every second part, and how many parts there are.
        private static string Filter(string text)
        {
            // A part is a pattern where it is nothing but one: a list of signs a name may not hold has a "|" too.
            string[] parts = text.Split('|');

            if (parts.Length < 2)
            {
                return string.Empty;
            }

            string[] patterns = parts.Where(p => Regex.IsMatch(p, @"^[\w*?.; ]*\*[\w*?.; ]*$")).ToArray();
            return patterns.Length == 0 ? string.Empty : parts.Length + " " + string.Join("|", patterns);
        }

        // "_" of a button or a menu and "&" of an AutoLISP dialog before the access letter; doubled, a mark shown as it is.
        private static string Access(string text) =>
            Regex.Matches(text, "__").Count
            + " "
            + Regex.Matches(text.Replace("__", ""), @"_(?=[\p{L}\p{N}])").Count
            + " "
            + Regex.Matches(text, "&&").Count
            + " "
            + Regex.Matches(text.Replace("&&", ""), @"&(?=[\p{L}\p{N}])").Count;

        private static IEnumerable<string> Faults(string key, string english, string said)
        {
            if (Filter(english) != Filter(said))
            {
                yield return key + ": the patterns of the file filter";
            }

            if (Access(english) != Access(said))
            {
                yield return key + ": the marks of the access letters";
            }

            if (Found(english, @"\[[^\]]*/[^\]]*\]") != Found(said, @"\[[^\]]*/[^\]]*\]"))
            {
                yield return key + ": the keywords in brackets";
            }

            // The names of the colours typed at a prompt or in a box are read in English alone.
            if (Regex.IsMatch(english, @"\bRed to White\b") && !(said.Contains("Red") && said.Contains("White")))
            {
                yield return key + ": the names of the colours";
            }

            if (
                english.Count(c => c == '\n') != said.Count(c => c == '\n')
                || english.Length - english.TrimEnd('\n').Length != said.Length - said.TrimEnd('\n').Length
            )
            {
                yield return key + ": the line breaks";
            }
        }

        [Fact]
        public void NoFileOfALanguageChangesWhatAProgramOrAKeyboardReads()
        {
            Dictionary<string, string> english = Read(Prefix + "en.json");
            var faults = new List<string>();

            foreach (
                string name in typeof(CadTexts)
                    .Assembly.GetManifestResourceNames()
                    .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n != Prefix + "en.json")
                    .OrderBy(n => n, StringComparer.Ordinal)
            )
            {
                foreach (KeyValuePair<string, string> pair in Read(name).OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    // A form of a counted text that English has no key of is held to the form for many.
                    if (
                        english.TryGetValue(pair.Key, out string source)
                        || english.TryGetValue(Regex.Replace(pair.Key, @"\.(few|many)$", ".other"), out source)
                    )
                    {
                        faults.AddRange(Faults(name + " " + pair.Key, source, pair.Value));
                    }
                }
            }

            Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
        }

        [Theory]
        [InlineData("Drawings (*.dwg)|*.dwg", "Bản vẽ (*.dwg)|*.DWG")]
        [InlineData("Drawings|*.dwg|All|*.*", "Bản vẽ|*.dwg")]
        [InlineData("Set _Current", "Đặt hiện hành")]
        [InlineData("_Apply", "__Áp dụng")]
        [InlineData("&Help", "Trợ giúp")]
        [InlineData("Enter [Yes/No]", "Nhập [Có/Không]")]
        [InlineData("One\nTwo", "Một hai")]
        [InlineData("Done\n", "Xong")]
        public void TheGuardCatchesEach(string english, string said) => Assert.NotEmpty(Faults("k", english, said));
    }
}
