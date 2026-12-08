using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Baseline and post-fix timing probes for audit33 findings #12, #13, #30, #31, #32, #33 in MCP and Remote.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Audit33McpSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Audit33McpSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static double Median(double[] samples)
        {
            Array.Sort(samples);
            return samples[samples.Length / 2];
        }

        private static (string path, string[] handles) SaveLines(
            string folder,
            string name,
            int count,
            bool withLockedLayer = false
        )
        {
            var db = new DxfDatabase("AC1027");

            if (withLockedLayer)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            }

            var handles = new string[count];

            for (int i = 0; i < count; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y, 0));
                db.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
            }

            string path = Path.Combine(folder, name);
            CadDocument.From(db).SaveAs(path);
            return (path, handles);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task Row12_SelectedHandlesAndPreviousSelection_DoesNotPackEntities()
        {
            async Task<(double ms, long bytes)> Measure(int insertCount)
            {
                string folder = TestFolder.Make("a33-r12");
                var db = new DxfDatabase("AC1027");
                var blk = new DxfBlockTableRecord { Name = "HEAVY" };
                db.BlockTable.Add(blk);

                for (int i = 0; i < 300; i++)
                {
                    blk.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 5, 0)));
                }

                var handles = new List<string>(insertCount);

                for (int i = 0; i < insertCount; i++)
                {
                    var ins = new DxfBlockReference(new GeoPoint3(i * 10.0, 0, 0), blk);
                    db.ModelSpace.AppendEntity(ins);
                    handles.Add(ins.Handle);
                }

                string path = Path.Combine(folder, "heavy-sel.dxf");
                CadDocument.From(db).SaveAs(path);

                using TestApp app = TestApp.Start();
                await app.OpenAsync(path);
                using AppProxy proxy = AppProxy.Start(app);
                await using McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
                );

                ((RemoteBackend)attached.Session.Backend).Document.Select(handles);

                double[] times = new double[3];
                long lastBytes = 0;

                for (int r = 0; r < 3; r++)
                {
                    proxy.Reset();
                    var sw = Stopwatch.StartNew();
                    JsonNode res = await attached.CallAsync("select", ("mode", "previous"));
                    sw.Stop();
                    Assert.Equal(insertCount, (int)res["total"]);
                    times[r] = sw.Elapsed.TotalMilliseconds;
                    lastBytes =
                        proxy.Bytes("selected").Sum(b => (long)b)
                        + proxy.Bytes("selectedHandles").Sum(b => (long)b)
                        + proxy.Bytes("objectsShallow").Sum(b => (long)b)
                        + proxy.Bytes("get").Sum(b => (long)b);
                }

                return (Median(times), lastBytes);
            }

            var r1 = await Measure(30);
            var r2 = await Measure(120);
            _output.WriteLine(
                $"Row #12 select_entities(previous): K=30 -> {r1.ms:0.00} ms ({r1.bytes / 1024} KB); K=120 -> {r2.ms:0.00} ms ({r2.bytes / 1024} KB)"
            );
            Assert.True(r2.bytes < 4096, $"Row #12 sent {r2.bytes} bytes instead of handles only");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task Row13_RemoteMoveAndCopy_AvoidsRedundantEntityPack()
        {
            async Task<(double moveMs, long moveBytes, double copyMs, long copyBytes)> Measure(int count)
            {
                string folder = TestFolder.Make("a33-r13");
                var (path, handles) = SaveLines(folder, "lines.dxf", count);

                using TestApp app = TestApp.Start();
                await app.OpenAsync(path);
                using AppProxy proxy = AppProxy.Start(app);
                await using McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
                );
                Assert.Equal(count, handles.Length);

                double[] moveTimes = new double[3];
                long moveBytes = 0;

                for (int r = 0; r < 3; r++)
                {
                    proxy.Reset();
                    var sw = Stopwatch.StartNew();
                    await attached.CallAsync("move", ("handles", handles), ("delta", new[] { 1.0, 0.0 }));
                    sw.Stop();
                    moveTimes[r] = sw.Elapsed.TotalMilliseconds;
                    moveBytes =
                        proxy.Bytes("objectsShallow").Sum(b => (long)b) + proxy.Bytes("commit").Sum(b => (long)b);
                }

                double[] copyTimes = new double[3];
                long copyBytes = 0;
                double[][] displacements = new[] { new[] { 0.0, 1000.0 }, new[] { 0.0, 2000.0 } };

                for (int r = 0; r < 3; r++)
                {
                    proxy.Reset();
                    var sw = Stopwatch.StartNew();
                    JsonNode res = await attached.CallAsync(
                        "copy",
                        ("handles", handles),
                        ("displacements", displacements)
                    );
                    sw.Stop();
                    copyTimes[r] = sw.Elapsed.TotalMilliseconds;
                    copyBytes = proxy.Bytes("commit").Sum(b => (long)b);
                    await attached.CallAsync("undo");
                }

                return (Median(moveTimes), moveBytes, Median(copyTimes), copyBytes);
            }

            var r1 = await Measure(500);
            var r2 = await Measure(2000);
            _output.WriteLine(
                $"Row #13 move/copy: K=500 -> move {r1.moveMs:0.00} ms ({r1.moveBytes / 1024} KB), copy {r1.copyMs:0.00} ms ({r1.copyBytes / 1024} KB); K=2000 -> move {r2.moveMs:0.00} ms ({r2.moveBytes / 1024} KB), copy {r2.copyMs:0.00} ms ({r2.copyBytes / 1024} KB)"
            );
            Assert.True(r2.moveBytes < 32 * 1024, $"Row #13 move packed too many bytes: {r2.moveBytes}");
            Assert.True(r2.copyBytes < 64 * 1024, $"Row #13 copy packed too many bytes: {r2.copyBytes}");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task Row30_QuadraticHandleDedupAndBeforeContains()
        {
            async Task<double> Measure(int count)
            {
                string folder = TestFolder.Make("a33-r30");
                var (path, handles) = SaveLines(folder, "quad.dxf", count);
                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });
                Assert.Equal(count, handles.Length);

                double[] times = new double[3];

                for (int r = 0; r < 3; r++)
                {
                    var sw = Stopwatch.StartNew();
                    await harness.CallAsync("move", ("handles", handles), ("delta", new[] { 1.0, 0.0 }));
                    sw.Stop();
                    times[r] = sw.Elapsed.TotalMilliseconds;
                }

                return Median(times);
            }

            double t1 = await Measure(2000);
            double t2 = await Measure(8000);
            _output.WriteLine($"Row #30 move handle dedup (K=N): N=2000 -> {t1:0.00} ms, N=8000 -> {t2:0.00} ms");
            Assert.True(t2 < 400.0, $"Row #30 regressed: N=8000 took {t2:0.00} ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task Row31_Stretch_AvoidsDownloadingAllLayoutBounds()
        {
            async Task<(double ms, long bytes, int boundsCalls)> Measure(int count)
            {
                string folder = TestFolder.Make("a33-r31");
                var (path, _) = SaveLines(folder, "stretch.dxf", count);

                using TestApp app = TestApp.Start();
                await app.OpenAsync(path);
                using AppProxy proxy = AppProxy.Start(app);
                await using McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
                );

                double[] times = new double[3];
                long lastBytes = 0;
                int boundsCalls = 0;

                for (int r = 0; r < 3; r++)
                {
                    proxy.Reset();
                    var sw = Stopwatch.StartNew();
                    JsonNode res = await attached.CallAsync(
                        "stretch",
                        ("window", new[] { -1.0, -1.0, 6.0, 2.0 }),
                        ("displacement", new[] { 1.0, 0.0 })
                    );
                    sw.Stop();
                    times[r] = sw.Elapsed.TotalMilliseconds;
                    lastBytes = proxy.Bytes("bounds").Sum(b => (long)b) + proxy.Bytes("handlesIn").Sum(b => (long)b);
                    boundsCalls = proxy.Count("bounds");
                    await attached.CallAsync("undo");
                }

                return (Median(times), lastBytes, boundsCalls);
            }

            var r1 = await Measure(2000);
            var r2 = await Measure(8000);
            _output.WriteLine(
                $"Row #31 stretch: N=2000 -> {r1.ms:0.00} ms ({r1.bytes / 1024} KB, bounds={r1.boundsCalls}); N=8000 -> {r2.ms:0.00} ms ({r2.bytes / 1024} KB, bounds={r2.boundsCalls})"
            );
            Assert.True(r2.bytes < 4096, $"Row #31 stretch downloaded too many bounds bytes: {r2.bytes}");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task Row32_RemoteEraseWithLockedLayer_AvoidsDownloadingEntities()
        {
            async Task<(double ms, long bytes)> Measure(int count)
            {
                string folder = TestFolder.Make("a33-r32");
                var (path, handles) = SaveLines(folder, "erase-lock.dxf", count, withLockedLayer: true);

                using TestApp app = TestApp.Start();
                await app.OpenAsync(path);
                using AppProxy proxy = AppProxy.Start(app);
                await using McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
                );

                double[] times = new double[3];
                long lastBytes = 0;

                for (int r = 0; r < 3; r++)
                {
                    proxy.Reset();
                    var sw = Stopwatch.StartNew();
                    await attached.CallAsync("erase", ("handles", handles));
                    sw.Stop();
                    times[r] = sw.Elapsed.TotalMilliseconds;
                    lastBytes =
                        proxy.Bytes("objectsShallow").Sum(b => (long)b) + proxy.Bytes("commit").Sum(b => (long)b);
                    await attached.CallAsync("undo");
                }

                return (Median(times), lastBytes);
            }

            var r1 = await Measure(500);
            var r2 = await Measure(2000);
            _output.WriteLine(
                $"Row #32 erase (locked layer present): K=500 -> {r1.ms:0.00} ms ({r1.bytes / 1024} KB); K=2000 -> {r2.ms:0.00} ms ({r2.bytes / 1024} KB)"
            );
            Assert.True(r2.bytes < 4096, $"Row #32 erase downloaded too many bytes: {r2.bytes}");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task Row33_LocalBlockPage_DoesNotCloneXrefDependentBlocksForLocalBlock()
        {
            async Task<double> Measure(int xrefLines)
            {
                string folder = TestFolder.Make("a33-r33");
                var xref = new DxfDatabase("AC1027");
                var dep = new DxfBlockTableRecord { Name = "BIGDEP" };
                xref.BlockTable.Add(dep);

                for (int i = 0; i < xrefLines; i++)
                {
                    dep.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 5, 0)));
                }

                xref.Save(Path.Combine(folder, "xref.dxf"));

                var host = new DxfDatabase("AC1027");
                var sym = new DxfBlockTableRecord { Name = "SYM" };
                host.BlockTable.Add(sym);
                sym.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
                sym.AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(0, 2, 0), "X", "TAG", "Tag", null) { Height = 2.5 }
                );
                DxfBlockTableRecord xr = host.AttachXref("xref.dxf", "xref");
                host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xr));
                string path = Path.Combine(folder, "host.dxf");
                host.Save(path);

                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

                double[] times = new double[3];

                for (int r = 0; r < 3; r++)
                {
                    var sw = Stopwatch.StartNew();
                    JsonNode res = await harness.CallAsync("get_block", ("name", "SYM"), ("page_size", 10));
                    sw.Stop();
                    Assert.Equal("SYM", (string)res["name"]);
                    times[r] = sw.Elapsed.TotalMilliseconds;
                }

                return Median(times);
            }

            double t1 = await Measure(2000);
            double t2 = await Measure(8000);
            _output.WriteLine($"Row #33 local get_block with Xref: X=2000 -> {t1:0.00} ms, X=8000 -> {t2:0.00} ms");
            Assert.True(t2 < 20.0, $"Row #33 local get_block regressed: X=8000 took {t2:0.00} ms");
        }
    }
}
