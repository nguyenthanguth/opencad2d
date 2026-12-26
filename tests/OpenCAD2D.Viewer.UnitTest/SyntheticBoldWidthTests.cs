using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>A bold WPF makes of a family with no bold face keeps the regular advances, as AutoCAD 2021 has them.</summary>
    public sealed class SyntheticBoldWidthTests
    {
        [Theory]
        [InlineData("Impact")]
        [InlineData("impact.ttf")]
        public void ABoldTheSystemMakes_KeepsTheRegularAdvances(string family)
        {
            double regular = ViewerFonts.MeasureWidth(family, false, false, "Hamburgefonts");

            Assert.Equal(regular, ViewerFonts.MeasureWidth(family, true, false, "Hamburgefonts"), 6);
        }
    }
}
