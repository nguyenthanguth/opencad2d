using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words of two lines ("23@150\X&lt;&gt;") of linear and aligned dimensions, compared with the pictures AutoCAD 2021 wrote in
    /// accoreconsole: Arial, DIMTXT 100, DIMASZ 50, DIMGAP 30, DIMEXE 40, DIMEXO 20, no decimals. A dimension of 3400 has
    /// its line 500 from its points (one of 200 too, so its words do not fit). A picture is written as its lines and words,
    /// along the dimension and across it from the first point.
    /// </summary>
    public class DimensionTwoLineWordsAcadTests
    {
        private const string Two = "23@150\\X<>";

        private static CadCommandSession Metric(int tad, int tmove, Action<DxfDimStyleTableRecord> set)
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 100.0;
            style.Dimasz = 50.0;
            style.Dimgap = 30.0;
            style.Dimexe = 40.0;
            style.Dimexo = 20.0;
            style.Dimdec = 0;
            style.Dimtad = tad;
            style.Dimtmove = (short)tmove;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = false;
            style.Dimtix = false;
            style.Dimatfit = 3;
            style.Dimtxsty = document.Database.TextStyleTable["Standard"];
            set?.Invoke(style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        /// <summary>
        /// Makes the dimension with DIMALIGNED, its second point <paramref name="length"/> from the first at
        /// <paramref name="degrees"/>, and moves its words with DIMTEDIT where <paramref name="moved"/> gives a point (along,
        /// across), as the grip of the words and Properties do.
        /// </summary>
        private static string Picture(
            CadCommandSession session,
            double degrees,
            double length,
            double across,
            GeoPoint2? moved,
            double? turned,
            string words
        )
        {
            double angle = degrees * Math.PI / 180.0;
            var u = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            var v = new GeoVector2(-u.Y, u.X);
            GeoPoint2 At(double along, double off) => new GeoPoint2(0.0, 0.0) + u * along + v * off;

            var inputs = new List<object> { "DIMALIGNED", At(0, 0), At(length, 0), "T", words };

            if (turned.HasValue)
            {
                inputs.Add("A");
                inputs.Add(turned.Value.ToString(CultureInfo.InvariantCulture));
            }

            inputs.Add(At(length / 2.0, across));
            Run(session, inputs.ToArray());
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

            if (moved.HasValue)
            {
                Run(session, "DIMTEDIT", new[] { dimension.Handle }, At(moved.Value.X, moved.Value.Y));
            }

            GeoPoint2 Local(double x, double y) => new GeoPoint2(x * u.X + y * u.Y, x * v.X + y * v.Y);
            var parts = new List<string>();

            foreach (DxfEntity entity in dimension.DimBlock.Where(e => !e.IsErased))
            {
                if (entity is DxfLine line)
                {
                    GeoPoint2 a = Local(line.StartPoint.X, line.StartPoint.Y);
                    GeoPoint2 b = Local(line.EndPoint.X, line.EndPoint.Y);
                    parts.Add(Invariant($"L({a.X},{a.Y} {b.X},{b.Y})"));
                }
                else if (entity is DxfMText text)
                {
                    GeoPoint2 at = Local(text.Location.X, text.Location.Y);
                    string contents = text.Contents.Replace("\\A1;", string.Empty);
                    parts.Add(Invariant($"T({at.X},{at.Y} r{text.Rotation} {contents})"));
                }
            }

            return string.Join(" ", parts);
        }

        private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

        private static readonly Regex Part = new Regex(
            @"L\((?<x1>[^, ]+),(?<y1>[^ ]+) (?<x2>[^,]+),(?<y2>[^)]+)\)|T\((?<x>[^,]+),(?<y>[^ ]+) r(?<r>[^ ]+) (?<t>[^)]*)\)"
        );

        /// <summary>Each line and each word of the expected picture is in the drawn one, within 0.15, and nothing else is.</summary>
        private static void Same(string expected, string drawn)
        {
            double N(Match m, string name) => double.Parse(m.Groups[name].Value, CultureInfo.InvariantCulture);
            bool Near(double a, double b) => Math.Abs(a - b) <= 0.15;

            bool Matches(Match e, Match d)
            {
                if (e.Groups["x1"].Success != d.Groups["x1"].Success)
                {
                    return false;
                }

                if (!e.Groups["x1"].Success)
                {
                    return Near(N(e, "x"), N(d, "x"))
                        && Near(N(e, "y"), N(d, "y"))
                        && Near(N(e, "r"), N(d, "r"))
                        && e.Groups["t"].Value == d.Groups["t"].Value;
                }

                bool Ends(string first, string second) =>
                    Near(N(e, "x1"), N(d, "x" + first))
                    && Near(N(e, "y1"), N(d, "y" + first))
                    && Near(N(e, "x2"), N(d, "x" + second))
                    && Near(N(e, "y2"), N(d, "y" + second));

                return Ends("1", "2") || Ends("2", "1");
            }

            List<Match> wanted = Part.Matches(expected).Cast<Match>().ToList();
            List<Match> found = Part.Matches(drawn).Cast<Match>().ToList();
            bool same = wanted.Count == found.Count;

            foreach (Match e in wanted)
            {
                Match d = found.Find(f => Matches(e, f));
                same &= d != null && found.Remove(d);
            }

            Assert.True(same, "AutoCAD draws " + expected + "; drawn " + drawn);
        }

        // Words put somewhere, or at home: tad, tmove, the direction of the dimension, the point DIMTEDIT puts the words at.
        [Theory]
        // At home, one line each side of the dimension line, which DIMTAD 0 breaks and 1 leaves whole.
        [InlineData(
            0,
            0,
            0.0,
            null,
            null,
            "L(0,20 0,540) L(1410.2,500 50,500) L(1989.8,500 3350,500) L(3400,20 3400,540) T(1700,418.9 r0 3400) T(1700,595.6 r0 23@150)"
        )]
        [InlineData(
            1,
            0,
            0.0,
            null,
            null,
            "L(0,20 0,540) L(3350,500 50,500) L(3400,20 3400,540) T(1700,418.9 r0 3400) T(1700,595.6 r0 23@150)"
        )]
        // Put above the line: under DIMTMOVE 0 the line comes to the point, the words one each side of it.
        [InlineData(
            1,
            0,
            0.0,
            1700.0,
            900.0,
            "L(0,20 0,940) L(3350,900 50,900) L(3400,20 3400,940) T(1700,818.9 r0 3400) T(1700,995.6 r0 23@150)"
        )]
        [InlineData(
            1,
            0,
            90.0,
            1700.0,
            900.0,
            "L(0,20 0,940) L(3350,900 50,900) L(3400,20 3400,940) T(1700,818.9 r1.6 3400) T(1700,995.6 r1.6 23@150)"
        )]
        [InlineData(
            4,
            0,
            30.0,
            1700.0,
            900.0,
            "L(0,20 0,940) L(3350,900 50,900) L(3400,20 3400,940) T(1700,818.9 r0.5 3400) T(1700,995.6 r0.5 23@150)"
        )]
        // Past the second extension line: the line runs on under them.
        [InlineData(
            1,
            0,
            0.0,
            4200.0,
            500.0,
            "L(0,20 0,540) L(3350,500 50,500) L(3400,20 3400,540) L(3400,500 4489.8,500) T(4200,418.9 r0 3400) T(4200,595.6 r0 23@150)"
        )]
        // DIMTMOVE 1: a leader, each line starting at its end; 2: the words stand free.
        [InlineData(
            1,
            1,
            0.0,
            1700.0,
            900.0,
            "L(0,20 0,540) L(1670,900 1700,500) L(1670,900 2249.5,900) L(3350,500 50,500) L(3400,20 3400,540) T(1849.1,818.9 r0 3400) T(1959.8,995.6 r0 23@150)"
        )]
        [InlineData(
            1,
            2,
            0.0,
            1700.0,
            900.0,
            "L(0,20 0,540) L(3350,500 50,500) L(3400,20 3400,540) T(1700,818.9 r0 3400) T(1700,995.6 r0 23@150)"
        )]
        [InlineData(
            1,
            2,
            0.0,
            1700.0,
            500.0,
            "L(0,20 0,540) L(1410.2,500 50,500) L(1989.8,500 3350,500) L(3400,20 3400,540) T(1700,418.9 r0 3400) T(1700,595.6 r0 23@150)"
        )]
        public void TwoLinesStandEachSideOfThePointOfTheWords(
            int tad,
            int tmove,
            double degrees,
            double? along,
            double? across,
            string expected
        )
        {
            CadCommandSession session = Metric(tad, tmove, null);
            GeoPoint2? moved = along.HasValue ? new GeoPoint2(along.Value, across.Value) : (GeoPoint2?)null;

            Same(expected, Picture(session, degrees, 3400.0, 500.0, moved, null, Two));
        }

        // Words that do not fit between the extension lines of 200: tmove, across, the picture.
        [Theory]
        [InlineData(
            0,
            0,
            500.0,
            "L(0,20 0,540) L(150,500 50,500) L(200,20 200,540) L(200,500 250,500) T(539.8,418.9 r0 200) T(539.8,595.6 r0 23@150)"
        )]
        // A leader's knee and the words stand out by the height of the two lines, above the points or below them.
        [InlineData(
            0,
            1,
            500.0,
            "L(0,20 0,540) L(100,500 169.5,731.7) L(150,500 50,500) L(169.5,731.7 229.5,731.7) L(200,20 200,540) T(370.7,650.6 r0 200) T(519.3,827.3 r0 23@150)"
        )]
        [InlineData(
            1,
            1,
            -500.0,
            "L(0,-20 0,-540) L(100,-500 257.5,-1025) L(150,-500 50,-500) L(200,-20 200,-540) L(257.5,-1025 837,-1025) T(398.7,-1106.1 r0 200) T(547.3,-929.4 r0 23@150)"
        )]
        [InlineData(
            1,
            2,
            500.0,
            "L(0,20 0,540) L(150,500 50,500) L(200,20 200,540) T(100,650.6 r0 200) T(100,827.3 r0 23@150)"
        )]
        public void TwoLinesThatDoNotFitGoOutByTheirWholeHeight(int tad, int tmove, double across, string expected)
        {
            CadCommandSession session = Metric(tad, tmove, null);

            Same(expected, Picture(session, 0.0, 200.0, across, null, null, Two));
        }

        [Theory]
        // Level words on an upright line break it by the height of the two lines.
        [InlineData(
            1,
            null,
            "L(0,20 0,540) L(1523.3,500 50,500) L(1876.7,500 3350,500) L(3400,20 3400,540) T(1618.9,500 r0 3400) T(1795.6,500 r0 23@150)"
        )]
        // DIMTAD 2 and 3 leave the line whole under them, at home and where DIMTEDIT puts them.
        [InlineData(
            2,
            900.0,
            "L(0,20 0,940) L(3350,900 50,900) L(3400,20 3400,940) T(1618.9,900 r0 3400) T(1795.6,900 r0 23@150)"
        )]
        public void LevelTwoLinesOfAnUprightDimensionStandOnItsLine(int tad, double? across, string expected)
        {
            CadCommandSession session = Metric(tad, 0, s => s.Dimtih = s.Dimtoh = true);
            GeoPoint2? moved = across.HasValue ? new GeoPoint2(1700.0, across.Value) : (GeoPoint2?)null;

            Same(expected, Picture(session, 90.0, 3400.0, 500.0, moved, null, Two));
        }

        [Fact]
        public void ABoxGoesRoundBothLinesAsTheyStand() =>
            Same(
                "L(0,20 0,540) L(1410.2,337.8 1410.2,691.2) L(1410.2,337.8 1989.8,337.8) L(1410.2,691.2 1989.8,691.2) "
                    + "L(1989.8,337.8 1989.8,691.2) L(3350,500 50,500) L(3400,20 3400,540) T(1700,418.9 r0 3400) T(1700,595.6 r0 23@150)",
                Picture(Metric(1, 0, s => s.Dimgap = -30.0), 0.0, 3400.0, 500.0, null, null, Two)
            );

        [Fact]
        public void WordsTurnedToAnAngleAreOneTextOfTwoLines() =>
            Same(
                "L(0,20 0,540) L(1369.3,500 50,500) L(2030.7,500 3350,500) L(3400,20 3400,540) T(1700,500 r0.5 23@150\\P3400)",
                Picture(Metric(1, 0, null), 0.0, 3400.0, 500.0, null, 30.0, Two)
            );

        // AutoCAD 2021 writes the alignment code of DIMTOLJ before each of the two lines, so the tolerance of the line that
        // holds the measurement is stacked about its middle whichever side of \X it stands.
        [Theory]
        [InlineData("23@150\\X<>", "\\A1;23@150", "\\A1;3400\\S+5.0000^-2.0000;")]
        [InlineData("<>\\Xbelow", "\\A1;3400\\S+5.0000^-2.0000;", "\\A1;below")]
        public void EachOfTheTwoLinesOfATolerancedDimensionHasTheAlignmentCode(string typed, string above, string below)
        {
            CadCommandSession session = Metric(1, 0, s =>
            {
                s.Dimtol = true;
                s.Dimtp = 5.0;
                s.Dimtm = 2.0;
            });
            Run(
                session,
                "DIMALIGNED",
                new GeoPoint2(0, 0),
                new GeoPoint2(3400, 0),
                "T",
                typed,
                new GeoPoint2(1700, 500)
            );
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

            Assert.Equal(
                new[] { above, below },
                dimension.DimBlock.OfType<DxfMText>().OrderByDescending(t => t.Location.Y).Select(t => t.Contents)
            );
        }

        // The words are parted at the first \X whatever stands before it, and a second is printed as typed (AutoCAD 2021).
        [Theory]
        [InlineData("<>\\Xb\\Xc", "\\A1;3400", "\\A1;b\\Xc")]
        [InlineData("a\\\\Xb", "\\A1;a\\", "\\A1;b")]
        public void TheFirstBackslashXAloneParts(string typed, string above, string below)
        {
            CadCommandSession session = Metric(1, 0, null);
            Run(
                session,
                "DIMALIGNED",
                new GeoPoint2(0, 0),
                new GeoPoint2(3400, 0),
                "T",
                typed,
                new GeoPoint2(1700, 500)
            );
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

            Assert.Equal(
                new[] { above, below },
                dimension.DimBlock.OfType<DxfMText>().OrderByDescending(t => t.Location.Y).Select(t => t.Contents)
            );
        }

        // \X is a code of dimension words alone: an MTEXT prints it on the one line.
        [Fact]
        public void AnMTextPrintsBackslashXAsTyped()
        {
            CadCommandSession session = Metric(1, 0, null);
            var mtext = new DxfMText { TextHeight = 100.0, Contents = "A\\XB" };
            session.Document.Database.ModelSpace.AppendEntity(mtext);

            Run(session, "EXPLODE", new[] { mtext.Handle }, "");

            DxfDBText text = Assert.Single(session.Document.ModelSpace.Block.OfType<DxfDBText>());
            Assert.Equal("A\\XB", text.TextString);
        }

        // AutoCAD 2021 parts the words of an ordinate and of a jogged radius at \X too: the code is never printed.
        [Fact]
        public void TheWordsOfAnOrdinateAndOfAJoggedRadiusArePartedAtBackslashX()
        {
            CadCommandSession session = Metric(0, 0, null);
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 500.0);
            session.Document.Database.ModelSpace.AppendEntity(circle);

            Run(session, "DIMORDINATE", new GeoPoint2(1000, 1000), "T", "<>\\Xa\\Xb", new GeoPoint2(1000, 1500));
            Run(
                session,
                "DIMJOGGED",
                new[] { circle.Handle },
                new GeoPoint2(0, -1000),
                "T",
                "<>\\Xa\\Xb",
                new GeoPoint2(300, 0),
                new GeoPoint2(200, 0)
            );

            foreach (DxfDimension dimension in session.Document.ModelSpace.Block.OfType<DxfDimension>())
            {
                CadCommands.Redraw(dimension);
                // Measured in accoreconsole (2026-12-26): the ordinate has two texts, "1000" over the leader and "a\\Xb"
                // under it, the jogged radius one, "R500\\Pa\\Xb".
                string[] words = dimension.DimBlock.OfType<DxfMText>().Select(m => m.Contents).ToArray();

                if (dimension is DxfOrdinateDimension)
                {
                    Assert.Equal(2, words.Length);
                    Assert.EndsWith("a\\Xb", words[1], StringComparison.Ordinal);
                    Assert.DoesNotContain("\\P", words[0]);
                }
                else
                {
                    Assert.Contains("\\Pa\\Xb", Assert.Single(words));
                }

                Assert.DoesNotContain("\\Xa", string.Concat(words));
            }

            Assert.Equal(2, session.Document.ModelSpace.Block.OfType<DxfDimension>().Count());
        }

        // Group 11 of words at home is the point between the two lines, as AutoCAD 2021 writes it: what the grip of the words
        // and a redraw of words put somewhere go by.
        [Theory]
        [InlineData(1, 0, 0, 3400.0, 1700.0, 500.0)]
        [InlineData(0, 0, 0, 3400.0, 1700.0, 500.0)]
        [InlineData(1, 2, 0, 200.0, 100.0, 731.7)]
        [InlineData(1, 0, 3, 3400.0, 0.0, 829.8)]
        public void TheWordsOfTwoLinesAreRecordedByThePointBetweenThem(
            int tad,
            int tmove,
            int just,
            double length,
            double x,
            double y
        )
        {
            CadCommandSession session = Metric(tad, tmove, s => s.Dimjust = (short)just);
            Picture(session, 0.0, length, 500.0, null, null, Two);
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

            Assert.True(dimension.UsingDefaultTextPosition);
            Assert.InRange(dimension.TextPosition.X, x - 0.15, x + 0.15);
            Assert.InRange(dimension.TextPosition.Y, y - 0.15, y + 0.15);
        }

        [Fact]
        public void TwoLinesOverAnExtensionLineStandEachSideOfIt() =>
            Same(
                "L(0,20 0,540) L(3350,500 50,500) L(3400,20 3400,540) T(-95.6,829.8 r1.6 23@150) T(81.1,829.8 r1.6 3400)",
                Picture(Metric(0, 0, s => s.Dimjust = 3), 0.0, 3400.0, 500.0, null, null, Two)
            );
    }
}
