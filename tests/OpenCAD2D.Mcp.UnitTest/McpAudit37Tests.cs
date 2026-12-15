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
    /// <summary>Regression tests for audit37 MCP findings (rows 1 to 19).</summary>
    public class McpAudit37Tests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1e-4);

        private static async Task RunInBackend(bool attached, Func<McpHarness, Task> body, bool allowScripts = false)
        {
            using TestApp app = attached ? TestApp.Start() : null;

            if (attached)
            {
                await app.NewAsync();
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached
                    ? new McpOptions
                    {
                        Attach = true,
                        RemoteFolder = app.Folder,
                        AllowScripts = allowScripts,
                    }
                    : new McpOptions { AllowScripts = allowScripts }
            );

            if (!attached)
            {
                await harness.CallAsync("new_drawing");
            }

            await body(harness);
        }

        private static string CreateArcAndJoggedDimDrawing(string folder, bool withOverlapLine)
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db);
            CadRender.Prepare(doc);
            var arc1 = new DxfArc(new GeoPoint3(0, 0, 0), 20.0, 0.0, Math.PI / 2.0);
            var arc2 = new DxfArc(new GeoPoint3(100, 0, 0), 20.0, 0.0, Math.PI / 2.0);
            doc.ApplyEdit("ADD", null, s =>
            {
                s.Append(doc.ModelSpace, arc1);
                s.Append(doc.ModelSpace, arc2);
            });
            string h1 = arc1.Handle;
            string h2 = arc2.Handle;

            var backend = new LocalBackend(doc);
            backend.RunCommand("DIMARC\n(handent \"" + h1 + "\")\n25,25\n");
            backend.RunCommand("DIMJOGGED\n(handent \"" + h2 + "\")\n105,5\n125,25\n115,15\n");

            DxfArcDimension arcDim = doc.Database.ModelSpace.OfType<DxfArcDimension>().Single();
            DxfRadialDimensionLarge joggedDim = doc.Database.ModelSpace.OfType<DxfRadialDimensionLarge>().Single();

            if (withOverlapLine)
            {
                GeoPoint3 tp1 = arcDim.TextPosition;
                GeoPoint3 tp2 = joggedDim.TextPosition;
                doc.ApplyEdit("ADDLINE", null, s =>
                {
                    s.Append(
                        doc.ModelSpace,
                        new DxfLine(new GeoPoint3(tp1.X - 30.0, tp1.Y, 0), new GeoPoint3(tp1.X + 30.0, tp1.Y, 0))
                    );
                    s.Append(
                        doc.ModelSpace,
                        new DxfLine(new GeoPoint3(tp2.X - 30.0, tp2.Y, 0), new GeoPoint3(tp2.X + 30.0, tp2.Y, 0))
                    );
                });
            }

            string path = Path.Combine(folder, "arc-jogged-dims.dxf");
            doc.SaveAs(path);
            return path;
        }

        /// <summary>Row 1: get_dimensions returns ARC_DIMENSION and LARGE_RADIAL_DIMENSION and filters them by type.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row01_GetDimensions_IncludesArcAndLargeRadialDimensions(bool attached)
        {
            string folder = TestFolder.Make(attached ? "a37-row01-app" : "a37-row01-file");
            string file = CreateArcAndJoggedDimDrawing(folder, withOverlapLine: false);

            using TestApp app = attached ? TestApp.Start() : null;

            if (attached)
            {
                await app.OpenAsync(file);
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions { File = file }
            );

            JsonNode all = await harness.CallAsync("get_dimensions");
            Assert.Equal(2, (int)all["total"]);
            string[] types = all["dimensions"].AsArray().Select(d => (string)d["type"]).ToArray();
            Assert.Contains("ArcDimension", types);
            Assert.Contains("RadialDimensionLarge", types);

            JsonNode arcOnly = await harness.CallAsync("get_dimensions", ("types", new[] { "ArcDimension" }));
            Assert.Equal(1, (int)arcOnly["total"]);
            Assert.Equal("ArcDimension", (string)arcOnly["dimensions"][0]["type"]);

            JsonNode joggedOnly = await harness.CallAsync(
                "get_dimensions",
                ("types", new[] { "RadialDimensionLarge" })
            );
            Assert.Equal(1, (int)joggedOnly["total"]);
            Assert.Equal("RadialDimensionLarge", (string)joggedOnly["dimensions"][0]["type"]);
        }

        /// <summary>Row 2: set_properties moving onto a locked layer while changing color/linetype succeeds in file and app mode.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row02_SetProperties_MoveToLockedLayerWithColorAndLinetypeSucceeds(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                await harness.CallAsync("add_layer", ("name", "Locked"), ("locked", true));
                await harness.CallAsync("load_linetype", ("name", "DASHED"));
                string h = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 50.0, 0.0 })))[
                        "handle"
                    ];

                await harness.CallAsync(
                    "set_properties",
                    ("handles", new[] { h }),
                    ("layer", "Locked"),
                    ("color", 1),
                    ("linetype", "DASHED")
                );

                JsonNode entity = await harness.CallAsync("get_entity", ("handle", h));
                Assert.Equal("Locked", (string)entity["layer"]);
                Assert.Equal("1", (string)entity["color"]);
                Assert.Equal("DASHED", (string)entity["linetype"]);
            });
        }

        /// <summary>Row 3: trim and extend refuse unknown or other-layout edge/boundary handles in both TRIMEXTENDMODE 0 and 1.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row03_TrimAndExtend_RefuseInvalidOrOtherLayoutEdges(bool attached)
        {
            await RunInBackend(
                attached,
                async harness =>
                {
                    string h1 = (string)
                        (
                            await harness.CallAsync(
                                "add_line",
                                ("start", new[] { 0.0, 0.0 }),
                                ("end", new[] { 100.0, 0.0 })
                            )
                        )["handle"];
                    string h2 = (string)
                        (
                            await harness.CallAsync(
                                "add_line",
                                ("start", new[] { 50.0, -20.0 }),
                                ("end", new[] { 50.0, 20.0 })
                            )
                        )["handle"];
                    string paperLine = (string)
                        (
                            await harness.CallAsync(
                                "add_line",
                                ("start", new[] { 0.0, 0.0 }),
                                ("end", new[] { 10.0, 0.0 }),
                                ("layout", "Layout1")
                            )
                        )["handle"];

                    // Standard mode (TRIMEXTENDMODE = 0): bogus edge must be refused, not fall back to <select all>.
                    await harness.CallAsync("run_command", ("text", "TRIMEXTENDMODE\n0\n"));
                    await harness.FailAsync(
                        "trim",
                        ("pick_points", new[] { new[] { 75.0, 0.0 } }),
                        ("edges", new[] { "NO_SUCH" })
                    );
                    await harness.FailAsync(
                        "trim",
                        ("pick_points", new[] { new[] { 75.0, 0.0 } }),
                        ("edges", new[] { paperLine })
                    );

                    // Quick mode (TRIMEXTENDMODE = 1): mixed valid + bogus edge must be refused.
                    await harness.CallAsync("run_command", ("text", "TRIMEXTENDMODE\n1\n"));
                    await harness.FailAsync(
                        "trim",
                        ("pick_points", new[] { new[] { 75.0, 0.0 } }),
                        ("edges", new[] { h2, "NO_SUCH" })
                    );
                    await harness.FailAsync(
                        "extend",
                        ("pick_points", new[] { new[] { 90.0, 0.0 } }),
                        ("boundaries", new[] { "NO_SUCH" })
                    );
                    await harness.FailAsync(
                        "extend",
                        ("pick_points", new[] { new[] { 90.0, 0.0 } }),
                        ("boundaries", new[] { paperLine })
                    );

                    // h1 must remain untouched at end (100, 0).
                    JsonNode lineAfter = await harness.CallAsync("get_entity", ("handle", h1));
                    double endX = (double)lineAfter["details"]["end"][0];
                    Assert.True(Math.Abs(endX - 100.0) <= Tol.EqualPoint, "Expected h1 end X = 100, got " + endX);
                },
                allowScripts: true
            );
        }

        /// <summary>Row 4: overlaps with default kinds detects text overlaps on ARC_DIMENSION and LARGE_RADIAL_DIMENSION.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row04_Overlaps_DefaultKindsIncludesArcDimension(bool attached)
        {
            string folder = TestFolder.Make(attached ? "a37-row04-app" : "a37-row04-file");
            string file = CreateArcAndJoggedDimDrawing(folder, withOverlapLine: true);

            using TestApp app = attached ? TestApp.Start() : null;

            if (attached)
            {
                await app.OpenAsync(file);
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions { File = file }
            );

            JsonNode dims = await harness.CallAsync("get_dimensions");
            string arcDimHandle = (string)
                dims["dimensions"].AsArray().Single(d => (string)d["type"] == "ArcDimension")["handle"];
            string joggedDimHandle = (string)
                dims["dimensions"].AsArray().Single(d => (string)d["type"] == "RadialDimensionLarge")["handle"];

            JsonNode overlaps = await harness.CallAsync("overlaps");
            Assert.Equal(2, (int)overlaps["total"]);
            string[] wordHandles = overlaps["rows"].AsArray().Select(r => (string)r["word"]).ToArray();
            Assert.Contains(arcDimHandle, wordHandles);
            Assert.Contains(joggedDimHandle, wordHandles);
        }

        /// <summary>Row 5: insert_block_with_attributes allows locked layer, respects Preset attribute values, and allows empty string "".</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row05_InsertBlockWithAttributes_LockedLayerPresetAndEmptyString(bool attached)
        {
            string folder = TestFolder.Make(attached ? "a37-row05-app" : "a37-row05-file");
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "NOTE",
                    Prompt = "Note:",
                    TextString = "TBD",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                }
            );
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "PRES",
                    Prompt = "Preset:",
                    TextString = "P0",
                    Position = new GeoPoint3(0, 5, 0),
                    Height = 2.5,
                    Preset = true,
                }
            );
            string file = Path.Combine(folder, "preset-block.dxf");
            CadDocument.From(db).SaveAs(file);

            using TestApp app = attached ? TestApp.Start() : null;

            if (attached)
            {
                await app.OpenAsync(file);
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions { File = file }
            );

            await harness.CallAsync("add_layer", ("name", "L"), ("locked", true));
            JsonNode inserted = await harness.CallAsync(
                "insert_block_with_attributes",
                ("name", "B"),
                ("at", new[] { 0.0, 0.0 }),
                ("values", new Dictionary<string, string> { ["NOTE"] = string.Empty, ["PRES"] = "P1" }),
                ("layer", "L"),
                ("color", 1)
            );
            string h = (string)inserted["handle"];
            Assert.Equal(new[] { "PRES" }, inserted["presetKeptDefault"].AsArray().Select(n => (string)n).ToArray());

            JsonNode entity = await harness.CallAsync("get_entity", ("handle", h));
            Assert.Equal("L", (string)entity["layer"]);
            Assert.Equal("1", (string)entity["color"]);

            JsonNode attrs = await harness.CallAsync("get_attributes", ("handle", h));
            Dictionary<string, string> byTag = attrs["attributes"]
                .AsArray()
                .ToDictionary(a => (string)a["tag"], a => (string)a["value"], StringComparer.OrdinalIgnoreCase);
            Assert.Equal(string.Empty, byTag["NOTE"]);
            Assert.Equal("P0", byTag["PRES"]);
        }

        /// <summary>Row 6: select(mode: "previous", layout: ...) filters by layout; all/previous refuse non-empty points.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row06_Select_PreviousRespectsExplicitLayoutAndAllPreviousRefusePoints(bool attached)
        {
            using TestApp app = attached ? TestApp.Start() : null;
            string folder = TestFolder.Make(attached ? "a37-row06-app" : "a37-row06-file");
            string file = Drawings.Plate(folder);

            if (attached)
            {
                await app.OpenAsync(file);
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions { File = file }
            );

            string line = (string)
                (await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" })))["entities"][0]["handle"];

            if (attached)
            {
                ((RemoteBackend)harness.Session.Backend).Document.Select(new[] { line });
            }
            else
            {
                CadDocument doc = ((LocalBackend)harness.Session.Backend).Document;
                doc.Selection.Add(new[] { line });
            }

            JsonNode inModel = await harness.CallAsync("select", ("mode", "previous"), ("layout", "Model"));
            Assert.Equal(1, (int)inModel["total"]);

            JsonNode inLayout1 = await harness.CallAsync("select", ("mode", "previous"), ("layout", "Layout1"));
            Assert.Equal(0, (int)inLayout1["total"]);
            Assert.Empty(inLayout1["handles"].AsArray());

            await harness.FailAsync("select", ("mode", "all"), ("points", new[] { new[] { 0.0, 0.0 } }));
            await harness.FailAsync("select", ("mode", "previous"), ("points", new[] { new[] { 0.0, 0.0 } }));
        }

        /// <summary>Row 8: last_errors still returns server failures when attached app is unavailable or closed.</summary>
        [Fact]
        public async Task Row08_LastErrors_ReturnsServerFailuresWhenAttachedAppIsDown()
        {
            string emptyFolder = TestFolder.Make("a37-row08-down");
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = emptyFolder }
            );

            // Trigger a server-side refusal before calling last_errors.
            await harness.FailAsync("measure_distance", ("a", new[] { 0.0 }), ("b", new[] { 1.0, 0.0 }));

            JsonNode errors = await harness.CallAsync("last_errors", ("count", 10));
            JsonArray server = errors["server"].AsArray();
            Assert.NotEmpty(server);
            Assert.Contains(server, r => (string)r["where"] == "measure_distance");
            Assert.False(string.IsNullOrWhiteSpace((string)errors["note"]));
        }

        /// <summary>Row 9b: set_properties refuses empty linetype "" consistently on both plain and extended paths.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row09_SetProperties_RefusesEmptyLinetypeOnBothPaths(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                string h = (string)
                    (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 })))[
                        "handle"
                    ];

                string plainErr = await harness.FailAsync(
                    "set_properties",
                    ("handles", new[] { h }),
                    ("color", 1),
                    ("linetype", string.Empty)
                );
                Assert.Contains("linetype", plainErr, StringComparison.OrdinalIgnoreCase);

                string extendedErr = await harness.FailAsync(
                    "set_properties",
                    ("handles", new[] { h }),
                    ("color", 1),
                    ("linetype", string.Empty),
                    ("lineweight", 0.25)
                );
                Assert.Contains("linetype", extendedErr, StringComparison.OrdinalIgnoreCase);
            });
        }

        /// <summary>Row 10: save refuses empty path "" and leaves no orphan directory when save fails.</summary>
        [Fact]
        public async Task Row10_Save_RefusesEmptyPathAndLeavesNoOrphanFolderOnFailure()
        {
            string folder = TestFolder.Make("a37-row10");
            string file = Drawings.Plate(folder);

            // File mode: save(path: "") must be refused rather than silently overwriting the open file.
            await using (McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = file }))
            {
                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
                string emptyErr = await harness.FailAsync("save", ("path", string.Empty));
                Assert.Contains("path", emptyErr, StringComparison.OrdinalIgnoreCase);
                Assert.True((bool)(await harness.CallAsync("info"))["modified"]);
            }

            string orphanDir = Path.Combine(folder, "new_orphan_dir");
            string orphanFile = Path.Combine(orphanDir, "a.dxf");
            McpKit.SaveTarget(orphanFile, false, file);
            Assert.False(Directory.Exists(orphanDir), "SaveTarget must not eagerly create parent folders.");

            // Attached mode: when the live app refuses saveAs (as in Block Editor) after SaveTarget runs,
            // WithOutputFolder must clean up the newly created folder so no orphan directory remains on disk.
            using TestApp app = TestApp.Start();
            await app.OpenAsync(file);
            using AppProxy proxy = AppProxy.Start(app);
            proxy.FailOp("saveAs", "Not allowed in the Block Editor.");
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );
            string refused = await attached.FailAsync("save", ("path", orphanFile));
            Assert.Contains("Not allowed in the Block Editor", refused);
            Assert.False(Directory.Exists(orphanDir), "Refused save must not leave an orphan directory behind.");
        }

        /// <summary>Row 11: set_multileader_style and set_table_style refuse no-op calls and empty/whitespace name arguments.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row11_AnnotationStyles_RefuseNoOpAndBlankNameArguments(bool attached)
        {
            await RunInBackend(attached, async harness =>
            {
                await harness.CallAsync("add_multileader_style", ("name", "ML0"));
                await harness.CallAsync("add_table_style", ("name", "TB0"));

                Assert.Contains(
                    "Give a setting to change",
                    await harness.FailAsync("set_multileader_style", ("name", "ML0")),
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.Contains(
                    "Give a setting to change",
                    await harness.FailAsync("set_table_style", ("name", "TB0")),
                    StringComparison.OrdinalIgnoreCase
                );

                Assert.Contains(
                    "needs a name",
                    await harness.FailAsync("set_multileader_style", ("name", "ML0"), ("text_style", string.Empty)),
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.Contains(
                    "arrowheads are",
                    await harness.FailAsync("set_multileader_style", ("name", "ML0"), ("arrow", "   ")),
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.Contains(
                    "needs a name",
                    await harness.FailAsync("add_multileader_style", ("name", "ML1"), ("from", "   ")),
                    StringComparison.OrdinalIgnoreCase
                );

                Assert.Contains(
                    "needs a name",
                    await harness.FailAsync("set_table_style", ("name", "TB0"), ("text_style", "   ")),
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.Contains(
                    "needs a name",
                    await harness.FailAsync("add_table_style", ("name", "TB1"), ("from", string.Empty)),
                    StringComparison.OrdinalIgnoreCase
                );
            });
        }

        /// <summary>Row 12: measure_dimension radial/diameter uses overflow-safe hypot for large finite coordinates.</summary>
        [Fact]
        public async Task Row12_MeasureDimension_RadialAndDiameterAvoidHypotOverflow()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonNode radial = await harness.CallAsync(
                "measure_dimension",
                ("kind", "radial"),
                ("points", new[] { new[] { 0.0, 0.0 }, new[] { 1e200, 1e200 }, new[] { 10.0, 0.0 } })
            );
            Assert.NotNull(radial["frames"]);

            JsonNode diameter = await harness.CallAsync(
                "measure_dimension",
                ("kind", "diameter"),
                ("points", new[] { new[] { 0.0, 0.0 }, new[] { 1e200, 1e200 }, new[] { 10.0, 0.0 } })
            );
            Assert.NotNull(diameter["frames"]);
        }

        /// <summary>Row 13: compare_drawings in attached mode preserves DrawingFolder for relative Xrefs.</summary>
        [Fact]
        public async Task Row13_CompareDrawings_AttachedPreservesDrawingFolderForRelativeXref()
        {
            string folder = TestFolder.Make("a37-row13");
            string xrefPath = Path.Combine(folder, "plan.dxf");
            var xrefDb = new DxfDatabase("AC1027");
            xrefDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            xrefDb.ModelSpace.AppendEntity(new DxfCircle { Center = new GeoPoint3(50, 50, 0), Radius = 30.0 });
            CadDocument.From(xrefDb).SaveAs(xrefPath);

            string hostPath = Path.Combine(folder, "sheet.dxf");
            var hostDb = new DxfDatabase("AC1027");
            hostDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            DxfBlockTableRecord xrefBlock = hostDb.AttachXref(".\\plan.dxf", "plan");
            hostDb.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, xrefBlock));
            CadDocument.From(hostDb).SaveAs(hostPath);

            using TestApp app = TestApp.Start();
            await app.OpenAsync(hostPath);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            CadDocument snap = McpKit.Snapshot(harness.Session.Backend);
            Assert.Equal(Path.GetFullPath(hostPath), snap.FileName);

            JsonNode diff = await harness.CallAsync("compare_drawings", ("a", "current"), ("b", hostPath));
            Assert.True((bool)diff["same"], "Expected identical drawing with relative Xref to compare same: " + diff);
            Assert.Equal(0, (int)diff["changedCount"]);
        }

        /// <summary>Row 14: McpHost.Instructions and timings description match reality, and file-mode timings("render") ignores zoom_window.</summary>
        [Fact]
        public async Task Row14_InstructionsTimingsDescriptionAndFileRenderIgnoresZoomWindow()
        {
            Assert.DoesNotContain("(copy, mirror", McpHost.Instructions);
            Assert.Contains("match_properties", McpHost.Instructions);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            var tools = (await harness.Client.ListToolsAsync()).ToDictionary(t => t.Name, StringComparer.Ordinal);
            string timingsDesc = tools["timings"].Description;
            Assert.DoesNotContain("render includes reading the drawing from the app", timingsDesc);

            // Verify McpViews zoom_window does not narrow file-mode timings("render"):
            // Draw a red circle far outside [0,0,1,1], zoom to [0,0,1,1], and verify RenderForTimings matches full layout, not the zoomed view.
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 1000.0, 1000.0 }));
            await harness.CallAsync("add_circle", ("center", new[] { 800.0, 800.0 }), ("radius", 120.0), ("color", 1));
            byte[] fullBytes = DrawingTools.RenderForTimings(harness.Session.Backend, "Model");
            await harness.CallAsync("zoom_window", ("box", new[] { 0.0, 0.0, 1.0, 1.0 }));
            byte[] zoomedBytes = harness.Session.Backend.RenderPng(
                new RenderRequest
                {
                    Layout = "Model",
                    Box = null,
                    Width = RenderOptions.DefaultWidth,
                }
            );
            byte[] timingsBytes = DrawingTools.RenderForTimings(harness.Session.Backend, "Model");
            Assert.Equal(fullBytes, timingsBytes);
            Assert.NotEqual(zoomedBytes, timingsBytes);

            JsonNode timed = await harness.CallAsync("timings", ("what", "render"), ("runs", 1));
            Assert.Single(timed["ms"].AsArray());
        }

        /// <summary>Row 15: Layout trims outer whitespace and refuses whitespace-only layout names.</summary>
        [Fact]
        public async Task Row15_Layout_TrimsNamesAndRefusesWhitespaceOnly()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonNode added = await harness.CallAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("layout", " Layout1 ")
            );
            Assert.Equal("LINE", (string)added["kind"]);

            JsonNode queried = await harness.CallAsync("query_entities", ("layout", " Model "));
            Assert.Equal(0, (int)queried["total"]);

            await harness.FailAsync("query_entities", ("layout", "   "));
            await harness.FailAsync("query_entities", ("layout", string.Empty));
        }

        /// <summary>Row 16: get_texts, query_entities, and get_entity wrap rotation angles to [0, 360).</summary>
        [Fact]
        public async Task Row16_Rotations_WrappedToZeroThrough360()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string t1 = (string)
                (
                    await harness.CallAsync(
                        "add_text",
                        ("text", "NEG"),
                        ("at", new[] { 0.0, 0.0 }),
                        ("height", 5.0),
                        ("rotation", -45.0)
                    )
                )["handle"];
            string t2 = (string)
                (
                    await harness.CallAsync(
                        "add_text",
                        ("text", "NEAR360"),
                        ("at", new[] { 0.0, 20.0 }),
                        ("height", 5.0),
                        ("rotation", 359.99999)
                    )
                )["handle"];

            JsonNode texts = await harness.CallAsync("get_texts");
            Dictionary<string, double> textRots = texts["texts"]
                .AsArray()
                .ToDictionary(t => (string)t["handle"], t => (double)t["rotation"], StringComparer.OrdinalIgnoreCase);
            Assert.True(Math.Abs(textRots[t1] - 315.0) <= Tol.EqualPoint, "Expected 315, got " + textRots[t1]);
            Assert.True(Math.Abs(textRots[t2] - 0.0) <= Tol.EqualPoint, "Expected 0, got " + textRots[t2]);

            JsonNode queried = await harness.CallAsync("query_entities", ("kinds", new[] { "TEXT" }));
            Dictionary<string, double> qRots = queried["entities"]
                .AsArray()
                .ToDictionary(
                    e => (string)e["handle"],
                    e => (double)e["geometry"]["rotation"],
                    StringComparer.OrdinalIgnoreCase
                );
            Assert.True(Math.Abs(qRots[t1] - 315.0) <= Tol.EqualPoint, "Expected 315, got " + qRots[t1]);
            Assert.True(Math.Abs(qRots[t2] - 0.0) <= Tol.EqualPoint, "Expected 0, got " + qRots[t2]);

            JsonNode d1 = await harness.CallAsync("get_entity", ("handle", t1));
            JsonNode d2 = await harness.CallAsync("get_entity", ("handle", t2));
            Assert.True(Math.Abs((double)d1["details"]["rotation"] - 315.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs((double)d2["details"]["rotation"] - 0.0) <= Tol.EqualPoint);
        }

        /// <summary>Row 17: zoom_* on --attach refuses unknown layout; publish_pdf validates command-level plot_style even when every sheet overrides it.</summary>
        [Fact]
        public async Task Row17_ZoomAttachedChecksLayoutAndPublishPdfChecksTopPlotStyle()
        {
            using TestApp app = TestApp.Start();
            await app.NewAsync();
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            string line = (string)
                (await attached.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 20.0, 0.0 })))[
                    "handle"
                ];

            await attached.FailAsync("zoom_extents", ("layout", "NO_SUCH"));
            await attached.FailAsync("zoom_window", ("box", new[] { 0.0, 0.0, 10.0, 10.0 }), ("layout", "NO_SUCH"));
            await attached.FailAsync("zoom_object", ("handles", new[] { line }), ("layout", "NO_SUCH"));

            string folder = TestFolder.Make("a37-row17");
            string pdf = Path.Combine(folder, "out.pdf");
            await attached.FailAsync(
                "publish_pdf",
                ("path", pdf),
                ("sheets", new[] { new Dictionary<string, object> { ["plot_style"] = "none" } }),
                ("plot_style", "NO_SUCH.ctb")
            );
            Assert.False(File.Exists(pdf));
        }

        /// <summary>Row 18: consistent empty/whitespace parameter handling across measure_area, add_*, set_layer, and edit_text.</summary>
        [Fact]
        public async Task Row18_ConsistentEmptyAndWhitespaceParameterHandling()
        {
            // (a) measure_area with both points and handle refuses even when no drawing is open.
            await using (McpHarness noDoc = await McpHarness.StartAsync(new McpOptions()))
            {
                string err = await noDoc.FailAsync(
                    "measure_area",
                    ("points", new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 0.0 }, new[] { 0.0, 10.0 } }),
                    ("handle", "2F")
                );
                Assert.Contains("points or a handle", err, StringComparison.OrdinalIgnoreCase);
            }

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string circle = (string)
                (await harness.CallAsync("add_circle", ("center", new[] { 0.0, 0.0 }), ("radius", 10.0)))["handle"];

            // (a) points: [] together with handle is refused, not silently ignored.
            await harness.FailAsync("measure_area", ("points", Array.Empty<double[]>()), ("handle", circle));

            // (c) add_text / add_mtext / add_line / add_attribute_definition trim text_style / linetype.
            string txt = (string)
                (
                    await harness.CallAsync(
                        "add_text",
                        ("text", "A"),
                        ("at", new[] { 0.0, 0.0 }),
                        ("height", 5.0),
                        ("text_style", " Standard "),
                        ("linetype", " Continuous ")
                    )
                )["handle"];
            Assert.NotEmpty(txt);
            string mtxt = (string)
                (
                    await harness.CallAsync(
                        "add_mtext",
                        ("text", "B"),
                        ("at", new[] { 0.0, 10.0 }),
                        ("height", 5.0),
                        ("text_style", " Standard ")
                    )
                )["handle"];
            Assert.NotEmpty(mtxt);
            string attdef = (string)
                (
                    await harness.CallAsync(
                        "add_attribute_definition",
                        ("tag", "T1"),
                        ("at", new[] { 0.0, 20.0 }),
                        ("height", 5.0),
                        ("text_style", " Standard ")
                    )
                )["handle"];
            Assert.NotEmpty(attdef);

            // (d) set_layer and edit_text refuse whitespace-only linetype / style / justify.
            await harness.FailAsync("set_layer", ("name", "0"), ("color", 1), ("linetype", "   "));
            await harness.FailAsync("edit_text", ("handle", txt), ("height", 6.0), ("style", "   "));
            await harness.FailAsync("edit_text", ("handle", txt), ("height", 6.0), ("justify", "   "));
        }

        /// <summary>Row 19: with stop_on_error false each failed step carries its own reason, the one on a locked layer named as its own and none taking the plan back.</summary>
        [Fact]
        public async Task Row19_PlanRunner_NamesEachFailedStepInItsOwnResult()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            await harness.CallAsync("add_layer", ("name", "Lk"), ("locked", true));
            string locked = (string)
                (
                    await harness.CallAsync(
                        "add_line",
                        ("start", new[] { 0.0, 0.0 }),
                        ("end", new[] { 9.0, 9.0 }),
                        ("layer", "Lk")
                    )
                )["handle"];

            JsonNode plan = await harness.CallAsync(
                "run_plan",
                ("stop_on_error", false),
                (
                    "steps",
                    new object[]
                    {
                        new Dictionary<string, object>
                        {
                            ["id"] = "s1",
                            ["tool"] = "erase",
                            ["arguments"] = new Dictionary<string, object> { ["handles"] = new[] { "NO_SUCH" } },
                        },
                        new Dictionary<string, object>
                        {
                            ["id"] = "s2",
                            ["tool"] = "set_properties",
                            ["arguments"] = new Dictionary<string, object>
                            {
                                ["handles"] = new[] { locked },
                                ["color"] = 3,
                            },
                        },
                    }
                )
            );

            // Each step carries its own reason; the failing set_properties is named in its own step, and no step takes the plan back.
            Assert.Equal("set_properties", (string)plan["steps"][1]["tool"]);
            Assert.Contains("locked layer", (string)plan["steps"][1]["error"]);
            Assert.Contains("NO_SUCH", (string)plan["steps"][0]["error"]);
            Assert.DoesNotContain("took the whole plan back", (string)plan["message"]);
            Assert.False((bool)plan["rolledBack"]);
        }
    }
}
