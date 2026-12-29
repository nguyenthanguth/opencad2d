using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// JOIN and PEDIT Multiple Join of 10,000 lines, 200 zigzags of 50, end in a few seconds: each curve is handed only what
    /// could join it, where each handed all the rest took over half a minute.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class JoinManySpeedC59Tests
    {
        private static CadDocument Zigzags()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 10000; i++)
            {
                double x = i % 50;
                // Rows so spaced that no line of one lies along a line of another.
                double y = i / 50 * 5.137;
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y + i % 2, 0), new GeoPoint3(x + 1, y + (i + 1) % 2, 0))
                );
            }

            return CadDocument.From(database, "zigzags.dxf");
        }

        [Theory]
        [InlineData("JOIN")]
        [InlineData("PEDIT")]
        public void TenThousandLines_AreJoinedInSeconds(string command)
        {
            CadDocument document = Zigzags();
            CadCommandSession session = Session(document);
            string[] all = document.ModelSpace.Block.Select(e => e.Handle).ToArray();
            object[] inputs =
                command == "JOIN"
                    ? new object[] { "JOIN", all, Enter }
                    : new object[] { "PEDIT", "M", all, Enter, "Y", "J", "0", Enter };
            var watch = Stopwatch.StartNew();

            foreach (object input in inputs)
            {
                Run(session, input);
            }

            watch.Stop();

            Assert.Equal(200, document.ModelSpace.Block.Count(e => !e.IsErased));
            Assert.True(watch.Elapsed.TotalSeconds < 8.0, command + " took " + watch.Elapsed.TotalSeconds + " s.");
        }
    }
}
