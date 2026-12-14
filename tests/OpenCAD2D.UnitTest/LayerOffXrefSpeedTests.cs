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
    /// LAYOFF on an object of an external reference of 80 000 objects: the pick skips at once the objects whose box, moved to
    /// where the reference draws them, is not near the point, and copies and places only the few that are, so that each pick
    /// after the first (which takes the boxes of the drawing) costs 0.1 s (0.56 s before, the rest being the layer change and its redraw) and not a copy of every object.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class LayerOffXrefSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "layoffxrefspeed-" + Guid.NewGuid().ToString("N")
        );

        public LayerOffXrefSpeedTests(ITestOutputHelper output)
        {
            _output = output;
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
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

        /// <summary>A drawing of five long lines on the layers L0 to L4, 1 000 apart, and <paramref name="others"/> short lines far from them on layer FAR.</summary>
        private string Plan(int others)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "FAR" });

            for (int k = 0; k < 5; k++)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" + k });
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 1000 * k, 0), new GeoPoint3(500, 1000 * k, 0)) { Layer = "L" + k }
                );
            }

            var random = new Random(5);

            for (int i = 0; i < others; i++)
            {
                double x = 5000 + random.NextDouble() * 95000;
                double y = random.NextDouble() * 100000;
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + random.NextDouble() * 100, y + 30, 0))
                    {
                        Layer = "FAR",
                    }
                );
            }

            string path = Path.Combine(_folder, "xref", "plan.dxf");
            database.Save(path);
            return path;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void LayoffOnAnXrefOf80000Objects_TakesUnderAQuarterSecondAPick_AfterTheFirst()
        {
            string plan = Plan(80000);
            DxfDatabase host = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "plans", "host.dxf");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            host.Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", plan, P(0, 0), Enter, Enter, Enter);
            session = Session(document);
            Run(session, "LAYOFF");

            var watch = Stopwatch.StartNew();
            Run(session, P(250, 0));
            double first = watch.Elapsed.TotalMilliseconds;
            Assert.True(document.Database.LayerTable["plan|L0"].IsOff);

            watch.Restart();

            for (int k = 1; k < 5; k++)
            {
                Run(session, P(250, 1000 * k));
                Assert.True(document.Database.LayerTable["plan|L" + k].IsOff);
            }

            double each = watch.Elapsed.TotalMilliseconds / 4;
            _output.WriteLine(
                "LAYOFF in an xref of 80 005 objects: first pick "
                    + first.ToString("0")
                    + " ms, each after "
                    + each.ToString("0.0")
                    + " ms"
            );
            Assert.True(each < 250, "a pick took " + each.ToString("0") + " ms, the limit being 250");
        }
    }
}
