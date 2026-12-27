using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GCTANGENT moves the second object as it is until it touches, ellipses too, and GCEQUAL keeps the start of a polyline
    /// segment picked second, as AutoCAD 2021 does (accoreconsole, 2026-12-27).
    /// </summary>
    public sealed class ConstraintTouchTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // A slanted line above the object at the origin, picked second: it keeps its direction and goes along its normal
        // until its distance from the origin is the reach of the object that way.
        private static void AssertSlidTo(DxfLine line, double reach)
        {
            double length = Math.Sqrt(120.0 * 120.0 + 10.0 * 10.0);
            double nx = 10.0 / length;
            double ny = 120.0 / length;
            double step = reach - (nx * -60.0 + ny * 40.0);

            Assert.Equal(-60.0 + step * nx, line.StartPoint.X, 6);
            Assert.Equal(40.0 + step * ny, line.StartPoint.Y, 6);
            Assert.Equal(60.0 + step * nx, line.EndPoint.X, 6);
            Assert.Equal(30.0 + step * ny, line.EndPoint.Y, 6);
        }

        private static DxfLine Slanted(CadDocument document)
        {
            var line = new DxfLine(new GeoPoint3(-60, 40, 0), new GeoPoint3(60, 30, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        [Fact]
        public void ALineSlidesAlongItsNormalToTouchAnEllipse()
        {
            CadDocument document = Blank();
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(50, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            document.Database.ModelSpace.AppendEntity(ellipse);
            string handle = Slanted(document).Handle;

            Run(Session(document), "GCTANGENT", P(0, -25), P(0, 35));

            double length = Math.Sqrt(120.0 * 120.0 + 10.0 * 10.0);
            double reach = Math.Sqrt(Math.Pow(50.0 * 10.0 / length, 2) + Math.Pow(25.0 * 120.0 / length, 2));
            AssertSlidTo((DxfLine)document.FindEntity(handle), reach);
            Assert.Equal(new GeoPoint3(0, 0, 0), All<DxfEllipse>(document.ModelSpace).Single().Center);
        }

        [Fact]
        public void ASlantedLineSlidesToTouchACircleWithoutTurning()
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(new DxfCircle { Radius = 20 });
            string handle = Slanted(document).Handle;

            Run(Session(document), "GCTANGENT", P(0, -20), P(0, 35));

            AssertSlidTo((DxfLine)document.FindEntity(handle), 20.0);
        }

        [Fact]
        public void APolylineSegmentMadeEqualKeepsItsStart()
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(70, 90, 0)));
            var polyline = new DxfPolyline(2);
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(100, 30), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(polyline);
            string handle = polyline.Handle;

            Run(Session(document), "GCEQUAL", P(35, 70), P(50, 15));

            var made = (DxfPolyline)document.FindEntity(handle);
            Assert.Equal(0.0, made.GetPoint2dAt(0).X, 6);
            Assert.Equal(0.0, made.GetPoint2dAt(0).Y, 6);
            Assert.Equal(77.22, made.GetPoint2dAt(1).X, 2);
            Assert.Equal(23.17, made.GetPoint2dAt(1).Y, 2);
        }
    }
}
