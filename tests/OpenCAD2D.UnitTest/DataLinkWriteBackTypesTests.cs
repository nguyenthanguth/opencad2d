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
        public void AValueEqualToWhatTheCellHolds_IsNotWritten_AndATextCellStaysText()
        {
            string path = DataLinkSpreadsheetTests.Workbook(_scratch.Make("gh-dl-wb-"));
            var values = new CadSheet("x");
            values.Set(0, 0, CadSheetCell.OfText("Bolt M8"));
            values.Set(0, 1, CadSheetCell.OfNumber(12));
            values.Set(0, 2, CadSheetCell.OfNumber(0.25));
            string before = Written(path, "C2");
            Assert.Equal(0, CadWorkbook.WriteBack(path, "Parts", 1, 0, values));
            Assert.Equal(before, Written(path, "C2"));

            var number = new CadSheet("y");
            number.Set(0, 0, CadSheetCell.OfNumber(5));

            Assert.Equal(1, CadWorkbook.WriteBack(path, "Parts", 0, 2, number));

            CadSheetCell rate = CadWorkbook.Open(path).ReadSheet("Parts")[0, 2];
            Assert.Equal(CadSheetCellKind.Text, rate.Kind);
            Assert.Equal("5", rate.Text);
        }
    }
}
