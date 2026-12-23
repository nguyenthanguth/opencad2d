using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The server's <c>save</c> keeps the file it replaces as the .bak beside it, as AutoCAD 2021 saves with ISAVEBAK 1, where
    /// the server has the file itself; its <c>save_as</c> is a copy and keeps none.
    /// </summary>
    public class McpSaveBackupTests
    {
        [Fact]
        public async Task Save_keeps_the_file_it_replaces_as_the_bak()
        {
            string folder = TestFolder.Make("fs2-bak");
            string path = Drawings.Plate(folder);
            byte[] before = File.ReadAllBytes(path);
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 15.0, 0.0 }));

            await harness.CallAsync("save");

            string bak = Path.ChangeExtension(path, ".bak");
            Assert.True(File.Exists(bak));
            Assert.Equal(before, File.ReadAllBytes(bak));

            byte[] saved = File.ReadAllBytes(path);
            string other = Path.Combine(folder, "moved.dwg");
            await harness.CallAsync("save", ("path", other));
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 0.0, 15.0 }));
            byte[] first = File.ReadAllBytes(other);
            await harness.CallAsync("save", ("path", other), ("overwrite", true));

            Assert.Equal(first, File.ReadAllBytes(Path.ChangeExtension(other, ".bak")));
            Assert.Equal(saved, File.ReadAllBytes(path));
        }
    }
}
