using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Thousands of arrays at once: the list of the arrays of a space is written once for a command, not once an array. COPY
    /// of 4,000 rectangular arrays took 21 s and takes 3 s; ERASE of the paths of 2,000 path arrays, which keep their curve,
    /// took 10 s and takes 1 s.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ArrayManyCopiesTests
    {
        private static string[] Of<T>(CadDocument document)
            where T : DxfEntity =>
            document.ModelSpace.Block.OfType<T>().Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        private static CadCommandSession Start(out CadDocument document)
        {
            document = CadDocument.From(new DxfDatabase("AC1032"), "many.dxf");
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "1");
            return session;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void CopyOfThousandsOfArrays_ListsThemAtOnce()
        {
            CadCommandSession session = Start(out CadDocument document);
            Run(session, "ARRAYRECT", Of<DxfCircle>(document), Enter, "eXit");
            Run(session, "COPY", Of<DxfBlockReference>(document), Enter, P(0, 0), "A", "4000", P(20, 0), Enter);
            string[] arrays = Of<DxfBlockReference>(document);
            Assert.Equal(4000, arrays.Length);

            var watch = Stopwatch.StartNew();
            Run(session, "COPY", arrays, Enter, P(0, 0), P(0, 100), Enter);
            watch.Stop();

            arrays = Of<DxfBlockReference>(document);
            Assert.Equal(8000, arrays.Length);
            Assert.All(new[] { arrays[0], arrays[4000], arrays[7999] }, h =>
                Assert.NotNull(CadArrays.TryRead(document, h))
            );
            Assert.True(
                watch.ElapsedMilliseconds < 10000,
                "COPY of 4,000 arrays took " + watch.ElapsedMilliseconds + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void EraseOfThePathsOfThousandsOfArrays_ListsThemAtOnce()
        {
            CadCommandSession session = Start(out CadDocument document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "ARRAYPATH", Of<DxfCircle>(document), Enter, Of<DxfLine>(document), "eXit");
            string[] both = Of<DxfBlockReference>(document).Concat(Of<DxfLine>(document)).ToArray();
            Run(session, "COPY", both, Enter, P(0, 0), "A", "2000", P(0, 20), Enter);
            string[] arrays = Of<DxfBlockReference>(document);
            string[] paths = Of<DxfLine>(document);
            Assert.Equal(2000, arrays.Length);
            Assert.Equal(2000, paths.Length);

            var watch = Stopwatch.StartNew();
            Run(session, "ERASE", paths, Enter);
            watch.Stop();

            Assert.Empty(Of<DxfLine>(document));
            Assert.All(new[] { arrays[0], arrays[1000], arrays[1999] }, h =>
                Assert.NotNull(CadArrays.TryRead(document, h))
            );
            Assert.True(
                watch.ElapsedMilliseconds < 5000,
                "ERASE of 2,000 paths took " + watch.ElapsedMilliseconds + " ms"
            );
        }
    }
}
