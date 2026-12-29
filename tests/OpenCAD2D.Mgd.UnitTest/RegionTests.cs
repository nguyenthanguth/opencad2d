using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Regions as AutoCAD 2021 answers: the numbers were measured in accoreconsole by a probe of the same calls.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class RegionTests : Drawings
    {
        private static Polyline Box(double x, double y, double w, double h)
        {
            var box = new Polyline();
            double[] xy = { x, y, x + w, y, x + w, y + h, x, y + h };

            for (int i = 0; i < 4; i++)
            {
                box.AddVertexAt(i, new Point2d(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            box.Closed = true;
            return box;
        }

        private static DBObjectCollection Set(params DBObject[] items)
        {
            var set = new DBObjectCollection();

            foreach (DBObject item in items)
            {
                set.Add(item);
            }

            return set;
        }

        private static Region Made(params DBObject[] curves) => (Region)Region.CreateFromCurves(Set(curves))[0];

        private static double[] Areas(DBObjectCollection regions) =>
            regions.Cast<Region>().Select(r => Math.Round(r.Area, 6)).ToArray();

        [Fact]
        public void ARegionOfNothing_HasNoAreaAndIsNull()
        {
            var region = new Region();

            Assert.True(region.IsNull);
            Assert.Equal(0.0, region.Area);
            Assert.Equal(0.0, region.Perimeter);
            Assert.Equal(Vector3d.ZAxis, region.Normal);
            Assert.Equal(0, region.NumChanges);
            Assert.Equal(string.Empty, region.Layer);
        }

        [Fact]
        public void TheLoopsOfCurves_AreARegionEach_TheLastFirst()
        {
            DBObjectCollection nested = Region.CreateFromCurves(
                Set(Box(0, 0, 100, 100), Box(10, 10, 20, 20), new Circle(new Point3d(60, 60, 0), Vector3d.ZAxis, 10))
            );
            DBObjectCollection triangle = Region.CreateFromCurves(
                Set(
                    new Line(new Point3d(0, 0, 0), new Point3d(10, 0, 0)),
                    new Line(new Point3d(10, 0, 0), new Point3d(10, 10, 0)),
                    new Line(new Point3d(0, 0, 0), new Point3d(10, 10, 0))
                )
            );

            Assert.Equal(new[] { 314.159265, 400.0, 10000.0 }, Areas(nested));
            Assert.Equal(new[] { 50.0 }, Areas(triangle));
            Assert.Equal(34.142136, ((Region)triangle[0]).Perimeter, 6);
        }

        [Fact]
        public void CurvesThatCloseNothing_AreInvalidInput()
        {
            var open = new Polyline();
            open.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
            open.AddVertexAt(1, new Point2d(10, 0), 0, 0, 0);
            open.AddVertexAt(2, new Point2d(10, 10), 0, 0, 0);

            foreach (DBObjectCollection set in new[] { Set(), Set(open), Set(new DBPoint(new Point3d(0, 0, 0))) })
            {
                var refused = Assert.Throws<Exception>(() => Region.CreateFromCurves(set));
                Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            }
        }

        [Theory]
        [InlineData(BooleanOperationType.BoolUnite, 175, 60)]
        [InlineData(BooleanOperationType.BoolSubtract, 75, 40)]
        [InlineData(BooleanOperationType.BoolIntersect, 25, 20)]
        public void ABoolean_GivesTheAnswerToTheFirstAndLeavesTheOtherNull(
            BooleanOperationType operation,
            double area,
            double perimeter
        )
        {
            Region first = Made(Box(0, 0, 10, 10));
            Region other = Made(Box(5, 5, 10, 10));

            first.BooleanOperation(operation, other);

            Assert.Equal(area, first.Area, 9);
            Assert.Equal(perimeter, first.Perimeter, 9);
            Assert.Equal(2, first.NumChanges);
            Assert.True(other.IsNull);
            Assert.Equal(0.0, other.Area);
        }

        [Fact]
        public void RegionsApart_UniteIntoOneOfTwoFaces_AndShareNothing()
        {
            Region united = Made(Box(0, 0, 10, 10));
            united.BooleanOperation(BooleanOperationType.BoolUnite, Made(Box(50, 0, 10, 10)));
            var pieces = new DBObjectCollection();
            united.Explode(pieces);
            Region shared = Made(Box(0, 0, 10, 10));
            shared.BooleanOperation(BooleanOperationType.BoolIntersect, Made(Box(50, 0, 10, 10)));

            Assert.Equal(200.0, united.Area, 9);
            Assert.Equal(new[] { 100.0, 100.0 }, Areas(pieces));
            Assert.True(shared.IsNull);
            Assert.Equal(ErrorStatus.NotApplicable, Assert.Throws<Exception>(() => shared.Explode(pieces)).ErrorStatus);
        }

        [Fact]
        public void ARegionOfNothing_TakesTheShapeItIsUnitedWith()
        {
            var empty = new Region();
            Region square = Made(Box(0, 0, 10, 10));

            empty.BooleanOperation(BooleanOperationType.BoolUnite, square);

            Assert.False(empty.IsNull);
            Assert.Equal(100.0, empty.Area, 9);
            Assert.True(square.IsNull);
        }

        [Fact]
        public void RegionsOfTwoPlanes_OrOneWithItself_AreRefusedAndKept()
        {
            Region low = Made(Box(0, 0, 10, 10));
            Polyline raised = Box(5, 5, 10, 10);
            raised.Elevation = 3;
            Region high = Made(raised);

            var planes = Assert.Throws<Exception>(() => low.BooleanOperation(BooleanOperationType.BoolUnite, high));
            var itself = Assert.Throws<Exception>(() => low.BooleanOperation(BooleanOperationType.BoolUnite, low));

            Assert.Equal(ErrorStatus.NonCoplanarGeometry, planes.ErrorStatus);
            Assert.Equal(ErrorStatus.GeneralModelingFailure, itself.ErrorStatus);
            Assert.Equal(100.0, low.Area, 9);
            Assert.Equal(100.0, high.Area, 9);
        }

        [Fact]
        public void ABooleanInADrawing_ErasesTheOtherAndUTakesItBack()
        {
            ObjectId first = Append(Db, Made(Box(100, 0, 10, 10)));
            ObjectId second = Append(Db, Made(Box(105, 0, 10, 10)));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var a = (Region)tr.GetObject(first, OpenMode.ForWrite);
                var b = (Region)tr.GetObject(second, OpenMode.ForWrite);
                a.BooleanOperation(BooleanOperationType.BoolUnite, b);
                Assert.True(b.IsNull);
                tr.Commit();
            }

            Assert.Equal(150.0, Read<Region>(Db, first, r => r).Area, 9);
            Assert.True(second.IsErased);

            Assert.True(Document.Undo());
            Assert.False(second.IsErased);
            Assert.Equal(100.0, Read<Region>(Db, first, r => r).Area, 9);
            Assert.Equal(100.0, Read<Region>(Db, second, r => r).Area, 9);
            Assert.False(Read<Region>(Db, second, r => r).IsNull);
        }

        [Fact]
        public void TheOtherOpenForReadOnly_IsRefused()
        {
            ObjectId first = Append(Db, Made(Box(0, 0, 10, 10)));
            ObjectId second = Append(Db, Made(Box(5, 5, 10, 10)));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var a = (Region)tr.GetObject(first, OpenMode.ForWrite);
            var b = (Region)tr.GetObject(second, OpenMode.ForRead);

            var refused = Assert.Throws<Exception>(() => a.BooleanOperation(BooleanOperationType.BoolUnite, b));

            Assert.Equal(ErrorStatus.NotOpenForWrite, refused.ErrorStatus);
            Assert.Equal(100.0, a.Area, 9);
        }

        private static RegionAreaProperties Mass(Region region, Point3d origin, Vector3d x, Vector3d y) =>
            region.AreaProperties(ref origin, ref x, ref y);

        [Fact]
        public void TheAreaProperties_AreThoseOfTheFrameGiven()
        {
            Region square = Made(Box(10, 20, 30, 40));

            RegionAreaProperties world = Mass(square, Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis);
            RegionAreaProperties turned = Mass(square, new Point3d(10, 20, 0), Vector3d.YAxis, -Vector3d.XAxis);
            RegionAreaProperties left = Mass(square, Point3d.Origin, Vector3d.XAxis, -Vector3d.YAxis);

            Assert.Equal((1200.0, 140.0), (Math.Round(world.Area, 6), Math.Round(world.Perimeter, 6)));
            Assert.Equal("25 40 / 2080000 840000 / -1200000 / 160000 90000", Told(world));
            Assert.Equal("20 -15 / 360000 640000 / 360000 / 90000 160000", Told(turned));
            Assert.Equal("25 -40 / 2080000 840000 / 1200000 / 160000 90000", Told(left));
            Assert.Equal(41.63332, world.RadiiOfGyration.X, 5);
            Assert.Equal(10.0, world.Extents.MinPoint.X, 9);
            Assert.Equal(60.0, world.Extents.MaxPoint.Y, 9);
        }

        private static string Told(RegionAreaProperties p)
        {
            static double R(double v) => Math.Round(v, 3) + 0.0;
            return FormattableString.Invariant(
                $"{R(p.Centroid.X)} {R(p.Centroid.Y)} / {R(p.MomentsOfInertia.X)} {R(p.MomentsOfInertia.Y)} / {R(p.ProductOfInertia)} / {R(p.PrincipalMoments.X)} {R(p.PrincipalMoments.Y)}"
            );
        }

        [Fact]
        public void TheAreaPropertiesOfATriangle_HaveItsPrincipalAxes()
        {
            var triangle = new Polyline();
            triangle.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
            triangle.AddVertexAt(1, new Point2d(30, 0), 0, 0, 0);
            triangle.AddVertexAt(2, new Point2d(0, 20), 0, 0, 0);
            triangle.Closed = true;

            RegionAreaProperties p = Mass(Made(triangle), Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis);

            Assert.Equal(-15000.0, p.ProductOfInertia, 6);
            Assert.Equal(4324.791937, p.PrincipalMoments.X, 5);
            Assert.Equal(17341.87473, p.PrincipalMoments.Y, 4);
            Assert.Equal(0.905589, p[0].X, 6);
            Assert.Equal(-0.424155, p[0].Y, 6);
            Assert.Equal(0.424155, p[1].X, 6);
        }

        [Fact]
        public void AFrameThatIsNotOfThePlane_IsInvalidInput()
        {
            Region square = Made(Box(10, 20, 30, 40));
            (Point3d, Vector3d, Vector3d)[] frames =
            {
                (Point3d.Origin, new Vector3d(1, 1, 0), new Vector3d(-1, 1, 0)),
                (new Point3d(0, 0, 5), Vector3d.XAxis, Vector3d.YAxis),
                (Point3d.Origin, Vector3d.XAxis, Vector3d.ZAxis),
            };

            foreach ((Point3d origin, Vector3d x, Vector3d y) in frames)
            {
                var refused = Assert.Throws<Exception>(() => Mass(square, origin, x, y));
                Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            }
        }

        [Fact]
        public void ARegionIsMovedMirroredAndCopied()
        {
            Region region = Made(Box(1, 2, 10, 5));

            region.TransformBy(Matrix3d.Rotation(Math.PI / 2, Vector3d.ZAxis, Point3d.Origin));
            region.TransformBy(Matrix3d.Mirroring(new Line3d(Point3d.Origin, new Point3d(0, 1, 0))));
            Vector3d mirrored = region.Normal;
            region.TransformBy(Matrix3d.Mirroring(new Plane(Point3d.Origin, Vector3d.ZAxis)));
            region.TransformBy(Matrix3d.Scaling(2, Point3d.Origin));
            var copy = (Region)region.GetTransformedCopy(Matrix3d.Displacement(new Vector3d(5, 0, 0)));
            var clone = (Region)region.Clone();

            Assert.Equal(-1.0, mirrored.Z, 9);
            Assert.Equal(200.0, region.Area, 9);
            Assert.Equal(5, region.NumChanges);
            Assert.Equal(4.0, region.GeometricExtents.MinPoint.X, 6);
            Assert.Equal(22.0, region.GeometricExtents.MaxPoint.Y, 6);
            Assert.Equal(19.0, copy.GeometricExtents.MaxPoint.X, 6);
            Assert.Equal(200.0, clone.Area, 9);
            Assert.True(((Region)new Region().Clone()).IsNull);
        }

        [Fact]
        public void ARegionIsSavedAndReadBack()
        {
            Region holed = Made(Box(0, 0, 100, 100));
            holed.BooleanOperation(BooleanOperationType.BoolSubtract, Made(Box(10, 10, 20, 20)));
            Append(Db, holed);

            foreach (string version in new[] { "AC1015", "AC1024", "AC1032" })
            {
                var stream = new MemoryStream();
                Document.Database.Save(stream, version);
                stream.Position = 0;
                DxfDatabase read = DxfDatabase.Open(stream);
                var region = Assert.IsType<DxfUnknownEntity>(Assert.Single(read.ModelSpace));

                Assert.Equal(9600.0, region.GetRegionShape().Area, 6);
                Assert.Equal(480.0, region.GetRegionShape().Perimeter, 6);
            }
        }
    }
}
