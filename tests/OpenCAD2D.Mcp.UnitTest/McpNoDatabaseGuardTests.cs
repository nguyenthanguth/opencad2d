using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenCAD2D.Remote;
using Xunit;
using Xunit.Abstractions;
using SysJsonArray = System.Text.Json.Nodes.JsonArray;
using SysJsonObject = System.Text.Json.Nodes.JsonObject;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Guard tests for Plan L + E (P12): when attached to a current app, no MCP tool may ask the app for the whole drawing
    /// through the <c>database</c> Remote op. Reading the tool list from the server itself ensures any new tool is covered
    /// automatically.
    /// </summary>
    public class McpNoDatabaseGuardTests
    {
        private const string StandardJson =
            "{\"schema\":\"opencad2d.standard\",\"version\":1,\"name\":\"Guard\",\"textHeights\":{\"paper\":[2.5,3.5]}}";

        // Tools explicitly allowed to ask for `database` when attached to a current app.
        // Note: `save_as` and `compare_drawings` are only allowed to fall back to `database` against an older app that does
        // not announce `saveCopy` in its hello features; against a current app, neither may call `database`.
        private static readonly IReadOnlyDictionary<string, string> AllowedDatabaseTools = new Dictionary<
            string,
            string
        >(StringComparer.Ordinal);

        // Tools expected to return an error against the headless test server, with the reason.
        // Any other refusal fails the guard so missing or renamed parameters cannot bypass coverage silently.
        private static readonly IReadOnlyDictionary<string, string> ExpectedRefusedTools = new Dictionary<
            string,
            string
        >(StringComparer.Ordinal)
        {
            ["app_screenshot"] = "The headless test app has no window or canvas.",
        };

        // Tools that legitimately take no arguments when called by the guard; every other listed tool must appear in the
        // arguments table so a newly added tool with parameters fails the test until its arguments are added.
        private static readonly HashSet<string> NoArgumentTools = new HashSet<string>(StringComparer.Ordinal)
        {
            "describe_kinds",
            "help",
            "info",
            "list_dimension_styles",
            "list_drawings",
            "list_layouts",
            "list_linetypes",
            "list_multileader_styles",
            "list_table_styles",
            "list_text_styles",
            "overlaps",
            "redo",
            "save",
            "server_status",
            "snapshot",
            "undo",
            "zoom_extents",
        };

        // Pure-MCP tools that answer entirely inside the MCP server process without sending a Remote op to the app.
        // Every other tool must show at least one op in its count window to prove the call reached the app.
        private static readonly IReadOnlyDictionary<string, string> PureMcpTools = new Dictionary<string, string>(
            StringComparer.Ordinal
        )
        {
            ["describe_kinds"] = "Returns static entity-kind metadata inside the MCP server.",
            ["help"] = "Returns the embedded Markdown guide inside the MCP server.",
            ["measure_distance"] = "Computes 2D distance/delta/angle purely from the two input points.",
        };

        private readonly ITestOutputHelper _output;

        public McpNoDatabaseGuardTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// Builds a small drawing in code containing lines, a closed polyline, a circle, text, a block with an ATTDEF and an
        /// INSERT, a hatch, a dimension, and a paper-space layout with a viewport.
        /// </summary>
        private static string BuildDrawing(string folder)
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database);
            CadLayouts.Add(document, "Sheet1", "ISO_A3", true);
            CadLayouts.AddViewport(
                document,
                "Sheet1",
                new[] { 20.0, 20.0, 400.0, 277.0 },
                "1:10",
                new[] { 50.0, 30.0 },
                null
            );
            database = document.Database;

            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Geom", ColorIndex = 7 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Notes", ColorIndex = 3 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Spare", ColorIndex = 5 });

            // Primary lines: main horizontal, crossing vertical (for trim/break_at), spare (for define_block/erase).
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(50, -20, 0), new GeoPoint3(50, 80, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(120, 0, 0), new GeoPoint3(180, 0, 0)) { Layer = "Geom" }
            );

            // Dedicated line pairs so chamfer, fillet, join and extend each execute cleanly without clashing.
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, -60, 0), new GeoPoint3(30, -60, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, -60, 0), new GeoPoint3(0, -30, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(60, -60, 0), new GeoPoint3(90, -60, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(60, -60, 0), new GeoPoint3(60, -30, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(120, -60, 0), new GeoPoint3(140, -60, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(140, -60, 0), new GeoPoint3(160, -60, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(200, -80, 0), new GeoPoint3(200, -40, 0)) { Layer = "Geom" }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(170, -60, 0), new GeoPoint3(190, -60, 0)) { Layer = "Geom" }
            );

            // Closed polyline for area, handle-based hatch and explode.
            var box = new DxfPolyline { Closed = true, Layer = "Geom" };
            box.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            box.AddVertexAt(1, new GeoPoint2(40, 10), 0, 0, 0);
            box.AddVertexAt(2, new GeoPoint2(40, 40), 0, 0, 0);
            box.AddVertexAt(3, new GeoPoint2(10, 40), 0, 0, 0);
            database.ModelSpace.AppendEntity(box);

            // Circle.
            database.ModelSpace.AppendEntity(
                new DxfCircle
                {
                    Center = new GeoPoint3(150, 50, 0),
                    Radius = 20,
                    Layer = "Geom",
                }
            );

            // Text.
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "GUARD",
                    Position = new GeoPoint3(10, 50, 0),
                    Height = 5,
                    Layer = "Notes",
                }
            );

            // Block with geometry + ATTDEF, and an INSERT carrying its attribute.
            var part = new DxfBlockTableRecord { Name = "PART" };
            database.BlockTable.Add(part);
            part.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(12, 0, 0)));
            var attDef = new DxfAttributeDefinition(new GeoPoint3(0, -4, 0), "P1", "ID", "Part ID", null)
            {
                Height = 2.5,
            };
            part.AppendEntity(attDef);
            var insert = new DxfBlockReference(new GeoPoint3(80, 30, 0), part) { Layer = "Geom" };
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(attDef, insert.BlockTransform);
            insert.AttributeCollection.AppendAttribute(attribute);
            database.ModelSpace.AppendEntity(insert);

            // A dynamic block, SIGN, and an INSERT of it: the tools of dynamic blocks work on it.
            DynamicBlockDrawings.Sign(out _, database);

            // Hatch.
            var hatch = new DxfHatch { Layer = "Geom" };
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.PatternScale = 1.0;
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(60, 10), new GeoPoint2(80, 10), new GeoPoint2(80, 25), new GeoPoint2(60, 25) },
                null
            );
            database.ModelSpace.AppendEntity(hatch);

            // Linear dimension.
            var dimension = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(50, -15, 0),
                string.Empty,
                database.DimStyleTable["Standard"]
            )
            {
                Layer = "Notes",
            };
            var picture = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0, -15, 0), new GeoPoint3(100, -15, 0)));
            dimension.DimBlock = picture;
            database.ModelSpace.AppendEntity(dimension);

            string path = Path.Combine(folder, "guard.dxf");
            CadDocument.From(database).SaveAs(path);
            return path;
        }

        private static string HandleAt(JsonNode result, int index = 0) => (string)result["entities"][index]["handle"];

        private static JsonNode ParseResult(CallToolResult result)
        {
            if (result.StructuredContent.HasValue)
            {
                return JsonNode.Parse(result.StructuredContent.Value.GetRawText());
            }

            string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text));

            try
            {
                return JsonNode.Parse(text);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Orders tools so reads and measurements run while all initial entities are intact, dependency pairs (create/rename/delete
        /// layers, layouts, styles; snapshot/reset/release; add_line/undo/redo) run in order, destructive edits run afterwards,
        /// and drawing-replacing tools (<c>new_drawing</c>, <c>open_drawing</c>) run last. Any newly added tool not listed here
        /// still runs before the drawing-replacing tools.
        /// </summary>
        private static List<string> ExecutionOrder(IEnumerable<string> listed)
        {
            var priority = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["snapshot"] = 1,
                // Read, measure and output tools run before destructive edits.
                ["info"] = 10,
                ["query_entities"] = 11,
                ["count_entities"] = 12,
                ["aggregate"] = 13,
                ["bounds"] = 14,
                ["overlaps"] = 15,
                ["get_entity"] = 16,
                ["get_texts"] = 17,
                ["get_dimensions"] = 18,
                ["get_block"] = 19,
                ["get_attributes"] = 20,
                ["get_variables"] = 21,
                ["list_blocks"] = 22,
                ["list_layers"] = 23,
                ["list_layouts"] = 24,
                ["list_linetypes"] = 25,
                ["list_text_styles"] = 26,
                ["list_dimension_styles"] = 27,
                ["list_multileader_styles"] = 28,
                ["list_table_styles"] = 29,
                ["list_properties"] = 30,
                ["measure_area"] = 31,
                ["measure_length"] = 32,
                ["measure_distance"] = 33,
                ["measure_text"] = 34,
                ["measure_mtext"] = 35,
                ["measure_dimension"] = 36,
                ["measure_leader"] = 37,
                ["id_point"] = 38,
                ["free_space"] = 39,
                ["fits"] = 40,
                ["check_standard"] = 41,
                ["select"] = 42,
                ["select_similar"] = 43,
                ["dump_drawing"] = 44,
                ["compare_drawings"] = 45,
                ["add_hatch"] = 46,
                ["get_events"] = 47,
                // Layer lifecycle
                ["add_layer"] = 60,
                ["set_layer"] = 61,
                ["set_current_layer"] = 62,
                ["rename_layer"] = 63,
                ["delete_layer"] = 64,
                // Style lifecycle
                ["add_multileader_style"] = 70,
                ["set_multileader_style"] = 71,
                ["set_current_multileader_style"] = 72,
                ["add_table_style"] = 73,
                ["set_table_style"] = 74,
                ["set_current_table_style"] = 75,
                // Layout & viewport lifecycle
                ["create_layout"] = 80,
                ["rename_layout"] = 81,
                ["set_current_layout"] = 82,
                ["add_viewport"] = 83,
                ["edit_viewport"] = 84,
                ["set_viewport_scale"] = 85,
                ["lock_viewport"] = 86,
                ["delete_layout"] = 87,
                ["layout_wizard"] = 80,
                // Undo / redo right after a fresh line
                ["add_line"] = 90,
                ["undo"] = 91,
                ["redo"] = 92,
                // Destructive edits run after reads/adds
                ["define_block"] = 600,
                ["define_dynamic_block"] = 620,
                ["edit_dynamic_block"] = 621,
                ["open_block_editor"] = 622,
                ["close_block_editor"] = 623,
                ["edit_block"] = 624,
                ["save_block_as"] = 625,
                ["test_block"] = 626,
                ["match_properties"] = 601,
                ["offset"] = 602,
                ["lengthen"] = 603,
                ["trim"] = 604,
                ["break_at"] = 605,
                ["chamfer"] = 606,
                ["fillet"] = 607,
                ["join"] = 608,
                ["extend"] = 609,
                ["explode"] = 610,
                ["erase"] = 611,
                ["stretch"] = 612,
                // Cleanup and document-replacing tools last
                ["purge"] = 900,
                ["reset"] = 901,
                ["release_snapshot"] = 902,
                ["save"] = 903,
                ["switch_drawing"] = 905,
                ["new_drawing"] = 904,
                ["open_drawing"] = 906,
                ["close_drawing"] = 907,
            };

            return listed
                .OrderBy(name => priority.TryGetValue(name, out int p) ? p : 500, Comparer<int>.Default)
                .ThenBy(name => name, StringComparer.Ordinal)
                .ToList();
        }

        [Fact]
        public async Task No_tool_asks_for_the_whole_database_when_attached_to_a_current_app()
        {
            using TestApp app = TestApp.Start();
            string folder = TestFolder.Make("nodb-guard");
            string drawingPath = BuildDrawing(folder);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    AllowScripts = true,
                }
            );
            await harness.CallAsync("open_drawing", ("path", drawingPath));

            // Discover initial handles once so every tool receives valid small arguments.
            JsonNode lines = await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" }));
            string line1 = HandleAt(lines, 0);
            string line2 = HandleAt(lines, 1);
            string line3 = HandleAt(lines, 2);
            string chamfer1 = HandleAt(lines, 3);
            string chamfer2 = HandleAt(lines, 4);
            string fillet1 = HandleAt(lines, 5);
            string fillet2 = HandleAt(lines, 6);
            string join1 = HandleAt(lines, 7);
            string join2 = HandleAt(lines, 8);
            string extBoundary = HandleAt(lines, 9);
            string polyline = HandleAt(await harness.CallAsync("query_entities", ("kinds", new[] { "LWPOLYLINE" })));
            string circle = HandleAt(await harness.CallAsync("query_entities", ("kinds", new[] { "CIRCLE" })));
            string text = HandleAt(await harness.CallAsync("query_entities", ("kinds", new[] { "TEXT" })));
            JsonNode inserts = await harness.CallAsync("query_entities", ("kinds", new[] { "INSERT" }));
            string insert = HandleAt(inserts);
            string sign = HandleAt(inserts, 1);
            string dim = HandleAt(await harness.CallAsync("query_entities", ("kinds", new[] { "DIMENSION" })));
            JsonNode viewports = await harness.CallAsync(
                "query_entities",
                ("kinds", new[] { "VIEWPORT" }),
                ("layout", "Sheet1")
            );
            // The last viewport on Sheet1 is the model-space viewport added by CadLayouts.AddViewport (index 0 is overall paper).
            string viewport = (string)viewports["entities"].AsArray().Last()["handle"];

            // Read the tool list from the server itself so any new tool is covered automatically.
            IList<McpClientTool> listed = await harness.Client.ListToolsAsync();
            List<string> order = ExecutionOrder(listed.Select(t => t.Name));
            Assert.NotEmpty(order);

            string snapshotId = "s1";
            string dumpFile = null;
            string table = null;
            string dumpName = "nodb-guard-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".dxf";

            var arguments = new Dictionary<string, Func<(string Name, object Value)[]>>(StringComparer.Ordinal)
            {
                // Creation / Add tools
                ["add_aligned_dim"] = () =>
                    new (string, object)[]
                    {
                        ("first", new[] { 0.0, 0.0 }),
                        ("second", new[] { 40.0, 20.0 }),
                        ("location", new[] { 20.0, 25.0 }),
                    },
                ["add_angular_dim"] = () =>
                    new (string, object)[]
                    {
                        ("vertex", new[] { 0.0, 0.0 }),
                        ("first", new[] { 30.0, 0.0 }),
                        ("second", new[] { 0.0, 30.0 }),
                        ("location", new[] { 15.0, 15.0 }),
                    },
                ["add_arc"] = () =>
                    new (string, object)[]
                    {
                        ("center", new[] { 200.0, 20.0 }),
                        ("radius", 10.0),
                        ("start_angle", 0.0),
                        ("end_angle", 90.0),
                    },
                ["add_attribute_definition"] = () =>
                    new (string, object)[] { ("tag", "CODE"), ("at", new[] { 200.0, 0.0 }), ("height", 2.5) },
                ["add_circle"] = () => new (string, object)[] { ("center", new[] { 210.0, 50.0 }), ("radius", 8.0) },
                ["add_diameter_dim"] = () =>
                    new (string, object)[]
                    {
                        ("center", new[] { 150.0, 50.0 }),
                        ("radius", 20.0),
                        ("location", new[] { 175.0, 50.0 }),
                    },
                ["add_dimension_style"] = () => new (string, object)[] { ("name", "GuardDim") },
                ["add_donut"] = () =>
                    new (string, object)[]
                    {
                        ("center", new[] { 220.0, 10.0 }),
                        ("inner_diameter", 4.0),
                        ("outer_diameter", 8.0),
                    },
                ["add_ellipse"] = () =>
                    new (string, object)[]
                    {
                        ("center", new[] { 230.0, 30.0 }),
                        ("major_axis_end", new[] { 245.0, 30.0 }),
                        ("ratio", 0.5),
                    },
                ["add_hatch"] = () => new (string, object)[] { ("handles", new[] { polyline }) },
                ["add_insert"] = () => new (string, object)[] { ("name", "PART"), ("at", new[] { 200.0, 80.0 }) },
                ["add_layer"] = () => new (string, object)[] { ("name", "TempLayer"), ("color", 2) },
                ["add_leader"] = () =>
                    new (string, object)[] { ("points", new[] { new[] { 200.0, 60.0 }, new[] { 220.0, 70.0 } }) },
                ["add_line"] = () =>
                    new (string, object)[] { ("start", new[] { 200.0, 100.0 }), ("end", new[] { 230.0, 100.0 }) },
                ["add_linear_dim"] = () =>
                    new (string, object)[]
                    {
                        ("first", new[] { 0.0, 0.0 }),
                        ("second", new[] { 100.0, 0.0 }),
                        ("location", new[] { 50.0, -30.0 }),
                    },
                ["add_mleader"] = () =>
                    new (string, object)[]
                    {
                        ("arrow", new[] { 210.0, 60.0 }),
                        ("landing", new[] { 230.0, 70.0 }),
                        ("text", "CALLOUT"),
                    },
                ["add_mtext"] = () =>
                    new (string, object)[] { ("text", "NOTE"), ("at", new[] { 200.0, 90.0 }), ("height", 3.5) },
                ["add_multileader_style"] = () => new (string, object)[] { ("name", "GuardMLeader") },
                ["add_point"] = () => new (string, object)[] { ("at", new[] { 250.0, 10.0 }) },
                ["add_polygon"] = () =>
                    new (string, object)[] { ("center", new[] { 250.0, 40.0 }), ("radius", 10.0), ("sides", 6) },
                ["add_polyline"] = () =>
                    new (string, object)[]
                    {
                        ("points", new[] { new[] { 240.0, 60.0 }, new[] { 260.0, 60.0 }, new[] { 260.0, 80.0 } }),
                        ("closed", true),
                    },
                ["add_radial_dim"] = () =>
                    new (string, object)[]
                    {
                        ("center", new[] { 150.0, 50.0 }),
                        ("radius", 20.0),
                        ("location", new[] { 165.0, 65.0 }),
                    },
                ["add_ray"] = () => new (string, object)[] { ("start", new[] { 260.0, 0.0 }), ("angle", 45.0) },
                ["add_rectangle"] = () =>
                    new (string, object)[] { ("corner1", new[] { 270.0, 0.0 }), ("corner2", new[] { 290.0, 20.0 }) },
                ["add_spline"] = () =>
                    new (string, object)[]
                    {
                        ("fit_points", new[] { new[] { 270.0, 30.0 }, new[] { 280.0, 40.0 }, new[] { 290.0, 30.0 } }),
                    },
                ["add_table"] = () =>
                    new (string, object)[]
                    {
                        ("at", new[] { 270.0, 80.0 }),
                        ("columns", 2),
                        ("rows", 2),
                        ("cells", new[] { new[] { "A", "B" }, new[] { "1", "2" } }),
                    },
                ["add_table_style"] = () => new (string, object)[] { ("name", "GuardTable") },
                ["add_text"] = () =>
                    new (string, object)[] { ("text", "HELLO"), ("at", new[] { 270.0, 50.0 }), ("height", 3.5) },
                ["add_text_style"] = () => new (string, object)[] { ("name", "GuardText") },
                ["add_viewport"] = () =>
                    new (string, object)[]
                    {
                        ("layout", "Extra2"),
                        ("frame", new[] { 20.0, 20.0, 120.0, 100.0 }),
                        ("scale", 10.0),
                    },
                ["add_xline"] = () => new (string, object)[] { ("through", new[] { 300.0, 150.0 }), ("angle", 0.0) },

                // Query / Read / Measure / AI / Output tools
                ["aggregate"] = () => new (string, object)[] { ("measure", "length"), ("group_by", "layer") },
                ["app_screenshot"] = () => new (string, object)[] { ("max_side", 256) },
                ["audit"] = () => new (string, object)[] { ("fix", false) },
                ["bounds"] = () => new (string, object)[] { ("page", 1), ("page_size", 5) },
                ["cad_standards"] = () => new (string, object)[] { ("action", "report") },
                ["check_standard"] = () => new (string, object)[] { ("standard", JsonNode.Parse(StandardJson)) },
                ["command_history"] = () => new (string, object)[] { ("count", 10) },
                ["compare_drawings"] = () => new (string, object)[] { ("a", drawingPath), ("b", "current") },
                ["count_entities"] = () => new (string, object)[] { ("group_by", "kind") },
                ["dump_drawing"] = () => new (string, object)[] { ("path", dumpName) },
                ["get_events"] = () => new (string, object)[] { ("max", 10) },
                ["export_graph"] = () => new (string, object)[] { ("page", 1), ("page_size", 10) },
                ["export_json"] = () => new (string, object)[] { ("page", 1), ("page_size", 10) },
                ["export_svg"] = () =>
                    new (string, object)[] { ("path", Path.Combine(folder, "out.svg")), ("overwrite", true) },
                ["export_to_file"] = () =>
                    new (string, object)[]
                    {
                        ("what", "json"),
                        ("path", Path.Combine(folder, "out.json")),
                        ("overwrite", true),
                    },
                ["fits"] = () => new (string, object)[] { ("candidate", new[] { 320.0, 320.0, 340.0, 330.0 }) },
                ["free_space"] = () =>
                    new (string, object)[]
                    {
                        ("frame", new[] { 0.0, 0.0, 200.0, 100.0 }),
                        ("min_width", 5.0),
                        ("min_height", 5.0),
                    },
                ["get_attributes"] = () => new (string, object)[] { ("handle", insert) },
                ["get_block"] = () => new (string, object)[] { ("name", "PART") },
                ["get_dimensions"] = () => new (string, object)[] { ("page", 1), ("page_size", 10) },
                ["get_dynamic_properties"] = () => new (string, object)[] { ("handle", sign) },
                ["get_entity"] = () => new (string, object)[] { ("handle", viewport) },
                ["get_texts"] = () => new (string, object)[] { ("page", 1), ("page_size", 10) },
                ["get_variables"] = () => new (string, object)[] { ("names", new[] { "CLAYER", "LTSCALE" }) },
                ["id_point"] = () => new (string, object)[] { ("point", new[] { 0.0, 0.0 }) },
                ["last_errors"] = () => new (string, object)[] { ("count", 5) },
                ["list_blocks"] = () => new (string, object)[] { ("page", 1), ("page_size", 20) },
                ["list_layers"] = () => new (string, object)[] { ("page", 1), ("page_size", 20) },
                ["list_properties"] = () => new (string, object)[] { ("handles", new[] { line1, viewport }) },
                ["measure_area"] = () => new (string, object)[] { ("handle", polyline) },
                ["measure_dimension"] = () =>
                    new (string, object)[]
                    {
                        ("kind", "linear"),
                        ("points", new[] { new[] { 0.0, 0.0 }, new[] { 50.0, 0.0 }, new[] { 25.0, 10.0 } }),
                    },
                ["measure_distance"] = () =>
                    new (string, object)[] { ("a", new[] { 0.0, 0.0 }), ("b", new[] { 30.0, 40.0 }) },
                ["measure_leader"] = () =>
                    new (string, object)[]
                    {
                        ("arrow", new[] { 0.0, 0.0 }),
                        ("landing", new[] { 20.0, 10.0 }),
                        ("text", "NOTE"),
                    },
                ["measure_length"] = () => new (string, object)[] { ("handle", line1) },
                ["measure_mtext"] = () =>
                    new (string, object)[] { ("text", "HELLO"), ("at", new[] { 0.0, 0.0 }), ("height", 3.5) },
                ["measure_text"] = () =>
                    new (string, object)[] { ("text", "HELLO"), ("at", new[] { 0.0, 0.0 }), ("height", 3.5) },
                ["plot_pdf"] = () =>
                    new (string, object)[]
                    {
                        ("path", Path.Combine(folder, "out.pdf")),
                        ("layout", "Model"),
                        ("overwrite", true),
                    },
                ["publish_pdf"] = () =>
                    new (string, object)[]
                    {
                        ("path", Path.Combine(folder, "pub.pdf")),
                        ("sheets", new SysJsonArray(new SysJsonObject { ["layout"] = "Sheet1" })),
                        ("overwrite", true),
                    },
                ["query_entities"] = () => new (string, object)[] { ("page", 1), ("page_size", 10) },
                ["render_png"] = () => new (string, object)[] { ("width", 200), ("height", 150) },
                ["save_as"] = () =>
                    new (string, object)[] { ("path", Path.Combine(folder, "copy.dxf")), ("overwrite", true) },
                ["select"] = () => new (string, object)[] { ("mode", "all") },
                ["select_similar"] = () => new (string, object)[] { ("handle", line1) },
                ["timings"] = () => new (string, object)[] { ("what", "render"), ("runs", 1) },
                ["zoom_object"] = () => new (string, object)[] { ("handles", new[] { circle }) },
                ["zoom_window"] = () => new (string, object)[] { ("box", new[] { 0.0, 0.0, 100.0, 60.0 }) },

                // Layers / Styles / Layouts / Blocks / Variables
                ["set_layer"] = () => new (string, object)[] { ("name", "TempLayer"), ("color", 4) },
                ["set_current_layer"] = () => new (string, object)[] { ("name", "0") },
                ["rename_layer"] = () => new (string, object)[] { ("name", "TempLayer"), ("new_name", "TempLayer2") },
                ["delete_layer"] = () => new (string, object)[] { ("name", "TempLayer2") },
                ["load_linetype"] = () => new (string, object)[] { ("name", "DASHED") },
                ["set_multileader_style"] = () =>
                    new (string, object)[] { ("name", "GuardMLeader"), ("text_height", 3.0) },
                ["set_current_multileader_style"] = () => new (string, object)[] { ("name", "GuardMLeader") },
                ["set_table_style"] = () => new (string, object)[] { ("name", "GuardTable"), ("data_height", 2.5) },
                ["set_current_table_style"] = () => new (string, object)[] { ("name", "GuardTable") },
                ["set_current_dimension_style"] = () => new (string, object)[] { ("name", "GuardDim") },
                ["set_page_setup"] = () => new (string, object)[] { ("layout", "Sheet1"), ("paper", "ISO A4") },
                ["create_layout"] = () => new (string, object)[] { ("name", "Extra") },
                ["rename_layout"] = () => new (string, object)[] { ("name", "Extra"), ("new_name", "Extra2") },
                ["set_current_layout"] = () => new (string, object)[] { ("name", "Model") },
                ["edit_viewport"] = () => new (string, object)[] { ("handle", viewport), ("scale", 20.0) },
                ["set_viewport_scale"] = () => new (string, object)[] { ("handle", viewport), ("scale", 10.0) },
                ["lock_viewport"] = () => new (string, object)[] { ("handle", viewport), ("locked", false) },
                ["delete_layout"] = () => new (string, object)[] { ("name", "Extra2") },
                ["layout_wizard"] = () => new (string, object)[] { ("name", "Wizard") },
                ["define_block"] = () =>
                    new (string, object)[]
                    {
                        ("name", "NEWBLK"),
                        ("base_point", new[] { 120.0, 0.0 }),
                        ("handles", new[] { line3 }),
                        ("source", "keep"),
                    },
                ["define_dynamic_block"] = () =>
                    new (string, object)[]
                    {
                        ("block", "NEWBLK"),
                        ("parameters", JsonNode.Parse("[{\"kind\": \"point\", \"label\": \"Tag\", \"at\": [120, 0]}]")),
                        // A parameter no action follows is read only, as AutoCAD 2021 reads it.
                        (
                            "actions",
                            JsonNode.Parse("[{\"kind\": \"move\", \"parameter\": \"Tag\", \"entities\": [0]}]")
                        ),
                    },
                ["edit_dynamic_block"] = () =>
                    new (string, object)[]
                    {
                        ("block", "NEWBLK"),
                        (
                            "changes",
                            JsonNode.Parse("[{\"op\": \"change\", \"name\": \"Tag\", \"description\": \"A tag\"}]")
                        ),
                    },
                ["open_block_editor"] = () => new (string, object)[] { ("block", "NEWBLK") },
                ["close_block_editor"] = () => new (string, object)[] { ("save", false) },
                ["edit_block"] = () => new (string, object)[] { ("block", "NEWBLK"), ("description", "A tag") },
                ["save_block_as"] = () => new (string, object)[] { ("block", "NEWBLK"), ("new_name", "NEWCOPY") },
                ["test_block"] = () =>
                    new (string, object)[]
                    {
                        ("block", "NEWBLK"),
                        ("values", new[] { new Dictionary<string, double> { ["Tag X"] = 130 } }),
                    },
                ["insert_block_with_attributes"] = () =>
                    new (string, object)[]
                    {
                        ("name", "PART"),
                        ("at", new[] { 120.0, 80.0 }),
                        ("values", new Dictionary<string, string> { ["ID"] = "P2" }),
                    },
                ["set_attribute"] = () => new (string, object)[] { ("handle", insert), ("tag", "ID"), ("value", "P3") },
                ["reset_block"] = () => new (string, object)[] { ("handles", new[] { sign }) },
                ["set_dynamic_property"] = () =>
                    new (string, object)[] { ("handles", new[] { sign }), ("name", "Visibility1"), ("value", "Tick") },
                ["set_variable"] = () => new (string, object)[] { ("name", "LTSCALE"), ("value", 1.0) },

                // Edit / Modify / Annotate / Plan / Command / Undo / Snapshot / Document lifecycle
                ["array_polar"] = () =>
                    new (string, object)[]
                    {
                        ("handles", new[] { circle }),
                        ("center", new[] { 150.0, 50.0 }),
                        ("count", 2),
                    },
                ["array_rectangular"] = () =>
                    new (string, object)[]
                    {
                        ("handles", new[] { circle }),
                        ("rows", 1),
                        ("columns", 2),
                        ("row_distance", 50.0),
                        ("column_distance", 50.0),
                    },
                ["break_at"] = () => new (string, object)[] { ("handle", line2), ("point", new[] { 50.0, -10.0 }) },
                ["chamfer"] = () =>
                    new (string, object)[]
                    {
                        ("first", chamfer1),
                        ("second", chamfer2),
                        ("distance1", 5.0),
                        ("first_point", new[] { 20.0, -60.0 }),
                        ("second_point", new[] { 0.0, -40.0 }),
                    },
                ["copy"] = () =>
                    new (string, object)[]
                    {
                        ("handles", new[] { line1 }),
                        ("displacements", new[] { new[] { 0.0, 200.0 } }),
                    },
                ["edit_dimension"] = () => new (string, object)[] { ("handle", dim), ("text", "<>") },
                ["edit_text"] = () => new (string, object)[] { ("handle", text), ("contents", "GUARD2") },
                ["edit_table"] = () =>
                    new (string, object)[] { ("handle", table), ("cells", new[] { new[] { "GUARD3" } }) },
                ["erase"] = () => new (string, object)[] { ("handles", new[] { line3 }) },
                ["explode"] = () => new (string, object)[] { ("handles", new[] { polyline }) },
                ["extend"] = () =>
                    new (string, object)[]
                    {
                        ("pick_points", new[] { new[] { 188.0, -60.0 } }),
                        ("boundaries", new[] { extBoundary }),
                    },
                ["fillet"] = () =>
                    new (string, object)[]
                    {
                        ("first", fillet1),
                        ("second", fillet2),
                        ("radius", 5.0),
                        ("first_point", new[] { 80.0, -60.0 }),
                        ("second_point", new[] { 60.0, -40.0 }),
                    },
                ["join"] = () => new (string, object)[] { ("handles", new[] { join1, join2 }) },
                ["lengthen"] = () =>
                    new (string, object)[]
                    {
                        ("handle", line1),
                        ("mode", "delta"),
                        ("value", 5.0),
                        ("end_point", new[] { 90.0, 0.0 }),
                    },
                ["match_properties"] = () =>
                    new (string, object)[] { ("source", line1), ("targets", new[] { circle }) },
                ["mirror"] = () =>
                    new (string, object)[]
                    {
                        ("handles", new[] { circle }),
                        ("line_start", new[] { 0.0, 120.0 }),
                        ("line_end", new[] { 100.0, 120.0 }),
                    },
                ["move"] = () =>
                    new (string, object)[] { ("handles", new[] { circle }), ("delta", new[] { 5.0, 0.0 }) },
                ["offset"] = () =>
                    new (string, object)[] { ("handle", line1), ("side", new[] { 50.0, 10.0 }), ("distance", 5.0) },
                ["purge"] = () => new (string, object)[] { ("kinds", new[] { "layers" }) },
                ["release_snapshot"] = () => new (string, object)[] { ("snapshot", snapshotId) },
                ["reset"] = () => new (string, object)[] { ("snapshot", snapshotId) },
                ["rotate"] = () =>
                    new (string, object)[]
                    {
                        ("handles", new[] { circle }),
                        ("base_point", new[] { 150.0, 50.0 }),
                        ("angle", 15.0),
                    },
                ["run_command"] = () => new (string, object)[] { ("text", "REGEN\n") },
                ["run_plan"] = () =>
                    new (string, object)[]
                    {
                        (
                            "steps",
                            new SysJsonArray(
                                new SysJsonObject
                                {
                                    ["id"] = "s1",
                                    ["tool"] = "add_line",
                                    ["arguments"] = new SysJsonObject
                                    {
                                        ["start"] = new SysJsonArray(0.0, 250.0),
                                        ["end"] = new SysJsonArray(20.0, 250.0),
                                    },
                                }
                            )
                        ),
                    },
                ["scale"] = () =>
                    new (string, object)[]
                    {
                        ("handles", new[] { circle }),
                        ("base_point", new[] { 150.0, 50.0 }),
                        ("factor", 1.1),
                    },
                ["set_draw_order"] = () => new (string, object)[] { ("handles", new[] { circle }), ("where", "front") },
                ["set_properties"] = () => new (string, object)[] { ("handles", new[] { circle }), ("color", 1) },
                ["stretch"] = () =>
                    new (string, object)[]
                    {
                        ("window", new[] { 90.0, -10.0, 110.0, 10.0 }),
                        ("displacement", new[] { 5.0, 0.0 }),
                    },
                ["trim"] = () =>
                    new (string, object)[]
                    {
                        ("pick_points", new[] { new[] { 50.0, 60.0 } }),
                        ("edges", new[] { line1 }),
                    },
                ["new_drawing"] = () => new (string, object)[] { ("discard", true) },
                ["open_drawing"] = () => new (string, object)[] { ("path", drawingPath), ("discard", true) },
                ["switch_drawing"] = () => new (string, object)[] { ("drawing", drawingPath) },
                ["close_drawing"] = () => new (string, object)[] { ("discard", true) },
            };

            // Every listed tool must appear explicitly either in the arguments table or in NoArgumentTools.
            List<string> unmapped = order
                .Where(name => !arguments.ContainsKey(name) && !NoArgumentTools.Contains(name))
                .ToList();
            Assert.True(
                unmapped.Count == 0,
                "Listed tool(s) missing from the guard's arguments table or NoArgumentTools: "
                    + string.Join(", ", unmapped)
            );
            List<string> overlap = arguments
                .Keys.Where(NoArgumentTools.Contains)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();
            Assert.True(
                overlap.Count == 0,
                "Tool(s) listed in both arguments table and NoArgumentTools: " + string.Join(", ", overlap)
            );

            var offenders = new List<string>();
            var refusedTools = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var silentTools = new List<string>();
            var called = new HashSet<string>(StringComparer.Ordinal);
            IReadOnlyDictionary<string, long> infoOps = null;
            int succeeded = 0;

            using var probe = new CadApplication(app.Folder);

            try
            {
                foreach (string tool in order)
                {
                    (string Name, object Value)[] args = arguments.TryGetValue(tool, out var build)
                        ? build()
                        : Array.Empty<(string, object)>();

                    _ = probe.GetOpCounts(reset: true);
                    CallToolResult result = await harness.CallRawAsync(tool, args);
                    IReadOnlyDictionary<string, long> counts = probe.GetOpCounts(reset: true);
                    called.Add(tool);

                    if (tool == "info")
                    {
                        infoOps = counts;
                    }

                    if (result.IsError == true)
                    {
                        string msg = string.Join(" ", result.Content.OfType<TextContentBlock>().Select(t => t.Text));
                        refusedTools[tool] = msg;
                        _output.WriteLine("REFUSED " + tool + ": " + msg);
                    }
                    else
                    {
                        succeeded++;

                        if (tool == "snapshot" && ParseResult(result) is JsonNode snap && snap["snapshot"] != null)
                        {
                            snapshotId = (string)snap["snapshot"];
                        }
                        else if (tool == "dump_drawing" && ParseResult(result) is JsonNode dump && dump["path"] != null)
                        {
                            dumpFile = (string)dump["path"];
                        }
                        else if (tool == "add_table" && ParseResult(result) is JsonNode made && made["handle"] != null)
                        {
                            table = (string)made["handle"];
                        }
                    }

                    if (!PureMcpTools.ContainsKey(tool) && counts.Count == 0)
                    {
                        silentTools.Add(tool);
                    }

                    if (counts.TryGetValue(RemoteOps.Database, out long dbCalls) && dbCalls > 0)
                    {
                        if (!AllowedDatabaseTools.ContainsKey(tool))
                        {
                            offenders.Add(tool + " (" + dbCalls + " database op" + (dbCalls == 1 ? "" : "s") + ")");
                        }
                    }
                }
            }
            finally
            {
                if (dumpFile != null && File.Exists(dumpFile))
                {
                    File.Delete(dumpFile);
                }
            }

            _output.WriteLine(
                "Called "
                    + called.Count
                    + " of "
                    + listed.Count
                    + " listed tools ("
                    + succeeded
                    + " succeeded, "
                    + refusedTools.Count
                    + " refused)."
            );

            Assert.Equal(listed.Count, called.Count);

            // Explicitly prove the probe observes the MCP server's own traffic so the guard cannot pass against an empty counter.
            Assert.True(
                infoOps != null && infoOps.TryGetValue(RemoteOps.Find, out long infoFinds) && infoFinds >= 1,
                "The probe did not observe the MCP server's `find` op during `info`: the counter may not be reading the live app."
            );

            List<string> unexpectedRefusals = refusedTools
                .Where(pair => !ExpectedRefusedTools.ContainsKey(pair.Key))
                .Select(pair => pair.Key + " (" + pair.Value + ")")
                .ToList();
            List<string> missingExpectedRefusals = ExpectedRefusedTools
                .Keys.Where(name => !refusedTools.ContainsKey(name))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
            Assert.True(
                unexpectedRefusals.Count == 0 && missingExpectedRefusals.Count == 0,
                "Refused tools did not match ExpectedRefusedTools. Unexpected: ["
                    + string.Join("; ", unexpectedRefusals)
                    + "]. Missing expected: ["
                    + string.Join(", ", missingExpectedRefusals)
                    + "]."
            );

            Assert.True(
                silentTools.Count == 0,
                "App-backed tool(s) recorded zero Remote ops (did not reach the app): " + string.Join(", ", silentTools)
            );

            Assert.True(
                offenders.Count == 0,
                "MCP tool(s) asked the app for the whole drawing (`database` op): " + string.Join(", ", offenders)
            );
        }

        [Fact]
        public async Task The_op_counter_counts_a_database_request_made_on_purpose()
        {
            using TestApp app = TestApp.Start();
            string path = BuildDrawing(TestFolder.Make("nodb-counter"));
            await app.OpenAsync(path);

            using var probe = new CadApplication(app.Folder);
            _ = probe.GetOpCounts(reset: true);

            _ = probe.ActiveDocument.GetDatabase();

            IReadOnlyDictionary<string, long> counts = probe.GetOpCounts(reset: true);
            Assert.True(counts.TryGetValue(RemoteOps.Database, out long dbCalls));
            Assert.Equal(1, dbCalls);
            Assert.Empty(probe.GetOpCounts());
        }
    }
}
