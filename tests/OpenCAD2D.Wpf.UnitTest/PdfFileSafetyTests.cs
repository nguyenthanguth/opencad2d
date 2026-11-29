using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A PDF the app writes is written in one piece, as the other files a user saves are: a temporary file beside it, then
    /// the file replaced, so that a fault inside the write (a full disk) never leaves a half-written file where the old PDF
    /// was.
    /// </summary>
    public class PdfFileSafetyTests
    {
        private const int OldLength = 6000;

        /// <summary>
        /// Holds the old file open for reading where it may be replaced, runs the write and says what the reader saw: a file
        /// written over in place shows the reader the new bytes; one replaced by a whole new file leaves it the old bytes.
        /// </summary>
        private static void AssertReplacedWhole(string path, Action write)
        {
            byte[] old = Enumerable.Repeat((byte)'o', OldLength).ToArray();
            File.WriteAllBytes(path, old);

            using (
                var reader = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                write();
                var seen = new byte[OldLength];
                int count = reader.Read(seen, 0, seen.Length);
                Array.Resize(ref seen, count);
                Assert.Equal(old, seen);
            }

            Assert.NotEqual(OldLength, new FileInfo(path).Length);
            Assert.Equal(
                new[] { Path.GetFileName(path) },
                Directory.GetFiles(Path.GetDirectoryName(path)).Select(Path.GetFileName).ToArray()
            );
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 5));
        }

        [Fact]
        public void APlotWrittenToAFile_ReplacesTheOldFileInOnePiece()
        {
            using (var folder = new TestFolder())
            {
                CadDocument document = PlotPdfTests.Plan();
                string path = Path.Combine(folder.FullPath, "plan.pdf");

                AssertReplacedWhole(path, () =>
                    CadPdfWriter.Write(
                        path,
                        document,
                        document.ModelSpace,
                        PlotPdfTests.AtOneToTwenty(),
                        DisplayBox.Empty
                    )
                );
            }
        }

        [Fact]
        public void PagesWrittenToAFile_ReplaceTheOldFileInOnePiece()
        {
            using (var folder = new TestFolder())
            {
                CadDocument document = PlotPdfTests.Plan();
                string path = Path.Combine(folder.FullPath, "pages.pdf");
                var jobs = new List<CadPlotJob>
                {
                    new CadPlotJob(document.ModelSpace, PlotPdfTests.AtOneToTwenty(), DisplayBox.Empty, null),
                    new CadPlotJob(document.ModelSpace, PlotPdfTests.AtOneToTwenty(), DisplayBox.Empty, null),
                };

                AssertReplacedWhole(path, () => CadPdfWriter.WritePages(path, document, jobs));
            }
        }
    }
}
