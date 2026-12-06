using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Regression tests for audit24 HIGH rows in the fix3-a24tool scope (rows 12 to 19).</summary>
    public class McpAudit24HighTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1e-4);

        private static async Task RunInBackend(bool attached, Func<McpHarness, Task> body)
        {
            using TestApp app = attached ? TestApp.Start() : null;

            if (attached)
            {
                await app.NewAsync();
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions()
            );

            if (!attached)
            {
                await harness.CallAsync("new_drawing");
            }

            await body(harness);
        }

        private static async Task<List<string>> LayerNames(McpHarness harness) =>
            (await harness.CallAsync("list_layers"))["layers"].AsArray().Select(n => (string)n["name"]).ToList();

        /// <summary>Row 12: edit_text changing justify on a BaseLeft TEXT must not jump the text to (0, 0).</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row12_EditText_JustifyKeepsTextNearOriginalPosition(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                string handle = (string)
                    (
                        await harness.CallAsync(
                            "add_text",
                            ("text", "ROOM 101"),
                            ("at", new[] { 500.0, 300.0 }),
                            ("height", 5.0)
                        )
                    )["handle"];

                await harness.CallAsync("edit_text", ("handle", handle), ("justify", "MiddleCenter"));

                JsonNode entity = await harness.CallAsync("get_entity", ("handle", handle));
                JsonArray box = entity["box"].AsArray();
                double minX = (double)box[0];
                double minY = (double)box[1];
                Assert.True(
                    minX > 450.0 && minY > 250.0,
                    "Expected text to stay near (500, 300) after MiddleCenter justify, got box min ("
                        + minX
                        + ", "
                        + minY
                        + ")"
                );
            });
        }

        /// <summary>Row 13: add_dimension_style must allow creating "ISO-25" on a drawing that lacks it.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row13_AddDimensionStyle_AllowsIso25WhenMissingFromDrawing(bool attached)
        {
            string folder = TestFolder.Make(attached ? "a24-row13-app" : "a24-row13-file");
            string file = Path.Combine(folder, "imperial-no-iso25.dxf");
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db);
            CadDimStyleEditor.SetCurrent(doc, "Standard");
            CadDimStyleEditor.Delete(doc, "ISO-25");
            doc.SaveAs(file);

            using TestApp app = attached ? TestApp.Start() : null;

            if (attached)
            {
                await app.OpenAsync(file);
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions { File = file }
            );

            JsonNode added = await harness.CallAsync(
                "add_dimension_style",
                ("name", "ISO-25"),
                ("scale", 2.0),
                ("text_height", 3.5),
                ("arrow_size", 3.0)
            );
            Assert.Equal("ISO-25", (string)added["name"]);

            JsonNode listed = await harness.CallAsync("list_dimension_styles");
            JsonArray arr = listed is JsonArray a ? a : listed["styles"].AsArray();
            List<string> names = arr.Select(s => s is JsonObject obj ? (string)obj["name"] : (string)s).ToList();
            Assert.Contains("ISO-25", names, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Row 14: add_insert must refuse *Model_Space and anonymous * blocks and trim valid names.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row14_AddInsert_RefusesAnonymousBlocksAndTrimsValidName(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                string modelErr = await harness.FailAsync(
                    "add_insert",
                    ("name", "*Model_Space"),
                    ("at", new[] { 0.0, 0.0 })
                );
                Assert.Contains("block", modelErr, StringComparison.OrdinalIgnoreCase);

                string missingAnonErr = await harness.FailAsync(
                    "add_insert",
                    ("name", "*NO_SUCH"),
                    ("at", new[] { 0.0, 0.0 })
                );
                Assert.Contains("block", missingAnonErr, StringComparison.OrdinalIgnoreCase);

                // Create a linear dimension so an anonymous *D1 block exists in the drawing.
                await harness.CallAsync(
                    "add_linear_dim",
                    ("first", new[] { 0.0, 0.0 }),
                    ("second", new[] { 50.0, 0.0 }),
                    ("location", new[] { 25.0, 15.0 })
                );
                string dimBlockErr = await harness.FailAsync("add_insert", ("name", "*D1"), ("at", new[] { 0.0, 0.0 }));
                Assert.Contains("block", dimBlockErr, StringComparison.OrdinalIgnoreCase);

                string line = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                        "handle"
                    ];
                await harness.CallAsync(
                    "define_block",
                    ("name", "BOLT"),
                    ("base_point", new[] { 0.0, 0.0 }),
                    ("handles", new[] { line }),
                    ("source", "delete")
                );

                JsonNode inserted = await harness.CallAsync(
                    "add_insert",
                    ("name", "  BOLT  "),
                    ("at", new[] { 20.0, 10.0 })
                );
                Assert.Equal("INSERT", (string)inserted["kind"]);
            });
        }

        /// <summary>Row 15: add_hatch by handles in --attach must refuse invalid layer names.</summary>
        [Fact]
        public async Task Row15_AddHatch_FromHandlesInAttachRefusesInvalidLayerNames()
        {
            await RunInBackend(true, async harness =>
            {
                string poly = (string)
                    (
                        await harness.CallAsync(
                            "add_polyline",
                            (
                                "points",
                                new[]
                                {
                                    new[] { 0.0, 0.0 },
                                    new[] { 20.0, 0.0 },
                                    new[] { 20.0, 20.0 },
                                    new[] { 0.0, 20.0 },
                                }
                            ),
                            ("closed", true)
                        )
                    )["handle"];

                foreach (string bad in new[] { "   ", "A,B", "A|B", "bad\nname" })
                {
                    string err = await harness.FailAsync("add_hatch", ("handles", new[] { poly }), ("layer", bad));
                    Assert.Contains("layer", err, StringComparison.OrdinalIgnoreCase);
                }

                List<string> layers = await LayerNames(harness);
                Assert.DoesNotContain("A|B", layers);
                Assert.DoesNotContain("   ", layers);
                Assert.DoesNotContain("bad\nname", layers);
            });
        }

        /// <summary>Row 16: add_mleader, add_table and insert_block_with_attributes leave no orphan layer on error and succeed when CLAYER is locked.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row16_AddMLeaderAddTableInsertBlock_NoOrphanLayerAndWorksWithLockedClayer(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                await harness.FailAsync(
                    "add_mleader",
                    ("arrow", new[] { 0.0, 0.0 }),
                    ("landing", new[] { 10.0, 10.0 }),
                    ("text", "X"),
                    ("style", "NO_SUCH"),
                    ("layer", "OrphanML")
                );
                await harness.FailAsync(
                    "add_table",
                    ("at", new[] { 0.0, 0.0 }),
                    ("columns", 2),
                    ("rows", 1),
                    ("style", "NO_SUCH"),
                    ("layer", "OrphanTbl")
                );
                await harness.FailAsync(
                    "insert_block_with_attributes",
                    ("name", "NO_SUCH"),
                    ("at", new[] { 0.0, 0.0 }),
                    ("layer", "OrphanIns")
                );

                List<string> layers = await LayerNames(harness);
                Assert.DoesNotContain("OrphanML", layers, StringComparer.OrdinalIgnoreCase);
                Assert.DoesNotContain("OrphanTbl", layers, StringComparer.OrdinalIgnoreCase);
                Assert.DoesNotContain("OrphanIns", layers, StringComparer.OrdinalIgnoreCase);

                await harness.CallAsync("add_layer", ("name", "Locked"), ("locked", true));
                await harness.CallAsync("add_layer", ("name", "Notes"), ("locked", false));
                await harness.CallAsync("set_current_layer", ("name", "Locked"));

                string ml = (string)
                    (
                        await harness.CallAsync(
                            "add_mleader",
                            ("arrow", new[] { 0.0, 0.0 }),
                            ("landing", new[] { 20.0, 20.0 }),
                            ("text", "NOTE"),
                            ("layer", "Notes")
                        )
                    )["handle"];
                Assert.Equal("Notes", (string)(await harness.CallAsync("get_entity", ("handle", ml)))["layer"]);

                string tbl = (string)
                    (
                        await harness.CallAsync(
                            "add_table",
                            ("at", new[] { 0.0, 60.0 }),
                            ("columns", 2),
                            ("rows", 1),
                            ("cells", new[] { new[] { "T" }, new[] { "H1", "H2" }, new[] { "A", "B" } }),
                            ("layer", "Notes")
                        )
                    )["handle"];
                Assert.Equal("Notes", (string)(await harness.CallAsync("get_entity", ("handle", tbl)))["layer"]);
            });
        }

        /// <summary>Row 17: set_properties moving to a locked layer alongside transparency/other rows completes atomically and rolls back on failure.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row17_SetProperties_LockedTargetLayerAndTransparencyAreAtomic(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                await harness.CallAsync("add_layer", ("name", "Locked"), ("locked", true));
                string h = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 50.0, 0.0 })))[
                        "handle"
                    ];

                await harness.CallAsync(
                    "set_properties",
                    ("handles", new[] { h }),
                    ("layer", "Locked"),
                    ("color", 1),
                    ("transparency", 50)
                );
                JsonNode moved = await harness.CallAsync("get_entity", ("handle", h));
                Assert.Equal("Locked", (string)moved["layer"]);
                Assert.Equal("1", (string)moved["color"]);

                string h2 = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 0.0, 10.0 }),
                            ("end", new[] { 50.0, 10.0 })
                        )
                    )["handle"];
                await harness.FailAsync(
                    "set_properties",
                    ("handles", new[] { h2 }),
                    ("layer", "Locked"),
                    ("linetype", "NO_SUCH_LT"),
                    ("transparency", 50)
                );
                JsonNode kept = await harness.CallAsync("get_entity", ("handle", h2));
                Assert.Equal("0", (string)kept["layer"]);
            });
        }

        /// <summary>Row 18: lengthen in run_plan (stop_on_error: false) in --attach must not leave a nearby line mutated.</summary>
        [Fact]
        public async Task Row18_Lengthen_InAttachPlanStopOnErrorFalse_DoesNotMutateNearbyLine()
        {
            await RunInBackend(true, async harness =>
            {
                string h10 = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 })))[
                        "handle"
                    ];
                string h11 = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 50.0, 0.0 }),
                            ("end", new[] { 50.0, 100.0 })
                        )
                    )["handle"];

                JsonElement steps = JsonDocument
                    .Parse(
                        "[{\"id\":\"s1\",\"tool\":\"lengthen\",\"arguments\":{\"handle\":\""
                            + h10
                            + "\",\"mode\":\"delta\",\"value\":20,\"end_point\":[50,0.1]}}]"
                    )
                    .RootElement.Clone();

                JsonNode plan = await harness.CallAsync(
                    "run_plan",
                    ("steps", steps),
                    ("stop_on_error", false),
                    ("dry_run", false)
                );
                Assert.False((bool)plan["steps"][0]["ok"]);

                double len11 = (double)(await harness.CallAsync("get_entity", ("handle", h11)))["details"]["length"];
                Assert.True(
                    Math.Abs(len11 - 100.0) <= Tol.EqualPoint,
                    "Nearby line h11 was mutated to length " + len11
                );
            });
        }

        /// <summary>Row 19: fillet and chamfer in --attach must not leave unrelated lines mutated when pick points miss target handles.</summary>
        [Fact]
        public async Task Row19_FilletAndChamfer_InAttach_DoNotMutateUnrelatedLines()
        {
            await RunInBackend(true, async harness =>
            {
                string h10 = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 500.0, 500.0 }),
                            ("end", new[] { 600.0, 500.0 })
                        )
                    )["handle"];
                string h11 = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 500.0, 500.0 }),
                            ("end", new[] { 500.0, 600.0 })
                        )
                    )["handle"];
                string h12 = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 })))[
                        "handle"
                    ];
                string h13 = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 50.0, -50.0 }),
                            ("end", new[] { 50.0, 100.0 })
                        )
                    )["handle"];

                await harness.FailAsync(
                    "fillet",
                    ("first", h10),
                    ("second", h11),
                    ("radius", 0.0),
                    ("first_point", new[] { 20.0, 0.0 }),
                    ("second_point", new[] { 50.0, 20.0 })
                );

                double len12AfterFillet = (double)
                    (await harness.CallAsync("get_entity", ("handle", h12)))["details"]["length"];
                double len13AfterFillet = (double)
                    (await harness.CallAsync("get_entity", ("handle", h13)))["details"]["length"];
                Assert.True(
                    Math.Abs(len12AfterFillet - 100.0) <= Tol.EqualPoint,
                    "Unrelated line h12 was mutated by failed fillet to length " + len12AfterFillet
                );
                Assert.True(
                    Math.Abs(len13AfterFillet - 150.0) <= Tol.EqualPoint,
                    "Unrelated line h13 was mutated by failed fillet to length " + len13AfterFillet
                );

                await harness.FailAsync(
                    "chamfer",
                    ("first", h10),
                    ("second", h11),
                    ("distance1", 0.0),
                    ("distance2", 0.0),
                    ("first_point", new[] { 20.0, 0.0 }),
                    ("second_point", new[] { 50.0, 20.0 })
                );

                double len12AfterChamfer = (double)
                    (await harness.CallAsync("get_entity", ("handle", h12)))["details"]["length"];
                double len13AfterChamfer = (double)
                    (await harness.CallAsync("get_entity", ("handle", h13)))["details"]["length"];
                Assert.True(
                    Math.Abs(len12AfterChamfer - 100.0) <= Tol.EqualPoint,
                    "Unrelated line h12 was mutated by failed chamfer to length " + len12AfterChamfer
                );
                Assert.True(
                    Math.Abs(len13AfterChamfer - 150.0) <= Tol.EqualPoint,
                    "Unrelated line h13 was mutated by failed chamfer to length " + len13AfterChamfer
                );
            });
        }
    }
}
