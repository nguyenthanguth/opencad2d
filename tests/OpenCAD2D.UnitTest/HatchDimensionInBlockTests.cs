using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a dimension in a block bound where the block reference places them, as AutoCAD 2021 writes the loop
    /// (accoreconsole): a square of 200 with a dimension in it, inserted at (1000, 500), twice the size and turned 90, has
    /// its words about (720, 700), not about (100, 142) where the block has them.
    /// </summary>
    public sealed class HatchDimensionInBlockTests
    {
        [Theory]
        [InlineData("1", "0", 1050, 550, 1100, 641)]
        [InlineData("2", "90", 950, 550, 718, 700)]
        public void TheWordsAreAnIslandWhereTheReferencePlacesThem(
            string scale,
            string angle,
            double x,
            double y,
            double wordsX,
            double wordsY
        )
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "dim.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(0, 0), P(200, 200));
            Run(session, "DIMALIGNED", P(20, 100), P(180, 100), P(100, 140));
            string[] all = document.ModelSpace.Block.OfType<DxfEntity>().Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), all, Enter);
            Run(session, "-INSERT", "B", P(1000, 500), scale, scale, angle);

            Run(session, "-HATCH", P(x, y), Enter);

            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single();
            Assert.Equal(2, hatch.NumberOfLoops);
            var box = hatch.GetLoopAt(1).Curves.Cast<GeoLine3>().Select(c => c.StartPoint).ToList();
            Assert.InRange((box.Min(p => p.X) + box.Max(p => p.X)) / 2.0, wordsX - 3.0, wordsX + 3.0);
            Assert.InRange((box.Min(p => p.Y) + box.Max(p => p.Y)) / 2.0, wordsY - 3.0, wordsY + 3.0);
        }
    }
}
