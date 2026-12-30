using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A PDF of several pages plotted with transparency (or with the plot's draw order not the screen's) makes the display list
    /// of model space once, not once for each page: four pages of a layout that shows 20 000 lines allocated 51 MB against 13 MB
    /// for one before, 17 MB now, and each page is as a PDF of that page alone has it.
    /// </summary>
    public class PdfPlotModelOncePerPdfTests
    {
        /// <summary>A metric drawing whose Layout1, a sheet of 420 by 297, has one viewport 200 by 150 over a model space of lines.</summary>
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
                double x = 1500 + i % 300 * 3.0;
                double y = 1000 + i / 300 * 3.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 2, y + 2, 0)));
            }

            CadDocument document = CadDocument.From(db, "sheet.dxf");
            space = document.Spaces.First(s => !s.IsModel);
            return document;
        }

        /// <summary>Plots the layout on a number of pages of one PDF, with plot transparency on, and gives the PDF.</summary>
        private static byte[] Publish(CadDocument document, CadSpace space, int pages, out long allocated)
        {
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.UseDevice(CadPlotSettings.PdfDevice);
            settings.Area = CadPlotArea.Window;
            settings.Window = new DisplayBox(0, 0, 420, 297);
            settings.FitToPaper = true;
            settings.PlotTransparency = true;
            var jobs = Enumerable
                .Range(0, pages)
                .Select(_ => new CadPlotJob(space, settings, DisplayBox.Empty, null))
                .ToList();
            string file = Path.Combine(Path.GetTempPath(), "plotmodel-" + Guid.NewGuid().ToString("N") + ".pdf");

            try
            {
                GC.Collect();
                long before = GC.GetAllocatedBytesForCurrentThread();
                CadPdfWriter.WritePages(file, document, jobs);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                return File.ReadAllBytes(file);
            }
            finally
            {
                File.Delete(file);
            }
        }

        /// <summary>The streams of a PDF as they read once the zlib of each is undone, in the order they stand in the file.</summary>
        private static List<byte[]> Streams(byte[] pdf)
        {
            Encoding latin = Encoding.GetEncoding(28591);
            string text = latin.GetString(pdf);
            var streams = new List<byte[]>();
            int at = 0;

            while ((at = text.IndexOf("stream", at, StringComparison.Ordinal)) >= 0)
            {
                if (at >= 3 && string.CompareOrdinal(text, at - 3, "end", 0, 3) == 0)
                {
                    at += 6;
                    continue;
                }

                int start = at + 6;

                if (text[start] == '\r')
                {
                    start++;
                }

                start++;
                int end = text.IndexOf("endstream", start, StringComparison.Ordinal);

                if (end < 0)
                {
                    break;
                }

                byte[] raw = pdf.Skip(start).Take(end - start).ToArray();

                if (raw.Length > 2 && raw[0] == 0x78)
                {
                    try
                    {
                        using (var input = new MemoryStream(raw, 2, raw.Length - 2))
                        using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
                        using (var output = new MemoryStream())
                        {
                            inflate.CopyTo(output);
                            raw = output.ToArray();
                        }
                    }
                    catch (InvalidDataException)
                    {
                        // A stream that is not zlib is kept as it is.
                    }
                }

                streams.Add(raw);
                at = end + 9;
            }

            return streams;
        }

        [Fact]
        public void EachPageOfAPdfOfFourPages_IsAsAPdfOfThatPageAloneHasIt()
        {
            CadDocument document = Drawing(3000, out CadSpace space);

            byte[] alone = Publish(document, space, 1, out _);
            byte[] four = Publish(document, space, 4, out _);

            // The page itself is the longest stream of the PDF of one page: the four pages of the other have it, byte for byte.
            byte[] page = Streams(alone).OrderByDescending(s => s.Length).First();
            Assert.True(page.Length > 10_000, page.Length + " bytes");
            Assert.Equal(4, Streams(four).Count(s => s.SequenceEqual(page)));
        }

        [Fact]
        public void AFourPagePdfWithPlotTransparency_AllocatesFarLessThanFourPdfsOfOnePage()
        {
            CadDocument document = Drawing(20_000, out CadSpace space);
            Publish(document, space, 1, out _);

            Publish(document, space, 1, out long one);
            Publish(document, space, 4, out long four);

            // Each page after the first draws the viewport again, and nothing else: the list of model space is made once. One
            // page allocates 3.9 MB, each further one 1.4; four lists of model space would make it 15.5.
            Assert.True(
                four < 3 * one,
                "four pages allocate " + four + " bytes, one page " + one + ": model space is made again for each page"
            );
        }
    }
}
