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

        private static CadSheet OneCell()
        {
            var values = new CadSheet("x");
            values.Set(0, 0, CadSheetCell.OfText("Washer"));
            return values;
        }

        private string[] Files() => Directory.GetFiles(_folder).Select(Path.GetFileName).OrderBy(n => n).ToArray();

        [Fact]
        public void AWriteBackWhileAnotherProgramHoldsTheWorkbookWithoutLettingItBeReplaced_StillWritesIt()
        {
            string path = DataLinkSpreadsheetTests.Workbook(_folder);

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                Assert.Equal(1, CadWorkbook.WriteBack(path, "Parts", 1, 1, OneCell()));
            }

            Assert.Equal("Washer", CadWorkbook.Open(path).ReadSheet("Parts")[1, 1].Text);
            Assert.Equal(new[] { "parts.xlsx" }, Files());
        }

        [Fact]
        public void AWriteBackToAWorkbookThatIsASymbolicLink_WritesWhereItLeads_AndTheLinkStays()
        {
            string real = Path.Combine(_folder, "real");
            Directory.CreateDirectory(real);
            string target = DataLinkSpreadsheetTests.Workbook(real);
            string link = Path.Combine(_folder, "link.xlsx");

            if (!SettingsFileSafetyTests.MakeFileLink(link, target))
            {
                // No Developer Mode or privilege to make a link on this machine: nothing to check here.
                return;
            }

            Assert.Equal(1, CadWorkbook.WriteBack(link, "Parts", 1, 1, OneCell()));

            Assert.Equal("Washer", CadWorkbook.Open(target).ReadSheet("Parts")[1, 1].Text);
            Assert.NotEqual(0, (int)(File.GetAttributes(link) & FileAttributes.ReparsePoint));
            Assert.Equal(new[] { "parts.xlsx" }, Directory.GetFiles(real).Select(Path.GetFileName).ToArray());
            Assert.Equal(new[] { "link.xlsx" }, Files());
        }

        [Fact]
        public void AWriteBackToAReadOnlyWorkbook_IsRefused_LeavingItAsItWas_AndNoTemporaryFile()
        {
            string path = DataLinkSpreadsheetTests.Workbook(_folder);
            byte[] before = File.ReadAllBytes(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                Assert.Throws<UnauthorizedAccessException>(() => CadWorkbook.WriteBack(path, "Parts", 1, 1, OneCell()));
                Assert.Equal(before, File.ReadAllBytes(path));
                Assert.Equal(new[] { "parts.xlsx" }, Files());
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }
    }
}
