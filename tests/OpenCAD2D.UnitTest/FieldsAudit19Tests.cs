using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for the verified audit19 findings in Fields.</summary>
    public sealed class FieldsAudit19Tests
    {
        private static readonly CultureInfo English = CultureInfo.InvariantCulture;

        private static CadDocument DrawingWithCircleAndMText(out DxfCircle circle, out DxfMText mtext)
        {
            var db = new DxfDatabase("AC1032");
            circle = new DxfCircle { Center = new GeoPoint3(0, 0, 0), Radius = 10.5 };
            db.ModelSpace.AppendEntity(circle);
            mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            return CadDocument.From(db, "fields19.dxf");
        }

        private static string ReplaceNth(string text, string target, string replacement, int occurrenceIndex)
        {
            int pos = -1;

            for (int i = 0; i <= occurrenceIndex; i++)
            {
                pos = text.IndexOf(target, pos + 1, StringComparison.Ordinal);
                Assert.True(pos >= 0, $"Occurrence {occurrenceIndex} of '{target}' not found.");
            }

            return text.Substring(0, pos) + replacement + text.Substring(pos + target.Length);
        }

        // #8: CadDiesel.Nth int overflow when which == int.MaxValue
        [Fact]
        public void Row08_DieselNthWithIntMaxValueReturnsErrorInsteadOfThrowing()
        {
            var diesel = new CadDiesel(null, new DateTime(2026, 12, 6, 10, 0, 0), English);
            Assert.Equal(" $(NTH,??) ", diesel.Evaluate("$(nth,2147483647,a,b)"));
        }

        // #9: Deeply nested field codes must not overflow the stack in Parse / Codes / Holds / PreserveStored
        [Fact]
        public void Row09_DeeplyNestedFieldsDoNotOverflowStack()
        {
            var db = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            var doc = CadDocument.From(db, "deep.dxf");

            string deep =
                string.Concat(Enumerable.Repeat("%<\\AcExpr ", 200))
                + "1"
                + string.Concat(Enumerable.Repeat(">%", 200));
            CadFields.Set(mtext, deep, new CadFieldContext(doc, CadFieldContexts.Demand));
            Assert.Equal("####", mtext.Contents);
            Assert.NotEmpty(CadFields.CodesOf(mtext));

            // Walk tree iteratively: Parse must bound nesting depth instead of recursing unboundedly.
            int depth = 0;
            DxfField cur = mtext.GetField();

            while (cur != null)
            {
                depth++;
                DxfField[] children = cur.GetChildren();
                cur = children.Length > 0 ? children[0] : null;
            }

            Assert.True(depth <= 40, $"Expected bounded field depth <= 40, got {depth}.");

            string extreme =
                string.Concat(Enumerable.Repeat("%<\\AcExpr ", 10000))
                + "1"
                + string.Concat(Enumerable.Repeat(">%", 10000));
            CadFields.Set(mtext, extreme, new CadFieldContext(doc, CadFieldContexts.Demand));
            Assert.Equal("####", mtext.Contents);
        }

        // #10: AcExpr with nested children must honour both parent and child FIELDEVAL option bits
        [Fact]
        public void Row10_NestedAcExprHonoursOwnAndChildEvaluationOptionBits()
        {
            CadDocument doc = DrawingWithCircleAndMText(out DxfCircle circle, out DxfMText mtext);
            string decHandle = ulong.Parse(circle.Handle, NumberStyles.HexNumber, English).ToString(English);
            string code = "%<\\AcExpr (%<\\AcObjProp Object(%<\\_ObjId " + decHandle + ">%).Radius>% * 2)>%";
            CadFields.Set(mtext, code, new CadFieldContext(doc, CadFieldContexts.Demand));
            Assert.Equal("21.000000", mtext.Contents);

            // The DXF contains three FIELD objects in order: _text (0), AcExpr (1), AcObjProp (2), each with 91=63.
            string dxf = doc.Database.ToText();

            // Case A: Parent AcExpr Option = Plot (4) only, child Option = 63.
            // On Open, parent must NOT overwrite its cached "21.000000" even though radius changed to 99.
            string dxfA = ReplaceNth(dxf, " 91\n63\n", " 91\n4\n", 1);
            DxfDatabase dbA = DxfDatabase.Parse(dxfA);
            dbA.ModelSpace.OfType<DxfCircle>().Single().Radius = 99.0;
            CadDocument docA = CadDocument.From(dbA, "caseA.dxf");
            Assert.Equal("21.000000", docA.Database.ModelSpace.OfType<DxfMText>().Single().Contents);

            // Case B: Parent AcExpr Option = 63, child Option = Plot (4) only.
            // Make AcExpr's stored text stale ("STALE"); on Open, parent MUST still evaluate using child's stored 10.5 -> "21.000000".
            string dxfB = ReplaceNth(dxf, " 91\n63\n", " 91\n4\n", 2);
            dxfB = dxfB.Replace("21.000000", "STALE");
            DxfDatabase dbB = DxfDatabase.Parse(dxfB);
            dbB.ModelSpace.OfType<DxfCircle>().Single().Radius = 99.0;
            CadDocument docB = CadDocument.From(dbB, "caseB.dxf");
            Assert.Equal("21.000000", docB.Database.ModelSpace.OfType<DxfMText>().Single().Contents);
        }

        // #11: CadFieldRequest.Load on AcExpr with nested child fields preserves nested field codes
        [Fact]
        public void Row11_FieldRequestLoadPreservesNestedFieldsInsideAcExpr()
        {
            var doc = CadDocument.From(new DxfDatabase("AC1032"), "req.dxf");
            var context = new CadFieldContext(doc, CadFieldContexts.Demand) { Now = new DateTime(2026, 12, 6) };
            var req = new CadFieldRequest(context);
            const string input = "%<\\AcExpr (%<\\AcVar Date \\f \"yyyy\">% + 1) \\f \"%lu2%pr0\">%";

            Assert.True(req.Load(input));
            Assert.Equal("(%<\\AcVar Date \\f \"yyyy\">% + 1)", req.Expression);
            Assert.Equal(input, req.Code);
            Assert.Equal("2027", req.Preview);
        }

        // #29: DIESEL $(substr,...) parses start/count as 32-bit C integers (wrapping & stopping at non-digits), matching AutoCAD 2021
        [Fact]
        public void Row29_DieselSubstrMatchesAutoCadIntegerParsing()
        {
            var diesel = new CadDiesel(null, new DateTime(2026, 12, 6, 10, 0, 0), English);
            Assert.Equal("h", diesel.Evaluate("$(substr,hello,1,1e20)"));
            Assert.Equal("hello", diesel.Evaluate("$(substr,hello,1,9999999999)"));
            Assert.Equal(string.Empty, diesel.Evaluate("$(substr,hello,1,3000000000)"));
            Assert.Equal("hello", diesel.Evaluate("$(substr,hello,1,2147483647)"));
            Assert.Equal(string.Empty, diesel.Evaluate("$(substr,hello,1,2147483648)"));
            Assert.Equal("he", diesel.Evaluate("$(substr,hello,1,4294967298)"));
            Assert.Equal("el", diesel.Evaluate("$(substr,hello,4294967298,2)"));
            Assert.Equal("hel", diesel.Evaluate("$(substr,hello,1,0x3)"));
            Assert.Equal("01234567", diesel.Evaluate("$(substr,0123456789,1,010)"));
            Assert.Equal(" $(SUBSTR,??) ", diesel.Evaluate("$(substr,hello,.5,2)"));
        }

        // #30: DIESEL $(edtime,0,...) uses current date/time as AutoCAD 2021 does
        [Fact]
        public void Row30_DieselEdTimeZeroUsesCurrentDateTime()
        {
            var now = new DateTime(2026, 12, 5, 15, 30, 0);
            var diesel = new CadDiesel(null, now, English);
            Assert.Equal("2026-12-05", diesel.Evaluate("$(edtime,0,YYYY-MO-DD)"));
            Assert.Equal("15:30", diesel.Evaluate("$(edtime,0,HH:MM)"));
        }

        // #31: Count(A1:A2) on decimal cells is a whole number
        [Fact]
        public void Row31_TableFormulaCountOnDecimalCellsIsWhole()
        {
            Assert.True(
                CadTableFormula.TryEvaluate(
                    "Count(A1:A2)",
                    (r, c) => r == 0 ? 1.5 : 2.5,
                    (r, c) => true,
                    2,
                    1,
                    out double val,
                    out bool isWhole
                )
            );
            Assert.Equal(2.0, val, 9);
            Assert.True(isWhole);
        }

        // #32: PlotScale is a numeric field in CadFieldRequest
        [Fact]
        public void Row32_PlotScaleIsNumericFieldInFieldRequest()
        {
            var db = new DxfDatabase("AC1032");
            DxfLayout layout1 = db.Layouts.First(l => l.LayoutName == "Layout1");
            layout1.Initialize();
            layout1.CustomPrintScale = new DxfCustomScale(1.0, 2.0);
            var textOnLayout = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            layout1.BlockTableRecord.AppendEntity(textOnLayout);
            var doc = CadDocument.From(db, "plotscale.dxf");
            var req = new CadFieldRequest(new CadFieldContext(doc, CadFieldContexts.Demand) { Entity = textOnLayout });
            const string input = "%<\\AcVar PlotScale \\f \"%lu2%pr3\">%";

            Assert.True(req.Load(input));
            Assert.True(req.IsNumberField);
            Assert.Equal(input, req.Code);
            Assert.Equal("0.500", req.Preview);
        }

        // #33: AcVar names colliding with non-AcVar FieldNames load as SystemVariable
        [Fact]
        public void Row33_AcVarNonVariableNameLoadsAsSystemVariable()
        {
            var doc = CadDocument.From(new DxfDatabase("AC1032"), "acvar.dxf");
            var req = new CadFieldRequest(new CadFieldContext(doc, CadFieldContexts.Demand));

            Assert.True(req.Load("%<\\AcVar Formula>%"));
            Assert.Equal(CadFieldType.SystemVariable, req.Name.Type);
            Assert.Equal("Formula", req.Expression);
            Assert.Equal("%<\\AcVar Formula>%", req.Code);

            Assert.True(req.Load("%<\\AcVar CurrentSheetTitle>%"));
            Assert.Equal(CadFieldType.SystemVariable, req.Name.Type);
            Assert.Equal("CurrentSheetTitle", req.Expression);
            Assert.Equal("%<\\AcVar CurrentSheetTitle>%", req.Code);
        }

        // #34: Standalone root non-_text field on DxfMText escapes backslashes and braces
        [Fact]
        public void Row34_StandaloneRootFieldOnMTextEscapesMTextCharacters()
        {
            var db = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Contents = "old",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            var doc = CadDocument.From(db, @"C:\Proj\a.dwg");
            CadFields.Set(mtext, "%<\\AcVar Filename>%", new CadFieldContext(doc, CadFieldContexts.Demand));

            // Point ACAD_FIELD's TEXT entry directly to the child AcVar FIELD (standalone root field, not wrapped in _text).
            DxfField textField = mtext.GetField();
            DxfField childField = textField.GetChildren()[0];
            string dxf = doc.Database.ToText();
            string patched = dxf.Replace(
                "  3\nTEXT\n360\n" + textField.Handle + "\n",
                "  3\nTEXT\n360\n" + childField.Handle + "\n"
            );
            DxfDatabase parsed = DxfDatabase.Parse(patched);
            var reloaded = CadDocument.From(parsed, @"C:\Proj\a.dwg");
            DxfMText mt = reloaded.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.False(mt.GetField().IsTextField);

            CadFields.Update(mt, new CadFieldContext(reloaded, CadFieldContexts.Demand));
            Assert.Equal(@"C:\\Proj\\a.dwg", mt.Contents);
        }

        // #35: UPDATEFIELD reports total table field cells found/updated and skips undo on tables without fields
        [Fact]
        public void Row35_UpdateFieldCountsUnchangedTableFieldsAndSkipsPlainTables()
        {
            var db = new DxfDatabase("AC1032");
            var tableWithFields = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 10, 20);
            db.ModelSpace.AppendEntity(tableWithFields);
            tableWithFields.SetTextString(0, 0, "10");
            tableWithFields.SetTextString(1, 0, "20");
            tableWithFields.SetFormula(2, 0, 0, "=Sum(A1:A2)");
            tableWithFields.SetFormula(2, 1, 0, "=Count(A1:A2)");

            var plainTable = new DxfTable(new GeoPoint3(100, 0, 0), 2, 2, 10, 20);
            db.ModelSpace.AppendEntity(plainTable);
            plainTable.SetTextString(0, 0, "Plain");

            var doc = CadDocument.From(db, "tblfield.dxf");
            CadTableEditor.UpdateFields(doc, tableWithFields);
            CadTableEditor.Redraw(tableWithFields, doc);
            string withFieldsHandle = tableWithFields.Handle;
            string plainHandle = plainTable.Handle;

            CadCommandSession session = EditingDrawings.Session(doc);
            EditingDrawings.Run(session, "UPDATEFIELD", new[] { withFieldsHandle }, EditingDrawings.Enter);
            Assert.Equal("2 field(s) found. 2 field(s) updated.", session.History.Last());

            // Fresh document for plain table to verify zero undo step is recorded
            var db2 = new DxfDatabase("AC1032");
            var plain2 = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10, 20);
            db2.ModelSpace.AppendEntity(plain2);
            plain2.SetTextString(0, 0, "Plain");
            var doc2 = CadDocument.From(db2, "plain.dxf");
            CadCommandSession session2 = EditingDrawings.Session(doc2);
            EditingDrawings.Run(session2, "UPDATEFIELD", new[] { plain2.Handle }, EditingDrawings.Enter);
            Assert.Equal("0 field(s) found. 0 field(s) updated.", session2.History.Last());
            UndoSteps.AssertNoEdit(doc2);
        }

        // #63: Quoted \f inside AcDiesel strips only the \f "..." token and yields $(UPPER,??) as AutoCAD 2021 does
        [Fact]
        public void Row63_DieselFieldWithFormatSwitchInsideQuotesMatchesAutoCad()
        {
            var db = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            db.ModelSpace.AppendEntity(mtext);
            var doc = CadDocument.From(db, "diesel63.dxf");
            var ctx = new CadFieldContext(doc, CadFieldContexts.Demand);

            CadFields.Set(mtext, "%<\\AcDiesel $(upper,\"a \\f \"\"b\"\"\")>%", ctx);
            Assert.Equal(" $(UPPER,??) ", mtext.Contents);

            CadFields.Set(mtext, "%<\\AcExpr(2+3)>%", ctx);
            Assert.Equal("####", mtext.Contents);
        }
    }
}
