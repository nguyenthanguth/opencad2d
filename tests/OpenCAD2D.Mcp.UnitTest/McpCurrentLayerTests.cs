using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Every MCP tool that adds an entity puts it on the drawing's current layer when <c>layer</c> is left out (whether set by
    /// <c>set_current_layer</c> or <c>set_variable CLAYER</c>), puts it on the explicit layer when given (including explicit
    /// <c>"0"</c> while the current layer is another), keeps <c>"0"</c> when the current layer was never changed, and keeps colour
    /// and linetype BYLAYER when left out, on both the file backend and an attached app.
    /// </summary>
    public class McpCurrentLayerTests
    {
        private static async Task RunInBackend(bool attached, Func<McpHarness, Task> body)
        {
            if (attached)
            {
                using TestApp app = TestApp.Start();
                await app.NewAsync();
                await using McpHarness harness = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = app.Folder }
                );
                await body(harness);
            }
            else
            {
                await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
                await harness.CallAsync("new_drawing");
                await body(harness);
            }
        }

        private static async Task<(string BlockName, string BoundaryHandle)> SeedDrawing(McpHarness harness)
        {
            await harness.CallAsync("add_layer", ("name", "L1"), ("color", 1));
            await harness.CallAsync("add_layer", ("name", "L2"), ("color", 3));
            await harness.CallAsync("add_layer", ("name", "Other"), ("color", 5));

            string markLine = (string)
                (
                    await harness.CallAsync(
                        "add_line",
                        ("start", new[] { 0.0, 0.0 }),
                        ("end", new[] { 5.0, 0.0 }),
                        ("layer", "Other")
                    )
                )["handle"];
            string attdef = (string)
                (
                    await harness.CallAsync(
                        "add_attribute_definition",
                        ("tag", "CODE"),
                        ("at", new[] { 0.0, 2.0 }),
                        ("height", 2.5),
                        ("default_value", "A1"),
                        ("layer", "Other")
                    )
                )["handle"];
            await harness.CallAsync(
                "define_block",
                ("name", "Mark"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { markLine, attdef }),
                ("source", "delete")
            );

            string boundary = (string)
                (
                    await harness.CallAsync(
                        "add_polyline",
                        (
                            "points",
                            new[]
                            {
                                new[] { 200.0, 0.0 },
                                new[] { 250.0, 0.0 },
                                new[] { 250.0, 40.0 },
                                new[] { 200.0, 40.0 },
                            }
                        ),
                        ("closed", true),
                        ("layer", "Other")
                    )
                )["handle"];

            return ("Mark", boundary);
        }

        private static async Task<string> LayerOf(McpHarness harness, string handle) =>
            (string)(await harness.CallAsync("get_entity", ("handle", handle)))["layer"];

        private static async Task<List<(string Tool, string Handle)>> AddCoreEntities(
            McpHarness harness,
            string blockName,
            string boundaryHandle,
            string explicitLayer = null,
            bool includeLayerArg = false
        )
        {
            async Task<(string, string)> Call(string tool, params (string Name, object Value)[] arguments)
            {
                var list = new List<(string Name, object Value)>(arguments);

                if (includeLayerArg)
                {
                    list.Add(("layer", explicitLayer));
                }

                JsonNode result = await harness.CallAsync(tool, list.ToArray());
                return (tool, (string)result["handle"]);
            }

            return new List<(string, string)>
            {
                await Call("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })),
                await Call("add_circle", ("center", new[] { 20.0, 20.0 }), ("radius", 5.0)),
                await Call(
                    "add_polyline",
                    ("points", new[] { new[] { 0.0, 10.0 }, new[] { 10.0, 10.0 }, new[] { 10.0, 20.0 } }),
                    ("closed", true)
                ),
                await Call(
                    "add_arc",
                    ("center", new[] { 40.0, 20.0 }),
                    ("radius", 8.0),
                    ("start_angle", 0.0),
                    ("end_angle", 90.0)
                ),
                await Call("add_text", ("text", "HELLO"), ("at", new[] { 0.0, 30.0 }), ("height", 3.0)),
                await Call("add_mtext", ("text", "MULTI\\PLINE"), ("at", new[] { 30.0, 30.0 }), ("height", 3.0)),
                await Call(
                    "add_hatch",
                    (
                        "boundary",
                        new[] { new[] { 60.0, 0.0 }, new[] { 80.0, 0.0 }, new[] { 80.0, 20.0 }, new[] { 60.0, 20.0 } }
                    ),
                    ("pattern", "SOLID")
                ),
                await Call("add_hatch", ("handles", new[] { boundaryHandle }), ("pattern", "ANSI31")),
                await Call("add_insert", ("name", blockName), ("at", new[] { 90.0, 10.0 })),
                await Call(
                    "add_linear_dim",
                    ("first", new[] { 0.0, 0.0 }),
                    ("second", new[] { 10.0, 0.0 }),
                    ("location", new[] { 5.0, -5.0 })
                ),
                await Call(
                    "add_aligned_dim",
                    ("first", new[] { 0.0, 0.0 }),
                    ("second", new[] { 10.0, 10.0 }),
                    ("location", new[] { 0.0, 12.0 })
                ),
                await Call(
                    "add_radial_dim",
                    ("center", new[] { 20.0, 20.0 }),
                    ("radius", 5.0),
                    ("location", new[] { 30.0, 20.0 })
                ),
                await Call(
                    "add_diameter_dim",
                    ("center", new[] { 20.0, 20.0 }),
                    ("radius", 5.0),
                    ("location", new[] { 30.0, 25.0 })
                ),
                await Call(
                    "add_angular_dim",
                    ("vertex", new[] { 0.0, 0.0 }),
                    ("first", new[] { 10.0, 0.0 }),
                    ("second", new[] { 0.0, 10.0 }),
                    ("location", new[] { 6.0, 6.0 })
                ),
            };
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Add_tools_without_layer_use_current_layer_set_by_set_current_layer(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                (string blockName, string boundaryHandle) = await SeedDrawing(harness);
                await harness.CallAsync("set_current_layer", ("name", "L1"));

                List<(string Tool, string Handle)> made = await AddCoreEntities(harness, blockName, boundaryHandle);

                made.Add(
                    (
                        "add_rectangle",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_rectangle",
                                    ("corner1", new[] { 0.0, 50.0 }),
                                    ("corner2", new[] { 20.0, 70.0 })
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_polygon",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_polygon",
                                    ("center", new[] { 40.0, 60.0 }),
                                    ("radius", 10.0),
                                    ("sides", 6)
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_ellipse",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_ellipse",
                                    ("center", new[] { 70.0, 60.0 }),
                                    ("major_axis_end", new[] { 85.0, 60.0 }),
                                    ("ratio", 0.5)
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_spline",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_spline",
                                    (
                                        "fit_points",
                                        new[] { new[] { 100.0, 50.0 }, new[] { 110.0, 65.0 }, new[] { 120.0, 50.0 } }
                                    )
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_point",
                        (string)(await harness.CallAsync("add_point", ("at", new[] { 130.0, 60.0 })))["handle"]
                    )
                );
                made.Add(
                    (
                        "add_donut",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_donut",
                                    ("center", new[] { 145.0, 60.0 }),
                                    ("inner_diameter", 4.0),
                                    ("outer_diameter", 10.0)
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_xline",
                        (string)
                            (await harness.CallAsync("add_xline", ("through", new[] { 160.0, 60.0 }), ("angle", 45.0)))[
                                "handle"
                            ]
                    )
                );
                made.Add(
                    (
                        "add_ray",
                        (string)
                            (await harness.CallAsync("add_ray", ("start", new[] { 170.0, 60.0 }), ("angle", 30.0)))[
                                "handle"
                            ]
                    )
                );
                made.Add(
                    (
                        "add_leader",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_leader",
                                    ("points", new[] { new[] { 180.0, 60.0 }, new[] { 190.0, 70.0 } })
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_attribute_definition",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_attribute_definition",
                                    ("tag", "TAG1"),
                                    ("at", new[] { 0.0, 80.0 }),
                                    ("height", 3.0)
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "insert_block_with_attributes",
                        (string)
                            (
                                await harness.CallAsync(
                                    "insert_block_with_attributes",
                                    ("name", blockName),
                                    ("at", new[] { 30.0, 80.0 }),
                                    ("values", new Dictionary<string, string> { ["CODE"] = "B2" })
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_mleader",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_mleader",
                                    ("arrow", new[] { 60.0, 80.0 }),
                                    ("landing", new[] { 80.0, 90.0 }),
                                    ("text", "CALLOUT")
                                )
                            )["handle"]
                    )
                );
                made.Add(
                    (
                        "add_table",
                        (string)
                            (
                                await harness.CallAsync(
                                    "add_table",
                                    ("at", new[] { 100.0, 120.0 }),
                                    ("columns", 2),
                                    ("rows", 1)
                                )
                            )["handle"]
                    )
                );

                foreach ((string tool, string handle) in made)
                {
                    string actual = await LayerOf(harness, handle);
                    Assert.True(
                        string.Equals("L1", actual, StringComparison.Ordinal),
                        tool + " (handle " + handle + ") landed on layer \"" + actual + "\" instead of \"L1\"."
                    );
                }

                JsonNode viewport = await harness.CallAsync(
                    "add_viewport",
                    ("layout", "Layout1"),
                    ("frame", new[] { 20.0, 20.0, 120.0, 90.0 }),
                    ("scale", 10.0)
                );
                string vpHandle = (string)viewport["handles"][0];
                Assert.Equal("L1", await LayerOf(harness, vpHandle));
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Add_tools_without_layer_use_current_layer_set_by_set_variable_CLAYER(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                (string blockName, string boundaryHandle) = await SeedDrawing(harness);
                await harness.CallAsync("set_variable", ("name", "CLAYER"), ("value", "L2"));

                JsonNode vars = await harness.CallAsync("get_variables", ("names", new[] { "CLAYER" }));
                Assert.Equal("L2", (string)vars["variables"][0]["value"]);

                List<(string Tool, string Handle)> made = await AddCoreEntities(harness, blockName, boundaryHandle);

                foreach ((string tool, string handle) in made)
                {
                    string actual = await LayerOf(harness, handle);
                    Assert.True(
                        string.Equals("L2", actual, StringComparison.Ordinal),
                        tool + " (handle " + handle + ") landed on layer \"" + actual + "\" instead of \"L2\"."
                    );
                }
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Explicit_layer_including_layer_0_wins_over_current_layer(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                (string blockName, string boundaryHandle) = await SeedDrawing(harness);
                await harness.CallAsync("set_current_layer", ("name", "L1"));

                List<(string Tool, string Handle)> onOther = await AddCoreEntities(
                    harness,
                    blockName,
                    boundaryHandle,
                    explicitLayer: "Other",
                    includeLayerArg: true
                );

                foreach ((string tool, string handle) in onOther)
                {
                    string actual = await LayerOf(harness, handle);
                    Assert.True(
                        string.Equals("Other", actual, StringComparison.Ordinal),
                        tool + " with layer Other landed on \"" + actual + "\"."
                    );
                }

                List<(string Tool, string Handle)> onZero = await AddCoreEntities(
                    harness,
                    blockName,
                    boundaryHandle,
                    explicitLayer: "0",
                    includeLayerArg: true
                );

                foreach ((string tool, string handle) in onZero)
                {
                    string actual = await LayerOf(harness, handle);
                    Assert.True(
                        string.Equals("0", actual, StringComparison.Ordinal),
                        tool + " with explicit layer 0 landed on \"" + actual + "\" instead of \"0\"."
                    );
                }

                // Explicit null leaves the argument out and uses CLAYER.
                string nullLine = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 0.0, 1.0 }),
                            ("end", new[] { 10.0, 1.0 }),
                            ("layer", null)
                        )
                    )["handle"];
                Assert.Equal("L1", await LayerOf(harness, nullLine));
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Unchanged_current_layer_still_draws_on_layer_0(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                (string blockName, string boundaryHandle) = await SeedDrawing(harness);

                List<(string Tool, string Handle)> made = await AddCoreEntities(harness, blockName, boundaryHandle);

                foreach ((string tool, string handle) in made)
                {
                    string actual = await LayerOf(harness, handle);
                    Assert.True(
                        string.Equals("0", actual, StringComparison.Ordinal),
                        tool + " with unchanged CLAYER landed on \"" + actual + "\" instead of \"0\"."
                    );
                }
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Run_plan_steps_without_layer_use_current_layer_set_earlier_in_plan(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                JsonElement steps = JsonDocument
                    .Parse(
                        """
                        [
                          {"id":"mk","tool":"add_layer","arguments":{"name":"L1","color":1}},
                          {"id":"cur","tool":"set_current_layer","arguments":{"name":"L1"}},
                          {"id":"ln","tool":"add_line","arguments":{"start":[0,0],"end":[10,0]}},
                          {"id":"ci","tool":"add_circle","arguments":{"center":[20,0],"radius":5}},
                          {"id":"zero","tool":"add_line","arguments":{"start":[0,5],"end":[10,5],"layer":"0"}}
                        ]
                        """
                    )
                    .RootElement.Clone();

                JsonNode plan = await harness.CallAsync("run_plan", ("steps", steps));
                Assert.True((bool)plan["ok"], plan.ToJsonString());

                string lineHandle = (string)plan["steps"][2]["result"]["handle"];
                string circleHandle = (string)plan["steps"][3]["result"]["handle"];
                string zeroHandle = (string)plan["steps"][4]["result"]["handle"];

                Assert.Equal("L1", await LayerOf(harness, lineHandle));
                Assert.Equal("L1", await LayerOf(harness, circleHandle));
                Assert.Equal("0", await LayerOf(harness, zeroHandle));
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Color_and_linetype_stay_BYLAYER_when_left_out_even_when_CECOLOR_and_CELTYPE_differ(
            bool attached
        )
        {
            await RunInBackend(attached, async harness =>
            {
                await harness.CallAsync("add_layer", ("name", "L1"), ("color", 1));
                await harness.CallAsync("load_linetype", ("name", "DASHED"));
                await harness.CallAsync("set_current_layer", ("name", "L1"));
                await harness.CallAsync("set_variable", ("name", "CECOLOR"), ("value", "3"));
                await harness.CallAsync("set_variable", ("name", "CELTYPE"), ("value", "DASHED"));

                string handle = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                        "handle"
                    ];
                JsonNode entity = await harness.CallAsync("get_entity", ("handle", handle));
                Assert.Equal("L1", (string)entity["layer"]);
                Assert.Equal("BYLAYER", ((string)entity["color"]).ToUpperInvariant());
                Assert.Equal("BYLAYER", ((string)entity["linetype"]).ToUpperInvariant());
            });
        }
    }
}
