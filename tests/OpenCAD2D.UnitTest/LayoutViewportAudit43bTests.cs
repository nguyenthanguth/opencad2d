using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Layout and viewport parity with AutoCAD 2021 (audit43 package lay43b): PSLTSCALE, VPLAYER, MAXACTVP,
    /// LAYOUTREGENCTL, CVPORT, -PAGESETUP/-PLOT, TILEMODE, CHSPACE, and prompts/messages.
    /// </summary>
    public class LayoutViewportAudit43bTests
    {
        [Fact]
        public void Vplayer_Newfrz_SetsViewportVisibilityDefault_FreezesInFutureViewports_AndSurvivesReset()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            string vp1 = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;

            Run(session, "VPLAYER", "N", "LNewFrz", Enter);

            DxfLayerTableRecord layer = document.Database.LayerTable["LNewFrz"];
            Assert.True(layer.ViewportVisibilityDefault);
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(layer));

            Run(session, "MV", P(120, 10), P(220, 90));
            string vp2 = All<DxfViewport>(document.CurrentSpace)
                .Where(v => v.Number != 1 && v.Handle != vp1)
                .Single()
                .Handle;
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(layer));

            Run(session, "VPLAYER", "R", "*", "A", Enter);
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(layer));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(layer));
        }

        [Fact]
        public void Vplayer_AllAndExceptCurrent_AffectViewportsAcrossAllLayouts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "L1").Succeeded);
            Assert.True(CadLayerEditor.Add(document, "L2").Succeeded);

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            Run(session, "MV", P(120, 10), P(220, 90));
            var l1Vps = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number != 1).ToList();
            string l1PaperVp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1).Handle;
            string vp1 = l1Vps[0].Handle;
            string vp2 = l1Vps[1].Handle;

            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0"); // LAYOUTCREATEVIEWPORT 1 gives a new layout a viewport of its own; this test adds its viewport itself, on an empty layout.
            Run(session, "LAYOUT", "N", "Zeta");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Zeta");
            Run(session, "MV", P(10, 10), P(110, 90));
            string zetaVp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;
            string zetaPaperVp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1).Handle;

            document.CurrentSpace = document.Spaces[1];
            Assert.True(document.EnterViewport(vp1));

            // All freezes L1 in Layout1's and Zeta's viewports (including id-1 paper viewports as AutoCAD 2021 does).
            Run(session, "VPLAYER", "F", "L1", "A", Enter);
            DxfLayerTableRecord l1 = document.Database.LayerTable["L1"];
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(l1));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(l1));
            Assert.True(Entity<DxfViewport>(document, l1PaperVp).IsLayerFrozenInViewport(l1));
            Assert.True(Entity<DxfViewport>(document, zetaVp).IsLayerFrozenInViewport(l1));
            Assert.True(Entity<DxfViewport>(document, zetaPaperVp).IsLayerFrozenInViewport(l1));

            // eXcept current in MSPACE freezes L2 in vp2, Layout1 id-1, Zeta vp and Zeta id-1, leaving current vp1 thawed.
            Run(session, "VPLAYER", "F", "L2", "X", Enter);
            DxfLayerTableRecord l2 = document.Database.LayerTable["L2"];
            Assert.False(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(l2));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(l2));
            Assert.True(Entity<DxfViewport>(document, l1PaperVp).IsLayerFrozenInViewport(l2));
            Assert.True(Entity<DxfViewport>(document, zetaVp).IsLayerFrozenInViewport(l2));
            Assert.True(Entity<DxfViewport>(document, zetaPaperVp).IsLayerFrozenInViewport(l2));

            // eXcept current in PSPACE skips Layout1's id-1 paper viewport while freezing floating viewports and Zeta's id-1.
            Assert.True(CadLayerEditor.Add(document, "L3").Succeeded);
            document.LeaveViewport();
            Run(session, "VPLAYER", "F", "L3", "X", Enter);
            DxfLayerTableRecord l3 = document.Database.LayerTable["L3"];
            Assert.False(Entity<DxfViewport>(document, l1PaperVp).IsLayerFrozenInViewport(l3));
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(l3));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(l3));
            Assert.True(Entity<DxfViewport>(document, zetaVp).IsLayerFrozenInViewport(l3));
            Assert.True(Entity<DxfViewport>(document, zetaPaperVp).IsLayerFrozenInViewport(l3));
        }

        [Fact]
        public void Vplayer_SelectAndQueryInMspace_TemporarilySwitchToPaperSpaceAndBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "L1").Succeeded);

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            string vp1 = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;
            Assert.True(document.EnterViewport(vp1));

            // Select in MSPACE switches to Paper space so picking the viewport frame on paper works.
            Run(session, "VPLAYER", "F", "L1", "S");
            Assert.Null(document.ActiveViewport);
            Assert.Contains("Switching to Paper space.", session.History);
            Run(session, P(10, 10), Enter);
            Assert.Equal(vp1, document.ActiveViewport?.Handle);
            Assert.Contains("Switching to Model space.", session.History);
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(document.Database.LayerTable["L1"]));

            // ? in MSPACE switches to Paper space, prompts Select a viewport:, and switches back.
            int mark = session.History.Count;
            Run(session, "?");
            Assert.Null(document.ActiveViewport);
            Assert.Equal("Select a viewport:", session.PromptText);
            Assert.Contains("Switching to Paper space.", session.History.Skip(mark));
            Run(session, P(10, 10), Enter);
            Assert.Equal(vp1, document.ActiveViewport?.Handle);
            Assert.Contains("Switching to Model space.", session.History.Skip(mark));
            Assert.Contains(
                "Layers currently frozen in viewport " + Entity<DxfViewport>(document, vp1).Number + ":",
                session.History.Skip(mark)
            );
        }

        [Fact]
        public void SystemVariables_MaxactvpLayoutregenctlAndCvport_MatchAutoCAD2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // MAXACTVP: integer 2..64, default 64, stored in $MAXACTVP.
            CadSystemVariable maxactvp = session.Registry.FindVariable("MAXACTVP");
            Assert.NotNull(maxactvp);
            Assert.Equal("64", maxactvp.GetValue(session));
            Run(session, "MAXACTVP", "1");
            Assert.Equal("Requires an integer between 2 and 64.", session.History.Last());
            Run(session, "65");
            Assert.Equal("Requires an integer between 2 and 64.", session.History.Last());
            Run(session, "16");
            Assert.False(session.IsRunning);
            Assert.Equal(16, document.Database.Maxactvp);
            Assert.Equal("16", maxactvp.GetValue(session));
            Assert.True(document.Undo());
            Assert.Equal(64, document.Database.Maxactvp);

            // LAYOUTREGENCTL: integer 0..2, session-kept.
            CadSystemVariable lrc = session.Registry.FindVariable("LAYOUTREGENCTL");
            Assert.NotNull(lrc);
            Run(session, "LAYOUTREGENCTL", "3");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal("0", lrc.GetValue(session));
            Run(session, "LAYOUTREGENCTL", "2");
            Assert.Equal("2", lrc.GetValue(session));

            // CVPORT: Model space tiled viewports.
            CadSystemVariable cvport = session.Registry.FindVariable("CVPORT");
            Assert.NotNull(cvport);
            Assert.Equal("2", cvport.GetValue(session));
            Run(session, "CVPORT", "99");
            Assert.False(session.IsRunning);
            Assert.Equal("Cannot set CVPORT to that value.", session.History.Last());

            Run(session, "-VPORTS", "2", "V");
            int firstTile = document.TiledViewports.Current.Id;
            int otherTile = document.TiledViewports.Tiles.First(t => t.Id != firstTile).Id;
            Run(session, "CVPORT", otherTile.ToString());
            Assert.Equal(otherTile, document.TiledViewports.Current.Id);
            Assert.Equal(otherTile.ToString(), cvport.GetValue(session));

            // CVPORT: Paper space (1) and MSPACE (active viewport number).
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(100, 90));
            Run(session, "MV", P(110, 10), P(200, 90));
            var vps = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number != 1).ToList();
            DxfViewport vp1 = vps[0];
            DxfViewport vp2 = vps[1];

            Assert.Equal("1", cvport.GetValue(session));
            Run(session, "CVPORT", vp1.Number.ToString());
            Assert.Equal("Cannot set CVPORT to that value.", session.History.Last());
            Assert.Null(document.ActiveViewport);

            Assert.True(document.EnterViewport(vp1.Handle));
            Assert.Equal(vp1.Number.ToString(), cvport.GetValue(session));
            Run(session, "CVPORT", "1");
            Assert.Equal("Cannot set CVPORT to that value.", session.History.Last());
            Assert.Equal(vp1.Handle, document.ActiveViewport?.Handle);

            Run(session, "CVPORT", vp2.Number.ToString());
            Assert.Equal(vp2.Handle, document.ActiveViewport?.Handle);
            Assert.Equal(vp2.Number.ToString(), cvport.GetValue(session));

            // AutoLISP getvar/setvar work for all three.
            Assert.Equal(64, maxactvp.ValueForLisp(session));
            Assert.Equal(2, lrc.ValueForLisp(session));
            Assert.Equal(vp2.Number, cvport.ValueForLisp(session));
            Assert.True(cvport.SetFromLisp(session, vp1.Number));
            Assert.Equal(vp1.Handle, document.ActiveViewport?.Handle);
            Assert.False(cvport.SetFromLisp(session, 1));
            Assert.False(cvport.SetFromLisp(session, 99));
        }

        [Fact]
        public void TilemodeZeroAndLayoutDefault_ReturnToLastPaperSpace_AndPersistTileModeOnSaveAndOpen()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LAYOUT", "N", "Layout2");

            // Before visiting Layout2, LAYOUT Set from Model offers Layout1.
            Run(session, "LAYOUT", "S");
            Assert.Equal("Enter layout to make current <Layout1>:", session.PromptText);
            Run(session, Esc);

            // Switch to Layout2 -> TILEMODE 1 -> LAYOUT Delete offers <Layout2> -> TILEMODE 0 returns to Layout2.
            Run(session, "CTAB", "Layout2");
            Assert.Equal("Layout2", document.CurrentSpace.Name);
            Assert.False(document.Database.TileMode);

            Run(session, "TILEMODE", "1");
            Assert.True(document.CurrentSpace.IsModel);
            Assert.True(document.Database.TileMode);

            Run(session, "LAYOUT", "D");
            Assert.Equal("Enter name of layout to delete <Layout2>:", session.PromptText);
            Run(session, Esc);

            Run(session, "TILEMODE", "0");
            Assert.Equal("Layout2", document.CurrentSpace.Name);
            Assert.False(document.Database.TileMode);

            // Saving while on a layout writes $TILEMODE = 0, and reopening opens in paper space.
            string tempDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "oc2d-lay43b-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(tempDir);

            try
            {
                string path = System.IO.Path.Combine(tempDir, "tilemode0.dxf");
                document.SaveAs(path);
                CadDocument reopened = CadDocument.Open(path);
                Assert.False(reopened.Database.TileMode);
                Assert.False(reopened.CurrentSpace.IsModel);
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }
        }

        [Fact]
        public void Chspace_SingleViewportSkipsPrompt_PreservesHandle_AndUndoRestoresActiveViewport()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string vp1 = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;
            Assert.True(document.SetViewportView(vp1, P(1000, 500), 1000.0, "ZOOM").Succeeded);

            Run(session, "LINE", P(20, 20), P(70, 40), Enter);
            string handle = All<DxfLine>(document.CurrentSpace).Single().Handle;

            // Single viewport: CHSPACE finishes right after selection with no TARGET viewport prompt.
            Run(session, "CHSPACE", "L", Enter);
            Assert.False(session.IsRunning);
            DxfLine inModel = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(handle, inModel.Handle);
            Assert.Same(document.ModelSpace, document.FindSpace(handle));
            Assert.Equal(vp1, document.ActiveViewport?.Handle);

            // UNDO restores both the entity to Paper space and ActiveViewport to null.
            Assert.True(document.Undo());
            Assert.Null(document.ActiveViewport);
            DxfLine backInPaper = Assert.Single(All<DxfLine>(document.CurrentSpace));
            Assert.Equal(handle, backInPaper.Handle);
            Assert.Same(document.CurrentSpace, document.FindSpace(handle));

            // REDO moves it back to Model space and re-enters vp1.
            Assert.True(document.Redo());
            Assert.Equal(vp1, document.ActiveViewport?.Handle);
            Assert.Equal(handle, All<DxfLine>(document.ModelSpace).Single().Handle);

            // Single viewport M->P: skips prompt, preserves handle, ends in paper space, undo returns to MSPACE.
            Run(session, "CHSPACE", "L", Enter);
            Assert.False(session.IsRunning);
            Assert.Null(document.ActiveViewport);
            Assert.Equal(handle, All<DxfLine>(document.CurrentSpace).Single().Handle);
            Assert.True(document.Undo());
            Assert.Equal(vp1, document.ActiveViewport?.Handle);
            Assert.Equal(handle, All<DxfLine>(document.ModelSpace).Single().Handle);

            // With two viewports, CHSPACE prompts for the SOURCE/TARGET viewport.
            document.LeaveViewport();
            Run(session, "MV", P(10, 130), P(210, 230));
            Run(session, "LINE", P(20, 20), P(70, 40), Enter);
            Run(session, "CHSPACE", "L", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Set the TARGET viewport active and press ENTER to continue.:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void PromptsAndMessages_VplayerQueryThawAndLayoutSpacesDuplicate_MatchAutoCAD2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "L1").Succeeded);

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            DxfViewport vp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1);

            // (a) VPLAYER ? with no frozen layers prints blank line then "  *NONE*".
            int mark = session.History.Count;
            Run(session, "VPLAYER", "?", P(10, 10));
            string[] emptyListing = session.History.Skip(mark).ToArray();
            int headerAt = Array.IndexOf(emptyListing, "Layers currently frozen in viewport " + vp.Number + ":");
            Assert.True(headerAt >= 0);
            Assert.Equal(string.Empty, emptyListing[headerAt + 1]);
            Assert.Equal("  *NONE*", emptyListing[headerAt + 2]);

            // (a) VPLAYER ? with frozen layer prints blank line then "\"L1\"" (no leading spaces).
            Run(session, "F", "L1", "A");
            mark = session.History.Count;
            Run(session, "?", P(10, 10));
            string[] frozenListing = session.History.Skip(mark).ToArray();
            headerAt = Array.IndexOf(frozenListing, "Layers currently frozen in viewport " + vp.Number + ":");
            Assert.True(headerAt >= 0);
            Assert.Equal(string.Empty, frozenListing[headerAt + 1]);
            Assert.Equal("\"L1\"", frozenListing[headerAt + 2]);

            // (b) VPLAYER Thaw asks "Enter layer name(s) to thaw:" without object selection fallback.
            Run(session, "T");
            Assert.Equal("Enter layer name(s) to thaw:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(
                "Enter an option [?/Color/Ltype/LWeight/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:",
                session.PromptText
            );
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // (d) LAYOUT New with duplicate name is silent and does not create a duplicate.
            int beforeCount = document.Spaces.Count;
            int beforeHistory = session.History.Count;
            Run(session, "LAYOUT", "N", "Layout1");
            Assert.Equal(beforeCount, document.Spaces.Count);
            Assert.DoesNotContain(session.History.Skip(beforeHistory), line =>
                line.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // (c) .scr scripts split at spaces on every LAYOUT name prompt and CTAB, as measured in AutoCAD 2021's
            // accoreconsole; typed lines (FeedLine) keep spaces here, which was not measured.
            session.FeedLine("LAYOUT");
            session.FeedLine("N");
            session.FeedLine("My Sheet");
            session.FeedLine("CTAB");
            session.FeedLine("My Sheet");
            session.FeedLine("LAYOUT");
            session.FeedLine("C");
            session.FeedLine("My Sheet");
            session.FeedLine("My Sheet (2)");
            session.FeedLine("LAYOUT");
            session.FeedLine("R");
            session.FeedLine("My Sheet (2)");
            session.FeedLine("My Sheet Final");
            session.FeedLine("LAYOUT");
            session.FeedLine("D");
            session.FeedLine("My Sheet Final");
            Assert.Equal("My Sheet", document.CurrentSpace.Name);
            Assert.Contains(document.Spaces, s => s.Name == "My Sheet");
            Assert.DoesNotContain(document.Spaces, s => s.Name == "My Sheet Final");

            string scriptPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "oc2d-lay43b-spaces-" + Guid.NewGuid().ToString("N") + ".scr"
            );
            System.IO.File.WriteAllText(scriptPath, "LAYOUT\nN\nAA BB\n");

            try
            {
                Run(session, "SCRIPT", scriptPath);
                Assert.Contains(document.Spaces, s => s.Name == "AA");
                Assert.DoesNotContain(document.Spaces, s => s.Name == "AA BB");
            }
            finally
            {
                if (System.IO.File.Exists(scriptPath))
                {
                    System.IO.File.Delete(scriptPath);
                }
            }
        }

        [Fact]
        public void DashPageSetupAndDashPlot_PreservePaperUnitsNoneDeviceAndShadeHidePaperFirstFlags()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            DxfLayout layout = document.CurrentSpace.Layout;

            // (a) Choosing Inches in -PAGESETUP writes PlotPaperUnits = Inches; default paper units follows $MEASUREMENT.
            Run(session, "-PAGESETUP", "OpenCAD2D PDF", Enter, "I");
            while (session.IsRunning)
            {
                Run(session, Enter);
            }

            Assert.Equal(DxfPlotPaperUnit.Inches, layout.PlotPaperUnits);

            Run(session, "-PAGESETUP", Enter, Enter);
            Assert.Equal("Enter paper units [Inches/Millimeters] <Millimeters>:", session.PromptText);
            Run(session, Esc);

            // (b) -PAGESETUP accepts None (none_device) and offers <None> next time; -PLOT refuses None.
            Run(session, "-PAGESETUP", "None");
            while (session.IsRunning)
            {
                Run(session, Enter);
            }

            Assert.Equal("none_device", layout.PlotConfigurationName);

            Run(session, "-PAGESETUP");
            Assert.Equal("Enter an output device name or [?] <None>:", session.PromptText);
            Run(session, Esc);

            Run(session, "-PLOT", "N", "Layout1", Enter, "None");
            Assert.False(session.IsRunning);
            Assert.Equal("Can not use None device for plotting.", session.History.Last());

            Run(session, "-PLOT", "Y", "Layout1", "None");
            Assert.False(session.IsRunning);
            Assert.Equal("Can not use None device for plotting.", session.History.Last());

            // (c) Layout: Plot paper space first? (bit 512 inverted) & Hide paperspace objects? (bit 8).
            Run(
                session,
                "-PAGESETUP",
                Enter, // Device <None>
                Enter, // Paper size
                Enter, // Paper units <Inches>
                Enter, // Orientation
                Enter, // Upside down
                Enter, // Plot area
                Enter, // Scale
                Enter, // Offset
                Enter, // Plot with plot styles
                Enter, // Style sheet
                Enter, // Lineweights
                Enter, // Scale lineweights
                "Y", // Plot paper space first?
                "Y" // Hide paperspace objects?
            );
            Assert.False(session.IsRunning);
            Assert.False(layout.DrawViewportsFirst);
            Assert.True(layout.PlotHidden);
            Assert.Equal(DxfPlotSettingsShadePlotType.Hidden, layout.ShadePlot);

            Run(
                session,
                "-PAGESETUP",
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter,
                Enter
            );
            Assert.Equal("Plot paper space first? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "N");
            Assert.Equal("Hide paperspace objects? [Yes/No] <Yes>:", session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.True(layout.DrawViewportsFirst);
            Assert.False(layout.PlotHidden);
            Assert.Equal(DxfPlotSettingsShadePlotType.Wireframe, layout.ShadePlot);

            // (c) Model: Shade plot setting (group 76 & bit 8 for Hidden) persists and offers saved default.
            document.CurrentSpace = document.ModelSpace;
            DxfLayout modelLayout = CadPlotSettings.LayoutOf(document, document.ModelSpace);
            Run(
                session,
                "-PAGESETUP",
                "None",
                Enter, // Paper size
                "M", // Paper units
                Enter, // Orientation
                Enter, // Upside down
                "E", // Plot area
                "F", // Scale
                "C", // Offset
                Enter, // Plot with plot styles
                Enter, // Style sheet
                Enter, // Lineweights
                "H" // Shade plot -> legacy Hidden
            );
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotSettingsShadePlotType.Hidden, modelLayout.ShadePlot);
            Assert.True(modelLayout.PlotHidden);

            Run(session, "-PAGESETUP", Enter, Enter, Enter, Enter, Enter, Enter, Enter, Enter, Enter, Enter, Enter);
            Assert.Equal(
                "Enter shade plot setting [As displayed/legacy Wireframe/legacy Hidden/Visual styles/Rendered] <Legacy hidden>:",
                session.PromptText
            );
            Run(session, "W");
            Assert.False(session.IsRunning);
            Assert.Equal(DxfPlotSettingsShadePlotType.Wireframe, modelLayout.ShadePlot);
            Assert.False(modelLayout.PlotHidden);
        }

        [Fact]
        public void Psltscale_StoredPerLayoutInAcDbLayoutGroup70_PersistsAndUndoesIndependently()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSystemVariable psltscale = session.Registry.FindVariable("PSLTSCALE");

            Run(session, "LAYOUT", "N", "Layout2");
            Run(session, "CTAB", "Layout1");
            Run(session, "MV", P(10, 10), P(210, 110));
            Assert.Equal("1", psltscale.GetValue(session));

            Run(session, "CTAB", "Layout2");
            Run(session, "MV", P(10, 10), P(210, 110));
            Assert.Equal("1", psltscale.GetValue(session));

            // Setting PSLTSCALE 0 on Layout1 leaves Layout2 and Model at 1, and $PSLTSCALE follows every tab switch.
            Run(session, "CTAB", "Layout1");
            Run(session, "PSLTSCALE", "0");
            Assert.Equal("0", psltscale.GetValue(session));
            Assert.False(document.Database.Psltscale);

            Run(session, "CTAB", "Layout2");
            Assert.Equal("1", psltscale.GetValue(session));
            Assert.True(document.Database.Psltscale);

            Run(session, "TILEMODE", "1");
            Assert.Equal("1", psltscale.GetValue(session));
            Assert.True(document.Database.Psltscale);

            Run(session, "PSLTSCALE", "0");
            Assert.False(document.Database.Psltscale);
            Run(session, "CTAB", "Layout2");
            Assert.Equal("1", psltscale.GetValue(session));
            Assert.True(document.Database.Psltscale);
            Run(session, "TILEMODE", "1");
            Run(session, "PSLTSCALE", "1");
            Assert.True(document.Database.Psltscale);

            // Save and reopen preserves per-layout PSLTSCALE in AcDbLayout group 70 bit 1.
            string tempDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "oc2d-lay43b-pslt-" + Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(tempDir);

            try
            {
                string path = System.IO.Path.Combine(tempDir, "psltscale.dxf");
                document.SaveAs(path);
                CadDocument reopened = CadDocument.Open(path);
                CadCommandSession rs = Session(reopened);
                CadSystemVariable rps = rs.Registry.FindVariable("PSLTSCALE");

                Run(rs, "CTAB", "Layout1");
                Assert.Equal("0", rps.GetValue(rs));
                Run(rs, "CTAB", "Layout2");
                Assert.Equal("1", rps.GetValue(rs));
                Run(rs, "TILEMODE", "1");
                Assert.Equal("1", rps.GetValue(rs));
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }

            // Undo on Layout1 restores PSLTSCALE to 1.
            Run(session, "CTAB", "Layout1");
            Assert.Equal("0", psltscale.GetValue(session));
            Run(session, "PSLTSCALE", "1");
            Assert.Equal("1", psltscale.GetValue(session));
            Assert.True(document.Undo());
            Assert.Equal("0", psltscale.GetValue(session));
        }
    }
}
