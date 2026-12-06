using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of the annotation code (tables, formulas, fields, DIESEL, annotation scale, TXT2MTXT, Import Text, MTEXT
    /// columns) found: a formula that reads its own cell, a format or a DIESEL call that threw while a drawing opened, the
    /// references of a formula when rows or columns move, and the like. The words AutoCAD 2021 gave for the same input in its
    /// console (a table made by a plugin in accoreconsole, a field typed with TEXT) are those expected.
    /// </summary>
    public class ReviewR3Tests
    {
        private static readonly DateTime Moment = new DateTime(2026, 11, 17, 3, 21, 5);
        private static readonly CultureInfo English = CultureInfo.InvariantCulture;

        private static CadFieldContext Context(CadDocument document) =>
            new CadFieldContext(document, CadFieldContexts.Demand)
            {
                Now = Moment,
                Culture = English,
                Login = "Jane",
            };

        /// <summary>A schedule of five columns, a title, a header and four rows of data (rows 0 to 5, columns 0 to 4), and the handle of it.</summary>
        private static CadDocument Schedule(out string handle)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            CadCommandSession session = Session(document);
            int next = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE" && next++ == 0)
                {
                    ((CadInsertTableRequest)e.Payload).Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "TABLE", P(0, 0), Esc);
            handle = Assert.Single(All<DxfTable>(document.ModelSpace)).Handle;
            return document;
        }

        private static DxfTable TableOf(CadDocument document, string handle) => Entity<DxfTable>(document, handle);

        private static void Number(CadDocument document, string handle, int row, int column, string text) =>
            Assert.True(CadTableEditor.SetText(document, handle, row, column, text).Succeeded);

        private static void Formula(CadDocument document, string handle, int row, int column, string formula)
        {
            CadEditResult result = CadTableEditor.InsertFormula(document, handle, row, column, formula);
            Assert.True(result.Succeeded, result.Message);
        }

        // M1

        [Fact]
        public void ATableFormulaThatReadsItsOwnCell_ShowsHashes_AndDoesNotGrowAtEachUpdate()
        {
            CadDocument document = Schedule(out string handle);
            Number(document, handle, 2, 1, "4");
            Number(document, handle, 3, 1, "6");

            Formula(document, handle, 4, 1, "=Sum(B3:B5)");

            DxfTable table = TableOf(document, handle);
            Assert.Equal("#####", table.TextString(4, 1));
            CadTableEditor.UpdateFields(document, table);
            CadTableEditor.UpdateFields(document, table);
            Assert.Equal("#####", table.TextString(4, 1));
            Assert.Equal("=Sum(B3:B5)", table.GetFormula(4, 1, 0));
        }

        [Fact]
        public void FormulasThatReadEachOtherInALoop_ShowHashes_AsDoesOneReadingThem_AndAnotherLeftAlone()
        {
            CadDocument document = Schedule(out string handle);
            Number(document, handle, 2, 0, "10");

            Formula(document, handle, 5, 0, "=A3*2");
            Formula(document, handle, 5, 1, "=D6+1");
            Formula(document, handle, 5, 2, "=B6+1");
            Formula(document, handle, 5, 3, "=C6+1");
            Formula(document, handle, 5, 4, "=Sum(B6:D6)+1");

            DxfTable table = TableOf(document, handle);
            Assert.Equal(20, Convert.ToDouble(table.GetValue(5, 0, 0)), 9);
            Assert.Equal("#####", table.TextString(5, 1));
            Assert.Equal("#####", table.TextString(5, 2));
            Assert.Equal("#####", table.TextString(5, 3));
            Assert.Equal("#####", table.TextString(5, 4));

            CadTableEditor.UpdateFields(document, table);
            Assert.Equal("#####", table.TextString(5, 3));
            Assert.Equal(20, Convert.ToDouble(table.GetValue(5, 0, 0)), 9);
        }

        // M4: AutoCAD 2021 (a table made by a plugin in accoreconsole, Table.InsertRows and the like, then GetFormula).

        [Theory]
        [InlineData("=Sum(A3:A6)", true, 2, 1, "=Sum(A4:A7)")]
        [InlineData("=Sum(A3:A6)", true, 6, 1, "=Sum(A3:A6)")]
        [InlineData("=Sum(A3:A6)", true, 5, 2, "=Sum(A3:A8)")]
        [InlineData("=Sum(A3:A6)", true, 3, -1, "=Sum(A3:A5)")]
        [InlineData("=Sum(A3:A6)", true, 5, -1, "=Sum(A3:A5)")]
        [InlineData("=Sum(A3:A6)", true, 2, -1, "=Sum(A3:A5)")]
        [InlineData("=Sum(A3:A6)", true, 3, -2, "=Sum(A3:A4)")]
        [InlineData("=A4+B5", true, 3, -1, "=#ERR+B4")]
        [InlineData("=A4+B5", true, 2, 4, "=A8+B9")]
        [InlineData("=Sum(A4:A5)", true, 3, -2, "=Sum(#ERR)")]
        [InlineData("=Sum(A4:A5)", true, 3, -1, "=Sum(A4:A4)")]
        [InlineData("=Sum(A3:B4)", true, 3, -1, "=Sum(A3:B3)")]
        [InlineData("=Sum(A3:B4)", false, 1, 1, "=Sum(A3:C4)")]
        [InlineData("=Sum(A3:B4)", false, 0, 1, "=Sum(B3:C4)")]
        [InlineData("=Sum(A3:B4)", false, 0, -1, "=Sum(A3:A4)")]
        [InlineData("=Sum(A3:B4)", false, 1, -1, "=Sum(A3:A4)")]
        [InlineData("=A4+B5", false, 0, -1, "=#ERR+A5")]
        [InlineData("=$A$3+B6", false, 0, 1, "=$B$3+C6")]
        [InlineData("=$A$3+B6", true, 0, 1, "=$A$4+B7")]
        [InlineData("=sqrt(A3)+log(4)", true, 0, 1, "=sqrt(A4)+log(4)")]
        public void TheReferencesOfAFormula_MoveAsAutoCADMovesThem_WhenRowsOrColumnsAreAddedOrTakenOut(
            string formula,
            bool rows,
            int at,
            int count,
            string expected
        ) => Assert.Equal(expected, CadTableFormula.Move(formula, rows, at, count));

        [Fact]
        public void ARowPutInAboveARange_WidensTheSumThatReadsIt_AndTheRowTakenOutNarrowsIt()
        {
            CadDocument document = Schedule(out string handle);
            Number(document, handle, 2, 0, "10");
            Number(document, handle, 3, 0, "20");
            Number(document, handle, 4, 0, "30");
            Formula(document, handle, 5, 0, "=Sum(A3:A5)");

            Assert.True(CadTableEditor.InsertRow(document, handle, 3, false).Succeeded);

            DxfTable table = TableOf(document, handle);
            Assert.Equal("=Sum(A3:A6)", table.GetFormula(6, 0, 0));
            Assert.Equal(60, Convert.ToDouble(table.GetValue(6, 0, 0)), 9);

            Number(document, handle, 3, 0, "5");
            Assert.Equal(65, Convert.ToDouble(TableOf(document, handle).GetValue(6, 0, 0)), 9);

            Assert.True(CadTableEditor.DeleteRows(document, handle, 3, 1).Succeeded);
            Assert.Equal("=Sum(A3:A5)", TableOf(document, handle).GetFormula(5, 0, 0));
            Assert.Equal(60, Convert.ToDouble(TableOf(document, handle).GetValue(5, 0, 0)), 9);

            Assert.True(CadTableEditor.DeleteRows(document, handle, 3, 1).Succeeded);
            table = TableOf(document, handle);
            Assert.Equal("=Sum(A3:A4)", table.GetFormula(4, 0, 0));
            Assert.Equal(40, Convert.ToDouble(table.GetValue(4, 0, 0)), 9);

            Assert.True(document.Undo());
            Assert.Equal("=Sum(A3:A5)", TableOf(document, handle).GetFormula(5, 0, 0));
        }

        [Fact]
        public void AColumnPutInOrTakenOut_MovesTheFormulasOfTheColumnsAfterIt_AndAReferenceToATakenCellIsAnError()
        {
            CadDocument document = Schedule(out string handle);
            Number(document, handle, 2, 0, "10");
            Formula(document, handle, 5, 1, "=A3*2");
            Formula(document, handle, 5, 2, "=$A$3+B6");

            Assert.True(CadTableEditor.InsertColumn(document, handle, 0, false).Succeeded);
            DxfTable table = TableOf(document, handle);
            Assert.Equal("=B3*2", table.GetFormula(5, 2, 0));
            Assert.Equal("=$B$3+C6", table.GetFormula(5, 3, 0));
            Assert.Equal(20, Convert.ToDouble(table.GetValue(5, 2, 0)), 9);
            Assert.Equal(30, Convert.ToDouble(table.GetValue(5, 3, 0)), 9);

            Assert.True(CadTableEditor.DeleteColumns(document, handle, 1, 1).Succeeded);
            table = TableOf(document, handle);
            Assert.Equal("=#ERR*2", table.GetFormula(5, 1, 0));
            Assert.Equal("#####", table.TextString(5, 1));
        }

        // L1

        [Fact]
        public void TheFormulaEvaluatorLeavesOutTheCellsPastTheTable()
        {
            bool ok = CadTableFormula.TryEvaluate(
                "Sum(A1:ZZZ999999)+Count(B2:C3)",
                (r, c) => r < 2 && c < 2 ? 1.0 : (double?)null,
                (r, c) => r < 2 && c < 2,
                2,
                2,
                out double value,
                out bool whole
            );

            Assert.True(ok);
            Assert.Equal(5.0, value, 9);
            Assert.True(whole);
        }

        // M2

        [Theory]
        [InlineData("%pr99999999999")]
        [InlineData("%lu99999999999999999999%pr2")]
        [InlineData("%pr٣")]
        [InlineData("%ds99999999999%th99999999999")]
        [InlineData("%zs99999999999%au99999999999%tc99999999999%fn99999999999")]
        [InlineData("%ct8[1e999]%pr2")]
        public void AFormatWithANumberTooBigOrNotInAscii_NeverThrows(string format)
        {
            CadFieldFormat parsed = CadFieldFormat.Parse(format);

            Assert.NotNull(parsed.Number(314.159265, false));
        }

        [Fact]
        public void AFieldWhoseFormatIsMalformed_DoesNotStopTheDrawingFromOpening()
        {
            string saved = SavedWithFields();
            string broken = saved.Replace("dd/MM/yyyy", "%pr99999999999");
            Assert.NotEqual(saved, broken);

            CadDocument opened = CadDocument.From(DxfDatabase.Parse(broken), "broken.dxf");

            Assert.NotEmpty(opened.Database.ModelSpace.OfType<DxfDBText>());
        }

        // M3

        [Theory]
        [InlineData("$(index,1e20,abc)", "")]
        [InlineData("$(index,5,a,b)", "")]
        [InlineData("$(index,0,abc)", "abc")]
        [InlineData("$(index,-1,a,b)", " $(INDEX,??) ")]
        [InlineData("$(edtime,1e12,YYYY)", " $(EDTIME,??) ")]
        [InlineData("$(edtime,-1e12,YYYY)", " $(EDTIME,??) ")]
        [InlineData("$(edtime,NaN,YYYY)", " $(EDTIME,??) ")]
        [InlineData("$(edtime,2459000.5,YYYY-MO-DD)", "2020-05-30")]
        [InlineData("$(/,1,0)", " $(/,??) ")]
        [InlineData("$(substr,hello,1e20)", "hello")]
        [InlineData("$(substr,hello,3000000000)", "")]
        [InlineData("$(rtos,3.14159,1e20,2)", "3.14E+00")]
        public void ADieselCallWithAnArgumentOutOfRange_GivesAutoCADsErrorTextOrNothing_NeverAnException(
            string expression,
            string expected
        ) => Assert.Equal(expected, new CadDiesel(null, Moment, English).Evaluate(expression));

        [Fact]
        public void ADieselFieldThatCannotBeWorkedOut_DoesNotStopTheFieldsAfterItOrTheOpening()
        {
            CadDocument document = Plan();
            DxfDatabase database = document.Database;
            DxfDBText first = First<DxfDBText>(document);
            var second = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, -60, 0),
                Height = 2.5,
            };
            var third = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, -70, 0),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(second);
            database.ModelSpace.AppendEntity(third);
            CadFields.Set(first, "%<\\AcDiesel $(edtime,2459000.5,YYYY)>%", Context(document));
            CadFields.Set(second, "%<\\AcDiesel $(index,0,abc)>%", Context(document));
            CadFields.Set(third, "Drawn %<\\AcVar Date \\f \"dd/MM/yyyy\">%", Context(document));
            Assert.Equal("Drawn 17/11/2026", third.TextString);

            string broken = database
                .ToText()
                .Replace("$(edtime,2459000.5,YYYY)", "$(edtime,1e12,YYYY)")
                .Replace("$(index,0,abc)", "$(index,1e20,abc)");
            CadDocument opened = CadDocument.From(DxfDatabase.Parse(broken), "broken.dxf");

            DxfDBText[] texts = opened.Database.ModelSpace.OfType<DxfDBText>().ToArray();
            Assert.Equal(3, texts.Length);
            Assert.Equal("Drawn " + DateTime.Now.ToString("dd/MM/yyyy", English), texts[2].TextString);
        }

        // L2

        [Fact]
        public void TheAngleFieldOfALinePointingDown_IsBetweenNoughtAndTwoPi_AsAutoCADsAngleIs()
        {
            CadDocument document = Plan();
            DxfLine line = First<DxfLine>(document);
            line.StartPoint = new GeoPoint3(30, 40, 0);
            line.EndPoint = new GeoPoint3(0, 0, 0);
            DxfDBText text = First<DxfDBText>(document);
            string number = ulong.Parse(line.Handle, NumberStyles.HexNumber).ToString(English);

            CadFields.Set(
                text,
                "%<\\AcObjProp Object(%<\\_ObjId " + number + ">%).Angle \\f \"%au0%pr2\">%",
                Context(document)
            );

            Assert.Equal("233.13", text.TextString);
        }

        // L3

        [Fact]
        public void AnnoAutoScale3_TakesTheObjectsOnLayersThatAreNotLocked_OffAndFrozenOnesToo()
        {
            foreach (int value in new[] { 1, 2, 3, 4 })
            {
                CadDocument document = Blank();
                DxfDatabase db = document.Database;
                DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection(
                    "ACDB_ANNOTATIONSCALES"
                );

                foreach (double d in new[] { 1.0, 100.0 })
                {
                    scales.AddContext(
                        new DxfAnnotationScale
                        {
                            Name = "1:" + d.ToString("0"),
                            PaperUnits = 1,
                            DrawingUnits = d,
                        }
                    );
                }

                db.Cannoscale = "1:1";
                string[] layers = { "0", "LOCKED", "FROZEN", "OFF", "LOCKEDOFF" };

                foreach (string layer in layers.Skip(1))
                {
                    db.LayerTable.Add(new DxfLayerTableRecord { Name = layer });
                }

                db.LayerTable["LOCKED"].IsLocked = true;
                db.LayerTable["FROZEN"].IsFrozen = true;
                db.LayerTable["OFF"].IsOff = true;
                db.LayerTable["LOCKEDOFF"].IsLocked = true;
                db.LayerTable["LOCKEDOFF"].IsOff = true;

                DxfDBText[] texts = layers
                    .Select(layer =>
                    {
                        var text = new DxfDBText
                        {
                            Position = new GeoPoint3(1, 1, 0),
                            TextString = layer,
                            Height = 2.5,
                            Layer = layer,
                        };
                        db.ModelSpace.AppendEntity(text);
                        text.Annotative = DxfAnnotativeStates.True;
                        return text;
                    })
                    .ToArray();

                CadAnnotationScale.Set(db, "1:100", value);

                var scale = (DxfAnnotationScale)scales.GetContext("1:100");
                bool[] expected =
                    value == 1 ? new[] { true, false, false, false, false }
                    : value == 2 ? new[] { true, true, false, false, false }
                    : value == 3 ? new[] { true, false, true, true, false }
                    : new[] { true, true, true, true, true };
                Assert.Equal(expected, texts.Select(t => t.HasContext(scale)).ToArray());
            }
        }

        // L5

        [Theory]
        [InlineData("3000000000", "####")]
        [InlineData("2147483647+1", "####")]
        [InlineData("-3000000000", "####")]
        [InlineData("2147483647", "2147483647")]
        [InlineData("3000000000.0", "3000000000.000000")]
        public void AnAcExprWholeResultBeyondAnInt_IsAnErrorAsAutoCADShowsIt_NotAWrappedNumber(
            string expression,
            string shown
        )
        {
            CadDocument document = Plan();
            DxfDBText text = First<DxfDBText>(document);

            CadFields.Set(text, "%<\\AcExpr " + expression + ">%", Context(document));

            Assert.Equal(shown, text.TextString);
        }

        // L6

        [Fact]
        public void AFormulaNestedTensOfThousandsDeep_IsNoFormula_NotAStackOverflow()
        {
            Assert.False(CadFieldFormula.TryEvaluate(new string('(', 100000) + "1", out _, out _));
            Assert.False(CadFieldFormula.TryEvaluate(new string('-', 100000) + "1", out _, out _));
            Assert.False(
                CadFieldFormula.TryEvaluate("1" + string.Concat(Enumerable.Repeat("^1", 100000)), out _, out _)
            );
            Assert.False(
                CadTableFormula.TryEvaluate(
                    new string('(', 100000) + "1",
                    (r, c) => null,
                    (r, c) => false,
                    6,
                    5,
                    out _,
                    out _
                )
            );
            Assert.False(
                CadTableFormula.TryEvaluate(
                    new string('+', 100000) + "1",
                    (r, c) => null,
                    (r, c) => false,
                    6,
                    5,
                    out _,
                    out _
                )
            );

            Assert.True(CadFieldFormula.TryEvaluate("((((((1))))))+--2", out double value, out _));
            Assert.Equal(3.0, value, 9);
        }

        [Fact]
        public void ADieselVariableThatEvaluatesItself_EndsInsteadOfOverflowingTheStack()
        {
            var diesel = new CadDiesel(name => "$(eval,$(getvar,x))", Moment, English);

            Assert.NotNull(diesel.Evaluate("$(eval,$(getvar,x))"));
        }

        // L4

        [Fact]
        public void TheCsvOfTableexport_IsWrittenInTheSystemsAnsiCodePage_NamedOutright()
        {
            var database = new DxfDatabase("AC1032");
            database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 1, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            table.SetTextString(1, 0, "café");
            CadDocument document = CadDocument.From(database, "t.dxf");
            string folder = Path.Combine(Path.GetTempPath(), "gh-r3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "bom.csv");
                Run(Session(document), "TABLEEXPORT", new[] { table.Handle }, file);

                Encoding ansi = CadCodePages.System();
                Assert.NotNull(ansi);
                Assert.Equal(ansi.GetBytes("\r\ncafé\r\n"), File.ReadAllBytes(file));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // The drawing of the field tests.

        private static CadDocument Plan()
        {
            var database = new DxfDatabase("AC1032");
            database.ModelSpace.AppendEntity(new DxfCircle { Center = new GeoPoint3(100, 100, 0), Radius = 10 });
            database.ModelSpace.AppendEntity(
                new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(30, 40, 0) }
            );
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "x",
                    Position = new GeoPoint3(0, -50, 0),
                    Height = 2.5,
                }
            );
            return CadDocument.From(database, "plan.dxf");
        }

        private static T First<T>(CadDocument document)
            where T : DxfEntity => document.Database.ModelSpace.OfType<T>().First();

        private static string SavedWithFields()
        {
            CadDocument document = Plan();
            CadFields.Set(First<DxfDBText>(document), "Drawn %<\\AcVar Date \\f \"dd/MM/yyyy\">%", Context(document));
            return document.Database.ToText();
        }
    }

    /// <summary>The review's tests of how long a thing takes, which run alone after the rest.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public class ReviewR3SpeedTests
    {
        [Fact]
        public void AFormulaOverARangeTypedPastTheTable_IsWorkedOutInTheTimeOfTheTable()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            CadCommandSession session = Session(document);
            int next = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE" && next++ == 0)
                {
                    ((CadInsertTableRequest)e.Payload).Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "TABLE", P(0, 0), Esc);
            string handle = Assert.Single(All<DxfTable>(document.ModelSpace)).Handle;
            Assert.True(CadTableEditor.SetText(document, handle, 2, 1, "10").Succeeded);

            var watch = Stopwatch.StartNew();
            CadEditResult result = CadTableEditor.InsertFormula(document, handle, 5, 0, "=Sum(B3:ZZ99999)");
            watch.Stop();

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(10, Convert.ToDouble(Entity<DxfTable>(document, handle).GetValue(5, 0, 0)), 9);
            Assert.True(watch.ElapsedMilliseconds < 2000, "It took " + watch.ElapsedMilliseconds + " ms.");
        }

        [Fact]
        public void AnMTextOfStaticColumnsWithAnAbsurdColumnCount_IsLaidOutAtOnce()
        {
            var database = new DxfDatabase("AC1027");
            var text = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Contents = "one two three four five six seven eight nine ten",
            };
            database.ModelSpace.AppendEntity(text);
            text.SetStaticColumns(30.0, 5.0, 2000000000);

            var watch = Stopwatch.StartNew();
            DisplayList2 list = new DisplayBuilder(database).Build(database.ModelSpace, true);
            watch.Stop();

            Assert.NotEmpty(list.Items);
            Assert.True(watch.ElapsedMilliseconds < 2000, "It took " + watch.ElapsedMilliseconds + " ms.");
        }
    }

    /// <summary>TXT2MTXT, Import Text and DIMJOGLINE, as the second pass of the review found them.</summary>
    public class ReviewR3bTests
    {
        private static string Combine(CadDocument document, params DxfEntity[] texts)
        {
            CadCommandSession session = Run(Session(document), "TXT2MTXT");
            Run(session, texts.Select(t => t.Handle).ToArray(), Enter);
            return string.Join("\n", session.History);
        }

        [Fact]
        public void Txt2Mtxt_TakesNoAttributeDefinition_ItIsFilteredOutAndKept()
        {
            var database = new DxfDatabase("AC1027");
            var attribute = new DxfAttributeDefinition
            {
                Tag = "TAG",
                TextString = "VAL",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            var text = new DxfDBText
            {
                TextString = "hello",
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(attribute);
            database.ModelSpace.AppendEntity(text);
            CadDocument document = CadDocument.From(database, "attdef.dxf");

            string history = Combine(document, attribute, text);

            Assert.False(attribute.IsErased);
            Assert.Contains("1 was filtered out.", history);
            Assert.Equal("hello", Assert.Single(All<DxfMText>(document.ModelSpace)).Contents);
            Assert.Contains("1 text object combined into 1 MTEXT.", history);
        }

        [Fact]
        public void Txt2Mtxt_WritesTheUnderlineAndOverlineOfATextAsMTextCodes_AndKeepsItsElevation()
        {
            var database = new DxfDatabase("AC1027");
            var text = new DxfDBText
            {
                TextString = "%%uAB%%u 50%%d %%oX %%065",
                Position = new GeoPoint3(0, 10, 50),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(text);
            CadDocument document = CadDocument.From(database, "codes.dxf");

            Combine(document, text);

            DxfMText combined = Assert.Single(All<DxfMText>(document.ModelSpace));
            Assert.Equal("\\LAB\\l 50%%d \\OX A\\o", combined.Contents);
            Assert.Equal(50.0, combined.Location.Z, 9);
        }

        [Fact]
        public void Txt2Mtxt_ClosesAnUnderlineLeftOpenAtTheEndOfTheText()
        {
            var database = new DxfDatabase("AC1027");
            var text = new DxfDBText
            {
                TextString = "%%uAB",
                Position = new GeoPoint3(0, 10, 0),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(text);
            CadDocument document = CadDocument.From(database, "open.dxf");

            Combine(document, text);

            Assert.Equal("\\LAB\\l", Assert.Single(All<DxfMText>(document.ModelSpace)).Contents);
        }

        [Fact]
        public void ARichTextWhoseLettersAreWrittenInItsCodePage_ImportsAsThoseLetters()
        {
            string cyrillic =
                "{\\rtf1\\ansi\\ansicpg1251\\deff0{\\fonttbl{\\f0\\fnil\\fcharset204 Arial;}}\\f0\\fs20 \\'cf\\'f0\\'e8\\par}";
            string greek =
                "{\\rtf1\\ansi\\ansicpg1253\\deff0{\\fonttbl{\\f0\\fnil\\fcharset161 Arial;}}\\f0 \\'e1\\'e2\\par}";
            string vietnamese =
                "{\\rtf1\\ansi\\ansicpg1258\\deff0{\\fonttbl{\\f0\\fnil\\fcharset163 Arial;}}\\f0 \\'d0\\par}";
            string japanese =
                "{\\rtf1\\ansi\\ansicpg932\\deff0{\\fonttbl{\\f0\\fnil\\fcharset128 MS Gothic;}}\\f0 \\'82\\'a0x\\par}";
            string western =
                "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Arial;}}\\f0 caf\\'e9 \\'93q\\'94\\par}";

            Assert.Equal("При", CadMTextImport.FromRtf(cyrillic, 2.5).Paragraphs[0].Text);
            Assert.Equal("αβ", CadMTextImport.FromRtf(greek, 2.5).Paragraphs[0].Text);
            Assert.Equal("Đ", CadMTextImport.FromRtf(vietnamese, 2.5).Paragraphs[0].Text);
            Assert.Equal("あx", CadMTextImport.FromRtf(japanese, 2.5).Paragraphs[0].Text);
            Assert.Equal("café “q”", CadMTextImport.FromRtf(western, 2.5).Paragraphs[0].Text);
        }

        private const string Japanese =
            "{\\rtf1\\ansi\\ansicpg932\\deff0{\\fonttbl{\\f0\\fnil\\fcharset128 MS Gothic;}}\\f0";

        [Fact]
        public void TheFallbackBytesOfAUnicodeLetter_AreSkippedAsBytes_WhateverTheCodePageMakesOfThem()
        {
            // \uc2: the two bytes of the pair after ስ4 stand in for it, and the letter after them is the text's.
            Assert.Equal(
                "あabc",
                CadMTextImport.FromRtf(Japanese + "\\uc2\\u12354\\'82\\'a0abc\\par}", 2.5).Paragraphs[0].Text
            );
            Assert.Equal(
                "あいx",
                CadMTextImport
                    .FromRtf(Japanese + "\\uc2\\u12354\\'82\\'a0\\u12356\\'82\\'a2x\\par}", 2.5)
                    .Paragraphs[0]
                    .Text
            );

            // The skip does not carry over a paragraph: it was used up by the pair.
            CadMTextContent content = CadMTextImport.FromRtf(Japanese + "\\uc2\\u12354\\'82\\'a0\\par abc\\par}", 2.5);
            Assert.Equal("あ", content.Paragraphs[0].Text);
            Assert.Equal("abc", content.Paragraphs[1].Text);

            // \uc1 with one byte of a single-byte page.
            Assert.Equal(
                "Жz",
                CadMTextImport
                    .FromRtf(
                        "{\\rtf1\\ansi\\ansicpg1251\\deff0{\\fonttbl{\\f0\\fnil\\fcharset204 Arial;}}\\f0\\uc1\\u1046\\'c6z\\par}",
                        2.5
                    )
                    .Paragraphs[0]
                    .Text
            );
        }

        [Fact]
        public void ATrailByteWrittenAsItIs_CompletesThePairOfItsLeadByte()
        {
            // 0x83 0x65 is Shift-JIS katakana TE; the second byte comes as the letter e.
            Assert.Equal("テ", CadMTextImport.FromRtf(Japanese + " \\'83e\\par}", 2.5).Paragraphs[0].Text);
            Assert.Equal("テx", CadMTextImport.FromRtf(Japanese + " \\'83\\'65x\\par}", 2.5).Paragraphs[0].Text);

            // A byte that leads no pair is a letter by itself, and the letter after it is not taken as its trail.
            Assert.Equal("Ax", CadMTextImport.FromRtf(Japanese + " \\'41x\\par}", 2.5).Paragraphs[0].Text);
        }

        [Fact]
        public void ATextFileThatIsNotUtf8_IsReadInTheSystemsAnsiCodePage()
        {
            string path = Path.Combine(Path.GetTempPath(), "gh-r3-" + Guid.NewGuid().ToString("N") + ".txt");
            Encoding ansi = CadCodePages.System();
            byte[] bytes = ansi.GetBytes("café").Concat(new byte[] { 0xFF }).ToArray();

            try
            {
                File.WriteAllBytes(path, bytes);
                Assert.Equal(ansi.GetString(bytes), CadMTextImport.FromFile(path, 2.5).PlainText);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ADimensionWhoseTwoPointsCoincide_GetsAJogOfNumbers_NotNaN()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            DxfRotatedDimension dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            string handle = dimension.Handle;
            dimension.XLine2Point = dimension.XLine1Point;

            Run(session, "DJL");
            Run(session, (object)new[] { handle });
            Run(session, P(20, -28));

            dimension = Entity<DxfRotatedDimension>(document, handle);
            var jog = dimension.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
            Assert.NotNull(jog);
            Assert.DoesNotContain(jog, g => g.Value.Contains("NaN"));
        }
    }
}
