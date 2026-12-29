using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Polygons of loops as AutoCAD 2021 answers: the numbers were measured in accoreconsole, its MPolygon module loaded,
    /// by a probe of the same calls.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class MPolygonTests : Drawings
    {
        private static Polyline Box(double x, double y, double side, bool closed = true)
        {
            var box = new Polyline();
            double[] xy = { x, y, x + side, y, x + side, y + side, x, y + side };

            for (int i = 0; i < 4; i++)
            {
                box.AddVertexAt(i, new Point2d(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            box.Closed = closed;
            return box;
        }

        private static int[] Ints(OpenCAD2D.Geometry.IntegerCollection values) => values.Cast<int>().ToArray();

        private static MPolygon Five()
        {
            var polygon = new MPolygon();
            polygon.AppendLoopFromBoundary(Box(0, 0, 100), true, 0.001);
            polygon.AppendLoopFromBoundary(Box(10, 10, 20), true, 0.001);
            polygon.AppendLoopFromBoundary(Box(15, 15, 5), true, 0.001);
            polygon.AppendLoopFromBoundary(new Circle(new Point3d(70, 70, 0), Vector3d.ZAxis, 10), true, 0.001);
            polygon.AppendLoopFromBoundary(Box(90, 90, 20), false, 0.001);
            return polygon;
        }

        [Fact]
        public void EveryLoopIsCountedOut_UntilTheTreeIsBalanced()
        {
            MPolygon polygon = Five();

            Assert.Equal(5, polygon.NumMPolygonLoops);
            Assert.Equal(11139.159265, polygon.Area, 6);
            Assert.Equal(642.831853, polygon.Perimeter, 6);
            Assert.Equal(new[] { -1, 0, 1, 0, 0 }, Enumerable.Range(0, 5).Select(polygon.GetParentLoop).ToArray());
            Assert.True(polygon.IsBalanced);

            polygon.BalanceTree();

            Assert.Equal(8910.840735, polygon.Area, 6);
            Assert.Equal(LoopDirection.Interior, polygon.GetLoopDirection(1));
            Assert.Equal(LoopDirection.Exterior, polygon.GetLoopDirection(2));
            Assert.Equal(new Vector2d(55, 55), polygon.OffsetVector);
            Assert.False(polygon.IsBalanced);
            Assert.Equal(new[] { 1, 2, 3, 4 }, Ints(polygon.GetChildLoops(0)));
            Assert.Equal(new[] { 2 }, Ints(polygon.GetChildLoops(1)));
            Assert.Equal(-2, polygon.GetParentLoop(9));
        }

        [Fact]
        public void APointIsInTheInnermostLoopThatHoldsIt()
        {
            MPolygon polygon = Five();
            int[] At(double x, double y, double tolerance = 0.001) =>
                Ints(polygon.IsPointInsideMPolygon(new Point3d(x, y, 7), tolerance));

            Assert.Equal(new[] { 0 }, At(5, 5));
            Assert.Equal(new[] { 1 }, At(12, 12));
            Assert.Equal(new[] { 2 }, At(17, 17));
            Assert.Equal(new[] { 0 }, At(0, 50));
            Assert.Empty(At(500, 17));
            Assert.Equal(new[] { 0 }, At(-0.1, 50, 0.5));
            Assert.Empty(At(-0.1, 50));
            Assert.True(polygon.IsPointOnLoopBoundary(new Point3d(0, 50, 0), 0, 0.001));
            Assert.False(polygon.IsPointOnLoopBoundary(new Point3d(0, 50, 0), 1, 0.001));
            Assert.Equal(1, polygon.GetClosestLoopTo(new Point3d(31, 12, 0)));
            Assert.True(polygon.IncludesTouchingLoops(0.001));
        }

        [Fact]
        public void LoopsThatCross_AreRefusedWhereAsked()
        {
            var polygon = new MPolygon();
            polygon.AppendLoopFromBoundary(Box(0, 0, 100), true, 0.001);
            var bow = new Polyline();

            foreach ((double x, double y) in new[] { (200.0, 0.0), (210.0, 10.0), (210.0, 0.0), (200.0, 10.0) })
            {
                bow.AddVertexAt(bow.NumberOfVertices, new Point2d(x, y), 0, 0, 0);
            }

            bow.Closed = true;

            var crossing = Assert.Throws<Exception>(() => polygon.AppendLoopFromBoundary(Box(90, 90, 20), true, 0.001));
            var itself = Assert.Throws<Exception>(() => polygon.AppendLoopFromBoundary(bow, false, 0.001));
            var open = Assert.Throws<Exception>(() =>
                polygon.AppendLoopFromBoundary(Box(200, 0, 10, false), true, 0.001)
            );

            Assert.Equal(ErrorStatus.AmbiguousInput, crossing.ErrorStatus);
            Assert.Equal(ErrorStatus.AmbiguousInput, itself.ErrorStatus);
            Assert.Equal(ErrorStatus.InvalidInput, open.ErrorStatus);
            Assert.Equal(1, polygon.NumMPolygonLoops);
        }

        [Fact]
        public void TheLoopsOfBoundaries_AreDirectedByTheirNesting()
        {
            ObjectId outer = Append(Db, Box(300, 0, 10));
            ObjectId inner = Append(Db, Box(302, 2, 4));
            var polygon = new MPolygon();

            polygon.CreateLoopsFromBoundaries(new ObjectIdCollection(new[] { outer, inner }), false, 0.001);

            Assert.Equal(84.0, polygon.Area, 9);
            Assert.Equal(LoopDirection.Interior, polygon.GetLoopDirection(1));
            MPolygonLoop loop = polygon.GetMPolygonLoopAt(0);
            Assert.Equal(5, loop.Count);
            Assert.Equal(loop[0].Vertex, loop[4].Vertex);
        }

        [Fact]
        public void ALoopIsAskedWhereItCrossesItself()
        {
            var bow = new MPolygonLoop();

            foreach ((double x, double y) in new[] { (0.0, 0.0), (10.0, 10.0), (10.0, 0.0), (0.0, 10.0), (0.0, 0.0) })
            {
                bow.Add(new BulgeVertex(new Point2d(x, y), 0));
            }

            Assert.True(bow.LoopCrossesItself(bow, 0.001));
            MPolygonCrossing crossing = bow.LoopCrossesItself(bow, 0.001, true)[0];
            Assert.Equal(5.0, crossing.CrossingPoint.X, 9);
            Assert.Equal(-1, crossing.LoopIndex);

            var polygon = new MPolygon();
            polygon.AppendLoopFromBoundary(Box(0, 0, 100), false, 0.001);
            Assert.False(polygon.LoopCrossesMPolygon(bow, 0.001) && polygon.NumMPolygonLoops == 0);
        }

        [Fact]
        public void ACircleIsALoopOfTwoHalves_AndThePolygonIsMovedCopiedAndExploded()
        {
            var polygon = new MPolygon();
            polygon.AppendLoopFromBoundary(new Circle(new Point3d(70, 70, 0), Vector3d.ZAxis, 10), false, 0.001);
            MPolygonLoop loop = polygon.GetMPolygonLoopAt(0);

            polygon.TransformBy(Matrix3d.Scaling(2, Point3d.Origin));
            var copy = (MPolygon)polygon.GetTransformedCopy(Matrix3d.Displacement(new Vector3d(100, 0, 0)));
            var pieces = new DBObjectCollection();
            polygon.Explode(pieces);

            Assert.Equal(new[] { 80.0, 60.0, 80.0 }, Enumerable.Range(0, 3).Select(i => loop[i].Vertex.X).ToArray());
            Assert.Equal(400 * Math.PI, polygon.Area, 6);
            Assert.Equal(400 * Math.PI, copy.Area, 6);
            Assert.Equal(260.0, copy.GeometricExtents.MaxPoint.X, 6);
            Assert.IsType<Polyline>(Assert.Single(pieces.Cast<DBObject>()));
        }

        [Fact]
        public void APatternIsSet_AndThePolygonIsNotPutInADrawing()
        {
            MPolygon polygon = Five();

            Assert.Equal(string.Empty, polygon.PatternName);
            polygon.SetPattern(HatchPatternType.PreDefined, "ANSI31");
            var refused = Assert.Throws<Exception>(() => Append(Db, polygon));

            Assert.Equal("ANSI31", polygon.PatternName);
            Assert.Equal(1, polygon.NumPatternDefinitions);
            Assert.Equal(ErrorStatus.NotImplementedYet, refused.ErrorStatus);
            Assert.Equal("AcDbMPolygon", polygon.GetRXClass().Name);
        }

        [Fact]
        public void LoopsAreTakenOutByTheirPlace()
        {
            MPolygon polygon = Five();

            polygon.RemoveMPolygonLoopAt(1);

            Assert.Equal(4, polygon.NumMPolygonLoops);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => polygon.RemoveMPolygonLoopAt(9)).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => polygon.GetLoopDirection(9)).ErrorStatus
            );
        }
    }
}
