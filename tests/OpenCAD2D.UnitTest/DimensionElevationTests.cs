using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dimensions and tables under a UCS turned in plan and at an elevation, where AutoCAD 2021 puts them (accoreconsole,
    /// 2026-12-27: UCS origin 10,20,5 turned 30 degrees).
    /// </summary>
    public sealed class DimensionElevationTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Turned() => Run(Session(Blank()), "UCS", "O", "10,20,5", "UCS", "Z", "30");

        private static DxfRotatedDimension Last(CadCommandSession session) =>
            All<DxfRotatedDimension>(session.Document.ModelSpace).Last();

        [Fact]
        public void ADimensionStandsAtTheElevationItsOriginsAtTheirOwnHeights()
        {
            CadCommandSession session = Turned();

            Run(session, "DIMLINEAR", "0,0,3", "50,0,9", "25,25,1");

            DxfRotatedDimension made = Last(session);
            Assert.Equal(8.0, made.XLine1Point.Z, 9);
            Assert.Equal(14.0, made.XLine2Point.Z, 9);
            Assert.Equal(5.0, made.DimLinePoint.Z, 9);
            Assert.Equal(5.0, made.TextPosition.Z, 9);

            // DIMCONTINUE goes on from the last origin at its height; the point given takes the elevation.
            Run(session, "DIMCONTINUE", "80,0", Enter, Enter);
            made = Last(session);
            Assert.Equal(14.0, made.XLine1Point.Z, 9);
            Assert.Equal(5.0, made.XLine2Point.Z, 9);
            AssertReopens(session.Document);
        }

        [Fact]
        public void UnderElevationPickedOriginsTakeIt()
        {
            CadCommandSession session = Run(Session(Blank()), "ELEVATION", "7");

            Run(session, "DIMLINEAR", "0,0", "50,0", "25,15");

            DxfRotatedDimension made = Last(session);
            Assert.Equal(7.0, made.XLine1Point.Z, 9);
            Assert.Equal(7.0, made.DimLinePoint.Z, 9);

            Run(session, "U");
            Assert.Empty(All<DxfRotatedDimension>(session.Document.ModelSpace));
        }

        [Fact]
        public void ATableStandsAlongTheUcs()
        {
            CadCommandSession session = Turned();

            Run(session, "-TABLE", "2", "2", "60,0");

            DxfTable table = All<DxfTable>(session.Document.ModelSpace).Single();
            Assert.Equal(Math.Cos(Math.PI / 6.0), table.Direction.X, 9);
            Assert.Equal(Math.Sin(Math.PI / 6.0), table.Direction.Y, 9);
            Assert.Equal(5.0, table.Position.Z, 9);
        }
    }
}
