using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A plan that goes on after a step fails (stop_on_error false) keeps what worked and takes back only the step that failed
    /// (F15); a command that writes or replaces the file is refused wherever it stands in the text of run_command, not only at
    /// its start (F03).
    /// </summary>
    public class Rem8PlanTests
    {
        private static async Task<JsonNode> Plan(McpHarness harness, string steps, bool stop) =>
            await harness.CallAsync(
                "run_plan",
                ("steps", JsonNode.Parse(steps)),
                ("dry_run", false),
                ("stop_on_error", stop)
            );

        [Fact]
        public async Task AFailedStep_WhenThePlanGoesOn_TakesBackItsOwnEditsAlone_AndTheRestIsKept()
        {
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = Drawings.Plate(TestFolder.Make("rem8-f15")) }
            );
            string line = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 10.0 }), ("end", new[] { 50.0, 10.0 })))[
                    "handle"
                ];
            int before = (int)(await harness.CallAsync("info"))["entityCount"];

            JsonNode plan = await Plan(
                harness,
                "[{\"id\":\"s1\",\"tool\":\"add_line\",\"arguments\":{\"start\":[0,20],\"end\":[50,20]}},"
                    + "{\"id\":\"s2\",\"tool\":\"set_properties\",\"arguments\":{\"handles\":[\""
                    + line
                    + "\"],\"linetype\":\"NO_SUCH_LT\"}},"
                    + "{\"id\":\"s3\",\"tool\":\"add_circle\",\"arguments\":{\"center\":[100,100],\"radius\":5}}]",
                stop: false
            );

            Assert.True((bool)plan["steps"][0]["ok"], plan.ToJsonString());
            Assert.False((bool)plan["steps"][1]["ok"], plan.ToJsonString());
            Assert.True((bool)plan["steps"][2]["ok"], plan.ToJsonString());
            Assert.Equal(before + 2, (int)(await harness.CallAsync("info"))["entityCount"]);
            Assert.Equal("0", (string)(await harness.CallAsync("get_entity", ("handle", line)))["layer"]);
            string first = (string)plan["steps"][0]["result"]["handle"];
            Assert.Equal("LINE", (string)(await harness.CallAsync("get_entity", ("handle", first)))["kind"]);
        }

        [Theory]
        [InlineData("CIRCLE 0,0 5\nQSAVE")]
        [InlineData("CIRCLE 0,0 5 SAVE")]
        [InlineData("REGEN\nCIRCLE 0,0 5\nU")]
        public async Task ACommandThatWritesTheFileOrStepsThroughTheHistory_IsRefusedWhereverItStands(string text)
        {
            string file = Drawings.Plate(TestFolder.Make("rem8-f03"));
            byte[] before = File.ReadAllBytes(file);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = file, AllowScripts = true }
            );

            JsonNode plan = await Plan(
                harness,
                "[{\"tool\":\"run_command\",\"arguments\":{\"text\":" + JsonValue.Create(text)!.ToJsonString() + "}}]",
                stop: true
            );

            Assert.False((bool)plan["ok"], plan.ToJsonString());
            Assert.Contains("is not allowed to start", (string)plan["steps"][0]["error"]);
            Assert.Equal(before, File.ReadAllBytes(file));
        }

        [Fact]
        public async Task TheUndoOptionOfALine_IsNotTheUndoCommand_AndIsNotRefused()
        {
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = Drawings.Plate(TestFolder.Make("rem8-f03-u")), AllowScripts = true }
            );
            int before = (int)(await harness.CallAsync("info"))["entityCount"];

            JsonNode plan = await Plan(
                harness,
                "[{\"tool\":\"run_command\",\"arguments\":{\"text\":\"LINE 0,0 10,10 20,20\\nU\\n30,30\\n\\n\"}}]",
                stop: true
            );

            Assert.True((bool)plan["ok"], plan.ToJsonString());
            Assert.Equal(before + 2, (int)(await harness.CallAsync("info"))["entityCount"]);
        }

        [Fact]
        public async Task ARefusedCommandOnALine_ThatGoesOnToDrawACircle_DrawsNothingAfterIt_WhenThePlanGoesOn()
        {
            string file = Drawings.Plate(TestFolder.Make("rem8-f03-line"));
            byte[] before = File.ReadAllBytes(file);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = file, AllowScripts = true }
            );
            int count = (int)(await harness.CallAsync("info"))["entityCount"];

            JsonNode plan = await Plan(
                harness,
                "[{\"tool\":\"run_command\",\"arguments\":{\"text\":\"SAVE CIRCLE 0,0 9\"}}]",
                stop: false
            );

            Assert.False((bool)plan["ok"], plan.ToJsonString());
            Assert.Contains("is not allowed to start", (string)plan["steps"][0]["error"]);
            Assert.Equal(count, (int)(await harness.CallAsync("info"))["entityCount"]);
            Assert.Equal(before, File.ReadAllBytes(file));
        }

        [Fact]
        public async Task ARunCommandThatFailsAfterItsFirstCommandEnded_KeepsWhatItMade_WhenThePlanGoesOn()
        {
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = Drawings.Plate(TestFolder.Make("rem8-keep")), AllowScripts = true }
            );
            int count = (int)(await harness.CallAsync("info"))["entityCount"];

            JsonNode plan = await Plan(
                harness,
                "[{\"id\":\"s1\",\"tool\":\"run_command\",\"arguments\":{\"text\":\"CIRCLE 0,0 5\\nQSAVE\"}},"
                    + "{\"id\":\"s2\",\"tool\":\"add_line\",\"arguments\":{\"start\":[0,20],\"end\":[50,20]}}]",
                stop: false
            );

            Assert.False((bool)plan["steps"][0]["ok"], plan.ToJsonString());
            Assert.True((bool)plan["steps"][1]["ok"], plan.ToJsonString());
            Assert.Equal(count + 2, (int)(await harness.CallAsync("info"))["entityCount"]);
        }

        [Fact]
        public async Task AToolStepThatFailsAfterAPartialEdit_TakesBackThatEditToo_AndNoMore_WhenThePlanGoesOn()
        {
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = Drawings.Plate(TestFolder.Make("rem8-partial")) }
            );
            string line = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 10.0 }), ("end", new[] { 50.0, 10.0 })))[
                    "handle"
                ];
            string colorBefore = (string)(await harness.CallAsync("get_entity", ("handle", line)))["color"];

            JsonNode plan = await Plan(
                harness,
                "[{\"id\":\"s1\",\"tool\":\"add_circle\",\"arguments\":{\"center\":[100,100],\"radius\":5}},"
                    + "{\"id\":\"s2\",\"tool\":\"set_properties\",\"arguments\":{\"handles\":[\""
                    + line
                    + "\"],\"color\":3,\"linetype\":\"NO_SUCH_LT\"}},"
                    + "{\"id\":\"s3\",\"tool\":\"add_circle\",\"arguments\":{\"center\":[120,100],\"radius\":5}}]",
                stop: false
            );

            Assert.Equal(new[] { true, false, true }, plan["steps"].AsArray().Select(s => (bool)s["ok"]).ToArray());
            Assert.Equal(colorBefore, (string)(await harness.CallAsync("get_entity", ("handle", line)))["color"]);
            string first = (string)plan["steps"][0]["result"]["handle"];
            Assert.Equal("CIRCLE", (string)(await harness.CallAsync("get_entity", ("handle", first)))["kind"]);
        }
    }
}
