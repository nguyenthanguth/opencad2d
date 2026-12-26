using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Round, angular and ordinate dimensions seen from below (normal (0, 0, -1), as AutoCAD 2021 makes them in a UCS
    /// turned 180 degrees about x) redrawn, compared with the pictures AutoCAD 2021 made in accoreconsole: it lays them out
    /// as their normal sees them. Each is made in the plan with y turned over and then turned about x, which gives the
    /// record AutoCAD writes. The records are in the world, the block in the system of the normal (x turned over).
    /// </summary>
    public class DimensionFromBelowAcadTests
    {
        private static CadCommandSession Plan()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimtad = 0;
            style.Dimtih = true;
            style.Dimtoh = true;
            StandardCurrent(document.Database);
            document.ModelSpace.Block.AppendEntity(
                new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 20.0)
            );
            document.ModelSpace.Block.AppendEntity(
                new DxfArc(new GeoPoint3(100, 0, 0), new GeoVector3(0, 0, 1), 20.0, 0.0, Math.PI / 2.0)
            );
            return Session(document);
        }

        // The last dimension made, turned over about x and drawn again.
        private static DxfDimension Below(CadCommandSession session)
        {
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
            dimension.TransformBy(GeoTransform3.RotationX(Math.PI));
            Assert.True(dimension.Normal.Z < 0.0);
            Assert.True(CadDimensionPicture.Redraw(dimension));
            return dimension;
        }

        private static void At(double x, double y, GeoPoint3 point) =>
            Assert.True(
                Math.Abs(point.X - x) < 0.002 && Math.Abs(point.Y - y) < 0.002,
                $"({x}, {y}) against ({point.X}, {point.Y})"
            );

        private static void Line(DxfDimension dimension, double x1, double y1, double x2, double y2)
        {
            var from = new GeoPoint3(x1, y1, 0);
            var to = new GeoPoint3(x2, y2, 0);
            Assert.Contains(dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                l.StartPoint.DistanceTo(from) < 0.002 && l.EndPoint.DistanceTo(to) < 0.002
                || l.StartPoint.DistanceTo(to) < 0.002 && l.EndPoint.DistanceTo(from) < 0.002
            );
        }

        [Fact]
        public void TheArcPointOfAnAngleIsTwoThirdsRoundInTheWorld()
        {
            CadCommandSession session = Plan();
            Run(session, "DIMANGULAR", Enter, "0,0", "20,0", "15,-12", "25,-10");
            At(24.247, 11.708, ((DxfPoint3AngularDimension)Below(session)).ArcPoint);
        }

        [Fact]
        public void TheArcPointOfAnArcLengthIsTwoThirdsRoundInTheWorld()
        {
            CadCommandSession session = Plan();
            // The arc from 0 to 90 degrees turned over is the arc drawn from 270 to 360, its dimension here the same.
            session.Document.ModelSpace.Block.AppendEntity(
                new DxfArc(new GeoPoint3(200, 0, 0), new GeoVector3(0, 0, 1), 20.0, 1.5 * Math.PI, 2.0 * Math.PI)
            );
            Run(session, "DIMARC", "214.142136,-14.142136", "222,-22");
            At(215.556, 26.944, ((DxfArcDimension)Below(session)).ArcPoint);
        }

        [Fact]
        public void TheLeaderOfARadiusLandsOnTheSideItsNormalSees()
        {
            CadCommandSession session = Plan();
            Run(session, "DIMRADIUS", "17.320508,-10", "30,-17");
            DxfDimension radius = Below(session);
            Line(radius, -32.5, 17.0, -30.0, 17.0);
            Line(radius, -30.0, 17.0, -19.575, 11.093);
        }

        [Fact]
        public void AnOrdinateInATurnedUcsKeepsItsGroupFiftyOneAndLeansAsItsNormalSees()
        {
            CadCommandSession session = Plan();
            Run(session, "UCS", "Z", "30");
            Run(session, "DIMORDINATE", "0,0", "X", "2.660254,-15.392305");
            DxfDimension ordinate = Below(session);
            Assert.Equal(150.0 * Math.PI / 180.0, ordinate.HorizontalRotation, 5);
            Line(ordinate, -2.696, 4.67, -0.312, 0.541);
            Line(ordinate, -7.5, 7.67, -2.696, 4.67);
        }
    }
}
