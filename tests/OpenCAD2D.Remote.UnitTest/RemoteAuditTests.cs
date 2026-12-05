using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Regression tests for <see cref="CadRemoteServer"/> lifecycle, memory retention, commit validation, parameter bounds,
    /// output folder cleanup, handle ordering and thread affinity (audit6 rows 2, 3, 15, 16, 17, 18, 19, 20, 45, 46).
    /// </summary>
    public class RemoteAuditTests
    {
        private static CadDocument OneLine(string name = "audit.dxf")
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return CadDocument.From(db, name);
        }

        private static void CollectGarbage()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                GC.WaitForPendingFinalizers();
            }
        }

        // ---- Row 2: closed drawing & ended run memory leaks ----------------------------------------------------------

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference weak, int id) OpenAndClose(TestHost host, CadApplication app)
        {
            CadDocument doc = OneLine("leak.dxf");
            host.Add(doc);
            CadRemoteDocument remote = app.Documents.Single(d => d.Name == "leak.dxf");
            int id = remote.Id;
            remote.Close(discard: true);
            return (new WeakReference(doc), id);
        }

        [Fact]
        public void AClosedDocument_CanBeGarbageCollected_WhileStillReportingNoLongerOpenById()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                harness.Serve(host);
                CadApplication app = harness.Connect();

                var (weak, id) = OpenAndClose(host, app);
                CollectGarbage();

                Assert.False(weak.IsAlive);

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject().Set("op", RemoteOps.Get).Set("doc", (long)id).Set("handles", new JsonArray())
                    )
                );
                Assert.Contains("leak.dxf", refused.Message);
                Assert.Contains("no longer open", refused.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference weakDoc, int runId) RunToolAndCloseDocument(
            TestHost host,
            CadRemoteServer tools,
            CadApplication app
        )
        {
            CadDocument doc = OneLine("run-leak.dxf");
            host.Add(doc);
            CadCommandSession session = host.SessionOf(doc);
            CadRemoteToolRun started = null;
            string token = tools.IssueToken();
            CadCommand command = tools.CreateRunCommand("RUNLEAK", false, token, r => started = r);

            host.OnAppThread(() => session.Begin(command));
            Assert.NotNull(started);
            int runId = started.Id;

            using (var conn = new RemoteConnection(tools.PipeName, Process.GetCurrentProcess().Id, token))
            {
                conn.Request(new JsonObject().Set("op", RemoteOps.Hello));
                conn.Request(new JsonObject().Set("op", RemoteOps.End).Set("run", (long)runId));
            }

            host.OnAppThread(() => host.Close(doc));
            tools.RevokeToken(token);
            return (new WeakReference(doc), runId);
        }

        [Fact]
        public void AnEndedToolRun_DoesNotKeepAClosedDocumentAlive()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadRemoteServer tools = harness.ServeTools(host);
                string token = tools.IssueToken();
                CadApplication app = harness.ConnectTool(tools, token);

                var (weakDoc, runId) = RunToolAndCloseDocument(host, tools, app);
                CollectGarbage();

                Assert.False(weakDoc.IsAlive);

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject().Set("op", RemoteOps.Write).Set("run", (long)runId).Set("text", "x")
                    )
                );
                Assert.Contains("belongs to another tool", refused.Message);
            }
        }

        // ---- Row 3: duplicate delete / delete + modify in Commit -----------------------------------------------------

        [Fact]
        public void ACommitThatDeletesTheSameObjectTwice_OrDeletesAndModifiesIt_IsRefusedCleanly_AndChangesNothing()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument doc = OneLine();
                host.Add(doc);
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();
                string handle = doc.ModelSpace.Block.Single().Handle;

                // Two deletes on the same handle
                var doubleDelete = new JsonObject()
                    .Set("op", RemoteOps.Commit)
                    .Set("doc", (long)remote.Id)
                    .Set(
                        "operations",
                        new JsonArray(
                            new object[]
                            {
                                new JsonObject().Set("op", "delete").Set("handle", handle),
                                new JsonObject().Set("op", "delete").Set("handle", handle),
                            }
                        )
                    );

                CadRemoteException refused1 = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(doubleDelete)
                );
                Assert.DoesNotContain("could not do the request", refused1.Message);
                Assert.Contains("erased", refused1.Message);
                Assert.NotNull(doc.FindEntity(handle));

                // Delete followed by modify on the same handle
                var frag = new DxfDatabase("AC1027");
                var replacement = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0));
                frag.ModelSpace.AppendEntity(replacement);
                var deleteThenModify = new JsonObject()
                    .Set("op", RemoteOps.Commit)
                    .Set("doc", (long)remote.Id)
                    .Set("fragment", frag.ToText())
                    .Set(
                        "operations",
                        new JsonArray(
                            new object[]
                            {
                                new JsonObject().Set("op", "delete").Set("handle", handle),
                                new JsonObject()
                                    .Set("op", "modify")
                                    .Set("handle", handle)
                                    .Set("ref", replacement.Handle),
                            }
                        )
                    );

                CadRemoteException refused2 = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(deleteThenModify)
                );
                Assert.DoesNotContain("could not do the request", refused2.Message);
                Assert.Contains("erased", refused2.Message);
                Assert.NotNull(doc.FindEntity(handle));
            }
        }

        // ---- Row 16: Tools Hello must not access _host.Title off the dispatcher thread -------------------------------

        private sealed class ThreadCheckedHost : ICadRemoteHost
        {
            private readonly TestHost _inner = new TestHost();
            private readonly int _ownerThreadId;

            public ThreadCheckedHost(int ownerThreadId)
            {
                _ownerThreadId = ownerThreadId;
            }

            public TestHost Inner => _inner;

            public string Title
            {
                get
                {
                    if (Thread.CurrentThread.ManagedThreadId != _ownerThreadId)
                    {
                        throw new InvalidOperationException("Title read off owner thread.");
                    }

                    return _inner.Title;
                }
            }

            public IReadOnlyList<CadDocument> Documents => _inner.Documents;
            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => _inner.Close(document);
        }

        [Fact]
        public void ToolsHello_DoesNotReadHostTitleOnThePipeThread_AndReflectsTitleUpdates()
        {
            using (var harness = new Harness())
            {
                var host = new ThreadCheckedHost(Thread.CurrentThread.ManagedThreadId);
                host.Inner.Title = "Initial - OpenCAD2D";
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Inner.Gate),
                    Guid.NewGuid().ToString("N").Substring(0, 8),
                    true
                );
                server.Start();

                try
                {
                    string token = server.IssueToken();

                    using (var conn = new RemoteConnection(server.PipeName, Process.GetCurrentProcess().Id, token))
                    {
                        JsonObject first = conn.Request(new JsonObject().Set("op", RemoteOps.Hello));
                        Assert.Equal("Initial - OpenCAD2D", first.GetString("title"));
                    }

                    host.Inner.Title = "Updated - OpenCAD2D";
                    server.NoteTitleChanged();

                    using (var conn = new RemoteConnection(server.PipeName, Process.GetCurrentProcess().Id, token))
                    {
                        JsonObject second = conn.Request(new JsonObject().Set("op", RemoteOps.Hello));
                        Assert.Equal("Updated - OpenCAD2D", second.GetString("title"));
                    }
                }
                finally
                {
                    server.Dispose();
                }
            }
        }

        // ---- Row 17: _runCommands leak on RevokeToken ----------------------------------------------------------------

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference CreateAndRevokeRunCommand(CadRemoteServer tools)
        {
            string token = tools.IssueToken();
            object sentinel = new object();
            CadCommand command = tools.CreateRunCommand("EPHEMERAL", false, token, _ => GC.KeepAlive(sentinel));
            Assert.True(command.IsProgramRun);
            tools.RevokeToken(token);
            return new WeakReference(sentinel);
        }

        [Fact]
        public void RevokingAToolToken_DoesNotRetainRunCommandsOrTheirCallbacks()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadRemoteServer tools = harness.ServeTools(host);

                WeakReference weakSentinel = CreateAndRevokeRunCommand(tools);
                CollectGarbage();

                Assert.False(weakSentinel.IsAlive);
            }
        }

        // ---- Row 18: timeout overflow, 64->32 id truncation, negative skip wrap --------------------------------------

        [Fact]
        public void HugeCommandTimeout_DoesNotThrowOverflow()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(OneLine());
                harness.Serve(host);
                CadApplication app = harness.Connect();
                int docId = app.Documents.Single().Id;

                JsonObject answer = app.Connection.Request(
                    new JsonObject()
                        .Set("op", RemoteOps.Command)
                        .Set("doc", (long)docId)
                        .Set("text", string.Empty)
                        .Set("timeout", 1_000_000_000_000_000L)
                );

                Assert.True(answer.GetBool("completed"));
            }
        }

        [Fact]
        public void SixtyFourBitDocumentAndRunIds_DoNotTruncateAndMatchLowIds()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument doc = OneLine();
                host.Add(doc);
                CadRemoteServer tools = harness.ServeTools(host);
                string token = tools.IssueToken();
                CadApplication app = harness.ConnectTool(tools, token);
                int docId = app.Documents.Single().Id;
                long wrappedDocId = (1L << 32) + docId;

                CadRemoteException badDoc = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.Get)
                            .Set("doc", wrappedDocId)
                            .Set("handles", new JsonArray())
                    )
                );
                Assert.Contains(wrappedDocId.ToString(), badDoc.Message);

                CadCommandSession session = host.SessionOf(doc);
                CadRemoteToolRun run = null;
                CadCommand command = tools.CreateRunCommand("WRAPRUN", false, token, r => run = r);
                host.OnAppThread(() => session.Begin(command));

                try
                {
                    long wrappedRunId = (1L << 32) + run.Id;
                    CadRemoteException badRun = Assert.Throws<CadRemoteException>(() =>
                        app.Connection.Request(
                            new JsonObject().Set("op", RemoteOps.Write).Set("run", wrappedRunId).Set("text", "hi")
                        )
                    );
                    Assert.Contains(wrappedRunId.ToString(), badRun.Message);
                }
                finally
                {
                    host.OnAppThread(() => run.Cancel());
                }
            }
        }

        [Fact]
        public void FindWithHugeNegativeSkip_IsRefusedInsteadOfWrappingPositive()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var db = new DxfDatabase("AC1027");

                for (int i = 0; i < 10; i++)
                {
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                }

                host.Add(CadDocument.From(db, "find.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                int docId = app.Documents.Single().Id;

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject().Set("op", RemoteOps.Find).Set("doc", (long)docId).Set("skip", -4294967291L)
                    )
                );
                Assert.DoesNotContain("could not do the request", refused.Message);
            }
        }

        // ---- Row 20: invalid path refusal & no leftover directory on output failure ----------------------------------

        private sealed class FailingOutputHost : ICadRemoteHost, ICadRemoteOutput
        {
            private readonly TestHost _inner = new TestHost();

            public TestHost Inner => _inner;
            public string Title => _inner.Title;
            public IReadOnlyList<CadDocument> Documents => _inner.Documents;
            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => _inner.Close(document);

            public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
                throw new InvalidOperationException("Nothing to render.");

            public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) =>
                throw new InvalidOperationException("Nothing to write.");

            public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request) =>
                throw new InvalidOperationException("There is nothing to plot.");

            public IReadOnlyList<CadPlotPage> PublishPdf(
                CadDocument document,
                string path,
                IReadOnlyList<CadRemotePlotRequest> sheets
            ) => throw new InvalidOperationException("There is nothing to plot.");
        }

        [Fact]
        public void InvalidOutputPath_IsRefusedCleanly_AndFailedPlotOrCopyLeavesNoEmptyFolder()
        {
            using (var harness = new Harness())
            {
                var host = new FailingOutputHost();
                host.Inner.Add(OneLine());
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Inner.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                try
                {
                    CadApplication app = harness.Connect();
                    int docId = app.Documents.Single().Id;

                    // Invalid path characters -> clean Refusal, not server failure
                    CadRemoteException badPath = Assert.Throws<CadRemoteException>(() =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.SaveCopy)
                                .Set("doc", (long)docId)
                                .Set("format", "dxf")
                                .Set("path", @"C:\bad|name.dxf")
                        )
                    );
                    Assert.DoesNotContain("could not do the request", badPath.Message);

                    // Failing PlotPdf must not leave behind a newly created empty directory
                    string plotDir = Path.Combine(harness.Folder, "new-plot-dir", "nested");
                    string plotFile = Path.Combine(plotDir, "out.pdf");
                    CadRemoteException plotRefused = Assert.Throws<CadRemoteException>(() =>
                        app.Connection.Request(
                            new JsonObject().Set("op", RemoteOps.PlotPdf).Set("doc", (long)docId).Set("path", plotFile)
                        )
                    );
                    Assert.Contains("nothing to plot", plotRefused.Message);
                    Assert.False(Directory.Exists(Path.Combine(harness.Folder, "new-plot-dir")));

                    // Failing ExportSvg must not leave behind a newly created empty directory
                    string svgDir = Path.Combine(harness.Folder, "new-svg-dir");
                    CadRemoteException svgRefused = Assert.Throws<CadRemoteException>(() =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.ExportSvg)
                                .Set("doc", (long)docId)
                                .Set("path", Path.Combine(svgDir, "out.svg"))
                        )
                    );
                    Assert.Contains("Nothing to write", svgRefused.Message);
                    Assert.False(Directory.Exists(svgDir));

                    // Failing SaveCopy (bad version) must not leave behind a newly created empty directory
                    string copyDir = Path.Combine(harness.Folder, "new-copy-dir");
                    CadRemoteException copyRefused = Assert.Throws<CadRemoteException>(() =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.SaveCopy)
                                .Set("doc", (long)docId)
                                .Set("format", "dxf")
                                .Set("version", "AC9999")
                                .Set("path", Path.Combine(copyDir, "out.dxf"))
                        )
                    );
                    Assert.DoesNotContain("could not do the request", copyRefused.Message);
                    Assert.False(Directory.Exists(copyDir));
                }
                finally
                {
                    server.Dispose();
                }
            }
        }

        // ---- Row 46: SelectGeometry bad points, HandleNumber unsigned hex sort, Bounded UTF-8 bytes ------------------

        [Fact]
        public void SelectGeometryWithNonObjectPoints_IsRefusedCleanly()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(OneLine());
                harness.Serve(host);
                CadApplication app = harness.Connect();
                int docId = app.Documents.Single().Id;

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.SelectGeometry)
                            .Set("doc", (long)docId)
                            .Set("how", "window")
                            .Set("points", new JsonArray(new object[] { 0L, 0L }))
                    )
                );
                Assert.DoesNotContain("could not do the request", refused.Message);
            }
        }

        [Fact]
        public void HandleNumber_OrdersHighHexHandlesAfterLowHandles()
        {
            var db = new DxfDatabase("AC1027");
            var low = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            var high = new DxfLine(new GeoPoint3(0, 1, 0), new GeoPoint3(1, 1, 0));
            db.ModelSpace.AppendEntity(low);
            db.ModelSpace.AppendEntity(high);
            string dxf = Regex.Replace(
                db.ToText(),
                @"(\r?\n[ \t]*5\r?\n)" + Regex.Escape(high.Handle) + @"(?=\r?\n)",
                "${1}8000000000000000"
            );
            CadDocument doc = CadDocument.From(DxfDatabase.Parse(dxf), "handles.dxf");
            Assert.NotNull(doc.FindEntity("8000000000000000"));
            Assert.NotNull(doc.FindEntity(low.Handle));

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(doc);
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();

                doc.Selection.Set(new[] { "8000000000000000", low.Handle });
                JsonObject selected = app.Connection.Request(
                    new JsonObject().Set("op", RemoteOps.Selected).Set("doc", (long)remote.Id)
                );
                string[] handles = selected.GetArray("handles").Cast<string>().ToArray();

                Assert.Equal(new[] { low.Handle, "8000000000000000" }, handles);
            }
        }

        // ---- Row 15 & Row 45: Stop during Send + IsRunning reflects listener liveness --------------------------------

        [Fact]
        public void Stop_WhileSendingLargeReplyToStalledClient_CancelsCleanlyAndClearsIsRunning()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var db = new DxfDatabase("AC1027");

                for (int i = 0; i < 600; i++)
                {
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                }

                host.Add(CadDocument.From(db, "big.dxf"));
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Gate),
                    harness.Folder,
                    "stall" + Guid.NewGuid().ToString("N").Substring(0, 6)
                );
                Assert.False(server.IsRunning);
                server.Start();
                Assert.True(server.IsRunning);

                using (
                    var client = new System.IO.Pipes.NamedPipeClientStream(
                        ".",
                        server.PipeName,
                        System.IO.Pipes.PipeDirection.InOut
                    )
                )
                {
                    client.Connect(2000);
                    // Ask for documents first to get id 1, then request a large database export without reading the reply.
                    RemoteFrames.Write(client, new JsonObject().Set("id", 1L).Set("op", RemoteOps.Documents));
                    JsonObject docs = RemoteFrames.Read(client);
                    long docId = ((JsonObject)docs.GetArray("documents")[0]).GetLong("id");

                    RemoteFrames.Write(
                        client,
                        new JsonObject().Set("id", 2L).Set("op", RemoteOps.Database).Set("doc", docId)
                    );
                    Thread.Sleep(50);

                    server.Stop();
                    Assert.False(server.IsRunning);

                    // Pipe name must be free immediately after Stop returns.
                    CadRemotePipe.Create(server.PipeName, true).Dispose();
                }
            }
        }

        [Fact]
        public void Bounded_MeasuresUtf8BytesNotUtf16Characters()
        {
            // 22 million 3-byte UTF-8 characters = 22M chars (< 64M) but 66 MiB UTF-8 (> 64 MiB).
            string threeByte = new string('\u4E2D', 22 * 1024 * 1024);
            var answer = new JsonObject().Set("fragment", threeByte);
            MethodInfo bounded = typeof(CadRemoteServer).GetMethod(
                "Bounded",
                BindingFlags.NonPublic | BindingFlags.Static
            );
            Assert.NotNull(bounded);

            TargetInvocationException ex = Assert.Throws<TargetInvocationException>(() =>
                bounded.Invoke(null, new object[] { answer })
            );
            Assert.Contains("too large", ex.InnerException.Message);
        }

        // ---- Row 19 verification: already fixed on fix3/int15 --------------------------------------------------------

        private sealed class NullSessionHost : ICadRemoteHost
        {
            private readonly TestHost _inner = new TestHost();

            public TestHost Inner => _inner;
            public string Title => _inner.Title;
            public IReadOnlyList<CadDocument> Documents => _inner.Documents;
            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => null;

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => _inner.Close(document);
        }

        [Fact]
        public void Row19AlreadyFixed_MakeRefusesInOpenGroup_AndUndoHandlesNullSession()
        {
            using (var harness = new Harness())
            {
                var host = new NullSessionHost();
                CadDocument doc = OneLine();
                host.Inner.Add(doc);
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Inner.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                try
                {
                    CadApplication app = harness.Connect();
                    int docId = app.Documents.Single().Id;

                    // Undo with null SessionOf does not throw NullReferenceException
                    JsonObject undoResult = app.Connection.Request(
                        new JsonObject().Set("op", RemoteOps.Undo).Set("doc", (long)docId)
                    );
                    Assert.False(undoResult.GetBool("done"));

                    // Make inside an open edit group is refused cleanly
                    doc.BeginGroup("OPEN");

                    try
                    {
                        CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                            app.Connection.Request(
                                new JsonObject().Set("op", RemoteOps.Make).Set("doc", (long)docId).Set("what", "line")
                            )
                        );
                        Assert.Contains("edit group", refused.Message);
                    }
                    finally
                    {
                        doc.CancelGroup();
                    }
                }
                finally
                {
                    server.Dispose();
                }
            }
        }

        // ---- Round 2 Finding 1: extended-length paths (\\?\D:\...) accepted by saveCopy, plotPdf, exportSvg ---------

        private sealed class WritingOutputHost : ICadRemoteHost, ICadRemoteOutput
        {
            private readonly TestHost _inner = new TestHost();

            public TestHost Inner => _inner;
            public string Title => _inner.Title;
            public IReadOnlyList<CadDocument> Documents => _inner.Documents;
            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => _inner.Close(document);

            public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
                throw new NotSupportedException();

            public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) =>
                File.WriteAllText(path, "<svg/>");

            public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request)
            {
                File.WriteAllText(path, "%PDF");
                return CadPlotPage.Compute(document, document.ModelSpace, new CadPlotSettings(), DisplayBox.Empty);
            }

            public IReadOnlyList<CadPlotPage> PublishPdf(
                CadDocument document,
                string path,
                IReadOnlyList<CadRemotePlotRequest> sheets
            ) => throw new NotSupportedException();
        }

        [Fact]
        public void SaveCopy_AcceptsExtendedLengthPath()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(OneLine());
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                string extended = @"\\?\" + Path.Combine(harness.Folder, "ext-copy", "out.dxf");

                CadRemoteSavedCopy saved = remote.SaveCopy(extended, "dxf", "AC1027", false);

                Assert.Equal(extended, saved.Path);
                Assert.True(File.Exists(extended));
                Assert.True(saved.Bytes > 0);
            }
        }

        [Fact]
        public void PlotPdf_AcceptsExtendedLengthPath()
        {
            using (var harness = new Harness())
            {
                var host = new WritingOutputHost();
                host.Inner.Add(OneLine());
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Inner.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                try
                {
                    CadRemoteDocument remote = harness.Connect().Documents.Single();
                    string extended = @"\\?\" + Path.Combine(harness.Folder, "ext-plot", "out.pdf");

                    CadRemotePlotResult result = remote.PlotPdf(extended, false, new CadRemotePlotRequest());

                    Assert.Equal(extended, result.Path);
                    Assert.True(File.Exists(extended));
                    Assert.True(result.Bytes > 0);
                }
                finally
                {
                    server.Dispose();
                }
            }
        }

        [Fact]
        public void ExportSvg_AcceptsExtendedLengthPath()
        {
            using (var harness = new Harness())
            {
                var host = new WritingOutputHost();
                host.Inner.Add(OneLine());
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Inner.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                try
                {
                    CadRemoteDocument remote = harness.Connect().Documents.Single();
                    string extended = @"\\?\" + Path.Combine(harness.Folder, "ext-svg", "out.svg");

                    var result = remote.ExportSvg(extended, false, new CadRemoteRenderRequest());

                    Assert.Equal(extended, result.Path);
                    Assert.True(File.Exists(extended));
                    Assert.True(result.Bytes > 0);
                }
                finally
                {
                    server.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Isolated stop-race test for row 15: swaps <see cref="GeometryHelperLog.Writer"/> so it runs in the serial collection.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteAuditStopTests
    {
        private sealed class BlockingDispatcher : ICadRemoteDispatcher
        {
            private readonly ManualResetEventSlim _entered = new ManualResetEventSlim(false);
            private readonly ManualResetEventSlim _release = new ManualResetEventSlim(false);

            public Thread ServeThread { get; private set; }

            public void Invoke(Action action)
            {
                ServeThread = Thread.CurrentThread;
                _entered.Set();
                _release.Wait(5000);
                action();
            }

            public bool WaitEntered(int timeoutMs) => _entered.Wait(timeoutMs);

            public void Release() => _release.Set();
        }

        [Fact]
        public void SendAfterStop_DoesNotWriteToTheDisposedPipe()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var db = new DxfDatabase("AC1027");
                host.Add(CadDocument.From(db, "stop-send.dxf"));
                var dispatcher = new BlockingDispatcher();
                var server = new CadRemoteServer(
                    host,
                    dispatcher,
                    harness.Folder,
                    "stopsend" + Guid.NewGuid().ToString("N").Substring(0, 6)
                );
                var lines = new List<string>();
                Action<GeometryHelperLogLevel, string, Exception> before = GeometryHelperLog.Writer;
                bool enabledBefore = GeometryHelperLog.Enable;

                try
                {
                    GeometryHelperLog.Enable = true;
                    GeometryHelperLog.Writer = (level, text, exception) =>
                    {
                        if (text.Contains("CadRemoteServer:"))
                        {
                            lock (lines)
                            {
                                lines.Add(level + " " + text);
                            }
                        }
                    };

                    server.Start();

                    using (
                        var client = new System.IO.Pipes.NamedPipeClientStream(
                            ".",
                            server.PipeName,
                            System.IO.Pipes.PipeDirection.InOut
                        )
                    )
                    {
                        client.Connect(2000);
                        RemoteFrames.Write(client, new JsonObject().Set("id", 1L).Set("op", RemoteOps.Documents));
                        Assert.True(dispatcher.WaitEntered(2000));
                        Assert.NotNull(dispatcher.ServeThread);

                        // Stop runs while Serve is inside Answer() (InPipeCall == false): it sets _stopping and disposes the pipe.
                        server.Stop();

                        // Let Answer() finish and reach Send(): with the row 15 fix, Send checks _stopping under _gate and
                        // returns without touching the disposed pipe (so no ObjectDisposedException / "connection ended" log).
                        // Join the Serve thread so the assertions run only after Send() and Serve's catch/finally have completed.
                        dispatcher.Release();
                        Assert.True(
                            dispatcher.ServeThread.Join(5000),
                            "The server's client thread did not finish after Stop."
                        );
                    }
                }
                finally
                {
                    dispatcher.Release();
                    server.Dispose();
                    GeometryHelperLog.Writer = before;
                    GeometryHelperLog.Enable = enabledBefore;
                }

                Assert.Equal(1L, server.OpCount(RemoteOps.Documents));
                lock (lines)
                {
                    Assert.DoesNotContain(lines, l => l.Contains("connection ended"));
                    Assert.DoesNotContain(lines, l => l.Contains("connection failed"));
                }
            }
        }
    }
}
