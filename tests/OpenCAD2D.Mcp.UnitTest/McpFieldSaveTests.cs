using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Verifies MCP file-mode save evaluates fields with the backend's live session variables.</summary>
    public sealed class McpFieldSaveTests
    {
        [Fact]
        public async Task Save_evaluates_fields_with_the_local_backends_live_session_variables()
        {
            string folder = TestFolder.Make("fieldsave");
            string path = Path.Combine(folder, "expert.dxf");

            var db = new DxfDatabase("AC1032");
            CadDocument doc = CadDocument.From(db, path);
            var initSession = new CadCommandSession(doc);
            initSession.Start("-MTEXT");
            initSession.Feed(new GeoPoint2(0, 0));
            initSession.Feed(new GeoPoint2(100, 20));
            initSession.Feed("%<\\AcVar EXPERT>%\\P%<\\AcDiesel $(getvar,expert)>%");
            initSession.Enter();
            doc.SaveAs(path);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = path, AllowScripts = true }
            );
            await harness.CallAsync("run_command", ("text", "SETVAR EXPERT 3"));
            await harness.CallAsync("save");

            DxfDatabase saved = DxfDatabase.Open(path);
            Assert.Equal("3\\P3", saved.ModelSpace.OfType<DxfMText>().Single().Contents);
        }
    }
}
