using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The tools that draw, plot, write and check, attached to an app: the app does the work on its own drawing and sends back the
    /// answer or writes the file, so that no copy of the whole drawing crosses the pipe (the <c>database</c> request is never made),
    /// and what it makes is what the file backend makes of the same drawing.
    /// </summary>
    public class McpAppOutputTests
    {
        private const string TooLong = "The message is 600000000 bytes long, over the 536870912 the channel takes.";

        private static async Task<McpHarness> Attach(AppProxy proxy, bool readOnly = false) =>
            await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = proxy.Folder,
                    ReadOnly = readOnly,
                }
            );

        private static async Task<McpHarness> OnFile(string path) =>
            await McpHarness.StartAsync(new McpOptions { File = path });

        private static SKBitmap Decode(CallToolResult result) =>
            SKBitmap.Decode(Assert.Single(result.Content.OfType<ImageContentBlock>()).DecodedData.ToArray());

        private static void SamePixels(SKBitmap a, SKBitmap b)
        {
            Assert.Equal(a.Width, b.Width);
            Assert.Equal(a.Height, b.Height);
            Assert.Equal(a.Bytes, b.Bytes);
        }

        [Fact]
        public async Task Render_png_is_drawn_in_the_app_with_no_database_request_and_equals_the_picture_of_the_file()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appdraw"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            foreach (
                (string, object)[] arguments in new[]
                {
                    new (string, object)[] { ("width", 400) },
                    new (string, object)[] { ("width", 300), ("height", 200), ("background", "dark") },
                    new (string, object)[]
                    {
                        ("box", new[] { 50.0, 20.0, 150.0, 80.0 }),
                        ("width", 500),
                        ("text", "full"),
                    },
                }
            )
            {
                CallToolResult fromApp = await attached.CallRawAsync("render_png", arguments);
                CallToolResult fromFile = await file.CallRawAsync("render_png", arguments);
                Assert.True(fromApp.IsError != true);

                using (SKBitmap inApp = Decode(fromApp))
                using (SKBitmap onFile = Decode(fromFile))
                {
                    SamePixels(inApp, onFile);
                }
            }

            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(3, proxy.Count("renderPng"));
            Assert.All(proxy.Bytes("renderPng"), bytes => Assert.True(bytes < 200000));
        }

        [Fact]
        public async Task A_picture_of_the_app_shows_what_the_app_has_not_saved_and_leaves_its_drawing_as_it_was()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appdrawlive"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await attached.CallAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 200.0, 100.0 }),
                ("color", 1)
            );
            JsonNode before = await attached.CallAsync("info");
            JsonNode historyBefore = await attached.CallAsync("command_history", ("count", 100));

            CallToolResult picture = await attached.CallRawAsync("render_png", ("width", 300), ("height", 200));
            await attached.CallAsync("plot_pdf", ("path", Path.Combine(TestFolder.Make("appdrawlivepdf"), "a.pdf")));

            using (SKBitmap bitmap = Decode(picture))
            {
                int red = 0;

                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        SKColor c = bitmap.GetPixel(x, y);
                        red += c.Red > c.Green + 60 && c.Red > c.Blue + 60 ? 1 : 0;
                    }
                }

                Assert.True(red > 100, "The unsaved red line is not in the picture.");
            }

            JsonNode after = await attached.CallAsync("info");
            Assert.Equal((int)before["entityCount"], (int)after["entityCount"]);
            Assert.Equal((bool)before["modified"], (bool)after["modified"]);
            Assert.Equal(
                historyBefore["total"].ToString(),
                (await attached.CallAsync("command_history", ("count", 100)))["total"].ToString()
            );
            Assert.Equal(0, proxy.Count("database"));

            // One undo takes back the line and nothing the picture or the plot did.
            await attached.CallAsync("undo");
            Assert.Equal((int)before["entityCount"] - 1, (int)(await attached.CallAsync("info"))["entityCount"]);
        }

        [Fact]
        public async Task Plot_pdf_is_written_by_the_app_with_the_sheet_scale_and_area_the_file_gives()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appplot"));
            string folder = TestFolder.Make("appplotout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            foreach (
                (string, object)[] arguments in new[]
                {
                    new (string, object)[] { ("layout", "Model") },
                    new (string, object)[] { ("paper", "A4"), ("scale", "1:2") },
                    new (string, object)[] { ("paper", "A3"), ("fit", true) },
                    new (string, object)[] { ("box", new[] { 0.0, 0.0, 100.0, 60.0 }), ("scale", "1:1") },
                }
            )
            {
                JsonNode fromApp = await attached.CallAsync(
                    "plot_pdf",
                    arguments.Append(("path", Path.Combine(folder, "app.pdf"))).Append(("overwrite", true)).ToArray()
                );
                JsonNode fromFile = await file.CallAsync(
                    "plot_pdf",
                    arguments.Append(("path", Path.Combine(folder, "file.pdf"))).Append(("overwrite", true)).ToArray()
                );

                Assert.Equal(fromFile["sheet"].ToJsonString(), fromApp["sheet"].ToJsonString());
                Assert.Equal((string)fromFile["scale"], (string)fromApp["scale"]);
                Assert.Equal(fromFile["area"].ToJsonString(), fromApp["area"].ToJsonString());
                Assert.Equal((string)fromFile["layout"], (string)fromApp["layout"]);
                Assert.Equal(
                    PdfWords.Of(File.ReadAllBytes(Path.Combine(folder, "file.pdf"))),
                    PdfWords.Of(File.ReadAllBytes(Path.Combine(folder, "app.pdf")))
                );
                Assert.Equal(new FileInfo(Path.Combine(folder, "app.pdf")).Length, (long)fromApp["bytes"]);
            }

            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(4, proxy.Count("plotPdf"));
        }

        [Fact]
        public async Task Plot_pdf_of_the_app_refuses_as_the_file_does_and_leaves_no_folder_behind()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appplotrefuse"));
            string folder = TestFolder.Make("appplotrefuseout");
            string made = Path.Combine(folder, "later");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            string fromApp = await attached.FailAsync(
                "plot_pdf",
                ("path", Path.Combine(made, "a.pdf")),
                ("scale", "1:2"),
                ("fit", true)
            );
            string fromFile = await file.FailAsync(
                "plot_pdf",
                ("path", Path.Combine(made, "a.pdf")),
                ("scale", "1:2"),
                ("fit", true)
            );

            Assert.Equal(fromFile, fromApp);
            Assert.False(Directory.Exists(made));

            // A file that is there is not replaced, and the app is not asked.
            string taken = Path.Combine(folder, "taken.pdf");
            File.WriteAllText(taken, "keep");
            Assert.Contains("is there already", await attached.FailAsync("plot_pdf", ("path", taken)));
            Assert.Equal("keep", File.ReadAllText(taken));
            Assert.Equal(0, proxy.Count("plotPdf"));
        }

        [Fact]
        public async Task Publish_pdf_is_written_by_the_app_with_a_page_for_each_sheet_as_the_file_has_them()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("apppublish"));
            string folder = TestFolder.Make("apppublishout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);
            var sheets = new object[]
            {
                new { paper = "A3", scale = "1:1" },
                new
                {
                    paper = "A4",
                    fit = true,
                    box = new[] { 0.0, 0.0, 100.0, 60.0 },
                },
            };

            JsonNode fromApp = await attached.CallAsync(
                "publish_pdf",
                ("path", Path.Combine(folder, "app.pdf")),
                ("sheets", sheets)
            );
            JsonNode fromFile = await file.CallAsync(
                "publish_pdf",
                ("path", Path.Combine(folder, "file.pdf")),
                ("sheets", sheets)
            );

            Assert.Equal(2, fromApp["pages"].AsArray().Count);
            Assert.Equal(fromFile["pages"].ToJsonString(), fromApp["pages"].ToJsonString());
            Assert.Equal(new FileInfo(Path.Combine(folder, "app.pdf")).Length, (long)fromApp["bytes"]);
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(1, proxy.Count("publishPdf"));

            string refused = Path.Combine(folder, "refused", "a.pdf");
            await attached.FailAsync(
                "publish_pdf",
                ("path", refused),
                ("sheets", new object[] { new { layout = "NoSuchLayout" } })
            );
            Assert.False(Directory.Exists(Path.GetDirectoryName(refused)));
        }

        [Fact]
        public async Task A_layout_with_a_viewport_is_drawn_and_plotted_by_the_app_as_the_file_draws_it()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appsheet"));
            string folder = TestFolder.Make("appsheetout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            foreach (McpHarness harness in new[] { attached, file })
            {
                await harness.CallAsync("create_layout", ("name", "Sheet1"), ("paper", "ISO A3"));
                await harness.CallAsync(
                    "add_viewport",
                    ("layout", "Sheet1"),
                    ("frame", new[] { 10.0, 10.0, 210.0, 150.0 }),
                    ("scale", 1.0),
                    ("center", new[] { 100.0, 50.0 })
                );
            }

            using (
                SKBitmap inApp = Decode(await attached.CallRawAsync("render_png", ("layout", "Sheet1"), ("width", 600)))
            )
            using (
                SKBitmap onFile = Decode(await file.CallRawAsync("render_png", ("layout", "Sheet1"), ("width", 600)))
            )
            {
                SamePixels(inApp, onFile);
            }

            JsonNode plotInApp = await attached.CallAsync(
                "plot_pdf",
                ("path", Path.Combine(folder, "app.pdf")),
                ("layout", "Sheet1")
            );
            JsonNode plotOnFile = await file.CallAsync(
                "plot_pdf",
                ("path", Path.Combine(folder, "file.pdf")),
                ("layout", "Sheet1")
            );
            Assert.Equal(plotOnFile["sheet"].ToJsonString(), plotInApp["sheet"].ToJsonString());
            Assert.Equal((string)plotOnFile["scale"], (string)plotInApp["scale"]);
            Assert.Equal(plotOnFile["area"].ToJsonString(), plotInApp["area"].ToJsonString());
            Assert.Equal("Sheet1", (string)plotInApp["layout"]);
            Assert.Equal(0, proxy.Count("database"));
        }

        [Fact]
        public async Task A_picture_of_what_a_plot_draws_is_made_by_the_app_through_its_own_plot_style_folder_as_the_file_makes_it()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appstyle"));
            string folder = TestFolder.Make("appstyleout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            foreach (McpHarness harness in new[] { attached, file })
            {
                await harness.CallAsync("add_layer", ("name", "Hid"), ("color", 1), ("plot", false));
                await harness.CallAsync(
                    "add_line",
                    ("start", new[] { 0.0, 20.0 }),
                    ("end", new[] { 200.0, 20.0 }),
                    ("layer", "Hid")
                );
                await harness.CallAsync(
                    "add_line",
                    ("start", new[] { 0.0, 80.0 }),
                    ("end", new[] { 200.0, 80.0 }),
                    ("color", 1)
                );
            }

            foreach (
                (string, object)[] arguments in new[]
                {
                    new (string, object)[] { ("width", 400), ("plot_preview", true) },
                    new (string, object)[] { ("width", 400), ("plot_preview", true), ("plot_style", "monochrome.ctb") },
                    new (string, object)[] { ("width", 400), ("plot_preview", true), ("plot_style", "GrayScale.ctb") },
                    new (string, object)[] { ("width", 400), ("plot_preview", true), ("plot_style", "none") },
                }
            )
            {
                using (SKBitmap inApp = Decode(await attached.CallRawAsync("render_png", arguments)))
                using (SKBitmap onFile = Decode(await file.CallRawAsync("render_png", arguments)))
                {
                    SamePixels(inApp, onFile);
                }
            }

            // The preview is not the canvas's picture: the layer that is off the plot is left out.
            using (SKBitmap canvas = Decode(await attached.CallRawAsync("render_png", ("width", 400))))
            using (
                SKBitmap preview = Decode(
                    await attached.CallRawAsync("render_png", ("width", 400), ("plot_preview", true))
                )
            )
            {
                Assert.NotEqual(canvas.Bytes, preview.Bytes);
            }

            JsonNode plotInApp = await attached.CallAsync(
                "plot_pdf",
                ("path", Path.Combine(folder, "app.pdf")),
                ("plot_style", "monochrome.ctb")
            );
            JsonNode plotOnFile = await file.CallAsync(
                "plot_pdf",
                ("path", Path.Combine(folder, "file.pdf")),
                ("plot_style", "monochrome.ctb")
            );
            Assert.Equal(plotOnFile["sheet"].ToJsonString(), plotInApp["sheet"].ToJsonString());
            Assert.Equal((string)plotOnFile["scale"], (string)plotInApp["scale"]);
            JsonNode published = await attached.CallAsync(
                "publish_pdf",
                ("path", Path.Combine(folder, "published.pdf")),
                ("sheets", new object[] { new { plot_style = "grayscale.ctb" }, new { } }),
                ("plot_style", "monochrome.ctb")
            );
            Assert.Equal(2, published["pages"].AsArray().Count);

            string refused = await attached.FailAsync(
                "render_png",
                ("plot_preview", true),
                ("plot_style", "nosuch.ctb")
            );
            Assert.Contains("no plot style table nosuch.ctb", refused);
            Assert.Contains("monochrome.ctb", refused);
            Assert.Contains(
                "no plot style table nosuch.ctb",
                await attached.FailAsync(
                    "plot_pdf",
                    ("path", Path.Combine(folder, "x.pdf")),
                    ("plot_style", "nosuch.ctb")
                )
            );
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(7, proxy.Count("renderPng"));
            Assert.Equal(1, proxy.Count("publishPdf"));
        }

        [Fact]
        public async Task An_app_without_the_plotStyle_feature_is_asked_for_a_copy_to_draw_a_preview_from()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appstyleold"));
            string folder = TestFolder.Make("appstyleoldout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, stripFeatures: true);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            using (
                SKBitmap inApp = Decode(
                    await attached.CallRawAsync(
                        "render_png",
                        ("width", 300),
                        ("plot_preview", true),
                        ("plot_style", "monochrome.ctb")
                    )
                )
            )
            using (
                SKBitmap onFile = Decode(
                    await file.CallRawAsync(
                        "render_png",
                        ("width", 300),
                        ("plot_preview", true),
                        ("plot_style", "monochrome.ctb")
                    )
                )
            )
            {
                SamePixels(inApp, onFile);
            }

            await attached.CallAsync(
                "plot_pdf",
                ("path", Path.Combine(folder, "old.pdf")),
                ("plot_style", "monochrome.ctb")
            );
            Assert.Equal(0, proxy.Count("renderPng"));
            Assert.Equal(0, proxy.Count("plotPdf"));
            Assert.True(proxy.Count("database") >= 2);
        }

        [Fact]
        public async Task Export_svg_is_written_by_the_app_and_equals_the_file_of_the_same_drawing()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appsvg"));
            string folder = TestFolder.Make("appsvgout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            JsonNode fromApp = await attached.CallAsync(
                "export_svg",
                ("path", Path.Combine(folder, "app.svg")),
                ("width", 400),
                ("background", "dark")
            );
            JsonNode fromFile = await file.CallAsync(
                "export_svg",
                ("path", Path.Combine(folder, "file.svg")),
                ("width", 400),
                ("background", "dark")
            );

            Assert.Equal(
                File.ReadAllText(Path.Combine(folder, "file.svg")),
                File.ReadAllText(Path.Combine(folder, "app.svg"))
            );
            Assert.Equal((long)fromFile["bytes"], (long)fromApp["bytes"]);
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(1, proxy.Count("exportSvg"));
        }

        [Fact]
        public async Task Save_as_of_the_app_is_written_by_the_app_as_a_copy_and_the_drawing_stays_as_it_was()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appsave"));
            string folder = TestFolder.Make("appsaveout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await attached.CallAsync("add_text", ("text", "UNSAVED"), ("at", new[] { 20.0, 70.0 }), ("height", 6.0));

            JsonNode dxf = await attached.CallAsync(
                "save_as",
                ("path", Path.Combine(folder, "copy.dxf")),
                ("version", "2013")
            );
            JsonNode dwg = await attached.CallAsync(
                "save_as",
                ("path", Path.Combine(folder, "copy.dwg")),
                ("version", "2010")
            );

            Assert.Equal("dxf", (string)dxf["format"]);
            Assert.Equal("AC1027", (string)dxf["version"]);
            Assert.Equal(new FileInfo((string)dxf["path"]).Length, (long)dxf["bytes"]);
            Assert.Equal("AC1024", Encoding.ASCII.GetString(File.ReadAllBytes((string)dwg["path"]), 0, 6));
            Assert.Equal(5, CadDocument.Open((string)dxf["path"]).ModelSpace.Block.Count(e => !e.IsErased));
            Assert.Equal(5, CadDocument.Open((string)dwg["path"]).ModelSpace.Block.Count(e => !e.IsErased));
            JsonNode info = await attached.CallAsync("info");
            Assert.Equal(path, (string)info["path"]);
            Assert.True((bool)info["modified"]);
            Assert.Contains("open drawing's own file", await attached.FailAsync("save_as", ("path", path)));
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(2, proxy.Count("saveCopy"));
        }

        [Fact]
        public async Task The_last_steps_of_a_plan_plot_and_copy_the_app_while_the_plan_holds_its_group_of_undo_steps_open()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appplan"));
            string folder = TestFolder.Make("appplanout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            string steps = JsonSerializer.Serialize(
                new object[]
                {
                    new { tool = "add_line", arguments = new { start = new[] { 0, 0 }, end = new[] { 50, 0 } } },
                    new { tool = "plot_pdf", arguments = new { path = Path.Combine(folder, "plan.pdf") } },
                    new { tool = "save_as", arguments = new { path = Path.Combine(folder, "plan.dxf") } },
                }
            );

            JsonNode result = await attached.CallAsync("run_plan", ("steps", JsonNode.Parse(steps)));

            Assert.True((bool)result["ok"], (string)result["message"]);
            Assert.Equal(
                5,
                CadDocument.Open(Path.Combine(folder, "plan.dxf")).ModelSpace.Block.Count(e => !e.IsErased)
            );
            Assert.True(new FileInfo(Path.Combine(folder, "plan.pdf")).Length > 100);
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(1, proxy.Count("saveCopy"));
        }

        [Fact]
        public async Task A_copy_of_the_app_is_still_written_while_the_user_has_a_command_running_in_it()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appbusy"));
            string folder = TestFolder.Make("appbusyout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness user = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = proxy.Folder,
                    AllowScripts = true,
                }
            );
            await user.CallAsync("run_command", ("text", "LINE 0,0 10,10"));
            Assert.True((bool)(await user.CallAsync("command_history"))["running"]);

            JsonNode copy = await user.CallAsync("save_as", ("path", Path.Combine(folder, "busy.dxf")));
            await user.CallAsync("plot_pdf", ("path", Path.Combine(folder, "busy.pdf")));
            using (SKBitmap picture = Decode(await user.CallRawAsync("render_png", ("width", 200))))
            {
                Assert.Equal(200, picture.Width);
            }

            Assert.True(4 <= CadDocument.Open((string)copy["path"]).ModelSpace.Block.Count(e => !e.IsErased));
            Assert.True((bool)(await user.CallAsync("command_history"))["running"]);
            Assert.Equal(0, proxy.Count("database"));
        }

        [Fact]
        public async Task Dump_and_compare_of_the_app_go_through_a_file_the_app_writes_and_never_ask_for_the_drawing()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appdump"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            string name = "appdump-" + Guid.NewGuid().ToString("N") + ".dxf";
            string dump = null;

            try
            {
                dump = (string)(await attached.CallAsync("dump_drawing", ("path", name)))["path"];
                Assert.Equal(4, CadDocument.Open(dump).ModelSpace.Block.Count(e => !e.IsErased));

                JsonNode line = await attached.CallAsync(
                    "add_line",
                    ("start", new[] { 0.0, 0.0 }),
                    ("end", new[] { 30.0, 40.0 })
                );
                JsonNode diff = await attached.CallAsync("compare_drawings", ("a", name), ("b", "current"));
                Assert.Equal(1, (int)diff["addedCount"]);
                Assert.Equal(0, (int)diff["removedCount"]);
                Assert.Equal(0, (int)diff["changedCount"]);
                Assert.Equal((string)line["handle"], (string)diff["added"][0]["handle"]);

                Assert.True(
                    (bool)(await attached.CallAsync("compare_drawings", ("a", "current"), ("b", "current")))["same"]
                );
                Assert.Equal(0, proxy.Count("database"));
            }
            finally
            {
                if (dump != null && File.Exists(dump))
                {
                    File.Delete(dump);
                }
            }
        }

        [Fact]
        public async Task Audit_of_the_app_checks_the_drawing_in_the_app_and_writes_nothing_into_it()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appaudit"));
            string folder = TestFolder.Make("appauditout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy, readOnly: true);
            await using McpHarness writer = await Attach(proxy);
            await using McpHarness file = await OnFile(path);
            await writer.CallAsync("save_as", ("path", Path.Combine(folder, "before.dxf")));

            JsonNode audit = await attached.CallAsync("audit");
            JsonNode onFile = await file.CallAsync("audit");

            await writer.CallAsync("save_as", ("path", Path.Combine(folder, "after.dxf")));
            Assert.Equal(
                File.ReadAllBytes(Path.Combine(folder, "before.dxf")),
                File.ReadAllBytes(Path.Combine(folder, "after.dxf"))
            );
            Assert.Equal(onFile["found"].ToString(), audit["found"].ToString());
            Assert.Equal(onFile["kinds"].ToJsonString(), audit["kinds"].ToJsonString());
            Assert.False((bool)(await attached.CallAsync("info"))["modified"]);
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(1, proxy.Count("audit"));
        }

        [Fact]
        public async Task Timings_of_a_render_in_the_app_are_timed_by_the_app_and_ask_for_no_drawing()
        {
            using TestApp app = TestApp.Start();
            await app.OpenAsync(Drawings.Plate(TestFolder.Make("apptimings")));
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy, readOnly: true);

            JsonNode render = await attached.CallAsync("timings", ("what", "render"), ("runs", 3));
            JsonNode regen = await attached.CallAsync("timings", ("what", "regen"), ("runs", 2));

            Assert.Equal(3, render["ms"].AsArray().Count);
            Assert.Equal(2, regen["ms"].AsArray().Count);
            Assert.Equal("app", (string)render["mode"]);
            Assert.True((double)render["medianMs"] > 0.0);
            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(2, proxy.Count("timings"));
        }

        [Fact]
        public async Task Export_to_file_is_written_by_the_app_and_the_text_never_crosses_the_pipe()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appexport"));
            string folder = TestFolder.Make("appexportout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            foreach (string what in new[] { "json", "graph" })
            {
                JsonNode fromApp = await attached.CallAsync(
                    "export_to_file",
                    ("what", what),
                    ("path", Path.Combine(folder, what + "-app.json"))
                );
                JsonNode fromFile = await file.CallAsync(
                    "export_to_file",
                    ("what", what),
                    ("path", Path.Combine(folder, what + "-file.json"))
                );

                Assert.Equal((long)fromFile["bytes"], (long)fromApp["bytes"]);
                Assert.Equal(new FileInfo((string)fromApp["path"]).Length, (long)fromApp["bytes"]);
                Assert.Equal(
                    File.ReadAllBytes(Path.Combine(folder, what + "-file.json")).Length,
                    File.ReadAllBytes(Path.Combine(folder, what + "-app.json")).Length
                );
            }

            Assert.Equal(2, proxy.Count("export"));
            Assert.All(proxy.Bytes("export"), bytes => Assert.True(bytes < 2000, "The text of the export was sent."));
            Assert.Equal(0, proxy.Count("database"));
            Assert.Contains(
                "is there already",
                await attached.FailAsync(
                    "export_to_file",
                    ("what", "json"),
                    ("path", Path.Combine(folder, "json-app.json"))
                )
            );
        }

        [Fact]
        public async Task An_app_that_announces_no_features_is_drawn_from_a_copy_as_before_and_a_copy_too_big_for_the_pipe_says_to_update()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appold"));
            string folder = TestFolder.Make("appoldout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, stripFeatures: true);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);

            using (SKBitmap inApp = Decode(await attached.CallRawAsync("render_png", ("width", 300))))
            using (SKBitmap onFile = Decode(await file.CallRawAsync("render_png", ("width", 300))))
            {
                SamePixels(inApp, onFile);
            }

            JsonNode plot = await attached.CallAsync("plot_pdf", ("path", Path.Combine(folder, "old.pdf")));
            Assert.Equal(new FileInfo((string)plot["path"]).Length, (long)plot["bytes"]);
            await attached.CallAsync("save_as", ("path", Path.Combine(folder, "old.dxf")));
            Assert.Equal(0, proxy.Count("renderPng"));
            Assert.Equal(0, proxy.Count("plotPdf"));
            Assert.Equal(0, proxy.Count("saveCopy"));
            Assert.True(proxy.Count("database") >= 3);

            proxy.FailOp("database", TooLong);
            string said = await attached.FailAsync("render_png", ("width", 300));
            Assert.Contains("channel takes", said);
            Assert.Contains("older than the MCP server", said);
            Assert.Contains(
                "older than the MCP server",
                await attached.FailAsync("plot_pdf", ("path", Path.Combine(folder, "old2.pdf")))
            );
        }

        [Fact]
        public async Task A_host_that_cannot_draw_from_outside_is_asked_once_and_the_tool_takes_the_copy_instead()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("appnoseam"));
            string folder = TestFolder.Make("appnoseamout");
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy);
            await using McpHarness file = await OnFile(path);
            proxy.FailOp("renderPng", "This OpenCAD2D cannot draw from outside: its host has no drawing of its own.");
            proxy.FailOp("plotPdf", "This OpenCAD2D cannot draw from outside: its host has no drawing of its own.");

            using (SKBitmap inApp = Decode(await attached.CallRawAsync("render_png", ("width", 300))))
            using (SKBitmap onFile = Decode(await file.CallRawAsync("render_png", ("width", 300))))
            {
                SamePixels(inApp, onFile);
            }

            JsonNode plot = await attached.CallAsync("plot_pdf", ("path", Path.Combine(folder, "noseam.pdf")));
            Assert.True(File.Exists((string)plot["path"]));
            Assert.True(proxy.Count("database") >= 2);
        }
    }
}
