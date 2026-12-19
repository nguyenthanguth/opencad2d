using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The cache of the PDFs the underlays show keeps a drawing's eight PDFs, which a cache of six read again one after another
    /// at every regeneration (48 to 50 ms against 20 to 28 ms), lets go of the least recently used where it holds too many, and
    /// keeps of one file the version last read alone.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PdfCacheKeptTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "pdfcache-" + Guid.NewGuid().ToString("N")
        );

        public PdfCacheKeptTests()
        {
            Directory.CreateDirectory(_folder);
            CadPdfCache.Clear();
        }

        public void Dispose()
        {
            CadPdfCache.Clear();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        /// <summary>The files of a minimal PDF of one page, each of its own name.</summary>
        private string[] Files(int count)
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
            return Enumerable
                .Range(0, count)
                .Select(i =>
                {
                    string path = Path.Combine(_folder, "underlay" + i + ".pdf");
                    File.WriteAllBytes(path, Encoding.ASCII.GetBytes(pdf));
                    return path;
                })
                .ToArray();
        }

        [Fact]
        public void EightPdfsRegeneratedInTurn_AreReadOnce_AndNotAgainAtEachRegeneration()
        {
            string[] files = Files(8);
            PdfDocument[] first = files.Select(f => CadPdfCache.Get(f, out _)).ToArray();

            for (int regeneration = 0; regeneration < 3; regeneration++)
            {
                for (int i = 0; i < files.Length; i++)
                {
                    Assert.Same(first[i], CadPdfCache.Get(files[i], out _));
                }
            }
        }

        [Fact]
        public void AFileWrittenAgain_IsReadAgain_AndItsOldVersionIsNotKept()
        {
            string path = Files(1)[0];
            DateTime written = File.GetLastWriteTimeUtc(path);
            PdfDocument first = CadPdfCache.Get(path, out _);
            Assert.Same(first, CadPdfCache.Get(path, out _));

            // Re-exported: the same name at another time.
            File.SetLastWriteTimeUtc(path, written.AddMinutes(5));
            PdfDocument second = CadPdfCache.Get(path, out _);
            Assert.NotSame(first, second);
            Assert.Same(second, CadPdfCache.Get(path, out _));

            // Put back to the time of the first version, it is read again, for the version of that time was let go.
            File.SetLastWriteTimeUtc(path, written);
            Assert.NotSame(first, CadPdfCache.Get(path, out _));
        }

        [Fact]
        public void FortyPdfsRead_LeaveTheLeastRecentlyUsedOutAndKeepTheLastThirtyTwo()
        {
            string[] files = Files(40);
            PdfDocument[] read = files.Select(f => CadPdfCache.Get(f, out _)).ToArray();

            // The eight read first are read again, the others are as they were: those read now must not push each other out
            // before they are asked, so they are asked newest first.
            for (int i = files.Length - 1; i >= 8; i--)
            {
                Assert.Same(read[i], CadPdfCache.Get(files[i], out _));
            }

            for (int i = 0; i < 8; i++)
            {
                Assert.NotSame(read[i], CadPdfCache.Get(files[i], out _));
            }
        }
    }
}
