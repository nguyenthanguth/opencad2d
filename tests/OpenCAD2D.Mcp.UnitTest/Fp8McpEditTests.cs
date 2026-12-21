using System;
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
    /// Edits of the tools that are reported wrongly or cost a whole layout: a group that fails in an app takes its half back, an edit
    /// of the 28th vertex of a polyline is an edit, and trim and extend read the objects at their picks, not every object.
    /// </summary>
    public class Fp8McpEditTests
    {
        private readonly ITestOutputHelper _output;

        public Fp8McpEditTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>A drawing file of one polyline of 30 vertices, a zigzag between y = 0 and y = 10, each 10 mm further along x.</summary>
        private static string Zigzag(string name)
        {
            var db = new DxfDatabase("AC1027");
            var polyline = new DxfPolyline();

            for (int i = 0; i < 30; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(i * 10.0, i % 2 == 0 ? 0.0 : 10.0), 0, 0, 0);
            }

            db.ModelSpace.AppendEntity(polyline);
            string path = Path.Combine(TestFolder.Make(name), "zigzag.dxf");
            CadDocument.From(db).SaveAs(path);
            return path;
        }

        private static async Task<int> Count(McpHarness harness) =>
            (int)(await harness.CallAsync("info"))["entityCount"];

        [Fact]
        public async Task Attached_a_group_that_fails_takes_its_half_back_and_leaves_no_undo_step()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("fp8group"));
            await app.OpenAsync(path);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
            int before = await Count(harness);

            Assert.ThrowsAny<Exception>(() => harness.Session.Run("half_done", true, drawing =>
                {
                    var editing = (IDrawingEditing)drawing;
                    editing.Group(() =>
                    {
                        drawing.Add(
                            new DxfEntity[] { new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(9, 9, 0)) },
                            "Model"
                        );
                        throw new InvalidOperationException("The second step failed.");
                    });
                    return 0;
                }));

            Assert.Equal(before, await Count(harness));

            // The one undo takes back the line the user's tool made before, not a remnant of the failed group.
            Assert.True((bool)(await harness.CallAsync("undo"))["undone"]);
            Assert.Equal(before - 1, await Count(harness));
        }

        [Fact]
        public async Task Attached_to_an_app_without_the_cancel_a_group_that_fails_is_ended_and_its_half_is_kept()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("fp8oldgroup"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            proxy.DropFeature("undoGroupCancel");
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
            int before = await Count(harness);

            Assert.ThrowsAny<Exception>(() => harness.Session.Run("half_done", true, drawing =>
                {
                    ((IDrawingEditing)drawing).Group(() =>
                    {
                        drawing.Add(
                            new DxfEntity[] { new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(9, 9, 0)) },
                            "Model"
                        );
                        throw new InvalidOperationException("The second step failed.");
                    });
                    return 0;
                }));

            // The group is closed and the half edit stays, as one step: one undo takes it back and no more.
            Assert.Equal(before + 1, await Count(harness));
            Assert.True((bool)(await harness.CallAsync("undo"))["undone"]);
            Assert.Equal(before, await Count(harness));
        }

        [Theory]
        [InlineData("file")]
        [InlineData("app")]
        public async Task Stretch_of_the_28th_vertex_inside_the_box_is_a_change(string mode)
        {
            string path = Zigzag("fp8vertex" + mode);
            TestApp app = mode == "app" ? TestApp.Start() : null;

            try
            {
                if (app != null)
                {
                    await app.OpenAsync(path);
                }

                await using McpHarness harness = await McpHarness.StartAsync(
                    mode == "app"
                        ? new McpOptions { Attach = true, RemoteFolder = app.Folder }
                        : new McpOptions { File = path }
                );
                string handle = (string)
                    (await harness.CallAsync("query_entities", ("kinds", new[] { "LWPOLYLINE" })))["entities"][0][
                        "handle"
                    ];

                // Vertex 27 is (270, 10): moved 5 mm down it stays inside the box the other vertices make.
                JsonNode result = await harness.CallAsync(
                    "stretch",
                    ("window", new[] { 265.0, 3.0, 275.0, 12.0 }),
                    ("displacement", new[] { 0.0, -5.0 })
                );

                Assert.Contains(handle, result["changed"].AsArray().Select(h => (string)h));
            }
            finally
            {
                app?.Dispose();
            }
        }

        [Theory]
        [InlineData("trim")]
        [InlineData("extend")]
        public async Task A_pick_box_wider_than_the_watch_still_reports_the_object_picked(string tool)
        {
            // The target is 5 mm from the pick and drawn on top; a decoy 1 mm from the pick is the only object inside the watch. The
            // command is picked with a box of 8 mm, as an app does zoomed out, and changes the target alone.
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(15, 6, 0), new GeoPoint3(16, 6, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, -5, 0), new GeoPoint3(10, 5, 0)));
            var target = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(tool == "trim" ? 20 : 8, 0, 0));
            db.ModelSpace.AppendEntity(target);
            string path = Path.Combine(TestFolder.Make("fp8wide" + tool), "wide.dxf");
            CadDocument.From(db).SaveAs(path);
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });
            harness.Session.Run("aperture", false, drawing =>
            {
                ((LocalBackend)drawing).Session.PickAperture = 8.0;
                return 0;
            });
            string handle = (string)
                (await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" })))["entities"][2]["handle"];

            // Trim: the target from the cutter at x = 10 to its end, picked at (15, 5). Extend: the target ends at x = 8, short of the
            // boundary at x = 10, and is picked near that end at (7, 5).
            double[] pick = tool == "trim" ? new[] { 15.0, 5.0 } : new[] { 7.0, 5.0 };
            JsonNode result = await harness.CallAsync(tool, ("pick_points", new[] { pick }));

            Assert.Contains(handle, result["changed"].AsArray().Select(h => (string)h));
        }

        /// <summary>A drawing of <paramref name="count"/> lines 5 long in a grid, and two vertical lines across the first of them, at x = 2 and x = 8.</summary>
        private static string LinesAndACutter(string name, int count)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                double x = i % 100 * 10.0;
                double y = i / 100 * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y, 0)));
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(2, -5, 0), new GeoPoint3(2, 5, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(8, -5, 0), new GeoPoint3(8, 5, 0)));
            string path = Path.Combine(TestFolder.Make(name), "lines.dxf");
            CadDocument.From(db).SaveAs(path);
            return path;
        }

        [Theory]
        [InlineData("trim")]
        [InlineData("extend")]
        public async Task Attached_trim_and_extend_report_the_object_at_the_pick_and_read_no_other(string tool)
        {
            using TestApp app = TestApp.Start();
            string path = LinesAndACutter("fp8pick" + tool, 4000);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );
            string first = (string)
                (await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" }), ("page_size", 1)))["entities"][
                    0
                ]["handle"];

            proxy.Reset();
            JsonNode result = await harness.CallAsync(tool, ("pick_points", new[] { new[] { 4.0, 0.0 } }));

            Assert.Contains(first, result["changed"].AsArray().Select(h => (string)h));
            long bytes = proxy.Bytes("objectsShallow").Sum(b => (long)b) + proxy.Bytes("get").Sum(b => (long)b);
            _output.WriteLine(
                tool
                    + ": "
                    + bytes
                    + " bytes of objects and "
                    + proxy.Bytes("bounds").Sum(b => (long)b)
                    + " of bounds crossed the pipe."
            );
            Assert.True(bytes < 40000, "The objects of the whole layout crossed the pipe: " + bytes + " bytes.");
        }
    }
}
