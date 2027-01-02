using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The listings in columns (LIST, STATUS, TIME, -UNITS, MASSPROP) stand straight in every language: the engine pads by
    /// the length of the English words, the screen by the width of its own, a Chinese, Japanese or Korean sign counted 12
    /// sevenths of a Latin letter.
    /// </summary>
    // Alone: it asks where the words of history lines came from, which the thousands of lines of another test push out.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LanguageColumnsTests
    {
        public static IEnumerable<object[]> Languages =>
            CadLanguage.All.Select(language => new object[] { language.Tag });

        private static double Width(string text) =>
            text.Sum(c =>
                c >= '\u2E80' && c <= '\uA4CF' || c >= '\uAC00' && c <= '\uD7A3' || c >= '\uFF00' && c <= '\uFF60'
                    ? 12.0 / 7.0
                    : 1.0
            );

        // The lines a command wrote, each as the engine wrote it and as the screen shows it in the language.
        private static List<(string English, string Shown)> Written(
            CadCommandSession session,
            CadLanguage language,
            Action run
        )
        {
            int before = session.History.Count;
            CadLanguage screen = CadTexts.Screen;

            // As the window does: a line of a long listing keeps where it came from only while the screen is not English.
            CadTexts.Screen = language;

            try
            {
                run();
            }
            finally
            {
                CadTexts.Screen = screen;
            }

            return session
                .History.Skip(before)
                .SelectMany(line =>
                    line.Split('\n').Zip(CadTexts.In(line, language).Split('\n'), (english, shown) => (english, shown))
                )
                .ToList();
        }

        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", P(0, 0), P(100, 60), Enter);
            Run(session, "CIRCLE", P(50, 30), "20");
            Run(session, "PLINE", P(0, 0), P(10, 0), P(10, 10), "Close");
            return session;
        }

        // Where what the pattern finds starts, in columns: the same text in the English line and in the shown one.
        private static double Column(string line, string pattern)
        {
            Match value = Regex.Match(line, pattern);
            Assert.True(value.Success, pattern + " is not in: " + line);
            return Width(line.Substring(0, value.Index));
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void ListSetsEveryValueInTheColumnOfTheEnglishListing(string tag)
        {
            CadCommandSession session = Drawn();
            var lines = Written(session, CadLanguage.Find(tag), () => Run(session, "LIST", "ALL", Enter));
            // The first value of a line; what follows it in the sentence stands where the sentence puts it.
            const string value = @"X=|(?<= )-?[0-9]+(\.[0-9]+)?(?![A-Za-z0-9.])";
            var rows = lines
                .Where(l => l.English.StartsWith(" ", StringComparison.Ordinal))
                .Where(l => Regex.IsMatch(l.English, value))
                .ToList();

            Assert.True(rows.Count > 10, "LIST wrote " + rows.Count + " rows with a value.");
            Assert.All(rows, row =>
                Assert.True(
                    Math.Abs(Column(row.English, value) - Column(row.Shown, value)) <= 0.5,
                    row.English + "\n" + row.Shown
                )
            );
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void StatusSetsTheCornersInOneColumnAndTheNamesInAnother(string tag)
        {
            CadLanguage language = CadLanguage.Find(tag);
            CadCommandSession session = Drawn();
            var lines = Written(session, language, () => Run(session, "STATUS"));

            // The corners: limits, uses, display, base, snap, grid.
            double[] corners = lines.Where(l => l.English.Contains("X:")).Select(l => Column(l.Shown, "X:")).ToArray();
            Assert.Equal(9, corners.Length);
            Assert.True(corners.Max() - corners.Min() <= 1.0, string.Join("\n", lines.Select(l => l.Shown)));

            // The names: space, layout, layer, colour, linetype, material, lineweight.
            double[] names = lines
                .Select(l => (l.English, l.Shown))
                .Where(l => l.English.StartsWith("Current ", StringComparison.Ordinal) && l.English[15] != ':')
                .Where(l => !l.English.StartsWith("Current elevation", StringComparison.Ordinal))
                .Select(l =>
                {
                    string value = CadTexts.In(l.English.Substring(22), language);
                    int at = l.Shown.IndexOf("BYLAYER", StringComparison.Ordinal);
                    at = at < 0 ? l.Shown.IndexOf('"') : at;
                    at = at < 0 ? l.Shown.IndexOf("Model", StringComparison.Ordinal) : at;
                    at =
                        at < 0
                            ? l.Shown.IndexOf(
                                CadTexts.In(CadTexts.Get("cmd.status.model-space"), language),
                                StringComparison.Ordinal
                            )
                            : at;
                    return Width(l.Shown.Substring(0, at));
                })
                .ToArray();
            Assert.True(names.Length >= 6, "STATUS wrote " + names.Length + " rows of names.");
            Assert.True(names.Max() - names.Min() <= 1.0, string.Join("\n", lines.Select(l => l.Shown)));

            if (language != CadLanguage.English)
            {
                Assert.DoesNotContain(lines, l =>
                    Regex.IsMatch(l.Shown, @"\((Off|white)\)|\b(Fill|Ortho|Qtext) (on|off)\b")
                );
            }
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void TimeSetsItsValuesInOneColumnAndSaysThemInTheLanguage(string tag)
        {
            CadLanguage language = CadLanguage.Find(tag);
            CadCommandSession session = Drawn();
            var lines = Written(session, language, () => Run(session, "TIME", Esc));
            var rows = lines
                .Where(l => Regex.IsMatch(l.English, @"^( {2})?[A-Z][^:]*: "))
                .Where(l => !Regex.IsMatch(l.English, "^(Enter|Command)"))
                .ToList();

            Assert.Equal(6, rows.Count);
            double[] columns = rows.Select(row =>
                {
                    Match gap = Regex.Match(row.Shown, @"[:：\)] +(?=\S)");
                    Assert.True(gap.Success, row.Shown);
                    return Width(row.Shown.Substring(0, gap.Index + gap.Length));
                })
                .ToArray();
            Assert.True(columns.Max() - columns.Min() <= 1.0, string.Join("\n", rows.Select(r => r.Shown)));

            if (language != CadLanguage.English)
            {
                Assert.DoesNotContain(lines, l =>
                    Regex.IsMatch(l.Shown, @"day, |\b(AM|PM)\b|no modifications|[0-9] days? ")
                );
            }
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void TheMenusOfUnitsKeepTheirExamplesUnderOneAnother(string tag)
        {
            CadCommandSession session = Drawn();
            var lines = Written(session, CadLanguage.Find(tag), () => Run(session, "-UNITS", Esc));
            const string example = @"(1\.55E\+01|15\.50|1'-3\.50""|1'-3 1/2""|15 1/2)$";
            var rows = lines.Where(l => Regex.IsMatch(l.English, example)).ToList();

            Assert.Equal(5, rows.Count);
            Assert.All(rows, row =>
                Assert.True(
                    Math.Abs(Column(row.English, example) - Column(row.Shown, example)) <= 0.5,
                    row.English + "\n" + row.Shown
                )
            );
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void TheHeaderOfTheLayerListStandsOverItsColumns(string tag)
        {
            CadLanguage language = CadLanguage.Find(tag);
            CadCommandSession session = Drawn();
            var lines = Written(session, language, () => Run(session, "-LAYER", "?", "*", Esc));
            var header = lines.Single(l => l.English.StartsWith("    Layer name", StringComparison.Ordinal));
            var row = lines.First(l => l.English.StartsWith("\"0\"", StringComparison.Ordinal));
            int color = header.English.IndexOf("Color", StringComparison.Ordinal);
            int linetype = header.English.IndexOf("Linetype", StringComparison.Ordinal);

            // The linetype of the row stays in its column whatever the words of the state and the colour are.
            Assert.True(color > 0 && linetype > color);
            Assert.True(
                Math.Abs(Column(row.English, "\"Continuous\"") - Column(row.Shown, "\"Continuous\"")) <= 1.0,
                header.Shown + "\n" + row.Shown
            );
        }

        [Theory]
        [MemberData(nameof(Languages))]
        public void TheHistoryAProgramReadsIsTheEnglishOneWhateverTheScreenIs(string tag)
        {
            List<string> Read(CadLanguage language)
            {
                CadCommandSession session = Drawn();
                return Written(session, language, () =>
                    {
                        Run(session, "LIST", "ALL", Enter);
                        Run(session, "STATUS");
                        Run(session, "-UNITS", Esc);
                        Run(session, "-LAYER", "?", "*", Esc);
                    })
                    .Select(l => l.English)
                    // The room left on the disk changes under the test.
                    .Where(l => !l.StartsWith("Free dwg disk", StringComparison.Ordinal))
                    .ToList();
            }

            Assert.Equal(Read(CadLanguage.English), Read(CadLanguage.Find(tag)));
        }

        [Fact]
        public void TheEnglishListingsAreAsTheyWere()
        {
            CadCommandSession session = Drawn();
            var lines = Written(session, CadLanguage.English, () => Run(session, "STATUS"))
                .Select(l => l.English)
                .ToList();

            Assert.Contains("Model space uses       X:    0.0000   Y:    0.0000", lines);
            Assert.Contains("                       X:  100.0000   Y:   60.0000", lines);
            Assert.Contains("Current color:        BYLAYER -- 7 (white)", lines);
            Assert.Contains(lines, l => l.StartsWith("Fill on  Grid off  Ortho off", StringComparison.Ordinal));
        }
    }
}
