using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Associative dimensions through BREAK and TRIM of a lightweight polyline, and TRIM of a line, as AutoCAD 2021's
    /// accoreconsole answered (C64): a point cut away goes to the cut, a point that stays is tied to the piece that holds it.
    /// </summary>
    public sealed class CutPolylineTiesC64Tests
    {
        // The polyline (0,0) (40,0) (40,30) (80,30) with a dimension tied to the ends of each of its three segments.
        private static CadCommandSession Drawn(out CadDocument document, out DxfPolyline path)
        {
            document = Blank();
            Run(Session(document), "DIMASSOC", "2");
            path = new DxfPolyline();
            int at = 0;

            foreach (GeoPoint2 point in new[] { P(0, 0), P(40, 0), P(40, 30), P(80, 30) })
            {
                path.AddVertexAt(at++, point, 0.0, 0.0, 0.0);
            }

            document.Database.ModelSpace.AppendEntity(path);
            CadCommandSession session = Session(document);
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(0 0) \"_END\" '(40 0) '(20 -10))");
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(40 0) \"_END\" '(40 30) '(55 15))");
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(40 30) \"_END\" '(80 30) '(60 45))");
            return session;
        }

        private static string Points(CadDocument document) =>
            string.Join(
                " ",
                All<DxfDimension>(document.ModelSpace)
                    .Cast<DxfRotatedDimension>()
                    .Select(d => At(d.XLine1Point) + "/" + At(d.XLine2Point))
            );

        private static string At(GeoPoint3 p) =>
            System.FormattableString.Invariant($"{System.Math.Round(p.X, 4)},{System.Math.Round(p.Y, 4)}");

        [Theory]
        // The corner (40,0) cut away from the middle: its points go to the first cut point.
        [InlineData("BREAK", 20, 0, 40, 15, "0,0/20,0 20,0/40,30 40,30/80,30")]
        // Two corners cut away: both go to the first cut point.
        [InlineData("BREAK", 20, 0, 60, 30, "0,0/20,0 20,0/20,0 20,0/80,30")]
        // The end cut away.
        [InlineData("BREAK", 40, 15, 80, 30, "0,0/40,0 40,0/40,15 40,15/40,15")]
        // The first segment cut away: AutoCAD keeps a tie's segment number where its point went with the cut.
        [InlineData("BREAK", 0, 0, 40, 0, "40,0/40,30 40,30/40,30 40,30/80,30")]
        public void BreakOfAPolylineMovesTheTiesAsAutoCad(
            string command,
            double x1,
            double y1,
            double x2,
            double y2,
            string expected
        )
        {
            CadCommandSession session = Drawn(out CadDocument document, out DxfPolyline path);

            Run(session, command, new[] { path.Handle }, "_F", P(x1, y1), P(x2, y2));

            Assert.Equal(expected, Points(document));
        }

        [Fact]
        public void TrimOfAPolylinesStartMovesItsTieToTheCut()
        {
            CadCommandSession session = Drawn(out CadDocument document, out DxfPolyline path);
            Run(session, "(setvar \"TRIMEXTENDMODE\" 0)", "(command \"_.LINE\" '(20 -5) '(20 5) \"\")");
            Run(session, "(command \"_.TRIM\" (entlast) \"\" (list (handent \"" + path.Handle + "\") '(5 0)) \"\")");

            Assert.Equal("20,0/40,0 40,0/40,30 40,30/80,30", Points(document));
        }

        [Fact]
        public void TrimOfTheMiddleOfALineTiesItsFarEndToTheSecondPiece()
        {
            CadDocument document = Blank();
            Run(Session(document), "DIMASSOC", "2");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var left = new DxfLine(new GeoPoint3(30, -5, 0), new GeoPoint3(30, 5, 0));
            var right = new DxfLine(new GeoPoint3(70, -5, 0), new GeoPoint3(70, 5, 0));
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(left);
            document.Database.ModelSpace.AppendEntity(right);
            CadCommandSession session = Session(document);
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(0 0) \"_END\" '(100 0) '(50 -15))");

            Run(session, "TRIMEXTENDMODE", "0", "TRIM", new[] { left.Handle, right.Handle }, Enter, P(50, 0), Enter);

            Assert.Equal("0,0/100,0", Points(document));
            DxfLine second = All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.X == 70 && l.EndPoint.X == 100);
            Run(session, "MOVE", new[] { second.Handle }, Enter, P(0, 0), P(0, 10));
            Assert.Equal("0,0/100,10", Points(document));
        }

        [Fact]
        public void AnAlignedDimensionWhosePointsAreBothCutAwayComesToTheCut()
        {
            CadDocument document = Blank();
            Run(Session(document), "DIMASSOC", "2");
            CadCommandSession session = Session(document);
            Run(session, "(command \"_.PLINE\" '(0 0) '(40 0) '(80 0) \"\")", "(setq p (entlast))");
            Run(session, "(command \"_.DIMALIGNED\" \"_END\" '(40 0) \"_END\" '(80 0) '(60 -10))");

            Run(session, "(command \"_.BREAK\" (list p '(20 0)) \"_F\" '(20 0) '(80 0))");

            DxfAlignedDimension aligned = All<DxfAlignedDimension>(document.ModelSpace).Single();
            Assert.Equal(
                "20,0 20,0 20,0",
                At(aligned.XLine1Point) + " " + At(aligned.XLine2Point) + " " + At(aligned.DimLinePoint)
            );
        }

        [Theory]
        // Broken inside the first segment: the middles of the segments on the second piece are let go.
        [InlineData(10, 20, 0, "5,0/40,15 60,30/80,45")]
        // Broken from the start: the middles that stay are found on their segments, which have new numbers.
        [InlineData(0, 40, 15, "40,22.5/60,30 60,30/80,45")]
        public void BreakKeepsTiesOfSegmentMiddlesAsAutoCad(double from, double x, double y, string expected)
        {
            CadDocument document = Blank();
            Run(Session(document), "DIMASSOC", "2");
            CadCommandSession session = Session(document);
            Run(
                session,
                "(command \"_.PLINE\" '(0 0) '(40 0) '(40 30) '(80 30) '(80 60) '(120 60) \"\")",
                "(setq p (entlast))"
            );
            Run(session, "(command \"_.DIMALIGNED\" \"_MID\" '(20 0) \"_MID\" '(40 15) '(10 40))");
            Run(session, "(command \"_.DIMALIGNED\" \"_MID\" '(60 30) \"_MID\" '(80 45) '(50 70))");
            string second = "'(" + x + " " + y + ")";

            Run(session, "(command \"_.BREAK\" (list p '(5 0)) \"_F\" '(" + from + " 0) " + second + ")");

            Assert.Equal(
                expected,
                string.Join(
                    " ",
                    All<DxfAlignedDimension>(document.ModelSpace)
                        .Select(d => At(d.XLine1Point) + "/" + At(d.XLine2Point))
                )
            );
        }
    }
}
