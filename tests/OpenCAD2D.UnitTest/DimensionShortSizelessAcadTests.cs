using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Short dimensions with arrowheads that take no room and with DIMSOXD, as AutoCAD 2021 draws them: words of arial.ttf 2.5
    /// high, DIMASZ 2.5, DIMGAP 0.625 and DIMDEC 0.
    /// </summary>
    public class DimensionShortSizelessAcadTests
    {
        // A linear dimension of a length along y = 0 with its line at y = 15, its words put at x by DIMTEDIT where x is given.
        private static DxfDimension Drawn(
            double length,
            double? x,
            string block = null,
            Action<DxfDimStyleTableRecord> set = null
        )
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

            if (block != null)
            {
                Run(session, "DIMBLK", block);
            }

            Run(session, "DIMALIGNED", P(0, 0), P(length, 0), P(length / 2.0, 15));
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last();

            if (x.HasValue)
            {
                Run(session, "DIMTEDIT", new[] { dimension.Handle }, P(x.Value, 15));
            }

            return dimension;
        }

        private static double Words(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Single().Location.X;

        private static string Figure(double value) => Math.Round(value, 2).ToString(CultureInfo.InvariantCulture);

        // The pieces of the dimension line, each from its left to its right, in order: "-2.5..0 0..4".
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
        // Between the lines the words stay; hanging past one, on a line shorter than 6.25, both short lines are drawn.
        [InlineData("_SMALL", 4.0, 0.4, 0.4, "-2.5..0 0..4 4..6.5")]
        [InlineData("_ARCHTICK", 4.0, 1.2, 1.2, "-2.5..0 0..4 4..6.5")]
        [InlineData("_NONE", 6.2, 1.86, 1.86, "0..0.41 3.31..6.2")]
        // Past a line they are pushed by one arrowhead, the gap and half their width, as on a long dimension.
        [InlineData("_SMALL", 4.0, 4.5, 7.99, "0..4 4..6.5")]
        [InlineData("_OBLIQUE", 6.0, 6.5, 9.95, "0..6 6..8.5")]
        // Words that would take the whole line go to the middle and leave it whole.
        [InlineData("_NONE", 2.0, 0.6, 1.0, "0..2")]
        public void ArrowheadsThatTakeNoRoomLeaveWordsWhereAutoCadDoes(
            string block,
            double length,
            double x,
            double words,
            string lines
        )
        {
            DxfDimension dimension = Drawn(length, x, block);

            Assert.InRange(Words(dimension), words - 0.01, words + 0.01);
            Assert.Equal(lines, Lines(dimension));
        }

        [Theory]
        [InlineData("_NONE")]
        [InlineData("_ARCHTICK")]
        public void WordsPutPastAnEndUnderDimatfit0TurnSuchArrowheadsOutToo(string block)
        {
            DxfDimension dimension = Drawn(6.3, 12.3, block, s => s.Dimatfit = 0);

            Assert.Equal("-2.5..0 0..6.3 6.3..11.3", Lines(dimension));
        }

        [Theory]
        // DIMSOXD keeps words where they are put between the lines, and the line whole under them or one suppressed half.
        [InlineData(4.0, 1.0, false, false, "0..4")]
        [InlineData(4.0, null, false, true, "0..4")]
        [InlineData(8.0, null, true, true, "0..8")]
        // Words put past a line keep the arrowheads outside, under DIMTIX too.
        [InlineData(4.0, -6.0, true, false, "-5..-2.5 0..4 6.5..9")]
        public void DimsoxdOnAShortDimension(double length, double? x, bool dimtix, bool dimsd1, string lines)
        {
            DxfDimension dimension = Drawn(length, x, set: s =>
            {
                s.Dimsoxd = true;
                s.Dimtix = dimtix;
                s.Dimsd1 = dimsd1;
            });

            Assert.Equal(lines, Lines(dimension));
        }

        [Theory]
        // An angle of 17.2 degrees with its arc 10 out keeps its arc under DIMSOXD with one half suppressed, and under DIMTIX.
        [InlineData(false, true, false)]
        [InlineData(false, false, true)]
        [InlineData(true, false, false)]
        public void DimsoxdKeepsTheArcOfAnAngle(bool dimtix, bool dimsd1, bool dimsd2)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 0;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            style.Dimatfit = 0;
            style.Dimsoxd = true;
            style.Dimtix = dimtix;
            style.Dimsd1 = dimsd1;
            style.Dimsd2 = dimsd2;
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            double sweep = 0.3;

            Run(
                Session(document),
                "DIMANGULAR",
                Enter,
                P(0, 0),
                P(12, 0),
                P(12 * Math.Cos(sweep), 12 * Math.Sin(sweep)),
                P(10 * Math.Cos(sweep / 2), 10 * Math.Sin(sweep / 2))
            );

            DxfBlockTableRecord block = document.ModelSpace.Block.OfType<DxfDimension>().Last().DimBlock;
            Assert.Contains(block.OfType<DxfArc>(), a =>
                Math.Abs(a.StartAngle) < 1E-6 && Math.Abs(a.EndAngle - sweep) < 1E-6
            );
        }
    }
}
