using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Regression tests for the audit11 findings in <c>OpenCAD2D.Remote</c> (rows 17-20, 51-57, 65-67).
    /// </summary>
    public class RemoteAudit11Tests
    {
        private static string UniquePipe(string prefix) => prefix + "." + Guid.NewGuid().ToString("N").Substring(0, 12);

        private static Task StartScriptedPipe(
            string pipeName,
            Func<NamedPipeServerStream, Task> serve,
            ManualResetEventSlim ready
        ) =>
            Task.Run(async () =>
            {
                using (
                    var server = new NamedPipeServerStream(
                        pipeName,
                        PipeDirection.InOut,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous
                    )
                )
                {
                    ready.Set();
                    await server.WaitForConnectionAsync().ConfigureAwait(false);
                    await serve(server).ConfigureAwait(false);
                }
            });

        private static void AnswerHello(NamedPipeServerStream server, long id)
        {
            RemoteFrames.Write(
                server,
                new JsonObject()
                    .Set("id", id)
                    .Set("ok", true)
                    .Set("protocol", (long)RemoteOps.Version)
                    .Set("features", new JsonArray())
            );
        }

        private static CadApplication ConnectScripted(
            string pipeName,
            Func<JsonObject, JsonObject> onRequest,
            out Task serverTask
        )
        {
            var ready = new ManualResetEventSlim(false);
            serverTask = StartScriptedPipe(
                pipeName,
                server =>
                {
                    while (true)
                    {
                        JsonObject request = RemoteFrames.Read(server);

                        if (request == null)
                        {
                            break;
                        }

                        long id = request.GetLong("id");
                        string op = request.GetString("op");

                        if (op == RemoteOps.Hello)
                        {
                            AnswerHello(server, id);
                            continue;
                        }

                        JsonObject reply = onRequest(request);
                        reply.Set("id", id);
                        RemoteFrames.Write(server, reply);
                    }

                    return Task.CompletedTask;
                },
                ready
            );
            ready.Wait(5000);
            return new CadApplication(pipeName, "test-token");
        }

        // Row 17: RemoteNumbers.TryRead and RemoteJson.ReadNumber must reject NaN / Infinity / overflow.
        [Fact]
        public void Row17_RemoteNumbersTryRead_RejectsNonFiniteTexts()
        {
            Assert.False(RemoteNumbers.TryRead("NaN", out _));
            Assert.False(RemoteNumbers.TryRead("Infinity", out _));
            Assert.False(RemoteNumbers.TryRead("-Infinity", out _));
            Assert.False(RemoteNumbers.TryRead("1e999", out _));
            Assert.False(RemoteNumbers.TryRead("-1e999", out _));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"x\":1e999}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"x\":-1e999}"));
        }

        // Row 18: CadApplication drops closed documents from its cache and handles concurrent reads safely.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference OpenAndCloseDrawing(CadApplication app)
        {
            CadRemoteDocument extra = app.New();
            var reference = new WeakReference(extra);
            extra.Close(discard: true);
            return reference;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference OpenAndHostCloseDrawing(CadApplication app, TestHost host)
        {
            CadRemoteDocument extra = app.New();
            var reference = new WeakReference(extra);
            host.OnAppThread(() => host.Close(host.ActiveDocument));
            return reference;
        }

        [Fact]
        public void Row18_ClosedDrawings_AreDroppedFromApplicationCache()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "Base.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();

                WeakReference closedByClient = OpenAndCloseDrawing(app);
                WeakReference closedByHost = OpenAndHostCloseDrawing(app, host);
                _ = app.Documents.ToList();

                for (int i = 0; i < 5 && (closedByClient.IsAlive || closedByHost.IsAlive); i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                Assert.False(closedByClient.IsAlive);
                Assert.False(closedByHost.IsAlive);
            }
        }

        [Fact]
        public async Task Row18_ConcurrentDocumentReadsAndOpens_KeepOneInstancePerDrawing()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "Base.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument first = app.Documents.Single();

                var errors = new List<Exception>();
                var gate = new object();

                Task reader = Task.Run(() =>
                {
                    try
                    {
                        for (int i = 0; i < 40; i++)
                        {
                            List<CadRemoteDocument> list = app.Documents.ToList();
                            CadRemoteDocument seen = list.FirstOrDefault(d => d.Id == first.Id);
                            Assert.Same(first, seen);
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (gate)
                        {
                            errors.Add(ex);
                        }
                    }
                });

                Task opener = Task.Run(() =>
                {
                    try
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            CadRemoteDocument extra = app.New();
                            extra.Close(discard: true);
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (gate)
                        {
                            errors.Add(ex);
                        }
                    }
                });

                await Task.WhenAll(reader, opener);
                Assert.Empty(errors);
            }
        }

        // Row 19: ReadTimeout set after connecting with ReadTimeout == 0, timedOut visibility, negative ConnectTimeout.
        [Fact]
        public async Task Row19_ReadTimeoutSetAfterConnecting_StillCancelsBlockedRequest()
        {
            string pipeName = UniquePipe("OpenCAD2D.r19");
            var ready = new ManualResetEventSlim(false);
            var unblock = new ManualResetEventSlim(false);
            Task serverTask = StartScriptedPipe(
                pipeName,
                server =>
                {
                    JsonObject hello0 = RemoteFrames.Read(server);
                    AnswerHello(server, hello0.GetLong("id"));
                    JsonObject ping = RemoteFrames.Read(server);
                    RemoteFrames.Write(server, new JsonObject().Set("id", ping.GetLong("id")).Set("ok", true));
                    _ = RemoteFrames.Read(server);
                    unblock.Wait(10000);
                    return Task.CompletedTask;
                },
                ready
            );

            try
            {
                ready.Wait(5000);

                using (var connection = new RemoteConnection(pipeName, 1, null) { ReadTimeout = 0 })
                {
                    connection.Request(new JsonObject().Set("op", RemoteOps.Hello));
                    connection.ReadTimeout = 150;

                    Task<Exception> hung = Task.Run(() =>
                        Record.Exception(() => connection.Request(new JsonObject().Set("op", RemoteOps.Hello)))
                    );

                    Task winner = await Task.WhenAny(hung, Task.Delay(2000));
                    Assert.True(
                        winner == hung,
                        "Request blocked past ReadTimeout when pipe was first opened with ReadTimeout == 0."
                    );
                    Exception result = await hung;
                    var remoteError = Assert.IsType<CadRemoteException>(result);
                    Assert.Contains("150 ms", remoteError.Message, StringComparison.Ordinal);
                }
            }
            finally
            {
                unblock.Set();
                await Task.WhenAny(serverTask, Task.Delay(3000));
            }
        }

        [Fact]
        public async Task Row19_SmallReadTimeout_ThrowsCadRemoteExceptionNotObjectDisposed()
        {
            for (int i = 0; i < 8; i++)
            {
                string pipeName = UniquePipe("OpenCAD2D.r19race");
                var ready = new ManualResetEventSlim(false);
                var unblock = new ManualResetEventSlim(false);
                Task serverTask = StartScriptedPipe(
                    pipeName,
                    server =>
                    {
                        JsonObject hello0 = RemoteFrames.Read(server);
                        AnswerHello(server, hello0.GetLong("id"));
                        _ = RemoteFrames.Read(server);
                        unblock.Wait(5000);
                        return Task.CompletedTask;
                    },
                    ready
                );

                try
                {
                    ready.Wait(5000);

                    using (var connection = new RemoteConnection(pipeName, 1, null) { ReadTimeout = 15 })
                    {
                        CadRemoteException ex = Assert.Throws<CadRemoteException>(() =>
                            connection.Request(new JsonObject().Set("op", RemoteOps.Hello))
                        );
                        Assert.Contains("15 ms", ex.Message, StringComparison.Ordinal);
                    }
                }
                finally
                {
                    unblock.Set();
                    await Task.WhenAny(serverTask, Task.Delay(2000));
                }
            }
        }

        [Fact]
        public void Row19_NegativeConnectTimeout_ThrowsArgumentOutOfRangeException()
        {
            using (
                var connection = new RemoteConnection(UniquePipe("OpenCAD2D.r19neg"), 1, null) { ConnectTimeout = -2 }
            )
            {
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    connection.Request(new JsonObject().Set("op", RemoteOps.Hello))
                );
            }
        }

        // Row 20: Measure(DxfBlockReference) and Bring(block with app styles / linetypes / dimensions).
        [Fact]
        public void Row20_Measure_BlockReferenceReadFromAppAndCreatedInCode_Succeeds()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "BOLT" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 20, 0)));
            var placed = new DxfBlockReference(new GeoPoint3(10, 5, 0), block);
            db.ModelSpace.AppendEntity(placed);
            CadDocument document = CadDocument.From(db, "block-measure.dxf");
            CadMeasurement expected = CadMeasure.Of(document, placed);

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                DxfEntity read = remote.GetObject(placed.Handle);
                CadRemoteMeasurement measuredRead = remote.Measure(read);

                Assert.Equal(
                    new[] { expected.Box.MinX, expected.Box.MinY, expected.Box.MaxX, expected.Box.MaxY },
                    measuredRead.Box
                );

                var localDb = new DxfDatabase("AC1027");
                var localBlock = new DxfBlockTableRecord { Name = "LOCAL_BOX" };
                localDb.BlockTable.Add(localBlock);
                localBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 15, 0)));
                var localInsert = new DxfBlockReference(new GeoPoint3(5, 2, 0), localBlock);

                CadRemoteMeasurement measuredCode = remote.Measure(localInsert);
                Assert.Equal(new[] { 5.0, 2.0, 35.0, 17.0 }, measuredCode.Box);
            }
        }

        [Fact]
        public void Row20_Insert_CallerBlockWithAppTextStyleLinetypeAndDimension_Succeeds()
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE", FileName = "romans.shx" });
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 10.0);
            dashed.SetDashLengthAt(1, -5.0);
            db.LinetypeTable.Add(dashed);
            CadDocument document = CadDocument.From(db, "bring-styles.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                var local = new DxfDatabase("AC1027");
                local.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE" });
                local.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
                var block = new DxfBlockTableRecord { Name = "TAG" };
                local.BlockTable.Add(block);
                var text = new DxfDBText
                {
                    TextString = "B1",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 3.0,
                };
                text.TextStyleName = "NOTE";
                block.AppendEntity(text);
                block.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)) { Linetype = "DASHED" }
                );

                // Verify whether Bring handles NOTE/DASHED when text/line are inside caller's local DxfDatabase
                remote.Insert(new DxfBlockReference(GeoPoint3.Origin, block));
                IReadOnlyList<string> handles = remote.CommitChanges();

                Assert.Single(handles);
                Assert.True(document.Database.BlockTable.Has("TAG"));
                DxfBlockTableRecord inserted = document.Database.BlockTable["TAG"];
                DxfDBText insertedText = inserted.OfType<DxfDBText>().Single();
                DxfLine insertedLine = inserted.OfType<DxfLine>().Single();
                Assert.Equal("NOTE", insertedText.TextStyleName);
                Assert.Equal("DASHED", insertedLine.Linetype);
            }
        }

        // Row 51: Measure must not populate a stale _appHas cache used by later Measure or Insert calls.
        [Fact]
        public void Row51_Measure_DoesNotLeaveStaleStyleCacheForLaterMeasureOrInsert()
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "FIRST", FileName = "romans.shx" });
            CadDocument document = CadDocument.From(db, "stale-cache.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                var first = new DxfDBText
                {
                    TextString = "One",
                    Position = GeoPoint3.Origin,
                    Height = 3.0,
                };
                first.TextStyleName = "FIRST";
                _ = remote.Measure(first);

                host.OnAppThread(() =>
                    document.Database.TextStyleTable.Add(
                        new DxfTextStyleTableRecord { Name = "TITLE", FileName = "romans.shx" }
                    )
                );

                var second = new DxfDBText
                {
                    TextString = "Two",
                    Position = GeoPoint3.Origin,
                    Height = 3.0,
                };
                second.TextStyleName = "TITLE";

                CadRemoteMeasurement measured = remote.Measure(second);
                Assert.Equal(4, measured.Box.Length);

                remote.Insert(second);
                Assert.Single(remote.CommitChanges());
            }
        }

        // Row 52: CadRemoteRun.RunCommand must reject non-finite double answers with ArgumentException.
        [Fact]
        public void Row52_RunCommand_RejectsNonFiniteDouble()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(CadDocument.From(new DxfDatabase("AC1027"), "run-nan.dxf"));
                CadCommandSession session = host.SessionOf(document);
                CadRemoteServer tools = harness.ServeTools(host);
                string token = tools.IssueToken();
                CadRemoteToolRun run = null;
                CadCommand command = tools.CreateRunCommand("TOOLNAN", false, token, r => run = r);

                Assert.True(host.OnAppThread(() => session.Begin(command)));
                CadApplication client = harness.ConnectTool(tools, token);
                CadRemoteRun joined = client.JoinRun(run.Id);

                Assert.Throws<ArgumentException>(() => joined.RunCommand("CIRCLE", new GeoPoint2(0, 0), double.NaN));
                Assert.Throws<ArgumentException>(() =>
                    joined.RunCommand("CIRCLE", new GeoPoint2(0, 0), double.PositiveInfinity)
                );
                Assert.Throws<ArgumentException>(() =>
                    joined.RunCommand("CIRCLE", new GeoPoint2(0, 0), double.NegativeInfinity)
                );
                joined.End();
            }
        }

        // Row 53: CadRemoteRun.End and Fail must clear Connection.RunId even when the server refuses (e.g. Esc).
        [Fact]
        public void Row53_RunEndAndFail_ClearRunIdEvenWhenRunWasCancelledByEsc()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(CadDocument.From(new DxfDatabase("AC1027"), "run-esc.dxf"));
                CadCommandSession session = host.SessionOf(document);
                CadRemoteServer tools = harness.ServeTools(host);
                string token = tools.IssueToken();
                CadRemoteToolRun run = null;
                CadCommand command = tools.CreateRunCommand("TOOLESC", false, token, r => run = r);

                // End() after Esc
                Assert.True(host.OnAppThread(() => session.Begin(command)));
                CadApplication client = harness.ConnectTool(tools, token);
                CadRemoteRun joined = client.JoinRun(run.Id);
                host.OnAppThread(() => session.Escape());

                Assert.Throws<CadRemoteException>(() => joined.End());
                Assert.Equal(1, client.Documents.Count);

                // Fail() after Esc
                Assert.True(host.OnAppThread(() => session.Begin(command)));
                CadRemoteRun joined2 = client.JoinRun(run.Id);
                host.OnAppThread(() => session.Escape());

                Assert.Throws<CadRemoteException>(() => joined2.Fail("stopped"));
                Assert.Equal(1, client.Documents.Count);
            }
        }

        // Row 54: CadApplication constructors must close the pipe if the second hello is refused.
        [Fact]
        public async Task Row54_CadApplicationConstructor_ClosesPipeWhenSecondHelloIsRefused()
        {
            string pipeName = UniquePipe("OpenCAD2D.r54");
            var ready = new ManualResetEventSlim(false);
            var sawEof = new ManualResetEventSlim(false);
            Task serverTask = StartScriptedPipe(
                pipeName,
                server =>
                {
                    JsonObject hello0 = RemoteFrames.Read(server);
                    AnswerHello(server, hello0.GetLong("id"));
                    JsonObject hello1 = RemoteFrames.Read(server);
                    RemoteFrames.Write(
                        server,
                        new JsonObject()
                            .Set("id", hello1.GetLong("id"))
                            .Set("ok", false)
                            .Set("error", "OpenCAD2D is busy: a dialog is open.")
                    );

                    try
                    {
                        if (RemoteFrames.Read(server) == null)
                        {
                            sawEof.Set();
                        }
                    }
                    catch (IOException)
                    {
                        sawEof.Set();
                    }

                    return Task.CompletedTask;
                },
                ready
            );

            ready.Wait(5000);
            Assert.Throws<CadRemoteException>(() => new CadApplication(pipeName, "test-token"));
            Assert.True(
                sawEof.Wait(1500),
                "Pipe remained open after CadApplication constructor threw on refused hello."
            );
            await Task.WhenAny(serverTask, Task.Delay(2000));
        }

        // Row 55: CadRemoteDocument.Objects must tolerate duplicate handles/refs without ConditionalWeakTable.Add throwing.
        [Fact]
        public void Row55_Objects_WithDuplicateReference_DoesNotThrowArgumentException()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            db.ModelSpace.AppendEntity(line);
            string fragmentText = db.ToText();

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "dup-ref.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                JsonObject answer = new JsonObject()
                    .Set("fragment", fragmentText)
                    .Set("handles", new JsonArray { "1A", "1A" })
                    .Set("refs", new JsonArray { line.Handle, line.Handle });

                IReadOnlyList<DxfEntity> read = remote.Objects(answer);

                Assert.Equal(2, read.Count);
                Assert.Same(read[0], read[1]);
                Assert.Equal("1A", remote.HandleOf(read[0]));
            }
        }

        // Row 56: Committed R12 MTEXT ticket (null handle) returns null from HandleOfTicket, throws CadRemoteException on operations.
        [Fact]
        public void Row56_NullTicketFromR12MText_RefusedByOperations_WhileHandleOfTicketReturnsNull()
        {
            DxfDatabase r12 = DxfDatabase.Parse(
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n"
            );
            CadDocument document = CadDocument.From(r12, "r12-mtext.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                var mtext = new DxfMText
                {
                    Contents = "Hello",
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 3.0,
                };
                string ticket = remote.Insert(mtext);
                remote.CommitChanges();

                Assert.Null(remote.HandleOfTicket(ticket));
                Assert.Throws<CadRemoteException>(() => remote.Delete(ticket));
                Assert.Throws<CadRemoteException>(() => remote.GetObject(ticket));
                Assert.Throws<CadRemoteException>(() => remote.Select(new[] { ticket }));
                Assert.Throws<CadRemoteException>(() => remote.GetObjectsByHandle(new[] { ticket }));
                Assert.Throws<CadRemoteException>(() => remote.ZoomObjects(new[] { ticket }));
            }
        }

        // Row 57: RemoteInstance.Write handles bare filenames and cleans up temporary files on failure.
        [Fact]
        public void Row57_RemoteInstanceWrite_AcceptsBareFileName_AndCleansTempFileOnFailure()
        {
            string bare = "opencad2d-r57-" + Guid.NewGuid().ToString("N") + ".json";

            try
            {
                var bareInstance = new RemoteInstance
                {
                    ProcessId = 1234,
                    Pipe = "OpenCAD2D.1234",
                    Title = "Bare",
                    LastActivated = DateTime.UtcNow,
                    FilePath = bare,
                };
                bareInstance.Write();
                Assert.True(File.Exists(bare));
            }
            finally
            {
                if (File.Exists(bare))
                {
                    File.Delete(bare);
                }
            }

            string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D.R57." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, "1234.json");
            File.WriteAllText(target, "{}");

            try
            {
                using (new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var locked = new RemoteInstance
                    {
                        ProcessId = 1234,
                        Pipe = "OpenCAD2D.1234",
                        Title = "Locked",
                        LastActivated = DateTime.UtcNow,
                        FilePath = target,
                    };

                    Assert.ThrowsAny<Exception>(() => locked.Write());
                }

                Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // Row 65: CadApplication.ProcessOf rejects negative and whitespace process IDs.
        [Fact]
        public async Task Row65_ProcessOf_RejectsNegativeAndWhitespaceProcessIds()
        {
            string negativePipe = "OpenCAD2D.-42.tools";

            using (
                CadApplication app = ConnectScripted(
                    negativePipe,
                    _ => new JsonObject().Set("ok", true),
                    out Task serverTask
                )
            )
            {
                Assert.Equal(0, app.Running.ProcessId);
                app.Dispose();
                await Task.WhenAny(serverTask, Task.Delay(2000));
            }

            string spacedPipe = "OpenCAD2D. 42 .tools";

            using (
                CadApplication app = ConnectScripted(
                    spacedPipe,
                    _ => new JsonObject().Set("ok", true),
                    out Task serverTask
                )
            )
            {
                Assert.Equal(0, app.Running.ProcessId);
                app.Dispose();
                await Task.WhenAny(serverTask, Task.Delay(2000));
            }
        }

        // Row 66: Malformed/incomplete server answers throw CadRemoteException rather than NRE/ANE/InvalidCast/IndexOutOfRange.
        [Fact]
        public async Task Row66_MalformedServerReplies_ThrowCadRemoteException()
        {
            string pipeName = UniquePipe("OpenCAD2D.r66");
            int step = 0;
            JsonObject[] replies =
            {
                // 0: Documents -> one doc id=1
                new JsonObject()
                    .Set("ok", true)
                    .Set(
                        "documents",
                        new JsonArray
                        {
                            new JsonObject()
                                .Set("id", 1L)
                                .Set("name", "A.dxf")
                                .Set("path", string.Empty)
                                .Set("active", true)
                                .Set("modified", false),
                        }
                    ),
                // 1: RenderPng missing "png"
                new JsonObject().Set("ok", true),
                // 2: GetScreenshot missing "min"/"max"
                new JsonObject().Set("ok", true),
                // 3: Extents missing "min"/"max"
                new JsonObject().Set("ok", true),
                // 4: CurrentView missing "min"/"max"
                new JsonObject().Set("ok", true),
                // 5: GetVariable kind="point" with non-array value
                new JsonObject()
                    .Set("ok", true)
                    .Set("kind", "point")
                    .Set("value", "not-an-array"),
                // 6: GetBounds with mismatched boxes length
                new JsonObject()
                    .Set("ok", true)
                    .Set("handles", new JsonArray { "1A" })
                    .Set("boxes", new JsonArray { 0.0, 0.0 }),
                // 7: GetBounds(skip, take) without total and mismatched boxes length
                new JsonObject()
                    .Set("ok", true)
                    .Set("handles", new JsonArray { "1A" })
                    .Set("boxes", new JsonArray { 0.0, 0.0 }),
                // 8: GetOverlaps with mismatched others/boxes length
                new JsonObject()
                    .Set("ok", true)
                    .Set("words", new JsonArray { "1A" })
                    .Set("others", new JsonArray())
                    .Set("boxes", new JsonArray()),
                // 9: CheckStandard with truncated violation box
                new JsonObject()
                    .Set("ok", true)
                    .Set("name", "S")
                    .Set("total", 0.5)
                    .Set("rules", new JsonArray())
                    .Set(
                        "violations",
                        new JsonArray
                        {
                            new JsonObject()
                                .Set("rule", "r")
                                .Set("handle", "1A")
                                .Set("box", new JsonArray { 1.0, 2.0 }),
                        }
                    ),
                // 10: GetDatabase missing "text"
                new JsonObject().Set("ok", true),
            };

            using (CadApplication app = ConnectScripted(pipeName, _ => replies[step++], out Task serverTask))
            {
                CadRemoteDocument doc = app.Documents.Single();

                Assert.Throws<CadRemoteException>(() => doc.RenderPng(null));
                Assert.Throws<CadRemoteException>(() => app.GetScreenshot());
                Assert.Throws<CadRemoteException>(() => _ = doc.Extents);
                Assert.Throws<CadRemoteException>(() => _ = doc.CurrentView);
                Assert.Throws<CadRemoteException>(() => doc.GetVariable("EXTMIN"));
                Assert.Throws<CadRemoteException>(() => doc.GetBounds(null));
                Assert.Throws<CadRemoteException>(() => doc.GetBounds(null, 0, 10));
                Assert.Throws<CadRemoteException>(() => doc.GetOverlaps(null, null, null, null, 0.001));
                Assert.Throws<CadRemoteException>(() => doc.CheckStandard("{}", 0.0, 0.001));
                Assert.Throws<CadRemoteException>(() => doc.GetDatabase());

                app.Dispose();
                await Task.WhenAny(serverTask, Task.Delay(2000));
            }
        }

        // Row 67: RemoteFrames must reject lone UTF-16 surrogates on Write and invalid UTF-8 bytes on Read.
        [Fact]
        public void Row67_RemoteFrames_RejectsLoneSurrogateOnWrite_AndInvalidUtf8OnRead()
        {
            using (var output = new MemoryStream())
            {
                Assert.Throws<IOException>(() => RemoteFrames.Write(output, new JsonObject().Set("s", "\uD800")));
            }

            byte[] invalidBody =
            {
                (byte)'{',
                (byte)'"',
                (byte)'s',
                (byte)'"',
                (byte)':',
                (byte)'"',
                0xFF,
                (byte)'"',
                (byte)'}',
            };
            byte[] frame = new byte[4 + invalidBody.Length];
            frame[0] = (byte)invalidBody.Length;
            Buffer.BlockCopy(invalidBody, 0, frame, 4, invalidBody.Length);

            using (var input = new MemoryStream(frame))
            {
                Assert.Throws<IOException>(() => RemoteFrames.Read(input));
            }
        }
    }
}
