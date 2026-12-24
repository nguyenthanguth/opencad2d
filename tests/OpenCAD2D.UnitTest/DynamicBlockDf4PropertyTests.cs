using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The properties and grips GeometryHelper's df4 changed: a column of a table to match that holds a value twice (read only,
    /// as AutoCAD's Properties shows it, though AutoCAD 2021's ActiveX sets it), the grips of an INSERT a flip has moved, a
    /// lookup that reads nothing until set, and the list at a block table grip.
    /// </summary>
    public sealed class DynamicBlockDf4PropertyTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static GeoPoint3 At(double x, double y) => new GeoPoint3(x, y, 0);

        private static CadDocument PlateDocument(out string insert) =>
            CadDocument.From(PlateTableDrawing.Plate(out insert), "plate.dxf");

        private static object ValueOf(CadDocument document, string handle, string name) =>
            ((DxfBlockReference)document.FindEntity(handle))
                .DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == name)
                .Value;

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed("!" + form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        [Fact]
        public void APropertyOfATableToMatchHeldTwice_IsReadOnlyInProperties_AndItsRefusalSaysWhatToSet()
        {
            CadDocument document = PlateDocument(out string insert);
            CadPropertyRow row = CadDynamicBlocks
                .CustomRows((DxfBlockReference)document.FindEntity(insert), a => a.ToString())
                .Single(r => r.Label == "Width");
            Assert.True(row.IsReadOnly);

            CadEditResult refused = CadDynamicBlocks.SetProperty(document, new[] { insert }, "Width", "200");

            Assert.False(refused.Succeeded);
            Assert.Equal(
                "The property Width is read only, as AutoCAD keeps it: the block properties table holds it. Set Block Table1 to a row. A row is given by its place from 0.",
                refused.Message
            );
            Assert.Equal(100.0, (double)ValueOf(document, insert, "Width"), 9);
        }

        [Fact]
        public void AnAttributeColumn_HoldsNoPropertyOfItsTag()
        {
            // A lookup of the label MARK would be read only for its own reason, not for the table.
            CadDocument document = PlateDocument(out string insert);
            DxfBlockTableRecord block = document.Database.BlockTable["PLATE"];
            var mark = new DxfAttributeDefinition(At(10, 10), "P1", "MARK", "Mark", null) { Height = 5 };
            block.AppendEntity(mark);
            DxfBlockPropertiesTable table = block.BlockPropertiesTable;
            block.SetBlockPropertiesTable(
                table.Name,
                table.Description,
                true,
                table.Columns.Concat(new[] { DxfBlockPropertiesTableColumn.Attribute(mark) }),
                table.Rows.Select(r => new DxfBlockPropertiesTableRow(r.Values.Concat(new object[] { "P" }).ToArray()))
            );
            var placed = (DxfBlockReference)document.FindEntity(insert);

            Assert.True(CadDynamicBlocks.HeldByTable(placed, "Width"));
            Assert.False(CadDynamicBlocks.HeldByTable(placed, "MARK"));
        }

        [Fact]
        public void ActiveXPutsTheValueOfAPropertyOfATableToMatchHeldTwice_AsAutoCadDid()
        {
            // AutoCAD 2021, full application: ReadOnly :vlax-true, and vla-put-Value sets Width to 200 and Block Table1 to 2.
            CadDocument document = PlateDocument(out string insert);
            CadCommandSession session = Session(document);
            Value(session, "(vl-load-com)");
            Value(
                session,
                "(setq w (car (vl-remove-if-not (function (lambda (p) (= (vla-get-PropertyName p) \"Width\"))) "
                    + "(vlax-invoke (vlax-ename->vla-object (handent \""
                    + insert
                    + "\")) 'GetDynamicBlockProperties))))"
            );
            Assert.Equal(":vlax-true", Value(session, "(vla-get-ReadOnly w)"));

            Value(session, "(vla-put-Value w (vlax-make-variant 200.0 vlax-vbDouble))");

            Assert.Equal(200.0, (double)ValueOf(document, insert, "Width"), 9);
            Assert.Equal((short)2, ValueOf(document, insert, "Block Table1"));
        }

        [Fact]
        public void AGripOfAnInsertAFlipMoved_IsRefusedInWords_NothingChanged_AndTheFlipGripWorks()
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Hinge", "1").Succeeded);
            var placed = (DxfBlockReference)document.FindEntity(insert);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(placed);
            CadGrip linear = grips.First(g => g.Kind == CadGripKind.CustomLinear);
            string before = document.Database.ToText();

            CadEditResult result = document.GripDrag(
                insert,
                linear.Index,
                new GeoPoint2(linear.Point.X - 100, linear.Point.Y)
            );

            Assert.False(result.Succeeded);
            Assert.Equal(
                "A flip or a stretch of the block HINGED has moved its base point, and a grip or an Origin of such an INSERT is not worked out: set it back first.",
                result.Message
            );
            Assert.Equal(before, document.Database.ToText());

            CadGrip flip = CadGrips.Of(document.FindEntity(insert)).First(g => g.Kind == CadGripKind.CustomFlip);
            Assert.True(CadDynamicBlocks.Click(document, insert, flip.Index).Succeeded);
            Assert.Equal(0.0, ((DxfBlockReference)document.FindEntity(insert)).Position.X, 6);
        }

        [Fact]
        public void TheGripCommandOfAnInsertAFlipMoved_SaysSoOnTheCommandLine_AndChangesNothing()
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert), "f.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Hinge", "1").Succeeded);
            CadGrip linear = CadGrips.Of(document.FindEntity(insert)).First(g => g.Kind == CadGripKind.CustomLinear);
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);

            document.Selection.Set(new[] { insert });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(insert, linear.Index) }));
            session.Feed(new GeoPoint2(linear.Point.X - 100, linear.Point.Y));

            Assert.Contains(session.History, line => line.Contains("set it back first."));
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void ALinearGripOfAParameterAFlipMirroredInPlace_SetsItsDistanceOnThatSide()
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out string insert, false), "f.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Hinge", "1").Succeeded);
            CadGrip linear = CadGrips.Of(document.FindEntity(insert)).First(g => g.Kind == CadGripKind.CustomLinear);

            CadEditResult result = document.GripDrag(
                insert,
                linear.Index,
                new GeoPoint2(linear.Point.X - 100, linear.Point.Y)
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(850.0, (double)ValueOf(document, insert, "Width"), 6);
        }

        [Fact]
        public void ALookupThatHoldsItsLabel_ReadsEmptyUntilSet_InPropertiesAndAtTheGrip()
        {
            DxfDatabase database = DynamicBlockDrawings.Panel(out string insert);
            DxfBlockTableRecord panel = database.BlockTable["PANEL"];
            var needle = new DxfLine(At(0, 70), At(30, 70));
            panel.AppendEntity(needle);
            panel.AddRotateAction(
                panel.AddRotationParameter("Turn", null, At(0, 70), 30, 0),
                new DxfEntity[] { needle }
            );
            FlipDoorDrawing.TieLookup(panel, "BLOCKROTATEACTION");
            CadDocument document = CadDocument.From(database, "p.dxf");
            var placed = (DxfBlockReference)document.FindEntity(insert);

            CadPropertyRow row = CadDynamicBlocks.CustomRows(placed, a => a.ToString()).Single(r => r.Label == "Size");

            Assert.Equal(string.Empty, row.Value);
            Assert.Equal(new[] { "Small", "Large" }, row.Choices.Where(c => c != "Custom"));
            CadGrip grip = CadGrips.Of(placed).First(g => g.Kind == CadGripKind.CustomList);
            CadDynamicBlocks.ValuesOf(document, insert, grip.Index, out string current);
            Assert.Equal(string.Empty, current);
        }

        /// <summary>TURNS, a line that Width stretches and Turn turns, with a table of two rows that read alike.</summary>
        private static CadDocument TableOfTurns(out string insert)
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "TURNS", Origin = At(0, 0) };
            database.BlockTable.Add(block);
            var line = new DxfLine(At(0, 0), At(100, 0));
            var needle = new DxfLine(At(0, 70), At(30, 70));
            block.AppendEntity(line);
            block.AppendEntity(needle);
            DxfBlockLinearParameter width = block.AddLinearParameter("Width", null, At(0, 0), At(100, 0), -10, null);
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 10), new[] { line });
            DxfBlockRotationParameter turn = block.AddRotationParameter("Turn", null, At(0, 70), 30, 0);
            block.AddRotateAction(turn, new[] { needle });
            block.AddBlockPropertiesTable(
                At(0, -20),
                new[] { DxfBlockPropertiesTableColumn.Distance(width), DxfBlockPropertiesTableColumn.Angle(turn) },
                new[]
                {
                    new DxfBlockPropertiesTableRow(100.0, 0.0),
                    new DxfBlockPropertiesTableRow(200.00001, Math.PI / 2),
                    new DxfBlockPropertiesTableRow(200.00002, Math.PI / 2),
                }
            );
            var placed = new DxfBlockReference(At(0, 0), block);
            database.ModelSpace.AppendEntity(placed);
            insert = placed.Handle;
            return CadDocument.From(database, "turns.dxf");
        }

        [Fact]
        public void ABlockTableGrip_ChoosesTheRowByItsPlace_ThoughTwoReadAlike()
        {
            CadDocument document = TableOfTurns(out string insert);
            int grip = CadGrips.Of(document.FindEntity(insert)).Single(g => g.Kind == CadGripKind.CustomList).Index;

            Assert.True(CadDynamicBlocks.ChooseAt(document, insert, grip, 2).Succeeded);

            Assert.Equal((short)2, ValueOf(document, insert, "Block Table1"));
            CadDynamicBlocks.ValuesOf(document, insert, grip, out _, out int shown);
            Assert.Equal(2, shown);
        }

        [Theory]
        [InlineData(0, 0, "90")]
        [InlineData(2, 0, "100g")]
        [InlineData(3, 4, "1.5708r")]
        public void ABlockTableGrip_ListsAnglesInTheDrawingsAngleUnits(int aunits, int auprec, string quarter)
        {
            CadDocument document = TableOfTurns(out string insert);
            document.Database.Aunits = aunits;
            document.Database.Auprec = auprec;
            int grip = CadGrips.Of(document.FindEntity(insert)).Single(g => g.Kind == CadGripKind.CustomList).Index;

            IReadOnlyList<string> rows = CadDynamicBlocks.ValuesOf(document, insert, grip, out _);

            Assert.Equal("200.0000, " + quarter, rows[1]);
        }
    }
}
