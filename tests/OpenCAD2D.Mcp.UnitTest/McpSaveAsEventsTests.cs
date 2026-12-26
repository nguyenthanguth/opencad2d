using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The copy <c>save_as</c> writes is told to the drawing's save events; a <c>dump_drawing</c> is not.</summary>
    public sealed class McpSaveAsEventsTests
    {
        [Fact]
        public async Task SaveAs_TellsTheDrawingOfItsCopyAsOfASave()
        {
            string folder = TestFolder.Make("saveas-events");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            var told = new List<string>();
            CadDocument document = ((LocalBackend)harness.Session.Backend).Document;
            document.BeginSave += (s, e) => told.Add("begin " + Path.GetFileName(e.FileName));
            document.SaveComplete += (s, e) => told.Add("complete " + Path.GetFileName(e.FileName));

            await harness.CallAsync("save_as", ("path", Path.Combine(folder, "copy.dxf")));

            Assert.Equal(new[] { "begin copy.dxf", "complete copy.dxf" }, told);
        }
    }
}
