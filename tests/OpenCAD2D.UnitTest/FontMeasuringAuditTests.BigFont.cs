using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>(textbox)</c> in a style of a big font, as AutoCAD 2021 boxes it: an oblique angle leans the ink point by point, not
    /// the corners of the box (txt and gbcbig "AB" 100 high at 15 degrees ends at 188.9958, its box's corner at 193.462), and
    /// words under a %%u line are measured.
    /// </summary>
    public sealed partial class FontMeasuringAuditTests
    {
        /// <summary>A big font (height 8) of one letter, 中 (GBK D6D0): a stroke up from 0 to 8 at x = 2, the pen moved 4.</summary>
        private static byte[] BigFontWithOneStroke()
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 bigfont 1.0\r\n\x1A"));
            byte[][] shapes = { new byte[] { 0, 8, 2, 0 }, new byte[] { 2, 0x20, 1, 0x84, 2, 0x8C, 0x20, 0 } };
            int[] numbers = { 0, 0xD6D0 };
            U16(bytes, 8);
            U16(bytes, shapes.Length);
            U16(bytes, 1);
            U16(bytes, 0x81);
            U16(bytes, 0xFE);
            byte[][] records = shapes.Select(s => Encoding.ASCII.GetBytes("n\0").Concat(s).ToArray()).ToArray();
            int place = bytes.Count + (records.Length * 8);

            for (int i = 0; i < records.Length; i++)
            {
                U16(bytes, numbers[i]);
                U16(bytes, records[i].Length);
                U16(bytes, place & 0xFFFF);
                U16(bytes, place >> 16);
                place += records[i].Length;
            }

            return bytes.Concat(records.SelectMany(r => r)).ToArray();
        }

        private double[] BigFontTextBox(string words, string big, double oblique)
        {
            string path = _folder.Write("gbcbig.shx", BigFontWithOneStroke());
            var database = CadTemplate.CreateMetric();
            database.FontSearchPath =
                System.IO.Path.GetDirectoryName(path) + ";" + System.IO.Path.Combine(AppContext.BaseDirectory, "Fonts");
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "Face",
                    FileName = "opencad2d.shx",
                    BigFontFileName = big,
                }
            );
            var document = CadDocument.From(database);
            document.Fonts = new CadFonts(database.FontSearchPath.Split(';'), null, null);
            var session = new CadCommandSession(document);
            int before = session.History.Count;
            session.Feed(
                "!(textbox (list (cons 0 \"TEXT\") (cons 1 \""
                    + words.Replace("\\", "\\\\")
                    + "\") (cons 7 \"Face\") (cons 40 100.0) (cons 51 "
                    + oblique.ToString("R", CultureInfo.InvariantCulture)
                    + ")))"
            );
            string printed = string.Join(" ", session.History.Skip(before + 1));
            double[] read = Regex
                .Matches(printed, @"-?\d+(\.\d+)?([eE]-?\d+)?")
                .Cast<Match>()
                .Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))
                .ToArray();
            Assert.True(read.Length == 6, printed);
            return new[] { read[0], read[1], read[3], read[4] };
        }

        [Theory]
        [InlineData("V", 0.2617993877991494)]
        [InlineData("%%uAB", 0.0)]
        [InlineData("%%uAB", 0.2617993877991494)]
        public void WordsOfTheTextFontAreBoxedAsWithoutTheBigFont(string words, double oblique)
        {
            double[] plain = BigFontTextBox(words, string.Empty, oblique);
            double[] beside = BigFontTextBox(words, "gbcbig.shx", oblique);

            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(plain[i], beside[i], 3);
            }
        }

        [Fact]
        public void WordsWithALetterOfTheBigFontAreLeanedPointByPoint()
        {
            // "V" of the text font, then the letter of the big font: a stroke up from 0 to the cap height, 25 right of where the pen stood.
            double[] alone = BigFontTextBox("V", string.Empty, Math.PI / 12.0);
            double[] both = BigFontTextBox("V\\U+4E2D", "gbcbig.shx", Math.PI / 12.0);

            // The top of the stroke leans 100 tan 15 degrees to the right of its foot; V's own left side is as alone.
            double[] upright = BigFontTextBox("V\\U+4E2D", "gbcbig.shx", 0.0);
            Assert.Equal(alone[0], both[0], 3);
            Assert.Equal(upright[2] + (100.0 * Math.Tan(Math.PI / 12.0)), both[2], 3);
        }
    }
}
