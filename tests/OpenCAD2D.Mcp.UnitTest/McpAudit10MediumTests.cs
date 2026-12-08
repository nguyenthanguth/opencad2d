using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Regression tests for audit10 MEDIUM rows in the a10mcpb scope (rows 55 to 68).</summary>
    public class McpAudit10MediumTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1e-4);

        /// <summary>Row 55: export_svg and render_png descriptions accurately match 1024px default and file-mode zoom view.</summary>
        [Fact]
        public async Task Row55_ExportSvgAndRenderPng_DescriptionsMatchBehaviour()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            var tools = await harness.Client.ListToolsAsync();
            var svg = tools.Single(t => t.Name == "export_svg");
            var png = tools.Single(t => t.Name == "render_png");

            string svgDpiDesc = svg
                .JsonSchema.GetProperty("properties")
                .GetProperty("dpi")
                .GetProperty("description")
                .GetString();
            string pngDpiDesc = png
                .JsonSchema.GetProperty("properties")
                .GetProperty("dpi")
                .GetProperty("description")
                .GetString();
            Assert.DoesNotContain("96 is the default", svgDpiDesc, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("96 is the default", pngDpiDesc, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("on a drawing file", svg.Description, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 56: save_as reports the actual version written when version is left out.</summary>
        [Fact]
        public async Task Row56_SaveAs_ReportsActualVersionWhenOmitted()
        {
            string folder = TestFolder.Make("row56");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonNode dwg = await harness.CallAsync("save_as", ("path", Path.Combine(folder, "copy.dwg")));
            Assert.Equal("AC1032", (string)dwg["version"]);

            JsonNode dxf = await harness.CallAsync("save_as", ("path", Path.Combine(folder, "copy.dxf")));
            Assert.False(string.IsNullOrWhiteSpace((string)dxf["version"]));
        }

        /// <summary>Row 57: purge omits zero-count zero_length/empty_text entries and uses consistent plural keys.</summary>
        [Fact]
        public async Task Row57_Purge_OmitsZeroCountsAndNormalisesZeroLengthAndEmptyTextNames()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonNode clean = await harness.CallAsync("purge", ("kinds", new[] { "zero_length", "empty_text" }));
            Assert.Empty(clean["purged"].AsObject());
            Assert.Equal(0, (int)clean["total"]);

            // Add exactly 1 zero-length line and verify key is pluralised consistently.
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 0.0, 0.0 }));
            JsonNode one = await harness.CallAsync("purge", ("kinds", new[] { "zero_length" }));
            Assert.Equal(1, (int)one["total"]);
            Assert.True(one["purged"].AsObject().ContainsKey("zero-length geometry objects"));
        }

        /// <summary>Row 58: zoom_object in file mode checks that every handle exists in the target layout.</summary>
        [Fact]
        public async Task Row58_ZoomObject_FileModeRefusesMissingOrOtherLayoutHandles()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string onLayout1 = (string)
                (
                    await harness.CallAsync(
                        "add_line",
                        ("start", new[] { 0.0, 0.0 }),
                        ("end", new[] { 50.0, 0.0 }),
                        ("layout", "Layout1")
                    )
                )["handle"];
            string onModel = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                    "handle"
                ];

            string wrongLayout = await harness.FailAsync("zoom_object", ("handles", new[] { onLayout1 }));
            Assert.Contains("Model", wrongLayout);

            string missingHandle = await harness.FailAsync("zoom_object", ("handles", new[] { onModel, "FFFF" }));
            Assert.Contains("FFFF", missingHandle);
        }

        /// <summary>Row 59: add_mleader, add_table and insert_block_with_attributes auto-create a missing layer as LayerText promises.</summary>
        [Fact]
        public async Task Row59_AddMLeaderAddTableAndInsertBlockWithAttributes_CreateMissingLayer()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonNode ml = await harness.CallAsync(
                "add_mleader",
                ("arrow", new[] { 0.0, 0.0 }),
                ("landing", new[] { 20.0, 20.0 }),
                ("text", "NOTE"),
                ("layer", "NewMLeaderLayer")
            );
            Assert.Equal(
                "NewMLeaderLayer",
                (string)(await harness.CallAsync("get_entity", ("handle", (string)ml["handle"])))["layer"]
            );

            JsonNode tbl = await harness.CallAsync(
                "add_table",
                ("at", new[] { 0.0, 100.0 }),
                ("columns", 2),
                ("rows", 1),
                ("layer", "NewTableLayer")
            );
            Assert.Equal(
                "NewTableLayer",
                (string)(await harness.CallAsync("get_entity", ("handle", (string)tbl["handle"])))["layer"]
            );

            string line = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 0.0 })))[
                    "handle"
                ];
            await harness.CallAsync(
                "define_block",
                ("name", "BLK59"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { line }),
                ("source", "delete")
            );
            JsonNode ins = await harness.CallAsync(
                "insert_block_with_attributes",
                ("name", "BLK59"),
                ("at", new[] { 10.0, 10.0 }),
                ("layer", "NewInsertLayer")
            );
            Assert.Equal(
                "NewInsertLayer",
                (string)(await harness.CallAsync("get_entity", ("handle", (string)ins["handle"])))["layer"]
            );
        }

        /// <summary>Row 60: add_* tools validate color range (0..256) and layer name characters/whitespace.</summary>
        [Fact]
        public async Task Row60_AddTools_RefuseOutOfRangeColorAndInvalidLayerNames()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string negColor = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("color", -5)
            );
            Assert.Contains("0 to 256", negColor);

            string bigColor = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("color", 999)
            );
            Assert.Contains("0 to 256", bigColor);

            string badLayer = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("layer", "A|B")
            );
            Assert.Contains("layer", badLayer, StringComparison.OrdinalIgnoreCase);

            string blankLayer = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("layer", "   ")
            );
            Assert.Contains("layer", blankLayer, StringComparison.OrdinalIgnoreCase);

            // Empty string "" means the current layer on every add_* tool (matching LayerText).
            await harness.CallAsync("add_layer", ("name", "CurrentLayer60"));
            await harness.CallAsync("set_current_layer", ("name", "CurrentLayer60"));

            string emptyLine = (string)
                (
                    await harness.CallAsync(
                        "add_line",
                        ("start", new[] { 0.0, 0.0 }),
                        ("end", new[] { 10.0, 0.0 }),
                        ("layer", "")
                    )
                )["handle"];
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", emptyLine)))["layer"]
            );

            string emptyMLeader = (string)
                (
                    await harness.CallAsync(
                        "add_mleader",
                        ("arrow", new[] { 0.0, 0.0 }),
                        ("landing", new[] { 10.0, 10.0 }),
                        ("text", "NOTE"),
                        ("layer", "")
                    )
                )["handle"];
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", emptyMLeader)))["layer"]
            );

            string emptyTable = (string)
                (
                    await harness.CallAsync(
                        "add_table",
                        ("at", new[] { 50.0, 50.0 }),
                        ("columns", 2),
                        ("rows", 1),
                        ("layer", "")
                    )
                )["handle"];
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", emptyTable)))["layer"]
            );

            await harness.CallAsync(
                "define_block",
                ("name", "BLK60"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { emptyLine }),
                ("source", "keep")
            );
            string emptyIns = (string)
                (
                    await harness.CallAsync(
                        "insert_block_with_attributes",
                        ("name", "BLK60"),
                        ("at", new[] { 20.0, 0.0 }),
                        ("layer", "")
                    )
                )["handle"];
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", emptyIns)))["layer"]
            );

            // Whitespace-only layer means the current layer on add_mleader, add_table, insert_block_with_attributes and add_viewport (as on base).
            string wsMLeader = (string)
                (
                    await harness.CallAsync(
                        "add_mleader",
                        ("arrow", new[] { 5.0, 0.0 }),
                        ("landing", new[] { 15.0, 10.0 }),
                        ("text", "WS"),
                        ("layer", "   ")
                    )
                )["handle"];
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", wsMLeader)))["layer"]
            );

            string wsTable = (string)
                (
                    await harness.CallAsync(
                        "add_table",
                        ("at", new[] { 80.0, 50.0 }),
                        ("columns", 2),
                        ("rows", 1),
                        ("layer", "   ")
                    )
                )["handle"];
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", wsTable)))["layer"]
            );

            string wsIns = (string)
                (
                    await harness.CallAsync(
                        "insert_block_with_attributes",
                        ("name", "BLK60"),
                        ("at", new[] { 30.0, 0.0 }),
                        ("layer", "   ")
                    )
                )["handle"];
            Assert.Equal("CurrentLayer60", (string)(await harness.CallAsync("get_entity", ("handle", wsIns)))["layer"]);

            JsonNode wsVp = await harness.CallAsync(
                "add_viewport",
                ("layout", "Layout1"),
                ("frame", new[] { 10.0, 10.0, 60.0, 60.0 }),
                ("scale", 10.0),
                ("layer", "   ")
            );
            Assert.Equal(
                "CurrentLayer60",
                (string)(await harness.CallAsync("get_entity", ("handle", (string)wsVp["handles"][0])))["layer"]
            );
        }

        /// <summary>Row 61: add_attribute_definition NaN rotation, space in block name for insert_block_with_attributes, locked/viewport checks in define_block, no orphan in --attach.</summary>
        [Fact]
        public async Task Row61_BlocksAndViewport_ValidationAndAtomicity()
        {
            // 1. AddAttributeDefinition refuses NaN rotation directly.
            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                session.New(true);
                var tools = new DrawingTools(session);
                ModelContextProtocol.McpException nanEx = Assert.Throws<ModelContextProtocol.McpException>(() =>
                    tools.AddAttributeDefinition("TAG1", new[] { 0.0, 0.0 }, 2.5, rotation: double.NaN)
                );
                Assert.IsType<ArgumentException>(nanEx.InnerException);
            }

            // 2. define_block and insert_block_with_attributes both accept block names with spaces (AutoCAD 2021) and refuse leading *.
            await using (McpHarness harness = await McpHarness.StartAsync(new McpOptions()))
            {
                await harness.CallAsync("new_drawing");
                string l = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                        "handle"
                    ];
                JsonNode defined = await harness.CallAsync(
                    "define_block",
                    ("name", "Title Block"),
                    ("base_point", new[] { 0.0, 0.0 }),
                    ("handles", new[] { l }),
                    ("source", "delete")
                );
                Assert.Equal("Title Block", (string)defined["name"]);

                JsonNode inserted = await harness.CallAsync(
                    "insert_block_with_attributes",
                    ("name", "Title Block"),
                    ("at", new[] { 0.0, 0.0 })
                );
                Assert.Equal("INSERT", (string)inserted["kind"]);

                string starErr = await harness.FailAsync(
                    "define_block",
                    ("name", "*Anon"),
                    ("base_point", new[] { 0.0, 0.0 }),
                    ("handles", new[] { (string)inserted["handle"] }),
                    ("source", "keep")
                );
                Assert.Contains("*", starErr);
            }

            // 3. define_block refuses deleting entities on locked layer and refuses DxfViewport.
            await using (McpHarness harness = await McpHarness.StartAsync(new McpOptions()))
            {
                await harness.CallAsync("new_drawing");
                await harness.CallAsync("add_layer", ("name", "Locked61"), ("locked", false));
                string lockedLine = (string)
                    (
                        await harness.CallAsync(
                            "add_line",
                            ("start", new[] { 0.0, 0.0 }),
                            ("end", new[] { 10.0, 0.0 }),
                            ("layer", "Locked61")
                        )
                    )["handle"];
                await harness.CallAsync("set_layer", ("name", "Locked61"), ("locked", true));

                string delLocked = await harness.FailAsync(
                    "define_block",
                    ("name", "LOCKBLK"),
                    ("base_point", new[] { 0.0, 0.0 }),
                    ("handles", new[] { lockedLine }),
                    ("source", "delete")
                );
                Assert.Contains("locked", delLocked, StringComparison.OrdinalIgnoreCase);

                JsonNode vpRes = await harness.CallAsync(
                    "add_viewport",
                    ("layout", "Layout1"),
                    ("frame", new[] { 10.0, 10.0, 100.0, 100.0 }),
                    ("scale", 10.0)
                );
                string vpHandle = (string)vpRes["handles"][0];
                await harness.CallAsync("set_current_layout", ("name", "Layout1"));
                string vpErr = await harness.FailAsync(
                    "define_block",
                    ("name", "VPBLK"),
                    ("base_point", new[] { 0.0, 0.0 }),
                    ("handles", new[] { vpHandle }),
                    ("source", "keep")
                );
                Assert.Contains("viewport", vpErr, StringComparison.OrdinalIgnoreCase);
            }

            // 4. --attach insert_block_with_attributes with invalid color leaves no orphan INSERT.
            using TestApp app = TestApp.Start();
            await app.NewAsync();
            await using (
                McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = app.Folder }
                )
            )
            {
                string line = (string)
                    (await attached.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 0.0 })))[
                        "handle"
                    ];
                await attached.CallAsync(
                    "define_block",
                    ("name", "ATTBLK"),
                    ("base_point", new[] { 0.0, 0.0 }),
                    ("handles", new[] { line }),
                    ("source", "delete")
                );
                await attached.FailAsync(
                    "insert_block_with_attributes",
                    ("name", "ATTBLK"),
                    ("at", new[] { 0.0, 0.0 }),
                    ("color", 999)
                );
                JsonNode queried = await attached.CallAsync("query_entities", ("kinds", new[] { "INSERT" }));
                Assert.Equal(0, (int)queried["total"]);

                // 5. Locked-layer behaviour (S2 / B1):
                //    - No layer & no colour on a locked current layer -> succeeds (as add_line and AutoCAD).
                //    - Unlocked target layer while current layer is locked -> succeeds, lands on target, current stays locked.
                //    - Colour on locked current layer OR a different locked target layer -> refused with zero orphans.
                await attached.CallAsync("add_layer", ("name", "LockedCurrent"));
                await attached.CallAsync("add_layer", ("name", "LockedOther"));
                await attached.CallAsync("add_layer", ("name", "UnlockedTarget"));
                await attached.CallAsync("set_current_layer", ("name", "LockedCurrent"));
                await attached.CallAsync("set_layer", ("name", "LockedCurrent"), ("locked", true));
                await attached.CallAsync("set_layer", ("name", "LockedOther"), ("locked", true));

                // 5a. Omitted layer & colour on locked current layer -> succeeds on LockedCurrent.
                JsonNode insOnLockedCurrent = await attached.CallAsync(
                    "insert_block_with_attributes",
                    ("name", "ATTBLK"),
                    ("at", new[] { 0.0, 10.0 })
                );
                Assert.Equal(
                    "LockedCurrent",
                    (string)
                        (await attached.CallAsync("get_entity", ("handle", (string)insOnLockedCurrent["handle"])))[
                            "layer"
                        ]
                );

                JsonNode vpOnLockedCurrent = await attached.CallAsync(
                    "add_viewport",
                    ("layout", "Layout1"),
                    ("frame", new[] { 10.0, 90.0, 80.0, 150.0 }),
                    ("scale", 10.0)
                );
                Assert.Equal(
                    "LockedCurrent",
                    (string)
                        (await attached.CallAsync("get_entity", ("handle", (string)vpOnLockedCurrent["handles"][0])))[
                            "layer"
                        ]
                );

                // 5b. Target layer unlocked while current layer is locked -> succeeds, lands on UnlockedTarget with color 1, current stays LockedCurrent.
                JsonNode insOk = await attached.CallAsync(
                    "insert_block_with_attributes",
                    ("name", "ATTBLK"),
                    ("at", new[] { 10.0, 10.0 }),
                    ("layer", "UnlockedTarget"),
                    ("color", 1)
                );
                JsonNode insDetail = await attached.CallAsync("get_entity", ("handle", (string)insOk["handle"]));
                Assert.Equal("UnlockedTarget", (string)insDetail["layer"]);
                Assert.Equal("1", (string)insDetail["color"]);
                Assert.Equal("LockedCurrent", (string)(await attached.CallAsync("info"))["currentLayer"]);

                JsonNode vpOk = await attached.CallAsync(
                    "add_viewport",
                    ("layout", "Layout1"),
                    ("frame", new[] { 10.0, 10.0, 80.0, 80.0 }),
                    ("scale", 10.0),
                    ("layer", "UnlockedTarget")
                );
                JsonNode vpDetail = await attached.CallAsync("get_entity", ("handle", (string)vpOk["handles"][0]));
                Assert.Equal("UnlockedTarget", (string)vpDetail["layer"]);
                Assert.Equal("LockedCurrent", (string)(await attached.CallAsync("info"))["currentLayer"]);

                // 5c. insert_block_with_attributes now sets layer and colour at creation time (like add_insert and AutoCAD),
                //     so placing onto another locked layer or with a colour on a locked current layer succeeds cleanly.
                JsonNode insOnLockedOther = await attached.CallAsync(
                    "insert_block_with_attributes",
                    ("name", "ATTBLK"),
                    ("at", new[] { 20.0, 20.0 }),
                    ("layer", "LockedOther")
                );
                Assert.Equal(
                    "LockedOther",
                    (string)
                        (await attached.CallAsync("get_entity", ("handle", (string)insOnLockedOther["handle"])))[
                            "layer"
                        ]
                );
                JsonNode insColorOnLockedCurrent = await attached.CallAsync(
                    "insert_block_with_attributes",
                    ("name", "ATTBLK"),
                    ("at", new[] { 30.0, 30.0 }),
                    ("color", 2)
                );
                JsonNode insColorDetail = await attached.CallAsync(
                    "get_entity",
                    ("handle", (string)insColorOnLockedCurrent["handle"])
                );
                Assert.Equal("LockedCurrent", (string)insColorDetail["layer"]);
                Assert.Equal("2", (string)insColorDetail["color"]);
                Assert.Equal(
                    4,
                    (int)(await attached.CallAsync("query_entities", ("kinds", new[] { "INSERT" })))["total"]
                );

                await attached.FailAsync(
                    "add_viewport",
                    ("layout", "Layout1"),
                    ("frame", new[] { 90.0, 10.0, 150.0, 80.0 }),
                    ("scale", 10.0),
                    ("layer", "LockedOther")
                );
                JsonNode layoutsAfter = await attached.CallAsync("list_layouts");
                JsonNode layout1 = layoutsAfter.AsArray().First(l => (string)l["name"] == "Layout1");
                Assert.Equal(2, layout1["viewports"].AsArray().Count);
            }
        }

        /// <summary>Row 62: edit_dimension refuses non-dimension handles; match_properties copies TrueColor and handles null source.</summary>
        [Fact]
        public async Task Row62_EditDimensionAndMatchProperties_ValidateKindAndCopyTrueColor()
        {
            string folder = TestFolder.Make("row62");
            string file = Path.Combine(folder, "truecolor.dxf");
            var db = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Color = DxfColor.FromRgb(255, 128, 0),
            };
            var dst = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(dst);
            CadDocument.From(db).SaveAs(file);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = file });
            JsonArray entities = (await harness.CallAsync("query_entities"))["entities"].AsArray();
            string srcHandle = (string)entities[0]["handle"];
            string dstHandle = (string)entities[1]["handle"];

            string notDim = await harness.FailAsync(
                "edit_dimension",
                ("handle", srcHandle),
                ("overrides", new Dictionary<string, string> { ["Layer"] = "0" })
            );
            Assert.Contains("dimension", notDim, StringComparison.OrdinalIgnoreCase);

            await harness.CallAsync(
                "match_properties",
                ("source", srcHandle),
                ("targets", new[] { dstHandle }),
                ("which", new[] { "color" })
            );
            JsonNode dstDetail = await harness.CallAsync("get_entity", ("handle", dstHandle));
            Assert.Equal("255,128,0", (string)dstDetail["color"]);

            // Direct null source throws clean ArgumentException wrapped in McpException.
            using var session = new McpSession(new McpOptions { File = file });
            session.Start();
            var tools = new DrawingTools(session);
            ModelContextProtocol.McpException nullSrc = Assert.Throws<ModelContextProtocol.McpException>(() =>
                tools.MatchProperties(null, new[] { dstHandle })
            );
            Assert.IsType<ArgumentException>(nullSrc.InnerException);
        }

        /// <summary>Row 63: add_ellipse writes AutoCAD's group 42 = 1.10715 for 0..45 ratio 0.5 (geometric angles via DxfEllipse) and refuses equal angles; add_spline supports closed CV splines.</summary>
        [Fact]
        public async Task Row63_AddEllipseGeometricAnglesAndAddSplineClosedControlPoints()
        {
            string folder = TestFolder.Make("row63");
            string dxfOut = Path.Combine(folder, "ellipse-arc.dxf");

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string el = (string)
                (
                    await harness.CallAsync(
                        "add_ellipse",
                        ("center", new[] { 0.0, 0.0 }),
                        ("major_axis_end", new[] { 100.0, 0.0 }),
                        ("ratio", 0.5),
                        ("start_angle", 0.0),
                        ("end_angle", 45.0)
                    )
                )["handle"];
            JsonNode elDetail = await harness.CallAsync("get_entity", ("handle", el));
            double startDeg = (double)elDetail["details"]["startAngle"];
            double endDeg = (double)elDetail["details"]["endAngle"];
            Assert.True(Math.Abs(startDeg - 0.0) <= Tol.EqualPoint, "Expected startAngle 0, got " + startDeg);
            Assert.True(Math.Abs(endDeg - 45.0) <= Tol.EqualPoint, "Expected geometric endAngle 45, got " + endDeg);

            // AutoCAD 2021 ELLIPSE Arc 0..45 with ratio 0.5 writes DXF group 42 = atan2(sin 45, 0.5 cos 45) = 1.10715.
            await harness.CallAsync("save_as", ("path", dxfOut));
            string[] lines = File.ReadAllLines(dxfOut);
            double? group42 = null;
            bool inEllipse = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (code == "0")
                {
                    inEllipse = value == "ELLIPSE";
                }
                else if (inEllipse && code == "42")
                {
                    group42 = double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
            }

            Assert.True(group42.HasValue, "Expected DXF group 42 on ELLIPSE");
            Assert.True(
                Math.Abs(group42.Value - 1.10715) <= 1e-4,
                "Expected AutoCAD 2021 group 42 = 1.10715, got " + group42.Value
            );

            string zeroArc = await harness.FailAsync(
                "add_ellipse",
                ("center", new[] { 0.0, 0.0 }),
                ("major_axis_end", new[] { 100.0, 0.0 }),
                ("ratio", 0.5),
                ("start_angle", 90.0),
                ("end_angle", 90.0)
            );
            Assert.Contains("angle", zeroArc, StringComparison.OrdinalIgnoreCase);

            string sp = (string)
                (
                    await harness.CallAsync(
                        "add_spline",
                        (
                            "control_points",
                            new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 0.0 }, new[] { 10.0, 10.0 }, new[] { 0.0, 10.0 } }
                        ),
                        ("closed", true)
                    )
                )["handle"];
            JsonNode spDetail = await harness.CallAsync("get_entity", ("handle", sp));
            Assert.True((bool)spDetail["details"]["closed"]);
        }

        /// <summary>Row 64: add_*_dim tools refuse a dim_style that does not exist in the drawing.</summary>
        [Fact]
        public async Task Row64_AddDimensions_RefuseNonExistentDimStyle()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string err = await harness.FailAsync(
                "add_linear_dim",
                ("first", new[] { 0.0, 0.0 }),
                ("second", new[] { 100.0, 0.0 }),
                ("location", new[] { 50.0, 20.0 }),
                ("dim_style", "NO_SUCH")
            );
            Assert.Contains("NO_SUCH", err);
        }

        /// <summary>Row 65: DrawingTools.Shapes uses InvariantCulture even under comma-decimal locales like de-DE.</summary>
        [Fact]
        public void Row65_ModifyShapes_IsCultureInvariantUnderDeDe()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            try
            {
                using var session = new McpSession(new McpOptions());
                session.Start();
                session.New(true);
                var tools = new DrawingTools(session);
                string h = tools.AddLine(new[] { 1.5, 2.0 }, new[] { 3.0, 4.0 }).Handle;

                var method = typeof(DrawingTools).GetMethod(
                    "Shapes",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
                );
                var shapes =
                    (Dictionary<string, string>)method.Invoke(null, new object[] { session.Backend, new[] { h } });
                string serialized = shapes[h];
                string boxPart = serialized.Substring(serialized.LastIndexOf('|') + 1);
                // Under de-DE, comma decimal produces 5 comma-separated tokens ("1,5,2,3,4") instead of 4 ("1.5,2,3,4").
                Assert.Equal(4, boxPart.Split(',').Length);
                Assert.Contains("1.5", boxPart);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        /// <summary>Row 66: rename_layout refuses control characters and lock_viewport refuses paper space viewport #1.</summary>
        [Fact]
        public async Task Row66_RenameLayoutRefusesControlCharsAndLockViewportRefusesViewport1()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string ctrlErr = await harness.FailAsync("rename_layout", ("name", "Layout1"), ("new_name", "Sheet\n1"));
            Assert.Contains("name", ctrlErr, StringComparison.OrdinalIgnoreCase);

            // Adding a viewport ensures Layout1 has its paper-space viewport #1.
            await harness.CallAsync(
                "add_viewport",
                ("layout", "Layout1"),
                ("frame", new[] { 10.0, 10.0, 100.0, 100.0 }),
                ("scale", 10.0)
            );
            LocalBackend local = (LocalBackend)harness.Session.Backend;
            CadSpace sheet = local.Document.Spaces.First(s => !s.IsModel);
            DxfViewport vp1 = sheet.Block.OfType<DxfViewport>().First(v => v.Number == 1);

            string vp1Err = await harness.FailAsync("lock_viewport", ("handle", vp1.Handle), ("locked", true));
            Assert.Contains("viewport", vp1Err, StringComparison.OrdinalIgnoreCase);
            Assert.False(vp1.Locked);
        }

        /// <summary>Row 67: free_space refuses non-positive frame width/height and Box/fits refuse overflowing spans.</summary>
        [Fact]
        public async Task Row67_FreeSpaceAndFits_RefuseZeroDimensionsAndOverflowingSpans()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string zeroHeight = await harness.FailAsync(
                "free_space",
                ("frame", JsonDocument.Parse("{\"x\":0,\"y\":0,\"width\":10,\"height\":0,\"rotation\":45}").RootElement)
            );
            Assert.Contains("width", zeroHeight, StringComparison.OrdinalIgnoreCase);

            string negWidth = await harness.FailAsync(
                "free_space",
                ("frame", JsonDocument.Parse("[0, 0, -10, 10, 0]").RootElement)
            );
            Assert.Contains("width", negWidth, StringComparison.OrdinalIgnoreCase);

            string overflow = await harness.FailAsync(
                "fits",
                ("candidate", JsonDocument.Parse("[-1e308, 0, 1e308, 10]").RootElement)
            );
            Assert.Contains("finite", overflow, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 68: EntityDetails normalises line/ellipse angles to [0, 360), guards degenerate geometry and supports DxfRadialDimensionLarge.</summary>
        [Fact]
        public void Row68_EntityDetails_NormalisesAnglesAndSupportsJoggedDimensionAndDegenerateHatch()
        {
            var downLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, -10, 0));
            Dictionary<string, object> lineDetails = EntityDetails.Of(downLine);
            Assert.True(
                Math.Abs((double)lineDetails["angle"] - 270.0) <= Tol.EqualPoint,
                "Expected 270 deg, got " + lineDetails["angle"]
            );

            var downEllipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(0, -10, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            Dictionary<string, object> ellipseDetails = EntityDetails.Of(downEllipse);
            Assert.True(
                Math.Abs((double)ellipseDetails["majorAxisAngle"] - 270.0) <= Tol.EqualPoint,
                "Expected 270 deg, got " + ellipseDetails["majorAxisAngle"]
            );

            var jogged = new DxfRadialDimensionLarge(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(50, 0, 0),
                new GeoPoint3(75, 10, 0),
                0.0,
                string.Empty,
                null
            );
            SortedDictionary<string, double[]> points = EntityDetails.DimensionPoints(jogged);
            Assert.True(points.ContainsKey("center"));
            Assert.True(points.ContainsKey("chordPoint"));
            Assert.True(points.ContainsKey("overrideCenter"));
            Assert.True(points.ContainsKey("jogPoint"));

            var emptyHatch = new DxfHatch();
            Dictionary<string, object> hatchDetails = EntityDetails.Of(emptyHatch);
            Assert.True(hatchDetails["area"] == null || !double.IsNaN((double)hatchDetails["area"]));
        }

        [Fact]
        public void EntityDetails_HatchWithTextboxLoop_ExcludesTextboxFromAreaInsideAndOutside()
        {
            DxfHatch BuildHatchWithTextbox(DxfHatchLoopTypes textFlags, double offsetX)
            {
                var hatch = new DxfHatch();
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(0, 0),
                        new GeoPoint2(200, 0),
                        new GeoPoint2(200, 200),
                        new GeoPoint2(0, 200),
                    },
                    null
                );
                var a = new GeoPoint3(offsetX, 40, 0);
                var b = new GeoPoint3(offsetX + 50, 40, 0);
                var c = new GeoPoint3(offsetX + 50, 55, 0);
                var d = new GeoPoint3(offsetX, 55, 0);
                hatch.AppendLoop(
                    new DxfHatchLoop(
                        textFlags,
                        new object[] { new GeoLine3(a, b), new GeoLine3(b, c), new GeoLine3(c, d), new GeoLine3(d, a) }
                    )
                );
                return hatch;
            }

            DxfHatch textInside = BuildHatchWithTextbox(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, 35.0);
            DxfHatch textOutside = BuildHatchWithTextbox(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Textbox, 535.0);

            Assert.Equal(40000.0, (double)EntityDetails.Of(textInside)["area"], 4);
            Assert.Equal(40000.0, (double)EntityDetails.Of(textOutside)["area"], 4);
        }
    }
}
