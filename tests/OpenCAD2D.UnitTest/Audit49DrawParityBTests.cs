using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Draw parity fixes from audit49 package dr49b (rows 3, 5, 6, 7, 8, 9, 11 and DIVIDE/MEASURE/SKETCH of row 12),
    /// each verified against headless AutoCAD 2021 (<c>accoreconsole.exe</c>).
    /// </summary>
    public sealed class Audit49DrawParityBTests : IDisposable
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        private static List<GeoPoint2> PointPositions(CadDocument document) =>
            All<DxfDBPoint>(document.ModelSpace).Select(p => new GeoPoint2(p.Position.X, p.Position.Y)).ToList();

        private static string LastHandle(CadDocument document) =>
            document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;

        private static string LispValue(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static object LispGet(CadCommandSession session, string name)
        {
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            return variable.ValueForLisp(session);
        }

        private static bool LispSet(CadCommandSession session, string name, object value)
        {
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            return variable.SetFromLisp(session, value);
        }

        #region Row 3 - MEASURE exact multiple and DIVIDE/MEASURE Previous selection

        [Fact]
        public void Row3_Measure_ExactMultiple_PlacesPointAtEnd_OnOpenAndClosedCurves_AndFromEnd()
        {
            // AutoCAD 2021 (13-final-verify.utf8.txt:67-108): LINE (0,0)-(20,0) step 20 -> 1 POINT at (20,0);
            // LINE (0,10)-(20,10) step 5 -> 4 POINTs at (5,10),(10,10),(15,10),(20,10).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "MEASURE", P(2, 0), "20");
            List<GeoPoint2> pts = PointPositions(document);
            Assert.Single(pts);
            Assert.True(pts[0].DistanceTo(P(20, 0)) <= Tol.EqualPoint);

            document = Blank();
            session = Start(document, "LINE", P(0, 10), P(20, 10), Enter);
            Run(session, "MEASURE", P(2, 10), "5");
            pts = PointPositions(document);
            Assert.Equal(4, pts.Count);
            Assert.True(pts[0].DistanceTo(P(5, 10)) <= Tol.EqualPoint);
            Assert.True(pts[1].DistanceTo(P(10, 10)) <= Tol.EqualPoint);
            Assert.True(pts[2].DistanceTo(P(15, 10)) <= Tol.EqualPoint);
            Assert.True(pts[3].DistanceTo(P(20, 10)) <= Tol.EqualPoint);

            // AutoCAD 2021 (dr49b-acad-probe.utf8.txt M1a/M1b): fromEnd step 5 -> 4 points incl. (0,0); step 20 -> (0,10).
            document = Blank();
            session = Start(document, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "MEASURE", P(18, 0), "5");
            pts = PointPositions(document);
            Assert.Equal(4, pts.Count);
            Assert.Contains(pts, p => p.DistanceTo(P(0, 0)) <= Tol.EqualPoint);

            document = Blank();
            session = Start(document, "LINE", P(0, 10), P(20, 10), Enter);
            Run(session, "MEASURE", P(18, 10), "20");
            pts = PointPositions(document);
            Assert.Single(pts);
            Assert.True(pts[0].DistanceTo(P(0, 10)) <= Tol.EqualPoint);

            // AutoCAD 2021 (dr49b-acad-probe.utf8.txt M1c/M1d): closed RECTANG perimeter 40, step 10 -> 4 pts, step 40 -> 1 pt.
            document = Blank();
            session = Start(document, "RECTANG", P(0, 20), P(10, 30));
            Run(session, "MEASURE", P(5, 20), "10");
            pts = PointPositions(document);
            Assert.Equal(4, pts.Count);
            Assert.True(pts[3].DistanceTo(P(0, 20)) <= Tol.EqualPoint);

            document = Blank();
            session = Start(document, "RECTANG", P(20, 20), P(30, 30));
            Run(session, "MEASURE", P(25, 20), "40");
            pts = PointPositions(document);
            Assert.Single(pts);
            Assert.True(pts[0].DistanceTo(P(20, 20)) <= Tol.EqualPoint);

            // Block alignment at exact end of open line should not throw and should place all 4 aligned blocks.
            document = Blank();
            session = Start(document, "LINE", P(0, 0), P(0, 2), Enter);
            Run(session, "-BLOCK", "MBLK", P(0, 0), new[] { LastHandle(document) }, Enter);
            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "MEASURE", P(2, 0), "B", "MBLK", "Y", "5");
            List<DxfBlockReference> inserts = All<DxfBlockReference>(document.ModelSpace);
            Assert.Equal(4, inserts.Count);
            Assert.True(
                new GeoPoint2(inserts[3].Position.X, inserts[3].Position.Y).DistanceTo(P(20, 0)) <= Tol.EqualPoint
            );
        }

        [Fact]
        public void Row3_DivideAndMeasure_SetPreviousSelectionSet_ToCreatedObjects()
        {
            // AutoCAD 2021 (12-verify-hypotheses.utf8.txt:560-608; dr49b-acad-probe.utf8.txt M1a/M1f/M1g).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "DIVIDE", P(2, 0), "4");

            List<string> expectedDivide = All<DxfDBPoint>(document.ModelSpace).Select(p => p.Handle).ToList();
            Assert.Equal(3, expectedDivide.Count);
            Assert.Equal(expectedDivide, session.PreviousSelection);
            Assert.Equal("3", LispValue(session, "(sslength (ssget \"_P\"))"));

            // MEASURE too long leaves Previous selection unchanged.
            Run(session, "MEASURE", P(2, 0), "25");
            Assert.Contains("Object isn't that long.", session.History);
            Assert.Equal(expectedDivide, session.PreviousSelection);

            // MEASURE placing 4 points replaces Previous selection with the 4 new points.
            Run(session, "LINE", P(0, 10), P(20, 10), Enter);
            Run(session, "MEASURE", P(2, 10), "5");
            List<string> expectedMeasure = All<DxfDBPoint>(document.ModelSpace).Skip(3).Select(p => p.Handle).ToList();
            Assert.Equal(4, expectedMeasure.Count);
            Assert.Equal(expectedMeasure, session.PreviousSelection);
            Assert.Equal("4", LispValue(session, "(sslength (ssget \"_P\"))"));
        }

        #endregion

        #region Row 5 - DONUT with DONUTID/DONUTOD, swap, PLINEGEN

        [Fact]
        public void Row5_Donut_SystemVariables_SwapWhenInsideExceedsOutside_AndRespectsPlinegen()
        {
            // AutoCAD 2021 (04-spline-donut-point.utf8.txt:363-414; dr49b-acad-probe.utf8.txt M2).
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Assert.Equal(0.5, Convert.ToDouble(LispGet(session, "DONUTID"), CultureInfo.InvariantCulture), 9);
            Assert.Equal(1.0, Convert.ToDouble(LispGet(session, "DONUTOD"), CultureInfo.InvariantCulture), 9);

            // Valid and invalid bounds on DONUTID and DONUTOD.
            Assert.True(LispSet(session, "DONUTID", 0.0));
            Assert.False(LispSet(session, "DONUTID", -1.0));
            Assert.False(LispSet(session, "DONUTOD", 0.0));
            Assert.False(LispSet(session, "DONUTOD", -1.0));
            Assert.True(LispSet(session, "DONUTID", 0.5));

            Run(session, "SETVAR", "DONUTID", "-1");
            Assert.False(session.IsRunning);
            Assert.Equal("Cannot set DONUTID to that value.", session.History.Last());

            Run(session, "SETVAR", "DONUTOD", "0");
            Assert.False(session.IsRunning);
            Assert.Equal("Cannot set DONUTOD to that value.", session.History.Last());

            // Inside > Outside swaps and stores DONUTID=4, DONUTOD=10 even when exiting at center prompt.
            Run(session, "DONUT", "10", "4", Enter);
            Assert.Equal(4.0, Convert.ToDouble(LispGet(session, "DONUTID"), CultureInfo.InvariantCulture), 9);
            Assert.Equal(10.0, Convert.ToDouble(LispGet(session, "DONUTOD"), CultureInfo.InvariantCulture), 9);

            Run(session, "DONUT");
            Assert.Equal("Specify inside diameter of donut <4.0000>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify outside diameter of donut <10.0000>:", session.PromptText);
            Run(session, Esc);

            // PLINEGEN=1 sets Plinegen on created donuts (12-verify-hypotheses.utf8.txt:242-260).
            Run(session, "SETVAR", "PLINEGEN", "1");
            Run(session, "DONUT", "4", "10", P(0, 90), Enter);
            DxfPolyline donut = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(donut.Closed);
            Assert.True(donut.Plinegen);
            Assert.Equal(3.0, donut.ConstantWidth, 9);
        }

        #endregion

        #region Row 6 - PLINE Undo after Width/Halfwidth and Arc Radius 0

        [Fact]
        public void Row6_Pline_UndoAfterWidth_RestoresWidthAndPlinewid_LikeAutoCad2021()
        {
            // Case 1 (12-verify-hypotheses.utf8.txt:132-166): PLINEWID=2 -> 0,30 -> 10,30 -> W 6 8 -> 20,30 -> U -> 30,30.
            // Remaining segment 0 had uniform initial width 2, so U restores PLINEWID=2 and next segment width 2.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SETVAR", "PLINEWID", "2");
            Run(session, "PLINE", P(0, 30), P(10, 30), "W", "6", "8", P(20, 30), "U", P(30, 30), Enter);

            Assert.Equal(2.0, document.Database.Plinewid, 9);
            DxfPolyline p1 = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(3, p1.NumberOfVertices);
            Assert.Equal(2.0, p1.GetStartWidthAt(0), 9);
            Assert.Equal(2.0, p1.GetEndWidthAt(0), 9);
            Assert.Equal(2.0, p1.GetStartWidthAt(1), 9);
            Assert.Equal(2.0, p1.GetEndWidthAt(1), 9);

            // Case 2 (dr49b-acad-probe3.utf8.txt M3-D2 / 10-followups.utf8.txt): once an earlier remaining segment
            // has custom width (W 4 6), U resets active width and PLINEWID to 0.
            document = Blank();
            session = Start(document, "SETVAR", "PLINEWID", "2");
            Run(
                session,
                "PLINE",
                P(0, 60),
                "W",
                "4",
                "6",
                P(10, 60),
                "W",
                "8",
                "10",
                P(20, 60),
                P(30, 60),
                "U",
                P(40, 60),
                Enter
            );
            Assert.Equal(0.0, document.Database.Plinewid, 9);
            DxfPolyline p2 = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(4, p2.NumberOfVertices);
            Assert.Equal(4.0, p2.GetStartWidthAt(0), 9);
            Assert.Equal(6.0, p2.GetEndWidthAt(0), 9);
            Assert.Equal(8.0, p2.GetStartWidthAt(1), 9);
            Assert.Equal(10.0, p2.GetEndWidthAt(1), 9);
            Assert.Equal(0.0, p2.GetStartWidthAt(2), 9);
            Assert.Equal(0.0, p2.GetEndWidthAt(2), 9);

            // Case 3 (dr49b-acad-probe3.utf8.txt M3-H): Halfwidth on first segment then Undo restores initial PLINEWID=2.
            document = Blank();
            session = Start(document, "SETVAR", "PLINEWID", "2");
            Run(session, "PLINE", P(0, 100), "H", "3", "4", P(10, 100), "U", P(20, 100), Enter);
            Assert.Equal(2.0, document.Database.Plinewid, 9);
            DxfPolyline p3 = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(2.0, p3.GetStartWidthAt(0), 9);
            Assert.Equal(2.0, p3.GetEndWidthAt(0), 9);
        }

        [Fact]
        public void Row6_Pline_ArcRadiusZero_WritesNonzeroAndRepromptsRadius()
        {
            // AutoCAD 2021 (12-verify-hypotheses.utf8.txt:183-199).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINE", P(0, 50), "A", "R", "0");

            Assert.True(session.IsRunning);
            Assert.Equal("Value must be nonzero.", session.History.Last());
            Assert.Equal("Specify radius of arc:", session.PromptText);

            Run(session, "5", P(10, 50), "CL");
            Assert.False(session.IsRunning);
            DxfPolyline arc = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(arc.Closed);
            Assert.Equal(1.0, arc.GetBulgeAt(0), 6);
        }

        #endregion

        #region Row 7 - CIRCLE Ttr typed _TAN/TAN headless

        [Fact]
        public void Row7_Circle_Ttr_AcceptsTypedTanPrefixHeadless()
        {
            // AutoCAD 2021 (07-pline-circle-spline-fixups.utf8.txt:137-148, 200).
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Assert.Null(session.TypedWordTaker);

            Run(session, "LINE", P(100, 0), P(120, 0), Enter);
            Run(session, "LINE", P(100, 0), P(100, 20), Enter);

            Run(session, "CIRCLE", "_TTR", "_TAN");
            Assert.True(session.IsRunning);
            Assert.Equal("to:", session.PromptText);

            Run(session, "110,0", "TAN");
            Assert.True(session.IsRunning);
            Assert.Equal("to:", session.PromptText);

            Run(session, "100,10", "5");
            Assert.False(session.IsRunning);

            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Assert.True(new GeoPoint2(circle.Center.X, circle.Center.Y).DistanceTo(P(105, 5)) <= Tol.EqualPoint);
            Assert.Equal(5.0, circle.Radius, 9);
        }

        #endregion

        #region Row 8 - PDMODE invalid bitmasks refused

        [Theory]
        [InlineData(5)]
        [InlineData(10)]
        [InlineData(31)]
        [InlineData(37)]
        [InlineData(63)]
        [InlineData(69)]
        [InlineData(95)]
        public void Row8_Pdmode_RefusesInvalidBitmasks_InSetvarAndLisp(int bad)
        {
            // AutoCAD 2021 (13-final-verify.utf8.txt:333-339; dr49b-acad-probe.utf8.txt M4).
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Assert.False(LispSet(session, "PDMODE", bad));
            Assert.Equal(0, document.Database.Pdmode);

            Run(session, "SETVAR", "PDMODE", bad.ToString(CultureInfo.InvariantCulture));
            Assert.False(session.IsRunning);
            Assert.Equal("Cannot set PDMODE to that value.", session.History.Last());
            Assert.Equal(0, document.Database.Pdmode);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(4)]
        [InlineData(32)]
        [InlineData(34)]
        [InlineData(36)]
        [InlineData(64)]
        [InlineData(68)]
        [InlineData(96)]
        [InlineData(100)]
        public void Row8_Pdmode_AcceptsValidBitmasks(int good)
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Assert.True(LispSet(session, "PDMODE", good));
            Assert.Equal(good, document.Database.Pdmode);
        }

        #endregion

        #region Row 9 - -BOUNDARY Advanced Boundary set and HPBOUND

        [Fact]
        public void Row9_BoundaryTyped_AdvancedBoundarySet_AndHpboundVariable()
        {
            // Two disjoint squares: left [0..100, 0..100] and right [200..300, 0..100].
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "RECTANG", P(0, 0), P(100, 100));
            string leftHandle = LastHandle(document);
            Run(session, "RECTANG", P(200, 0), P(300, 100));

            // HPBOUND defaults to 1 (Polyline), accepts 0 (Region) and 1, refuses 2.
            Assert.Equal(1, Convert.ToInt32(LispGet(session, "HPBOUND"), CultureInfo.InvariantCulture));
            Assert.False(LispSet(session, "HPBOUND", 2));
            Assert.False(LispSet(session, "HPBOUND", -1));

            Run(session, "-BOUNDARY", "A");
            Assert.Equal("Enter an option [Boundary set/Island detection/Object type]:", session.PromptText);

            // Boundary set -> New selects only the left rectangle.
            Run(session, "B");
            Assert.Equal("Specify candidate set for boundary [New/Everything] <Everything>:", session.PromptText);
            Run(session, "N", new[] { leftHandle }, Enter);
            Assert.Equal("Enter an option [Boundary set/Island detection/Object type]:", session.PromptText);

            // Object type -> Region updates HPBOUND to 0.
            Run(session, "O", "R");
            Assert.Equal(0, Convert.ToInt32(LispGet(session, "HPBOUND"), CultureInfo.InvariantCulture));
            Run(session, Enter);

            // Picking inside right square fails because it is not in the boundary set.
            Run(session, P(250, 50));
            Assert.Contains("Valid hatch boundary not found.", session.History);

            // Picking inside left square creates a REGION (since HPBOUND = 0).
            Run(session, P(50, 50), Enter);
            Assert.Contains("BOUNDARY created 1 region", session.History);
            Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e => e.DxfName == "REGION");

            // Setting HPBOUND = 1 switches -BOUNDARY back to Polyline.
            Assert.True(LispSet(session, "HPBOUND", 1));
            Run(session, "-BOUNDARY", "A", "O");
            Assert.Equal("Enter type of boundary object [Region/Polyline] <Polyline>:", session.PromptText);
            Run(session, Esc);
        }

        #endregion

        #region Row 11 - POLYGON first vertex when radius is typed

        [Fact]
        public void Row11_Polygon_TypedRadius_PlacesFirstVertexAtTopOrTopLeft_LikeAutoCad2021()
        {
            // AutoCAD 2021 (12-verify-hypotheses.utf8.txt:57-125; dr49b-acad-probe.utf8.txt M6).
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // N=3 Inscribed R=10 at (0,0) -> vertex 0 at (0, 10) (+90 deg).
            Run(session, "POLYGON", "3", P(0, 0), "I", "10");
            DxfPolyline triI = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.True(triI.GetPoint2dAt(0).DistanceTo(P(0, 10)) <= Tol.EqualPoint);

            // N=3 Circumscribed R=10 at (30,0) -> vertex 0 at (30, 20) (+90 deg).
            Run(session, "POLYGON", "3", P(30, 0), "C", "10");
            DxfPolyline triC = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.True(triC.GetPoint2dAt(0).DistanceTo(P(30, 20)) <= Tol.EqualPoint);

            // N=4 Inscribed R=10 at (60,0) -> vertex 0 at (60 - 10/sqrt(2), +10/sqrt(2)) (+135 deg).
            Run(session, "POLYGON", "4", P(60, 0), "I", "10");
            DxfPolyline sqI = All<DxfPolyline>(document.ModelSpace).Last();
            double d = 10.0 / Math.Sqrt(2.0);
            Assert.True(sqI.GetPoint2dAt(0).DistanceTo(P(60 - d, d)) <= Tol.EqualPoint);

            // N=4 Circumscribed R=10 at (90,0) -> vertex 0 at (80, 10) (+135 deg).
            Run(session, "POLYGON", "4", P(90, 0), "C", "10");
            DxfPolyline sqC = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.True(sqC.GetPoint2dAt(0).DistanceTo(P(80, 10)) <= Tol.EqualPoint);

            // N=5 Inscribed R=10 at (0,130) -> vertex 0 at (0, 140) (+90 deg).
            Run(session, "POLYGON", "5", P(0, 130), "I", "10");
            DxfPolyline pentI = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.True(pentI.GetPoint2dAt(0).DistanceTo(P(0, 140)) <= Tol.EqualPoint);

            // N=6 Inscribed R=10 at (150,0) -> vertex 0 at (145, 5*sqrt(3)) (+120 deg).
            Run(session, "POLYGON", "6", P(150, 0), "I", "10");
            DxfPolyline hexI = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.True(hexI.GetPoint2dAt(0).DistanceTo(P(145, 5 * Math.Sqrt(3.0))) <= Tol.EqualPoint);

            // N=6 Circumscribed R=10 at (0,120) -> vertex 0 at (-10/sqrt(3), 130) (+120 deg).
            Run(session, "POLYGON", "6", P(0, 120), "C", "10");
            DxfPolyline hexC = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.True(hexC.GetPoint2dAt(0).DistanceTo(P(-10.0 / Math.Sqrt(3.0), 130)) <= Tol.EqualPoint);
        }

        #endregion

        #region Row 12 (DIVIDE/MEASURE/SKETCH part)

        [Fact]
        public void Row12_DivideAndMeasure_UnsupportedObject_WritesInvalidSuffix()
        {
            // AutoCAD 2021 (09-divide-measure-boundary-region-sketch.utf8.txt:345, 382).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "RAY", P(0, 0), P(10, 0), Enter);

            Run(session, "DIVIDE", P(5, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("Cannot divide that object.*Invalid*", session.History.Last());

            Run(session, "MEASURE", P(5, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("Cannot measure that object.*Invalid*", session.History.Last());
        }

        [Fact]
        public void Row12_Sketch_InteractiveEnter_AsksSpecifySketch_AndWritesNothingRecorded()
        {
            // AutoCAD 2021 (09-divide-measure-boundary-region-sketch.utf8.txt:632-635; dr49b-acad-sketch2.utf8.txt S1).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SKETCH", Enter);

            Assert.True(session.IsRunning);
            Assert.Equal("Specify sketch:", session.PromptText);

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("Nothing recorded.", session.History.Last());
        }

        [Fact]
        public void Row12_Sketch_LispClassicMode_UsesRecordIncrementAndClassicPrompt()
        {
            // AutoCAD 2021 (11-measure-lisp-and-pline-undo.utf8.txt:358-388; dr49b-acad-sketch2.utf8.txt S2).
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            session.Feed("(command \"_.SKETCH\" 0.5 \"X\")");
            Assert.Equal(0.5, document.Database.Sketchinc, 9);
            Assert.Contains("Nothing recorded.", session.History);

            // Classic mode with Pen down, points, Pen up, eXit records lines.
            session.Feed("(command \"_.SKETCH\" 1.0 \"P\" '(0.0 0.0) '(3.0 0.0) '(6.0 2.0) \"P\" \"X\")");
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
        }

        #endregion
    }
}
