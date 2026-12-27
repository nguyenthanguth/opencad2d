using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A drawing app with no window (<c>tests/OpenCAD2D.Remote.TestServer</c>) in a process of its own, which announces itself in a
    /// folder of the test's own: the maintainer's running app is never looked at. Ended with <c>quit</c>, and by itself after a few
    /// minutes if the test run died.
    /// </summary>
    internal sealed class TestApp : IDisposable
    {
        private readonly Process _process;

        private TestApp(Process process, string folder, int processId)
        {
            _process = process;
            Folder = folder;
            ProcessId = processId;
        }

        /// <summary>Gets the folder the app announced itself in.</summary>
        public string Folder { get; }

        public int ProcessId { get; }

        /// <summary>Sends one control line (such as <c>tools</c>, <c>run NAME TOKEN</c>, or <c>escape</c>) to the test app and reads its reply line.</summary>
        internal string Tell(string line)
        {
            _process.StandardInput.WriteLine(line);
            _process.StandardInput.Flush();
            return _process.StandardOutput.ReadLine();
        }

        /// <summary>
        /// Opens a drawing file in the app through a server of its own that may write, as the user does with File, Open: a server
        /// attached read-only is refused <c>open_drawing</c> and <c>new_drawing</c>, which replace the drawing the user has open.
        /// </summary>
        public async Task OpenAsync(string path)
        {
            await using McpHarness opener = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = Folder }
            );
            await opener.CallAsync("open_drawing", ("path", path));
        }

        /// <summary>Makes a blank drawing in the app through a server of its own that may write.</summary>
        public async Task NewAsync()
        {
            await using McpHarness opener = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = Folder }
            );
            await opener.CallAsync("new_drawing");
        }

        /// <summary>Gets the path to the built <c>OpenCAD2D.Remote.TestServer.exe</c>.</summary>
        internal static string ExePath()
        {
            string baseDirectory = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            string config = new DirectoryInfo(baseDirectory).Parent.Name;
            string tests = new DirectoryInfo(baseDirectory).Parent.Parent.Parent.Parent.FullName;
            string exe = Path.Combine(
                tests,
                "OpenCAD2D.Remote.TestServer",
                "bin",
                config,
                "net8.0",
                "OpenCAD2D.Remote.TestServer.exe"
            );
            Assert.True(File.Exists(exe), "The remote test server is not built: " + exe);
            return exe;
        }

        /// <summary>Starts the test server and waits until it listens.</summary>
        public static TestApp Start(string folder = null)
        {
            string exe = ExePath();
            folder = folder ?? TestFolder.Make("app");
            var process = Process.Start(
                new ProcessStartInfo(exe, "--folder \"" + folder + "\" --minutes 5")
                {
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            );
            string ready = process.StandardOutput.ReadLine();
            Assert.StartsWith("READY ", ready);
            return new TestApp(process, folder, int.Parse(ready.Split(' ')[2]));
        }

        public void Dispose()
        {
            try
            {
                _process.StandardInput.WriteLine("quit");
                _process.StandardInput.Flush();

                if (!_process.WaitForExit(10000))
                {
                    _process.Kill();
                }
            }
            catch (InvalidOperationException) { }
            catch (IOException) { }
            finally
            {
                _process.Dispose();
            }
        }
    }

    /// <summary>A scripted session of an agent attached to a running app, through its Remote API.</summary>
    public class McpAttachTests
    {
        private static async Task<McpHarness> Attach(TestApp app, bool readOnly = false, bool scripts = false)
        {
            McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    ReadOnly = readOnly,
                    AllowScripts = scripts,
                }
            );
            return harness;
        }

        [Fact]
        public async Task Without_an_app_every_tool_says_so_and_the_server_stays_up()
        {
            string folder = TestFolder.Make("noapp");
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = folder }
            );

            string message = await harness.FailAsync("info");

            Assert.Contains("No OpenCAD2D is running", message);
        }

        [Fact]
        public async Task With_the_apps_start_tab_in_front_a_tool_says_so_and_not_that_no_drawing_is_open()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("starttab"));
            await app.OpenAsync(path);
            Assert.Equal("DONE", app.Tell("start"));
            await using McpHarness harness = await Attach(app);

            string message = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 100.0, 100.0 })
            );

            Assert.Contains("Start tab", message);
            Assert.Contains("plate.dxf", message);
            Assert.DoesNotContain("no drawing open", message);
        }

        [Fact]
        public async Task An_agent_attached_to_an_app_opens_a_drawing_reads_it_and_draws_in_it()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attached"));
            await using McpHarness harness = await Attach(app);

            JsonNode opened = await harness.CallAsync("open_drawing", ("path", path));
            Assert.Equal("app", (string)opened["mode"]);
            Assert.Equal("plate.dxf", (string)opened["name"]);

            JsonNode info = await harness.CallAsync("info");
            Assert.Equal("app", (string)info["mode"]);
            Assert.Equal(4, (int)info["entityCount"]);
            Assert.Equal(200.0, (double)info["extents"][2], 3);

            JsonNode line = await harness.CallAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 100.0, 100.0 })
            );
            await harness.CallAsync("add_text", ("text", "OVER"), ("at", new[] { 80.0, 48.0 }), ("height", 5.0));
            await harness.CallAsync(
                "add_linear_dim",
                ("first", new[] { 0.0, 0.0 }),
                ("second", new[] { 200.0, 0.0 }),
                ("location", new[] { 100.0, -20.0 })
            );
            Assert.Equal(7, (int)(await harness.CallAsync("info"))["entityCount"]);

            JsonNode lines = await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" }));
            Assert.Contains(lines["entities"].AsArray(), e => (string)e["handle"] == (string)line["handle"]);

            JsonNode found = await harness.CallAsync("overlaps");
            Assert.True((int)found["total"] >= 1);

            JsonNode box = await harness.CallAsync("bounds", ("handles", new[] { (string)line["handle"] }));
            Assert.Equal(100.0, (double)box["rows"][0]["box"][2], 3);

            JsonNode circles = await harness.CallAsync("query_entities", ("kinds", new[] { "CIRCLE" }));
            string circle = (string)circles["entities"][0]["handle"];
            await harness.CallAsync("move", ("handles", new[] { circle }), ("delta", new[] { 10.0, 0.0 }));
            JsonNode moved = (await harness.CallAsync("query_entities", ("kinds", new[] { "CIRCLE" })))["entities"][0];
            Assert.Equal(110.0, (double)moved["geometry"]["center"][0], 3);
            await harness.CallAsync("set_properties", ("handles", new[] { circle }), ("layer", "Notes"));
            JsonNode relayered = (await harness.CallAsync("query_entities", ("kinds", new[] { "CIRCLE" })))["entities"][
                0
            ];
            Assert.Equal("Notes", (string)relayered["layer"]);
            await harness.CallAsync("erase", ("handles", new[] { circle }));
            Assert.Equal(6, (int)(await harness.CallAsync("info"))["entityCount"]);

            await harness.CallAsync("undo");
            Assert.Equal(7, (int)(await harness.CallAsync("info"))["entityCount"]);
        }

        /// <summary>The number of pixels of a PNG that are red (the colour of the lines the tests add, ACI 1).</summary>
        private static int RedPixels(CallToolResult result)
        {
            byte[] png = Assert.Single(result.Content.OfType<ImageContentBlock>()).DecodedData.ToArray();

            using (SKBitmap bitmap = SKBitmap.Decode(png))
            {
                int red = 0;

                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        SKColor c = bitmap.GetPixel(x, y);

                        if (c.Red > c.Green + 60 && c.Red > c.Blue + 60)
                        {
                            red++;
                        }
                    }
                }

                return red;
            }
        }

        [Fact]
        public async Task Attached_a_picture_shows_what_the_app_has_not_saved_and_the_file_is_never_written()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attachrender"));
            DateTime before = File.GetLastWriteTimeUtc(path);
            byte[] bytes = File.ReadAllBytes(path);
            await using McpHarness harness = await Attach(app);
            await harness.CallAsync("open_drawing", ("path", path));

            CallToolResult first = await harness.CallRawAsync("render_png", ("width", 300), ("height", 200));
            Assert.True(first.IsError != true);
            Assert.Equal(0, RedPixels(first));

            await harness.CallAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 200.0, 100.0 }),
                ("color", 1)
            );
            Assert.True((bool)(await harness.CallAsync("info"))["modified"]);

            CallToolResult again = await harness.CallRawAsync("render_png", ("width", 300), ("height", 200));
            Assert.True(again.IsError != true);
            Assert.True(RedPixels(again) > 100, "The unsaved red line is not in the picture.");
            Assert.Equal(before, File.GetLastWriteTimeUtc(path));
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }

        [Fact]
        public async Task Attached_a_drawing_with_no_file_yet_can_be_drawn()
        {
            using TestApp app = TestApp.Start();
            await using McpHarness harness = await Attach(app);
            await harness.CallAsync("new_drawing");
            await harness.CallAsync("add_circle", ("center", new[] { 0.0, 0.0 }), ("radius", 10.0), ("color", 1));

            CallToolResult picture = await harness.CallRawAsync("render_png", ("width", 200));

            Assert.True(RedPixels(picture) > 50);
        }

        [Fact]
        public async Task Attached_add_layer_makes_a_layer_in_the_app_and_undo_takes_it_back()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attachlayer"));
            await using McpHarness harness = await Attach(app);
            await harness.CallAsync("open_drawing", ("path", path));

            JsonNode made = await harness.CallAsync(
                "add_layer",
                ("name", "Steel"),
                ("color", 3),
                ("lineweight", 50),
                ("locked", true)
            );

            Assert.Equal("Steel", (string)made["name"]);
            JsonNode layers = (await harness.CallAsync("list_layers"))["layers"];
            JsonNode steel = layers.AsArray().Single(l => (string)l["name"] == "Steel");
            Assert.Equal(3, (int)steel["color"]);
            Assert.Equal(50, (int)steel["lineWeight"]);
            Assert.True((bool)steel["locked"]);
            Assert.Contains("already exists", await harness.FailAsync("add_layer", ("name", "STEEL")));

            await harness.CallAsync("undo");
            JsonNode after = (await harness.CallAsync("list_layers"))["layers"];
            Assert.DoesNotContain(after.AsArray(), l => (string)l["name"] == "Steel");
        }

        [Fact]
        public async Task Attached_read_only_and_scripts_are_refused_as_they_are_on_a_file()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attachsafe"));

            await app.OpenAsync(path);

            await using (McpHarness readOnly = await Attach(app, readOnly: true, scripts: true))
            {
                Assert.Contains("--read-only", await readOnly.FailAsync("open_drawing", ("path", path)));
                Assert.Contains(
                    "--read-only",
                    await readOnly.FailAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 1.0, 1.0 }))
                );
                Assert.Contains("--read-only", await readOnly.FailAsync("undo"));
                Assert.Contains("--read-only", await readOnly.FailAsync("run_command", ("text", "REGEN")));
                Assert.Equal(4, (int)(await readOnly.CallAsync("info"))["entityCount"]);
            }

            await using McpHarness noScripts = await Attach(app);
            Assert.Contains("--allow-scripts", await noScripts.FailAsync("run_command", ("text", "REGEN")));
        }

        [Fact]
        public async Task Attached_run_command_types_on_the_apps_command_line_with_allow_scripts()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attachcmd"));
            await using McpHarness harness = await Attach(app, scripts: true);
            await harness.CallAsync("open_drawing", ("path", path));

            JsonNode result = await harness.CallAsync("run_command", ("text", "LINE 0,0 30,40" + Drawings.TwoEnters));

            Assert.NotNull((string)result["output"]);
            Assert.Equal(5, (int)(await harness.CallAsync("info"))["entityCount"]);
        }

        [Fact]
        public async Task Attached_run_command_matches_file_mode_for_spaces_at_string_prompts_and_one_line_text()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attachspaces"));
            await using McpHarness harness = await Attach(app, scripts: true);
            await harness.CallAsync("open_drawing", ("path", path));

            await harness.CallAsync("run_command", ("text", "-LAYER\nN\nL1 S L1\nS\nL1 S L1\n\n"));
            JsonNode vars = await harness.CallAsync("get_variables", ("names", new[] { "CLAYER" }));
            Assert.Equal("L1 S L1", (string)vars["variables"][0]["value"]);

            await harness.CallAsync("run_command", ("text", "TEXT 0,0 2.5 0 Room 101\n\n"));
            await harness.CallAsync("run_command", ("text", "-TEXT 0,10 2.5 0 Hello World\n"));
            await harness.CallAsync("run_command", ("text", "-MTEXT 0,20 50,10 One line MText\n\n"));

            JsonNode texts = await harness.CallAsync("query_entities", ("kinds", new[] { "TEXT" }));
            string[] values = texts["entities"]
                .AsArray()
                .Select(e => (string)e["geometry"]["text"])
                .OrderBy(t => t, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(new[] { "Hello World", "PLATE", "Room 101" }, values);

            JsonNode mtexts = await harness.CallAsync("query_entities", ("kinds", new[] { "MTEXT" }));
            Assert.Equal("One line MText", (string)mtexts["entities"][0]["geometry"]["text"]);
        }
    }
}
