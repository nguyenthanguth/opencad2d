using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPORTPDF's Save As PDF dialog as AutoCAD 2021's: the options it hangs on its file request (Output Controls, Export,
    /// Page Setup, Options) and what the command does with each, the window stubbed.
    /// </summary>
    public class ExportPdfDialogTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "exportpdf-" + Guid.NewGuid().ToString("N")
        );

        public ExportPdfDialogTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private sealed class Window
        {
            public CadExportPdfOptions Options;
            public readonly List<object> Written = new List<object>();
            public readonly List<string> Opened = new List<string>();
        }

        /// <summary>A session whose window sets the dialog's options, answers the file and keeps what it is handed.</summary>
        private static CadCommandSession Stubbed(
            CadDocument document,
            string file,
            Action<CadExportPdfOptions> set,
            Window window
        )
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                switch (e.Name)
                {
                    case "EXPORTPDF":
                        window.Options = e.Export.PdfOptions;
                        set?.Invoke(e.Export.PdfOptions);
                        e.Export.FileName = file;
                        e.Handled = true;
                        break;
                    case "-PLOT":
                        window.Written.Add(e.Payload);
                        e.Handled = true;
                        break;
                    case "OPENINVIEWER":
                        window.Opened.Add((string)e.Payload);
                        e.Handled = true;
                        break;
                }
            };
            return session;
        }

        private CadDocument TwoLines()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Line(10, 20, 190, 20, handle: "A1"),
                    TestDrawings.Line(10, 80, 190, 80, handle: "A2")
                )
            );
            document.SaveAs(Path.Combine(_folder, "two-lines.dxf"));
            return document;
        }

        private CadDocument Sheets()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric());
            document.SaveAs(Path.Combine(_folder, "sheets.dxf"));
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            return document;
        }

        [Fact]
        public void TheFileRequest_CarriesTheOutputControls_AsAutoCadOffersThem()
        {
            var window = new Window();
            Run(Stubbed(Sheets(), Path.Combine(_folder, "a.pdf"), null, window), "EXPORTPDF");

            CadExportPdfOptions layout = window.Options;
            Assert.False(layout.IsModel);
            Assert.Equal(new[] { "Current layout", "All layouts" }, layout.Exports);
            Assert.Equal(CadExportPdfOptions.CurrentLayout, layout.Export);
            Assert.False(layout.OverridePageSetup);
            Assert.False(layout.IncludePlotStamp);
            Assert.False(layout.OpenInViewer);
            Assert.True(layout.IncludeHyperlinks);

            window = new Window();
            Run(Stubbed(TwoLines(), Path.Combine(_folder, "b.pdf"), null, window), "EXPORTPDF");
            Assert.True(window.Options.IsModel);
            Assert.Equal(new[] { "Display", "Extents", "Window" }, window.Options.Exports);
            Assert.Equal(CadExportPdfOptions.Display, window.Options.Export);
            Assert.Throws<ArgumentException>(() => window.Options.Export = CadExportPdfOptions.AllLayouts);
        }

        [Fact]
        public void AllLayouts_WritesOnePdfOfAPageForEachLayout()
        {
            CadDocument document = Sheets();
            var window = new Window();
            string file = Path.Combine(_folder, "all.pdf");
            CadCommandSession session = Stubbed(document, file, o => o.Export = CadExportPdfOptions.AllLayouts, window);

            Run(session, "EXPORTPDF");

            var book = Assert.IsType<CadPlotBook>(Assert.Single(window.Written));
            Assert.Equal(file, book.FileName);
            Assert.Equal(document.Spaces.Count(s => !s.IsModel), book.Pages.Count);
            Assert.Equal("Plot written to " + file + ".", session.History.Last());
        }

        [Fact]
        public void AllLayouts_WithNoOverride_PlotsNonCurrentDisplayLayoutByItsViewport1SavedView()
        {
            CadDocument document = ExportCommandTests.LayoutWithNonCurrentDisplayView(
                Path.Combine(_folder, "sheets-display.dxf")
            );
            var window = new Window();
            string file = Path.Combine(_folder, "all-display.pdf");
            CadCommandSession session = Stubbed(document, file, o => o.Export = CadExportPdfOptions.AllLayouts, window);

            Run(session, "EXPORTPDF");

            var book = Assert.IsType<CadPlotBook>(Assert.Single(window.Written));
            Assert.Equal(2, book.Pages.Count);
            CadPlotJob layout2Job = book.Pages[1];
            Assert.Equal("Layout2", layout2Job.Space.Name);
            Assert.Equal(CadPlotArea.Display, layout2Job.Settings.Area);
            CadPlotPage page = CadPlotPage.Compute(document, layout2Job.Space, layout2Job.Settings, layout2Job.Display);
            Assert.Equal(-1.53, page.Area.MinX, 6);
            Assert.Equal(0.0, page.Area.MinY, 6);
            Assert.Equal(5.53, page.Area.MaxX, 6);
            Assert.Equal(4.0, page.Area.MaxY, 6);
        }

        [Fact]
        public void PageSetupOverride_ReplacesThePageSetupInUse_AndCurrentKeepsIt()
        {
            CadDocument document = Sheets();
            var window = new Window();
            CadPaper a1 = CadPaper.Standard.First(p => p.Name == "ISO A1");
            Run(
                Stubbed(
                    document,
                    Path.Combine(_folder, "o.pdf"),
                    o =>
                    {
                        o.OverridePageSetup = true;
                        o.PageSetupOverride.Paper = a1;
                        o.PageSetupOverride.Landscape = false;
                        o.PageSetupOverride.StyleTable = CadPlotStyleTable.Grayscale;
                    },
                    window
                ),
                "EXPORTPDF"
            );

            var job = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Same(a1, job.Settings.Paper);
            Assert.False(job.Settings.Landscape);
            Assert.Equal(CadPlotStyleTable.Grayscale, job.Settings.StyleTable);
            Assert.Equal(CadPlotArea.Layout, job.Settings.Area);

            // Current: the layout's own sheet, the override set in the dialog left unused.
            window = new Window();
            Run(
                Stubbed(document, Path.Combine(_folder, "c.pdf"), o => o.PageSetupOverride.Paper = a1, window),
                "EXPORTPDF"
            );
            job = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.NotSame(a1, job.Settings.Paper);
        }

        [Fact]
        public void Window_WithNoBoxAsksItsCornersAfterTheDialog_AndExtentsPlotsTheExtents()
        {
            var window = new Window();
            CadCommandSession session = Stubbed(
                TwoLines(),
                Path.Combine(_folder, "w.pdf"),
                o => o.Export = CadExportPdfOptions.Window,
                window
            );

            Run(session, "EXPORTPDF");
            Assert.Equal("Specify first corner:", session.PromptText);
            Run(session, "0,0");
            Assert.StartsWith("Specify opposite corner", session.PromptText, StringComparison.Ordinal);
            Run(session, "100,50");

            var job = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Equal(CadPlotArea.Window, job.Settings.Area);
            Assert.Equal(new DisplayBox(0, 0, 100, 50), job.Settings.Window);

            window = new Window();
            Run(
                Stubbed(
                    TwoLines(),
                    Path.Combine(_folder, "e.pdf"),
                    o => o.Export = CadExportPdfOptions.Extents,
                    window
                ),
                "EXPORTPDF"
            );
            Assert.Equal(CadPlotArea.Extents, Assert.IsType<CadPlotJob>(Assert.Single(window.Written)).Settings.Area);
        }

        [Fact]
        public void OpenInViewer_AsksTheWindowToOpenThePdfWritten_AndOffAsksNothing()
        {
            var window = new Window();
            string file = Path.Combine(_folder, "open.pdf");
            Run(Stubbed(TwoLines(), file, o => o.OpenInViewer = true, window), "EXPORTPDF");
            Assert.Equal(new[] { file }, window.Opened);

            window = new Window();
            Run(Stubbed(TwoLines(), file, null, window), "EXPORTPDF");
            Assert.Empty(window.Opened);
        }

        [Fact]
        public void IncludePlotStamp_StampsThePdf_AndTheStampSettingsBecomeTheSessions()
        {
            var window = new Window();
            CadDocument document = TwoLines();
            CadCommandSession session = Stubbed(
                document,
                Path.Combine(_folder, "s.pdf"),
                o =>
                {
                    o.IncludePlotStamp = true;
                    o.PlotStamp.DateAndTime = false;
                },
                window
            );

            Run(session, "EXPORTPDF");

            var job = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.NotNull(job.Settings.PlotStamp);
            Assert.False(job.Settings.PlotStamp.DateAndTime);
            Assert.True(session.PlotStamp.On);
            Assert.False(session.PlotStamp.DateAndTime);
        }

        [Fact]
        public void IncludeHyperlinks_ReachesThePdfWriter_OnAsMade()
        {
            var window = new Window();
            Run(
                Stubbed(TwoLines(), Path.Combine(_folder, "q.pdf"), o => o.IncludeHyperlinks = false, window),
                "EXPORTPDF"
            );
            Assert.False(Assert.IsType<CadPlotJob>(Assert.Single(window.Written)).Settings.PdfHyperlinks);

            window = new Window();
            Run(Stubbed(TwoLines(), Path.Combine(_folder, "r.pdf"), null, window), "EXPORTPDF");
            Assert.True(Assert.IsType<CadPlotJob>(Assert.Single(window.Written)).Settings.PdfHyperlinks);
        }

        [Fact]
        public void CurrentLayout_WithNoOverride_KeepsSavedPageSetupPlotArea_AndOverrideForcesLayout()
        {
            // With Page Setup = Current (no override), Current layout follows the layout's own saved page setup
            // plot area (Display, valid Window, or refusing an empty Window with "Invalid Window Area"), like the
            // measured -EXPORT Current layout with Detailed No and like All layouts; Page Setup Override forces
            // Layout. AutoCAD's EXPORTPDF dialog cannot be run in accoreconsole, so it was not measured directly.
            CadDocument displayDoc = ExportCommandTests.LayoutWithNonCurrentDisplayView(
                Path.Combine(_folder, "current-display.dxf")
            );
            displayDoc.CurrentSpace = displayDoc.Spaces.Single(s => s.Name == "Layout2");
            var window = new Window();
            Run(Stubbed(displayDoc, Path.Combine(_folder, "cur-display.pdf"), null, window), "EXPORTPDF");

            CadPlotJob displayJob = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Equal(CadPlotArea.Display, displayJob.Settings.Area);
            CadPlotPage page = CadPlotPage.Compute(
                displayDoc,
                displayJob.Space,
                displayJob.Settings,
                displayJob.Display
            );
            Assert.Equal(-1.53, page.Area.MinX, 6);
            Assert.Equal(0.0, page.Area.MinY, 6);
            Assert.Equal(5.53, page.Area.MaxX, 6);
            Assert.Equal(4.0, page.Area.MaxY, 6);

            // Layout saved with a valid Window keeps that Window when Override is off.
            CadDocument winDoc = Sheets();
            CadSpace layout = winDoc.CurrentSpace;
            layout.Layout.PlotType = GeometryHelper.Dxf.DxfPlotType.Window;
            layout.Layout.PlotWindowArea = new GeometryHelper.Dxf.DxfExtents2d(
                new GeometryHelper.Geometry.GeoPoint2(10.0, 10.0),
                new GeometryHelper.Geometry.GeoPoint2(100.0, 80.0)
            );
            window = new Window();
            Run(Stubbed(winDoc, Path.Combine(_folder, "cur-win.pdf"), null, window), "EXPORTPDF");

            CadPlotJob winJob = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Equal(CadPlotArea.Window, winJob.Settings.Area);
            Assert.Equal(new DisplayBox(10.0, 10.0, 100.0, 80.0), winJob.Settings.Window);

            // Layout saved with an empty Window prints "Invalid Window Area" when Override is off,
            // and plots Layout when Override is on.
            layout.Layout.PlotWindowArea = new GeometryHelper.Dxf.DxfExtents2d(
                new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0),
                new GeometryHelper.Geometry.GeoPoint2(0.0, 0.0)
            );
            window = new Window();
            CadCommandSession emptySession = Stubbed(winDoc, Path.Combine(_folder, "cur-empty.pdf"), null, window);
            Run(emptySession, "EXPORTPDF");

            Assert.Empty(window.Written);
            Assert.Equal("Invalid Window Area", emptySession.History.Last());

            window = new Window();
            Run(
                Stubbed(winDoc, Path.Combine(_folder, "cur-ovr.pdf"), o => o.OverridePageSetup = true, window),
                "EXPORTPDF"
            );
            CadPlotJob ovrJob = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Equal(CadPlotArea.Layout, ovrJob.Settings.Area);
        }

        [Fact]
        public void ModelWindow_WithZeroWidthOrBelowAutoCadLimit_PrintsInvalidWindowArea_AndPlotsAtOrAbove1e6()
        {
            var window = new Window();
            CadCommandSession session = Stubbed(
                TwoLines(),
                Path.Combine(_folder, "model-zerow.pdf"),
                o => o.Export = CadExportPdfOptions.Window,
                window
            );
            Run(session, "EXPORTPDF", "20,20", "20,60");
            Assert.False(session.IsRunning);
            Assert.Empty(window.Written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            Run(session, "EXPORTPDF", "20,20", "20.0000001,60");
            Assert.False(session.IsRunning);
            Assert.Empty(window.Written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            Run(session, "EXPORTPDF", "20,20", "20.0005,60");
            Assert.False(session.IsRunning);
            CadPlotJob halfThou = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Equal(0.0005, halfThou.Settings.Window.Width, 9);

            window.Written.Clear();
            Run(session, "EXPORTPDF", "20,20", "20.000001,60");
            Assert.False(session.IsRunning);
            CadPlotJob atLimit = Assert.IsType<CadPlotJob>(Assert.Single(window.Written));
            Assert.Equal(1e-6, atLimit.Settings.Window.Width, 12);
        }
    }
}
