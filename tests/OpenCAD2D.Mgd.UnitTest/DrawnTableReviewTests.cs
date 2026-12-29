using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What the review of the tables of tools found, with the answers AutoCAD 2021 gave.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class DrawnTableReviewTests : Drawings
    {
        public DrawnTableReviewTests() => HostApplicationServices.WorkingDatabase = Db;

        private static void Has(Action act, ErrorStatus status) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        [Fact]
        public void ADrawingReadWithNoTableStyleStillGivesStandardToANewTable()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                string file = Path.Combine(folder, "bare.dxf");
                new DxfDatabase("AC1027").Save(file);

                using var back = new Database(false, true);
                back.DxfIn(file, null);
                HostApplicationServices.WorkingDatabase = back;
                ObjectId style = back.Tablestyle;
                Assert.False(style.IsNull);

                var table = new Table { TableStyle = style };
                table.SetSize(3, 2);
                ObjectId id = Append(back, table);

                using Transaction tr = back.TransactionManager.StartTransaction();
                Assert.Equal("Standard", ((Table)tr.GetObject(id, OpenMode.ForRead)).TableStyleName);
                Assert.Equal(style, back.Tablestyle);
                var made = (Table)tr.GetObject(id, OpenMode.ForRead);
                // A drawing in millimetres: words 6 and 4.5 high in margins of 1.5, rows of one column 1 wide.
                Assert.Equal(new[] { 11.0, 9.0, 9.0 }, made.Rows.Select(r => Math.Round(r.Height, 6)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AMultileaderStylePostedIsStillNewForTheTransactionToTake()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var style = new MLeaderStyle();
            ObjectId id = style.PostMLeaderStyleToDb(Db, "Mine");
            Assert.True(style.IsNewObject);
            tr.AddNewlyCreatedDBObject(style, true);
            style.TextHeight = 3.0;
            tr.Commit();

            using Transaction read = Db.TransactionManager.StartTransaction();
            Assert.Equal(3.0, ((MLeaderStyle)read.GetObject(id, OpenMode.ForRead)).TextHeight);
        }

        // A 4 by 3 table of rows 2 and columns 5 in the drawing, with a style of its own.
        private ObjectId Plain()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(4, 3);
            table.SetRowHeight(2);
            table.SetColumnWidth(5);
            return Append(Db, table);
        }

        private ObjectId Block()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = "Mark" };
            ObjectId id = blocks.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);
            var line = new Line(Point3d.Origin, new Point3d(4, 2, 0));
            block.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            tr.Commit();
            return id;
        }

        [Fact]
        public void WordsAndValuesPutOverABlockMakeTheCellATextCell()
        {
            ObjectId id = Plain();
            ObjectId block = Block();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForWrite);
            Cell cell = table.Cells[2, 1];

            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => cell.BlockTableRecordId = ObjectId.Null).ErrorStatus
            );
            cell.BlockTableRecordId = block;
            Assert.Equal(TableCellType.BlockCell, cell.CellType);
            Assert.Null(cell.Value);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => cell.BlockTableRecordId = ObjectId.Null).ErrorStatus
            );

            cell.TextString = "back";
            Assert.Equal(TableCellType.TextCell, cell.CellType);
            Assert.Equal("back", cell.TextString);
            Assert.True(cell.BlockTableRecordId.IsNull);

            cell.BlockTableRecordId = block;
            cell.Value = 2.5;
            Assert.Equal(TableCellType.TextCell, cell.CellType);
            Assert.Equal(2.5, cell.Value);
        }

        private static string Tops(Table table) =>
            string.Join(
                " ",
                Enumerable
                    .Range(0, 4)
                    .Select(r => table.Cells[r, 0].Borders.Top.LineWeight == LineWeight.LineWeight050 ? "1" : "0")
            );

        [Fact]
        public void ASideOfARangeIsThatSideOfEveryCellAndTheLinesBetweenAreNotWritten()
        {
            ObjectId id = Plain();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForWrite);
            CellRange range = CellRange.Create(table, 2, 0, 3, 1);

            range.Borders.Horizontal.LineWeight = LineWeight.LineWeight050;
            range.Borders.Vertical.LineWeight = LineWeight.LineWeight050;
            Assert.Equal("0 0 0 0", Tops(table));
            Assert.Equal(LineWeight.ByBlock, table.Cells[2, 0].Borders.Right.LineWeight);

            range.Borders.Top.LineWeight = LineWeight.LineWeight050;
            Assert.Equal("0 0 1 1", Tops(table));
            Assert.Equal(LineWeight.LineWeight050, range.Borders.Top.LineWeight);
            Assert.Equal(LineWeight.ByBlock, range.Borders.Horizontal.LineWeight);
        }

        [Fact]
        public void AnAlignmentIsSetByOneKindOfRowAndAStyleTakesKindsTogether()
        {
            ObjectId id = Plain();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForWrite);
