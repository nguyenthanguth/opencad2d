using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    // The numbers are AutoCAD 2021's, asked of the same calls in accoreconsole.
    [Collection(DrawingCollection.Name)]
    public sealed class CopyBetweenDrawingsTests : Drawings
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("mgd").FullName;

        public override void Dispose()
        {
            base.Dispose();
            Directory.Delete(_folder, true);
        }

        private static ObjectId AddLayer(Database db, string name, short color)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            var layer = new LayerTableRecord { Name = name, Color = Color.FromColorIndex(ColorMethod.ByAci, color) };
            ObjectId id = table.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            tr.Commit();
            return id;
        }

        private static ObjectId AddBlock(Database db, string name, Entity inside, string layer)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = name };
            ObjectId id = table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            block.AppendEntity(inside);
            tr.AddNewlyCreatedDBObject(inside, true);
            inside.Layer = layer;
            tr.Commit();
            return id;
        }

        private static string Block(Database db, string name)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

            if (!table.Has(name))
            {
                return null;
            }

            var block = (BlockTableRecord)tr.GetObject(table[name], OpenMode.ForRead);
            return string.Join(
                ",",
                block
                    .Cast<ObjectId>()
                    .Select(i => (Entity)tr.GetObject(i, OpenMode.ForRead))
                    .Select(e => e.GetType().Name + "/" + e.Layer)
            );
        }

        private static short ColorOf(Database db, string layer)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            return table.Has(layer)
                ? ((LayerTableRecord)tr.GetObject(table[layer], OpenMode.ForRead)).Color.ColorIndex
                : (short)-1;
        }

        // A source with block B1 (a line on L1, colour 1) and a destination with its own B1 (a circle) and L1 (colour 3).
        private static (Database Source, Database Destination, ObjectId Block) Two()
        {
            var source = new Database(true, true);
            AddLayer(source, "L1", 1);
            ObjectId block = AddBlock(source, "B1", new Line(Point3d.Origin, new Point3d(10, 0, 0)), "L1");
            var destination = new Database(true, true);
            AddLayer(destination, "L1", 3);
            AddBlock(destination, "B1", new Circle(Point3d.Origin, Vector3d.ZAxis, 7), "0");
            return (source, destination, block);
        }

        private static void Clone(
            Database source,
            ObjectId id,
            ObjectId owner,
            DuplicateRecordCloning how,
            IdMapping map
        ) => source.WblockCloneObjects(new ObjectIdCollection(new[] { id }), owner, map, how, false);

        [Fact]
        public void A_block_the_drawing_has_stays_its_own_when_ignored()
        {
            (Database source, Database destination, ObjectId block) = Two();
            var map = new IdMapping();

            Clone(source, block, destination.BlockTableId, DuplicateRecordCloning.Ignore, map);

            Assert.Equal("Circle/0", Block(destination, "B1"));
            Assert.Equal(3, ColorOf(destination, "L1"));
            Assert.False(map[block].IsCloned);
            Assert.False(map[block].IsPrimary);
        }

        [Fact]
        public void Replace_takes_the_source_content_into_the_record_that_is_there()
        {
            (Database source, Database destination, ObjectId block) = Two();
            var map = new IdMapping();
            ObjectId before;

            using (Transaction tr = destination.TransactionManager.StartTransaction())
            {
                before = ((BlockTable)tr.GetObject(destination.BlockTableId, OpenMode.ForRead))["B1"];
            }

            Clone(source, block, destination.BlockTableId, DuplicateRecordCloning.Replace, map);

            Assert.Equal("Line/L1", Block(destination, "B1"));
            Assert.Equal(1, ColorOf(destination, "L1"));
            Assert.Equal(before, map[block].Value);
        }

        [Fact]
        public void MangleName_brings_every_record_under_a_name_of_its_own()
        {
            (Database source, Database destination, ObjectId block) = Two();

            Clone(source, block, destination.BlockTableId, DuplicateRecordCloning.MangleName, new IdMapping());

            Assert.Equal("Circle/0", Block(destination, "B1"));
            Assert.Equal("Line/$0$L1", Block(destination, "$0$B1"));
            Assert.Equal(3, ColorOf(destination, "L1"));
            Assert.Equal(1, ColorOf(destination, "$0$L1"));
        }

        [Fact]
        public void An_entity_brings_its_block_and_layer_and_is_the_primary_one()
        {
            var source = new Database(true, true);
            AddLayer(source, "L1", 1);
            ObjectId block = AddBlock(source, "B9", new Line(Point3d.Origin, new Point3d(10, 0, 0)), "L1");
            ObjectId reference = Append(source, new BlockReference(new Point3d(5, 5, 0), block));
            var map = new IdMapping();

            Clone(source, reference, Space(), DuplicateRecordCloning.Ignore, map);

            Assert.Equal("Line/L1", Block(Db, "B9"));
            Assert.True(map[reference].IsPrimary);
            Assert.True(map[reference].IsCloned);
            Assert.False(map[block].IsPrimary);
            Assert.Equal(DeepCloneType.WblockObjects, map.DeepCloneContext);
            Assert.Equal(Db, map[reference].Value.Database);
        }

        private ObjectId Space()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return ((BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead))[BlockTableRecord.ModelSpace];
        }

        [Fact]
        public void U_takes_a_copy_between_drawings_back()
        {
            (Database source, _, ObjectId block) = Two();
            string before = StateButTheSeed();

            Clone(source, block, Db.BlockTableId, DuplicateRecordCloning.Ignore, new IdMapping());
            Assert.Equal("Line/L1", Block(Db, "B1"));
            Assert.True(Document.Undo());

            Assert.Equal(before, StateButTheSeed());
        }

        [Fact]
        public void The_refusals_are_AutoCADs_and_change_nothing()
        {
            (Database source, Database destination, ObjectId block) = Two();
            var map = new IdMapping();
            ObjectId table = destination.BlockTableId;

            ErrorStatus Refused(ObjectId id, ObjectId owner, DuplicateRecordCloning how) =>
                Assert.Throws<Exception>(() => Clone(source, id, owner, how, map)).ErrorStatus;

            Assert.Equal(ErrorStatus.NullObjectId, Refused(block, ObjectId.Null, DuplicateRecordCloning.Ignore));
            Assert.Equal(ErrorStatus.NullObjectId, Refused(ObjectId.Null, table, DuplicateRecordCloning.Ignore));
            Assert.Equal(ErrorStatus.WrongDatabase, Refused(block, source.BlockTableId, DuplicateRecordCloning.Ignore));
            Assert.Equal(ErrorStatus.InvalidInput, Refused(block, table, DuplicateRecordCloning.RefMangleName));
            Assert.Equal(ErrorStatus.InvalidInput, Refused(block, table, DuplicateRecordCloning.NotApplicable));
            Assert.Equal("Circle/0", Block(destination, "B1"));
        }

        [Fact]
        public void A_side_transaction_opens_another_side_drawings_object_and_a_documents_does_not()
        {
            var one = new Database(true, true);
            var two = new Database(true, true);
            ObjectId line = Append(two, new Line(Point3d.Origin, new Point3d(2, 0, 0)));

            using (Transaction tr = one.TransactionManager.StartTransaction())
            {
                var opened = (Line)tr.GetObject(line, OpenMode.ForWrite);
                opened.EndPoint = new Point3d(9, 0, 0);
                tr.Commit();
                Assert.True(opened.IsDisposed || !opened.IsWriteEnabled);
            }

            using (Transaction tr = two.TransactionManager.StartTransaction())
            {
                Assert.Equal(9, ((Line)tr.GetObject(line, OpenMode.ForRead)).EndPoint.X);
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(
                    ErrorStatus.NotFromThisDocument,
                    Assert.Throws<Exception>(() => tr.GetObject(line, OpenMode.ForRead)).ErrorStatus
                );
            }
        }

        [Fact]
        public void Wblock_keeps_coordinates_and_sets_the_insertion_base()
        {
            var source = new Database(true, true);
            AddLayer(source, "L1", 1);
            ObjectId block = AddBlock(source, "B1", new Line(Point3d.Origin, new Point3d(10, 0, 0)), "L1");
            ObjectId reference = Append(source, new BlockReference(new Point3d(20, 20, 0), block));

            using Database some = source.Wblock(new ObjectIdCollection(new[] { reference }), new Point3d(20, 20, 0));
            using Database made = source.Wblock(block);

            Assert.Equal(new Point3d(20, 20, 0), new Point3d(some.Insbase.X, some.Insbase.Y, some.Insbase.Z));
            Assert.Equal("Line/L1", Block(some, "B1"));
            Assert.Equal("Line/L1", Block(made, BlockTableRecord.ModelSpace));
        }

        [Fact]
        public void Insert_of_a_name_moves_by_the_insertion_base_and_the_drawings_records_win()
        {
            var source = new Database(true, true);
            AddLayer(source, "L1", 1);
            ObjectId line = Append(source, new Line(Point3d.Origin, new Point3d(10, 0, 0)));

            using (Transaction tr = source.TransactionManager.StartTransaction())
            {
                ((Line)tr.GetObject(line, OpenMode.ForWrite)).Layer = "L1";
                tr.Commit();
            }

            source.Insbase = new Point3d(5, 0, 0);
            AddLayer(Db, "L1", 3);

            ObjectId made = Db.Insert("NEW", source, true);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var block = (BlockTableRecord)tr.GetObject(made, OpenMode.ForRead);
                var copy = (Line)tr.GetObject(block.Cast<ObjectId>().Single(), OpenMode.ForRead);
                Assert.Equal(Point3d.Origin, block.Origin);
                Assert.Equal(-5, copy.StartPoint.X);
                Assert.Equal(3, ColorOf(Db, "L1"));
            }

            Assert.Equal(
                ErrorStatus.KeyNotFound,
                Assert.Throws<Exception>(() => Db.Insert("NOPE", "X", source, true)).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.HadMultipleReaders,
                Assert.Throws<Exception>(() => source.Insert(Matrix3d.Identity, source, true)).ErrorStatus
            );
        }

        [Fact]
        public void A_file_held_for_writing_refuses_the_modes_that_share_no_writer()
        {
            string file = Path.Combine(_folder, "a.dwg");

            using (var made = new Database(true, true))
            {
                made.SaveAs(file, DwgVersion.Current);
            }

            using var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            using var strict = new Database(false, true);
            using var open = new Database(false, true);

            Assert.Equal(
                ErrorStatus.FileSharingViolation,
                Assert
                    .Throws<Exception>(() => strict.ReadDwgFile(file, FileOpenMode.OpenForReadAndReadShare, true, ""))
                    .ErrorStatus
            );
            open.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, true, "");
            Assert.False(open.BlockTableId.IsNull);
        }

        [Fact]
        public void The_draw_order_follows_the_moves()
        {
            ObjectId[] ids = Enumerable
                .Range(0, 5)
                .Select(i => Append(Db, new Line(new Point3d(0, i, 0), new Point3d(10, i, 0))))
                .ToArray();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr, Db, OpenMode.ForRead);
            var table = (DrawOrderTable)tr.GetObject(space.DrawOrderTableId, OpenMode.ForWrite);
            ObjectIdCollection Of(params int[] places) => new(places.Select(p => ids[p]).ToArray());
            string Order() =>
                string.Concat(table.GetFullDrawOrder(0).Cast<ObjectId>().Select(i => Array.IndexOf(ids, i)));
            var seen = new System.Collections.Generic.List<string>();

            table.MoveToTop(Of(0));
            seen.Add(Order());
            table.MoveToTop(Of(3, 1));
            seen.Add(Order());
            table.MoveToBottom(Of(4, 2));
            seen.Add(Order());
            table.MoveAbove(Of(4), ids[0]);
            seen.Add(Order());
            table.MoveBelow(Of(1, 3), ids[2]);
            seen.Add(Order());
            table.SwapOrder(ids[0], ids[2]);
            seen.Add(Order());
            table.SetRelativeDrawOrder(Of(3, 0, 1));
            seen.Add(Order());

            Assert.Equal(new[] { "12340", "24013", "24013", "20413", "13204", "13024", "30124" }, seen);
            Assert.Equal(
                ErrorStatus.DuplicateKey,
                Assert.Throws<Exception>(() => table.MoveToTop(Of(2, 2))).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => table.MoveToTop(new ObjectIdCollection())).ErrorStatus
            );
        }

        [Fact]
        public void A_unit_factor_is_the_one_AutoCAD_answers()
        {
            Assert.Equal(25.4, UnitsConverter.GetConversionFactor(UnitsValue.Inches, UnitsValue.Millimeters), 12);
            Assert.Equal(1000, UnitsConverter.GetConversionFactor(UnitsValue.Undefined, UnitsValue.Millimeters), 9);
            Assert.Equal(
                304.80060960125013,
                UnitsConverter.GetConversionFactor(UnitsValue.USSurveyFeet, UnitsValue.Millimeters),
                9
            );
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert
                    .Throws<Exception>(() => UnitsConverter.GetConversionFactor((UnitsValue)99, UnitsValue.Feet))
                    .ErrorStatus
            );
        }

        [Fact]
        public void An_annotation_scale_is_listed_made_current_and_given_to_a_text()
        {
            var side = new Database(true, true);
            ObjectContextCollection scales = side.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            scales.AddContext(
                new AnnotationScale
                {
                    Name = "1:7",
                    PaperUnits = 1,
                    DrawingUnits = 7,
                }
            );
            var seven = (AnnotationScale)scales.GetContext("1:7");

            Assert.Equal(1.0 / 7.0, seven.Scale);
            side.Cannoscale = seven;
            Assert.Equal("1:7", side.Cannoscale.Name);
            Assert.Equal(
                ErrorStatus.ObjectIsReferenced,
                Assert.Throws<Exception>(() => scales.RemoveContext("1:7")).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.KeyNotFound,
                Assert.Throws<Exception>(() => scales.RemoveContext("9:9")).ErrorStatus
            );

            ObjectId text = Append(side, new DBText { TextString = "a", Height = 2 });

            using Transaction tr = side.TransactionManager.StartTransaction();
            var opened = (DBText)tr.GetObject(text, OpenMode.ForWrite);
            opened.Annotative = AnnotativeStates.True;
            Assert.True(opened.HasContext(seven));
            opened.AddContext(scales.GetContext("1:1"));
            Assert.True(opened.HasContext(scales.GetContext("1:1")));
        }

        [Fact]
        public void An_attached_drawing_is_read_unloaded_and_bound()
        {
            string child = Path.Combine(_folder, "child.dwg");

            using (var made = new Database(true, true))
            {
                AddLayer(made, "XL", 2);
                AddBlock(made, "XB", new Circle(Point3d.Origin, Vector3d.ZAxis, 1), "XL");
                Append(made, new Line(Point3d.Origin, new Point3d(10, 0, 0)));
                made.SaveAs(child, DwgVersion.Current);
            }

            var side = new Database(true, true);
            ObjectId id = side.AttachXref(child, "CHILD");
            Append(side, new BlockReference(new Point3d(100, 0, 0), id));
            XrefStatus Status()
            {
                using Transaction tr = side.TransactionManager.StartTransaction();
                return ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).XrefStatus;
            }

            Assert.Equal(XrefStatus.Resolved, Status());

            using (Transaction tr = side.TransactionManager.StartTransaction())
            {
                var block = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                var line = (Line)tr.GetObject(block.Cast<ObjectId>().Single(), OpenMode.ForRead);
                Assert.NotEqual(side, line.Database);
            }

            XrefGraph graph = side.GetHostDwgXrefGraph(false);
            Assert.Equal(2, graph.NumNodes);
            Assert.Equal("CHILD", graph.GetXrefNode(1).Name);
            Assert.False(graph.GetXrefNode(1).IsNested);

            side.UnloadXrefs(new ObjectIdCollection(new[] { id }));
            Assert.Equal(XrefStatus.Unloaded, Status());
            side.ReloadXrefs(new ObjectIdCollection(new[] { id }));
            Assert.Equal(XrefStatus.Resolved, Status());
            side.BindXrefs(new ObjectIdCollection(new[] { id }), false);
            Assert.Equal(XrefStatus.NotAnXref, Status());
            Assert.Equal("Circle/CHILD$0$XL", Block(side, "CHILD$0$XB"));
            Assert.Equal(
                ErrorStatus.WrongObjectType,
                Assert.Throws<Exception>(() => side.ReloadXrefs(new ObjectIdCollection(new[] { id }))).ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.FileAccessErr,
                Assert.Throws<Exception>(() => side.AttachXref(Path.Combine(_folder, "none.dwg"), "N")).ErrorStatus
            );
        }

        [Fact]
        public void U_and_REDO_take_each_change_back_and_bring_it_again()
        {
            string child = Path.Combine(_folder, "child.dwg");

            using (var made = new Database(true, true))
            {
                AddLayer(made, "XL", 2);
                Append(made, new Line(Point3d.Origin, new Point3d(10, 0, 0)));
                made.SaveAs(child, DwgVersion.Current);
            }

            var source = new Database(true, true);
            Append(source, new Line(Point3d.Origin, new Point3d(1, 0, 0)));
            ObjectId first = Append(Db, new Line(Point3d.Origin, new Point3d(2, 0, 0)));
            Append(Db, new Line(Point3d.Origin, new Point3d(3, 0, 0)));
            var wrong = new System.Collections.Generic.List<string>();

            void Step(string name, Action change)
            {
                string before = StateButTheSeed();
                change();
                string after = StateButTheSeed();

                if (after == before || !Document.Undo() || StateButTheSeed() != before)
                {
                    wrong.Add(name + ": U");
                }
                else if (!Document.Redo() || StateButTheSeed() != after)
                {
                    wrong.Add(name + ": REDO");
                }
            }

            Step("insert name", () => Db.Insert("NEW", source, true));
            Step("insert matrix", () => Db.Insert(Matrix3d.Identity, source, true));
            Step("draw order", () =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var table = (DrawOrderTable)
                    tr.GetObject(Space(tr, Db, OpenMode.ForRead).DrawOrderTableId, OpenMode.ForWrite);
                table.MoveToTop(new ObjectIdCollection(new[] { first }));
                tr.Commit();
            });
            ObjectId xref = ObjectId.Null;
            Step("attach", () => xref = Db.AttachXref(child, "CHILD"));
            Step("unload", () => Db.UnloadXrefs(new ObjectIdCollection(new[] { xref })));
            Step("reload", () => Db.ReloadXrefs(new ObjectIdCollection(new[] { xref })));
            Step("add scale", () =>
                Db
                    .ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                    .AddContext(new AnnotationScale { Name = "1:7", DrawingUnits = 7 })
            );
            Step("current scale", () =>
                Db.Cannoscale = (AnnotationScale)
                    Db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext("1:7")
            );

            Assert.Empty(wrong);
        }

        [Fact]
        public void Detach_takes_the_inserts_and_U_brings_them_back()
        {
            string child = Path.Combine(_folder, "child.dwg");

            using (var made = new Database(true, true))
            {
                Append(made, new Line(Point3d.Origin, new Point3d(10, 0, 0)));
                made.SaveAs(child, DwgVersion.Current);
            }

            ObjectId id = Db.AttachXref(child, "CHILD");
            ObjectId insert = Append(Db, new BlockReference(new Point3d(100, 0, 0), id));
            string before = StateButTheSeed();

            Db.DetachXref(id);
            Assert.True(insert.IsErased);
            Assert.True(Document.Undo());

            Assert.Equal(before, StateButTheSeed());
        }
    }
}
