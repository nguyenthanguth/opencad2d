using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenCAD2D.Remote;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for the PDF, raster, image cache and output-job findings from audit24 (fix3/a24pdf).
    /// </summary>
    public sealed class Audit24PdfOutputFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static readonly Encoding Latin1 = Audit10OutputFixesTests.Latin1;

        private static string WriteTinyPng(string path)
        {
            using (var bitmap = new SKBitmap(8, 8))
            {
                bitmap.Erase(SKColors.CornflowerBlue);

                using (SKImage image = SKImage.FromBitmap(bitmap))
                using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        // --- Row 8 (HIGH) ---

        [Fact]
        public void Row8_PdfFontSubset_IndirectFontResourceDict_DoesNotDropShownGlyphs()
        {
            if (!File.Exists(Audit10OutputFixesTests.FontFile("arial.ttf")))
            {
                return;
            }

            byte[] ttf = File.ReadAllBytes(Audit10OutputFixesTests.FontFile("arial.ttf"));
            byte[] fontPayload = Audit10OutputFixesTests.ZlibCompress(ttf);
            byte[] contentBytes = Audit10OutputFixesTests.ZlibCompress(Latin1.GetBytes("BT /F1 12 Tf <0003> Tj ET"));
            byte[] pdf = Audit10OutputFixesTests.BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                    (
                        3,
                        Latin1.GetBytes(
                            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font 10 0 R >> /Contents 4 0 R >>"
                        )
                    ),
                    (
                        4,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + contentBytes.Length + " /Filter /FlateDecode",
                            contentBytes
                        )
                    ),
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
                    (7, Latin1.GetBytes("<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT /FontFile2 8 0 R >>")),
                    (
                        8,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode",
                            fontPayload
                        )
                    ),
                    (10, Latin1.GetBytes("<< /F1 5 0 R >>")),
                },
                1
            );

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            Assert.True(
                Audit10OutputFixesTests.ReadMaxpGlyphCount(subset, 8) >= 4,
                "Expected glyph 3 to be retained when /Resources uses an indirect /Font dictionary."
            );
        }

        [Fact]
        public void Row8_PdfFontSubset_NestedInlineFontDictBeforeType0_DoesNotDropShownGlyphs()
        {
            if (!File.Exists(Audit10OutputFixesTests.FontFile("arial.ttf")))
            {
                return;
            }

            byte[] ttf = File.ReadAllBytes(Audit10OutputFixesTests.FontFile("arial.ttf"));
            byte[] fontPayload = Audit10OutputFixesTests.ZlibCompress(ttf);
            byte[] contentBytes = Audit10OutputFixesTests.ZlibCompress(Latin1.GetBytes("BT /F1 12 Tf <0003> Tj ET"));
            byte[] pdf = Audit10OutputFixesTests.BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                    (
                        3,
                        Latin1.GetBytes(
                            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F0 << /Type /Font /Subtype /Type3 >> /F1 5 0 R >> >> /Contents 4 0 R >>"
                        )
                    ),
                    (
                        4,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + contentBytes.Length + " /Filter /FlateDecode",
                            contentBytes
                        )
                    ),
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
                    (7, Latin1.GetBytes("<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT /FontFile2 8 0 R >>")),
                    (
                        8,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode",
                            fontPayload
                        )
                    ),
                },
                1
            );

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            Assert.True(
                Audit10OutputFixesTests.ReadMaxpGlyphCount(subset, 8) >= 4,
                "Expected glyph 3 to be retained when an inline font dictionary precedes /F1."
            );
        }

        [Fact]
        public void Row8_PdfFontSubset_UnresolvedFontNameInTf_AbortsInsteadOfDroppingGlyphs()
        {
            if (!File.Exists(Audit10OutputFixesTests.FontFile("arial.ttf")))
            {
                return;
            }

            byte[] ttf = File.ReadAllBytes(Audit10OutputFixesTests.FontFile("arial.ttf"));
            byte[] fontPayload = Audit10OutputFixesTests.ZlibCompress(ttf);
            byte[] contentBytes = Audit10OutputFixesTests.ZlibCompress(Latin1.GetBytes("BT /F9 12 Tf <0003> Tj ET"));
            byte[] pdf = Audit10OutputFixesTests.BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                    (
                        3,
                        Latin1.GetBytes(
                            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>"
                        )
                    ),
                    (
                        4,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + contentBytes.Length + " /Filter /FlateDecode",
                            contentBytes
                        )
                    ),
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
                    (7, Latin1.GetBytes("<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT /FontFile2 8 0 R >>")),
                    (
                        8,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode",
                            fontPayload
                        )
                    ),
                },
                1
            );

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            Assert.Same(pdf, subset);
        }

        // --- Row 9 (HIGH) ---

        [Fact]
        public void Row9_PdfFontSubset_TwoType0FacesSharingFontFile2_DoesNotOverwriteFirstFacesGlyphs()
        {
            if (!File.Exists(Audit10OutputFixesTests.FontFile("arial.ttf")))
            {
                return;
            }

            byte[] ttf = File.ReadAllBytes(Audit10OutputFixesTests.FontFile("arial.ttf"));
            byte[] fontPayload = Audit10OutputFixesTests.ZlibCompress(ttf);
            byte[] contentBytes = Audit10OutputFixesTests.ZlibCompress(
                Latin1.GetBytes("BT /F1 12 Tf <0008> Tj /F2 12 Tf <0003> Tj ET")
            );
            byte[] pdf = Audit10OutputFixesTests.BuildPdf(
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
                    (
                        4,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + contentBytes.Length + " /Filter /FlateDecode",
                            contentBytes
                        )
                    ),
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
                    (7, Latin1.GetBytes("<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT /FontFile2 8 0 R >>")),
                    (
                        8,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode",
                            fontPayload
                        )
                    ),
                    (
                        10,
                        Latin1.GetBytes(
                            "<< /Type /Font /Subtype /Type0 /BaseFont /BBBBBB+ArialMT /Encoding /Identity-H /DescendantFonts [11 0 R] >>"
                        )
                    ),
                    (
                        11,
                        Latin1.GetBytes(
                            "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /BBBBBB+ArialMT /CIDToGIDMap /Identity /FontDescriptor 12 0 R >>"
                        )
                    ),
                    (12, Latin1.GetBytes("<< /Type /FontDescriptor /FontName /BBBBBB+ArialMT /FontFile2 8 0 R >>")),
                },
                1
            );

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            Assert.True(
                Audit10OutputFixesTests.ReadMaxpGlyphCount(subset, 8) >= 9,
                "Expected shared FontFile2 object 8 to keep glyph 8 used by /F1."
            );
        }

        // --- Row 29 (MEDIUM) ---

        [Fact]
        public void Row29_ImageCache_UnreadyEntry_ReportsZeroWeight()
        {
            Type entryType = typeof(CadImageCache).GetNestedType("Entry", System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(entryType);
            object entry = Activator.CreateInstance(entryType);

            using (var bitmap = new SKBitmap(16, 16))
            using (SKImage image = SKImage.FromBitmap(bitmap))
            {
                entryType.GetProperty("Image").SetValue(entry, image, null);
                long weightWhileUnready = (long)entryType.GetProperty("Weight").GetValue(entry, null);
                Assert.Equal(0L, weightWhileUnready);

                entryType.GetField("Ready").SetValue(entry, true);
                long weightWhenReady = (long)entryType.GetProperty("Weight").GetValue(entry, null);
                Assert.Equal(16L * 16L * 4L, weightWhenReady);
            }
        }

        private static byte[] MakePngWithDimensions(int width, int height)
        {
            using (var ms = new MemoryStream())
            {
                // PNG signature.
                ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);

                void WriteChunk(string type, byte[] data)
                {
                    byte[] len =
                    {
                        (byte)(data.Length >> 24),
                        (byte)(data.Length >> 16),
                        (byte)(data.Length >> 8),
                        (byte)data.Length,
                    };
                    byte[] typeBytes = Encoding.ASCII.GetBytes(type);
                    ms.Write(len, 0, 4);
                    ms.Write(typeBytes, 0, 4);
                    ms.Write(data, 0, data.Length);
                    uint crc = 0xFFFFFFFFu;

                    void Feed(byte[] buf)
                    {
                        foreach (byte b in buf)
                        {
                            crc ^= b;

                            for (int bit = 0; bit < 8; bit++)
                            {
                                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
                            }
                        }
                    }

                    Feed(typeBytes);
                    Feed(data);
                    crc ^= 0xFFFFFFFFu;
                    ms.Write(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc }, 0, 4);
                }

                // IHDR: width, height, 8-bit grayscale, compression 0, filter 0, interlace 0.
                byte[] ihdr =
                {
                    (byte)(width >> 24),
                    (byte)(width >> 16),
                    (byte)(width >> 8),
                    (byte)width,
                    (byte)(height >> 24),
                    (byte)(height >> 16),
                    (byte)(height >> 8),
                    (byte)height,
                    8,
                    0,
                    0,
                    0,
                    0,
                };
                WriteChunk("IHDR", ihdr);
                WriteChunk("IDAT", Audit10OutputFixesTests.ZlibCompress(new byte[] { 0 }));
                WriteChunk("IEND", Array.Empty<byte>());
                return ms.ToArray();
            }
        }

        [Fact]
        public void Row29_ImageCache_Oversized40000x40000PngHeader_ReturnsNullQuicklyWithoutOom()
        {
            byte[] bomb = MakePngWithDimensions(40000, 40000);
            string path = Path.Combine(_folder.FullPath, "bomb-40000.png");
            File.WriteAllBytes(path, bomb);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            SKImage fromFile = CadImageCache.Get(path, 903, true);
            SKImage fromOle = CadImageCache.Get("ole-bomb-40000-" + Guid.NewGuid().ToString("N"), bomb, true);
            watch.Stop();

            Assert.Null(fromFile);
            Assert.Null(fromOle);
            Assert.True(
                watch.ElapsedMilliseconds < 2000,
                "Expected header rejection quickly, took " + watch.ElapsedMilliseconds + " ms."
            );
        }

        [Fact]
        public void Row29_ImageCache_LongPathOver260Chars_LoadsImageOnNet48()
        {
            string deep = _folder.FullPath;

            while (deep.Length < 255)
            {
                deep = Path.Combine(deep, "imgsegment1234567890abc");
            }

            Directory.CreateDirectory(CadSettingsFile.LongIfNeeded(deep));
            string longPng = Path.Combine(deep, "attached-picture.png");
            Assert.True(longPng.Length >= 260);
            WriteTinyPng(CadSettingsFile.LongIfNeeded(longPng));

            SKImage loaded = CadImageCache.Get(longPng, 901, true);

            Assert.NotNull(loaded);
            Assert.Equal(8, loaded.Width);
            Assert.Equal(8, loaded.Height);
        }

        // --- Row 30 (MEDIUM) ---

        [Fact]
        public void Row30_ImageCache_SynchronousDecode_IncrementsVersionAndRaisesDecoded()
        {
            string png = WriteTinyPng(
                Path.Combine(_folder.FullPath, "sync-notify-" + Guid.NewGuid().ToString("N") + ".png")
            );
            int versionBefore = CadImageCache.Version;
            int raised = 0;
            EventHandler handler = (s, e) => Interlocked.Increment(ref raised);
            CadImageCache.Decoded += handler;

            try
            {
                SKImage image = CadImageCache.Get(png, 902, true);
                Assert.NotNull(image);
            }
            finally
            {
                CadImageCache.Decoded -= handler;
            }

            Assert.True(
                CadImageCache.Version > versionBefore,
                "Expected Version to increment after synchronous decode."
            );
            Assert.True(raised > 0, "Expected Decoded event to fire after synchronous decode.");
        }

        // --- Row 31 (MEDIUM) ---

        [Fact]
        public void Row31_RenderAndRasterWrite_LongPathWithForwardSlashesAndDotDot_Succeeds()
        {
            CadDocument doc = Audit10OutputFixesTests.SimpleLineDocument();
            string deep = _folder.FullPath;

            while (deep.Length < 255)
            {
                deep = Path.Combine(deep, "segment1234567890abcdef");
            }

            string sub = Path.Combine(deep, "sub");
            Directory.CreateDirectory(CadSettingsFile.LongIfNeeded(sub));
            string slashPng = deep.Replace('\\', '/') + "/slash-out.png";
            string dotDotSvg = sub + "\\..\\dotdot-out.svg";
            string slashRaster = deep.Replace('\\', '/') + "/slash-raster.png";

            CadRender.WritePng(slashPng, doc, new CadRenderOptions { Width = 64 });
            CadRender.WriteSvg(dotDotSvg, doc, new CadRenderOptions { Width = 64 });
            CadRasterWriter.Write(
                doc,
                new CadImageJob(CadImageFormat.Png, doc.ModelSpace, new CadView(64, 64)) { FileName = slashRaster }
            );

            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(Path.Combine(deep, "slash-out.png"))));
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(Path.Combine(deep, "dotdot-out.svg"))));
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(Path.Combine(deep, "slash-raster.png"))));
        }

        [Fact]
        public void Row31_PdfWriterAndPublishPdf_LongPathOver260Chars_SucceedsOnNet48()
        {
            CadDocument doc = Audit10OutputFixesTests.SimpleLineDocument();
            string deep = _folder.FullPath;

            while (deep.Length < 255)
            {
                deep = Path.Combine(deep, "pdfsegment1234567890abc");
            }

            Directory.CreateDirectory(CadSettingsFile.LongIfNeeded(deep));
            string longPdf = Path.Combine(deep, "long-plot.pdf");
            string longPagesPdf = Path.Combine(deep, "long-pages.pdf");
            string newDeepFolder = Path.Combine(deep, "nested-pub");
            string longPubPdf = Path.Combine(newDeepFolder, "long-publish.pdf");
            Assert.True(longPdf.Length >= 260);

            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                PlotStamp = new CadPlotStamp { WriteLog = true, LogFile = "long-stamp.log" },
            };

            CadPdfWriter.Write(longPdf, doc, doc.ModelSpace, settings, DisplayBox.Empty);
            CadPdfWriter.WritePages(
                longPagesPdf,
                doc,
                new[] { new CadPlotJob(doc.ModelSpace, settings, DisplayBox.Empty, null) }
            );
            CadOutputJobs.PublishPdf(
                longPubPdf,
                doc,
                new[]
                {
                    new CadRemotePlotRequest { Layout = "Model", Fit = true },
                }
            );

            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(longPdf)));
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(Path.Combine(deep, "long-stamp.log"))));
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(longPagesPdf)));
            Assert.True(File.Exists(CadSettingsFile.LongIfNeeded(longPubPdf)));
        }

        // --- Row 32 (MEDIUM) ---

        [Fact]
        public void Row32_PdfOutline_DagSharedPagesNode_ThrowsInvalidOperationException()
        {
            var objects = new System.Collections.Generic.List<(int, byte[])>
            {
                (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
            };

            // 32-level /Pages DAG bomb (~1.5 KB): 2^31 virtual paths if visited nodes are unmarked.
            for (int k = 2; k <= 33; k++)
            {
                int next = k + 1;
                objects.Add(
                    (
                        k,
                        Latin1.GetBytes(
                            "<< /Type /Pages /Kids ["
                                + next.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + " 0 R "
                                + next.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + " 0 R] /Count 2 >>"
                        )
                    )
                );
            }

            objects.Add((34, Latin1.GetBytes("<< /Type /Page /Parent 33 0 R /MediaBox [0 0 612 792] >>")));
            byte[] dagPdf = Audit10OutputFixesTests.BuildPdf(objects, 1);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Throws<InvalidOperationException>(() => CadPdfOutline.PageNumbers(Latin1.GetString(dagPdf)));
            watch.Stop();
            Assert.True(
                watch.ElapsedMilliseconds < 2000,
                "Expected DAG rejection quickly, took " + watch.ElapsedMilliseconds + " ms."
            );
        }

        [Fact]
        public void Row32_PdfOutline_CyclicBookmarkChildren_ThrowsArgumentException()
        {
            byte[] validPdf = Audit10OutputFixesTests.BuildPdf(
                new[]
                {
                    (1, Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>")),
                    (2, Latin1.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>")),
                    (3, Latin1.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")),
                },
                1
            );

            var selfCycle = new CadPdfBookmark("Loop", 0);
            selfCycle.Children.Add(selfCycle);

            Assert.Throws<ArgumentException>(() => CadPdfOutline.Add(validPdf, new[] { selfCycle }, 1));

            var a = new CadPdfBookmark("A", 0);
            var b = new CadPdfBookmark("B", 0);
            a.Children.Add(b);
            b.Children.Add(a);

            Assert.Throws<ArgumentException>(() => CadPdfOutline.Add(validPdf, new[] { a }, 1));
        }

        // --- Row 33 (MEDIUM) ---

        [Fact]
        public void Row33_PdfWriter_BeforePageCallback_DoesNotDeadlockWithConcurrentWrite()
        {
            CadDocument doc = Audit10OutputFixesTests.SimpleLineDocument();
            var settings = new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true };
            var job = new CadPlotJob(doc.ModelSpace, settings, DisplayBox.Empty, null);
            string pdfPath = Path.Combine(_folder.FullPath, "concurrent-pages.pdf");
            bool concurrentCompletedInCallback = false;

            CadPdfWriter.WritePages(pdfPath, new[] { doc, doc }, new[] { job, job }, null, pageIndex =>
            {
                if (pageIndex == 1)
                {
                    Task concurrent = Task.Run(() =>
                    {
                        using (var mem = new MemoryStream())
                        {
                            CadPdfWriter.Write(mem, doc, doc.ModelSpace, settings, DisplayBox.Empty);
                            Assert.Contains("ROOM 1", Pdf.Text(mem.ToArray()));
                        }
                    });
                    concurrentCompletedInCallback = concurrent.Wait(TimeSpan.FromSeconds(2));
                }
            });

            Assert.True(
                concurrentCompletedInCallback,
                "Deadlock: CadPdfWriter.Write on another thread could not complete while beforePage was running."
            );
            Assert.Contains("ROOM 1", Pdf.Text(File.ReadAllBytes(pdfPath)));
        }

        // --- Row 54 (LOW) ---

        [Fact]
        public void Row54_PdfFontSubset_NestedParensEscapedNewlineNamesAndComments_KeepGraphicsStateAccurate()
        {
            if (!File.Exists(Audit10OutputFixesTests.FontFile("arial.ttf")))
            {
                return;
            }

            byte[] ttf = File.ReadAllBytes(Audit10OutputFixesTests.FontFile("arial.ttf"));
            byte[] fontPayload = Audit10OutputFixesTests.ZlibCompress(ttf);
            string content = "BT /F1 12 Tf q /F2 12 Tf /My-q gs (Note (1) q) Tj (Line1\\\nq) Tj % q\n Q <0008> Tj ET";
            byte[] contentBytes = Audit10OutputFixesTests.ZlibCompress(Latin1.GetBytes(content));
            byte[] pdf = Audit10OutputFixesTests.BuildPdf(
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
                    (
                        4,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + contentBytes.Length + " /Filter /FlateDecode",
                            contentBytes
                        )
                    ),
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
                    (7, Latin1.GetBytes("<< /Type /FontDescriptor /FontName /AAAAAA+ArialMT /FontFile2 8 0 R >>")),
                    (
                        8,
                        Audit10OutputFixesTests.StreamObject(
                            "/Length " + fontPayload.Length + " /Length1 " + ttf.Length + " /Filter /FlateDecode",
                            fontPayload
                        )
                    ),
                    (10, Latin1.GetBytes("<< /Type /Font /Subtype /Type3 >>")),
                },
                1
            );

            byte[] subset = CadPdfFontSubset.Apply(pdf);

            Assert.NotSame(pdf, subset);
            Assert.Equal(9, Audit10OutputFixesTests.ReadMaxpGlyphCount(subset, 8));
        }

        // --- Row 55 (LOW) ---

        [Fact]
        public void Row55_PdfWriter_NullElementInPages_ThrowsArgumentException()
        {
            CadDocument doc = Audit10OutputFixesTests.SimpleLineDocument();
            string pdfPath = Path.Combine(_folder.FullPath, "null-page.pdf");

            Assert.Throws<ArgumentException>(() => CadPdfWriter.WritePages(pdfPath, doc, new CadPlotJob[] { null }));
        }

        // --- Row 56 (LOW) ---

        [Fact]
        public void Row56_PublishPdf_InvalidBoxOrSettingsOnSecondSheet_PrefixesMessageWithSheetNumber()
        {
            CadDocument doc = Audit10OutputFixesTests.SimpleLineDocument();
            string pdfPath = Path.Combine(_folder.FullPath, "sheet-prefix.pdf");
            var valid = new CadRemotePlotRequest { Layout = "Model", Fit = true };

            ArgumentException scaleAndFit = Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.PublishPdf(
                    pdfPath,
                    doc,
                    new[]
                    {
                        valid,
                        new CadRemotePlotRequest
                        {
                            Layout = "Model",
                            Scale = "1:50",
                            Fit = true,
                        },
                    }
                )
            );
            Assert.StartsWith("Sheet 2: ", scaleAndFit.Message, StringComparison.Ordinal);

            ArgumentException badBox = Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.PublishPdf(
                    pdfPath,
                    doc,
                    new[]
                    {
                        valid,
                        new CadRemotePlotRequest { Layout = "Model", Box = new[] { 0.0, 0.0 } },
                    }
                )
            );
            Assert.StartsWith("Sheet 2: ", badBox.Message, StringComparison.Ordinal);

            ArgumentException badPaper = Assert.Throws<ArgumentException>(() =>
                CadOutputJobs.PublishPdf(
                    pdfPath,
                    doc,
                    new[]
                    {
                        valid,
                        new CadRemotePlotRequest { Layout = "Model", Paper = "NO_SUCH_PAPER" },
                    }
                )
            );
            Assert.StartsWith("Sheet 2: ", badPaper.Message, StringComparison.Ordinal);
        }
    }
}
