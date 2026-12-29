using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Blocks, references and attributes as AutoCAD 2021 answers: the numbers were measured in accoreconsole by one source
    /// built for AutoCAD and for this library.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class BlockTests : Drawings
    {
        // A block of a line 10 long and two definitions, its origin at (1, 1).
        private (ObjectId Block, ObjectId Insert) Inserted(bool filled = true)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = "B1", Origin = new Point3d(1, 1, 0) };
            ObjectId blockId = table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            var line = new Line(new Point3d(0, 0, 0), new Point3d(10, 0, 0));
            block.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            var definition = new AttributeDefinition(new Point3d(2, 3, 0), "def", "TAG1", "Prompt", Db.Textstyle)
            {
                Height = 2,
            };
            block.AppendEntity(definition);
            tr.AddNewlyCreatedDBObject(definition, true);
            var constant = new AttributeDefinition(new Point3d(2, 9, 0), "konst", "TAG2", "", Db.Textstyle)
            {
                Height = 2,
                Constant = true,
            };
            block.AppendEntity(constant);
            tr.AddNewlyCreatedDBObject(constant, true);

            var insert = new BlockReference(new Point3d(10, 20, 0), blockId);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(insert);
            tr.AddNewlyCreatedDBObject(insert, true);

            // The way tools fill an insert.
            foreach (ObjectId id in block)
            {
                if (filled && tr.GetObject(id, OpenMode.ForRead) is AttributeDefinition from && !from.Constant)
                {
                    var attribute = new AttributeReference();
                    attribute.SetAttributeFromBlock(from, insert.BlockTransform);
                    attribute.TextString = "value";
                    insert.AttributeCollection.AppendAttribute(attribute);
                    tr.AddNewlyCreatedDBObject(attribute, true);
                }
            }

            tr.Commit();
            return (blockId, insert.ObjectId);
        }

        private static (string Tag, string Text, Point3d At) Attribute(Transaction tr, BlockReference insert)
        {
            var attribute = (AttributeReference)tr.GetObject(insert.AttributeCollection[0], OpenMode.ForRead);
            return (attribute.Tag, attribute.TextString, attribute.Position);
        }

        [Fact]
        public void AnInsert_IsFilledFromItsDefinitions()
        {
            (ObjectId block, ObjectId id) = Inserted();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var insert = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal("B1", insert.Name);
            Assert.Equal(block, insert.BlockTableRecord);
            Assert.Equal(block, insert.DynamicBlockTableRecord);
            Assert.True(insert.AnonymousBlockTableRecord.IsNull);
            Assert.False(insert.IsDynamicBlock);
            Assert.False(insert.TreatAsBlockRefForExplode);
            Assert.Single(insert.AttributeCollection.Cast<ObjectId>());
            Assert.Empty(insert.DynamicBlockReferencePropertyCollection.Cast<object>());
            Assert.Equal(9.0, insert.BlockTransform[0, 3], 9);
            Assert.Equal(19.0, insert.BlockTransform[1, 3], 9);
            Assert.Equal(("TAG1", "value", new Point3d(11, 22, 0)), Attribute(tr, insert));
            var attribute = (AttributeReference)tr.GetObject(insert.AttributeCollection[0], OpenMode.ForRead);
            Assert.Equal(id, attribute.OwnerId);
            Assert.Equal(insert.BlockId, attribute.BlockId);
            Assert.True(((BlockTableRecord)tr.GetObject(block, OpenMode.ForRead)).HasAttributeDefinitions);
        }

        [Fact]
        public void SettingThePosition_LeavesTheAttributes_AndTransformByMovesThem()
        {
            (_, ObjectId id) = Inserted();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var insert = (BlockReference)tr.GetObject(id, OpenMode.ForWrite);
            insert.Position = new Point3d(100, 0, 0);
            insert.Rotation = 1.0;
            insert.ScaleFactors = new Scale3d(3);
            Assert.Equal(new Point3d(11, 22, 0), Attribute(tr, insert).At);
            insert.TransformBy(Matrix3d.Displacement(new Vector3d(1, 1, 0)));
            Assert.Equal(new Point3d(12, 23, 0), Attribute(tr, insert).At);
        }

        [Fact]
        public void AnAttributeChanged_IsTakenBackByAbortAndByU()
        {
            (_, ObjectId id) = Inserted();
            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var insert = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                var attribute = (AttributeReference)tr.GetObject(insert.AttributeCollection[0], OpenMode.ForWrite);
                attribute.TextString = "changed";
                tr.Commit();
            });

            string after = StateButTheSeed();
            Assert.Contains("changed", after, StringComparison.Ordinal);
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }

        [Fact]
        public void AnInsertWithAttributes_IsOneStepOfU()
        {
            Inserted(false);
            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
                var insert = new BlockReference(Point3d.Origin, table["B1"]);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(insert);
                tr.AddNewlyCreatedDBObject(insert, true);
                var attribute = new AttributeReference(Point3d.Origin, "v", "TAG1", ObjectId.Null);
                insert.AttributeCollection.AppendAttribute(attribute);
                tr.AddNewlyCreatedDBObject(attribute, true);
                tr.Commit();
            });

            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
        }

        [Fact]
        public void TheRefusals_AreAutoCads()
        {
            (ObjectId block, ObjectId id) = Inserted();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var insert = (BlockReference)tr.GetObject(id, OpenMode.ForWrite);
            var loose = new BlockReference(Point3d.Origin, block);
            Assert.Equal(
                Runtime.ErrorStatus.NoDatabase,
                Assert
                    .Throws<Exception>(() => loose.AttributeCollection.AppendAttribute(new AttributeReference()))
                    .ErrorStatus
            );
            Assert.Equal(
                Runtime.ErrorStatus.NullObjectId,
                Assert.Throws<Exception>(() => new BlockReference(Point3d.Origin, ObjectId.Null)).ErrorStatus
            );
            Assert.Equal(
                Runtime.ErrorStatus.KeyNotFound,
                Assert
                    .Throws<Exception>(() => insert.BlockTableRecord = Space(tr, Db, OpenMode.ForRead).ObjectId)
                    .ErrorStatus
            );
            Assert.Throws<ArgumentOutOfRangeException>(() => insert.AttributeCollection[9]);
            var made = (BlockTableRecord)tr.GetObject(block, OpenMode.ForWrite);

            foreach (string name in new[] { "", "*Model_Space", "a<b" })
            {
                Assert.Equal(
                    Runtime.ErrorStatus.InvalidInput,
                    Assert.Throws<Exception>(() => made.Name = name).ErrorStatus
                );
            }
        }

        [Fact]
        public void TheBoxOfATurnedReference_IsTheBlocksBoxTurned_AndTheBestFitIsTighter()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = "SQ" };
            ObjectId blockId = table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            var line = new Line(new Point3d(0, 0, 0), new Point3d(10, 10, 0));
            block.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            var insert = new BlockReference(Point3d.Origin, blockId) { Rotation = Math.PI / 4 };
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(insert);
            tr.AddNewlyCreatedDBObject(insert, true);

            Assert.Equal(-10.0 / Math.Sqrt(2), insert.GeometricExtents.MinPoint.X, 6);
            Assert.Equal(0.0, insert.GeometryExtentsBestFit().MinPoint.X, 6);
        }

        [Fact]
        public void TheReferencesOfABlock_AndTheErasedOnes_AreTold()
        {
            (ObjectId block, ObjectId id) = Inserted();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var made = (BlockTableRecord)tr.GetObject(block, OpenMode.ForRead);
            Assert.Equal(new[] { id }, made.GetBlockReferenceIds(true, false).Cast<ObjectId>());
            tr.GetObject(id, OpenMode.ForWrite).Erase();
            Assert.Empty(made.GetBlockReferenceIds(true, false).Cast<object>());
            Assert.Equal(new[] { id }, made.GetErasedBlockReferenceIds().Cast<ObjectId>());
        }

        [Fact]
        public void EntitiesAreTakenOverByABlock()
        {
            ObjectId line = Append(Db, NewLine(0));

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = "OWN" };
            table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            block.AssumeOwnershipOf(new ObjectIdCollection(new[] { line }));
            Assert.Equal(new[] { line }, block.Cast<ObjectId>());
            Assert.Equal(block.ObjectId, ((Entity)tr.GetObject(line, OpenMode.ForRead)).OwnerId);
        }

        [Fact]
        public void ExplodeToOwnerSpace_AppendsThePieces_AndKeepsTheReference()
        {
            (_, ObjectId id) = Inserted(false);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var insert = (BlockReference)tr.GetObject(id, OpenMode.ForWrite);
            insert.ExplodeToOwnerSpace();
            tr.Commit();
            Assert.Equal(new[] { "INSERT", "LINE", "ATTDEF", "ATTDEF" }, Entities());
        }

        [Fact]
        public void AnArrayOfABlock_HasItsRowsAndColumns_AndNoBestFit()
        {
            (ObjectId block, _) = Inserted(false);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var array = new MInsertBlock(new Point3d(100, 100, 0), block, 3, 2, 20, 30);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(array);
            tr.AddNewlyCreatedDBObject(array, true);
            Assert.Equal((3, 2, 20.0, 30.0), (array.Columns, array.Rows, array.ColumnSpacing, array.RowSpacing));
            Assert.Equal(
                Runtime.ErrorStatus.InvalidExtents,
                Assert.Throws<Exception>(() => array.GeometryExtentsBestFit()).ErrorStatus
            );
        }
    }
}
