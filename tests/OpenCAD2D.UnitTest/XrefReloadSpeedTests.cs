using System;
using System.Diagnostics;
using System.IO;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Reloading an external reference that has lost layers, and purging layers, in a drawing of 200 000 lines: the layers are
    /// erased together, the drawing read once for them all and not twice for each (300 stale layers took 44.8 s when each was
    /// erased in its turn, and a purge of 300 unused layers as long).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class XrefReloadSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefreloadspeed-" + Guid.NewGuid().ToString("N")
        );

        public XrefReloadSpeedTests(ITestOutputHelper output)
        {
            _output = output;
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        /// <summary>grid.dxf with the layers L0 to L(count - 1), written again with only L0 where <paramref name="count"/> is 1.</summary>
        private string Grid(int count, int stamp)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int k = 0; k < count; k++)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" + k });
            }

            string path = Path.Combine(_folder, "xref", "grid.dxf");
            database.Save(path);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(stamp));
            return path;
        }

        [Theory]
        [InlineData(300)]
        [InlineData(30)]
        [Trait("Category", "Timing")]
        public void ReloadingAReferenceThatLostLayers_WalksTheDrawingOnce_NotOnceForEachLayer(int stale)
        {
            string grid = Grid(stale + 1, 1);
            DxfDatabase plan = CadTemplate.CreateMetric();
            var random = new Random(7);

            for (int i = 0; i < 200000; i++)
            {
                double x = random.NextDouble() * 100000;
                plan.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, i, 0), new GeoPoint3(x + 50, i + 10, 0)) { Layer = "0" }
                );
            }

            string path = Path.Combine(_folder, "plans", "host.dxf");
            plan.Save(path);
            CadDocument document = CadDocument.Open(path);
            Run(Session(document), "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            Assert.True(document.Database.LayerTable.Has("grid|L" + stale));

            Grid(1, 2);
            CadCommandSession session = Session(document);

            var watch = Stopwatch.StartNew();
            Run(session, "-XREF", "R", "grid");
            double ms = watch.Elapsed.TotalMilliseconds;

            _output.WriteLine(
                "-XREF Reload of a grid that lost "
                    + stale
                    + " layers, in a drawing of 200 000 lines: "
                    + ms.ToString("0")
                    + " ms"
            );
            Assert.False(document.Database.LayerTable.Has("grid|L" + stale));
            Assert.True(document.Database.LayerTable.Has("grid|L0"));
            Assert.True(ms < 2000, "the reload took " + ms.ToString("0") + " ms, the limit being 2000");
        }

        [Theory]
        [InlineData(300)]
        [InlineData(30)]
        [Trait("Category", "Timing")]
        public void PurgingUnusedLayers_ReadsTheDrawingOnce_NotOnceForEachLayer(int unused)
        {
            DxfDatabase plan = CadTemplate.CreateMetric();
            var random = new Random(7);

            for (int i = 0; i < 200000; i++)
            {
                double x = random.NextDouble() * 100000;
                plan.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, i, 0), new GeoPoint3(x + 50, i + 10, 0)) { Layer = "0" }
                );
            }

            for (int k = 0; k < unused; k++)
            {
                plan.LayerTable.Add(new DxfLayerTableRecord { Name = "P" + k });
            }

            string path = Path.Combine(_folder, "plans", "purge.dxf");
            plan.Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);

            var watch = Stopwatch.StartNew();
            Run(session, "-PURGE", "LA", "*", "N");
            double ms = watch.Elapsed.TotalMilliseconds;

            _output.WriteLine(
                "-PURGE of " + unused + " unused layers, in a drawing of 200 000 lines: " + ms.ToString("0") + " ms"
            );
            Assert.False(document.Database.LayerTable.Has("P" + (unused - 1)));
            Assert.True(ms < 2000, "the purge took " + ms.ToString("0") + " ms, the limit being 2000");
        }
    }
}
