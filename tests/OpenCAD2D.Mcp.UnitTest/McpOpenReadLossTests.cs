using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>What <c>open_drawing</c> says of a file that was not read whole.</summary>
    public class McpOpenReadLossTests
    {
        [Fact]
        public async Task Open_drawing_lists_what_could_not_be_read_and_nothing_for_a_whole_file()
        {
            string folder = TestFolder.Make("readloss");
            string plate = Drawings.Plate(folder);

            // A drawing of R12 with a polyline of R14, which the conversion cannot take: it is opened as it was, and said.
            string old = Path.Combine(folder, "old.dxf");
            File.WriteAllText(
                old,
                (
                    "0|SECTION|2|HEADER|9|$ACADVER|1|AC1009|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|5|A0|8|0|10|0|20|0|11|100|21|0|"
                    + "0|LWPOLYLINE|5|A5|8|0|90|2|70|0|10|0|20|0|10|5|20|5|0|ENDSEC|0|EOF|"
                ).Replace('|', '\n'),
                new UTF8Encoding(false)
            );
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = plate });

            JsonNode opened = await harness.CallAsync("open_drawing", ("path", old));

            Assert.Contains(opened["notRead"].AsArray(), l => l.GetValue<string>().Contains("LWPOLYLINE"));
            JsonNode whole = await harness.CallAsync("open_drawing", ("path", plate));
            Assert.Null(whole["notRead"]);
        }
    }
}
