using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A drawing that is no longer in front lets go of the display lists kept from before its layers were hidden.</summary>
    public sealed class LayerListsOfADrawingBehindTests
    {
        private static CadDocument Drawing(string title)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "Steel" }
            );
            return CadDocument.From(db, title);
        }

        [Fact]
        public void ShowingAnotherDrawing_LetsTheListsKeptGo()
        {
            var model = new MainViewModel();
            CadDocument first = Drawing("first.dxf");
            CadDocument second = Drawing("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);
            Assert.True(model.ShowDocument(first));
            first.GetDisplay(first.ModelSpace);
            Assert.True(CadLayerEditor.SetOn(first, "Steel", false).Succeeded);
            Assert.Equal(1, first.EarlierDisplayCount);

            Assert.True(model.ShowDocument(second));

            Assert.Equal(0, first.EarlierDisplayCount);
        }
    }
}
