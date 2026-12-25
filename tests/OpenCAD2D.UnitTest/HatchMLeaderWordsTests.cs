using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a multileader are a text island, as AutoCAD 2021 keeps a hatch clear of them (accoreconsole: two loops
    /// round a point of a square that holds one, the second the box of its words).
    /// </summary>
    public sealed class HatchMLeaderWordsTests
    {
        private static DxfHatch Hatched(bool inBlock)
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "OSMODE", "0");
            Run(session, "RECTANG", P(0, 0), P(200, 200));
            Run(session, "MLEADER", P(50, 50), P(100, 80), "HELLO");
            Assert.Single(document.ModelSpace.Block.OfType<DxfMLeader>());

            if (inBlock)
            {
                string[] all = document.ModelSpace.Block.OfType<DxfEntity>().Select(e => e.Handle).ToArray();
                Run(session, "-BLOCK", "B", P(0, 0), all, Enter);
                Run(session, "-INSERT", "B", P(1000, 0), "1", "1", "0");
            }

            Run(session, "-HATCH", P(inBlock ? 1010 : 10, 10), Enter);
            return document.ModelSpace.Block.OfType<DxfHatch>().Single();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheWordsAreAnIsland(bool inBlock)
        {
            DxfHatch hatch = Hatched(inBlock);

            Assert.Equal(2, hatch.NumberOfLoops);
            var words = hatch.GetLoopAt(1).Curves.Cast<GeoLine3>().Select(c => c.StartPoint).ToList();
            double left = inBlock ? 1000.0 : 0.0;
            Assert.InRange(words.Min(p => p.X), left + 90.0, left + 120.0);
            Assert.InRange(words.Min(p => p.Y), 70.0, 90.0);
        }
    }
}
