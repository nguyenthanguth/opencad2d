using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>ROTATE draws a dimension anew, as AutoCAD 2021 does; the points are those AutoCAD 2021 writes.</summary>
    public class DimensionRotatedPictureAcadTests
    {
        [Theory]
        [InlineData("150", false, -21.383, 2.9635, 330.0)]
        [InlineData("150", true, -10.9907, -3.0365, 330.0)]
        [InlineData("180", false, -20.0, -8.125, 0.0)]
        [InlineData("180", true, -8.0, -8.125, 0.0)]
        [InlineData("200", true, -4.7386, -10.3712, 20.0)]
        [InlineData("270", true, 8.125, -8.0, 90.0)]
        public void WordsOfARotatedDimensionReadFromTheLeftOrFromBelow(
            string turn,
            bool placed,
            double x,
            double y,
            double reading
        )
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", new GeoPoint2(0, 0), new GeoPoint2(40, 0), new GeoPoint2(20, 10));
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();

            if (placed)
            {
                Run(session, "DIMTEDIT", new[] { dimension.Handle }, new GeoPoint2(8, 10));
            }

            Run(session, "ROTATE", new[] { dimension.Handle }, Enter, new GeoPoint2(0, 0), turn);

            DxfMText words = dimension.DimBlock.OfType<DxfMText>().Single(t => !t.IsErased);
            Assert.Equal(x, words.Location.X, 3);
            Assert.Equal(y, words.Location.Y, 3);
            double turned = words.Rotation * 180.0 / System.Math.PI;
            Assert.Equal(0.0, System.Math.IEEERemainder(turned - reading, 360.0), 3);

            Run(session, "U");
            Run(session, "REDO");
            words = dimension.DimBlock.OfType<DxfMText>().Single(t => !t.IsErased);
            Assert.Equal(x, words.Location.X, 3);
        }
    }
}
