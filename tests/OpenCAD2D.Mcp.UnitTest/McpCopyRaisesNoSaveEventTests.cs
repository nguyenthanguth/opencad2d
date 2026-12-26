using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The copy <c>save_as</c> writes beside a drawing is no save of it: its save events hear nothing.</summary>
    public sealed class McpCopyRaisesNoSaveEventTests
    {
        [Fact]
        public async Task SaveAs_RaisesNoSaveEventOfTheDrawing_AndSaveToANewNameDoes()
        {
            string folder = TestFolder.Make("saveas-beside");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            var told = new List<string>();
            CadDocument document = ((LocalBackend)harness.Session.Backend).Document;
            document.BeginSave += (s, e) => told.Add("begin " + Path.GetFileName(e.FileName));
            document.SaveComplete += (s, e) => told.Add("complete " + Path.GetFileName(e.FileName));

            await harness.CallAsync("save_as", ("path", Path.Combine(folder, "beside.dxf")));

            Assert.Empty(told);

            await harness.CallAsync("save", ("path", Path.Combine(folder, "named.dxf")));

            Assert.Equal(new[] { "begin named.dxf", "complete named.dxf" }, told);
        }
    }
}
