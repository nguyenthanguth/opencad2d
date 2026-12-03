using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The hyperlinks of a PDF of several pages of one drawing: each page has its links as a PDF of that page alone has, and
    /// the address of an object is read from the drawing once for the whole PDF, not again on each page.
    /// </summary>
    public class PdfLinksOnManyPagesTests
    {
        /// <summary>
        /// A metric drawing whose Layout1, a sheet of 420 by 297, has one viewport 200 by 150 at 1:20 about model (2000, 1500),
        /// and a model space of lines in it, every hundredth with a hyperlink; the first, at (1800, 1200), has the address
        /// https://example.com/first.pdf.
        /// </summary>
        private static CadDocument Drawing(int lines, out CadSpace space)
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            DxfLayout layout = db.Layouts.First(l => l.LayoutName == "Layout1");
            layout.Initialize();
            var frame = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200,
                Height = 150,
                ViewHeight = 3000,
                ViewCenter = new GeoPoint2(2000, 1500),
            };
            layout.BlockTableRecord.AppendEntity(frame);
            frame.On = true;

            for (int i = 0; i < lines; i++)
            {
                double x = 1500 + i % 100 * 10.0;
                double y = 1000 + i / 100 * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y + 5, 0));
                db.ModelSpace.AppendEntity(line);

                if (i % 100 == 0)
                {
                    string address = i == 0 ? "https://example.com/first.pdf" : "https://example.com/" + i;
                    line.Hyperlinks.Add(new DxfHyperLink { Name = address });
                }
            }

            CadDocument document = CadDocument.From(db, "sheet.dxf");
            space = document.Spaces.First(s => !s.IsModel);
            return document;
        }

        /// <summary>Plots the layout on a number of pages of one PDF, with the hyperlinks on or off, and gives the PDF.</summary>
        private static string Publish(
            CadDocument document,
            CadSpace space,
            int pages,
            bool hyperlinks,
            out long allocated
        )
        {
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.UseDevice(CadPlotSettings.PdfDevice);
            settings.Area = CadPlotArea.Window;
            settings.Window = new DisplayBox(0, 0, 420, 297);
            settings.FitToPaper = true;
            settings.PdfHyperlinks = hyperlinks;
            var jobs = Enumerable
                .Range(0, pages)
                .Select(_ => new CadPlotJob(space, settings, DisplayBox.Empty, null))
                .ToList();
            string file = Path.Combine(Path.GetTempPath(), "links-" + Guid.NewGuid().ToString("N") + ".pdf");

            try
            {
                GC.Collect();
                long before = GC.GetAllocatedBytesForCurrentThread();
                CadPdfWriter.WritePages(file, document, jobs);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                return Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(file));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void EachPageOfAPdfOfThreePages_HasTheLinksAPdfOfThatPageAloneHas()
        {
            CadDocument document = Drawing(300, out CadSpace space);

            string alone = Publish(document, space, 1, true, out _);
            string three = Publish(document, space, 3, true, out _);

            // The links of a page: the rectangle and the address of each, as the PDF writes them.
            var pattern = new Regex(@"/Rect \[([^\]]*)\][^>]*?/URI \(([^)]*)\)");
            List<string> one = pattern.Matches(alone).Cast<Match>().Select(m => m.Value).ToList();
            List<string> all = pattern.Matches(three).Cast<Match>().Select(m => m.Value).ToList();

            Assert.Equal(3, one.Count);
            Assert.Equal(9, all.Count);
            Assert.Equal(one.Concat(one).Concat(one), all);
            Assert.Equal(3, all.Count(l => l.Contains("https://example.com/first.pdf")));
        }

        [Fact]
        public void TheAddressesOfAThreePagePdf_CostLittleMoreThanThoseOfAOnePagePdf()
        {
            CadDocument document = Drawing(10000, out CadSpace space);
            Publish(document, space, 1, true, out _);

            Publish(document, space, 1, false, out long aloneOff);
            Publish(document, space, 1, true, out long aloneOn);
            Publish(document, space, 3, false, out long threeOff);
            Publish(document, space, 3, true, out long threeOn);

            // What the links add: every object of the viewport is asked for its address once, on the first page, and the second
            // and third pages find them. Asked again on each page they would add three times as much.
            long once = aloneOn - aloneOff;
            long thrice = threeOn - threeOff;
            Assert.True(once > 0, once.ToString(CultureInfo.InvariantCulture));
            Assert.True(
                thrice < 2 * once,
                "three pages add "
                    + thrice
                    + " bytes to the writer, one page adds "
                    + once
                    + ": the addresses are read again"
            );
        }
    }
}
