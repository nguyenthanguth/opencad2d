using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A bold the system makes of a family with no bold face: its advances are the regular ones, as AutoCAD 2021 keeps them
    /// ("Hamburgefonts" of Impact 10 high in MTEXT is 79.52 wide in bold and 79.69 without).
    /// </summary>
    public sealed class SyntheticBoldWidthTests
    {
        [Theory]
        [InlineData("Impact")]
        [InlineData("impact.ttf")]
        [InlineData("Lucida Console")]
        public void ABoldTheSystemMakes_KeepsTheRegularAdvances(string family)
        {
            double regular = SkiaCanvasRenderer.MeasureWidth(family, false, false, "Hamburgefonts");

            Assert.Equal(regular, SkiaCanvasRenderer.MeasureWidth(family, true, false, "Hamburgefonts"), 6);
        }

        // A variable font's bold is a face of its own, held by the same file as its regular one.
        [Theory]
        [InlineData("Bahnschrift")]
        [InlineData("Sitka Text")]
        public void ABoldInstanceOfAVariableFont_IsLeftAsItIs(string family)
        {
            SKTypeface bold = SkiaCanvasRenderer.DrawnFace(family, "Arial", true, false);

            Assert.False(SkiaCanvasRenderer.IsThickened(bold));
            Assert.True(bold.FontWeight >= (int)SKFontStyleWeight.SemiBold, bold.FontWeight.ToString());
        }

        // Impact has no italic face either: the slant the system makes must not be lost with its bold.
        [Theory]
        [InlineData("Impact")]
        [InlineData("Ink Free")]
        public void ABoldItalicTheSystemMakes_StaysSlanted(string family)
        {
            SKTypeface face = SkiaCanvasRenderer.DrawnFace(family, "Arial", true, true);

            Assert.True(SkiaCanvasRenderer.IsThickened(face));
            Assert.True(SkiaCanvasRenderer.SlantOf(face) < 0f);
        }

        // AutoCAD 2021's (textbox) of "Hamburgefonts" in Impact 10 high ends at 82.17 in bold italic and 80.02 in bold: the
        // regular advances under both.
        [Theory]
        [InlineData("Impact")]
        [InlineData("Ink Free")]
        [InlineData("Lucida Console")]
        public void ABoldItalicTheSystemMakes_KeepsTheRegularAdvances(string family)
        {
            double regular = SkiaCanvasRenderer.MeasureWidth(family, false, false, "Hamburgefonts");

            Assert.Equal(regular, SkiaCanvasRenderer.MeasureWidth(family, true, true, "Hamburgefonts"), 6);
        }

        // A letter Impact lacks is drawn from another face, in the look asked for and not that of the file opened again.
        [Fact]
        public void ALetterABoldItalicTheSystemMakesLacks_IsBoldItalicToo()
        {
            SKTypeface face = SkiaCanvasRenderer.DrawnFace("Impact", "Arial", true, true);
            SKTypeface other = Assert.Single(CadGlyphFallback.Runs(face, "\u4E2D")).Value;

            Assert.True(other.FontWeight >= (int)SKFontStyleWeight.SemiBold, other.FontWeight.ToString());
            Assert.NotEqual(SKFontStyleSlant.Upright, other.FontSlant);
        }

        [Fact]
        public void ABoldFaceOfItsOwn_KeepsItsWiderAdvances()
        {
            double regular = SkiaCanvasRenderer.MeasureWidth("Arial", false, false, "Hamburgefonts");

            Assert.True(SkiaCanvasRenderer.MeasureWidth("Arial", true, false, "Hamburgefonts") > regular * 1.05);
        }
    }
}
