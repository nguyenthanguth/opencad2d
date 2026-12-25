using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>ISAVEBAK set in the MCP server's session: 1, the default, keeps the file a save replaces as a .bak, 0 does not.</summary>
    public class McpIsavebakTests
    {
        [Theory]
        [InlineData("ISAVEBAK\n1\n", true)]
        [InlineData("ISAVEBAK\n0\n", false)]
        public async Task ASaveOverAFile_KeepsItsBackupAsIsavebakSays(string set, bool kept)
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-mcp-bak-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "plan.dxf");
                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { AllowScripts = true });
                await harness.CallAsync("new_drawing");
                await harness.CallAsync("save", ("path", path));
                await harness.CallAsync("run_command", ("text", set));
                await harness.CallAsync("run_command", ("text", "LINE 0,0 10,0\n\n"));
                await harness.CallAsync("save");

                Assert.Equal(kept, File.Exists(Path.Combine(folder, "plan.bak")));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
