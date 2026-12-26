using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An angle constraint edited to 30 where one of its two lines is held by a fix constraint. The expected values are those of
    /// AutoCAD 2021's accoreconsole: DCANGULAR on lines from (0, 0) to (100, 0) and from (70, 70) to (0, 0), GCFIX, then
    /// -PARAMETERS Edit ang1 30.
    /// </summary>
    public sealed class AngleConstraintFixedTests
    {
        [Theory]
        // What GCFIX is answered with, then the first line's and the second line's ends after the edit.
        [InlineData("O", 35, 35, 0, 0, 96.5926, 25.8819, 70, 70, 0, 0)]
        [InlineData("O", 50, 0, 0, 0, 100, 0, 85.7321, 49.4975, 0, 0)]
        [InlineData(null, 69, 69, 0, 0, 100, 0, 70, 70, -15.7321, 20.5025)]
        [InlineData(null, 100, 0, 0, 0, 100, 0, 85.7321, 49.4975, 0, 0)]
        public void TheLineThatIsNotHeld_Turns(
            string option,
            double x,
            double y,
            double a,
            double b,
            double c,
            double d,
            double e,
            double f,
            double g,
            double h
        )
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "70,70", "0,0", Enter);
            Run(session, "DCANGULAR", P(50, 0), P(35, 35), P(90, 20), Enter);

            if (option == null)
            {
                Run(session, "GCFIX", P(x, y));
            }
            else
            {
                Run(session, "GCFIX", option, P(x, y));
            }

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            double[] expected = { a, b, c, d, e, f, g, h };
            double[] found = lines
                .SelectMany(l => new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y })
                .ToArray();

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(
                    System.Math.Abs(expected[i] - found[i]) <= 0.001,
                    "found " + string.Join(" ", found.Select(v => v.ToString("0.####")))
                );
            }
        }

        // The held line is the second; the first turns about its own start and keeps its length, wherever the two would cross:
        // here they cross 3 000 to the left of the first line.
        [Theory]
        [InlineData("617,23", "689,50", "0,12", "85,50", 647, 43, "10", 617, 23, 691.5834, 41.7167)]
        [InlineData("10,0", "100,0", "20,20", "70,70", 90, 20, "30", 10, 0, 96.9333, 23.2937)]
        [InlineData("100,0", "10,0", "20,20", "70,70", 90, 20, "30", 100, 0, 13.0667, -23.2937)]
        public void TheFirstLine_TurnsAboutItsStart(
            string from1,
            string to1,
            string from2,
            string to2,
            double atX,
            double atY,
            string angle,
            double a,
            double b,
            double c,
            double d
        )
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", from1, to1, Enter);
            Run(session, "LINE", from2, to2, Enter);
            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            Run(session, "DCANGULAR", At(lines[0]), At(lines[1]), P(atX, atY), Enter);
            Run(session, "GCFIX", "O", At(lines[1]));
            double[] held = Ends(lines[1]);

            Run(session, "-PARAMETERS", "E", "ang1", angle);

            Same(new[] { a, b, c, d }, Ends(All<DxfLine>(session.Document.ModelSpace)[0]));
            Same(held, Ends(All<DxfLine>(session.Document.ModelSpace)[1]));
        }

        // A segment of a polyline, first or second, is turned or held as a line is.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ASegmentOfAPolyline_CountsAsALine(bool heldIsThePolyline)
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;

            if (heldIsThePolyline)
            {
                Run(session, "LINE", "0,0", "100,0", Enter);
                Run(session, "PLINE", "0,0", "70,70", "100,70", Enter);
            }
            else
            {
                Run(session, "PLINE", "0,0", "100,0", "130,-40", Enter);
                Run(session, "LINE", "70,70", "0,0", Enter);
            }

            Run(session, "DCANGULAR", P(37, 0), P(44.1, 44.1), P(90, 20), Enter);
            Run(session, "GCFIX", "O", P(44.1, 44.1));

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            if (heldIsThePolyline)
            {
                Same(new[] { 0, 0, 96.5926, 25.8819 }, Ends(All<DxfLine>(session.Document.ModelSpace).Single()));
            }
            else
            {
                DxfPolyline polyline = All<DxfPolyline>(session.Document.ModelSpace).Single();
                GeoPoint2[] at = Enumerable.Range(0, 3).Select(polyline.GetPoint2dAt).ToArray();
                Same(new[] { 0, 0, 96.5926, 25.8819, 130, -40 }, at.SelectMany(v => new[] { v.X, v.Y }).ToArray());
            }
        }

        // Fix points at both ends hold the second line as a fix of the object does.
        [Fact]
        public void BothEndsHeld_TheFirstLineTurns()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "100,0", Enter);
            Run(session, "LINE", "70,70", "0,0", Enter);
            Run(session, "DCANGULAR", P(37, 0), P(44.1, 44.1), P(90, 20), Enter);
            Run(session, "GCFIX", P(68, 68));
            Run(session, "GCFIX", P(2, 2));

            Run(session, "-PARAMETERS", "E", "ang1", "30");

            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            Same(new[] { 0, 0, 96.5926, 25.8819 }, Ends(lines[0]));
            Same(new double[] { 70, 70, 0, 0 }, Ends(lines[1]));
        }

        private static GeoPoint2 At(DxfLine line) =>
            P(
                line.StartPoint.X + 0.37 * (line.EndPoint.X - line.StartPoint.X),
                line.StartPoint.Y + 0.37 * (line.EndPoint.Y - line.StartPoint.Y)
            );

        private static double[] Ends(DxfLine line) =>
            new[] { line.StartPoint.X, line.StartPoint.Y, line.EndPoint.X, line.EndPoint.Y };

        private static void Same(double[] expected, double[] found) =>
            Assert.True(
                expected.Length == found.Length
                    && expected.Zip(found, (e, f) => System.Math.Abs(e - f)).All(d => d <= 0.001),
                "found " + string.Join(" ", found.Select(v => v.ToString("0.####")))
            );
    }
}
