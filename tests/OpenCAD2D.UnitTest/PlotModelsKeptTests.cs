using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The display list of model space made for plotting is made once for the pages of one PDF and is the list each page
    /// would have made for itself, item for item; a list made for another transparency, or for another drawing, is not taken
    /// for it.
    /// </summary>
    public class PlotModelsKeptTests
    {
        /// <summary>A metric drawing whose Layout1 has a viewport over 300 lines of model space.</summary>
        private static CadDocument Drawing(out CadSpace layout)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout sheet = db.Layouts.First(l => l.LayoutName == "Layout1");
            sheet.Initialize();
            var frame = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200,
                Height = 150,
                ViewHeight = 3000,
                ViewCenter = new GeoPoint2(2000, 1500),
            };
            sheet.BlockTableRecord.AppendEntity(frame);
            frame.On = true;

            for (int i = 0; i < 300; i++)
            {
                double x = 1500 + i % 30 * 10.0;
                double y = 1000 + i / 30 * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y + 5, 0)));
            }

            CadDocument document = CadDocument.From(db, "sheet.dxf");
            layout = document.Spaces.First(s => !s.IsModel);
            return document;
        }

        [Fact]
        public void TheListsOfAPdfsPages_AreTheListsEachPageMakesForItself_AndModelSpaceIsMadeOnce()
        {
            CadDocument document = Drawing(out CadSpace layout);
            var models = new CadPlotModels();

            DisplayList2 first = document.GetPlotDisplay(layout, true, models);
            DisplayList2 model = models.Find(document, true);
            DisplayList2 second = document.GetPlotDisplay(layout, true, models);

            // Taken from the first page, the model is the one the page of model space gets, and is not made again.
            Assert.NotNull(model);
            Assert.Same(model, models.Find(document, true));
            Assert.Same(model, document.GetPlotDisplay(document.ModelSpace, true, models));
            Assert.Equal(
                DisplayPatchTests.Describe(document.GetPlotDisplay(layout, true)),
                DisplayPatchTests.Describe(first)
            );
            Assert.Equal(DisplayPatchTests.Describe(first), DisplayPatchTests.Describe(second));
            Assert.Equal(
                DisplayPatchTests.Describe(document.GetPlotDisplay(document.ModelSpace, true)),
                DisplayPatchTests.Describe(model)
            );
            Assert.Equal(300, model.Items.Count(i => i is DisplayPolyline2));
        }

        [Fact]
        public void AListMadeAfterThePageOfModelSpace_IsTheOneTheLayoutsShow_AndNoneIsTakenForAnotherTransparency()
        {
            CadDocument document = Drawing(out CadSpace layout);
            var models = new CadPlotModels();

            DisplayList2 model = document.GetPlotDisplay(document.ModelSpace, false, models);
            Assert.Same(model, models.Find(document, false));
            Assert.Null(models.Find(document, true));

            DisplayList2 sheet = document.GetPlotDisplay(layout, false, models);
            Assert.Equal(
                DisplayPatchTests.Describe(document.GetPlotDisplay(layout, false)),
                DisplayPatchTests.Describe(sheet)
            );

            // Another drawing's list is not this one's.
            CadDocument other = Drawing(out _);
            Assert.Null(models.Find(other, false));
        }

        [Fact]
        public void AListMadeForAnotherDrawingOrAnotherTransparency_ReplacesTheOneKept_AndPagesInARowKeepIt()
        {
            CadDocument first = Drawing(out CadSpace firstLayout);
            CadDocument second = Drawing(out CadSpace secondLayout);
            var models = new CadPlotModels();

            // Pages of one drawing in a row make the model once.
            first.GetPlotDisplay(firstLayout, true, models);
            DisplayList2 firstModel = models.Find(first, true);
            first.GetPlotDisplay(firstLayout, true, models);
            Assert.NotNull(firstModel);
            Assert.Same(firstModel, models.Find(first, true));

            // A page of another drawing takes its place: the first drawing's list is no longer held.
            second.GetPlotDisplay(secondLayout, true, models);
            DisplayList2 secondModel = models.Find(second, true);
            Assert.NotNull(secondModel);
            Assert.NotSame(firstModel, secondModel);
            Assert.Null(models.Find(first, true));

            // So does a page of another transparency.
            second.GetPlotDisplay(secondLayout, false, models);
            Assert.NotNull(models.Find(second, false));
            Assert.Null(models.Find(second, true));
        }
    }
}
