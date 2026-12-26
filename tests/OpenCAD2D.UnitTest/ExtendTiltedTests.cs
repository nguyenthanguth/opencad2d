using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXTEND of an end that leaves its plane, with Project UCS: the end is carried to where its shadow meets the edge, along
    /// its own direction, as AutoCAD 2021 extends it (measured: (0, 30, 0) to (10, 30, 5) reaches (20, 30, 10) at x = 20).
    /// </summary>
    public class ExtendTiltedTests
    {
        [Theory]
        [InlineData(0.0)]
        [InlineData(8.0)]
        public void A_3D_polyline_reaches_the_edge_in_plan(double edgeHeight)
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 5) },
                false
            );
            document.Database.ModelSpace.AppendEntity(polyline);
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(20, 20, edgeHeight), new GeoPoint3(20, 40, edgeHeight))
            );

            Run(Session(document), "EXTEND", P(10, 30), Enter);

            GeoPoint3 end = All<DxfPolyline3d>(document.ModelSpace).Single().EndPoint;
            Near(new GeoPoint3(20, 30, 10), end, 1E-6);
        }

        [Fact]
        public void A_line_that_climbs_reaches_the_edge_in_plan()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(10, 30, 5));
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(20, 20, 0), new GeoPoint3(20, 40, 0)));

            Run(Session(document), "EXTEND", P(10, 30), Enter);

            Near(new GeoPoint3(20, 30, 10), line.EndPoint, 1E-6);
        }
    }
}