#pragma warning disable CS0618 // the older methods tools still call
            foreach (int kinds in new[] { 0, 3, 6, 7 })
            {
                Assert.Equal(
                    ErrorStatus.InvalidInput,
                    Assert.Throws<Exception>(() => table.SetAlignment(CellAlignment.BottomLeft, kinds)).ErrorStatus
                );
            }

            // One cell of the header set otherwise does not speak for the header rows.
            table.SetAlignment(1, 0, CellAlignment.BottomRight);
            Assert.NotEqual(CellAlignment.BottomRight, table.Alignment(RowType.HeaderRow));
            table.SetTextHeight(0.22, (int)RowType.DataRow);
            table.SetTextHeight(2, 0, 0.5);
            Assert.Equal(0.22, table.TextHeight(RowType.DataRow));
#pragma warning restore CS0618

            var style = new TableStyle();
            style.SetTextHeight(0.5, 7);

            foreach (int kinds in new[] { 0, 8 })
            {
                Assert.Equal(
                    ErrorStatus.InvalidInput,
                    Assert.Throws<Exception>(() => style.SetTextHeight(0.5, kinds)).ErrorStatus
                );
            }
        }

        [Fact]
        public void RowsRunDownWhereNotSetAndUpWhereLeftToRight()
        {
            var style = new TableStyle();
            Assert.Equal(FlowDirection.NotSet, style.FlowDirection);
            style.FlowDirection = FlowDirection.LeftToRight;
            Assert.Equal(FlowDirection.LeftToRight, style.FlowDirection);
            style.FlowDirection = FlowDirection.NotSet;

            ObjectId id = Plain();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Equal(FlowDirection.NotSet, table.FlowDirection);
            double low = table.GeometricExtents.MinPoint.Y;
            table.FlowDirection = FlowDirection.LeftToRight;
            Assert.Equal(FlowDirection.LeftToRight, table.FlowDirection);
            // Its rows stand above its position, which went to the table's bottom: the table is where it was (AutoCAD 2021).
            table.GenerateLayout();
            Assert.Equal(low, table.GeometricExtents.MinPoint.Y, 6);
            Assert.Equal(low, table.Position.Y, 6);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => table.FlowDirection = FlowDirection.TopToBottom).ErrorStatus
            );
        }

        [Fact]
        public void ColumnsAndRowsGrownBySetSizeAreOneWideAndOfNoHeight()
        {
            var table = new Table();
            table.SetSize(2, 2);
            table.SetColumnWidth(5);
            table.SetRowHeight(2);
            table.SetSize(3, 3);

            Assert.Equal(new[] { 5.0, 5.0, 1.0 }, table.Columns.Select(c => c.Width));
            Assert.Equal(new[] { 2.0, 2.0, 0.0 }, table.Rows.Select(r => r.Height));
        }

        [Fact]
        public void AFormulaIsMadeByWordsFromEqualsAndWorkedOutAgainByTheDrawing()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(6, 3);
            table.SetColumnWidth(30);
            table.Cells[2, 0].Value = 30.5;
            table.Cells[3, 0].Value = 40.0;
            table.Cells[4, 0].TextString = "=A3*2";
            ObjectId id = Append(Db, table);

