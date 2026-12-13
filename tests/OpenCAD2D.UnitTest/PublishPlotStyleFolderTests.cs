using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The drawings PUBLISH opens itself, and the copies it plots a maximized layout from, are given the plot style folder of the
    /// drawing that publishes, so that a plot style table of their page setups that is kept there (a company.ctb) is read and the
    /// sheets plot with it.
    /// </summary>
    public sealed class PublishPlotStyleFolderTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "publishstyles-" + Guid.NewGuid().ToString("N")
        );

        public PublishPlotStyleFolderTests()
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
                // A file a watcher still holds is left for the system to clear.
            }
        }

        /// <summary>A folder with company.ctb in it, which plots every colour in blue (0x0000FF).</summary>
        private string StyleFolder()
        {
            string styles = Path.Combine(_folder, "styles");
            Directory.CreateDirectory(styles);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();

            for (int index = 1; index <= CadPlotStyleSheet.ColorCount; index++)
            {
                sheet.StyleForColorIndex(index).Rgb = 0x0000FF;
            }

            sheet.Save(Path.Combine(styles, "company.ctb"));
            return styles;
        }

        /// <summary>site.dxf: a red line in model space, and Layout1 whose page setup names the plot style table given.</summary>
        private string Site(string styleSheet)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)) { ColorIndex = 1 }
            );
            string path = Path.Combine(_folder, "site.dxf");
            CadDocument document = CadDocument.From(database, path);
            CadSpace space = document.Spaces.Single(s => s.Name == "Layout1");
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.StyleSheet = styleSheet;
            Assert.True(settings.ApplyTo(document, space).Succeeded);
            document.SaveAs(path);
            return path;
        }

        /// <summary>The drawing that publishes: a blank one that keeps its plot style tables in the folder.</summary>
        private static CadDocument Publishing(string styleFolder)
        {
            CadDocument current = Blank();
            current.PlotStyleFolder = styleFolder;
            return current;
        }

        [Fact]
        public void ADrawingTheListOpens_IsGivenThePlotStyleFolderOfTheDrawingThatPublishes()
        {
            string styles = StyleFolder();
            string site = Site("company.ctb");
            var list = new CadPublishList(Publishing(styles));

            list.AddDrawing(site, out string problem);

            Assert.Null(problem);
            Assert.Equal(styles, list.DrawingOf(site).PlotStyleFolder);
        }

        [Fact]
        public void AFolderGivenToTheList_IsGivenToTheDrawingsItHasOpened_WithNoDrawingOpen()
        {
            string styles = StyleFolder();
            string site = Site("company.ctb");
            var list = new CadPublishList(null);
            list.Options.IncludeModel = false;
            list.AddDrawing(site, out _);
            Assert.Equal(string.Empty, list.DrawingOf(site).PlotStyleFolder);

            list.PlotStyleFolder = styles;

            Assert.Equal(styles, list.DrawingOf(site).PlotStyleFolder);
            CadPublishSheet sheet = Assert.Single(list.Sheets);
            Assert.Equal(
                0x0000FF,
                CadPlotStyleResolver.Create(sheet.Document, list.SettingsOf(sheet)).PenFor(0xFF0000, "0", null).Rgb
            );
        }

        [Fact]
        public void ASheetOfAnAddedDrawingWhosePageSetupNamesATableOfTheFolder_PlotsWithIt()
        {
            string styles = StyleFolder();
            var list = new CadPublishList(Publishing(styles));
            list.Options.IncludeModel = false;
            list.AddDrawing(Site("company.ctb"), out _);
            CadPublishSheet sheet = Assert.Single(list.Sheets);

            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(sheet.Document, list.SettingsOf(sheet));

            Assert.NotNull(resolver.Sheet);
            Assert.Equal(0x0000FF, resolver.PenFor(0xFF0000, "0", null).Rgb);
        }

        [Fact]
        public void TheCopyOfAMaximizedLayout_IsGivenThePlotStyleFolderOfTheDrawingItIsMadeFrom()
        {
            string styles = StyleFolder();
            CadDocument document = Blank();
            document.PlotStyleFolder = styles;
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(270, 30), P(330, 90));
            string first = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number > 1).First().Handle;
            Run(session, "VPMAX", (object)new[] { first });
            Assert.True(document.HasMaximizedLayout);
            var list = new CadPublishList(document);
            list.AddCurrentDrawing();

            using (list.UsingMinimizedCopies())
            {
                CadDocument copy = list.Sheets.Select(s => s.Document).First(d => !ReferenceEquals(d, document));

                Assert.Equal(styles, copy.PlotStyleFolder);
            }
        }
    }
}
