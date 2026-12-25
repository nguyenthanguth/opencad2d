using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The plot area Extents takes the objects of layers that are off, as AutoCAD 2021's does (its EXTMIN and EXTMAX hold
    /// them), and not those of frozen layers.
    /// </summary>
    public class PlotExtentsOffLayerTests
    {
        [Theory]
        [InlineData(true, false, 110.0)]
        [InlineData(false, true, 10.0)]
        public void ThePlotOfTheExtents_TakesAnObjectOfALayerThatIsOff_NotOfOneThatIsFrozen(
            bool off,
            bool frozen,
            double right
        )
        {
            var database = new DxfDatabase("AC1027");
            var layer = new DxfLayerTableRecord { Name = "AWAY", IsOff = off };
            database.LayerTable.Add(layer);
            layer.IsFrozen = frozen;
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(110, 10, 0)) { Layer = "AWAY" }
            );
            CadDocument document = CadDocument.From(database, "extents.dxf");
            CadPlotSettings settings = CadPlotSettings.Read(document, document.ModelSpace);
            settings.Area = CadPlotArea.Extents;

            DisplayBox area = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty).Area;

            Assert.Equal(0.0, area.MinX, 6);
            Assert.Equal(right, area.MaxX, 6);
        }
    }
}
