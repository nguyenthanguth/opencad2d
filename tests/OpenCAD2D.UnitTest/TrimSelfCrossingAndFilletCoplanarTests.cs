using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.TrimSelfCrossingAndFilletCoplanarTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRIM of a polyline that crosses or touches itself, and FILLET and CHAMFER of lines at different heights, as AutoCAD 2021 does them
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

        /// <summary>
        /// The polylines left, each as its vertices written "x,y x,y ..." with "bB" after a vertex whose side bulges by B, in text
        /// order so the order they are kept in does not matter.
        /// </summary>
        private static List<string> Left(CadDocument document) =>
            All<DxfPolyline>(document.ModelSpace)
                .Select(p =>
                    string.Join(
                        " ",
                        Enumerable
                            .Range(0, p.NumberOfVertices)
                            .Select(i =>
                                Number(p.GetPoint2dAt(i).X)
                                + ","
                                + Number(p.GetPoint2dAt(i).Y)
                                + (
                                    p.GetBulgeAt(i) != 0.0 && (p.Closed || i < p.NumberOfVertices - 1)
                                        ? "b" + Number(p.GetBulgeAt(i))
                                        : string.Empty
                                )
                            )
                    )
                )
                .OrderBy(s => s, System.StringComparer.Ordinal)
                .ToList();

        private static string Number(double value) =>
            value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        internal static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "touch.dxf");
        }

        /// <summary>A polyline from vertices written x, y, bulge in turn.</summary>
        internal static DxfPolyline Polyline(bool closed, params double[] xyBulge)
        {
            var polyline = new DxfPolyline { Closed = closed };

            for (int i = 0; i < xyBulge.Length / 3; i++)
            {
                polyline.AddVertexAt(
                    i,
                    new GeoPoint2(xyBulge[3 * i], xyBulge[3 * i + 1]),
                    xyBulge[3 * i + 2],
                    0.0,
                    0.0
                );
            }

            return polyline;
        }

        internal static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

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
        public void TrimQuick_OnAnOpenPolylineOfTwoSidesThatNothingCuts_TakesThePickedSideAlone()
        {
            // AutoCAD 2021 (p4 K): (0, 0) (100, 0) (100, 50), pick (50, 0): the first side goes, (100, 0) (100, 50) is left.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 100, 50, 0));

            Start(document, "TRIM", P(50, 0), Enter);

            Assert.Equal(new[] { "100,0 100,50" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAPolylineOfOneSideThatNothingCuts_ErasesIt()
        {
            // AutoCAD 2021 (p4 L): a polyline of a single side has no corner to stop at; Quick mode erases it.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0));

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
        public void Fillet_OfTwoLinesTenMillionthsApartInHeight_IsRefused_AsAutoCadRefusesIt()
        {
            // AutoCAD 2021 (accoreconsole, lines 1000 long): the upper line at Z 0.00001 is "Lines are non coplanar.", at 0.000008
            // it is rounded.
            CadDocument document = TwoLinesAtDifferentHeights(0.00001);

            CadCommandSession session = Start(document, "FILLET", "R", "100", P(500, 0), P(1000, 500));

            Assert.Contains("Lines are non coplanar.", session.History);
            AssertUntouched(document, 0.00001);
        }

        [Theory]
        [InlineData(0.000008, false)]
        [InlineData(0.00001, true)]
        public void Fillet_OfTwoLinesFarFromTheOrigin_RefusesAtTheSameHeightsAsNearIt(double height, bool refused)
        {
            // AutoCAD 2021 (accoreconsole, the same pair moved to (1000000, 1000000)): the limit does not scale with the position.
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(1E6, 1E6, 0), new GeoPoint3(1E6 + 1000, 1E6, 0))
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(1E6 + 1000, 1E6 + 10, height), new GeoPoint3(1E6 + 1000, 1E6 + 100, height))
            );
            CadDocument document = CadDocument.From(database, "far.dxf");

            CadCommandSession session = Start(
                document,
                "FILLET",
                "R",
                "10",
                P(1E6 + 500, 1E6),
                P(1E6 + 1000, 1E6 + 50)
            );

            Assert.Equal(refused, session.History.Contains("Lines are non coplanar."));
            Assert.Equal(refused ? 0 : 1, All<DxfArc>(document.ModelSpace).Count);
        }

        [Fact]
        public void Fillet_OfTwoLinesAHairBelowAutoCadsLimitApartInHeight_StillRoundsTheCorner()
        {
            CadDocument document = TwoLinesAtDifferentHeights(0.000008);

            CadCommandSession session = Start(document, "FILLET", "R", "100", P(500, 0), P(1000, 500));

            Assert.DoesNotContain("Lines are non coplanar.", session.History);
            Assert.Single(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void Fillet_OfTwoLinesHalfAThousandthApartInHeight_IsRefused_AsAutoCadRefusesIt()
        {
            // AutoCAD 2021 refuses a height difference of 0.0005; the point tolerance (0.001) no longer decides it.
            CadDocument document = TwoLinesAtDifferentHeights(0.0005);

            CadCommandSession session = Start(document, "FILLET", "R", "100", P(500, 0), P(1000, 500));

            Assert.Contains("Lines are non coplanar.", session.History);
            AssertUntouched(document, 0.0005);
        }

        [Fact]
        public void Fillet_OfAnArcAndALineAtDifferentHeights_SaysTwoEntitiesAreNonCoplanar()
        {
            // AutoCAD 2021: an arc about (50, 0) of 40 from 0 to 180 degrees at Z 0 and a line at Z 500: "Two entities are non
            // coplanar." The same wording for two arcs and two polylines.
            var arc = new DxfArc(new GeoPoint3(50, 0, 0), 40.0, 0.0, System.Math.PI);
            DxfLine line = Line(0, 20, 100, 20);
            line.StartPoint = new GeoPoint3(0, 20, 500);
            line.EndPoint = new GeoPoint3(100, 20, 500);
            CadDocument document = Drawing(arc, line);

            CadCommandSession session = Start(document, "FILLET", "R", "10", P(50, 40), P(95, 20));

            Assert.Contains("Two entities are non coplanar.", session.History);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(2, document.ModelSpace.Block.Count(e => !e.IsErased));
        }

        [Fact]
        public void Fillet_OfTwoArcsAtDifferentHeights_SaysTwoEntitiesAreNonCoplanar()
        {
            CadDocument document = Drawing(
                new DxfArc(new GeoPoint3(50, 0, 0), 40.0, 0.0, System.Math.PI),
                new DxfArc(new GeoPoint3(50, 20, 500), 30.0, 0.0, System.Math.PI)
            );

            CadCommandSession session = Start(document, "FILLET", "R", "10", P(50, 40), P(50, 50));

            Assert.Contains("Two entities are non coplanar.", session.History);
        }

        [Fact]
        public void Fillet_OfTwoPolylinesAtDifferentHeights_SaysTwoEntitiesAreNonCoplanar()
        {
            DxfPolyline low = Polyline(false, 0, 0, 0, 100, 0, 0);
            DxfPolyline high = Polyline(false, 50, -30, 0, 50, 60, 0);
            high.Elevation = 500.0;
            CadDocument document = Drawing(low, high);

            CadCommandSession session = Start(document, "FILLET", "R", "10", P(30, 0), P(50, 40));

            Assert.Contains("Two entities are non coplanar.", session.History);
        }

        [Fact]
        public void Fillet_OfAnArcAndAPolylineAtDifferentHeights_KeepsTheRefusalOfThatPair()
        {
            // AutoCAD 2021: an arc and a polyline are "Cannot fillet between these two entities." at any height.
            DxfPolyline high = Polyline(false, 0, 20, 0, 100, 20, 0);
            high.Elevation = 500.0;
            CadDocument document = Drawing(new DxfArc(new GeoPoint3(50, 0, 0), 40.0, 0.0, System.Math.PI), high);

            CadCommandSession session = Start(document, "FILLET", "R", "10", P(50, 40), P(95, 20));

            Assert.Contains("Cannot fillet between these two entities.", session.History);
            Assert.DoesNotContain("Two entities are non coplanar.", session.History);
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

        [Fact]
        public void TrimQuick_OnAPolylineThatEndsOnItsOwnVertexTwice_TakesThePickedSideAlone()
        {
            // AutoCAD 2021 (DUP_ALONE): (0, 0) (100, 0) (100, 0) (100, 100), the vertex (100, 0) given twice, pick (50, 0): the
            // first side goes whole, the sides on either side of the vertex given twice touch at it.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 100, 0, 0, 100, 100, 0));

            Start(document, "TRIM", P(50, 0), Enter);

            Assert.Equal(new[] { "100,0 100,0 100,100" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAPolylineThatTouchesItselfAtAGivenTwiceVertex_StopsAtTheLinesThatCutIt()
        {
            // AutoCAD 2021 (DUP_CUTS): the same polyline cut by (50, -10)-(50, 10) and (90, 50)-(110, 50), pick (80, 0): only the
            // stretch from (50, 0) to the vertex (100, 0) goes.
            CadDocument document = Drawing(
                Polyline(false, 0, 0, 0, 100, 0, 0, 100, 0, 0, 100, 100, 0),
                Line(50, -10, 50, 10),
                Line(90, 50, 110, 50)
            );

            Start(document, "TRIM", P(80, 0), Enter);

            Assert.Equal(new[] { "0,0 50,0", "100,0 100,0 100,100" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAnOpenSquareThatEndsOnItsStart_TakesThePickedSideAlone()
        {
            // AutoCAD 2021 (OPENSQ_ALONE): (0, 0) (100, 0) (100, 100) (0, 100) (0, 0) open, pick (100, 50): the right side goes,
            // two polylines are left.
            CadDocument document = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 100, 100, 0, 0, 100, 0, 0, 0, 0));

            Start(document, "TRIM", P(100, 50), Enter);

            Assert.Equal(new[] { "0,0 100,0", "100,100 0,100 0,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAnOpenSquareThatEndsOnItsStart_AndALineThatCutsOtherSides_StillTakesThePickedSideAlone()
        {
            // AutoCAD 2021 (OPENSQ_CUT): with a line (50, -10)-(50, 110) across the top and the bottom, pick (100, 50), on the
            // right side that the line does not cut: the same result.
            CadDocument document = Drawing(
                Polyline(false, 0, 0, 0, 100, 0, 0, 100, 100, 0, 0, 100, 0, 0, 0, 0),
                Line(50, -10, 50, 110)
            );

            Start(document, "TRIM", P(100, 50), Enter);

            Assert.Equal(new[] { "0,0 100,0", "100,100 0,100 0,0" }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAClosedSquareWithItsFirstVertexGivenTwice_LeavesTheVertexOnce()
        {
            // AutoCAD 2021 (CLOSEDDUP_ALONE, CLOSEDDUP_CUT): closed (0, 0) (100, 0) (100, 100) (0, 100) (0, 0), pick (100, 50):
            // (100, 100) (0, 100) (0, 0) (100, 0), with no second (0, 0).
            CadDocument alone = Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 100, 100, 0, 0, 100, 0, 0, 0, 0));
            CadDocument cut = Drawing(
                Polyline(true, 0, 0, 0, 100, 0, 0, 100, 100, 0, 0, 100, 0, 0, 0, 0),
                Line(50, -10, 50, 110)
            );

            Start(alone, "TRIM", P(100, 50), Enter);
            Start(cut, "TRIM", P(100, 50), Enter);

            Assert.Equal(new[] { "100,100 0,100 0,0 100,0" }, Left(alone));
            Assert.Equal(new[] { "100,100 0,100 0,0 100,0" }, Left(cut));
        }

        [Theory]
        [InlineData(14.64, -35.36, "80,-40b0.236 100,0 50,-100 0,-100")]
        [InlineData(85.36, -35.36, "0,0b0.618 80,-40|100,0 50,-100 0,-100")]
        [InlineData(75.0, -50.0, "0,0b1 100,0 80,-40|50,-100 0,-100")]
        public void TrimQuick_OnAnArcSideThatCrossesTheNextStraightSide_CutsAtTheCrossing(
            double x,
            double y,
            string expected
        )
        {
            // AutoCAD 2021 (ARCX_L, ARCX_R, ARCX_S): (0, 0) with bulge 1 (a half circle below to (100, 0)), then straight to
            // (50, -100) and (0, -100): the straight side crosses the arc at (80, -40), which cuts both.
            CadDocument document = Drawing(Polyline(false, 0, 0, 1, 100, 0, 0, 50, -100, 0, 0, -100, 0));

            Start(document, "TRIM", P(x, y), Enter);

            Assert.Equal(expected.Split('|').OrderBy(s => s, System.StringComparer.Ordinal).ToList(), Left(document));
        }

        [Theory]
        [InlineData(0, 50, "0,0 100,0 100,0 100,100 0,100")]
        [InlineData(100, 50, "100,100 0,100 0,0 100,0 100,0")]
        [InlineData(50, 0, "100,0 100,0 100,100 0,100 0,0")]
        [InlineData(50, 100, "0,100 0,0 100,0 100,0 100,100")]
        public void TrimQuick_OnAClosedPolylineWithAVertexGivenTwiceInTheMiddle_KeepsBothVertices(
            double x,
            double y,
            string expected
        )
        {
            // AutoCAD 2021 (CDUP_OTHER, CDUP_OTHER2, CDUP_SIDE1, CDUP_TOP): closed (0, 0) (100, 0) (100, 0) (100, 100) (0, 100):
            // only a repeated vertex where the polyline wraps round is left once, this one stays twice whichever side goes.
            CadDocument document = Drawing(Polyline(true, 0, 0, 0, 100, 0, 0, 100, 0, 0, 100, 100, 0, 0, 100, 0));

            Start(document, "TRIM", P(x, y), Enter);

            Assert.Equal(new[] { expected }, Left(document));
        }

        [Theory]
        [InlineData(25.0, -100.0, "0,0b1 100,0 50,-100", false)]
        [InlineData(0.0, -75.0, "0,0b1 100,0 50,-100 0,-100", true)]
        public void TrimQuick_OnAThirdSideOfAPolylineWhoseArcCrossesTheNextSide_TakesThatSideWhole(
            double x,
            double y,
            string expected,
            bool longer
        )
        {
            // AutoCAD 2021 (ARCX_THIRD, ARCX_THIRD_C): the arc crossed by the straight side after it makes the polyline one that
            // meets itself, so a pick on a side that crosses nothing takes that side whole, where the plain trim erased all.
            CadDocument document = Drawing(
                longer
                    ? Polyline(false, 0, 0, 1, 100, 0, 0, 50, -100, 0, 0, -100, 0, 0, -50, 0)
                    : Polyline(false, 0, 0, 1, 100, 0, 0, 50, -100, 0, 0, -100, 0)
            );

            Start(document, "TRIM", P(x, y), Enter);

            Assert.Equal(new[] { expected }, Left(document));
        }

        [Fact]
        public void TrimQuick_OnAPolylineTooDenseToCheck_IsTrimmedAsOneThatMeetsItself_NotErased()
        {
            // Two opposite bundles of 200 long diagonal sides (at +45 and -45 degrees, 3000 apart) then a bow tie at (5000, 0): the
            // check of the whole polyline hits its work cap, and the polyline is taken as meeting itself, so a pick on the first
            // side takes that side alone (undoable) where the plain trim erased all of it.
            var polyline = new DxfPolyline();
            int k = 0;

            for (int i = 0; i < 200; i++)
            {
                double t = i * 0.01;
                polyline.AddVertexAt(
                    k++,
                    i % 2 == 0 ? new GeoPoint2(t, -t) : new GeoPoint2(1000 + t, 1000 - t),
                    0,
                    0,
                    0
                );
            }

            for (int i = 0; i < 200; i++)
            {
                double t = i * 0.01;
                polyline.AddVertexAt(
                    k++,
                    i % 2 == 0 ? new GeoPoint2(3000 + t, 1000 + t) : new GeoPoint2(4000 + t, t),
                    0,
                    0,
                    0
                );
            }

            foreach (GeoPoint2 corner in new[] { P(5000, 0), P(5100, 100), P(5100, 0), P(5000, 100) })
            {
                polyline.AddVertexAt(k++, corner, 0, 0, 0);
            }

            CadDocument document = Drawing(polyline);

            Start(document, "TRIM", P(500, 500), Enter);

            DxfPolyline left = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(403, left.NumberOfVertices);
            Near(new GeoPoint2(1000.01, 999.99), left.GetPoint2dAt(0));
        }

        [Fact]
        public void TrimQuick_OnASideDoublingBackOverTheSideBefore_CutsWhereItEnds()
        {
            // AutoCAD 2021 (BACK_1, BACK_3): (0, 0) (100, 0) (50, 0) (50, 50): the second side runs back over the first. Pick (20, 0)
            // takes the first side as far as (50, 0); pick (50, 25) takes the third side whole.
            CadDocument first = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 50, 0, 0, 50, 50, 0));
            CadDocument third = Drawing(Polyline(false, 0, 0, 0, 100, 0, 0, 50, 0, 0, 50, 50, 0));

            Start(first, "TRIM", P(20, 0), Enter);
            Start(third, "TRIM", P(50, 25), Enter);

            Assert.Equal(new[] { "50,0 100,0 50,0 50,50" }, Left(first));
            Assert.Equal(new[] { "0,0 100,0 50,0" }, Left(third));
        }
    }

    /// <summary>TRIM of a polyline of thousands of sides that crosses itself nowhere, or only far from the pick, stays quick.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class TrimSelfCrossingSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public TrimSelfCrossingSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static DxfPolyline Zigzag()
        {
            // 8000 vertices on x = 0 and x = 1000 in turn, 0.01 higher each: 8000 sides that lie 0.01 apart and cross nowhere.
            var polyline = new DxfPolyline();

            for (int i = 0; i < 8000; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2((i % 2) * 1000.0, i * 0.01), 0.0, 0.0, 0.0);
            }

            return polyline;
        }

        private static DxfPolyline DiagonalZigzag()
        {
            // Vertices alternate (t, -t) and (1000 + t, 1000 - t), t = 0.01 i.
            var polyline = new DxfPolyline();

            for (int i = 0; i < 8000; i++)
            {
                double t = i * 0.01;
                polyline.AddVertexAt(
                    i,
                    i % 2 == 0 ? new GeoPoint2(t, -t) : new GeoPoint2(1000.0 + t, 1000.0 - t),
                    0.0,
                    0.0,
                    0.0
                );
            }

            return polyline;
        }

        private static DxfPolyline Spiral()
        {
            var polyline = new DxfPolyline();

            for (int i = 0; i < 8000; i++)
            {
                double angle = i * 0.05;
                polyline.AddVertexAt(
                    i,
                    new GeoPoint2(System.Math.Cos(angle) * (10 + angle), System.Math.Sin(angle) * (10 + angle)),
                    0.0,
                    0.0,
                    0.0
                );
            }

            return polyline;
        }

        private void TimeTrim(string name, Func<CadDocument> make, GeoPoint2 pick, double seconds = 1.0)
        {
            TimeSpan best = SpeedGuard.AssertWithin(
                seconds,
                () =>
                {
                    CadDocument document = make();
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    return session;
                },
                session => Run(session, "TRIM", pick, Enter),
                2
            );
            _output.WriteLine(name + ", best: " + best.TotalMilliseconds + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Trim_OfAZigzagOf8000SidesThatNothingCuts_TakesUnderASecond()
        {
            // The base took 15 to 26 ms; a sweep along one axis tested every side against thousands (3.6 s).
            TimeTrim("zigzag, nothing cuts", () => Drawing(Zigzag()), P(500, 0.005));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Trim_OfAZigzagOf8000SidesAndALineAcrossItsFirstSides_TakesUnderASecond()
        {
            TimeTrim(
                "zigzag, a line across its first sides",
                () => Drawing(Zigzag(), Line(700, -0.005, 700, 0.055)),
                P(500, 0.005)
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Trim_OfASpiralOf8000Sides_TakesUnderAQuarterOfASecond()
        {
            TimeTrim("spiral", () => Drawing(Spiral()), P(10, 0.0), 0.25);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Trim_OfADiagonalZigzagOf8000Sides_TakesUnderASecond()
        {
            // 8000 sides each 1414 long, all running the same way at 45 degrees and 0.014 apart: every box meets every other, none
            // of the sides do (base 38 ms; a grid on boxes alone tested thousands of sides against each, 45.8 s).
            TimeTrim("diagonal zigzag, nothing cuts", () => Drawing(DiagonalZigzag()), P(500, 500));
        }

        // A line across all 8000 sides would be a trim with 8000 cuts, which takes 17 s with or without the check for a polyline
        // meeting itself; this one crosses the first ten.
        [Fact]
        [Trait("Category", "Timing")]
        public void Trim_OfADiagonalZigzagOf8000SidesAndALineAcrossItsFirstSides_TakesUnderASecond()
        {
            TimeTrim(
                "diagonal zigzag, a line across its first sides",
                () => Drawing(DiagonalZigzag(), Line(499.9, 500.1, 500.1, 499.9)),
                P(500, 500)
            );
        }
    }
}
