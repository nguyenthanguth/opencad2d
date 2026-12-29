using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>DBObject and Entity as measured in AutoCAD 2021 (m07's probe p1).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DBObjectTests
    {
        private static ObjectId Append(Database db, Entity entity)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            ObjectId id = space.AppendEntity(entity);
            tr.AddNewlyCreatedDBObject(entity, true);
            tr.Commit();
            return id;
        }

        private static Line Line(double y = 0) => new Line(new Point3d(0, y, 0), new Point3d(10, y, 0));

        private static void Register(Database db, string name)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForWrite);

            if (!table.Has(name))
            {
                var record = new RegAppTableRecord { Name = name };
                table.Add(record);
                tr.AddNewlyCreatedDBObject(record, true);
            }

            tr.Commit();
        }

        private static Exception Refused(Action act) => Assert.Throws<Exception>(act);

        private static void Refused(ErrorStatus status, Action act) => Assert.Equal(status, Refused(act).ErrorStatus);

        [Fact]
        public void ANewEntity_AnswersAsAutoCadsDoes()
        {
            using var line = Line();

            Assert.True(line.IsNewObject);
            Assert.False(line.IsModified);
            Assert.Equal(string.Empty, line.Layer);
            Assert.Equal(257, line.ColorIndex);
            Assert.Equal(string.Empty, line.Material);
            Assert.True(line.MaterialId.IsNull);
            Assert.Equal(10, line.GeometricExtents.MaxPoint.X);
            Assert.Equal("AcDbLine", line.GetRXClass().Name);
            Refused(ErrorStatus.NullObjectId, () => _ = line.BlockName);
            Refused(ErrorStatus.NotApplicable, () => _ = line.CompoundObjectTransform);
            Refused(ErrorStatus.NoDatabase, () => line.Erase());
        }

        [Fact]
        public void TheStateOfAnOpenObject_FollowsWhatIsWritten()
        {
            using var db = new Database();
            ObjectId id = Append(db, Line());

            using Transaction tr = db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForRead);
            Assert.False(line.IsModified);
            Assert.True(line.IsTransactionResident);
            line.UpgradeOpen();
            line.LineWeight = LineWeight.LineWeight030;
            Assert.True(line.IsModified);
            line.Erase();
            Assert.True(line.IsEraseStatusToggled);
            line.Erase(false);
            Assert.False(line.IsEraseStatusToggled);
            Assert.Equal("*Model_Space", line.BlockName, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("ByLayer", line.Material);
        }

        [Fact]
        public void AClone_IsInNoDrawing_AndKeepsItsLookWhenAppended()
        {
            using var db = new Database();
            ObjectId id = Append(db, Line());
            Line copy;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                line.ColorIndex = 3;
                line.LineWeight = LineWeight.LineWeight100;
                copy = (Line)line.Clone();
                tr.Commit();
            }

            Assert.True(copy.ObjectId.IsNull);
            db.Cecolor = OpenCAD2D.Colors.Color.FromColorIndex(OpenCAD2D.Colors.ColorMethod.ByAci, 5);
            db.Celweight = LineWeight.LineWeight035;
            Append(db, copy);
            Assert.Equal(3, copy.ColorIndex);
            Assert.Equal(LineWeight.LineWeight100, copy.LineWeight);
        }

        [Fact]
        public void CopyFromAndHandOverTo_KeepTheId()
        {
            using var db = new Database();
            ObjectId first = Append(db, Line());
            ObjectId second = Append(db, Line(5));

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(first, OpenMode.ForWrite);
                line.CopyFrom((Line)tr.GetObject(second, OpenMode.ForRead));
                Assert.Equal(first, line.ObjectId);
                Assert.Equal(5, line.EndPoint.Y);
                using var circle = new Circle(new Point3d(0, 0, 0), Vector3d.ZAxis, 2);
                Refused(ErrorStatus.InvalidInput, () => line.CopyFrom(circle));
                Refused(ErrorStatus.InvalidContext, () => line.HandOverTo(circle, true, true));
                tr.Commit();
            }

            DBObject old = first.Open(OpenMode.ForWrite);
            var made = new Circle(new Point3d(1, 1, 0), Vector3d.ZAxis, 3);
            old.HandOverTo(made, true, true);
            Assert.True(old.ObjectId.IsNull);
            Assert.Equal(first, made.ObjectId);
            made.Close();
            Assert.Equal("AcDbCircle", first.ObjectClass.Name);
        }

        [Fact]
        public void SwapIdWith_ExchangesTheIds()
        {
            using var db = new Database();
            ObjectId first = Append(db, Line(1));
            ObjectId second = Append(db, Line(2));

            using Transaction tr = db.TransactionManager.StartTransaction();
            var one = (Line)tr.GetObject(first, OpenMode.ForWrite);
            var other = (Line)tr.GetObject(second, OpenMode.ForWrite);
            one.SwapIdWith(second, false, false);
            Assert.Equal(second, one.ObjectId);
            Assert.Equal(first, other.ObjectId);
            Assert.Equal(1, one.EndPoint.Y);
            Assert.Same(one, tr.GetObject(second, OpenMode.ForRead));
        }

        [Fact]
        public void XData_IsKeptUnderARegisteredApplication()
        {
            using var db = new Database();
            ObjectId id = Append(db, Line());
            Register(db, "M07");
            Register(db, "M07B");

            using Transaction tr = db.TransactionManager.StartTransaction();
            DBObject line = tr.GetObject(id, OpenMode.ForWrite);
            Assert.Null(line.XData);
            Refused(ErrorStatus.RegisteredApplicationIdNotFound, () =>
                line.XData = new ResultBuffer(new TypedValue(1001, "NOAPP"), new TypedValue(1000, "a"))
            );
            Refused(ErrorStatus.BadDxfSequence, () => line.XData = new ResultBuffer(new TypedValue(1000, "a")));
            Refused(ErrorStatus.InvalidInput, () =>
                line.XData = new ResultBuffer(new TypedValue(1001, "M07"), new TypedValue(1003, "nolayer"))
            );

            var bytes = new byte[300];
            bytes[299] = 7;
            line.XData = new ResultBuffer(
                new TypedValue(1001, "m07"),
                new TypedValue(1000, "text"),
                new TypedValue(1004, bytes),
                new TypedValue(1010, new Point3d(1, 2, 3)),
                new TypedValue(1040, 1.5),
                new TypedValue(1070, 7),
                new TypedValue(1071, 70000)
            );
            Assert.True(line.IsModifiedXData);
            TypedValue[] read = line.GetXDataForApplication("M07").AsArray();
            Assert.Equal("M07", read[0].Value);
            Assert.Equal(
                new[] { 1001, 1000, 1004, 1004, 1004, 1010, 1040, 1070, 1071 },
                read.Select(v => (int)v.TypeCode)
            );
            Assert.Equal(46, ((byte[])read[4].Value).Length);
            Assert.Equal(new Point3d(1, 2, 3), read[5].Value);
            Assert.Null(line.GetXDataForApplication("M07B"));

            // Its name alone takes an application's data away, the others staying.
            line.XData = new ResultBuffer(new TypedValue(1001, "M07B"), new TypedValue(1000, "b"));
            line.XData = new ResultBuffer(new TypedValue(1001, "M07"));
            Assert.Equal(2, line.XData.AsArray().Length);

            line.XData = new ResultBuffer();
            Assert.Equal(2, line.XData.AsArray().Length);
            TypedValue[] long64 = Enumerable
                .Range(0, 64)
                .Select(i => new TypedValue(1000, new string('s', 250)))
                .Prepend(new TypedValue(1001, "M07"))
                .ToArray();
            Refused(ErrorStatus.ExternalDataSizeExceeded, () => line.XData = new ResultBuffer(long64));
        }

        [Fact]
        public void TheExtensionDictionary_IsMadeOnce_AndReleasedEmpty()
        {
            using var db = new Database();
            ObjectId id = Append(db, Line());

            using Transaction tr = db.TransactionManager.StartTransaction();
            DBObject line = tr.GetObject(id, OpenMode.ForWrite);
            Assert.True(line.ExtensionDictionary.IsNull);
            line.CreateExtensionDictionary();
            Assert.False(line.ExtensionDictionary.IsNull);
            Refused(ErrorStatus.AlreadyInDB, () => line.CreateExtensionDictionary());
            line.ReleaseExtensionDictionary();
            Assert.True(line.ExtensionDictionary.IsNull);
            Refused(ErrorStatus.NullObjectId, () => line.ReleaseExtensionDictionary());
        }

        [Fact]
        public void TransformBy_TakesNoUnevenScale_WhereGetTransformedCopyDoes()
        {
            var stretch = new Matrix3d(new double[] { 2, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 });
            using var circle = new Circle(new Point3d(5, 5, 0), Vector3d.ZAxis, 2);

            Refused(ErrorStatus.CannotScaleNonUniformly, () => circle.TransformBy(stretch));
            using Entity copy = circle.GetTransformedCopy(stretch);
            Assert.Equal("AcDbEllipse", copy.GetRXClass().Name);
            Assert.Equal(14, copy.GeometricExtents.MaxPoint.X, 9);
            using var point = new DBPoint(new Point3d(1, 2, 0));
            point.TransformBy(stretch);
            Assert.Equal(2, point.Position.X);
        }

        [Fact]
        public void IntersectWith_GivesPointsOnThisEntity_SeenAlongAPlane()
        {
            using var flat = Line();
            using var up = new Line(new Point3d(3, -5, 2), new Point3d(3, 5, 4));
            var points = new Point3dCollection();
            var plane = new Plane(Point3d.Origin, Vector3d.ZAxis);

            up.IntersectWith(flat, Intersect.OnBothOperands, plane, points, IntPtr.Zero, IntPtr.Zero);
            flat.IntersectWith(up, Intersect.OnBothOperands, plane, points, IntPtr.Zero, IntPtr.Zero);
            up.IntersectWith(flat, Intersect.OnBothOperands, points, IntPtr.Zero, IntPtr.Zero);

            Assert.Equal(2, points.Count);
            Assert.Equal(3, points[0].Z, 9);
            Assert.Equal(0, points[1].Z, 9);
        }

        [Fact]
        public void TheCollections_HoldWhatIsAdded()
        {
            using var db = new Database();
            var ids = new ObjectIdCollection();

            Assert.Equal(0, ids.Add(db.LayerZero));
            Assert.Equal(1, ids.Add(db.LayerZero));
            ids.Remove(db.BlockTableId);
            Assert.Equal(2, ids.Count);
            Assert.Equal(-1, ids.IndexOf(db.BlockTableId));
            Assert.Throws<NullReferenceException>(() => new ObjectIdCollection(null));
            ids.Dispose();
            Assert.True(ids.IsDisposed);
        }

        [Fact]
        public void DeepCloneObjects_CopiesAndMaps()
        {
            using var db = new Database();
            ObjectId id = Append(db, Line());

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(id, OpenMode.ForWrite);
                line.CreateExtensionDictionary();
                var dictionary = (DBDictionary)tr.GetObject(line.ExtensionDictionary, OpenMode.ForWrite);
                var record = new Xrecord { Data = new ResultBuffer(new TypedValue(1, "kept")) };
                dictionary.SetAt("A", record);
                tr.AddNewlyCreatedDBObject(record, true);
                tr.Commit();
            }

            var map = new IdMapping();
            db.DeepCloneObjects(new ObjectIdCollection(new[] { id }), db.CurrentSpaceId, map, false);
            IdPair pair = map[id];
            Assert.True(pair.IsCloned && pair.IsPrimary && pair.IsOwnerTranslated);
            Assert.NotEqual(id, pair.Value);
            Assert.Throws<InvalidOperationException>(() => map.Lookup(db.LayerZero));

            using Transaction read = db.TransactionManager.StartTransaction();
            DBObject copy = read.GetObject(pair.Value, OpenMode.ForRead);
            var copied = (DBDictionary)read.GetObject(copy.ExtensionDictionary, OpenMode.ForRead);
            var data = (Xrecord)read.GetObject(copied.GetAt("A"), OpenMode.ForRead);
            Assert.Equal("kept", data.Data.AsArray()[0].Value);
        }
    }
}