#pragma warning disable CS0618 // the older methods tools still call
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
                // Kept until the table was appended, then made and worked out.
                Assert.Equal("(A3*2)", t.GetFormula(4, 0, 0));
                Assert.Equal(61.0, Convert.ToDouble(t.Cells[4, 0].Value));
                t.Cells[2, 1].TextString = "=Sum(A3:A4)";
                Assert.Equal("(Sum(A3:A4))", t.GetFormula(2, 1, 0));
                Assert.True(t.HasFormula(2, 1, 0));
                Assert.Equal(70.5, Convert.ToDouble(t.Cells[2, 1].Value));
                t.SetFormula(3, 1, 0, "Sum(A3:A4)");
                Assert.False(t.HasFormula(3, 1, 0));
                Assert.Equal("Sum(A3:A4)", t.Cells[3, 1].TextString);
                t.Cells[4, 1].Value = "=A3";
                Assert.False(t.HasFormula(4, 1, 0));
                t.Cells[4, 0].TextString = "plain";
                Assert.Equal(string.Empty, t.GetFormula(4, 0, 0));
                t.Cells[2, 0].Value = 1000.5;
                tr.Commit();
            }

            Assert.True(Db.EvaluateFields().Found >= 1);
            using Transaction read = Db.TransactionManager.StartTransaction();
            var after = (Table)read.GetObject(id, OpenMode.ForRead);
            Assert.Equal(1040.5, Convert.ToDouble(after.Cells[2, 1].Value));
#pragma warning restore CS0618
        }

        [Fact]
        public void ATableBreaksIntoPiecesByItsOptions()
        {
            ObjectId id = Plain();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (Table)tr.GetObject(id, OpenMode.ForWrite);

            Assert.False(table.BreakEnabled);
            Assert.Equal(TableBreakFlowDirection.Right, table.BreakFlowDirection);
            Assert.Equal(TableBreakOptions.None, table.BreakOptions);
            Assert.Equal(0.0, table.GetBreakHeight(0));
            Assert.Equal(new Vector3d(0, 0, 0), table.GetBreakOffset(0));

            table.BreakOptions = TableBreakOptions.EnableBreaking | TableBreakOptions.RepeatTopLabels;
            table.BreakFlowDirection = TableBreakFlowDirection.Left;
            table.SetBreakSpacing(3);

            Assert.True(table.BreakEnabled);
            Assert.Equal(TableBreakOptions.EnableBreaking | TableBreakOptions.RepeatTopLabels, table.BreakOptions);
            Assert.Equal(TableBreakFlowDirection.Left, table.BreakFlowDirection);
            Assert.Equal(3.0, table.GetBreakSpacing());
            Assert.Equal(table.Height, table.GetBreakHeight(0), 6);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => table.SetBreakSpacing(-1)).ErrorStatus
            );
        }

        // A data link to a file of comma separated words, made as the DATALINK command makes one.
        private ObjectId Link(string folder, string name)
        {
            string file = Path.Combine(folder, name + ".csv");
            File.WriteAllText(file, "No,Name\n1,Bolt\n2,Nut\n");
            CadEditResult made = CadDataLinks.Create(Document, new CadDataLinkSettings { Name = name, File = file });
            Assert.True(made.Succeeded, made.Message);
            return Db.DataLinkManager.GetDataLink(name.ToUpperInvariant());
        }

        [Fact]
        public void ADataLinkFillsItsCellsAndComesOffThem()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                ObjectId id = Plain();
                ObjectId link = Link(folder, "Parts");
                Assert.Equal(1, Db.DataLinkManager.DataLinkCount);
                Assert.Equal(new[] { link }, Db.DataLinkManager.GetDataLink().Cast<ObjectId>());
                Assert.True(Db.DataLinkManager.GetDataLink("none").IsNull);
                Assert.Equal(
                    ErrorStatus.KeyNotFound,
                    Assert.Throws<Exception>(() => Db.DataLinkManager.RemoveDataLink("none")).ErrorStatus
                );
                string before = StateButTheSeed();

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
                    Cell cell = t.Cells[1, 0];
                    Assert.True(cell.DataLink.IsNull);
                    Assert.Equal(-1, cell.GetDataLinkRange().TopRow);
                    Assert.Equal(
                        ErrorStatus.InvalidInput,
                        Assert.Throws<Exception>(() => cell.RemoveDataLink()).ErrorStatus
                    );
                    Assert.Equal(
                        ErrorStatus.InvalidInput,
                        Assert.Throws<Exception>(() => cell.DataLink = ObjectId.Null).ErrorStatus
                    );

                    cell.DataLink = link;

                    Assert.Equal(link, cell.DataLink);
                    Assert.True(cell.IsLinked);
                    Assert.Equal("Bolt", t.Cells[2, 1].TextString);
                    Assert.Equal(new[] { link }, t.GetDataLink().Cast<ObjectId>());
                    var read = (DataLink)tr.GetObject(link, OpenMode.ForRead);
                    Assert.Equal("Parts", read.Name);
                    Assert.Equal("AcExcel", read.DataAdapterId);
                    Assert.Equal(new[] { id }, read.GetTargets().Cast<ObjectId>());

                    cell.RemoveDataLink();
                    Assert.True(t.Cells[1, 0].DataLink.IsNull);
                    Assert.Empty(t.GetDataLink().Cast<ObjectId>());
                }

                Assert.Equal(before, StateButTheSeed());

                Db.DataLinkManager.RemoveDataLink("parts");
                Assert.Equal(0, Db.DataLinkManager.DataLinkCount);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UTakesBackADataLinkAndAFormulaAndRedoGivesThem()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                ObjectId id = Plain();
                ObjectId link = Link(folder, "Parts");
                string before = StateButTheSeed();
                Command(() =>
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
                    t.Cells[1, 0].DataLink = link;
                    t.Cells[3, 2].TextString = "=1+2";

                    // Rows added one by one, as a parts list is filled.
                    for (int i = 0; i < 3; i++)
                    {
                        t.InsertRows(t.Rows.Count, 2, 1);
                        t.Cells[t.Rows.Count - 1, 0].TextString = "item " + i;
                    }

                    tr.Commit();
                });
                string after = StateButTheSeed();

                Assert.True(Document.Undo());
                Assert.Equal(before, StateButTheSeed());
                Assert.True(Document.Redo());
                Assert.Equal(after, StateButTheSeed());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // A table of 8 rows by 3: 1 to 5 down column A from row 2, three formulas in row 7.
        private ObjectId Summed()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(8, 3);
            ObjectId id = Append(Db, table);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForWrite);

            for (int r = 1; r < 6; r++)
            {
                t.Cells[r, 0].Value = r;
            }

            t.Cells[6, 0].TextString = "=Sum(A2:A6)";
            t.Cells[6, 1].TextString = "=A2+A6";
            t.Cells[6, 2].TextString = "=Sum(A2:A4)";
            tr.Commit();
            return id;
        }

