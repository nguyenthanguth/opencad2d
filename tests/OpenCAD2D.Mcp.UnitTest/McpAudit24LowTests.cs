using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Regression tests for audit24 LOW size-S rows in the fix3-a24tool scope.</summary>
    public class McpAudit24LowTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1e-4);

        /// <summary>Row 57: set_properties refuses empty layer "" consistently on both basic and extended paths.</summary>
        [Fact]
        public async Task Row57_SetProperties_RefusesEmptyLayerConsistently()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string h = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                    "handle"
                ];

            await harness.FailAsync("set_properties", ("handles", new[] { h }), ("layer", ""), ("color", 1));
            await harness.FailAsync(
                "set_properties",
                ("handles", new[] { h }),
                ("layer", ""),
                ("color", 1),
                ("lineweight", 0.25)
            );
        }

        /// <summary>Row 59: EntityDescriber.ArcAnglesWcs normalizes angles to [0, 360) for Normal.Z >= 0.</summary>
        [Fact]
        public void Row59_ArcAnglesWcs_NormalizesPositiveNormalAngles()
        {
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, -Math.PI / 2.0, 2.0 * Math.PI - 1e-8);
            EntityDescriber.ArcAnglesWcs(arc, out double start, out double end);

            Assert.True(Math.Abs(start - 270.0) <= Tol.EqualPoint, "Expected start 270, got " + start);
            Assert.True(Math.Abs(end - 0.0) <= Tol.EqualPoint, "Expected end 0, got " + end);
        }

        /// <summary>Row 60: export_to_file refuses non-finite tolerance consistently for both json and graph in file mode.</summary>
        [Fact]
        public async Task Row60_ExportToFile_ValidatesToleranceForJsonToo()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string path = Path.Combine(TestFolder.Make("a24-row60"), "out.json");
            var tools = new DrawingTools(harness.Session);

            Assert.ThrowsAny<Exception>(() => tools.ExportToFile("json", path, null, double.NaN, false));
            Assert.False(File.Exists(path));
        }

        /// <summary>Row 61: fits refuses a rotated/5-number candidate frame whose corners overflow double.</summary>
        [Fact]
        public async Task Row61_Fits_RefusesOverflowingCandidateFrameCorners()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            JsonElement candidate = JsonDocument
                .Parse("{\"x\": 1e308, \"y\": 0, \"width\": 1e308, \"height\": 10, \"rotation\": 0}")
                .RootElement.Clone();

            string err = await harness.FailAsync("fits", ("candidate", candidate));
            Assert.Contains("candidate", err, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 62: array_polar refuses near-zero angles below engine AngleEpsilon with ArgumentException instead of leaving command asking.</summary>
        [Fact]
        public async Task Row62_ArrayPolar_RefusesNearZeroAngleCleanly()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string h = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 10.0, 0.0 }), ("end", new[] { 20.0, 0.0 })))[
                    "handle"
                ];

            string err = await harness.FailAsync(
                "array_polar",
                ("handles", new[] { h }),
                ("center", new[] { 0.0, 0.0 }),
                ("count", 4),
                ("angle", 1e-8)
            );
            Assert.Contains("not 0", err, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("still asking", err, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 63: save_as trims whitespace on path before inferring format from extension.</summary>
        [Fact]
        public async Task Row63_SaveAs_TrimsPathBeforeCheckingExtension()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string file = Path.Combine(TestFolder.Make("a24-row63"), "copy.dxf");

            JsonNode saved = await harness.CallAsync("save_as", ("path", file + " "));
            Assert.Equal("dxf", (string)saved["format"]);
            Assert.True(File.Exists(file));
        }

        /// <summary>Row 64: zoom_object handles/refuses huge entity bounds whose span overflows double without crashing JSON serialization.</summary>
        [Fact]
        public async Task Row64_ZoomObject_HandlesOverflowingEntityBoundsCleanly()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string h = (string)
                (await harness.CallAsync("add_line", ("start", new[] { -1e308, 0.0 }), ("end", new[] { 1e308, 0.0 })))[
                    "handle"
                ];

            string err = await harness.FailAsync("zoom_object", ("handles", new[] { h }));
            Assert.Contains("finite", err, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 70: rename_layer description matches AutoCAD 2021 and CadLayerEditor (Defpoints can be renamed).</summary>
        [Fact]
        public async Task Row70_RenameLayer_DescriptionDoesNotClaimDefpointsIsRefused()
        {
            MethodInfo method = typeof(DrawingTools).GetMethod(nameof(DrawingTools.RenameLayer));
            string description = method.GetCustomAttribute<DescriptionAttribute>()?.Description ?? string.Empty;
            Assert.DoesNotContain("Defpoints", description, StringComparison.OrdinalIgnoreCase);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            await harness.CallAsync("add_layer", ("name", "Defpoints"));
            JsonNode renamed = await harness.CallAsync("rename_layer", ("name", "Defpoints"), ("new_name", "MyDef"));
            Assert.Equal("MyDef", (string)renamed["name"]);
        }
    }
}
