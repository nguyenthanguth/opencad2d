using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the jog of DIMJOGLINE is drawn, as AutoCAD 2021 places it: clear of the arrowheads and of the words, none where
    /// there is no room; and the empty line above \X with its alignment code. Words of arial.ttf 2.5 high, DIMASZ 2.5.
    /// </summary>
    public class DimensionJogPlaceAcadTests
    {
        private static (CadCommandSession Session, DxfDimension Dimension) Made(double length, short tad = 0)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimdec = 2;
            style.Dimzin = 8;
            style.Dimtad = tad;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMALIGNED", P(0, 0), P(length, 0), P(length / 2.0, 15));
            return (session, document.ModelSpace.Block.OfType<DxfDimension>().Last());
        }

        // The middle of the zigzag along the line; null where none is drawn.
        private static double? Jog(DxfDimension dimension)
        {
            double[] slanted = dimension
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased
                    && Math.Abs(l.StartPoint.Y - l.EndPoint.Y) > 0.1
                    && Math.Abs(l.StartPoint.X - l.EndPoint.X) > 0.1
                )
                .SelectMany(l => new[] { l.StartPoint.X, l.EndPoint.X })
                .ToArray();
            return slanted.Length == 0 ? (double?)null : (slanted.Min() + slanted.Max()) / 2.0;
        }

        [Theory]
        // A point an arrowhead and half the jog is not clear of is moved to 4.375; one on the words past them, to the side
        // of the first end.
        [InlineData(40.0, 39.9, 35.625)]
        [InlineData(40.0, 0.09, 4.375)]
        [InlineData(40.0, 18.62, 15.66)]
        public void AJogIsKeptClearOfTheArrowheadsAndTheWords(double length, double x, double at)
        {
            (CadCommandSession session, DxfDimension dimension) = Made(length);

            Run(session, "DIMJOGLINE", new[] { dimension.Handle }, P(x, 15));

            Assert.InRange(Jog(dimension).Value, at - 0.2, at + 0.2);
        }

        [Fact]
        public void EnterPutsTheJogBetweenTheFirstArrowheadAndTheWords()
        {
            (CadCommandSession session, DxfDimension dimension) = Made(40.0);

            Run(session, "DIMJOGLINE", new[] { dimension.Handle }, Enter);

            Assert.InRange(Jog(dimension).Value, 10.02 - 0.15, 10.02 + 0.15);
        }

        [Theory]
        [InlineData(7.15)]
        [InlineData(14.0)]
        public void ALineWithNoRoomDrawsNoJog(double length)
        {
            (CadCommandSession session, DxfDimension dimension) = Made(length);

            Run(session, "DIMJOGLINE", new[] { dimension.Handle }, Enter);

            Assert.Null(Jog(dimension));
        }

        [Fact]
        public void AnEmptyLineAboveTheDimensionLineHasItsAlignmentCode()
        {
            (CadCommandSession session, DxfDimension dimension) = Made(40.0);

            Run(session, "DIMEDIT", "N", "\\Xbelow", new[] { dimension.Handle }, Enter);

            Assert.Equal(
                new[] { "\\A1;", "\\A1;below" },
                dimension.DimBlock.OfType<DxfMText>().Where(t => !t.IsErased).Select(t => t.Contents)
            );
        }
    }
}