#pragma warning disable CS0618
        private static string Formula(Table t, int row, int column) =>
            t.GetFormula(row, column, 0) + " " + t.Cells[row, column].TextString;
#pragma warning restore CS0618

        [Fact]
        public void TheFormulasFollowTheRowsAndColumnsPutInAndTakenOut()
        {
            ObjectId id = Summed();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForWrite);

            t.DeleteRows(2, 1);
            Assert.Equal("(Sum(A2:A5)) 13", Formula(t, 5, 0));
            Assert.Equal("(A2+A5) 6", Formula(t, 5, 1));
            Assert.Equal("(Sum(A2:A3)) 4", Formula(t, 5, 2));

            t.DeleteRows(1, 1);
            Assert.Equal("(Sum(A2:A4)) 12", Formula(t, 4, 0));
            Assert.StartsWith("(#ERR+A4) ", Formula(t, 4, 1));

            t.InsertRows(1, 2.0, 2);
            Assert.Equal("(Sum(A4:A6)) 12", Formula(t, 6, 0));

            t.InsertColumns(0, 5.0, 1);
            Assert.Equal("(Sum(B4:B6)) 12", Formula(t, 6, 1));
            t.DeleteColumns(0, 1);
            Assert.Equal("(Sum(A4:A6)) 12", Formula(t, 6, 0));

            t.InsertRowsAndInherit(3, 3, 1);
            Assert.Equal("(Sum(A5:A7)) 12", Formula(t, 7, 0));
            t.InsertColumnsAndInherit(0, 0, 1);
            Assert.Equal("(Sum(B5:B7)) 12", Formula(t, 7, 1));
        }

        [Fact]
        public void TheWordsOfAFormulaOfATableInNoDrawingFollowItsRows()
        {
            var table = new Table();
            table.SetSize(4, 2);
            table.Cells[1, 0].Value = 2;
            table.Cells[2, 0].TextString = "=A2+1";
            table.InsertRows(1, 1.0, 1);

            Assert.Equal("=A3+1", table.Cells[3, 0].TextString);
            ObjectId id = Append(Db, table);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Assert.Equal("(A3+1) 3", Formula((Table)tr.GetObject(id, OpenMode.ForRead), 3, 0));
        }

        [Fact]
        public void AFormulaOfAToolComesToTheKindOfNumberItReads()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(8, 4);
            ObjectId id = Append(Db, table);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
            t.Cells[1, 0].Value = 20.0;
            t.Cells[2, 0].Value = 10;
            t.Cells[3, 0].TextString = "abc";
            t.Cells[4, 0].TextString = "20.0";

            string[] formulas =
            {
                "=A2+1",
                "=A3+1",
                "=A5+1",
                "=Sum(A2:A4)",
                "=Average(A3,A3)",
                "=Count(A2:A4)",
                "=Sum(A4:A4)",
            };

            for (int i = 0; i < formulas.Length; i++)
            {
                t.Cells[1 + i, 1].TextString = formulas[i];
            }

            Assert.Equal(21.0, t.Cells[1, 1].Value);
            Assert.Equal("21.0000", t.Cells[1, 1].TextString);
            Assert.Equal(11, t.Cells[2, 1].Value);
            Assert.Equal("11", t.Cells[2, 1].TextString);
            Assert.Equal("21.0000", t.Cells[3, 1].TextString);
            // Words are passed over by Sum and Count, and a Sum of no number is an error.
            Assert.Equal("30.0000", t.Cells[4, 1].TextString);
            Assert.Equal("10.0000", t.Cells[5, 1].TextString);
            Assert.Equal("2", t.Cells[6, 1].TextString);
            Assert.Equal("#####", t.Cells[7, 1].TextString);
            t.Cells[1, 3].TextString = "=Sum(A7:A8)";
            Assert.Equal("#####", t.Cells[1, 3].TextString);

            // A real number shows in the drawing's linear units until a format is given to the cell.
            Assert.Equal("%lu6", t.Cells[1, 1].DataFormat);
            t.Cells[1, 2].TextString = "=A2/3";
            t.Cells[1, 2].DataFormat = "%lu2%pr2";
            Assert.Equal("6.67", t.Cells[1, 2].TextString);
            t.Cells[1, 2].TextString = "=A2/7";
            Assert.Equal("2.86", t.Cells[1, 2].TextString);
        }

        [Fact]
        public void AFormulaInADrawingOpenedInTheBackgroundShowsAsInOneThatIsShown()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                string file = Path.Combine(folder, "background.dxf");
                new DxfDatabase("AC1027").Save(file);
                using var back = new Database(false, true);
                back.DxfIn(file, null);
                HostApplicationServices.WorkingDatabase = back;
                var table = new Table { TableStyle = back.Tablestyle };
                table.SetSize(4, 2);
                ObjectId id = Append(back, table);

                using Transaction tr = back.TransactionManager.StartTransaction();
                var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
                t.Cells[1, 0].Value = 10;
                t.Cells[2, 0].TextString = "=A2/3";
                Assert.Equal("3.3333", t.Cells[2, 0].TextString);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // What a table of a tool can set with the library of G55, with the answers AutoCAD 2021 gave.
