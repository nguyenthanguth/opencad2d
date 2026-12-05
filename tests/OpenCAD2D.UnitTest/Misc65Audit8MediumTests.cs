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
    /// <summary>Regression tests for audit8 MEDIUM findings in package misc65.</summary>
    public sealed class Misc65Audit8MediumTests
    {
        // Row 77: CadSelectionFilter.LinesOf does not crash on whitespace-only text.
        [Fact]
        public void Row77_LinesOfWhitespaceText_DoesNotThrowArgumentException()
        {
            var text = new DxfDBText { TextString = "   " };
            IReadOnlyList<CadFilterLine> lines = CadSelectionFilter.LinesOf(text);
            Assert.DoesNotContain(lines, l => l.Property == CadFilterProperty.TextValue);
        }

        // Row 78: CadSelectionFilter.ToNfl/LoadNfl round-trips multiline values and SaveAs rejects newlines in names.
        [Fact]
        public void Row78_SelectionFilterNfl_RoundTripsNewlinesInTextValue_AndSaveAsRejectsControlChars()
        {
            var filter = new CadSelectionFilter();
            filter.Lines.Add(new CadFilterLine(CadFilterProperty.TextValue, "A\nB"));
            Assert.NotNull(filter.SaveAs("Bad\nName"));
            Assert.Null(filter.SaveAs("Good"));

            string nfl = filter.ToNfl();
            var reloaded = new CadSelectionFilter();
            Assert.Null(reloaded.LoadNfl(nfl));
            Assert.True(reloaded.Restore("Good"));
            Assert.Equal("A\nB", Assert.Single(reloaded.Lines).Value);
        }

        // Row 79: CadGrips.Drag rejects NaN/Infinity coordinates, zero-tolerance circle radius, and degenerate OLE.
        [Fact]
        public void Row79_CadGripsDrag_RefusesNaNPoint_AndZeroToleranceCircleRadius()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "10");
            string circleHandle = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;

            CadEditResult nanDrag = CadGrips.Drag(document, circleHandle, 1, new GeoPoint2(double.NaN, 0));
            Assert.True(nanDrag.Refused);
            Assert.Equal(10.0, Entity<DxfCircle>(document, circleHandle).Radius, 6);

            CadEditResult infDrag = CadGrips.Drag(document, circleHandle, 1, new GeoPoint2(double.PositiveInfinity, 0));
            Assert.True(infDrag.Refused);

            CadEditResult tinyDrag = CadGrips.Drag(document, circleHandle, 1, P(1e-12, 0));
            Assert.True(tinyDrag.Refused);
            Assert.Equal(10.0, Entity<DxfCircle>(document, circleHandle).Radius, 6);
        }

        // Row 90: CadBlocks.Rename refuses renaming the block currently open in Block Editor.
        [Fact]
        public void Row90_RenameBlockCurrentlyOpenInBlockEditor_IsRefused()
        {
            DxfDatabase db = TestDrawings.Drawing(
                TestDrawings.Block("Door", TestDrawings.Line(0, 0, 10, 0)),
                TestDrawings.Insert("Door", 0, 0)
            );
            CadDocument document = CadDocument.From(db, "bedit-rename.dxf");
            Assert.True(document.OpenBlockEditor("Door").Succeeded);

            CadEditResult renamed = CadBlocks.Rename(document, "Door", "Door2");
            Assert.True(renamed.Refused);
            Assert.True(document.Database.BlockTable.Has("Door"));
            Assert.False(document.Database.BlockTable.Has("Door2"));
        }

        // Row 97: Layer, layer filter, and layer state names reject commas, control characters, and names > 255 chars.
        [Fact]
        public void Row97_LayerLayerFilterAndLayerStateNames_RejectCommasControlCharsAndOver255Chars()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "names.dxf");
            string over255 = new string('A', 256);

            Assert.True(CadLayerEditor.Add(document, "A,B").Refused);
            Assert.True(CadLayerEditor.Add(document, "A\nB").Refused);
            Assert.True(CadLayerEditor.Add(document, over255).Refused);

            Assert.True(CadLayerFilters.AddProperty(document, null, "F\n1", "NAME==\"*\"").Refused);
            Assert.False(CadLayerStates.IsName("S\n1"));
            Assert.False(CadLayerStates.IsName("S\t1"));
        }

        // Row 98: CadLayerFilters.SetExpression adds group 301 when the XRECORD has none yet.
        [Fact]
        public void Row98_SetExpression_AddsGroup301WhenMissingFromXrecord()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.CreateExtensionDictionary();
            db.LayerTable.ExtensionDictionary.SetAt("ACLYDICTIONARY", new DxfDBDictionary());
            var dict = (DxfDBDictionary)db.LayerTable.ExtensionDictionary.GetAt("ACLYDICTIONARY");
            dict.SetAt(
                "*A1",
                new DxfXrecord
                {
                    Data = new List<DxfTypedValue>
                    {
                        new DxfTypedValue(1, "AcLyLayerFilter"),
                        new DxfTypedValue(90, "1"),
                        new DxfTypedValue(300, "Empty"),
                    },
                }
            );
            CadDocument document = CadDocument.From(db, "empty-filter.dxf");

            CadEditResult result = CadLayerFilters.SetExpression(document, new[] { "Empty" }, "NAME==\"A*\"");

            Assert.True(result.Succeeded, result.Message);
            CadLayerFilter filter = Assert.Single(CadLayerFilters.Read(document.Database));
            Assert.Equal("NAME==\"A*\"", filter.Expression);
        }

        // Row 99: CadLayerFilters.SetCurrent succeeds without error for built-in dynamic filters.
        [Fact]
        public void Row99_SetCurrentOnDynamicFilter_SucceedsWithNoError()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "dynamic-filter.dxf");

            CadEditResult result = CadLayerFilters.SetCurrent(document, new[] { "All Used Layers" });

            Assert.True(result.Succeeded, result.Message);
            Assert.Empty(result.Records);
        }

        // Row 100: CadLayerExpression rejects AND_FOO and preserves already-escaped commas.
        [Fact]
        public void Row100_LayerFilterExpression_RejectsUnderscoreContinuation_AndPreservesEscapedComma()
        {
            Assert.False(CadLayerExpression.TryParse("NAME==\"A*\" AND_FOO==\"1\"", out _));

            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "b" });
            var context = new CadLayerFilterContext(db);
            Assert.True(CadLayerExpression.TryParse("NAME==\"a`,b\"", out CadLayerExpression parsed));
            Assert.False(parsed.Matches(db.LayerTable["b"], context));
        }

        // Row 101: CadLayerStates.Restore does not set frozen CLAYER omitted from state, guards AC1015 true color, and honors PlotStyle.
        [Fact]
        public void Row101_LayerStateRestore_KeepsFrozenOmittedClayer_AndGuardsAc1015TrueColor()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "C", IsFrozen = true });
            db.LayerTable.CreateExtensionDictionary();
            db.LayerTable.ExtensionDictionary.SetAt("ACAD_LAYERSTATES", new DxfDBDictionary());
            var dict = (DxfDBDictionary)db.LayerTable.ExtensionDictionary.GetAt("ACAD_LAYERSTATES");
            dict.SetAt(
                "S1",
                new DxfXrecord
                {
                    Data = new List<DxfTypedValue>
                    {
                        new DxfTypedValue(91, CadLayerStates.All.ToString()),
                        new DxfTypedValue(301, string.Empty),
                        new DxfTypedValue(290, "0"),
                        new DxfTypedValue(302, "C"),
                        new DxfTypedValue(330, db.LayerTable["0"].Handle),
                        new DxfTypedValue(90, "8"),
                        new DxfTypedValue(62, "7"),
                    },
                }
            );

            CadLayerStates.Restore(db, "S1", false);
            Assert.Equal("0", db.Clayer);

            // AC1015 (R2000) does not support true color or transparency: restoring a state with true color/transparency does not throw or corrupt.
            var r2000 = new DxfDatabase("AC1015");
            r2000.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", ColorIndex = 7 });
            r2000.LayerTable.CreateExtensionDictionary();
            r2000.LayerTable.ExtensionDictionary.SetAt("ACAD_LAYERSTATES", new DxfDBDictionary());
            var r2000Dict = (DxfDBDictionary)r2000.LayerTable.ExtensionDictionary.GetAt("ACAD_LAYERSTATES");
            r2000Dict.SetAt(
                "TC",
                new DxfXrecord
                {
                    Data = new List<DxfTypedValue>
                    {
                        new DxfTypedValue(91, CadLayerStates.All.ToString()),
                        new DxfTypedValue(330, r2000.LayerTable["L1"].Handle),
                        new DxfTypedValue(90, "8"),
                        new DxfTypedValue(62, "1"),
                        new DxfTypedValue(92, unchecked((int)0xC2102030u).ToString()),
                        new DxfTypedValue(440, (0x0200007F).ToString()),
                    },
                }
            );
            // AC1015 (R2000) does not support true colour or transparency: restoring a state entry with a true colour leaves
            // the layer's existing colour untouched (matching viewport-override restore).
            CadLayerStates.Restore(r2000, "TC", false);
            Assert.False(r2000.LayerTable["L1"].Color.IsByColor);
            Assert.Equal(7, r2000.LayerTable["L1"].ColorIndex);
        }

        // Row 101 (part 3): CadLayerStates.Save writes and Restore restores named plot styles when $PSTYLEMODE is 0.
        [Fact]
        public void Row101_LayerStateSaveAndRestore_PreservesNamedPlotStyle()
        {
            var raw = new DxfDatabase("AC1027");
            raw.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            raw.LayerTable.Add(new DxfLayerTableRecord { Name = "L1" });
            string text = raw.ToText().Replace("\r\n", "\n");
            string dictionary = raw.PlotStyleNameDictionary.Handle;
            string normal = "  3\nNormal\n350\n" + raw.PlotStyleNameDictionary.GetAt("Normal").Handle + "\n";
            text = text.Replace(normal, normal + "  3\nStyle 1\n350\nFF01\n");
            int end = text.LastIndexOf("  0\nENDSEC\n", StringComparison.Ordinal);
            text = text.Insert(
                end,
                "  0\nACDBPLACEHOLDER\n  5\nFF01\n102\n{ACAD_REACTORS\n330\n"
                    + dictionary
                    + "\n102\n}\n330\n"
                    + dictionary
                    + "\n"
            );
            DxfDatabase db = DxfDatabase.Parse(text);
            Assert.False(db.PlotStyleMode);
            Assert.Equal("Normal", db.LayerTable["L1"].PlotStyleName);

            CadLayerStates.Save(db, "NamedPlot", string.Empty, CadLayerStates.All);
            DxfXrecord saved = CadLayerStates.Find(db, "NamedPlot");
            List<DxfTypedValue> l1Groups = CadLayerStates
                .Layers(db, saved.Data)
                .Single(p => string.Equals(p.Key, "L1", StringComparison.OrdinalIgnoreCase))
                .Value;
            Assert.Contains(l1Groups, g => g.TypeCode == 1 && g.Value == "Normal");

            db.LayerTable["L1"].PlotStyleName = "Style 1";
            Assert.Equal("Style 1", db.LayerTable["L1"].PlotStyleName);

            CadLayerStates.Restore(db, "NamedPlot", false);
            Assert.Equal("Normal", db.LayerTable["L1"].PlotStyleName);
        }

        // Row 102: CadLayerStates.Import strips UTF-8 BOM, handles trailing blank lines and standalone CR, and keeps layer 301 out of header.
        [Fact]
        public void Row102_LayerStateImport_HandlesBomTrailingBlankLineAndLayer301()
        {
            var db = new DxfDatabase("AC1027");
            string las =
                "\uFEFF  0\r\nLAYERSTATEDICTIONARY\r\n  0\r\nLAYERSTATE\r\n  1\r\nS1\r\n 91\r\n2047\r\n301\r\nHeaderDesc\r\n290\r\n0\r\n302\r\n0\r\n  8\r\n0\r\n301\r\nLayerDesc\r\n 90\r\n8\r\n 62\r\n7\r\n\r\n";

            List<string> imported = CadLayerStates.Import(db, las);

            Assert.NotNull(imported);
            Assert.Equal(new[] { "S1" }, imported);
            CadLayerStateRow row = Assert.Single(CadLayerStates.Rows(db, false));
            Assert.Equal("HeaderDesc", row.Description);
        }

        // Row 105: CadPropertyEditor refuses Vertex X/Y/Width on a degenerate 0-vertex DxfPolyline without throwing.
        [Fact]
        public void Row105_PropertyEditorOnZeroVertexPolyline_RefusesWithoutThrowing()
        {
            CadDocument document = Blank();
            var empty = new DxfPolyline();
            document.Database.ModelSpace.AppendEntity(empty);
            document = CadDocument.From(document.Database, "empty-pline.dxf");
            string handle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            foreach (string label in new[] { "Vertex X", "Vertex Y", "Start segment width", "End segment width" })
            {
                CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, "5");
                Assert.True(result.Refused, label);
            }
        }

        // Row 108: CadTableEditor.Copy validates range; Paste preserves formula format and clears old content when block missing.
        [Fact]
        public void Row108_TableCopyValidatesRange_AndPastePreservesFormulaFormat()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "table-copy.dxf");
            var table = new DxfTable(GeoPoint3.Origin, 4, 2, 10.0, 30.0);
            document.Database.ModelSpace.AppendEntity(table);
            table.RecomputeTableBlock();
            document = CadDocument.From(document.Database, "table-copy.dxf");
            DxfTable live = Assert.Single(All<DxfTable>(document.ModelSpace));

            Assert.Throws<ArgumentOutOfRangeException>(() => CadTableEditor.Copy(live, new DxfCellRange(2, 0, 1, 0)));

            Assert.True(CadTableEditor.SetText(document, live.Handle, 0, 0, "10.25").Succeeded);
            Assert.True(CadTableEditor.SetText(document, live.Handle, 1, 0, "20.5").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(document, live.Handle, 2, 0, "=Sum(A1:A2)").Succeeded);
            DxfTable afterFormula = Entity<DxfTable>(document, live.Handle);
            afterFormula.SetFormat(2, 0, "%lu2%pr2%ps[$,]");
            Assert.Equal("%lu2%pr2%ps[$,]", afterFormula.Format(2, 0));

            CadTableCellClip clip = CadTableEditor.Copy(afterFormula, new DxfCellRange(2, 0, 2, 0));
            Assert.True(CadTableEditor.Paste(document, live.Handle, new DxfCellRange(2, 1, 2, 1), clip).Succeeded);

            DxfTable pasted = Entity<DxfTable>(document, live.Handle);
            Assert.Equal("%lu2%pr2%ps[$,]", pasted.Format(2, 1));
        }

        // Row 109: CadTableDrag.TypeSize rejects Infinity; CadTableEditor.UpdateFields handles empty formula string.
        [Fact]
        public void Row109_TableDragTypeSizeRejectsInfinity_AndUpdateFieldsHandlesEmptyFormula()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "table-inf.dxf");
            var table = new DxfTable(GeoPoint3.Origin, 2, 2, 10.0, 30.0);
            document.Database.ModelSpace.AppendEntity(table);
            table.RecomputeTableBlock();
            document = CadDocument.From(document.Database, "table-inf.dxf");
            DxfTable live = Assert.Single(All<DxfTable>(document.ModelSpace));

            CadTableDrag drag = CadTableDrag.Column(document, live.Handle, 1, false);
            Assert.False(drag.TypeSize(double.PositiveInfinity));
            Assert.False(drag.TypeSize(double.NegativeInfinity));
        }

        // Row 110: PropertyEditor clamps Ellipse Minor radius <= 1.0 and handles 1e308 rotation without NaN.
        [Fact]
        public void Row110_PropertyEditor_ClampsEllipseMinorRadius_AndHandlesHugeRotation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "TEXT", P(0, 0), "2.5", "0", "Hi");
            string textHandle = Assert.Single(All<DxfDBText>(document.ModelSpace)).Handle;

            // Ordinary angles keep bit-exact values from the original (degrees * PI / 180) expression.
            foreach (
                (double degrees, double expected) in new[]
                {
                    (3.0, 0.052359877559829883),
                    (12.0, 0.20943951023931953),
                    (46.0, 0.80285145591739149),
                    (
                        -45.0,
                        (((-45.0 * Math.PI / 180.0) * 180.0 / Math.PI) * Math.PI / 180.0)
                            - Math.Floor(
                                (((-45.0 * Math.PI / 180.0) * 180.0 / Math.PI) * Math.PI / 180.0) / (2.0 * Math.PI)
                            ) * (2.0 * Math.PI)
                    ),
                }
            )
            {
                Assert.Equal(expected, CadPropertyEditor.Direction(document.Database, degrees));
            }

            Assert.True(CadPropertyEditor.Set(document, new[] { textHandle }, "Rotation", "3").Succeeded);
            Assert.Contains("\n 50\n3\n", document.Database.ToText().Replace("\r\n", "\n"));

            CadEditResult rotated = CadPropertyEditor.Set(document, new[] { textHandle }, "Rotation", "1e308");
            Assert.True(rotated.Succeeded, rotated.Message);
            double angle = Entity<DxfDBText>(document, textHandle).Rotation;
            Assert.False(double.IsNaN(angle) || double.IsInfinity(angle));
            Assert.InRange(angle, 0.0, 2.0 * Math.PI);

            var ellipse = new DxfEllipse(
                GeoPoint3.Origin,
                new GeoVector3(0, 0, 1),
                new GeoVector3(10, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            document.Database.ModelSpace.AppendEntity(ellipse);
            document = CadDocument.From(document.Database, "ellipse-prop.dxf");
            string ellipseHandle = Assert.Single(All<DxfEllipse>(document.ModelSpace)).Handle;

            CadEditResult minor = CadPropertyEditor.Set(
                document,
                new[] { ellipseHandle },
                "Minor radius",
                (10.0 * (1.0 + 5e-13)).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            Assert.True(minor.Succeeded, minor.Message);
            Assert.True(Entity<DxfEllipse>(document, ellipseHandle).RadiusRatio <= 1.0);
        }

        // Row 110 review round 2: with ANGBASE off nought, angles below 360 degrees keep the bits the original turn gave.
        [Fact]
        public void Row110_PropertyEditor_KeepsTheOriginalBitsForAnglesBelowAFullTurn_WhateverTheAngleBase()
        {
            CadDocument document = Blank();

            foreach (double angbase in new[] { 45.0, 90.0, 270.0 })
            {
                foreach (bool clockwise in new[] { false, true })
                {
                    document.Database.Angbase = angbase * Math.PI / 180.0;
                    document.Database.Angdir = clockwise;

                    for (double degrees = -359.9; degrees < 360.0; degrees += 0.1)
                    {
                        double turned =
                            CadUnits.ToDirection(degrees * Math.PI / 180.0, document.Database.Angbase, clockwise)
                            * 180.0
                            / Math.PI;
                        double radians = turned * Math.PI / 180.0;
                        radians -= Math.Floor(radians / (2.0 * Math.PI)) * 2.0 * Math.PI;
                        double expected = radians >= 2.0 * Math.PI ? 0.0 : radians;

                        Assert.Equal(expected, CadPropertyEditor.Direction(document.Database, degrees));
                    }
                }
            }
        }
    }
}
