using System.IO;
using System.Linq;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    public sealed class PlotPaperListDialogTests
    {
        [Fact]
        public void PlotDialog_PageSetupDialog_AndPageSetupOverride_ListAutoCadMedia_AndKeepIsoA3Default()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "plan.dxf");
            CadPlotSettings modelSettings = CadPlotSettings.Read(document, document.ModelSpace);

            // Plot dialog
            var plotDialog = new PlotDialogViewModel(
                document,
                new CadPlotJob(document.ModelSpace, modelSettings, DisplayBox.Empty, null)
            );
            Assert.Equal(CadPaper.Standard.Count, plotDialog.Papers.Count);
            Assert.Equal(94, plotDialog.Papers.Count);
            Assert.Same(CadPaper.Default, plotDialog.Paper);
            Assert.Equal("ISO A3 (420.00 x 297.00 MM)", plotDialog.Paper.Label);
            Assert.Contains(plotDialog.Papers, p => p.CanonicalName == "ISO_full_bleed_B5_(250.00_x_176.00_MM)");
            Assert.Contains(plotDialog.Papers, p => p.CanonicalName == "ARCH_full_bleed_D_(36.00_x_24.00_Inches)");
            Assert.Contains(plotDialog.Papers, p => p.CanonicalName == "ANSI_A_(11.00_x_8.50_Inches)");
            Assert.Contains(plotDialog.Papers, p => p.CanonicalName == "ANSI_A_(8.50_x_11.00_Inches)");

            // Page Setup dialog
            var pageSetupJob = new CadPlotJob(document.ModelSpace, modelSettings, DisplayBox.Empty, null);
            var pageSetupDialog = new PlotDialogViewModel(document, pageSetupJob, isPageSetup: true);
            Assert.Equal(94, pageSetupDialog.Papers.Count);
            Assert.Same(CadPaper.Default, pageSetupDialog.Paper);

            CadPaper archD = pageSetupDialog.Papers.Single(p =>
                p.CanonicalName == "ARCH_full_bleed_D_(36.00_x_24.00_Inches)"
            );
            pageSetupDialog.Paper = archD;
            Assert.Same(archD, pageSetupDialog.Paper);
            Assert.True(pageSetupDialog.TryAccept());
            Assert.True(pageSetupDialog.ApplyToLayout().Succeeded);

            CadPlotSettings applied = CadPlotSettings.Read(document, document.ModelSpace);
            Assert.Same(archD, applied.Paper);

            // Page Setup Override dialog
            var overrideDialog = new PageSetupOverrideViewModel(new CadPlotSettings());
            Assert.Equal(94, overrideDialog.Papers.Count);
            Assert.Equal("ISO A3 (420.00 x 297.00 MM)", overrideDialog.Paper);
            Assert.Contains("ISO full bleed B5 (250.00 x 176.00 MM)", overrideDialog.Papers);
            Assert.Contains("ARCH full bleed D (36.00 x 24.00 Inches)", overrideDialog.Papers);
            Assert.Contains("ANSI A (8.50 x 11.00 Inches)", overrideDialog.Papers);
        }

        [Fact]
        public void ShippedSampleTemplateA3Layout_UsesStandardIsoA3PaperWithoutDuplicate()
        {
            string samplePath = Path.Combine(
                CadSupportFolders.Default.FolderOf(CadSupportKind.DrawingTemplates),
                CadTemplate.SampleFileName
            );
            CadDocument document = CadDocument.Open(samplePath);
            CadSpace a3 = document.Spaces.Single(s => s.Name == "A3");
            CadPlotSettings settings = CadPlotSettings.Read(document, a3);

            var plotDialog = new PlotDialogViewModel(document, new CadPlotJob(a3, settings, DisplayBox.Empty, null));

            Assert.Equal(CadPaper.Standard.Count, plotDialog.Papers.Count);
            Assert.Single(plotDialog.Papers, p => p.Label == "ISO A3 (420.00 x 297.00 MM)");
            Assert.Same(CadPaper.Default, plotDialog.Paper);
            Assert.Equal(5.0, plotDialog.Paper.MarginLeft, 6);
            Assert.Equal(17.0, plotDialog.Paper.MarginBottom, 6);
            Assert.Equal(5.0, plotDialog.Paper.MarginRight, 6);
            Assert.Equal(17.0, plotDialog.Paper.MarginTop, 6);
        }
    }
}
