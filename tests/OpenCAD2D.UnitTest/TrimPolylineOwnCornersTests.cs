using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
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
            // AutoCAD 2021 (w1): (0, 0) (100, 0) (100, 60) (0, 60) and the line at X 50, pick (100, 40): the second side goes,
            // two polylines are left.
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
    }
}
