using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Package u56b (Plot, Page Setup, Preview and Save As PDF): U56-03 (Page Setup accepts an empty drawing, collapses
    /// plot-only controls while keeping Preview…, and omits Window from the manager's form when none is saved), U56-07
    /// (PlotPreviewViewModel names the plot's device and uses px for raster images), U56-08 (Save As PDF's Page Setup
    /// Override lists the folder's tables and keeps a custom table and a non-standard sheet), U56-13 (PREVIEW then Plot
    /// writes the normalized settings shown in the preview), and U56-15 item 3 (ShowOnDisabled on disabled tooltip controls
    /// in PlotWindow and SaveAsPdfWindow).
    /// </summary>
    public sealed class PlotPageSetupAndPdfFixesTests
    {
        private static MainViewModel ModelIn(TestFolder folder)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            model.NewDrawing();
            return model;
        }

        [Fact]
        public void PageSetupOnEmptyDrawing_EnablesOk_CollapsesPlotOnlyControls_AndKeepsPreview()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "Drawing1.dxf");
                CadSpace model = document.ModelSpace;
                var job = new CadPlotJob(model, CadPlotSettings.Read(document, model), DisplayBox.Empty, null);
                var pageSetup = new PlotDialogViewModel(document, job, isPageSetup: true, editsPageSetup: "S1")
                {
                    OpenedFromManager = true,
                };

                Assert.True(pageSetup.Page.IsEmpty);
                Assert.False(pageSetup.CanPlot);

                var pageSetupWindow = new PlotWindow(pageSetup);
                pageSetupWindow.Body.Measure(new Size(1040, 760));
                pageSetupWindow.Body.Arrange(new Rect(0, 0, 1040, 760));
                pageSetupWindow.Body.UpdateLayout();

                List<Button> buttons = RibbonWave4Harness.Descendants(pageSetupWindow.Body).OfType<Button>().ToList();
                List<CheckBox> checks = RibbonWave4Harness
                    .Descendants(pageSetupWindow.Body)
                    .OfType<CheckBox>()
                    .ToList();
                List<HeaderedContentControl> groups = RibbonWave4Harness
                    .Descendants(pageSetupWindow.Body)
                    .OfType<HeaderedContentControl>()
                    .ToList();

                Button ok = buttons.Single(b => Equals(b.Content, "OK"));
                Button preview = buttons.Single(b => Equals(b.Content, "Preview…"));
                Button apply = buttons.Single(b => Equals(b.Content, "Apply to Layout"));
                CheckBox saveChanges = checks.Single(c => Equals(c.Content, "Save changes to layout"));
                CheckBox plotStamp = checks.Single(c => Equals(c.Content, "Plot stamp on"));
                CheckBox plotBackground = checks.Single(c => Equals(c.Content, "Plot in background"));
                CheckBox plotToFile = checks.Single(c =>
                    c.Content is string text && text.StartsWith("Plot to file", StringComparison.Ordinal)
                );
                HeaderedContentControl copies = groups.Single(g => Equals(g.Header, "Number of copies"));

                Assert.True(ok.IsEnabled);
                Assert.Equal(Visibility.Visible, preview.Visibility);
                Assert.Equal(Visibility.Collapsed, apply.Visibility);
                Assert.Equal(Visibility.Collapsed, saveChanges.Visibility);
                Assert.Equal(Visibility.Collapsed, plotStamp.Visibility);
                Assert.Equal(Visibility.Collapsed, plotBackground.Visibility);
                Assert.Equal(Visibility.Collapsed, plotToFile.Visibility);
                Assert.Equal(Visibility.Collapsed, copies.Visibility);

                // Plot mode still shows every plot-job control.
                var plotWindow = new PlotWindow(new PlotDialogViewModel(document, job, isPageSetup: false));
                plotWindow.Body.Measure(new Size(1040, 760));
                plotWindow.Body.Arrange(new Rect(0, 0, 1040, 760));
                plotWindow.Body.UpdateLayout();

                List<Button> plotButtons = RibbonWave4Harness.Descendants(plotWindow.Body).OfType<Button>().ToList();
                List<CheckBox> plotChecks = RibbonWave4Harness.Descendants(plotWindow.Body).OfType<CheckBox>().ToList();
                List<HeaderedContentControl> plotGroups = RibbonWave4Harness
                    .Descendants(plotWindow.Body)
                    .OfType<HeaderedContentControl>()
                    .ToList();

                Assert.False(plotButtons.Single(b => Equals(b.Content, "OK")).IsEnabled);
                Assert.Equal(
                    Visibility.Visible,
                    plotButtons.Single(b => Equals(b.Content, "Apply to Layout")).Visibility
                );
                Assert.Equal(
                    Visibility.Visible,
                    plotChecks.Single(c => Equals(c.Content, "Save changes to layout")).Visibility
                );
                Assert.Equal(Visibility.Visible, plotChecks.Single(c => Equals(c.Content, "Plot stamp on")).Visibility);
                Assert.Equal(
                    Visibility.Visible,
                    plotChecks.Single(c => Equals(c.Content, "Plot in background")).Visibility
                );
                Assert.Equal(
                    Visibility.Visible,
                    plotChecks
                        .Single(c => c.Content is string t && t.StartsWith("Plot to file", StringComparison.Ordinal))
                        .Visibility
                );
                Assert.Equal(
                    Visibility.Visible,
                    plotGroups.Single(g => Equals(g.Header, "Number of copies")).Visibility
                );

                pageSetupWindow.Close();
                plotWindow.Close();
            });
        }

        [Fact]
        public void PageSetupOpenedFromManager_OmitsWindowWhenNoneIsSaved_AndKeepsItWhenSaved()
        {
            CadDocument document = PlotPdfTests.Plan();
            var manager = new PageSetupManagerViewModel(document, document.ModelSpace);
            IReadOnlyList<PlotAreaRow> areasWithoutWindow = null;
            manager.ShowPageSetup = dialog =>
            {
                areasWithoutWindow = dialog.Areas;
                return false;
            };

            Assert.Null(manager.Modify());
            Assert.NotNull(areasWithoutWindow);
            Assert.DoesNotContain(areasWithoutWindow, a => a.Area == CadPlotArea.Window);

            // A page setup that already holds a saved window still lists and keeps Window.
            Assert.True(PlotPdfTests.AtOneToTwenty().SaveAsPageSetup(document, "Windowed", true).Succeeded);
            manager = new PageSetupManagerViewModel(document, document.ModelSpace);
            manager.Selected = manager.Items.Single(i => i.Name == "Windowed");
            PlotDialogViewModel edited = null;
            manager.ShowPageSetup = dialog =>
            {
                edited = dialog;
                return false;
            };

            Assert.Null(manager.Modify());
            Assert.NotNull(edited);
            Assert.Contains(edited.Areas, a => a.Area == CadPlotArea.Window);
            Assert.Equal(CadPlotArea.Window, edited.Area.Area);
        }

        [Fact]
        public void PlotPreview_ShowsActualDeviceName_AndPixelsForRasterDevice()
        {
            CadDocument document = PlotPdfTests.Plan();
            CadPlotSettings png = CadPlotSettings.Read(document, document.ModelSpace);
            png.UseDevice(CadPlotSettings.PngDevice);
            var pngPreview = new PlotPreviewViewModel(
                document,
                document.ModelSpace,
                png,
                new DisplayBox(0, 0, 100, 50)
            );

            Assert.StartsWith(
                "OpenCAD2D PNG · 1920 x 1080 Pixels landscape · ",
                pngPreview.Summary,
                StringComparison.Ordinal
            );
            Assert.Equal("Paper 1920 × 1080 px · printable area dashed", pngPreview.PaperText);

            CadPlotSettings printer = CadPlotSettings.Read(document, document.ModelSpace);
            printer.UsePrinter("Office printer");
            var printerPreview = new PlotPreviewViewModel(
                document,
                document.ModelSpace,
                printer,
                new DisplayBox(0, 0, 100, 50)
            );

            Assert.StartsWith("Office printer · ", printerPreview.Summary, StringComparison.Ordinal);
            Assert.Equal("Paper 420 × 297 mm · printable area dashed", printerPreview.PaperText);
        }

        [Fact]
        public void PageSetupOverride_KeepsCustomPlotStyleTable_ListsFolderTables_AndKeepsNonStandardPaper()
        {
            using (var folder = new TestFolder())
            {
                // Custom table not in the default folder survives Page Setup Override.
                var settings = new CadPlotSettings
                {
                    StyleSheet = "company.ctb",
                    PlotWithPlotStyles = true,
                    Paper = new CadPaper("Arch D", 914.4, 609.6, 5, 5, 5, 5),
                };
                var overrideDialog = new PageSetupOverrideViewModel(settings);

                Assert.Equal("company.ctb", overrideDialog.StyleTable);
                Assert.Contains("company.ctb", overrideDialog.StyleTables);
                Assert.Contains("monochrome.ctb", overrideDialog.StyleTables);
                Assert.Contains("grayscale.ctb", overrideDialog.StyleTables);
                Assert.Equal(settings.Paper.Label, overrideDialog.Paper);
                Assert.Contains(settings.Paper.Label, overrideDialog.Papers);

                Assert.True(overrideDialog.TryAccept());
                Assert.Equal("company.ctb", settings.StyleSheet);
                Assert.True(settings.PlotWithPlotStyles);
                Assert.True(settings.Paper.IsSameAs(new CadPaper("Arch D", 914.4, 609.6, 5, 5, 5, 5)));

                // Tables placed in the drawing's plot style folder are listed by EXPORTPDF's Page Setup Override.
                string stylesDir = Path.Combine(folder.FullPath, "PlotStyles");
                Directory.CreateDirectory(stylesDir);
                CadPlotStyleSheet custom = CadPlotStyleSheet.NewColorDependent();
                custom.FileName = "studio.ctb";
                custom.Save(Path.Combine(stylesDir, "studio.ctb"));

                MainViewModel model = ModelIn(folder);
                model.Document.PlotStyleFolder = stylesDir;
                IReadOnlyList<string> offered = null;
                model.ShowPageSetupOverride = d =>
                {
                    offered = d.StyleTables;
                    d.StyleTable = "studio.ctb";
                    return true;
                };
                model.ShowSaveAsPdf = d =>
                {
                    Assert.True(d.OverridePageSetup());
                    Assert.Equal("studio.ctb", d.Options.PageSetupOverride.StyleSheet);
                    Assert.True(d.Options.PageSetupOverride.PlotWithPlotStyles);
                    return false;
                };

                model.Execute("EXPORTPDF");

                Assert.NotNull(offered);
                Assert.Contains("studio.ctb", offered);
            }
        }

        [Fact]
        public void PreviewThenPlot_WithDeletedNamedView_WritesTheAreaPreviewed()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = ModelIn(folder);
                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("1000,500");
                model.Enter();
                model.View.Resize(400, 400);
                model.Execute("ZOOM");
                model.Execute("W");
                model.Execute("0,0");
                model.Execute("100,100");

                CadPlotSettings broken = CadPlotSettings.Read(model.Document, model.Document.ModelSpace);
                broken.Area = CadPlotArea.View;
                broken.ViewName = "Gone";
                Assert.True(broken.ApplyTo(model.Document, model.Document.ModelSpace).Succeeded);

                string actualPdf = Path.Combine(folder.FullPath, "preview-plot.pdf");
                string expectedPdf = Path.Combine(folder.FullPath, "expected-preview.pdf");
                PlotPreviewViewModel seen = null;
                model.ShowPlotPreview = preview =>
                {
                    seen = preview;
                    return true;
                };
                model.AskPlotFile = (dir, name) => actualPdf;

                model.Execute("PREVIEW");

                Assert.NotNull(seen);
                Assert.Equal(CadPlotArea.Display, seen.Settings.Area);
                Assert.True(File.Exists(actualPdf));

                CadPdfWriter.Write(expectedPdf, model.Document, model.Document.ModelSpace, seen.Settings, seen.Display);
                Assert.Equal(Pdf.Streams(File.ReadAllBytes(expectedPdf)), Pdf.Streams(File.ReadAllBytes(actualPdf)));
            }
        }

        [Fact]
        public void DisabledTooltipControls_InPlotWindowAndSaveAsPdfWindow_HaveShowOnDisabled()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                CadDocument document = PlotPdfTests.Plan();
                var job = new CadPlotJob(
                    document.ModelSpace,
                    CadPlotSettings.Read(document, document.ModelSpace),
                    DisplayBox.Empty,
                    null
                );
                var plotWindow = new PlotWindow(new PlotDialogViewModel(document, job, isPageSetup: false));
                plotWindow.Body.Measure(new Size(1040, 760));
                plotWindow.Body.Arrange(new Rect(0, 0, 1040, 760));
                plotWindow.Body.UpdateLayout();

                TextBox copiesBox = RibbonWave4Harness
                    .Descendants(plotWindow.Body)
                    .OfType<TextBox>()
                    .Single(t => t.ToolTip is string tip && tip.Contains("1 to 999 for a printer"));
                Assert.False(copiesBox.IsEnabled);
                Assert.True(ToolTipService.GetShowOnDisabled(copiesBox));
                plotWindow.Close();

                var pdfJob = new CadExportJob("Save As PDF", new[] { CadExportJob.Pdf }, CadExportJob.Pdf, "plan.pdf")
                {
                    PdfOptions = new CadExportPdfOptions(true, new CadPlotSettings(), new CadPlotStamp()),
                };
                var pdfWindow = new SaveAsPdfWindow(new SaveAsPdfViewModel(pdfJob));
                pdfWindow.Body.Measure(new Size(560, 470));
                pdfWindow.Body.Arrange(new Rect(0, 0, 560, 470));
                pdfWindow.Body.UpdateLayout();

                Button windowButton = RibbonWave4Harness
                    .Descendants(pdfWindow.Body)
                    .OfType<Button>()
                    .Single(b => Equals(b.Content, "Window <"));
                Assert.False(windowButton.IsEnabled);
                Assert.True(ToolTipService.GetShowOnDisabled(windowButton));
                pdfWindow.Close();
            });

            string controls = Path.Combine(DialogXaml.SourceFolder(), "Controls");
            XDocument saveAsPdfXaml = XDocument.Load(Path.Combine(controls, "SaveAsPdfWindow.xaml"));
            XElement windowBtn = saveAsPdfXaml
                .Descendants()
                .Single(e => e.Name.LocalName == "Button" && (string)e.Attribute("Content") == "Window <");
            Assert.Equal("True", (string)windowBtn.Attribute("ToolTipService.ShowOnDisabled"));

            XDocument plotXaml = XDocument.Load(Path.Combine(controls, "PlotWindow.xaml"));
            XElement copiesXaml = plotXaml
                .Descendants()
                .Single(e =>
                    e.Name.LocalName == "TextBox"
                    && ((string)e.Attribute("ToolTip") ?? string.Empty).Contains("1 to 999 for a printer")
                );
            Assert.Equal("True", (string)copiesXaml.Attribute("ToolTipService.ShowOnDisabled"));
        }
    }
}
