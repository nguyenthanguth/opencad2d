using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The glyph subset of a PDF reads the content of a page a block at a time and holds neither the file nor a page as text
    /// (PB-13): a plot of 288 000 items has one page of 144 MB, and the subset took 1.85 seconds and allocated 1 990 MB to read it.
    /// The glyphs kept are the same whatever block the content is cut into, and what it allocates does not grow with the page.
    /// </summary>
    public class PdfSubsetBlocksTests
    {
        private static readonly Encoding Latin1 = Audit10OutputFixesTests.Latin1;

        /// <summary>The bytes of a content read as one block: what the subset reads a block at a time.</summary>
        private const int Block = 1 << 20;

        private static bool HasArial() => File.Exists(Audit10OutputFixesTests.FontFile("arial.ttf"));

        /// <summary>A PDF of one page in Arial, as SkiaSharp lays it out, whose content is the bytes given and whose font is whole.</summary>
        private static byte[] PdfOf(byte[] content)
        {
            byte[] ttf = File.ReadAllBytes(Audit10OutputFixesTests.FontFile("arial.ttf"));
            byte[] fontPayload = Audit10OutputFixesTests.ZlibCompress(ttf);
            byte[] contentPayload = Audit10OutputFixesTests.ZlibCompress(content);
            return Audit10OutputFixesTests.BuildPdf(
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
                            "/Length " + contentPayload.Length + " /Filter /FlateDecode",
                            contentPayload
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
        }

        /// <summary>Lines of path operators until the content is <paramref name="length"/> bytes long.</summary>
        private static void Pad(StringBuilder content, int length)
        {
            int i = 0;

            while (content.Length < length - 40)
            {
                content
                    .Append((i % 16).ToString(CultureInfo.InvariantCulture))
                    .Append('.')
                    .Append((i % 8).ToString(CultureInfo.InvariantCulture))
                    .Append(' ')
                    .Append((i % 16).ToString(CultureInfo.InvariantCulture))
                    .Append(" m ")
                    .Append((i % 16).ToString(CultureInfo.InvariantCulture))
                    .Append(' ')
                    .Append((i % 8).ToString(CultureInfo.InvariantCulture))
                    .Append(" l S\n");
                i++;
            }

            content.Append(' ', length - content.Length);
        }

        /// <summary>The glyphs whose outline the font of the PDF's object 8 keeps: the glyphs not empty in its glyf table.</summary>
        private static HashSet<int> KeptGlyphs(byte[] pdf)
        {
            string text = Latin1.GetString(pdf);
            int at = text.IndexOf("\n8 0 obj", StringComparison.Ordinal) + 1;
            int end = text.IndexOf("endobj", at, StringComparison.Ordinal);
            string body = text.Substring(at, end - at);
            int length = int.Parse(
                System.Text.RegularExpressions.Regex.Match(body, @"/Length (\d+)").Groups[1].Value,
                CultureInfo.InvariantCulture
            );
            int start = body.IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
            byte[] ttf;

            using (var input = new MemoryStream(pdf, at + start + 2, length - 2))
            using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                inflate.CopyTo(output);
                ttf = output.ToArray();
            }

            int U16(int p) => (ttf[p] << 8) | ttf[p + 1];
            int U32(int p) => (U16(p) << 16) | U16(p + 2);
            int tables = U16(4);
            int loca = 0;
            int maxp = 0;

            for (int i = 0; i < tables; i++)
            {
                string tag = Latin1.GetString(ttf, 12 + 16 * i, 4);
                int offset = U32(12 + 16 * i + 8);

                if (tag == "loca")
                {
                    loca = offset;
                }
                else if (tag == "maxp")
                {
                    maxp = offset;
                }
            }

            var kept = new HashSet<int>();
            int glyphs = U16(maxp + 4);

            for (int g = 0; g < glyphs; g++)
            {
                if (U32(loca + 4 * (g + 1)) > U32(loca + 4 * g))
                {
                    kept.Add(g);
                }
            }

            return kept;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(5)]
        [InlineData(7)]
        [InlineData(8)]
        [InlineData(9)]
        [InlineData(10)]
        [InlineData(12)]
        public void AShowCutByTheEndOfABlock_IsReadWhole_WhereverTheBlockEndsInIt(int bytesBeforeTheEnd)
        {
            if (!HasArial())
            {
                return;
            }

            // Glyph 36 at the start; glyph 0x45 (69, the letter b) in "<0045> Tj" begun so many bytes before the first block ends.
            var content = new StringBuilder("BT /F1 12 Tf <0024> Tj ET\n");
            Pad(content, Block - bytesBeforeTheEnd);
            content.Append("<0045> Tj\n");
            Pad(content, 2 * Block + 500);
            content.Append("BT /F1 12 Tf <0046> Tj ET\n");

            HashSet<int> kept = KeptGlyphs(CadPdfFontSubset.Apply(PdfOf(Latin1.GetBytes(content.ToString()))));

            Assert.Contains(0x24, kept);
            Assert.Contains(0x45, kept);
            Assert.Contains(0x46, kept);
        }

        [Fact]
        public void AContentOfManyBlocks_KeepsEveryGlyphItShows_AndOnlyThose()
        {
            if (!HasArial())
            {
                return;
            }

            var content = new StringBuilder("q BT /F1 12 Tf\n");
            var shown = new HashSet<int> { 0 };

            for (int block = 0; block < 6; block++)
            {
                Pad(content, (block + 1) * Block - 20);
                int glyph = 40 + 10 * block;
                shown.Add(glyph);
                content.Append("<").Append(glyph.ToString("X4", CultureInfo.InvariantCulture)).Append("> Tj\n");
            }

            content.Append("[<0050> -20 <0051>] TJ ET Q\n");
            shown.Add(0x50);
            shown.Add(0x51);

            HashSet<int> kept = KeptGlyphs(CadPdfFontSubset.Apply(PdfOf(Latin1.GetBytes(content.ToString()))));

            // Arial's glyphs 40 to 90 are plain letters with outlines, so the kept ones are exactly those shown (and glyph 0).
            foreach (int glyph in shown)
            {
                if (glyph != 0)
                {
                    Assert.Contains(glyph, kept);
                }
            }

            var others = new HashSet<int>(kept);
            others.ExceptWith(shown);
            Assert.True(others.Count <= 1, "Glyphs kept that no text shows: " + string.Join(", ", others));
        }

        [Fact]
        public void APdfOf12MegabytesOfContent_IsSubsetInALittleMemory()
        {
            if (!HasArial())
            {
                return;
            }

            var content = new StringBuilder("BT /F1 12 Tf <0024> Tj ET\n");
            Pad(content, 12 * 1024 * 1024);
            byte[] pdf = PdfOf(Latin1.GetBytes(content.ToString()));
            content = null;

            Assert.True(pdf.Length < 2 * 1024 * 1024, "The PDF is " + pdf.Length + " bytes.");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            byte[] subset = CadPdfFontSubset.Apply(pdf);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(subset.Length < pdf.Length / 2, "The font was not cut: " + subset.Length + " bytes.");

            // The font (0.9 MB, inflated and cut), a block of 1 MB and the file again are a few megabytes; the page of 12 MB was
            // made a string of 24 MB and every number of it another, 150 MB or more.
            Assert.True(
                allocated < 24L * 1024 * 1024,
                "Subsetting 12 MB of content allocated " + allocated / (1024 * 1024) + " MB."
            );
        }
    }
}
