using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for fix3-audit43 viewport command findings (rows 1, 6, 9, 10, 13, 14, 16), verified against
    /// AutoCAD 2021's accoreconsole.
    /// </summary>
    public sealed class ViewportCommandsAudit43Tests
    {
        [Fact]
        public void Row14_FirstMspace_OnLayoutWithMultipleViewports_EntersTheNewestViewport()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 80), Enter);
            document.CurrentSpace = document.Spaces[1];

            Run(session, "MVIEW", P(0, 0), P(40, 30));
            string first = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            Run(session, "MVIEW", P(50, 0), P(90, 30));
            string second = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            Assert.NotEqual(first, second);

            Run(session, "MSPACE");

            Assert.NotNull(document.ActiveViewport);
            Assert.Equal(second, document.ActiveViewport.Handle);

            // Turning the newest viewport off makes MSPACE fall back to the newest enterable one.
            Run(session, "PSPACE");
            Entity<DxfViewport>(document, second).On = false;
            Run(session, "MSPACE");
            Assert.NotNull(document.ActiveViewport);
            Assert.Equal(first, document.ActiveViewport.Handle);
        }

        [Fact]
        public void Row13_Vpclip_OffersDeleteInPromptOnlyWhenViewportIsClipped()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            // Unclipped viewport hides Delete from the prompt.
            Run(session, "VPCLIP", new[] { vp });
            Assert.Equal("Select clipping object or [Polygonal] <Polygonal>:", session.PromptText);
            Run(session, Enter, P(30, 30), P(190, 30), P(110, 90), Enter);
            Assert.True(Entity<DxfViewport>(document, vp).NonRectClipOn);

            // Clipped viewport shows Delete in the prompt.
            Run(session, "VPCLIP", new[] { vp });
            Assert.Equal("Select clipping object or [Polygonal/Delete] <Polygonal>:", session.PromptText);
            Run(session, "D");
            Assert.False(session.IsRunning);
            Assert.False(Entity<DxfViewport>(document, vp).NonRectClipOn);
        }

        [Fact]
        public void Row16_Vpscale_ReportsScaleAndEndsWithoutAskingForANewScale()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            Run(session, "VPSCALE", new[] { vp });

            Assert.False(session.IsRunning);
            Assert.Contains("PS:MS == 1:10", session.History);
            Assert.Contains("Viewport Scale Factor = 0.1000", session.History);
        }

        [Fact]
        public void Row9_Vpmax_WithZeroViewportsPrintsMessageAndEnds_AndWithOneViewportMaximizesDirectly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;

            // 0 viewports: AutoCAD 2021 prints "No viewports available to maximize." and exits immediately.
            Run(session, "VPMAX");
            Assert.False(session.IsRunning);
            Assert.Equal("No viewports available to maximize.", session.History.Last());
            Assert.False(document.IsViewportMaximized);

            // 1 viewport (ON): AutoCAD 2021 maximizes it directly without prompting.
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string only = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            Run(session, "VPMAX");
            Assert.False(session.IsRunning);
            Assert.True(document.IsViewportMaximized);
            Assert.Equal(only, document.MaximizedViewportHandle);
            Assert.Equal(only, document.ActiveViewport?.Handle);

            // Restore, turn the sole viewport off: AutoCAD 2021 still prompts "Select a viewport to maximize:".
            Run(session, "VPMIN");
            Entity<DxfViewport>(document, only).On = false;
            Run(session, "VPMAX");
            Assert.True(session.IsRunning);
            Assert.Equal("Select a viewport to maximize:", session.PromptText);
            Run(session, Esc);
            Assert.False(session.IsRunning);

            // Add a second viewport (with one OFF and one ON): AutoCAD 2021 prompts to select a viewport.
            Run(session, "MVIEW", P(230, 10), P(330, 110));
            string second = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            Run(session, "VPMAX");
            Assert.True(session.IsRunning);
            Assert.Equal("Select a viewport to maximize:", session.PromptText);
            Run(session, (object)new[] { second });
            Assert.False(session.IsRunning);
            Assert.Equal(second, document.MaximizedViewportHandle);
        }

        [Fact]
        public void Row10_ZoomNxp_WorksInModelSpacePaperSpaceAndLockedViewportWithSpaceMessages()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));

            // 1) Model space: ZOOM 2XP and ZOOM S 0.5XP scale the current view like nX.
            var modelView = new CadView(1000, 500);
            modelView.ZoomToHeight(1000, 500, 1000);
            session.View = modelView;
            double startModelPpu = modelView.PixelsPerUnit;

            Run(session, "ZOOM", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(2.0 * startModelPpu, modelView.PixelsPerUnit, 9);

            Run(session, "ZOOM", "S", "0.5XP");
            Assert.False(session.IsRunning);
            Assert.Equal(startModelPpu, modelView.PixelsPerUnit, 9);

            // Model space ZOOM Center nXP scales relative to current view (AutoCAD 2021 probe3).
            Run(session, "ZOOM", "C", P(50, 40), "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(50.0, modelView.CenterX, 6);
            Assert.Equal(40.0, modelView.CenterY, 6);
            Assert.Equal(2.0 * startModelPpu, modelView.PixelsPerUnit, 9);

            // 2) Paper space: ZOOM 2XP, ZOOM S 0.5XP and ZOOM C nXP scale the paper view like nX.
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            var paperView = new CadView(800, 600);
            paperView.ZoomTo(new DisplayBox(0, 0, 420, 297));
            session.View = paperView;
            double startPaperPpu = paperView.PixelsPerUnit;

            Run(session, "ZOOM", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(2.0 * startPaperPpu, paperView.PixelsPerUnit, 9);

            Run(session, "ZOOM", "S", "0.5XP");
            Assert.False(session.IsRunning);
            Assert.Equal(startPaperPpu, paperView.PixelsPerUnit, 9);

            Run(session, "ZOOM", "C", P(5, 4), "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(5.0, paperView.CenterX, 6);
            Assert.Equal(4.0, paperView.CenterY, 6);
            Assert.Equal(2.0 * startPaperPpu, paperView.PixelsPerUnit, 9);
            Run(session, "ZOOM", "S", "0.5XP");
            Assert.Equal(startPaperPpu, paperView.PixelsPerUnit, 9);

            // 3) Locked viewport in MSPACE: prints AutoCAD's space-switch messages, keeps viewport ViewHeight, scales paper.
            Entity<DxfViewport>(document, vp).Locked = true;
            double vpHeightBefore = Entity<DxfViewport>(document, vp).ViewHeight;
            Assert.True(document.EnterViewport(vp));

            int historyBefore = session.History.Count;
            Run(session, "ZOOM", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(vpHeightBefore, Entity<DxfViewport>(document, vp).ViewHeight, 9);
            Assert.Equal(2.0 * startPaperPpu, paperView.PixelsPerUnit, 9);
            Assert.Equal(vp, document.ActiveViewport?.Handle);
            string[] added = session.History.Skip(historyBefore).ToArray();
            Assert.Contains("Viewport is view-locked. Switching to Paper space.", added);
            Assert.Equal("Switching back to Model space.", added.Last());

            // ZOOM S 0.5XP in a locked viewport also switches to paper space and back.
            historyBefore = session.History.Count;
            Run(session, "ZOOM", "S", "0.5XP");
            Assert.False(session.IsRunning);
            Assert.Equal(vpHeightBefore, Entity<DxfViewport>(document, vp).ViewHeight, 9);
            Assert.Equal(startPaperPpu, paperView.PixelsPerUnit, 9);
            Assert.Equal(vp, document.ActiveViewport?.Handle);
            added = session.History.Skip(historyBefore).ToArray();
            Assert.Contains("Viewport is view-locked. Switching to Paper space.", added);
            Assert.Equal("Switching back to Model space.", added.Last());
        }

        [Fact]
        public void Row6_MviewFit_UsesPrintableAreaNotWholeSheet()
        {
            // Letter 11x8.5 in landscape with 0.25 in margins: sheet (-0.25,-0.25)-(10.75,8.25), printable (0,0)-(10.5,8.0).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 80), Enter);
            CadSpace layout = document.Spaces[1];
            layout.Layout.CanonicalMediaName = "Letter_(215.90_x_279.40_MM)";
            layout.Layout.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            layout.Layout.PlotRotation = DxfPlotRotation.Degrees090;
            layout.Layout.PlotPaperMargins = new DxfExtents2d(
                new GeometryHelper.Geometry.GeoPoint2(6.35, 6.35),
                new GeometryHelper.Geometry.GeoPoint2(6.35, 6.35)
            );
            layout.Layout.PlotOrigin = new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0);
            layout.ForgetPaper();
            document.CurrentSpace = layout;

            Run(session, "MVIEW", "F");

            DxfViewport vp = All<DxfViewport>(layout).Last(v => v.Number != 1);
            Assert.Equal(5.25, vp.CenterPoint.X, 6);
            Assert.Equal(4.0, vp.CenterPoint.Y, 6);
            Assert.Equal(10.5, vp.Width, 6);
            Assert.Equal(8.0, vp.Height, 6);

            // A3 420x297 mm with 7.5 mm side margins and 20 mm top/bottom margins: printable (0,0)-(405,257).
            CadDocument a3Doc = LayoutTests.TwoViewports();
            CadSpace plan = a3Doc.Spaces.Single(s => s.Name == "Plan");
            a3Doc.CurrentSpace = plan;
            CadCommandSession a3Session = Session(a3Doc);
            Run(a3Session, "MVIEW", Enter);

            DxfViewport a3Vp = All<DxfViewport>(plan).Last(v => v.Number != 1);
            Assert.Equal(202.5, a3Vp.CenterPoint.X, 6);
            Assert.Equal(128.5, a3Vp.CenterPoint.Y, 6);
            Assert.Equal(405.0, a3Vp.Width, 6);
            Assert.Equal(257.0, a3Vp.Height, 6);

            // Non-zero PlotOrigin (1, 0.5) in on zero-margin Letter: Landscape -> (4.5, 3.75) 11x8.5; Portrait -> (3.25, 5.0) 8.5x11 (r2-probe2, r2-probe3).
            CadDocument origDoc = Blank();
            CadSpace origLay = origDoc.Spaces[1];
            origLay.Layout.CanonicalMediaName = "Letter_(215.90_x_279.40_MM)";
            origLay.Layout.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            origLay.Layout.PlotRotation = DxfPlotRotation.Degrees090;
            origLay.Layout.PlotPaperMargins = new DxfExtents2d(
                new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0),
                new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0)
            );
            origLay.Layout.PlotOrigin = new GeometryHelper.Geometry.GeoPoint2(25.4, 12.7);
            origLay.ForgetPaper();
            origDoc.CurrentSpace = origLay;
            CadCommandSession origSession = Session(origDoc);
            Run(origSession, "MVIEW", "F");
            DxfViewport landOrigVp = All<DxfViewport>(origLay).Last(v => v.Number != 1);
            Assert.Equal(4.5, landOrigVp.CenterPoint.X, 6);
            Assert.Equal(3.75, landOrigVp.CenterPoint.Y, 6);
            Assert.Equal(11.0, landOrigVp.Width, 6);
            Assert.Equal(8.5, landOrigVp.Height, 6);

            origLay.Layout.PlotRotation = DxfPlotRotation.Degrees000;
            origLay.ForgetPaper();
            Run(origSession, "MVIEW", "F");
            DxfViewport portOrigVp = All<DxfViewport>(origLay).Last(v => v.Number != 1);
            Assert.Equal(3.25, portOrigVp.CenterPoint.X, 6);
            Assert.Equal(5.0, portOrigVp.CenterPoint.Y, 6);
            Assert.Equal(8.5, portOrigVp.Width, 6);
            Assert.Equal(11.0, portOrigVp.Height, 6);
        }

        private const string ExpectedMviewPrompt =
            "Specify corner of viewport or [ON/OFF/Fit/Shadeplot/Lock/NEw/NAmed/Object/Polygonal/Restore/LAyer/2/3/4] <Fit>:";

        [Theory]
        [InlineData("MVIEW")]
        [InlineData("VPORTS")]
        [InlineData("-VPORTS")]
        public void Row1_MviewAndVportsOnLayout_ShowFullAutoCad2021Prompt(string command)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];

            Run(session, command);
            Assert.True(session.IsRunning);
            Assert.Equal(ExpectedMviewPrompt, session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row1_Mview_OnOffLockShadeplotAndLayerReset_MatchAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "N", "L1", Enter);
            Run(session, "LINE", P(0, 0), P(100, 80), Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(90, 70));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            // Lock: empty Enter refuses with "Invalid option keyword." and re-asks, then ON locks and OFF unlocks.
            Run(session, "MVIEW", "L", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid option keyword.", session.History.Last());
            Assert.Equal("Viewport View Locking [ON/OFF]:", session.PromptText);
            Run(session, "ON", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.True(Entity<DxfViewport>(document, vp).Locked);

            Run(session, "-VPORTS", "L", "OFF", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.False(Entity<DxfViewport>(document, vp).Locked);

            // OFF and ON toggle viewport.On (and group 68 / 90 bit 0x20000).
            Run(session, "MVIEW", "OFF", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.False(Entity<DxfViewport>(document, vp).On);

            Run(session, "MVIEW", "ON", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.True(Entity<DxfViewport>(document, vp).On);

            // Shadeplot: Hidden sets both ShadePlot=Hidden and HiddenLinesRemoved=true; Wireframe/AsDisplayed clear HiddenLinesRemoved.
            Run(session, "MVIEW", "S", "H", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(DxfShadePlotType.Hidden, Entity<DxfViewport>(document, vp).ShadePlot);
            Assert.True(Entity<DxfViewport>(document, vp).HiddenLinesRemoved);

            Run(session, "MVIEW", "S", "W", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(DxfShadePlotType.Wireframe, Entity<DxfViewport>(document, vp).ShadePlot);
            Assert.False(Entity<DxfViewport>(document, vp).HiddenLinesRemoved);

            Run(session, "MVIEW", "S", "A", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(DxfShadePlotType.AsDisplayed, Entity<DxfViewport>(document, vp).ShadePlot);
            Assert.False(Entity<DxfViewport>(document, vp).HiddenLinesRemoved);

            // LAyer: No returns to main MVIEW prompt; Yes removes viewport layer property overrides.
            Assert.True(
                CadViewportLayerEditor
                    .SetColor(document, vp, "L1", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1))
                    .Succeeded
            );
            Assert.True(document.Database.LayerTable["L1"].HasViewportOverrides(Entity<DxfViewport>(document, vp)));

            Run(session, "MVIEW", "LA", "N");
            Assert.True(session.IsRunning);
            Assert.Equal(ExpectedMviewPrompt, session.PromptText);
            Run(session, Esc);

            Run(session, "MVIEW", "LA", "Y", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            Assert.False(document.Database.LayerTable["L1"].HasViewportOverrides(Entity<DxfViewport>(document, vp)));
        }

        [Fact]
        public void Row1_Mview_MultiViewport234RestoreNewAndNamed_CreateExpectedViewports()
        {
            CadDocument document = Blank();
            document.Database.Measurement = DxfMeasurementValue.English;
            CadSpace layout = document.Spaces[1];
            layout.Layout.CanonicalMediaName = "Letter_(215.90_x_279.40_MM)";
            layout.Layout.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            layout.Layout.PlotRotation = DxfPlotRotation.Degrees090;
            layout.Layout.PlotPaperMargins = new DxfExtents2d(
                new GeometryHelper.Geometry.GeoPoint2(6.35, 6.35),
                new GeometryHelper.Geometry.GeoPoint2(6.35, 6.35)
            );
            layout.Layout.PlotOrigin = new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0);
            layout.ForgetPaper();

            CadCommandSession session = Session(document);
            Run(session, "-SCALELISTEDIT", "R", "Y", "E");
            Run(session, "LINE", P(0, 0), P(100, 80), Enter);

            // Save a 2-vertical tiled config in Model space and a named model view.
            Run(session, "-VPORTS", "2", "V");
            Run(session, "-VPORTS", "SA", "My2V");
            Run(session, "-VPORTS", "SI");
            Run(session, "-VIEW", "S", "MyView");

            document.CurrentSpace = layout;

            // MVIEW 2 Vertical Fit -> two 5.25 x 8.0 viewports covering printable area (0,0)-(10.5,8.0).
            Run(session, "MVIEW", "2", "V", "F");
            DxfViewport[] two = All<DxfViewport>(layout).Where(v => v.Number != 1).ToArray();
            Assert.Equal(2, two.Length);
            Assert.Equal(5.25, two[0].Width, 6);
            Assert.Equal(8.0, two[0].Height, 6);
            Assert.Equal(2.625, two[0].CenterPoint.X, 6);
            Assert.Equal(7.875, two[1].CenterPoint.X, 6);
            Assert.True(document.Undo());
            Assert.DoesNotContain(All<DxfViewport>(layout), v => v.Number != 1);

            // MVIEW 3 Right on (0,0)-(10,6): two 5x3 left viewports and one 5x6 right viewport.
            Run(session, "MVIEW", "3", "R", P(0, 0), P(10, 6));
            DxfViewport[] three = All<DxfViewport>(layout).Where(v => v.Number != 1).ToArray();
            Assert.Equal(3, three.Length);
            Assert.Contains(three, v =>
                System.Math.Abs(v.CenterPoint.X - 7.5) < 1e-6 && System.Math.Abs(v.Height - 6.0) < 1e-6
            );
            Assert.Contains(three, v =>
                System.Math.Abs(v.CenterPoint.X - 2.5) < 1e-6 && System.Math.Abs(v.CenterPoint.Y - 4.5) < 1e-6
            );
            Assert.Contains(three, v =>
                System.Math.Abs(v.CenterPoint.X - 2.5) < 1e-6 && System.Math.Abs(v.CenterPoint.Y - 1.5) < 1e-6
            );
            Assert.True(document.Undo());

            // MVIEW 4 Fit -> four 5.25 x 4.0 viewports covering (0,0)-(10.5,8.0).
            Run(session, "MVIEW", "4", "F");
            DxfViewport[] four = All<DxfViewport>(layout).Where(v => v.Number != 1).ToArray();
            Assert.Equal(4, four.Length);
            Assert.All(four, v =>
            {
                Assert.Equal(5.25, v.Width, 6);
                Assert.Equal(4.0, v.Height, 6);
            });
            Assert.True(document.Undo());

            // MVIEW Restore: missing name refuses & re-asks, then My2V on (0,0)-(10,6) creates two 5x6 viewports.
            Run(session, "MVIEW", "R", "NoSuch");
            Assert.True(session.IsRunning);
            Assert.Equal("Cannot find viewport configuration \"NoSuch\".", session.History.Last());
            Run(session, "My2V", P(0, 0), P(10, 6));
            Assert.False(session.IsRunning);
            DxfViewport[] restored = All<DxfViewport>(layout).Where(v => v.Number != 1).ToArray();
            Assert.Equal(2, restored.Length);
            Assert.All(restored, v =>
            {
                Assert.Equal(5.0, v.Width, 6);
                Assert.Equal(6.0, v.Height, 6);
            });
            Assert.True(document.Undo());

            // MVIEW NEw: model box (10,10)-(90,70), invalid text re-prompts with "Invalid window specification.", Enter accepts, placed at (5,4).
            // On Letter 11x8.5 (imperial scales), AutoCAD 2021 picks 1/24 (1/2" = 1'-0") -> 3.333333 x 2.5 (probe5, r2-probe1).
            Run(session, "MVIEW", "NE", P(10, 10), P(90, 70), "BadText");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid window specification.", session.History.Last());
            Assert.Equal("Specify first corner (or press ENTER to accept):", session.PromptText);
            Run(session, Enter, P(5, 4));
            Assert.False(session.IsRunning);
            DxfViewport fromNew = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(5.0, fromNew.CenterPoint.X, 6);
            Assert.Equal(4.0, fromNew.CenterPoint.Y, 6);
            Assert.Equal(80.0 / 24.0, fromNew.Width, 5);
            Assert.Equal(2.5, fromNew.Height, 5);
            Assert.Equal(50.0, fromNew.ViewCenter.X, 6);
            Assert.Equal(40.0, fromNew.ViewCenter.Y, 6);
            Assert.Equal(60.0, fromNew.ViewHeight, 6);
            Assert.True(document.Undo());

            // Additional AutoCAD 2021 NEw measured sizes on Letter 11x8.5 (r2-probe1): 200x100 -> 1/48 (4.166667 x 2.083333), 20x100 -> 1/16 (1.25 x 6.25), 4x3 -> 1:1 (4 x 3).
            Run(session, "MVIEW", "NE", P(0, 0), P(200, 100), Enter, P(5, 4));
            DxfViewport wide = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(200.0 / 48.0, wide.Width, 5);
            Assert.Equal(100.0 / 48.0, wide.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(20, 100), Enter, P(5, 4));
            DxfViewport tall = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(1.25, tall.Width, 5);
            Assert.Equal(6.25, tall.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(4, 3), Enter, P(5, 4));
            DxfViewport small = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(4.0, small.Width, 5);
            Assert.Equal(3.0, small.Height, 5);
            Assert.True(document.Undo());

            // Exact Letter 11x8.5 boundaries (0.45*11=4.95, 0.95*8.5=8.075; r2-probe5, r2-probe6, r3-probe1):
            // 4.95x1 -> 1:1, 4.9501x1 & 4.96x1 -> 1/2; 1x8.075 -> 1:1, 1x8.0751 & 1x8.08 -> 1/2.
            Run(session, "MVIEW", "NE", P(0, 0), P(4.95, 1), Enter, P(5, 4));
            DxfViewport letterWIn = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(4.95, letterWIn.Width, 5);
            Assert.Equal(1.0, letterWIn.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(4.9501, 1), Enter, P(5, 4));
            DxfViewport letterWOut = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(2.47505, letterWOut.Width, 5);
            Assert.Equal(0.5, letterWOut.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(4.96, 1), Enter, P(5, 4));
            DxfViewport letterWOut2 = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(2.48, letterWOut2.Width, 5);
            Assert.Equal(0.5, letterWOut2.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(1, 8.075), Enter, P(5, 4));
            DxfViewport letterHIn = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(1.0, letterHIn.Width, 5);
            Assert.Equal(8.075, letterHIn.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(1, 8.0751), Enter, P(5, 4));
            DxfViewport letterHOut = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(0.5, letterHOut.Width, 5);
            Assert.Equal(4.03755, letterHOut.Height, 5);
            Assert.True(document.Undo());

            Run(session, "MVIEW", "NE", P(0, 0), P(1, 8.08), Enter, P(5, 4));
            DxfViewport letterHOut2 = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(0.5, letterHOut2.Width, 5);
            Assert.Equal(4.04, letterHOut2.Height, 5);
            Assert.True(document.Undo());

            // MVIEW NAmed: ? lists saved views like -VIEW ?, unknown name prints "Cannot find view \"NoSuchView\".", MyView placed at (2,2) picks exact AutoCAD scale.
            DxfViewTableRecord myView = document.Database.ViewTable["MyView"];
            myView.Width = 17.654784;
            myView.Height = 10.0;
            Run(session, "MVIEW", "NA", "?", "*", "NoSuchView");
            Assert.True(session.IsRunning);
            Assert.Contains("Saved views:", session.History);
            Assert.Contains("View name                        Space", session.History);
            Assert.Equal("Cannot find view \"NoSuchView\".", session.History.Last());
            Run(session, "MyView", P(2, 2));
            Assert.False(session.IsRunning);
            DxfViewport fromNamed = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(2.0, fromNamed.CenterPoint.X, 6);
            Assert.Equal(2.0, fromNamed.CenterPoint.Y, 6);
            Assert.Equal(17.654784 / 4.0, fromNamed.Width, 4);
            Assert.Equal(2.5, fromNamed.Height, 5);
            Assert.True(document.Undo());

            // Second sheet: AutoCAD 2021's measured "Microsoft Print to PDF" A3 Landscape 419.988983 x 297.010651 mm (r2-probe1, r2-probe6, r3-probe1):
            // Imperial scales: 8000x6000 -> 1/48 (166.666667 x 125.0), 2000x6000 -> 1/24 (83.333333 x 250.0),
            // and measured thresholds (0.45*419.988983=188.995042, 0.95*297.010651=282.160118):
            // 188.99x10 -> 1:1, 189x10 -> 1/2, 10x282.15 -> 1:1, 10x282.16 -> 1:1, 10x283 -> 1/2.
            CadDocument a3Doc = Blank();
            a3Doc.Database.Measurement = DxfMeasurementValue.English;
            CadSpace a3Layout = a3Doc.Spaces[1];
            a3Layout.Layout.CanonicalMediaName = "ISO_A3_(297.010651_x_419.988983_MM)";
            a3Layout.Layout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
            a3Layout.Layout.PlotRotation = DxfPlotRotation.Degrees090;
            a3Layout.Layout.PlotPaperMargins = new DxfExtents2d(
                new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0),
                new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0)
            );
            a3Layout.Layout.PlotOrigin = new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0);
            a3Layout.ForgetPaper();
            a3Doc.CurrentSpace = a3Layout;
            CadCommandSession a3Session = Session(a3Doc);
            Run(a3Session, "-SCALELISTEDIT", "R", "Y", "E");

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(8000, 6000), Enter, P(200, 150));
            DxfViewport a3Wide = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(8000.0 / 48.0, a3Wide.Width, 5);
            Assert.Equal(125.0, a3Wide.Height, 5);
            Assert.True(a3Doc.Undo());

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(2000, 6000), Enter, P(200, 150));
            DxfViewport a3Tall = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(2000.0 / 24.0, a3Tall.Width, 5);
            Assert.Equal(250.0, a3Tall.Height, 5);
            Assert.True(a3Doc.Undo());

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(188.99, 10), Enter, P(200, 150));
            DxfViewport a3EdgeWIn = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(188.99, a3EdgeWIn.Width, 5);
            Assert.Equal(10.0, a3EdgeWIn.Height, 5);
            Assert.True(a3Doc.Undo());

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(189, 10), Enter, P(200, 150));
            DxfViewport a3EdgeWOut = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(94.5, a3EdgeWOut.Width, 5);
            Assert.Equal(5.0, a3EdgeWOut.Height, 5);
            Assert.True(a3Doc.Undo());

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(10, 282.15), Enter, P(200, 150));
            DxfViewport a3EdgeHIn = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(10.0, a3EdgeHIn.Width, 5);
            Assert.Equal(282.15, a3EdgeHIn.Height, 5);
            Assert.True(a3Doc.Undo());

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(10, 282.16), Enter, P(200, 150));
            DxfViewport a3EdgeHIn2 = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(10.0, a3EdgeHIn2.Width, 5);
            Assert.Equal(282.16, a3EdgeHIn2.Height, 5);
            Assert.True(a3Doc.Undo());

            Run(a3Session, "MVIEW", "NE", P(0, 0), P(10, 283), Enter, P(200, 150));
            DxfViewport a3EdgeHOut = Assert.Single(All<DxfViewport>(a3Layout), v => v.Number != 1);
            Assert.Equal(5.0, a3EdgeHOut.Width, 5);
            Assert.Equal(141.5, a3EdgeHOut.Height, 5);
        }

        [Fact]
        public void Row1_Mview_ShadeplotVisualStyles_WorksOnBlankDrawingWithoutVisualStyles()
        {
            CadDocument document = Blank();
            Assert.Null(document.Database.VisualStyleDictionary);
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(90, 70));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            // Default Realistic on a new database creates ACAD_VISUALSTYLE and sets (170 . 4) with a valid group 333 object.
            Run(session, "MVIEW", "S", "V", Enter, new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            DxfViewport viewport = Entity<DxfViewport>(document, vp);
            Assert.Equal(DxfShadePlotType.VisualStyle, viewport.ShadePlot);
            Assert.False(viewport.HiddenLinesRemoved);
            Assert.NotNull(document.Database.VisualStyleDictionary);
            Assert.True(document.Database.VisualStyleDictionary.Contains("Realistic"));
            string realisticHandle = document.Database.VisualStyleDictionary.GetAt("Realistic").Handle;
            Run(session, "(cdr (assoc 5 (entget (cdr (assoc 333 (entget (handent \"" + vp + "\")))))))");
            Assert.Equal("\"" + realisticHandle + "\"", session.History.Last());

            // Other -> ? lists built-in styles, unknown name writes AutoCAD's refusal and re-asks, then Hidden applies.
            Run(session, "MVIEW", "S", "V", "O", "?", "NoSuchStyle");
            Assert.True(session.IsRunning);
            Assert.Contains("  \"Realistic\"", session.History);
            Assert.Equal("The \"NoSuchStyle\" visual style does not exist", session.History.Last());
            Assert.Equal("Enter a visual style name or [?]:", session.PromptText);
            Run(session, "Hidden", new[] { vp }, Enter);
            Assert.False(session.IsRunning);
            DxfViewport hiddenVp = Entity<DxfViewport>(document, vp);
            Assert.Equal(DxfShadePlotType.VisualStyle, hiddenVp.ShadePlot);
            Assert.True(document.Database.VisualStyleDictionary.Contains("Hidden"));
            string hiddenHandle = document.Database.VisualStyleDictionary.GetAt("Hidden").Handle;
            Run(session, "(cdr (assoc 5 (entget (cdr (assoc 333 (entget (handent \"" + vp + "\")))))))");
            Assert.Equal("\"" + hiddenHandle + "\"", session.History.Last());

            // Undo reverses Hidden -> Realistic -> AsDisplayed cleanly.
            Assert.True(document.Undo());
            Assert.Equal(DxfShadePlotType.VisualStyle, Entity<DxfViewport>(document, vp).ShadePlot);
            Assert.True(document.Undo());
            Assert.Equal(DxfShadePlotType.AsDisplayed, Entity<DxfViewport>(document, vp).ShadePlot);

            // Re-apply Realistic on Blank() AND test CadTemplate.CreateMetric(): both must survive DWG save and reopen
            // with ACAD_VISUALSTYLE holding Realistic and the viewport's group 333 pointing at it.
            string tempDir = Path.Combine(Path.GetTempPath(), "gk", "lay43a-vs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                Run(session, "MVIEW", "S", "V", Enter, new[] { vp }, Enter);
                string blankDwg = Path.Combine(tempDir, "blank-vs.dwg");
                CadDrawingFile.Save(document.Database, blankDwg);
                AssertVisualStyleSurvivesDwg(blankDwg, vp, "Realistic");

                CadDocument metricDoc = CadDocument.From(CadTemplate.CreateMetric(), "metric.dwg");
                Assert.Null(metricDoc.Database.VisualStyleDictionary);
                CadCommandSession metricSession = Session(metricDoc);
                metricDoc.CurrentSpace = metricDoc.Spaces[1];
                Run(metricSession, "MVIEW", P(10, 10), P(200, 150));
                string metricVp = All<DxfViewport>(metricDoc.CurrentSpace).Last(v => v.Number != 1).Handle;
                Run(metricSession, "MVIEW", "S", "V", Enter, new[] { metricVp }, Enter);
                string metricDwg = Path.Combine(tempDir, "metric-vs.dwg");
                CadDrawingFile.Save(metricDoc.Database, metricDwg);
                AssertVisualStyleSurvivesDwg(metricDwg, metricVp, "Realistic");

                // R2007 (AC1021) and R2010 (AC1024) drawings (in-memory and opened from DXF/DWG files) saved with
                // default DWG (AC1032) and each R2007+ DWG version must keep the visual style and group 333 intact.
                foreach (string sourceVersion in new[] { "AC1021", "AC1024" })
                {
                    string seedDxf = Path.Combine(tempDir, "seed-" + sourceVersion + ".dxf");
                    string seedDwg = Path.Combine(tempDir, "seed-" + sourceVersion + ".dwg");
                    var seedDb = new DxfDatabase(sourceVersion);
                    CadDrawingFile.Save(seedDb, seedDxf, sourceVersion, null, null);
                    CadDrawingFile.Save(seedDb, seedDwg, sourceVersion, null, null);

                    foreach (string sourcePath in new[] { seedDxf, seedDwg })
                    {
                        string ext = Path.GetExtension(sourcePath).TrimStart('.');
                        CadDocument olderDoc = CadDocument.Open(sourcePath);
                        Assert.Null(olderDoc.Database.VisualStyleDictionary);
                        CadCommandSession olderSession = Session(olderDoc);
                        olderDoc.CurrentSpace = olderDoc.Spaces[1];
                        Run(olderSession, "MVIEW", P(10, 10), P(100, 80));
                        string olderVp = All<DxfViewport>(olderDoc.CurrentSpace).Last(v => v.Number != 1).Handle;
                        Run(olderSession, "MVIEW", "S", "V", Enter, new[] { olderVp }, Enter);

                        foreach (string saveVersion in new string[] { null, "AC1021", "AC1024", "AC1027", "AC1032" })
                        {
                            string tag = saveVersion ?? "default";
                            string outDwg = Path.Combine(tempDir, sourceVersion + "-" + ext + "-to-" + tag + ".dwg");
                            CadDrawingFile.Save(olderDoc.Database, outDwg, saveVersion, null, null);
                            AssertVisualStyleSurvivesDwg(outDwg, olderVp, "Realistic");
                        }
                    }
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch (IOException)
                {
                    // Ignore transient locks on temp cleanup.
                }
            }
        }

        private static void AssertVisualStyleSurvivesDwg(string dwgPath, string vpHandle, string styleName)
        {
            CadDocument reopened = CadDocument.Open(dwgPath);
            Assert.NotNull(reopened.Database.VisualStyleDictionary);
            Assert.True(reopened.Database.VisualStyleDictionary.Contains(styleName));
            DxfViewport reopenedVp = Entity<DxfViewport>(reopened, vpHandle);
            Assert.Equal(DxfShadePlotType.VisualStyle, reopenedVp.ShadePlot);
            Assert.False(reopenedVp.HiddenLinesRemoved);
            string expectedHandle = reopened.Database.VisualStyleDictionary.GetAt(styleName).Handle;
            CadCommandSession reopenedSession = Session(reopened);
            Run(reopenedSession, "(cdr (assoc 5 (entget (cdr (assoc 333 (entget (handent \"" + vpHandle + "\")))))))");
            Assert.Equal("\"" + expectedHandle + "\"", reopenedSession.History.Last());
        }
    }
}
