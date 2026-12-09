using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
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
        /// model origin, worked in: a model point (x, y) stands at the paper point (110 + x, 60 + y). With a scale of 20 it shows
        /// it at 1:20, (x, y) standing at (110 + x / 20, 60 + y / 20), and with a twist it shows it turned. A line from (-50, -20)
        /// to (50, 20) is in model space and one from (120, 72) to (125, 73) on the paper.
        /// </summary>
        private static CadDocument LayoutWithViewport(
            out CadCommandSession session,
            double scale = 1.0,
            double twist = 0.0
        )
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "LINE", P(-50, -20), P(50, 20), Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "LINE", P(120, 72), P(125, 73), Enter);
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport frame = All<DxfViewport>(document.CurrentSpace).Last();
            frame.ViewHeight = 100 * scale;
            frame.ViewCenter = new GeoPoint2(0, 0);
            frame.TwistAngle = twist;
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
            // Blank()'s Layout1 has PlotType = Display; -EXPORT Detailed=No keeps the layout's saved page setup area, as AutoCAD 2021 does.
            Assert.Equal(CadPlotArea.Display, job.Settings.Area);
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

            for (int i = 0; i < 60 && session.IsRunning && job == null; i++)
            {
                if (session.PromptText.StartsWith("Enter an output device name", StringComparison.Ordinal))
                {
                    Run(session, CadPlotSettings.PdfDevice);
                }
                else
                {
                    Run(session, Enter);
                }
            }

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
        private static CadPlotJob PlotDialogWindow(
            bool maximize,
            Action<CadCommandSession> pick,
            double scale = 1.0,
            double twist = 0.0
        )
        {
            CadDocument document = LayoutWithViewport(out CadCommandSession session, scale, twist);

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
        public void ThePlotDialogsWindow_ASecondCornerTypedRelativeToAPickedFirst_IsThatManyPaperUnitsFromWhereTheFirstStands()
        {
            // At 1:20 the first corner, the model point (100, 200), stands at the paper point (115, 70); @300,100 is 300 and 100
            // paper units from it, (415, 170), not the 15 and 5 the model distance shows.
            CadPlotJob job = PlotDialogWindow(false, session => Run(session, "PLOT", P(100, 200), "@300,100"), 20.0);

            AssertWindow(job, 115.0, 70.0, 415.0, 170.0);
        }

        [Fact]
        public void ThePlotDialogsWindowPicks_At1To20_AreTheModelPointsOnThePaper()
        {
            CadPlotJob job = PlotDialogWindow(false, session => Run(session, "PLOT", P(100, 200), P(400, 300)), 20.0);

            AssertWindow(job, 115.0, 70.0, 130.0, 75.0);
        }

        /// <summary>The model-to-paper map of the viewport worked in, as the display list has it.</summary>
        private static Affine2 ModelToPaper(CadDocument document) =>
            document
                .GetDisplay(document.CurrentSpace)
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == document.ActiveViewport.Handle)
                .ModelToPaper;

        [Fact]
        public void ARelativeCorner_InAViewportTwistedBy30Degrees_IsTurnedWithTheTwistButNotScaled()
        {
            double twist = Math.PI / 6.0;
            CadDocument seen = null;
            CadPlotJob job = PlotDialogWindow(
                false,
                session =>
                {
                    seen = session.Document;
                    Run(session, "PLOT", P(100, 200), "@300,0");
                },
                20.0,
                twist
            );

            // The viewport turns a model direction by the twist, one way or the other: 300 along the typed X axis stands as 300
            // paper units along the model's X axis as the viewport shows it.
            Affine2 toPaper = ModelToPaper(seen);
            double ux = toPaper.X(1, 0) - toPaper.X(0, 0);
            double uy = toPaper.Y(1, 0) - toPaper.Y(0, 0);
            double length = Math.Sqrt(ux * ux + uy * uy);
            Assert.Equal(1.0 / 20.0, length, 9);
            Assert.Equal(Math.Cos(twist), Math.Abs(ux / length), 9);
            Assert.Equal(Math.Sin(twist), Math.Abs(uy / length), 9);
            double firstX = toPaper.X(100, 200);
            double firstY = toPaper.Y(100, 200);
            double secondX = firstX + 300.0 * ux / length;
            double secondY = firstY + 300.0 * uy / length;
            Assert.Equal(Math.Min(firstX, secondX), job.Settings.Window.MinX, 6);
            Assert.Equal(Math.Min(firstY, secondY), job.Settings.Window.MinY, 6);
            Assert.Equal(Math.Max(firstX, secondX), job.Settings.Window.MaxX, 6);
            Assert.Equal(Math.Max(firstY, secondY), job.Settings.Window.MaxY, 6);
        }

        [Fact]
        public void ARelativeCorner_InATurnedUcs_IsTheTypedOffsetAlongTheUcsAxes()
        {
            // UCS Z 30: @300,0 is 300 along the UCS's X axis, turned 30 degrees from the world's; at 1:20 and no twist the paper
            // shows it as 300 paper units in that direction.
            CadPlotJob job = PlotDialogWindow(
                false,
                session =>
                {
                    Run(session, "UCS", "Z", "30");
                    Run(session, "PLOT", P(100, 200), "@300,0");
                },
                20.0
            );

            double dx = 300.0 * Math.Cos(Math.PI / 6.0);
            double dy = 300.0 * Math.Sin(Math.PI / 6.0);
            AssertWindow(job, 115.0, 70.0, 115.0 + dx, 70.0 + dy);
        }

        private static string[] PostScriptRun(double scale, params object[] corners) =>
            PostScriptRunAt(scale, 0.0, corners);

        private static string[] PostScriptRunAt(double scale, double twist, params object[] corners)
        {
            LayoutWithViewport(out CadCommandSession session, scale, twist);
            string file = Path.Combine(Path.GetTempPath(), "gk", "psout-" + Guid.NewGuid().ToString("N") + ".eps");
            Directory.CreateDirectory(Path.GetDirectoryName(file));

            try
            {
                Run(session, "PSOUT", file, "W");
                Run(session, corners);
                Run(session, Enter, Enter, "1=1", Enter);
                Assert.False(session.IsRunning);
                return session.History.ToArray();
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void PsOut_WindowCornersPickedInALayoutWithAViewportActive_AreTakenToPaperCoordinates()
        {
            // At 1:20 the corners (100, 200) and (400, 260) stand at the paper (115, 70) and (130, 73): the window holds the
            // line of the paper from (120, 72) to (125, 73), and is 15 by 3 inches at one to one.
            string[] history = PostScriptRun(20.0, P(100, 200), P(400, 260));

            Assert.Equal("Effective plotting area:  15.00 wide by 3.00 high", history.Last());
        }

        [Fact]
        public void PsOut_ASecondCornerTypedRelativeToAPickedFirst_IsThatManyPaperUnitsFromWhereTheFirstStands()
        {
            string[] history = PostScriptRun(20.0, P(100, 200), "@300,100");

            Assert.Equal("Effective plotting area:  300.00 wide by 100.00 high", history.Last());
        }

        [Fact]
        public void Pngout_ObjectsSelectedThroughTheViewport_AreDrawn_NotAnEmptyImage()
        {
            CadDocument document = LayoutWithViewport(out CadCommandSession session);
            session.View = new CadView(400, 240);
            session.View.ZoomTo(new DisplayBox(0, 0, 220, 130), 0.0);
            string file = Path.Combine(Path.GetTempPath(), "gk", "pngout-" + Guid.NewGuid().ToString("N") + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            CadImageJob job = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "IMAGEOUT")
                {
                    job = e.Image;
                    CadRasterWriter.Write(document, e.Image);
                    e.Handled = true;
                }
            };

            try
            {
                string line = All<DxfLine>(document.ModelSpace).Single().Handle;
                Run(session, "PNGOUT", file, (object)new[] { line }, Enter);

                Assert.True(
                    job != null,
                    string.Join(" | ", session.History.Skip(Math.Max(0, session.History.Count - 6)))
                );
                Assert.Equal(new[] { line }, job.Handles);
                using (SKBitmap picture = SKBitmap.Decode(file))
                {
                    // The model line from (-50, -20) to (50, 20) stands on the sheet from (60, 40) to (160, 80), its middle at the
                    // paper point (110, 60): it is drawn there on the canvas, not at its model coordinates on the sheet's view.
                    Affine2 toScreen = session.View.DrawingToScreen;
                    int x0 = (int)Math.Round(toScreen.X(110, 60));
                    int y0 = (int)Math.Round(toScreen.Y(110, 60));
                    int lit = 0;

                    for (int y = y0 - 2; y <= y0 + 2; y++)
                    {
                        for (int x = x0 - 2; x <= x0 + 2; x++)
                        {
                            SKColor pixel = picture.GetPixel(x, y);
                            lit += pixel.Red > 100 || pixel.Green > 100 || pixel.Blue > 100 ? 1 : 0;
                        }
                    }

                    Assert.True(
                        lit > 0,
                        "The selected line is drawn through the viewport, at (" + x0 + ", " + y0 + ")."
                    );
                }
            }
            finally
            {
                File.Delete(file);
            }
        }

        /// <summary>-PLOT with the detailed configuration, in Layout1 with a viewport worked in, to its window corners.</summary>
        private static CadPlotJob DashPlotWindow(params object[] corners) => DashPlotWindowAt(1.0, corners);

        private static CadPlotJob DashPlotWindowAt(double scale, params object[] corners) =>
            DashPlotWindowIn(scale, 0.0, null, corners);

        /// <summary>As <see cref="DashPlotWindow"/>, the viewport at <paramref name="scale"/> and twisted, the layout named.</summary>
        private static CadPlotJob DashPlotWindowIn(double scale, double twist, string layout, params object[] corners)
        {
            LayoutWithViewport(out CadCommandSession session, scale, twist);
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

            if (layout != null)
            {
                Assert.StartsWith("Enter a layout name", session.PromptText, StringComparison.Ordinal);
                Run(session, layout);
            }
            else
            {
                Run(session, Enter);
            }

            Assert.StartsWith("Enter an output device name", session.PromptText, StringComparison.Ordinal);
            Run(session, CadPlotSettings.PdfDevice);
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
        public void DashPlotDetailed_ASecondCornerTypedRelativeToAPickedFirst_IsThatManyPaperUnitsFromWhereTheFirstStands()
        {
            CadPlotJob job = DashPlotWindowAt(20.0, P(100, 200), "@300,100");

            AssertWindow(job, 115.0, 70.0, 415.0, 170.0);
        }

        [Fact]
        public void DashPlotDetailed_WindowOfModelSpaceFromALayoutWithAViewportActive_IsTheModelPicks()
        {
            // The layout is worked through its viewport, but the window is of Model: its corners are model points as they are,
            // not taken through the layout's viewport to the paper (that gives (210, 260) to (510, 360) and plots nothing).
            CadPlotJob job = DashPlotWindowIn(1.0, 0.0, "Model", P(100, 200), P(400, 300));

            Assert.True(job.Space.IsModel);
            AssertWindow(job, 100.0, 200.0, 400.0, 300.0);
        }

        [Fact]
        public void DashPlotDetailed_ASecondCornerTypedAfterATypedFirst_InATwistedViewport_IsTheTypedPoint()
        {
            // 100,100 is a paper point, and @300,50 from it is the paper point 400,150: no twist is taken into it.
            CadPlotJob job = DashPlotWindowIn(20.0, Math.PI / 6.0, null, "100,100", "@300,50");

            AssertWindow(job, 100.0, 100.0, 400.0, 150.0);
        }

        [Fact]
        public void ThePlotDialogsWindow_ASecondCornerTypedRelativeToATypedFirst_InATwistedViewport_IsTheTypedPoint()
        {
            CadPlotJob job = PlotDialogWindow(
                false,
                session => Run(session, "PLOT", "100,100", "@300,50"),
                20.0,
                Math.PI / 6.0
            );

            AssertWindow(job, 100.0, 100.0, 400.0, 150.0);
        }

        [Fact]
        public void PsOut_ASecondCornerTypedRelativeToATypedFirst_InATwistedViewport_IsTheTypedPoint()
        {
            string[] history = PostScriptRunAt(20.0, Math.PI / 6.0, "100,60", "@300,50");

            Assert.Equal("Effective plotting area:  300.00 wide by 50.00 high", history.Last());
        }

        [Fact]
        public void DashPlotDetailed_TheSecondCornersRubberBand_StartsFromTheFirstCornerAsPicked()
        {
            // The prompt's base point is the model point picked, where the canvas draws the rubber band from, not the paper
            // point it stands at (115, 70 at 1:20).
            LayoutWithViewport(out CadCommandSession session, 20.0);
            Run(session, "-PLOT", "Yes", Enter, CadPlotSettings.PdfDevice);
            Answer(session, 40, () => session.PromptText.StartsWith("Enter plot area", StringComparison.Ordinal));
            Run(session, "Window");
            Run(session, P(100, 200));

            Assert.StartsWith("Enter upper right corner of window", session.PromptText, StringComparison.Ordinal);
            Assert.Equal(100.0, session.Prompt.BasePoint.Value.X, 6);
            Assert.Equal(200.0, session.Prompt.BasePoint.Value.Y, 6);
        }
    }
}
