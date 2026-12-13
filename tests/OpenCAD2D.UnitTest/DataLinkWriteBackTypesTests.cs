using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Writing a data link back to an .xlsx workbook: only the cells that changed are written, each keeps its number, date or
    /// boolean type and its number format where the new words read as one, and a cell with a formula is never written over; the
    /// cells nothing changed stay as the workbook holds them (a percent still a number, a date still a date).
    /// </summary>
    public sealed class DataLinkWriteBackTypesTests : IDisposable
    {
        private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        /// <summary>
        /// The workbook of <see cref="DataLinkSpreadsheetTests.Workbook"/> (A2 words, B2 the number 12, C2 25 percent, D2 a date,
        /// B3 7.5 in the format 0.0 mm, C3 a formula, D3 TRUE) linked from A1 to D3 as the link "Parts" to a table of a drawing.
        /// </summary>
        private (CadDocument Document, DxfTable Table, string Path) Linked()
        {
            string path = DataLinkSpreadsheetTests.Workbook(_scratch.Make("gh-dl-wb-"));
            var database = new DxfDatabase("AC1032");

            if (database.TableStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(database, "plan.dxf");
            CadDataLinks.Create(
                document,
                new CadDataLinkSettings
                {
                    Name = "Parts",
                    File = path,
                    RangeKind = CadDataLinkRangeKind.CellRange,
                    Sheet = "Parts",
                    Range = "A1:D3",
                }
            );
            CadEditResult linked = CadDataLinks.LinkCells(document, table.Handle, 0, 0, "Parts");
            Assert.True(linked.Succeeded, linked.Message);
            return (document, table, path);
        }

        private static XElement CellOf(string path, string reference)
        {
            using (ZipArchive zip = ZipFile.OpenRead(path))
            using (Stream stream = zip.GetEntry("xl/worksheets/sheet1.xml").Open())
            {
                return XDocument.Load(stream).Descendants(Main + "c").First(c => (string)c.Attribute("r") == reference);
            }
        }

        private static string Written(string path, string reference) => CellOf(path, reference).ToString();

        [Fact]
        public void AnEditOfOneCell_WritesOnlyThatCell_ThePercentTheDateTheFormulaAndTheNumberStayAsTheyWere()
        {
            (CadDocument document, DxfTable table, string path) = Linked();
            string[] untouched = { "B2", "C2", "D2", "B3", "C3", "D3", "B1", "C1", "D1", "A3" };
            string[] before = untouched.Select(r => Written(path, r)).ToArray();
            CadTableEditor.SetText(document, table.Handle, 1, 0, "Bolt M10");

            CadDataLinkRun run = CadDataLinks.Write(document, new[] { CadDataLinks.Find(document, "Parts") });

            Assert.Equal((1, 0), (run.Succeeded, run.Failed));
            CadSheet back = CadWorkbook.Open(path).ReadSheet("Parts");
            Assert.Equal("Bolt M10", back[1, 0].Text);
            Assert.Equal(before, untouched.Select(r => Written(path, r)).ToArray());
            Assert.Equal(CadSheetCellKind.Number, back[1, 2].Kind);
            Assert.Equal(0.25, back[1, 2].Number);
            Assert.Equal(CadSheetCellKind.Date, back[1, 3].Kind);
            Assert.Equal(44927.0, back[1, 3].Number);
            Assert.Equal("B3*2", (string)CellOf(path, "C3").Element(Main + "f"));
        }

        [Fact]
        public void APercentEdited_StaysANumberInItsFormat_AndTheFormulaThatUsesItGoesOnWorking()
        {
            (CadDocument document, DxfTable table, string path) = Linked();
            CadTableEditor.SetText(document, table.Handle, 1, 2, "30%");

            CadDataLinks.Write(document, new[] { CadDataLinks.Find(document, "Parts") });

            XElement cell = CellOf(path, "C2");
            Assert.Null(cell.Attribute("t"));
            Assert.Equal("1", (string)cell.Attribute("s"));
            Assert.Equal(
                0.3,
                double.Parse((string)cell.Element(Main + "v"), System.Globalization.CultureInfo.InvariantCulture),
                9
            );
            Assert.Equal("30%", CadWorkbook.Open(path).ReadSheet("Parts")[1, 2].Text);
        }

        [Fact]
        public void ADateAndANumberWithAUnitEdited_StayADateAndANumberInTheirFormats()
        {
            (CadDocument document, DxfTable table, string path) = Linked();
            CadTableEditor.SetText(document, table.Handle, 1, 3, "1/15/2023");
            CadTableEditor.SetText(document, table.Handle, 2, 1, "2.5 mm");

            CadDataLinks.Write(document, new[] { CadDataLinks.Find(document, "Parts") });

            CadSheet back = CadWorkbook.Open(path).ReadSheet("Parts");
            Assert.Equal(CadSheetCellKind.Date, back[1, 3].Kind);
            Assert.Equal("1/15/2023", back[1, 3].Text);
            Assert.Equal(CadSheetCellKind.Number, back[2, 1].Kind);
            Assert.Equal(2.5, back[2, 1].Number);
            Assert.Equal("2.5 mm", back[2, 1].Text);
            Assert.Equal("4", (string)CellOf(path, "B3").Attribute("s"));
            Assert.Equal("2", (string)CellOf(path, "D2").Attribute("s"));
        }

        [Fact]
        public void ACellWithAFormulaEdited_IsNotWrittenOver()
        {
            (CadDocument document, DxfTable table, string path) = Linked();
            string before = Written(path, "C3");
            CadTableEditor.SetText(document, table.Handle, 2, 2, "99");

            CadDataLinks.Write(document, new[] { CadDataLinks.Find(document, "Parts") });

            Assert.Equal(before, Written(path, "C3"));
        }

        [Fact]
        public void WordsThatDoNotReadAsTheNumberOfANumberCell_AreWrittenAsWords()
        {
            (CadDocument document, DxfTable table, string path) = Linked();
            CadTableEditor.SetText(document, table.Handle, 1, 1, "about twelve");

            CadDataLinks.Write(document, new[] { CadDataLinks.Find(document, "Parts") });

            Assert.Equal("about twelve", CadWorkbook.Open(path).ReadSheet("Parts")[1, 1].Text);
            Assert.Equal(CadSheetCellKind.Text, CadWorkbook.Open(path).ReadSheet("Parts")[1, 1].Kind);
        }

        [Fact]
        public void AValueEqualToWhatTheCellHolds_IsNotWritten()
        {
            string path = DataLinkSpreadsheetTests.Workbook(_scratch.Make("gh-dl-wb-"));
            var values = new CadSheet("x");
            values.Set(0, 0, CadSheetCell.OfText("Bolt M8"));
            values.Set(0, 1, CadSheetCell.OfNumber(12));
            values.Set(0, 2, CadSheetCell.OfNumber(0.25));
            string before = Written(path, "C2");

            Assert.Equal(0, CadWorkbook.WriteBack(path, "Parts", 1, 0, values));

            Assert.Equal(before, Written(path, "C2"));
        }

        private const string Main2 = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        /// <summary>A workbook of one sheet S with one row of cells, the number formats and styles (cellXfs) given.</summary>
        private string Book(string numFmts, string xfs, string cells, bool date1904 = false)
        {
            string path = Path.Combine(_scratch.Make("gh-dl-wb-"), "book.xlsx");

            using (var file = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                void Put(string name, string xml)
                {
                    using (
                        var writer = new StreamWriter(zip.CreateEntry(name).Open(), new System.Text.UTF8Encoding(false))
                    )
                    {
                        writer.Write(xml);
                    }
                }

                Put(
                    "[Content_Types].xml",
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"
                );
                Put(
                    "xl/workbook.xml",
                    "<workbook xmlns=\""
                        + Main2
                        + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
                        + (date1904 ? "<workbookPr date1904=\"1\"/>" : string.Empty)
                        + "<sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"
                );
                Put(
                    "xl/_rels/workbook.xml.rels",
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/></Relationships>"
                );
                Put(
                    "xl/styles.xml",
                    "<styleSheet xmlns=\""
                        + Main2
                        + "\"><numFmts>"
                        + numFmts
                        + "</numFmts><cellXfs>"
                        + xfs
                        + "</cellXfs></styleSheet>"
                );
                Put(
                    "xl/worksheets/sheet1.xml",
                    "<worksheet xmlns=\""
                        + Main2
                        + "\"><sheetData><row r=\"1\">"
                        + cells
                        + "</row></sheetData></worksheet>"
                );
            }

            return path;
        }

        /// <summary>Writes the words of one row as a table hands them over (a number where they read as a plain one), and reads the sheet back.</summary>
        private static CadSheet WriteWords(string path, params string[] words)
        {
            var values = new CadSheet("v");

            for (int i = 0; i < words.Length; i++)
            {
                values.Set(
                    0,
                    i,
                    double.TryParse(
                        words[i],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double n
                    )
                        ? new CadSheetCell(CadSheetCellKind.Number, words[i], n)
                        : CadSheetCell.OfText(words[i])
                );
            }

            CadWorkbook.WriteBack(path, "S", 0, 0, values);
            return CadWorkbook.Open(path).ReadSheet("S");
        }

        private const string DateFormat = "<numFmt numFmtId=\"164\" formatCode=\"{0}\"/>";
        private const string TwoStyles = "<xf numFmtId=\"0\"/><xf numFmtId=\"164\"/>";

        [Theory]
        [InlineData("dd/mm/yyyy", "05/01/2024", 45296.0)]
        [InlineData("dd/mm/yyyy", "16/01/2024", 45307.0)]
        [InlineData("mm/dd/yyyy", "01/05/2024", 45296.0)]
        [InlineData("d-mmm", "5-Jan", 45296.0)]
        [InlineData("d-mmm-yy", "5-Jan-24", 45296.0)]
        [InlineData("h:mm", "12:45", 0.53125)]
        public void ADateOrATimeEdited_IsReadAsTheCellsFormatShowsIt_DayFirstOrMonthFirst(
            string format,
            string typed,
            double expected
        )
        {
            string path = Book(string.Format(DateFormat, format), TwoStyles, "<c r=\"A1\" s=\"1\"><v>45295</v></c>");

            CadSheetCell cell = WriteWords(path, typed)[0, 0];

            Assert.Equal(CadSheetCellKind.Date, cell.Kind);
            Assert.Equal(expected, cell.Number, 9);
            Assert.Equal(typed, cell.Text);
            Assert.Equal("1", (string)CellOf(path, "A1").Attribute("s"));
        }

        [Fact]
        public void ADateThatTheCellsFormatWouldNotShowAsTyped_IsWrittenAsWords()
        {
            string path = Book(
                string.Format(DateFormat, "dd/mm/yyyy"),
                TwoStyles,
                "<c r=\"A1\" s=\"1\"><v>45295</v></c>"
            );

            CadSheetCell cell = WriteWords(path, "31/02/2024")[0, 0];

            Assert.Equal(CadSheetCellKind.Text, cell.Kind);
            Assert.Equal("31/02/2024", cell.Text);
        }

        [Fact]
        public void ADateEditedInAWorkbookThatCountsFrom1904_IsStoredFrom1904()
        {
            // 43833 from 1904 is the 4th of January 2024.
            string path = Book(
                string.Format(DateFormat, "dd/mm/yyyy"),
                TwoStyles,
                "<c r=\"A1\" s=\"1\"><v>43833</v></c>",
                date1904: true
            );
            Assert.Equal("04/01/2024", CadWorkbook.Open(path).ReadSheet("S")[0, 0].Text);

            CadSheetCell cell = WriteWords(path, "05/01/2024")[0, 0];

            Assert.Equal(CadSheetCellKind.Date, cell.Kind);
            Assert.Equal("05/01/2024", cell.Text);
            Assert.Equal(
                43834.0,
                double.Parse(
                    (string)CellOf(path, "A1").Element(Main + "v"),
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                9
            );
        }

        [Fact]
        public void ATimeEditedInAWorkbookThatCountsFrom1904_IsStoredAsAPartOfADay()
        {
            string path = Book(
                string.Format(DateFormat, "h:mm"),
                TwoStyles,
                "<c r=\"A1\" s=\"1\"><v>0.5</v></c>",
                date1904: true
            );
            Assert.Equal("12:00", CadWorkbook.Open(path).ReadSheet("S")[0, 0].Text);

            CadSheetCell cell = WriteWords(path, "12:45")[0, 0];

            XElement written = CellOf(path, "A1");
            Assert.Null(written.Attribute("t"));
            Assert.Equal(
                0.53125,
                double.Parse((string)written.Element(Main + "v"), System.Globalization.CultureInfo.InvariantCulture),
                9
            );
            Assert.Equal(CadSheetCellKind.Date, cell.Kind);
            Assert.Equal("12:45", cell.Text);
        }

        [Fact]
        public void MinutesAndSecondsEdited_AreStoredAsAPartOfADay()
        {
            string path = Book(
                string.Format(DateFormat, "mm:ss"),
                TwoStyles,
                "<c r=\"A1\" s=\"1\"><v>0.00069444444444444447</v></c>"
            );
            Assert.Equal("01:00", CadWorkbook.Open(path).ReadSheet("S")[0, 0].Text);

            CadSheetCell cell = WriteWords(path, "02:30")[0, 0];

            XElement written = CellOf(path, "A1");
            Assert.Null(written.Attribute("t"));
            Assert.Equal(
                150.0 / 86400.0,
                double.Parse((string)written.Element(Main + "v"), System.Globalization.CultureInfo.InvariantCulture),
                9
            );
            Assert.Equal("02:30", cell.Text);
        }

        [Fact]
        public void ANumberTypedOverAWordsCell_IsStoredAsANumber_UnlessTheCellsFormatIsText()
        {
            string path = Book(
                string.Empty,
                "<xf numFmtId=\"0\"/><xf numFmtId=\"49\"/>",
                "<c r=\"A1\" t=\"inlineStr\"><is><t>TBD</t></is></c><c r=\"B1\" s=\"1\" t=\"inlineStr\"><is><t>TBD</t></is></c><c r=\"C1\"><f>A1*2</f><v>0</v></c>"
            );

            CadSheet back = WriteWords(path, "250", "250");

            Assert.Equal(CadSheetCellKind.Number, back[0, 0].Kind);
            Assert.Equal(250.0, back[0, 0].Number);
            Assert.Null(CellOf(path, "A1").Attribute("t"));
            Assert.Equal("250", (string)CellOf(path, "A1").Element(Main + "v"));
            Assert.Equal(CadSheetCellKind.Text, back[0, 1].Kind);
            Assert.Equal("250", back[0, 1].Text);
            Assert.Equal("A1*2", (string)CellOf(path, "C1").Element(Main + "f"));
        }

        [Fact]
        public void CellsNobodyEdited_ThatTheirFormatRoundsInTheDisplay_AreNotWritten()
        {
            // 12.345 shown as 12.35 in the format 0.00, and 1/3 shown as General shows it.
            string path = Book(
                "<numFmt numFmtId=\"164\" formatCode=\"0.00\"/>",
                TwoStyles,
                "<c r=\"A1\" s=\"1\"><v>12.345</v></c><c r=\"B1\"><v>0.33333333333333331</v></c>"
            );
            CadSheet shown = CadWorkbook.Open(path).ReadSheet("S");
            string before = Written(path, "A1") + Written(path, "B1");

            var values = new CadSheet("v");
            values.Set(
                0,
                0,
                new CadSheetCell(
                    CadSheetCellKind.Number,
                    shown[0, 0].Text,
                    double.Parse(shown[0, 0].Text, System.Globalization.CultureInfo.InvariantCulture)
                )
            );
            values.Set(
                0,
                1,
                new CadSheetCell(
                    CadSheetCellKind.Number,
                    shown[0, 1].Text,
                    double.Parse(shown[0, 1].Text, System.Globalization.CultureInfo.InvariantCulture)
                )
            );

            Assert.Equal("12.35", shown[0, 0].Text);
            Assert.Equal(0, CadWorkbook.WriteBack(path, "S", 0, 0, values));
            Assert.Equal(before, Written(path, "A1") + Written(path, "B1"));
        }
    }
}
