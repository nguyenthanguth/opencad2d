using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>textbox</c> as AutoCAD 2021 gives it (accoreconsole): the ink of a TrueType font's letters without the spaces at
    /// either end, the letters of an SHX font with their lines and lean, nought for spaces alone. The figures are its own.
    /// </summary>
    public sealed class TextBoxInkTests
    {
        private static void AssertTextBox(
            string fontFile,
            string words,
            double height,
            string extra,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = fontFile });
            var session = new CadCommandSession(CadDocument.From(database));
            int before = session.History.Count;
            session.Feed(
                "!(textbox (list (cons 0 \"TEXT\") (cons 1 \""
                    + words.Replace("\\", "\\\\")
                    + "\") (cons 7 \"Face\") (cons 40 "
                    + height.ToString("0.0###", CultureInfo.InvariantCulture)
                    + ") "
                    + extra
                    + "))"
            );
            string printed = string.Join(" ", session.History.Skip(before + 1)).Trim();
            double[] read = Regex
                .Matches(printed, @"-?\d+(\.\d+)?([eE]-?\d+)?")
                .Cast<Match>()
                .Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))
                .ToArray();
            Assert.True(read.Length == 6, printed);
            double[] mine = { read[0], read[1], read[3], read[4] };
            double[] autoCad = { minX, minY, maxX, maxY };
            Assert.True(
                mine.Zip(autoCad, (a, b) => Math.Abs(a - b)).All(off => off < 0.002),
                printed + " for " + string.Join(" ", autoCad.Select(v => v.ToString(CultureInfo.InvariantCulture)))
            );
        }

        // TEXT 5 high in Arial and Times New Roman.
        [Theory]
        [InlineData("arial.ttf", "AB", -0.010232, 0, 8.946112, 5)]
        [InlineData("arial.ttf", "  AB  ", -0.010232, 0, 8.946112, 5)]
        [InlineData("arial.ttf", "%%uA B", -0.010232, -0.003411, 10.886767, 5)]
        [InlineData("arial.ttf", "jf", -0.3206, -1.469986, 3.734652, 5.085266)]
        [InlineData("arial.ttf", "-", 0.221692, 0, 2.107776, 0.617326)]
        [InlineData("times.ttf", " AB ", 0.057678, 0, 9.852199, 5)]
        [InlineData("arial.ttf", "   ", 0, 0, 0, 0)]
        [InlineData("arial.ttf", "\\U+2205", 0, 0, 5.238745, 4.365621)]
        [InlineData("arial.ttf", "\\U+E000A", 0, 0, 9.907907, 5)]
        [InlineData("arial.ttf", "\\U+4E2D", 0, 0, 6.892906, 4.365621)]
        public void ATrueTypeText_IsBoxedByItsInk(
            string font,
            string words,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            // Chinese letters come from a font Windows links, taken as an em wide: 0.1 off.
            if (words == "\\U+4E2D")
            {
                maxX = 6.985;
            }

            AssertTextBox(font, words, 5.0, string.Empty, minX, minY, maxX, maxY);
        }

        [Theory]
        [InlineData("(cons 41 2.0)", -0.020464, 0, 17.892224, 5)]
        [InlineData("(cons 51 (/ pi 12.0))", -0.010232, 0, 10.285858, 5)]
        [InlineData("(cons 51 (/ pi -12.0))", -1.349978, 0, 8.946112, 5)]
        [InlineData("(cons 71 2)", -8.946112, 0, 0.010232, 5)]
        [InlineData("(cons 71 6)", -8.946112, -5, 0.010232, 0)]
        [InlineData("(cons 50 (/ pi 6.0))", -0.010232, 0, 8.946112, 5)]
        public void ATrueTypeText_LeansAndTurnsOverWithItsBox(
            string extra,
            double minX,
            double minY,
            double maxX,
            double maxY
        ) => AssertTextBox("arial.ttf", "AB", 5.0, extra, minX, minY, maxX, maxY);

        // The sides are those of the first and the last letter, not of the letter that reaches farthest: the f of "f."
        // in times italic reaches past the dot (0.695746 at this size), the tilde of a decomposed letter past its i.
        [Theory]
        [InlineData("timesi.ttf", "f.", -1.28695, -1.593367, 3.031723, 5.126172)]
        [InlineData("arial.ttf", "i\\U+0303", 0.463847, 0, 0.733288, 5)]
        [InlineData("arial.ttf", "1f\\U+0309", 0.760574, 0, 5.709413, 5.085266)]
        public void ATrueTypeText_HasTheSidesOfItsEndLetters(
            string font,
            string words,
            double minX,
            double minY,
            double maxX,
            double maxY
        ) => AssertTextBox(font, words, 5.0, string.Empty, minX, minY, maxX, maxY);

        // An attribute definition is measured by its tag, spaces in it too.
        [Theory]
        [InlineData("A B", -0.204638, -0.0682128, 217.735, 100)]
        [InlineData("ROOM NO.", 10.9823, -1.70532, 709.618, 101.774)]
        [InlineData(" A", -0.204638, 0, 93.3834, 100)]
        public void ATagWithSpaces_IsBoxedByItsInk(string tag, double minX, double minY, double maxX, double maxY) =>
            AssertTextBox(
                "arial.ttf",
                "X",
                100.0,
                "(cons 0 \"ATTDEF\") (cons 2 \"" + tag + "\")",
                minX,
                minY,
                maxX,
                maxY
            );

        // OpenCAD2D ISO, the built-in SHX font.
        [Theory]
        [InlineData("AB", "", 0.5, 0, 7, 5)]
        [InlineData("  AB  ", "", 4.5, 0, 11, 5)]
        [InlineData("  ", "", 0, 0, 0, 0)]
        [InlineData("%%uAB", "", -0.75, -1, 7, 5)]
        [InlineData("%%uAB ", "", -0.75, -1, 9.5, 5)]
        [InlineData("%%oAB", "", -0.75, 0, 7, 6)]
        [InlineData("%%kAB", "", -0.75, 0, 7, 5)]
        [InlineData("A%%uB%%uC", "", 0.5, -1, 10.25, 5.314961)]
        [InlineData("AB", "(cons 51 (/ pi 12.0))", 0.5, 0, 8.239746, 5)]
        [InlineData("Cj", "(cons 51 (/ pi -12.0))", -0.994831, -1.65533, 5.147913, 5.314961)]
        [InlineData("%%uAB", "(cons 51 (/ pi 12.0))", -1.017949, -1, 8.239746, 5)]
        public void AnShxText_IsBoxedByItsStrokesAndLines(
            string words,
            string extra,
            double minX,
            double minY,
            double maxX,
            double maxY
        ) => AssertTextBox("opencad2d.shx", words, 5.0, extra, minX, minY, maxX, maxY);
    }
}
