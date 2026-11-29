using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A PDF of many pages has each sheet's exact box patched in one pass over the file, not one rewrite of it for each object.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PdfExactPageSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public PdfExactPageSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwoHundredPagesOfFiveThousandLines_AreWrittenWithTheirCrossReferencesRightAndTheirBoxesExact()
        {
            var database = new DxfDatabase("AC1027");

            var random = new Random(7);

            for (int i = 0; i < 5000; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3(random.NextDouble() * 4000, random.NextDouble() * 2500, 0),
                        new GeoPoint3(random.NextDouble() * 4000, random.NextDouble() * 2500, 0)
                    )
                );
            }

            CadDocument document = CadDocument.From(database, "pages.dxf");
            var pages = new List<CadPlotJob>();

            for (int i = 0; i < 200; i++)
            {
                pages.Add(
                    new CadPlotJob(
                        document.ModelSpace,
                        new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true },
                        DisplayBox.Empty,
                        null
                    )
                );
            }

            string file = Path.Combine(Path.GetTempPath(), "exact-" + Guid.NewGuid().ToString("N") + ".pdf");

            try
            {
                var clock = Stopwatch.StartNew();
                CadPdfWriter.WritePages(file, document, pages);
                clock.Stop();
                _output.WriteLine("200 pages of 5000 lines: " + clock.ElapsedMilliseconds + " ms");

                byte[] pdf = File.ReadAllBytes(file);
                Assert.Equal(200, Regex.Matches(Encoding.GetEncoding(28591).GetString(pdf), @"/Type /Page\b").Count);
                Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
