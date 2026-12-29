using System;
using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// plot_pdf and publish_pdf of a drawing file whose plot style table is on a share that is gone: each page says so. The
    /// share is a folder of the test that the probe is told to take for a server, never a real one.
    /// </summary>
    public sealed class McpShareC53Tests : IDisposable
    {
        private readonly string _share = TestFolder.Make("c53share");
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly object _probe;
        private readonly PropertyInfo _serverOf;
        private readonly PropertyInfo _reach;
        private readonly Func<string, string> _serverOfBefore;
        private readonly Func<string, bool> _reachBefore;

        // The probe is internal to Core, which this assembly is no friend of.
        public McpShareC53Tests()
        {
            Type type = typeof(CadDocument).Assembly.GetType("OpenCAD2D.CadShareProbe", true);
            _probe = type.GetField("Shared", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            _serverOf = type.GetProperty("ServerOf", BindingFlags.NonPublic | BindingFlags.Instance);
            _reach = type.GetProperty("Reach", BindingFlags.NonPublic | BindingFlags.Instance);
            _serverOfBefore = (Func<string, string>)_serverOf.GetValue(_probe);
            _reachBefore = (Func<string, bool>)_reach.GetValue(_probe);
        }

        public void Dispose()
        {
            _answer.Set();
            _serverOf.SetValue(_probe, _serverOfBefore);
            _reach.SetValue(_probe, _reachBefore);
        }

        [Theory]
        [InlineData("plot_pdf")]
        [InlineData("publish_pdf")]
        public async Task A_page_plotted_by_a_table_of_a_silent_share_says_so(string tool)
        {
            // The drawing lies on the share, its table beside it as far as anything knows.
            string path = Path.Combine(_share, "site.dxf");
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
            CadDocument document = CadDocument.From(database, path);
            CadSpace space = document.ModelSpace;
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.StyleSheet = "company.ctb";
            Assert.True(settings.ApplyTo(document, space).Succeeded);
            document.SaveAs(path);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
            _serverOf.SetValue(
                _probe,
                (Func<string, string>)(
                    p => p.StartsWith(_share, StringComparison.OrdinalIgnoreCase) ? _share : _serverOfBefore(p)
                )
            );
            _reach.SetValue(
                _probe,
                (Func<string, bool>)(
                    server =>
                    {
                        if (server != _share)
                        {
                            return _reachBefore(server);
                        }

                        _answer.Wait(60000);
                        return true;
                    }
                )
            );
            string pdf = Path.Combine(TestFolder.Make("c53plot"), "a.pdf");

            JsonNode result =
                tool == "plot_pdf"
                    ? await file.CallAsync(tool, ("path", pdf))
                    : await file.CallAsync(tool, ("path", pdf), ("sheets", new object[] { new { layout = "Model" } }));

            JsonNode page = tool == "plot_pdf" ? result : result["pages"][0];
            Assert.Contains("company.ctb is not read: The server ", (string)page["warning"]);
            // And the answer itself says which server was not heard from, as every tool's does.
            Assert.Contains("The server " + _share + " has not answered yet.", (string)result["warning"]);
        }
    }
}
