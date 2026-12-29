using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>U and REDO of what DBObject, Entity, Database and the dictionaries write into a document's drawing.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class UndoOfMembersTests
    {
        // The drawing as its file would be, the handles' seed and the times left out.
        private static string Written(CadDocument document)
        {
            string text = document.Database.ToText().Replace("\r\n", "\n");
            string[] lines = text.Split('\n');
            var kept = new System.Text.StringBuilder();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "9" && (lines[i + 1].StartsWith("$HANDSEED") || lines[i + 1].StartsWith("$TD")))
                {
                    i += 2;
                    continue;
                }

                kept.Append(lines[i]).Append('\n').Append(lines[i + 1]).Append('\n');
            }

            return kept.ToString();
        }

        private static void TakenBackAndRedone(System.Action<Database, Transaction, ObjectId, ObjectId> change)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"));
            Database db = DatabaseServices.Database.Of(document);
            ObjectId first;
            ObjectId second;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var line = new Line(new Point3d(0, 0, 0), new Point3d(10, 0, 0));
                var circle = new Circle(new Point3d(5, 5, 0), Vector3d.ZAxis, 2);
                first = space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                second = space.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);
                tr.Commit();
            }

            string before = Written(document);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                change(db, tr, first, second);
                tr.Commit();
            }

            string after = Written(document);
            Assert.NotEqual(before, after);
            Assert.True(document.Undo());
            Assert.Equal(before, Written(document));
            Assert.True(document.Redo());
            Assert.Equal(after, Written(document));
        }

        private static DBObject Open(Transaction tr, ObjectId id) => tr.GetObject(id, OpenMode.ForWrite);

        [Fact]
        public void ExtendedData_WithItsApplication() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                {
                    var table = (RegAppTable)Open(tr, db.RegAppTableId);
                    var app = new RegAppTableRecord { Name = "M07" };
                    table.Add(app);
                    tr.AddNewlyCreatedDBObject(app, true);
                    Open(tr, line).XData = new ResultBuffer(new TypedValue(1001, "M07"), new TypedValue(1000, "a"));
                }
            );

        [Fact]
        public void AnExtensionDictionaryWithARecord() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                {
                    DBObject entity = Open(tr, line);
                    entity.CreateExtensionDictionary();
                    var dictionary = (DBDictionary)Open(tr, entity.ExtensionDictionary);
                    var record = new Xrecord { Data = new ResultBuffer(new TypedValue(1, "a")) };
                    dictionary.SetAt("A", record);
                    tr.AddNewlyCreatedDBObject(record, true);
                }
            );

        [Fact]
        public void ANamedDictionary() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                {
                    var named = (DBDictionary)Open(tr, db.NamedObjectsDictionaryId);
                    var mine = new DBDictionary();
                    named.SetAt("M07", mine);
                    tr.AddNewlyCreatedDBObject(mine, true);
                    var record = new Xrecord();
                    mine.SetAt("A", record);
                    tr.AddNewlyCreatedDBObject(record, true);
                    record.Append(new ResultBuffer(new TypedValue(40, 2.5)));
                }
            );

        [Fact]
        public void VariablesAndSummary() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                {
                    db.Ltscale = 2;
                    db.Dimscale = 3;
                    db.Orthomode = true;
                    var builder = new DatabaseSummaryInfoBuilder(db.SummaryInfo) { Title = "T" };
                    db.SummaryInfo = builder.ToDatabaseSummaryInfo();
                }
            );

        [Fact]
        public void TheMembersOfAnEntity() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                {
                    var first = (Line)Open(tr, line);
                    first.LineWeight = LineWeight.LineWeight050;
                    first.LinetypeId = db.ContinuousLinetype;
                    first.TransformBy(Matrix3d.Displacement(new Vector3d(1, 1, 0)));
                    first.MoveGripPointsAt(new IntegerCollection(new[] { 0 }), new Vector3d(0, 3, 0));
                    first.Hyperlinks.Add(new HyperLink { Name = "a.txt" });
                }
            );

        [Fact]
        public void CopyFromAndSwap() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                {
                    Open(tr, line).SwapIdWith(circle, false, false);
                }
            );

        [Fact]
        public void ACopyMadeByDeepCloneObjects() =>
            TakenBackAndRedone(
                (db, tr, line, circle) =>
                    db.DeepCloneObjects(
                        new ObjectIdCollection(new[] { line }),
                        db.CurrentSpaceId,
                        new IdMapping(),
                        false
                    )
            );
    }
}
