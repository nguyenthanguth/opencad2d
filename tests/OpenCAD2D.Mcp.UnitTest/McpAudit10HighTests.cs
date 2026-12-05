using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Regression tests for audit10 HIGH rows in the a10mcpb scope (rows 18 to 30).</summary>
    public class McpAudit10HighTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1e-4);

        /// <summary>Row 18: dump_drawing must refuse overwriting the open drawing via an aliased path even under --read-only.</summary>
        [Fact]
        public async Task Row18_DumpDrawing_RefusesOwnFileViaExtendedPathUnderReadOnly()
        {
            string debugFolder = Path.GetFullPath(McpKit.DebugFolder());
            string sub = Path.Combine(debugFolder, "row18-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(sub);

            try
            {
                string own = Path.Combine(sub, "before.dxf");
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)));
                CadDocument.From(db).SaveAs(own);
                byte[] before = File.ReadAllBytes(own);

                // Open the drawing through its \\?\ extended path so raw string equality misses it.
                string extendedOwn = @"\\?\" + own;
                await using McpHarness harness = await McpHarness.StartAsync(
                    new McpOptions { File = extendedOwn, ReadOnly = true }
                );
                string relative = Path.Combine(Path.GetFileName(sub), "before.dxf");
                string error = await harness.FailAsync("dump_drawing", ("path", relative));
                Assert.Contains("own file", error, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(before, File.ReadAllBytes(own));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(sub))
                    {
                        Directory.Delete(sub, true);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Row 19: add_dimension_style with text_style "Standard" must succeed rather than crashing on duplicate table record.</summary>
        [Fact]
        public async Task Row19_AddDimensionStyle_WithStandardTextStyleSucceeds()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            JsonNode added = await harness.CallAsync(
                "add_dimension_style",
                ("name", "MY_DIM"),
                ("text_style", "Standard")
            );
            Assert.Equal("MY_DIM", (string)added["name"]);

            JsonNode styles = await harness.CallAsync("list_dimension_styles");
            Assert.Contains(styles.AsArray(), s =>
                string.Equals((string)s["name"], "MY_DIM", StringComparison.Ordinal)
            );
        }

        /// <summary>Row 20: add_dimension_style refuses $ in name, overflow/NaN/undefined enum variables and invalid Dimscale/Dimtxt/Dimasz.</summary>
        [Fact]
        public async Task Row20_AddDimensionStyle_ValidatesNameAndVariables()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string dollarErr = await harness.FailAsync("add_dimension_style", ("name", "A$0"));
            Assert.Contains("$", dollarErr);

            string overflowErr = await harness.FailAsync(
                "add_dimension_style",
                ("name", "D_OVF"),
                ("variables", new Dictionary<string, double> { ["Dimdec"] = 1e20 })
            );
            Assert.Contains("between", overflowErr);

            string negScaleErr = await harness.FailAsync(
                "add_dimension_style",
                ("name", "D_NEGSCALE"),
                ("variables", new Dictionary<string, double> { ["Dimscale"] = -5.0 })
            );
            Assert.Contains("0 or more", negScaleErr);

            string zeroTxtErr = await harness.FailAsync(
                "add_dimension_style",
                ("name", "D_ZEROTXT"),
                ("variables", new Dictionary<string, double> { ["Dimtxt"] = 0.0 })
            );
            Assert.Contains("above 0", zeroTxtErr);

            string negAszErr = await harness.FailAsync(
                "add_dimension_style",
                ("name", "D_NEGASZ"),
                ("variables", new Dictionary<string, double> { ["Dimasz"] = -1.0 })
            );
            Assert.Contains("0 or more", negAszErr);

            string badEnumErr = await harness.FailAsync(
                "add_dimension_style",
                ("name", "D_BADENUM"),
                ("variables", new Dictionary<string, double> { ["Dimlwd"] = 999999.0 })
            );
            Assert.Contains("not valid", badEnumErr);
        }

        /// <summary>Row 21: fillet and chamfer with the same polyline handle for first and second must not crash with ArgumentOutOfRangeException.</summary>
        [Fact]
        public async Task Row21_FilletAndChamfer_SamePolylineHandleRoundsOrCutsCorner()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string pl1 = (string)
                (
                    await harness.CallAsync(
                        "add_polyline",
                        ("points", new[] { new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 }, new[] { 100.0, 100.0 } }),
                        ("closed", false)
                    )
                )["handle"];

            JsonNode filleted = await harness.CallAsync(
                "fillet",
                ("first", pl1),
                ("radius", 10.0),
                ("second", pl1),
                ("first_point", new[] { 50.0, 0.0 }),
                ("second_point", new[] { 100.0, 50.0 })
            );
            Assert.Contains(pl1, filleted["changed"].AsArray().Select(n => (string)n));

            string pl2 = (string)
                (
                    await harness.CallAsync(
                        "add_polyline",
                        ("points", new[] { new[] { 200.0, 0.0 }, new[] { 300.0, 0.0 }, new[] { 300.0, 100.0 } }),
                        ("closed", false)
                    )
                )["handle"];

            JsonNode chamfered = await harness.CallAsync(
                "chamfer",
                ("first", pl2),
                ("second", pl2),
                ("distance1", 10.0),
                ("first_point", new[] { 250.0, 0.0 }),
                ("second_point", new[] { 300.0, 50.0 })
            );
            Assert.Contains(pl2, chamfered["changed"].AsArray().Select(n => (string)n));
        }

        /// <summary>Row 22: lengthen succeeds on target, refuses & rolls back when pick hits a nearby line, and preserves prior edits on no-change in both file and attached modes.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row22_Lengthen_LengthensTargetAndRollsBackStrayMutation(bool attached)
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

            string h10 = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 })))[
                    "handle"
                ];
            string h11 = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 50.0, 0.0 }), ("end", new[] { 50.0, 100.0 })))[
                    "handle"
                ];

            // 1. Negative case: end_point [50, 0.1] lies on h11 rather than h10 -> must fail cleanly and roll back h11.
            await harness.FailAsync(
                "lengthen",
                ("handle", h10),
                ("mode", "delta"),
                ("value", 20.0),
                ("end_point", new[] { 50.0, 0.1 })
            );

            double otherAfterFail = (double)
                (await harness.CallAsync("get_entity", ("handle", h11)))["details"]["length"];
            double targetAfterFail = (double)
                (await harness.CallAsync("get_entity", ("handle", h10)))["details"]["length"];
            Assert.True(
                Math.Abs(otherAfterFail - 100.0) <= Tol.EqualPoint,
                "Nearby line h11 was mutated to length " + otherAfterFail
            );
            Assert.True(
                Math.Abs(targetAfterFail - 100.0) <= Tol.EqualPoint,
                "Target line h10 changed on failed lengthen to " + targetAfterFail
            );

            // 2. Positive case: pick on h10 near its end -> must lengthen h10 to 120 while keeping h11 at 100.
            JsonNode ok = await harness.CallAsync(
                "lengthen",
                ("handle", h10),
                ("mode", "delta"),
                ("value", 20.0),
                ("end_point", new[] { 95.0, 0.0 })
            );
            Assert.Contains(h10, ok["changed"].AsArray().Select(n => (string)n));
            double targetAfterOk = (double)
                (await harness.CallAsync("get_entity", ("handle", h10)))["details"]["length"];
            double otherAfterOk = (double)(await harness.CallAsync("get_entity", ("handle", h11)))["details"]["length"];
            Assert.True(
                Math.Abs(targetAfterOk - 120.0) <= Tol.EqualPoint,
                "Expected target h10 lengthened to 120, got " + targetAfterOk
            );
            Assert.True(
                Math.Abs(otherAfterOk - 100.0) <= Tol.EqualPoint,
                "Nearby line h11 changed on valid lengthen to " + otherAfterOk
            );

            // 3. No-change lengthen (percent 100) fails cleanly without undoing the prior edit on h10 (still 120).
            await harness.FailAsync(
                "lengthen",
                ("handle", h10),
                ("mode", "percent"),
                ("value", 100.0),
                ("end_point", new[] { 115.0, 0.0 })
            );
            double targetAfterNoChange = (double)
                (await harness.CallAsync("get_entity", ("handle", h10)))["details"]["length"];
            Assert.True(
                Math.Abs(targetAfterNoChange - 120.0) <= Tol.EqualPoint,
                "Prior edit on h10 was undone by no-change lengthen; length is " + targetAfterNoChange
            );
        }

        /// <summary>Row 23: add_radial_dim and add_diameter_dim must honour location distance (TextPosition & UsingDefaultTextPosition=false).</summary>
        [Fact]
        public async Task Row23_AddRadialAndDiameterDim_UseLocationForTextPosition()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string farHandle = (string)
                (
                    await harness.CallAsync(
                        "add_radial_dim",
                        ("center", new[] { 0.0, 0.0 }),
                        ("radius", 50.0),
                        ("location", new[] { 200.0, 0.0 })
                    )
                )["handle"];
            string nearHandle = (string)
                (
                    await harness.CallAsync(
                        "add_radial_dim",
                        ("center", new[] { 0.0, 0.0 }),
                        ("radius", 50.0),
                        ("location", new[] { 10.0, 0.0 })
                    )
                )["handle"];

            JsonNode farInfo = await harness.CallAsync("get_entity", ("handle", farHandle));
            JsonNode nearInfo = await harness.CallAsync("get_entity", ("handle", nearHandle));
            double farX = (double)farInfo["details"]["textPosition"][0];
            double nearX = (double)nearInfo["details"]["textPosition"][0];
            Assert.True(Math.Abs(farX - 200.0) <= Tol.EqualPoint, "Expected far textPosition.X near 200, got " + farX);
            Assert.True(Math.Abs(nearX - 10.0) <= Tol.EqualPoint, "Expected near textPosition.X near 10, got " + nearX);

            string diaHandle = (string)
                (
                    await harness.CallAsync(
                        "add_diameter_dim",
                        ("center", new[] { 0.0, 0.0 }),
                        ("radius", 50.0),
                        ("location", new[] { 200.0, 0.0 })
                    )
                )["handle"];
            JsonNode diaInfo = await harness.CallAsync("get_entity", ("handle", diaHandle));
            double diaX = (double)diaInfo["details"]["textPosition"][0];
            Assert.True(
                Math.Abs(diaX - 200.0) <= Tol.EqualPoint,
                "Expected diameter textPosition.X near 200, got " + diaX
            );
        }

        /// <summary>Row 24: edit_text must refuse style/justify on a locked layer and refuse numeric undefined justify values like "999".</summary>
        [Fact]
        public async Task Row24_EditText_RefusesLockedLayerAndInvalidNumericJustify()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");
            await harness.CallAsync("add_text_style", ("name", "NOTE"), ("font", "txt"));
            await harness.CallAsync("add_layer", ("name", "LockedText"), ("locked", false));

            string text = (string)
                (
                    await harness.CallAsync(
                        "add_text",
                        ("text", "HELLO"),
                        ("at", new[] { 0.0, 0.0 }),
                        ("height", 5.0),
                        ("layer", "LockedText")
                    )
                )["handle"];

            string badJustify = await harness.FailAsync("edit_text", ("handle", text), ("justify", "999"));
            Assert.Contains("TopLeft", badJustify);

            await harness.CallAsync("set_layer", ("name", "LockedText"), ("locked", true));
            string lockedStyle = await harness.FailAsync("edit_text", ("handle", text), ("style", "NOTE"));
            Assert.Contains("locked", lockedStyle, StringComparison.OrdinalIgnoreCase);

            string lockedJustify = await harness.FailAsync("edit_text", ("handle", text), ("justify", "MiddleCenter"));
            Assert.Contains("locked", lockedJustify, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Row 25: list_layouts reports PaperSize in inches when PlotPaperUnits is Inches in both file and attached modes.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Row25_ListLayouts_ReportsPaperSizeInInchesWhenPaperUnitsAreInches(bool attached)
        {
            string folder = TestFolder.Make(attached ? "row25-app" : "row25-file");
            string file = Path.Combine(folder, "inch-layout.dxf");
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db);
            CadSpace space = doc.Spaces.First(s => !s.IsModel && !s.IsBlockEditor);
            space.Layout.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            space.Layout.CanonicalMediaName = "ANSI_A_(215.90_x_279.40_MM)";
            Assert.True(space.Layout.PlotPaperSize.X > 200.0, "Expected DXF PlotPaperSize in mm");
            doc.SaveAs(file);

            using TestApp app = attached ? TestApp.Start() : null;
            if (attached)
            {
                await app.OpenAsync(file);
            }

            await using McpHarness harness = await McpHarness.StartAsync(
                attached ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions { File = file }
            );
            JsonNode layouts = await harness.CallAsync("list_layouts");
            JsonNode sheet = layouts.AsArray().First(l => (string)l["name"] == space.Name);
            Assert.Equal("inches", (string)sheet["paperUnits"]);
            double w = (double)sheet["paperSize"][0];
            double h = (double)sheet["paperSize"][1];
            Assert.True(Math.Abs(w - 8.5) <= Tol.EqualPoint, "Expected 8.5 inches, got " + w);
            Assert.True(Math.Abs(h - 11.0) <= Tol.EqualPoint, "Expected 11 inches, got " + h);
        }

        /// <summary>Row 26: get_entity and query_entities report WCS vertices/bulge/angles for Negative-Z normal polylines and arcs.</summary>
        [Fact]
        public async Task Row26_EntityDetailsAndDescriber_ConvertNegativeNormalPolylineAndArcToWcs()
        {
            string folder = TestFolder.Make("row26");
            string file = Path.Combine(folder, "negz.dxf");
            var db = new DxfDatabase("AC1027");

            var pl = new DxfPolyline { Normal = new GeoVector3(0.0, 0.0, -1.0) };
            pl.AddVertexAt(0, new GeoPoint2(10.0, 0.0), 0.5, 0.0, 0.0);
            pl.AddVertexAt(1, new GeoPoint2(20.0, 0.0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(pl);

            var arc = new DxfArc(
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoVector3(0.0, 0.0, -1.0),
                10.0,
                0.0,
                Math.PI / 2.0
            );
            db.ModelSpace.AppendEntity(arc);

            CadDocument.From(db).SaveAs(file);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = file });
            JsonNode queried = await harness.CallAsync("query_entities");
            JsonArray items = queried["entities"].AsArray();

            JsonNode plRow = items.First(e => (string)e["kind"] == "LWPOLYLINE");
            double qx0 = (double)plRow["geometry"]["vertices"][0][0];
            Assert.True(
                Math.Abs(qx0 - (-10.0)) <= Tol.EqualPoint,
                "query_entities polyline v0.X should be -10, got " + qx0
            );

            JsonNode plDetail = await harness.CallAsync("get_entity", ("handle", (string)plRow["handle"]));
            double dx0 = (double)plDetail["details"]["vertices"][0]["at"][0];
            double bulge0 = (double)plDetail["details"]["vertices"][0]["bulge"];
            Assert.True(
                Math.Abs(dx0 - (-10.0)) <= Tol.EqualPoint,
                "get_entity polyline v0.X should be -10, got " + dx0
            );
            Assert.True(
                Math.Abs(bulge0 - (-0.5)) <= Tol.EqualPoint,
                "get_entity polyline bulge should be -0.5, got " + bulge0
            );

            JsonNode arcRow = items.First(e => (string)e["kind"] == "ARC");
            double qs = (double)arcRow["geometry"]["startAngle"];
            double qe = (double)arcRow["geometry"]["endAngle"];
            Assert.True(Math.Abs(qs - 90.0) <= Tol.EqualPoint, "query_entities arc startAngle should be 90, got " + qs);
            Assert.True(Math.Abs(qe - 180.0) <= Tol.EqualPoint, "query_entities arc endAngle should be 180, got " + qe);

            JsonNode arcDetail = await harness.CallAsync("get_entity", ("handle", (string)arcRow["handle"]));
            double ds = (double)arcDetail["details"]["startAngle"];
            double de = (double)arcDetail["details"]["endAngle"];
            Assert.True(Math.Abs(ds - 90.0) <= Tol.EqualPoint, "get_entity arc startAngle should be 90, got " + ds);
            Assert.True(Math.Abs(de - 180.0) <= Tol.EqualPoint, "get_entity arc endAngle should be 180, got " + de);
        }

        /// <summary>Row 27: get_entity returns details promised by describe_kinds for XLINE, RAY and LEADER.</summary>
        [Fact]
        public async Task Row27_EntityDetails_PopulatesXlineRayAndLeader()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing");

            string xline = (string)
                (await harness.CallAsync("add_xline", ("through", new[] { 10.0, 20.0 }), ("angle", 30.0)))["handle"];
            string ray = (string)
                (await harness.CallAsync("add_ray", ("start", new[] { 5.0, 15.0 }), ("angle", 60.0)))["handle"];
            string leader = (string)
                (
                    await harness.CallAsync(
                        "add_leader",
                        ("points", new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 10.0 }, new[] { 20.0, 10.0 } })
                    )
                )["handle"];

            JsonNode xDetail = await harness.CallAsync("get_entity", ("handle", xline));
            Assert.NotNull(xDetail["details"]["through"]);
            Assert.True(Math.Abs((double)xDetail["details"]["through"][0] - 10.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs((double)xDetail["details"]["angle"] - 30.0) <= Tol.EqualPoint);

            JsonNode rDetail = await harness.CallAsync("get_entity", ("handle", ray));
            Assert.NotNull(rDetail["details"]["start"]);
            Assert.True(Math.Abs((double)rDetail["details"]["start"][0] - 5.0) <= Tol.EqualPoint);
            Assert.True(Math.Abs((double)rDetail["details"]["angle"] - 60.0) <= Tol.EqualPoint);

            JsonNode lDetail = await harness.CallAsync("get_entity", ("handle", leader));
            Assert.NotNull(lDetail["details"]["points"]);
            Assert.Equal(3, lDetail["details"]["points"].AsArray().Count);
            Assert.NotNull(lDetail["details"]["style"]);
        }

        /// <summary>Row 28: EntityDetails.Of must not throw NullReferenceException on DxfMLeader with MTextContent and null MText.</summary>
        [Fact]
        public void Row28_EntityDetails_HandlesMLeaderWithNullMText()
        {
            var mleader = new DxfMLeader { ContentType = DxfContentType.MTextContent, MText = null };
            Dictionary<string, object> details = EntityDetails.Of(mleader);
            Assert.Equal("text", details["content"]);
            Assert.Null(details["text"]);
        }

        /// <summary>Row 29: publish_pdf and Upper(kinds) refuse null array elements with ArgumentException instead of NullReferenceException.</summary>
        [Fact]
        public void Row29_PublishPdfAndKindFilters_RefuseNullElementsCleanly()
        {
            string folder = TestFolder.Make("row29");
            using var session = new McpSession(new McpOptions());
            session.Start();
            session.New(true);
            var tools = new DrawingTools(session);

            ModelContextProtocol.McpException pubErr = Assert.Throws<ModelContextProtocol.McpException>(() =>
                tools.PublishPdf(Path.Combine(folder, "a.pdf"), new PublishSheet[] { null })
            );
            Assert.IsType<ArgumentException>(pubErr.InnerException);
            Assert.Contains("Sheet 1", pubErr.Message);

            ModelContextProtocol.McpException ovErr = Assert.Throws<ModelContextProtocol.McpException>(() =>
                tools.Overlaps(kinds: new string[] { null })
            );
            Assert.IsType<ArgumentException>(ovErr.InnerException);

            ModelContextProtocol.McpException fsErr = Assert.Throws<ModelContextProtocol.McpException>(() =>
                tools.FreeSpace(
                    System.Text.Json.JsonDocument.Parse("[0, 0, 100, 100]").RootElement,
                    kinds: new string[] { null }
                )
            );
            Assert.IsType<ArgumentException>(fsErr.InnerException);

            ModelContextProtocol.McpException fitsErr = Assert.Throws<ModelContextProtocol.McpException>(() =>
                tools.Fits(
                    System.Text.Json.JsonDocument.Parse("[0, 0, 10, 10]").RootElement,
                    kinds: new string[] { null }
                )
            );
            Assert.IsType<ArgumentException>(fitsErr.InnerException);
        }

        /// <summary>Row 30: plot_pdf in --attach mode refuses whitespace-only plot_style just like file mode.</summary>
        [Fact]
        public async Task Row30_PlotPdf_AttachModeRefusesWhitespacePlotStyle()
        {
            string folder = TestFolder.Make("row30");
            using TestApp app = TestApp.Start();
            await app.NewAsync();
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            string err = await harness.FailAsync(
                "plot_pdf",
                ("path", Path.Combine(folder, "ws.pdf")),
                ("plot_style", "   ")
            );
            Assert.Contains("plot style", err, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(Path.Combine(folder, "ws.pdf")));
        }
    }
}
