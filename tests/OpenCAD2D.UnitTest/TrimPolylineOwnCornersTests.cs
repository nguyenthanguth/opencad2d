using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.TrimSelfCrossingAndFilletCoplanarTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRIM of a polyline that is one of its own cutting edges and does not cross itself, as AutoCAD 2021 does it
    /// (accoreconsole, a rectangle (0, 0)-(100, 60) and a line at X 50): the corners of the polyline bound the piece that goes
    /// as the lines that cut it do, so a pick on the right side takes that side between its corners and no more.
    /// </summary>
    public sealed class TrimPolylineOwnCornersTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>The polylines left, each as its vertices written "x,y x,y ...", in text order.</summary>
        private static List<string> Left(CadDocument document) =>
            All<DxfPolyline>(document.ModelSpace)
                .Select(p =>
                    string.Join(
                        " ",
                        Enumerable
                            .Range(0, p.NumberOfVertices)
                            .Select(i => Number(p.GetPoint2dAt(i).X) + "," + Number(p.GetPoint2dAt(i).Y))
                    )
                )
                .OrderBy(s => s, System.StringComparer.Ordinal)
                .ToList();

        /// <summary>The heavy polylines left, each as its vertices written "x,y x,y ...", in text order.</summary>
        private static List<string> LeftHeavy(CadDocument document) =>
            All<DxfPolyline2d>(document.ModelSpace)
                .Select(p => string.Join(" ", p.Select(v => Number(v.Position.X) + "," + Number(v.Position.Y))))
                .OrderBy(s => s, System.StringComparer.Ordinal)
                .ToList();

        /// <summary>A heavy polyline of the points given as x, y in turn.</summary>
        private static DxfPolyline2d Heavy(bool closed, params double[] xy) =>
            new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                Enumerable.Range(0, xy.Length / 2).Select(i => new GeoPoint3(xy[2 * i], xy[2 * i + 1], 0.0)),
                0.0,
                closed,
                0.0,
                0.0,
                null
            );

        private static CadDocument RectangleAndLine() =>
            Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 100, 60, 0, 0, 60, 0), Line(50, -10, 50, 70));

        [Fact]
        public void TrimQuick_OnTheSideOfARectangleThatALineCutsOnOtherSides_TakesThatSideBetweenItsCorners()
        {
            // AutoCAD 2021 (v1, v2): pick (100, 40) on the right side, which the line at X 50 does not meet: (100, 60) (0, 60)
            // (0, 0) (100, 0) is left, open.
            CadDocument document = RectangleAndLine();

            Start(document, "TRIM", P(100, 40), Enter);

            Assert.Equal(new[] { "100,60 0,60 0,0 100,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnTheBottomOfARectangleBesideTheLine_StopsAtTheLineAndTheCorner()
        {
            // AutoCAD 2021 (v4): pick (80, 0): the stretch from the line (50, 0) to the corner (100, 0) goes; five vertices
            // are left.
            CadDocument document = RectangleAndLine();

            Start(document, "TRIM", P(80, 0), Enter);

            Assert.Equal(new[] { "100,0 100,60 0,60 0,0 50,0" }, Left(document));
        }

        [Fact]
        public void TrimStandard_WithEveryObjectAsEdge_TakesTheRightSideBetweenItsCorners()
        {
            // AutoCAD 2021 (Standard, select all as the edges): as in Quick mode.
            CadDocument document = RectangleAndLine();

            Start(document, "SETVAR", "TRIMEXTENDMODE", "0", "TRIM", Enter, P(100, 40), Enter);

            Assert.Equal(new[] { "100,60 0,60 0,0 100,0" }, Left(document));
        }

        [Fact]
        public void TrimStandard_WithTheLineAndThePolylineAsEdges_TakesTheRightSideBetweenItsCorners()
        {
            // AutoCAD 2021 (x1): the line and the rectangle picked as the edges: as in Quick mode.
            CadDocument document = RectangleAndLine();
            string polyline = All<DxfPolyline>(document.ModelSpace).Single().Handle;
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;

            Start(
                document,
                "SETVAR",
                "TRIMEXTENDMODE",
                "0",
                "TRIM",
                new[] { line, polyline },
                Enter,
                P(100, 40),
                Enter
            );

            Assert.Equal(new[] { "100,60 0,60 0,0 100,0" }, Left(document));
        }

        [Fact]
        public void TrimStandard_WithOnlyTheLineAsEdge_CutsThroughTheCornersAtTheLine()
        {
            // AutoCAD 2021 (v3): the rectangle is not an edge, so only the line cuts it: (50, 60) (0, 60) (0, 0) (50, 0).
            CadDocument document = RectangleAndLine();
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;

            Start(document, "SETVAR", "TRIMEXTENDMODE", "0", "TRIM", new[] { line }, Enter, P(100, 40), Enter);

            Assert.Equal(new[] { "50,60 0,60 0,0 50,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnTheSideOfAnOpenPolylineThatALineCutsOnOtherSides_TakesOnlyThatSide()
        {
            // AutoCAD 2021 (p11, a lightweight polyline; w1 was a heavy one, see below): (0, 0) (100, 0) (100, 60) (0, 60) and the line
            // at X 50, pick (100, 40): the second side goes, two polylines are left.
            CadDocument document = Drawing(
                Polyline(false, 0, 0, 0, 100, 0, 0, 100, 60, 0, 0, 60, 0),
                Line(50, -10, 50, 70)
            );

            Start(document, "TRIM", P(100, 40), Enter);

            Assert.Equal(new[] { "0,0 100,0", "100,60 0,60" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnARectangleAlone_TakesTheSidePicked_AsAutoCadDoes()
        {
            // AutoCAD 2021 (A): a rectangle with nothing else in the drawing, pick (100, 30): the right side goes.
            CadDocument document = Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 100, 60, 0, 0, 60, 0));

            Start(document, "TRIM", P(100, 30), Enter);

            Assert.Equal(new[] { "100,60 0,60 0,0 100,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAnOpenPolylineOfTwoSidesAndALineAcrossTheFirst_StopsAtTheLineAndTheCorner()
        {
            // AutoCAD 2021 (p4 N): (0, 0) (100, 0) (100, 50) and a line (50, -10)-(50, 10), pick (80, 0): the stretch from the
            // line to the corner (100, 0) goes.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 100, 50, 0), Line(50, -10, 50, 10));

            Start(document, "TRIM", P(80, 0), Enter);

            Assert.Equal(new[] { "0,0 50,0", "100,0 100,50" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnTheSecondSideOfAnOpenPolylineOfTwoSides_TakesThatSideWhole()
        {
            // AutoCAD 2021 (p4 O): the same drawing, pick (100, 30), on the side the line does not meet.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 100, 50, 0), Line(50, -10, 50, 10));

            Start(document, "TRIM", P(100, 30), Enter);

            Assert.Equal(new[] { "0,0 100,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAClosedTriangleAlone_TakesTheSidePicked()
        {
            // AutoCAD 2021 (p4 M): (0, 0) (100, 0) (50, 50) closed, pick (50, 0): (100, 0) (50, 50) (0, 0) is left, open.
            CadDocument document = Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 50, 50, 0));

            Start(document, "TRIM", P(50, 0), Enter);

            Assert.Equal(new[] { "100,0 50,50 0,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnTheSideOfAnOpenHeavyPolylineThatALineCutsOnOtherSides_TakesOnlyThatSide()
        {
            // AutoCAD 2021 (w1, a POLYLINE with VERTEX records): (0, 0) (100, 0) (100, 60) (0, 60) and the line at X 50, pick
            // (100, 40): the second side goes, two heavy polylines are left.
            CadDocument document = Drawing(Heavy(false, 0, 0, 100, 0, 100, 60, 0, 60), Line(50, -10, 50, 70));

            Start(document, "TRIM", P(100, 40), Enter);

            Assert.Equal(new[] { "0,0 100,0", "100,60 0,60" }, LeftHeavy(document));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TrimQuick_OnTheRightSideOfAClosedHeavyRectangle_TakesThatSideAndLeavesTheTwoPiecesAtItsFirstVertex(
            bool withLine
        )
        {
            // AutoCAD 2021 (H1, H2): a closed POLYLINE (0, 0) (100, 0) (100, 60) (0, 60), with the line at X 50 or alone, pick
            // (100, 40): the right side goes between its corners, and the two heavy polylines left meet at the first vertex.
            CadDocument document = withLine
                ? Drawing(Heavy(true, 0, 0, 100, 0, 100, 60, 0, 60), Line(50, -10, 50, 70))
                : Drawing(Heavy(true, 0, 0, 100, 0, 100, 60, 0, 60));

            Start(document, "TRIM", P(100, 40), Enter);

            Assert.Equal(new[] { "0,0 100,0", "100,60 0,60 0,0" }, LeftHeavy(document));
        }

        [Fact]
        public void TrimQuick_OnTheBottomOfAClosedHeavyRectangleBesideTheLine_StopsAtTheLineAndTheCorner()
        {
            // AutoCAD 2021 (H5): pick (80, 0): the stretch from the line to the corner (100, 0) goes.
            CadDocument document = Drawing(Heavy(true, 0, 0, 100, 0, 100, 60, 0, 60), Line(50, -10, 50, 70));

            Start(document, "TRIM", P(80, 0), Enter);

            Assert.Equal(new[] { "0,0 50,0", "100,0 100,60 0,60 0,0" }, LeftHeavy(document));
        }

        [Fact]
        public void TrimQuick_OnAnOpenHeavyPolylineOfTwoSides_StopsAtTheCornerAndTheLine()
        {
            // AutoCAD 2021 (H3, H4): (0, 0) (100, 0) (100, 50): alone, pick (50, 0) takes the first side; with the line (50, -10)-
            // (50, 10), pick (80, 0) takes the stretch from the line to the corner.
            CadDocument alone = Drawing(Heavy(false, 0, 0, 100, 0, 100, 50));
            CadDocument cut = Drawing(Heavy(false, 0, 0, 100, 0, 100, 50), Line(50, -10, 50, 10));

            Start(alone, "TRIM", P(50, 0), Enter);
            Start(cut, "TRIM", P(80, 0), Enter);

            Assert.Equal(new[] { "100,0 100,50" }, LeftHeavy(alone));
            Assert.Equal(new[] { "0,0 50,0", "100,0 100,50" }, LeftHeavy(cut));
        }

        [Theory]
        [InlineData(40, "75,0 100,0")]
        [InlineData(60, "75,0 100,0")]
        [InlineData(90, "0,0 50,0 75,0")]
        public void TrimQuick_OverAVertexInTheMiddleOfAStraightRun_GoesOnToTheLine(double pickX, string expected)
        {
            // AutoCAD 2021 (p7, p8): (0, 0) (50, 0) (100, 0) and a line (75, -10)-(75, 10): the vertex (50, 0) is no corner. Pick
            // (60, 0) takes the stretch from the start to the line, and (90, 0) the stretch from the line to the end.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 50, 0, 0, 100, 0, 0), Line(75, -10, 75, 10));

            Start(document, "TRIM", P(pickX, 0), Enter);

            Assert.Equal(new[] { expected }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAStraightRunWhoseLineCutsTheFirstSide_TakesEverythingFromTheLineToTheEnd()
        {
            // AutoCAD 2021 (p10): (0, 0) (100, 0) (200, 0) and a line (50, -10)-(50, 10), pick (190, 0): the stretch from the line
            // to the end goes, over the vertex (100, 0).
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 200, 0, 0), Line(50, -10, 50, 10));

            Start(document, "TRIM", P(190, 0), Enter);

            Assert.Equal(new[] { "0,0 50,0" }, Left(document));
        }

        private static DxfPolyline FilletedRectangle()
        {
            double arc = System.Math.Tan(System.Math.PI / 8.0);
            return Polyline(
                true,
                10,
                0,
                0,
                90,
                0,
                arc,
                100,
                10,
                0,
                100,
                50,
                arc,
                90,
                60,
                0,
                10,
                60,
                arc,
                0,
                50,
                0,
                0,
                10,
                arc
            );
        }

        [Fact]
        public void TrimQuick_OnAStraightSideOfARectangleFilletedAtItsCorners_StopsWhereTheArcsBegin()
        {
            // AutoCAD 2021 (F1): a rectangle (0, 0)-(100, 60) with its corners rounded by 10 and a line at X 50, pick (100, 30)
            // on the right side: it goes from the arc to the arc and the rest stays one polyline.
            CadDocument document = Drawing(FilletedRectangle(), Line(50, -10, 50, 70));

            Start(document, "TRIM", P(100, 30), Enter);

            Assert.Equal(new[] { "100,50 90,60 10,60 0,50 0,10 10,0 90,0 100,10" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnTheBottomOfARectangleFilletedAtItsCornersBesideTheLine_StopsAtTheLineAndTheArc()
        {
            // AutoCAD 2021 (F2): pick (80, 0): the stretch from the line to where the arc begins, (90, 0), goes.
            CadDocument document = Drawing(FilletedRectangle(), Line(50, -10, 50, 70));

            Start(document, "TRIM", P(80, 0), Enter);

            Assert.Equal(new[] { "90,0 100,10 100,50 90,60 10,60 0,50 0,10 10,0 50,0" }, Left(document));
        }

        [Fact]
        public void TrimStandard_WithTheRectangleAloneAsTheEdge_TakesTheSidePicked()
        {
            // AutoCAD 2021 (S1, S2): a rectangle alone in the drawing, picked as the edge or taken with select all, pick (100, 30):
            // the right side goes, (100, 60) (0, 60) (0, 0) (100, 0) is left.
            CadDocument picked = Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 100, 60, 0, 0, 60, 0));
            CadDocument all = Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 100, 60, 0, 0, 60, 0));
            string handle = All<DxfPolyline>(picked.ModelSpace).Single().Handle;

            Start(picked, "SETVAR", "TRIMEXTENDMODE", "0", "TRIM", new[] { handle }, Enter, P(100, 30), Enter);
            Start(all, "SETVAR", "TRIMEXTENDMODE", "0", "TRIM", Enter, P(100, 30), Enter);

            Assert.Equal(new[] { "100,60 0,60 0,0 100,0" }, Left(picked));
            Assert.Equal(new[] { "100,60 0,60 0,0 100,0" }, Left(all));
        }

        [Fact]
        public void TrimQuick_OverAVertexAnotherSideOfThePolylinePassesThrough_StopsThere()
        {
            // AutoCAD 2021 (p12 X1): (0, 0) (50, 0) (100, 0) (100, 50) (50, 50) (50, -50): the last side crosses the polyline at
            // the vertex (50, 0), which is a cut. Pick (25, 0) takes the stretch up to it, pick (75, 0) the stretch from it to the
            // corner (100, 0).
            CadDocument first = Drawing(
                Polyline(false, 0, 0, 0, 50, 0, 0, 100, 0, 0, 100, 50, 0, 50, 50, 0, 50, -50, 0)
            );
            CadDocument second = Drawing(
                Polyline(false, 0, 0, 0, 50, 0, 0, 100, 0, 0, 100, 50, 0, 50, 50, 0, 50, -50, 0)
            );

            Start(first, "TRIM", P(25, 0), Enter);
            Start(second, "TRIM", P(75, 0), Enter);

            Assert.Equal(new[] { "50,0 100,0 100,50 50,50 50,-50" }, Left(first));
            Assert.Equal(new[] { "0,0 50,0", "100,0 100,50 50,50 50,-50" }, Left(second));
        }

        [Theory]
        [InlineData(60, "75,0 100,0")]
        [InlineData(90, "0,0 50,0 50,0 75,0")]
        public void TrimQuick_OverAVertexGivenTwiceInAStraightRun_GoesOnToTheLine(double pickX, string expected)
        {
            // AutoCAD 2021 (p12 X3): (0, 0) (50, 0) (50, 0) (100, 0) and a line (75, -10)-(75, 10): the side of no length does not
            // end the run, and the vertex given twice stays twice where the piece is kept.
            CadDocument document = Drawing(
                Polyline(false, 0, 0, 0, 50, 0, 0, 50, 0, 0, 100, 0, 0),
                Line(75, -10, 75, 10)
            );

            Start(document, "TRIM", P(pickX, 0), Enter);

            Assert.Equal(new[] { expected }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAClosedHeavyPolylineWhoseFirstVertexIsInAStraightRun_TakesTheRunOverTheVertex()
        {
            // AutoCAD 2021 (p12 X4d, X4e, X4f): a closed POLYLINE (50, 0) (100, 0) (100, 60) (0, 60) (0, 0), whose first vertex lies
            // on the straight run from (0, 0) to (100, 0). Pick (75, 0) takes the whole run, over the vertex, leaving one polyline;
            // with a line at X 25 it takes the stretch from the line to the corner (100, 0); pick (15, 0) with that line takes the
            // stretch from (0, 0) to the line and leaves the rest in the two pieces the first vertex divides.
            CadDocument alone = Drawing(Heavy(true, 50, 0, 100, 0, 100, 60, 0, 60, 0, 0));
            CadDocument cut = Drawing(Heavy(true, 50, 0, 100, 0, 100, 60, 0, 60, 0, 0), Line(25, -10, 25, 10));
            CadDocument near = Drawing(Heavy(true, 50, 0, 100, 0, 100, 60, 0, 60, 0, 0), Line(25, -10, 25, 10));

            Start(alone, "TRIM", P(75, 0), Enter);
            Start(cut, "TRIM", P(75, 0), Enter);
            Start(near, "TRIM", P(15, 0), Enter);

            Assert.Equal(new[] { "100,0 100,60 0,60 0,0" }, LeftHeavy(alone));
            Assert.Equal(new[] { "100,0 100,60 0,60 0,0 25,0" }, LeftHeavy(cut));
            Assert.Equal(new[] { "25,0 50,0", "50,0 100,0 100,60 0,60 0,0" }, LeftHeavy(near));
        }

        [Theory]
        [InlineData(0.0, "37.5,37.5 50,50 100,100 100,0 0,60")]
        [InlineData(1000.0, "1037.5,37.5 1050,50 1100,100 1100,0 1000,60")]
        public void TrimQuick_OverAStraightRunCrossedByALaterSide_StopsAtTheCrossingWhereverTheDrawingLies(
            double shift,
            string expected
        )
        {
            // (0, 0) (50, 50) (100, 100) (100, 0) (0, 60): the last side crosses the run from (0, 0) to (100, 100) at (37.5, 37.5);
            // pick (20, 20) takes the stretch up to it, the same moved 1000 along X.
            CadDocument document = Drawing(
                Polyline(false, shift, 0, 0, shift + 50, 50, 0, shift + 100, 100, 0, shift + 100, 0, 0, shift, 60, 0)
            );

            Start(document, "TRIM", P(shift + 20, 20), Enter);

            Assert.Equal(new[] { expected }, Left(document));
        }

        [Theory]
        [InlineData(100000.0, 30.0)]
        [InlineData(100000.0, 137.0)]
        [InlineData(100000.0, 200.0)]
        [InlineData(1000000.0, 200.0)]
        [InlineData(2000000.0, 200.0)]
        [InlineData(0.0, 0.0)]
        public void TrimQuick_OverAVertexAnotherSidePassesThrough_StopsThereAlsoTurnedAndFarFromTheOrigin(
            double offset,
            double degrees
        )
        {
            // The drawing of the vertex that another side passes through, (0, 0) (50, 0) (100, 0) (100, 50) (50, 50) (50, -50),
            // turned and moved: pick (25, 0) there leaves what starts at the vertex (50, 0), the vertex once (as the cut lies on it,
            // rounding must not put it a hair past).
            double cos = System.Math.Cos(degrees * System.Math.PI / 180.0);
            double sin = System.Math.Sin(degrees * System.Math.PI / 180.0);
            double[] x = { 0, 50, 100, 100, 50, 50 };
            double[] y = { 0, 0, 0, 50, 50, -50 };
            var xyBulge = new double[18];

            for (int i = 0; i < 6; i++)
            {
                xyBulge[3 * i] = offset + (x[i] * cos) - (y[i] * sin);
                xyBulge[(3 * i) + 1] = offset + (x[i] * sin) + (y[i] * cos);
            }

            CadDocument document = Drawing(Polyline(false, xyBulge));

            Start(document, "TRIM", P(offset + (25 * cos), offset + (25 * sin)), Enter);

            string expected = string.Join(
                " ",
                Enumerable.Range(1, 5).Select(i => Number(xyBulge[3 * i]) + "," + Number(xyBulge[(3 * i) + 1]))
            );
            Assert.Equal(new[] { expected }, Left(document));
        }
    }
}
