using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>DBPoint, Ray and Solid, made from Tables/Wrappers.tsv, as AutoCAD 2021 answers for them.</summary>
    public sealed class WrapperTests
    {
        private static Solid Triangle() => new(new Point3d(0, 0, 0), new Point3d(10, 0, 0), new Point3d(0, 10, 0));

        [Fact]
        public void APointsNormal_IsReadBackAtLengthOne_AndOneTooShortIsRefused()
        {
            var point = new DBPoint(new Point3d(1, 2, 3)) { Normal = new Vector3d(0, 0, 5) };
            Exception shortOne = Assert.Throws<Exception>(() => point.Normal = new Vector3d(9e-6, 0, 0));

            Assert.Equal(new Vector3d(0, 0, 1), point.Normal);
            Assert.Equal(ErrorStatus.DegenerateGeometry, shortOne.ErrorStatus);
            point.Normal = new Vector3d(1e-5, 0, 0);
            Assert.Equal(new Vector3d(1, 0, 0), point.Normal);
            Assert.Equal(new Point3d(1, 2, 3), point.Position);
        }

        [Fact]
        public void ANewRay_RunsUpTheZAxis()
        {
            var ray = new Ray();

            Assert.Equal(new Vector3d(0, 0, 1), ray.UnitDir);
            Assert.Equal(new Point3d(0, 0, 1), ray.SecondPoint);
        }

        [Fact]
        public void ARaysSecondPoint_TurnsIt_AndTheBasePointIsRefused()
        {
            var ray = new Ray { BasePoint = new Point3d(1, 1, 0) };
            ray.SecondPoint = new Point3d(1, 11, 0);

            Assert.Equal(new Point3d(1, 2, 0), ray.SecondPoint);
            Assert.Throws<ArgumentException>(() => ray.SecondPoint = ray.BasePoint);
        }

        [Fact]
        public void ASolidsCorners_TakeTheElevationOfTheOneSetLast()
        {
            var solid = new Solid(
                new Point3d(0, 0, 0),
                new Point3d(10, 0, 0),
                new Point3d(0, 10, 5),
                new Point3d(10, 10, 2)
            );
            Assert.Equal(new Point3d(0, 10, 2), solid.GetPointAt(2));

            solid.SetPointAt(1, new Point3d(10, 0, 7));

            Assert.Equal(new Point3d(0, 0, 7), solid.GetPointAt(0));
            Assert.Equal(new Point3d(0, 10, 7), solid.GetPointAt(2));
            Assert.Equal(new Point3d(10, 10, 7), solid.GetPointAt(3));
        }

        [Fact]
        public void ATriangle_HasItsThirdCornerTwice_AndSettingTheThirdLeavesTheFourth()
        {
            Solid solid = Triangle();
            solid.SetPointAt(2, new Point3d(0, 20, 0));

            Assert.Equal(new Point3d(0, 20, 0), solid.GetPointAt(2));
            Assert.Equal(new Point3d(0, 10, 0), solid.GetPointAt(3));
        }

        [Theory]
        [InlineData((short)-1)]
        [InlineData((short)4)]
        public void ACornerOutsideZeroToThree_IsAnInvalidIndex(short index)
        {
            Solid solid = Triangle();

            Assert.Equal(ErrorStatus.InvalidIndex, Assert.Throws<Exception>(() => solid.GetPointAt(index)).ErrorStatus);
            Assert.Equal(
                ErrorStatus.InvalidIndex,
                Assert.Throws<Exception>(() => solid.SetPointAt(index, Point3d.Origin)).ErrorStatus
            );
        }

        [Fact]
        public void AppendedObjects_AreFoundAgainAsTheirClasses()
        {
            using var drawing = new Database(true, true);
            ObjectId point;
            ObjectId ray;
            ObjectId solid;

            using (Transaction edit = drawing.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)edit.GetObject(drawing.BlockTableId, OpenMode.ForRead);
                var model = (BlockTableRecord)edit.GetObject(blocks[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                point = Append(model, edit, new DBPoint(new Point3d(1, 2, 0)));
                ray = Append(model, edit, new Ray());
                solid = Append(model, edit, Triangle());
                edit.Commit();
            }

            using (Transaction read = drawing.TransactionManager.StartTransaction())
            {
                Assert.IsType<DBPoint>(read.GetObject(point, OpenMode.ForRead));
                Assert.IsType<Ray>(read.GetObject(ray, OpenMode.ForRead));
                var found = Assert.IsType<Solid>(read.GetObject(solid, OpenMode.ForRead));
                Assert.Equal(
                    ErrorStatus.NotOpenForWrite,
                    Assert.Throws<Exception>(() => found.Thickness = 1).ErrorStatus
                );
                found.UpgradeOpen();
                found.Thickness = 2;
                Assert.Equal(2, found.Thickness);
            }
        }

        private static ObjectId Append(BlockTableRecord model, Transaction edit, Entity entity)
        {
            ObjectId id = model.AppendEntity(entity);
            edit.AddNewlyCreatedDBObject(entity, true);
            return id;
        }
    }
}
