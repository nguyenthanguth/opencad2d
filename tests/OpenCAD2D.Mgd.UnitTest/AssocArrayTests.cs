using System;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Associative arrays as measured in AutoCAD 2021 (m15's q/Array.cs and q/Three.cs).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AssocArrayTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private ObjectId Circle(double x, double y, double radius) =>
            Append(Db, new Circle(new Point3d(x, y, 0), Vector3d.ZAxis, radius));

        private static AssocArray Array(AssocArrayParameters parameters, Point3d basePoint, params ObjectId[] ids) =>
            AssocArray.CreateArray(new ObjectIdCollection(ids), new VertexRef(basePoint), parameters);

        // Where each item takes the origin of the source block.
        private static (double, double, double)[] Places(AssocArray array) =>
            array
                .getItems(false)
                .Select(at => Point3d.Origin.TransformBy(array.GetItemTransform(at)))
                .Select(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6), Math.Round(p.Z, 6)))
                .ToArray();

        private static Extents3d BoxOf(Transaction tr, ObjectId id) =>
            ((Entity)tr.GetObject(id, OpenMode.ForRead)).GeometricExtents;

        private static void Box(double x0, double y0, double x1, double y1, Extents3d box)
        {
            Assert.True(new Point3d(x0, y0, 0).DistanceTo(box.MinPoint) < 1e-5, box.MinPoint.ToString());
            Assert.True(new Point3d(x1, y1, 0).DistanceTo(box.MaxPoint) < 1e-5, box.MaxPoint.ToString());
        }

        [Fact]
        public void TheParametersRefuseAsAutoCadDoes_AndAreTheirDefaults()
        {
            var rectangular = new AssocArrayRectangularParameters();
            Assert.Equal((1, 1, 1), (rectangular.ColumnCount, rectangular.RowCount, rectangular.LevelCount));
            Assert.Equal(90, rectangular.AxesAngle, 9);
            Refused(ErrorStatus.MustBePositive, () => rectangular.ColumnCount = 0);
            Refused(ErrorStatus.ExcessiveItemCount, () => rectangular.ColumnCount = 100000);
            Refused(ErrorStatus.MustBeNonZero, () => rectangular.ColumnSpacing = 0);
            Refused(ErrorStatus.InvalidInput, () => rectangular.AxesAngle = 0);
            rectangular.Commit();

            var polar = new AssocArrayPolarParameters();
            Assert.Equal(15, polar.AngleBetweenItems, 9);
            polar.FillAngle = 3;
            polar.ItemCount = 3;
            Assert.Equal(1.5, polar.AngleBetweenItems, 9);
            Assert.Equal(3, polar.FillAngle, 9);
            var round = new AssocArrayPolarParameters(90, 5, 1, 4, 1, 1, 0);
            Assert.Equal(360, round.FillAngle, 9);
            Assert.Equal((1.0, 0.0), (round.Radius, round.StartAngle));
        }

        [Fact]
        public void ARectangularArrayStandsAtTheOrigin_AndKeepsItsSources()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId circle = Circle(5, 5, 2);
            AssocArray array = Array(
                new AssocArrayRectangularParameters(20, 30, 1, 3, 2, 1, 0, 90),
                new Point3d(3, 4, 0),
                circle
            );

            Assert.False(circle.IsErased);
            Assert.True(AssocArray.IsAssociativeArray(array.EntityId));
            Assert.False(AssocArray.IsAssociativeArray(circle));
            Assert.Null(AssocArray.GetAssociativeArray(circle));
            Refused(ErrorStatus.NullObjectId, () => AssocArray.IsAssociativeArray(ObjectId.Null));
            var insert = (BlockReference)tr.GetObject(array.EntityId, OpenMode.ForRead);
            Assert.Equal(Point3d.Origin, insert.Position);
            Box(0, -1, 44, 33, insert.GeometricExtents);
            Assert.Equal(
                new[] { (0d, 0d, 0d), (0, 30, 0), (20, 0, 0), (20, 30, 0), (40, 0, 0), (40, 30, 0) },
                Places(array)
            );
            Box(0, -1, 4, 3, BoxOf(tr, array.SourceEntities[0]));

            var parameters = (AssocArrayRectangularParameters)array.GetParameters();
            Assert.Equal((3, 2), (parameters.ColumnCount, parameters.RowCount));
            Assert.Equal(20, parameters.GetColumnSpacing(out string expression, out _), 9);
            Assert.Empty(expression);
            parameters.ColumnCount = 2;
            parameters.RowSpacing = 15;
            parameters.Commit();
            Assert.Equal(new[] { (0d, 0d, 0d), (0, 15, 0), (20, 0, 0), (20, 15, 0) }, Places(array));
            tr.Commit();
        }

        [Fact]
        public void ItemsAreErasedMovedReplacedAndReset()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            AssocArray array = Array(
                new AssocArrayRectangularParameters(20, 30, 1, 3, 2, 1, 0, 90),
                Point3d.Origin,
                Circle(0, 0, 2)
            );
            var one = new ItemLocator(1, 1, 0);
            array.DeleteItem(one, true);
            Assert.True(array.IsErased(one));
            Assert.Equal(6, array.getItems(false).Length);
            Assert.Equal(5, array.getItems(true).Length);
            Box(-2, -2, 42, 32, BoxOf(tr, array.EntityId));
            array.DeleteItem(one, false);
            Assert.False(array.IsErased(one));
            Refused(ErrorStatus.KeyNotFound, () => array.IsErased(new ItemLocator(99, 0, 0)));
            Refused(ErrorStatus.KeyNotFound, () => array.DeleteItem(new ItemLocator(99, 0, 0), true));

            array.TransformItemBy(new ItemLocator(0, 1, 0), Matrix3d.Displacement(new Vector3d(3, 4, 0)));
            Assert.Equal((3d, 34d, 0d), Places(array)[1]);
            var parameters = (AssocArrayRectangularParameters)array.GetParameters();
            parameters.RowSpacing = 50;
            parameters.Commit();
            Assert.Equal((3d, 54d, 0d), Places(array)[1]);
            array.ResetItems();
            Assert.Equal((0d, 50d, 0d), Places(array)[1]);

            ObjectId big = Circle(100, 100, 6);
            array.ReplaceItems(
                new[] { new ItemLocator(2, 0, 0) },
                new ObjectIdCollection { big },
                new VertexRef(new Point3d(100, 100, 0))
            );
            Box(-2, -6, 46, 52, BoxOf(tr, array.EntityId));
            tr.Commit();
        }

        [Fact]
        public void SourcesAreAddedAndTakenOut_AndExplodeLeavesTheItems()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            AssocArray array = Array(
                new AssocArrayRectangularParameters(20, 30, 1, 3, 2, 1, 0, 90),
                Point3d.Origin,
                Circle(0, 0, 2)
            );
            array.AddSourceEntity(Circle(300, 0, 1), new Point3d(300, 8, 0));
            Assert.Equal(2, array.SourceEntities.Count);
            Box(-2, -9, 42, 32, BoxOf(tr, array.EntityId));
            array.RemoveSourceEntity(array.SourceEntities[1]);
            Assert.Single(array.SourceEntities.Cast<ObjectId>());
            Box(-2, -2, 42, 32, BoxOf(tr, array.EntityId));

            ObjectIdCollection pieces = AssocArray.Explode(array.EntityId);
            Assert.Equal(6, pieces.Count);
            Assert.True(array.EntityId.IsErased);
            Box(38, 28, 42, 32, BoxOf(tr, pieces[5]));
            tr.Commit();
        }

        [Fact]
        public void APolarArrayGoesRoundTheOrigin_AndAPathArrayFollowsItsCurve()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            AssocArray polar = Array(
                new AssocArrayPolarParameters(90, 5, 1, 4, 2, 1, 0),
                new Point3d(90, 0, 0),
                Circle(100, 0, 1)
            );
            Assert.Equal(
                new[] { (1d, 0d, 0d), (6, 0, 0), (0, 1, 0), (0, 6, 0), (-1, 0, 0), (-6, 0, 0), (0, -1, 0), (0, -6, 0) },
                Places(polar)
            );
            var round = (AssocArrayPolarParameters)polar.GetParameters();
            Assert.Equal(
                (4, 90.0, 360.0, 1.0),
                (round.ItemCount, round.AngleBetweenItems, Math.Round(round.FillAngle, 9), round.Radius)
            );
            round.Radius = 50;
            round.RowCount = 1;
            round.Direction = AssocArrayPolarParameters.ArcDirection.Clockwise;
            round.Commit();
            Assert.Equal(new[] { (50d, 0d, 0d), (0, -50, 0), (-50, 0, 0), (0, 50, 0) }, Places(polar));

            var path = new Polyline();
            path.AddVertexAt(0, new Point2d(0, 200), 0, 0, 0);
            path.AddVertexAt(1, new Point2d(100, 200), 0, 0, 0);
            path.AddVertexAt(2, new Point2d(100, 300), 0, 0, 0);
            Append(Db, path);
            var along = new AssocArrayPathParameters(40, 5, 1, 4, 2, 1, 0) { Path = new EdgeRef(path) };
            AssocArray array = Array(along, new Point3d(0, 205, 0), Circle(0, 210, 1));
            Assert.Equal(
                new[]
                {
                    (0d, 200d, 0d),
                    (0, 205, 0),
                    (40, 200, 0),
                    (40, 205, 0),
                    (80, 200, 0),
                    (80, 205, 0),
                    (100, 220, 0),
                    (95, 220, 0),
                },
                Places(array)
            );
            var parameters = (AssocArrayPathParameters)array.GetParameters();
            parameters.Method = AssocArrayPathParameters.MethodType.Divide;
            parameters.ItemCount = 3;
            parameters.RowCount = 1;
            parameters.Commit();
            Assert.Equal(new[] { (0d, 200d, 0d), (100, 200, 0), (100, 300, 0) }, Places(array));
            tr.Commit();
        }

        // The header's extents take an INSERT in when they are next read: they are left out of what is compared.
        private string Drawn()
        {
            string[] lines = StateButTheSeed().Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim() is "$EXTMIN" or "$EXTMAX")
                {
                    lines[i + 2] = lines[i + 4] = lines[i + 6] = string.Empty;
                }
            }

            return string.Join("\n", lines);
        }

        [Fact]
        public void UTakesAnArrayBackAndRedoBringsIt()
        {
            ObjectId circle = Circle(0, 0, 2);
            string before = Drawn();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                AssocArray array = Array(
                    new AssocArrayRectangularParameters(20, 30, 1, 3, 2, 1, 0, 90),
                    Point3d.Origin,
                    circle
                );
                array.DeleteItem(new ItemLocator(1, 1, 0), true);
                tr.Commit();
            }

            string after = Drawn();
            Assert.True(Document.Undo());
            Assert.Equal(before, Drawn());
            Assert.True(Document.Redo());
            Assert.Equal(after, Drawn());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Array(new AssocArrayPolarParameters(90, 5, 1, 4, 1, 1, 0), Point3d.Origin, circle);
                tr.Abort();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(2, Space(tr, Db, OpenMode.ForRead).Cast<ObjectId>().Count());
            }

            Assert.Equal(after, Drawn());
        }

        [Theory]
        [InlineData(DwgVersion.AC1024)]
        [InlineData(DwgVersion.AC1032)]
        public void AnArraySavedAsDwgIsReadBackAsOne(DwgVersion version)
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                AssocArray array = Array(
                    new AssocArrayRectangularParameters(20, 30, 1, 3, 2, 1, 0, 90),
                    Point3d.Origin,
                    Circle(0, 0, 2)
                );
                array.DeleteItem(new ItemLocator(1, 1, 0), true);
                tr.Commit();
            }

            string folder = Directory.CreateTempSubdirectory("array").FullName;

            try
            {
                string path = Path.Combine(folder, "a.dwg");
                Db.SaveAs(path, version);
                using var read = new Database(false, true);
                read.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, false, null);
                using Transaction tr = read.TransactionManager.StartTransaction();
                ObjectId id = Space(tr, read, OpenMode.ForRead).Cast<ObjectId>().Last();
                AssocArray back = AssocArray.GetAssociativeArray(id);
                Assert.Equal(5, back.getItems(true).Length);
                var parameters = (AssocArrayRectangularParameters)back.GetParameters();
                parameters.ColumnCount = 4;
                parameters.Commit();
                Assert.Equal(7, back.getItems(true).Length);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
