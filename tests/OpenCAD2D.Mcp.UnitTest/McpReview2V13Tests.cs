using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The faults the second review of the MCP server found: run_command at a prompt for text, compare_drawings and a restarted app.</summary>
    public class McpReview2V13Tests
    {
        private static Task<McpHarness> Plate(string name) =>
            McpHarness.StartAsync(new McpOptions { File = Drawings.Plate(TestFolder.Make(name)), AllowScripts = true });

        private static async Task<string[]> Texts(McpHarness harness) =>
            (await harness.CallAsync("query_entities", ("kinds", new[] { "TEXT" })))["entities"]
                .AsArray()
                .Select(e => (string)e["geometry"]["text"])
                .OrderBy(t => t, StringComparer.Ordinal)
                .ToArray();

        [Fact]
        public async Task Run_command_on_a_file_takes_the_text_of_TEXT_whole_with_its_space()
        {
            await using McpHarness harness = await Plate("textspace");

            JsonNode result = await harness.CallAsync("run_command", ("text", "TEXT\n0,0\n2.5\n0\nRoom 101\n"));

            Assert.Equal(new[] { "PLATE", "Room 101" }, await Texts(harness));
            Assert.DoesNotContain("Unknown command", (string)result["output"]);
        }

        [Fact]
        public async Task Run_command_on_a_file_takes_the_text_of_TEXT_with_its_space_after_the_height_and_angle_on_one_line()
        {
            await using McpHarness harness = await Plate("textline");

            JsonNode result = await harness.CallAsync("run_command", ("text", "TEXT 0,0 2.5 0 Room 101\n"));

            Assert.Equal(new[] { "PLATE", "Room 101" }, await Texts(harness));
            Assert.DoesNotContain("Unknown command", (string)result["output"]);
        }

        [Fact]
        public async Task Run_command_on_a_file_still_types_the_words_of_a_plain_line_one_after_another()
        {
            await using McpHarness harness = await Plate("plainwords");

            // Blanks around and between the words are not Enter, as before.
            await harness.CallAsync("run_command", ("text", "  LINE   0,0 10,0 \n"));
            await harness.CallAsync("run_command", ("text", "LINE 0,10 10,10 " + Drawings.TwoEnters));

            JsonNode lines = await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" }));
            Assert.Equal(3, lines["entities"].AsArray().Count);
        }

        [Fact]
        public async Task Run_command_on_a_file_matches_typed_string_rules_and_supports_minus_text_and_minus_mtext()
        {
            await using McpHarness harness = await Plate("v13spaces");

            await harness.CallAsync("run_command", ("text", "-LAYER\nN\nL1 S L1\nS\nL1 S L1\n\n"));
            JsonNode vars = await harness.CallAsync("get_variables", ("names", new[] { "CLAYER" }));
            Assert.Equal("L1 S L1", (string)vars["variables"][0]["value"]);

            JsonNode gs = await harness.CallAsync(
                "run_command",
                (
                    "text",
                    "(list (getstring \"A: \") (getstring \"B: \"))\nab cd\n(getstring \"Q: \")\n\"ab cd\"\n(getstring T \"T: \")\nab cd\n"
                )
            );
            string output = (string)gs["output"];
            Assert.Contains("(\"ab\" \"cd\")", output);
            Assert.Contains("\"ab cd\"", output);

            await harness.CallAsync("run_command", ("text", "-TEXT 0,0 2.5 0 Hello World\n"));
            Assert.Equal(new[] { "Hello World", "PLATE" }, await Texts(harness));

            await harness.CallAsync("run_command", ("text", "-MTEXT 0,20 50,10 One line MText\n\n"));
            JsonNode mtexts = await harness.CallAsync("query_entities", ("kinds", new[] { "MTEXT" }));
            Assert.Equal("One line MText", (string)mtexts["entities"][0]["geometry"]["text"]);
        }

        [Theory]
        [InlineData("..\\")]
        [InlineData("sub\\")]
        [InlineData("../")]
        public async Task Compare_drawings_looks_in_the_debug_folder_only_for_a_bare_file_name(string prefix)
        {
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = Drawings.Plate(TestFolder.Make("comparerel")) }
            );
            string debug = McpKit.DebugFolder();
            string name = "v13-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".dxf";
            Directory.CreateDirectory(Path.Combine(debug, "sub"));
            string inFolder = Path.Combine(debug, name);
            File.Copy(Drawings.Plate(TestFolder.Make("comparerelsrc")), inFolder);
            string outside = Path.Combine(Path.GetDirectoryName(debug), name);
            File.Copy(inFolder, outside);
            string inSub = Path.Combine(debug, "sub", name);
            File.Copy(inFolder, inSub);

            try
            {
                // A bare name is a dump of the debug folder, as before.
                Assert.True((bool)(await harness.CallAsync("compare_drawings", ("a", name)))["same"]);

                string refused = await harness.FailAsync("compare_drawings", ("a", prefix + name));

                Assert.Contains("Give a full path", refused);
            }
            finally
            {
                File.Delete(inFolder);
                File.Delete(outside);
                File.Delete(inSub);
            }
        }

        [Fact]
        public void An_app_is_running_only_while_its_process_is_the_one_that_started_when_its_file_said()
        {
            var self = System.Diagnostics.Process.GetCurrentProcess();
            DateTime started = self.StartTime.ToUniversalTime();

            Assert.True(McpSession.IsRunning(self.Id, started));
            Assert.True(McpSession.IsRunning(self.Id, started.AddSeconds(1)));
            Assert.True(McpSession.IsRunning(self.Id, DateTime.MinValue));

            // The id was taken by another process, started later: the app that had it is gone.
            Assert.False(McpSession.IsRunning(self.Id, started.AddMinutes(-5)));
            Assert.False(McpSession.IsRunning(self.Id, started.AddMinutes(5)));
        }

        [Fact]
        public void An_app_whose_process_is_not_there_is_not_running()
        {
            var gone = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true }
            );
            int id = gone.Id;
            DateTime started = gone.StartTime.ToUniversalTime();
            gone.WaitForExit();
            gone.Dispose();

            Assert.False(McpSession.IsRunning(id, started));
        }
    }
}
