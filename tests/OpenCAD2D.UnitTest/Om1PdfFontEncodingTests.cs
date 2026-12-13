using System.Collections.Generic;
using System.Linq;
using GeometryHelper.UnitTest.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The characters of an embedded TrueType font that is not symbolic: a code with no Encoding in the font reads as WinAnsi
    /// (0x80 is the euro sign), and a Differences list names letters by their Adobe Glyph List names (/Oslash, /eacute).
    /// </summary>
    public class Om1PdfFontEncodingTests
    {
        /// <summary>The record in <c>glyf</c> of one triangle: (0, 0), (600, 0), (300, 700), all on the curve.</summary>
        private static byte[] Triangle()
        {
            var bytes = new List<byte>();

            void Short(int v)
            {
                bytes.Add((byte)(v >> 8));
                bytes.Add((byte)v);
            }

            Short(1);
            Short(0);
            Short(0);
            Short(600);
            Short(700);
            Short(2);
            Short(0);
            bytes.AddRange(new byte[] { 1, 1, 1 });
            Short(0);
            Short(600);
            Short(-300);
            Short(0);
            Short(0);
            Short(700);
            return bytes.ToArray();
        }

        /// <summary>A page that shows the code 0x80 in a simple non-symbolic font of the letter Ø (U+00D8) and, where asked, the euro sign (U+20AC), each a triangle.</summary>
        private static PdfScene Show(string encoding, bool euro)
        {
            List<TrueTypeFile.Letter> letters = TrueTypeFile.Letters();
            if (euro)
            {
                letters.Add(new TrueTypeFile.Letter(0x20AC, 600, 0, 0, 600, 700));
            }

            foreach (TrueTypeFile.Letter letter in letters.Where(l => l.Number == 0xD8 || l.Number == 0x20AC))
            {
                letter.Record = Triangle();
            }

            byte[] font = TrueTypeFile.Font(letters);
            var file = new PdfTestFile();
            int program = file.AddStream("/Length1 " + font.Length, font);
            int descriptor = file.Add(
                "<< /Type /FontDescriptor /FontName /AAAAAA+Test /Flags 32 /FontFile2 " + program + " 0 R >>"
            );
            int simple = file.Add(
                "<< /Type /Font /Subtype /TrueType /BaseFont /AAAAAA+Test /FirstChar 128 /LastChar 128 /Widths [600] "
                    + encoding
                    + " /FontDescriptor "
                    + descriptor
                    + " 0 R >>"
            );
            file.Page("BT /F1 10 Tf 20 30 Td <80> Tj ET", "/Font << /F1 " + simple + " 0 R >>", out int root);
            return PdfDocument.Open(file.Build(root)).Scene(1);
        }

        [Fact]
        public void TheCode80OfANonSymbolicFontWithNoEncoding_IsTheEuroSign()
        {
            PdfScene scene = Show(string.Empty, euro: true);

            Assert.IsType<PdfFill>(Assert.Single(scene.Items));
        }

        [Fact]
        public void ADifferencesEntryNamingOslash_DrawsTheLetterOWithAStroke()
        {
            PdfScene scene = Show(
                "/Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [128 /Oslash] >>",
                euro: false
            );

            Assert.IsType<PdfFill>(Assert.Single(scene.Items));
        }
    }
}
