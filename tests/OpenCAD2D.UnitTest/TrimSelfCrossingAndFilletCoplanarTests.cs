using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRIM of a polyline that crosses itself, and FILLET and CHAMFER of lines at different heights, as AutoCAD 2021 does them
    /// (accoreconsole: the same drawings, the numbers below are what it left).
    /// </summary>
    public class TrimSelfCrossingAndFilletCoplanarTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        /// <summary>The bow tie of four vertices (0, 0), (100, 100), (100, 0), (0, 100): its first and last sides cross at (50, 50).</summary>
        private static CadDocument BowTie(bool closed = false)
        {
            var database = new DxfDatabase("AC1027");
            var polyline = new DxfPolyline { Closed = closed };
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(polyline);
            return CadDocument.From(database, "bowtie.dxf");
        }

        /// <summary>The polylines left, each as its vertices written "x,y x,y ...", in text order so the order they are kept in does not matter.</summary>
        private static List<string> Left(CadDocument document) =>
            All<DxfPolyline>(document.ModelSpace)
                .Select(p =>
                    string.Join(
                        " ",
                        Enumerable
                            .Range(0, p.NumberOfVertices)
                            .Select(i => p.GetPoint2dAt(i))
                            .Select(v =>
                                v.X.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                + ","
                                + v.Y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                            )
                    )
                )
                .OrderBy(s => s, System.StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void TrimQuick_OnASelfCrossingPolyline_TakesThePieceUpToItsOwnCrossing_NotTheWholePolyline()
        {
            // AutoCAD 2021: PLINE 0,0 100,100 100,0 0,100, TRIM (Quick), pick (10, 10): the polyline (50, 50) (100, 100)
            // (100, 0) (0, 100) is left; the piece from its start to the crossing at (50, 50) is gone.
            CadDocument document = BowTie();

            Start(document, "TRIM", P(10, 10), Enter);

            Assert.Equal(new[] { "50,50 100,100 100,0 0,100" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnTheSecondPassOfTheCrossing_TakesThePieceFromTheCrossingToTheEnd()
        {
            // AutoCAD 2021: pick (10, 90), on the last side past the crossing: (0, 0) (100, 100) (100, 0) (50, 50) is left.
            CadDocument document = BowTie();

            Start(document, "TRIM", P(10, 90), Enter);

            Assert.Equal(new[] { "0,0 100,100 100,0 50,50" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnASelfCrossingPolyline_StaysOnThePickedSide_AsAutoCadTrimsIt()
        {
            // AutoCAD 2021: pick (70, 70), between the crossing and the vertex (100, 100): only that stretch of the first
            // side goes (not the loop to the crossing again); two polylines are left.
            CadDocument document = BowTie();

            Start(document, "TRIM", P(70, 70), Enter);

            Assert.Equal(new[] { "0,0 50,50", "100,100 100,0 0,100" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnASideOfASelfCrossingPolylineThatNothingCuts_TakesThatWholeSide()
        {
            // AutoCAD 2021: pick (100, 50), on the second side, which the crossing is not on: the side goes from vertex to
            // vertex, (0, 0) (100, 100) and (100, 0) (0, 100) are left.
            CadDocument document = BowTie();

            Start(document, "TRIM", P(100, 50), Enter);

            Assert.Equal(new[] { "0,0 100,100", "100,0 0,100" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAClosedSelfCrossingPolyline_OpensItAtTheCrossing()
        {
            // AutoCAD 2021: the same four vertices closed, pick (10, 10): (50, 50) (100, 100) (100, 0) (0, 100) (0, 0).
            CadDocument document = BowTie(closed: true);

            Start(document, "TRIM", P(10, 10), Enter);

            Assert.Equal(new[] { "50,50 100,100 100,0 0,100 0,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnASelfCrossingPolylineAndALineThatCutsIt_StopsAtTheLineAndTheVertex()
        {
            // AutoCAD 2021: a line (80, 60)-(120, 60) across the second side too, pick (100, 80): the stretch from the vertex
            // (100, 100) down to the line goes; (100, 60) (100, 0) (0, 100) and (0, 0) (100, 100) are left.
            CadDocument document = BowTie();
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(80, 60, 0), new GeoPoint3(120, 60, 0)));

            Start(document, "TRIM", P(100, 80), Enter);

            Assert.Equal(new[] { "0,0 100,100", "100,60 100,0 0,100" }, Left(document));
        }

        [Fact]
        public void TrimStandard_WithTheSelfCrossingPolylineAsItsOwnEdge_TrimsAtTheCrossing()
        {
            // AutoCAD 2021: Standard mode, the polyline picked as the cutting edge, pick (10, 10): as in Quick mode.
            CadDocument document = BowTie();
            string polyline = All<DxfPolyline>(document.ModelSpace).Single().Handle;

            Start(document, "SETVAR", "TRIMEXTENDMODE", "0", "TRIM", new[] { polyline }, Enter, P(10, 10), Enter);

            Assert.Equal(new[] { "50,50 100,100 100,0 0,100" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAPolylineThatDoesNotCrossItself_StillErasesWhatNothingCuts()
        {
            // Unchanged: Quick mode erases an object no other object cuts.
            var database = new DxfDatabase("AC1027");
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(100, 50), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(polyline);
            CadDocument document = CadDocument.From(database, "open.dxf");

            Start(document, "TRIM", P(50, 0), Enter);

            Assert.Empty(Left(document));
        }

        private static CadDocument TwoLinesAtDifferentHeights(double upperZ)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(1000, 10, upperZ), new GeoPoint3(1000, 1000, upperZ))
            );
            return CadDocument.From(database, "heights.dxf");
        }

        private static void AssertUntouched(CadDocument document, double upperZ)
        {
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            Assert.Equal(2, lines.Count);
            Assert.Empty(All<DxfArc>(document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), lines[0].StartPoint);
            Near(new GeoPoint3(1000, 0, 0), lines[0].EndPoint);
            Near(new GeoPoint3(1000, 10, upperZ), lines[1].StartPoint);
            Near(new GeoPoint3(1000, 1000, upperZ), lines[1].EndPoint);
        }

        [Fact]
        public void Fillet_OfTwoLinesAtDifferentHeights_SaysTheyAreNonCoplanar_AndChangesNothing()
        {
            // AutoCAD 2021: a line along X at Z 0 and one along Y at Z 500, FILLET Radius 100, picks (500, 0) and (1000, 500):
            // "Lines are non coplanar." and both lines as they were.
            CadDocument document = TwoLinesAtDifferentHeights(500);

            CadCommandSession session = Start(document, "FILLET", "R", "100", P(500, 0), P(1000, 500));

            Assert.Contains("Lines are non coplanar.", session.History);
            AssertUntouched(document, 500);
        }

        [Fact]
        public void Fillet_OfTwoLinesAtDifferentHeights_WithRadiusNought_AlsoSaysTheyAreNonCoplanar()
        {
            // AutoCAD 2021: the corner with radius 0 is refused the same way.
            CadDocument document = TwoLinesAtDifferentHeights(500);

            CadCommandSession session = Start(document, "FILLET", "R", "0", P(500, 0), P(1000, 500));

            Assert.Contains("Lines are non coplanar.", session.History);
            AssertUntouched(document, 500);
        }

        [Fact]
        public void Fillet_OfTwoLinesTwoThousandthsApartInHeight_IsRefused_AsPastThePointTolerance()
        {
            // AutoCAD 2021 refuses heights 0 and 0.0005 already; here the point tolerance (0.001) is the limit, so 0.002 is.
            CadDocument document = TwoLinesAtDifferentHeights(0.002);

            CadCommandSession session = Start(document, "FILLET", "R", "100", P(500, 0), P(1000, 500));

            Assert.Contains("Lines are non coplanar.", session.History);
            AssertUntouched(document, 0.002);
        }

        [Fact]
        public void Chamfer_OfTwoLinesAtDifferentHeights_SaysTheyAreNonCoplanar_AndChangesNothing()
        {
            // AutoCAD 2021: CHAMFER Distances 50 50, the same two lines: "Lines are non coplanar."
            CadDocument document = TwoLinesAtDifferentHeights(500);

            CadCommandSession session = Start(document, "CHAMFER", "D", "50", "50", P(500, 0), P(1000, 500));

            Assert.Contains("Lines are non coplanar.", session.History);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            AssertUntouched(document, 500);
        }

        [Fact]
        public void Fillet_OfTwoLinesAtTheSameHeight_StillRoundsTheCorner()
        {
            // Unchanged: at Z 500 for both, the corner is rounded and both lines trimmed.
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 500), new GeoPoint3(1000, 0, 500)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(1000, 10, 500), new GeoPoint3(1000, 1000, 500)));
            CadDocument document = CadDocument.From(database, "level.dxf");

            CadCommandSession session = Start(document, "FILLET", "R", "100", P(500, 0), P(1000, 500));

            Assert.DoesNotContain("Lines are non coplanar.", session.History);
            Assert.Single(All<DxfArc>(document.ModelSpace));
        }
    }
}
