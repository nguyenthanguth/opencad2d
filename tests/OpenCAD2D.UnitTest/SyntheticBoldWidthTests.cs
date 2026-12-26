using OpenCAD2D.Wpf;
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

        [Fact]
        public void ABoldFaceOfItsOwn_KeepsItsWiderAdvances()
        {
            double regular = SkiaCanvasRenderer.MeasureWidth("Arial", false, false, "Hamburgefonts");

            Assert.True(SkiaCanvasRenderer.MeasureWidth("Arial", true, false, "Hamburgefonts") > regular * 1.05);
        }
    }
}
