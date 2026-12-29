using System;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The parked annotation items of batch P3: the words DIESEL writes where a call cannot be worked out, the references of
    /// a data link's formulas when its rows and columns move, the cells of a deleted cell style, exponent literals in
    /// fields and formulas. Each expected text is what AutoCAD 2021 gave in accoreconsole for the same input.
    /// </summary>
    public class ParkedP3AnnotationTests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private static readonly DateTime Moment = new DateTime(2026, 11, 17, 3, 21, 5);
        private static readonly CultureInfo English = CultureInfo.InvariantCulture;

        private static string Diesel(string expression) =>
            new CadDiesel(
                name => string.Equals(name, "clayer", StringComparison.OrdinalIgnoreCase) ? "0" : null,
                Moment,
                English
            ).Evaluate(expression);

        // 1: DIESEL errors

        [Theory]
        [InlineData("$(FOO)", " $(FOO)?? ")]
        [InlineData("$(foo,1,2)", " $(FOO)?? ")]
        [InlineData("$(not,1)", " $(NOT)?? ")]
        [InlineData("$()", " $()?? ")]
        [InlineData("$( foo )", " $( FOO )?? ")]
        [InlineData("$( strlen,abc)", " $( STRLEN)?? ")]
        [InlineData("$(strlen ,abc)", " $(STRLEN )?? ")]
        [InlineData("x$(foo)y", "x $(FOO)?? y")]
        public void ADieselFunctionThatDoesNotExist_GivesAutoCADsTextWithTheNameInCapitals(
            string expression,
            string expected
        ) => Assert.Equal(expected, Diesel(expression));

        [Theory]
        [InlineData("$(strlen)", " $(STRLEN,??) ")]
        [InlineData("$(fix)", " $(FIX,??) ")]
        [InlineData("$(substr,abc)", " $(SUBSTR,??) ")]
        [InlineData("$(rtos)", " $(RTOS,??) ")]
        [InlineData("$(angtos)", " $(ANGTOS,??) ")]
        [InlineData("$(edtime)", " $(EDTIME,??) ")]
        [InlineData("$(edtime,2459000.5)", " $(EDTIME,??) ")]
        [InlineData("$(if)", " $(IF,??) ")]
        [InlineData("$(if,1)", " $(IF,??) ")]
        [InlineData("$(=)", " $(=,??) ")]
        [InlineData("$(=,1)", " $(=,??) ")]
        [InlineData("$(<,1)", " $(<,??) ")]
        [InlineData("$(=,1,2,3)", " $(=,??) ")]
        [InlineData("$(eq)", " $(EQ,??) ")]
        [InlineData("$(eq,a)", " $(EQ,??) ")]
        [InlineData("$(eq,a,b,c)", " $(EQ,??) ")]
        [InlineData("$(index)", " $(INDEX,??) ")]
        [InlineData("$(index,0)", " $(INDEX,??) ")]
        [InlineData("$(eval)", " $(EVAL,??) ")]
        [InlineData("$(eval,1,2)", " $(EVAL,??) ")]
        [InlineData("$(getenv)", " $(GETENV,??) ")]
        [InlineData("$(getvar)", " $(GETVAR,??) ")]
        public void ADieselFunctionGivenTooFewOrTooManyArguments_GivesAutoCADsErrorText(
            string expression,
            string expected
        ) => Assert.Equal(expected, Diesel(expression));

        [Theory]
        [InlineData("$(fix,abc)", " $(FIX,??) ")]
        [InlineData("$(fix,)", " $(FIX,??) ")]
        [InlineData("$(+,1,abc)", " $(+,??) ")]
        [InlineData("$(+,abc,1)", " $(+,??) ")]
        [InlineData("$(+,1,)", " $(+,??) ")]
        [InlineData("$(-,-,1)", " $(-,??) ")]
        [InlineData("$(*,nan,1)", " $(*,??) ")]
        [InlineData("$(/,Infinity,1)", " $(/,??) ")]
        [InlineData("$(/,6,0)", " $(/,??) ")]
        [InlineData("$(=,a,a)", " $(=,??) ")]
        [InlineData("$(<,abc,abd)", " $(<,??) ")]
        [InlineData("$(!=,a,b)", " $(!=,??) ")]
        [InlineData("$(and,a,b)", " $(AND,??) ")]
        [InlineData("$(and,)", " $(AND,??) ")]
        [InlineData("$(or,abc,1)", " $(OR,??) ")]
        [InlineData("$(xor,1,.5)", " $(XOR,??) ")]
        [InlineData("$(if,x,a,b)", " $(IF,??) ")]
        [InlineData("$(if,,a,b)", " $(IF,??) ")]
        [InlineData("$(substr,abc,x)", " $(SUBSTR,??) ")]
        [InlineData("$(substr,abc,2,x)", " $(SUBSTR,??) ")]
        [InlineData("$(substr,abc,1,)", " $(SUBSTR,??) ")]
        [InlineData("$(rtos,x)", " $(RTOS,??) ")]
        [InlineData("$(rtos,1,x)", " $(RTOS,??) ")]
        [InlineData("$(rtos,1,2,)", " $(RTOS,??) ")]
        [InlineData("$(angtos,x)", " $(ANGTOS,??) ")]
        [InlineData("$(angtos,1,,2)", " $(ANGTOS,??) ")]
        [InlineData("$(edtime,x,YYYY)", " $(EDTIME,??) ")]
        [InlineData("$(index,x,a)", " $(INDEX,??) ")]
        [InlineData("$(index,,a)", " $(INDEX,??) ")]
        [InlineData("$(+,1,$(foo))", " $(+,??) ")]
        [InlineData("$(+,$(/,1,0),1)", " $(+,??) ")]
        [InlineData("$(if,$(foo),a,b)", " $(IF,??) ")]
        public void ADieselFunctionGivenAWordWhereItNeedsANumber_GivesAutoCADsErrorText(
            string expression,
            string expected
        ) => Assert.Equal(expected, Diesel(expression));

        [Theory]
        [InlineData("$(getvar,nosuch)", " $(GETVAR,??) ")]
        [InlineData("$(getvar,nosuch,x)", " $(GETVAR,??) ")]
        [InlineData("$(getvar,)", " $(GETVAR,??) ")]
        [InlineData("$(getvar,1)", " $(GETVAR,??) ")]
        [InlineData("$(getvar,CLAYER )", " $(GETVAR,??) ")]
        [InlineData("$(getvar, clayer)", "0")]
        [InlineData("$(getvar,CLAYER,x)", "0")]
        public void ADieselGetvarOfAVariableThatDoesNotExist_GivesAutoCADsErrorText(
            string expression,
            string expected
        ) => Assert.Equal(expected, Diesel(expression));

        [Theory]
        [InlineData("$(upper)", "")]
        [InlineData("$(substr)", "")]
        [InlineData("$(upper,abc,def)", "ABC")]
        [InlineData("$(strlen,a,b,c)", "1")]
        [InlineData("$(strlen, ab)", "3")]
        [InlineData("$(substr,abc,0)", "")]
        [InlineData("$(substr,abc,5)", "")]
        [InlineData("$(if,0,a)", "")]
        [InlineData("$(if,1,a,b,c)", "a")]
        [InlineData("$(if,0,a,b,c)", "b")]
        [InlineData("$(if,1,a,$(foo))", "a")]
        [InlineData("$(if,0,$(foo),b)", "b")]
        [InlineData("$(+)", "0")]
        [InlineData("$(*)", "1")]
        [InlineData("$(-)", "0")]
        [InlineData("$(/)", "0")]
        [InlineData("$(-,5)", "5")]
        [InlineData("$(/,2)", "2")]
        [InlineData("$(+, 1,2 )", "3")]
        [InlineData("$(+,1abc,1)", "2")]
        [InlineData("$(+,+5,1)", "6")]
        [InlineData("$(+,.5,1)", "1.5")]
        [InlineData("$(+,1e+2,1)", "101")]
        [InlineData("$(+,1e,1)", "2")]
        [InlineData("$(=,1,1.0)", "1")]
        [InlineData("$(<,2,10)", "1")]
        [InlineData("$(!=,1,2)", "1")]
        [InlineData("$(eq,,)", "1")]
        [InlineData("$(eq,a,A)", "0")]
        [InlineData("$(and,6,3)", "2")]
        [InlineData("$(or,4,1)", "5")]
        [InlineData("$(xor,6,3)", "5")]
        [InlineData("$(and)", "1")]
        [InlineData("$(or)", "0")]
        [InlineData("$(xor)", "0")]
        [InlineData("$(and,1,2,3)", "0")]
        [InlineData("$(or,1.2,2.9)", "3")]
        [InlineData("$(and,1,2.7)", "0")]
        [InlineData("$(and,-1,5)", "5")]
        [InlineData("$(or,0x10,0)", "16")]
        [InlineData("$(or,3000000000,0)", "-1294967296")]
        [InlineData("$(if,0.5,a,b)", "b")]
        [InlineData("$(if,-1,a,b)", "a")]
        [InlineData("$(fix,1e20)", "-2147483648")]
        [InlineData("$(fix,-1e20)", "-2147483648")]
        [InlineData("$(fix,-0.5)", "0")]
        [InlineData("$(/,1,3)", "0.33333333")]
        [InlineData("$(/,2,3)", "0.66666667")]
        [InlineData("$(/,-1,3)", "-0.33333333")]
        [InlineData("$(*,1.23456789012,1)", "1.23456789")]
        [InlineData("$(*,1e-5,1)", "0.00001")]
        [InlineData("$(*,-0.5,0)", "0")]
        [InlineData("$(+,0.1,0.2)", "0.3")]
        [InlineData("$(eval,)", "")]
        [InlineData("$(getenv,x)", "")]
        public void ADieselCallAutoCADWorksOut_GivesTheSameAsAutoCAD(string expression, string expected) =>
            Assert.Equal(expected, Diesel(expression));

        // 2: data links move the formulas

        private CadDocument LinkedTable(
            int rows,
            int columns,
            string csv,
            int row,
            int column,
            out string handle,
            out string file
        )
        {
            string folder = _scratch.Make("gh-p3-");
            file = Path.Combine(folder, "parts.csv");
            File.WriteAllText(file, csv);
            var database = new DxfDatabase("AC1032");

            if (database.TableStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            var table = new DxfTable(new GeoPoint3(0, 0, 0), rows, columns, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(database, "plan.dxf");
            handle = table.Handle;
            Assert.True(
                CadDataLinks.Create(document, new CadDataLinkSettings { Name = "Parts", File = file }).Succeeded
            );
            Assert.True(CadDataLinks.LinkCells(document, handle, row, column, "Parts").Succeeded);
            return document;
        }

        private static DxfTable Table(CadDocument document, string handle) => (DxfTable)document.FindEntity(handle);

        [Fact]
        public void ALinkThatGrowsInTheMiddleOfATable_MovesTheFormulasThatReadTheRowsBelowIt_AndUndoPutsThemBack()
        {
            CadDocument document = LinkedTable(
                6,
                2,
                "Mark,Qty\r\nB-12,2\r\n",
                1,
                0,
                out string handle,
                out string file
            );
            Assert.True(CadTableEditor.SetText(document, handle, 5, 0, "7").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(document, handle, 0, 1, "=A6").Succeeded);
            Assert.Equal("7", Table(document, handle).TextString(0, 1));

            File.WriteAllText(file, "Mark,Qty\r\nB-12,2\r\nB-13,3\r\nB-14,4\r\n");
            Assert.Equal(1, CadDataLinks.Update(document, new[] { CadDataLinks.Find(document, "Parts") }).Succeeded);

            DxfTable grown = Table(document, handle);
            Assert.Equal(8, grown.NumRows);
            Assert.Equal("7", grown.TextString(7, 0));
            Assert.Equal("=A8", grown.GetFormula(0, 1, 0));
            Assert.Equal("7", grown.TextString(0, 1));

            Assert.True(document.Undo());
            Assert.Equal("=A6", Table(document, handle).GetFormula(0, 1, 0));
        }

        [Fact]
        public void ALinkThatShrinksInTheMiddleOfATable_MovesTheFormulasThatReadTheRowsBelowIt()
        {
            CadDocument document = LinkedTable(
                8,
                2,
                "Mark,Qty\r\nB-12,2\r\nB-13,3\r\nB-14,4\r\n",
                1,
                0,
                out string handle,
                out string file
            );
            Assert.True(CadTableEditor.SetText(document, handle, 7, 0, "7").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(document, handle, 0, 1, "=Sum(A2:A8)").Succeeded);

            File.WriteAllText(file, "Mark,Qty\r\nB-12,2\r\n");
            Assert.Equal(1, CadDataLinks.Update(document, new[] { CadDataLinks.Find(document, "Parts") }).Succeeded);

            DxfTable shrunk = Table(document, handle);
            Assert.Equal(6, shrunk.NumRows);
            Assert.Equal("7", shrunk.TextString(5, 0));
            Assert.Equal("=Sum(A2:A6)", shrunk.GetFormula(0, 1, 0));
        }

        [Fact]
        public void ALinkThatGrowsAndShrinksInColumns_MovesTheFormulasThatReadTheColumnsRightOfIt()
        {
            CadDocument document = LinkedTable(
                3,
                4,
                "Mark,Qty\r\nB-12,2\r\n",
                0,
                0,
                out string handle,
                out string file
            );
            Assert.True(CadTableEditor.SetText(document, handle, 0, 3, "9").Succeeded);
            Assert.True(CadTableEditor.InsertFormula(document, handle, 2, 0, "=D1").Succeeded);
            Assert.Equal("9", Table(document, handle).TextString(2, 0));

            File.WriteAllText(file, "Mark,Qty,Note\r\nB-12,2,x\r\n");
            Assert.Equal(1, CadDataLinks.Update(document, new[] { CadDataLinks.Find(document, "Parts") }).Succeeded);

            DxfTable grown = Table(document, handle);
            Assert.Equal(5, grown.NumColumns);
            Assert.Equal("=E1", grown.GetFormula(2, 0, 0));
            Assert.Equal("9", grown.TextString(2, 0));

            File.WriteAllText(file, "Mark\r\nB-12\r\n");
            Assert.Equal(1, CadDataLinks.Update(document, new[] { CadDataLinks.Find(document, "Parts") }).Succeeded);

            DxfTable shrunk = Table(document, handle);
            Assert.Equal(3, shrunk.NumColumns);
            Assert.Equal("=C1", shrunk.GetFormula(2, 0, 0));
            Assert.Equal("9", shrunk.TextString(2, 0));
        }

        // 3: a deleted cell style

        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static string Schedule(CadDocument document)
        {
            CadCommandSession session = EditingDrawings.Session(document);
            int next = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE" && next++ == 0)
                {
                    ((CadInsertTableRequest)e.Payload).Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            EditingDrawings.Run(session, "TABLE", EditingDrawings.P(0, 0), EditingDrawings.Esc);
            return Assert.Single(EditingDrawings.All<DxfTable>(document.ModelSpace)).Handle;
        }

        // AutoCAD 2021 (acdb24's AcDbTableStyle::deleteCellStyle, run in accoreconsole on a table committed to the drawing, on
        // an open layer and on a locked one alike) answers eCannotBeErasedByCaller for a cell style a table uses, and
        // isCellStyleInUse is true: it deletes a cell style no table uses, and no table is rewritten.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACellStyleATableUses_IsNotDeleted_OnAnOpenLayerOrALockedOne_AndTheTableIsAsItWas(bool lockedLayer)
        {
            CadDocument document = Metric();
            string handle = Schedule(document);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "PLAN" });
            Table(document, handle).Layer = "PLAN";
            Assert.True(CadTableEditor.CreateCellStyle(document, "Standard", "Heavy", "Header").Succeeded);
            Assert.True(CadTableEditor.SetCellStyle(document, handle, new DxfCellRange(3, 0, 4, 1), "Heavy").Succeeded);
            Assert.True(!lockedLayer || CadLayerEditor.SetLocked(document, "PLAN", true).Succeeded);
            CadUndoStep step = document.NextUndo;

            CadEditResult result = CadTableEditor.DeleteCellStyle(document, "Standard", "Heavy");

            Assert.True(result.Refused);
            Assert.Equal("The cell style \"Heavy\" is used by 1 table and cannot be deleted.", result.Message);
            DxfTable table = Table(document, handle);
            Assert.Equal(101, table.GetCellStyleId(3, 0));
            Assert.Equal(101, table.GetCellStyleId(4, 1));
            Assert.Equal("Heavy", CadTableEditor.CellStyleOf(table, 3, 0));
            Assert.Contains("Heavy", CadTableEditor.CellStyleNames(table));
            Assert.Same(step, document.NextUndo);
        }

        [Fact]
        public void ACellStyleNoTableUsesAnyMore_IsDeleted_SoANewStyleOfTheSameIdTakesNoCellOver_AndUndoBringsItBack()
        {
            CadDocument document = Metric();
            string handle = Schedule(document);
            Assert.True(CadTableEditor.CreateCellStyle(document, "Standard", "Heavy", "Header").Succeeded);
            Assert.True(CadTableEditor.SetCellStyle(document, handle, new DxfCellRange(3, 0, 4, 1), "Heavy").Succeeded);
            Assert.True(CadTableEditor.DeleteCellStyle(document, "Standard", "Heavy").Refused);

            // The cells given back to their row, the style goes.
            Assert.True(CadTableEditor.SetCellStyle(document, handle, new DxfCellRange(3, 0, 4, 1), null).Succeeded);
            Assert.True(CadTableEditor.DeleteCellStyle(document, "Standard", "Heavy").Succeeded);

            Assert.True(CadTableEditor.CreateCellStyle(document, "Standard", "Light", "Data").Succeeded);
            Assert.Equal("Data", CadTableEditor.CellStyleOf(Table(document, handle), 3, 0));
            Assert.Equal("Data", CadTableEditor.CellStyleOf(Table(document, handle), 4, 1));

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Contains("Heavy", CadTableEditor.CellStyleNames(Table(document, handle)));
        }

        // 4: exponent literals

        [Theory]
        [InlineData("3e9", 3e9)]
        [InlineData("3e9+1", 3000000001.0)]
        [InlineData("1.5E-3*2", 0.003)]
        [InlineData("2E+2", 200.0)]
        [InlineData("1e3+2", 1002.0)]
        [InlineData(".5e1", 5.0)]
        [InlineData("5.e1", 50.0)]
        [InlineData("2*1e1", 20.0)]
        [InlineData("-1e1", -10.0)]
        [InlineData("(1e1)^2", 100.0)]
        public void AnExponentLiteralInAFieldFormula_IsARealNumber(string formula, double expected)
        {
            Assert.True(CadFieldFormula.TryEvaluate(formula, out double value, out bool whole));
            Assert.Equal(expected, value, 9);
            Assert.False(whole);
        }

        [Theory]
        [InlineData("2e")]
        [InlineData("1e+")]
        [InlineData("1e-")]
        [InlineData("2E2E")]
        [InlineData("1e2.5")]
        public void AnExponentThatHasNoDigits_IsNoFormula(string formula) =>
            Assert.False(CadFieldFormula.TryEvaluate(formula, out _, out _));

        [Theory]
        [InlineData("3e9", 3e9)]
        [InlineData("1.5E-3*2", 0.003)]
        [InlineData("1e3+A1", 1001.0)]
        [InlineData("Sum(A1:A2)*1E1", 30.0)]
        public void AnExponentLiteralInATableFormula_IsARealNumber(string formula, double expected)
        {
            bool ok = CadTableFormula.TryEvaluate(
                formula,
                (r, c) => r < 2 && c < 1 ? (double?)(r + 1.0) : null,
                (r, c) => r < 2 && c < 1,
                2,
                2,
                out double value,
                out bool whole
            );

            Assert.True(ok);
            Assert.Equal(expected, value, 9);
            Assert.False(whole);
        }

        [Fact]
        public void AnExponentLiteralWithNoDigitsAfterTheE_IsNoTableFormula() =>
            Assert.False(CadTableFormula.TryEvaluate("2e", (r, c) => 1.0, (r, c) => true, 2, 2, out _, out _));

        // Review of P3: a variable the drawing's header lacks, DIESEL numbers beyond a double.

        [Theory]
        [InlineData("$(+,1e400,1)", "1.00000000E+40")]
        [InlineData("$(+,1e100,1)", "10000000001")]
        [InlineData("$(+,1e1234,0)", "1000000000000")]
        [InlineData("$(+,1e-234,0)", "0")]
        [InlineData("$(*,1e300,1e300)", "1.00000000E+60")]
        [InlineData("$(*,1e9,1e9)", "1.00000000E+18")]
        [InlineData("$(+,9e15,0)", "9000000000000000")]
        [InlineData("$(+,1e16,0)", "1.00000000E+16")]
        [InlineData("$(+,-1e16,0)", "-1.00000000E+16")]
        [InlineData("$(*,123456789012345678,1)", "1.23456789E+17")]
        [InlineData("$(+,1.99999999999e25,0)", "2.00000000E+25")]
        [InlineData("$(+,1e999,0)", "1.00000000E+99")]
        [InlineData("$(*,1e30,1e-30)", "1")]
        public void ADieselNumberReadsTwoDigitsOfItsExponent_AndALargeResultIsWrittenInScientificForm(
            string expression,
            string expected
        ) => Assert.Equal(expected, Diesel(expression));

        [Theory]
        // AutoCAD 2021: scientific exponents clamp at +-99, overflows give 0.00000000E+99, NaN gives 0, div0 stays error.
        [InlineData("$(*,1e99,1e99)", "1.00000000E+99")]
        [InlineData("$(*,2e99,3e99)", "6.00000000E+99")]
        [InlineData("$(*,1e50,1e50)", "1.00000000E+99")]
        [InlineData("$(*,-1e99,1e99)", "-1.00000000E+99")]
        [InlineData("$(+,9.999999999e99,0)", "1.00000000E+99")]
        [InlineData("$(*,1e99,1e99,1e99,1e99)", "0.00000000E+99")]
        [InlineData("$(*,-1e99,1e99,1e99,1e99)", "0.00000000E+99")]
        [InlineData("$(/,1e99,1e-99,1e-99,1e-99)", "0.00000000E+99")]
        [InlineData("$(*,1e99,1e99,1e99,1e99,0)", "0")]
        [InlineData("$(/,1,0)", " $(/,??) ")]
        [InlineData("$(+,1e99,1e99)", "2.00000000E+99")]
        // AutoCAD 2021: 9999999999999998 switches to 1.00000000E+16 while smaller 16-digit values stay fixed.
        [InlineData("$(+,9999999999999998,0)", "1.00000000E+16")]
        [InlineData("$(+,-9999999999999998,0)", "-1.00000000E+16")]
        [InlineData("$(-,1e16,2)", "1.00000000E+16")]
        [InlineData("$(+,1234567890123456,0)", "1234567890123456")]
        [InlineData("$(+,9007199254740992,0)", "9007199254740992")]
        [InlineData("$(+,9999999999999994,0)", "9999999999999994")]
        // AutoCAD 2021: 16th-digit rounding around 1e15..1e16 and both signs.
        [InlineData("$(+,1e15,0.5)", "1000000000000000")]
        [InlineData("$(+,1e15,0.625)", "1000000000000000")]
        [InlineData("$(+,1e15,0.75)", "1000000000000001")]
        [InlineData("$(+,1e15,1.5)", "1000000000000001")]
        [InlineData("$(+,1e15,2.5)", "1000000000000002")]
        [InlineData("$(-,-1e15,0.5)", "-1000000000000000")]
        [InlineData("$(+,999999999999999.0,0)", "999999999999999.1")]
        [InlineData("$(+,9999999999999996,0)", "9999999999999998")]
        [InlineData("$(+,-9999999999999996,0)", "-9999999999999998")]
        public void ADieselResultAtTheExtremes_MatchesAutoCAD2021(string expression, string expected) =>
            Assert.Equal(expected, Diesel(expression));

        [Theory]
        // AutoCAD 2021: $(rtos,...) mode > 5 falls through to architectural (4), negative mode negates with DIMZIN 0,
        // negative precision clamps to 0, precision > 8 is kept up to 16 significant digits, and mode/prec read as integers.
        [InlineData("$(rtos,12.5,6,2)", "1'-0 1/2\"")]
        [InlineData("$(rtos,12.5,7,2)", "1'-0 1/2\"")]
        [InlineData("$(rtos,-12.5,6,2)", "-1'-0 1/2\"")]
        [InlineData("$(rtos,12.5,-1,2)", "1.25E+01")]
        [InlineData("$(rtos,12.5,-2,2)", "12.50")]
        [InlineData("$(rtos,12.5,-3,2)", "1'-0.50\"")]
        [InlineData("$(rtos,12.5,-4,2)", "1'-0 1/2\"")]
        [InlineData("$(rtos,12.5,-5,2)", "12 1/2")]
        [InlineData("$(rtos,12.5,-6,2)", "1'-0 1/2\"")]
        [InlineData("$(rtos,12.5,0,2)", " $(RTOS,??) ")]
        [InlineData("$(rtos,12.5,2,-1)", "13")]
        [InlineData("$(rtos,12.5,2,-100)", "13")]
        [InlineData("$(rtos,12.5,1,-1)", "1E+01")]
        [InlineData("$(rtos,12.5,3,-1)", "1'-1\"")]
        [InlineData("$(rtos,12.5,4,-1)", "1'-1\"")]
        [InlineData("$(rtos,12.5,5,-1)", "13")]
        [InlineData("$(rtos,12.5,6,-1)", "1'-1\"")]
        [InlineData("$(rtos,12.5,2,9)", "12.500000000")]
        [InlineData("$(rtos,12.5,2,20)", "12.50000000000000")]
        [InlineData("$(rtos,12.5,2e1,2)", "12.50")]
        [InlineData("$(rtos,12.5,0x3,2)", "1'-0.50\"")]
        [InlineData("$(rtos,12.5,.5,2)", " $(RTOS,??) ")]
        [InlineData("$(rtos,12.5,2,.5)", " $(RTOS,??) ")]
        [InlineData("$(rtos,9999999999999998,2,2)", "1.00E+16")]
        [InlineData("$(rtos,1e99,2,2)", "1.00E+99")]
        [InlineData("$(rtos,0.3,5,40)", "77/256")]
        [InlineData("$(rtos,1e15,4,8)", "1.00000000E+15")]
        [InlineData("$(rtos,1e15,5,8)", "1.00000000E+15")]
        [InlineData("$(rtos,-2147483648,5,2)", "--2147483648 -1/0")]
        public void ADieselRtosCall_MatchesAutoCAD2021AcrossModesAndPrecisions(string expression, string expected) =>
            Assert.Equal(expected, Diesel(expression));

        [Fact]
        public void ADieselRtosCall_UsesDrawingUnitsAndIgnoresDimzinForNegativeModes()
        {
            var diesel = new CadDiesel(
                name =>
                    string.Equals(name, "lunits", StringComparison.OrdinalIgnoreCase) ? "3"
                    : string.Equals(name, "luprec", StringComparison.OrdinalIgnoreCase) ? "2"
                    : string.Equals(name, "dimzin", StringComparison.OrdinalIgnoreCase) ? "8"
                    : null,
                new DateTime(2026, 11, 17),
                CultureInfo.InvariantCulture
            );

            // AutoCAD 2021 with LUNITS=3, LUPREC=2, DIMZIN=8:
            Assert.Equal("1'-0.5\"", diesel.Evaluate("$(rtos,12.5)"));
            Assert.Equal("12.5", diesel.Evaluate("$(rtos,12.5,2)"));
            Assert.Equal("12.5", diesel.Evaluate("$(rtos,12.5,2,4)"));
            Assert.Equal("12.5000", diesel.Evaluate("$(rtos,12.5,-2,4)"));
            Assert.False(diesel.VariableMissed);
        }

        private static CadDocument OneText(out DxfDBText text)
        {
            var database = new DxfDatabase("AC1032");
            text = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(text);
            return CadDocument.From(database, "plan.dxf");
        }

        [Fact]
        public void ADieselFieldOfAVariableTheHeaderLacks_KeepsItsWordsAtRegenWithNoSession()
        {
            CadDocument document = OneText(out DxfDBText text);
            var shown = new CadFieldContext(document)
            {
                Variable = name => name == "cdate" ? "20261117.032105000" : null,
            };
            CadFields.Set(text, "%<\\AcDiesel $(getvar,cdate)>%", shown);
            Assert.Equal("20261117.032105000", text.TextString);

            document.UpdateFields(CadFieldContexts.Regen);

            Assert.Equal("20261117.032105000", text.TextString);
        }

        private const string ExpertField = "%<\\AcDiesel $(getvar,expert)>%";
        private const string UsersField = "%<\\AcDiesel $(getvar,dwgtitled)>%";

        private static CadCommandSession SessionHolding(CadDocument document, string value)
        {
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "EXPERT", value);
            return session;
        }

        [Fact]
        public void ADieselFieldOfASessionVariable_IsWorkedOutAgainByREGEN_WithTheValueTheSessionHoldsThen()
        {
            CadDocument document = OneText(out DxfDBText text);
            CadCommandSession session = SessionHolding(document, "1");
            CadFields.Set(text, ExpertField, CadCommands.FieldContext(session, CadFieldContexts.Demand));
            Assert.Equal("1", text.TextString);

            Run(session, "SETVAR", "EXPERT", "3");
            Assert.Equal("1", text.TextString);
            Run(session, "REGEN");

            Assert.Equal("3", text.TextString);
        }

        [Fact]
        public void ADieselFieldOfASessionVariable_IsWorkedOutAgainByAPlot_WithTheValueTheSessionHoldsThen()
        {
            CadDocument document = OneText(out DxfDBText text);
            CadCommandSession session = SessionHolding(document, "1");
            CadFields.Set(text, ExpertField, CadCommands.FieldContext(session, CadFieldContexts.Demand));
            CadFields.SetEval(document.Database, 31);

            Run(session, "SETVAR", "EXPERT", "3");
            session.Request("-PLOT", document);

            Assert.Equal("3", text.TextString);
        }

        [Fact]
        public void AnAttributeDefinitionDefaultThatIsADieselFieldOfASessionVariable_ShowsTheValue()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "attdef.dxf");
            CadCommandSession session = SessionHolding(document, "4");

            Run(session, "-ATTDEF", Enter, "grid", "Grid letter", ExpertField, "J", "MC", P(100, 100), "3.5", "0");

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal("4", definition.TextString);
        }

        [Fact]
        public void AnAttributeValueTypedInTheEnhancedAttributeEditorAsADieselFieldOfASessionVariable_ShowsTheValue()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "eattedit.dxf");
            CadCommandSession session = SessionHolding(document, "4");
            Run(session, "-ATTDEF", Enter, "grid", "Grid letter", "A", "J", "MC", P(100, 100), "3.5", "0");
            string[] objects = document.ModelSpace.Block.Select(e => e.Handle).ToArray();
            Run(session, "-B", "GB", P(100, 70), objects, Enter);
            Run(session, "-I", "GB", P(0, 0), Enter, Enter, Enter, "C");
            int asked = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "EATTEDIT")
                {
                    var request = (CadAttributeEditRequest)e.Payload;

                    if (asked++ == 0)
                    {
                        request.Rows[0].Value = ExpertField;
                        request.Action = CadDialogAction.Apply;
                    }
                    else
                    {
                        request.Action = CadDialogAction.Ok;
                    }

                    e.Handled = true;
                }
            };

            Run(session, "EATTEDIT", new[] { Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle });

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("4", insert.AttributeCollection.Single().TextString);
        }

        [Fact]
        public void AnAttributeWithADieselFieldOfCdate_ShowsADateAfterAttdefRegenSaveAndOpen_NeverTheErrorWords()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "cdate.dxf");
            CadCommandSession session = Session(document);
            const string pattern = @"^\d{8}\.\d{6}";
            Run(
                session,
                "-ATTDEF",
                Enter,
                "grid",
                "Grid letter",
                "%<\\AcDiesel $(getvar,cdate)>%",
                "J",
                "MC",
                P(100, 100),
                "3.5",
                "0"
            );
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Matches(pattern, definition.TextString);

            string[] objects = document.ModelSpace.Block.Select(e => e.Handle).ToArray();
            Run(session, "-B", "GB", P(100, 70), objects, Enter);
            Run(session, "-I", "GB", P(0, 0), Enter, Enter, Enter, Enter);
            Run(session, "REGEN");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Matches(pattern, insert.AttributeCollection.Single().TextString);
            Assert.Matches(
                pattern,
                Assert.Single(document.Database.BlockTable["GB"].OfType<DxfAttributeDefinition>()).TextString
            );

            string path = Path.Combine(TestRun.Folder("cdate"), "cdate.dxf");
            document.SaveAs(path);
            CadDocument opened = CadDocument.Open(path);
            DxfBlockReference reopened = Assert.Single(All<DxfBlockReference>(opened.ModelSpace));
            Assert.Matches(pattern, reopened.AttributeCollection.Single().TextString);
        }

        [Fact]
        public void ADieselFieldOfAVariableNoSessionHolds_KeepsItsWordsAtQSaveAndRegen_ThroughASession()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-keep-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = OneText(out DxfDBText text);
                var shown = new CadFieldContext(document) { Variable = name => name == "dwgtitled" ? "Rev A" : null };
                CadFields.Set(text, UsersField, shown);
                Assert.Equal("Rev A", text.TextString);
                string path = Path.Combine(folder, "keep.dxf");
                document.SaveAs(path);
                CadCommandSession session = Session(document);

                // DWGTITLED, a name of AutoCAD (C63: USERS1 is held now), is no variable of the session or header: the field cannot be worked out, so it keeps its words.
                Run(session, "QSAVE");
                Assert.Equal("Rev A", text.TextString);
                Assert.Equal("Rev A", Assert.Single(All<DxfDBText>(CadDocument.Open(path).ModelSpace)).TextString);

                Run(session, "REGEN");
                Assert.Equal("Rev A", text.TextString);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ADieselFieldOfASessionVariable_IsWorkedOutAgainByQSAVE_WithTheValueTheSessionHoldsThen()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-qsave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "q.dxf");
                string path = Path.Combine(folder, "q.dxf");
                document.SaveAs(path);
                CadCommandSession session = Session(document);
                Run(session, "SETVAR", "EXPERT", "1");
                Run(session, "-ATTDEF", Enter, "grid", "Grid letter", ExpertField, "J", "MC", P(100, 100), "3.5", "0");
                DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
                Assert.Equal("1", definition.TextString);

                Run(session, "SETVAR", "EXPERT", "3");
                Run(session, "QSAVE");

                Assert.Equal("3", Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace)).TextString);
                // The saved DXF holds "3" written by QSAVE; reopening it in a fresh session re-evaluates EXPERT
                // (a NotSaved session variable starting at 0) to "0" on open, matching AutoCAD 2021.
                Assert.Equal(
                    "3",
                    Assert.Single(DxfDatabase.Open(path).ModelSpace.OfType<DxfAttributeDefinition>()).TextString
                );
                Assert.Equal(
                    "0",
                    Assert.Single(All<DxfAttributeDefinition>(CadDocument.Open(path).ModelSpace)).TextString
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AFieldInsertedInATableCellThroughASession_ReadsTheSessionsVariables()
        {
            CadDocument document = Metric();
            string handle = Schedule(document);
            CadCommandSession session = SessionHolding(document, "4");

            CadEditResult result = CadTableEditor.InsertField(
                document,
                handle,
                2,
                2,
                ExpertField,
                CadCommands.VariableLookup(session)
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal("4", Table(document, handle).TextString(2, 2));
        }

        [Fact]
        public void ADieselFieldOfAVariableNoneHolds_IsTheErrorWordsWhereTheSessionIsAsked_AndLoginNameIsTheLoginOfTheContext()
        {
            CadDocument document = OneText(out DxfDBText text);
            var context = new CadFieldContext(document) { Variable = name => null, Login = "Jane" };

            CadFields.Set(text, "%<\\AcDiesel $(getvar,nosuch)>%", context);
            Assert.Equal(" $(GETVAR,??) ", text.TextString);

            CadFields.Set(text, "%<\\AcDiesel $(getvar,loginname)>%", context);
            Assert.Equal("Jane", text.TextString);
        }
    }
}
