using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>save with a path is guarded like the other writers: its extension, a file already there, and a full path.</summary>
    public class McpSaveGuardTests
    {
        [Fact]
        public async Task Save_with_a_path_refuses_a_file_that_is_there_and_leaves_its_bytes_alone()
        {
            string folder = TestFolder.Make("saveguard");
            string path = Drawings.Plate(folder);
            string pdf = Path.Combine(folder, "A-101.pdf");
            string other = Path.Combine(folder, "other.dxf");
            File.WriteAllText(pdf, "the plot");
            File.WriteAllText(other, "another drawing");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            string onPdf = await harness.FailAsync("save", ("path", pdf));
            string onDxf = await harness.FailAsync("save", ("path", other));

            Assert.Contains("is there already", onPdf + onDxf);
            Assert.Equal("the plot", File.ReadAllText(pdf));
            Assert.Equal("another drawing", File.ReadAllText(other));
        }

        [Fact]
        public async Task Save_with_a_path_takes_only_dxf_and_dwg()
        {
            string folder = TestFolder.Make("saveext");
            string path = Drawings.Plate(folder);
            string text = Path.Combine(folder, "x.txt");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            string refused = await harness.FailAsync("save", ("path", text));

            Assert.Contains(".txt", refused);
            Assert.False(File.Exists(text));
        }

        [Fact]
        public async Task Save_with_a_path_replaces_a_file_when_overwrite_is_true_and_the_drawings_own_file_needs_no_overwrite()
        {
            string folder = TestFolder.Make("saveover");
            string path = Drawings.Plate(folder);
            string other = Path.Combine(folder, "other.dxf");
            File.WriteAllText(other, "another drawing");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            JsonNode saved = await harness.CallAsync("save", ("path", other), ("overwrite", true));

            Assert.Equal(other, (string)saved["path"]);
            Assert.Equal(4, CadDocument.Open(other).ModelSpace.Block.Count(e => !e.IsErased));
            // The drawing is now known by other.dxf: saving to that same path again is its own file, not a clash.
            await harness.CallAsync("save", ("path", other));
        }

        [Fact]
        public async Task Save_says_in_its_schema_that_overwrite_is_there()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            var tools = await harness.Client.ListToolsAsync();
            string schema = tools.First(t => t.Name == "save").JsonSchema.GetRawText();

            Assert.Contains("overwrite", schema);
        }

        [Fact]
        public async Task A_relative_path_is_refused_with_a_sentence_that_asks_for_a_full_path()
        {
            string folder = TestFolder.Make("saverel");
            string path = Drawings.Plate(folder);
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            string pdf = await harness.FailAsync("plot_pdf", ("path", "x.pdf"));
            string save = await harness.FailAsync("save", ("path", "x.dxf"));
            string open = await harness.FailAsync("open_drawing", ("path", "plate.dxf"));

            Assert.Contains("full path", pdf);
            Assert.Contains("full path", save);
            Assert.Contains("full path", open);
            Assert.False(File.Exists(Path.GetFullPath("x.pdf")));
        }

        [Fact]
        public async Task Save_with_a_path_ending_in_dwt_writes_a_template_that_opens_as_a_drawing()
        {
            string folder = TestFolder.Make("savedwt");
            string path = Drawings.Plate(folder);
            string template = Path.Combine(folder, "plan.dwt");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            JsonNode saved = await harness.CallAsync("save", ("path", template));

            Assert.Equal(template, (string)saved["path"]);
            Assert.Equal(4, CadDocument.Open(template).ModelSpace.Block.Count(e => !e.IsErased));
            Assert.Equal('A', (char)File.ReadAllBytes(template)[0]);
        }
    }
}
