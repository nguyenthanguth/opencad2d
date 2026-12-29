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
    /// <summary>
    /// Tables of tools and their styles (the <c>Table</c> of AutoCAD, not its symbol tables), with the answers AutoCAD 2021
    /// gave for the same source.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DrawnTableTests : Drawings
    {
        public DrawnTableTests() => HostApplicationServices.WorkingDatabase = Db;

        private ObjectId Parts()
        {
            var table = new Table();
            table.TableStyle = Style("Parts");
            table.SetSize(5, 3);
            table.SetRowHeight(6);
            table.SetColumnWidth(30);
            table.Rows[2].Height = 9;
            table.Columns[1].Width = 45;
            table.Position = new Point3d(100, 200, 0);
            table.Cells[0, 0].TextString = "Parts list";
            table.Cells[1, 0].TextString = "No";
            table.Cells[1, 1].TextString = "Name";
            table.Cells[1, 2].TextString = "Mass";
            table.Cells[2, 0].TextString = "1";
            table.Cells[2, 1].TextString = "Bolt M16";
            table.Cells[2, 2].Value = 12.5;
            table.Cells[2, 2].DataFormat = "%lu2%pr3";
            table.MergeCells(CellRange.Create(table, 4, 0, 4, 2));
            table.Cells[4, 0].TextString = "Total";
            return Append(Db, table);
        }

        private ObjectId Style(string name)
        {
            var style = new TableStyle();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId id = style.PostTableStyleToDatabase(Db, name);
            tr.AddNewlyCreatedDBObject(style, true);
            style.SetTextHeight(2.5, (int)RowType.DataRow);
            style.SetTextHeight(3.5, "_TITLE");
            style.HorizontalCellMargin = 0.5;
            style.VerticalCellMargin = 0.5;
            style.SetAlignment(CellAlignment.MiddleLeft, (int)RowType.DataRow);
            style.SetGridLineWeight(LineWeight.LineWeight050, (int)GridLineType.OuterGridLines, (int)RowType.DataRow);
            tr.Commit();
            return id;
        }

        private T Of<T>(ObjectId id, Func<Table, T> read)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return read((Table)tr.GetObject(id, OpenMode.ForRead));
        }

        private void Edit(ObjectId id, Action<Table> change, bool commit = true)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            change((Table)tr.GetObject(id, OpenMode.ForWrite));

            if (commit)
            {
                tr.Commit();
            }
        }

        private static string Heights(Table t) => string.Join(" ", t.Rows.Select(r => Math.Round(r.Height, 6)));

        private static string Texts(Table t) =>
            string.Join(
                "|",
                Enumerable
                    .Range(0, t.Rows.Count)
                    .SelectMany(r => Enumerable.Range(0, t.Columns.Count).Select(c => t.Cells[r, c].TextString))
            );

        // The words of the picture, as they stand in the table's block.
        private string Picture(ObjectId id)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForRead);
            var block = (BlockTableRecord)tr.GetObject(table.BlockTableRecord, OpenMode.ForRead);
            return string.Join(
                ",",
                block
                    .Cast<ObjectId>()
                    .Select(e => tr.GetObject(e, OpenMode.ForRead))
                    .OfType<MText>()
                    .Select(m => m.Contents)
                    .OrderBy(w => w, StringComparer.Ordinal)
            );
        }

        private static void Has(Action act, ErrorStatus status) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        [Fact]
        public void ANewTableIsOneCellOfNoHeightAndOneWide()
        {
            var table = new Table();

            Assert.Equal(1, table.Rows.Count);
            Assert.Equal(1, table.Columns.Count);
            Assert.Equal(0.0, table.Height);
            Assert.Equal(1.0, table.Width);
            Assert.True(table.TableStyle.IsNull);
            Has(() => _ = table.TableStyleName, ErrorStatus.NullObjectId);
            Assert.Equal(string.Empty, table.Cells[9, 0].TextString);
            Has(() => table.Cells[9, 0].TextString = "x", ErrorStatus.InvalidInput);
        }

        [Fact]
        public void ATableAppendedKeepsItsStyleAndIsDrawnAsItIsCommitted()
        {
            ObjectId id = Parts();

            Assert.Equal("Parts", Of(id, t => t.TableStyleName));
            Assert.Equal("6 6 9 6 6", Of(id, Heights));
            Assert.Equal("Parts list|||No|Name|Mass|1|Bolt M16|12.500||||Total||", Of(id, Texts));
            Assert.Equal("1,12.500,Bolt M16,Mass,Name,No,Parts list,Total", Picture(id));
            Assert.Equal(new Point3d(100, 167, 0), Of(id, t => t.GeometricExtents.MinPoint));
            Assert.Equal(new Point3d(205, 200, 0), Of(id, t => t.GeometricExtents.MaxPoint));
            Assert.Equal(new Point3d(175.5, 183.5, 0), Of(id, t => t.Cells[2, 2].AttachmentPoint));
            Assert.Equal("2 1", Of(id, t => Hit(t, new Point3d(150, 182, 0))));
            Assert.Throws<InvalidOperationException>(() => Of(id, t => Hit(t, new Point3d(99, 199, 0))));
        }

        private static string Hit(Table table, Point3d point)
        {
            TableHitTestInfo hit = table.HitTest(point, Vector3d.ZAxis);
            return hit.Row + " " + hit.Column;
        }

        [Fact]
        public void TheExtentsOfACellGoTopLeftTopRightBottomLeftBottomRightInsideTheMargins()
        {
            ObjectId id = Parts();

            Point3dCollection inside = Of(id, t => t.Cells[0, 0].GetExtents());

            Assert.Equal(
                new[]
                {
                    new Point3d(100.5, 199.5, 0),
                    new Point3d(204.5, 199.5, 0),
                    new Point3d(100.5, 194.5, 0),
                    new Point3d(204.5, 194.5, 0),
                },
                inside.Cast<Point3d>().ToArray()
            );
        }

        [Fact]
        public void ACellReadsItsStyleAndACellAMergeHidesReadsNothing()
        {
            ObjectId id = Parts();

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal(2.5, table.Cells[2, 1].TextHeight);
            Assert.Equal(3.5, table.Cells[0, 0].TextHeight);
            Assert.Equal(CellAlignment.MiddleLeft, table.Cells[2, 1].Alignment);
            Assert.Equal(12.5, table.Cells[2, 2].Value);
            Assert.Null(table.Cells[3, 0].Value);
            Assert.Null(table.Cells[2, 1].GetMergeRange());
            Assert.Equal(2, table.Cells[4, 0].GetMergeRange().RightColumn);
            Assert.True(table.Cells[4, 0].IsMerged);
            Assert.False(table.Cells[4, 1].IsMerged);
            Assert.Equal(-1.0, table.Cells[4, 1].TextHeight);
            Assert.Null(table.Cells[4, 1].Alignment);
            Assert.Null(table.Cells[4, 1].DataFormat);
            Assert.Equal(11, table.Cells.Count());
            // The bottom of a data row above another is a line inside the data rows, not an outer one.
            Assert.Equal(LineWeight.ByBlock, table.Cells[2, 0].Borders.Bottom.LineWeight);
        }

        [Fact]
        public void RowsAndColumnsGoInAndOutAndCellsComeApart()
        {
            ObjectId id = Parts();

            Edit(id, t =>
            {
                t.InsertRows(3, 7, 2);
                Assert.Equal("6 6 9 7 7 6 6", Heights(t));
                t.DeleteRows(3, 1);
                t.InsertColumns(1, 15, 1);
                Assert.Equal(120.0, t.Width);
                t.DeleteColumns(1, 1);
                t.UnmergeCells(CellRange.Create(t, 5, 0, 5, 2));
                Assert.False(t.Cells[5, 2].IsMerged);
            });

            Assert.Equal("6 6 9 7 6 6", Of(id, Heights));
        }

        [Fact]
        public void ALockedCellAndABadHeightAreRefused()
        {
            ObjectId id = Parts();

            Edit(id, t =>
            {
                t.Cells[2, 1].State = CellStates.ContentLocked;
                Has(() => t.Cells[2, 1].TextString = "no", ErrorStatus.IsWriteProtected);
                Has(() => t.Rows[1].Height = 0, ErrorStatus.InvalidInput);
            });

            Assert.Equal("Bolt M16", Of(id, t => t.Cells[2, 1].TextString));
        }

        [Fact]
        public void AFreshStyleIsAsAutoCadMakesItAndItsCellStylesBearAutoCadsNames()
        {
            var style = new TableStyle();

            Assert.Equal(0.25, style.TextHeight(RowType.TitleRow));
            Assert.Equal(0.18, style.TextHeight(RowType.DataRow));
            Assert.Equal(0.06, style.HorizontalCellMargin);
            Has(() => _ = style.Name, ErrorStatus.OwnerNotSet);
            Assert.Equal(new[] { "_TITLE", "_HEADER", "_DATA" }, style.CellStyles.Cast<string>().ToArray());
            Has(() => style.SetTextHeight(1, "_NONE"), ErrorStatus.KeyNotFound);

            ObjectId id = Style("Parts");
            Has(() => new TableStyle().PostTableStyleToDatabase(Db, "Parts"), ErrorStatus.DuplicateKey);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (TableStyle)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal("Parts", read.Name);
            Assert.Equal(0.5, read.Margin(CellMargins.Left, "_DATA"));
            Assert.Equal(0.0, read.Margin(CellMargins.Top, "_NONE"));
        }

        [Fact]
        public void AStyleWrittenDrawsItsTablesAnew()
        {
            ObjectId id = Parts();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var style = (TableStyle)
                    tr.GetObject(((Table)tr.GetObject(id, OpenMode.ForRead)).TableStyle, OpenMode.ForWrite);
                style.SetTextHeight(6, (int)RowType.DataRow);
                tr.Commit();
            }

            // A row grows to four thirds of 6 and the two margins of 0.5.
            Assert.Equal("6 6 9 9 9", Of(id, Heights));
        }

        [Fact]
        public void UTakesATableAndItsWritesBackAndRedoGivesThem()
        {
            ObjectId id = Parts();
            string made = StateButTheSeed();
            Command(() => Edit(id, t => t.Cells[2, 1].TextString = "Nut"));
            string written = StateButTheSeed();

            Assert.True(Document.Undo());
            Assert.Equal("Bolt M16", Of(id, t => t.Cells[2, 1].TextString));
            Assert.Equal(made, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal("Nut", Of(id, t => t.Cells[2, 1].TextString));
            Assert.Equal(written, StateButTheSeed());
        }

        [Fact]
        public void AnAbortTakesBackWhatWasWritten()
        {
            ObjectId id = Parts();
            string before = StateButTheSeed();

            Edit(
                id,
                t =>
                {
                    t.Cells[2, 1].TextString = "Nut";
                    t.InsertRows(2, 8, 1);
                },
                false
            );

            Assert.Equal(before, StateButTheSeed());
        }

        [Theory]
        [InlineData(DwgVersion.AC1024, true)]
        [InlineData(DwgVersion.AC1024, false)]
        [InlineData(DwgVersion.AC1032, true)]
        [InlineData(DwgVersion.AC1032, false)]
        public void ATableSavedReadsBack(DwgVersion version, bool dxf)
        {
            ObjectId id = Parts();
            string heights = Of(id, Heights);
            string texts = Of(id, Texts);
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                string file = Path.Combine(folder, "parts" + (dxf ? ".dxf" : ".dwg"));

                if (dxf)
                {
                    Db.DxfOut(file, 16, version);
                }
                else
                {
                    Db.SaveAs(file, version);
                }

                using var back = new Database(false, true);

                if (dxf)
                {
                    back.DxfIn(file, null);
                }
                else
                {
                    back.ReadDwgFile(file, FileShare.Read, false, null);
                }

                using Transaction tr = back.TransactionManager.StartTransaction();
                Table table = Space(tr, back, OpenMode.ForRead)
                    .Cast<ObjectId>()
                    .Select(o => tr.GetObject(o, OpenMode.ForRead))
                    .OfType<Table>()
                    .Single();
                Assert.Equal(heights, Heights(table));
                Assert.Equal(texts, Texts(table));
                Assert.Equal("Parts", table.TableStyleName);
                Assert.True(table.Cells[4, 0].IsMerged);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ATableMovesCopiesAndExplodes()
        {
            ObjectId id = Parts();

            Edit(id, t =>
            {
                t.TransformBy(Matrix3d.Displacement(new Vector3d(10, 5, 0)));
                Assert.Equal(new Point3d(110, 205, 0), t.Position);

                var copy = (Table)t.Clone();
                Assert.Equal("Bolt M16", copy.Cells[2, 1].TextString);

                var pieces = new DBObjectCollection();
                t.Explode(pieces);
                Assert.Contains(pieces.Cast<DBObject>(), p => p is MText { Contents: "Bolt M16" });
                Assert.Contains(pieces.Cast<DBObject>(), p => p is Line);
            });
        }
    }
}
