using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The grips of an aligned or linear dimension, as AutoCAD 2021 (accoreconsole, 2026-12-27) leaves it: a dimension of
    /// (0, 0) to (60, 0) with its line at 20, an origin or an end of the line dragged, with the words at their place or put
    /// by hand.
    /// </summary>
    public sealed class DimensionLinearGripAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfDimension Made(string tmove, GeoPoint2? words, bool linear, out CadDocument document)
        {
            document = Blank();
            CadCommandSession session = Run(Session(document), "DIMTMOVE", tmove);

            if (linear)
            {
                Run(session, "DIMLINEAR", P(0, 0), P(60, 0), P(30, 20));
            }
            else
            {
                Run(session, "DIMALIGNED", P(0, 0), P(60, 0), P(30, 20));
            }

            DxfDimension made = document.ModelSpace.Block.OfType<DxfDimension>().Single();

            if (words.HasValue)
            {
                Run(session, "DIMTEDIT", new[] { made.Handle }, words.Value);
            }

            return made;
        }

        private static void Drag(CadDocument document, DxfDimension made, int grip, double x, double y) =>
            Assert.True(CadGrips.Drag(document, made.Handle, grip, P(x, y)).Succeeded);

        private static void Near(double x, double y, GeoPoint3 at)
        {
            Assert.InRange(at.X, x - 1e-3, x + 1e-3);
            Assert.InRange(at.Y, y - 1e-3, y + 1e-3);
        }

        private static GeoPoint3 LineAt(DxfDimension made) =>
            made is DxfAlignedDimension aligned ? aligned.DimLinePoint : ((DxfRotatedDimension)made).DimLinePoint;

        [Fact]
        public void AnOriginDragged_KeepsTheLineThroughItsOldPoint()
        {
            DxfDimension made = Made("0", null, false, out CadDocument document);
            Drag(document, made, 1, 70, 25);
            Near(70.4525, 23.733, LineAt(made));
        }

        [Theory]
        [InlineData("0", 65.362, 37.9864)]
        [InlineData("1", 70.4525, 23.733)]
        [InlineData("2", 70.4525, 23.733)]
        public void AnOriginDragged_WithWordsPutByHand_LeavesThem_AndUnderTmove0TakesTheLineThroughThem(
            string tmove,
            double x,
            double y
        )
        {
            DxfDimension made = Made(tmove, P(15, 20), false, out CadDocument document);
            Drag(document, made, 1, 70, 25);
            Near(x, y, LineAt(made));
            Near(15, 20, made.TextPosition);
        }

        [Theory]
        [InlineData(false, "0", 20, 30)]
        [InlineData(false, "1", 15, 20)]
        [InlineData(false, "2", 15, 20)]
        [InlineData(true, "0", 20, 30)]
        [InlineData(true, "2", 15, 20)]
        public void AnEndOfTheLineDragged_TakesHandPlacedWordsTheWholeWayUnderTmove0Only(
            bool linear,
            string tmove,
            double x,
            double y
        )
        {
            DxfDimension made = Made(tmove, P(15, 20), linear, out CadDocument document);
            Drag(document, made, 2, 5, 30);
            Near(60, 30, LineAt(made));
            Near(x, y, made.TextPosition);
        }

        [Fact]
        public void BothEndsOfTheLineDraggedTogether_TakeTheWordsOnce()
        {
            DxfDimension made = Made("0", P(15, 20), false, out CadDocument document);
            Assert.True(CadGrips.DragMany(document, made.Handle, new[] { 2, 3 }, new GeoVector2(5, 10)).Succeeded);
            Near(20, 30, made.TextPosition);
        }
    }
}
