using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Stacks against AutoCAD 2021 (accoreconsole, each exploded, 2026-12-28), words 2 high at (0, 0): how wide a half that
    /// starts with a space is, how high an underlined or overlined half, and where a stack stands after slanted letters.
    /// </summary>
    public sealed class MTextStackPlacesAcadTests
    {
        private static DxfDBText[] Exploded(string contents, string font)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = font;
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 2.0,
                Width = 60.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            // The SHX cases hold in AutoCAD's simplex.shx and in the built-in font a machine without it uses.
            Run(Session(document), "EXPLODE", new[] { document.FindEntity(mtext.Handle).Handle }, Enter);
            return All<DxfDBText>(document.ModelSpace).ToArray();
        }

        // AutoCAD's numbers were written to two places.
        private static void Near(double expected, double found) =>
            Assert.InRange(found, expected - 0.025, expected + 0.025);

        [Theory]
        // TrueType: as wide as the pen's move, or the ink where that reaches further (an f, an r), less the stack's gap.
        [InlineData(@"a\S^ 1;M", 3.78)]
        [InlineData(@"a\S^ i;M", 2.85)]
        [InlineData(@"a\S^ -;M", 3.16)]
        [InlineData(@"a\S^ f;M", 3.10)]
        [InlineData(@"a\S^ 111;M", 6.89)]
        [InlineData(@"a\S^ (1);M", 5.64)]
        public void AHalfStartingWithASpaceIsAsWideAsItsWords(string contents, double x)
        {
            Near(x, Exploded(contents, "arial.ttf").Single(t => t.TextString == "M").Position.X);
        }

        [Theory]
        // Slanted, as wide as unslanted and the lean of its tallest ink over the baseline: 2 by tan 15 for a 1, the dot's
        // own height for a full stop.
        [InlineData(@"{\Q15;a\S^ 1;}{\C1;M}", 4.73)]
        [InlineData(@"{\Q30;a\S^ 1;}{\C1;M}", 5.82)]
        [InlineData(@"{\Q15;a\S^ i;}{\C1;M}", 3.79)]
        [InlineData(@"{\Q15;a\S^ .;}{\C1;M}", 3.49)]
        public void ASlantedHalfStartingWithASpaceIsWiderByItsLean(string contents, double x)
        {
            Near(x, Exploded(contents, "arial.ttf").Single(t => t.TextString == "M").Position.X);
        }

        [Theory]
        // In an SHX font as wide as the pen's move less the gap, whatever the ink: the M stands where it does after the same
        // letters written plainly ("a\S^ 1;M" 2 high in AutoCAD's simplex.shx at 5.14).
        [InlineData("1")]
        [InlineData("l")]
        [InlineData("y")]
        [InlineData("f")]
        public void AnShxHalfStartingWithASpaceIsAsWideAsThePensMove(string word)
        {
            DxfDBText after = Exploded(@"a\S^ " + word + ";M", "simplex.shx").Single(t => t.TextString == "M");
            DxfDBText plain = Exploded("a " + word + @"{\C1;M}", "simplex.shx").Single(t => t.TextString == "M");

            Near(plain.Position.X, after.Position.X);
        }

        [Fact]
        public void AnShxHalfStartingWithASpaceIsAsHighAsItsInkAboveTheBaseline()
        {
            // The hyphen of an SHX font is a line 9/21 of the height up: the empty upper half stands that much higher.
            DxfDBText upper = Exploded(@"a\S^ -;M", "simplex.shx").Single(t => t.TextString.Length == 0);

            // Without that the empty half stands at -1.33; in AutoCAD's simplex.shx at -0.48.
            Assert.True(upper.Position.Y > -1.0, upper.Position.Y.ToString());
        }

        [Theory]
        // Underlined or overlined, a half is as high as its letters and its line: the line of words stands lower.
        [InlineData(@"\La\S2^3;b\l c", "arial.ttf", "%%Ua", -5.48)]
        [InlineData(@"\La\S2^ ;b\l c", "arial.ttf", "%%Ua", -3.47)]
        [InlineData(@"\La\S^3;b\l c", "arial.ttf", "%%Ua", -3.07)]
        [InlineData(@"\La\S2^;b\l c", "arial.ttf", "%%Ua", -3.07)]
        [InlineData(@"\Oa\S2^3;b\o c", "arial.ttf", "%%Oa", -5.50)]
        [InlineData(@"\Oa\S2^ ;b\o c", "arial.ttf", "%%Oa", -5.47)]
        [InlineData(@"\La\S2^3;b\l c", "simplex.shx", "%%Ua", -5.47)]
        [InlineData(@"\Oa\S2^ ;b\o c", "simplex.shx", "%%Oa", -5.47)]
        public void ALineOverOrUnderAStackCountsInItsHeight(string contents, string font, string words, double y)
        {
            Near(y, Exploded(contents, font).Single(t => t.TextString == words).Position.Y);
        }

        [Fact]
        public void TheUpperHalfOfAnUnderlinedStackStandsOverTheLineOfTheLower()
        {
            DxfDBText[] texts = Exploded(@"\La\S2^3;b\l c", "arial.ttf");

            Near(-2.41, texts.Single(t => t.TextString == "%%U2").Position.Y);
        }

        [Theory]
        // The pen goes past slanted TrueType letters before a stack, in the same run too: its halves stand 0.40 further.
        [InlineData(@"{\Q15;m\S2^3;} b", "2", 2.46)]
        [InlineData(@"{\Q15;m\S2^3;} b", " b", 4.54)]
        [InlineData(@"{\Q15;m\S2^3;n}{\C1;o}", "n", 4.54)]
        [InlineData(@"{\Q15;m\S2^3;n}{\C1;o}", "o", 6.49)]
        public void ASlantedRunBeforeAStackIsPassedByTheLean(string contents, string words, double x)
        {
            Near(x, Exploded(contents, "arial.ttf").Single(t => t.TextString == words).Position.X);
        }
    }
}
