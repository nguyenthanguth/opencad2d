using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Regression tests for <see cref="CadRemoteServer"/> findings from audit22
    /// (rows 2, 11, 12, 13, 14, 15, 16, 17, 32, 33, 34, 35, 36, 37).
    /// </summary>
    public class RemoteAudit22ServerTests
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
        private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        private static string ShortPath(string path)
        {
            var buffer = new StringBuilder(520);
            return GetShortPathName(path, buffer, (uint)buffer.Capacity) > 0 ? buffer.ToString() : path;
        }

        private static DxfDatabase OneLineDatabase(string version = "AC1027")
        {
            var db = new DxfDatabase(version);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            return db;
        }

        private static async Task<bool> WaitUntil(
            Func<bool> condition,
            int timeoutMs = RemoteChannelTests.WaitTimeoutMs
        )
        {
            var wait = Stopwatch.StartNew();

            while (!condition() && wait.ElapsedMilliseconds < timeoutMs)
            {
                await Task.Delay(10);
            }

            return condition();
        }

        private static void AssertRefused(Action action, string expectedSubstring = null)
        {
            CadRemoteException refused = Assert.Throws<CadRemoteException>(action);
            Assert.DoesNotContain("could not do the request", refused.Message, StringComparison.Ordinal);

            if (expectedSubstring != null)
            {
                Assert.Contains(expectedSubstring, refused.Message, StringComparison.Ordinal);
            }
        }

        private static void CreateJunction(string linkPath, string targetPath)
        {
            var start = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c mklink /J \"" + linkPath + "\" \"" + targetPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using (Process process = Process.Start(start))
            {
                process.WaitForExit(15000);
                Assert.Equal(0, process.ExitCode);
            }
        }

        // ---- Row 2: SaveAs open-drawing collision and extended/device paths ------------------------------------------

        [Fact]
        public void Row2_SaveAs_RefusesOtherOpenDrawingAliases_AndInvalidPrefixedPaths()
        {
            using (var harness = new Harness())
            {
                string real = Path.Combine(harness.Folder, "A long folder name");
                string junc = Path.Combine(harness.Folder, "junc");
                Directory.CreateDirectory(real);
                CreateJunction(junc, real);

                try
                {
                    string fileA = Path.Combine(real, "first drawing of the plate.dxf");
                    string fileB = Path.Combine(real, "second drawing of the plate.dxf");
                    CadDocument.From(OneLineDatabase()).SaveAs(fileA);
                    CadDocument.From(OneLineDatabase()).SaveAs(fileB);

                    CadDocument docA = CadDocument.Open(fileA);
                    CadDocument docB = CadDocument.Open(fileB);
                    docB.Database.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(99, 99, 0))
                    );

                    var host = new TestHost();
                    host.Add(docA);
                    host.Add(docB);
                    harness.Serve(host);
                    CadApplication app = harness.Connect();
                    CadRemoteDocument remoteB = app.Documents.Single(d => d.IsActive);

                    byte[] bytesABefore = File.ReadAllBytes(fileA);
                    string shortA = ShortPath(fileA);
                    string[] otherAliases =
                    {
                        fileA,
                        @"\\?\" + fileA,
                        @"\\.\" + fileA,
                        @"\\?\" + shortA,
                        @"\\.\" + shortA,
                        Path.Combine(junc, "first drawing of the plate.dxf"),
                        @"\\?\" + Path.Combine(junc, "first drawing of the plate.dxf"),
                    };

                    foreach (string alias in otherAliases)
                    {
                        AssertRefused(
                            () =>
                                app.Connection.Request(
                                    new JsonObject()
                                        .Set("op", RemoteOps.SaveAs)
                                        .Set("doc", (long)remoteB.Id)
                                        .Set("path", alias)
                                ),
                            "open in the app"
                        );
                        Assert.Equal(bytesABefore, File.ReadAllBytes(fileA));
                    }

                    string[] invalidPaths =
                    {
                        @"\\.\PhysicalDrive0.dxf",
                        @"\\?\GLOBALROOT\Device\HarddiskVolume1\x.dxf",
                        @"\\?\" + real + @"\..\escape.dxf",
                        @"\\localhost\only-server.dxf",
                        @"\\.\UNC\s\sh\..\..\a.dxf",
                    };

                    foreach (string bad in invalidPaths)
                    {
                        AssertRefused(() =>
                            app.Connection.Request(
                                new JsonObject()
                                    .Set("op", RemoteOps.SaveAs)
                                    .Set("doc", (long)remoteB.Id)
                                    .Set("path", bad)
                            )
                        );
                    }

                    // Saving over the drawing's own file and saving as a .dwt template both succeed.
                    remoteB.SaveAs(fileB);
                    Assert.Equal(fileB, remoteB.Path);

                    string templatePath = Path.Combine(real, "sheet.dwt");
                    remoteB.SaveAs(templatePath);
                    Assert.True(File.Exists(templatePath));
                    Assert.Equal(templatePath, remoteB.Path);
                }
                finally
                {
                    if (Directory.Exists(junc))
                    {
                        Directory.Delete(junc);
                    }
                }
            }
        }

        // ---- Row 11: shareless UNC, \\.\UNC\..\.. escape, and Export empty-folder cleanup ----------------------------

        [Fact]
        public void Row11_OutputTarget_RefusesSharelessUncAndEscapedDeviceUnc_AndExportCleansEmptyFolderOnWriteError()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(OneLineDatabase(), "A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();

                AssertRefused(
                    () =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.Export)
                                .Set("doc", (long)remote.Id)
                                .Set("what", "json")
                                .Set("path", @"\\localhost\out.json")
                        ),
                    "Give a full path"
                );

                AssertRefused(
                    () =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.SaveCopy)
                                .Set("doc", (long)remote.Id)
                                .Set("format", "dxf")
                                .Set("path", @"\\.\UNC\s\sh\..\..\a.dxf")
                        ),
                    "Give a full path"
                );

                // A brand-new nested folder whose file write fails (filename over 255 characters) must leave no empty folders.
                string newRoot = Path.Combine(harness.Folder, "export-clean");
                string badFile = @"\\?\" + Path.Combine(newRoot, "nested", new string('x', 260) + ".json");
                CadRemoteException writeError = Assert.Throws<CadRemoteException>(() =>
                    remote.ExportToFile("json", null, 0.001, badFile, true)
                );
                Assert.DoesNotContain("could not do the request", writeError.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("is not valid", writeError.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("could not be created", writeError.Message, StringComparison.Ordinal);
                Assert.False(Directory.Exists(newRoot));
            }
        }

        // ---- Row 12: NoteActivated / NoteTitleChanged before Start or after Stop -------------------------------------

        [Fact]
        public void Row12_NoteActivatedAndNoteTitleChanged_DoNotWriteInstanceFileBeforeStartOrAfterStop()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost { Title = "Before" };
                string instance = Guid.NewGuid().ToString("N").Substring(0, 8);
                string file = Path.Combine(
                    harness.Folder,
                    RemoteInstance.FileName(Process.GetCurrentProcess().Id, instance)
                );
                var server = new CadRemoteServer(host, new InlineDispatcher(host.Gate), harness.Folder, instance);

                try
                {
                    server.NoteActivated();
                    server.NoteTitleChanged();
                    Assert.False(File.Exists(file));

                    server.Start();
                    Assert.True(File.Exists(file));

                    server.Stop();
                    Assert.False(File.Exists(file));

                    host.Title = "AfterStop";
                    server.NoteTitleChanged();
                    server.NoteActivated();
                    Assert.False(File.Exists(file));
                }
                finally
                {
                    server.Dispose();
                }
            }
        }

        // ---- Row 13: Commit offset(eraseSource)+edit, modify+offset, modifyLayer(locked)+edit ------------------------

        [Fact]
        public void Row13_Commit_RefusesConflictingOffsetEraseModifyAndLayerLock_WithoutApplyingAnything()
        {
            using (var harness = new Harness())
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Steel" };
                db.ModelSpace.AppendEntity(line);
                string handle = line.Handle;

                var host = new TestHost();
                CadDocument doc = host.Add(CadDocument.From(db, "A-101.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();
                string start = doc.Database.ToText();

                // 1. offset(eraseSource: true) followed by transform(move) on the same handle must be refused, not NRE.
                AssertRefused(
                    () =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.Commit)
                                .Set("doc", (long)remote.Id)
                                .Set("fragment", string.Empty)
                                .Set(
                                    "operations",
                                    new JsonArray(
                                        new object[]
                                        {
                                            new JsonObject()
                                                .Set("op", "offset")
                                                .Set("handle", handle)
                                                .Set("distance", 5.0)
                                                .Set("x", 50.0)
                                                .Set("y", 10.0)
                                                .Set("eraseSource", true),
                                            new JsonObject()
                                                .Set("op", "transform")
                                                .Set("how", "move")
                                                .Set("handles", new JsonArray(new object[] { handle }))
                                                .Set("dx", 10.0)
                                                .Set("dy", 0.0),
                                        }
                                    )
                                )
                        ),
                    "erased"
                );
                Assert.Equal(start, doc.Database.ToText());

                // 2. modify + offset on the same handle must be refused instead of offsetting stale pre-modify geometry.
                var frag = new DxfDatabase("AC1027");
                var replacement = new DxfDBText
                {
                    TextString = "CHANGED",
                    Height = 5.0,
                    Position = new GeoPoint3(0, 0, 0),
                };
                frag.ModelSpace.AppendEntity(replacement);
                AssertRefused(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.Commit)
                            .Set("doc", (long)remote.Id)
                            .Set("fragment", frag.ToText())
                            .Set(
                                "operations",
                                new JsonArray(
                                    new object[]
                                    {
                                        new JsonObject()
                                            .Set("op", "modify")
                                            .Set("handle", handle)
                                            .Set("ref", replacement.Handle),
                                        new JsonObject()
                                            .Set("op", "offset")
                                            .Set("handle", handle)
                                            .Set("distance", 5.0)
                                            .Set("x", 50.0)
                                            .Set("y", 10.0),
                                    }
                                )
                            )
                    )
                );
                Assert.Equal(start, doc.Database.ToText());

                // 3. modifyLayer(locked: true) + transform on an entity on that layer must be refused.
                AssertRefused(
                    () =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.Commit)
                                .Set("doc", (long)remote.Id)
                                .Set("fragment", string.Empty)
                                .Set(
                                    "operations",
                                    new JsonArray(
                                        new object[]
                                        {
                                            new JsonObject()
                                                .Set("op", "modifyLayer")
                                                .Set(
                                                    "layer",
                                                    new JsonObject()
                                                        .Set("name", "Steel")
                                                        .Set("locked", true)
                                                        .Set("colorIndex", 1L)
                                                ),
                                            new JsonObject()
                                                .Set("op", "transform")
                                                .Set("how", "move")
                                                .Set("handles", new JsonArray(new object[] { handle }))
                                                .Set("dx", 10.0)
                                                .Set("dy", 0.0),
                                        }
                                    )
                                )
                        ),
                    "locked layer Steel"
                );
                Assert.Equal(start, doc.Database.ToText());
            }
        }

        // ---- Row 14: Layer colorIndex, trueColor, and lineWeight validation ------------------------------------------

        [Fact]
        public void Row14_Commit_RefusesInvalidLayerColorIndexTrueColorAndLineWeight()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument modern = host.Add(CadDocument.From(OneLineDatabase("AC1027"), "modern.dxf"));
                CadDocument oldDoc = host.Add(CadDocument.From(OneLineDatabase("AC1015"), "r2000.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remoteModern = app.Documents.Get("modern.dxf");
                CadRemoteDocument remoteOld = app.Documents.Get("r2000.dxf");

                JsonObject[] invalidAdds =
                {
                    new JsonObject().Set("name", "L1").Set("colorIndex", 65537L),
                    new JsonObject().Set("name", "L2").Set("colorIndex", 0L),
                    new JsonObject().Set("name", "L3").Set("colorIndex", 256L),
                    new JsonObject().Set("name", "L4").Set("colorIndex", -5L),
                    new JsonObject().Set("name", "L5").Set("colorIndex", "red"),
                    new JsonObject().Set("name", "L6").Set("trueColor", "red"),
                    new JsonObject().Set("name", "L7").Set("trueColor", -1L),
                    new JsonObject().Set("name", "L8").Set("trueColor", 0x1000000L),
                    new JsonObject().Set("name", "L9").Set("lineWeight", 9999L),
                    new JsonObject().Set("name", "L10").Set("lineWeight", (long)DxfLineWeight.ByLayer),
                    new JsonObject().Set("name", "L11").Set("lineWeight", (long)DxfLineWeight.ByBlock),
                    new JsonObject().Set("name", "L12").Set("lineWeight", "thick"),
                };

                foreach (JsonObject layer in invalidAdds)
                {
                    AssertRefused(() =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.Commit)
                                .Set("doc", (long)remoteModern.Id)
                                .Set("fragment", string.Empty)
                                .Set(
                                    "operations",
                                    new JsonArray(
                                        new object[] { new JsonObject().Set("op", "addLayer").Set("layer", layer) }
                                    )
                                )
                        )
                    );
                }

                // True color on a drawing older than AutoCAD 2004 (AC1018) must be refused.
                AssertRefused(
                    () =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.Commit)
                                .Set("doc", (long)remoteOld.Id)
                                .Set("fragment", string.Empty)
                                .Set(
                                    "operations",
                                    new JsonArray(
                                        new object[]
                                        {
                                            new JsonObject()
                                                .Set("op", "addLayer")
                                                .Set(
                                                    "layer",
                                                    new JsonObject().Set("name", "TC").Set("trueColor", 0x112233L)
                                                ),
                                        }
                                    )
                                )
                        ),
                    "AutoCAD 2004"
                );

                // Invalid trueColor on modifyLayer must leave layer "0" untouched.
                AssertRefused(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.Commit)
                            .Set("doc", (long)remoteModern.Id)
                            .Set("fragment", string.Empty)
                            .Set(
                                "operations",
                                new JsonArray(
                                    new object[]
                                    {
                                        new JsonObject()
                                            .Set("op", "modifyLayer")
                                            .Set("layer", new JsonObject().Set("name", "0").Set("trueColor", "red")),
                                    }
                                )
                            )
                    )
                );

                Assert.Null(modern.Database.LayerTable["0"].TrueColor);
                Assert.False(modern.Database.LayerTable.Has("L1"));
                Assert.False(oldDoc.Database.LayerTable.Has("TC"));
            }
        }

        [Fact]
        public void Row14_ModifyLayer_PreservesUnchangedNonStandardLineWeight_AndRefusesChangedInvalidWeight()
        {
            using (var harness = new Harness())
            {
                var source = OneLineDatabase("AC1027");
                source.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = "Foreign",
                        ColorIndex = 3,
                        LineWeight = DxfLineWeight.LineWeight030,
                    }
                );
                // Replace Foreign's group 370 (30) with a non-standard value (7) from third-party DXF software.
                string dxf = source.ToText().Replace("370\r\n30\r\n", "370\r\n7\r\n").Replace("370\n30\n", "370\n7\n");
                DxfDatabase parsed = DxfDatabase.Parse(dxf);
                Assert.Equal((DxfLineWeight)7, parsed.LayerTable["Foreign"].LineWeight);

                var host = new TestHost();
                CadDocument doc = host.Add(CadDocument.From(parsed, "foreign.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();

                CadRemoteLayer foreign = remote.Layers.Single(l => l.Name == "Foreign");
                Assert.Equal((DxfLineWeight)7, foreign.LineWeight);
                foreign.IsLocked = true;
                remote.ModifyLayer(foreign);
                remote.CommitChanges();

                Assert.True(doc.Database.LayerTable["Foreign"].IsLocked);
                Assert.Equal((DxfLineWeight)7, doc.Database.LayerTable["Foreign"].LineWeight);

                // Changing to a different invalid lineweight is still refused.
                AssertRefused(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.Commit)
                            .Set("doc", (long)remote.Id)
                            .Set("fragment", string.Empty)
                            .Set(
                                "operations",
                                new JsonArray(
                                    new object[]
                                    {
                                        new JsonObject()
                                            .Set("op", "modifyLayer")
                                            .Set(
                                                "layer",
                                                new JsonObject().Set("name", "Foreign").Set("lineWeight", 9999L)
                                            ),
                                    }
                                )
                            )
                    )
                );
                Assert.Equal((DxfLineWeight)7, doc.Database.LayerTable["Foreign"].LineWeight);
            }
        }

        // ---- Row 15: Snapshots released on UI close and on server Stop -----------------------------------------------

        [Fact]
        public void Row15_Snapshots_AreReleasedOnUiCloseAndOnServerStop()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument first = host.Add(CadDocument.From(OneLineDatabase(), "first.dxf"));
                CadDocument second = host.Add(CadDocument.From(OneLineDatabase(), "second.dxf"));
                CadRemoteServer server = harness.Serve(host);
                CadApplication app = harness.Connect();

                CadRemoteDocument r1 = app.Documents.Get("first.dxf");
                CadRemoteDocument r2 = app.Documents.Get("second.dxf");
                r1.TakeSnapshot();
                r2.TakeSnapshot();
                Assert.Equal(2, server.SnapshotsKept);

                // User closes first.dxf from the UI (not via remote close), then client sends a normal request.
                host.OnAppThread(() => host.Close(first));
                Assert.Single(app.Documents);
                Assert.Equal(1, server.SnapshotsKept);

                // Stopping the server releases all remaining snapshots.
                server.Stop();
                Assert.Equal(0, server.SnapshotsKept);
                Assert.NotNull(second);
            }
        }

        // ---- Row 16: Pick with missing or null prompt ----------------------------------------------------------------

        [Fact]
        public void Row16_Pick_WithMissingOrNullPrompt_SucceedsInsteadOfFailingAsCancelled()
        {
            using (var prompted = new ManualResetEventSlim(false))
            using (var finished = new ManualResetEventSlim(false))
            {
                var harness = new Harness();
                CadCommandSession session = null;
                EventHandler onPrompt = null;
                Thread worker = null;

                try
                {
                    var host = new TestHost();
                    CadDocument doc = host.Add(CadDocument.From(OneLineDatabase(), "pick.dxf"));
                    session = host.SessionOf(doc);
                    harness.Serve(host);
                    CadApplication app = harness.Connect();
                    CadRemoteDocument remote = app.Documents.Single();

                    onPrompt = (s, e) =>
                    {
                        if (session.IsRunning)
                        {
                            prompted.Set();
                        }
                    };
                    session.PromptChanged += onPrompt;

                    JsonObject answer = null;
                    Exception error = null;

                    // No short server-side timeout (5 s raced with polling under load) and a dedicated thread so
                    // ThreadPool starvation in parallel tests cannot stall the pick request or the wait.
                    worker = new Thread(() =>
                    {
                        try
                        {
                            answer = app.Connection.Request(
                                new JsonObject()
                                    .Set("op", RemoteOps.Pick)
                                    .Set("doc", (long)remote.Id)
                                    .Set("kind", "point")
                                    .Set("timeout", -1L)
                            );
                        }
                        catch (Exception ex)
                        {
                            error = ex;
                        }
                        finally
                        {
                            finished.Set();
                        }
                    })
                    {
                        IsBackground = true,
                    };

                    worker.Start();
                    int ready = WaitHandle.WaitAny(
                        new[] { prompted.WaitHandle, finished.WaitHandle },
                        RemoteChannelTests.WaitTimeoutMs
                    );

                    if (ready == 1 && error != null)
                    {
                        ExceptionDispatchInfo.Capture(error).Throw();
                    }

                    Assert.Equal(0, ready);
                    host.OnAppThread(() => session.FeedLine("10,20"));

                    Assert.True(finished.Wait(RemoteChannelTests.WaitTimeoutMs));

                    if (error != null)
                    {
                        ExceptionDispatchInfo.Capture(error).Throw();
                    }

                    Assert.NotNull(answer);
                    Assert.Equal(10.0, answer.GetDouble("x"), 6);
                    Assert.Equal(20.0, answer.GetDouble("y"), 6);
                }
                finally
                {
                    if (session != null && onPrompt != null)
                    {
                        session.PromptChanged -= onPrompt;
                    }

                    harness.Dispose();

                    if (worker != null && worker.IsAlive)
                    {
                        worker.Join(RemoteChannelTests.WaitTimeoutMs);
                    }
                }
            }
        }

        // ---- Row 17: Malformed DXF fragment in Commit returns Refusal, not internal failure --------------------------

        [Fact]
        public void Row17_Commit_WithMalformedDxfFragment_ReturnsRefusalWithoutRecordingInternalFailure()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(OneLineDatabase(), "bad-dxf.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();

                AssertRefused(
                    () =>
                        app.Connection.Request(
                            new JsonObject()
                                .Set("op", RemoteOps.Commit)
                                .Set("doc", (long)remote.Id)
                                .Set("fragment", "not-a-group-code\nfoo")
                                .Set("operations", new JsonArray())
                        ),
                    "fragment"
                );

                Assert.Empty(app.GetErrors().Requests);
            }
        }

        // ---- Row 32: PublishPdf cleans empty folders on failure & FileInfo.Length errors are Refusal -----------------

        private sealed class FailingOutputHost : ICadRemoteHost, ICadRemoteOutput
        {
            private readonly TestHost _inner = new TestHost();

            public object Gate => _inner.Gate;

            public string Title => _inner.Title;

            public IReadOnlyList<CadDocument> Documents => _inner.Documents;

            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Add(CadDocument document) => _inner.Add(document);

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public void Close(CadDocument document) => _inner.Close(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
                new CadRemotePicture(new byte[] { 1 }, 1, 1);

            // Writes nothing, so measuring the output file's length fails with FileNotFoundException.
            public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) { }

            public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request) =>
                throw new IOException("disk full");

            public IReadOnlyList<CadPlotPage> PublishPdf(
                CadDocument document,
                string path,
                IReadOnlyList<CadRemotePlotRequest> sheets
            )
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                throw new IOException("disk full");
            }
        }

        [Fact]
        public void Row32_PublishPdf_CleansEmptyFolderOnFailure_AndMissingOutputFileLengthIsRefusal()
        {
            using (var harness = new Harness())
            {
                var host = new FailingOutputHost();
                host.Add(CadDocument.From(OneLineDatabase(), "out.dxf"));
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                using (server)
                {
                    CadApplication app = harness.Connect();
                    CadRemoteDocument remote = app.Documents.Single();

                    string newRoot = Path.Combine(harness.Folder, "publish-clean");
                    string pdf = Path.Combine(newRoot, "nested", "sheets.pdf");
                    AssertRefused(
                        () => remote.PublishPdf(pdf, true, new[] { new CadRemotePlotRequest() }),
                        "disk full"
                    );
                    Assert.False(Directory.Exists(newRoot));

                    string svg = Path.Combine(harness.Folder, "missing.svg");
                    AssertRefused(() => remote.ExportSvg(svg, true, new CadRemoteRenderRequest()));
                    Assert.Empty(app.GetErrors().Requests);
                }
            }
        }

        // ---- Row 33: Dispatch preserves original exception type & stack in NoteFailure -------------------------------

        private sealed class ThrowingDiagnosticsHost : ICadRemoteHost, ICadRemoteDiagnostics
        {
            private readonly TestHost _inner = new TestHost();

            public object Gate => _inner.Gate;

            public string Title => _inner.Title;

            public IReadOnlyList<CadDocument> Documents => _inner.Documents;

            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Add(CadDocument document) => _inner.Add(document);

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public void Close(CadDocument document) => _inner.Close(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public string CrashLogPath => null;

            public CadRemotePicture CanvasPicture(int maxSide) => throw new KeyNotFoundException("missing canvas key");
        }

        [Fact]
        public void Row33_Dispatch_PreservesOriginalExceptionTypeInErrors()
        {
            using (var harness = new Harness())
            {
                var host = new ThrowingDiagnosticsHost();
                host.Add(CadDocument.From(OneLineDatabase(), "diag.dxf"));
                var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                using (server)
                {
                    CadApplication app = harness.Connect();
                    Assert.Throws<CadRemoteException>(() => app.GetScreenshot());

                    CadRemoteError recorded = Assert.Single(app.GetErrors(5).Requests);
                    Assert.StartsWith("KeyNotFoundException:", recorded.Head[0], StringComparison.Ordinal);
                }
            }
        }

        // ---- Row 34: Make refusal has no trailing \r -----------------------------------------------------------------

        [Fact]
        public void Row34_Make_RefusalHasNoTrailingCarriageReturn()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(OneLineDatabase(), "make.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.Make)
                            .Set("doc", (long)remote.Id)
                            .Set("what", "unknownMakeKind")
                            .Set("args", new JsonObject())
                    )
                );

                Assert.False(refused.Message.EndsWith("\r", StringComparison.Ordinal));
                Assert.DoesNotContain("\r", refused.Message, StringComparison.Ordinal);
            }
        }

        // ---- Row 35: Tools Start sets title before starting listener -------------------------------------------------

        private sealed class SlowTitleHost : ICadRemoteHost
        {
            private readonly TestHost _inner = new TestHost();
            private readonly ManualResetEventSlim _entered = new ManualResetEventSlim(false);
            private readonly ManualResetEventSlim _release = new ManualResetEventSlim(false);
            private int _reads;

            public object Gate => _inner.Gate;

            public ManualResetEventSlim Entered => _entered;

            public ManualResetEventSlim Release => _release;

            public string Title
            {
                get
                {
                    if (Interlocked.Increment(ref _reads) == 1)
                    {
                        _entered.Set();
                        _release.Wait(RemoteChannelTests.WaitTimeoutMs);
                    }

                    return "Ready Title";
                }
            }

            public IReadOnlyList<CadDocument> Documents => _inner.Documents;

            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Add(CadDocument document) => _inner.Add(document);

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public void Close(CadDocument document) => _inner.Close(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);
        }

        [Fact]
        public async Task Row35_ToolsServerStart_SetsTitleBeforeListenerAcceptsClients()
        {
            using (var harness = new Harness())
            {
                var host = new SlowTitleHost();
                var tools = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Gate),
                    Guid.NewGuid().ToString("N").Substring(0, 8),
                    true
                );
                string token = tools.IssueToken();

                try
                {
                    Task starting = OwnThread.Run(() => tools.Start());
                    Assert.True(host.Entered.Wait(RemoteChannelTests.WaitTimeoutMs));

                    // While Start is still inside reading Title, the listener must not be running or accepting clients yet.
                    Assert.False(tools.IsRunning);

                    using (var probe = new NamedPipeClientStream(".", tools.PipeName, PipeDirection.InOut))
                    {
                        Assert.Throws<TimeoutException>(() => probe.Connect(0));
                    }

                    host.Release.Set();
                    Assert.Same(starting, await Task.WhenAny(starting, Task.Delay(RemoteChannelTests.WaitTimeoutMs)));
                    await starting;

                    using (var client = new CadApplication(tools.PipeName, token))
                    {
                        string title = client
                            .Connection.Request(new JsonObject().Set("op", RemoteOps.Hello))
                            .GetString("title");
                        Assert.Equal("Ready Title", title);
                    }
                }
                finally
                {
                    host.Release.Set();
                    tools.Dispose();
                }
            }
        }

        // ---- Row 36: ToolRun End/Fail/Cancel unwind partial AutoLISP expression --------------------------------------

        [Fact]
        public async Task Row36_ToolRun_CancelAndEnd_UnwindPartialLispExpression()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument doc = host.Add(CadDocument.From(OneLineDatabase(), "lisp-run.dxf"));
                CadCommandSession session = host.SessionOf(doc);
                CadRemoteServer tools = harness.ServeTools(host);
                string token = tools.IssueToken();

                // 1. Cancel() while an incomplete AutoLISP line "(foo" is open must still end the run and close the undo group.
                CadRemoteToolRun run1 = null;
                CadCommand cmd1 = tools.CreateRunCommand("RUNONE", false, token, r => run1 = r);
                Assert.True(host.OnAppThread(() => session.Begin(cmd1)));
                CadApplication client1 = harness.ConnectTool(tools, token);
                CadRemoteRun joined1 = client1.JoinRun(run1.Id);
                Task ask1 = OwnThread.Run(() =>
                {
                    try
                    {
                        joined1.Ask(CadAskKind.Point, "Pick a point");
                    }
                    catch (CadRemoteException) { }
                });
                Assert.True(await WaitUntil(() => host.OnAppThread(() => run1.Pending != null)));

                Task ask2 = null;

                try
                {
                    host.OnAppThread(() =>
                    {
                        session.FeedLine("(foo");
                        run1.Cancel();
                    });

                    Assert.Same(ask1, await Task.WhenAny(ask1, Task.Delay(RemoteChannelTests.WaitTimeoutMs)));
                    Assert.True(run1.IsEnded);
                    Assert.Equal(CadRemoteToolRunOutcome.Cancelled, run1.Outcome);
                    Assert.False(host.OnAppThread(() => session.IsRunning));
                    Assert.False(host.OnAppThread(() => doc.IsInGroup));

                    // 2. End() while a transparent command + incomplete AutoLISP line "(foo" are active must unwind both and complete.
                    CadRemoteToolRun run2 = null;
                    CadCommand cmd2 = tools.CreateRunCommand("RUNTWO", false, token, r => run2 = r);
                    Assert.True(host.OnAppThread(() => session.Begin(cmd2)));
                    CadApplication client2 = harness.ConnectTool(tools, token);
                    CadRemoteRun joined2 = client2.JoinRun(run2.Id);
                    ask2 = OwnThread.Run(() =>
                    {
                        try
                        {
                            joined2.Ask(CadAskKind.Point, "Pick another point");
                        }
                        catch (CadRemoteException) { }
                    });
                    Assert.True(await WaitUntil(() => host.OnAppThread(() => run2.Pending != null)));

                    host.OnAppThread(() =>
                    {
                        session.FeedLine("'ZOOM");
                        session.FeedLine("(foo");
                    });

                    // End from a second connection carrying the same tool token while ask2 is still waiting.
                    CadApplication client2End = harness.ConnectTool(tools, token);
                    client2End.JoinRun(run2.Id).End();
                    Assert.Same(ask2, await Task.WhenAny(ask2, Task.Delay(RemoteChannelTests.WaitTimeoutMs)));

                    Assert.True(run2.IsEnded);
                    Assert.Equal(CadRemoteToolRunOutcome.Completed, run2.Outcome);
                    Assert.False(host.OnAppThread(() => session.IsRunning));
                    Assert.False(host.OnAppThread(() => doc.IsInGroup));
                }
                finally
                {
                    host.OnAppThread(() =>
                    {
                        for (int i = 0; i < 6; i++)
                        {
                            session.Escape();
                        }
                    });
                    await Task.WhenAny(ask1, Task.Delay(RemoteChannelTests.WaitTimeoutMs));

                    if (ask2 != null)
                    {
                        await Task.WhenAny(ask2, Task.Delay(RemoteChannelTests.WaitTimeoutMs));
                    }
                }
            }
        }

        // ---- Row 37: WriteRecords deduplicates repeated record names in one commit -----------------------------------

        [Fact]
        public void Row37_Commit_Records_DeduplicatesRepeatedTableNames()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument doc = host.Add(CadDocument.From(OneLineDatabase(), "records.dxf"));
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();

                var frag = new DxfDatabase("AC1027");
                frag.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "MyStyle", FileName = "romans.shx" });
                var block = new DxfBlockTableRecord { Name = "B1" };
                frag.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

                app.Connection.Request(
                    new JsonObject()
                        .Set("op", RemoteOps.Commit)
                        .Set("doc", (long)remote.Id)
                        .Set("fragment", frag.ToText())
                        .Set(
                            "operations",
                            new JsonArray(
                                new object[]
                                {
                                    new JsonObject()
                                        .Set("op", "records")
                                        .Set(
                                            "tables",
                                            new JsonObject()
                                                .Set("STYLE", new JsonArray(new object[] { "MyStyle", "MyStyle" }))
                                                .Set("BLOCK", new JsonArray(new object[] { "B1", "b1" }))
                                        ),
                                }
                            )
                        )
                );

                Assert.True(doc.Database.TextStyleTable.Has("MyStyle"));
                Assert.True(doc.Database.BlockTable.Has("B1"));
                CadUndoStep step = doc.NextUndo;
                Assert.NotNull(step);
                Assert.Equal(
                    1,
                    step.Records.Count(r => r.Kind == CadEditRecordKind.TableChanged && r.Property == "New text style")
                );
                Assert.Equal(
                    1,
                    step.Records.Count(r => r.Kind == CadEditRecordKind.TableChanged && r.Property == "New block")
                );
            }
        }
    }
}
