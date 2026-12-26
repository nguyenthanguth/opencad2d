using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>EXOFFSET of thousands of objects: the duplicates are looked for among those of one box alone.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ExpressExOffsetSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void TwoThousandLinesAreOffsetWithoutComparingEachWithAll()
        {
            CadDocument document = Blank();
            DxfLine[] lines = Enumerable
                .Range(0, 2000)
                .Select(i => new DxfLine(new GeoPoint3(0, i * 20, 0), new GeoPoint3(100, i * 20, 0)))
                .ToArray();
            document.ApplyEdit("draw", null, s =>
            {
                foreach (DxfLine line in lines)
                {
                    s.Append(document.ModelSpace, line);
                }
            });
            CadCommandSession session = Session(document);
            Run(session, "EXOFFSET", "5", lines.Select(l => l.Handle).ToArray(), Enter);
            var watch = Stopwatch.StartNew();

            for (int i = 0; i < lines.Length; i++)
            {
                session.Feed(new GeoPoint2(50, 1e7));
            }

            // 16 s when each offset ran OVERKILL over every copy made before it.
            Assert.Equal(4000, document.Database.ModelSpace.Count());
            Assert.True(watch.Elapsed.TotalSeconds < 8.0, "Took " + watch.Elapsed);
        }
    }
}
