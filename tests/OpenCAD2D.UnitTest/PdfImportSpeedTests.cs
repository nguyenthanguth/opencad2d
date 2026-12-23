using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>PDFIMPORT of large pages: it ends in a few seconds and keeps a bounded memory.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class PdfImportSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public PdfImportSpeedTests(ITestOutputHelper output) => _output = output;

        private void Time(string what, string content, int expected)
        {
            string folder = Path.Combine(Path.GetTempPath(), "oc2d-pis-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var file = new PdfTestFile();
                file.Page(content, string.Empty, out int root, "[0 0 2000 2000]");
                string path = Path.Combine(folder, "large.pdf");
                File.WriteAllBytes(path, file.Build(root));
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "host.dxf");
                CadCommandSession session = Session(document);
                long before = GC.GetTotalMemory(true);
                var watch = Stopwatch.StartNew();
                Run(session, "-PDFIMPORT", Enter, path, "1", "0,0", "1", "0");
                watch.Stop();
                long held = GC.GetTotalMemory(true) - before;
                _output.WriteLine(
                    what
                        + ": "
                        + watch.Elapsed.TotalSeconds.ToString("0.00")
                        + " s, "
                        + (held >> 20)
                        + " MB held, working set peak "
                        + (Process.GetCurrentProcess().PeakWorkingSet64 >> 20)
                        + " MB"
                );
                Assert.Equal(expected, All<DxfEntity>(document.ModelSpace).Count);
                Assert.True(watch.Elapsed.TotalSeconds < 30.0, what + " took " + watch.Elapsed.TotalSeconds + " s");
                Assert.True(held < 1L << 30, what + " holds " + (held >> 20) + " MB");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void TwoHundredThousandLines()
        {
            var content = new StringBuilder(8_000_000);

            for (int i = 0; i < 200_000; i++)
            {
                content.Append(
                    FormattableString.Invariant(
                        $"{i % 400 * 5} {i / 400 * 4} m {i % 400 * 5 + 3} {i / 400 * 4 + 2} l S\n"
                    )
                );
            }

            Time("200 000 lines apart", content.ToString(), 200_000);
        }

        [Fact]
        public void TwoHundredThousandLinesJoinedEndToEnd()
        {
            var content = new StringBuilder(8_000_000);

            for (int i = 0; i < 200_000; i++)
            {
                content.Append(
                    FormattableString.Invariant($"{i % 1000} {i / 1000 * 5} m {i % 1000 + 1} {i / 1000 * 5} l S\n")
                );
            }

            Time("200 000 lines joined", content.ToString(), 200);
        }

        [Fact]
        public void TwoHundredThousandEqualLines()
        {
            var content = new StringBuilder(8_000_000);

            for (int i = 0; i < 200_000; i++)
            {
                content.Append("10 10 m 500 400 l S\n");
            }

            Time("200 000 equal lines", content.ToString(), 1);
        }

        [Fact]
        public void TwentyThousandFills()
        {
            var content = new StringBuilder(2_000_000);

            for (int i = 0; i < 20_000; i++)
            {
                content.Append(
                    FormattableString.Invariant(
                        $"0 g {i % 200 * 10} {i / 200 * 10} 5 5 re f 1 g {i % 200 * 10 + 1} {i / 200 * 10 + 1} 2 2 re f\n"
                    )
                );
            }

            Time("40 000 fills, half white", content.ToString(), 40_000);
        }
    }
}
