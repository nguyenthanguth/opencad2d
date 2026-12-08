using System;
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
    /// Regression tests for audit35 MEDIUM Core findings (#8, #12, #13, #14, #15).
    /// </summary>
    public sealed class Audit35MediumCoreIoTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "oc2d-a35med-" + Guid.NewGuid().ToString("N"));

        public Audit35MediumCoreIoTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                foreach (string file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                    }
                    catch { }
                }

                Directory.Delete(_root, true);
            }
            catch { }
        }

        /// <summary>Builds a minimal valid single-page PDF in memory.</summary>
        private static byte[] MinimalPdfBytes()
        {
            const string pdf =
                "%PDF-1.4\n"
                + "1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n"
                + "2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj\n"
                + "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >> endobj\n"
                + "xref\n0 4\n"
                + "0000000000 65535 f \n"
                + "0000000009 00000 n \n"
                + "0000000058 00000 n \n"
                + "0000000115 00000 n \n"
                + "trailer << /Size 4 /Root 1 0 R >>\n"
                + "startxref\n183\n%%EOF\n";
            return Encoding.ASCII.GetBytes(pdf);
        }

        /// <summary>Builds a minimal valid 2x2 1-bit monochrome (bitonal) BMP in memory.</summary>
        private static byte[] MinimalBitonalBmpBytes()
        {
            // 14-byte BITMAPFILEHEADER + 40-byte BITMAPINFOHEADER + 8-byte 2-color palette + 8-byte pixel data (2 rows x 4 bytes)
            byte[] bmp = new byte[70];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
            BitConverter.GetBytes(62).CopyTo(bmp, 10); // pixel data offset
            BitConverter.GetBytes(40).CopyTo(bmp, 14); // DIB header size
            BitConverter.GetBytes(2).CopyTo(bmp, 18); // width
            BitConverter.GetBytes(2).CopyTo(bmp, 22); // height
            BitConverter.GetBytes((short)1).CopyTo(bmp, 26); // planes
            BitConverter.GetBytes((short)1).CopyTo(bmp, 28); // bits per pixel = 1 (bitonal)
            BitConverter.GetBytes(8).CopyTo(bmp, 34); // image size
            // Palette: black (0,0,0,0) and white (255,255,255,0)
            bmp[58] = 255;
            bmp[59] = 255;
            bmp[60] = 255;
            return bmp;
        }

        // Row #8
        [Fact]
        public void Row08_Saving_over_locked_target_preserves_bak_held_with_FileShare_ReadWrite_and_Delete()
        {
            string folder = Path.Combine(_root, "row08");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "CURRENT_VERSION");
            File.WriteAllText(bak, "PRECIOUS_OLDER_BACKUP");

            using (new FileStream(bak, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Throws<IOException>(() =>
                    CadDrawingFile.WriteAtomically(path, temp => File.WriteAllText(temp, "NEW_VERSION"), true)
                );
            }

            Assert.Equal("CURRENT_VERSION", File.ReadAllText(path));
            Assert.True(File.Exists(bak), "The existing .bak file must not be deleted when the target is locked.");
            Assert.Equal("PRECIOUS_OLDER_BACKUP", File.ReadAllText(bak));
        }

        // Row #12
        [Fact]
        public void Row12_CadPdfCache_does_not_cache_transient_lock_error_and_OpenFile_allows_write_share()
        {
            string folder = Path.Combine(_root, "row12");
            Directory.CreateDirectory(folder);
            string pdfPath = Path.Combine(folder, "underlay-" + Guid.NewGuid().ToString("N") + ".pdf");
            File.WriteAllBytes(pdfPath, MinimalPdfBytes());

            // 1. OpenFile must succeed while another process holds the file open with write access and ReadWrite share.
            using (new FileStream(pdfPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                PdfDocument shared = PdfDocument.OpenFile(pdfPath);
                Assert.NotNull(shared);
                Assert.Single(shared.Pages);
            }

            // 2. Exclusive lock causes transient error; once released (same mtime), CadPdfCache must retry and succeed.
            using (new FileStream(pdfPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                PdfDocument locked = CadPdfCache.Get(pdfPath, out string lockError);
                Assert.Null(locked);
                Assert.False(string.IsNullOrEmpty(lockError));
            }

            PdfDocument recovered = CadPdfCache.Get(pdfPath, out string afterError);
            Assert.Null(afterError);
            Assert.NotNull(recovered);
            Assert.Single(recovered.Pages);
        }

        // Row #13
        [Fact]
        public void Row13_CadXrefManager_retries_transiently_locked_xref_after_lock_is_released()
        {
            string folder = Path.Combine(_root, "row13");
            Directory.CreateDirectory(folder);
            string xrefPath = Path.Combine(folder, "site.dxf");
            DxfDatabase site = CadTemplate.CreateMetric();
            site.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDrawingFile.Save(site, xrefPath);

            CadDocument host = CadDocument.From(CadTemplate.CreateMetric());

            using (CadXrefManager manager = host.Xrefs)
            {
                using (new FileStream(xrefPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    CadXrefContent locked = manager.Read(xrefPath);
                    Assert.Null(locked.Database);
                }

                // Lock released without modifying file timestamp or length: Read must retry and succeed.
                CadXrefContent reloaded = manager.Read(xrefPath);
                Assert.NotNull(reloaded.Database);
                Assert.Single(reloaded.Database.ModelSpace.OfType<DxfLine>());
            }
        }

        // Row #14
        [Fact]
        public void Row14_CadImageFile_IsBitonal_does_not_cache_false_when_locked()
        {
            string folder = Path.Combine(_root, "row14");
            Directory.CreateDirectory(folder);
            string bmpPath = Path.Combine(folder, "scan-" + Guid.NewGuid().ToString("N") + ".bmp");
            File.WriteAllBytes(bmpPath, MinimalBitonalBmpBytes());

            using (new FileStream(bmpPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.False(CadImageFile.IsBitonal(bmpPath));
            }

            // Lock released without changing mtime: IsBitonal must re-read and return true.
            Assert.True(CadImageFile.IsBitonal(bmpPath));
        }

        // Row #15
        [Fact]
        public void Row15_TableExport_and_MassProp_write_atomically_over_reader_with_FileShare_Read_and_Delete()
        {
            string folder = Path.Combine(_root, "row15");
            Directory.CreateDirectory(folder);

            // TABLEEXPORT
            DxfDatabase db = CadTemplate.CreateMetric();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10.0, 20.0);
            table.SetTextString(0, 0, "A1");
            table.SetTextString(1, 1, "B2");
            db.ModelSpace.AppendEntity(table);
            CadDocument doc = CadDocument.From(db);
            CadCommandSession session = Session(doc);
            Run(session, "FILEDIA", "0");

            string csvPath = Path.Combine(folder, "table.csv");
            File.WriteAllText(csvPath, "OLD_CSV");

            // File.WriteAllText fails when a reader holds FileShare.Read | FileShare.Delete; atomic replace succeeds.
            using (new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                Run(session, "TABLEEXPORT", new[] { table.Handle }, csvPath);
            }

            Assert.DoesNotContain("Can't  open file.", session.History);
            Assert.Contains("A1", File.ReadAllText(csvPath));

            // MASSPROP
            CadDocument regionDoc = CadDocument.From(CadTemplate.CreateMetric());
            CadCommandSession regionSession = Session(regionDoc);
            Run(regionSession, "FILEDIA", "0");
            Run(regionSession, "RECTANG", P(0, 0), P(10, 10));
            Run(regionSession, "REGION", "ALL", Enter);

            string mprPath = Path.Combine(folder, "props.mpr");
            File.WriteAllText(mprPath, "OLD_MPR");

            using (new FileStream(mprPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                Run(regionSession, "MASSPROP", "ALL", Enter, "Yes", mprPath);
            }

            Assert.DoesNotContain(regionSession.History, line =>
                line.StartsWith("Cannot write the file ", StringComparison.Ordinal)
            );
            Assert.Contains("Area:", File.ReadAllText(mprPath));
        }
    }
}
