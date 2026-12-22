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
using static OpenCAD2D.UnitTest.Par2DashPlacementTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the dots of a linetype that starts with a dot fall (DOT, a dot every 6.35; and patterns of the test's own), as
    /// AutoCAD 2021 plots them (accoreconsole, DWG To PDF, 1:1): at both ends of a line, the others where the pattern centred
    /// on the line puts them.
    /// </summary>
    public class Lt1DotPlacementTests
    {
        private const string Own = "*LATEDOT\nA,0,-5,0,-1\n*DOTDASH\nA,0,-3,6,-3\n";

        // The drawn stretches of an entity along the x axis as the vector writers get them: a dot is a stretch of no length.
        private static List<(double From, double To)> Drawn(DxfEntity entity, string linetype)
        {
            CadDocument document = Document(1.0, linetype);

            foreach (CadLinetypeDefinition own in CadLinetypeFile.Parse(Own))
            {
                CadLinetypes.Add(document.Database, own);
            }

            entity.Linetype = linetype;
            document.Database.ModelSpace.AppendEntity(entity);
            return RunsOf(CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty));
        }

        private static List<(double From, double To)> RunsOf(CadVectorPicture picture, double y = 0.0)
        {
            var runs = new List<(double From, double To)>();

            foreach (CadVectorStroke stroke in picture.Items.OfType<CadVectorStroke>())
            {
                double before = 0.0;

                for (int i = 2; i + 1 < stroke.Xy.Length; i += 2)
                {
                    double x0 = stroke.Xy[i - 2];
                    double y0 = stroke.Xy[i - 1];

                    if (Math.Abs(y0 - y) > 0.01)
                    {
                        continue;
                    }

                    double length = Math.Sqrt(Math.Pow(stroke.Xy[i] - x0, 2) + Math.Pow(stroke.Xy[i + 1] - y0, 2));
                    double[] dashes = stroke.Dashes;
                    double ux = length > 0.0 ? (stroke.Xy[i] - x0) / length : 0.0;

                    if (dashes == null)
                    {
                        runs.Add((x0, x0 + ux * length));
                    }
                    else
                    {
                        double at = -stroke.DashPhase - before;

                        for (int k = 0; at <= length + 1E-6; k++)
                        {
                            double next = at + dashes[k % dashes.Length];

                            if (k % 2 == 0 && next >= -1E-6)
                            {
                                double a = Math.Max(at, 0.0);
                                runs.Add((x0 + ux * a, x0 + ux * Math.Max(a, Math.Min(next, length))));
                            }

                            at = next;
                        }
                    }

                    before += length;
                }
            }

            // A dot at an end is a stretch a little over nothing long; what touches is one.
            var merged = new List<(double From, double To)>();

            foreach ((double from, double to) in runs.OrderBy(r => r.From).ThenBy(r => r.To))
            {
                if (merged.Count > 0 && from <= merged[merged.Count - 1].To + 0.05)
                {
                    (double start, double end) = merged[merged.Count - 1];
                    merged[merged.Count - 1] = (start, Math.Max(end, to));
                }
                else
                {
                    merged.Add((from, to));
                }
            }

            return merged;
        }

        private static void AssertDrawn(string expected, List<(double From, double To)> actual)
        {
            double[][] want = expected
                .Split(' ')
                .Select(r => r.Split('-').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray())
                .ToArray();
            string got = string.Join(
                " ",
                actual.Select(r =>
                    r.From.ToString("0.00", CultureInfo.InvariantCulture)
                    + (r.To - r.From > 0.05 ? "-" + r.To.ToString("0.00", CultureInfo.InvariantCulture) : "")
                )
            );
            bool same =
                want.Length == actual.Count
                && want.Zip(actual, (w, a) =>
                        Math.Abs(w[0] - a.From) <= 0.07 && Math.Abs(w[w.Length - 1] - a.To) <= 0.07
                    )
                    .All(x => x);
            Assert.True(same, "expected " + expected + " but got " + got);
        }

        [Theory]
        [InlineData(3.0, "0 3")]
        [InlineData(6.35, "0 6.35")]
        [InlineData(10.0, "0 10")]
        [InlineData(13.0, "0 6.5 13")]
        [InlineData(50.0, "0 9.12 15.47 21.82 28.17 34.52 40.87 50")]
        public void ADottedLine_HasADotAtEachEnd(double length, string expected) =>
            AssertDrawn(expected, Drawn(Line(0, 0, length, 0), "DOT"));

        [Theory]
        [InlineData(16.0, "0 7 8 13 16")]
        [InlineData(40.0, "0 7 8 13 14 19 20 25 26 31 32 37 40")]
        public void NothingOfThePatternIsDrawnBeforeTheFirstDotsPlace(double length, string expected) =>
            AssertDrawn(expected, Drawn(Line(0, 0, length, 0), "LATEDOT"));

        [Theory]
        [InlineData(10.0, "0-10")]
        [InlineData(13.0, "0 3.5-9.5 13")]
        [InlineData(50.0, "0 4-10 13 16-22 25 28-34 37 40-46 50")]
        public void APatternOfADotAndADash_KeepsItsDashes(double length, string expected) =>
            AssertDrawn(expected, Drawn(Line(0, 0, length, 0), "DOTDASH"));

        [Fact]
        public void APolylineWithPlinegenOnShorterThanThePattern_HasADotAtEachVertex()
        {
            AssertDrawn("0 2 4 5", Drawn(Polyline(false, true, new double[] { 0, 0, 2, 0, 4, 0, 5, 0 }), "DOT"));
        }

        [Fact]
        public void APolylineWithPlinegenOn_HasDotsAtItsTwoEndsAlone()
        {
            // 57 long: 3.1 and on every 6.35, the first and the last moved to 0 and 57.
            AssertDrawn(
                "0 9.45 15.8 22.15 28.5 34.85 41.2 47.55 57",
                Drawn(Polyline(false, true, new double[] { 0, 0, 37, 0, 57, 0 }), "DOT")
            );
        }

        [Fact]
        public void AViewportThatScalesThePattern_PutsItsDotsAtTheEndsToo()
        {
            // At viewport scale 2 with PSLTSCALE 1 the dots are 3.175 apart on the model, 6.35 on the sheet: the 50 line is
            // 100 on the sheet, 0 to 100, with dots at 2.375 and on every 6.35, the first and the last moved to its ends.
            CadDocument document = Document(1.0, "DOT");
            document.Database.Psltscale = true;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            DxfLine line = Line(0, 0, 50, 0);
            line.Linetype = "DOT";
            var viewport = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                s.Append(document.ModelSpace, line);

                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                viewport.SetDatabaseDefaults(s.Database);
                s.Append(layout, viewport);
                viewport.CenterPoint = new GeoPoint3(50, 50, 0);
                viewport.Width = 120;
                viewport.Height = 40;
                viewport.ViewCenter = new GeoPoint2(25, 0);
                viewport.ViewHeight = 20.0;
                viewport.On = true;
            });
            CadVectorPicture picture = CadVectorPicture.Of(document, layout, null, DisplayBox.Empty);
            List<(double From, double To)> runs = RunsOf(picture, 50.0);

            Assert.Equal(16, runs.Count);
            Assert.InRange(runs[0].From, -0.1, 0.1);
            Assert.InRange(runs[1].From, 8.725 - 0.1, 8.725 + 0.1);
            Assert.InRange(runs[15].To, 99.9, 100.1);
        }

        // A dash of a thousandth of a millimetre or less is not a dot: the dashes are those of before, at a small LTSCALE.
        [Theory]
        [InlineData("DASHED", 5E-5, "0-318 635-1270 1588-2223")]
        [InlineData("HIDDEN", 1E-4, "0-318 635-1270 1588-2223")]
        [InlineData("CENTER2", 5E-5, "0-476 635-794 953-1905")]
        public void ARealDashOfAThousandthOrLess_IsNotTakenForADot(string linetype, double scale, string expected)
        {
            CadDocument document = Document(scale, linetype);
            DxfLine line = Line(0, 0, 0.01, 0);
            line.Linetype = linetype;
            document.Database.ModelSpace.AppendEntity(line);
            CadVectorStroke stroke = Assert.Single(
                CadVectorPicture
                    .Of(document, document.ModelSpace, null, DisplayBox.Empty)
                    .Items.OfType<CadVectorStroke>()
            );

            // The first three dashes, in millionths of a millimetre.
            var dashes = new List<string>();
            double at = -stroke.DashPhase;

            for (int k = 0; dashes.Count < 3; k++)
            {
                double next = at + stroke.Dashes[k % stroke.Dashes.Length];

                if (k % 2 == 0 && next > 0.0)
                {
                    dashes.Add(
                        string.Format(CultureInfo.InvariantCulture, "{0:0}-{1:0}", Math.Max(at, 0.0) * 1E6, next * 1E6)
                    );
                }

                at = next;
            }

            Assert.Equal(expected, string.Join(" ", dashes));
        }
    }

    /// <summary>
    /// The plot of a dotted line. It runs alone: <see cref="CadRender"/> sets the process-wide letter measure, which the other
    /// classes expect unset.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Lt1DotPlotTests
    {
        [Fact]
        public void TheDotsOfAPlot_Stay635Apart()
        {
            CadDocument document = Document(1.0, "DOT");
            DxfLine line = Line(0, 0, 200, 0);
            line.Linetype = "DOT";
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(Line(0, 20, 200, 20));
            string path = Path.Combine(Path.GetTempPath(), "lt1-" + Guid.NewGuid().ToString("N") + ".pdf");

            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadRender.WritePdf(path, document, "Model");
                List<List<(double X, double Y)>> paths = PathsOf(File.ReadAllBytes(path));

                // The solid line of 200 gives the scale of the page; the dots are on the other one.
                List<(double X, double Y)> solid = paths.OrderByDescending(p => Width(p)).First();
                double unit = Width(solid) / 200.0;
                double[] dots = paths
                    .Where(p => p != solid && Width(p) < unit)
                    .Select(p => (p.Min(q => q.X) + p.Max(q => q.X)) / 2.0)
                    .OrderBy(x => x)
                    .Select(x => (x - solid.Min(q => q.X)) / unit)
                    .ToArray();

                // r = 200 - 31 x 6.35 = 3.15: 1.575 and on every 6.35, the first moved to 0 and the last to 200.
                Assert.Equal(32, dots.Length);
                Assert.InRange(dots[0], -0.1, 0.1);
                Assert.InRange(dots[30], 1.575 + 30 * 6.35 - 0.1, 1.575 + 30 * 6.35 + 0.1);
                Assert.InRange(dots[31], 199.9, 200.1);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = measure;
                File.Delete(path);
            }
        }

        private static double Width(List<(double X, double Y)> path) => path.Max(q => q.X) - path.Min(q => q.X);

        // The painted paths of a PDF's content: each run of a move and what follows it.
        private static List<List<(double X, double Y)>> PathsOf(byte[] pdf)
        {
            string text = Encoding.GetEncoding("ISO-8859-1").GetString(pdf);
            var paths = new List<List<(double X, double Y)>>();

            foreach (Match stream in Regex.Matches(text, "stream\r?\n(.*?)endstream", RegexOptions.Singleline))
            {
                byte[] packed = Encoding.GetEncoding("ISO-8859-1").GetBytes(stream.Groups[1].Value);
                string body;

                try
                {
                    using (var input = new MemoryStream(packed, 2, packed.Length - 2))
                    using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
                    using (var reader = new StreamReader(inflate, Encoding.GetEncoding("ISO-8859-1")))
                    {
                        body = reader.ReadToEnd();
                    }
                }
                catch (InvalidDataException)
                {
                    body = stream.Groups[1].Value;
                }

                var numbers = new List<double>();
                List<(double X, double Y)> current = null;

                foreach (string token in body.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                    {
                        numbers.Add(number);
                        continue;
                    }

                    if (token == "m" && numbers.Count >= 2)
                    {
                        current = new List<(double X, double Y)>();
                        paths.Add(current);
                    }

                    if ((token == "m" || token == "l" || token == "c") && current != null && numbers.Count >= 2)
                    {
                        current.Add((numbers[numbers.Count - 2], numbers[numbers.Count - 1]));
                    }
                    else if (token == "re" || token == "W")
                    {
                        current = null;
                    }

                    numbers.Clear();
                }
            }

            return paths;
        }
    }
}
