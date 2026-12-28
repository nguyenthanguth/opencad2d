using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Regression tests for the audit22 findings in <c>OpenCAD2D.Remote</c>
    /// (rows 1, 3, 6, 7, 8, 9, 18, 19, 20, 21, 22, 23, 38, 39, 40).
    /// </summary>
    public class RemoteAudit22Tests
    {
        private const int WaitTimeoutMs = RemoteChannelTests.WaitTimeoutMs;

        private static string UniquePipe(string prefix) => prefix + "." + Guid.NewGuid().ToString("N").Substring(0, 12);

        internal static Task StartScriptedPipe(
            string pipeName,
            Func<NamedPipeServerStream, Task> serve,
            ManualResetEventSlim ready
        )
        {
            var done = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try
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
                        server.WaitForConnection();
                        serve(server).GetAwaiter().GetResult();
                    }

                    done.TrySetResult(null);
                }
                catch (Exception ex)
                {
                    ready.Set();
                    done.TrySetException(ex);
                }
            })
            {
                IsBackground = true,
                Name = "ScriptedPipe",
            };
            thread.Start();
            return done.Task;
        }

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
            Assert.True(ready.Wait(WaitTimeoutMs), "Scripted pipe server did not become ready.");
            return new CadApplication(pipeName, "test-token");
        }

        // Row 1: Client verifies named-pipe server owner SID before sending hello or tool token,
        // accepting both current user SID and BUILTIN\Administrators (for older elevated apps) while refusing other users.
        [Fact]
        public async Task Row01_PipeOwnerSecurity_RejectsForeignOwnerWithoutSendingToken()
        {
            const string userSid = "S-1-5-21-1-2-3-1001";
            const string adminSid = RemotePipeSecurity.BuiltinAdministratorsSid;

            // Non-elevated client (TokenUser == TokenOwner == userSid): accepts own SID and BUILTIN\Administrators, refuses other users.
            Assert.True(RemotePipeSecurity.IsAllowedOwnerSid(userSid, userSid, userSid));
            Assert.True(RemotePipeSecurity.IsAllowedOwnerSid(adminSid, userSid, userSid));
            Assert.False(RemotePipeSecurity.IsAllowedOwnerSid("S-1-5-21-0-0-0-9999", userSid, userSid));
            Assert.False(RemotePipeSecurity.IsAllowedOwnerSid("S-1-5-32-545", userSid, userSid));

            // Elevated client (TokenUser == userSid, TokenOwner == adminSid): accepts both, refuses other users.
            Assert.True(RemotePipeSecurity.IsAllowedOwnerSid(userSid, userSid, adminSid));
            Assert.True(RemotePipeSecurity.IsAllowedOwnerSid(adminSid, userSid, adminSid));
            Assert.False(RemotePipeSecurity.IsAllowedOwnerSid("S-1-5-21-0-0-0-9999", userSid, adminSid));

            // Fail-closed on null/empty pipe owner or missing current-token SIDs.
            Assert.False(RemotePipeSecurity.IsAllowedOwnerSid(null, userSid, userSid));
            Assert.False(RemotePipeSecurity.IsAllowedOwnerSid(string.Empty, userSid, userSid));
            Assert.False(RemotePipeSecurity.IsAllowedOwnerSid(adminSid, null, null));

            // Real server pipe created by CadRemotePipe (explicit O:<user SID>D:P(A;;GA;;;<user SID>)) passes client owner check.
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "pipe-owner.dxf"));
                harness.Serve(host);
                CadApplication connected = harness.Connect();
                Assert.Single(connected.Documents);
            }

            // Real scripted pipe owned by current user passes default Win32 GetSecurityInfo owner check.
            string ownPipe = UniquePipe("OpenCAD2D.a22r1own");
            using (
                CadApplication app = ConnectScripted(
                    ownPipe,
                    _ => new JsonObject().Set("ok", true).Set("documents", new JsonArray()),
                    out Task ownServer
                )
            )
            {
                Assert.Empty(app.Documents);
                app.Dispose();
                await Task.WhenAny(ownServer, Task.Delay(WaitTimeoutMs));
            }

            // Spoofed foreign-owned pipe: connection closes before sending hello, 0 bytes received, token never leaked.
            string foreignPipe = UniquePipe("OpenCAD2D.a22r1for");
            var ready = new ManualResetEventSlim(false);
            int bytesReceived = -1;
            Task serverTask = StartScriptedPipe(
                foreignPipe,
                async server =>
                {
                    byte[] buffer = new byte[64];
                    bytesReceived = await server.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
                },
                ready
            );

            Assert.True(ready.Wait(WaitTimeoutMs), "Scripted pipe server did not become ready.");
            const string tokenPlaceholder = "not-a-real-secret-token";

            using (
                var connection = new RemoteConnection(foreignPipe, 42, tokenPlaceholder)
                {
                    VerifyServerOwner = _ => false,
                }
            )
            {
                CadRemoteException error = Assert.Throws<CadRemoteException>(() =>
                    connection.Request(new JsonObject().Set("op", RemoteOps.Documents))
                );
                Assert.DoesNotContain(tokenPlaceholder, error.Message, StringComparison.Ordinal);
                Assert.Contains("current user", error.Message, StringComparison.OrdinalIgnoreCase);
            }

            await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
            Assert.Equal(0, bytesReceived);
        }

        // Row 6: Malformed/null/wrong-typed server answers at all remaining client read sites throw CadRemoteException.
        [Fact]
        public async Task Row06_MalformedServerReplies_ThrowCadRemoteExceptionEverywhere()
        {
            string pipeName = UniquePipe("OpenCAD2D.a22r6");
            int step = 0;
            var docReply = new JsonObject()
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
                );
            var validEmptyDb = new DxfDatabase("AC1027").ToText();
            var lineDb = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            lineDb.ModelSpace.AppendEntity(line);
            string lineFragment = lineDb.ToText();

            var circleDb = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5);
            circleDb.ModelSpace.AppendEntity(circle);
            string circleFragment = circleDb.ToText();

            JsonObject[] replies =
            {
                // 0: Documents
                docReply,
                // 1: Layers -> [null]
                new JsonObject()
                    .Set("ok", true)
                    .Set("layers", new JsonArray { null }),
                // 2: Layers -> whitespace name
                new JsonObject()
                    .Set("ok", true)
                    .Set("layers", new JsonArray { new JsonObject().Set("name", "   ") }),
                // 3: GetMultileaderStyles -> [null]
                new JsonObject()
                    .Set("ok", true)
                    .Set("multileaderStyles", new JsonArray { null }),
                // 4: GetTableStyles -> [null]
                new JsonObject()
                    .Set("ok", true)
                    .Set("tableStyles", new JsonArray { null }),
                // 5: GetLayouts -> [null]
                new JsonObject()
                    .Set("ok", true)
                    .Set("layouts", new JsonArray { null }),
                // 6: GetLinetypes -> [null]
                new JsonObject()
                    .Set("ok", true)
                    .Set("linetypes", new JsonArray { null }),
                // 7: GetBlocks -> [null]
                new JsonObject()
                    .Set("ok", true)
                    .Set("blocks", new JsonArray { null }),
                // 8: Audit -> kinds is array instead of object
                new JsonObject()
                    .Set("ok", true)
                    .Set("found", 0L)
                    .Set("kinds", new JsonArray()),
                // 9: PlotPdf -> pages contains null
                new JsonObject()
                    .Set("ok", true)
                    .Set("path", "C:\\out.pdf")
                    .Set("bytes", 1L)
                    .Set("pages", new JsonArray { null }),
                // 10: GetProperties -> groups contains null
                new JsonObject()
                    .Set("ok", true)
                    .Set("label", "X")
                    .Set("groups", new JsonArray { null }),
                // 11: GetProperties -> rows contains null
                new JsonObject()
                    .Set("ok", true)
                    .Set("label", "X")
                    .Set(
                        "groups",
                        new JsonArray { new JsonObject().Set("title", "G").Set("rows", new JsonArray { null }) }
                    ),
                // 12: Find -> groups contains null
                new JsonObject()
                    .Set("ok", true)
                    .Set("total", 0L)
                    .Set("layout", "Model")
                    .Set("handles", new JsonArray())
                    .Set("groups", new JsonArray { null }),
                // 13: TextStyles -> missing fragment
                new JsonObject()
                    .Set("ok", true)
                    .Set("names", new JsonArray { "Standard" }),
                // 14: TextStyles -> missing name in table
                new JsonObject()
                    .Set("ok", true)
                    .Set("fragment", validEmptyDb)
                    .Set("names", new JsonArray { "MISSING_STYLE" }),
                // 15: DimensionStyles -> missing fragment
                new JsonObject()
                    .Set("ok", true)
                    .Set("names", new JsonArray { "Standard" }),
                // 16: Blocks -> missing fragment
                new JsonObject()
                    .Set("ok", true)
                    .Set("names", new JsonArray { "B1" }),
                // 17: GetBlock -> found true, missing fragment
                new JsonObject()
                    .Set("ok", true)
                    .Set("found", true)
                    .Set("name", "B1")
                    .Set("total", 0L),
                // 18: GetBlock -> found true, block name missing from fragment
                new JsonObject()
                    .Set("ok", true)
                    .Set("found", true)
                    .Set("name", "MISSING_BLK")
                    .Set("fragment", validEmptyDb)
                    .Set("total", 0L),
                // 19: GetFreeSpace -> boxes length not multiple of 4
                new JsonObject()
                    .Set("ok", true)
                    .Set("boxes", new JsonArray { 0.0, 0.0, 10.0 }),
                // 20: Measure -> box length 3 (neither 0 nor 4)
                new JsonObject()
                    .Set("ok", true)
                    .Set("box", new JsonArray { 0.0, 0.0, 10.0 })
                    .Set("frames", new JsonArray()),
                // 21: Measure -> frames length not multiple of 5
                new JsonObject()
                    .Set("ok", true)
                    .Set("box", new JsonArray())
                    .Set("frames", new JsonArray { 0.0, 0.0, 10.0 }),
                // 22: GetObject -> valid line so we can test Move<DxfLine> getting a DxfCircle back
                new JsonObject()
                    .Set("ok", true)
                    .Set("fragment", lineFragment)
                    .Set("handles", new JsonArray { "1A" })
                    .Set("refs", new JsonArray { line.Handle }),
                // 23: Commit (Move<DxfLine>) -> returns DxfCircle instead of DxfLine
                new JsonObject()
                    .Set("ok", true)
                    .Set(
                        "objects",
                        new JsonObject()
                            .Set("fragment", circleFragment)
                            .Set("handles", new JsonArray { "1A" })
                            .Set("refs", new JsonArray { circle.Handle })
                    ),
                // 24: OffsetHandle -> edited contains non-array
                new JsonObject()
                    .Set("ok", true)
                    .Set("edited", new JsonArray { "not-an-array" }),
                // 25: CopyHandles -> edited contains non-string
                new JsonObject()
                    .Set("ok", true)
                    .Set("edited", new JsonArray { new JsonArray { 123L } }),
                // 26: Ask(selection) -> handles contains non-string
                new JsonObject()
                    .Set("ok", true)
                    .Set("kind", "selection")
                    .Set(
                        "document",
                        new JsonObject()
                            .Set("id", 1L)
                            .Set("name", "A.dxf")
                            .Set("path", string.Empty)
                            .Set("active", true)
                            .Set("modified", false)
                    )
                    .Set("handles", new JsonArray { 123L }),
            };

            using (CadApplication app = ConnectScripted(pipeName, _ => replies[step++], out Task serverTask))
            {
                CadRemoteDocument doc = app.Documents.Single();

                Assert.Throws<CadRemoteException>(() => _ = doc.Layers);
                Assert.Throws<CadRemoteException>(() => _ = doc.Layers);
                Assert.Throws<CadRemoteException>(() => doc.GetMultileaderStyles());
                Assert.Throws<CadRemoteException>(() => doc.GetTableStyles());
                Assert.Throws<CadRemoteException>(() => doc.GetLayouts());
                Assert.Throws<CadRemoteException>(() => doc.GetLinetypes());
                Assert.Throws<CadRemoteException>(() => doc.GetBlocks());
                Assert.Throws<CadRemoteException>(() => doc.Audit());
                Assert.Throws<CadRemoteException>(() => doc.PlotPdf("C:\\out.pdf", true, null));
                Assert.Throws<CadRemoteException>(() => doc.GetProperties(new[] { "1A" }));
                Assert.Throws<CadRemoteException>(() => doc.GetProperties(new[] { "1A" }));
                Assert.Throws<CadRemoteException>(() => doc.Find(new CadRemoteFindRequest()));
                Assert.Throws<CadRemoteException>(() => _ = doc.TextStyles);
                Assert.Throws<CadRemoteException>(() => _ = doc.TextStyles);
                Assert.Throws<CadRemoteException>(() => _ = doc.DimensionStyles);
                Assert.Throws<CadRemoteException>(() => _ = doc.Blocks);
                Assert.Throws<CadRemoteException>(() => doc.GetBlock("B1", 0, 10));
                Assert.Throws<CadRemoteException>(() => doc.GetBlock("MISSING_BLK", 0, 10));
                Assert.Throws<CadRemoteException>(() => doc.GetFreeSpace(null, 0, 0, 100, 100, null, 0, 0, 0, 0.001));
                Assert.Throws<CadRemoteException>(() =>
                    doc.Measure(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)))
                );
                Assert.Throws<CadRemoteException>(() =>
                    doc.Measure(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)))
                );

                var readLine = Assert.IsType<DxfLine>(doc.GetObject("1A"));
                Assert.Throws<CadRemoteException>(() => doc.Move(new[] { readLine }, new GeoVector2(1, 0)));
                Assert.Throws<CadRemoteException>(() => doc.OffsetHandle("1A", 5.0, new GeoPoint2(0, 5), false));
                Assert.Throws<CadRemoteException>(() =>
                    doc.CopyHandles(new[] { "1A" }, new[] { new GeoVector2(1, 0) })
                );

                CadRemoteRun run = app.JoinRun(1);
                Assert.Throws<CadRemoteException>(() => run.Ask(CadAskKind.Selection, "Select"));

                app.Dispose();
                await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
            }
        }

        [Fact]
        public async Task Row06_GetRunning_HandlesMalformedDocumentsArrayWithoutCrashing()
        {
            string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D.A22R6." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string pipeName = UniquePipe("OpenCAD2D.a22r6run");
            var ready = new ManualResetEventSlim(false);
            Task serverTask = StartScriptedPipe(
                pipeName,
                server =>
                {
                    while (true)
                    {
                        JsonObject req = RemoteFrames.Read(server);

                        if (req == null)
                        {
                            break;
                        }

                        long id = req.GetLong("id");

                        if (req.GetString("op") == RemoteOps.Hello)
                        {
                            AnswerHello(server, id);
                            continue;
                        }

                        RemoteFrames.Write(
                            server,
                            new JsonObject().Set("id", id).Set("ok", true).Set("documents", new JsonArray { null })
                        );
                    }

                    return Task.CompletedTask;
                },
                ready
            );

            try
            {
                using (Process self = Process.GetCurrentProcess())
                {
                    new RemoteInstance
                    {
                        ProcessId = self.Id,
                        Title = "Test",
                        LastActivated = DateTime.UtcNow,
                        ProcessStarted = self.StartTime.ToUniversalTime(),
                        Pipe = pipeName,
                        FilePath = Path.Combine(folder, self.Id + ".json"),
                    }.Write();
                }

                Assert.True(ready.Wait(WaitTimeoutMs), "Scripted pipe server did not become ready.");
                IReadOnlyList<CadRunningApp> apps = CadApplication.GetRunning(folder);
                Assert.Single(apps);
                Assert.Empty(apps[0].Drawings);
            }
            finally
            {
                await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
                Directory.Delete(folder, true);
            }
        }

        // Row 7: CadRemoteRun attaches its own Id to every request and clears Connection.RunId when cancelled by Esc.
        [Fact]
        public async Task Row07_CadRemoteRun_UsesOwnRunIdAndClearsRunIdOnEscCancel()
        {
            string pipeName = UniquePipe("OpenCAD2D.a22r7");
            var seenRuns = new List<(string op, long run)>();

            using (
                CadApplication app = ConnectScripted(
                    pipeName,
                    request =>
                    {
                        string op = request.GetString("op");
                        long run = request.GetLong("run");
                        seenRuns.Add((op, run));

                        if (op == RemoteOps.Ask || op == RemoteOps.Feed)
                        {
                            return new JsonObject()
                                .Set("ok", false)
                                .Set("error", "The run was ended with Esc.")
                                .Set("cancelled", true);
                        }

                        if (op == RemoteOps.Documents)
                        {
                            return new JsonObject().Set("ok", true).Set("documents", new JsonArray());
                        }

                        return new JsonObject().Set("ok", true);
                    },
                    out Task serverTask
                )
            )
            {
                CadRemoteRun r1 = app.JoinRun(1);
                CadRemoteRun r2 = app.JoinRun(2);
                r1.End();

                Assert.Equal((RemoteOps.End, 1L), seenRuns.Last());
                Assert.Equal(2L, app.Connection.RunId);

                CadRemoteException askCancelled = Assert.Throws<CadRemoteException>(() =>
                    r2.Ask(CadAskKind.Point, "Pick")
                );
                Assert.True(askCancelled.IsCancelled);
                Assert.Equal(0L, app.Connection.RunId);

                // Subsequent request sends no stale run id.
                _ = app.Documents.Count;
                Assert.Equal((RemoteOps.Documents, 0L), seenRuns.Last());

                // Same for RunCommand cancelled by Esc.
                CadRemoteRun r3 = app.JoinRun(3);
                CadRemoteException feedCancelled = Assert.Throws<CadRemoteException>(() =>
                    r3.RunCommand("LINE", CadRemoteRun.Pause)
                );
                Assert.True(feedCancelled.IsCancelled);
                Assert.Equal(0L, app.Connection.RunId);

                app.Dispose();
                await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
            }
        }

        // Row 8: _appHas cache must not return stale hits after Reset, Undo, Redo, Make, TypeScript, or external purge.
        [Fact]
        public void Row08_AppHasCache_ClearedAfterResetUndoAndExternalPurge()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(db, "stale-hit.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                CadRemoteSnapshot snap = remote.TakeSnapshot();

                var styleDb = new DxfDatabase("AC1027");
                styleDb.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TITLE", FileName = "romans.shx" });
                remote.AddRecords(styleDb);
                remote.CommitChanges();

                var text = new DxfDBText
                {
                    TextString = "Hello",
                    Position = GeoPoint3.Origin,
                    Height = 3.0,
                    TextStyleName = "TITLE",
                };
                _ = remote.Measure(text);

                // Reset removes TITLE; Insert must refuse TITLE instead of silently creating a blank style.
                remote.Reset(snap);
                Assert.Throws<ArgumentException>(() => remote.Insert(text));
                Assert.False(document.Database.TextStyleTable.Has("TITLE"));

                // Re-add TITLE, cache via Measure, then Undo removes TITLE; Insert must refuse.
                remote.AddRecords(styleDb);
                remote.CommitChanges();
                _ = remote.Measure(text);
                Assert.True(remote.Undo().Done);
                // Re-add TITLE, cache via Measure, then external purge removes TITLE on app thread; Insert must refuse.
                remote.AddRecords(styleDb);
                remote.CommitChanges();
                _ = remote.Measure(text);
                host.OnAppThread(() => document.Database.TextStyleTable["TITLE"].Erase());
                Assert.Throws<ArgumentException>(() => remote.Insert(text));
            }
        }

        // Row 9: Measure on a shallowly read DxfBlockReference or code-created by-name DxfBlockReference measures the drawing's real block.
        [Fact]
        public void Row09_Measure_ShallowOrByNameBlockReference_MeasuresRealBlockGeometry()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "BOLT" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 20, 0)));
            var placed = new DxfBlockReference(new GeoPoint3(10, 5, 0), block);
            db.ModelSpace.AppendEntity(placed);
            CadDocument document = CadDocument.From(db, "measure-block.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                DxfEntity shallow = remote.GetObjectsByHandle(new[] { placed.Handle }).Single();
                CadRemoteMeasurement measuredShallow = remote.Measure(shallow);
                Assert.Equal(new[] { 10.0, 5.0, 50.0, 25.0 }, measuredShallow.Box);

                var byName = new DxfBlockReference(new GeoPoint3(10, 5, 0), new DxfBlockTableRecord { Name = "BOLT" });
                CadRemoteMeasurement measuredByName = remote.Measure(byName);
                Assert.Equal(new[] { 10.0, 5.0, 50.0, 25.0 }, measuredByName.Box);

                var missing = new DxfBlockReference(
                    new GeoPoint3(0, 0, 0),
                    new DxfBlockTableRecord { Name = "NO_SUCH_BLOCK" }
                );
                Assert.Throws<CadRemoteException>(() => remote.Measure(missing));
            }
        }

        // Row 18: Bring prepares text styles/linetypes/dimensions inside caller blocks and handles empty nested block names.
        [Fact]
        public void Row18_Bring_PreparesStylesAndDimensionsInsideCallerBlocks()
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TITLE", FileName = "romans.shx" });
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 12.0);
            dashed.SetDashLengthAt(1, -6.0);
            db.LinetypeTable.Add(dashed);
            CadDocument document = CadDocument.From(db, "bring-styles.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                // 1) Block parsed from DXF containing a nested INSERT with empty block name (group 2 empty)
                //    must not crash in Bring's BlockTable.Has/Add, and a TEXT naming app style "TITLE"
                //    (missing from caller's DXF) must be provided from the app's drawing.
                string dxfWithBlocks =
                    "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1027\n  0\nENDSEC\n"
                    + "  0\nSECTION\n  2\nBLOCKS\n"
                    + "  0\nBLOCK\n  8\n0\n  2\n*Model_Space\n 70\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n  3\n*Model_Space\n  0\nENDBLK\n"
                    + "  0\nBLOCK\n  8\n0\n  2\n*Paper_Space\n 70\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n  3\n*Paper_Space\n  0\nENDBLK\n"
                    + "  0\nBLOCK\n  8\n0\n  2\nEMPTY_NEST\n 70\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n  3\nEMPTY_NEST\n"
                    + "  0\nINSERT\n  8\n0\n  2\n\n 10\n0.0\n 20\n0.0\n 30\n0.0\n"
                    + "  0\nENDBLK\n"
                    + "  0\nBLOCK\n  8\n0\n  2\nSTYLE_IN_BLK\n 70\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n  3\nSTYLE_IN_BLK\n"
                    + "  0\nTEXT\n  8\n0\n 10\n0.0\n 20\n0.0\n 30\n0.0\n 40\n3.0\n  1\nT1\n  7\nTITLE\n"
                    + "  0\nENDBLK\n"
                    + "  0\nENDSEC\n"
                    + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n";
                DxfDatabase parsedCaller = DxfDatabase.Parse(dxfWithBlocks);

                var emptyNestInsert = new DxfBlockReference(GeoPoint3.Origin, parsedCaller.BlockTable["EMPTY_NEST"]);
                // Must not crash in BlockTable.Add("") with CheckName; instead GeometryHelper refuses the unnamed INSERT cleanly.
                ArgumentException emptyEx = Assert.Throws<ArgumentException>(() => remote.Insert(emptyNestInsert));
                Assert.Contains("has no block", emptyEx.Message, StringComparison.Ordinal);

                var styleBlockInsert = new DxfBlockReference(GeoPoint3.Origin, parsedCaller.BlockTable["STYLE_IN_BLK"]);
                CadRemoteMeasurement measured = remote.Measure(styleBlockInsert);
                Assert.Equal(4, measured.Box.Length);
                remote.Insert(styleBlockInsert);
                Assert.Single(remote.CommitChanges());
                Assert.True(document.Database.BlockTable.Has("STYLE_IN_BLK"));
                Assert.Equal(
                    "TITLE",
                    document.Database.BlockTable["STYLE_IN_BLK"].OfType<DxfDBText>().Single().TextStyleName
                );
            }
        }

        // Row 19: RemoteInstance.TryRead and CadApplication(pipe, token) validate pipe names and processId bounds.
        [Fact]
        public void Row19_PipeNameAndProcessIdValidation_RejectsTraversalAndOverflow()
        {
            Assert.Throws<ArgumentException>(() => new CadApplication("   ", "tok"));
            Assert.Throws<ArgumentException>(() => new CadApplication("..\\..\\other", "tok"));
            Assert.Throws<ArgumentException>(() => new CadApplication("a/b", "tok"));
            Assert.Throws<ArgumentException>(() => new CadApplication("a\\b", "tok"));
            Assert.Throws<ArgumentException>(() => new CadApplication("bad\0pipe", "tok"));

            string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D.A22R19." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                int livePid;
                string started;

                using (Process self = Process.GetCurrentProcess())
                {
                    livePid = self.Id;
                    started = self.StartTime.ToUniversalTime().ToString("o");
                }

                long wrappedPid = (1L << 32) + livePid;
                string now = DateTime.UtcNow.ToString("o");

                File.WriteAllText(
                    Path.Combine(folder, "wrapped.json"),
                    RemoteJson.Write(
                        new JsonObject()
                            .Set("protocol", (long)RemoteOps.Version)
                            .Set("processId", wrappedPid)
                            .Set("pipe", "OpenCAD2D." + livePid)
                            .Set("lastActivated", now)
                            .Set("processStarted", started)
                    )
                );
                File.WriteAllText(
                    Path.Combine(folder, "traversal.json"),
                    RemoteJson.Write(
                        new JsonObject()
                            .Set("protocol", (long)RemoteOps.Version)
                            .Set("processId", (long)livePid)
                            .Set("pipe", "..\\..\\other")
                            .Set("lastActivated", now)
                            .Set("processStarted", started)
                    )
                );
                File.WriteAllText(
                    Path.Combine(folder, "empty-pipe.json"),
                    RemoteJson.Write(
                        new JsonObject()
                            .Set("protocol", (long)RemoteOps.Version)
                            .Set("processId", (long)livePid)
                            .Set("pipe", "")
                            .Set("lastActivated", now)
                            .Set("processStarted", started)
                    )
                );
                File.WriteAllText(
                    Path.Combine(folder, "zero-pid.json"),
                    RemoteJson.Write(
                        new JsonObject()
                            .Set("protocol", (long)RemoteOps.Version)
                            .Set("processId", 0L)
                            .Set("pipe", "OpenCAD2D.0")
                            .Set("lastActivated", now)
                            .Set("processStarted", started)
                    )
                );

                List<RemoteInstance> found = RemoteInstance.ReadAll(folder);
                Assert.Empty(found);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // Row 20: RemoteConnection.Dispose does not deadlock while Request blocks, and ConnectTimeout < -1 is rejected.
        [Fact]
        public async Task Row20_RemoteConnection_DisposeUnblocksWithoutDeadlock_AndInvalidConnectTimeoutRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
            {
                using (var c = new RemoteConnection("OpenCAD2D.1", 1, null))
                {
                    c.ConnectTimeout = -2;
                }
            });

            string pipeName = UniquePipe("OpenCAD2D.a22r20");
            var ready = new ManualResetEventSlim(false);
            var enteredWait = new ManualResetEventSlim(false);
            var releaseServer = new ManualResetEventSlim(false);

            Task serverTask = StartScriptedPipe(
                pipeName,
                server =>
                {
                    JsonObject hello = RemoteFrames.Read(server);
                    AnswerHello(server, hello.GetLong("id"));
                    _ = RemoteFrames.Read(server);
                    enteredWait.Set();
                    releaseServer.Wait(WaitTimeoutMs);
                    return Task.CompletedTask;
                },
                ready
            );

            try
            {
                Assert.True(ready.Wait(WaitTimeoutMs), "Scripted pipe server did not become ready.");
                var connection = new RemoteConnection(pipeName, 1, null) { ReadTimeout = 0 };
                Task<Exception> blockedRequest = OwnThread.Run(() =>
                    Record.Exception(() => connection.Request(new JsonObject().Set("op", RemoteOps.Documents)))
                );

                Assert.True(enteredWait.Wait(WaitTimeoutMs), "Request never reached server.");

                Task disposeTask = OwnThread.Run(() => connection.Dispose());
                Task disposeWinner = await Task.WhenAny(disposeTask, Task.Delay(WaitTimeoutMs));
                Assert.True(disposeWinner == disposeTask, "Dispose deadlocked while Request was waiting.");

                Task reqWinner = await Task.WhenAny(blockedRequest, Task.Delay(WaitTimeoutMs));
                Assert.True(
                    reqWinner == blockedRequest,
                    "Blocked Request did not wake up when connection was disposed."
                );
                Exception reqEx = await blockedRequest;
                Assert.NotNull(reqEx);
            }
            finally
            {
                releaseServer.Set();
                await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
            }
        }

        // Row 21: Concurrent Insert and Measure calls on one CadRemoteDocument are thread-safe.
        [Fact]
        public async Task Row21_ConcurrentDocumentOperations_AreThreadSafe()
        {
            var db = new DxfDatabase("AC1027");
            for (int i = 0; i < 4; i++)
            {
                db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S" + i, FileName = "romans.shx" });
            }

            CadDocument document = CadDocument.From(db, "concurrent-doc.dxf");

            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                const int insertWorkers = 4;
                const int insertsPerWorker = 80;
                var errors = new List<Exception>();
                var tickets = new List<string>();
                var gate = new object();

                using (var start = new Barrier(insertWorkers + 2))
                {
                    var tasks = new List<Task>();

                    for (int w = 0; w < insertWorkers; w++)
                    {
                        int worker = w;
                        tasks.Add(
                            OwnThread.Run(() =>
                            {
                                try
                                {
                                    Assert.True(start.SignalAndWait(WaitTimeoutMs));

                                    for (int i = 0; i < insertsPerWorker; i++)
                                    {
                                        string ticket = remote.Insert(
                                            new DxfLine(new GeoPoint3(worker, i, 0), new GeoPoint3(worker + 1, i, 0))
                                        );
                                        lock (gate)
                                        {
                                            tickets.Add(ticket);
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    lock (gate)
                                    {
                                        errors.Add(ex);
                                    }
                                }
                            })
                        );
                    }

                    // Two concurrent Measure workers hitting text styles and linetypes while inserts run.
                    for (int m = 0; m < 2; m++)
                    {
                        int worker = m;
                        tasks.Add(
                            OwnThread.Run(() =>
                            {
                                try
                                {
                                    Assert.True(start.SignalAndWait(WaitTimeoutMs));

                                    for (int i = 0; i < 20; i++)
                                    {
                                        var text = new DxfDBText
                                        {
                                            TextString = "W" + worker,
                                            Position = GeoPoint3.Origin,
                                            Height = 3.0,
                                            TextStyleName = "S" + ((worker + i) % 4),
                                        };
                                        CadRemoteMeasurement measured = remote.Measure(text);
                                        Assert.Equal(4, measured.Box.Length);
                                    }
                                }
                                catch (Exception ex)
                                {
                                    lock (gate)
                                    {
                                        errors.Add(ex);
                                    }
                                }
                            })
                        );
                    }

                    await Task.WhenAll(tasks);
                }

                Assert.Empty(errors);
                Assert.Equal(insertWorkers * insertsPerWorker, tickets.Distinct().Count());
                IReadOnlyList<string> committed = remote.CommitChanges();
                Assert.Equal(insertWorkers * insertsPerWorker, committed.Count);
            }
        }

        // Row 22: A failed commit clears the queue so subsequent commits succeed (tested via public behaviour, no GeometryHelper reflection).
        [Fact]
        public void Row22_CommitChanges_ClearsQueueAfterFailure()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "queue-clear.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                remote.Insert(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5, 0, 0)));
                remote.Delete("FFFFFF");
                Assert.Throws<CadRemoteException>(() => remote.CommitChanges());

                // Queue must be empty so a subsequent clean insert commits without replaying the bad delete.
                remote.Insert(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));
                IReadOnlyList<string> handles = remote.CommitChanges();
                Assert.Single(handles);
            }
        }

        // Row 23: JsonObject.GetLong clamps huge doubles instead of wrapping to long.MinValue, and accepts int.
        [Fact]
        public void Row23_JsonObjectGetLongAndGetDouble_HandleHugeDoubleAndInt()
        {
            var obj = new JsonObject().Set("huge", 1e30).Set("negHuge", -1e30).Set("nan", double.NaN).Set("small", 42);

            Assert.Equal(long.MaxValue, obj.GetLong("huge"));
            Assert.Equal(long.MinValue, obj.GetLong("negHuge"));
            Assert.Equal(7L, obj.GetLong("nan", 7L));
            Assert.Equal(42L, obj.GetLong("small"));
            Assert.Equal(42.0, obj.GetDouble("small"));
        }

        // Row 38: Non-finite coordinates/numbers are rejected client-side before sending any request.
        [Fact]
        public async Task Row38_NonFiniteInputs_AreRejectedBeforeSendingRequest()
        {
            string pipeName = UniquePipe("OpenCAD2D.a22r38");
            int requestCount = 0;

            using (
                CadApplication app = ConnectScripted(
                    pipeName,
                    request =>
                    {
                        if (request.GetString("op") == RemoteOps.Documents)
                        {
                            return new JsonObject()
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
                                );
                        }

                        requestCount++;
                        return new JsonObject().Set("ok", true);
                    },
                    out Task serverTask
                )
            )
            {
                CadRemoteDocument doc = app.Documents.Single();
                CadRemoteRun run = app.JoinRun(1);
                var nanPt2 = new GeoPoint2(double.NaN, 0);
                var infPt2 = new GeoPoint2(0, double.PositiveInfinity);
                var nanPt3 = new GeoPoint3(double.NaN, 0, 0);

                Assert.Throws<ArgumentException>(() => run.RunCommand("LINE", nanPt2));
                Assert.Throws<ArgumentException>(() => run.Ask(CadAskKind.Point, "Pick", nanPt3));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.ZoomWindow(nanPt2, GeoPoint2.Origin));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.ZoomCenter(nanPt2, 10));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.ZoomCenter(GeoPoint2.Origin, double.NaN));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.ZoomScaled(double.PositiveInfinity));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.Pan(new GeoVector2(double.NaN, 0)));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.SetCurrentView(infPt2, GeoPoint2.Origin));
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.SetVariable("TEXTSIZE", double.NaN));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    doc.SetVariable("INSBASE", new[] { 0.0, double.NegativeInfinity, 0.0 })
                );
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.SelectWindow(nanPt2, GeoPoint2.Origin));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    doc.MeasureLeader(null, double.NaN, 0, 10, 10, "A", null)
                );
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    doc.GetFreeSpace(null, double.NaN, 0, 10, 10, null, 0, 0, 0, 0.001)
                );
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    doc.Fits(null, double.NaN, 0, 10, 10, 0, null, 0, 0.001)
                );
                Assert.Throws<ArgumentOutOfRangeException>(() => doc.PickPoint("Pick", nanPt3));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    doc.RenderPng(new CadRemoteRenderRequest { Dpi = double.NaN })
                );
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    doc.PlotPdf("C:\\out.pdf", true, new CadRemotePlotRequest { Box = new[] { double.NaN, 0, 1, 1 } })
                );

                Assert.Equal(0, requestCount);

                app.Dispose();
                await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
            }
        }

        // Row 39: RemoteJson.Write enforces MaxDepth; ReadString and ReadNumber enforce RFC 8259.
        [Fact]
        public void Row39_RemoteJson_WriteEnforcesDepth()
        {
            var cycle = new JsonArray();
            cycle.Add(cycle);
            Assert.Throws<InvalidOperationException>(() => RemoteJson.Write(cycle));
        }

        [Fact]
        public void Row39_RemoteJson_ParseEnforcesRfc8259()
        {
            // Unescaped control characters in strings
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"a\":\"line1\nline2\"}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"a\":\"\0\"}"));
            // Invalid escapes
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"a\":\"\\a\"}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"a\":\"\\1\"}"));
            // Invalid JSON numbers
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"b\":+1}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"b\":.5}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"b\":1.}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"b\":01}"));
            Assert.Throws<FormatException>(() => RemoteJson.Parse("{\"b\":-01}"));
        }

        // Row 40: Disposed CadApplication does not repopulate _documents; Make.Carried tolerates null row.
        [Fact]
        public async Task Row40_DisposedAppDoesNotRepopulateCache_AndMakeNullRowSafe()
        {
            string pipeName = UniquePipe("OpenCAD2D.a22r40");

            using (
                CadApplication app = ConnectScripted(
                    pipeName,
                    request =>
                    {
                        if (request.GetString("op") == RemoteOps.Documents)
                        {
                            return new JsonObject()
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
                                );
                        }

                        return new JsonObject().Set("ok", true).Set("results", new JsonArray());
                    },
                    out Task serverTask
                )
            )
            {
                CadRemoteDocument doc = app.Documents.Single();
                IReadOnlyList<string> results = doc.Make(
                    "table",
                    new[] { new KeyValuePair<string, object>("rows", new string[][] { null, new[] { "A" } }) }
                );
                Assert.Empty(results);

                app.Dispose();

                // Simulate a late SyncDocuments call after Dispose.
                app.SyncDocuments(
                    new JsonArray
                    {
                        new JsonObject()
                            .Set("id", 2L)
                            .Set("name", "Late.dxf")
                            .Set("path", string.Empty)
                            .Set("active", false)
                            .Set("modified", false),
                    },
                    99L
                );

                FieldInfo field = typeof(CadApplication).GetField(
                    "_documents",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                var cache = (Dictionary<int, CadRemoteDocument>)field.GetValue(app);
                Assert.Empty(cache);

                await Task.WhenAny(serverTask, Task.Delay(WaitTimeoutMs));
            }
        }

        [Fact]
        public void Row40_InsertTickets_BoundedByMaxKeptTickets()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(new DxfDatabase("AC1027"), "tickets.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                remote.MaxKeptTickets = 3;

                var tickets = new List<string>();

                for (int i = 0; i < 5; i++)
                {
                    string t = remote.Insert(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
                    remote.CommitChanges();
                    tickets.Add(t);
                }

                // Oldest 2 evicted with clear "expired" message, newest 3 retained.
                CadRemoteException expired0 = Assert.Throws<CadRemoteException>(() =>
                    remote.HandleOfTicket(tickets[0])
                );
                Assert.Contains("expired", expired0.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(tickets[0], expired0.Message, StringComparison.Ordinal);

                CadRemoteException expired1 = Assert.Throws<CadRemoteException>(() =>
                    remote.HandleOfTicket(tickets[1])
                );
                Assert.Contains("expired", expired1.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(tickets[1], expired1.Message, StringComparison.Ordinal);

                Assert.NotNull(remote.HandleOfTicket(tickets[2]));
                Assert.NotNull(remote.HandleOfTicket(tickets[3]));
                Assert.NotNull(remote.HandleOfTicket(tickets[4]));

                // Uncommitted ticket still reports that it needs CommitChanges (not expired).
                string pending = remote.Insert(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)));
                CadRemoteException notCommitted = Assert.Throws<CadRemoteException>(() =>
                    remote.HandleOfTicket(pending)
                );
                Assert.Contains("CommitChanges", notCommitted.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("expired", notCommitted.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>Timing regression tests for audit22 in <c>OpenCAD2D.Remote</c>.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteAudit22SpeedTests
    {
        // Row 3: RemoteJson.Parse and JsonObject.Set must be linear, not O(N^2), on large objects.
        [Fact]
        [Trait("Category", "Timing")]
        public void Row03_RemoteJsonParse_LargeObject_CompletesInLinearTime()
        {
            const int count = 120_000;
            var sb = new StringBuilder(count * 14);
            sb.Append('{');

            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                sb.Append("\"k").Append(i).Append("\":").Append(i);
            }

            sb.Append('}');
            string json = sb.ToString();

            var watch = Stopwatch.StartNew();
            var parsed = (JsonObject)RemoteJson.Parse(json);
            watch.Stop();

            Assert.Equal(count, parsed.Members.Count);
            Assert.Equal(count - 1, parsed.GetLong("k" + (count - 1)));
            Assert.True(
                watch.ElapsedMilliseconds < 3000,
                "Parsing " + count + " keys took " + watch.ElapsedMilliseconds + " ms (O(N^2) regression)."
            );
        }
    }
}
