using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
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

        // Dimensions, a leader, words and a picture: their labels stand at the left, the values in a column.
        [Theory]
        [MemberData(nameof(Languages))]
        public void RowsOfAnObjectWithOneColumnInEnglishHaveOneColumnInEveryLanguage(string tag)
        {
            CadDocument document = Blank();
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(document.Database);
            var definition = new DxfRasterImageDef("pic.png", new GeoVector2(20, 10));
            images.SetAt("pic", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(30, 30, 0), new GeoVector3(10, 0, 0), new GeoVector3(0, 5, 0));
            document.ApplyEdit("Add", null, s => s.Append(document.ModelSpace, image));
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(50, 30), "20", "ARC", P(0, 0), P(10, 10), P(20, 0));
            var circle = new[] { All<DxfCircle>(document.ModelSpace).Single().Handle };
            var arc = new[] { All<DxfArc>(document.ModelSpace).Single().Handle };
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            Run(session, "DAN", Enter, P(0, 0), P(100, 0), P(0, 100), P(50, 50));
            Run(session, "DOR", P(0, 0), P(50, 30));
            Run(session, "DDI", circle, P(20, 60));
            Run(session, "DAR", arc, P(10, 16));
            Run(session, "DJO", circle, P(200, 60), P(120, 60), P(100, 50));
            Run(session, "LEADER", P(0, 100), P(10, 110), Enter, "note", Enter);
            Run(session, "-MTEXT", P(0, 0), "W", "50", "Hello", Enter);

            var lines = Written(session, CadLanguage.Find(tag), () => Run(session, "LIST", "ALL", Enter));
            var label = new Regex(@"^[A-Za-z0-9][^:]*: {2,}(?=\S)|^[A-Za-z0-9][^:]*: (?=X=)");
            var shownLabel = new Regex(@"^\S[^:：]*[:：] *(?=\S)");
            int compared = 0;

            for (int i = 1; i < lines.Count; i++)
            {
                Match above = label.Match(lines[i - 1].English);
                Match here = label.Match(lines[i].English);

                if (above.Success && here.Success && above.Length == here.Length)
                {
                    compared++;
                    double first = Width(shownLabel.Match(lines[i - 1].Shown).Value);
                    double second = Width(shownLabel.Match(lines[i].Shown).Value);
                    Assert.True(
                        first > 0.0 && Math.Abs(first - second) <= 1.0,
                        lines[i - 1].Shown + "\n" + lines[i].Shown
                    );
                }
            }

            Assert.True(compared > 25, "LIST wrote " + compared + " pairs of rows.");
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

        // Three spaces or more between the words of a sentence are a column, which the screen sets anew only where
        // CadTexts.Columns knows the key. LIST's rows at the right, "{0}area   {1}", it knows by their indentation.
        private static IEnumerable<string> ColumnsForgotten(IEnumerable<KeyValuePair<string, string>> english) =>
            english
                .Where(p => p.Key.StartsWith("cmd.", StringComparison.Ordinal) && Regex.IsMatch(p.Value, @"\S {3,}\S"))
                .Where(p => !CadTexts.ColumnKeys.Contains(p.Key))
                .Where(p =>
                    !p.Key.StartsWith("cmd.inquiry.", StringComparison.Ordinal)
                    || !p.Value.StartsWith("{0}", StringComparison.Ordinal)
                )
                .Select(p => p.Key)
                .OrderBy(key => key, StringComparer.Ordinal);

        [Fact]
        public void EveryTextOfTheCommandsWithColumnsIsKnownToTheScreen()
        {
            using Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream("OpenCAD2D.Languages.en.json");
            var bytes = new MemoryStream();
            stream.CopyTo(bytes);

            // These stand alone on one line: nothing above or below them to be straight with.
            string[] alone =
            {
                "cmd.blocks.units-conversion",
                "cmd.dim-style-typed.current-style-annotative",
                "cmd.inquiry.delta-x-delta-y-delta-z",
                "cmd.inquiry.x-y-z",
                "cmd.pdf.old-path",
                "cmd.purge.nested-items-off-orphaned-data-off",
                "cmd.revcloud.lengths-style-and-type",
                "cmd.spline.current-settings-method-cv-degree",
                "cmd.spline.current-settings-method-fit-knots",
                "cmd.xrefs.old-path-2",
            };

            Assert.Equal(alone, ColumnsForgotten(CadTexts.ReadTable(bytes.ToArray(), null)));
            Assert.Equal(
                new[] { "cmd.new.list" },
                ColumnsForgotten(new Dictionary<string, string> { ["cmd.new.list"] = "Name      Kind" })
            );
        }

        [Fact]
        public void TheNoteOfABlockOfAReferenceIsSaidInTheLanguage()
        {
            // A name the library gives no new block, as a file of another program may hold it.
            var database = new DxfDatabase("AC1027");
            database.BlockTable.Add(new DxfBlockTableRecord { Name = "grid-PLAN" });
            string path = Path.Combine(Path.GetTempPath(), "opencad2d-" + Guid.NewGuid().ToString("N") + ".dxf");
            CadDocument document;

            try
            {
                database.Save(path);
                File.WriteAllText(path, File.ReadAllText(path).Replace("grid-PLAN", "grid|PLAN"));
                document = CadDocument.Open(path);
            }
            finally
            {
                File.Delete(path);
            }

            CadCommandSession session = Session(document);
            var lines = Written(session, CadLanguage.Find("de"), () => Run(session, "-BLOCK", "?", Enter));
            var row = lines.Single(l => l.English.Contains("grid|PLAN"));

            Assert.Equal("  \"grid|PLAN\"".PadRight(36) + "Xdep: \"grid\"", row.English);
            Assert.Equal("  \"grid|PLAN\"".PadRight(36) + "XRef-abh.: „grid“", row.Shown);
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
