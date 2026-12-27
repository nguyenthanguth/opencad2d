using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A table broken into pieces is one table: its grips, their drags and its Table Breaks rows, as AutoCAD 2021 gives them
    /// (GetGripPoints in accoreconsole). The table here has 8 rows 20 high and columns of 30, 35 and 40, broken at a height
    /// of 65 with a spacing of 10, so that three pieces of rows 3, 3 and 2 stand at x = 0, 115 and 230.
    /// </summary>
    public sealed class BrokenTableTests
    {
        private static CadDocument Drawing(out string handle, bool broken = true, string version = "AC1032")
        {
            var database = new DxfDatabase(version);
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 8, 3, 20.0, 35.0);
            database.ModelSpace.AppendEntity(table);
            table.SetColumnWidth(0, 30.0);
            table.SetColumnWidth(2, 40.0);

            for (int r = 0; r < 8; r++)
            {
                table.SetTextString(r, 0, "r" + r);
            }

            table.RecomputeTableBlock();

            if (broken)
            {
                table.BreakEnabled = true;
                table.TableBreakHeight = 65.0;
                table.BreakSpacing = 10.0;
                table.RecomputeTableBlock();
            }

            handle = table.Handle;
            return CadDocument.From(database, "broken.dxf");
        }

        private static DxfTable Table(CadDocument document, string handle) => (DxfTable)document.FindEntity(handle);

        private static string Points(CadDocument document, string handle) =>
            string.Join(
                " ",
                CadGrips
                    .Of(Table(document, handle))
                    .Select(g => g.Kind + ":" + System.Math.Round(g.Point.X, 3) + "," + System.Math.Round(g.Point.Y, 3))
            );

        private static CadEditResult Drag(
            CadDocument document,
            string handle,
            CadGripKind kind,
            int which,
            double x,
            double y
        )
        {
            CadGrip grip = CadGrips.Of(Table(document, handle)).Where(g => g.Kind == kind).ElementAt(which);
            return CadGrips.Drag(document, handle, grip.Index, new GeoPoint2(grip.Point.X + x, grip.Point.Y + y));
        }

        private static CadEditResult Set(CadDocument document, string handle, string label, string value) =>
            CadPropertyEditor.Set(document, new[] { handle }, label, value);

        private static string Rows(CadDocument document, string handle) =>
            string.Join(
                "; ",
                CadProperties
                    .Describe(document, null, new[] { handle })
                    .Groups.Where(g => g.Title == "Table Breaks")
                    .SelectMany(g => g.Rows)
                    .Select(r => r.Label + "=" + r.Value + (r.IsReadOnly ? " (read only)" : string.Empty))
            );

        [Fact]
        public void TheGripsStandOnTheFirstPieceAndAtEachLaterOne()
        {
            CadDocument document = Drawing(out string handle);

            Assert.Equal(
                "Insertion:0,0 TableColumn:30,0 TableColumn:65,0 TableWidth:105,0 TableHeight:0,-60 TableSize:105,-60 "
                    + "TableBreak:52.5,-60 TablePiece:115,0 TablePiece:230,0",
                Points(document, handle)
            );
        }

        [Fact]
        public void ManualHeightsGiveEachLaterPieceAGripAtItsBottom()
        {
            CadDocument document = Drawing(out string handle);
            Table(document, handle).AllowManualHeights = true;
            Table(document, handle).SetBreakHeight(1, 45.0);

            Assert.EndsWith(
                "TablePiece:115,0 TablePieceHeight:167.5,-40 TablePiece:230,0 TablePieceHeight:282.5,-60",
                Points(document, handle)
            );

            Assert.True(Drag(document, handle, CadGripKind.TablePieceHeight, 0, 0, -20).Succeeded);
            Assert.Equal(60.0, Table(document, handle).GetBreakHeight(1), 6);
        }

        [Fact]
        public void TheBreakGripSetsTheBreakHeightOfATableWithBreakingEnabled()
        {
            CadDocument document = Drawing(out string handle, broken: false);
            Assert.True(Set(document, handle, "Enabled", "Yes").Succeeded);

            Assert.True(Drag(document, handle, CadGripKind.TableBreak, 0, 0, 115).Succeeded);

            Assert.Equal(45.0, Table(document, handle).TableBreakHeight, 6);
            Assert.Equal(3, CadGrips.Of(Table(document, handle)).Count(g => g.Kind == CadGripKind.TablePiece));
            document.Undo();
            Assert.Equal(160.0, Table(document, handle).TableBreakHeight, 6);
            document.Redo();
            Assert.Equal(45.0, Table(document, handle).TableBreakHeight, 6);

            // Past the table's own height the grip stops at it.
            Assert.True(Drag(document, handle, CadGripKind.TableBreak, 0, 0, -500).Succeeded);
            Assert.Equal(160.0, Table(document, handle).TableBreakHeight, 6);
        }

        [Fact]
        public void APieceDraggedMovesTheWholeTable_OrItselfWithManualPositions()
        {
            CadDocument document = Drawing(out string handle);

            Assert.True(Drag(document, handle, CadGripKind.TablePiece, 1, 7, -13).Succeeded);
            Assert.Equal(new GeoPoint3(7, -13, 0), Table(document, handle).Position);

            document.Undo();
            Table(document, handle).AllowManualPositions = true;
            Assert.True(Drag(document, handle, CadGripKind.TablePiece, 0, 7, -13).Succeeded);

            Assert.Equal(new GeoPoint3(0, 0, 0), Table(document, handle).Position);
            Assert.Equal(new GeoVector3(122, -13, 0), Table(document, handle).GetBreakOffset(1));
            Assert.Equal(new GeoVector3(230, 0, 0), Table(document, handle).GetBreakOffset(2));
        }

        [Fact]
        public void TheHeightGripOfTheFirstPieceGrowsEveryRow()
        {
            CadDocument document = Drawing(out string handle);

            Assert.True(Drag(document, handle, CadGripKind.TableHeight, 0, 0, -16).Succeeded);

            Assert.Equal(176.0, Table(document, handle).Height, 6);
        }

        [Fact]
        public void ARowOfALaterPieceIsDraggedWhereItStands()
        {
            CadDocument document = Drawing(out string handle);
            CadTableDrag drag = CadTableDrag.Row(document, handle, 5).OnPieceOf(4);

            // The line under row 5 stands 40 below the top of the second piece.
            drag.Update(new GeoPoint2(150, -52), false);
            Assert.True(drag.Commit().Succeeded);

            Assert.Equal(32.0, Table(document, handle).RowHeight(4), 6);
            Assert.True(CadTableEditor.CellNear(Table(document, handle), new GeoPoint2(235, -30), out int row, out _));
            Assert.Equal(6, row);
        }

        [Fact]
        public void PropertiesHaveTheGroupTableBreaks()
        {
            CadDocument document = Drawing(out string handle);

            Assert.Equal(
                "Enabled=Yes; Break direction=Right; Repeat top labels=No; Repeat bottom labels=No; Manual positions=No; "
                    + "Manual heights=No; Table break height=65.0000; Spacing=10.0000",
                Rows(document, handle)
            );

            Assert.True(Set(document, handle, "Break direction", "Down").Succeeded);
            Assert.Equal(DxfTableBreakFlowDirection.Down, Table(document, handle).BreakFlowDirection);
            Assert.True(Set(document, handle, "Table break height", "45").Succeeded);
            Assert.True(Set(document, handle, "Spacing", "5").Succeeded);
            Assert.True(Set(document, handle, "Repeat top labels", "Yes").Succeeded);
            Assert.True(Set(document, handle, "Manual positions", "Yes").Succeeded);
            Assert.True(Set(document, handle, "Manual heights", "Yes").Succeeded);
            Assert.True(Set(document, handle, "Repeat bottom labels", "Yes").Succeeded);
            Assert.True(Set(document, handle, "Table break height", "-1").Refused);
            Assert.True(Set(document, handle, "Spacing", "x").Refused);
            Assert.True(Set(document, handle, "Enabled", "No").Succeeded);
            Assert.False(Table(document, handle).BreakEnabled);
            document.Undo();
            Assert.True(Table(document, handle).BreakEnabled);
        }

        [Fact]
        public void BeforeR2007TheRowsAreReadOnlyAndTheGripRefused()
        {
            CadDocument document = Drawing(out string handle, broken: false, version: "AC1018");

            Assert.StartsWith("Enabled=No (read only); Break direction=Right (read only)", Rows(document, handle));
            Assert.True(Set(document, handle, "Enabled", "Yes").Refused);
            Assert.True(Drag(document, handle, CadGripKind.TableBreak, 0, 0, 115).Refused);
        }

        [Fact]
        public void LispAndActiveXReadAndSetTheBreaks()
        {
            CadDocument document = Drawing(out string handle);
            CadCommandSession session = Session(document);
            string name = "(handent \"" + handle + "\")";
            session.Feed("(vl-load-com)");

            session.Feed("(setpropertyvalue " + name + " \"BreakSpacing\" 4.0)");
            session.Feed("(vla-put-TableBreakHeight (vlax-ename->vla-object " + name + ") 45.0)");
            session.Feed("(getpropertyvalue " + name + " \"TableBreakHeight\")");
            session.Feed("(vla-get-BreakSpacing (vlax-ename->vla-object " + name + "))");
            session.Feed("(vla-get-BreaksEnabled (vlax-ename->vla-object " + name + "))");

            Assert.Equal(4.0, Table(document, handle).BreakSpacing, 6);
            Assert.Equal(45.0, Table(document, handle).TableBreakHeight, 6);
            Assert.Contains("45.0", session.History);
            Assert.Contains("4.0", session.History);
            Assert.Contains(":vlax-true", session.History);
        }

        [Fact]
        public void MoveCopyAndExplodeTakeEveryPiece()
        {
            CadDocument document = Drawing(out string handle);
            CadCommandSession session = Session(document);

            Run(session, "MOVE", new[] { handle }, Enter, P(0, 0), P(10, 5));
            Assert.Equal(new GeoPoint3(10, 5, 0), Table(document, handle).Position);
            Run(session, "COPY", new[] { handle }, Enter, P(0, 0), P(0, -500), Enter);
            DxfTable copy = All<DxfTable>(document.ModelSpace).Single(t => t.Handle != handle);
            Assert.Equal(65.0, copy.TableBreakHeight, 6);
            Assert.Equal(3, CadGrips.Of(copy).Count(g => g.Kind == CadGripKind.TablePiece) + 1);
            string before = Points(document, copy.Handle);
            Run(session, "ROTATE", new[] { copy.Handle }, Enter, P(10, -495), "90");
            Run(session, "U");
            Assert.Equal(before, Points(document, copy.Handle));
            int lines = All<DxfLine>(document.ModelSpace).Count;
            Run(session, "EXPLODE", new[] { copy.Handle }, Enter);
            Assert.Equal(
                Table(document, handle).BlockTableRecord.OfType<DxfLine>().Count(),
                All<DxfLine>(document.ModelSpace).Count - lines
            );
        }

        [Fact]
        public void SelectionRowsAndEveryCommandTakeThePieces()
        {
            CadDocument document = Drawing(out string handle);
            CadCommandSession session = Session(document);
            session.Feed("(vl-load-com)");

            // A crossing window on the third piece alone takes the table, and entget lists every cell.
            session.Feed("(sslength (ssget \"_C\" '(240 -10) '(300 -30)))");
            Assert.Equal("1", session.History.Last());
            session.Feed(
                "(length (vl-remove-if-not (function (lambda (g) (= (car g) 171))) (entget (handent \""
                    + handle
                    + "\"))))"
            );
            Assert.Equal("24", session.History.Last());

            // A row deleted from the first piece brings rows up, on the screen at once.
            Assert.True(CadTableEditor.DeleteRows(document, handle, 1, 2).Succeeded);
            Assert.Equal(2, CadGrips.Of(Table(document, handle)).Count(g => g.Kind == CadGripKind.TablePiece) + 1);
            document.Undo();
            Assert.Equal(3, CadGrips.Of(Table(document, handle)).Count(g => g.Kind == CadGripKind.TablePiece) + 1);

            foreach (string command in new[] { "SCALE", "MIRROR", "ERASE" })
            {
                string before = Points(document, handle);

                if (command == "SCALE")
                {
                    Run(session, command, new[] { handle }, Enter, P(0, 0), "2");
                    Assert.Equal(new GeoVector3(460, 0, 0), Table(document, handle).GetBreakOffset(2));
                }
                else if (command == "MIRROR")
                {
                    Run(session, command, new[] { handle }, Enter, P(-50, 0), P(-50, 10), "Yes");
                }
                else
                {
                    Run(session, command, new[] { handle }, Enter);
                    Assert.Empty(All<DxfTable>(document.ModelSpace));
                    Run(session, "OOPS");
                    Assert.Single(All<DxfTable>(document.ModelSpace));
                    continue;
                }

                Run(session, "U");
                Assert.Equal(before, Points(document, handle));
                Run(session, "REDO");
                Run(session, "U");
                Assert.Equal(before, Points(document, handle));
            }
        }

        // 8 rows 9 high and 3 columns 35 wide, 72 high as AutoCAD's: its text small enough that no row grows when drawn anew.
        private static DxfTable Low(CadDocument document)
        {
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 8, 3, 9.0, 35.0);
            document.Database.ModelSpace.AppendEntity(table);

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    table.SetTextHeight(r, c, 2.5);
                }

                table.SetRowHeight(r, 9.0);
            }

            table.RecomputeTableBlock();
            Assert.Equal(72.0, table.Height, 9);
            return table;
        }

        // Measured in AutoCAD 2021 with GetGripPoints and MoveGripPointsAt on 8 rows 9 high.
        [Theory]
        [InlineData(0, 42, 30.0, 3)]
        [InlineData(0, -13, 72.0, 1)]
        [InlineData(20, 0, 72.0, 1)]
        [InlineData(0, 100, 72.0, 1)]
        [InlineData(0, 0.1, 71.9, 2)]
        [InlineData(0, 67, 5.0, 8)]
        public void TheBreakingGripOfAWholeTable_BreaksIt_AsAutoCad(double dx, double dy, double height, int pieces)
        {
            CadDocument document = Blank();
            DxfTable table = Low(document);
            string handle = table.Handle;

            CadGrip grip = CadGrips.Of(table).Single(g => g.Kind == CadGripKind.TableBreak);
            Assert.True(CadGrips.Drag(document, handle, grip.Index, P(grip.Point.X + dx, grip.Point.Y + dy)).Succeeded);

            DxfTable broken = Entity<DxfTable>(document, handle);
            Assert.True(broken.BreakEnabled);
            Assert.Equal(height, broken.TableBreakHeight, 6);
            Assert.Equal(pieces - 1, CadGrips.Of(broken).Count(g => g.Kind == CadGripKind.TablePiece));

            // One step: undone, the table is whole and breaking is not enabled.
            Assert.True(document.Undo());
            Assert.False(Entity<DxfTable>(document, handle).BreakEnabled);
            Assert.True(document.Redo());
            Assert.Equal(height, Entity<DxfTable>(document, handle).TableBreakHeight, 6);
        }

        [Fact]
        public void TheBreakingGripDraggedBackToTheFullHeight_MakesTheTableWholeAgain()
        {
            CadDocument document = Blank();
            DxfTable table = Low(document);
            string handle = table.Handle;

            void DragBy(double dy)
            {
                CadGrip grip = CadGrips
                    .Of(Entity<DxfTable>(document, handle))
                    .Single(g => g.Kind == CadGripKind.TableBreak);
                Assert.True(CadGrips.Drag(document, handle, grip.Index, P(grip.Point.X, grip.Point.Y + dy)).Succeeded);
            }

            DragBy(42);
            Assert.Equal(
                2,
                CadGrips.Of(Entity<DxfTable>(document, handle)).Count(g => g.Kind == CadGripKind.TablePiece)
            );
            DragBy(-80);

            DxfTable whole = Entity<DxfTable>(document, handle);
            Assert.DoesNotContain(CadGrips.Of(whole), g => g.Kind == CadGripKind.TablePiece);
            Assert.Equal(whole.Height, whole.TableBreakHeight, 9);
            Assert.True(whole.BreakEnabled);
            Assert.True(document.Undo());
            Assert.Equal(
                2,
                CadGrips.Of(Entity<DxfTable>(document, handle)).Count(g => g.Kind == CadGripKind.TablePiece)
            );
        }

        // Three pieces side by side: a range over two of them is outlined in each, not as one slanted shape.
        [Fact]
        public void CellsSelectedAcrossTwoPieces_AreOutlinedInEachPiece()
        {
            CadDocument document = Blank();
            DxfTable table = Low(document);
            table.BreakEnabled = true;
            table.TableBreakHeight = 30.0;
            table.RecomputeTableBlock();

            List<GeoPoint2[]> parts = CadTableEditor.Parts(table, new DxfCellRange(1, 0, 3, 1));

            Assert.Equal(2, parts.Count);

            foreach (GeoPoint2[] part in parts)
            {
                Assert.Equal(part[0].Y, part[1].Y, 6);
                Assert.Equal(part[0].X, part[3].X, 6);
                Assert.Equal(70.0, part[1].X - part[0].X, 6);
            }

            // Rows 2 and 3 of the first piece, row 4 at the top of the second.
            Assert.Equal(18.0, parts[0][0].Y - parts[0][3].Y, 6);
            Assert.Equal(9.0, parts[1][0].Y - parts[1][3].Y, 6);
            Assert.True(parts[1][0].X > parts[0][1].X);

            GeoPoint2[] one = Assert.Single(CadTableEditor.Parts(table, new DxfCellRange(3, 0, 4, 0)));
            Assert.Equal(CadTableEditor.Corners(table, new DxfCellRange(3, 0, 4, 0)), one);
        }

        // A set refused from LISP changes nothing and leaves no step, on a drawing that holds breaks and on one before R2007.
        [Theory]
        [InlineData("AC1032", "BreakSpacing", "-1.0")]
        [InlineData("AC1032", "TableBreakHeight", "-1.0")]
        [InlineData("AC1032", "BreakFlowDirection", "3")]
        [InlineData("AC1018", "BreakEnabled", "1")]
        [InlineData("AC1018", "BreakSpacing", "4.0")]
        [InlineData("AC1018", "BreakFlowDirection", "2")]
        [InlineData("AC1018", "BreakOptions", "1")]
        public void ALispSetOfTheBreaksRefused_LeavesNoUndoStep(string version, string name, string value)
        {
            CadDocument document = Drawing(out string handle, broken: false, version: version);
            CadCommandSession session = Session(document);
            session.Feed("(setq e (handent \"" + handle + "\"))");
            CadUndoStep before = document.NextUndo;
            int from = session.History.Count;

            session.Feed("(setpropertyvalue e \"" + name + "\" " + value + ")");

            string said = string.Join("\n", session.History.Skip(from));
            Assert.Contains("error", said);
            Assert.Contains("ADS request error", said);
            Assert.True(document.NextUndo == before || document.NextUndo.Records.Count == 0, document.NextUndo?.Name);
        }

        // AutoCAD 2021, five pieces with Manual positions: the third dragged 40 down pins the fourth and fifth, not the second,
        // which follows a break height changed after.
        [Fact]
        public void APieceDraggedWithManualPositions_PinsThePiecesAfterItAlone()
        {
            CadDocument document = Drawing(out string handle);
            Table(document, handle).TableBreakHeight = 45.0;
            Table(document, handle).AllowManualPositions = true;
            Assert.Equal(3, CadGrips.Of(Table(document, handle)).Count(g => g.Kind == CadGripKind.TablePiece));

            Assert.True(Drag(document, handle, CadGripKind.TablePiece, 1, 0, -40).Succeeded);
            Table(document, handle).TableBreakHeight = 65.0;

            // The second follows (115 across); the third stays where it was put.
            Assert.Equal(new GeoVector3(115, 0, 0), Table(document, handle).GetBreakOffset(1));
            Assert.Equal(new GeoVector3(230, -40, 0), Table(document, handle).GetBreakOffset(2));
        }

        // AutoCAD 2021: the breaking grip of a broken table dragged above the top leaves its break height.
        [Fact]
        public void TheBreakingGripDraggedAboveTheTop_LeavesTheBreakHeight()
        {
            CadDocument document = Drawing(out string handle);
            CadUndoStep before = document.NextUndo;

            Assert.True(Drag(document, handle, CadGripKind.TableBreak, 0, 0, 100).Succeeded);

            Assert.Equal(65.0, Table(document, handle).TableBreakHeight, 9);
            Assert.Same(before, document.NextUndo);
        }
    }
}
