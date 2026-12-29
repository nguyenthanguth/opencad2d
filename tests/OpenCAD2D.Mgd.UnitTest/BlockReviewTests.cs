using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of blocks, attributes and fields found, each as AutoCAD 2021 answered it in accoreconsole by one
    /// source built for AutoCAD and for this library.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class BlockReviewTests : Drawings
    {
        private const string Units = @"%<\AcVar Insunits>%";

        private static T Put<T>(Transaction tr, BlockTableRecord block, T entity)
            where T : Entity
        {
            block.AppendEntity(entity);
            tr.AddNewlyCreatedDBObject(entity, true);
            return entity;
        }

        private static BlockTableRecord Block(Transaction tr, Database db, string name)
        {
            var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = name };
            table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            return block;
        }

        private AttributeDefinition Definition(Transaction tr, BlockTableRecord block, string words) =>
            Put(
                tr,
                block,
                new AttributeDefinition(new Point3d(2, 8, 0), words, "TAG", "", Db.Textstyle) { Height = 2 }
            );

        private static AttributeReference Fill(Transaction tr, BlockReference insert, AttributeDefinition definition)
        {
            var attribute = new AttributeReference();
            attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attribute);
            tr.AddNewlyCreatedDBObject(attribute, true);
            return attribute;
        }

        private static Runtime.ErrorStatus Refused(Action call) => Assert.Throws<Exception>(call).ErrorStatus;

        private static void Near(Point3d expected, Point3d actual)
        {
            Assert.Equal(expected.X, actual.X, 6);
            Assert.Equal(expected.Y, actual.Y, 6);
        }

        [Fact]
        public void AMoveARefusedBlock_MovesNothing_AndTheTransactionCommits()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord model = Space(tr, Db, OpenMode.ForWrite);
                BlockTableRecord block = Block(tr, Db, "B");
                AttributeDefinition definition = Definition(tr, block, "v");
                var insert = Put(tr, model, new BlockReference(Point3d.Origin, block.ObjectId));
                AttributeReference attribute = Fill(tr, insert, definition);
                Line erased = Put(tr, model, NewLine(1));
                erased.Erase();
                Line kept = Put(tr, model, NewLine(2));

                void Take(params ObjectId[] ids) => block.AssumeOwnershipOf(new ObjectIdCollection(ids));

                Assert.Equal(
                    Runtime.ErrorStatus.IllegalEntityType,
                    Refused(() => Take(kept.ObjectId, attribute.ObjectId))
                );
                Assert.Equal(Runtime.ErrorStatus.WasErased, Refused(() => Take(erased.ObjectId)));
                Assert.Equal(Runtime.ErrorStatus.InvalidInput, Refused(() => Take(insert.ObjectId)));
                Assert.Equal(Runtime.ErrorStatus.NotAnEntity, Refused(() => Take(block.ObjectId)));
                Assert.Equal(model.ObjectId, kept.OwnerId);
                tr.Commit();
            }

            Assert.Equal(new[] { "INSERT", "LINE" }, Entities());
        }

        [Fact]
        public void EntitiesTakenOverByABlock_ComeBackWithU()
        {
            ObjectId line = Append(Db, NewLine(0));
            Append(Db, NewLine(5));
            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                BlockTableRecord block = Block(tr, Db, "OWN");
                block.AssumeOwnershipOf(new ObjectIdCollection(new[] { line, line }));
                tr.Commit();
            });

            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }

        [Fact]
        public void OtherWords_TakeTheFieldOfATextAway_AndTheSameKeepIt()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord model = Space(tr, Db, OpenMode.ForWrite);
            var text = Put(tr, model, new DBText { TextString = "old", Height = 2 });
            var lines = Put(tr, model, new MText { TextHeight = 2 });
            text.SetField(new Field(Units + " u", true));
            lines.SetField(new Field(Units + " u", true));

            string shown = text.TextString;
            text.TextString = shown;
            lines.Contents = lines.Contents;
            Assert.True(text.HasFields);
            Assert.True(lines.HasFields);

            text.TextString = "typed";
            lines.Contents = "typed";
            Assert.False(text.HasFields);
            Assert.False(lines.HasFields);
            Assert.Equal("typed", text.getTextWithFieldCodes());
            Assert.Equal(0, Db.EvaluateFields().Found);
            Assert.Equal("typed", text.TextString);
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("typed", false)]
        public void AnAttributeMadeFromADefinitionWithAField_HasTheFieldUntilOtherWords(string words, bool field)
        {
            Inserted(words);
            string before = StateButTheSeed();
            Assert.Equal(field, HasField());

            bool HasField()
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var model = Space(tr, Db, OpenMode.ForRead);
                var insert = model
                    .Cast<ObjectId>()
                    .Select(id => tr.GetObject(id, OpenMode.ForRead))
                    .OfType<BlockReference>()
                    .Single();
                return tr.GetObject(insert.AttributeCollection[0], OpenMode.ForRead).HasFields;
            }

            void Inserted(string typed)
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                BlockTableRecord block = Block(tr, Db, "F");
                AttributeDefinition definition = Definition(tr, block, "def");
                definition.SetField(new Field(Units + " u", true));
                var insert = Put(
                    tr,
                    Space(tr, Db, OpenMode.ForWrite),
                    new BlockReference(Point3d.Origin, block.ObjectId)
                );
                var attribute = new AttributeReference();
                attribute.SetAttributeFromBlock(definition, insert.BlockTransform);

                if (typed != null)
                {
                    attribute.TextString = typed;
                }

                insert.AttributeCollection.AppendAttribute(attribute);
                tr.AddNewlyCreatedDBObject(attribute, true);
                tr.Commit();
            }

            Assert.NotEmpty(before);
        }

        // AutoCAD 2021 lays the MTEXT where the attribute's text is, whatever the one given says.
        [Theory]
        [InlineData(AttachmentPoint.BaseLeft, AttachmentPoint.TopLeft, 2.0, 10.0)]
        [InlineData(AttachmentPoint.MiddleCenter, AttachmentPoint.MiddleCenter, 2.0, 8.0)]
        [InlineData(AttachmentPoint.TopRight, AttachmentPoint.TopRight, 2.0, 8.0)]
        public void TheMTextOfAnAttribute_IsLaidWhereItsTextIs(
            AttachmentPoint justify,
            AttachmentPoint attachment,
            double x,
            double y
        )
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord block = Block(tr, Db, "ML");
            var definition = new AttributeDefinition(new Point3d(2, 8, 0), "x", "TAG", "", Db.Textstyle) { Height = 2 };

            if (justify != AttachmentPoint.BaseLeft)
            {
                definition.Justify = justify;
                definition.AlignmentPoint = new Point3d(2, 8, 0);
            }

            definition.IsMTextAttributeDefinition = true;
            var words = new MText
            {
                Location = new Point3d(30, 40, 0),
                TextHeight = 3,
                Rotation = 1,
                Contents = @"first\Psecond",
            };
            definition.MTextAttributeDefinition = words;
            Put(tr, block, definition);

            MText kept = definition.MTextAttributeDefinition;
            Near(new Point3d(x, y, 0), kept.Location);
            Assert.Equal(attachment, kept.Attachment);
            Assert.Equal(2.0, kept.TextHeight);
            Assert.Equal(0.0, kept.Rotation, 9);
            Near(new Point3d(2, 8, 0), definition.Position);

            var insert = Put(
                tr,
                Space(tr, Db, OpenMode.ForWrite),
                new BlockReference(new Point3d(300, 300, 0), block.ObjectId)
            );
            AttributeReference attribute = Fill(tr, insert, definition);
            Near(new Point3d(300 + x, 300 + y, 0), attribute.MTextAttribute.Location);

            // Setting where the block stands leaves the lines where they are, as it leaves the text.
            insert.Position = new Point3d(500, 300, 0);
            insert.Rotation = 1;
            Near(new Point3d(300 + x, 300 + y, 0), attribute.MTextAttribute.Location);
            Assert.Equal(0.0, attribute.MTextAttribute.Rotation, 9);

            MText other = attribute.MTextAttribute;
            other.Contents = "changed";
            other.Location = new Point3d(1, 1, 0);
            attribute.MTextAttribute = other;
            Near(new Point3d(300 + x, 300 + y, 0), attribute.MTextAttribute.Location);
            Assert.Equal("changed", attribute.TextString);
        }

        [Fact]
        public void ATextOfABackgroundDrawing_IsPlacedOnlyWhereItIsTheWorkingOne()
        {
            using var side = new Database(true, true);
            using Transaction tr = side.TransactionManager.StartTransaction();
            var text = Put(
                tr,
                Space(tr, side, OpenMode.ForWrite),
                new DBText
                {
                    TextString = "side text",
                    Height = 10,
                    Position = new Point3d(100, 100, 0),
                }
            );
            text.Justify = AttachmentPoint.MiddleCenter;
            text.AlignmentPoint = new Point3d(100, 100, 0);

            text.AdjustAlignment(side);
            Near(new Point3d(100, 100, 0), text.Position);

            HostApplicationServices.WorkingDatabase = side;
            text.AdjustAlignment(side);
            // Half the width of the words, which the font found for them decides: 73 where AutoCAD's txt.shx is not there.
            Assert.InRange(text.Position.X, 50.0, 80.0);
            Assert.Equal(95.0, text.Position.Y, 6);
        }

        [Fact]
        public void TheFieldsOfABackgroundDrawing_AreWorkedOut()
        {
            using var side = new Database(true, true);
            using Transaction tr = side.TransactionManager.StartTransaction();
            var text = Put(tr, Space(tr, side, OpenMode.ForWrite), new DBText { TextString = "old", Height = 2 });
            var field = new Field(Units + " x", true);
            text.SetField(field);
            tr.AddNewlyCreatedDBObject(field, true);
            Assert.EndsWith(" x", text.TextString, StringComparison.Ordinal);
            Assert.NotEqual("old x", text.TextString);

            FieldEvaluationResult result = side.EvaluateFields();
            Assert.Equal((1, 1), (result.Found, result.Evaluated));
            field.Evaluate();
        }

        [Fact]
        public void AnArrayOfABlock_GivesItsFirstCellToTheSpace_AsOneStepOfU()
        {
            ObjectId id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord block = Block(tr, Db, "B");
                Put(tr, block, NewLine(0));
                var array = Put(
                    tr,
                    Space(tr, Db, OpenMode.ForWrite),
                    new MInsertBlock(new Point3d(100, 100, 0), block.ObjectId, 3, 2, 20, 30)
                );
                id = array.ObjectId;
                tr.Commit();
            }

            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                ((BlockReference)tr.GetObject(id, OpenMode.ForWrite)).ExplodeToOwnerSpace();
                tr.Commit();
            });

            Assert.Equal(new[] { "INSERT", "LINE" }, Entities());
            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }

        [Fact]
        public void AReferenceExplodedToItsSpace_IsOneStepOfU()
        {
            ObjectId id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord block = Block(tr, Db, "B");
                Put(tr, block, NewLine(0));
                Definition(tr, block, "v");
                var insert = Put(
                    tr,
                    Space(tr, Db, OpenMode.ForWrite),
                    new BlockReference(Point3d.Origin, block.ObjectId)
                );
                id = insert.ObjectId;
                tr.Commit();
            }

            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                ((BlockReference)tr.GetObject(id, OpenMode.ForWrite)).ExplodeToOwnerSpace();
                tr.Commit();
            });

            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }

        [Fact]
        public void TheErasedReferencesOfABlock_AreThoseErasedOnly()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord block = Block(tr, Db, "B");
            BlockTableRecord model = Space(tr, Db, OpenMode.ForWrite);
            var kept = Put(tr, model, new BlockReference(Point3d.Origin, block.ObjectId));
            var gone = Put(tr, model, new BlockReference(Point3d.Origin, block.ObjectId));
            gone.Erase();

            Assert.Equal(new[] { gone.ObjectId }, block.GetErasedBlockReferenceIds().Cast<ObjectId>());
            Assert.Equal(new[] { kept.ObjectId }, block.GetBlockReferenceIds(true, false).Cast<ObjectId>());
        }

        [Fact]
        public void AnInsertFilledWithAFieldAndSeveralLines_IsOneStepOfU()
        {
            ObjectId blockId;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                BlockTableRecord block = Block(tr, Db, "F");
                AttributeDefinition definition = Definition(tr, block, "def");
                definition.SetField(new Field(Units + " u", true));
                var lines = new AttributeDefinition(Point3d.Origin, "x", "LINES", "", Db.Textstyle) { Height = 2 };
                lines.IsMTextAttributeDefinition = true;
                lines.MTextAttributeDefinition = new MText { Contents = @"a\Pb", TextHeight = 2 };
                Put(tr, block, lines);
                blockId = block.ObjectId;
                tr.Commit();
            }

            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var insert = Put(tr, Space(tr, Db, OpenMode.ForWrite), new BlockReference(Point3d.Origin, blockId));
                var block = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForRead);
                List<AttributeReference> made = block
                    .Cast<ObjectId>()
                    .Select(id => tr.GetObject(id, OpenMode.ForRead))
                    .OfType<AttributeDefinition>()
                    .Select(definition => Fill(tr, insert, definition))
                    .ToList();
                MText words = made[1].MTextAttribute;
                words.Contents = "changed";
                made[1].MTextAttribute = words;
                insert.Position = new Point3d(5, 5, 0);
                Assert.True(made[0].HasFields);
                tr.Commit();
            });

            string after = StateButTheSeed();
            Assert.NotEqual(before, after);
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }

        [Fact]
        public void BaseMid_IsReadBackAsGiven()
        {
            var text = new DBText { Justify = AttachmentPoint.BaseMid };
            Assert.Equal(
                (AttachmentPoint.BaseMid, TextHorizontalMode.TextMid, TextVerticalMode.TextBase),
                (text.Justify, text.HorizontalMode, text.VerticalMode)
            );
        }
    }
}
