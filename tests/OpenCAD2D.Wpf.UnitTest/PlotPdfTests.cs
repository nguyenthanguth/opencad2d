using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// OpenCAD2D PDF (C15): a plot written as one PDF page of the sheet's exact size, its text found through the font's
    /// ToUnicode map, its lines at their lineweights, its colours through the plot style table, its solids filled, and a
    /// cross-reference table that still points at every object after the page is given its exact size.
    /// </summary>
    public class PlotPdfTests
    {
        /// <summary>
        /// A plan of model space: a red frame from (120, 60) to (7 620, 5 360) of lineweight 0.5, ROOM 1 in Arial 250 high,
        /// and a solid 1 000 by 500 at (5 000, 1 000).
        /// </summary>
        internal static CadDocument Plan()
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            var corners = new[]
            {
                new GeoPoint3(120, 60, 0),
                new GeoPoint3(7620, 60, 0),
                new GeoPoint3(7620, 5360, 0),
                new GeoPoint3(120, 5360, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                var line = new DxfLine(corners[i], corners[(i + 1) % 4]);
                database.ModelSpace.AppendEntity(line);
                line.ColorIndex = 1;
                line.LineWeight = DxfLineWeight.LineWeight050;
            }

            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "ROOM 1",
                    Position = new GeoPoint3(1500, 2500, 0),
                    Height = 250,
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfSolid(
                    new GeoPoint3(5000, 1000, 0),
                    new GeoPoint3(6000, 1000, 0),
                    new GeoPoint3(5000, 1500, 0),
                    new GeoPoint3(6000, 1500, 0)
                )
            );
            return CadDocument.From(database, "plan-level2.dxf");
        }

        internal static CadPlotSettings AtOneToTwenty() =>
            new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(120, 60, 7620, 5360),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 20,
            };

        private static byte[] Written(CadDocument document, CadPlotSettings settings)
        {
            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.ModelSpace, settings, DisplayBox.Empty);
                return memory.ToArray();
            }
        }

        [Fact]
        public void APlanOnA3OnItsSide_IsAPageOf1190Point55By841Point89Points_WhoseTextIsFound()
        {
            CadDocument document = Plan();
            Assert.Contains(document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>(), t =>
                t.Strokes == null && t.Text == "ROOM 1"
            );

            byte[] pdf = Written(document, AtOneToTwenty());
            string text = Latin(pdf);

            Assert.StartsWith("%PDF-", text, StringComparison.Ordinal);
            Match box = Regex.Match(text, @"/MediaBox \[0 0 ([0-9.]+) ([0-9.]+)\]");
            Assert.True(box.Success, "No MediaBox.");
            Assert.Equal(1190.55, double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture), 2);
            Assert.Equal(841.89, double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture), 2);
            Assert.Single(Regex.Matches(text, @"/Type /Page\b").Cast<Match>());
            Assert.Contains("ROOM 1", Pdf.Text(pdf));
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
        }

        [Fact]
        public void A4Upright_IsAPageOf595Point28By841Point89Points()
        {
            CadPlotSettings settings = AtOneToTwenty();
            settings.Paper = CadPaper.Standard[4];
            settings.Landscape = false;
            settings.FitToPaper = true;

            string text = Latin(Written(Plan(), settings));

            Match box = Regex.Match(text, @"/MediaBox \[0 0 ([0-9.]+) ([0-9.]+)\]");
            Assert.Equal(595.28, double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture), 2);
            Assert.Equal(841.89, double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture), 2);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoSheetsThatRoundToTheSameWholePoints_EachGetTheirOwnExactMediaBox(bool wideFirst)
        {
            CadDocument document = Plan();
            var jobs = new List<CadPlotJob>();

            // ISO A3 on its side is 1190.5512 by 841.8898 points and a custom 420.1 by 297 mm one 1190.8346 by 841.8898:
            // both are 1191 by 842 to whole points.
            var sheets = new[] { CadPaper.Standard[3], new CadPaper("Wide", 420.1, 297, 0, 0, 0, 0) };

            foreach (CadPaper paper in wideFirst ? sheets.AsEnumerable().Reverse() : sheets)
            {
                CadPlotSettings settings = AtOneToTwenty();
                settings.Paper = paper;
                settings.Landscape = true;
                settings.FitToPaper = true;
                jobs.Add(new CadPlotJob(document.ModelSpace, settings, DisplayBox.Empty, null));
            }

            using var folder = new TestFolder();
            string file = Path.Combine(folder.FullPath, "two.pdf");
            CadPdfWriter.WritePages(file, document, jobs);
            byte[] pdf = File.ReadAllBytes(file);

            string[] boxes = Regex
                .Matches(Latin(pdf), @"/MediaBox \[0 0 ([0-9.]+) ([0-9.]+)\]")
                .Cast<Match>()
                .Select(m => m.Groups[1].Value + " " + m.Groups[2].Value)
                .ToArray();
            string[] expected = { "1190.5512 841.8898", "1190.8346 841.8898" };
            Assert.Equal(wideFirst ? expected.AsEnumerable().Reverse() : expected, boxes);
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
        }

        [Fact]
        public void LinesKeepTheirLineweight_TheThinnestWhereLineweightsAreOff_AndMonochromePlotsTheRedFrameBlack()
        {
            CadDocument document = Plan();
            CadPlotSettings settings = AtOneToTwenty();

            byte[] pdf = Written(document, settings);
            string content = string.Join("\n", Pdf.Streams(pdf));
            string text = Latin(pdf);

            // 0.5 mm is 1.4173 points, set in a graphics state of the page.
            Assert.Matches(@"/LW 1\.417", text);
            Assert.Contains("0 0 0 RG", content);
            Assert.DoesNotContain("1 0 0 RG", content);

            // The solid filled.
            Assert.Matches(@"\n(f|f\*)\n", content);

            settings.StyleTable = CadPlotStyleTable.None;
            settings.PlotLineweights = false;
            pdf = Written(document, settings);
            content = string.Join("\n", Pdf.Streams(pdf));
            Assert.Contains("1 0 0 RG", content);
            Assert.DoesNotMatch(@"/LW 1\.417", Latin(pdf));
        }

        [Fact]
        public void SixtyFourPdfsWrittenOnEightThreadsAtOnce_EachKeepsItsText()
        {
            int lost = 0;

            System.Threading.Tasks.Parallel.For(
                0,
                64,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 8 },
                i =>
                {
                    CadDocument document = Plan();

                    if (!Pdf.Text(Written(document, AtOneToTwenty())).Contains("ROOM 1"))
                    {
                        System.Threading.Interlocked.Increment(ref lost);
                    }
                }
            );

            Assert.Equal(0, lost);
        }

        [Fact]
        public void NothingToPlot_WritesNoPdf()
        {
            var document = CadDocument.From(new DxfDatabase("AC1027"), "empty.dxf");
            var invalidWindow = new CadPlotSettings { Area = CadPlotArea.Window, Window = new DisplayBox(0, 0, 0, 0) };

            Assert.Throws<InvalidOperationException>(() =>
                CadPdfWriter.Write(new MemoryStream(), document, document.ModelSpace, invalidWindow, DisplayBox.Empty)
            );
        }

        [Fact]
        public void EmptyModelByExtentsAndDisplay_WritesOnePageBlankPdfOfChosenSheet_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): plotting/exporting an empty Model by Extents (Fit or 1:1) or by Display
            // (even with no live view) writes a one-page blank PDF of the chosen sheet.
            CadDocument metric = CadDocument.From(CadTemplate.CreateMetric(), "empty-metric.dxf");
            CadDocument bare = CadDocument.From(new DxfDatabase("AC1027"), "empty-bare.dxf");

            CadPlotSettings a4Fit = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                Paper = CadPaper.Standard[4],
                Landscape = true,
                FitToPaper = true,
            };
            byte[] a4Bytes = Written(metric, a4Fit);
            string a4Latin = Latin(a4Bytes);
            Assert.StartsWith("%PDF-", a4Latin);
            Assert.Contains("/Count 1", a4Latin);
            Assert.Contains("/MediaBox [0 0 841.8898 595.2756]", a4Latin);

            CadPlotSettings a3Scale = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
            };
            byte[] bareBytes = Written(bare, a3Scale);
            string bareLatin = Latin(bareBytes);
            Assert.StartsWith("%PDF-", bareLatin);
            Assert.Contains("/Count 1", bareLatin);
            Assert.Contains("/MediaBox [0 0 1190.5512 841.8898]", bareLatin);

            // Display with no live view on an empty Model also writes a one-page blank PDF of the chosen sheet.
            var displayStream = new MemoryStream();
            CadPlotPage displayPage = CadPdfWriter.Write(
                displayStream,
                metric,
                metric.ModelSpace,
                new CadPlotSettings { Area = CadPlotArea.Display, FitToPaper = true },
                DisplayBox.Empty
            );
            Assert.False(displayPage.IsEmpty);
            string displayLatin = Latin(displayStream.ToArray());
            Assert.StartsWith("%PDF-", displayLatin);
            Assert.Contains("/Count 1", displayLatin);
            Assert.Contains("/MediaBox [0 0 1190.5512 841.8898]", displayLatin);
        }

        [Fact]
        public void SolidHatchAtFillmodeZero_PlotsNothingWhileKeepingExtents_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole -PLOT): a SOLID hatch + reference line plots the line and two filled
            // triangles (f*) at FILLMODE 1, and only the reference line (no fill and no outline) at FILLMODE 0 while
            // keeping the same Extents area.
            var database = new DxfDatabase("AC1027");
            database.Fillmode = true;
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 20), new GeoPoint2(100, 20), new GeoPoint2(100, 100), new GeoPoint2(0, 100) },
                null
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database, "solid-fill0.dxf");
            var settings = new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true };

            byte[] fill1 = Written(document, settings);
            string content1 = string.Join("\n", Pdf.Streams(fill1));
            Assert.Matches(@"\bf\*?\b", content1);
            Assert.Single(Regex.Matches(content1, @"\bS\b").Cast<Match>());

            database.Fillmode = false;
            document.Regen();
            Assert.Equal(100.0, document.GetDisplay(document.ModelSpace).Bounds.MaxY, 6);

            byte[] fill0 = Written(document, settings);
            string content0 = string.Join("\n", Pdf.Streams(fill0));
            Assert.DoesNotMatch(@"\bf\*?\b", content0);
            Assert.Single(Regex.Matches(content0, @"\bS\b").Cast<Match>());
        }

        private static string Latin(byte[] bytes) => Encoding.GetEncoding(28591).GetString(bytes);
    }

    /// <summary>
    /// What a reader takes out of a PDF, enough for the tests: its streams inflated, and the text of its pages decoded through
    /// the ToUnicode maps of its fonts, as a reader's search and copy find it.
    /// </summary>
    internal static class Pdf
    {
        /// <summary>The streams of the file, those of FlateDecode inflated, as Latin-1 text.</summary>
        public static List<string> Streams(byte[] pdf)
        {
            Encoding latin = Encoding.GetEncoding(28591);
            string text = latin.GetString(pdf);
            var streams = new List<string>();

            foreach (
                Match match in Regex.Matches(
                    text,
                    @"/Length (\d+)(?:(?!endobj).)*?>>\s*stream\r?\n",
                    RegexOptions.Singleline
                )
            )
            {
                int length = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int start = match.Index + match.Length;
                byte[] data = pdf.Skip(start).Take(length).ToArray();
                int head = text.LastIndexOf(" obj", match.Index, StringComparison.Ordinal);
                bool deflated =
                    head >= 0
                    && text.IndexOf("/FlateDecode", head, match.Index + match.Length - head, StringComparison.Ordinal)
                        >= 0;

                if (deflated && data.Length > 2)
                {
                    using (var input = new MemoryStream(data, 2, data.Length - 2))
                    using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
                    using (var output = new MemoryStream())
                    {
                        inflate.CopyTo(output);
                        data = output.ToArray();
                    }
                }

                streams.Add(latin.GetString(data));
            }

            return streams;
        }

        /// <summary>The text the pages show, each string of a Tj or TJ decoded through its font's ToUnicode map (both 1-byte Type 3 and 2-byte CID fonts, bfchar and bfrange), the strings joined.</summary>
        public static string Text(byte[] pdf)
        {
            Encoding latin = Encoding.GetEncoding(28591);
            string raw = latin.GetString(pdf);
            var streamsByObj = new Dictionary<int, string>();
            var streams = new List<string>();

            foreach (
                Match match in Regex.Matches(
                    raw,
                    @"/Length (\d+)(?:(?!endobj).)*?>>\s*stream\r?\n",
                    RegexOptions.Singleline
                )
            )
            {
                int length = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int start = match.Index + match.Length;
                byte[] data = pdf.Skip(start).Take(length).ToArray();
                int head = raw.LastIndexOf(" obj", match.Index, StringComparison.Ordinal);
                bool deflated =
                    head >= 0
                    && raw.IndexOf("/FlateDecode", head, match.Index + match.Length - head, StringComparison.Ordinal)
                        >= 0;

                if (deflated && data.Length > 2)
                {
                    using (var input = new MemoryStream(data, 2, data.Length - 2))
                    using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
                    using (var output = new MemoryStream())
                    {
                        inflate.CopyTo(output);
                        data = output.ToArray();
                    }
                }

                string decoded = latin.GetString(data);
                streams.Add(decoded);

                if (head > 0)
                {
                    Match id = Regex.Match(raw.Substring(Math.Max(0, head - 20), Math.Min(20, head)), @"(\d+)\s+0$");

                    if (id.Success)
                    {
                        streamsByObj[int.Parse(id.Groups[1].Value, CultureInfo.InvariantCulture)] = decoded;
                    }
                }
            }

            var cmapsByObj = new Dictionary<int, Tuple<Dictionary<int, string>, int>>();
            var mergedMap = new Dictionary<int, string>();
            int mergedHexWidth = 4;

            foreach (KeyValuePair<int, string> pair in streamsByObj)
            {
                if (!pair.Value.Contains("begincmap"))
                {
                    continue;
                }

                Tuple<Dictionary<int, string>, int> parsed = ParseCMap(pair.Value);
                cmapsByObj[pair.Key] = parsed;
                mergedHexWidth = parsed.Item2;

                foreach (KeyValuePair<int, string> entry in parsed.Item1)
                {
                    mergedMap[entry.Key] = entry.Value;
                }
            }

            // Map each PDF font resource name (e.g. "F4") to its font object's ToUnicode CMap.
            var fontObjToCMap = new Dictionary<int, Tuple<Dictionary<int, string>, int>>();

            foreach (Match obj in Regex.Matches(raw, @"(\d+)\s+0\s+obj\b(.*?)endobj", RegexOptions.Singleline))
            {
                Match toUni = Regex.Match(obj.Groups[2].Value, @"/ToUnicode\s+(\d+)\s+0\s+R");

                if (
                    toUni.Success
                    && cmapsByObj.TryGetValue(
                        int.Parse(toUni.Groups[1].Value, CultureInfo.InvariantCulture),
                        out Tuple<Dictionary<int, string>, int> cmap
                    )
                )
                {
                    fontObjToCMap[int.Parse(obj.Groups[1].Value, CultureInfo.InvariantCulture)] = cmap;
                }
            }

            var fontNameToCMap = new Dictionary<string, Tuple<Dictionary<int, string>, int>>(StringComparer.Ordinal);

            foreach (Match res in Regex.Matches(raw, @"/Font\s*<<(.*?)>>", RegexOptions.Singleline))
            {
                foreach (Match f in Regex.Matches(res.Groups[1].Value, @"/([^\s/]+)\s+(\d+)\s+0\s+R"))
                {
                    if (
                        fontObjToCMap.TryGetValue(
                            int.Parse(f.Groups[2].Value, CultureInfo.InvariantCulture),
                            out Tuple<Dictionary<int, string>, int> cmap
                        )
                    )
                    {
                        fontNameToCMap[f.Groups[1].Value] = cmap;
                    }
                }
            }

            var shown = new StringBuilder();

            foreach (string content in streams.Where(s => s.Contains(" Tj") || s.Contains("TJ")))
            {
                Dictionary<int, string> map = mergedMap;
                int hexWidth = mergedHexWidth;

                foreach (
                    Match m in Regex.Matches(
                        content,
                        @"/([^\s/]+)\s+[-+0-9.]+\s+Tf|<([0-9A-Fa-f]*)>\s*Tj|\[([^\]]*)\]\s*TJ"
                    )
                )
                {
                    if (m.Groups[1].Success)
                    {
                        if (
                            fontNameToCMap.TryGetValue(
                                m.Groups[1].Value,
                                out Tuple<Dictionary<int, string>, int> selected
                            )
                        )
                        {
                            map = selected.Item1;
                            hexWidth = selected.Item2;
                        }

                        continue;
                    }

                    IEnumerable<string> strings =
                        m.Groups[2].Success && m.Value.EndsWith("Tj", StringComparison.Ordinal)
                            ? new[] { m.Groups[2].Value }
                            : Regex
                                .Matches(m.Groups[3].Value, @"<([0-9A-Fa-f]*)>")
                                .Cast<Match>()
                                .Select(x => x.Groups[1].Value);

                    foreach (string hex in strings)
                    {
                        int step = hexWidth > 0 && hex.Length % hexWidth == 0 ? hexWidth : 4;

                        for (int i = 0; i + step <= hex.Length; i += step)
                        {
                            shown.Append(
                                map.TryGetValue(Convert.ToInt32(hex.Substring(i, step), 16), out string letter)
                                    ? letter
                                    : "?"
                            );
                        }
                    }

                    shown.Append('\n');
                }
            }

            return shown.ToString();
        }

        private static Tuple<Dictionary<int, string>, int> ParseCMap(string cmap)
        {
            var map = new Dictionary<int, string>();
            int hexWidth = 4;
            Match space = Regex.Match(
                cmap,
                @"begincodespacerange\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>",
                RegexOptions.Singleline
            );

            if (space.Success && space.Groups[1].Value.Length >= 2)
            {
                hexWidth = space.Groups[1].Value.Length;
            }

            string chars = string.Concat(
                Regex
                    .Matches(cmap, @"beginbfchar(.*?)endbfchar", RegexOptions.Singleline)
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value)
            );
            string ranges = string.Concat(
                Regex
                    .Matches(cmap, @"beginbfrange(.*?)endbfrange", RegexOptions.Singleline)
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value)
            );

            foreach (Match m in Regex.Matches(chars, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                map[Convert.ToInt32(m.Groups[1].Value, 16)] = Unicode(m.Groups[2].Value);
            }

            foreach (Match m in Regex.Matches(ranges, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                int low = Convert.ToInt32(m.Groups[1].Value, 16);
                int high = Convert.ToInt32(m.Groups[2].Value, 16);
                int first = Convert.ToInt32(m.Groups[3].Value, 16);

                for (int code = low; code <= high; code++)
                {
                    map[code] = char.ConvertFromUtf32(first + code - low);
                }
            }

            foreach (
                Match m in Regex.Matches(
                    ranges,
                    @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*\[([^\]]*)\]",
                    RegexOptions.Singleline
                )
            )
            {
                int low = Convert.ToInt32(m.Groups[1].Value, 16);
                int high = Convert.ToInt32(m.Groups[2].Value, 16);
                MatchCollection entries = Regex.Matches(m.Groups[3].Value, @"<([0-9A-Fa-f]+)>");

                for (int code = low, idx = 0; code <= high && idx < entries.Count; code++, idx++)
                {
                    map[code] = Unicode(entries[idx].Groups[1].Value);
                }
            }

            return Tuple.Create(map, hexWidth);
        }

        /// <summary>Asserts each object the cross-reference table lists in use is found at its offset, and startxref at the table.</summary>
        public static void AssertCrossReferencesPointAtTheirObjects(byte[] pdf)
        {
            string text = Encoding.GetEncoding(28591).GetString(pdf);
            Match start = Regex.Match(text, @"startxref\s+(\d+)\s+%%EOF\s*$");
            Assert.True(start.Success, "No startxref.");
            int xref = int.Parse(start.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.Equal("xref", text.Substring(xref, 4));
            Match head = Regex.Match(text.Substring(xref), @"^xref\s+(\d+) (\d+)\s*\n");
            int first = int.Parse(head.Groups[1].Value, CultureInfo.InvariantCulture);
            int count = int.Parse(head.Groups[2].Value, CultureInfo.InvariantCulture);
            int at = xref + head.Length;

            for (int i = 0; i < count; i++, at += 20)
            {
                string entry = text.Substring(at, 20);

                if (entry[17] == 'n')
                {
                    int offset = int.Parse(entry.Substring(0, 10), CultureInfo.InvariantCulture);
                    Assert.StartsWith(
                        (first + i).ToString(CultureInfo.InvariantCulture) + " 0 obj",
                        text.Substring(offset, 20),
                        StringComparison.Ordinal
                    );
                }
            }
        }

        private static string Unicode(string hex)
        {
            var letters = new StringBuilder();

            for (int i = 0; i + 3 < hex.Length; i += 4)
            {
                letters.Append((char)Convert.ToInt32(hex.Substring(i, 4), 16));
            }

            return letters.ToString();
        }
    }
}
