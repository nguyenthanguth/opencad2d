using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A raster image is picked by its frame only, as AutoCAD 2021 picks it at every value of IMAGEFRAME: a click, a
    /// crossing box, a fence or a crossing polygon wholly inside a picture 200 by 100 takes nothing.
    /// </summary>
    public class PickImageTests
    {
        [Fact]
        public void APointBoxFenceOrPolygonWhollyInsideAnImageDoesNotTakeIt()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var definition = new DxfRasterImageDef("photo.png", new GeoVector2(200, 100));
            DxfRasterImageDef.CreateImageDictionary(database).SetAt("photo", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(0, 0, 0), new GeoVector3(200, 0, 0), new GeoVector3(0, 100, 0));
            database.ModelSpace.AppendEntity(image);
            CadDocument document = CadDocument.From(database, "image.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var inside = new[] { P(50, 30), P(80, 30), P(80, 40), P(50, 40) };

            Assert.Empty(index.Pick(100, 50, 1));
            Assert.Empty(index.Crossing(new DisplayBox(50, 30, 80, 40)));
            Assert.Empty(index.CrossingPolygon(inside));
            Assert.Empty(index.WindowPolygon(inside));
            Assert.Empty(index.Fence(new[] { P(50, 30), P(80, 40) }));
            Assert.Equal(new[] { image.Handle }, index.Pick(0, 50, 1));
            Assert.Equal(new[] { image.Handle }, index.Crossing(new DisplayBox(-10, 40, 10, 50)));
            Assert.Equal(new[] { image.Handle }, index.Fence(new[] { P(-10, 50), P(10, 50) }));
            Assert.Contains(image.Handle, index.Window(new DisplayBox(-5, -5, 205, 105)));
            var around = new[] { P(-5, -5), P(205, -5), P(205, 105), P(-5, 105) };
            Assert.Equal(new[] { image.Handle }, index.WindowPolygon(around));
            Assert.Equal(new[] { image.Handle }, index.CrossingPolygon(around));
            var across = new[] { P(-10, 40), P(10, 40), P(10, 50), P(-10, 50) };
            Assert.Equal(new[] { image.Handle }, index.CrossingPolygon(across));
        }
    }
}
