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

            // 2. insert_block_with_attributes accepts block names with spaces (AutoCAD 2021).
            string folder = TestFolder.Make("row61");
            string file = Path.Combine(folder, "spaced-block.dxf");
            var db = new DxfDatabase("AC1027");
            var rec = new DxfBlockTableRecord { Name = "Title Block" };
            db.BlockTable.Add(rec);
            rec.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument.From(db).SaveAs(file);

            await using (McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = file }))
            {
                JsonNode inserted = await harness.CallAsync(
                    "insert_block_with_attributes",
                    ("name", "Title Block"),
                    ("at", new[] { 0.0, 0.0 })
                );
                Assert.Equal("INSERT", (string)inserted["kind"]);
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

        /// <summary>Row 63: add_ellipse uses geometric angles (AutoCAD 2021) and refuses equal angles; add_spline supports closed CV splines.</summary>
        [Fact]
        public async Task Row63_AddEllipseGeometricAnglesAndAddSplineClosedControlPoints()
        {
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
            // AutoCAD 2021 ELLIPSE Arc 0..45 with ratio 0.5 produces EndParam = atan2(sin 45, 0.5 cos 45) = 1.10715 rad = 63.4349 deg,
            // so the end point lies at geometric angle 45 degrees!
            double endParamDeg = (double)elDetail["details"]["endAngle"];
            double expectedEndParamDeg =
                Math.Atan2(Math.Sin(Math.PI / 4.0), 0.5 * Math.Cos(Math.PI / 4.0)) * 180.0 / Math.PI;
            Assert.True(
                Math.Abs(endParamDeg - expectedEndParamDeg) <= Tol.EqualPoint,
                "Expected eccentric end param ~63.4349 deg (geometric 45 deg), got " + endParamDeg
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
    }
}
