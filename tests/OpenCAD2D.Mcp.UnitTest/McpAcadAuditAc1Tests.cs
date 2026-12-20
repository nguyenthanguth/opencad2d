using System;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A command the script of run_command leaves asking is cancelled: in AutoCAD 2021 one Esc at a nested prompt of -LAYER only
    /// goes back to its option prompt, so the tool presses Esc until no command runs.
    /// </summary>
    public class McpAcadAuditAc1Tests
    {
        private static async Task<string> Said(McpHarness harness, string text)
        {
            CallToolResult result = await harness.CallRawAsync("run_command", ("text", text));
            return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        }

        [Fact]
        public async Task ALayerSetLeftAskingForAnObject_IsCancelledAsAWhole_AndTheNextCommandIsNotReadAsALayerOption()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { AllowScripts = true });
            await harness.CallAsync("new_drawing");

            string cancelled = await Said(harness, "-LAYER\nS\n\n");
            Assert.Contains("was still asking", cancelled, StringComparison.Ordinal);

            string drew = await Said(harness, "LINE 0,0 10,0\n\n");
            Assert.DoesNotContain("Invalid option keyword", drew, StringComparison.Ordinal);
            Assert.Equal(1, (int)(await harness.CallAsync("info"))["entityCount"]);
        }

        [Fact]
        public async Task Attached_TheEscLineOfARunCommand_EndsALayerSetLeftAskingForAnObject_AsAWhole()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("attlayer"));
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    AllowScripts = true,
                }
            );
            await harness.CallAsync("open_drawing", ("path", path));
            int before = (int)(await harness.CallAsync("info"))["entityCount"];

            // The app leaves a command the script left asking waiting for its user; the Esc line of a program ends it whole,
            // as ^C^C does, where one Esc would only take -LAYER back to its option prompt.
            string waiting = await Said(harness, "-LAYER\nS\n\n");
            Assert.Contains("still waiting", waiting, StringComparison.Ordinal);
            await Said(harness, "\u001b");

            string drew = await Said(harness, "LINE 0,0 10,0\n\n");
            Assert.DoesNotContain("busy", drew, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Invalid option keyword", drew, StringComparison.Ordinal);
            Assert.Equal(before + 1, (int)(await harness.CallAsync("info"))["entityCount"]);
        }

        [Fact]
        public void ANewDrawing_StartsWithTheValuesOfTheMetricTemplate_WhateverTheLibraryReadsAMissingOneAs()
        {
            DxfDatabase made = LocalBackend.New().Document.Database;
            DxfDatabase template = CadTemplate.CreateMetric();

            Assert.Equal(template.Filletrad, made.Filletrad);
            Assert.Equal(0.0, made.Filletrad);
            Assert.Equal(20.0, made.Cmlscale);
            Assert.Equal(1.0, made.Sketchinc);
            Assert.Equal(1.0, made.Tracewid);
            Assert.Equal(template.Limmax, made.Limmax);
            Assert.Equal(new GeoPoint2(420.0, 297.0), made.Limmax);
        }
    }
}
