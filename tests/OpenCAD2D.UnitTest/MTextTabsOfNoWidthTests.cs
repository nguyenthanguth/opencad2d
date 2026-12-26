using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>An MTEXT of width 0 takes no tab stops of its own, left, centred or right, as AutoCAD 2021 measures it.</summary>
    public class MTextTabsOfNoWidthTests
    {
        private static double Wide(string words, double width)
        {
            CadDocument document = Blank();
            var text = new DxfMText
            {
                Contents = words,
                Location = GeoPoint3.Origin,
                TextHeight = 2.5,
                Width = width,
            };
            document.Database.ModelSpace.AppendEntity(text);
            return document.LayoutOf(text).ActualWidth;
        }

        [Theory]
        [InlineData(@"\pxt8;")]
        [InlineData(@"\pxt50;")]
        [InlineData(@"\pxtr8;")]
        [InlineData(@"\pxtr50;")]
        [InlineData(@"\pxtc50;")]
        [InlineData(@"\pxtd8;")]
        [InlineData(@"\pxt20,r50,c80;")]
        public void AStopCountsOnlyWhereTheMTextHasAWidth(string stops)
        {
            Assert.Equal(Wide("A\tB", 0.0), Wide(stops + "A\tB", 0.0), 9);

            // A stop at 8 heights, 20, is taken in a box 100 wide.
            if (stops == @"\pxt8;")
            {
                Assert.True(Wide(stops + "A\tB", 100.0) > Wide("A\tB", 100.0) + 5.0);
            }
        }
    }
}
