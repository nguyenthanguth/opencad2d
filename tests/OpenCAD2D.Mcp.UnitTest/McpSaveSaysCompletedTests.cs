using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The save tool says what it put into a file that lacked what AutoCAD needs to open it.</summary>
    public sealed class McpSaveSaysCompletedTests
    {
        [Fact]
        public async Task Save_says_what_it_put_into_a_file_that_lacked_it()
        {
            string folder = TestFolder.Make("savesays");
            string path = Path.Combine(folder, "bare.dxf");
            File.WriteAllText(
                path,
                "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|0|ENDSEC|0|EOF|".Replace(
                    '|',
                    '\n'
                )
            );

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });
            var saved = await harness.CallAsync("save");

            Assert.StartsWith("The file lacked what AutoCAD needs", (string)saved["leftOut"][0]);
        }
    }
}
