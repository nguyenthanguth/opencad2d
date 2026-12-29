using System;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the review of bundle MS found: a wrapper a tool holds keeps no drawing alive that the tool can no longer
    /// read.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class MsReviewTests : Drawings
    {
        [Fact]
        public void ADrawingDisposedOf_IsNotKeptByAWrapperHeld()
        {
            Line held = ReadAndDispose(out WeakReference drawing);
            Collect();

            Assert.False(drawing.IsAlive, "the wrapper holds the drawing disposed of");
            GC.KeepAlive(held);
        }

        [Fact]
        public void ADrawingUTookAway_IsNotKeptByAWrapperHeld()
        {
            ObjectId first = Append(Db, NewLine(0));
            ObjectId second = Append(Db, NewLine(1));
            var held = new Line[2];
            WeakReference before = ReadBeforeU(first, second, held);

            // The drawing is met again through one wrapper; the other is not read since.
            Assert.Equal(1, held[0].StartPoint.Y);
            Collect();
            bool alive = before.IsAlive;

            GC.KeepAlive(held);
            Assert.False(alive, "the drawing before U is held by a wrapper not read since");
        }

        // A dimension drawn again in place is shown again, at once and after U and REDO, in model space and where a block
        // holds it.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ADimensionChanged_IsDrawnAgainWhereItShows(bool inABlock)
        {
            var dimension = new AlignedDimension(
                new Point3d(0, 0, 0),
                new Point3d(100, 0, 0),
                new Point3d(0, 40, 0),
                "",
                Db.Dimstyle
            );
            ObjectId id;

            if (inABlock)
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "D" };
                ObjectId blockId = blocks.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);
                id = block.AppendEntity(dimension);
                tr.AddNewlyCreatedDBObject(dimension, true);
                var reference = new BlockReference(new Point3d(0, 0, 0), blockId);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(reference);
                tr.AddNewlyCreatedDBObject(reference, true);
                tr.Commit();
            }
            else
            {
                id = Append(Db, dimension);
            }

            double before = Shown();
            string was = StateButTheSeed();
            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                ((Dimension)tr.GetObject(id, OpenMode.ForWrite)).Dimscale = 10;
                tr.Commit();
            });
            double after = Shown();

            Assert.True(after > before + 10, before + " " + after);
            Session.Feed("U");
            Assert.Equal(was, StateButTheSeed());
            Assert.Equal(before, Shown(), 6);
            Session.Feed("REDO");
            Assert.Equal(after, Shown(), 6);
        }

        // Beside M14: two drawings with a transaction each, a copy between them, U of it.
        [Fact]
        public void ACopyFromAnotherDrawingsTransaction_LeavesEachWrapperReadingItsOwnDrawing()
        {
            using var side = new Database(true, true);
            ObjectId there = Append(side, NewLine(7));
            ObjectId here = Append(Db, NewLine(3));
            Line source = null;
            Line kept = null;
            Line copied = null;
            var map = new IdMapping();

            Command(() =>
            {
                using Transaction mine = Db.TransactionManager.StartTransaction();
                using Transaction other = side.TransactionManager.StartTransaction();
                source = (Line)other.GetObject(there, OpenMode.ForRead);
                kept = (Line)mine.GetObject(here, OpenMode.ForRead);
                Assert.Equal(7, source.StartPoint.Y);
                side.WblockCloneObjects(
                    new ObjectIdCollection(new[] { there }),
                    Space(mine, Db, OpenMode.ForRead).ObjectId,
                    map,
                    DuplicateRecordCloning.Ignore,
                    false
                );
                copied = (Line)mine.GetObject(map[there].Value, OpenMode.ForRead);
                Assert.Equal(7, copied.StartPoint.Y);
                Assert.Equal(7, source.StartPoint.Y);
                Assert.Equal(3, kept.StartPoint.Y);
                other.Commit();
                mine.Commit();
            });
            Session.Feed("U");

            Assert.True(copied.IsErased);
            Assert.False(source.IsErased);
            Assert.Equal(7, source.StartPoint.Y);
            Assert.Equal(3, kept.StartPoint.Y);
            Session.Feed("REDO");
            Assert.False(copied.IsErased);
            Assert.Equal(7, copied.StartPoint.Y);
        }

        // Beside M11: a clone of a dimension draws with its original's picture until it is drawn, and then has its own.
        [Fact]
        public void ACloneOfADimensionChanged_LeavesTheOriginalsWrapperItsOwnPicture()
        {
            ObjectId id = Append(
                Db,
                new AlignedDimension(
                    new Point3d(0, 0, 0),
                    new Point3d(100, 0, 0),
                    new Point3d(0, 40, 0),
                    "",
                    Db.Dimstyle
                )
            );
            AlignedDimension original = null;
            AlignedDimension clone = null;

            Command(() =>
            {
                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    original = (AlignedDimension)tr.GetObject(id, OpenMode.ForRead);
                    clone = (AlignedDimension)original.Clone();
                    Space(tr, Db, OpenMode.ForWrite).AppendEntity(clone);
                    tr.AddNewlyCreatedDBObject(clone, true);
                    tr.Commit();
                }

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    ((AlignedDimension)tr.GetObject(clone.ObjectId, OpenMode.ForWrite)).XLine2Point = new Point3d(
                        70,
                        0,
                        0
                    );
                    tr.Commit();
                }
            });

            Assert.NotEqual(original.DimBlockId, clone.DimBlockId);
            Assert.Equal(100, original.Measurement, 6);
            Assert.Equal(70, clone.Measurement, 6);
            Session.Feed("U");
            Assert.True(clone.IsErased);
            Assert.Equal(100, original.Measurement, 6);
            Session.Feed("REDO");
            Assert.Equal(70, clone.Measurement, 6);
            Assert.NotEqual(original.DimBlockId, clone.DimBlockId);
        }

        // An entity brought back is the one the wrapper reads, and a new layout with its viewport is one step.
        [Fact]
        public void ALayoutMadeByATool_IsTakenBackWithItsViewportByOneU()
        {
            string was = StateButTheSeed();
            Command(() =>
            {
                HostApplicationServices.WorkingDatabase = Db;
                LayoutManager.Current.CreateLayout("T");
            });
            Assert.NotEqual(was, StateButTheSeed());
            Session.Feed("U");
            Assert.Equal(was, StateButTheSeed());
        }

        // Read again after it was opened for write, an object is still the inner transaction's to give back.
        [Fact]
        public void AnObjectOpenedForWriteThenReadInside_IsForReadAgainAfterTheInnerAbort()
        {
            ObjectId id = Append(Db, NewLine(0));
            using Transaction outer = Db.TransactionManager.StartTransaction();
            var held = (Line)outer.GetObject(id, OpenMode.ForRead);

            using (Transaction inner = Db.TransactionManager.StartTransaction())
            {
                inner.GetObject(id, OpenMode.ForWrite);
                inner.GetObject(id, OpenMode.ForRead);
                Assert.True(held.IsWriteEnabled);
                inner.Abort();
            }

            Assert.False(held.IsWriteEnabled);
            outer.Commit();
        }

        // The wrapper of the kind before reads nothing of the other object, however often it is asked.
        [Fact]
        public void AnObjectOfAnotherKindInItsPlace_IsRefusedAtEveryRead()
        {
            ObjectId id = Append(Db, NewLine(0));
            Line kept = Line(Db, id);
            string handle = id.Handle.ToString();
            Assert.True(
                Document
                    .ApplyEdit("PUT", new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) }, _ =>
                        Document
                            .FindEntity(handle)
                            .HandOverTo(
                                new DxfCircle(
                                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                                    new GeometryHelper.Geometry.GeoVector3(0, 0, 1),
                                    4
                                ),
                                true,
                                true
                            )
                    )
                    .Succeeded
            );

            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(
                    OpenCAD2D.Runtime.ErrorStatus.NotThatKindOfClass,
                    Assert.Throws<OpenCAD2D.Runtime.Exception>(() => kept.EndPoint).ErrorStatus
                );
            }
        }

        // LAYOUTCREATEVIEWPORT 0 gives a new layout the sheet's viewport alone.
        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 2)]
        public void ANewLayout_HasAViewportOfModelSpaceAsTheVariableSays(int variable, int viewports)
        {
            Command(() =>
            {
                HostApplicationServices.WorkingDatabase = Db;
                Session.Remembered["layoutcreateviewport"] = variable;
                ObjectId made = LayoutManager.Current.CreateLayout("T");
                using Transaction tr = Db.TransactionManager.StartTransaction();
                Assert.Equal(viewports, ((Layout)tr.GetObject(made, OpenMode.ForRead)).GetViewports().Count);
                tr.Commit();
            });
        }

        private double Shown() => Document.GetDisplay(Document.ModelSpace).ExtentsBounds.Height;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Line ReadAndDispose(out WeakReference drawing)
        {
            var side = new Database(true, true);
            ObjectId id = Append(side, NewLine(0));
            Line held = Line(side, id);
            Assert.Equal(10, held.EndPoint.X);
            drawing = new WeakReference(side.Drawing);
            side.Dispose();
            return held;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private WeakReference ReadBeforeU(ObjectId first, ObjectId second, Line[] held)
        {
            held[0] = Line(Db, second);
            held[1] = Line(Db, first);
            Assert.Equal(1, held[0].StartPoint.Y);
            Assert.Equal(0, held[1].StartPoint.Y);
            var before = new WeakReference(Document.Database);

            // U twice takes the drawing back past what is read now; the drawing before is in no list of the document's.
            Command(() => Change(Db, second, line => line.ColorIndex = 1));
            Session.Feed("U");
            Session.Feed("U");
            Session.Feed("REDO");
            return before;
        }

        private static void Collect()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
    }
}