#pragma warning disable CS0618
        [Fact]
        public void ATableSuppressesItsTitleAndHeaderAndSetsItsMarginsBeforeItIsAppended()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(4, 3);
            table.IsTitleSuppressed = true;
            table.IsHeaderSuppressed = true;
            table.HorizontalCellMargin = 2;
            table.VerticalCellMargin = 3;
            table.SetMargin(1, 1, CellMargins.Left, 4);

            Assert.Equal(4.0, table.GetMargin(1, 1, CellMargins.Left));
            Assert.Equal(3.0, table.GetMargin(1, 1, CellMargins.Top));
            ObjectId id = Append(Db, table);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
            Assert.True(t.IsTitleSuppressed);
            Assert.True(t.IsHeaderSuppressed);
            Assert.Equal(2.0, t.HorizontalCellMargin);
            Assert.Equal(3.0, t.VerticalCellMargin);
            Assert.Equal(4.0, t.GetMargin(1, 1, CellMargins.Left));
            Assert.Equal(3.0, t.GetMargin(1, 1, CellMargins.Top));
            t.SetMargin(2, 1, CellMargins.Top | CellMargins.Right, 5);
            Assert.Equal(5.0, t.GetMargin(2, 1, CellMargins.Right));
            Assert.Equal(3.0, t.GetMargin(2, 1, CellMargins.Bottom));
            Assert.Equal(3.0, t.GetMargin(20, 1, CellMargins.Top));
            Has(() => t.SetMargin(20, 1, CellMargins.Top, 1), ErrorStatus.IsWriteProtected);
            Has(() => t.SetMargin(2, 1, CellMargins.Top, -1), ErrorStatus.InvalidInput);
            Has(() => t.HorizontalCellMargin = -1, ErrorStatus.InvalidInput);
            t.IsTitleSuppressed = false;
            Assert.False(t.IsTitleSuppressed);
            Assert.True(t.IsHeaderSuppressed);
        }

        [Fact]
        public void ADetachedTableReadsTheMarginsOfTheStyleItWasGiven()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var style = (TableStyle)tr.GetObject(Db.Tablestyle, OpenMode.ForWrite);
            style.HorizontalCellMargin = 0.25;

            Assert.Equal(0.25, table.HorizontalCellMargin);
        }

        [Fact]
        public void ABlockStandsInACellOfATableNotYetAppended()
        {
            ObjectId block = Block();
            ObjectId definition;

            using (Transaction write = Db.TransactionManager.StartTransaction())
            {
                var record = (BlockTableRecord)write.GetObject(block, OpenMode.ForWrite);
                var tag = new AttributeDefinition
                {
                    Tag = "NO",
                    TextString = "0",
                    Height = 1,
                };
                definition = record.AppendEntity(tag);
                write.AddNewlyCreatedDBObject(tag, true);
                write.Commit();
            }

            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(4, 2);
            table.SetRowHeight(10);
            table.SetColumnWidth(30);
            table.Cells[2, 0].BlockTableRecordId = block;
            table.Cells[2, 0].SetBlockAttributeValue(definition, "7");
            table.Cells[3, 1].BlockTableRecordId = block;
            table.Cells[3, 1].TextString = "words over it";
            table.InsertRows(1, 10, 1);

            Assert.Equal(block, table.Cells[3, 0].BlockTableRecordId);
            Assert.Equal(TableCellType.BlockCell, table.Cells[3, 0].CellType);
            Assert.Equal("7", table.Cells[3, 0].GetBlockAttributeValue(definition));
            Assert.Equal(string.Empty, table.Cells[3, 0].TextString);
            ObjectId id = Append(Db, table);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal(block, t.Cells[3, 0].BlockTableRecordId);
            Assert.Equal("7", t.Cells[3, 0].GetBlockAttributeValue(definition));
            Assert.Equal(TableCellType.TextCell, t.Cells[4, 1].CellType);
            Assert.Equal("words over it", t.Cells[4, 1].TextString);
        }

        [Fact]
        public void ACellStyleHasAMarginOfEachSide()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var style = new TableStyle();
            style.PostTableStyleToDatabase(Db, "Sides");
            tr.AddNewlyCreatedDBObject(style, true);
            style.HorizontalCellMargin = 0.06;
            style.VerticalCellMargin = 0.06;

            style.SetMargin(CellMargins.Left, 0.5, "_DATA");
            style.SetMargin(CellMargins.Top, 0.7, "_TITLE");

            Assert.Equal(0.5, style.Margin(CellMargins.Left, "_DATA"));
            Assert.Equal(0.06, style.Margin(CellMargins.Right, "_DATA"));
            Assert.Equal(0.5, style.HorizontalCellMargin);
            Assert.Equal(0.06, style.Margin(CellMargins.Left, "_TITLE"));
            Assert.Equal(0.7, style.Margin(CellMargins.Top, "_TITLE"));
            Assert.Equal(0.06, style.Margin(CellMargins.Top, "_DATA"));
            Assert.Equal(0.0, style.Margin(CellMargins.Top, "none"));
            Has(() => style.SetMargin(CellMargins.Top, 1, "none"), ErrorStatus.KeyNotFound);
        }
