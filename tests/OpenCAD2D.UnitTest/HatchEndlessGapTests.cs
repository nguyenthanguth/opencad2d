using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An XLINE and a RAY have no far end for HPGAPTOL to close: AutoCAD 2021 (accoreconsole) hatches nothing between two
    /// XLINEs or two RAYs 1 apart with a gap tolerance of 5, and hatches the 100 by 1 where two lines cross the XLINEs.
    /// </summary>
    public sealed class HatchEndlessGapTests
    {
        private static DxfHatch Pick(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            CadDocument document = CadDocument.From(database, "endless.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HPGAPTOL", "5");
            Run(session, "-HATCH", "P", "ANSI31", "4", "0", P(50, 0.5), Enter);
            return document.ModelSpace.Block.OfType<DxfHatch>().SingleOrDefault();
        }

        private static DxfXline Xline(double y) =>
            new DxfXline { BasePoint = new GeoPoint3(0, y, 0), UnitDir = GeoVector3.XAxis };

        private static DxfRay Ray(double y) =>
            new DxfRay { BasePoint = new GeoPoint3(0, y, 0), UnitDir = GeoVector3.XAxis };

        [Fact]
        public void TwoXlinesNearerThanTheGapBoundNothing() => Assert.Null(Pick(Xline(0), Xline(1)));

        [Fact]
        public void TwoRaysNearerThanTheGapBoundNothing() => Assert.Null(Pick(Ray(0), Ray(1)));

        [Fact]
        public void XlinesCrossedByTwoLinesBoundTheBayBetweenThem()
        {
            DxfHatch hatch = Pick(
                Xline(0),
                Xline(1),
                new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(0, 10, 0)),
                new DxfLine(new GeoPoint3(100, -10, 0), new GeoPoint3(100, 10, 0))
            );

            Assert.Equal(100.0, hatch.GeometricExtents.Max.X, 6);
            Assert.Equal(0.0, hatch.GeometricExtents.Min.X, 6);
        }
    }
}
