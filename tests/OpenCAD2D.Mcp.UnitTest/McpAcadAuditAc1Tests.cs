using System;
using System.Linq;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A command the script of run_command leaves asking is cancelled: in AutoCAD 2021 one Esc at a nested prompt of -LAYER only
    /// goes back to its option prompt, so the tool presses Esc until no command runs.
    /// </summary>
    public class McpAcadAuditAc1Tests
    {
        private static async Task<string> Said(McpHarness harness, string text)
        {
            CallToolResult result = await harness.CallRawAsync("run_command", ("text", text));
            return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        }

        [Fact]
        public async Task ALayerSetLeftAskingForAnObject_IsCancelledAsAWhole_AndTheNextCommandIsNotReadAsALayerOption()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { AllowScripts = true });
            await harness.CallAsync("new_drawing");

            string cancelled = await Said(harness, "-LAYER\nS\n\n");
            Assert.Contains("was still asking", cancelled, StringComparison.Ordinal);

            string drew = await Said(harness, "LINE 0,0 10,0\n\n");
            Assert.DoesNotContain("Invalid option keyword", drew, StringComparison.Ordinal);
            Assert.Equal(1, (int)(await harness.CallAsync("info"))["entityCount"]);
        }
    }
}
