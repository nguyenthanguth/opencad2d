using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Regression tests for audit10 LOW size-S rows in the a10mcpb scope (rows 79 and 80).</summary>
    public class McpAudit10LowTests
    {
        /// <summary>Row 79: boundary and contract fixes across add_mtext, add_angular_dim, add_hatch, set_properties, create_layout, edit_viewport, export_svg, timings, EntityDescriber and EntityDetails.Table.</summary>
        [Fact]
        public async Task Row79_SmallContractAndBoundaryFixes()
        {
            string folder = TestFolder.Make("row79");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            // 1. add_mtext / measure_mtext refuse width < 0.
            string negMtext = await harness.FailAsync(
                "add_mtext",
                ("text", "Hi"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 3.0),
                ("width", -50.0)
            );
            Assert.Contains("width", negMtext, StringComparison.OrdinalIgnoreCase);

            string negMeasure = await harness.FailAsync(
                "measure_mtext",
                ("text", "Hi"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 3.0),
                ("width", -10.0)
            );
            Assert.Contains("width", negMeasure, StringComparison.OrdinalIgnoreCase);

            // 2. add_angular_dim refuses location == vertex.
            string badAng = await harness.FailAsync(
                "add_angular_dim",
                ("vertex", new[] { 0.0, 0.0 }),
                ("first", new[] { 10.0, 0.0 }),
                ("second", new[] { 0.0, 10.0 }),
                ("location", new[] { 0.0, 0.0 })
            );
            Assert.Contains("vertex", badAng, StringComparison.OrdinalIgnoreCase);

            // 3. add_hatch 2 corners with bulges refuses coincident corners.
            string badHatch = await harness.FailAsync(
                "add_hatch",
                ("boundary", new[] { new[] { 0.0, 0.0 }, new[] { 0.0, 0.0 } }),
                ("bulges", new[] { 1.0, 1.0 })
            );
            Assert.Contains("same", badHatch, StringComparison.OrdinalIgnoreCase);

            // 4. set_properties names all properties in empty refusal.
            string line = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                    "handle"
                ];
            string emptyProps = await harness.FailAsync("set_properties", ("handles", new[] { line }));
            Assert.Contains("transparency", emptyProps, StringComparison.OrdinalIgnoreCase);

            // 5. create_layout with paper: null reports "ISO A3" and edit_viewport frame doc does not claim view centre is kept.
            JsonNode lay = await harness.CallAsync(
                "create_layout",
                ("name", "SheetNullPaper"),
                ("paper", (string)null)
            );
            Assert.Equal("ISO A3", (string)lay["paper"]);
            var tools = await harness.Client.ListToolsAsync();
            var editVp = tools.Single(t => t.Name == "edit_viewport");
            string frameDesc = editVp
                .JsonSchema.GetProperty("properties")
                .GetProperty("frame")
                .GetProperty("description")
                .GetString();
            Assert.DoesNotContain("view's centre are kept", frameDesc, StringComparison.OrdinalIgnoreCase);

            // 6. export_svg with background: "" and plot_preview: true succeeds.
            string svg = Path.Combine(folder, "empty-bg.svg");
            await harness.CallAsync("export_svg", ("path", svg), ("background", ""), ("plot_preview", true));
            Assert.True(File.Exists(svg));

            // 7. timings(what: "open", layout: "NoSuch") ignores layout and timings(what: "regen") returns layout: null.
            string saved = Path.Combine(folder, "t79.dxf");
            await harness.CallAsync("save", ("path", saved));
            JsonNode openTiming = await harness.CallAsync("timings", ("what", "open"), ("layout", "NoSuch"));
            Assert.Null(openTiming["layout"]);
            JsonNode regenTiming = await harness.CallAsync("timings", ("what", "regen"));
            Assert.Null(regenTiming["layout"]);

            // 8. EntityDescriber exposes non-uniform / mirrored INSERT scale factors.
            var carrier = new DxfDatabase("AC1027");
            var blk = new DxfBlockTableRecord { Name = "B79" };
            carrier.BlockTable.Add(blk);
            var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), blk)
            {
                ScaleFactors = new GeoVector3(1.0, -1.0, 1.0),
            };
            EntityInfo described = EntityDescriber.Describe(new EntityRef("99", ins));
            Assert.True(described.Geometry.ContainsKey("scaleFactors"));

            // 9. EntityDetails.Table caps total cells to MostItems even on row 0 (e.g. 2x600 table).
            var bigTable = new DxfTable(new GeoPoint3(0, 0, 0), 2, 600, 10.0, 10.0);
            Dictionary<string, object> tableDetails = EntityDetails.Of(bigTable);
            var cells = (List<List<string>>)tableDetails["cells"];
            int totalCells = cells.Sum(r => r.Count);
            Assert.True(totalCells <= EntityDetails.MostItems, "Expected <= 500 cells, got " + totalCells);
        }

        /// <summary>Row 80: error messages and INSUNITS conversion use InvariantCulture under comma-decimal locales like de-DE.</summary>
        [Fact]
        public void Row80_ValidationMessagesAndUnitsName_UseInvariantCultureUnderDeDe()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            try
            {
                ArgumentException rectErr = Assert.Throws<ArgumentException>(() =>
                    CreateFactory.Rectangle(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0), 6.5, 0.0)
                );
                Assert.Contains("6.5", rectErr.Message);
                Assert.DoesNotContain("6,5", rectErr.Message);

                ArgumentException circleErr = Assert.Throws<ArgumentException>(() =>
                    EntityFactory.Circle(new GeoPoint3(0, 0, 0), -1.5)
                );
                Assert.Contains("-1.5", circleErr.Message);
                Assert.DoesNotContain("-1,5", circleErr.Message);

                using var session = new McpSession(new McpOptions());
                session.Start();
                session.New(true);
                var tools = new DrawingTools(session);
                ModelContextProtocol.McpException marginErr = Assert.Throws<ModelContextProtocol.McpException>(() =>
                    tools.FreeSpace(System.Text.Json.JsonDocument.Parse("[0, 0, 100, 100]").RootElement, margin: -1.5)
                );
                Assert.Contains("-1.5", marginErr.Message);
                Assert.DoesNotContain("-1,5", marginErr.Message);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }
    }
}
