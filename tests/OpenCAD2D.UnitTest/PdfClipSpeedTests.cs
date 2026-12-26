using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>PDFIMPORT looks through clip paths of many corners for sides that cross in about their number, not its square.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class PdfClipSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public PdfClipSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void AHundredClipPathsOfTwoThousandCorners()
        {
            var content = new StringBuilder();

            for (int c = 0; c < 100; c++)
            {
                content.Append("q ");

                for (int i = 0; i < 2000; i++)
                {
                    double a = 2.0 * Math.PI * i / 2000;
                    content.Append(
                        FormattableString.Invariant(
                            $"{1000 + (500 * Math.Cos(a)):F3} {1000 + (500 * Math.Sin(a)):F3} {(i == 0 ? "m" : "l")} "
                        )
                    );
                }

                content.Append("h W n 990 1000 m 1010 1000 l S Q\n");
            }

            string folder = Path.Combine(Path.GetTempPath(), "oc2d-clip-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var file = new PdfTestFile();
                file.Page(content.ToString(), string.Empty, out int root, "[0 0 2000 2000]");
                string path = Path.Combine(folder, "clips.pdf");
                File.WriteAllBytes(path, file.Build(root));
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "host.dxf");
                CadCommandSession session = Session(document);
                var watch = Stopwatch.StartNew();
                Run(session, "-PDFIMPORT", Enter, path, "1", "0,0", "1", "0");
                watch.Stop();
                _output.WriteLine(watch.Elapsed.TotalSeconds.ToString("0.00") + " s");
                // The hundred lines are one and the same, which the import keeps once.
                Assert.Single(All<DxfEntity>(document.ModelSpace));
                Assert.True(watch.Elapsed.TotalSeconds < 2.0, "took " + watch.Elapsed.TotalSeconds + " s");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
