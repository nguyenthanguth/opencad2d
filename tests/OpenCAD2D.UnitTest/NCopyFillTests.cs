using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>NCOPY's choice between a fill and a line within the aperture.</summary>
    public partial class ExpressToolsTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NCopy_TakesALineWithinTheApertureBeforeTheFillPickedIn(bool withLine)
        {
            CadDocument document = Blank();
            var fill = new DxfSolid(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(20, 0, 0),
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(20, 20, 0)
            );
            DxfEntity[] held = withLine ? new DxfEntity[] { fill, Line(0, 10.5, 20, 10.5) } : new DxfEntity[] { fill };
            DxfBlockReference top = Add(
                document,
                new DxfBlockReference(new GeoPoint3(0, 0, 0), Block(document, "F", held))
            );
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", P(10, 10), Enter, "0,0", "100,0");

            Assert.Equal(withLine ? 1 : 0, Lines(document).Count);
            Assert.Equal(withLine ? 0 : 1, All<DxfSolid>(document.ModelSpace).Count);
        }
    }
}
