using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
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

        [Fact]
        public async Task File_mode_dry_run_refuses_lisp_file_writes_to_drawing_path_and_allows_reads()
        {
            string folder = TestFolder.Make("fu6-r2-lisp-file");
            string path = Drawings.Plate(folder);
            byte[] originalBytes = File.ReadAllBytes(path);
            string junkPath = Path.Combine(folder, "junk.txt");
            string movedPath = Path.Combine(folder, "moved.dxf");
            File.WriteAllText(junkPath, "junk\n");

            string qPath = LispQuote(path);
            string qAlias = LispQuote(Path.Combine(folder, "..", Path.GetFileName(folder), Path.GetFileName(path)));
            string qJunk = LispQuote(junkPath);
            string qMoved = LispQuote(movedPath);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = path, AllowScripts = true }
            );

            string[] badScripts =
            {
                "(setq f (open " + qPath + " \"w\")) (write-line \"x\" f) (close f)",
                "(setq f (open " + qAlias + " \"w\")) (write-line \"x\" f) (close f)",
                "(vl-catch-all-apply 'open (list " + qPath + " \"w\"))",
                "(setq f (open " + qPath + " \"a\")) (write-line \"x\" f) (close f)",
                "(vl-file-copy " + qJunk + " " + qPath + " T)",
                "(vl-file-rename " + qPath + " " + qMoved + ")",
                "(vl-file-rename " + qJunk + " " + qPath + ")",
                "(vl-file-delete " + qPath + ")",
            };

            foreach (string script in badScripts)
            {
                string steps = StepsJson(new { tool = "run_command", arguments = new { text = script } });
                JsonNode result = await Plan(harness, steps, dryRun: true);
                Assert.False((bool)result["ok"], "Expected dry-run refusal for LISP file script: " + script);
                string message = (string)result["message"];
                Assert.DoesNotContain("everything was taken back", message);
                string error = (string)result["steps"][0]["error"];
                Assert.NotNull(error);
                Assert.Contains("dry run", error, StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(path), "Drawing file was removed by: " + script);
                Assert.False(File.Exists(movedPath), "Drawing file was moved by: " + script);
                Assert.Equal(originalBytes, File.ReadAllBytes(path));
            }

            // Reading the drawing file via (open ... "r") during a dry run is still allowed.
            string readSteps = StepsJson(
                new
                {
                    tool = "run_command",
                    arguments = new { text = "(setq f (open " + qPath + " \"r\")) (read-line f) (close f)" },
                }
            );
            JsonNode readOk = await Plan(harness, readSteps, dryRun: true);
            Assert.True((bool)readOk["ok"], readOk.ToJsonString());
            Assert.Equal(originalBytes, File.ReadAllBytes(path));
        }

        [Fact]
        public async Task Attached_mode_dry_run_refuses_lisp_file_writes_to_drawing_path()
        {
            using TestApp app = TestApp.Start();
            string folder = TestFolder.Make("fu6-r2-lisp-attach");
            string path = Drawings.Plate(folder);
            byte[] originalBytes = File.ReadAllBytes(path);
            string junkPath = Path.Combine(folder, "junk.txt");
            string movedPath = Path.Combine(folder, "moved.dxf");
            File.WriteAllText(junkPath, "junk\n");
            await app.OpenAsync(path);

            string qPath = LispQuote(path);
            string qJunk = LispQuote(junkPath);
            string qMoved = LispQuote(movedPath);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    AllowScripts = true,
                }
            );

            McpServerTool probe = McpServerTool.Create(
                () =>
                {
                    RemoteBackend remote = Assert.IsType<RemoteBackend>(harness.Session.Backend);
                    CadRemoteDocument doc = remote.Document;

                    foreach (
                        string script in new[]
                        {
                            "(setq f (open " + qPath + " \"w\")) (write-line \"x\" f) (close f)\n",
                            "(setq f (open " + qPath + " \"a\")) (write-line \"x\" f) (close f)\n",
                            "(vl-file-copy " + qJunk + " " + qPath + " T)\n",
                            "(vl-file-rename " + qPath + " " + qMoved + ")\n",
                            "(vl-file-rename " + qJunk + " " + qPath + ")\n",
                            "(vl-file-delete " + qPath + ")\n",
                        }
                    )
                    {
                        AssertDryRun<CadRemoteException>(
                            () => doc.SendCommand(script, TimeSpan.FromSeconds(5)),
                            "Attached LISP: " + script
                        );
                    }

                    return new { ok = true };
                },
                new McpServerToolCreateOptions { Name = "probe_attached_lisp_files" }
            );

            CallToolResult raw = await McpAudit10FixTests.RunCustomPlanAsync(
                harness.Session,
                new[] { probe },
                "[{\"id\":\"p\",\"tool\":\"probe_attached_lisp_files\",\"arguments\":{}}]",
                dryRun: true
            );
            JsonNode res = ParseResult(raw);
            Assert.True((bool)res["ok"], res.ToJsonString());
            Assert.True(File.Exists(path));
            Assert.False(File.Exists(movedPath));
            Assert.Equal(originalBytes, File.ReadAllBytes(path));
        }

        [Fact]
        public async Task Dry_run_refuses_layer_state_export_and_data_link_write_out()
        {
            string folder = TestFolder.Make("fu6-r2-las-dlu");
            string path = Drawings.Plate(folder);
            string lasPath = Path.Combine(folder, "plan.las");
            string csvPath = Path.Combine(folder, "source.csv");
            File.WriteAllText(csvPath, "Mark,Qty\r\nB-12,2\r\nB-13,3\r\n");
            byte[] csvBefore = File.ReadAllBytes(csvPath);

            // Attach a CSV data link with write-back allowed and a linked table with a modified cell.
            CadDocument setupDoc = CadDocument.Open(path);
            if (setupDoc.Database.TableStyleDictionary == null)
            {
                setupDoc.Database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            if (!setupDoc.Database.TableStyleDictionary.Contains("Standard"))
            {
                setupDoc.Database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());
            }

            var table = new DxfTable(new GeoPoint3(0, 0, 0), 3, 2, 9.0, 30.0);
            setupDoc.Database.ModelSpace.AppendEntity(table);
            setupDoc.Save();

            setupDoc = CadDocument.Open(path);
            DxfTable openedTable = setupDoc.Database.ModelSpace.OfType<DxfTable>().Single();
            Assert.True(
                CadDataLinks
                    .Create(
                        setupDoc,
                        new CadDataLinkSettings
                        {
                            Name = "LINK1",
                            File = csvPath,
                            AllowWritingToSource = true,
                        }
                    )
                    .Succeeded
            );
            Assert.True(CadDataLinks.LinkCells(setupDoc, openedTable.Handle, 0, 0, "LINK1").Succeeded);
            CadTableEditor.SetText(setupDoc, openedTable.Handle, 1, 0, "N-1");
            setupDoc.Save();
            byte[] originalBytes = File.ReadAllBytes(path);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { File = path, AllowScripts = true }
            );

            // -LAYER stAte EXport writes a .las file -> must be refused in dry run.
            string lasScript = "-LAYER\nstAte\nSave\nPlan\n\nEXport\nPlan\n" + lasPath + "\n\n\n";
            JsonNode lasResult = await Plan(
                harness,
                StepsJson(new { tool = "run_command", arguments = new { text = lasScript } }),
                dryRun: true
            );
            Assert.False((bool)lasResult["ok"], lasResult.ToJsonString());
            Assert.Contains("dry run", (string)lasResult["steps"][0]["error"], StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(lasPath), "Dry run must not create .las file.");
            Assert.Equal(originalBytes, File.ReadAllBytes(path));

            // DATALINKUPDATE Write data link writes back to external CSV -> must be refused in dry run.
            string dluScript = "DATALINKUPDATE\nWrite\nK\n";
            JsonNode dluResult = await Plan(
                harness,
                StepsJson(new { tool = "run_command", arguments = new { text = dluScript } }),
                dryRun: true
            );
            Assert.False((bool)dluResult["ok"], dluResult.ToJsonString());
            Assert.Contains("dry run", (string)dluResult["steps"][0]["error"], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(csvBefore, File.ReadAllBytes(csvPath));
            Assert.Equal(originalBytes, File.ReadAllBytes(path));
        }

        [Fact]
        public void FileWriteTools_matches_WritesFile_tools_and_save()
        {
            using var session = new McpSession(new McpOptions());
            McpServerOptions options = McpHost.Options(session);
            var expected = new HashSet<string>(
                options
                    .ToolCollection.Where(t => t.Metadata.OfType<WritesFileAttribute>().Any())
                    .Select(t => t.ProtocolTool.Name),
                StringComparer.Ordinal
            )
            {
                "save",
            };

            Assert.True(expected.SetEquals(McpSession.FileWriteTools));
        }

        [Fact]
        public async Task Dry_run_allows_LAYTRANS_translation_while_refusing_save_and_log_write()
        {
            string folder = TestFolder.Make("fu6-r2-laytrans");
            string path = Drawings.Plate(folder);
            string savedStandards = Path.Combine(folder, "saved-standards.dxf");
            string logPath = Path.ChangeExtension(path, ".log");

            CadDocument setup = CadDocument.Open(path);
            Assert.True(CadLayerEditor.Add(setup, "OLD-WALL").Succeeded);
            Assert.True(CadLayerEditor.Add(setup, "OLD-DOOR").Succeeded);
            Assert.True(CadLayerEditor.Add(setup, "NEW-WALL").Succeeded);
            setup.Save();

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = path });

            McpServerTool probe = McpServerTool.Create(
                () =>
                {
                    LocalBackend backend = Assert.IsType<LocalBackend>(harness.Session.Backend);
                    CadDocument doc = backend.Document;

                    CadLayerTranslatorRequest captured = null;
                    var session = new CadCommandSession(doc);
                    session.UiRequested += (_, e) =>
                    {
                        if (e.Name == "LAYTRANS")
                        {
                            captured = (CadLayerTranslatorRequest)e.Payload;
                            captured.Settings.WriteTransactionLog = false;
                            captured.Map(new[] { "OLD-WALL" }, "NEW-WALL");
                            captured.Action = CadDialogAction.Ok;
                            e.Handled = true;
                        }
                    };
                    session.Start("LAYTRANS");

                    // Pure layer translation succeeds during a dry run without writing a log file.
                    Assert.NotNull(captured);
                    Assert.False(doc.Database.LayerTable.Has("OLD-WALL"));
                    Assert.True(doc.Database.LayerTable.Has("NEW-WALL"));
                    Assert.Null(captured.LogFile);
                    Assert.False(File.Exists(logPath));

                    // Save... from the Layer Translator must be refused during a dry run.
                    Assert.False(captured.Save(savedStandards));
                    Assert.Contains("dry run", captured.Message, StringComparison.OrdinalIgnoreCase);
                    Assert.False(File.Exists(savedStandards));

                    // Translating with WriteTransactionLog enabled must refuse writing the .log file.
                    var session2 = new CadCommandSession(doc);
                    CadLayerTranslatorRequest captured2 = null;
                    session2.UiRequested += (_, e) =>
                    {
                        if (e.Name == "LAYTRANS")
                        {
                            captured2 = (CadLayerTranslatorRequest)e.Payload;
                            captured2.Settings.WriteTransactionLog = true;
                            captured2.Map(new[] { "OLD-DOOR" }, "NEW-WALL");
                            captured2.Action = CadDialogAction.Ok;
                            e.Handled = true;
                        }
                    };
                    session2.Start("LAYTRANS");
                    Assert.NotNull(captured2);
                    Assert.Null(captured2.LogFile);
                    Assert.Contains("dry run", captured2.Message, StringComparison.OrdinalIgnoreCase);
                    Assert.False(File.Exists(logPath));

                    return new { ok = true };
                },
                new McpServerToolCreateOptions { Name = "probe_laytrans_dry_run" }
            );

            CallToolResult raw = await McpAudit10FixTests.RunCustomPlanAsync(
                harness.Session,
                new[] { probe },
                "[{\"id\":\"p\",\"tool\":\"probe_laytrans_dry_run\",\"arguments\":{}}]",
                dryRun: true
            );
            JsonNode res = ParseResult(raw);
            Assert.True((bool)res["ok"], res.ToJsonString());
            Assert.False(File.Exists(savedStandards));
            Assert.False(File.Exists(logPath));

            // Dry run rolled back the layer translation too.
            LocalBackend after = Assert.IsType<LocalBackend>(harness.Session.Backend);
            Assert.True(after.Document.Database.LayerTable.Has("OLD-WALL"));
            Assert.True(after.Document.Database.LayerTable.Has("OLD-DOOR"));
        }

        private static string LispQuote(string path) => "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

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
