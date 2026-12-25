using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The field a right, centre or decimal tab places is every word up to the next tab or the end of the paragraph, spaces
    /// and all, as the widths of MTEXT 2.5 high and 200 wide read in AutoCAD 2021 (group 42): "A", a tab and "Steel Beam"
    /// after a right stop at 125 (\pxtr50;) end at 125.
    /// </summary>
    public sealed class MTextTabFieldAcadTests
    {
        private static double Width(string contents)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "tabs.dxf");
            var mtext = new DxfMText
            {
                Location = GeoPoint3.Origin,
                TextHeight = 2.5,
                Width = 200.0,
                Contents = contents,
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            return document.LayoutOf(mtext).ActualWidth;
        }

        [Theory]
        [InlineData("\\pxtr50;A\tSteel Beam", 125.0, "", 1.0)]
        [InlineData("\\pxtr50;A\tSteel Beam   ", 125.0, "", 1.0)]
        [InlineData("\\pxtr50;A\tab \\S1/2; cd", 125.0, "", 1.0)]
        [InlineData("\\pxtr50;A\tSteel Beam\tz", 130.0, "z", 1.0)]
        [InlineData("\\pxtc50;A\tSteel Beam", 125.0, "Steel Beam", 0.5)]
        public void TheFieldAfterATabIsPlacedWhole(string contents, double stop, string after, double share)
        {
            double expected = stop + (after.Length == 0 ? 0.0 : share * Width(after));

            Assert.Equal(expected, Width(contents), 2);
        }

        // The point of the field stands on the stop, whatever words come before it, and a field with no point ends there
        // (within the last letter's side bearing).
        [Fact]
        public void ADecimalStopTakesTheFieldWhole()
        {
            Assert.Equal(Width("\\pxtd50;A\t12.5 mm"), Width("\\pxtd50;A\tSteel Beam 3.5 mm"), 2);
            Assert.InRange(Width("\\pxtd50;A\tone two three"), 124.5, 125.0);
        }
    }
}
