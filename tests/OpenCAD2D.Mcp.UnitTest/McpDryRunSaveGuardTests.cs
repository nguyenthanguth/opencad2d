using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Runtime safety tests ensuring an MCP <c>run_plan</c> with <c>dry_run: true</c> refuses every save, export,
    /// and plot-to-file path (typed command, script line, AutoLISP <c>(command ...)</c> / <c>(vl-cmdf ...)</c>,
    /// Remote calls, and MCP tools) in both file mode and attached mode, leaves the drawing file byte-identical,
    /// and still allows normal (non-dry) runs to save.
    /// </summary>
    public class McpDryRunSaveGuardTests
    {
        private static async Task<JsonNode> Plan(McpHarness harness, string steps, bool dryRun = true) =>
            await harness.CallAsync("run_plan", ("steps", JsonNode.Parse(steps)), ("dry_run", dryRun));

        private static string StepsJson(params object[] steps) => JsonSerializer.Serialize(steps);

        private static JsonNode ParseResult(CallToolResult raw)
        {
            string text = string.Join("\n", raw.Content.OfType<TextContentBlock>().Select(t => t.Text));
            Assert.False(raw.IsError == true, text);
            return raw.StructuredContent.HasValue
                ? JsonNode.Parse(raw.StructuredContent.Value.GetRawText())
                : JsonNode.Parse(text);
        }

        [Fact]
        public async Task File_mode_dry_run_refuses_script_and_lisp_saves_and_leaves_file_unchanged()
        {
            string folder = TestFolder.Make("fu6-file-script");
            string path = Drawings.Plate(folder);
            byte[] originalBytes = File.ReadAllBytes(path);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = path, AllowScripts = true }
            );

            string[] bypassScripts =
            {
                "(command)\nQSAVE\n",
                "(c:regen)\nQSAVE\n",
                "(defun c:myreg () (command \"_.REGEN\") (princ))\n(c:myreg)\nQSAVE\n",
                "(command \"LINE\" \"0,0\" \"10,0\" \"\")\nQSAVE\n",
                "(command \"LINE\" \"0,0\" \"10,0\" \"\" \"QSAVE\")",
                "(vl-cmdf \"LINE\" \"0,0\" \"10,0\" \"\" \"QSAVE\")",
                "(apply 'command (list \"QSAVE\"))",
                "LINE 0,0 10,0\n\nQSAVE\n",
            };

            foreach (string script in bypassScripts)
            {
                string steps = StepsJson(
                    new
                    {
                        tool = "add_line",
                        arguments = new { start = new[] { 0.0, 0.0 }, end = new[] { 15.0, 0.0 } },
                    },
                    new { tool = "run_command", arguments = new { text = script } }
                );
                JsonNode result = await Plan(harness, steps, dryRun: true);
                Assert.False((bool)result["ok"], "Expected dry-run refusal for script: " + script);
                string error = (string)result["steps"][1]["error"];
                Assert.NotNull(error);
                Assert.Contains("dry run", error, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(originalBytes, File.ReadAllBytes(path));
                Assert.Equal(4, (int)(await harness.CallAsync("info"))["entityCount"]);
            }
        }

        [Fact]
        public async Task File_mode_dry_run_refuses_export_and_plot_commands_and_writes_no_files()
        {
            string folder = TestFolder.Make("fu6-file-export");
            string path = Drawings.Plate(folder);
            byte[] originalBytes = File.ReadAllBytes(path);
            string outDir = TestFolder.Make("fu6-file-export-out");
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = path, AllowScripts = true }
            );

            string dxfOut = Path.Combine(outDir, "copy.dxf");
            string wblockOut = Path.Combine(outDir, "blk.dxf");
            string svgOut = Path.Combine(outDir, "out.svg");
            string wmfOut = Path.Combine(outDir, "out.wmf");
            string pdfOut = Path.Combine(outDir, "out.pdf");
            string layoutOut = Path.Combine(outDir, "layout.dxf");

            (string Script, string OutputFile)[] cases =
            {
                ("DXFOUT\n" + dxfOut + "\n16\n", dxfOut),
                ("-WBLOCK\n" + wblockOut + "\n*\n", wblockOut),
                ("SVGOUT\n" + svgOut + "\n\n", svgOut),
                ("WMFOUT\n" + wmfOut + "\nAll\n\n", wmfOut),
                ("-EXPORT\nPdf\nDisplay\nNo\n" + pdfOut + "\n", pdfOut),
                ("-LAYOUT\nSaveas\nLayout1\n" + layoutOut + "\n", layoutOut),
            };

            foreach ((string script, string outputFile) in cases)
            {
                string steps = StepsJson(new { tool = "run_command", arguments = new { text = script } });
                JsonNode result = await Plan(harness, steps, dryRun: true);
                Assert.False((bool)result["ok"], "Expected dry-run refusal for script: " + script);
                string error = (string)result["steps"][0]["error"];
                Assert.NotNull(error);
                Assert.Contains("dry run", error, StringComparison.OrdinalIgnoreCase);
                Assert.False(File.Exists(outputFile), "Dry run must not create " + outputFile);
                Assert.Equal(originalBytes, File.ReadAllBytes(path));
            }
        }

        [Fact]
        public async Task File_mode_dry_run_refuses_direct_save_export_plot_and_mcp_tool_paths()
        {
            string folder = TestFolder.Make("fu6-file-direct");
            string path = Drawings.Plate(folder);
            byte[] originalBytes = File.ReadAllBytes(path);
            string outDir = TestFolder.Make("fu6-file-direct-out");
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = path, AllowScripts = true }
            );
            var tools = new DrawingTools(harness.Session);

            string saveAsPath = Path.Combine(outDir, "saveas.dxf");
            string copyPath = Path.Combine(outDir, "copy.dxf");
            string pdfPath = Path.Combine(outDir, "plot.pdf");
            string pubPath = Path.Combine(outDir, "pub.pdf");
            string svgPath = Path.Combine(outDir, "out.svg");
            string jsonPath = Path.Combine(outDir, "out.json");
            string dumpName = "fu6-dry-" + Guid.NewGuid().ToString("N") + ".dxf";
            string dumpPath = Path.Combine(Path.GetTempPath(), "OpenCAD2D", "mcp-debug", dumpName);

            var observed = new List<string>();
            McpServerTool probe = McpServerTool.Create(
                () =>
                {
                    LocalBackend local = Assert.IsType<LocalBackend>(harness.Session.Backend);

                    // Typed / script line / (command ...) / (vl-cmdf ...) directly on LocalBackend during dry run.
                    foreach (
                        string script in new[]
                        {
                            "QSAVE",
                            "(setq x 1) QSAVE",
                            "(command)\nQSAVE",
                            "(c:regen)\nQSAVE",
                            "(command \"QSAVE\")",
                            "(vl-cmdf \"QSAVE\")",
                        }
                    )
                    {
                        var ex = Assert.Throws<InvalidOperationException>(() => local.RunCommand(script));
                        Assert.Contains("dry run", ex.Message, StringComparison.OrdinalIgnoreCase);
                        observed.Add(script);
                    }

                    // Direct CadDocument / CadOutputJobs save/export/plot methods.
                    AssertDryRun<InvalidOperationException>(() => local.Save(null));
                    AssertDryRun<InvalidOperationException>(() => local.Document.Save());
                    AssertDryRun<InvalidOperationException>(() => local.Document.SaveAs(saveAsPath));
                    AssertDryRun<InvalidOperationException>(() => local.Document.SaveCopy(copyPath, null));
                    AssertDryRun<InvalidOperationException>(() =>
                        CadOutputJobs.PlotPdf(pdfPath, local.Document, new OpenCAD2D.Remote.CadRemotePlotRequest())
                    );
                    AssertDryRun<InvalidOperationException>(() =>
                        CadOutputJobs.PublishPdf(
                            pubPath,
                            local.Document,
                            new[] { new OpenCAD2D.Remote.CadRemotePlotRequest() }
                        )
                    );
                    AssertDryRun<InvalidOperationException>(() =>
                        CadOutputJobs.WriteSvg(svgPath, local.Document, new OpenCAD2D.Remote.CadRemoteRenderRequest())
                    );

                    // Direct MCP file-writing tools invoked during a dry run.
                    AssertDryRun<McpException>(() => tools.Save());
                    AssertDryRun<McpException>(() => tools.SaveAs(copyPath, overwrite: true));
                    AssertDryRun<McpException>(() => tools.PlotPdf(pdfPath, overwrite: true));
                    AssertDryRun<McpException>(() =>
                        tools.PublishPdf(pubPath, new[] { new PublishSheet() }, overwrite: true)
                    );
                    AssertDryRun<McpException>(() => tools.ExportSvg(svgPath, overwrite: true));
                    AssertDryRun<McpException>(() => tools.ExportToFile("json", jsonPath, overwrite: true));
                    AssertDryRun<McpException>(() => tools.DumpDrawing(dumpName));

                    return new { checkedCount = observed.Count };
                },
                new McpServerToolCreateOptions { Name = "probe_dry_run" }
            );

            try
            {
                CallToolResult raw = await McpAudit10FixTests.RunCustomPlanAsync(
                    harness.Session,
                    new[] { probe },
                    "[{\"id\":\"p\",\"tool\":\"probe_dry_run\",\"arguments\":{}}]",
                    dryRun: true
                );
                JsonNode res = ParseResult(raw);
                Assert.True((bool)res["ok"], res.ToJsonString());
                Assert.Equal(6, observed.Count);
                Assert.Equal(originalBytes, File.ReadAllBytes(path));
                Assert.False(File.Exists(saveAsPath));
                Assert.False(File.Exists(copyPath));
                Assert.False(File.Exists(pdfPath));
                Assert.False(File.Exists(pubPath));
                Assert.False(File.Exists(svgPath));
                Assert.False(File.Exists(jsonPath));
                Assert.False(File.Exists(dumpPath));
            }
            finally
            {
                if (File.Exists(dumpPath))
                {
                    File.Delete(dumpPath);
                }
            }
        }

        [Fact]
        public async Task Attached_mode_dry_run_refuses_remote_script_export_plot_and_mcp_tool_paths()
        {
            using TestApp app = TestApp.Start();
            string folder = TestFolder.Make("fu6-attach-dry");
            string path = Drawings.Plate(folder);
            byte[] originalBytes = File.ReadAllBytes(path);
            await app.OpenAsync(path);

            string outDir = TestFolder.Make("fu6-attach-out");
            string saveAsPath = Path.Combine(outDir, "saveas.dxf");
            string copyPath = Path.Combine(outDir, "copy.dxf");
            string dxfOutPath = Path.Combine(outDir, "dxfout.dxf");
            string wblockPath = Path.Combine(outDir, "wblock.dxf");
            string svgOutPath = Path.Combine(outDir, "svgout.svg");
            string pdfPath = Path.Combine(outDir, "plot.pdf");
            string pubPath = Path.Combine(outDir, "pub.pdf");
            string svgPath = Path.Combine(outDir, "export.svg");
            string jsonPath = Path.Combine(outDir, "export.json");
            string dumpName = "fu6-att-dry-" + Guid.NewGuid().ToString("N") + ".dxf";
            string dumpPath = Path.Combine(Path.GetTempPath(), "OpenCAD2D", "mcp-debug", dumpName);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    AllowScripts = true,
                }
            );
            var tools = new DrawingTools(harness.Session);

            McpServerTool probe = McpServerTool.Create(
                () =>
                {
                    RemoteBackend remote = Assert.IsType<RemoteBackend>(harness.Session.Backend);
                    CadRemoteDocument doc = remote.Document;

                    // Remote save / saveAs / saveCopy / plotPdf / publishPdf / exportSvg / exportToFile.
                    AssertDryRun<CadRemoteException>(() => doc.Save(), "doc.Save");
                    AssertDryRun<CadRemoteException>(() => doc.SaveAs(saveAsPath), "doc.SaveAs");
                    AssertDryRun<CadRemoteException>(() => doc.SaveCopy(copyPath, "dxf", null, true), "doc.SaveCopy");
                    AssertDryRun<CadRemoteException>(
                        () => doc.PlotPdf(pdfPath, true, new CadRemotePlotRequest { Layout = "Model" }),
                        "doc.PlotPdf"
                    );
                    AssertDryRun<CadRemoteException>(
                        () => doc.PublishPdf(pubPath, true, new[] { new CadRemotePlotRequest { Layout = "Model" } }),
                        "doc.PublishPdf"
                    );
                    AssertDryRun<CadRemoteException>(
                        () => doc.ExportSvg(svgPath, true, new CadRemoteRenderRequest { Layout = "Model" }),
                        "doc.ExportSvg"
                    );
                    AssertDryRun<CadRemoteException>(
                        () => doc.ExportToFile("json", "Model", 0.001, jsonPath, true),
                        "doc.ExportToFile"
                    );

                    // Remote typed command / script lines / AutoLISP (command ...) / (vl-cmdf ...).
                    foreach (
                        string script in new[]
                        {
                            "QSAVE\n",
                            "(setq x 1) QSAVE\n",
                            "(command)\nQSAVE\n",
                            "(c:regen)\nQSAVE\n",
                            "(command \"QSAVE\")\n",
                            "(vl-cmdf \"QSAVE\")\n",
                            "DXFOUT\n" + dxfOutPath + "\n16\n",
                            "-WBLOCK\n" + wblockPath + "\n*\n",
                            "SVGOUT\n" + svgOutPath + "\n\n",
                        }
                    )
                    {
                        AssertDryRun<CadRemoteException>(
                            () => doc.SendCommand(script, TimeSpan.FromSeconds(5)),
                            "SendCommand: " + script
                        );
                    }

                    // MCP tools invoked during an attached dry run.
                    AssertDryRun<McpException>(() => tools.Save());
                    AssertDryRun<McpException>(() => tools.SaveAs(copyPath, overwrite: true));
                    AssertDryRun<McpException>(() => tools.PlotPdf(pdfPath, overwrite: true));
                    AssertDryRun<McpException>(() =>
                        tools.PublishPdf(pubPath, new[] { new PublishSheet() }, overwrite: true)
                    );
                    AssertDryRun<McpException>(() => tools.ExportSvg(svgPath, overwrite: true));
                    AssertDryRun<McpException>(() => tools.ExportToFile("json", jsonPath, overwrite: true));
                    AssertDryRun<McpException>(() => tools.DumpDrawing(dumpName));

                    return new { ok = true };
                },
                new McpServerToolCreateOptions { Name = "probe_attached_dry_run" }
            );

            try
            {
                CallToolResult raw = await McpAudit10FixTests.RunCustomPlanAsync(
                    harness.Session,
                    new[] { probe },
                    "[{\"id\":\"p\",\"tool\":\"probe_attached_dry_run\",\"arguments\":{}}]",
                    dryRun: true
                );
                JsonNode res = ParseResult(raw);
                Assert.True((bool)res["ok"], res.ToJsonString());
                Assert.Equal(originalBytes, File.ReadAllBytes(path));
                Assert.False(File.Exists(saveAsPath));
                Assert.False(File.Exists(copyPath));
                Assert.False(File.Exists(dxfOutPath));
                Assert.False(File.Exists(wblockPath));
                Assert.False(File.Exists(svgOutPath));
                Assert.False(File.Exists(pdfPath));
                Assert.False(File.Exists(pubPath));
                Assert.False(File.Exists(svgPath));
                Assert.False(File.Exists(jsonPath));
                Assert.False(File.Exists(dumpPath));
            }
            finally
            {
                if (File.Exists(dumpPath))
                {
                    File.Delete(dumpPath);
                }
            }
        }

        [Fact]
        public async Task Dry_run_without_save_leaves_file_byte_identical_and_normal_run_still_saves()
        {
            // File mode
            string fileFolder = TestFolder.Make("fu6-normal-file");
            string filePath = Drawings.Plate(fileFolder);
            byte[] fileBefore = File.ReadAllBytes(filePath);
            await using McpHarness fileHarness = await McpHarness.StartAsync(
                new McpOptions { File = filePath, AllowScripts = true }
            );

            string drawSteps = StepsJson(
                new { tool = "add_line", arguments = new { start = new[] { 0.0, 0.0 }, end = new[] { 40.0, 20.0 } } },
                new { tool = "run_command", arguments = new { text = "CIRCLE 50,50 10\n" } }
            );

            JsonNode fileDry = await Plan(fileHarness, drawSteps, dryRun: true);
            Assert.True((bool)fileDry["ok"], fileDry.ToJsonString());
            Assert.True((bool)fileDry["rolledBack"]);
            Assert.Equal(4, (int)(await fileHarness.CallAsync("info"))["entityCount"]);
            Assert.Equal(fileBefore, File.ReadAllBytes(filePath));

            // Normal (non-dry) run + save still persists to disk.
            JsonNode fileReal = await Plan(fileHarness, drawSteps, dryRun: false);
            Assert.True((bool)fileReal["ok"], fileReal.ToJsonString());
            Assert.Equal(6, (int)(await fileHarness.CallAsync("info"))["entityCount"]);
            await fileHarness.CallAsync("save");
            Assert.NotEqual(fileBefore, File.ReadAllBytes(filePath));
            Assert.Equal(6, CadDocument.Open(filePath).ModelSpace.Block.Count(e => !e.IsErased));

            // Attached mode
            using TestApp app = TestApp.Start();
            string attFolder = TestFolder.Make("fu6-normal-attach");
            string attPath = Drawings.Plate(attFolder);
            byte[] attBefore = File.ReadAllBytes(attPath);
            await app.OpenAsync(attPath);

            await using McpHarness attHarness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            string attSteps = StepsJson(
                new { tool = "add_line", arguments = new { start = new[] { 0.0, 0.0 }, end = new[] { 40.0, 20.0 } } }
            );

            JsonNode attDry = await Plan(attHarness, attSteps, dryRun: true);
            Assert.True((bool)attDry["ok"], attDry.ToJsonString());
            Assert.True((bool)attDry["rolledBack"]);
            Assert.Equal(4, (int)(await attHarness.CallAsync("info"))["entityCount"]);
            Assert.Equal(attBefore, File.ReadAllBytes(attPath));

            // Read-only tools (render_png, compare_drawings) still work in an attached dry run without writing files.
            string readSteps = StepsJson(
                new { tool = "render_png", arguments = new { width = 200 } },
                new { tool = "compare_drawings", arguments = new { a = "current", b = attPath } }
            );
            JsonNode attReadDry = await Plan(attHarness, readSteps, dryRun: true);
            Assert.True((bool)attReadDry["ok"], attReadDry.ToJsonString());
            Assert.Equal(attBefore, File.ReadAllBytes(attPath));

            JsonNode attReal = await Plan(attHarness, attSteps, dryRun: false);
            Assert.True((bool)attReal["ok"], attReal.ToJsonString());
            Assert.Equal(5, (int)(await attHarness.CallAsync("info"))["entityCount"]);
            await attHarness.CallAsync("save");
            Assert.NotEqual(attBefore, File.ReadAllBytes(attPath));
            Assert.Equal(5, CadDocument.Open(attPath).ModelSpace.Block.Count(e => !e.IsErased));
        }

        [Fact]
        public async Task Remote_disconnect_mid_dry_run_releases_dry_run_guard()
        {
            using TestApp app = TestApp.Start();
            string folder = TestFolder.Make("fu6-disconnect");
            string path = Drawings.Plate(folder);
            await app.OpenAsync(path);

            using (var clientA = new CadApplication(CadApplication.GetRunning(app.Folder).Single()))
            {
                CadRemoteDocument docA = clientA.Documents.Single();
                docA.BeginDryRun();
                AssertDryRun<CadRemoteException>(() => docA.Save(), "save while dry run active");
            }

            // Wait briefly for the server's client loop to observe EOF and release the connection's dry-run scope.
            using var clientB = new CadApplication(CadApplication.GetRunning(app.Folder).Single());
            CadRemoteDocument docB = clientB.Documents.Single();
            Exception last = null;

            for (int attempt = 0; attempt < 25; attempt++)
            {
                try
                {
                    docB.Save();
                    last = null;
                    break;
                }
                catch (CadRemoteException ex)
                {
                    last = ex;
                    await Task.Delay(50);
                }
            }

            Assert.Null(last);
        }

        private static void AssertDryRun<TException>(Action action, string label = null)
            where TException : Exception
        {
            TException ex = null;

            try
            {
                action();
            }
            catch (TException caught)
            {
                ex = caught;
            }

            Assert.True(ex != null, "Expected " + typeof(TException).Name + " for " + (label ?? "action"));
            Assert.Contains("dry run", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
    }
}
