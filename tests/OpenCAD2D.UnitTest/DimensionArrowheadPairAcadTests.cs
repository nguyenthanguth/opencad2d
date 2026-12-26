using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Linear dimensions with two arrowheads of their own (DIMSAH), one of which takes no room (Dot small, None, the ticks),
    /// as AutoCAD 2021 drew them in accoreconsole with DIMASZ 2.5: the words are centred between the backs of the heads, and
    /// the lines of words and heads outside start at the extension line where the head there takes no room.
    /// </summary>
    public class DimensionArrowheadPairAcadTests
    {
        private static DxfDimension Drawn(string first, string second, double length)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimsah = true;
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMBLK1", first, "DIMBLK2", second);
            Run(session, "DIMLINEAR", "0,0", FormattableString.Invariant($"{length},0"), "H", "1,8");
            return document.ModelSpace.Block.OfType<DxfDimension>().Single();
        }

        private static double Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single().Location.X;

        private static void Line(DxfDimension dimension, double from, double to) =>
            Assert.Contains(dimension.DimBlock.OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.Y - 8) < 1E-6
                && Math.Abs(Math.Min(l.StartPoint.X, l.EndPoint.X) - from) < 1E-6
                && Math.Abs(Math.Max(l.StartPoint.X, l.EndPoint.X) - to) < 1E-6
            );

        [Theory]
        [InlineData(".", "_DOTSMALL", 23.75)]
        [InlineData("_DOTSMALL", ".", 21.25)]
        [InlineData(".", "_NONE", 23.75)]
        [InlineData("_DOTSMALL", "_NONE", 22.5)]
        [InlineData(".", ".", 22.5)]
        public void TheWordsAreCentredBetweenTheBacksOfTheHeads(string first, string second, double x) =>
            Assert.Equal(x, Words(Drawn(first, second, 45.0)), 6);

        [Theory]
        [InlineData(".", "_DOTSMALL", 2.0)]
        [InlineData("_OPEN30", "_NONE", 2.0)]
        public void TheLineOfWordsOutsideStartsAtTheExtensionLineOfAHeadThatTakesNoRoom(
            string first,
            string second,
            double from
        ) =>
            Assert.Contains(Drawn(first, second, 2.0).DimBlock.OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.Y - 8) < 1E-6 && Math.Abs(Math.Min(l.StartPoint.X, l.EndPoint.X) - from) < 1E-6
            );

        [Fact]
        public void TheLineOfAHeadOutsideThatTakesNoRoomStartsAtItsExtensionLine() =>
            Line(Drawn("_DOTSMALL", ".", 2.0), -2.5, 0.0);

        [Fact]
        public void TwoDotsStandTheirWordsOutsideAsFarOutAsTwoTicks() =>
            Assert.Equal(Words(Drawn("_OBLIQUE", "_OBLIQUE", 2.0)), Words(Drawn("_DOTSMALL", "_DOTSMALL", 2.0)), 6);
    }
}
