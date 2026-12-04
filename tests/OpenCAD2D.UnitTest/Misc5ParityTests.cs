using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression and parity tests for wave-3 package misc5:
    /// <see cref="CadFlatDrawing.BoxOf"/> and <see cref="CadDrawingDiff"/> boxes for hatches that draw nothing vs entities
    /// with no finite extents, and AutoCAD 2021 Expression/elevation prompts in ARRAYRECT, ARRAYPOLAR, ARRAYPATH and
    /// ARRAYEDIT.
    /// </summary>
    public sealed class Misc5ParityTests : IDisposable
    {
        private static readonly Tolerance Mm = new Tolerance(0.001, 1E-5);

        private readonly SpatialDrawings _drawings = new SpatialDrawings();

        public void Dispose() => _drawings.Dispose();

        private static CadDocument Copy(CadDocument document) =>
            CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "copy.dxf");

        private static DxfHatch HatchOf(double x, double y, string pattern)
        {
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, pattern);
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(x, y),
                    new GeoPoint2(x + 30, y),
                    new GeoPoint2(x + 30, y + 20),
                    new GeoPoint2(x, y + 20),
                },
                null
            );
            return hatch;
        }

        [Fact]
        public void EmptyPatternAndFillmodeZeroHatches_KeepTheirLoopsBox_InBoxOfAndDrawingDiff()
        {
            CadDocument before = _drawings.Blank();
            before.Database.Insunits = DxfUnits.Millimeters;
            DxfHatch hatch = SpatialDrawings.Put(before, HatchOf(200, 100, "ANSI31"));

            // Confirm the hatch draws nothing in the display list.
            Assert.DoesNotContain(before.GetDisplay(before.ModelSpace).Items, i => i.Handle == hatch.Handle);

            // CadFlatDrawing.BoxOf returns the loops' box in millimetres (not null).
            CadFlatDrawing flat = CadFlatten.Walk(before, null);
            CadFlatEntity flatHatch = Assert.Single(flat.Entities, e => e.Handle == hatch.Handle);
            Assert.Equal(new[] { 200.0, 100.0, 230.0, 120.0 }, flat.BoxOf(flatHatch));

            // Moving the hatch gives BoxBefore, BoxAfter and MovedBy in CadDrawingDiff.
            CadDocument moved = Copy(before);
            Run(Session(moved), "MOVE", new[] { hatch.Handle }, Enter, P(0, 0), P(100, 50));
            CadDrawingDiffResult movedDiff = CadDrawingDiff.Compare(before, moved, Mm);
            CadDrawingChange change = Assert.Single(movedDiff.Changed);
            Assert.Equal(hatch.Handle, change.Handle);
            Assert.Equal(new[] { 200.0, 100.0, 230.0, 120.0 }, change.BoxBefore);
            Assert.Equal(new[] { 300.0, 150.0, 330.0, 170.0 }, change.BoxAfter);
            Assert.Equal(new[] { 100.0, 50.0 }, change.MovedBy);

            // Removing the hatch gives BoxBefore = loops' box and BoxAfter = null; adding gives the reverse.
            CadDocument removed = Copy(before);
            removed.ModelSpace.Block.OfType<DxfHatch>().Single().Erase();
            CadDrawingChange removedRow = Assert.Single(CadDrawingDiff.Compare(before, removed, Mm).Removed);
            Assert.Equal(new[] { 200.0, 100.0, 230.0, 120.0 }, removedRow.BoxBefore);
            Assert.Null(removedRow.BoxAfter);

            CadDrawingChange addedRow = Assert.Single(CadDrawingDiff.Compare(removed, before, Mm).Added);
            Assert.Null(addedRow.BoxBefore);
            Assert.Equal(new[] { 200.0, 100.0, 230.0, 120.0 }, addedRow.BoxAfter);

            // A SOLID hatch at FILLMODE 0 likewise draws nothing and keeps its loops' box in BoxOf and diff.
            CadDocument fillZero = _drawings.Blank();
            fillZero.Database.Insunits = DxfUnits.Millimeters;
            DxfHatch solid = SpatialDrawings.Put(fillZero, HatchOf(20, 10, "SOLID"));
            Run(Session(fillZero), "FILL", "OFF");
            Assert.DoesNotContain(fillZero.GetDisplay(fillZero.ModelSpace).Items, i => i.Handle == solid.Handle);
            CadFlatDrawing flatFillZero = CadFlatten.Walk(fillZero, null);
            Assert.Equal(
                new[] { 20.0, 10.0, 50.0, 30.0 },
                flatFillZero.BoxOf(Assert.Single(flatFillZero.Entities, e => e.Handle == solid.Handle))
            );

            // An empty-pattern hatch on a frozen layer has no spatial row, yet BoxOf falls back to its loops' extents.
            CadDocument frozenDoc = _drawings.Blank();
            frozenDoc.Database.Insunits = DxfUnits.Millimeters;
            frozenDoc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "HIDDEN", IsFrozen = true });
            DxfHatch frozenHatch = HatchOf(40, 60, "ANSI31");
            frozenHatch.Layer = "HIDDEN";
            SpatialDrawings.Put(frozenDoc, frozenHatch);
            CadFlatDrawing flatFrozen = CadFlatten.Walk(frozenDoc, null);
            Assert.Equal(
                new[] { 40.0, 60.0, 70.0, 80.0 },
                flatFrozen.BoxOf(Assert.Single(flatFrozen.Entities, e => e.Handle == frozenHatch.Handle))
            );
        }

        [Fact]
        public void EntityWithNoExtents_GivesNull_InBoxOfAndDrawingDiff()
        {
            CadDocument before = _drawings.Blank();
            before.Database.Insunits = DxfUnits.Millimeters;
            var emptyHatch = new DxfHatch();
            emptyHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            SpatialDrawings.Put(before, emptyHatch);
            var emptyPolyline = new DxfPolyline();
            SpatialDrawings.Put(before, emptyPolyline);

            CadFlatDrawing flat = CadFlatten.Walk(before, null);
            Assert.Null(flat.BoxOf(Assert.Single(flat.Entities, e => e.Handle == emptyHatch.Handle)));
            Assert.Null(flat.BoxOf(Assert.Single(flat.Entities, e => e.Handle == emptyPolyline.Handle)));

            CadDocument after = Copy(before);
            after.ModelSpace.Block.OfType<DxfPolyline>().Single().Layer = "OTHER";
            after.ModelSpace.Block.OfType<DxfHatch>().Single().Erase();

            CadDrawingDiffResult diff = CadDrawingDiff.Compare(before, after, Mm);
            CadDrawingChange removedHatch = Assert.Single(diff.Removed);
            Assert.Equal(emptyHatch.Handle, removedHatch.Handle);
            Assert.Null(removedHatch.BoxBefore);
            Assert.Null(removedHatch.BoxAfter);

            CadDrawingChange changedPolyline = Assert.Single(diff.Changed);
            Assert.Equal(emptyPolyline.Handle, changedPolyline.Handle);
            Assert.Null(changedPolyline.BoxBefore);
            Assert.Null(changedPolyline.BoxAfter);
        }

        [Fact]
        public void ArrayRect_ExpressionAndRowElevationPrompts_MatchAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            Run(session, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COL");
            Assert.Equal("Enter the number of columns or [Expression] <4>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<4>:", session.PromptText);
            Run(session, "3");
            Assert.Equal("Specify the distance between columns or [Total/Expression] <15.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression:", session.PromptText);

            Run(session, "10+10", "R");
            Assert.Equal("Enter the number of rows or [Expression] <3>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<3>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between rows or [Total/Expression] <1.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1.0000>:", session.PromptText);
            Run(session, "5+10");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <0.0000>:",
                session.PromptText
            );
            Run(session, "5", "R", "2", "15");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <5.0000>:",
                session.PromptText
            );
            Run(session, "Expression");
            Assert.Equal("Enter expression<5.0000>:", session.PromptText);

            Run(session, "2+3", "L");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between levels or [Total/Expression] <1.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1.0000>:", session.PromptText);
            Run(session, "5+5", "X");
            Assert.False(session.IsRunning);

            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadAssocArray model = CadArrays.ReadArray(document, CadArrays.Find(document.Database, arrayInsert), out _);
            Assert.Equal(3, model.Columns);
            Assert.Equal(20.0, model.ColumnSpacing, 6);
            Assert.Equal(2, model.Rows);
            Assert.Equal(15.0, model.RowSpacing, 6);
            Assert.Equal(5.0, model.RowElevation, 6);
            Assert.Equal(2, model.Levels);
            Assert.Equal(10.0, model.LevelSpacing, 6);
        }

        [Fact]
        public void ArrayPolar_ExpressionAndRowElevationPrompts_MatchAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            Run(session, "ARRAYPOLAR", new[] { line }, Enter, P(50, 0), "AS", "Y", "I");
            Assert.Equal("Enter number of items in array or [Expression] <6>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<6>:", session.PromptText);
            Run(session, "3+3", "A");
            Assert.Equal("Specify angle between items or [EXpression] <60>:", session.PromptText);
            Run(session, "EX");
            Assert.Equal("Enter expression<60>:", session.PromptText);
            Run(session, "30+30", "F");
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <360>:", session.PromptText);
            Run(session, "EX");
            Assert.Equal("Enter expression<360>:", session.PromptText);

            Run(session, "180+180", "ROW");
            Assert.Equal("Enter the number of rows or [Expression] <1>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between rows or [Total/Expression] <1.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1.0000>:", session.PromptText);
            Run(session, "10+15");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <0.0000>:",
                session.PromptText
            );
            // Enter a plain number before re-entering ROW: AutoCAD 2021 then shows <5.0000>.
            // Note: when elevation is entered as an expression (e.g. 2+3), AutoCAD 2021 shows the typed expression
            // text (<2+3>) on re-entry; OpenCAD2D keeps only the evaluated value and shows <5.0000> instead.
            Run(session, "5", "ROW", "2", "25");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <5.0000>:",
                session.PromptText
            );
            Run(session, "Expression");
            Assert.Equal("Enter expression<5.0000>:", session.PromptText);

            Run(session, "3+4", "L");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between levels or [Total/Expression] <1.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1.0000>:", session.PromptText);
            Run(session, "3+7", "X");
            Assert.False(session.IsRunning);

            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadAssocArray model = CadArrays.ReadArray(document, CadArrays.Find(document.Database, arrayInsert), out _);
            Assert.Equal(6, model.Items);
            Assert.Equal(2, model.Rows);
            Assert.Equal(25.0, model.RowSpacing, 6);
            Assert.Equal(7.0, model.RowElevation, 6);
            Assert.Equal(2, model.Levels);
            Assert.Equal(10.0, model.LevelSpacing, 6);
        }

        [Fact]
        public void ArrayPath_ExpressionAndRowElevationPrompts_MatchAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            string source = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "LINE", P(0, 100), P(100, 100), Enter);

            Run(session, "ARRAYPATH", new[] { source }, Enter, P(10, 100), "AS", "Y", "R");
            Assert.Equal("Enter the number of rows or [Expression] <1>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between rows or [Total/Expression] <15.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<15.0000>:", session.PromptText);
            Run(session, "4+4");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <0.0000>:",
                session.PromptText
            );
            Run(session, "5", "R", "2", "8");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <5.0000>:",
                session.PromptText
            );
            Run(session, "Expression");
            Assert.Equal("Enter expression<5.0000>:", session.PromptText);

            Run(session, "2+3", "L");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between levels or [Total/Expression] <1.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1.0000>:", session.PromptText);
            Run(session, "2+2", "X");
            Assert.False(session.IsRunning);

            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadAssocArray model = CadArrays.ReadArray(document, CadArrays.Find(document.Database, arrayInsert), out _);
            Assert.Equal(2, model.Rows);
            Assert.Equal(8.0, model.RowSpacing, 6);
            Assert.Equal(5.0, model.RowElevation, 6);
            Assert.Equal(2, model.Levels);
            Assert.Equal(4.0, model.LevelSpacing, 6);
        }

        [Fact]
        public void ArrayEdit_ExpressionPrompts_RowsAndLevelsOfferDefault_ColumnsDoesNot()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            Run(session, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COL", "3", "20", "R", "2", "15", "5", "X");
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));

            Run(session, "ARRAYEDIT", new[] { arrayInsert.Handle }, "R");
            Assert.Equal("Enter the number of rows or [Expression] <2>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between rows or [Total/Expression] <15.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<15.0000>:", session.PromptText);
            Run(session, "7+7");
            Assert.Equal(
                "Specify the incrementing elevation between rows or [Expresson] <5.0000>:",
                session.PromptText
            );
            Run(session, "Expression");
            Assert.Equal("Enter expression<5.0000>:", session.PromptText);

            Run(session, "2+4", "L");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Specify the distance between levels or [Total/Expression] <1.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression<1.0000>:", session.PromptText);

            Run(session, "2+2", "C");
            Assert.Equal("Enter the number of columns or [Expression] <3>:", session.PromptText);
            Run(session, "3");
            Assert.Equal("Specify the distance between columns or [Total/Expression] <20.0000>:", session.PromptText);
            Run(session, "E");
            Assert.Equal("Enter expression:", session.PromptText);
            Run(session, "8+8", "X");
            Assert.False(session.IsRunning);

            CadAssocArray model = CadArrays.ReadArray(document, CadArrays.Find(document.Database, arrayInsert), out _);
            Assert.Equal(2, model.Rows);
            Assert.Equal(14.0, model.RowSpacing, 6);
            Assert.Equal(6.0, model.RowElevation, 6);
            Assert.Equal(2, model.Levels);
            Assert.Equal(4.0, model.LevelSpacing, 6);
            Assert.Equal(3, model.Columns);
            Assert.Equal(16.0, model.ColumnSpacing, 6);
        }
    }
}
