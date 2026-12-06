using System;
using System.IO;
using System.Security.Cryptography;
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
        public void Row29_ImageCache_AlphaPng_DecodesPremulPixelsIdenticalToMain()
        {
            string alphaPath = Path.Combine(_folder.FullPath, "alpha-" + Guid.NewGuid().ToString("N") + ".png");

            using (var bitmap = new SKBitmap(new SKImageInfo(64, 48, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                for (int y = 0; y < 48; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        bitmap.SetPixel(x, y, new SKColor((byte)(x * 4), (byte)(y * 5), 120, (byte)(40 + x * 3)));
                    }
                }

                using (SKImage source = SKImage.FromBitmap(bitmap))
                using (SKData png = source.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(alphaPath, png.ToArray());
                }
            }

            SKImage decoded = CadImageCache.Get(alphaPath, 904, true);

            Assert.NotNull(decoded);
            Assert.Equal(SKAlphaType.Premul, decoded.AlphaType);

            using (SKBitmap actual = SKBitmap.FromImage(decoded))
            using (SHA256 sha = SHA256.Create())
            {
                string prefix = BitConverter
                    .ToString(sha.ComputeHash(actual.Bytes))
                    .Replace("-", string.Empty)
                    .Substring(0, 16);
                Assert.Equal("E5E11AC61E5AEB94", prefix);
            }
        }

        [Fact]
        public void Row29_ImageCache_Large20MpJpeg_DecodesIdenticalToMain()
        {
            string jpegPath = Path.Combine(_folder.FullPath, "big20mp-" + Guid.NewGuid().ToString("N") + ".jpg");

            using (var huge = new SKBitmap(new SKImageInfo(5000, 4000, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                IntPtr px = huge.GetPixels();
                var row = new byte[5000 * 4];

                for (int y = 0; y < 4000; y++)
                {
                    for (int x = 0; x < 5000; x++)
                    {
                        row[x * 4] = (byte)(x * 7 + y);
                        row[x * 4 + 1] = (byte)(y * 3);
                        row[x * 4 + 2] = (byte)((x ^ y) & 255);
                        row[x * 4 + 3] = (byte)(64 + (x & 127));
                    }

                    System.Runtime.InteropServices.Marshal.Copy(row, 0, px + y * huge.RowBytes, row.Length);
                }

                using (SKImage source = SKImage.FromBitmap(huge))
                using (SKData jpeg = source.Encode(SKEncodedImageFormat.Jpeg, 90))
                {
                    File.WriteAllBytes(jpegPath, jpeg.ToArray());
                }
            }

            SKImage decoded = CadImageCache.Get(jpegPath, 906, true);

            Assert.NotNull(decoded);
            Assert.Equal(4472, decoded.Width);
            Assert.Equal(3577, decoded.Height);
            Assert.Equal(SKAlphaType.Premul, decoded.AlphaType);

            using (SKBitmap actual = SKBitmap.FromImage(decoded))
            using (SHA256 sha = SHA256.Create())
            {
                string prefix = BitConverter
                    .ToString(sha.ComputeHash(actual.Bytes))
                    .Replace("-", string.Empty)
                    .Substring(0, 16);
                Assert.Equal("8EAA3C37DD304940", prefix);
            }
        }

        [Fact]
        public async Task Row29_ImageCache_ConcurrentDecodesAndFailures_DoNotThrowInTrim()
        {
            string good = WriteTinyPng(Path.Combine(_folder.FullPath, "ok-" + Guid.NewGuid().ToString("N") + ".png"));
            string bad = Path.Combine(_folder.FullPath, "bad-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4 });

            Task[] workers = new Task[4];

            for (int w = 0; w < workers.Length; w++)
            {
                int worker = w;
                workers[w] = Task.Run(() =>
                {
                    for (int i = 0; i < 40; i++)
                    {
                        long stamp = 10000L + worker * 100L + i;
                        SKImage ok = CadImageCache.Get(good, stamp, true);
                        Assert.NotNull(ok);
                        SKImage fail = CadImageCache.Get(bad, stamp, true);
                        Assert.Null(fail);
                    }
                });
            }

            await Task.WhenAll(workers);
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

        private static byte[] Make1BitStripedPng(int width, int height, int whiteStartRow, int whiteEndRow)
        {
            int rowBytes = (width + 7) / 8;
            var blackRow = new byte[1 + rowBytes];
            var whiteRow = new byte[1 + rowBytes];

            for (int i = 1; i < whiteRow.Length; i++)
            {
                whiteRow[i] = 0xFF;
            }

            byte[] idat;

            using (var zlib = new MemoryStream())
            {
                zlib.WriteByte(0x78);
                zlib.WriteByte(0x01);
                uint a = 1;
                uint b = 0;

                void UpdateAdler(byte[] buf)
                {
                    for (int i = 0; i < buf.Length; i++)
                    {
                        a = (a + buf[i]) % 65521;
                        b = (b + a) % 65521;
                    }
                }

                using (
                    var deflate = new System.IO.Compression.DeflateStream(
                        zlib,
                        System.IO.Compression.CompressionLevel.Fastest,
                        leaveOpen: true
                    )
                )
                {
                    for (int y = 0; y < height; y++)
                    {
                        byte[] row = y >= whiteStartRow && y < whiteEndRow ? whiteRow : blackRow;
                        deflate.Write(row, 0, row.Length);
                        UpdateAdler(row);
                    }
                }

                uint adler = (b << 16) | a;
                zlib.WriteByte((byte)(adler >> 24));
                zlib.WriteByte((byte)(adler >> 16));
                zlib.WriteByte((byte)(adler >> 8));
                zlib.WriteByte((byte)adler);
                idat = zlib.ToArray();
            }

            using (var ms = new MemoryStream())
            {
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
                        foreach (byte v in buf)
                        {
                            crc ^= v;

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
                    1,
                    0,
                    0,
                    0,
                    0,
                };
                WriteChunk("IHDR", ihdr);
                WriteChunk("IDAT", idat);
                WriteChunk("IEND", Array.Empty<byte>());
                return ms.ToArray();
            }
        }

        [Fact]
        public void Row29_ImageCache_Real320MpPng_StreamsScanlinesIntoCadRasterSink()
        {
            // 20 000 x 16 000 = 320 MP (> MostRawPixels = 300 MP), 1-bit grayscale (~50 KB on disk).
            byte[] largePng = Make1BitStripedPng(20000, 16000, 6000, 10000);
            Assert.True(largePng.Length < 512 * 1024);
            string path = Path.Combine(_folder.FullPath, "large-320mp.png");
            File.WriteAllBytes(path, largePng);

            SKImage shrunk = CadImageCache.Get(path, 905, true);

            Assert.NotNull(shrunk);
            // CadRasterSink reduction = ceil(sqrt(320e6 / 16e6)) = 5 -> 4000 x 3200 (proves streaming scanlines ran, not 4472 x 3577 Skia resize).
            Assert.Equal(4000, shrunk.Width);
            Assert.Equal(3200, shrunk.Height);

            using (SKBitmap actual = SKBitmap.FromImage(shrunk))
            {
                SKColor topBlack = actual.GetPixel(100, 100);
                SKColor middleWhite = actual.GetPixel(100, 1600);
                Assert.Equal(0, topBlack.Red);
                Assert.Equal(0, topBlack.Green);
                Assert.Equal(0, topBlack.Blue);
                Assert.Equal(255, middleWhite.Red);
                Assert.Equal(255, middleWhite.Green);
                Assert.Equal(255, middleWhite.Blue);
            }
        }

        [Fact]
        public void Row29_ImageCache_ExtremeOversizedPngHeader_ReturnsNullWithoutOom()
        {
            byte[] bomb = MakePngWithDimensions(100000, 100000);
            string path = Path.Combine(_folder.FullPath, "bomb-100000.png");
            File.WriteAllBytes(path, bomb);

            SKImage fromFile = CadImageCache.Get(path, 903, true);
            SKImage fromOle = CadImageCache.Get("ole-bomb-100000-" + Guid.NewGuid().ToString("N"), bomb, true);

            Assert.Null(fromFile);
            Assert.Null(fromOle);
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

            Assert.Throws<InvalidOperationException>(() => CadPdfOutline.PageNumbers(Latin1.GetString(dagPdf)));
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

            // Reusing the same bookmark instance under two different parents (not a cycle) stays allowed.
            var shared = new CadPdfBookmark("Shared", 0);
            var p1 = new CadPdfBookmark("Group 1", -1);
            var p2 = new CadPdfBookmark("Group 2", -1);
            p1.Children.Add(shared);
            p2.Children.Add(shared);

            byte[] outlined = CadPdfOutline.Add(validPdf, new[] { p1, p2 }, 1);
            Assert.NotSame(validPdf, outlined);
            Pdf.AssertCrossReferencesPointAtTheirObjects(outlined);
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
