using System;
using System.IO;
using System.Linq;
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
    public sealed class RemoteHostDclDialogTests : IDisposable
    {
        private const string Busy = "OpenCAD2D is busy: a dialog is open in the app. Close it and try again.";

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Runs the client's work on a thread of its own while the window's thread pumps, as the app's does; a hang ends in a few
        // seconds, not never.
        private static T Client<T>(Func<T> work, Action onWindowThread = null, int seconds = 8)
        {
            Task<T> sent = Task.Run(work);
            var frame = new DispatcherFrame();
            sent.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
            DispatcherTimer timeout = new DispatcherTimer(
                TimeSpan.FromSeconds(seconds),
                DispatcherPriority.Normal,
                (s, e) => frame.Continue = false,
                Dispatcher.CurrentDispatcher
            );

            if (onWindowThread != null)
            {
                var once = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher.CurrentDispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(150),
                };
                once.Tick += (s, e) =>
                {
                    once.Stop();
                    onWindowThread();
                };
                once.Start();
            }

            Dispatcher.PushFrame(frame);
            timeout.Stop();
            Assert.True(sent.IsCompleted, "the client's request did not come back");
            return sent.Result;
        }

        private (MainViewModel Model, CadAppRemoteHost Host, CadRemoteServer Server, string Files) Serve()
        {
            string a = _folder.Write("a.dxf", new DxfDatabase("AC1027"));
            var model = new MainViewModel();
            Assert.True(model.Open(a));
            var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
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
        public void ACommandRunningWhenADclDialogComesUp_KeepsItsDeadline_AndAnswersThatItIsNotDone()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var (model, _, server, files) = Serve();

                using (server)
                using (CadApplication app = Client(() => new CadApplication(CadApplication.GetRunning(files).Single())))
                {
                    DateTime start = DateTime.UtcNow;

                    // LINE waits for its first point; 150 ms in, a dialog is up: the run's polls go on and its 600 ms end it.
                    CadRemoteCommandResult result = Client(
                        () => app.Documents.First().SendCommand("LINE\n", TimeSpan.FromMilliseconds(600)),
                        () => model.Session.Lisp.RunningDialogs = 1
                    );

                    Assert.False(result.Completed);
                    Assert.True(DateTime.UtcNow - start < TimeSpan.FromSeconds(6), "took " + (DateTime.UtcNow - start));
                    model.Session.Lisp.RunningDialogs = 0;
                }
            });
        }

        [Fact]
        public void ARequestWaitingForTheLock_WhenADclDialogComesUp_IsRefusedToo_AndDoesNotRunWhenTheFirstLetsGo()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var (model, _, server, files) = Serve();

                using (server)
                using (
                    CadApplication first = Client(() => new CadApplication(CadApplication.GetRunning(files).Single()))
                )
                using (
                    CadApplication second = Client(() => new CadApplication(CadApplication.GetRunning(files).Single()))
                )
                {
                    int before = model.Document.EntityCount;
                    CadRemoteDocument drawing = Client(() => second.Documents.First());

                    // The first request holds the lock for 600 ms (a LINE that waits for its point); the second waits for it, and
                    // 150 ms in a dialog is up.
                    CadRemoteException refused = Client(
                        () =>
                        {
                            Task holding = Task.Run(() =>
                                first.Documents.First().SendCommand("LINE\n", TimeSpan.FromMilliseconds(600))
                            );
                            System.Threading.Thread.Sleep(60);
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
                            holding.Wait();
                            return caught;
                        },
                        () => model.Session.Lisp.RunningDialogs = 1
                    );

                    Assert.Equal(Busy, refused.Message);
                    model.Session.Lisp.RunningDialogs = 0;
                    Assert.Equal(before, model.Document.EntityCount);
                }
            });
        }
    }
}
