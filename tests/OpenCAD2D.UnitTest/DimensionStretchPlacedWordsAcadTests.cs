using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH of linear and aligned dimensions whose words were put by hand, as AutoCAD 2021 does it: a line 40 long with its
    /// line 10 up and the words put at 8 along it.
    /// </summary>
    public class DimensionStretchPlacedWordsAcadTests
    {
        private static DxfDimension Placed(out CadCommandSession session, bool aligned, int moves = 0)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimdec = 2;
            style.Dimzin = 0;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtmove = moves;
            StandardCurrent(document.Database);
            session = Session(document);

            if (aligned)
            {
                Run(session, "DIMALIGNED", P(0, 0), P(40, 30), P(10, 20));
            }
            else
            {
                Run(session, "DIMLINEAR", P(0, 0), P(40, 0), P(20, 10));
            }

            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(
                session,
                "DIMTEDIT",
                new[] { dimension.Handle },
                aligned ? P(8, 30)
                    : moves == 0 ? P(8, 10)
                    : P(8, 18)
            );
            return dimension;
        }

        private static void Stretch(
            CadCommandSession session,
            double x0,
            double y0,
            double x1,
            double y1,
            double dx,
            double dy
        ) => Run(session, "STRETCH", "C", P(x0, y0), P(x1, y1), Enter, P(0, 0), P(dx, dy));

        private static void Near(double x, double y, GeoPoint3 at)
        {
            Assert.InRange(at.X, x - 1E-3, x + 1E-3);
            Assert.InRange(at.Y, y - 1E-3, y + 1E-3);
        }

        [Theory]
        // One origin: the words stay, the line's end follows the origin.
        [InlineData(39, -1, 41, 1, 10, 0, 8, 10, 50, 10)]
        // The first origin taken 10 on: the words, left 2 before it, are pushed out to 2.5.
        [InlineData(-1, -1, 1, 1, 10, 0, 2.5, 10, 40, 10)]
        [InlineData(-1, -1, 41, 1, 10, 0, 2.5, 10, 50, 10)]
        // The second origin with its end of the line: the words go along.
        [InlineData(39, -1, 41, 11, 20, 0, 28, 10, 60, 10)]
        [InlineData(39, -1, 41, 11, 0, 5, 8, 15, 40, 15)]
        // Either end of the line alone.
        [InlineData(39, 9, 41, 11, 10, 5, 18, 15, 40, 15)]
        [InlineData(-1, 9, 1, 11, 10, 5, 18, 15, 40, 15)]
        // The middle of the line holds nothing.
        [InlineData(25, 9, 35, 11, 10, 5, 8, 10, 40, 10)]
        // The words' own point: the line goes with them.
        [InlineData(7, 9, 9, 10.5, 0, 5, 8, 15, 40, 15)]
        public void WordsPutByHandFollowStretchAsInAutoCad(
            double x0,
            double y0,
            double x1,
            double y1,
            double dx,
            double dy,
            double wordsX,
            double wordsY,
            double lineX,
            double lineY
        )
        {
            var dimension = (DxfRotatedDimension)Placed(out CadCommandSession session, false);

            Stretch(session, x0, y0, x1, y1, dx, dy);

            Near(wordsX, wordsY, dimension.TextPosition);
            Near(lineX, lineY, dimension.DimLinePoint);
            Assert.False(dimension.UsingDefaultTextPosition);
        }

        [Fact]
        public void TheLineOfAnAlignedDimensionRunsThroughTheWords()
        {
            var one = (DxfAlignedDimension)Placed(out CadCommandSession session, true);
            Stretch(session, 39, 29, 41, 31, 10, 0);
            Near(8, 30, one.TextPosition);
            Near(38.8824, 48.5294, one.DimLinePoint);

            var both = (DxfAlignedDimension)Placed(out session, true);
            Stretch(session, -1, -1, 41, 31, 10, 0);
            Near(18, 30, both.TextPosition);
            Near(38.48, 45.36, both.DimLinePoint);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void UnderDimtmove1And2OnlyTheWordsOwnPointMovesThem(int moves)
        {
            var dimension = (DxfRotatedDimension)Placed(out CadCommandSession session, false, moves);
            Stretch(session, 39, 9, 41, 11, 10, 5);
            Near(8, 18, dimension.TextPosition);
            Near(40, 15, dimension.DimLinePoint);

            var words = (DxfRotatedDimension)Placed(out session, false, moves);
            Stretch(session, 7, 17, 9, 19, 10, 5);
            Near(18, 23, words.TextPosition);
            Near(40, 10, words.DimLinePoint);
        }

        [Fact]
        public void OfAnAnnotativeDimensionTheLinesEndTakesTheCurrentScalesWords()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            document.Database.Cannoscale = "1:50";
            CadCommandSession session = Run(Session(document), "DIMLINEAR", P(0, 0), P(2000, 0), P(1000, 400));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Run(Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100"), Enter);
            document.Database.Cannoscale = "1:100";
            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, P(700, 900));

            // AutoCAD 2021: the window holds the end of the line of the current scale; its words move by the same 300.
            Run(Session(document), "STRETCH", "C", P(1900, 850), P(2100, 950), Enter, P(0, 0), P(0, 300));

            Near(700, 1200, CadCommands.ShownState(document, dimension).Words);
        }
    }
}
