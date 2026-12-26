using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Text typed decomposed (a base letter followed by its marks, as other systems write Vietnamese) is drawn in the presenter's
    /// own font as the composed letters it has: the circumflex, the breve and the horn are not question marks, and a tone stands
    /// over a capital where the composed letter has it.
    /// </summary>
    public class BuiltInFontDecomposedLettersTests
    {
        [Theory]
        [InlineData("Vi\u1EC7t Nam")]
        [InlineData("\u1EA4n \u0110\u1ED9 \u01AF\u1EDBc")]
        [InlineData("H\u00D2A B\u00CCNH \u0102N")]
        public void ADecomposedTextIsDrawnAsItsComposedText(string composed)
        {
            var fonts = new CadFonts(Array.Empty<string>(), CadFonts.BuiltInName, null);
            CadFontFace face = fonts.Resolve("opencad2d", null, null, null, out _);
            Assert.NotNull(face.Shx);

            List<double[]> expected = Drawn(face, composed, out double expectedWidth);
            List<double[]> actual = Drawn(face, composed.Normalize(NormalizationForm.FormD), out double width);

            Assert.Equal(expectedWidth, width, 9);
            Assert.Equal(expected.Count, actual.Count);
            Assert.Equal(expected.SelectMany(s => s), actual.SelectMany(s => s));
        }

        private static List<double[]> Drawn(CadFontFace face, string text, out double width) =>
            ShxText.Strokes(
                face,
                text,
                0.0,
                0.0,
                10.0,
                0.0,
                1.0,
                horizontal: 0,
                vertical: 0,
                oblique: 0.0,
                backward: false,
                descent: 2.0,
                out width,
                out _,
                out _,
                out _,
                out _,
                out _
            );
    }
}
