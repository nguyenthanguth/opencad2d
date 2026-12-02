using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// <c>add_hatch</c> given handles, attached to an app, is made by the app from those handles alone (<c>hatchFromHandles</c>):
    /// no layout and no block crosses the pipe, the hatch is the one the file backend makes from the same handles, it is one undo
    /// step, and an app of an older version is worked the way the earlier versions did.
    /// </summary>
    public class McpHatchHandlesTests
    {
        /// <summary>The ops that carry a whole layout or the whole drawing; none may be asked to hatch given handles.</summary>
        private static readonly string[] WholeOps = { "query", "database", "blocks", "objects" };

        /// <summary>
        /// A drawing of the small generated kind with, on the layer HatchSrc, a closed polyline 100 by 60 at (10000, 0), a circle of
        /// radius 10 at (10050, 30) (an island of it), a slot of two lines 100 long and two half circles of radius 10 at
        /// (10200, 0) to (10300, 20), and a text. Gives the path and the handles by name.
        /// </summary>
        private static async Task<(string Path, Dictionary<string, string> Handles)> Source(
            string folder,
            BigDrawingSpec spec
        )
        {
            string path = Path.Combine(folder, "hatch-handles.dxf");
            CadDocument.From(BigDrawing.Make(spec)).SaveAs(path);
            var handles = new Dictionary<string, string>();

            await using (McpHarness maker = await McpHarness.StartAsync(new McpOptions { File = path }))
            {
                async Task<string> Add(string name, string tool, params (string, object)[] arguments) =>
                    handles[name] = (string)
                        (await maker.CallAsync(tool, arguments.Append(("layer", (object)"HatchSrc")).ToArray()))[
                            "handle"
                        ];

                await Add(
                    "square",
                    "add_polyline",
                    (
                        "points",
                        new[]
                        {
                            new[] { 10000.0, 0.0 },
                            new[] { 10100.0, 0.0 },
                            new[] { 10100.0, 60.0 },
                            new[] { 10000.0, 60.0 },
                        }
                    ),
                    ("closed", true)
                );
                await Add("island", "add_circle", ("center", new[] { 10050.0, 30.0 }), ("radius", 10.0));
                await Add("bottom", "add_line", ("start", new[] { 10200.0, 0.0 }), ("end", new[] { 10300.0, 0.0 }));
                await Add("top", "add_line", ("start", new[] { 10300.0, 20.0 }), ("end", new[] { 10200.0, 20.0 }));
                await Add(
                    "right",
                    "add_arc",
                    ("center", new[] { 10300.0, 10.0 }),
                    ("radius", 10.0),
                    ("start_angle", -90.0),
                    ("end_angle", 90.0)
                );
                await Add(
                    "left",
                    "add_arc",
                    ("center", new[] { 10200.0, 10.0 }),
                    ("radius", 10.0),
                    ("start_angle", 90.0),
                    ("end_angle", 270.0)
                );
                await Add("text", "add_text", ("at", new[] { 10000.0, 100.0 }), ("text", "NOTE"), ("height", 5.0));
                await Add(
                    "sheet",
                    "add_polyline",
                    ("points", new[] { new[] { 10.0, 10.0 }, new[] { 90.0, 10.0 }, new[] { 90.0, 50.0 } }),
                    ("closed", true),
                    ("layout", "Sheet1")
                );
                await maker.CallAsync("save");
            }

            return (path, handles);
        }

        private static async Task<McpHarness> Attach(string folder) =>
            await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });

        /// <summary>What an object is, as the tool reads it, with its handle left out: two hatches are alike where this is.</summary>
        private static async Task<string> Looks(McpHarness harness, string handle)
        {
            JsonObject entity = (await harness.CallAsync("get_entity", ("handle", handle))).AsObject();
            entity.Remove("handle");
            return entity.ToJsonString();
        }

        /// <summary>How many outlines a hatch has, of what kind each is, and what it encloses: two hatches are alike where this is.</summary>
        private static string Outlines(McpHarness harness, string handle, string layout = "Model")
        {
            var hatch = (DxfHatch)
                harness
                    .Session.Backend.Entities(layout)
                    .Single(e => string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase))
                    .Entity;
            return string.Join(
                ";",
                Enumerable
                    .Range(0, hatch.NumberOfLoops)
                    .Select(i => hatch.GetLoopAt(i))
                    .Select(l => l.LoopType + "/" + l.IsPolyline + "/" + l.Curves.Count())
                    .Prepend(Math.Round(hatch.Area, 6) + "/" + hatch.PatternName + "/" + hatch.PatternScale)
            );
        }

        public static IEnumerable<object[]> Cases() =>
            new[]
            {
                new object[] { "square" },
                new object[] { "island" },
                new object[] { "square,island" },
                new object[] { "left,top,right,bottom" },
                new object[] { "slot-and-square" },
            };

        private static string[] Names(string given) =>
            given == "slot-and-square"
                ? new[] { "right", "square", "bottom", "island", "left", "top" }
                : given.Split(',');

        [Theory]
        [MemberData(nameof(Cases))]
        public async Task The_app_makes_the_hatch_the_file_backend_makes_and_no_whole_layout_crosses_the_pipe(
            string given
        )
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
            string[] list = Names(given).Select(n => handles[n]).ToArray();
            (string, object)[] arguments =
            {
                ("handles", list),
                ("pattern", "ANSI32"),
                ("scale", 2.5),
                ("angle", 30.0),
                ("layer", "HatchOut"),
                ("color", 3),
            };
            proxy.Reset();

            JsonNode fromApp = await attached.CallAsync("add_hatch", arguments);
            JsonNode fromFile = await file.CallAsync("add_hatch", arguments);

            Assert.Equal("HATCH", (string)fromApp["kind"]);
            Assert.Equal((string)fromFile["kind"], (string)fromApp["kind"]);
            Assert.Equal(
                await Looks(file, (string)fromFile["handle"]),
                await Looks(attached, (string)fromApp["handle"])
            );

            foreach (string op in WholeOps)
            {
                Assert.Equal(0, proxy.Count(op));
            }

            Assert.All(proxy.Bytes("make"), bytes =>
                Assert.True(bytes < 4096, "a make answer was " + bytes + " bytes")
            );

            // The outlines are read last: reading them asks the app for its whole layout, which the counts above must not include.
            Assert.Equal(Outlines(file, (string)fromFile["handle"]), Outlines(attached, (string)fromApp["handle"]));
        }

        [Fact]
        public async Task The_app_announces_the_word_and_the_answer_does_not_grow_with_the_blocks()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-medium"),
                BigDrawingSpec.Medium
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            Assert.True(attached.Session.HasFeature("hatchFromHandles"));
            proxy.Reset();

            JsonNode made = await attached.CallAsync(
                "add_hatch",
                ("handles", new[] { handles["square"], handles["island"] })
            );

            Assert.NotNull((string)made["handle"]);

            foreach (string op in WholeOps)
            {
                Assert.Equal(0, proxy.Count(op));
            }

            Assert.True(proxy.Count("make") >= 1);
            Assert.All(proxy.Bytes("make"), bytes => Assert.True(bytes < 4096));
        }

        [Fact]
        public async Task The_hatch_is_one_undo_step_and_what_it_hatches_stays()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-undo"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            await using McpHarness attached = await Attach(app.Folder);
            JsonNode before = await attached.CallAsync("count_entities", ("layers", new[] { "HatchSrc" }));

            JsonNode made = await attached.CallAsync(
                "add_hatch",
                ("handles", new[] { handles["square"], handles["island"] }),
                ("layer", "HatchOut")
            );
            JsonNode during = await attached.CallAsync("count_entities", ("layers", new[] { "HatchOut" }));
            await attached.CallAsync("undo");
            JsonNode after = await attached.CallAsync("count_entities", ("layers", new[] { "HatchOut" }));
            JsonNode source = await attached.CallAsync("count_entities", ("layers", new[] { "HatchSrc" }));

            Assert.Equal(1, (int)during["total"]);
            Assert.Equal(0, (int)after["total"]);
            Assert.Equal((int)before["total"], (int)source["total"]);
            Assert.NotNull((string)made["handle"]);
        }

        [Fact]
        public async Task An_app_of_an_older_version_is_worked_the_old_way_and_makes_the_same_hatch()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-old"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
            Assert.False(attached.Session.HasFeature("hatchFromHandles"));
            (string, object)[] arguments = { ("handles", new[] { handles["square"], handles["island"] }) };

            JsonNode fromApp = await attached.CallAsync("add_hatch", arguments);
            JsonNode fromFile = await file.CallAsync("add_hatch", arguments);

            Assert.Equal(
                await Looks(file, (string)fromFile["handle"]),
                await Looks(attached, (string)fromApp["handle"])
            );
            Assert.True(proxy.Count("query") > 0);
        }

        [Fact]
        public async Task A_hatch_of_an_object_of_a_layout_is_made_in_that_layout_as_the_file_backend_makes_it()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-sheet"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
            (string, object)[] arguments = { ("handles", new[] { handles["sheet"] }), ("layout", "Sheet1") };
            proxy.Reset();

            JsonNode fromApp = await attached.CallAsync("add_hatch", arguments);
            JsonNode fromFile = await file.CallAsync("add_hatch", arguments);

            Assert.Equal(0, proxy.Count("query"));
            Assert.Equal(
                Outlines(file, (string)fromFile["handle"], "Sheet1"),
                Outlines(attached, (string)fromApp["handle"], "Sheet1")
            );
            Assert.Equal(1600.0, double.Parse(Outlines(file, (string)fromFile["handle"], "Sheet1").Split('/')[0]), 3);
        }

        [Fact]
        public async Task An_app_of_an_older_version_that_cannot_send_the_layout_is_told_to_update()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-hint"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            proxy.FailOp(
                "query",
                "OpenCAD2D could not do the request query: Exception of type 'System.OutOfMemoryException' was thrown."
            );

            string refused = await attached.FailAsync("add_hatch", ("handles", new[] { handles["square"] }));

            Assert.Contains(McpSession.UpdateHint, refused);
        }

        [Fact]
        public async Task Corners_given_with_handles_make_one_hatch_with_no_whole_layout_asked_for()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-mixed"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
            (string, object)[] arguments =
            {
                ("handles", new[] { handles["square"] }),
                ("boundary", new[] { new[] { 10010.0, 10.0 }, new[] { 10030.0, 10.0 }, new[] { 10030.0, 20.0 } }),
            };
            proxy.Reset();

            JsonNode fromApp = await attached.CallAsync("add_hatch", arguments);
            JsonNode fromFile = await file.CallAsync("add_hatch", arguments);

            Assert.Equal(
                await Looks(file, (string)fromFile["handle"]),
                await Looks(attached, (string)fromApp["handle"])
            );
            Assert.Equal(0, proxy.Count("query"));
            Assert.Equal(0, proxy.Count("database"));
        }

        [Fact]
        public async Task A_refusal_says_the_same_in_the_app_and_in_a_file()
        {
            using TestApp app = TestApp.Start();
            (string path, Dictionary<string, string> handles) = await Source(
                TestFolder.Make("hatch-handles-refuse"),
                BigDrawingSpec.Small
            );
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            foreach (
                (string, object)[] arguments in new[]
                {
                    new (string, object)[] { ("handles", new[] { handles["square"], handles["square"] }) },
                    new (string, object)[] { ("handles", new[] { handles["square"] }), ("layout", "Sheet1") },
                    new (string, object)[] { ("handles", new[] { handles["text"] }) },
                    new (string, object)[] { ("handles", new[] { handles["bottom"], handles["top"] }) },
                    new (string, object)[] { ("handles", new[] { "FFFFFF" }) },
                    new (string, object)[] { ("handles", new[] { handles["square"] }), ("pattern", "NOPE") },
                    new (string, object)[] { ("handles", new[] { handles["square"] }), ("scale", -1.0) },
                }
            )
            {
                string fromFile = await file.FailAsync("add_hatch", arguments);
                string fromApp = await attached.FailAsync("add_hatch", arguments);

                Assert.Equal(fromFile, fromApp);
            }

            // A linetype the drawing lacks is refused in the app and in a file, in the words each gives (the app's carries the pipe's).
            string[] sentences =
            {
                await file.FailAsync("add_hatch", ("handles", new[] { handles["square"] }), ("linetype", "NoSuchType")),
                await attached.FailAsync(
                    "add_hatch",
                    ("handles", new[] { handles["square"] }),
                    ("linetype", "NoSuchType")
                ),
            };
            Assert.All(sentences, s => Assert.Contains("NoSuchType", s));

            Assert.Equal(0, proxy.Count("query"));
            Assert.Equal(0, proxy.Count("database"));
        }
    }
}
