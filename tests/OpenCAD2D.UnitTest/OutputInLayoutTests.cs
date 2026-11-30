using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The outputs (EXPORTPDF, -EXPORT Pdf, PSOUT, PNGOUT and -PLOT's other spaces and corners) in a layout with a viewport
    /// worked in (MSPACE) or maximized (VPMAX): the layout is the space output, not model space, and a window picked on the
    /// canvas or typed relative to a pick is where the layout's plot shows it.
    /// </summary>
    public sealed class OutputInLayoutTests
    {
        /// <summary>
        /// Layout1 with a viewport of 200 by 100 mm centred on the paper point (110, 60) showing model space at 1:1 about the
        /// model origin, worked in: a model point (x, y) stands at the paper point (110 + x, 60 + y).
        /// </summary>
        private static CadDocument LayoutWithViewport(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport frame = All<DxfViewport>(document.CurrentSpace).Last();
            frame.ViewHeight = 100;
            frame.ViewCenter = new GeoPoint2(0, 0);
            Assert.True(document.EnterViewport(frame.Handle));
            document.Regen();
            return document;
        }

        private static void Answer(CadCommandSession session, int limit, Func<bool> done)
        {
            for (int i = 0; i < limit && session.IsRunning && !done(); i++)
            {
                Run(session, Enter);
            }
        }

        [Fact]
        public void DashExportPdf_InALayoutWithAViewportActive_AsksTheLayoutsAreaAndHandsTheWriterTheLayout()
        {
            CadDocument document = LayoutWithViewport(out CadCommandSession session);
            CadPlotJob job = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-EXPORT")
                {
                    e.Export.FileName = "site-layout.pdf";
                    e.Handled = true;
                }
                else if (e.Name == "-PLOT")
                {
                    job = e.Payload as CadPlotJob;
                    e.Handled = true;
                }
            };

            Run(session, "-EXPORT", "P");

            Assert.Equal("Enter plot area [Current layout/All layouts] <Current Layout>:", session.PromptText);
            Answer(session, 40, () => job != null);
            Assert.NotNull(job);
            Assert.Same(document.Spaces[1], job.Space);
            Assert.Equal(CadPlotArea.Layout, job.Settings.Area);
        }

        [Fact]
        public void ExportPdf_InALayoutWithAViewportActive_OffersTheLayoutsOptionsNotModelSpaces()
        {
            LayoutWithViewport(out CadCommandSession session);
            CadExportPdfOptions options = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "EXPORTPDF")
                {
                    options = e.Export.PdfOptions;
                    e.Export.FileName = null;
                    e.Handled = true;
                }
            };

            Run(session, "EXPORTPDF");

            Assert.NotNull(options);
            Assert.False(options.IsModel);
            Assert.Equal(new[] { "Current layout", "All layouts" }, options.Exports);
        }

        [Fact]
        public void PsOut_InALayoutWithAViewportActive_TakesTheViewsOfTheLayout_NotThoseOfModelSpace()
        {
            CadDocument document = LayoutWithViewport(out CadCommandSession session);
            document.Database.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "Sheet",
                    CenterPoint = new GeoPoint2(200, 150),
                    Height = 100,
                    Width = 140,
                    IsPaperspaceView = true,
                }
            );

            Run(session, "PSOUT", "site-layout.eps", "V", "Sheet");

            Assert.DoesNotContain("Invalid view - output canceled.", session.History);
            Assert.Equal("Enter screen preview image type [None/EPSI/TIFF] <None>:", session.PromptText);
        }

        [Fact]
        public void Pngout_InALayoutWithAViewportActive_IsHandedTheLayoutTheCanvasShows()
        {
            CadDocument document = LayoutWithViewport(out CadCommandSession session);
            session.View = new CadView(1000, 600);
            session.View.ZoomTo(new DisplayBox(-10, -10, 430, 300), 0.0);
            CadImageJob job = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PNGOUT")
                {
                    job = e.Image;
                    e.Image.FileName = null;
                    e.Handled = true;
                }
            };

            Run(session, "PNGOUT");

            Assert.NotNull(job);
            Assert.Same(document.Spaces[1], job.Space);
        }

        /// <summary>Model space with one line far from the origin, Layout1 shown, a canvas of 1 000 by 600 pixels over its sheet.</summary>
        private static CadDocument PlanSeenFromALayout(out CadCommandSession session, out DisplayBox shown)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "LINE", P(10000, 5000), P(30000, 20000), Enter);
            document.CurrentSpace = document.Spaces[1];
            session.View = new CadView(1000, 600);
            session.View.ZoomTo(new DisplayBox(-10, -10, 430, 300), 0.0);
            shown = session.View.VisibleBox;
            return document;
        }

        private static CadPlotJob PlotJobOf(CadCommandSession session, params object[] answers)
        {
            CadPlotJob job = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    job = e.Payload as CadPlotJob;
                    e.Handled = true;
                }
            };

            Run(session, answers);
            Answer(session, 60, () => job != null);
            Assert.NotNull(job);
            return job;
        }

        [Fact]
        public void DashPlot_OfModelSpaceFromALayout_PlotsModelsOwnDisplay_NotTheBoxOfTheLayoutOnTheCanvas()
        {
            CadDocument document = PlanSeenFromALayout(out CadCommandSession session, out DisplayBox shown);

            CadPlotJob job = PlotJobOf(session, "-PLOT", "No", "Model");

            Assert.Same(document.ModelSpace, job.Space);
            Assert.Equal(CadPlotArea.Display, job.Settings.Area);
            Assert.NotEqual(shown, job.Display);
            DisplayBox plotted = CadPlotPage.Compute(document, job.Space, job.Settings, job.Display).Area;
            Assert.True(plotted.MinX <= 10000.0 && plotted.MaxX >= 30000.0);
            Assert.True(plotted.MinY <= 5000.0 && plotted.MaxY >= 20000.0);
        }

        [Fact]
        public void DashPlot_OfModelSpaceFromALayout_PlotsTheViewTheWindowKeepsOfModelSpace()
        {
            // AutoCAD (accoreconsole): -PLOT of Model from Layout1 with the area Display plots the last view of the Model tab.
            CadDocument document = PlanSeenFromALayout(out CadCommandSession session, out DisplayBox shown);
            var modelView = new CadView(1000, 600);
            modelView.ZoomTo(new DisplayBox(10000, 5000, 12000, 6200), 0.0);
            session.ViewOfSpace = space => ReferenceEquals(space, document.ModelSpace) ? modelView : null;

            CadPlotJob job = PlotJobOf(session, "-PLOT", "No", "Model");

            Assert.Same(document.ModelSpace, job.Space);
            Assert.Equal(modelView.VisibleBox, job.Display);
            Assert.NotEqual(shown, job.Display);
        }

        [Fact]
        public void DashPlot_OfALayoutFromModelSpace_PlotsTheViewTheWindowKeepsOfThatLayout()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.View = new CadView(1000, 600);
            session.View.ZoomTo(new DisplayBox(10000, 5000, 12000, 6200), 0.0);
            var layoutView = new CadView(1000, 600);
            layoutView.ZoomTo(new DisplayBox(-5, -5, 65, 45), 0.0);
            session.ViewOfSpace = space => ReferenceEquals(space, document.Spaces[1]) ? layoutView : null;
            var settings = new CadPlotSettings { Area = CadPlotArea.Display };
            Assert.True(settings.ApplyTo(document, document.Spaces[1]).Succeeded);

            CadPlotJob job = PlotJobOf(session, "-PLOT", "No", document.Spaces[1].Name);

            Assert.Same(document.Spaces[1], job.Space);
            Assert.Equal(layoutView.VisibleBox, job.Display);
        }

        [Fact]
        public void DashPlot_OfTheSpaceShown_StillPlotsTheBoxTheCanvasShows()
        {
            CadDocument document = PlanSeenFromALayout(out CadCommandSession session, out DisplayBox shown);
            var settings = new CadPlotSettings { Area = CadPlotArea.Display };
            Assert.True(settings.ApplyTo(document, document.Spaces[1]).Succeeded);

            CadPlotJob job = PlotJobOf(session, "-PLOT", "No");

            Assert.Same(document.Spaces[1], job.Space);
            Assert.Equal(shown, job.Display);
        }

        /// <summary>
        /// The Plot dialog shown twice, the first time closed for its Window&lt; button; the picks of the first are fed by
        /// <paramref name="pick"/>. With <paramref name="maximize"/> the viewport is maximized first (VPMAX).
        /// </summary>
        private static CadPlotJob PlotDialogWindow(bool maximize, Action<CadCommandSession> pick)
        {
            CadDocument document = LayoutWithViewport(out CadCommandSession session);

            if (maximize)
            {
                // Maximized, then zoomed in the sheet's middle: a zoom made while it is maximized is given up with VPMIN, and the
                // plot does not show it either.
                Run(session, "VPMAX");
                Assert.True(document.IsViewportMaximized);
                Assert.True(
                    document
                        .SetViewportView(document.ActiveViewport.Handle, new GeoPoint2(50, 50), 80.0, "ZOOM")
                        .Succeeded
                );
                document.Regen();
            }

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

        private static void AssertWindow(CadPlotJob job, double minX, double minY, double maxX, double maxY)
        {
            Assert.Equal(CadPlotArea.Window, job.Settings.Area);
            Assert.Equal(minX, job.Settings.Window.MinX, 6);
            Assert.Equal(minY, job.Settings.Window.MinY, 6);
            Assert.Equal(maxX, job.Settings.Window.MaxX, 6);
            Assert.Equal(maxY, job.Settings.Window.MaxY, 6);
        }

        [Fact]
        public void ThePlotDialogsWindowPicks_WhileTheViewportIsMaximized_AreWhereThePlotShowsThem()
        {
            // The plot is laid as before VPMAX, the viewport back in its frame and at its view: model (100, 200) to (400, 300)
            // is the paper (210, 260) to (510, 360) there, whatever the canvas shows the viewport at now.
            CadPlotJob job = PlotDialogWindow(true, session => Run(session, "PLOT", P(100, 200), P(400, 300)));

            AssertWindow(job, 210.0, 260.0, 510.0, 360.0);
        }

        [Fact]
        public void ThePlotDialogsWindow_ASecondCornerTypedRelativeToAPickedFirst_IsRelativeToWhereTheFirstStandsOnThePaper()
        {
            // The first corner is the model point (100, 200), the paper point (210, 260); @300,100 from it is (510, 360).
            CadPlotJob job = PlotDialogWindow(false, session => Run(session, "PLOT", P(100, 200), "@300,100"));

            AssertWindow(job, 210.0, 260.0, 510.0, 360.0);
        }

        /// <summary>-PLOT with the detailed configuration, in Layout1 with a viewport worked in, to its window corners.</summary>
        private static CadPlotJob DashPlotWindow(params object[] corners)
        {
            LayoutWithViewport(out CadCommandSession session);
            CadPlotJob job = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    job = e.Payload as CadPlotJob;
                    e.Handled = true;
                }
            };
            Run(session, "-PLOT", "Yes");
            Answer(session, 40, () => session.PromptText.StartsWith("Enter plot area", StringComparison.Ordinal));
            Run(session, "Window");
            Assert.StartsWith("Enter lower left corner of window", session.PromptText, StringComparison.Ordinal);
            Run(session, corners);
            Answer(session, 40, () => job != null);
            Assert.NotNull(job);
            return job;
        }

        [Fact]
        public void DashPlotDetailed_WindowCornersPickedInALayoutWithAViewportActive_AreTakenToPaperCoordinates()
        {
            CadPlotJob job = DashPlotWindow(P(100, 200), P(400, 300));

            AssertWindow(job, 210.0, 260.0, 510.0, 360.0);
        }

        [Fact]
        public void DashPlotDetailed_WindowCornersTypedInALayoutWithAViewportActive_AreThePaperPointsTyped()
        {
            CadPlotJob job = DashPlotWindow("10,20", "50,60");

            AssertWindow(job, 10.0, 20.0, 50.0, 60.0);
        }

        [Fact]
        public void DashPlotDetailed_ASecondCornerTypedRelativeToAPickedFirst_IsRelativeToWhereTheFirstStandsOnThePaper()
        {
            CadPlotJob job = DashPlotWindow(P(100, 200), "@300,100");

            AssertWindow(job, 210.0, 260.0, 510.0, 360.0);
        }
    }
}
