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

            // Restore, add a second viewport (with one OFF and one ON): AutoCAD 2021 prompts to select a viewport.
            Run(session, "VPMIN");
            Entity<DxfViewport>(document, only).On = false;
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

            // 2) Paper space: ZOOM 2XP and ZOOM S 0.5XP scale the paper view like nX.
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

            // MVIEW NEw: model box (10,10)-(90,70), Enter to accept, placed at (5,4).
            Run(session, "MVIEW", "NE", P(10, 10), P(90, 70), Enter, P(5, 4));
            Assert.False(session.IsRunning);
            DxfViewport fromNew = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(5.0, fromNew.CenterPoint.X, 6);
            Assert.Equal(4.0, fromNew.CenterPoint.Y, 6);
            Assert.Equal(50.0, fromNew.ViewCenter.X, 6);
            Assert.Equal(40.0, fromNew.ViewCenter.Y, 6);
            Assert.Equal(60.0, fromNew.ViewHeight, 6);
            Assert.Equal(80.0 / 60.0, fromNew.Width / fromNew.Height, 6);
            Assert.True(document.Undo());

            // MVIEW NAmed: named model view MyView placed at (2,2).
            Run(session, "MVIEW", "NA", "MyView", P(2, 2));
            Assert.False(session.IsRunning);
            DxfViewport fromNamed = Assert.Single(All<DxfViewport>(layout), v => v.Number != 1);
            Assert.Equal(2.0, fromNamed.CenterPoint.X, 6);
            Assert.Equal(2.0, fromNamed.CenterPoint.Y, 6);
        }
    }
}
