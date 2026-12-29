using System;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A wrapper keeps the object it found (bundle MS): each way another object may come to stand behind the handle, and
    /// the wrapper reads that one.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class MsTests : Drawings
    {
        // What a command of the app does, as FILLET: another object takes the place of the one under the handle.
        private void HandOver(ObjectId id, DxfEntity made)
        {
            string handle = id.Handle.ToString();
            CadEditResult done = Document.ApplyEdit(
                "PUT",
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) },
                _ => Document.FindEntity(handle).HandOverTo(made, true, true)
            );
            Assert.True(done.Succeeded, done.Message);
        }

        private static DxfLine Longer(double length) =>
            new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(length, 0, 0));

        [Fact]
        public void AnObjectACommandPutsInAnothersPlace_IsWhatItsWrappersAndItsIdRead()
        {
            ObjectId id = Append(Db, NewLine(0));
            Line kept = Line(Db, id);
            Assert.Equal(10, kept.EndPoint.X);

            HandOver(id, Longer(25));

            Assert.Equal(25, kept.EndPoint.X);
            Assert.Equal(25, Line(Db, id).EndPoint.X);
        }

        [Fact]
        public void AnObjectPutInAnothersPlaceWhileATransactionHoldsIt_IsReadAndWritten()
        {
            ObjectId id = Append(Db, NewLine(0));

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var held = (Line)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Equal(10, held.EndPoint.X);
            HandOver(id, Longer(25));

            Assert.Equal(25, held.EndPoint.X);
            held.ColorIndex = 3;
            Assert.Equal(3, Document.FindEntity(id.Handle.ToString()).ColorIndex);
            Assert.Same(held, tr.GetObject(id, OpenMode.ForRead));
            tr.Commit();
        }

        [Fact]
        public void AnObjectOfAnotherKindPutInItsPlace_IsNotReadByTheWrapperOfTheKindBefore()
        {
            ObjectId id = Append(Db, NewLine(0));
            Transaction first = Db.TransactionManager.StartTransaction();
            var kept = (Line)first.GetObject(id, OpenMode.ForWrite);
            Assert.Equal(10, kept.EndPoint.X);

            HandOver(id, new DxfCircle(new GeoPoint3(1, 2, 0), new GeoVector3(0, 0, 1), 4));

            Exception refused = Assert.Throws<Exception>(() => kept.EndPoint);
            Assert.Equal(ErrorStatus.NotThatKindOfClass, refused.ErrorStatus);
            Assert.Equal(
                ErrorStatus.NotThatKindOfClass,
                Assert.Throws<Exception>(() => kept.ColorIndex = 1).ErrorStatus
            );
            first.Commit();
            first.Dispose();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(4, ((Circle)tr.GetObject(id, OpenMode.ForRead)).Radius);
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.Equal(10, kept.EndPoint.X);
        }

        [Fact]
        public void AnInsertAuditWritesAnewAsAText_IsNotReadByItsWrapper()
        {
            // A block that inserts itself, which AUDIT answers by writing a TEXT where the INSERT is.
            var drawing = new DxfDatabase("AC1032");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            drawing.BlockTable.Add(inner);
            drawing.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            var saved = new System.IO.MemoryStream();
            drawing.Save(saved);
            string text = System.Text.Encoding.Latin1.GetString(saved.ToArray());
            int at = text.LastIndexOf("\nINNER", StringComparison.Ordinal);
            text = text.Substring(0, at) + "\nOUTER" + text.Substring(at + 6);
            CadDocument document = CadDocument.From(
                DxfDatabase.Open(new System.IO.MemoryStream(System.Text.Encoding.Latin1.GetBytes(text)))
            );
            Database db = DatabaseServices.Database.Of(document);
            using Transaction tr = db.TransactionManager.StartTransaction();
            var blocks = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            ObjectId id = ((BlockTableRecord)tr.GetObject(blocks["OUTER"], OpenMode.ForRead)).Cast<ObjectId>().Single();
            var insert = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal("OUTER", insert.Name);

            document.Database.Audit(true);

            Assert.IsType<DxfDBText>(document.Database.GetObject(id.Handle.ToString()));
            Assert.Equal(ErrorStatus.NotThatKindOfClass, Assert.Throws<Exception>(() => insert.Name).ErrorStatus);
            Assert.Equal("AcDbText", id.ObjectClass.Name);
            tr.Commit();
        }

        [Fact]
        public void AWrapperKeptThroughUndoAndRedo_ReadsTheDrawingAsItIsThen()
        {
            ObjectId id = Append(Db, NewLine(0));
            Change(Db, id, line => line.ColorIndex = 2);
            Line kept = Line(Db, id);
            Assert.Equal(2, kept.ColorIndex);

            Assert.True(Document.Undo());
            Assert.Equal(256, kept.ColorIndex);
            Assert.True(Document.Undo());
            Assert.True(kept.IsErased);
            Assert.True(Document.Redo());
            Assert.True(Document.Redo());
            Assert.Equal(2, kept.ColorIndex);
        }

        [Fact]
        public void AWrapperReadInAnAbortedTransaction_ReadsWhatWasThereBefore()
        {
            ObjectId id = Append(Db, NewLine(0));
            Line kept;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                kept = (Line)tr.GetObject(id, OpenMode.ForWrite);
                kept.ColorIndex = 4;
                Assert.Equal(4, kept.ColorIndex);
                tr.Abort();
            }

            Assert.Equal(256, kept.ColorIndex);
        }

        [Fact]
        public void AWrapperOfABackgroundDrawingReadFromAFile_ReadsTheFiles()
        {
            var file = new DxfDatabase("AC1032");
            ((DxfLayerTableRecord)file.LayerTable["0"]).Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ms-read-" + Guid.NewGuid() + ".dxf");
            file.Save(path);

            try
            {
                var db = new Database(true, true);
                LayerTableRecord kept;

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    kept = (LayerTableRecord)tr.GetObject(db.LayerZero, OpenMode.ForRead);
                    Assert.Equal(7, kept.Color.ColorIndex);
                    tr.Commit();
                }

                db.DxfIn(path, null);
                Assert.Equal(1, kept.Color.ColorIndex);
                db.Dispose();
                Assert.Equal(ErrorStatus.NotInDatabase, Assert.Throws<Exception>(() => kept.Color).ErrorStatus);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void AThreadTheToolStarted_IsStillRefusedWhatItsWrapperKept()
        {
            ObjectId id = Append(Db, NewLine(0));
            Line kept = Line(Db, id);
            Assert.Equal(10, kept.EndPoint.X);
            System.Exception thrown = null;
            var other = new Thread(() =>
            {
                try
                {
                    _ = kept.EndPoint;
                }
                catch (System.Exception refused)
                {
                    thrown = refused;
                }
            });

            other.Start();
            other.Join();

            Assert.IsType<InvalidOperationException>(thrown);
            Assert.Equal(10, kept.EndPoint.X);
        }

        [Theory]
        [InlineData("line", "line", ErrorStatus.NotApplicable)]
        [InlineData("line", "arc", ErrorStatus.InvalidInput)]
        [InlineData("arc", "line", ErrorStatus.InvalidInput)]
        [InlineData("ellipse", "line", ErrorStatus.InvalidInput)]
        [InlineData("circle", "line", ErrorStatus.NotApplicable)]
        [InlineData("closed", "line", ErrorStatus.NotApplicable)]
        public void AJoinThatDoesNotJoin_IsRefusedAsAutoCad2021Refuses(string first, string second, ErrorStatus status)
        {
            Curve one = Made(first, 0);
            Curve other = Made(second, 37);
            Append(Db, one);
            Append(Db, other);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var curve = (Curve)tr.GetObject(one.ObjectId, OpenMode.ForWrite);
            var far = (Curve)tr.GetObject(other.ObjectId, OpenMode.ForRead);

            Assert.Equal(status, Assert.Throws<Exception>(() => curve.JoinEntity(far)).ErrorStatus);
            Assert.Equal(status, Assert.Throws<Exception>(() => curve.JoinEntities(new Entity[] { far })).ErrorStatus);
            tr.Commit();
        }

        private static Curve Made(string kind, double y)
        {
            switch (kind)
            {
                case "arc":
                    return new Arc(new Point3d(5, y, 0), 5, 0, Math.PI);
                case "circle":
                    return new Circle(new Point3d(5, y, 0), Vector3d.ZAxis, 5);
                case "ellipse":
                    return new Ellipse(new Point3d(5, y, 0), Vector3d.ZAxis, new Vector3d(5, 0, 0), 0.5, 0, Math.PI);
                case "closed":
                    var closed = new Polyline();
                    closed.AddVertexAt(0, new Point2d(0, y), 0, 0, 0);
                    closed.AddVertexAt(1, new Point2d(10, y), 0, 0, 0);
                    closed.AddVertexAt(2, new Point2d(10, y + 5), 0, 0, 0);
                    closed.Closed = true;
                    return closed;
                default:
                    return NewLine(y);
            }
        }

        [Fact]
        public void SetDatabaseDefaults_GivesATextTheCurrentStyleAndHeight()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var styles = (TextStyleTable)tr.GetObject(Db.TextStyleTableId, OpenMode.ForWrite);
                var style = new TextStyleTableRecord { Name = "S7", XScale = 0.7 };
                ObjectId made = styles.Add(style);
                tr.AddNewlyCreatedDBObject(style, true);
                Db.Textstyle = made;
                Db.Textsize = 4;
                tr.Commit();
            }

            var text = new DBText();
            var paragraph = new MText();
            var given = new DBText { Height = 7 };
            text.SetDatabaseDefaults(Db);
            paragraph.SetDatabaseDefaults(Db);
            given.SetDatabaseDefaults(Db);

            Assert.Equal(("S7", 4.0, 1.0), (text.TextStyleName, text.Height, text.WidthFactor));
            Assert.Equal(("S7", 4.0), (paragraph.TextStyleName, paragraph.TextHeight));
            Assert.Equal(("S7", 7.0), (given.TextStyleName, given.Height));

            // What was given stays at the append, though the current text size is another by then.
            Db.Textsize = 9;
            Append(Db, text);
            Assert.Equal(4.0, text.Height);
        }

        [Fact]
        public void RaysAndSplinesAtASlantToThePlane_AreMetWhereTheyAppearTo()
        {
            var ray = new Ray { BasePoint = new Point3d(0, 0, 0), UnitDir = new Vector3d(1, 0, 1).GetNormal() };
            var across = new Line(new Point3d(5, -5, 100), new Point3d(5, 5, 100));
            var spline = new Spline(new Point3dCollection { new Point3d(0, 2, 0), new Point3d(10, 2, 8) }, 3, 0.0);
            var found = new Point3dCollection();
            var onSpline = new Point3dCollection();
            var plane = new Plane(Point3d.Origin, Vector3d.ZAxis);

            ray.IntersectWith(across, Intersect.OnBothOperands, plane, found, IntPtr.Zero, IntPtr.Zero);
            spline.IntersectWith(across, Intersect.OnBothOperands, plane, onSpline, IntPtr.Zero, IntPtr.Zero);

            // On the object asked, not on the plane, as AutoCAD 2021 gives them.
            Assert.Equal(5, found.Cast<Point3d>().Single().X, 6);
            Assert.Equal(5, found[0].Z, 6);
            Assert.Equal(4, onSpline.Cast<Point3d>().Single().Z, 6);
        }

        [Fact]
        public void ANewLayout_HasItsViewportOfModelSpaceAfterTheSheets()
        {
            Append(Db, NewLine(0));
            LayoutManager layouts = LayoutManager.Current;
            layouts.CreateLayout("Made");
            layouts.CurrentLayout = "Made";

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var layout = (Layout)tr.GetObject(layouts.GetLayoutId("Made"), OpenMode.ForRead);
            ObjectIdCollection viewports = layout.GetViewports();
            Assert.Equal(2, viewports.Count);
            var second = (Viewport)tr.GetObject(viewports[1], OpenMode.ForRead);
            Assert.True(second.On);
            Assert.True(second.Width > 0 && second.Height > 0);
            Assert.Equal(5.0, second.ViewCenter.X, 6);
            tr.Commit();
        }

        [Fact]
        public void AnObjectUTookAway_DoesNotExchangeItsId()
        {
            ObjectId first = Append(Db, NewLine(0));
            ObjectId second = Append(Db, NewLine(5));
            Line gone = Line(Db, second);
            Assert.Equal(10, gone.EndPoint.X);
            Assert.True(Document.Undo());

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(first, OpenMode.ForWrite);
            Assert.Equal(
                ErrorStatus.WasErased,
                Assert.Throws<Exception>(() => line.SwapIdWith(second, true, true)).ErrorStatus
            );
            tr.Commit();
        }

        [Fact]
        public void AnAppendedObject_IsWhatItsWrapperReadsAndSoIsItsSwappedPlaceAfterAnAbort()
        {
            var line = NewLine(0);
            ObjectId id = Append(Db, line);
            ObjectId circle = Append(Db, new Circle(new Point3d(0, 0, 0), Vector3d.ZAxis, 4));
            Line kept = Line(Db, id);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var open = (Line)tr.GetObject(id, OpenMode.ForWrite);
                open.SwapIdWith(circle, true, true);
                Assert.Equal(circle, open.ObjectId);
                open.ColorIndex = 3;
                Assert.Equal(3, open.ColorIndex);
                tr.Abort();
                Assert.Equal(id, open.ObjectId);
                Assert.Equal(256, open.ColorIndex);
            }

            Assert.Equal(256, line.ColorIndex);
            Assert.Equal(10, kept.EndPoint.X);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LayersWrittenOneByOne_AreOneStepThatGivesEveryOneBack(bool outerWritesFirst)
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);

                foreach (string name in new[] { "A", "B", "C" })
                {
                    var layer = new LayerTableRecord { Name = name };
                    layers.Add(layer);
                    tr.AddNewlyCreatedDBObject(layer, true);
                }

                tr.Commit();
            }

            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForRead);
                void Lock(Transaction of, string name) =>
                    ((LayerTableRecord)of.GetObject(layers[name], OpenMode.ForWrite)).IsLocked = true;

                if (outerWritesFirst)
                {
                    Lock(tr, "A");
                }

                using (Transaction inner = Db.TransactionManager.StartTransaction())
                {
                    Lock(inner, "B");
                    inner.Abort();
                }

                Lock(tr, "A");
                Lock(tr, "C");
                tr.Commit();
            }

            Assert.Equal(new[] { "A", "C" }, Locked());
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(new[] { "A", "C" }, Locked());
        }

        [Fact]
        public void ATableWrittenAfterAnAbortTookItsRecordAway_IsStillToldOf()
        {
            ObjectId line = Append(Db, NewLine(0));
            var told = new System.Collections.Generic.List<CadEditRecordKind>();
            Document.Changed += (_, e) => told.AddRange(e.Records.Select(record => record.Kind));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var zero = (LayerTableRecord)tr.GetObject(Db.LayerZero, OpenMode.ForWrite);

                using (Transaction inner = Db.TransactionManager.StartTransaction())
                {
                    ((LayerTableRecord)inner.GetObject(Db.LayerZero, OpenMode.ForWrite)).IsLocked = true;
                    inner.Abort();
                }

                ((Line)tr.GetObject(line, OpenMode.ForWrite)).ColorIndex = 2;
                zero = (LayerTableRecord)tr.GetObject(Db.LayerZero, OpenMode.ForWrite);
                zero.IsOff = true;
                tr.Commit();
            }

            Assert.Contains(CadEditRecordKind.TableChanged, told);
        }

        // One that does not stand would be looked up at every member: right, and as slow as before.
        [Fact]
        public void EveryObjectOfADrawing_StandsForItsRecordSoThatItIsKept()
        {
            ObjectId line = Append(Db, NewLine(0));
            var polyline = new Polyline3d(
                Poly3dType.SimplePoly,
                new Point3dCollection { Point3d.Origin, new Point3d(1, 1, 1) },
                false
            );
            Append(Db, polyline);
            LayoutManager.Current.CreateLayout("Made");
            var slow = new System.Collections.Generic.List<string>();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            ((DBObject)tr.GetObject(line, OpenMode.ForWrite)).CreateExtensionDictionary();
            int looked = 0;

            for (long handle = 1; handle < 0x1000; handle++)
            {
                if (Db.TryGetObjectId(new Handle(handle), out ObjectId id) && !id.IsErased)
                {
                    DBObject found = tr.GetObject(id, OpenMode.ForRead);
                    looked++;

                    if (!CadDocument.Stands(found.Dxf))
                    {
                        slow.Add(found.GetType().Name + " " + found.Dxf.GetType().Name);
                    }
                }
            }

            Assert.True(looked > 30, looked.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Empty(slow);
            tr.Commit();
        }

        private string[] Locked() =>
            Document
                .Database.LayerTable.Cast<DxfLayerTableRecord>()
                .Where(layer => layer.IsLocked)
                .Select(layer => layer.Name)
                .ToArray();
    }
}
