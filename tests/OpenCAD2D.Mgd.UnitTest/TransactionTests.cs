using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Transactions on a document's drawing: what they keep, what they give back and what one U takes.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class TransactionTests : Drawings
    {
        [Fact]
        public void TheSourceATutorialWrites_DrawsTheLine_AndOneUTakesItBack()
        {
            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var l = new Line(new Point3d(1, 2, 0), new Point3d(30, 40, 0));
                ms.AppendEntity(l);
                tr.AddNewlyCreatedDBObject(l, true);
                tr.Commit();
            }

            var line = Assert.IsType<DxfLine>(Assert.Single(Document.Database.ModelSpace));
            Assert.Equal(30.0, line.EndPoint.X);
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
            Assert.False(Document.CanUndo);
            Assert.True(Document.Redo());
            Assert.Equal(new[] { "LINE" }, Entities());
        }

        [Fact]
        public void ANewEntity_TakesTheCurrentPropertiesOfTheDrawing_ButForWhatWasSet()
        {
            ObjectId layer;

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var table = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var walls = new LayerTableRecord { Name = "Walls" };
                layer = table.Add(walls);
                tr.AddNewlyCreatedDBObject(walls, true);
                tr.Commit();
            }

            Db.Clayer = layer;
            Document.Database.Textsize = 3.5;
            var plain = new DBText { TextString = "a" };
            var own = new Line { Layer = "0", ColorIndex = 3 };
            Assert.Equal(string.Empty, plain.Layer);
            Assert.Equal(0.0, plain.Height);
            Append(Db, plain);
            Append(Db, own);

            var text = Document.Database.ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal("Walls", text.Layer);
            Assert.Equal(3.5, text.Height);
            var line = Document.Database.ModelSpace.OfType<DxfLine>().Single();
            Assert.Equal("0", line.Layer);
            Assert.Equal(3, line.ColorIndex);
        }

        [Theory]
        [InlineData("abort")]
        [InlineData("dispose")]
        [InlineData("throw")]
        public void ATransactionNotCommitted_GivesTheDrawingBackToTheByte(string how)
        {
            ObjectId kept = Append(Db, NewLine(0));
            ObjectId erased = Append(Db, NewLine(1));
            byte[] before = State();
            int steps = Document.UndoneCount;

            try
            {
                using var tr = Db.TransactionManager.StartTransaction();
                var space = Space(tr, Db, OpenMode.ForWrite);
                ((Line)tr.GetObject(kept, OpenMode.ForWrite)).EndPoint = new Point3d(99, 99, 0);
                tr.GetObject(erased, OpenMode.ForWrite).Erase();
                var made = NewLine(2);
                space.AppendEntity(made);
                tr.AddNewlyCreatedDBObject(made, true);
                var unlisted = NewLine(3);
                space.AppendEntity(unlisted);
                var table = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var layer = new LayerTableRecord { Name = "Gone" };
                table.Add(layer);
                tr.AddNewlyCreatedDBObject(layer, true);

                if (how == "throw")
                {
                    throw new InvalidOperationException("half way");
                }

                if (how == "abort")
                {
                    tr.Abort();
                }
            }
            catch (InvalidOperationException) { }

            Assert.Equal(before, State());
            Assert.Equal(steps, Document.UndoneCount);
            Assert.Equal(0, Db.TransactionManager.NumberOfActiveTransactions);

            // The two steps before the transaction are all there is to undo.
            Assert.True(Document.Undo());
            Assert.True(Document.Undo());
            Assert.False(Document.CanUndo);
        }

        [Fact]
        public void AnInnerCommit_IsTakenBackWithAnOuterAbort()
        {
            ObjectId id = Append(Db, NewLine(0));
            byte[] before = State();

            using (var outer = Db.TransactionManager.StartTransaction())
            {
                Append(Db, NewLine(1));
                Change(Db, id, l => l.EndPoint = new Point3d(77, 0, 0));
                outer.Abort();
            }

            Assert.Equal(before, State());
        }

        [Fact]
        public void AnInnerAbort_LeavesWhatTheOuterWrote_AndItsObjectsOpen()
        {
            ObjectId id = Append(Db, NewLine(0));

            using (var outer = Db.TransactionManager.StartTransaction())
            {
                var line = (Line)outer.GetObject(id, OpenMode.ForWrite);
                line.StartPoint = new Point3d(0, 0, 1);

                using (var inner = Db.TransactionManager.StartTransaction())
                {
                    var again = (Line)inner.GetObject(id, OpenMode.ForWrite);
                    Assert.Same(line, again);
                    again.EndPoint = new Point3d(55, 0, 0);
                    inner.Abort();
                }

                Assert.Equal(new Point3d(10, 0, 0), line.EndPoint);
                Assert.True(line.IsWriteEnabled);
                line.ColorIndex = 2;
                outer.Commit();
            }

            var written = Document.Database.ModelSpace.OfType<DxfLine>().Single();
            Assert.Equal(1.0, written.StartPoint.Z);
            Assert.Equal(10.0, written.EndPoint.X);
            Assert.Equal(2, written.ColorIndex);
        }

        [Fact]
        public void InACommand_EveryTransaction_IsOneStep_TheCommands()
        {
            Append(Db, NewLine(0));

            Command(() =>
            {
                Append(Db, NewLine(1));
                ObjectId id = Append(Db, NewLine(2));
                Change(Db, id, l => l.ColorIndex = 1);
                Change(Db, id, l => l.ColorIndex = 5, commit: false);
                Append(Db, NewLine(3));
            });

            Assert.Equal(4, Entities().Count);
            Assert.True(Document.Undo());
            Assert.Single(Entities());
            Assert.True(Document.Redo());
            Assert.Equal(4, Entities().Count);
        }

        [Fact]
        public void ATransactionThatOnlyReads_MakesNoStep_AndTellsOfNothing()
        {
            ObjectId id = Append(Db, NewLine(0));
            int told = 0;
            Document.Changed += (_, _) => told++;
            Assert.True(Document.Undo());
            Assert.True(Document.Redo());
            told = 0;

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Equal(10.0, line.Length);
                tr.Commit();
            }

            Assert.Equal(0, told);
            Assert.True(Document.Undo());
            Assert.False(Document.CanUndo);
        }

        [Fact]
        public void TheOutermostCommit_TellsOfTheChangeOnce()
        {
            ObjectId first = Append(Db, NewLine(0));
            var told = new List<CadDocumentChangedEventArgs>();
            var appended = new List<string>();
            var modified = new List<string>();
            Document.Changed += (_, e) => told.Add(e);
            Document.ObjectAppended += (_, e) => appended.Add(e.Handle);
            Document.ObjectModified += (_, e) => modified.Add(e.Handle);
            Document.Selection.Set(new[] { first.Handle.ToString() });
            ObjectId made;

            using (var outer = Db.TransactionManager.StartTransaction())
            {
                made = Append(Db, NewLine(1));
                Change(Db, first, l => l.ColorIndex = 1);
                Change(Db, first, l => l.ColorIndex = 2);
                Assert.Empty(told);
                outer.Commit();
            }

            Assert.Equal(CadChangeKind.Edit, Assert.Single(told).Kind);
            Assert.Equal(made.Handle.ToString(), Assert.Single(appended));
            Assert.Equal(first.Handle.ToString(), Assert.Single(modified));
            Assert.Single(Document.Selection.Handles);

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(first, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            Assert.Empty(Document.Selection.Handles);
        }

        [Fact]
        public void AnAssociativeDimension_FollowsALineATransactionMoves()
        {
            Command(() => Append(Db, new Line(new Point3d(0, 0, 0), new Point3d(100, 0, 0))));
            Session.Feed("DIMLINEAR");
            Session.Feed(string.Empty);
            Session.Feed("50,0");
            Session.Feed("50,20");
            var dimension = Assert.Single(Document.Database.ModelSpace.OfType<DxfDimension>());
            var id = Db.GetObjectId(
                false,
                new Handle(Convert.ToInt64(Document.Database.ModelSpace.First().Handle, 16)),
                0
            );

            Change(Db, id, l => l.EndPoint = new Point3d(250, 0, 0));

            // The dimension is tied to the line it was picked by (DIMASSOC 2).
            dimension = Assert.Single(Document.Database.ModelSpace.OfType<DxfDimension>());
            Assert.Equal(250.0, dimension.Measurement, 6);
        }

        [Fact]
        public void ATransactionLeftOpen_IsPartOfTheCommandsStep_AndUStillWorks()
        {
            Transaction left = null;

            Command(() =>
            {
                left = Db.TransactionManager.StartTransaction();
                var line = NewLine(0);
                Space(left, Db, OpenMode.ForWrite).AppendEntity(line);
                left.AddNewlyCreatedDBObject(line, true);
            });

            // As AutoCAD 2021: still open, what it drew shown, and committed later.
            Assert.Equal(1, Db.TransactionManager.NumberOfActiveTransactions);
            Assert.Single(Entities());
            Assert.True(Document.CanUndo);
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
            left.Commit();
            Assert.Equal(0, Db.TransactionManager.NumberOfActiveTransactions);
        }

        [Fact]
        public void UIsRefused_WhileATransactionHasWritten_AndTakesItOnceCommitted()
        {
            Append(Db, NewLine(0));

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var line = NewLine(1);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                Assert.False(Document.Undo());
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.Single(Entities());
        }

        [Fact]
        public void AGroupCancelledAroundATransaction_TakesItsWritesBack()
        {
            byte[] before = State();
            Document.BeginGroup("OUTER");
            var tr = Db.TransactionManager.StartTransaction();
            var line = NewLine(0);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            Document.CancelGroup();

            Assert.Equal(before, State());
            tr.Dispose();
            Assert.Equal(before, State());
            Assert.False(Document.CanUndo);
        }

        [Fact]
        public void EraseAndBringBack()
        {
            ObjectId id = Append(Db, NewLine(0));

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var line = tr.GetObject(id, OpenMode.ForWrite);
                line.Erase();
                Assert.True(line.IsErased);
                Assert.True(id.IsValid);
                line.Erase();
                tr.Commit();
            }

            Assert.True(id.IsErased);
            Assert.Empty(Entities());
            Assert.True(Db.TryGetObjectId(id.Handle, out ObjectId same));
            Assert.Equal(id, same);

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(
                    ErrorStatus.WasErased,
                    Assert.Throws<Exception>(() => tr.GetObject(id, OpenMode.ForRead)).ErrorStatus
                );
                tr.GetObject(id, OpenMode.ForWrite, true).Erase(false);
                tr.Commit();
            }

            Assert.False(id.IsErased);
            Assert.Single(Entities());
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
            Assert.True(Document.Undo());
            Assert.Single(Entities());
        }

        [Fact]
        public void AnIdAndItsOldWrapper_SayErasedAfterU_AndLiveAgainAfterRedo()
        {
            ObjectId id = Append(Db, NewLine(7));
            Line old = Line(Db, id);

            Assert.True(Document.Undo());
            Assert.True(id.IsValid);
            Assert.True(id.IsErased);
            Assert.True(old.IsErased);
            Assert.Equal(7.0, old.StartPoint.Y);

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(
                    ErrorStatus.WasErased,
                    Assert.Throws<Exception>(() => tr.GetObject(id, OpenMode.ForRead)).ErrorStatus
                );
            }

            Assert.True(Document.Redo());
            Assert.False(id.IsErased);
            Assert.False(old.IsErased);
            Assert.Equal(7.0, old.StartPoint.Y);
            Assert.True(Document.Undo());

            // AutoCAD gives no handle twice.
            Assert.True(Append(Db, NewLine(8)) > id);
        }

        [Fact]
        public void AnEntityOfAnAbortedTransaction_IsErased_ReadsStill_AndItsHandleIsNotGivenAgain()
        {
            Append(Db, NewLine(0));
            var born = NewLine(200);
            ObjectId id;

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(born);
                tr.AddNewlyCreatedDBObject(born, true);
                id = born.ObjectId;
            }

            Assert.True(id.IsValid);
            Assert.True(id.IsErased);
            Assert.Equal(200.0, born.StartPoint.Y);

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(
                    ErrorStatus.WasErased,
                    Assert.Throws<Exception>(() => tr.GetObject(id, OpenMode.ForRead)).ErrorStatus
                );
                Assert.Equal(200.0, ((Line)tr.GetObject(id, OpenMode.ForRead, true)).EndPoint.Y);
            }

            Assert.True(Append(Db, NewLine(1)) > id);
        }

        [Fact]
        public void AWrapperOfAnEndedTransaction_Reads_AndIsNotWritten()
        {
            ObjectId id = Append(Db, NewLine(0));
            Line line;

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                tr.Commit();
            }

            Assert.False(line.IsWriteEnabled);
            Assert.False(line.IsReadEnabled);
            Assert.Equal(10.0, line.EndPoint.X);
            Assert.Equal(
                ErrorStatus.NotOpenForWrite,
                Assert.Throws<Exception>(() => line.EndPoint = new Point3d(1, 1, 0)).ErrorStatus
            );
        }

        [Fact]
        public void OpenModes_AnswerAsAutoCadDoes()
        {
            ObjectId id = Append(Db, NewLine(0));

            using var tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForRead);
            Refused(ErrorStatus.NotOpenForWrite, () => line.ColorIndex = 1);
            Refused(ErrorStatus.WasNotOpenForWrite, line.DowngradeOpen);
            line.UpgradeOpen();
            line.UpgradeOpen();
            line.DowngradeOpen();
            Assert.True(line.IsWriteEnabled);
            Assert.Equal(1, tr.NumberOfOpenedObjects);
        }

        [Fact]
        public void EndingOutOfTurn_IsInvalid()
        {
            var outer = Db.TransactionManager.StartTransaction();
            var inner = Db.TransactionManager.StartTransaction();
            Assert.Equal(2, Db.TransactionManager.NumberOfActiveTransactions);
            Assert.Same(inner, Db.TransactionManager.TopTransaction);
            Assert.Throws<InvalidOperationException>(outer.Commit);
            inner.Commit();
            Assert.Throws<InvalidOperationException>(inner.Commit);
            Assert.Throws<InvalidOperationException>(inner.Abort);
            Assert.Throws<InvalidOperationException>(() => inner.GetObject(Db.BlockTableId, OpenMode.ForRead));
            outer.Dispose();
            outer.Dispose();
            Assert.Null(Db.TransactionManager.TopTransaction);
            Refused(ErrorStatus.NoActiveTransactions, () =>
                Db.TransactionManager.GetObject(Db.BlockTableId, OpenMode.ForRead)
            );
            Assert.Throws<NullReferenceException>(() => Db.BlockTableId.GetObject(OpenMode.ForRead));
        }

        [Fact]
        public void ALockedLayer_IsOpenedForWrite_OnlyWhenForced()
        {
            ObjectId id = Append(Db, NewLine(0));
            Document.Database.LayerTable["0"].IsLocked = true;

            using var tr = Db.TransactionManager.StartTransaction();
            Refused(ErrorStatus.OnLockedLayer, () => tr.GetObject(id, OpenMode.ForWrite));
            var line = (Line)tr.GetObject(id, OpenMode.ForRead);
            Refused(ErrorStatus.OnLockedLayer, line.UpgradeOpen);
            ((Line)tr.GetObject(id, OpenMode.ForWrite, false, true)).EndPoint = new Point3d(3, 0, 0);
            var another = NewLine(1);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(another);
            tr.Commit();
            Assert.Equal(2, Entities().Count);
        }

        [Fact]
        public void ValuesAutoCadRefuses_AreRefusedWithItsStatus()
        {
            ObjectId id = Append(Db, NewLine(0));
            Refused(ErrorStatus.KeyNotFound, () => new Line().Layer = "nothere");
            Refused(ErrorStatus.InvalidIndex, () => new Line().ColorIndex = 300);
            Refused(ErrorStatus.DegenerateGeometry, () => new Circle().Radius = 0);
            // AutoCAD 2021 makes a circle of radius 0 of one below 0 (measured in accoreconsole).
            Assert.Equal(0.0, new Circle(Point3d.Origin, Vector3d.ZAxis, -1).Radius);
            Refused(ErrorStatus.InvalidInput, () => new DBText().Height = 0);
            Refused(ErrorStatus.InvalidInput, () => new DBText().WidthFactor = 0);
            Assert.Equal(257, new Line().ColorIndex);

            using var tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
            Refused(ErrorStatus.KeyNotFound, () => line.Linetype = "nothere");
            Refused(ErrorStatus.NegativeValueNotAllowed, () => line.LinetypeScale = -1);
            Refused(ErrorStatus.InvalidIndex, () => line.ColorIndex = -1);
            Refused(ErrorStatus.NullObjectId, () => line.LayerId = ObjectId.Null);
            Refused(ErrorStatus.NotThatKindOfClass, () => line.LayerId = id);
            Refused(ErrorStatus.NullObjectId, () => tr.GetObject(ObjectId.Null, OpenMode.ForRead));
            Refused(ErrorStatus.NotNewlyCreated, () => tr.AddNewlyCreatedDBObject(line, true));
            Refused(ErrorStatus.UnknownHandle, () => Db.GetObjectId(false, new Handle(0xFFFFFF), 0));
            Assert.False(Db.TryGetObjectId(new Handle(0xFFFFFF), out ObjectId none));
            Assert.True(none.IsNull);
        }

        [Fact]
        public void Identity()
        {
            ObjectId id = Append(Db, NewLine(0));
            Assert.False(id.IsNull);
            Assert.True(id.IsValid);
            Assert.Equal("AcDbLine", id.ObjectClass.Name);
            Assert.Equal("LINE", id.ObjectClass.DxfName);
            Assert.Same(Db, id.Database);
            Assert.Equal(id, Db.GetObjectId(false, id.Handle, 0));
            Assert.Equal("FF", new Handle(255).ToString());
            Assert.True(default(ObjectId).IsNull);
            Assert.False(default(ObjectId).IsValid);
            Assert.True(ObjectId.Null.IsErased);
            Assert.Equal("AcRxObject", ObjectId.Null.ObjectClass.Name);
            Assert.Equal("AcDbBlockTable", Db.BlockTableId.ObjectClass.Name);
            Assert.Equal("AcDbLayerTableRecord", Db.LayerZero.ObjectClass.Name);

            using var tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForRead);
            Assert.Same(line, tr.GetObject(id, OpenMode.ForRead));
            Assert.Same(line, id.GetObject(OpenMode.ForRead));
            var space = Space(tr, Db, OpenMode.ForRead);
            Assert.Equal(space.ObjectId, line.OwnerId);
            Assert.Equal(space.ObjectId, line.BlockId);
            Assert.Equal(Db.BlockTableId, space.OwnerId);
        }

        [Fact]
        public void Tables()
        {
            using var tr = Db.TransactionManager.StartTransaction();
            var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForRead);
            var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
            Refused(ErrorStatus.KeyNotFound, () => layers.Has("x").ToString().Length.ToString().Equals(layers["x"]));
            Refused(ErrorStatus.NotOpenForWrite, () => layers.Add(new LayerTableRecord { Name = "A" }));
            Assert.False(layers.Has(string.Empty));
            Assert.False(layers.Has((string)null));
            Assert.True(blocks.Has("*model_space"));
            layers.UpgradeOpen();
            var a = new LayerTableRecord { Name = "A", IsOff = true };
            ObjectId added = layers.Add(a);
            tr.AddNewlyCreatedDBObject(a, true);
            Assert.True(layers.Has("a"));
            Assert.True(layers.Has(added));
            Refused(ErrorStatus.DuplicateRecordName, () => layers.Add(new LayerTableRecord { Name = "a" }));
            Refused(ErrorStatus.InvalidInput, () => new LayerTableRecord().Name = "a<b");
            a.IsLocked = true;
            a.IsPlottable = false;
            a.Description = "words";
            Assert.True(a.IsOff && a.IsLocked);
            Refused(ErrorStatus.DuplicateRecordName, () => a.Name = "0");
            var zero = (LayerTableRecord)tr.GetObject(Db.LayerZero, OpenMode.ForWrite);
            Refused(ErrorStatus.InvalidInput, () => zero.Name = "z");
            Refused(ErrorStatus.CannotBeErasedByCaller, zero.Erase);
            Refused(ErrorStatus.InvalidLayer, () => zero.IsFrozen = true);
            var names = new List<string>();

            foreach (ObjectId id in layers)
            {
                names.Add(((LayerTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name);
            }

            Assert.Equal(new[] { "0", "A" }, names);

            blocks.UpgradeOpen();
            var block = new BlockTableRecord { Name = "B1" };
            blocks.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            var inside = NewLine(0);
            block.AppendEntity(inside);
            tr.AddNewlyCreatedDBObject(inside, true);
            Assert.Equal(block.ObjectId, inside.OwnerId);
            Assert.False(block.IsLayout);
            Assert.Equal(inside.ObjectId, Assert.Single(block.Cast<ObjectId>()));
            tr.Commit();

            Assert.Empty(Entities());
            Assert.True(Document.Database.BlockTable.Has("B1"));
            Assert.True(Document.Undo());
            Assert.False(Document.Database.BlockTable.Has("B1"));
            Assert.False(Document.Database.LayerTable.Has("A"));
        }

        // AutoCAD 2021 (accoreconsole, 2026-12-29): only disabling the flush is refused outside a Transaction of the drawing,
        // where an OpenCloseTransaction does not count.
        [Fact]
        public void GraphicsFlush_IsTakenAndDoesNothing_DisablingItNeedsATransaction()
        {
            Append(Db, NewLine(0));
            byte[] before = State();
            var manager = (OpenCAD2D.ApplicationServices.TransactionManager)Db.TransactionManager;

            Db.TransactionManager.QueueForGraphicsFlush();
            manager.FlushGraphics();
            manager.EnableGraphicsFlush(true);
            Refused(ErrorStatus.NoActiveTransactions, () => manager.EnableGraphicsFlush(false));
            using (Db.TransactionManager.StartOpenCloseTransaction())
            {
                Refused(ErrorStatus.NoActiveTransactions, () => manager.EnableGraphicsFlush(false));
            }

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                manager.EnableGraphicsFlush(false);
                manager.FlushGraphics();
                Db.TransactionManager.QueueForGraphicsFlush();
                manager.EnableGraphicsFlush(true);
                tr.Commit();
            }

            Assert.Equal(0, Db.TransactionManager.NumberOfActiveTransactions);
            Assert.Equal(before, State());
        }

        [Fact]
        public void AnOpenCloseTransaction_IsNotCounted_AndAbortsAsAnother()
        {
            ObjectId id = Append(Db, NewLine(0));
            byte[] before = State();

            using (var tr = Db.TransactionManager.StartOpenCloseTransaction())
            {
                Assert.Equal(0, Db.TransactionManager.NumberOfActiveTransactions);
                Assert.Null(Db.TransactionManager.TopTransaction);
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
                line.StartPoint = new Point3d(9, 9, 0);
                line.DowngradeOpen();
                Assert.False(line.IsWriteEnabled);
            }

            Assert.Equal(before, State());
        }

        [Fact]
        public void OpenAndClose_KeepWhatWasWritten_CancelTakesItBack()
        {
            ObjectId id = Append(Db, NewLine(0));
            var line = (Line)id.Open(OpenMode.ForWrite);
            Refused(ErrorStatus.WasOpenForWrite, () => id.Open(OpenMode.ForWrite));
            line.StartPoint = new Point3d(7, 7, 0);
            line.Close();
            Assert.Throws<NullReferenceException>(() => line.StartPoint);

            var second = (Line)id.Open(OpenMode.ForWrite);
            second.StartPoint = new Point3d(6, 6, 0);
            second.Cancel();
            Assert.Equal(7.0, Line(Db, id).StartPoint.X);

            using (var third = (Line)id.Open(OpenMode.ForWrite))
            {
                third.StartPoint = new Point3d(4, 4, 0);
            }

            var read = id.Open(OpenMode.ForRead);
            Refused(ErrorStatus.WasOpenForRead, () => id.Open(OpenMode.ForWrite));
            read.Close();
            Assert.True(Document.Undo());
            Assert.Equal(7.0, Line(Db, id).StartPoint.X);
            Assert.True(Document.Undo());
            Assert.Equal(0.0, Line(Db, id).StartPoint.X);
        }

        [Fact]
        public void AnEntityOfAnOwner_IsNotOpenedForWrite()
        {
            ObjectId id = Append(Db, NewLine(0));
            // An entity of an owner that is not there is read-only.
            new CadOwnerTag("Nobody", "1").WriteTo(Document.Database.ModelSpace.First());

            using var tr = Db.TransactionManager.StartTransaction();
            Refused(ErrorStatus.NotAllowedForThisProxy, () => tr.GetObject(id, OpenMode.ForWrite));
        }

        [Fact]
        public void AnAbortInsideACommand_GivesBackWhatTheCommandHadDrawn_ToTheByte()
        {
            byte[] drawn = null;
            byte[] after = null;

            Command(() =>
            {
                ObjectId id = Append(Db, NewLine(0));
                drawn = State();

                using (var tr = Db.TransactionManager.StartTransaction())
                {
                    ((Line)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = 4;
                    var line = NewLine(1);
                    Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
                    tr.AddNewlyCreatedDBObject(line, true);
                }

                after = State();
            });

            Assert.Equal(drawn, after);
            Assert.True(Document.Undo());
            Assert.Empty(Entities());
        }

        [Fact]
        public void AnEditMadeInsideATransactionOfACommand_GoesBackWithItsAbort()
        {
            Command(() =>
            {
                using var tr = Db.TransactionManager.StartTransaction();
                Document.ApplyEdit("LINE", null, s => s.Append(Document.ModelSpace, new DxfLine()));
                Assert.Single(Entities());
            });

            Assert.Empty(Entities());
        }

        [Fact]
        public void ATransactionLeftOpenOutsideACommand_HoldsNoUndoStepAfterAnotherEdit()
        {
            var left = Db.TransactionManager.StartTransaction();
            Document.ApplyEdit("LINE", null, s => s.Append(Document.ModelSpace, new DxfLine()));

            Assert.True(Document.CanUndo);
            left.Dispose();
            Assert.Single(Entities());
        }

        [Fact]
        public void AHandlerOfAnEvent_ReadsThroughATransaction_AndIsRefusedAWrite()
        {
            ObjectId id = Append(Db, NewLine(0));
            var seen = new List<object>();
            Document.ObjectModified += (_, _) =>
            {
                using var tr = Db.TransactionManager.StartTransaction();
                seen.Add(((Line)tr.GetObject(id, OpenMode.ForRead)).ColorIndex);
                var line = (Line)tr.GetObject(id, OpenMode.ForWrite);

                try
                {
                    line.ColorIndex = 6;
                }
                catch (InvalidOperationException)
                {
                    seen.Add("refused");
                }
            };

            Change(Db, id, l => l.ColorIndex = 3);

            Assert.Equal(new object[] { 3, "refused" }, seen);
            Assert.Equal(3, Line(Db, id).ColorIndex);
        }

        [Fact]
        public void AnErasedEntity_IsStillErased_AfterTheDrawingIsReadBack()
        {
            ObjectId erased = Append(Db, NewLine(0));

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(erased, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            using (var tr = Db.TransactionManager.StartTransaction())
            {
                var line = NewLine(9);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
            }

            Append(Db, NewLine(10));
            Assert.True(erased.IsErased);
            Assert.Equal(0.0, Line(Db, erased).StartPoint.Y);
        }

        [Fact]
        public void ATransparentZoom_WhileACommandWaitsInsideATransaction_LeavesItsAbortWhole()
        {
            Session.Start(new CadCommand("TOOL", _ => Asking()));
            Session.Feed("'ZOOM");
            Session.Feed("W");
            Session.Feed("0,0");
            Session.Feed("50,50");
            Assert.True(Session.IsRunning);
            Session.Feed("1,1");

            Assert.False(Session.IsRunning);
            Assert.Empty(Entities());

            IEnumerable<CadPrompt> Asking()
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var line = NewLine(0);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                yield return CadPrompt.ForPoint("Point");
                tr.Abort();
            }
        }

        private static void Refused(ErrorStatus status, Action call) =>
            Assert.Equal(status, Assert.Throws<Exception>(call).ErrorStatus);

        private static void Refused(ErrorStatus status, Func<object> call) =>
            Assert.Equal(status, Assert.Throws<Exception>(call).ErrorStatus);
    }
}
