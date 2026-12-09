using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -PLOT's prompts and refusals as AutoCAD 2021 words them, from its transcript in accoreconsole (the detailed configuration
    /// of the Model tab and of Layout1, answered with wrong values): every refusal is the typed text in angle brackets, and the
    /// layout's own area is offered no Center.
    /// </summary>
    public class PlotAutoCadPromptsTests
    {
        private static CadCommandSession Detailed(CadDocument document, params object[] answers)
        {
            CadCommandSession session = Session(document);
            Run(session, "-PLOT", "Y");
            Run(session, answers);
            return session;
        }

        [Fact]
        public void AnUnknownLayout_PaperSizeScaleAndOffset_AreRefusedAsAutoCadWordsThem()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Detailed(document, "nolayout");
            Assert.Equal("<nolayout> not found.", session.History.Last());
            Assert.Equal("Enter a layout name or [?] <Model>:", session.PromptText);

            Run(session, Enter, CadPlotSettings.PdfDevice, "nosuchpaper");
            Assert.Equal("<nosuchpaper> not found.", session.History.Last());
            Run(session, Enter, Enter, Enter, Enter, "Extents", "0=5");
            Assert.Equal("<0=5> not a valid scale.", session.History.Last());
            Run(session, Enter, "x.pdf");
            Assert.Equal("<x.pdf> not a valid offset.", session.History.Last());
            Assert.Equal("Enter plot offset (x,y) or [Center] <0.00,0.00>:", session.PromptText);
        }

        [Fact]
        public void TheListsOfLayoutsDevicesAndSheets_HaveTheHeadersAutoCadWritesThem()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Detailed(document, "?");
            Assert.Contains("Layout(s) in drawing:", session.History);

            Run(session, Enter, "?");
            Assert.Contains("Available plot devices.", session.History);
            Assert.Contains("  \"OpenCAD2D PDF\"", session.History);

            Run(session, CadPlotSettings.PdfDevice, "?");
            Assert.Contains("Available media sizes.", session.History);
            Assert.Contains(session.History, line => line.StartsWith("  \"ISO A3 (", System.StringComparison.Ordinal));
        }

        [Fact]
        public void ThePlotStyleTablePrompt_PutsTheNoteAfterTheKeywords_AndAnUnknownTableIsRefusedInAngleBrackets()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Detailed(
                document,
                Enter,
                CadPlotSettings.PdfDevice,
                Enter,
                Enter,
                Enter,
                Enter,
                "Extents",
                "Fit",
                "Center",
                "Y"
            );

            Assert.Equal("Enter plot style table name or [?] (enter . for none) <>:", session.PromptText);
            Run(session, "nosuch.ctb");
            Assert.Equal("<nosuch.ctb> not found.", session.History.Last());
        }

        [Fact]
        public void ThePromptsOfNothingYetChosen_ShowAnEmptyDefault_AsAutoCadWritesIt()
        {
            // AutoCAD 2021 (probes p1 to p5 of the Q2b batch): "Enter a page setup name <>:", "Enter view name <>:" and "Enter plot style
            // table name or [?] (enter . for none) <>:" in a drawing that has none of them; a table the layout has stands in the brackets.
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Session(document);
            Run(session, "-PLOT", Enter, Enter);
            Assert.Equal("Enter a page setup name <>:", session.PromptText);

            session = Detailed(document, Enter, CadPlotSettings.PdfDevice, Enter, Enter, Enter, Enter, "View");
            Assert.Equal("Enter view name <>:", session.PromptText);

            session = Detailed(
                document,
                Enter,
                CadPlotSettings.PdfDevice,
                Enter,
                Enter,
                Enter,
                Enter,
                "Extents",
                "Fit",
                "Center",
                "Y"
            );
            Assert.Equal("Enter plot style table name or [?] (enter . for none) <>:", session.PromptText);

            var settings = new CadPlotSettings { StyleSheet = "Site plots.ctb" };
            Assert.True(settings.ApplyTo(document, document.ModelSpace).Succeeded);
            session = Detailed(document, Enter, Enter, Enter, Enter, Enter, Enter, "Extents", "Fit", "Center", "Y");
            Assert.Equal("Enter plot style table name or [?] (enter . for none) <Site plots.ctb>:", session.PromptText);
        }

        [Fact]
        public void DashPageSetup_ShowsTheEmptyDefaultsOfTheViewAndTheStyleTable_AsAutoCadWritesThem_AndAsksNoPageSetupName()
        {
            // AutoCAD 2021 (probe s1 of the Q2b batch): -PAGESETUP asks the device first, then the same prompts as the detailed -PLOT.
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Session(document);
            Run(session, "-PAGESETUP", Enter, Enter, Enter, Enter, Enter, "View");
            Assert.Equal("Enter view name <>:", session.PromptText);

            session = Session(document);
            Run(session, "-PAGESETUP", Enter, Enter, Enter, Enter, Enter, "Extents", "Fit", "Center", "Y");
            Assert.Equal("Enter plot style table name or [?] (enter . for none) <>:", session.PromptText);
        }

        [Fact]
        public void TheLastTwoPrompts_HaveTheOneLetterDefaultsOfAutoCad()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Detailed(
                document,
                Enter,
                CadPlotSettings.PdfDevice,
                Enter,
                Enter,
                Enter,
                Enter,
                "Extents",
                "Fit",
                "Center",
                "Y",
                ".",
                "Y",
                Enter,
                "x.pdf"
            );

            Assert.Equal("Save changes to page setup [Yes/No]? <N>", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Proceed with plot [Yes/No] <Y>:", session.PromptText);
        }

        [Fact]
        public void TheOffsetOfALayoutsOwnArea_OffersNoCenter_AndCenterTypedIsNotAnOffset()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Session(document);
            Run(
                session,
                "-PLOT",
                "Y",
                "Layout1",
                CadPlotSettings.PdfDevice,
                Enter,
                Enter,
                Enter,
                Enter,
                "Layout",
                "Fit"
            );

            Assert.Equal("Enter plot offset (x,y) <0.00,0.00>:", session.PromptText);
            Run(session, "Center");
            Assert.Equal("<Center> not a valid offset.", session.History.Last());
            Run(session, "2,3");
            Assert.StartsWith("Plot with plot styles?", session.PromptText);
        }

        [Fact]
        public void DashPageSetup_AsksThePagesQuestionsFromTheDevice_KeepsTheAnswersInTheSpace_AndPlotsNothing()
        {
            CadDocument document = PlotTests.Plan();
            CadCommandSession session = Session(document);
            bool plotted = false;
            session.UiRequested += (sender, e) =>
            {
                plotted |= e.Name == "-PLOT";
                e.Handled = true;
            };
            string a4 = CadPaper
                .Standard.First(p => p.Label.StartsWith("ISO A4", System.StringComparison.Ordinal))
                .Label;

            Run(session, "-PAGESETUP");
            Assert.Equal("Enter an output device name or [?] <None>:", session.PromptText);
            Run(session, Enter);
            Assert.StartsWith("Enter paper size or [?] <", session.PromptText);
            Run(session, a4, "M", "Portrait", "Yes", "Extents", "1=20", "5,6", "No");
            Assert.StartsWith("Enter plot style table name or [?] (enter . for none)", session.PromptText);
            Run(session, Enter, "No");
            Assert.StartsWith("Enter shade plot setting", session.PromptText);
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.False(plotted);
            CadPlotSettings kept = CadPlotSettings.Read(document, document.ModelSpace);
            Assert.Equal(a4, kept.Paper.Label);
            Assert.False(kept.Landscape);
            Assert.True(kept.UpsideDown);
            Assert.Equal(CadPlotArea.Extents, kept.Area);
            Assert.False(kept.FitToPaper);
            Assert.Equal(1.0, kept.PaperUnits, 9);
            Assert.Equal(20.0, kept.DrawingUnits, 9);
            Assert.False(kept.Centered);
            Assert.Equal(5.0, kept.OffsetX, 9);
            Assert.Equal(6.0, kept.OffsetY, 9);
            Assert.False(kept.PlotWithPlotStyles);
            Assert.False(kept.PlotLineweights);
        }

        [Fact]
        public void DashPageSetup_InALayoutWithAViewportActive_SetsTheLayoutNotTheModelTab_InOneUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Assert.True(
                document.EnterViewport(All<GeometryHelper.Dxf.DxfViewport>(document.CurrentSpace).Last().Handle)
            );
            Assert.Same(document.ModelSpace, document.WorkingSpace);
            string a4 = CadPaper
                .Standard.First(p => p.Label.StartsWith("ISO A4", System.StringComparison.Ordinal))
                .Label;
            CadPlotSettings layoutBefore = CadPlotSettings.Read(document, document.CurrentSpace);
            CadPlotSettings modelBefore = CadPlotSettings.Read(document, document.ModelSpace);
            Assert.NotEqual(a4, layoutBefore.Paper.Label);

            Run(session, "-PAGESETUP", Enter, a4);

            for (int i = 0; i < 40 && session.IsRunning; i++)
            {
                Run(session, Enter);
            }

            Assert.False(session.IsRunning);
            Assert.Equal(a4, CadPlotSettings.Read(document, document.CurrentSpace).Paper.Label);
            Assert.Equal(modelBefore.Paper.Label, CadPlotSettings.Read(document, document.ModelSpace).Paper.Label);

            // One step: a single U gives the layout its own paper back.
            Run(session, "U");
            Assert.Equal(layoutBefore.Paper.Label, CadPlotSettings.Read(document, document.CurrentSpace).Paper.Label);
        }

        [Theory]
        [InlineData("PLOT")]
        [InlineData("PREVIEW")]
        [InlineData("PAGESETUP")]
        public void ThePlotDialogs_InALayoutWithAViewportActive_AreHandedTheLayoutNotTheModelTab(string command)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Assert.True(
                document.EnterViewport(All<GeometryHelper.Dxf.DxfViewport>(document.CurrentSpace).Last().Handle)
            );
            Assert.Same(document.ModelSpace, document.WorkingSpace);
            CadPlotJob job = null;
            session.UiRequested += (sender, e) =>
            {
                job = e.Plot;
                e.Handled = true;
            };

            Run(session, command);

            Assert.NotNull(job);
            Assert.Same(document.Spaces[1], job.Space);
            Assert.Equal(CadPlotSettings.Read(document, document.Spaces[1]).Paper.Label, job.Settings.Paper.Label);
        }

        /// <summary>
        /// A layout with a viewport of 200 by 100 mm centred on the paper point (110, 60) showing model space at 1:1 about the
        /// model origin, worked through (MSPACE): a model point (x, y) stands at the paper point (110 + x, 60 + y).
        /// </summary>
        private static CadPlotJob PlotWindowOf(Action<CadCommandSession> pick)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport frame = All<DxfViewport>(document.CurrentSpace).Last();
            frame.ViewHeight = 100;
            frame.ViewCenter = new GeoPoint2(0, 0);
            Assert.True(document.EnterViewport(frame.Handle));
            document.Regen();
            CadPlotJob job = null;
            int shown = 0;
            session.UiRequested += (sender, e) =>
            {
                job = e.Plot;
                e.Plot.PicksWindow = shown++ == 0;
                e.Handled = true;
            };

            pick(session);

            Assert.Equal(2, shown);
            return job;
        }

        [Fact]
        public void ThePlotDialogsWindowPicks_InALayoutWithAViewportActive_AreTakenToPaperCoordinates()
        {
            // Picked on the canvas through the viewport, the corners are model points (100, 200) and (400, 300): the window is
            // where they stand on the paper, (210, 260) to (510, 360).
            CadPlotJob job = PlotWindowOf(session => Run(session, "PLOT", P(100, 200), P(400, 300)));

            Assert.Equal(CadPlotArea.Window, job.Settings.Area);
            Assert.Equal(210.0, job.Settings.Window.MinX, 6);
            Assert.Equal(260.0, job.Settings.Window.MinY, 6);
            Assert.Equal(510.0, job.Settings.Window.MaxX, 6);
            Assert.Equal(360.0, job.Settings.Window.MaxY, 6);
        }

        [Fact]
        public void ThePlotDialogsWindowCorners_TypedInALayoutWithAViewportActive_AreThePaperPointsTyped()
        {
            CadPlotJob job = PlotWindowOf(session => Run(session, "PLOT", "10,20", "50,60"));

            Assert.Equal(CadPlotArea.Window, job.Settings.Area);
            Assert.Equal(10.0, job.Settings.Window.MinX, 6);
            Assert.Equal(20.0, job.Settings.Window.MinY, 6);
            Assert.Equal(50.0, job.Settings.Window.MaxX, 6);
            Assert.Equal(60.0, job.Settings.Window.MaxY, 6);
        }

        [Fact]
        public void DashPlot_InALayoutWithAViewportActive_OffersTheLayoutAsItsDefault_AndPlotsIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Assert.True(
                document.EnterViewport(All<GeometryHelper.Dxf.DxfViewport>(document.CurrentSpace).Last().Handle)
            );
            CadPlotJob job = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    job = e.Plot;
                    e.Handled = true;
                }
            };

            Run(session, "-PLOT", "No");
            Assert.Equal("Enter a layout name or [?] <" + document.Spaces[1].Name + ">:", session.PromptText);
            Run(session, Enter, Enter, CadPlotSettings.PdfDevice);

            for (int i = 0; i < 40 && session.IsRunning && job == null; i++)
            {
                Run(session, Enter);
            }

            Assert.NotNull(job);
            Assert.Same(document.Spaces[1], job.Space);
        }
    }
}
