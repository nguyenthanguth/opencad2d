using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A plan that goes on after a failed step (stop_on_error false) takes a savepoint before each step, so that a failure takes
    /// back that step alone; the savepoint must not cost the whole drawing saved and packed again at every step.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Rem10PlanSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Rem10PlanSpeedTests(ITestOutputHelper output) => _output = output;

        private static (string path, string[] handles) SaveLines(string folder, int count)
        {
            var db = new DxfDatabase("AC1027");
            var handles = new string[count];

            for (int i = 0; i < count; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5, y, 0));
                db.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
            }

            string path = Path.Combine(folder, "lines.dxf");
            CadDocument.From(db).SaveAs(path);
            return (path, handles);
        }

        private static JsonArray ColourSteps(string[] handles, int steps)
        {
            var array = new JsonArray();

            for (int i = 0; i < steps; i++)
            {
                array.Add(
                    new JsonObject
                    {
                        ["tool"] = "set_properties",
                        ["arguments"] = new JsonObject
                        {
                            ["handles"] = new JsonArray(JsonValue.Create(handles[i * 7])),
                            ["color"] = 1 + (i % 200),
                        },
                    }
                );
            }

            return array;
        }

        private static double Median(double[] samples)
        {
            Array.Sort(samples);
            return samples[samples.Length / 2];
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task OneHundredSetPropertiesSteps_OnFiftyThousandLines_CostAboutTheSame_WhetherThePlanStopsOnErrorOrNot()
        {
            string folder = TestFolder.Make("rem10-speed");
            (string path, string[] handles) = SaveLines(folder, 50000);
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });
            JsonArray steps = ColourSteps(handles, 100);

            async Task<double> Run(bool stop)
            {
                var times = new double[5];

                for (int r = 0; r < times.Length; r++)
                {
                    var sw = Stopwatch.StartNew();
                    JsonNode plan = await harness.CallAsync(
                        "run_plan",
                        ("steps", JsonNode.Parse(steps.ToJsonString())),
                        ("dry_run", false),
                        ("stop_on_error", stop)
                    );
                    sw.Stop();
                    Assert.True((bool)plan["ok"], plan.ToJsonString());
                    times[r] = sw.Elapsed.TotalMilliseconds;
                }

                return Median(times);
            }

            await Run(true);
            double stops = await Run(true);
            double goesOn = await Run(false);
            _output.WriteLine(
                $"100 set_properties steps, 50 000 lines: stop_on_error true {stops:0} ms, false {goesOn:0} ms"
            );
            Assert.True(
                goesOn < Math.Max(stops * 8, 250.0),
                $"A plan that goes on after a failure took {goesOn:0} ms, one that stops {stops:0} ms"
            );
        }
    }
}
