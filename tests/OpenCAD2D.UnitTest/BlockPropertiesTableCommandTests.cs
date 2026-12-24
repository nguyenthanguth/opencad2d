using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BTABLE of the Block Editor: the block properties table made, changed, audited and set on a block reference.</summary>
    public class BlockPropertiesTableCommandTests
    {
        /// <summary>
        /// A block PLATE of 100 by 50 with the linear parameters Width and Height, each stretching its side, and the attribute
        /// MARK, open in the Block Editor.
        /// </summary>
        private static CadCommandSession Plate(out CadDocument document, DxfBlockParameterValueSet widths = null)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord
            {
                Name = "PLATE",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            var bottom = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var right = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0));
            var top = new DxfLine(new GeoPoint3(100, 50, 0), new GeoPoint3(0, 50, 0));
            var left = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0));
            var mark = new DxfAttributeDefinition(new GeoPoint3(10, 10, 0), "P100", "MARK", "Mark", null)
            {
                Height = 5,
            };

            foreach (DxfEntity part in new DxfEntity[] { bottom, right, top, left, mark })
            {
                block.AppendEntity(part);
            }

            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                null,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -10,
                widths
            );
            block.AddStretchAction(
                width,
                new GeoPoint2(90, -5),
                new GeoPoint2(110, 55),
                new DxfEntity[] { bottom, right, top }
            );
            DxfBlockLinearParameter height = block.AddLinearParameter(
                "Height",
                null,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 50, 0),
                10,
                null
            );
            block.AddStretchAction(
                height,
                new GeoPoint2(-5, 40),
                new GeoPoint2(105, 55),
                new DxfEntity[] { right, top, left }
            );
            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PLATE");
        }

        private static DxfBlockTableRecord Block(CadDocument document) => document.Database.BlockTable["PLATE"];

        /// <summary>BTABLE's window answered by a change of what it shows, then OK; null for Cancel.</summary>
        private static CadBlockTableRequest Window(
            CadCommandSession session,
            Action<CadBlockTableRequest> change,
            params object[] inputs
        )
        {
            CadBlockTableRequest seen = null;

            void Take(object sender, CadUiRequestEventArgs e)
            {
                seen = (CadBlockTableRequest)e.Payload;
                e.Handled = true;

                if (change != null)
                {
                    change(seen);
                    seen.Action = CadDialogAction.Ok;
                }
            }

            session.UiRequested += Take;
            Run(
                session,
                new object[] { "BTABLE" }
                    .Concat(inputs)
                    .ToArray()
            );
            session.UiRequested -= Take;
            return seen;
        }

        private static void Fill(CadBlockTableRequest table, params string[] rows)
        {
            foreach (string name in new[] { "Width", "Height", "MARK" })
            {
                table.AddColumn(table.Available.First(c => c.Name == name));
            }

            foreach (string row in rows)
            {
                table.Rows.Add(row.Split('|').ToList());
            }
        }

        private static string[] Shown(CadBlockTableRequest table) =>
            table.Rows.Select(r => string.Join("|", r)).ToArray();

        private static CadCommandSession Made(out CadDocument document, params string[] rows)
        {
            CadCommandSession session = Plate(out document);
            Window(session, table => Fill(table, rows), "0,-20", Enter);
            return session;
        }

        [Fact]
        public void TheTablesSymbol_IsMovedAndErased_AndUndoBringsItBack()
        {
            CadCommandSession session = Made(out CadDocument document, "100|50|A", "150|60|B");
            CadAuthoringElement Symbol() => document.BlockEditor.Elements.Single(e => e.IsBlockTable);

            document.Selection.Set(new[] { Symbol().Handle });
            Run(session, "MOVE", "0,0", "5,-7");
            CadBlockTableRequest moved = Window(session, null);
            Assert.Equal(2, moved.Rows.Count);
            Assert.Equal(-27.0, moved.Location.Y, 6);

            document.Selection.Set(new[] { Symbol().Handle });
            Run(session, "ERASE");
            Assert.Null(Block(document).BlockPropertiesTable);
            Assert.True(document.Undo());
            Assert.Equal(2, Block(document).BlockPropertiesTable.Rows.Count);
        }

        [Fact]
        public void OutsideTheBlockEditor_BtableIsRefused()
        {
            var database = new DxfDatabase("AC1032");
            CadDocument document = CadDocument.From(database, "a.dxf");
            CadCommandSession session = Run(Session(document), "BTABLE");

            Assert.False(session.IsRunning);
            Assert.Contains("** BTABLE command only allowed in Block Editor. **", session.History);
        }

        [Fact]
        public void TheWindow_IsGivenTheBlocksProperties_AndItsOkMakesTheTableInOneStep()
        {
            CadCommandSession session = Plate(out CadDocument document);
            var offered = new List<string>();

            Window(
                session,
                table =>
                {
                    offered.AddRange(table.Available.Select(c => c.Name + " " + c.Type + " " + c.Value));
                    Fill(table, "100|50|P100", "200|80|P200", "||");
                    Assert.Empty(table.Audit());
                },
                "0,-20",
                Enter
            );

            Assert.Equal(new[] { "Width Linear 100", "Height Linear 50", "MARK Attribute P100" }, offered);
            DxfBlockPropertiesTable made = Block(document).BlockPropertiesTable;
            Assert.Equal("Block Table1", made.Name);
            Assert.Equal(new[] { "Width", "Height", "MARK" }, made.ColumnNames);
            Assert.Equal(2, made.Rows.Count);
            Assert.False(made.MustMatch);
            Assert.Contains(document.BlockEditor.Elements, e => e.TypeName == "Block table");

            Run(session, "U");
            Assert.Null(Block(document).BlockPropertiesTable);
        }

        [Fact]
        public void Cancel_LeavesTheBlockWithNoTable()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Assert.NotNull(Window(session, null, "0,-20", Enter));

            Assert.False(session.IsRunning);
            Assert.Null(Block(document).BlockPropertiesTable);
        }

        [Fact]
        public void WithNoWindow_TheRowsAreTyped_AndPaletteNoHidesTheProperty()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BTABLE", "Palette", "No", "0,-20", "1", "Width; MARK", "100; A", "wide; B", "200; C", Enter);

            Assert.False(session.IsRunning);
            Assert.Contains("Row 2, Width: a cell value is blank or invalid.", session.History);
            DxfBlockPropertiesTable made = Block(document).BlockPropertiesTable;
            Assert.Equal(new[] { "Width", "MARK" }, made.ColumnNames);
            Assert.Equal(new object[] { 200.0, "C" }, made.Rows[1].Values);
            CadAuthoringElement table = document.BlockEditor.Elements.Single(e => e.TypeName == "Block table");
            Assert.Equal(
                "No",
                CadBlockAuthoring
                    .Describe(table)
                    .Groups.SelectMany(g => g.Rows)
                    .Single(r => r.Label == "Show properties")
                    .Value
            );
        }

        [Fact]
        public void NoGrips_IsSaidNotToBeTaken_AndTheQuestionAskedAgain()
        {
            CadCommandSession session = Plate(out _);

            Run(session, "BTABLE", "0,-20", "0");

            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter number of grips", session.Prompt.Message);
            Assert.Contains("A block table with no grip cannot be written yet.", session.History);
        }

        [Fact]
        public void WithATableThere_TheWindowOpensAtOnce_AndGivenBackUnchangedLeavesTheDrawingAsItWas()
        {
            CadCommandSession session = Made(out CadDocument document, "100|50|P100", "200|80|P200");
            string before = document.Database.ToText();
            string[] shown = null;

            Window(session, table => shown = Shown(table));

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "100|50|P100", "200|80|P200" }, shown);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void AValueNotTypedOver_IsGivenBackToTheLastDigit_WhereTheShownOneIsRounded()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Window(session, table => Fill(table, "33.333333333333336|50|A"), "0,-20", Enter);
            string[] shown = null;

            Window(session, table =>
            {
                shown = Shown(table);
                table.Rows[0][2] = "B";
                table.Rows.Insert(0, new List<string> { "200", "80", "C" });
            });

            Assert.Equal(new[] { "33.33333333|50|A" }, shown);
            DxfBlockPropertiesTable table2 = Block(document).BlockPropertiesTable;
            Assert.Equal(new object[] { 200.0, 80.0, "C" }, table2.Rows[0].Values);
            Assert.Equal(new object[] { 33.333333333333336, 50.0, "B" }, table2.Rows[1].Values);
        }

        [Fact]
        public void TheAudit_ListsEveryFaultInAutoCadsWords_AndAnExpressionIsSaidNotToBeTaken()
        {
            CadCommandSession session = Plate(out CadDocument document);
            IReadOnlyList<CadBlockTableFault> faults = null;

            Window(
                session,
                table =>
                {
                    Fill(table, "-1|50|A", "d1*0.5|50|B", "100|60|C", "100|60|C", "|50|D");
                    faults = table.Audit();
                    table.Rows.Clear();
                },
                "0,-20",
                Enter
            );

            Assert.Equal(
                new[]
                {
                    "Row 2, Width: an expression is not taken in a cell: type the value itself.",
                    "Row 1, Width: a cell value is not valid for parameter value set.",
                    "Row 4: table contains duplicate rows.",
                    "Row 5, Width: a cell value is blank or invalid.",
                },
                faults.Select(f => f.Message)
            );
        }

        [Fact]
        public void ATableWhoseValuesTheValueSetNoLongerTakes_ListsThem_AndIsSavedOnceTheyAreCured()
        {
            CadCommandSession session = Made(out CadDocument document, "100|50|A", "150|50|B", "200|50|C");
            CadAuthoringElement width = document.BlockEditor.Elements.Single(e => e.Labels.Contains("Width"));
            Assert.True(CadBlockAuthoring.SetProperty(document, width.Handle, "Dist type", "List").Succeeded);
            Assert.True(CadBlockAuthoring.SetProperty(document, width.Handle, "Dist value list", "100, 200").Succeeded);
            string[] found = null;
            string[] after = null;

            Window(session, table =>
            {
                found = table.Audit().Select(f => f.Message).ToArray();
                table.Rows[1][0] = "200";
                table.Rows[1][1] = "80";
                after = table.Audit().Select(f => f.Message).ToArray();
            });

            Assert.Equal(new[] { "Row 2, Width: a cell value is not valid for parameter value set." }, found);
            Assert.Empty(after);
            Assert.Equal(80.0, Block(document).BlockPropertiesTable.Rows[1].Values[1]);
        }

        [Fact]
        public void ColumnsAreMovedAndDeleted_AndARowKeepsItsNumber()
        {
            CadCommandSession session = Made(out CadDocument document, "100|50|A", "200|80|B");

            Window(session, table =>
            {
                table.MoveColumn(2, 0);
                table.RemoveColumn(table.Columns.Single(c => c.Name == "Height"));
                table.MustMatch = true;
            });

            DxfBlockPropertiesTable made = Block(document).BlockPropertiesTable;
            Assert.Equal(new[] { "MARK", "Width" }, made.ColumnNames);
            Assert.True(made.MustMatch);
            Assert.Equal(new object[] { "B", 200.0 }, made.Rows[1].Values);
        }

        [Fact]
        public void ADefaultValueIsWrittenForItsColumn_AndReadBack()
        {
            CadCommandSession session = Made(out CadDocument document, "100|50|A", "200|80|B");

            Window(session, table => table.Columns[1].DefaultValue = "70");

            Assert.Equal(70.0, Block(document).BlockPropertiesTable.Columns[1].UnmatchedValue);
            string read = null;
            Window(session, table => read = table.Columns[1].DefaultValue);
            Assert.Equal("70", read);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ABlockReference_IsSetToARowByItsGripList_MustMatchOnAndOff(bool mustMatch)
        {
            CadCommandSession session = Plate(out CadDocument document);
            Window(
                session,
                table =>
                {
                    Fill(table, "100|50|A", "200|80|B");
                    table.MustMatch = mustMatch;
                },
                "0,-20",
                Enter
            );
            Run(session, "BSAVE", "BCLOSE", "-INSERT", "PLATE", "500,500", "1", "1", "0");

            while (session.IsRunning)
            {
                session.Enter();
            }

            var insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            int grip = CadGrips
                .Of(insert)
                .Select((g, i) => (g, i))
                .First(p => p.g.Custom?.GripType == DxfDynamicBlockGripType.BlockTable)
                .i;
            IReadOnlyList<string> rows = CadDynamicBlocks.ValuesOf(document, insert.Handle, grip, out _);

            Assert.Equal(new[] { "100.0000, 50.0000, A", "200.0000, 80.0000, B" }, rows);
            Assert.True(CadDynamicBlocks.Choose(document, insert.Handle, grip, rows[1]).Succeeded);
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(
                200.0,
                (double)insert.DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == "Width").Value,
                9
            );
        }
    }
}
