using System;
using System.Linq;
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

        private static (double Width, double Height) Size(double column, string contents)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "tabs.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var mtext = new DxfMText
            {
                Location = GeoPoint3.Origin,
                TextHeight = 2.5,
                Width = column,
                Contents = contents,
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            mtext.TextStyle = document.Database.TextStyleTable["Standard"];
            return (document.LayoutOf(mtext).ActualWidth, document.LayoutOf(mtext).ActualHeight);
        }

        // A stop set past the width is passed over for the next of every four heights, 10: "Steel" 7.56 wide ends at 17.56 on
        // the first line, as AutoCAD 2021 gives the width.
        [Theory]
        [InlineData(36.0, "\\pxt15;\tSteel")]
        [InlineData(20.0, "\\pxtr15;\tSteel")]
        [InlineData(30.0, "\\pxtc15;\tSteel")]
        public void AStopPastTheWidthIsPassedOver(double column, string contents)
        {
            (double width, double height) = Size(column, contents);

            Assert.Equal(17.56, width, 1);
            Assert.InRange(height, 2.4, 2.7);
        }

        // A stop set on the width itself is passed over too: in a width of 40 a right stop at 40 (\pxtr16;) is not taken and
        // one of 41 takes it, as AutoCAD 2021 gives the widths.
        [Theory]
        [InlineData(40.0, "\\pxtr16;A\tSteel", 17.558)]
        [InlineData(41.0, "\\pxtr16;A\tSteel", 40.0)]
        [InlineData(20.0, "\\pxtr8;A\tSteel", 17.558)]
        [InlineData(20.0, "\\pxtr7.9;A\tSteel", 19.75)]
        [InlineData(20.0, "\\pxt8;A\twi", 13.051)]
        public void AStopOnTheWidthIsPassedOver(double column, string contents, double expected)
        {
            (double width, double height) = Size(column, contents);

            Assert.Equal(expected, width, 1);
            Assert.InRange(height, 2.4, 2.7);
        }

        // The word after a tab that starts its line goes to the next line where it does not fit, and with the stop itself past
        // the width the tab is left out. The lines the words stand on, the first nought, as EXPLODE of AutoCAD 2021 places them.
        [Theory]
        [InlineData(12.0, "\tSteel Beam and columns", "1 2 3 4")]
        [InlineData(20.0, "\tSteel Beam and columns", "0 1 2")]
        [InlineData(10.0, "\tA", "1")]
        [InlineData(9.0, "\tA", "0")]
        public void ATabThatStartsItsLineStaysAloneWhereTheWordDoesNotFit(double column, string contents, string rows)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "tabs.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var mtext = new DxfMText
            {
                Location = GeoPoint3.Origin,
                TextHeight = 2.5,
                Width = column,
                Contents = contents,
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            mtext.TextStyle = document.Database.TextStyleTable["Standard"];
            var session = new CadCommandSession(document);
            session.Feed("EXPLODE");
            session.FeedSelection(new[] { mtext.Handle });
            session.Enter();

            // The first line's baseline is 2.5 under the top, and the lines are 4.17 apart.
            Assert.Equal(
                rows,
                string.Join(
                    " ",
                    document
                        .Database.ModelSpace.OfType<DxfDBText>()
                        .Select(t => (int)Math.Round((-t.Position.Y - 2.5) / (2.5 * 5.0 / 3.0)))
                        .Distinct()
                        .OrderBy(row => row)
                )
            );
        }
    }
}
