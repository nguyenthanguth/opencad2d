using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The variables and members of Database as measured in AutoCAD 2021 (m07's probes p3 and p4), and the grips of
    /// entities (p4).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DatabaseVariableTests
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        [Fact]
        public void AVariableTakesWhatAutoCadKeepsOfIt()
        {
            using var db = new Database();

            db.Cshadow = 257;
            Assert.Equal(1, db.Cshadow);
            db.Dimalttz = 0;
            Refused(ErrorStatus.InvalidInput, () => db.Cshadow = -1);
            Refused(ErrorStatus.MustBe0to8, () => db.Dimdec = 9);
            Refused(ErrorStatus.MustBePositive, () => db.Ltscale = 0);
            Refused(ErrorStatus.MustBeNonNegative, () => db.Dimasz = -1);
            Refused(ErrorStatus.MustBeNonZero, () => db.Dimlfac = 0);
            Refused(ErrorStatus.OutOfRange, () => db.Lunits = 6);
            Refused(ErrorStatus.OutOfRange, () => db.Maxactvp = 65);
            Refused(ErrorStatus.InvalidInput, () => db.Pdmode = 5);
            Refused(ErrorStatus.OutOfRange, () => db.Latitude = 91);
            Refused(ErrorStatus.BadColorIndex, () =>
                db.Dimclrd = OpenCAD2D.Colors.Color.FromColorIndex(OpenCAD2D.Colors.ColorMethod.None, 257)
            );
            Refused(ErrorStatus.BadLineWeightValue, () => db.Dimlwd = LineWeight.ByDIPs);
            db.Textsize = -100;
            Assert.Equal(100, db.Textsize);
            db.EndCaps = (EndCap)99;
            Assert.Equal(EndCap.Square, db.EndCaps);
            db.Pdmode = 34;
            db.Insunits = UnitsValue.Meters;
            db.Insbase = new Point3d(1, 2, 3);
            db.Limmax = new Point2d(4, 5);
            db.Orthomode = true;
            Assert.Equal(34, db.Pdmode);
            Assert.Equal(UnitsValue.Meters, db.Insunits);
            Assert.Equal(new Point3d(1, 2, 3), db.Insbase);
            Assert.Equal(new Point2d(4, 5), db.Limmax);
            Assert.True(db.Orthomode);
        }

        [Fact]
        public void AVariableThatNamesAnObject_TakesItsId()
        {
            using var db = new Database();

            Refused(ErrorStatus.NullObjectId, () => db.Textstyle = ObjectId.Null);
            Refused(ErrorStatus.NotThatKindOfClass, () => db.Textstyle = db.LayerZero);
            Refused(ErrorStatus.NotThatKindOfClass, () => db.Celtype = db.LayerZero);
            db.Celtype = db.ByBlockLinetype;
            Assert.Equal(db.ByBlockLinetype, db.Celtype);
            db.Clayer = db.LayerZero;
            Assert.Equal(db.LayerZero, db.Clayer);
            db.Textstyle = db.Textstyle;
            Assert.False(db.Textstyle.IsNull);
            Assert.False(db.NamedObjectsDictionaryId.IsNull);
            Assert.Equal("AcDbRegAppTable", db.RegAppTableId.ObjectClass.Name);
        }

        [Fact]
        public void SummaryInfo_IsWrittenAndRead()
        {
            using var db = new Database();
            var builder = new DatabaseSummaryInfoBuilder(db.SummaryInfo)
            {
                Title = "T",
                Author = "A",
                Comments = "C",
            };
            builder.CustomPropertyTable.Add("k2", "v2");
            builder.CustomPropertyTable.Add("k1", "v1");
            db.SummaryInfo = builder.ToDatabaseSummaryInfo();

            DatabaseSummaryInfo read = db.SummaryInfo;
            Assert.Equal("T", read.Title);
            Assert.Equal("(T,,A,,C,,,((k2,v2)(k1,v1)))", read.ToString());
        }

        [Fact]
        public void Purge_LeavesInTheListWhatNothingUses()
        {
            using var db = new Database();
            ObjectId used;
            ObjectId free;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
                var first = new LayerTableRecord { Name = "P1" };
                var second = new LayerTableRecord { Name = "P2" };
                used = layers.Add(first);
                tr.AddNewlyCreatedDBObject(first, true);
                free = layers.Add(second);
                tr.AddNewlyCreatedDBObject(second, true);
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var line = new Line(new Point3d(0, 0, 0), new Point3d(1, 0, 0)) { Layer = "P1" };
                space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                tr.Commit();
            }

            var ids = new ObjectIdCollection(new[] { used, free, db.LayerZero });
            var counts = new int[3];
            db.CountHardReferences(ids, counts);
            db.Purge(ids);

            Assert.Equal(1, counts[0]);
            Assert.True(ids.Count == 1 && ids[0] == free);
            Assert.False(free.IsErased);
        }

        [Fact]
        public void UndoRecordingTurnedOn_AnAbortOfABackgroundDrawingTakesBack()
        {
            using var db = new Database();
            Assert.False(db.UndoRecording);
            ObjectId id;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var line = new Line(new Point3d(0, 0, 0), new Point3d(1, 0, 0));
                id = space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                tr.Commit();
            }

            db.DisableUndoRecording(false);
            Assert.True(db.UndoRecording);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                line.EndPoint = new Point3d(5, 0, 0);
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var other = new Line(new Point3d(0, 0, 0), new Point3d(1, 1, 0));
                space.AppendEntity(other);
                tr.AddNewlyCreatedDBObject(other, true);
                tr.Abort();
            }

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                Assert.Equal(1, ((Line)tr.GetObject(id, OpenMode.ForRead)).EndPoint.X);
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                BlockTableRecordEnumerator walk = space.GetEnumerator();
                Assert.True(walk.MoveNext());
                Assert.False(walk.MoveNext());
            }

            db.DisableUndoRecording(true);
            Assert.False(db.UndoRecording);
            Assert.Equal(1, ((Line)id.Open(OpenMode.ForRead)).EndPoint.X);
        }

        [Fact]
        public void TheFilesAreWritten_AndSaveIsRefused()
        {
            using var db = new Database();
            Refused(ErrorStatus.FileInternalErr, () => db.Save());
            Refused(ErrorStatus.InvalidInput, () => db.DxfOut("x.dxf", 17, DwgVersion.AC1032));
            string path = Path.Combine(Path.GetTempPath(), "m07-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                db.SaveAs(path, false, DwgVersion.AC1027, db.SecurityParameters);
                db.SaveAs(path, true, DwgVersion.AC1027, null);
                Assert.Equal(DwgVersion.AC1027, db.LastSavedAsVersion);
                Assert.True(File.Exists(Path.ChangeExtension(path, ".bak")));
            }
            finally
            {
                File.Delete(path);
                File.Delete(Path.ChangeExtension(path, ".bak"));
            }
        }

        // Entities of kinds that have no class of their own yet answer as every entity does.
        private static ObjectId Append(Database db, DxfEntity entity)
        {
            db.Drawing.ModelSpace.AppendEntity(entity);
            return db.IdOf(entity);
        }

        private static string Text(Point3dCollection points)
        {
            var words = new System.Text.StringBuilder();

            foreach (Point3d p in points)
            {
                words.Append(FormattableString.Invariant($"({Math.Round(p.X, 6)} {Math.Round(p.Y, 6)})"));
            }

            return words.ToString();
        }

        private static string Grips(Entity entity)
        {
            var points = new Point3dCollection();
            entity.GetGripPoints(points, new IntegerCollection(), new IntegerCollection());
            return Text(points);
        }

        private static string Moved(Entity entity, int index, bool stretch = false)
        {
            var copy = (Entity)entity.Clone();
            var by = new Vector3d(1, 2, 0);

            if (stretch)
            {
                copy.MoveStretchPointsAt(new IntegerCollection(new[] { index }), by);
                var points = new Point3dCollection();
                copy.GetStretchPoints(points);
                return Text(points);
            }

            copy.MoveGripPointsAt(new IntegerCollection(new[] { index }), by);
            return Grips(copy);
        }

        [Fact]
        public void TheGripsOfAnArc_AreAsAutoCadGivesThem()
        {
            using var db = new Database();
            ObjectId id = Append(db, new DxfArc(new GeoPoint3(5, 5, 0), 2, 0, Math.PI / 2));
            using Transaction tr = db.TransactionManager.StartTransaction();
            var arc = (Entity)tr.GetObject(id, OpenMode.ForRead);
            arc.UpgradeOpen();

            Assert.Equal("(7 5)(6.414214 6.414214)(5 7)(5 5)", Grips(arc));
            Assert.Equal("(5 7)(6.5 6.412547)(8 7)(6.5 8.62132)", Moved(arc, 0));
            Assert.Equal("(8 7)(5 7)", Moved(arc, 0, true));
            Assert.Equal("(7 5)(6 9)", Moved(arc, 1, true));
        }

        [Fact]
        public void TheGripsOfAPolyline_AreAsAutoCadGivesThem()
        {
            using var db = new Database();
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(10, 0), 1, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            ObjectId id = Append(db, polyline);
            using Transaction tr = db.TransactionManager.StartTransaction();
            var entity = (Entity)tr.GetObject(id, OpenMode.ForRead);

            Assert.Equal("(0 0)(5 0)(10 0)(15 5)(10 10)", Grips(entity));
            Assert.Equal("(1 2)(6 2)(11 2)(15.112039 6.576505)(10 10)", Moved(entity, 1));
            Assert.Equal("(0 0)(5 0)(10 0)(16.403882 5)(10 10)", Moved(entity, 3));
        }

        [Fact]
        public void ALineACircleAndASolid_GiveAndMoveTheirGrips()
        {
            using var line = new Line(new Point3d(1, 1, 0), new Point3d(4, 5, 0));
            using var circle = new Circle(new Point3d(5, 5, 0), Vector3d.ZAxis, 2);
            using var solid = new Solid();

            Assert.Equal("(1 1)(4 5)(2.5 3)", Grips(line));
            Assert.Equal("(2 3)(5 7)(3.5 5)", Moved(line, 2));
            Assert.Equal("(5 5)(7 5)(3 5)(5 7)(5 3)", Grips(circle));
            Assert.Equal("(5 5)(8.605551 5)(1.394449 5)(5 8.605551)(5 1.394449)", Moved(circle, 1));
            Refused(ErrorStatus.InvalidIndex, () => Moved(line, 3));
        }
    }
}
