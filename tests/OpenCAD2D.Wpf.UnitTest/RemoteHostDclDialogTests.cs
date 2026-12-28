using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Work sent from another thread (the Remote channel's, the MCP's, a Python tool's) while a DCL dialog is up: the dialog is
    /// modal to the whole app, so a new request is refused at once, "busy", where a save is waited for; a command already
    /// running keeps its own deadline, and the host itself holds nothing back (a run's polls pass through it).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class RemoteHostDclDialogTests : IDisposable
    {
        private const string Busy = "OpenCAD2D is busy: a dialog is open in the app. Close it and try again.";

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static T Client<T>(
            Func<T> work,
            Func<bool> when = null,
            Action onWindowThread = null,
            int seconds = PythonWindowKit.GiveUpSeconds
        ) => WpfTestSync.RunClient(work, when, onWindowThread, seconds);

        // Forwards to CadAppRemoteHost while letting a test observe when CadRemoteServer checks IsDialogUp on the STA thread.
        private sealed class ObservingHost
            : ICadRemoteHost,
                ICadRemoteDialogs,
                ICadRemoteDispatcher,
                ICadRemoteOwnerThread
        {
            private readonly CadAppRemoteHost _inner;

            public ObservingHost(CadAppRemoteHost inner) => _inner = inner;

            public Action OnDialogCheck { get; set; }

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

            public void Invoke(Action action) => _inner.Invoke(action);

            public bool IsOwnerThread() => _inner.IsOwnerThread();

            public bool IsDialogUp
            {
                get
                {
                    OnDialogCheck?.Invoke();
                    return _inner.IsDialogUp;
                }
            }
        }

        private (MainViewModel Model, ObservingHost Host, CadRemoteServer Server, string Files) Serve()
        {
            string a = _folder.Write("a.dxf", new DxfDatabase("AC1027"));
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            var host = new ObservingHost(new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher));
            string files = Path.Combine(_folder.FullPath, "remote");
            var server = new CadRemoteServer(host, host, files, "dcl-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            server.Start();
            return (model, host, server, files);
        }

        [Fact]
        public void TheHostItself_HoldsNoWorkBackWhileADclDialogIsUp_ForARunsPollsPassThroughIt()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);

                // A routine waits in start_dialog: the interpreter counts the dialog from before its window opens to after it closes.
                model.Session.Lisp.RunningDialogs = 1;
                Assert.True(model.IsDclDialogUp);
                Assert.True(host.IsDialogUp);
                bool ran = false;

                Client(() =>
                {
                    host.Invoke(() => ran = true);
                    return 0;
                });

                Assert.True(ran);
                model.Session.Lisp.RunningDialogs = 0;
                Assert.False(host.IsDialogUp);
            });
        }

        [Fact]
        public void ANewRequestWhileADclDialogIsUp_IsRefusedAtOnce_AndWorksOnceTheDialogIsClosed()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var (model, _, server, files) = Serve();

                using (server)
                using (CadApplication app = Client(() => new CadApplication(CadApplication.GetRunning(files).Single())))
                {
                    model.Session.Lisp.RunningDialogs = 1;

                    CadRemoteException refused = Client(() =>
                        Assert.Throws<CadRemoteException>(() => app.Documents.Count())
                    );

                    Assert.Equal(Busy, refused.Message);

                    model.Session.Lisp.RunningDialogs = 0;
                    Assert.Equal(1, Client(() => app.Documents.Count()));
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ACommandRunningWhenADclDialogComesUp_KeepsItsDeadline_AndAnswersThatItIsNotDone()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var (model, _, server, files) = Serve();

                using (server)
                using (CadApplication app = Client(() => new CadApplication(CadApplication.GetRunning(files).Single())))
                {
                    var watch = Stopwatch.StartNew();

                    // LINE waits for its first point; once LINE is running, a dialog comes up: the run's polls go on and its 600 ms end it.
                    CadRemoteCommandResult result = Client(
                        () => app.Documents.First().SendCommand("LINE\n", TimeSpan.FromMilliseconds(600)),
                        () => model.Session.IsRunning,
                        () => model.Session.Lisp.RunningDialogs = 1
                    );

                    Assert.False(result.Completed);
                    Assert.True(watch.Elapsed < TimeSpan.FromSeconds(6), "took " + watch.Elapsed);
                    model.Session.Lisp.RunningDialogs = 0;
                }
            });
        }

        [Fact]
        public void ARequestWaitingForTheLock_WhenADclDialogComesUp_IsRefusedToo_AndDoesNotRunWhenTheFirstLetsGo()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var (model, host, server, files) = Serve();

                using (server)
                using (
                    CadApplication first = Client(() => new CadApplication(CadApplication.GetRunning(files).Single()))
                )
                using (
                    CadApplication second = Client(() => new CadApplication(CadApplication.GetRunning(files).Single()))
                )
                using (var lineStarted = new ManualResetEventSlim(false))
                {
                    int before = model.Document.EntityCount;
                    CadRemoteDocument firstDrawing = Client(() => first.Documents.First());
                    CadRemoteDocument drawing = Client(() => second.Documents.First());
                    int checksWhileHolding = 0;

                    // Check #1 after LINE starts is second's initial pre-lock check; check #2 is inside the server's
                    // wait-for-lock loop, guaranteeing second is actively waiting for the lock when the dialog comes up.
                    host.OnDialogCheck = () =>
                    {
                        if (lineStarted.IsSet && ++checksWhileHolding == 2)
                        {
                            model.Session.Lisp.RunningDialogs = 1;
                        }
                    };

                    CadRemoteException refused = Client(
                        () =>
                        {
                            Task holding = OwnThread.Run(() =>
                                firstDrawing.SendCommand("LINE\n", TimeSpan.FromSeconds(15))
                            );
                            Assert.True(lineStarted.Wait(WpfTestSync.GenerousTimeout), "LINE did not start.");
                            CadRemoteException caught = Assert.Throws<CadRemoteException>(() =>
                            {
                                drawing.Insert(
                                    new DxfLine(
                                        new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                                        new GeometryHelper.Geometry.GeoPoint3(5, 5, 0)
                                    )
                                );
                                drawing.CommitChanges();
                            });
                            Assert.False(holding.IsCompleted);
                            host.Invoke(() => model.Session.Escape());
                            Assert.True(holding.Wait(WpfTestSync.GenerousTimeout), "holding command did not end.");
                            return caught;
                        },
                        () => model.Session.IsRunning,
                        () => lineStarted.Set()
                    );

                    Assert.Equal(Busy, refused.Message);
                    model.Session.Lisp.RunningDialogs = 0;
                    Assert.Equal(before, model.Document.EntityCount);
                }
            });
        }
    }
}
