using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>VIEWSIZE</c> read-only system variable pinned against AutoCAD 2021 (<c>accoreconsole.exe</c>):
    /// returns the current view height in drawing units with or without a window, starting from the drawing's
    /// saved <c>*Active</c> VPORT (or 10.0 when none is saved), updating after <c>ZOOM</c> in model space,
    /// paper space and inside an active layout viewport (<c>MSPACE</c>), and refusing writes in <c>SETVAR</c>
    /// and AutoLISP <c>setvar</c>.
    /// </summary>
    public sealed class ViewSizeVariableTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        [Fact]
        public void ViewSize_InHeadlessSession_ReadsDefaultAndSavedActiveVport_AndIsReadOnly()
        {
            // AutoCAD 2021 (blank.dxf, *Active VPORT height 10):
            // (getvar "VIEWSIZE") -> 10.0
            // SETVAR VIEWSIZE -> "VIEWSIZE = 10.0000 (read only)"
            // (setvar "VIEWSIZE" 25.0) -> ; error: AutoCAD variable setting rejected: "VIEWSIZE" 25.0
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Assert.Equal("10.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal(10.0, Assert.IsType<double>(session.Editor.GetVariable("VIEWSIZE")), 6);

            Run(session, "SETVAR", "VIEWSIZE");
            Assert.Equal("VIEWSIZE = 10.0000 (read only)", session.History.Last());

            Run(session, "VIEWSIZE");
            Assert.Equal("VIEWSIZE = 10.0000 (read only)", session.History.Last());

            Assert.Equal(
                "; error: AutoCAD variable setting rejected: \"VIEWSIZE\" 25.0",
                Value(session, "(setvar \"VIEWSIZE\" 25.0)")
            );

            Run(session, "CAL", "getvar(viewsize)");
            Assert.Equal("10", session.History.Last());

            // AutoCAD 2021 (vport1000.dxf, *Active VPORT centre 5000,5000 height 1000):
            // (getvar "VIEWSIZE") -> 1000.0
            string dxf = new DxfDatabase("AC1027").ToText();
            int activeAt = dxf.IndexOf("*Active", StringComparison.Ordinal);
            int endTab = dxf.IndexOf("ENDTAB", activeAt, StringComparison.Ordinal);
            string vport = dxf.Substring(activeAt, endTab - activeAt)
                .Replace(" 12\n0\n 22\n0\n", " 12\n5000\n 22\n5000\n")
                .Replace(" 40\n10\n", " 40\n1000\n");
            string savedDxf = dxf.Substring(0, activeAt) + vport + dxf.Substring(endTab);
            Assert.NotEqual(dxf, savedDxf);

            CadCommandSession saved = Session(CadDocument.From(DxfDatabase.Parse(savedDxf), "vport1000.dxf"));
            Assert.Null(saved.View);
            Assert.Equal("1000.0", Value(saved, "(getvar \"VIEWSIZE\")"));
            Assert.Equal(1000.0, Assert.IsType<double>(saved.Editor.GetVariable("VIEWSIZE")), 6);

            Run(saved, "SETVAR", "VIEWSIZE");
            Assert.Equal("VIEWSIZE = 1000.0000 (read only)", saved.History.Last());

            // Drawing with no *Active VPORT falls back to height 10.0.
            DxfDatabase noVport = TestDrawings.Drawing(string.Empty, string.Empty, TestDrawings.Line(0, 0, 10, 0));
            Assert.False(noVport.ViewportTable.Has("*Active"));
            CadCommandSession fallback = Session(CadDocument.From(noVport, "no_vport.dxf"));
            Assert.Equal("10.0", Value(fallback, "(getvar \"VIEWSIZE\")"));
        }

        [Fact]
        public void ViewSize_UpdatesAfterZoom_InHeadlessAndWindowedSessions()
        {
            // AutoCAD 2021: ZOOM C 0,0 50 -> (getvar "VIEWSIZE") is 50.0.
            CadCommandSession headless = Session(Blank());
            Assert.Null(headless.View);

            Run(headless, "ZOOM", "C", "0,0", "50");
            Assert.Equal("50.0", Value(headless, "(getvar \"VIEWSIZE\")"));
            Assert.Equal(50.0, Assert.IsType<double>(headless.Editor.GetVariable("VIEWSIZE")), 6);

            Run(headless, "SETVAR", "VIEWSIZE");
            Assert.Equal("VIEWSIZE = 50.0000 (read only)", headless.History.Last());

            // With a canvas view (1000x500): ZOOM W 0,0 20,10 -> height 10; ZOOM C 0,0 40 -> height 40.
            CadCommandSession windowed = Session(Blank());
            windowed.View = new CadView(1000, 500);

            Run(windowed, "ZOOM", P(0, 0), P(20, 10));
            Assert.Equal("10.0", Value(windowed, "(getvar \"VIEWSIZE\")"));

            Run(windowed, "ZOOM", "C", "0,0", "40");
            Assert.Equal("40.0", Value(windowed, "(getvar \"VIEWSIZE\")"));
            Assert.Equal(40.0, Assert.IsType<double>(windowed.Editor.GetVariable("VIEWSIZE")), 6);
        }

        [Fact]
        public void ViewSize_InPaperSpace_UpdatesAfterZoom_AndReadsActiveViewportHeightInMspace()
        {
            // AutoCAD 2021 (ps-vp.out):
            // Model ZOOM C 0,0 50 -> VIEWSIZE 50.0, VIEWCTR (0.0 0.0 0.0)
            // TILEMODE 0, ZOOM C 100,50 200 -> VIEWSIZE 200.0, VIEWCTR (100.0 50.0 0.0)
            // MVIEW 10,10 60,30, MSPACE, ZOOM C 200,300 75 -> VIEWSIZE 75.0, VIEWCTR (200.0 300.0 0.0)
            // PSPACE -> VIEWSIZE 200.0, VIEWCTR (100.0 50.0 0.0)
            // TILEMODE 1 -> Model still keeps VIEWSIZE 50.0, VIEWCTR (0.0 0.0 0.0)
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Assert.Equal("50.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "TILEMODE", "0");
            // Paper space has its own headless view (not model's 50.0).
            Assert.NotEqual("50.0", Value(session, "(getvar \"VIEWSIZE\")"));

            Run(session, "ZOOM", "C", "100,50", "200");
            Assert.Equal("200.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal(200.0, Assert.IsType<double>(session.Editor.GetVariable("VIEWSIZE")), 6);
            Assert.Equal("(100.0 50.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "SETVAR", "VIEWSIZE");
            Assert.Equal("VIEWSIZE = 200.0000 (read only)", session.History.Last());

            Run(session, "MVIEW", "10,10", "60,30");
            Run(session, "MSPACE");
            Assert.NotNull(session.Document.ActiveViewport);

            Run(session, "ZOOM", "C", "200,300", "75");
            Assert.Equal("75.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal(75.0, Assert.IsType<double>(session.Editor.GetVariable("VIEWSIZE")), 6);
            Assert.Equal("(200.0 300.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));
            double[] msCtr = Assert.IsType<double[]>(session.Editor.GetVariable("VIEWCTR"));
            Assert.Equal(200.0, msCtr[0], 6);
            Assert.Equal(300.0, msCtr[1], 6);
            Assert.Equal(0.0, msCtr[2], 6);

            // VIEWCTR in MSPACE transforms through the active UCS.
            Run(session, "UCS", P(10, 20), Enter);
            Assert.Equal("(190.0 280.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));
            Run(session, "UCS", "W");
            Assert.Equal("(200.0 300.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "PSPACE");
            Assert.Null(session.Document.ActiveViewport);
            Assert.Equal("200.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(100.0 50.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            // Switching back to model space preserves model's view, and returning to paper preserves paper's.
            Run(session, "TILEMODE", "1");
            Assert.Equal("50.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "TILEMODE", "0");
            Assert.Equal("200.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(100.0 50.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));
        }

        [Fact]
        public void ViewCtrAndViewSize_InMspaceWithWindow_ReadActiveViewportView()
        {
            // AutoCAD 2021 (ps-vp.out): with a 1000x500 canvas too, ZOOM C 200,300 75 in MSPACE gives
            // VIEWSIZE 75.0 and VIEWCTR (200.0 300.0 0.0), not the canvas centre projected through WorkView.
            CadCommandSession session = Session(Blank());
            session.View = new CadView(1000, 500);

            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "MVIEW", "10,10", "60,30");
            Run(session, "MSPACE");
            Assert.NotNull(session.Document.ActiveViewport);

            Run(session, "ZOOM", "C", "200,300", "75");
            Assert.Equal("75.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(200.0 300.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "PSPACE");
            Assert.Equal("200.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(100.0 50.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));
        }

        [Fact]
        public void ViewSizeAndViewCtr_InHeadlessPaperSpace_RestoreSavedSheetViewportOne()
        {
            CadDocument document = Blank();
            DxfLayout layout = document.Spaces[1].Layout;
            DxfViewport sheet = layout.Initialize();
            sheet.ViewCenter = new GeometryHelper.Geometry.GeoPoint2(120.0, 80.0);
            sheet.ViewHeight = 250.0;

            CadCommandSession session = Session(document);
            Assert.Null(session.View);
            Run(session, "TILEMODE", "0");

            Assert.Equal("250.0", Value(session, "(getvar \"VIEWSIZE\")"));
            Assert.Equal("(120.0 80.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));
        }
    }
}
