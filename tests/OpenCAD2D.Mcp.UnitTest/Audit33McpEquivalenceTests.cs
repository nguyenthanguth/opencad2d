using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Behavioural parity and backward-compatibility tests (including older apps with stripped features)
    /// for audit33 Remote and MCP fixes (#12, #13, #30, #31, #32, #33, #48).
    /// </summary>
    public class Audit33McpEquivalenceTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Rows12_13_32_PreviousSelectTransformAndLockedErase_WorkOnNewAndOlderApps(bool stripFeatures)
        {
            string folder = TestFolder.Make("a33-equiv-" + stripFeatures);
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            var lockedLine = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "LOCKED" };
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(lockedLine);
            string path = Path.Combine(folder, "doc.dxf");
            CadDocument.From(db).SaveAs(path);

            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, stripFeatures: stripFeatures);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            // Row #12: select(mode="previous") both unfiltered and filtered
            ((RemoteBackend)attached.Session.Backend).Document.Select(
                new[] { l1.Handle, l2.Handle, lockedLine.Handle }
            );
            JsonNode prevAll = await attached.CallAsync("select", ("mode", "previous"));
            Assert.Equal(3, (int)prevAll["total"]);
            JsonNode prevLocked = await attached.CallAsync(
                "select",
                ("mode", "previous"),
                ("layers", new[] { "LOCKED" })
            );
            Assert.Equal(1, (int)prevLocked["total"]);
            Assert.Equal(lockedLine.Handle, (string)prevLocked["handles"][0]);

            // Row #13: move, rotate, scale, copy
            await attached.CallAsync("move", ("handles", new[] { l1.Handle }), ("delta", new[] { 5.0, 2.0 }));
            JsonNode moved = await attached.CallAsync("get_entity", ("handle", l1.Handle));
            Assert.Equal(5.0, (double)moved["details"]["start"][0], 6);
            Assert.Equal(2.0, (double)moved["details"]["start"][1], 6);

            await attached.CallAsync(
                "rotate",
                ("handles", new[] { l1.Handle }),
                ("base_point", new[] { 5.0, 2.0 }),
                ("angle", 90.0)
            );
            await attached.CallAsync(
                "scale",
                ("handles", new[] { l1.Handle }),
                ("base_point", new[] { 5.0, 2.0 }),
                ("factor", 2.0)
            );
            JsonNode copied = await attached.CallAsync(
                "copy",
                ("handles", new[] { l2.Handle }),
                ("displacements", new[] { new[] { 0.0, 5.0 } })
            );
            Assert.Single(copied["created"].AsArray());

            // Row #32: erase refuses locked layer with exact message, succeeds on unlocked
            Exception ex = await Assert.ThrowsAnyAsync<Exception>(() =>
                attached.CallAsync("erase", ("handles", new[] { lockedLine.Handle }))
            );
            Assert.Contains("locked layer LOCKED", ex.Message, StringComparison.OrdinalIgnoreCase);

            await attached.CallAsync("erase", ("handles", new[] { l2.Handle }));
            JsonNode after = await attached.CallAsync("select", ("mode", "all"));
            Assert.DoesNotContain(l2.Handle, after["handles"].AsArray().Select(n => (string)n));
        }

        [Fact]
        public async Task Row33_LocalBlockPage_ReturnsExactLocalAndXrefDependentBlocks()
        {
            string folder = TestFolder.Make("a33-r33-equiv");
            var xref = new DxfDatabase("AC1027");
            var dep = new DxfBlockTableRecord { Name = "DEP" };
            xref.BlockTable.Add(dep);
            dep.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            dep.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));
            dep.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 1, 0), "DEF", "T1", "Prompt", null) { Height = 2.0 }
            );
            xref.Save(Path.Combine(folder, "xref.dxf"));

            var host = new DxfDatabase("AC1027");
            var local = new DxfBlockTableRecord { Name = "LOC" };
            host.BlockTable.Add(local);
            local.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 3.0));
            DxfBlockTableRecord xr = host.AttachXref("xref.dxf", "xref");
            host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xr));
            string path = Path.Combine(folder, "host.dxf");
            host.Save(path);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            JsonNode locRes = await harness.CallAsync("get_block", ("name", "LOC"), ("page_size", 10));
            Assert.Equal("LOC", (string)locRes["name"]);
            Assert.Equal(1, (int)locRes["total"]);

            JsonNode depRes = await harness.CallAsync("get_block", ("name", "xref|DEP"), ("page_size", 10));
            Assert.Equal("xref|DEP", (string)depRes["name"]);
            Assert.Equal(2, (int)depRes["total"]);
            Assert.Single(depRes["attributeDefinitions"].AsArray());
        }

        [Fact]
        public async Task Round2_Must1_FileModePreviousSelection_ExcludesErasedObjects()
        {
            string folder = TestFolder.Make("a33-r2-must1");
            var db = new DxfDatabase("AC1027");
            var handles = new string[5];

            for (int i = 0; i < 5; i++)
            {
                var line = new DxfLine(new GeoPoint3(i * 10, 0, 0), new GeoPoint3(i * 10 + 5, 0, 0));
                db.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
            }

            string path = Path.Combine(folder, "sel.dxf");
            CadDocument.From(db).SaveAs(path);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });
            ((LocalBackend)harness.Session.Backend).Document.Selection.Set(handles);

            await harness.CallAsync("erase", ("handles", new[] { handles[1] }));
            JsonNode prev = await harness.CallAsync("select", ("mode", "previous"));

            string[] expected = handles
                .Where(h => !string.Equals(h, handles[1], StringComparison.OrdinalIgnoreCase))
                .OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
                .ThenBy(h => h, StringComparer.Ordinal)
                .ToArray();
            string[] actual = prev["handles"].AsArray().Select(n => (string)n).ToArray();

            Assert.Equal(4, (int)prev["total"]);
            Assert.Equal(expected, actual);
        }

        [Fact]
        public async Task Round2_Must2_AttachedPreviousOmitsViewport_AndOldAppRefusesViewportTransform()
        {
            string folder = TestFolder.Make("a33-r2-must2");
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0));
            db.ModelSpace.AppendEntity(line);

            CadDocument doc = CadDocument.From(db, "doc.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(50, 50, 0),
                Width = 40,
                Height = 30,
                ViewCenter = new GeoPoint2(10, 0),
                ViewHeight = 30,
                ViewDirection = new GeoVector3(0, 0, 1),
                On = true,
            };
            layout.Block.AppendEntity(vp);
            string path = Path.Combine(folder, "doc.dxf");
            doc.SaveAs(path);

            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);

            // Attached to new app: select(mode="previous") omits viewport (matching non-shallow PackByHandles)
            using (AppProxy newProxy = AppProxy.Start(app, stripFeatures: false))
            await using (
                McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = newProxy.Folder }
                )
            )
            {
                ((RemoteBackend)attached.Session.Backend).Document.Select(new[] { vp.Handle, line.Handle });
                JsonNode prev = await attached.CallAsync("select", ("mode", "previous"));
                string[] got = prev["handles"].AsArray().Select(n => (string)n).ToArray();
                Assert.Equal(new[] { line.Handle }, got);
                Assert.Equal(1, (int)prev["total"]);
            }

            // Attached to older app (stripFeatures: true): move/rotate/scale of viewport refused as base
            using (AppProxy oldProxy = AppProxy.Start(app, stripFeatures: true))
            await using (
                McpHarness attachedOld = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = oldProxy.Folder }
                )
            )
            {
                string expectedMsg = "The drawing doc.dxf has no object " + vp.Handle + ".";

                Exception moveEx = await Assert.ThrowsAnyAsync<Exception>(() =>
                    attachedOld.CallAsync("move", ("handles", new[] { vp.Handle }), ("delta", new[] { 5.0, 0.0 }))
                );
                Assert.Contains(expectedMsg, moveEx.Message);

                Exception rotEx = await Assert.ThrowsAnyAsync<Exception>(() =>
                    attachedOld.CallAsync(
                        "rotate",
                        ("handles", new[] { vp.Handle }),
                        ("base_point", new[] { 0.0, 0.0 }),
                        ("angle", 45.0)
                    )
                );
                Assert.Contains(expectedMsg, rotEx.Message);

                Exception scaleEx = await Assert.ThrowsAnyAsync<Exception>(() =>
                    attachedOld.CallAsync(
                        "scale",
                        ("handles", new[] { vp.Handle }),
                        ("base_point", new[] { 0.0, 0.0 }),
                        ("factor", 2.0)
                    )
                );
                Assert.Contains(expectedMsg, scaleEx.Message);
            }
        }
    }
}
