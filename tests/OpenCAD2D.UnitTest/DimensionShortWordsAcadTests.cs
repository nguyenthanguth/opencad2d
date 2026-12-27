using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words put by DIMTEDIT on a dimension too short for its two arrowheads, or past an extension line under DIMATFIT 0 and 1,
    /// under DIMSD1 and DIMSD2 too, as AutoCAD 2021 draws them: arrowheads and words of arial.ttf 2.5 high and DIMGAP 0.625,
    /// so that a line shorter than 6.25 is too short.
    /// </summary>
    public class DimensionShortWordsAcadTests
    {
        private static DxfDimension Edited(double length, double x, Action<DxfDimStyleTableRecord> set = null)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimdec = 0;
            style.Dimtad = 0;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimatfit = 3;
            style.Dimtofl = true;
            style.Dimtmove = 0;
            set?.Invoke(style);
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMALIGNED", P(0, 0), P(length, 0), P(length / 2.0, 15));
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last();
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, P(x, 15));
            return dimension;
        }

        private static double Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single().Location.X;

        private static string Figure(double value) => Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);

        // The pieces of the dimension line, each from its left to its right, in order: "-5..-2.5 0..5.25".
        private static string Lines(DxfDimension dimension) =>
            string.Join(
                " ",
                dimension
                    .DimBlock.OfType<DxfLine>()
                    .Where(l => Math.Abs(l.StartPoint.Y - 15.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 15.0) < 1E-6)
                    .Select(l =>
                        (From: Math.Min(l.StartPoint.X, l.EndPoint.X), To: Math.Max(l.StartPoint.X, l.EndPoint.X))
                    )
                    .OrderBy(s => s.From)
                    .ThenBy(s => s.To)
                    .Select(s => Figure(s.From) + ".." + Figure(s.To))
            );

        [Theory]
        // Too short: a point between the lines goes to the middle; one past a line to 2 x 2.5 + 0.625 + half of "5" past it.
        [InlineData(5.25, 0.4, 2.625)]
        [InlineData(5.25, 5.75, 11.704)]
        [InlineData(6.2, 0.4, 3.1)]
        // Long enough: between the lines it stays, past a line it goes to 2.5 + 0.625 + half of "6" past it.
        [InlineData(6.3, 6.8, 10.25)]
        [InlineData(7.0, 0.4, 0.4)]
        public void WordsOnAShortDimensionGoWhereAutoCadPutsThem(double length, double x, double words)
        {
            Assert.InRange(Words(Edited(length, x)), words - 2E-3, words + 2E-3);
        }

        [Fact]
        public void WordsPastAShortDimensionLeaveOnlyTheShortLinesOutsideAndTheLineBetween()
        {
            Assert.Equal("-5..-2.5 0..5.25 7.75..10.25", Lines(Edited(5.25, 5.75)));
        }

        [Fact]
        public void WordsInTheMiddleThatWouldBreakTheWholeLineLeaveItWhole()
        {
            Assert.Equal("-2..-1 0..2.25 3.25..4.25", Lines(Edited(2.25, 0.4, s => s.Dimasz = 1.0)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void WordsPutPastALongLineUnderDimatfit0Or1TurnTheArrowheadsOut(int fit)
        {
            Assert.Equal("-5..-2.5 0..15.25 17.75..20.25", Lines(Edited(15.25, 15.75, s => s.Dimatfit = (short)fit)));
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        public void WordsPutPastALongLineUnderDimatfit2Or3KeepTheArrowheadsIn(int fit)
        {
            Assert.Equal("2.5..12.75 15.25..17.75", Lines(Edited(15.25, 15.75, s => s.Dimatfit = (short)fit)));
        }

        // DIMSD1 with the words past the first line: one line from the other extension line on to them, and the short line of
        // the second arrowhead. DIMSD2 past the second line the same from the first.
        [Theory]
        [InlineData(true, -0.6, "-7.906..2 4.5..7")]
        [InlineData(false, 2.6, "-5..-2.5 0..9.906")]
        public void WordsPastTheSuppressedEndOfAShortDimensionKeepOneLineToThem(bool first, double x, string lines)
        {
            DxfDimension dimension = Edited(2.0, x, s =>
            {
                s.Dimtad = 1;
                s.Dimsd1 = first;
                s.Dimsd2 = !first;
            });

            Assert.Equal(lines, Lines(dimension));
        }
    }
}
