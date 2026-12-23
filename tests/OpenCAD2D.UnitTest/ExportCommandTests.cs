using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPORT and -EXPORT, as AutoCAD 2021's: EXPORT's Export Data types, Bitmap written through BMPOUT's image and the rest
    /// refused; -EXPORT's prompts as AutoCAD 2021's console writes them, its Pdf handed to -PLOT's writer, Dwf and dwfX
    /// refused. The window's dialogs are stubbed through the requests EXPORT and -EXPORT.
    /// </summary>
    public class ExportCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "export-" + Guid.NewGuid().ToString("N")
        );

        public ExportCommandTests()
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

        /// <summary>A session whose window answers EXPORT's or -EXPORT's dialog with a file and a type, and keeps the images and plots it is handed.</summary>
        private static CadCommandSession Stubbed(
            CadDocument document,
            Func<CadExportJob, string> file,
            string type,
            List<object> written,
            List<CadExportJob> asked
        )
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                switch (e.Name)
                {
                    case "EXPORT":
                    case "-EXPORT":
                        asked.Add(
                            new CadExportJob(e.Export.Title, e.Export.FileTypes, e.Export.FileType, e.Export.FileName)
                        );
                        e.Export.FileName = file(e.Export);
                        e.Export.FileType = type ?? e.Export.FileType;
                        e.Handled = true;
                        break;
                    case "IMAGEOUT":
                        written.Add(e.Image);
                        e.Handled = true;
                        break;
                    case "-PLOT":
                        written.Add(e.Payload);
                        e.Handled = true;
                        break;
                }
            };
            return session;
        }

        [Fact]
        public void Export_OffersAutoCadsTypes_AndABitmapChosenGoesOnAsBmpout()
        {
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "plan.bmp");
            CadCommandSession session = Stubbed(document, j => file, CadExportJob.Bitmap, written, asked);

            Run(session, "EXPORT");

            CadExportJob job = Assert.Single(asked);
            Assert.Equal("Export Data", job.Title);
            Assert.Equal(
                new[]
                {
                    "3D DWF (*.dwf)",
                    "3D DWFx (*.dwfx)",
                    "ACIS (*.sat)",
                    "Bitmap (*.bmp)",
                    "Block (*.dwg)",
                    "DXX Extract (*.dxx)",
                    "Encapsulated PS (*.eps)",
                    "IGES (*.iges;*.igs)",
                    "Lithography (*.stl)",
                    "Metafile (*.wmf)",
                    "V7 DGN (*.dgn)",
                    "V8 DGN (*.dgn)",
                },
                job.FileTypes
            );
            Assert.Equal(new[] { ".iges", ".igs" }, CadExportJob.ExtensionsOf(job.FileTypes[7]));
            Assert.Equal("Select objects or <all objects and viewports>:", session.PromptText);
            Run(session, Enter);

            CadImageJob image = Assert.IsType<CadImageJob>(Assert.Single(written));
            Assert.Equal(CadImageFormat.Bmp, image.Format);
            Assert.Equal(file, image.FileName);
            Assert.False(session.IsRunning);
            Assert.False(document.IsModified);
        }

        [Fact]
        public void Export_RefusesATypeWithNoWriter_WritingNothing_AndKeepsTheTypeForTheNextExport()
        {
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(
                document,
                j => Path.Combine(_folder, "plan.iges"),
                "IGES (*.iges;*.igs)",
                written,
                asked
            );

            Run(session, "EXPORT");

            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Contains(session.History, l =>
                l.StartsWith(
                    "IGES (*.iges;*.igs) has no writer in the presenter: nothing was exported.",
                    StringComparison.Ordinal
                )
            );

            // Bitmap is offered first; the next EXPORT offers the type last chosen.
            Assert.Equal(CadExportJob.Bitmap, asked[0].FileType);
            Run(session, "EXPORT");
            Assert.Equal("IGES (*.iges;*.igs)", asked[1].FileType);
            Assert.EndsWith("two-lines.iges", asked[1].FileName, StringComparison.Ordinal);
        }

        [Fact]
        public void ExportWithFiledia0_AsksTheFile_ItsExtensionChoosingTheType()
        {
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => null, null, written, asked);
            Run(session, "FILEDIA");
            Run(session, "0");

            Run(session, "EXPORT");
            Assert.Equal(
                "Enter file name (extension defines export type) <" + Path.Combine(_folder, "two-lines.bmp") + ">:",
                session.PromptText
            );
            Run(session, "plan.dgn");
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, l =>
                l.StartsWith("V7 DGN (*.dgn) has no writer", StringComparison.Ordinal)
            );

            // A name of no listed extension has the type's added.
            Run(session, "EXPORT");
            Assert.Equal(
                "Enter file name (extension defines export type) <" + Path.Combine(_folder, "two-lines.dgn") + ">:",
                session.PromptText
            );
            Run(session, Enter);
            Assert.Empty(asked);
            Assert.Empty(written);
        }

        [Fact]
        public void DashExport_AsksAutoCadsPromptsWordForWord_AndWritesItsPdfThroughPlot()
        {
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "plan.pdf");
            CadCommandSession session = Stubbed(document, j => file, null, written, asked);

            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <dwfX>", session.PromptText);
            Run(session, "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Display>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Detailed plot configuration? [Yes/No] <No>:", session.PromptText);
            Run(session, Enter);

            CadExportJob job = Assert.Single(asked);
            Assert.Equal("Save As PDF", job.Title);
            Assert.Equal(new[] { CadExportJob.Pdf }, job.FileTypes);
            CadPlotJob plot = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(file, plot.FileName);
            Assert.Equal(CadPlotArea.Extents, plot.Settings.Area);
            Assert.Equal(CadPlotSettings.PdfDevice, plot.Settings.DeviceName);
            Assert.Equal("Plot written to " + file + ".", session.History.Last());

            // The format answered is the next default, as AutoCAD keeps EXPORTEPLOTFORMAT.
            Run(session, "-EXPORT");
            Assert.Equal("Enter file format [Dwf/dwfX/Pdf] <Pdf>", session.PromptText);
        }

        [Fact]
        public void DashExport_Detailed_AsksThePaperUnitsOrientationScaleAndStyles_ThenWithFiledia0TheFile()
        {
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => null, null, written, asked);
            Run(session, "FILEDIA");
            Run(session, "0");

            Run(session, "-EXPORT");
            Run(session, "P");
            Run(session, "W");
            Assert.Equal("Specify first corner:", session.PromptText);
            Run(session, "0,0");
            Assert.Equal("Specify opposite corner:", session.PromptText);
            Run(session, "200,100");
            Run(session, "Y");
            Assert.StartsWith("Enter paper size or [?] <", session.PromptText, StringComparison.Ordinal);
            Run(session, Enter);
            Assert.Equal("Enter paper units [Inches/Millimeters] <Millimeters>:", session.PromptText);
            Run(session, Enter);
            Assert.StartsWith(
                "Enter drawing orientation [Portrait/Landscape]",
                session.PromptText,
                StringComparison.Ordinal
            );
            Run(session, "L");
            Assert.StartsWith(
                "Enter plot scale (Plotted Millimeters=Drawing Units) or [Fit] <",
                session.PromptText,
                StringComparison.Ordinal
            );
            Run(session, "F");
            Assert.StartsWith("Plot with plot styles? [Yes/No]", session.PromptText, StringComparison.Ordinal);
            Run(session, Enter);
            Assert.StartsWith(
                "Enter plot style table name or [?] (enter . for none)",
                session.PromptText,
                StringComparison.Ordinal
            );
            Run(session, Enter);
            Assert.StartsWith("Plot with lineweights? [Yes/No]", session.PromptText, StringComparison.Ordinal);
            Run(session, Enter);
            Assert.StartsWith("Enter file name <", session.PromptText, StringComparison.Ordinal);
            Run(session, "boxed");

            Assert.Empty(asked);
            CadPlotJob plot = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(Path.Combine(_folder, "boxed.pdf"), plot.FileName);
            Assert.Equal(CadPlotArea.Window, plot.Settings.Area);
            Assert.Equal(new DisplayBox(0, 0, 200, 100), plot.Settings.Window);
            Assert.True(plot.Settings.Landscape);
            Assert.True(plot.Settings.FitToPaper);
        }

        [Fact]
        public void DashExport_RefusesDwfAndDwfx()
        {
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => null, null, written, asked);

            Run(session, "-EXPORT");
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(
                "DWFx files have no writer in the presenter: nothing was exported. Answer Pdf for a PDF.",
                session.History.Last()
            );

            Run(session, "-EXPORT");
            Run(session, "D");
            Assert.StartsWith("DWF files have no writer", session.History.Last(), StringComparison.Ordinal);
            Assert.Empty(written);
        }

        [Fact]
        public void DashExport_AllLayouts_HandsTheWriterAPageForEachLayout_InTheOrderOfTheTabs_AsOneFile()
        {
            // A drawing of two layouts, Layout1 and Sheet 2, the second shown.
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "Sheet 2" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "site.dxf"));
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "site-all.pdf");
            CadCommandSession session = Stubbed(document, j => file, null, written, asked);
            string[] layouts = document.Spaces.Where(s => !s.IsModel).Select(s => s.Name).ToArray();
            Assert.Equal(new[] { "Layout1", "Sheet 2" }, layouts);
            document.CurrentSpace = document.Spaces.Last(s => !s.IsModel);

            Run(session, "-EXPORT");
            Run(session, "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <Current Layout>:", session.PromptText);
            Run(session, "A");

            Assert.False(session.IsRunning);
            Assert.Equal("site-Sheet 2.pdf", Path.GetFileName(Assert.Single(asked).FileName));
            CadPlotBook book = Assert.IsType<CadPlotBook>(Assert.Single(written));
            Assert.Equal(file, book.FileName);
            Assert.Equal(layouts, book.Pages.Select(p => p.Space.Name));
            Assert.All(book.Pages, p => Assert.Equal(CadPlotArea.Layout, p.Settings.Area));
            Assert.All(book.Pages, p => Assert.Equal(CadPlotSettings.PdfDevice, p.Settings.DeviceName));
            Assert.Equal("Plot written to " + file + ".", session.History.Last());
        }

        [Fact]
        public void DashExport_AllLayouts_DoesNotAskDetailed_AndGoesStraightToFileName_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): -EXPORT Pdf, All layouts never asks "Detailed plot configuration?"
            // and goes straight to "Enter file name <...>:".
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "Sheet 2" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "site.dxf"));
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => null, null, written, asked);
            Run(session, "FILEDIA", "0");

            Run(session, "-EXPORT", "P", "A");

            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter file name <", session.PromptText, StringComparison.Ordinal);
            Assert.DoesNotContain(session.History, l =>
                l.IndexOf("Detailed plot configuration?", StringComparison.Ordinal) >= 0
            );
            Run(session, "all-layouts");
            Assert.False(session.IsRunning);
            CadPlotBook book = Assert.IsType<CadPlotBook>(Assert.Single(written));
            Assert.Equal(2, book.Pages.Count);
        }

        [Fact]
        public void DashExport_ModelWithCoincidingWindowCorners_EndsSilentlyWithNoDetailedAndNoFile_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): -EXPORT Pdf on Model with Window and two coinciding corners ends
            // immediately after the opposite corner, asking no Detailed question, printing no message, and writing nothing.
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(
                document,
                j => Path.Combine(_folder, "never.pdf"),
                null,
                written,
                asked
            );

            Run(session, "-EXPORT", "P", "W", "0,0", "0,0");

            Assert.False(session.IsRunning);
            Assert.Empty(asked);
            Assert.Empty(written);
            Assert.Equal("Specify opposite corner: 0,0", session.History.Last());
            Assert.DoesNotContain("Invalid Window Area", session.History);
        }

        internal static CadDocument LayoutWithNonCurrentDisplayView(string path)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "Layout2" };
            sheet.AddToLayoutDictionary(database, null);
            DxfViewport vp1 = sheet.Initialize();
            sheet.PlotType = DxfPlotType.Display;
            vp1.ViewCenter = new GeoPoint2(2.0, 2.0);
            vp1.ViewHeight = 4.0;
            vp1.Width = 7.06;
            vp1.Height = 4.0;
            sheet.BlockTableRecord.AppendEntity(
                new DxfLine(new GeoPoint3(1.0, 1.0, 0.0), new GeoPoint3(2.0, 2.0, 0.0))
            );
            CadDocument document = CadDocument.From(database, path);
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            return document;
        }

        [Fact]
        public void DashExport_AllLayouts_PlotsNonCurrentDisplayLayoutByItsViewport1SavedView_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): under All layouts, a non-current layout set to Display plots its own
            // saved view (paper-space viewport 1's centre, view height and aspect), not its extents and not the sheet.
            CadDocument document = LayoutWithNonCurrentDisplayView(Path.Combine(_folder, "saved-view.dxf"));
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "all-display.pdf");
            CadCommandSession session = Stubbed(document, j => file, null, written, asked);

            Run(session, "-EXPORT", "P", "A");

            Assert.False(session.IsRunning);
            CadPlotBook book = Assert.IsType<CadPlotBook>(Assert.Single(written));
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

        private CadDocument LayoutWithWindow(double minX, double minY, double maxX, double maxY)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "sheet.dxf"));
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            document.CurrentSpace = layout;
            layout.Layout.PlotType = DxfPlotType.Window;
            layout.Layout.PlotWindowArea = new DxfExtents2d(new GeoPoint2(minX, minY), new GeoPoint2(maxX, maxY));
            return document;
        }

        [Theory]
        [InlineData(0.0, 0.0, 0.0, 0.0)]
        [InlineData(10.0, 10.0, 10.0, 80.0)]
        [InlineData(5.0, 5.0, 5.0, 5.0)]
        public void DashExport_LayoutWithEmptyWindowPageSetup_PrintsInvalidWindowAreaAndWritesNothing_AsAutoCad(
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            // AutoCAD 2021 (accoreconsole): -EXPORT Pdf, Current layout, Detailed=No on a layout saved as Window
            // with an empty or zero-width/zero-height window prints "Invalid Window Area" and writes nothing.
            CadDocument document = LayoutWithWindow(minX, minY, maxX, maxY);
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "empty-window.pdf");
            CadCommandSession session = Stubbed(document, j => file, null, written, asked);

            Run(session, "-EXPORT", "P", "C", "N");

            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());
        }

        [Fact]
        public void DashExport_LayoutWithRealWindowPageSetup_ExportsTheWindow_AndDetailedOverridesToLayout_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): -EXPORT Pdf, Current layout, Detailed=No on a layout saved with a real
            // Window exports that Window (not the whole layout); Detailed=Yes overrides to Layout for both real and
            // empty windows.
            CadDocument document = LayoutWithWindow(10.0, 10.0, 100.0, 80.0);
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "real-window.pdf");
            CadCommandSession session = Stubbed(document, j => file, null, written, asked);

            Run(session, "-EXPORT", "P", "C", "N");

            Assert.False(session.IsRunning);
            CadPlotJob plot = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Window, plot.Settings.Area);
            Assert.Equal(new DisplayBox(10.0, 10.0, 100.0, 80.0), plot.Settings.Window);
            CadPlotPage page = CadPlotPage.Compute(document, plot.Space, plot.Settings, DisplayBox.Empty);
            Assert.Equal(new DisplayBox(10.0, 10.0, 100.0, 80.0), page.Area);

            // Detailed=Yes overrides the layout's saved Window (even an empty one) to Layout.
            CadDocument emptyWindowDoc = LayoutWithWindow(0.0, 0.0, 0.0, 0.0);
            written.Clear();
            asked.Clear();
            CadCommandSession detailedSession = Stubbed(emptyWindowDoc, j => file, null, written, asked);

            Run(detailedSession, "-EXPORT", "P", "C", "Y", Enter, Enter, Enter, Enter, Enter, Enter, Enter);

            Assert.False(detailedSession.IsRunning);
            CadPlotJob detailedPlot = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Layout, detailedPlot.Settings.Area);
        }

        [Fact]
        public void DashExport_AllLayouts_PreservesRealWindowAndRefusesEmptyWindow_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): All layouts keeps each layout's saved Window when valid, and prints
            // "Invalid Window Area" without writing anything if a layout has an empty Window.
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "Sheet 2" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "sheet.dxf"));
            CadSpace first = document.Spaces.First(s => !s.IsModel);
            document.CurrentSpace = first;
            first.Layout.PlotType = DxfPlotType.Window;
            first.Layout.PlotWindowArea = new DxfExtents2d(new GeoPoint2(10.0, 10.0), new GeoPoint2(100.0, 80.0));
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            string file = Path.Combine(_folder, "all-real.pdf");
            CadCommandSession session = Stubbed(document, j => file, null, written, asked);

            Run(session, "-EXPORT", "P", "A");

            Assert.False(session.IsRunning);
            CadPlotBook book = Assert.IsType<CadPlotBook>(Assert.Single(written));
            Assert.Equal(2, book.Pages.Count);
            Assert.Equal(CadPlotArea.Window, book.Pages[0].Settings.Area);
            Assert.Equal(new DisplayBox(10.0, 10.0, 100.0, 80.0), book.Pages[0].Settings.Window);
            Assert.Equal(CadPlotArea.Layout, book.Pages[1].Settings.Area);

            // An empty Window on Layout1 cancels All layouts with "Invalid Window Area".
            written.Clear();
            document.Spaces.First(s => !s.IsModel).Layout.PlotWindowArea = new DxfExtents2d(
                new GeoPoint2(0.0, 0.0),
                new GeoPoint2(0.0, 0.0)
            );
            Run(session, "-EXPORT", "P", "A");

            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());
        }

        [Fact]
        public void DashExport_AllLayouts_DisplayLayoutWithTwistedViewport1_ComputesCentreViaFromView()
        {
            // SavedLayoutView must reuse CadViewports.FromView(sheet, sheet.ViewCenter) for the centre:
            // with ViewTarget=(10,20,0), ViewCenter=(10,0), TwistAngle=90 deg, FromView gives (10,10)
            // rather than the untwisted ViewTarget+ViewCenter = (20,20).
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "Twisted" };
            sheet.AddToLayoutDictionary(database, null);
            DxfViewport vp1 = sheet.Initialize();
            sheet.PlotType = DxfPlotType.Display;
            vp1.ViewTarget = new GeoPoint3(10.0, 20.0, 0.0);
            vp1.ViewCenter = new GeoPoint2(10.0, 0.0);
            vp1.TwistAngle = Math.PI / 2.0;
            vp1.ViewHeight = 4.0;
            vp1.Width = 4.0;
            vp1.Height = 4.0;
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "twisted.dxf"));
            document.CurrentSpace = document.Spaces.First(s => !s.IsModel);
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(
                document,
                j => Path.Combine(_folder, "twisted.pdf"),
                null,
                written,
                asked
            );

            Run(session, "-EXPORT", "P", "A");

            CadPlotBook book = Assert.IsType<CadPlotBook>(Assert.Single(written));
            CadPlotJob twistedJob = book.Pages.Single(p => p.Space.Name == "Twisted");
            CadPlotPage page = CadPlotPage.Compute(document, twistedJob.Space, twistedJob.Settings, twistedJob.Display);
            Assert.Equal(8.0, page.Area.MinX, 6);
            Assert.Equal(8.0, page.Area.MinY, 6);
            Assert.Equal(12.0, page.Area.MaxX, 6);
            Assert.Equal(12.0, page.Area.MaxY, 6);
        }

        [Fact]
        public void DashExport_AllLayouts_OffersDrawingDashCurrentLayoutPdf_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): -EXPORT Pdf, All layouts offers <drawing-CurrentLayout.pdf>
            // (e.g. site-Layout1.pdf on Layout1, site-Sheet 2.pdf on Sheet 2), not <drawing.pdf>.
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "Sheet 2" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "site.dxf"));
            document.SaveAs(Path.Combine(_folder, "site.dxf"));
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => j.FileName, null, written, asked);

            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "FILEDIA", "0");
            Run(session, "-EXPORT", "P", "A");
            Assert.Equal("Enter file name <" + Path.Combine(_folder, "site-Layout1.pdf") + ">:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Sheet 2");
            Run(session, "-EXPORT", "P", "A");
            Assert.Equal("Enter file name <" + Path.Combine(_folder, "site-Sheet 2.pdf") + ">:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // With FILEDIA 1 the dialog also receives <drawing-CurrentLayout.pdf>.
            Run(session, "FILEDIA", "1");
            Run(session, "-EXPORT", "P", "A");
            Assert.Equal("site-Sheet 2.pdf", Path.GetFileName(Assert.Single(asked).FileName));
        }

        [Fact]
        public void DashExport_ModelWithZeroWidthOrHeightWindow_PrintsInvalidWindowArea_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole, plottable DWG To PDF.pc3 Model): the first -EXPORT Pdf on Model with a
            // non-coinciding zero-width (20,20)-(20,60) or zero-height (20,20)-(60,20) window asks Detailed and
            // Enter file name, then prints "Invalid Window Area" and writes no file.
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => Path.Combine(_folder, "none.pdf"), null, written, asked);
            Run(session, "FILEDIA", "0");

            Run(session, "-EXPORT", "P", "W", "20,20", "20,60");
            Assert.Equal("Detailed plot configuration? [Yes/No] <No>:", session.PromptText);
            Run(session, "N");
            Assert.StartsWith("Enter file name <", session.PromptText, StringComparison.Ordinal);
            Run(session, "zerow.pdf");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            Run(session, "-EXPORT", "P", "W", "20,20", "60,20", "N", "zeroh.pdf");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            // Width at or above AutoCAD 2021's 1e-6 plot window limit (including 0.0005 and 1e-6) plots,
            // while width below 1e-6 (such as 0.999999e-6 and 1e-7) prints "Invalid Window Area".
            Run(session, "-EXPORT", "P", "W", "20,20", "20.0000001,60", "N", "sub1e7.pdf");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            Run(session, "-EXPORT", "P", "W", "0,0", "0.000000999999,40", "N", "sub1e6.pdf");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            // Non-origin coinciding corners (20,20)-(20,20) with no earlier valid window continue through
            // Detailed and file name and print "Invalid Window Area" (only (0,0)-(0,0) ends silently).
            Run(session, "-EXPORT", "P", "W", "20,20", "20,20", "N", "coinc20.pdf");
            Assert.False(session.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", session.History.Last());

            Run(session, "-EXPORT", "P", "W", "20,20", "20.0005,60", "N", "half-thou.pdf");
            Assert.False(session.IsRunning);
            CadPlotJob halfThou = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(0.0005, halfThou.Settings.Window.Width, 9);

            written.Clear();
            Run(session, "-EXPORT", "P", "W", "20,20", "20.000001,60", "N", "at-limit.pdf");
            Assert.False(session.IsRunning);
            CadPlotJob atLimit = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(1e-6, atLimit.Settings.Window.Width, 12);
        }

        [Fact]
        public void DashExport_LayoutSavedWindow_FollowsAutoCads1e6Limit()
        {
            // AutoCAD 2021 (accoreconsole): Layout1 saved Window with width 0.999999e-6 prints "Invalid Window Area",
            // while width 1e-6 and 0.0005 plot.
            CadDocument below = LayoutWithWindow(0.0, 0.0, 0.000000999999, 40.0);
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession belowSession = Stubbed(
                below,
                j => Path.Combine(_folder, "l1-below.pdf"),
                null,
                written,
                asked
            );
            Run(belowSession, "-EXPORT", "P", "C", "N");
            Assert.False(belowSession.IsRunning);
            Assert.Empty(written);
            Assert.Equal("Invalid Window Area", belowSession.History.Last());

            CadDocument atLimit = LayoutWithWindow(20.0, 20.0, 20.000001, 60.0);
            CadCommandSession atSession = Stubbed(
                atLimit,
                j => Path.Combine(_folder, "l1-at.pdf"),
                null,
                written,
                asked
            );
            Run(atSession, "-EXPORT", "P", "C", "N");
            Assert.False(atSession.IsRunning);
            CadPlotJob atJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Window, atJob.Settings.Area);
            Assert.Equal(1e-6, atJob.Settings.Window.Width, 12);

            written.Clear();
            CadDocument halfThou = LayoutWithWindow(20.0, 20.0, 20.0005, 60.0);
            CadCommandSession halfSession = Stubbed(
                halfThou,
                j => Path.Combine(_folder, "l1-half.pdf"),
                null,
                written,
                asked
            );
            Run(halfSession, "-EXPORT", "P", "C", "N");
            Assert.False(halfSession.IsRunning);
            CadPlotJob halfJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(0.0005, halfJob.Settings.Window.Width, 9);
        }

        [Fact]
        public void DashExport_PersistsPlotAreaInDrawingDictionaryVarsWithUndo_AcrossDxfAndDwg_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): -EXPORT keeps Model's plot area default in the drawing's
            // AcDbVariableDictionary as DICTIONARYVAR EXPORTMODELSPACE (0 Display, 1 Extents, 2 Window) and
            // layouts' default as EXPORTPAPERSPACE (0 Current Layout, 1 All layouts), independently of the layout's
            // saved PlotType, marking the drawing modified (DBMOD bit 4) and recording an undo step under -EXPORT.
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, 20, 0), new GeoPoint3(190, 80, 0)));
            DxfLayout modelLayout = database.Layouts.Single(l => l.LayoutName == "Model");
            modelLayout.PlotType = DxfPlotType.Extents;
            DxfExtents2d savedWindowBefore = modelLayout.PlotWindowArea;
            var layout2 = new DxfLayout { LayoutName = "Layout2" };
            layout2.AddToLayoutDictionary(database, null);
            layout2.Initialize();
            string dxfPath = Path.Combine(_folder, "remember-area.dxf");
            string dwgPath = Path.Combine(_folder, "remember-area.dwg");
            CadDocument document = CadDocument.From(database, dxfPath);
            document.SaveAs(dxfPath);
            Assert.False(document.IsModified);

            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => Path.Combine(_folder, "out.pdf"), null, written, asked);
            Run(session, "FILEDIA", "0");

            // 1. Even with Model's saved PlotType = Extents, initial -EXPORT offers <Display>; choosing the same
            //    default Display leaves the drawing unmodified and its undo step holds no edits.
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Display>:", session.PromptText);
            Run(session, "D", "N", "m0.pdf");
            Assert.False(session.IsRunning);
            Assert.False(document.IsModified);
            UndoSteps.AssertNoEdit(document);

            // 2. Cancelled (0,0)-(0,0) Window still updates EXPORTMODELSPACE to 2, marks the drawing modified
            //    (AutoCAD DBMOD = 4), and is undone by U under -EXPORT.
            written.Clear();
            Run(session, "-EXPORT", "P", "W", "0,0", "0,0");
            Assert.False(session.IsRunning);
            Assert.True(document.IsModified);
            Assert.True(document.CanUndo);
            Assert.Equal("-EXPORT", document.NextUndo.Name);

            Run(session, "U");
            Assert.True(document.IsModified);
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Display>:", session.PromptText);
            session.Escape();

            // The -EXPORT that Esc ended is a step of its own that forgets the step undone (AutoCAD 2021 measured: -EXPORT, P, Esc and
            // then REDO says "Nothing to redo"), so the area is chosen again.
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());
            Run(session, "-EXPORT", "P", "W", "0,0", "0,0");
            Assert.True(document.IsModified);
            // 3. Next -EXPORT offers <Window>; pressing Enter picks Window and asks both corners.
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Window>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify first corner:", session.PromptText);
            Run(session, "0,0", "100,100", "N", "m1.pdf");
            Assert.False(session.IsRunning);
            CadPlotJob wJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Window, wJob.Settings.Area);
            Assert.Equal(new DisplayBox(0.0, 0.0, 100.0, 100.0), wJob.Settings.Window);
            // Model's saved DXF PlotType and PlotWindowArea are untouched.
            DxfLayout currentModelLayout = document.Database.Layouts.Single(l => l.LayoutName == "Model");
            Assert.Equal(DxfPlotType.Extents, currentModelLayout.PlotType);
            Assert.Equal(savedWindowBefore, currentModelLayout.PlotWindowArea);
            Assert.False(CadPlotSettings.Read(document, document.ModelSpace).HasValidWindow);

            // 4. Switch to Layout1: initial default is <Current Layout>; All layouts sets EXPORTPAPERSPACE = 1
            //    with undo, shared across Layout1 and Layout2, without affecting Model's <Window>.
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout1");
            written.Clear();
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <Current Layout>:", session.PromptText);
            Run(session, "A", "all1.pdf");
            Assert.IsType<CadPlotBook>(Assert.Single(written));
            Assert.Equal("-EXPORT", document.NextUndo.Name);

            Run(session, "U");
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <Current Layout>:", session.PromptText);
            session.Escape();
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());
            Run(session, "-EXPORT", "P", "A", "all1.pdf");

            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout2");
            written.Clear();
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <All layouts>:", session.PromptText);
            Run(session, Enter, "all2.pdf");
            Assert.IsType<CadPlotBook>(Assert.Single(written));

            // 5. Save and reopen in both DXF and DWG in fresh sessions: EXPORTMODELSPACE = 2 (<Window>) and
            //    EXPORTPAPERSPACE = 1 (<All layouts>) survive save and reopen.
            document.SaveAs(dxfPath);
            document.SaveAs(dwgPath);
            string savedDxfText = File.ReadAllText(dxfPath);
            Assert.Contains("AcDbVariableDictionary", savedDxfText);
            Assert.Contains("EXPORTMODELSPACE", savedDxfText);
            Assert.Contains("EXPORTPAPERSPACE", savedDxfText);
            Assert.Contains("DICTIONARYVAR", savedDxfText);

            foreach (string savedPath in new[] { dxfPath, dwgPath })
            {
                CadDocument reopened = CadDocument.Open(savedPath);
                var reopenedWritten = new List<object>();
                var reopenedAsked = new List<CadExportJob>();
                CadCommandSession reopenedSession = Stubbed(
                    reopened,
                    j => Path.Combine(_folder, "reopen.pdf"),
                    null,
                    reopenedWritten,
                    reopenedAsked
                );
                Run(reopenedSession, "FILEDIA", "0");

                reopened.CurrentSpace = reopened.ModelSpace;
                Run(reopenedSession, "-EXPORT", "P");
                Assert.Equal("Enter plot area [Display/Extents/Window] <Window>:", reopenedSession.PromptText);
                reopenedSession.Escape();

                reopened.CurrentSpace = reopened.Spaces.Single(s => s.Name == "Layout1");
                Run(reopenedSession, "-EXPORT", "P");
                Assert.Equal("Enter plot area [Current layout/All layouts] <All layouts>:", reopenedSession.PromptText);
                reopenedSession.Escape();
            }

            // 6. Changing back to Extents, Display, and Current Layout updates both variables cleanly.
            CadDocument reloaded = CadDocument.Open(dxfPath);
            var reloadedWritten = new List<object>();
            CadCommandSession reloadedSession = Stubbed(
                reloaded,
                j => Path.Combine(_folder, "reloaded.pdf"),
                null,
                reloadedWritten,
                new List<CadExportJob>()
            );
            Run(reloadedSession, "FILEDIA", "0");

            reloaded.CurrentSpace = reloaded.ModelSpace;
            Run(reloadedSession, "-EXPORT", "P", "E", "N", "m2.pdf");
            reloadedWritten.Clear();
            Run(reloadedSession, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Extents>:", reloadedSession.PromptText);
            Run(reloadedSession, Enter, "N", "m3.pdf");
            Assert.Equal(CadPlotArea.Extents, Assert.IsType<CadPlotJob>(Assert.Single(reloadedWritten)).Settings.Area);

            Run(reloadedSession, "-EXPORT", "P", "D", "N", "m4.pdf");
            Run(reloadedSession, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Display>:", reloadedSession.PromptText);
            reloadedSession.Escape();

            reloaded.CurrentSpace = reloaded.Spaces.Single(s => s.Name == "Layout1");
            Run(reloadedSession, "-EXPORT", "P", "C", "N", "cur1.pdf");
            Run(reloadedSession, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <Current Layout>:", reloadedSession.PromptText);
            reloadedSession.Escape();
        }

        [Fact]
        public void DashExport_ReadsAutoCadAuthoredExportAreaDictionaryVars()
        {
            // Build an AcDbVariableDictionary with DICTIONARYVAR entries the exact way AutoCAD 2021 writes them:
            // root dictionary entry 3 AcDbVariableDictionary / 350 <dictHandle>, dictionary entries
            // 3 EXPORTMODELSPACE / 350 <h1} and 3 EXPORTPAPERSPACE / 350 <h2}, and DICTIONARYVAR objects with
            // 100 DictionaryVariables, 280 0, 1 <value>.
            string text = CadTemplate.CreateMetric().ToText().Replace("\r\n", "\n");
            string classes = "  0\nSECTION\n  2\nCLASSES\n";
            Assert.Contains(classes, text);
            if (!text.Contains("DICTIONARYVAR"))
            {
                text = text.Replace(
                    classes,
                    classes
                        + "  0\nCLASS\n  1\nDICTIONARYVAR\n  2\nAcDbDictionaryVar\n  3\nObjectDBX Classes\n"
                        + " 90\n0\n 91\n2\n280\n0\n281\n0\n"
                );
            }

            // Pick handles well above the template's $HANDSEED.
            const string dictHandle = "F001";
            const string msHandle = "F002";
            const string psHandle = "F003";
            const string newSeed = "F010";

            int seedIndex = text.IndexOf("$HANDSEED\n  5\n", StringComparison.Ordinal);
            Assert.True(seedIndex >= 0);
            int seedValueStart = seedIndex + "$HANDSEED\n  5\n".Length;
            int seedValueEnd = text.IndexOf('\n', seedValueStart);
            text = text.Substring(0, seedValueStart) + newSeed + text.Substring(seedValueEnd);

            // Insert EXPORTMODELSPACE / EXPORTPAPERSPACE into the existing AcDbVariableDictionary (which CadTemplate.CreateMetric
            // now creates for CENTEREXE=3.5), or add AcDbVariableDictionary to the root named object dictionary if absent.
            int objectsStart = text.IndexOf("  0\nSECTION\n  2\nOBJECTS\n", StringComparison.Ordinal);
            Assert.True(objectsStart >= 0);
            int rootDictHandleTag = text.IndexOf("  0\nDICTIONARY\n  5\n", objectsStart, StringComparison.Ordinal);
            Assert.True(rootDictHandleTag >= 0);
            int rootHandleStart = rootDictHandleTag + "  0\nDICTIONARY\n  5\n".Length;
            int rootHandleEnd = text.IndexOf('\n', rootHandleStart);
            string rootHandle = text.Substring(rootHandleStart, rootHandleEnd - rootHandleStart).Trim();
            int nextObjectAfterRoot = text.IndexOf("\n  0\n", rootHandleEnd, StringComparison.Ordinal);
            Assert.True(nextObjectAfterRoot >= 0);

            string rootEntry = "\n  3\nAcDbVariableDictionary\n350\n";
            int existingVarDictEntry = text.IndexOf(
                rootEntry,
                rootHandleEnd,
                nextObjectAfterRoot - rootHandleEnd,
                StringComparison.Ordinal
            );
            string actualDictHandle = dictHandle;
            string dictionaryObjects;

            if (existingVarDictEntry >= 0)
            {
                int handleStart = existingVarDictEntry + rootEntry.Length;
                int handleEnd = text.IndexOf('\n', handleStart);
                actualDictHandle = text.Substring(handleStart, handleEnd - handleStart).Trim();
                string existingDictTag = "  0\nDICTIONARY\n  5\n" + actualDictHandle + "\n";
                int existingDictPos = text.IndexOf(existingDictTag, objectsStart, StringComparison.Ordinal);
                Assert.True(existingDictPos >= 0);
                int existingDictEnd = text.IndexOf(
                    "\n  0\n",
                    existingDictPos + existingDictTag.Length,
                    StringComparison.Ordinal
                );
                Assert.True(existingDictEnd >= 0);
                text =
                    text.Substring(0, existingDictEnd)
                    + "\n  3\nEXPORTMODELSPACE\n350\n"
                    + msHandle
                    + "\n  3\nEXPORTPAPERSPACE\n350\n"
                    + psHandle
                    + text.Substring(existingDictEnd);
                dictionaryObjects = string.Empty;
            }
            else
            {
                text =
                    text.Substring(0, nextObjectAfterRoot)
                    + rootEntry
                    + dictHandle
                    + text.Substring(nextObjectAfterRoot);
                dictionaryObjects =
                    "  0\nDICTIONARY\n  5\n"
                    + dictHandle
                    + "\n102\n{ACAD_REACTORS\n330\n"
                    + rootHandle
                    + "\n102\n}\n330\n"
                    + rootHandle
                    + "\n100\nAcDbDictionary\n281\n1\n"
                    + "  3\nEXPORTMODELSPACE\n350\n"
                    + msHandle
                    + "\n  3\nEXPORTPAPERSPACE\n350\n"
                    + psHandle
                    + "\n";
            }

            int objectsEnd = text.IndexOf("  0\nENDSEC\n", objectsStart, StringComparison.Ordinal);
            Assert.True(objectsEnd >= 0);
            dictionaryObjects +=
                "  0\nDICTIONARYVAR\n  5\n"
                + msHandle
                + "\n102\n{ACAD_REACTORS\n330\n"
                + actualDictHandle
                + "\n102\n}\n330\n"
                + actualDictHandle
                + "\n100\nDictionaryVariables\n280\n     0\n  1\n2\n"
                + "  0\nDICTIONARYVAR\n  5\n"
                + psHandle
                + "\n102\n{ACAD_REACTORS\n330\n"
                + actualDictHandle
                + "\n102\n}\n330\n"
                + actualDictHandle
                + "\n100\nDictionaryVariables\n280\n     0\n  1\n1\n";
            text = text.Substring(0, objectsEnd) + dictionaryObjects + text.Substring(objectsEnd);

            string acadDxf = Path.Combine(_folder, "autocad-export-vars.dxf");
            File.WriteAllText(acadDxf, text);

            CadDocument document = CadDocument.Open(acadDxf);
            CadCommandSession session = Stubbed(
                document,
                j => Path.Combine(_folder, "out.pdf"),
                null,
                new List<object>(),
                new List<CadExportJob>()
            );
            Run(session, "FILEDIA", "0");

            document.CurrentSpace = document.ModelSpace;
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Window>:", session.PromptText);
            session.Escape();

            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <All layouts>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void ExportModelSpaceAndExportPaperSpace_WorkThroughSetvarDirectCommandAndLisp_ShareDictionaryAndUndo()
        {
            // Measured in AutoCAD 2021 (item34-export-text.out & item34-v2.out):
            // EXPORTMODELSPACE: int 0..2, default 0, "Requires an integer between 0 and 2.", DBMOD=4 when changed, U reverts.
            // EXPORTPAPERSPACE: int 0..1, default 0, "Requires 0 or 1 only.", DBMOD=4 when changed, U reverts.
            CadDocument document = Blank();
            CadCommandSession session = Stubbed(
                document,
                j => Path.Combine(_folder, "out.pdf"),
                null,
                new List<object>(),
                new List<CadExportJob>()
            );
            Run(session, "FILEDIA", "0");
            Assert.False(document.IsModified);

            // SETVAR ? EXPORT* lists both variables with default 0.
            int beforeList = session.History.Count;
            Run(session, "SETVAR", "?", "EXPORT*");
            List<string> listed = session.History.Skip(beforeList).ToList();
            Assert.Contains(listed, l => l.Contains("EXPORTMODELSPACE") && l.Contains("0"));
            Assert.Contains(listed, l => l.Contains("EXPORTPAPERSPACE") && l.Contains("0"));

            // Setting EXPORTMODELSPACE to its existing value 0 keeps drawing unmodified, and its undo step holds no edits (the
            // step before it is FILEDIA's own).
            CadUndoStep fileDiaStep = document.NextUndo;
            Run(session, "SETVAR", "EXPORTMODELSPACE", "0");
            Assert.False(document.IsModified);
            Assert.True(document.NextUndo.IsEmpty);

            // Range and invalid text validation on SETVAR EXPORTMODELSPACE, then valid value 2.
            Run(session, "SETVAR", "EXPORTMODELSPACE");
            Assert.Equal("Enter new value for EXPORTMODELSPACE <0>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "3");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "abc");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, "2");
            Assert.False(session.IsRunning);
            Assert.Equal(2, session.Editor.GetVariable("EXPORTMODELSPACE"));
            Assert.Contains("EXPORTMODELSPACE", document.Database.ToText());
            Assert.True(document.IsModified);
            Assert.True(document.CanUndo);

            // -EXPORT reads the stored value 2 as <Window>.
            document.CurrentSpace = document.ModelSpace;
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Display/Extents/Window] <Window>:", session.PromptText);
            session.Escape();

            // The -EXPORT that Esc ended is a step of no edits (AutoCAD 2021 makes one of every command): the first Undo takes it back,
            // the second reverts EXPORTMODELSPACE back to 0, and the third the SETVAR that kept it.
            Assert.True(document.Undo());
            Assert.Equal(2, session.Editor.GetVariable("EXPORTMODELSPACE"));
            Assert.True(document.Undo());
            Assert.Equal(0, session.Editor.GetVariable("EXPORTMODELSPACE"));
            Assert.True(document.NextUndo.IsEmpty);
            Assert.True(document.Undo());
            Assert.Same(fileDiaStep, document.NextUndo);

            // Direct command EXPORTPAPERSPACE validates 0..1 with "Requires 0 or 1 only.", sets 1 in one undo step.
            Run(session, "EXPORTPAPERSPACE");
            Assert.Equal("Enter new value for EXPORTPAPERSPACE <0>:", session.PromptText);
            Run(session, "-1");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "2");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());
            Run(session, "1");
            Assert.False(session.IsRunning);
            Assert.Equal(1, session.Editor.GetVariable("EXPORTPAPERSPACE"));
            Assert.Contains("EXPORTPAPERSPACE", document.Database.ToText());

            // -EXPORT on Layout1 reads the stored value 1 as <All layouts>.
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "-EXPORT", "P");
            Assert.Equal("Enter plot area [Current layout/All layouts] <All layouts>:", session.PromptText);
            session.Escape();
            Assert.True(document.Undo());
            Assert.Equal(1, session.Editor.GetVariable("EXPORTPAPERSPACE"));
            Assert.True(document.Undo());
            Assert.Equal(0, session.Editor.GetVariable("EXPORTPAPERSPACE"));
            // AutoLISP getvar/setvar work with integer types and reject out-of-range values.
            Run(session, "(getvar \"EXPORTMODELSPACE\")");
            Assert.Equal("0", session.History.Last());
            Run(session, "(setvar \"EXPORTMODELSPACE\" 1)");
            Assert.Equal("1", session.History.Last());
            Assert.Equal(1, session.Editor.GetVariable("EXPORTMODELSPACE"));
            Run(session, "(setvar \"EXPORTMODELSPACE\" 3)");
            Assert.Contains("rejected", session.History.Last());
            Run(session, "(setvar \"EXPORTPAPERSPACE\" 1)");
            Assert.Equal("1", session.History.Last());
            Assert.Equal(1, session.Editor.GetVariable("EXPORTPAPERSPACE"));
            Run(session, "(setvar \"EXPORTPAPERSPACE\" 2)");
            Assert.Contains("rejected", session.History.Last());
            Assert.True(document.Undo());
            Assert.Equal(0, session.Editor.GetVariable("EXPORTPAPERSPACE"));
        }

        [Fact]
        public void DashExport_ModelWithEmptyExtentsAndDisplay_WritesBlankPage_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole, Model configured with DWG To PDF.pc3): -EXPORT PDF Extents, -EXPORT PDF
            // Display, and -PLOT Extents/Display on an empty Model write a one-page blank PDF of the chosen sheet
            // instead of refusing.
            CadDocument empty = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "empty.dxf"));
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession emptySession = Stubbed(empty, j => Path.Combine(_folder, "e.pdf"), null, written, asked);
            Run(emptySession, "FILEDIA", "0");

            // 1. -EXPORT PDF Extents on empty Model (no view needed) -> writes blank page job.
            string extentsFile = Path.Combine(_folder, "empty-extents.pdf");
            Run(emptySession, "-EXPORT", "P", "E", "N", extentsFile);
            Assert.False(emptySession.IsRunning);
            CadPlotJob extentsJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Extents, extentsJob.Settings.Area);
            CadPlotPage extentsPage = CadPlotPage.Compute(
                empty,
                extentsJob.Space,
                extentsJob.Settings,
                extentsJob.Display
            );
            Assert.False(extentsPage.IsEmpty);
            Assert.Equal(420.0, extentsPage.SheetWidth, 6);
            Assert.Equal(297.0, extentsPage.SheetHeight, 6);
            Assert.Equal("Plot written to " + extentsFile + ".", emptySession.History.Last());

            // 2. -EXPORT PDF Display on empty Model (headless, no view) -> writes blank page job.
            written.Clear();
            string displayFile = Path.Combine(_folder, "empty-display.pdf");
            Run(emptySession, "-EXPORT", "P", "D", "N", displayFile);
            Assert.False(emptySession.IsRunning);
            CadPlotJob displayJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Display, displayJob.Settings.Area);
            CadPlotPage displayPage = CadPlotPage.Compute(
                empty,
                displayJob.Space,
                displayJob.Settings,
                displayJob.Display
            );
            Assert.False(displayPage.IsEmpty);
            Assert.Equal("Plot written to " + displayFile + ".", emptySession.History.Last());

            // 3. -PLOT Extents on empty Model -> writes blank page job and prints Effective plotting area.
            written.Clear();
            string plotExtents = Path.Combine(_folder, "plot-extents.pdf");
            Run(
                emptySession,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A4",
                Enter,
                "L",
                "N",
                "E",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                Enter,
                plotExtents,
                "N",
                "Y"
            );
            Assert.False(emptySession.IsRunning);
            CadPlotJob plotExtentsJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Extents, plotExtentsJob.Settings.Area);
            Assert.Contains(emptySession.History, l =>
                l.StartsWith("Effective plotting area:", StringComparison.Ordinal)
            );
            Assert.Equal("Plot written to " + plotExtents + ".", emptySession.History.Last());

            // 4. -PLOT Display on empty Model with no window/view -> writes blank page job and prints Effective plotting area.
            written.Clear();
            Assert.Null(emptySession.View);
            string plotDisplay = Path.Combine(_folder, "plot-display.pdf");
            Run(
                emptySession,
                "-PLOT",
                "Y",
                "Model",
                CadPlotSettings.PdfDevice,
                "ISO A4",
                Enter,
                "L",
                "N",
                "D",
                "Fit",
                "Center",
                "Y",
                "monochrome.ctb",
                "Y",
                Enter,
                plotDisplay,
                "N",
                "Y"
            );
            Assert.False(emptySession.IsRunning);
            CadPlotJob plotDisplayJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(CadPlotArea.Display, plotDisplayJob.Settings.Area);
            Assert.Equal("Plot written to " + plotDisplay + ".", emptySession.History.Last());

            // 5. PUBLISH on empty Model (default Display, and saved Extents) -> planned as blank pages, not skipped.
            var displayList = new CadPublishList(empty);
            displayList.AddCurrentDrawing();
            CadPublishStep modelDisplayStep = displayList.Plan(null).Single(s => s.Sheet.Space.IsModel);
            Assert.Null(modelDisplayStep.Skipped);
            Assert.NotNull(modelDisplayStep.File);

            DxfLayout modelLayout = empty.Database.Layouts.Single(l => l.ModelType);
            modelLayout.PlotType = DxfPlotType.Extents;
            var list = new CadPublishList(empty);
            list.AddCurrentDrawing();
            IReadOnlyList<CadPublishStep> steps = list.Plan(null);
            CadPublishStep modelStep = steps.Single(s => s.Sheet.Space.IsModel);
            Assert.Null(modelStep.Skipped);
            Assert.NotNull(modelStep.File);

            // 6. Empty Layout1 plotted by Extents (as measured in AutoCAD 2021) -> non-empty blank page.
            CadSpace layout1 = empty.Spaces.Single(s => !s.IsModel);
            CadPlotSettings layoutExtents = CadPlotSettings.Read(empty, layout1);
            layoutExtents.Area = CadPlotArea.Extents;
            layoutExtents.FitToPaper = true;
            CadPlotPage layoutPage = CadPlotPage.Compute(empty, layout1, layoutExtents, DisplayBox.Empty);
            Assert.False(layoutPage.IsEmpty);
            Assert.Equal(420.0, layoutPage.SheetWidth, 6);
            Assert.Equal(297.0, layoutPage.SheetHeight, 6);
        }

        [Fact]
        public void DashExport_ModelInvalidWindowAfterEarlierValidWindow_PrintsInvalidWindowSpecificationAndPlotsEarlierWindow_AsAutoCad()
        {
            // AutoCAD 2021 (accoreconsole): after an earlier valid Model -EXPORT Window (0,0)-(60,60), a subsequent
            // invalid window (zero-width 20,20-20,60, zero-height 20,20-60,20, or coinciding 20,20-20,20) prints
            // "Invalid window specification." after the opposite corner, keeps going through Detailed and file name,
            // and plots the earlier valid window (0,0)-(60,60) without saving it to the Model layout's DXF PlotWindowArea.
            CadDocument document = TwoLines();
            var written = new List<object>();
            var asked = new List<CadExportJob>();
            CadCommandSession session = Stubbed(document, j => Path.Combine(_folder, "win.pdf"), null, written, asked);
            Run(session, "FILEDIA", "0");

            // 1. Valid window (0,0)-(60,60).
            Run(session, "-EXPORT", "P", "W", "0,0", "60,60", "N", "valid.pdf");
            Assert.False(session.IsRunning);
            CadPlotJob validJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(new DisplayBox(0.0, 0.0, 60.0, 60.0), validJob.Settings.Window);
            Assert.True(CadPlotSettings.Read(document, document.ModelSpace).Window.IsEmpty);

            // 2. Zero-width window (20,20)-(20,60) after valid window -> prints message and plots (0,0)-(60,60).
            written.Clear();
            Run(session, "-EXPORT", "P", "W", "20,20", "20,60");
            Assert.Equal("Invalid window specification.", session.History.Last());
            Assert.Equal("Detailed plot configuration? [Yes/No] <No>:", session.PromptText);
            Run(session, "N", "after-zw.pdf");
            Assert.False(session.IsRunning);
            CadPlotJob zwJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(new DisplayBox(0.0, 0.0, 60.0, 60.0), zwJob.Settings.Window);

            // 3. Zero-height window (20,20)-(60,20) after valid window -> prints message and plots (0,0)-(60,60).
            written.Clear();
            Run(session, "-EXPORT", "P", "W", "20,20", "60,20", "N", "after-zh.pdf");
            Assert.False(session.IsRunning);
            Assert.Equal(2, session.History.Count(line => line == "Invalid window specification."));
            CadPlotJob zhJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(new DisplayBox(0.0, 0.0, 60.0, 60.0), zhJob.Settings.Window);

            // 4. Coinciding corners (20,20)-(20,20) after valid window -> prints message and plots (0,0)-(60,60).
            written.Clear();
            Run(session, "-EXPORT", "P", "W", "20,20", "20,20", "N", "after-coinc.pdf");
            Assert.False(session.IsRunning);
            Assert.Equal(3, session.History.Count(line => line == "Invalid window specification."));
            CadPlotJob coincJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(new DisplayBox(0.0, 0.0, 60.0, 60.0), coincJob.Settings.Window);

            // 5. A fresh session on a drawing whose Model layout already carries a saved valid PlotWindowArea
            //    (0,0)-(60,60) also prints "Invalid window specification." and plots that saved window.
            DxfDatabase savedDb = CadTemplate.CreateMetric();
            savedDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(50, 30, 0)));
            DxfLayout savedModel = savedDb.Layouts.Single(l => l.LayoutName == "Model");
            savedModel.PlotType = DxfPlotType.Window;
            savedModel.PlotWindowArea = new DxfExtents2d(new GeoPoint2(0.0, 0.0), new GeoPoint2(60.0, 60.0));
            CadDocument savedDoc = CadDocument.From(savedDb, Path.Combine(_folder, "saved-model-win.dxf"));
            written.Clear();
            CadCommandSession savedSession = Stubbed(
                savedDoc,
                j => Path.Combine(_folder, "saved.pdf"),
                null,
                written,
                asked
            );
            Run(savedSession, "FILEDIA", "0");
            Run(savedSession, "-EXPORT", "P", "W", "20,20", "20,60", "N", "from-saved.pdf");
            Assert.False(savedSession.IsRunning);
            Assert.Contains("Invalid window specification.", savedSession.History);
            CadPlotJob savedJob = Assert.IsType<CadPlotJob>(Assert.Single(written));
            Assert.Equal(new DisplayBox(0.0, 0.0, 60.0, 60.0), savedJob.Settings.Window);
        }

        [Fact]
        public void DashExport_OnEntitiesOnlyAc1015AndAc1009Drawings_SkipsVariableWriteQuietlyAndPlots()
        {
            const string entitiesOnlyAc1015Dxf =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1015\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n"
                + "  0\nLINE\n  8\n0\n 10\n0\n 20\n0\n 30\n0\n 11\n100\n 21\n50\n 31\n0\n"
                + "  0\nENDSEC\n  0\nEOF\n";
            const string entitiesOnlyNoHeaderDxf =
                "  0\nSECTION\n  2\nENTITIES\n"
                + "  0\nLINE\n  8\n0\n 10\n0\n 20\n0\n 30\n0\n 11\n100\n 21\n50\n 31\n0\n"
                + "  0\nENDSEC\n  0\nEOF\n";
            const string r12Dxf =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n"
                + "  0\nLINE\n  8\n0\n 10\n0\n 20\n0\n 30\n0\n 11\n100\n 21\n50\n 31\n0\n"
                + "  0\nENDSEC\n  0\nEOF\n";

            var cases = new[]
            {
                (Name: "entities-only-ac1015.dxf", Content: entitiesOnlyAc1015Dxf, Version: (string)"AC1015"),
                (Name: "entities-only-no-header.dxf", Content: entitiesOnlyNoHeaderDxf, Version: (string)null),
                (Name: "r12.dxf", Content: r12Dxf, Version: (string)"AC1009"),
            };

            foreach (var testCase in cases)
            {
                string path = Path.Combine(_folder, testCase.Name);
                File.WriteAllText(path, testCase.Content);
                CadDocument document = CadDocument.Open(path);
                // A drawing of R12, with a version or without one, is brought to AutoCAD 2018 and has the dictionary.
                if (testCase.Version == "AC1015")
                {
                    Assert.Equal(testCase.Version, document.Database.Version);
                    Assert.Null(document.Database.NamedObjectsDictionary);
                }
                else
                {
                    Assert.Equal("AC1032", document.Database.Version);
                    Assert.NotNull(document.Database.NamedObjectsDictionary);
                }

                var written = new List<object>();
                var asked = new List<CadExportJob>();
                CadCommandSession session = Stubbed(
                    document,
                    j => Path.Combine(_folder, "out.pdf"),
                    null,
                    written,
                    asked
                );
                Run(session, "FILEDIA", "0");

                int historyBefore = session.History.Count;
                Run(session, "-EXPORT", "P", "E", "N", "min.pdf");
                Assert.False(session.IsRunning);
                CadPlotJob job = Assert.IsType<CadPlotJob>(Assert.Single(written));
                Assert.Equal(CadPlotArea.Extents, job.Settings.Area);
                // With no dictionary there is nowhere to keep the export's variables, and the drawing is not changed.
                if (document.Database.NamedObjectsDictionary == null)
                {
                    Assert.False(document.IsModified);
                    UndoSteps.AssertNoEdit(document);
                }

                var added = session.History.Skip(historyBefore).ToList();
                Assert.DoesNotContain(added, line =>
                    line.IndexOf("named object dictionary", StringComparison.OrdinalIgnoreCase) >= 0
                    || line.IndexOf("CLASSES", StringComparison.OrdinalIgnoreCase) >= 0
                    || line.IndexOf("has no", StringComparison.OrdinalIgnoreCase) >= 0
                );
            }
        }
    }
}
