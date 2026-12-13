using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// PUBLISH plots the sheets of the drawings it opens with the plot style tables of the plot style folder of the drawing that
    /// publishes, and says on the command line when a table a page setup names is not there, as AutoCAD does, instead of plotting
    /// without it in silence.
    /// </summary>
    public sealed class PublishPlotStyleTableTests
    {
        /// <summary>A folder of styles with company.ctb in it, every colour plotted in blue.</summary>
        private static string Styles(TestFolder folder)
        {
            string styles = Path.Combine(folder.FullPath, "styles");
            Directory.CreateDirectory(styles);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();

            for (int index = 1; index <= CadPlotStyleSheet.ColorCount; index++)
            {
                sheet.StyleForColorIndex(index).Rgb = 0x0000FF;
            }

            sheet.Save(Path.Combine(styles, "company.ctb"));
            return styles;
        }

        /// <summary>site.dxf: a red line in model space and Model, whose page setup names the plot style table given.</summary>
        private static string Site(TestFolder folder, string styleSheet)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)) { ColorIndex = 1 }
            );
            string path = Path.Combine(folder.FullPath, "site.dxf");
            CadDocument document = CadDocument.From(database, path);
            CadSpace space = document.ModelSpace;
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.StyleSheet = styleSheet;
            Assert.True(settings.ApplyTo(document, space).Succeeded);
            document.SaveAs(path);
            return path;
        }

        /// <summary>Publishes the Model of the file from a blank drawing that keeps its plot style tables in the folder given, to a PDF.</summary>
        private static CadPublishResult Publish(string site, string styleFolder, string pdf)
        {
            var current = CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf");
            current.PlotStyleFolder = styleFolder;
            var list = new CadPublishList(current);
            list.Options.IncludeLayouts = false;
            list.Options.FileName = pdf;
            list.AddDrawing(site, out string problem);
            Assert.Null(problem);
            return CadPublisher.Publish(list, null);
        }

        [Fact]
        public void ASheetOfAnAddedDrawing_IsPlottedWithTheTableOfThePlotStyleFolderItsPageSetupNames()
        {
            using (var folder = new TestFolder())
            {
                string site = Site(folder, "company.ctb");
                string pdf = Path.Combine(folder.FullPath, "set.pdf");

                Publish(site, Styles(folder), pdf);
                byte[] withTable = File.ReadAllBytes(pdf);
                Publish(site, Styles(folder), pdf);
                byte[] again = File.ReadAllBytes(pdf);
                Publish(site, string.Empty, pdf);
                byte[] withoutTable = File.ReadAllBytes(pdf);

                // The same publish gives the same file; with the table of the folder the red line is plotted blue, not red.
                Assert.Equal(withTable, again);
                Assert.NotEqual(withTable, withoutTable);
            }
        }

        [Fact]
        public void ATableThePageSetupNamesThatTheFolderLacks_IsToldOnTheCommandLine()
        {
            using (var folder = new TestFolder())
            {
                string site = Site(folder, "missing.ctb");

                CadPublishResult result = Publish(site, Styles(folder), Path.Combine(folder.FullPath, "set.pdf"));

                Assert.Equal(1, result.Written);
                Assert.Contains("site-Model: Incompatible or missing plot style (missing.ctb).", result.Messages);
            }
        }

        [Fact]
        public void ATableTheFolderHas_AndATableThePresenterMakes_AreNotToldMissing()
        {
            using (var folder = new TestFolder())
            {
                CadPublishResult found = Publish(
                    Site(folder, "company.ctb"),
                    Styles(folder),
                    Path.Combine(folder.FullPath, "a.pdf")
                );
                CadPublishResult builtIn = Publish(
                    Site(folder, "monochrome.ctb"),
                    string.Empty,
                    Path.Combine(folder.FullPath, "b.pdf")
                );

                Assert.DoesNotContain(found.Messages, m => m.Contains("missing plot style"));
                Assert.DoesNotContain(builtIn.Messages, m => m.Contains("missing plot style"));
            }
        }
    }
}
