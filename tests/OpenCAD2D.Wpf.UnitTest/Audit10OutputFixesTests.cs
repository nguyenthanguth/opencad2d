using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for the output, PDF, raster and rendering findings from audit10.
    /// </summary>
    public sealed class Audit10OutputFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        internal static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        internal static string FontFile(string name) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), name);

        internal static byte[] ZlibCompress(byte[] data)
        {
            using (var output = new MemoryStream())
            {
                output.WriteByte(0x78);
                output.WriteByte(0xDA);

                using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
                {
                    deflate.Write(data, 0, data.Length);
                }

                uint a = 1;
                uint b = 0;

                foreach (byte value in data)
                {
                    a = (a + value) % 65521;
                    b = (b + a) % 65521;
                }

                uint adler = (b << 16) | a;
                output.WriteByte((byte)(adler >> 24));
                output.WriteByte((byte)(adler >> 16));
                output.WriteByte((byte)(adler >> 8));
                output.WriteByte((byte)adler);
                return output.ToArray();
            }
        }

        private static byte[] ZlibDecompress(byte[] data)
        {
            using (var input = new MemoryStream(data, 2, data.Length - 2))
            using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                inflate.CopyTo(output);
                return output.ToArray();
            }
        }

        /// <summary>Builds a minimal classic-xref PDF from numbered object bodies.</summary>
        internal static byte[] BuildPdf(IReadOnlyList<(int Number, byte[] Body)> objects, int rootObj)
        {
            using (var output = new MemoryStream())
            {
                void WriteAscii(string s)
                {
                    byte[] bytes = Latin1.GetBytes(s);
                    output.Write(bytes, 0, bytes.Length);
                }

                WriteAscii("%PDF-1.4\n");
                var offsets = new Dictionary<int, int>();
                int maxObj = 0;

                foreach ((int number, byte[] body) in objects)
                {
                    offsets[number] = (int)output.Length;
                    maxObj = Math.Max(maxObj, number);
                    WriteAscii(number.ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
                    output.Write(body, 0, body.Length);
                    WriteAscii("\nendobj\n");
                }

                int xref = (int)output.Length;
                int size = maxObj + 1;
                WriteAscii("xref\n0 " + size.ToString(CultureInfo.InvariantCulture) + "\n");
                WriteAscii("0000000000 65535 f \n");

                for (int i = 1; i < size; i++)
                {
                    if (offsets.TryGetValue(i, out int off))
                    {
                        WriteAscii(off.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                    }
                    else
                    {
                        WriteAscii("0000000000 65535 f \n");
                    }
                }

                WriteAscii(
                    "trailer\n<< /Size "
                        + size.ToString(CultureInfo.InvariantCulture)
                        + " /Root "
                        + rootObj.ToString(CultureInfo.InvariantCulture)
                        + " 0 R >>\nstartxref\n"
                        + xref.ToString(CultureInfo.InvariantCulture)
                        + "\n%%EOF\n"
                );
                return output.ToArray();
            }
        }

        internal static byte[] StreamObject(string dictEntries, byte[] payload)
        {
            byte[] head = Latin1.GetBytes("<< " + dictEntries + " >>\nstream\n");
            byte[] tail = Latin1.GetBytes("\nendstream");
            var combined = new byte[head.Length + payload.Length + tail.Length];
            Buffer.BlockCopy(head, 0, combined, 0, head.Length);
            Buffer.BlockCopy(payload, 0, combined, head.Length, payload.Length);
            Buffer.BlockCopy(tail, 0, combined, head.Length + payload.Length, tail.Length);
            return combined;
        }

        /// <summary>Reads the numGlyphs field (maxp offset 4) from a subsetted TrueType font inside a PDF's FontFile2 object.</summary>
        internal static int ReadMaxpGlyphCount(byte[] pdf, int fontFileObj)
        {
            string text = Latin1.GetString(pdf);
            string marker = fontFileObj.ToString(CultureInfo.InvariantCulture) + " 0 obj";
            int at = text.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0);
            int end = text.IndexOf("endobj", at, StringComparison.Ordinal);
            string body = text.Substring(at, end - at);
            Match lenMatch = Regex.Match(body, @"/Length\s+(\d+)");
            Assert.True(lenMatch.Success);
            int len = int.Parse(lenMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            int streamAt = body.IndexOf("stream", StringComparison.Ordinal);
            int start = streamAt + "stream".Length;
            start += body[start] == '\r' ? 2 : 1;
            var raw = new byte[len];
            Buffer.BlockCopy(pdf, at + start, raw, 0, len);
            byte[] ttf = body.Contains("/FlateDecode") ? ZlibDecompress(raw) : raw;

            int numTables = (ttf[4] << 8) | ttf[5];

            for (int i = 0; i < numTables; i++)
            {
                int rec = 12 + 16 * i;
                string tag = Latin1.GetString(ttf, rec, 4);

                if (tag == "maxp")
                {
                    int off = (ttf[rec + 8] << 24) | (ttf[rec + 9] << 16) | (ttf[rec + 10] << 8) | ttf[rec + 11];
                    return (ttf[off + 4] << 8) | ttf[off + 5];
                }
            }

            throw new InvalidOperationException("No maxp table found.");
        }

        private static byte[] MakeSyntheticTrueTypePdf(
            string contentStream,
            string toUnicodeCmap,
            bool compressFontFile,
            string descriptorOverride = null,
            string extraFontResources = ""
        )
        {
            byte[] ttf = File.ReadAllBytes(FontFile("arial.ttf"));
            byte[] fontPayload = compressFontFile ? ZlibCompress(ttf) : ttf;
            string fontDict = compressFontFile
                ? "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode"
                : "/Length " + fontPayload.Length + " /Length1 " + ttf.Length;

            byte[] contentBytes = ZlibCompress(Latin1.GetBytes(contentStream));
            byte[] cmapBytes = toUnicodeCmap == null ? null : ZlibCompress(Latin1.GetBytes(toUnicodeCmap));

            var objects = new List<(int, byte[])>
            {
                (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                (
                    3,
                    Latin1.GetBytes(
                        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R "
                            + extraFontResources
                            + " >> >> /Contents 4 0 R >>"
                    )
                ),
                (4, StreamObject("/Length " + contentBytes.Length + " /Filter /FlateDecode", contentBytes)),
                (
                    5,
                    Latin1.GetBytes(
                        "<< /Type /Font /Subtype /Type0 /BaseFont /AAAAAA+ArialMT /Encoding /Identity-H /DescendantFonts [6 0 R]"
                            + (cmapBytes != null ? " /ToUnicode 9 0 R" : string.Empty)
                            + " >>"
                    )
                ),
                (
                    6,
                    Latin1.GetBytes(
                        "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /AAAAAA+ArialMT /CIDToGIDMap /Identity /FontDescriptor 7 0 R >>"
                    )
                ),
                (
                    7,
                    Latin1.GetBytes(
                        descriptorOverride ?? "<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT /FontFile2 8 0 R >>"
                    )
                ),
                (8, StreamObject(fontDict, fontPayload)),
            };

            if (cmapBytes != null)
            {
                objects.Add((9, StreamObject("/Length " + cmapBytes.Length + " /Filter /FlateDecode", cmapBytes)));
            }

            return BuildPdf(objects, 1);
        }

        internal static CadDocument SimpleLineDocument(string fileName = "plan.dxf")
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable["Standard"].Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(400, 300, 0)));
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "ROOM 1",
                    Position = new GeoPoint3(100, 100, 0),
                    Height = 25,
                }
            );
            return CadDocument.From(db, fileName);
        }

        private static List<(string Uri, double[] Rect)> ExtractLinks(byte[] pdf)
        {
            string text = Latin1.GetString(pdf);
            var links = new List<(string, double[])>();

            foreach (Match match in Regex.Matches(text, @"/Rect \[([^\]]*)\][^>]*?/URI \(([^)]*)\)"))
            {
                double[] rect = match
                    .Groups[1]
                    .Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(v => double.Parse(v, CultureInfo.InvariantCulture))
                    .ToArray();
                links.Add((match.Groups[2].Value, rect));
            }

            return links;
        }

        // --- Row 5 ---

        [Fact]
        public void Row5_PdfFontSubset_BfrangeWithTwoEntries_DoesNotCorruptRangePhase()
        {
            if (!File.Exists(FontFile("arial.ttf")))
            {
                return;
            }

            string cmap = "beginbfrange\n" + "<0003> <0005> <0041>\n" + "<0010> <0011> <4E00>\n" + "endbfrange\n";
            byte[] pdf = MakeSyntheticTrueTypePdf("BT /F1 12 Tf <0003> Tj ET", cmap, compressFontFile: true);

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            int maxpGlyphs = ReadMaxpGlyphCount(subset, 8);
            Assert.Equal(0x12, maxpGlyphs);
        }

        [Fact]
        public void Row5_PdfFontSubset_BfrangeWithLongLigatureDestination_DoesNotThrowOverflow()
        {
            if (!File.Exists(FontFile("arial.ttf")))
            {
                return;
            }

            string cmap =
                "beginbfrange\n"
                + "<0003> <0004> <006600660069>\n"
                + "<0006> <0007> [<006600660069> <00660066006C>]\n"
                + "endbfrange\n";
            byte[] pdf = MakeSyntheticTrueTypePdf("BT /F1 12 Tf <0003> Tj ET", cmap, compressFontFile: true);

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            Assert.Equal(8, ReadMaxpGlyphCount(subset, 8));
        }

        // --- Row 6 ---

        [Fact]
        public void Row6_PdfFontSubset_DrawingNamedUpstream_StillSubsetsTrueTypeFont()
        {
            CadDocument document = SimpleLineDocument("Upstream_Culvert.dxf");
            var settings = new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true };

            byte[] pdf;

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.ModelSpace, settings, DisplayBox.Empty);
                pdf = memory.ToArray();
            }

            Assert.True(pdf.Length < 60 * 1024, "Expected subsetted PDF under 60 KB, got " + pdf.Length + " bytes.");
            Assert.Contains("ROOM 1", Pdf.Text(pdf));
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
        }

        // --- Row 7 ---

        [Fact]
        public void Row7_PdfFontSubset_UncompressedFontFile2_AddsFlateDecodeFilter()
        {
            if (!File.Exists(FontFile("arial.ttf")))
            {
                return;
            }

            byte[] pdf = MakeSyntheticTrueTypePdf("BT /F1 12 Tf <0003> Tj ET", null, compressFontFile: false);

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            string text = Latin1.GetString(subset);
            int obj8 = text.IndexOf("8 0 obj", StringComparison.Ordinal);
            int end8 = text.IndexOf("endobj", obj8, StringComparison.Ordinal);
            string body8 = text.Substring(obj8, end8 - obj8);
            int streamAt = body8.IndexOf("stream", StringComparison.Ordinal);
            string header8 = body8.Substring(0, streamAt);

            Assert.Contains("/Filter /FlateDecode", header8);
            Assert.Equal(4, ReadMaxpGlyphCount(subset, 8));
        }

        // --- Row 8 ---

        [Fact]
        public void Row8_PdfFontSubset_MalformedTtcAndPdfInputs_DoNotThrowUnhandledExceptions()
        {
            // Malformed 20-byte TTC: faces = 1, faceOffset = 12, tableCount = 5 (out of bounds).
            var ttc = new byte[20];
            ttc[0] = (byte)'t';
            ttc[1] = (byte)'t';
            ttc[2] = (byte)'c';
            ttc[3] = (byte)'f';
            ttc[11] = 1; // faces = 1
            ttc[15] = 12; // face[0] = 12
            ttc[17] = 5; // count = 5 at offset 12 + 4 = 16
            Assert.Null(CadPdfFontSubset.TrueType(ttc, new ushort[] { 0 }, "SimSun"));

            // Malformed PDF with xref pointing past startxref.
            byte[] badXref = Latin1.GetBytes(
                "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\nstartxref\n99\n%%EOF\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\nxref\n0 2\n0000000000 65535 f \n0000000009 00000 n \ntrailer\n<< /Size 2 >>\n"
            );
            Assert.Same(badXref, CadPdfFontSubset.Apply(badXref));

            // Malformed PDF with huge /Length and stream at end of object.
            byte[] hugeLen = BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (
                        2,
                        Latin1.GetBytes(
                            "<< /Type /FontDescriptor /FontName /AAAAAA+Arial /FontFile2 999999999999 0 R >>"
                        )
                    ),
                    (3, Latin1.GetBytes("<< /Length 2147483647 >>\nstream")),
                },
                1
            );
            Assert.Same(hugeLen, CadPdfFontSubset.Apply(hugeLen));
        }

        // --- Row 9 ---

        [Fact]
        public void Row9_PdfHyperlinks_WindowPlot_ClipsLinkToPlotArea()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(50, 20, 0), new GeoPoint3(300, 80, 0));
            db.ModelSpace.AppendEntity(line);
            line.Hyperlinks.Add(new DxfHyperLink { Name = "https://example.com/window", Description = "w" });

            CadDocument doc = CadDocument.From(db, "window-link.dxf");
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 100, 100),
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
                Centered = false,
                OffsetX = 0.0,
                OffsetY = 0.0,
                PdfHyperlinks = true,
            };

            byte[] pdf;
            CadPlotPage page;

            using (var memory = new MemoryStream())
            {
                page = CadPdfWriter.Write(memory, doc, doc.ModelSpace, settings, DisplayBox.Empty);
                pdf = memory.ToArray();
            }

            List<(string Uri, double[] Rect)> links = ExtractLinks(pdf);
            (string _, double[] rect) = Assert.Single(links, l => l.Uri == "https://example.com/window");

            double expectedMaxXPt = (page.Printable.MinX + 100.0) * CadPlotPage.PointsPerMillimetre;
            Assert.True(
                Math.Abs(rect[2] - expectedMaxXPt) < 0.5,
                "Expected link right edge near " + expectedMaxXPt + " pt (window x=100), got " + rect[2] + " pt."
            );
        }

        [Fact]
        public void Row9_PdfHyperlinks_XClippedInsert_RespectsBlockClipInModelAndViewport()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.XclipFrame = 2; // Display clip frame on screen, do not plot it.
            DxfLayout layout = db.Layouts.First(l => l.LayoutName == "Layout1");
            layout.Initialize();

            // Block containing a diagonal line from (10, 10) to (90, 50).
            var block = new DxfBlockTableRecord { Name = "LINKBLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(90, 50, 0)));

            // Insert 1: clipped completely away from the line -> should produce NO link.
            var hidden = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(hidden);
            hidden.Hyperlinks.Add(new DxfHyperLink { Name = "https://example.com/hidden", Description = "h" });
            hidden.ClipTo(new[] { new GeoPoint2(200, 200), new GeoPoint2(250, 250) }, GeoTransform3.Identity);

            // Insert 2: partially clipped to [20, 15, 50, 40] -> link must clip to that box, not [10, 10, 90, 50].
            var partial = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(partial);
            partial.Hyperlinks.Add(new DxfHyperLink { Name = "https://example.com/partial", Description = "p" });
            partial.ClipTo(new[] { new GeoPoint2(20, 15), new GeoPoint2(50, 40) }, GeoTransform3.Identity);

            // Visible anchor line so extents/window have geometry.
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 300, 0)));

            // Viewport showing model space on Layout1.
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200,
                Height = 150,
                ViewHeight = 300,
                ViewCenter = new GeoPoint2(150, 150),
            };
            layout.BlockTableRecord.AppendEntity(vp);
            vp.On = true;

            CadDocument doc = CadDocument.From(db, "xclip-link.dxf");
            var modelSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 300, 300),
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 1.0,
                Centered = false,
                OffsetX = 0.0,
                OffsetY = 0.0,
                PdfHyperlinks = true,
            };

            byte[] modelPdf;
            CadPlotPage modelPage;

            using (var memory = new MemoryStream())
            {
                modelPage = CadPdfWriter.Write(memory, doc, doc.ModelSpace, modelSettings, DisplayBox.Empty);
                modelPdf = memory.ToArray();
            }

            List<(string Uri, double[] Rect)> modelLinks = ExtractLinks(modelPdf);
            Assert.DoesNotContain(modelLinks, l => l.Uri == "https://example.com/hidden");
            (string _, double[] partialRect) = Assert.Single(modelLinks, l => l.Uri == "https://example.com/partial");
            double expectedPartialMaxXPt = (modelPage.Printable.MinX + 50.0) * CadPlotPage.PointsPerMillimetre;
            Assert.True(
                Math.Abs(partialRect[2] - expectedPartialMaxXPt) < 0.5,
                "Expected XCLIP-clipped link right edge near "
                    + expectedPartialMaxXPt
                    + " pt, got "
                    + partialRect[2]
                    + " pt."
            );

            CadSpace paperSpace = doc.Spaces.First(s => !s.IsModel);
            CadPlotSettings layoutSettings = CadPlotSettings.Read(doc, paperSpace);
            layoutSettings.UseDevice(CadPlotSettings.PdfDevice);
            layoutSettings.Area = CadPlotArea.Window;
            layoutSettings.Window = new DisplayBox(0, 0, 420, 297);
            layoutSettings.FitToPaper = true;
            layoutSettings.PdfHyperlinks = true;

            byte[] layoutPdf;

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, doc, paperSpace, layoutSettings, DisplayBox.Empty);
                layoutPdf = memory.ToArray();
            }

            List<(string Uri, double[] Rect)> layoutLinks = ExtractLinks(layoutPdf);
            Assert.DoesNotContain(layoutLinks, l => l.Uri == "https://example.com/hidden");
            Assert.Contains(layoutLinks, l => l.Uri == "https://example.com/partial");
        }

        // --- Row 10 ---

        [Fact]
        public void Row10_PublishPdf_RelativeFileNameWithoutDirectory_WritesFile()
        {
            CadDocument doc = SimpleLineDocument();
            string relative = "a10out-rel-" + Guid.NewGuid().ToString("N") + ".pdf";

            try
            {
                IReadOnlyList<CadPlotPage> pages = CadOutputJobs.PublishPdf(
                    relative,
                    doc,
                    new[]
                    {
                        new CadRemotePlotRequest { Layout = "Model", Fit = true },
                    }
                );
                Assert.Single(pages);
                Assert.True(File.Exists(relative));
            }
            finally
            {
                if (File.Exists(relative))
                {
                    File.Delete(relative);
                }
            }
        }

        [Fact]
        public void Row10_PublishPdf_EmptySheets_RefusesBeforeCreatingDirectory()
        {
            CadDocument doc = SimpleLineDocument();
            string uncreatedDir = Path.Combine(_folder.FullPath, "must-not-exist");
            string target = Path.Combine(uncreatedDir, "empty.pdf");

            Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.PublishPdf(target, doc, Array.Empty<CadRemotePlotRequest>())
            );
            Assert.False(Directory.Exists(uncreatedDir));
        }

        // --- Row 11 ---

        [Fact]
        public void Row11_CadRender_NonFiniteBox_ThrowsArgumentException()
        {
            CadDocument doc = SimpleLineDocument();

            Assert.Throws<ArgumentException>(() =>
                CadRender.Transform(doc, new CadRenderOptions { Box = new DisplayBox(double.NaN, 0, 100, 100) })
            );
            Assert.Throws<ArgumentException>(() =>
                CadRender.Transform(
                    doc,
                    new CadRenderOptions { Box = new DisplayBox(double.NegativeInfinity, 0, 100, 100) }
                )
            );
        }

        [Fact]
        public void Row11_CadOutputJobs_InvalidBoxLengthOrBadDpi_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.OptionsOf(new CadRemoteRenderRequest { Box = new[] { 0.0, 0.0 } })
            );
            Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.OptionsOf(new CadRemoteRenderRequest { Box = new[] { double.NaN, 0.0, 10.0, 10.0 } })
            );
            Assert.Throws<ArgumentException>(() => CadOutputJobs.OptionsOf(new CadRemoteRenderRequest { Dpi = -96.0 }));
            Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.OptionsOf(new CadRemoteRenderRequest { Dpi = double.NaN })
            );
        }

        // --- Row 41 ---

        [Fact]
        public void Row41_PlotStampPainter_CjkCharacters_UsesGlyphFallbackAndGuardsNonPositiveHeight()
        {
            CadDocument doc = SimpleLineDocument("一层平面图.dxf");
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                PlotStamp = new CadPlotStamp { FontName = "Segoe UI", UserField1 = "一层平面图" },
            };

            CadPlotPage page = CadPlotPage.Compute(doc, doc.ModelSpace, settings, DisplayBox.Empty);

            // Render two stamps onto white bitmaps: "一" vs "层" (in Segoe UI without fallback, both render identical .notdef boxes!).
            byte[] DrawSingle(string text, double textHeight = 5.0)
            {
                var stamp = new CadPlotStamp { FontName = "Segoe UI", TextHeight = textHeight };

                using (var bitmap = new SKBitmap(160, 160))
                using (var canvas = new SKCanvas(bitmap))
                {
                    canvas.Clear(SKColors.White);
                    CadPlotStampPainter.Draw(
                        canvas,
                        stamp,
                        new[] { text },
                        page,
                        new Affine2(4.0, 0.0, 0.0, -4.0, 0.0, 160.0)
                    );
                    return bitmap.Bytes;
                }
            }

            byte[] yi = DrawSingle("一");
            byte[] ceng = DrawSingle("层");

            Assert.NotEqual(yi, ceng);

            // Zero, negative and NaN TextHeight must not crash or draw NaN garbage.
            byte[] blank;

            using (var bitmap = new SKBitmap(160, 160))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.White);
                blank = bitmap.Bytes;
            }

            Assert.Equal(blank, DrawSingle("ABC", 0.0));
            Assert.Equal(blank, DrawSingle("ABC", -5.0));
            Assert.Equal(blank, DrawSingle("ABC", double.NaN));
        }

        // --- Row 42 ---

        [Fact]
        public void Row42_PdfHyperlinks_SpecialCharsNullAndDriveRelative_DoNotCrashOrMangle()
        {
            var db = new DxfDatabase("AC1027");
            var line1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 10, 0));
            var line2 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 30, 0));
            var line3 = new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(100, 50, 0));
            db.ModelSpace.AppendEntity(line1);
            db.ModelSpace.AppendEntity(line2);
            db.ModelSpace.AppendEntity(line3);
            line1.Hyperlinks.Add(new DxfHyperLink { Name = "mailto:a@b.com?subject=\"Plan\"", Description = "m" });
            line2.Hyperlinks.Add(new DxfHyperLink { Name = "doc|1", Description = "d" });
            line3.Hyperlinks.Add(new DxfHyperLink { Name = "C:foo.pdf", Description = "r" });

            CadDocument doc = CadDocument.From(db, "links.dxf");
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                PdfHyperlinks = true,
            };

            byte[] pdf;

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, doc, doc.ModelSpace, settings, DisplayBox.Empty);
                pdf = memory.ToArray();
            }

            List<(string Uri, double[] Rect)> links = ExtractLinks(pdf);
            Assert.Contains(links, l => l.Uri == "C:foo.pdf");
            Assert.Contains(links, l => l.Uri == "doc|1");
        }

        // --- Row 43 ---

        [Fact]
        public void Row43_PdfWriter_TinyPaperDoesNotNullRef_AndOverflowPaperThrowsInvalidOperation()
        {
            CadDocument doc = SimpleLineDocument();
            var tiny = new CadPlotSettings
            {
                Paper = new CadPaper("tiny", 0.1, 0.1, 0, 0, 0, 0),
                Area = CadPlotArea.Extents,
                FitToPaper = true,
            };

            using (var memory = new MemoryStream())
            {
                CadPlotPage page = CadPdfWriter.Write(memory, doc, doc.ModelSpace, tiny, DisplayBox.Empty);
                Assert.True(page.SheetWidthPoints > 0.0);
                Assert.True(memory.Length > 0);
            }

            var huge = new CadPlotSettings
            {
                Paper = new CadPaper("huge", 1e308, 1e308, 0, 0, 0, 0),
                Area = CadPlotArea.Extents,
                FitToPaper = true,
            };

            using (var memory = new MemoryStream())
            {
                Assert.Throws<InvalidOperationException>(() =>
                    CadPdfWriter.Write(memory, doc, doc.ModelSpace, huge, DisplayBox.Empty)
                );
            }
        }

        // --- Row 44 ---

        [Fact]
        public void Row44_PlotStampLog_InvalidLogPathCharacters_DoesNotFailPlot()
        {
            CadDocument doc = SimpleLineDocument();
            string pdfPath = Path.Combine(_folder.FullPath, "stamped.pdf");
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                PlotStamp = new CadPlotStamp { WriteLog = true, LogFile = _folder.FullPath + "\\bad|name?.log" },
            };

            CadPdfWriter.Write(pdfPath, doc, doc.ModelSpace, settings, DisplayBox.Empty);

            Assert.True(File.Exists(pdfPath));
        }

        [Fact]
        public void Row44_RenderAndRasterWrite_ReplaceExistingFileAtomically()
        {
            CadDocument doc = SimpleLineDocument();
            string pngPath = Path.Combine(_folder.FullPath, "atomic.png");
            string svgPath = Path.Combine(_folder.FullPath, "atomic.svg");

            void AssertAtomic(string path, Action write)
            {
                byte[] old = Enumerable.Repeat((byte)'X', 2048).ToArray();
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
                    var seen = new byte[old.Length];
                    int count = reader.Read(seen, 0, seen.Length);
                    Array.Resize(ref seen, count);
                    Assert.Equal(old, seen);
                }
            }

            AssertAtomic(pngPath, () => CadRender.WritePng(pngPath, doc, new CadRenderOptions { Width = 120 }));
            AssertAtomic(svgPath, () => CadRender.WriteSvg(svgPath, doc, new CadRenderOptions { Width = 120 }));
        }

        [Fact]
        public void Row44_RenderWritePng_LongPathOver260Chars_SucceedsOnNet48()
        {
            CadDocument doc = SimpleLineDocument();
            string deep = _folder.FullPath;

            while (deep.Length < 255)
            {
                deep = Path.Combine(deep, "segment1234567890abcdef");
            }

            Directory.CreateDirectory(CadSettingsFile.LongIfNeeded(deep));
            string longPng = Path.Combine(deep, "long-output-image.png");
            Assert.True(longPng.Length >= 260);

            CadRender.WritePng(longPng, doc, new CadRenderOptions { Width = 64 });

            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(longPng)));
        }

        // --- Row 45 ---

        [Fact]
        public void Row45_PdfFontSubset_Type3OneByteAndGraphicsStateRestore_KeepTrueTypeSubsetAccurate()
        {
            if (!File.Exists(FontFile("arial.ttf")))
            {
                return;
            }

            // 1) Page uses Type3 1-byte <01> Tj alongside Type0 /F1, and /F1 -> q -> /F2 -> Q -> <0008> Tj.
            string content = "BT /F1 12 Tf <0003> Tj q /F2 10 Tf <01> Tj Q <0008> Tj ET";
            string extraFonts = "/F2 10 0 R";
            byte[] pdf = MakeSyntheticTrueTypePdf(
                content,
                null,
                compressFontFile: true,
                descriptorOverride: "<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT>>\n<< /FontFile2 8 0 R >>",
                extraFontResources: extraFonts
            );

            // Rebuild cleanly with valid Descriptor without space before >> and object 10 as Type3 font.
            byte[] ttf = File.ReadAllBytes(FontFile("arial.ttf"));
            byte[] fontPayload = ZlibCompress(ttf);
            byte[] contentBytes = ZlibCompress(Latin1.GetBytes(content));
            byte[] pdfClean = BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                    (
                        3,
                        Latin1.GetBytes(
                            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R /F2 10 0 R >> >> /Contents 4 0 R >>"
                        )
                    ),
                    (4, StreamObject("/Length " + contentBytes.Length + " /Filter /FlateDecode", contentBytes)),
                    (
                        5,
                        Latin1.GetBytes(
                            "<< /Type /Font /Subtype /Type0 /BaseFont /AAAAAA+ArialMT /Encoding /Identity-H /DescendantFonts [6 0 R] >>"
                        )
                    ),
                    (
                        6,
                        Latin1.GetBytes(
                            "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /AAAAAA+ArialMT /CIDToGIDMap /Identity /FontDescriptor 7 0 R >>"
                        )
                    ),
                    (7, Latin1.GetBytes("<< /Type /FontDescriptor /FontFile2 8 0 R /FontName /AAAAAA+ArialMT>>")),
                    (
                        8,
                        StreamObject(
                            "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode",
                            fontPayload
                        )
                    ),
                    (10, Latin1.GetBytes("<< /Type /Font /Subtype /Type3 >>")),
                },
                1
            );

            byte[] subset = CadPdfFontSubset.Apply(pdfClean);

            // Must subset (not abort due to Type3 <01> Tj), AND keep glyph 0x0008 restored after Q -> maxp numGlyphs == 9!
            Assert.NotSame(pdfClean, subset);
            Assert.Equal(9, ReadMaxpGlyphCount(subset, 8));
            // Must not eat ">>" into the font name tag replacement.
            string text = Latin1.GetString(subset);
            Assert.Matches(@"/FontName /[A-Z]{6}\+ArialMT>>", text);
        }

        // --- Row 46 ---

        [Fact]
        public void Row46_RasterWriter_OversizedView_ThrowsArgumentException()
        {
            CadDocument doc = SimpleLineDocument();
            var hugeView = new CadView(25000, 25000);

            Assert.Throws<ArgumentException>(() => CadRasterWriter.Draw(doc, doc.ModelSpace, hugeView, null, null));
            Assert.Throws<ArgumentException>(() =>
                CadRasterWriter.DrawSelected(doc, doc.ModelSpace, hugeView, null, Array.Empty<string>())
            );
        }

        // --- Row 47 ---

        [Fact]
        public void Row47_PublishPdf_ScaleAndFitOrNullSheet_ThrowsArgumentException()
        {
            CadDocument doc = SimpleLineDocument();
            string pdfPath = Path.Combine(_folder.FullPath, "pub.pdf");

            Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.PublishPdf(
                    pdfPath,
                    doc,
                    new[]
                    {
                        new CadRemotePlotRequest
                        {
                            Layout = "Model",
                            Scale = "1:50",
                            Fit = true,
                        },
                    }
                )
            );
            Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.PublishPdf(pdfPath, doc, new CadRemotePlotRequest[] { null })
            );
        }

        // --- Row 74 ---

        [Fact]
        public void Row74_PdfExactPagesAndOutline_MalformedPdfAndEmptyBookmarks_DoNotThrowUnhandledExceptions()
        {
            // 1) Duplicate page reference /Kids [3 0 R 3 0 R] in ExactPages must not throw ArgumentOutOfRangeException.
            CadDocument doc = SimpleLineDocument();
            CadPlotPage page = CadPlotPage.Compute(
                doc,
                doc.ModelSpace,
                new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true },
                DisplayBox.Empty
            );
            byte[] dupPagePdf = BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>")),
                    (3, Latin1.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1191 842] >>")),
                },
                1
            );
            byte[] exactResult = CadPdfWriter.ExactPages(dupPagePdf, new[] { page, page });
            Assert.NotNull(exactResult);

            // 2) Truncated xref without trailing newline -> Outline throws InvalidOperationException.
            byte[] truncatedXref = Latin1.GetBytes(
                "%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\nxref\n0 2\n0000000000 65535 f \ntrailer\n<< /Size 2 /Root 1 0 R >>\nstartxref\n59\n%%EOF"
            );
            Assert.Throws<InvalidOperationException>(() =>
                CadPdfOutline.Add(truncatedXref, new[] { new CadPdfBookmark("A", 0) }, 1)
            );

            // 3) Valid PDF with empty bookmarks list or null child -> no ArgumentOutOfRange/NullRef.
            byte[] validPdf = BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                    (3, Latin1.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")),
                },
                1
            );
            byte[] emptyBookmarks = CadPdfOutline.Add(validPdf, Array.Empty<CadPdfBookmark>(), 1);
            Assert.Same(validPdf, emptyBookmarks);
            Assert.Throws<ArgumentException>(() => CadPdfOutline.Add(validPdf, new CadPdfBookmark[] { null }, 1));
        }

        [Fact]
        public void Row74_PdfOutline_KidsCycle_ThrowsInvalidOperationException()
        {
            byte[] cyclicPdf = BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [2 0 R] /Count 1 >>")),
                },
                1
            );
            Assert.Throws<InvalidOperationException>(() => CadPdfOutline.PageNumbers(Latin1.GetString(cyclicPdf)));
        }
    }
}
