using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Z of a point a point filter or M2P gives (fix3-fb3a, CMD-07): a number typed at "(need Z):" is the Z of the point,
    /// and a Z taken from a point is its own, as AutoCAD 2021 gives (100, 200, 50) for .XY of (100, 200) with 50 at "(need Z):"
    /// and (50, 0, 20) for M2P between (0, 0, 10) and (100, 0, 30). It used to be left out, so each of them lay at the
    /// elevation (0). Millimetres.
    /// </summary>
    public sealed class PointFilterZTests
    {
        private static CadCommandSession Started(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static DxfLine LastLine(CadDocument document) => All<DxfLine>(document.ModelSpace).Last();

        [Fact]
        public void XyThenANumberAtNeedZ_IsThePointWithThatZ()
        {
            CadDocument document = Blank();
            CadCommandSession session = Started(document);

            Run(session, "LINE", ".XY", P(100, 200), "50", "0,0,0", Enter);

            Near(new GeoPoint3(100, 200, 50), LastLine(document).StartPoint);
            Near(new GeoPoint3(0, 0, 0), LastLine(document).EndPoint);
        }

        [Fact]
        public void ZThenAPointAtNeedXy_TakesTheZOfTheFirstPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Started(document);

            Run(session, "LINE", ".Z", "5,5,30", "40,60", "0,0,0", Enter);

            Near(new GeoPoint3(40, 60, 30), LastLine(document).StartPoint);
        }

        [Fact]
        public void XThenAPointAtNeedYz_TakesYAndZFromItsSecondAndThirdCoordinates()
        {
            CadDocument document = Blank();
            CadCommandSession session = Started(document);

            Run(session, "LINE", ".X", P(7, 999), "3,4,9", "0,0,0", Enter);

            Near(new GeoPoint3(7, 4, 9), LastLine(document).StartPoint);
        }

        [Fact]
        public void ANumberAtNeedZ_IsTheZWhateverTheElevationIs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Started(document);
            document.Database.Elevation = 12.0;

            Run(session, "LINE", ".XY", P(100, 200), "50", "0,0,0", Enter);

            Near(new GeoPoint3(100, 200, 50), LastLine(document).StartPoint);
        }

        [Fact]
        public void M2PBetweenTwoPointsAtDifferentHeights_IsHalfwayInZToo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Started(document);

            Run(session, "LINE", "M2P", "0,0,10", "100,0,30", "10,10,10", Enter);

            Near(new GeoPoint3(50, 0, 20), LastLine(document).StartPoint);
            Near(new GeoPoint3(10, 10, 10), LastLine(document).EndPoint);
        }

        [Fact]
        public void M2PBetweenTwoFlatPoints_StaysAtTheElevation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Started(document);
            document.Database.Elevation = 4.0;

            Run(session, "LINE", "M2P", P(0, 0), P(100, 40), "10,10", Enter);

            Near(new GeoPoint3(50, 20, 4), LastLine(document).StartPoint);
        }
    }
}
