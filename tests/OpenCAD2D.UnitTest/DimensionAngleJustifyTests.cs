using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The arc point of an angle justified to a ray, and the plane of a flat dimension mirrored by MIRROR3D, against
    /// AutoCAD 2021's (probes c8 jc and tr in accoreconsole).
    /// </summary>
    public class DimensionAngleJustifyTests
    {
        [Theory]
        [InlineData("Right", 30.0)]
        [InlineData("Left", 15.0)]
        [InlineData("Center", 15.0)]
        public void DimteditJustifyingAnAngle_PutsItsArcPointByTheRay(string side, double degrees)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(80, 0), P(56.5685, 56.5685), P(55.4328, 22.961));
            var angle = (DxfPoint3AngularDimension)Assert.Single(All<DxfDimension>(document.ModelSpace));

            Run(session, "DIMTEDIT", new[] { angle.Handle }, side);

            Assert.Equal(degrees, Math.Atan2(angle.ArcPoint.Y, angle.ArcPoint.X) * 180.0 / Math.PI, 2);
        }

        [Theory]
        [InlineData(1, 100.0, 33.33)]
        [InlineData(2, 100.0, 66.67)]
        [InlineData(2, 40.0, 26.67)]
        [InlineData(2, 179.0, 119.33)]
        public void AnAngleMadeUnderDimjust_HasItsArcPointByTheRayItsWordsAreAt(int just, double angle, double degrees)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMJUST", just.ToString(CultureInfo.InvariantCulture));
            double turn = angle * Math.PI / 180.0;

            Run(
                session,
                "DIMANGULAR",
                Enter,
                P(0, 0),
                P(40, 0),
                P(40 * Math.Cos(turn), 40 * Math.Sin(turn)),
                P(30 * Math.Cos(turn / 2), 30 * Math.Sin(turn / 2))
            );

            var made = (DxfPoint3AngularDimension)Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.Equal(degrees, Math.Atan2(made.ArcPoint.Y, made.ArcPoint.X) * 180.0 / Math.PI, 2);
        }

        [Fact]
        public void ALinearDimensionMirroredByMirror3dAcrossAnUprightPlane_KeepsTheNormalUp()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(100, 0), P(140, 10), P(120, 30));
            DxfDimension made = Assert.Single(All<DxfDimension>(document.ModelSpace));

            Run(session, "MIRROR3D", new[] { made.Handle }, Enter, "YZ", P(100, 0), "N");

            var mirrored = (DxfRotatedDimension)
                All<DxfDimension>(document.ModelSpace).Single(d => d.Handle != made.Handle);
            Assert.Equal(1.0, mirrored.Normal.Z, 9);
            Assert.Equal(60.0, mirrored.DimLinePoint.X, 6);
            Assert.Equal(30.0, mirrored.DimLinePoint.Y, 6);
            Assert.Equal(Math.PI, mirrored.Rotation, 9);
        }
    }
}