#pragma warning restore CS0618

        [Fact]
        public void ATableTurnedUpwardsStaysWhereItIsSeen()
        {
            var table = new Table { TableStyle = Db.Tablestyle, Position = new Point3d(5, 7, 0) };
            table.SetSize(4, 2);
            // Higher than a title of words 6 high asks, so that no row grows.
            table.SetRowHeight(12);
            table.SetColumnWidth(30);
            table.FlowDirection = FlowDirection.LeftToRight;
            Assert.Equal(new Point3d(5, -41, 0), table.Position);
            ObjectId id = Append(Db, table);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Equal(new Point3d(5, -41, 0), t.GeometricExtents.MinPoint);
            t.FlowDirection = FlowDirection.LeftToRight;
            Assert.Equal(new Point3d(5, -41, 0), t.Position);
            t.FlowDirection = FlowDirection.NotSet;
            Assert.Equal(new Point3d(5, 7, 0), t.Position);
        }

        [Fact]
        public void ABrokenTableAnswersNoOffsetForAPieceThatWasNotPut()
        {
            var table = new Table { TableStyle = Db.Tablestyle };
            table.SetSize(12, 2);
            table.SetRowHeight(10);
            table.SetColumnWidth(30);
            ObjectId id = Append(Db, table);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
            t.BreakEnabled = true;
            // One piece so far: a piece it does not have answers nought as well.
            Assert.Equal(new Vector3d(0, 0, 0), t.GetBreakOffset(2));
            t.SetBreakHeight(0, 40);
            Assert.Equal(new Vector3d(0, 0, 0), t.GetBreakOffset(1));
            t.SetBreakOffset(1, new Vector3d(100, -50, 0));
            Assert.Equal(new Vector3d(100, -50, 0), t.GetBreakOffset(1));
        }

        private static void Update(ObjectId table, Database db)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            ((Table)tr.GetObject(table, OpenMode.ForWrite))
                .Cells[1, 0]
                .UpdateDataLink(UpdateDirection.SourceToData, UpdateOption.None);
            tr.Commit();
        }

        private string Linked(ObjectId table, int row, int column)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            return ((Table)tr.GetObject(table, OpenMode.ForRead)).Cells[row, column].TextString;
        }

        [Fact]
        public void ASourceChangedIsReadAndOneGoneOrLockedLeavesTheCells()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                ObjectId id = Plain();
                ObjectId link = Link(folder, "Parts");
                string file = Path.Combine(folder, "Parts.csv");

                Command(() =>
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    ((Table)tr.GetObject(id, OpenMode.ForWrite)).Cells[1, 0].DataLink = link;
                    tr.Commit();
                });

                File.WriteAllText(file, "No,Name\n1,Washer\n2,Nut\n");
                string before = StateButTheSeed();

                // Aborted, the table is as it was.
                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
                    t.Cells[1, 0].UpdateDataLink(UpdateDirection.SourceToData, UpdateOption.None);
                    Assert.Equal("Washer", t.Cells[2, 1].TextString);
                }

                Assert.Equal(before, StateButTheSeed());

                Command(() => Update(id, Db));
                Assert.Equal("Washer", Linked(id, 2, 1));
                Assert.True(Document.Undo());
                Assert.Equal("Bolt", Linked(id, 2, 1));
                Assert.True(Document.Redo());
                Assert.Equal("Washer", Linked(id, 2, 1));

                File.WriteAllText(file, "No,Name\n1,Screw\n2,Nut\n");

                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Has(() => Update(id, Db), ErrorStatus.DataLinkSourceNotFound);
                }

                File.Delete(file);
                Has(() => Update(id, Db), ErrorStatus.DataLinkSourceNotFound);
                Assert.Equal("Washer", Linked(id, 2, 1));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ARelativePathIsOfTheDrawingsFolderAsInTheApp()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;

            try
            {
                Document.SaveAs(Path.Combine(folder, "d.dwg"));
                File.WriteAllText(Path.Combine(folder, "r.csv"), "No,Name\n1,Bolt\n2,Nut\n");
                CadEditResult made = CadDataLinks.Create(
                    Document,
                    new CadDataLinkSettings
                    {
                        Name = "Near",
                        File = Path.Combine(folder, "r.csv"),
                        PathType = CadDataLinkPathType.RelativePath,
                    }
                );
                Assert.True(made.Succeeded, made.Message);
                ObjectId id = Plain();

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    var read = (DataLink)tr.GetObject(Db.DataLinkManager.GetDataLink("Near"), OpenMode.ForRead);
                    Assert.DoesNotContain(folder, read.ConnectionString);
                    ((Table)tr.GetObject(id, OpenMode.ForWrite)).Cells[1, 0].DataLink = read.ObjectId;
                    tr.Commit();
                }

                Assert.Equal("Bolt", Linked(id, 2, 1));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
