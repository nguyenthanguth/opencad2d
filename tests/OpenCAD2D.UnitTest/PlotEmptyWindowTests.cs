using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Page setups saved as Window with an empty or degenerate window (measured in AutoCAD 2021 accoreconsole):
    /// -PLOT prints "Invalid Window" and plots nothing on both Model and Layout (never falling back to Extents or Layout);
    /// -PAGESETUP and -PLOT Detailed offer &lt;Window&gt; and cancel when (0,0)-(0,0) is given; CadPlotPage.Compute marks
    /// every empty or zero-area window empty whether fitted or at 1:1.
    /// </summary>
    public sealed class PlotEmptyWindowTests
    {
        private static CadDocument DrawingWithLines()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(210, 120, 0)));
            CadDocument document = CadDocument.From(db, "plan.dxf");
            CadSpace layout1 = document.Spaces.First(s => !s.IsModel);
            layout1.Block.AppendEntity(new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(110, 70, 0)));
            document.Regen();
            return document;
        }

        [Fact]
        public void CadPlotPageCompute_WithEmptyOrDegenerateWindow_IsEmptyOnModelAndLayout()
        {
            CadDocument document = DrawingWithLines();
            CadSpace model = document.ModelSpace;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            DisplayBox[] invalid =
            {
                DisplayBox.Empty,
                new DisplayBox(0, 0, 0, 0),
                new DisplayBox(10, 20, 10, 20),
                new DisplayBox(0, 0, 0, 100),
                new DisplayBox(0, 0, 100, 0),
                new DisplayBox(0, 0, 0.000000999999, 40),
                new DisplayBox(20, 20, 20.000000999999, 60),
                new DisplayBox(20, 20, 60, 20.0000001),
                // Off-origin IEEE-754 subtractions that fall just under 1e-6 (measured in AutoCAD 2021 -PLOT:
                // 10.000001 - 10 = 9.9999999925e-7 and 100.000001 - 100 = 9.9999999748e-7 are both refused).
                new DisplayBox(10, 0, 10.000001, 100),
                new DisplayBox(0, 10, 100, 10.000001),
                new DisplayBox(100, 0, 100.000001, 100),
                new DisplayBox(0, 100, 100, 100.000001),
                // Large UTM coordinates (measured in AutoCAD 2021 -PLOT): zero width/height and
                // 1200000000.000001 - 1200000000 (~9.54e-7 in double) are refused as Invalid Window.
                new DisplayBox(0, 1_200_000_000.0, 100, 1_200_000_000.0),
                new DisplayBox(1_200_000_000.0, 0, 1_200_000_000.0, 100),
                new DisplayBox(0, -1_200_000_000.0, 100, -1_200_000_000.0),
                new DisplayBox(0, 10_000_000_000.0, 100, 10_000_000_000.0),
                new DisplayBox(0, 1_200_000_000.0, 100, 1_200_000_000.000001),
                new DisplayBox(1_200_000_000.0, 0, 1_200_000_000.000001, 100),
            };
            DisplayBox[] valid =
            {
                new DisplayBox(0, 0, 0.000001, 40),
                new DisplayBox(20, 20, 20.000001, 60),
                new DisplayBox(20, 20, 60, 20.000001),
                new DisplayBox(20, 20, 20.0005, 60),
                // Measured in AutoCAD 2021 -PLOT at y = 1.2e9, x = 1.2e9, and y = 1e10:
                // 1.192e-6 (1200000000.0000012 - 1.2e9) and 0.0005 all plot.
                new DisplayBox(0, 1_200_000_000.0, 100, 1_200_000_000.0000012),
                new DisplayBox(0, 1_200_000_000.0, 100, 1_200_000_000.0005),
                new DisplayBox(1_200_000_000.0, 0, 1_200_000_000.0005, 100),
                new DisplayBox(0, 10_000_000_000.0, 100, 10_000_000_000.0005),
            };

            foreach (CadSpace space in new[] { model, layout })
            {
                foreach (bool fit in new[] { true, false })
                {
                    foreach (DisplayBox window in invalid)
                    {
                        var settings = new CadPlotSettings
                        {
                            Area = CadPlotArea.Window,
                            Window = window,
                            FitToPaper = fit,
                        };
                        CadPlotPage page = CadPlotPage.Compute(document, space, settings, DisplayBox.Empty);
                        Assert.True(page.IsEmpty);
                        Assert.True(page.Area.IsEmpty);
                    }

                    foreach (DisplayBox window in valid)
                    {
                        var settings = new CadPlotSettings
                        {
                            Area = CadPlotArea.Window,
                            Window = window,
                            FitToPaper = fit,
                        };
                        CadPlotPage page = CadPlotPage.Compute(document, space, settings, DisplayBox.Empty);
                        Assert.False(page.IsEmpty);
                        Assert.Equal(window, page.Area);
                    }
                }
            }
        }

        [Fact]
        public void DashPlot_WithStoredEmptyWindow_OnModelAndLayout_RefusesWithInvalidWindowAndPlotsNothing()
        {
            CadDocument document = DrawingWithLines();
            CadSpace model = document.ModelSpace;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);

            CadPlotSettings modelEmpty = CadPlotSettings.Read(document, model);
            modelEmpty.Area = CadPlotArea.Window;
            modelEmpty.Window = new DisplayBox(0, 0, 0, 0);
            Assert.True(modelEmpty.ApplyTo(document, model).Succeeded);
            Assert.True(modelEmpty.SaveAsPageSetup(document, "ModelEmptyWin", true).Succeeded);

            CadPlotSettings layoutEmpty = CadPlotSettings.Read(document, layout);
            layoutEmpty.Area = CadPlotArea.Window;
            layoutEmpty.Window = new DisplayBox(0, 0, 0, 0);
            layoutEmpty.FitToPaper = false;
            Assert.True(layoutEmpty.ApplyTo(document, layout).Succeeded);
            Assert.True(layoutEmpty.SaveAsPageSetup(document, "LayoutEmptyWin", false).Succeeded);

            CadCommandSession session = Session(document);
            int plotRequests = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    plotRequests++;
                    e.Handled = true;
                }
            };
            string outModel = Path.Combine(TestRun.Folder("plot"), "empty-model.pdf");
            string outLayout = Path.Combine(TestRun.Folder("plot"), "empty-layout.pdf");

            // Model own layout setup
            Run(session, "-PLOT", "N", "Model", Enter, Enter, outModel, "N", "Y");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(0, plotRequests);

            // Model named page setup
            Run(session, "-PLOT", "N", "Model", "ModelEmptyWin", Enter, outModel, "N", "Y");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(0, plotRequests);

            // Layout1 own layout setup (FitToPaper = false, 1:1)
            document.CurrentSpace = layout;
            Run(session, "-PLOT", "N", layout.Name, Enter, Enter, outLayout, "N", "Y");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(0, plotRequests);

            // Layout1 named page setup
            Run(session, "-PLOT", "N", layout.Name, "LayoutEmptyWin", Enter, outLayout, "N", "Y");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(0, plotRequests);

            // Zero-width window (0,0)-(0,100) in -PLOT Detailed=Yes also refuses with Invalid Window.
            document.CurrentSpace = model;
            Run(
                session,
                "-PLOT",
                "Y",
                "Model",
                Enter,
                "ISO A3",
                Enter,
                "L",
                "N",
                "W",
                "0,0",
                "0,100",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                Enter,
                outModel,
                "N",
                "Y"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(0, plotRequests);
        }

        [Fact]
        public void DashPageSetupAndDashPlotDetailed_WithZeroZeroWindow_OfferWindowAndCancelWithoutSaving()
        {
            CadDocument document = DrawingWithLines();
            CadSpace model = document.ModelSpace;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);

            foreach (CadSpace space in new[] { model, layout })
            {
                CadPlotSettings empty = CadPlotSettings.Read(document, space);
                empty.Area = CadPlotArea.Window;
                empty.Window = new DisplayBox(0, 0, 0, 0);
                empty.Paper = CadPaper.Standard[3];
                Assert.True(empty.ApplyTo(document, space).Succeeded);
            }

            CadCommandSession session = Session(document);

            foreach (CadSpace space in new[] { model, layout })
            {
                document.CurrentSpace = space;
                string expectedAreaPrompt = space.IsModel
                    ? "Enter plot area [Display/Extents/Limits/View/Window] <Window>:"
                    : "Enter plot area [Display/Extents/Layout/View/Window] <Window>:";

                // -PAGESETUP offers <Window> and cancels immediately when (0,0)-(0,0) defaults are accepted.
                Run(session, "-PAGESETUP", Enter, "ISO A2", Enter, "L", "N");
                Assert.Equal(expectedAreaPrompt, session.PromptText);
                Run(session, Enter);
                Assert.Equal("Enter lower left corner of window <0.000000,0.000000>:", session.PromptText);
                Run(session, Enter);
                Assert.Equal("Enter upper right corner of window <0.000000,0.000000>:", session.PromptText);
                Run(session, Enter);
                Assert.False(session.IsRunning);
                // Because -PAGESETUP cancelled, the paper change to ISO A2 was not saved.
                Assert.Equal("ISO A3", CadPlotSettings.Read(document, space).Paper.Name);

                // -PLOT Detailed=Yes behaves the same way.
                Run(session, "-PLOT", "Y", space.Name, CadPlotSettings.PdfDevice, "ISO A2", Enter, "L", "N");
                Assert.Equal(expectedAreaPrompt, session.PromptText);
                Run(session, Enter, Enter, Enter);
                Assert.False(session.IsRunning);
                Assert.Equal("ISO A3", CadPlotSettings.Read(document, space).Paper.Name);
            }
        }

        [Fact]
        public void DashPlot_ModelAndLayout_FollowsAutoCads1e6WindowLimit()
        {
            // AutoCAD 2021 (accoreconsole): -PLOT refuses window width 0.999999e-6 with "Invalid Window" and
            // plots window width 1e-6 (including at (20,20)-(20.000001,60)) on both Model and Layout1.
            CadDocument document = DrawingWithLines();
            CadCommandSession session = Session(document);
            int plotRequests = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    plotRequests++;
                    e.Handled = true;
                }
            };
            string outPdf = Path.Combine(TestRun.Folder("plot"), "limit.pdf");

            // Model below 1e-6 -> Invalid Window
            Run(
                session,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A3",
                Enter,
                "L",
                "N",
                "W",
                "0,0",
                "0.000000999999,40",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                Enter,
                outPdf,
                "N",
                "Y"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(0, plotRequests);

            // Model at 1e-6 from (20,20) -> plots
            Run(
                session,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A3",
                Enter,
                "L",
                "N",
                "W",
                "20,20",
                "20.000001,60",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                Enter,
                outPdf,
                "N",
                "Y"
            );
            Assert.False(session.IsRunning);
            Assert.Equal(1, plotRequests);

            // Layout1 below 1e-6 -> Invalid Window
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            document.CurrentSpace = layout;
            Run(
                session,
                "-PLOT",
                "Y",
                layout.Name,
                CadPlotSettings.PdfDevice,
                "ISO A3",
                Enter,
                "L",
                "N",
                "W",
                "0,0",
                "0.000000999999,40",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N",
                outPdf,
                "N",
                "Y"
            );
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid Window", session.History.Last());
            Assert.Equal(1, plotRequests);

            // Layout1 at 1e-6 -> plots
            Run(
                session,
                "-PLOT",
                "Y",
                layout.Name,
                CadPlotSettings.PdfDevice,
                "ISO A3",
                Enter,
                "L",
                "N",
                "W",
                "0,0",
                "0.000001,40",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                "N",
                "N",
                "N",
                outPdf,
                "N",
                "Y"
            );
            Assert.False(session.IsRunning);
            Assert.Equal(2, plotRequests);
        }
    }
}
