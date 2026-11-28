using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A workbook of another hand or a failed write-back: cell references beyond Excel's sheet are passed over, and a
    /// write-back that fails leaves the workbook as it was, with its sheet.
    /// </summary>
    public sealed class DataLinkWorkbookSafetyTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-dl-safety-" + Guid.NewGuid().ToString("N")
        );

        public DataLinkWorkbookSafetyTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        [Fact]
        public void CellsBeyondExcelsSheet_ArePassedOver_NotAskedForBillionsOfRows()
        {
            string path = Path.Combine(_folder, "crafted.xlsx");
            var sheet = new CadSheet("s");
            sheet.Set(1, 1, CadSheetCell.OfNumber(7));
            CadWorkbook.Write(path, "Sheet1", sheet);

            using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                ZipArchiveEntry entry = zip.GetEntry("xl/worksheets/sheet1.xml");
                string xml;

                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                {
                    xml = reader.ReadToEnd();
                }

                string crafted = xml.Replace(
                    "<sheetData>",
                    "<sheetData><row r=\"1\"><c r=\"A2000000000\"><v>1</v></c><c r=\"A1048577\"><v>1</v></c>"
                        + "<c r=\"XFE1\"><v>1</v></c><c r=\"ZZZZZZZ1\"><v>1</v></c><c r=\"\u0102\u0103\u01041\"><v>1</v></c></row>"
                );
                Assert.NotEqual(xml, crafted);
                entry.Delete();
                using (
                    var writer = new StreamWriter(
                        zip.CreateEntry("xl/worksheets/sheet1.xml").Open(),
                        new UTF8Encoding(false)
                    )
                )
                {
                    writer.Write(crafted);
                }
            }

            CadSheet back = CadWorkbook.Open(path).ReadSheet("Sheet1");

            Assert.Equal((2, 2), (back.RowCount, back.ColumnCount));
            Assert.Equal(7.0, back[1, 1].Number);
        }

        [Fact]
        public void AWriteBackThatFails_LeavesTheWorkbookAsItWas_WithItsSheet()
        {
            string path = DataLinkSpreadsheetTests.Workbook(_folder);
            byte[] before = File.ReadAllBytes(path);
            var values = new CadSheet("x");
            values.Set(0, 0, CadSheetCell.OfText("fine"));

            // A control character no XML part can hold: the part cannot be written, after the old one was taken out.
            values.Set(0, 1, CadSheetCell.OfText("a\u0001b"));

            Exception failure = Record.Exception(() => CadWorkbook.WriteBack(path, "Parts", 1, 1, values));

            Assert.NotNull(failure);
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal("Bolt M8", CadWorkbook.Open(path).ReadSheet("Parts")[1, 0].Text);
            Assert.Equal(new[] { "parts.xlsx" }, Directory.GetFiles(_folder).Select(Path.GetFileName).ToArray());
        }
    }
}
