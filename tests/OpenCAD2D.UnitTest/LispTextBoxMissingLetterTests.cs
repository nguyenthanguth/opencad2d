using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary><c>textbox</c> of words the drawing's font entities do not measure: a font of symbols, a letter the font lacks.</summary>
    public sealed class LispTextBoxMissingLetterTests
    {
        private static string TextBox(string fontFile, string elist)
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = fontFile });
            var session = new CadCommandSession(CadDocument.From(database));
            int before = session.History.Count;
            session.Feed("!(textbox (list " + elist + " (cons 7 \"Face\") (cons 40 100.0)))");
            return string.Join(" ", session.History.Skip(before + 1)).Trim();
        }

        private static void AssertBox(string printed, double minX, double minY, double maxX, double maxY)
        {
            double[] read = Regex
                .Matches(printed, @"-?\d+(\.\d+)?")
                .Cast<Match>()
                .Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))
                .ToArray();
            Assert.True(read.Length == 6, printed);
            Assert.InRange(read[0], minX - 0.1, minX + 0.1);
            Assert.InRange(read[1], minY - 0.1, minY + 0.1);
            Assert.InRange(read[3], maxX - 0.1, maxX + 0.1);
            Assert.InRange(read[4], maxY - 0.1, maxY + 0.1);
        }

        // AutoCAD 2021 (accoreconsole): TEXT 100 high in wingding.ttf.
        [Theory]
        [InlineData("%%c40", 10.8479, -24.6259, 344.514, 92.2693)]
        [InlineData("%%c", 10.8479, 0.0, 90.7107, 92.2693)]
        [InlineData("A", 10.7855, -1.5586, 64.3392, 100.0)]
        public void AFontOfSymbols_GivesAutoCadsBox(string words, double x0, double y0, double x1, double y1) =>
            AssertBox(TextBox("wingding.ttf", "(cons 0 \"TEXT\") (cons 1 \"" + words + "\")"), x0, y0, x1, y1);

        [Fact]
        public void AnAttributeDefinitionInAFontOfSymbols_IsMeasuredByItsTag() =>
            AssertBox(TextBox("wingding.ttf", "(cons 0 \"ATTDEF\") (cons 2 \"A\")"), 10.7855, -1.5586, 64.3392, 100.0);

        // The figures of before the fallback: a tag holds no space, and setting one on a copy of the definition throws.
        [Theory]
        [InlineData("A B", -0.204638, -0.0682128, 225.171, 100.0)]
        [InlineData("ROOM NO.", 0.0, -1.70532, 721.76, 101.774)]
        [InlineData(" A", 0.0, -0.0682128, 132.196, 100.0)]
        public void AnAttributeDefinitionWhoseTagHasASpace_IsStillMeasured(
            string tag,
            double x0,
            double y0,
            double x1,
            double y1
        ) => AssertBox(TextBox("arial.ttf", "(cons 0 \"ATTDEF\") (cons 2 \"" + tag + "\")"), x0, y0, x1, y1);

        [Fact]
        public void SuchADefinitionInAFontOfSymbols_IsMeasuredToo() =>
            Assert.StartsWith("((", TextBox("wingding.ttf", "(cons 0 \"ATTDEF\") (cons 2 \"A B\")"));

        // A TrueType font that is not found: a box guessed from the height and the count of letters.
        [Fact]
        public void ATrueTypeFontThatIsNotFound_GivesAGuessedBox() =>
            AssertBox(TextBox("nofont.ttf", "(cons 0 \"TEXT\") (cons 1 \"abc\")"), 0.0, 0.0, 180.0, 100.0);

        // AutoCAD 2021 gives a box here, (0 0)-(104.775 87.3124) of the letter it takes from another font.
        [Theory]
        [InlineData("arial.ttf", "\\\\U+2205")]
        [InlineData("symbol.ttf", "%%c40")]
        public void ALetterTheFontLacks_StillGivesABox(string fontFile, string words) =>
            Assert.StartsWith("((", TextBox(fontFile, "(cons 0 \"TEXT\") (cons 1 \"" + words + "\")"));
    }
}
