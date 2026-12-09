using System;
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
    /// Parity fixes from audit58 package dv58c (rows H1 display, H7, H8, M3, M4 and L3), each verified against
    /// headless AutoCAD 2021 (<c>accoreconsole.exe</c>).
    /// </summary>
    public sealed class Audit58PointDivideRevcloudTests : IDisposable
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        private static CadDocument SinglePoint(int pdmode, double pdsize, GeoPoint3 at, double rotation = 0.0)
        {
            var database = new DxfDatabase("AC1027") { Pdmode = pdmode, Pdsize = pdsize };
            var point = new DxfDBPoint(at);

            if (rotation != 0.0)
            {
                point.EcsRotation = rotation;
            }

            database.ModelSpace.AppendEntity(point);
            return CadDocument.From(database, "point-h1.dxf");
        }

        private static DisplayBox DrawnBounds(CadDocument document)
        {
            DisplayBox box = DisplayBox.Empty;

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                DisplayBox b = item.Bounds;

                if (!b.IsEmpty)
                {
                    box = box.Add(b.MinX, b.MinY).Add(b.MaxX, b.MaxY);
                }
            }

            return box;
        }

        private static List<GeoPoint2> PointPositions(CadDocument document) =>
            All<DxfDBPoint>(document.ModelSpace).Select(p => new GeoPoint2(p.Position.X, p.Position.Y)).ToList();

        private static string LastHandle(CadDocument document) =>
            document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;

        #region H1 - POINT display symbol sizes for PDSIZE > 0 and PDSIZE <= 0

        [Fact]
        public void H1_PointDisplay_PositivePdsize_MatchesAutoCad2021ArmAndFrameSizes()
        {
            // AutoCAD 2021 (05-deep-verify.utf8.txt:92-300; probe1.utf8.txt H1A):
            // PDSIZE=10 at (100,200):
            //   PDMODE=2  (+):      MIN=(90,190)       MAX=(110,210)        (arm = PDSIZE = 10)
            //   PDMODE=3  (x):      MIN=(92.9289,192.9289) MAX=(107.0711,207.0711) (arm = PDSIZE = 10 -> +/- 10/sqrt(2))
            //   PDMODE=3  ROT=45:   MIN=(90,190)       MAX=(110,210)
            //   PDMODE=4  (tick):   MIN=(100,200)      MAX=(100,205)        (height = 0.5*PDSIZE = 5)
            //   PDMODE=32 (circle): MIN=(95,195)       MAX=(105,205)        (radius = 0.5*PDSIZE = 5)
            //   PDMODE=64 (square): MIN=(95,195)       MAX=(105,205)        (half-side = 0.5*PDSIZE = 5)
            //   PDMODE=34 (+ & O):  MIN=(90,190)       MAX=(110,210), circle R=5
            //   PDMODE=99 (x & O & sq): MIN=(92.9289,192.9289) MAX=(107.0711,207.0711)
            var origin = new GeoPoint3(100.0, 200.0, 0.0);

            DisplayBox plus = DrawnBounds(SinglePoint(2, 10.0, origin));
            Assert.True(Math.Abs(plus.MinX - 90.0) <= Tol.EqualPoint, $"PDMODE=2 MinX={plus.MinX}");
            Assert.True(Math.Abs(plus.MaxX - 110.0) <= Tol.EqualPoint, $"PDMODE=2 MaxX={plus.MaxX}");
            Assert.True(Math.Abs(plus.MinY - 190.0) <= Tol.EqualPoint, $"PDMODE=2 MinY={plus.MinY}");
            Assert.True(Math.Abs(plus.MaxY - 210.0) <= Tol.EqualPoint, $"PDMODE=2 MaxY={plus.MaxY}");

            double diag = 10.0 / Math.Sqrt(2.0);
            DisplayBox cross = DrawnBounds(SinglePoint(3, 10.0, origin));
            Assert.True(Math.Abs(cross.MinX - (100.0 - diag)) <= Tol.EqualPoint, $"PDMODE=3 MinX={cross.MinX}");
            Assert.True(Math.Abs(cross.MaxX - (100.0 + diag)) <= Tol.EqualPoint, $"PDMODE=3 MaxX={cross.MaxX}");
            Assert.True(Math.Abs(cross.MinY - (200.0 - diag)) <= Tol.EqualPoint, $"PDMODE=3 MinY={cross.MinY}");
            Assert.True(Math.Abs(cross.MaxY - (200.0 + diag)) <= Tol.EqualPoint, $"PDMODE=3 MaxY={cross.MaxY}");

            DisplayBox crossRot = DrawnBounds(SinglePoint(3, 10.0, origin, Math.PI / 4.0));
            Assert.True(Math.Abs(crossRot.MinX - 90.0) <= Tol.EqualPoint, $"PDMODE=3 ROT=45 MinX={crossRot.MinX}");
            Assert.True(Math.Abs(crossRot.MaxX - 110.0) <= Tol.EqualPoint, $"PDMODE=3 ROT=45 MaxX={crossRot.MaxX}");

            DisplayBox tick = DrawnBounds(SinglePoint(4, 10.0, origin));
            Assert.True(Math.Abs(tick.MinX - 100.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs(tick.MaxX - 100.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs(tick.MinY - 200.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs(tick.MaxY - 205.0) <= Tol.EqualPoint);

            DisplayBox circle = DrawnBounds(SinglePoint(32, 10.0, origin));
            Assert.True(Math.Abs(circle.MinX - 95.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs(circle.MaxX - 105.0) <= Tol.EqualPoint);

            DisplayBox square = DrawnBounds(SinglePoint(64, 10.0, origin));
            Assert.True(Math.Abs(square.MinX - 95.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs(square.MaxX - 105.0) <= Tol.EqualPoint);

            CadDocument comboDoc = SinglePoint(34, 10.0, origin);
            IReadOnlyList<DisplayItem2> comboItems = comboDoc.GetDisplay(comboDoc.ModelSpace).Items;
            DisplayArc2 comboCircle = Assert.IsType<DisplayArc2>(comboItems.Single(i => i is DisplayArc2));
            Assert.True(Math.Abs(comboCircle.Radius - 5.0) <= Tol.EqualPoint);
            DisplayBox combo = DrawnBounds(comboDoc);
            Assert.True(Math.Abs(combo.MinX - 90.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs(combo.MaxX - 110.0) <= Tol.EqualPoint);

            DisplayBox all = DrawnBounds(SinglePoint(99, 10.0, origin));
            Assert.True(Math.Abs(all.MinX - (100.0 - diag)) <= Tol.EqualPoint);
            Assert.True(Math.Abs(all.MaxX - (100.0 + diag)) <= Tol.EqualPoint);
        }

        [Fact]
        public void H1_PointDisplay_RelativeAndZeroPdsize_UsesHalfPercentForCircleSquareTickAndFullPercentForPlus()
        {
            // AutoCAD 2021 (07-final-verify.utf8.txt:851-920; probe1.utf8.txt H1B):
            // ViewHeight = 1000:
            //   PDSIZE=0  (5%):   PDMODE=2 arm = 25 (total 50 = 5%), PDMODE=3 diag = 25/sqrt(2),
            //                     PDMODE=4 tick = 12.5, PDMODE=32 R = 12.5, PDMODE=64 half = 12.5.
            //   PDSIZE=-10 (10%): PDMODE=2 arm = 50 (total 100 = 10%), PDMODE=3 diag = 50/sqrt(2),
            //                     PDMODE=4 tick = 25, PDMODE=32 R = 25, PDMODE=64 half = 25.
            var origin = new GeoPoint3(0.0, 0.0, 0.0);

            void CheckRelative(
                int pdmode,
                double pdsize,
                double expectedHalfX,
                double expectedMinY,
                double expectedMaxY
            )
            {
                CadDocument doc = SinglePoint(pdmode, pdsize, origin);
                doc.PointViewHeight = 1000.0;
                DisplayBox box = DrawnBounds(doc);
                Assert.True(
                    Math.Abs(box.MaxX - expectedHalfX) <= Tol.EqualPoint,
                    $"PDMODE={pdmode} PDSIZE={pdsize} MaxX={box.MaxX}, expected {expectedHalfX}"
                );
                Assert.True(
                    Math.Abs(box.MinY - expectedMinY) <= Tol.EqualPoint,
                    $"PDMODE={pdmode} PDSIZE={pdsize} MinY={box.MinY}, expected {expectedMinY}"
                );
                Assert.True(
                    Math.Abs(box.MaxY - expectedMaxY) <= Tol.EqualPoint,
                    $"PDMODE={pdmode} PDSIZE={pdsize} MaxY={box.MaxY}, expected {expectedMaxY}"
                );
            }

            double d5 = 25.0 / Math.Sqrt(2.0);
            CheckRelative(2, 0.0, 25.0, -25.0, 25.0);
            CheckRelative(3, 0.0, d5, -d5, d5);
            CheckRelative(4, 0.0, 0.0, 0.0, 12.5);
            CheckRelative(32, 0.0, 12.5, -12.5, 12.5);
            CheckRelative(64, 0.0, 12.5, -12.5, 12.5);

            double d10 = 50.0 / Math.Sqrt(2.0);
            CheckRelative(2, -10.0, 50.0, -50.0, 50.0);
            CheckRelative(3, -10.0, d10, -d10, d10);
            CheckRelative(4, -10.0, 0.0, 0.0, 25.0);
            CheckRelative(32, -10.0, 25.0, -25.0, 25.0);
            CheckRelative(64, -10.0, 25.0, -25.0, 25.0);
        }

        #endregion

        #region H7 - MEASURE start-end choice by arc-length along open curve

        [Fact]
        public void H7_Measure_HookPolyline_ChoosesStartEndByArcLengthNotEuclideanDistance()
        {
            // AutoCAD 2021 (05-deep-verify.utf8.txt:682, 713-724; probe2.utf8.txt:62-71):
            // Hook polyline (0,0)-(50,0)-(50,20)-(5,20)-(5,2), total length 133.
            // Pick at (5,0): arc dist 5 from start vs 128 from end (Euclidean dist 2 to end < 5 to start)
            //   -> measures from START: (30,0), (50,10), (30,20), (5,15).
            // Pick at (5,5): arc dist 130 from start vs 3 from end
            //   -> measures from END: (17,20), (47,20), (43,0), (13,0).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PLINE",
                P(0, 0),
                P(50, 0),
                P(50, 20),
                P(5, 20),
                P(5, 2),
                Enter
            );

            Run(session, "MEASURE", P(5, 0), "30");
            List<GeoPoint2> fromStart = PointPositions(document);
            Assert.Equal(4, fromStart.Count);
            Assert.True(fromStart[0].DistanceTo(P(30, 0)) <= Tol.EqualPoint, $"pt0={fromStart[0]}");
            Assert.True(fromStart[1].DistanceTo(P(50, 10)) <= Tol.EqualPoint, $"pt1={fromStart[1]}");
            Assert.True(fromStart[2].DistanceTo(P(30, 20)) <= Tol.EqualPoint, $"pt2={fromStart[2]}");
            Assert.True(fromStart[3].DistanceTo(P(5, 15)) <= Tol.EqualPoint, $"pt3={fromStart[3]}");

            document = Blank();
            session = Start(document, "PLINE", P(0, 0), P(50, 0), P(50, 20), P(5, 20), P(5, 2), Enter);
            Run(session, "MEASURE", P(5, 5), "30");
            List<GeoPoint2> fromEnd = PointPositions(document);
            Assert.Equal(4, fromEnd.Count);
            Assert.Contains(fromEnd, p => p.DistanceTo(P(17, 20)) <= Tol.EqualPoint);
            Assert.Contains(fromEnd, p => p.DistanceTo(P(47, 20)) <= Tol.EqualPoint);
            Assert.Contains(fromEnd, p => p.DistanceTo(P(43, 0)) <= Tol.EqualPoint);
            Assert.Contains(fromEnd, p => p.DistanceTo(P(13, 0)) <= Tol.EqualPoint);
        }

        [Fact]
        public void H7_Measure_OpenLoopPolyline_AndLineMidpoint_ChooseEndByArcLength()
        {
            // AutoCAD 2021 (probe1.utf8.txt:328-351):
            // Open LWPOLYLINE (70=0) with start==end: (0,0)-(10,0)-(10,10)-(0,10)-(0,0).
            // Pick at (2,0) step 7 -> from start: (7,0), (10,4), (9,10), (2,10), (0,5).
            // Pick at (0,2) step 7 -> from end:   (0,7), (4,10), (10,9), (10,2), (5,0).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PLINE",
                P(0, 0),
                P(10, 0),
                P(10, 10),
                P(0, 10),
                P(0, 0),
                Enter
            );
            DxfPolyline pl = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.False(pl.Closed);

            Run(session, "MEASURE", P(2, 0), "7");
            List<GeoPoint2> fwd = PointPositions(document);
            Assert.Equal(5, fwd.Count);
            Assert.True(fwd[0].DistanceTo(P(7, 0)) <= Tol.EqualPoint, $"fwd[0]={fwd[0]}");
            Assert.True(fwd[4].DistanceTo(P(0, 5)) <= Tol.EqualPoint, $"fwd[4]={fwd[4]}");

            document = Blank();
            session = Start(document, "PLINE", P(0, 0), P(10, 0), P(10, 10), P(0, 10), P(0, 0), Enter);
            Run(session, "MEASURE", P(0, 2), "7");
            List<GeoPoint2> rev = PointPositions(document);
            Assert.Equal(5, rev.Count);
            Assert.True(rev[0].DistanceTo(P(0, 7)) <= Tol.EqualPoint, $"rev[0]={rev[0]}");
            Assert.True(rev[4].DistanceTo(P(5, 0)) <= Tol.EqualPoint, $"rev[4]={rev[4]}");

            // AutoCAD 2021 (probe2.utf8.txt:76-85): exact midpoint on LINE (0,0)-(20,0) step 7 -> (13,0) and (6,0).
            document = Blank();
            session = Start(document, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "MEASURE", P(10, 0), "7");
            List<GeoPoint2> mid = PointPositions(document);
            Assert.Equal(2, mid.Count);
            Assert.Contains(mid, p => p.DistanceTo(P(13, 0)) <= Tol.EqualPoint);
            Assert.Contains(mid, p => p.DistanceTo(P(6, 0)) <= Tol.EqualPoint);
        }

        #endregion

        #region H8 - REVCLOUD Object honors DELOBJ

        [Fact]
        public void H8_RevcloudObject_HonorsDelobjZeroAndNonZero_IncludingLockedLayerWhenDelobjZero()
        {
            // AutoCAD 2021 (07-final-verify.utf8.txt:711-815):
            // DELOBJ=0 keeps original circle; DELOBJ in {1, 2, 3, -1, -2, -3} erases it.
            foreach (int delobj in new[] { 0, 1, 2, 3, -1, -2, -3 })
            {
                CadDocument document = Blank();
                CadCommandSession session = Start(
                    document,
                    "SETVAR",
                    "DELOBJ",
                    delobj.ToString(),
                    "CIRCLE",
                    P(0, 0),
                    "10",
                    "REVCLOUDARCVARIANCE",
                    "0",
                    "REVCLOUD",
                    "A",
                    "5",
                    "O",
                    P(10, 0),
                    "N"
                );

                Assert.False(session.IsRunning);
                Assert.Single(All<DxfPolyline>(document.ModelSpace));

                if (delobj == 0)
                {
                    Assert.Single(All<DxfCircle>(document.ModelSpace));
                }
                else
                {
                    Assert.Empty(All<DxfCircle>(document.ModelSpace));
                }
            }

            // AutoCAD 2021 (probe2.utf8.txt:138-178): with DELOBJ=0, source on locked layer is allowed and kept;
            // with DELOBJ=3, source on locked layer is refused with "Object on locked layer.".
            CadDocument lockedDoc = Blank();
            CadCommandSession lockedSession = Start(
                lockedDoc,
                "-LAYER",
                "N",
                "LOCKME",
                "S",
                "LOCKME",
                Enter,
                "LINE",
                P(0, 0),
                P(30, 0),
                Enter,
                "-LAYER",
                "S",
                "0",
                "LO",
                "LOCKME",
                Enter
            );

            Run(
                lockedSession,
                "SETVAR",
                "DELOBJ",
                "0",
                "REVCLOUDARCVARIANCE",
                "0",
                "REVCLOUD",
                "A",
                "5",
                "O",
                P(10, 0),
                "N"
            );
            Assert.False(lockedSession.IsRunning);
            Assert.Single(All<DxfLine>(lockedDoc.ModelSpace));
            DxfPolyline made = Assert.Single(All<DxfPolyline>(lockedDoc.ModelSpace));
            Assert.Equal("0", made.Layer);

            string lockedLineHandle = All<DxfLine>(lockedDoc.ModelSpace).Single().Handle;
            Run(lockedSession, "SETVAR", "DELOBJ", "3", "REVCLOUD", "O", new[] { lockedLineHandle });
            Assert.True(lockedSession.IsRunning);
            Assert.Contains("Object on locked layer.", lockedSession.History);
            Run(lockedSession, Esc);
        }

        #endregion

        #region M3 - DIVIDE and MEASURE edge cases

        [Fact]
        public void M3_DivideAndMeasure_RejectObjectOnLockedLayer_BeforeTypeCheck()
        {
            // AutoCAD 2021 (05b-revcloud-divide.utf8.txt:63-78; probe1.utf8.txt:479-495):
            // Locked layer prints "The object is on a locked layer." then "*Invalid*" and exits,
            // for both DIVIDE and MEASURE, even on non-dividable entities like TEXT.
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "-LAYER",
                "N",
                "LOCKME",
                "S",
                "LOCKME",
                Enter,
                "LINE",
                P(0, 0),
                P(20, 0),
                Enter,
                "-TEXT",
                P(0, 10),
                "2.5",
                "0",
                "HI",
                "-LAYER",
                "S",
                "0",
                "LO",
                "LOCKME",
                Enter
            );
            string lineHandle = All<DxfLine>(document.ModelSpace).Single().Handle;
            string textHandle = All<DxfDBText>(document.ModelSpace).Single().Handle;

            Run(session, "DIVIDE", new[] { lineHandle });
            Assert.False(session.IsRunning);
            Assert.Equal("The object is on a locked layer.", session.History[session.History.Count - 2]);
            Assert.Equal("*Invalid*", session.History[session.History.Count - 1]);
            Assert.Empty(PointPositions(document));

            Run(session, "MEASURE", new[] { lineHandle });
            Assert.False(session.IsRunning);
            Assert.Equal("The object is on a locked layer.", session.History[session.History.Count - 2]);
            Assert.Equal("*Invalid*", session.History[session.History.Count - 1]);
            Assert.Empty(PointPositions(document));

            Run(session, "DIVIDE", new[] { textHandle });
            Assert.False(session.IsRunning);
            Assert.Equal("The object is on a locked layer.", session.History[session.History.Count - 2]);
            Assert.Equal("*Invalid*", session.History[session.History.Count - 1]);
        }

        [Fact]
        public void M3_Divide_OpenPolylineWithCoincidentEndpoints_PlacesNMinusOnePoints()
        {
            // AutoCAD 2021 (05-deep-verify.utf8.txt:679, 697-708; probe1.utf8.txt:684-693):
            // Open LWPOLYLINE (70=0) with 5 vertices (0,0)-(10,0)-(10,10)-(0,10)-(0,0), DIVIDE 4 -> 3 points only.
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PLINE",
                P(0, 0),
                P(10, 0),
                P(10, 10),
                P(0, 10),
                P(0, 0),
                Enter
            );
            DxfPolyline pl = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.False(pl.Closed);

            Run(session, "DIVIDE", P(5, 0), "4");
            List<GeoPoint2> pts = PointPositions(document);
            Assert.Equal(3, pts.Count);
            Assert.True(pts[0].DistanceTo(P(10, 0)) <= Tol.EqualPoint);
            Assert.True(pts[1].DistanceTo(P(10, 10)) <= Tol.EqualPoint);
            Assert.True(pts[2].DistanceTo(P(0, 10)) <= Tol.EqualPoint);
        }

        [Fact]
        public void M3_DivideAndMeasure_EnterAtSegmentsOrLengthPrompt_WritesErrorAndReprompts()
        {
            // AutoCAD 2021 (05b:119-121; probe1.utf8.txt:631-635; probe2.utf8.txt:96-115):
            // Enter at segments/length prompt does not exit silently; it writes the refusal message and reprompts.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(0, 2), Enter);
            Run(session, "-BLOCK", "MK2", P(0, 0), new[] { LastHandle(document) }, Enter);
            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            string lineHandle = All<DxfLine>(document.ModelSpace).Single().Handle;

            // DIVIDE before Block
            Run(session, "DIVIDE", new[] { lineHandle }, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 2 and 32767, or option keyword.", session.History.Last());
            Assert.Equal("Enter the number of segments or [Block]:", session.PromptText);
            Run(session, "4");
            Assert.False(session.IsRunning);
            Assert.Equal(3, PointPositions(document).Count);

            // DIVIDE after Block
            Run(session, "DIVIDE", new[] { lineHandle }, "B", "MK2", "Y", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 2 and 32767.", session.History.Last());
            Assert.Equal("Enter the number of segments:", session.PromptText);
            Run(session, "2");
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));

            // MEASURE before Block
            Run(session, "MEASURE", new[] { lineHandle }, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Requires numeric distance, two points, or option keyword.", session.History.Last());
            Assert.Equal("Specify length of segment or [Block]:", session.PromptText);
            Run(session, "10");
            Assert.False(session.IsRunning);

            // MEASURE after Block
            Run(session, "MEASURE", new[] { lineHandle }, "B", "MK2", "Y", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Requires numeric distance or two points.", session.History.Last());
            Assert.Equal("Specify length of segment:", session.PromptText);
            Run(session, "10");
            Assert.False(session.IsRunning);
        }

        #endregion

        #region M4 & L3 - PDMODE valid bitmasks (0..105 sweep) and DIVIDE/MEASURE refusal wording

        [Fact]
        public void M4_Pdmode_AcceptsExactlyTheTwentyAutoCadBitmasksIn0To105()
        {
            // AutoCAD 2021 (03-divide-measure-point.utf8.txt:708-741):
            // Exactly 20 valid values in 0..105: 0..4, 32..36, 64..68, 96..100.
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            CadSystemVariable pdmode = session.Registry.FindVariable("PDMODE");
            Assert.NotNull(pdmode);

            var accepted = new List<int>();

            for (int m = 0; m <= 105; m++)
            {
                if (pdmode.SetFromLisp(session, m))
                {
                    accepted.Add(m);
                }
            }

            Assert.Equal(
                new[] { 0, 1, 2, 3, 4, 32, 33, 34, 35, 36, 64, 65, 66, 67, 68, 96, 97, 98, 99, 100 },
                accepted.ToArray()
            );
        }

        [Fact]
        public void L3_DivideAndMeasure_RefuseTextAndPointWithInvalidSuffix()
        {
            // AutoCAD 2021 (03:421,428; probe1.utf8.txt:501-529).
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", P(0, 0), "2.5", "0", "OK", "POINT", P(0, 10));
            string textHandle = All<DxfDBText>(document.ModelSpace).Single().Handle;
            string pointHandle = All<DxfDBPoint>(document.ModelSpace).Single().Handle;

            Run(session, "DIVIDE", new[] { textHandle });
            Assert.Equal("Cannot divide that object.*Invalid*", session.History.Last());

            Run(session, "MEASURE", new[] { textHandle });
            Assert.Equal("Cannot measure that object.*Invalid*", session.History.Last());

            Run(session, "DIVIDE", new[] { pointHandle });
            Assert.Equal("Cannot divide that object.*Invalid*", session.History.Last());

            Run(session, "MEASURE", new[] { pointHandle });
            Assert.Equal("Cannot measure that object.*Invalid*", session.History.Last());
        }

        #endregion

        #region Round 2 - Parsed spline closed fallback, REVCLOUD Object current properties, PDMODE 1 clip cull

        [Fact]
        public void M3_DivideAndMeasure_ParsedSplineWithCoincidentEndsAndFlag70Eq8_TreatedAsClosed()
        {
            // AutoCAD 2021 (REVIEW.md Should-fix 1; accoreconsole p2.raw.txt):
            // Cubic spline (0,0)(10,0)(10,10)(0,10)(0,0), knots 0 0 0 0 0.5 1 1 1 1, parsed from DXF with group 70 = 8:
            // DIVIDE 4 -> 4 points including (0,0): (0,0), (6.97823,1.40932), (7.5,7.5), (1.40919,6.97802).
            // MEASURE 5 picked at 90% of length -> steps from start (0,0), since spline is treated as closed.
            CadDocument MakeParsedSplineDoc()
            {
                var db = new DxfDatabase("AC1027");
                var spline = new DxfSpline(
                    3,
                    false,
                    false,
                    false,
                    new[]
                    {
                        new GeoPoint3(0.0, 0.0, 0.0),
                        new GeoPoint3(10.0, 0.0, 0.0),
                        new GeoPoint3(10.0, 10.0, 0.0),
                        new GeoPoint3(0.0, 10.0, 0.0),
                        new GeoPoint3(0.0, 0.0, 0.0),
                    },
                    new[] { 0.0, 0.0, 0.0, 0.0, 0.5, 1.0, 1.0, 1.0, 1.0 },
                    Array.Empty<double>(),
                    1E-10,
                    1E-10
                );
                db.ModelSpace.AppendEntity(spline);

                string text = db.ToText();
                int splineIdx = text.IndexOf("\nSPLINE\n", StringComparison.Ordinal);
                Assert.True(splineIdx >= 0);
                int flagIdx = text.IndexOf("\n 70\n", splineIdx, StringComparison.Ordinal);
                if (flagIdx < 0)
                {
                    flagIdx = text.IndexOf("\n70\n", splineIdx, StringComparison.Ordinal);
                }
                Assert.True(flagIdx >= 0);
                int valueStart = text.IndexOf('\n', flagIdx + 1) + 1;
                int valueEnd = text.IndexOf('\n', valueStart);
                string edited = text.Substring(0, valueStart) + "8" + text.Substring(valueEnd);

                DxfDatabase parsed = DxfDatabase.Parse(edited);
                return CadDocument.From(parsed, "parsed-spline.dxf");
            }

            CadDocument divDoc = MakeParsedSplineDoc();
            DxfSpline divSpline = Assert.Single(All<DxfSpline>(divDoc.ModelSpace));
            Assert.False(divSpline.Closed);

            CadCommandSession divSession = Start(divDoc, "DIVIDE", new[] { divSpline.Handle }, "4");
            Assert.False(divSession.IsRunning);
            List<GeoPoint2> divPts = PointPositions(divDoc);
            Assert.Equal(4, divPts.Count);
            Assert.True(divPts[0].DistanceTo(P(0, 0)) <= 1E-3, $"pt0={divPts[0]}");
            Assert.True(divPts[1].DistanceTo(P(6.97823, 1.40932)) <= 1E-3, $"pt1={divPts[1]}");
            Assert.True(divPts[2].DistanceTo(P(7.5, 7.5)) <= 1E-3, $"pt2={divPts[2]}");
            Assert.True(divPts[3].DistanceTo(P(1.40919, 6.97802)) <= 1E-3, $"pt3={divPts[3]}");

            CadDocument measDoc = MakeParsedSplineDoc();
            DxfSpline measSpline = Assert.Single(All<DxfSpline>(measDoc.ModelSpace));
            Assert.False(measSpline.Closed);
            double total = measSpline.GetDistanceAtParameter(measSpline.EndParam);
            GeoPoint3 pick90 = measSpline.GetPointAtDist(total * 0.9);
            GeoPoint3 expectedFirst = measSpline.GetPointAtDist(5.0);

            CadCommandSession measSession = Start(measDoc, "MEASURE", P(pick90.X, pick90.Y), "5");
            Assert.False(measSession.IsRunning);
            List<GeoPoint2> measPts = PointPositions(measDoc);
            Assert.True(measPts.Count > 0);
            Assert.True(
                measPts[0].DistanceTo(P(expectedFirst.X, expectedFirst.Y)) <= 1E-3,
                $"first={measPts[0]}, expected start-stepped {expectedFirst}"
            );
        }

        [Fact]
        public void DivideOfANearlyClosedArc_StaysOpen_AndAddsNoPointAtTheStart()
        {
            // An arc is never closed: an arc of radius 100 sweeping 359.95 degrees (ends 0.0873 mm apart) divided in 4
            // gives 3 points, not 4 with one at the start.
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfArc(GeoPoint3.Origin, 100.0, 0.0, 359.95 * Math.PI / 180.0));
            CadDocument document = CadDocument.From(db, "near-closed-arc.dxf");
            DxfArc arc = Assert.Single(All<DxfArc>(document.ModelSpace));

            CadCommandSession session = Start(document, "DIVIDE", new[] { arc.Handle }, "4");

            Assert.False(session.IsRunning);
            Assert.Equal(3, PointPositions(document).Count);
        }

        [Fact]
        public void H8_RevcloudObject_UsesCurrentLayerAndColor_ForAllDelobjValues_WhileModifyKeepsCloudProperties()
        {
            // AutoCAD 2021 (REVIEW.md Should-fix 2, p4/p5; probe3.utf8.txt:74, 112, 148, 169):
            // REVCLOUD Object puts the new cloud on the CURRENT layer and CECOLOR (ByLayer by default) for both
            // DELOBJ=0 and DELOBJ!=0 (1, 3, -1), on both circles and closed LWPOLYLINEs.
            // REVCLOUD Modify keeps the existing cloud's own layer and color.
            foreach (int delobj in new[] { 0, 1, 3, -1 })
            {
                CadDocument document = Blank();
                CadCommandSession session = Start(
                    document,
                    "-LAYER",
                    "N",
                    "L2",
                    "S",
                    "L2",
                    Enter,
                    "CECOLOR",
                    "5",
                    "CIRCLE",
                    P(0, 0),
                    "10",
                    "-LAYER",
                    "S",
                    "0",
                    Enter,
                    "CECOLOR",
                    "BYLAYER",
                    "SETVAR",
                    "DELOBJ",
                    delobj.ToString(),
                    "REVCLOUDARCVARIANCE",
                    "0",
                    "REVCLOUD",
                    "A",
                    "5",
                    "O",
                    P(10, 0),
                    "N"
                );

                Assert.False(session.IsRunning);
                DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
                Assert.Equal("0", cloud.Layer);
                Assert.True(cloud.Color.IsByLayer, $"DELOBJ={delobj} circle cloud color={cloud.Color}");

                if (delobj == 0)
                {
                    Assert.Single(All<DxfCircle>(document.ModelSpace));
                }
                else
                {
                    Assert.Empty(All<DxfCircle>(document.ModelSpace));
                }
            }

            // Closed LWPOLYLINE on L2 color 5 with current layer CUR and CECOLOR 2 -> cloud gets CUR and color 2.
            CadDocument plDoc = Blank();
            CadCommandSession plSession = Start(
                plDoc,
                "-LAYER",
                "N",
                "L2",
                "N",
                "CUR",
                "S",
                "L2",
                Enter,
                "CECOLOR",
                "5",
                "RECTANG",
                P(0, 0),
                P(40, 30),
                "-LAYER",
                "S",
                "CUR",
                Enter,
                "CECOLOR",
                "2",
                "SETVAR",
                "DELOBJ",
                "0",
                "REVCLOUDARCVARIANCE",
                "0",
                "REVCLOUD",
                "A",
                "5",
                "O",
                P(20, 0),
                "N"
            );
            Assert.False(plSession.IsRunning);
            List<DxfPolyline> polylines = All<DxfPolyline>(plDoc.ModelSpace);
            Assert.Equal(2, polylines.Count);
            DxfPolyline plCloud = polylines[1];
            Assert.Equal("CUR", plCloud.Layer);
            Assert.Equal(2, plCloud.ColorIndex);

            // REVCLOUD Modify keeps the modified cloud's own layer (L2) and color (5) even when CLAYER=CUR, CECOLOR=BYLAYER.
            CadDocument modDoc = Blank();
            CadCommandSession modSession = Start(
                modDoc,
                "-LAYER",
                "N",
                "L2",
                "N",
                "CUR",
                "S",
                "L2",
                Enter,
                "CECOLOR",
                "5",
                "REVCLOUDARCVARIANCE",
                "0",
                "REVCLOUD",
                "A",
                "5",
                "R",
                P(0, 0),
                P(40, 30),
                "-LAYER",
                "S",
                "CUR",
                Enter,
                "CECOLOR",
                "BYLAYER",
                "REVCLOUD",
                "M",
                P(20, 0),
                P(20, -10),
                P(35, -10),
                P(35, 0),
                P(27, 0),
                "N"
            );
            Assert.False(modSession.IsRunning);
            DxfPolyline modified = Assert.Single(All<DxfPolyline>(modDoc.ModelSpace));
            Assert.Equal("L2", modified.Layer);
            Assert.Equal(5, modified.ColorIndex);
        }

        [Fact]
        public void H1_PointDisplay_Pdmode1_CulledAsEmptyInClippedBlock_WhileFramedModesStayVisible()
        {
            // DisplayBuilder.ClipCull.cs: PDMODE 1 draws nothing and returns BoundsEmpty; PDMODE 33 (circle) and 65 (square)
            // stay visible inside a clip region and cull outside it.
            List<DisplayItem2> ClippedPointItems(int pdmode, GeoPoint2 clipMin, GeoPoint2 clipMax)
            {
                var db = new DxfDatabase("AC1027")
                {
                    Pdmode = pdmode,
                    Pdsize = 10.0,
                    XclipFrame = 0,
                };
                var block = new DxfBlockTableRecord { Name = "PTBLK" };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfDBPoint(new GeoPoint3(50.0, 50.0, 0.0)));
                var insert = new DxfBlockReference(new GeoPoint3(0.0, 0.0, 0.0), block);
                db.ModelSpace.AppendEntity(insert);
                insert.ClipTo(new[] { clipMin, clipMax }, GeoTransform3.Identity);

                CadDocument doc = CadDocument.From(db, "pt-cull.dxf");
                return doc.GetDisplay(doc.ModelSpace)
                    .Items.Where(i => i.Handle == insert.Handle && !i.IsClipFrame)
                    .ToList();
            }

            Assert.Empty(ClippedPointItems(1, P(0, 0), P(100, 100)));
            Assert.Single(ClippedPointItems(33, P(0, 0), P(100, 100)));
            Assert.Empty(ClippedPointItems(33, P(200, 200), P(300, 300)));
            Assert.Equal(4, ClippedPointItems(65, P(0, 0), P(100, 100)).Count);
            Assert.Empty(ClippedPointItems(65, P(200, 200), P(300, 300)));
        }

        #endregion
    }
}
