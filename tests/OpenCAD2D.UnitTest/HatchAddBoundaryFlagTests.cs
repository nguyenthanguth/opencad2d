using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The path type flags -HATCHEDIT ADd boundaries gives its loops, as AutoCAD 2021 does (accoreconsole): a circle selected
    /// inside the square hatched is outermost (16), one outside it external (1), a square round it external and the old outer
    /// loop outermost; a point picked in a circle inside is flagged 22.
    /// </summary>
    public sealed class HatchAddBoundaryFlagTests
    {
        private static DxfPolyline Square(double min, double max)
        {
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(min, min), 0.0, 0.0, 0.0);
            square.AddVertexAt(1, new GeoPoint2(max, min), 0.0, 0.0, 0.0);
            square.AddVertexAt(2, new GeoPoint2(max, max), 0.0, 0.0, 0.0);
            square.AddVertexAt(3, new GeoPoint2(min, max), 0.0, 0.0, 0.0);
            square.Closed = true;
            return square;
        }

        private static int[] Flags(DxfHatch hatch) =>
            Enumerable.Range(0, hatch.NumberOfLoops).Select(i => (int)hatch.LoopTypeAt(i)).ToArray();

        /// <summary>A hatch of the square 0 to 100, then ADd boundaries with what <paramref name="add"/> picks, or all made by <paramref name="draw"/> selected.</summary>
        private static int[] Added(object[][] draw, params object[] add)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(Square(0, 100));
            CadDocument document = CadDocument.From(database, "add.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "OSMODE", "0");
            Run(session, "-HATCH", P(10, 10), Enter);
            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            int before = document.ModelSpace.Block.OfType<DxfEntity>().Count();

            foreach (object[] command in draw)
            {
                Run(session, command);
            }

            string[] drawn = document.ModelSpace.Block.OfType<DxfEntity>().Skip(before).Select(e => e.Handle).ToArray();
            object[] inputs = add.Length > 0 ? add : new object[] { "Select objects", drawn, Enter };
            Run(
                session,
                new object[] { "-HATCHEDIT", new[] { hatch.Handle }, "ADd boundaries" }
                    .Concat(inputs)
                    .Append(Enter)
                    .ToArray()
            );
            return Flags(hatch);
        }

        private static object[] Circle(double x, double y, double radius) =>
            new object[] { "CIRCLE", P(x, y), radius.ToString(CultureInfo.InvariantCulture) };

        private static object[] Rectangle(double min, double max) =>
            new object[] { "RECTANG", P(min, min), P(max, max) };

        [Theory]
        [InlineData(50, 16)]
        [InlineData(200, 1)]
        [InlineData(100, 1)]
        public void ACircleSelected_IsOutermostInsideAndExternalOutsideOrAcross(double x, int flag)
        {
            Assert.Equal(new[] { 7, flag }, Added(new[] { Circle(x, 50, 15) }));
        }

        [Fact]
        public void TwoNestedSelected_AreOutermostAndNeither()
        {
            Assert.Equal(new[] { 7, 16, 0 }, Added(new[] { Rectangle(20, 80), Circle(50, 50, 10) }));
        }

        [Fact]
        public void ASquareSelectedRoundTheHatch_TakesTheExternalFlag()
        {
            Assert.Equal(new[] { 22, 1 }, Added(new[] { Rectangle(-50, 150) }));
        }

        [Fact]
        public void APointPickedInACircleInside_IsFlagged22()
        {
            Assert.Equal(new[] { 7, 22 }, Added(new[] { Circle(50, 50, 15) }, P(50, 50)));
        }
    }
}
