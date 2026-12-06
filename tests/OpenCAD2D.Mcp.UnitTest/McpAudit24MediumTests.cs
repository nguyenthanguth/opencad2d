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
    /// <summary>Regression tests for audit24 MEDIUM rows in the fix3-a24tool scope.</summary>
    public class McpAudit24MediumTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1e-4);

        /// <summary>Row 36: add_spline with closed control_points produces clamped periodic knots matching SPLINE M CV C.</summary>
        [Fact]
        public void Row36_ControlSpline_ClosedUsesClampedPeriodicKnots()
        {
            var points = new[]
            {
                new GeoPoint3(10, 10, 0),
                new GeoPoint3(30, 40, 0),
                new GeoPoint3(60, 10, 0),
                new GeoPoint3(80, 50, 0),
            };
            DxfSpline actual = CreateFactory.ControlSpline(points, 3, closed: true);
            DxfNurbsData nurbs = actual.NurbsData;
            IReadOnlyList<double> knots = nurbs.GetKnots();
            IReadOnlyList<GeoPoint3> cvs = nurbs.GetControlPoints();

            // Clamped periodic spline of degree 3 on 4 control points starts with 4 repeated 0.0 knots
            // and ends with 4 repeated end knots (not unclamped [0, 1, 2, ..., 10]).
            Assert.Equal(3, nurbs.Degree);
            Assert.True(knots.Count >= 8, "Expected at least 8 knots, got " + knots.Count);
            Assert.True(
                Math.Abs(knots[0]) <= Tol.EqualPoint
                    && Math.Abs(knots[1]) <= Tol.EqualPoint
                    && Math.Abs(knots[2]) <= Tol.EqualPoint
                    && Math.Abs(knots[3]) <= Tol.EqualPoint,
                "Expected clamped start knots [0,0,0,0,...], got [" + string.Join(", ", knots.Take(4)) + "]"
            );
            GeoPoint3 firstCv = cvs[0];
            GeoPoint3 lastCv = cvs[cvs.Count - 1];
            Assert.True(
                Math.Abs(firstCv.X - lastCv.X) <= Tol.EqualPoint && Math.Abs(firstCv.Y - lastCv.Y) <= Tol.EqualPoint,
                "Expected clamped closed CV start == end, got ("
                    + firstCv.X
                    + ","
                    + firstCv.Y
                    + ") vs ("
                    + lastCv.X
                    + ","
                    + lastCv.Y
                    + ")"
            );
        }

        /// <summary>Row 37: export_to_file, save_as and dump_drawing must not leave an empty target folder behind on refusal.</summary>
        [Fact]
        public async Task Row37_OutputTools_DoNotLeaveEmptyFolderOnRefusal()
        {
            using TestApp app = TestApp.Start();
            await app.NewAsync();
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            string root = TestFolder.Make("a24-row37");
            string exportDir = Path.Combine(root, "newdir_export");
            string exportPath = Path.Combine(exportDir, "a.json");

            // Calling ExportToFile directly with NaN tolerance reproduces the --attach RemoteJson.Number refusal
            // after McpKit.Target; no empty directory may be left behind.
            var tools = new DrawingTools(harness.Session);
            Assert.ThrowsAny<Exception>(() => tools.ExportToFile("json", exportPath, null, double.NaN, false));
            Assert.False(Directory.Exists(exportDir), "export_to_file left empty folder behind: " + exportDir);

            // In file mode, saving to a path where an existing file blocks a nested folder or dump fails must leave no folder.
            string saveDir = Path.Combine(root, "newdir_save");
            string savePath = Path.Combine(saveDir, "a.dxf");
            // Open a second tab in the app and save to a path whose name collides after resolution, or test via SaveAs when app refuses:
            // Disconnect the server side while backend is already cached so Target runs before SaveCopy fails.
            string dumpSub = "a24-row37-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string dumpDir = Path.Combine(Path.GetFullPath(McpKit.DebugFolder()), dumpSub);
            try
            {
                // Make Target run while backend is connected, then kill app during SaveCopy / Dump via closed document.
                string existingFile = Path.Combine(root, "other.dxf");
                CadDocument.From(new DxfDatabase("AC1027")).SaveAs(existingFile);
                await app.OpenAsync(existingFile);
                // Now dispose app: Backend was already attached, but calling tools.SaveAs/DumpDrawing hits Target before SaveCopy.
                app.Dispose();
                Assert.ThrowsAny<Exception>(() => tools.SaveAs(savePath, null, null, false));
                Assert.False(Directory.Exists(saveDir), "save_as left empty folder behind: " + saveDir);

                Assert.ThrowsAny<Exception>(() => tools.DumpDrawing(Path.Combine(dumpSub, "a.dxf")));
                Assert.False(Directory.Exists(dumpDir), "dump_drawing left empty folder behind: " + dumpDir);
            }
            finally
            {
                if (Directory.Exists(dumpDir))
                {
                    try
                    {
                        Directory.Delete(dumpDir, true);
                    }
                    catch (IOException) { }
                }
            }
        }

        /// <summary>Row 39: dump_drawing must refuse trailing directory separators instead of creating a nameless .dxf file.</summary>
        [Fact]
        public async Task Row39_DumpDrawing_RefusesTrailingSeparator()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string sub = "a24-row39-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string dir = Path.Combine(Path.GetFullPath(McpKit.DebugFolder()), sub);
            try
            {
                string errBack = await harness.FailAsync("dump_drawing", ("path", sub + "\\"));
                Assert.Contains("file", errBack, StringComparison.OrdinalIgnoreCase);
                Assert.False(Directory.Exists(dir), "Trailing backslash created directory " + dir);

                string errFwd = await harness.FailAsync("dump_drawing", ("path", sub + "/"));
                Assert.Contains("file", errFwd, StringComparison.OrdinalIgnoreCase);
                Assert.False(Directory.Exists(dir), "Trailing slash created directory " + dir);
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    try
                    {
                        Directory.Delete(dir, true);
                    }
                    catch (IOException) { }
                }
            }
        }

        /// <summary>Row 41: fits and free_space must refuse overflowing JSON numbers (1e400) as ArgumentException rather than unhandled FormatException.</summary>
        [Fact]
        public async Task Row41_FitsAndFreeSpace_RefuseOverflowJsonNumberCleanly()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonElement cand = JsonDocument.Parse("[0, 0, 1e400, 10]").RootElement.Clone();
            string errFits = await harness.FailAsync("fits", ("candidate", cand));
            Assert.Contains("finite", errFits, StringComparison.OrdinalIgnoreCase);

            JsonElement frame = JsonDocument
                .Parse("{\"x\": 0, \"y\": 0, \"width\": 1e500, \"height\": 10}")
                .RootElement.Clone();
            string errFree = await harness.FailAsync("free_space", ("frame", frame));
            Assert.Contains("finite", errFree, StringComparison.OrdinalIgnoreCase);

            JsonNode errors = await harness.CallAsync("last_errors");
            string errorsJson = errors.ToJsonString();
            Assert.DoesNotContain("tool failed", errorsJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("FormatException", errorsJson, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 42: measure_distance and measure_area avoid overflow to Infinity and wrap 360.0 to 0.0.</summary>
        [Fact]
        public async Task Row42_MeasureDistanceAndArea_AvoidOverflowAndWrapAngle360()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            JsonNode angleWrap = await harness.CallAsync(
                "measure_distance",
                ("a", new[] { 0.0, 0.0 }),
                ("b", new[] { 100.0, -1e-7 })
            );
            Assert.True(
                Math.Abs((double)angleWrap["angle"] - 0.0) <= 1e-6,
                "Expected wrapped angle 0.0, got " + (double)angleWrap["angle"]
            );

            JsonNode farDist = await harness.CallAsync(
                "measure_distance",
                ("a", new[] { 0.0, 0.0 }),
                ("b", new[] { 1e200, 1e200 })
            );
            double dist = (double)farDist["distance"];
            Assert.True(dist > 1e200 && !double.IsInfinity(dist), "Expected finite distance, got " + dist);

            // Huge area overflows double: must refuse cleanly with ArgumentException, not crash JSON serialization.
            string areaErr = await harness.FailAsync(
                "measure_area",
                ("points", new[] { new[] { 0.0, 0.0 }, new[] { 1e200, 0.0 }, new[] { 1e200, 1e200 } })
            );
            Assert.DoesNotContain("tool failed", areaErr, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("finite", areaErr, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 43: get_dimensions must not crash on a degenerate dimension whose Measurement is NaN/Infinity.</summary>
        [Fact]
        public async Task Row43_GetDimensions_HandlesDegenerateDimensionMeasurement()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            string h = (string)
                (
                    await harness.CallAsync(
                        "add_linear_dim",
                        ("first", new[] { 0.0, 0.0 }),
                        ("second", new[] { 100.0, 0.0 }),
                        ("location", new[] { 50.0, 15.0 })
                    )
                )["handle"];
            var dim = (DxfRotatedDimension)((LocalBackend)harness.Session.Backend).Document.FindEntity(h);
            dim.XLine1Point = new GeoPoint3(-1e308, 0, 0);
            dim.XLine2Point = new GeoPoint3(1e308, 0, 0);

            JsonNode dims = await harness.CallAsync("get_dimensions");
            Assert.Equal(1, (int)dims["total"]);
            double meas = (double)dims["dimensions"][0]["measurement"];
            Assert.True(!double.IsNaN(meas) && !double.IsInfinity(meas));
        }

        /// <summary>Row 44: list_layouts must not crash JSON serialization when a viewport has infinite CustomScale.</summary>
        [Fact]
        public async Task Row44_ListLayouts_HandlesZeroViewHeightViewport()
        {
            string folder = TestFolder.Make("a24-row44");
            string file = Path.Combine(folder, "degen-vp.dxf");
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db);
            CadSpace paper = doc.Spaces.First(s => !s.IsModel && !s.IsBlockEditor);
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 80,
                Height = 1e308,
                ViewHeight = 1e-300,
            };
            paper.Block.AppendEntity(vp);
            doc.SaveAs(file);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = file });
            JsonNode layouts = await harness.CallAsync("list_layouts");
            Assert.NotNull(layouts);
        }

        /// <summary>Row 45: fillet and chamfer always trim both lines even after NOTRIM, and chamfer restores CHAMMODE.</summary>
        [Fact]
        public async Task Row45_FilletAndChamfer_AlwaysTrimAndRestoreChammode()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { AllowScripts = true });
            await harness.CallAsync("new_drawing");

            // Put session into NOTRIM mode and CHAMMODE = 1 (Angle method).
            await harness.CallAsync("run_command", ("text", "FILLET\nT\nN\n"));
            await harness.CallAsync("run_command", ("text", "CHAMFER\nE\nA\n"));

            string a = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 })))[
                    "handle"
                ];
            string b = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 0.0, 100.0 })))[
                    "handle"
                ];

            await harness.CallAsync("fillet", ("first", a), ("second", b), ("radius", 10.0));
            double lenA = (double)(await harness.CallAsync("get_entity", ("handle", a)))["details"]["length"];
            Assert.True(Math.Abs(lenA - 90.0) <= Tol.EqualPoint, "Expected filleted line trimmed to 90, got " + lenA);

            string c = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 200.0, 0.0 }), ("end", new[] { 300.0, 0.0 })))[
                    "handle"
                ];
            string d = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 200.0, 0.0 }), ("end", new[] { 200.0, 100.0 })))[
                    "handle"
                ];

            await harness.CallAsync("chamfer", ("first", c), ("second", d), ("distance1", 10.0), ("distance2", 10.0));
            double lenC = (double)(await harness.CallAsync("get_entity", ("handle", c)))["details"]["length"];
            Assert.True(Math.Abs(lenC - 90.0) <= Tol.EqualPoint, "Expected chamfered line trimmed to 90, got " + lenC);

            IReadOnlyList<DxfTypedValue> chammode = ((LocalBackend)harness.Session.Backend).Document.Database.GetHeader(
                "$CHAMMODE"
            );
            Assert.NotNull(chammode);
            Assert.Equal("1", Convert.ToString(chammode[0].Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>Row 46: edit_viewport must refuse infinite frame span and empty frame array.</summary>
        [Fact]
        public async Task Row46_EditViewport_RefusesInfiniteSpanAndEmptyFrame()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            JsonNode added = await harness.CallAsync(
                "add_viewport",
                ("layout", "Layout1"),
                ("frame", new[] { 20.0, 20.0, 120.0, 90.0 }),
                ("scale", 10.0)
            );
            string vp = (string)added["handles"][0];

            await harness.FailAsync("edit_viewport", ("handle", vp), ("frame", new[] { -1e308, 0.0, 1e308, 10.0 }));

            await harness.FailAsync(
                "edit_viewport",
                ("handle", vp),
                ("frame", Array.Empty<double>()),
                ("locked", true)
            );
        }

        /// <summary>Row 47: EntityFactory and CreateFactory handle/refuse intermediate double overflow cleanly.</summary>
        [Fact]
        public void Row47_Factories_PreventIntermediateDoubleOverflow()
        {
            DxfRadialDimension rad = EntityFactory.RadialDimension(
                new GeoPoint3(0, 0, 0),
                50.0,
                new GeoPoint3(1e200, 1e200, 0),
                string.Empty,
                "ISO-25"
            );
            double dist = Math.Sqrt(rad.ChordPoint.X * rad.ChordPoint.X + rad.ChordPoint.Y * rad.ChordPoint.Y);
            Assert.True(Math.Abs(dist - 50.0) <= Tol.EqualPoint, "Expected radial chord at radius 50, got " + dist);

            DxfPolyline bigDonut = CreateFactory.Donut(new GeoPoint3(0, 0, 0), 1e308, 1.5e308);
            Assert.True(
                !double.IsInfinity(bigDonut.GetPoint2dAt(0).X) && !double.IsInfinity(bigDonut.GetPoint2dAt(1).X),
                "Expected finite donut vertices without (inner + outer) overflow"
            );
            Assert.Throws<ArgumentException>(() => CreateFactory.Donut(new GeoPoint3(1.5e308, 0, 0), 1e308, 1.5e308));
            Assert.Throws<ArgumentException>(() =>
                CreateFactory.Polygon(new GeoPoint3(0, 0, 0), 1e308, 3, inscribed: false, rotation: 0.0)
            );
            Assert.Throws<ArgumentException>(() =>
                CreateFactory.Ellipse(new GeoPoint3(-1e308, 0, 0), new GeoPoint3(1e308, 0, 0), 0.5, 0.0, 2.0 * Math.PI)
            );
            Assert.Throws<ArgumentException>(() =>
                EntityFactory.LinearDimension(
                    new GeoPoint3(-1e308, 0, 0),
                    new GeoPoint3(1e308, 0, 0),
                    new GeoPoint3(0, 10, 0),
                    0.0,
                    string.Empty,
                    "ISO-25"
                )
            );
            Assert.Throws<ArgumentException>(() =>
                EntityFactory.AlignedDimension(
                    new GeoPoint3(-1e308, 0, 0),
                    new GeoPoint3(1e308, 0, 0),
                    new GeoPoint3(0, 10, 0),
                    string.Empty,
                    "ISO-25"
                )
            );
        }

        /// <summary>Row 48: single-line DXF string fields refuse newlines and control characters.</summary>
        [Fact]
        public async Task Row48_SingleLineDxfFields_RefuseControlCharacters()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            await harness.FailAsync("add_table_style", ("name", "T1"), ("description", "A\n0\nENDSEC"));
            await harness.FailAsync("set_table_style", ("name", "Standard"), ("description", "A\r\nB"));
            await harness.FailAsync("add_text_style", ("name", "S1"), ("font", "txt\n0\nENDSEC"));

            await harness.FailAsync(
                "add_attribute_definition",
                ("tag", "TAG\0X"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 3.0)
            );
            await harness.FailAsync(
                "add_attribute_definition",
                ("tag", "TITLE"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 3.0),
                ("prompt", "P\nQ")
            );
            await harness.FailAsync(
                "add_attribute_definition",
                ("tag", "TITLE"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 3.0),
                ("default_value", "D\nE")
            );

            string att = (string)
                (
                    await harness.CallAsync(
                        "add_attribute_definition",
                        ("tag", "TITLE"),
                        ("at", new[] { 0.0, 0.0 }),
                        ("height", 3.0),
                        ("default_value", "OK")
                    )
                )["handle"];
            await harness.CallAsync(
                "define_block",
                ("name", "B48"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { att }),
                ("source", "delete")
            );
            string ins = (string)
                (
                    await harness.CallAsync(
                        "insert_block_with_attributes",
                        ("name", "B48"),
                        ("at", new[] { 10.0, 10.0 })
                    )
                )["handle"];

            await harness.FailAsync("set_attribute", ("handle", ins), ("tag", "TITLE"), ("value", "A\nB"));
        }

        /// <summary>Row 50: CadMake.EditText and CadMake.RenameLayout validate locked layer, undefined justify and control chars directly in core.</summary>
        [Fact]
        public void Row50_CadMake_CoreValidatesEditTextAndRenameLayout()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1027"));
            doc.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE" });
            CadLayerEditor.Add(doc, "Locked50");
            var text = new DxfDBText
            {
                TextString = "HI",
                Position = new GeoPoint3(10, 10, 0),
                Height = 5.0,
                Layer = "Locked50",
            };
            doc.Database.ModelSpace.AppendEntity(text);
            doc.Database.LayerTable["Locked50"].IsLocked = true;

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(doc, "edit_text", new CadMakeArgs().Set("handle", text.Handle).Set("justify", "999"))
            );

            Assert.ThrowsAny<Exception>(() =>
                CadMake.Run(doc, "edit_text", new CadMakeArgs().Set("handle", text.Handle).Set("style", "NOTE"))
            );

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(doc, "rename_layout", new CadMakeArgs().Set("name", "Layout1").Set("new_name", "Sheet\n1"))
            );
        }
    }
}
