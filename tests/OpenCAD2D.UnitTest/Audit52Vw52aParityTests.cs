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
    /// AutoCAD 2021 parity tests for audit52 package vw52a (rows 1, 2, 3, 4, 7, 13, 14 view/draw-order vars, and 15),
    /// pinned against headless <c>accoreconsole.exe</c> transcripts.
    /// </summary>
    public sealed class Audit52Vw52aParityTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-4, 1E-6);

        private static double ViewSize(CadCommandSession session) =>
            Assert.IsType<double>(session.Editor.GetVariable("VIEWSIZE"));

        private static double[] PointVar(CadCommandSession session, string name) =>
            Assert.IsType<double[]>(session.Editor.GetVariable(name));

        private static void AssertPoint3(GeoPoint3 expected, double[] actual, Tolerance tol)
        {
            Assert.Equal(3, actual.Length);
            Assert.True(
                Math.Abs(expected.X - actual[0]) <= tol.EqualPoint
                    && Math.Abs(expected.Y - actual[1]) <= tol.EqualPoint
                    && Math.Abs(expected.Z - actual[2]) <= tol.EqualPoint,
                $"Expected ({expected.X}, {expected.Y}, {expected.Z}), got ({actual[0]}, {actual[1]}, {actual[2]})"
            );
        }

        private static List<string> DrawnHandles(CadDocument document, CadSpace space)
        {
            var order = new List<string>();

            foreach (DisplayItem2 item in document.GetDisplay(space).Items)
            {
                if (item.Handle != null && (order.Count == 0 || order[order.Count - 1] != item.Handle))
                {
                    order.Add(item.Handle);
                }
            }

            return order;
        }

        [Fact]
        public void Row01a_ZoomExtentsAndObject_ExcludeXlineAndRay()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LIMITS", "0,0", "12,9");
            Run(session, "XLINE", "-500,-500", "-490,-500", Enter);
            string xline = All<DxfXline>(document.ModelSpace).Single().Handle;
            Run(session, "RAY", "50,50", "60,50", Enter);

            // AutoCAD 2021 (01-zoom-pan.utf8.txt:122-131): drawing with only XLINE/RAY falls back to LIMITS.
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(6.0, 4.5, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 9.0 * 90.0 / 89.0) <= 0.02);

            // AutoCAD 2021 (01-zoom-pan.utf8.txt:164-180): LINE + XLINE ignores XLINE completely.
            Run(session, "LINE", "10,20", "110,70", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(60.0, 45.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(ViewSize(session) < 60.0, $"Expected VIEWSIZE ~57, got {ViewSize(session)}");

            // AutoCAD 2021 (probe1:386-401): ZOOM Object on XLINE alone leaves view unchanged.
            Run(session, "ZOOM", "W", "0,0", "100,100");
            double[] ctrBefore = PointVar(session, "VIEWCTR");
            double sizeBefore = ViewSize(session);
            Run(session, "ZOOM", "O", new[] { xline }, Enter);
            AssertPoint3(new GeoPoint3(ctrBefore[0], ctrBefore[1], ctrBefore[2]), PointVar(session, "VIEWCTR"), Tol);
            Assert.Equal(sizeBefore, ViewSize(session), 6);
        }

        [Fact]
        public void Row01b_ZoomExtentsAndObject_IncludeOffLayer_ExcludeFrozenAndInvisible()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "N", "LFROZ", "N", "LOFF", Enter);
            Run(session, "LINE", "0,0", "10,10", Enter);
            Run(session, "LINE", "1000,1000", "1010,1010", Enter);
            Entity<DxfLine>(document, All<DxfLine>(document.ModelSpace).Last().Handle).Layer = "LFROZ";
            Run(session, "LINE", "500,500", "510,510", Enter);
            string offHandle = All<DxfLine>(document.ModelSpace).Last().Handle;
            Entity<DxfLine>(document, offHandle).Layer = "LOFF";
            Run(session, "LINE", "2000,2000", "2010,2010", Enter);
            Entity<DxfLine>(document, All<DxfLine>(document.ModelSpace).Last().Handle).Visible = false;
            Run(session, "-LAYER", "F", "LFROZ", "OFF", "LOFF", Enter);

            // AutoCAD 2021 (01b-zoom-extents-types.utf8.txt:231-241 & probe1:256-266):
            // includes LOFF (500..510), excludes LFROZ (1000..1010) and invisible entity (2000..2010).
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(255.0, 255.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 510.0 * 90.0 / 89.0) <= 0.1);
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(510.0, 510.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            // AutoCAD 2021 (probe2:86-101): ZOOM Object on Off layer zooms to that object.
            Run(session, "ZOOM", "W", "0,0", "20,20");
            Run(session, "ZOOM", "O", new[] { offHandle }, Enter);
            AssertPoint3(new GeoPoint3(505.0, 505.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
        }

        [Fact]
        public void Row01c_ZoomAll_UnionsLimitsAndExtents_AndEmptyZoomExtentsFitsLimits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LIMITS", "0,0", "12,9");

            // Empty drawing: ZOOM E fits LIMITS (0,0)..(12,9) -> CTR=(6,4.5), VIEWSIZE=9.101124.
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(6.0, 4.5, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 9.0 * 90.0 / 89.0) <= 0.01);

            // Drawing with LINE (10,20)-(110,70): ZOOM A unions LIMITS (0,0)..(12,9) with LINE -> (0,0)..(110,70), CTR=(55,35).
            Run(session, "LINE", "10,20", "110,70", Enter);
            Run(session, "ZOOM", "A");
            AssertPoint3(new GeoPoint3(55.0, 35.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 70.0 * 90.0 / 89.0) <= 0.05);
        }

        [Fact]
        public void Row01d_ZoomExtentsInPaperSpace_FitsPaperObjectsOnly_AndEmptyFallsBackToPaperLimits()
        {
            CadDocument document = InchBlank();
            CadCommandSession session = Session(document);
            Run(session, "TILEMODE", "0");
            // Layout1 default sheet is (-0.25,-0.25)..(10.75,8.25) -> 11 x 8.5.
            Run(session, "MVIEW", "1.05,0.8", "9.45,7.2");

            // AutoCAD 2021 (probe1:413-434): ZOOM E fits viewport (height 6.4 -> 6.471910), ZOOM A fits sheet (8.5 -> 8.595505).
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(5.25, 4.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 6.4 * 90.0 / 89.0) <= 0.02);

            Run(session, "ZOOM", "A");
            AssertPoint3(new GeoPoint3(5.25, 4.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 8.5 * 90.0 / 89.0) <= 0.02);

            // Empty Paper Space: ZOOM E falls back to paper limits (height 8.5 -> 8.595505).
            DxfViewport vp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number > 1);
            Run(session, "ERASE", new[] { vp.Handle }, Enter);
            Run(session, "ZOOM", "C", "2,2", "20");
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(5.25, 4.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.True(Math.Abs(ViewSize(session) - 8.5 * 90.0 / 89.0) <= 0.02);
        }

        [Fact]
        public void Row01e_ZoomScalePlainNumber_ScalesLimitsAndKeepsViewCenter()
        {
            CadDocument document = InchBlank();
            CadCommandSession session = Session(document);
            Run(session, "LIMITS", "0,0", "12,9");
            Run(session, "LINE", "10,20", "110,70", Enter);

            // AutoCAD 2021 (01-zoom-pan.utf8.txt:268-278, 336-344): keeps VIEWCTR=(60,45), VIEWSIZE=9/2=4.5, then 9/0.5=18.
            Run(session, "ZOOM", "C", "60,45", "25");
            Run(session, "ZOOM", "S", "2");
            AssertPoint3(new GeoPoint3(60.0, 45.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.Equal(4.5, ViewSize(session), 6);

            Run(session, "ZOOM", "0.5");
            AssertPoint3(new GeoPoint3(60.0, 45.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.Equal(18.0, ViewSize(session), 6);

            // Wide limits (0,0)..(100,10): AutoCAD 2021 (probe1:115-118) -> CTR=(50,5), VIEWSIZE=28.320935.
            Run(session, "LIMITS", "0,0", "100,10");
            Run(session, "ZOOM", "C", "50,5", "50");
            Run(session, "ZOOM", "S", "2");
            AssertPoint3(new GeoPoint3(50.0, 5.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.Equal(100.0 / (941.0 / 533.0) / 2.0, ViewSize(session), 4);

            // Paper space (11 x 8.5 limits): AutoCAD 2021 (probe1:436-454) -> CTR=(3,3), VIEWSIZE=4.25.
            Run(session, "LIMITS", "0,0", "12,9");
            Run(session, "TILEMODE", "0");
            Run(session, "MVIEW", "1.05,0.8", "9.45,7.2");
            Run(session, "ZOOM", "C", "3,3", "10");
            Run(session, "ZOOM", "S", "2");
            AssertPoint3(new GeoPoint3(3.0, 3.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.Equal(4.25, ViewSize(session), 6);

            // Unlocked viewport (MSPACE, 8.4 x 6.4 viewport, 12 x 9 model limits): AutoCAD 2021 (probe1:472-490) -> CTR=(20,20), VIEWSIZE=4.571429.
            Run(session, "MSPACE");
            Run(session, "ZOOM", "C", "20,20", "50");
            Run(session, "ZOOM", "S", "2");
            AssertPoint3(new GeoPoint3(20.0, 20.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            Assert.Equal(12.0 / (8.4 / 6.4) / 2.0, ViewSize(session), 4);
        }

        [Fact]
        public void Row02_ZoomObjectAndDrawOrder_AcceptLockedLayerObjects()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "N", "LLOCK", "LO", "LLOCK", Enter);
            Run(session, "LINE", "100,100", "200,150", Enter);
            string ll1 = All<DxfLine>(document.ModelSpace).Last().Handle;
            Entity<DxfLine>(document, ll1).Layer = "LLOCK";
            Run(session, "LINE", "100,120", "200,170", Enter);
            string ll2 = All<DxfLine>(document.ModelSpace).Last().Handle;

            // AutoCAD 2021 (07-locked-and-xline.utf8.txt:74-89): ZOOM Object zooms onto locked layer object without rejecting it.
            Run(session, "ZOOM", "W", "0,0", "50,50");
            int historyBefore = session.History.Count;
            Run(session, "ZOOM", "O", new[] { ll1 }, Enter);
            Assert.DoesNotContain(session.History.Skip(historyBefore), line => line.Contains("locked layer"));
            AssertPoint3(new GeoPoint3(150.0, 125.0, 0.0), PointVar(session, "VIEWCTR"), Tol);

            // AutoCAD 2021 (07-locked-and-xline.utf8.txt:91-113): DRAWORDER moves locked layer object to Front.
            historyBefore = session.History.Count;
            Run(session, "DRAWORDER", new[] { ll1 }, Enter, "F");
            Assert.DoesNotContain(session.History.Skip(historyBefore), line => line.Contains("locked layer"));
            Assert.Equal(
                new[] { ll2, ll1 },
                document.Database.ModelSpace.DrawOrderTable.GetFullDrawOrder().Select(e => e.Handle)
            );

            // AutoCAD 2021 (probe1:346-363): DRAWORDER accepts locked layer object as reference object.
            Run(session, "DRAWORDER", new[] { ll2 }, Enter, "A", new[] { ll1 }, Enter);
            Assert.Equal(
                new[] { ll1, ll2 },
                document.Database.ModelSpace.DrawOrderTable.GetFullDrawOrder().Select(e => e.Handle)
            );
        }

        [Fact]
        public void Row03_TextToFront_ActsOnlyOnCurrentSpace_AndPrintsNoObjectsFound()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (03-draworder.utf8.txt:294-298): 0 matching objects prints "No objects found.".
            Run(session, "TEXTTOFRONT", "L");
            Assert.Equal("No objects found.", session.History.Last());

            // Create TEXT + LINE in Model Space and TEXT + LINE in Layout1.
            Run(session, "TEXT", "0,30", "5", "0", "MTXT", Enter);
            Run(session, "LINE", "0,35", "10,35", Enter);
            Run(session, "TILEMODE", "0");
            Run(session, "TEXT", "1,4", "0.5", "0", "PTXT", Enter);
            Run(session, "LINE", "1,5", "4,5", Enter);
            CadSpace layout = document.CurrentSpace;
            Assert.Null(layout.Block.DrawOrderTable);

            // AutoCAD 2021 (05-followups.utf8.txt:316-330): TEXTTOFRONT in Model affects only Model, not *PAPER_SPACE.
            Run(session, "TILEMODE", "1");
            Run(session, "TEXTTOFRONT", "T");
            Assert.Equal("1 object(s) brought to front.", session.History.Last());
            Assert.NotNull(document.ModelSpace.Block.DrawOrderTable);
            Assert.Null(layout.Block.DrawOrderTable);
        }

        [Fact]
        public void Row04_ExtminExtmax_RecomputedOnZoomAndPaperSpaceAware()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", "0,0", "1000,1000", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(1000.0, 1000.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            // Erase and draw smaller line: ZOOM E shrinks EXTMIN/EXTMAX.
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "LINE", "10,20", "110,70", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(10.0, 20.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(110.0, 70.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            // Erase all: ZOOM E resets EXTMIN/EXTMAX to AutoCAD's empty extents +/-1E+20.
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "ZOOM", "E");
            double[] emptyMin = PointVar(session, "EXTMIN");
            double[] emptyMax = PointVar(session, "EXTMAX");
            Assert.True(emptyMin[0] >= 1E+19 && emptyMax[0] <= -1E+19);

            // Paper space (Layout1) vs Model space: EXTMIN/EXTMAX switch by space.
            Run(session, "LINE", "10,20", "110,70", Enter);
            Run(session, "ZOOM", "E");
            Run(session, "TILEMODE", "0");
            Run(session, "LINE", "1,2", "5,6", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(1.0, 2.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(5.0, 6.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            // Secondary layout (Layout2) has its own extents.
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0"); // an empty layout, so that its extents are the line's alone: a viewport (LAYOUTCREATEVIEWPORT 1) adds its own box
            Run(session, "LAYOUT", "N", "Layout2");
            Run(session, "LAYOUT", "S", "Layout2");
            Run(session, "LINE", "20,30", "40,50", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(20.0, 30.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(40.0, 50.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            // Returning to Layout1 and Model restores their own extents.
            Run(session, "LAYOUT", "S", "Layout1");
            AssertPoint3(new GeoPoint3(1.0, 2.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(5.0, 6.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            Run(session, "TILEMODE", "1");
            AssertPoint3(new GeoPoint3(10.0, 20.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(110.0, 70.0, 0.0), PointVar(session, "EXTMAX"), Tol);
        }

        [Fact]
        public void Row07_ViewresCommand_AndRegenMessagesInModelAndPaperSpace()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (02b:117-149 & probe1:496-505): VIEWRES prompts, validation, memory, and regen message.
            Run(session, "VIEWRES");
            Assert.True(session.IsRunning);
            Assert.Equal("Do you want fast zooms? [Yes/No] <Y>:", session.PromptText);

            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Yes or No, please.", session.History.Last());
            Assert.Equal("Do you want fast zooms? [Yes/No] <Y>:", session.PromptText);

            Run(session, "Y");
            Assert.Equal("Enter circle zoom percent (1-20000) <100>:", session.PromptText);

            foreach (string bad in new[] { "0", "20001", "abc" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Requires an integer between 1 and 20000.", session.History.Last());
                Assert.Equal("Enter circle zoom percent (1-20000) <100>:", session.PromptText);
            }

            Run(session, "1000");
            Assert.False(session.IsRunning);
            Assert.Equal("Regenerating model.", session.History.Last());

            // Remembers 1000 as the next default; in Paper Space prints "Regenerating layout.".
            Run(session, "TILEMODE", "0");
            Run(session, "VIEWRES", "Y");
            Assert.Equal("Enter circle zoom percent (1-20000) <1000>:", session.PromptText);
            Run(session, "500");
            Assert.False(session.IsRunning);
            Assert.Equal("Regenerating layout.", session.History.Last());

            // AutoCAD 2021 (02b:150-167 & probe1:465-470): REGEN and REGENALL messages in Paper, MSPACE, and Model.
            Run(session, "REGEN");
            Assert.Equal("Regenerating layout.", session.History.Last());

            int beforeRegenAll = session.History.Count;
            Run(session, "REGENALL");
            Assert.Equal(
                new[] { "Regenerating layout.", "Regenerating model." },
                session.History.Skip(beforeRegenAll + 1).ToArray()
            );

            Run(session, "MVIEW", "1,1", "5,4");
            Run(session, "MSPACE");
            Run(session, "REGEN");
            Assert.Equal("Regenerating model.", session.History.Last());

            beforeRegenAll = session.History.Count;
            Run(session, "REGENALL");
            Assert.Equal(
                new[] { "Regenerating layout.", "Regenerating model." },
                session.History.Skip(beforeRegenAll + 1).ToArray()
            );

            Run(session, "TILEMODE", "1");
            Run(session, "REGEN");
            Assert.Equal("Regenerating model.", session.History.Last());
            Run(session, "REGENALL");
            Assert.Equal("Regenerating model.", session.History.Last());
        }

        [Fact]
        public void Row13_DrawOrderAboveUnder_ReAsksOnEmptyOrSameObject_AndDisplayHonorsSortents()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", "0,5", "10,5", Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", "0,10", "10,10", Enter);
            string c = All<DxfLine>(document.ModelSpace).Last().Handle;

            // AutoCAD 2021 (06-final:173-212): empty reference re-asks; same object prints "Cannot use same object." and re-asks.
            Run(session, "DRAWORDER", new[] { a }, Enter, "A");
            Assert.Equal("Select reference objects:", session.PromptText);

            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Select reference objects:", session.PromptText);

            Run(session, new[] { a }, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Cannot use same object.", session.History.Last());
            Assert.Equal("Select reference objects:", session.PromptText);

            // AutoCAD 2021 (probe1:323-345): mixed moving + non-moving reference succeeds without error.
            Run(session, new[] { a, b }, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(new[] { b, a, c }, DrawnHandles(document, document.ModelSpace));

            // SORTENTS bit 16 (REGENs): SORTENTS=0 + REGEN draws in entity creation order; SORTENTS=127 + REGEN restores draw order.
            Run(session, "SETVAR", "SORTENTS", "0");
            Run(session, "REGEN");
            Assert.Equal(new[] { a, b, c }, DrawnHandles(document, document.ModelSpace));

            Run(session, "SETVAR", "SORTENTS", "127");
            Run(session, "REGEN");
            Assert.Equal(new[] { b, a, c }, DrawnHandles(document, document.ModelSpace));
        }

        [Fact]
        public void Row14_DrawOrderCtlSystemVariable_MatchesAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // DRAWORDERCTL: default 3, range 0..3, refusal "Requires an integer between 0 and 3.".
            Assert.Equal(3, session.Editor.GetVariable("DRAWORDERCTL"));
            Run(session, "SETVAR", "DRAWORDERCTL", "-1");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 3.", session.History.Last());
            Run(session, "4");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires an integer between 0 and 3.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal(0, session.Editor.GetVariable("DRAWORDERCTL"));
        }

        [Fact]
        public void Row15_ZoomWindowDegenerateMessage_AndZoomExtentsTightMargin()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "10,20", "110,70", Enter);

            // AutoCAD 2021 (01-zoom-pan.utf8.txt:217-219): degenerate window writes "*Invalid*".
            Run(session, "ZOOM", "W", "50,50", "50,50");
            Assert.Equal("*Invalid*", session.History.Last());

            // AutoCAD 2021 (01-zoom-pan.utf8.txt:156-161): LINE (10,20)-(110,70) on 942x534 gives VIEWSIZE ~57.0..57.4 (not 62.987).
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(60.0, 45.0, 0.0), PointVar(session, "VIEWCTR"), Tol);
            double size = ViewSize(session);
            Assert.True(size >= 56.8 && size <= 57.5, $"Expected VIEWSIZE ~57.0..57.4, got {size}");
        }

        [Fact]
        public void Round2_ZoomExtents_BlockNestedFrozenAndOffLayers_MatchesAutoCad2021()
        {
            // Mirrors AutoCAD 2021 probe3-blk.utf8.txt (Cases A-H).
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LFROZ", IsFrozen = true });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOFF", IsOff = false });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LON" });

            void AddBlock(string name, params DxfEntity[] items)
            {
                var blk = new DxfBlockTableRecord { Name = name, Units = db.Insunits };
                db.BlockTable.Add(blk);

                foreach (DxfEntity item in items)
                {
                    blk.AppendEntity(item);
                }
            }

            AddBlock(
                "B_FRZ",
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)) { Layer = "0" },
                new DxfLine(new GeoPoint3(1000, 1000, 0), new GeoPoint3(1010, 1010, 0)) { Layer = "LFROZ" }
            );
            AddBlock(
                "B_OFF",
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)) { Layer = "0" },
                new DxfLine(new GeoPoint3(500, 500, 0), new GeoPoint3(510, 510, 0)) { Layer = "LOFF" }
            );
            AddBlock("B_ZERO", new DxfLine(new GeoPoint3(300, 300, 0), new GeoPoint3(310, 310, 0)) { Layer = "0" });
            AddBlock("B_ON", new DxfLine(new GeoPoint3(400, 400, 0), new GeoPoint3(410, 410, 0)) { Layer = "LON" });
            AddBlock(
                "B_MIX",
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)) { Layer = "0" },
                new DxfLine(new GeoPoint3(500, 500, 0), new GeoPoint3(510, 510, 0)) { Layer = "LOFF" },
                new DxfLine(new GeoPoint3(1000, 1000, 0), new GeoPoint3(1010, 1010, 0)) { Layer = "LFROZ" }
            );

            CadDocument document = CadDocument.From(db, "probe3-blk.dxf");
            CadCommandSession session = Session(document);

            // Case A: B_FRZ on layer 0, LFROZ frozen, no Off layers -> EXTMAX=(10,10,0).
            Run(session, "-INSERT", "B_FRZ", "0,0", "1", "1", "0");
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10, 10, 0), PointVar(session, "EXTMAX"), Tol);

            // Case B: Turn LOFF off while only B_FRZ is in space -> frozen nested line MUST stay excluded (EXTMAX=(10,10,0)).
            Run(session, "-LAYER", "OFF", "LOFF", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10, 10, 0), PointVar(session, "EXTMAX"), Tol);

            // Case C: B_OFF on layer 0 -> nested Off line (500..510) included (EXTMAX=(510,510,0)).
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "-INSERT", "B_OFF", "0,0", "1", "1", "0");
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(510, 510, 0), PointVar(session, "EXTMAX"), Tol);

            // Case D: small line on 0 + B_ZERO (layer 0 child) inserted on Off layer LOFF -> included (EXTMAX=(310,310,0)).
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "LINE", "0,0", "10,10", Enter);
            Run(session, "-INSERT", "B_ZERO", "0,0", "1", "1", "0");
            Run(session, "CHPROP", "L", Enter, "LA", "LOFF", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(310, 310, 0), PointVar(session, "EXTMAX"), Tol);

            // Case E: small line on 0 + B_ZERO inserted on Frozen layer LFROZ -> excluded (EXTMAX=(10,10,0)).
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "LINE", "0,0", "10,10", Enter);
            Run(session, "-INSERT", "B_ZERO", "0,0", "1", "1", "0");
            Run(session, "CHPROP", "L", Enter, "LA", "LFROZ", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10, 10, 0), PointVar(session, "EXTMAX"), Tol);

            // Case F: small line on 0 + B_ON (layer LON child) inserted on Frozen layer LFROZ -> excluded (EXTMAX=(10,10,0)).
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "LINE", "0,0", "10,10", Enter);
            Run(session, "-INSERT", "B_ON", "0,0", "1", "1", "0");
            Run(session, "CHPROP", "L", Enter, "LA", "LFROZ", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10, 10, 0), PointVar(session, "EXTMAX"), Tol);

            // Case G: small line on 0 + B_ON (layer LON child) inserted on Off layer LOFF -> included (EXTMAX=(410,410,0)).
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "LINE", "0,0", "10,10", Enter);
            Run(session, "-INSERT", "B_ON", "0,0", "1", "1", "0");
            Run(session, "CHPROP", "L", Enter, "LA", "LOFF", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(410, 410, 0), PointVar(session, "EXTMAX"), Tol);

            // Case H: B_MIX (0: 0..10, LOFF: 500..510, LFROZ: 1000..1010) on layer 0 -> LOFF in, LFROZ out (EXTMAX=(510,510,0)).
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "-INSERT", "B_MIX", "0,0", "1", "1", "0");
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0, 0, 0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(510, 510, 0), PointVar(session, "EXTMAX"), Tol);
        }

        [Fact]
        public void Round2_DisplayBuilder_UsesDrawOrder_DecidedByExplicitIsPlotFlag()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", "0,5", "10,5", Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "DRAWORDER", new[] { a }, Enter, "F");

            static List<string> HandlesOf(DisplayList2 list)
            {
                var order = new List<string>();

                foreach (DisplayItem2 item in list.Items)
                {
                    if (item.Handle != null && (order.Count == 0 || order[order.Count - 1] != item.Handle))
                    {
                        order.Add(item.Handle);
                    }
                }

                return order;
            }

            // SORTENTS = 32 (plot bit ON, regen bit OFF): screen ignores draw order, plot (even with resolveAlpha=false) follows it.
            document.Database.SortEnts = 32;
            document.Regen();
            Assert.Equal(new[] { a, b }, HandlesOf(document.GetDisplay(document.ModelSpace)));
            Assert.Equal(new[] { b, a }, HandlesOf(document.GetPlotDisplay(document.ModelSpace, resolveAlpha: false)));

            // SORTENTS = 16 (regen bit ON, plot bit OFF): screen follows draw order, plot ignores it.
            document.Database.SortEnts = 16;
            document.Regen();
            Assert.Equal(new[] { b, a }, HandlesOf(document.GetDisplay(document.ModelSpace)));
            Assert.Equal(new[] { a, b }, HandlesOf(document.GetPlotDisplay(document.ModelSpace, resolveAlpha: false)));
        }

        [Fact]
        public void Round3_ZoomExtentsAndAll_PreserveThreeDimensionalZRange()
        {
            CadDocument document = Blank();
            var line3dEntity = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(10.0, 10.0, 7.0));
            document.Database.ModelSpace.AppendEntity(line3dEntity);
            string line3d = line3dEntity.Handle;
            document.Regen();
            CadCommandSession session = Session(document);

            // Reviewer probe (fails at 0f6c2291 where Z was dropped to 0): one 3D LINE (0,0,5)-(10,10,7).
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), PointVar(session, "EXTMAX"), Tol);

            // An XLINE at Z=0 must not pull EXTMIN.Z down to 0.
            Run(session, "XLINE", "0,0", "10,0", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 5.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10.0, 10.0, 7.0), PointVar(session, "EXTMAX"), Tol);

            // Adding a 2D line at Z=0 expands EXTMIN.Z to 0 while keeping EXTMAX.Z at 7.
            Run(session, "LINE", "20,20", "30,30", Enter);
            Run(session, "ZOOM", "A");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(30.0, 30.0, 7.0), PointVar(session, "EXTMAX"), Tol);

            // Erasing the 3D line (patched display list) drops Z back to [0, 0].
            Run(session, "ERASE", new[] { line3d }, Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(20.0, 20.0, 0.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(30.0, 30.0, 0.0), PointVar(session, "EXTMAX"), Tol);

            // 3D line on an Off layer alone preserves negative Z range through OffLayerExtents cache.
            Run(session, "ERASE", "ALL", Enter);
            Run(session, "-LAYER", "N", "LOFF", Enter);
            var off3dEntity = new DxfLine(new GeoPoint3(0.0, 0.0, -4.0), new GeoPoint3(10.0, 10.0, -2.0))
            {
                Layer = "LOFF",
            };
            document.Database.ModelSpace.AppendEntity(off3dEntity);
            document.Regen();
            Run(session, "-LAYER", "OFF", "LOFF", Enter);
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, -4.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(10.0, 10.0, -2.0), PointVar(session, "EXTMAX"), Tol);

            // Block containing a 3D line inserted at Z=10 offsets Z in world coordinates.
            Run(session, "ERASE", "ALL", Enter);
            var blk = new DxfBlockTableRecord { Name = "BLK_3D", Units = document.Database.Insunits };
            document.Database.BlockTable.Add(blk);
            blk.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 1), new GeoPoint3(5, 5, 2)) { Layer = "0" });
            document.ModelSpace.Block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 10), blk));
            document.Regen();
            Run(session, "ZOOM", "E");
            AssertPoint3(new GeoPoint3(0.0, 0.0, 11.0), PointVar(session, "EXTMIN"), Tol);
            AssertPoint3(new GeoPoint3(5.0, 5.0, 12.0), PointVar(session, "EXTMAX"), Tol);
        }
    }
}
