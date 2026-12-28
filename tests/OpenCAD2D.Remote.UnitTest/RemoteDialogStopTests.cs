using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Two programs: the question whether a dialog is up, which a request of the second asks while the first one's work waits in
    /// a dialog, leaves the first one's work stoppable by its client going away.
    /// </summary>
    public class RemoteDialogStopTests
    {
        // The window's thread: one thread does the work handed to it, and a dialog up in it (Pump) does what is handed over
        // meanwhile, as a modal loop does.
        private sealed class Window : ICadRemoteDispatcher, IDisposable
        {
            private readonly BlockingCollection<Action> _queue = new BlockingCollection<Action>();
            private readonly Thread _thread;

            public Window()
            {
                _thread = new Thread(() =>
                {
                    foreach (Action work in _queue.GetConsumingEnumerable())
                    {
                        work();
                    }
                })
                {
                    IsBackground = true,
                };
                _thread.Start();
            }

            public void Invoke(Action action)
            {
                Exception failed = null;
                using (var done = new ManualResetEventSlim())
                {
                    _queue.Add(() =>
                    {
                        try
                        {
                            action();
                        }
                        catch (Exception ex)
                        {
                            failed = ex;
                        }

                        done.Set();
                    });
                    done.Wait();
                }

                if (failed != null)
                {
                    ExceptionDispatchInfo.Capture(failed).Throw();
                }
            }

            public void Pump(Func<bool> until)
            {
                while (!until())
                {
                    if (_queue.TryTake(out Action work, 20))
                    {
                        work();
                    }
                }
            }

            public void Dispose() => _queue.CompleteAdding();
        }

        private sealed class DialogHost : ICadRemoteHost, ICadRemoteDialogs
        {
            public readonly TestHost Inner = new TestHost();

            // What runs where the first program's text is typed: a dialog the routine shows.
            public Action Dialog;
            public volatile bool DialogUp;

            public bool IsDialogUp => DialogUp;

            public string Title => Inner.Title;

            public IReadOnlyList<CadDocument> Documents => Inner.Documents;

            public CadDocument ActiveDocument => Inner.ActiveDocument;

            public CadDocument Open(string path) => Inner.Open(path);

            public CadDocument New(string template) => Inner.New(template);

            public void Activate(CadDocument document) => Inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => Inner.SessionOf(document);

            public void Type(CadDocument document, string line)
            {
                Action dialog = Dialog;
                Dialog = null;
                dialog?.Invoke();
                Inner.Type(document, line);
            }

            public void Save(CadDocument document) => Inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                Inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => Inner.Close(document);
        }

        [Fact]
        public void ASecondProgramsRequestWhileADialogIsUp_LeavesTheFirstOnesWorkStoppable()
        {
            using (var harness = new Harness())
            using (var window = new Window())
            {
                var host = new DialogHost();
                host.Inner.Add(CadDocument.From(new DxfDatabase("AC1027"), "A-101.dxf"));
                var server = new CadRemoteServer(host, window, harness.Folder, "two");
                server.Start();

                try
                {
                    using (var one = new CadApplication(harness.Folder))
                    using (var two = new CadApplication(harness.Folder))
                    {
                        CadRemoteDocument first = one.Documents.Single();
                        Assert.Single(two.Documents);
                        Func<bool> before = null;
                        Func<bool> after = null;
                        host.Dialog = () =>
                        {
                            before = CadProgress.StopAsked;
                            host.DialogUp = true;
                            Task asked = Task.Run(() =>
                                Assert.Throws<CadRemoteException>(() => two.Documents.ToList())
                            );
                            window.Pump(() => asked.IsCompleted);
                            asked.GetAwaiter().GetResult();
                            host.DialogUp = false;
                            after = CadProgress.StopAsked;
                        };

                        first.SendCommand("LINE 0,0 1,1\n\n");

                        Assert.NotNull(before);
                        Assert.Same(before, after);
                    }
                }
                finally
                {
                    server.Dispose();
                }
            }
        }

        private sealed class Heard : IProgress<double>
        {
            private readonly Action _told;

            public Heard(Action told) => _told = told;

            public void Report(double value) => _told();
        }

        // The app asks its window's thread whether a dialog is up before a request takes its turn, and that question waits
        // there for the first program's work: the second one then takes the turn without having looked at its cancel.
        [Fact]
        public async Task ACommandCancelledWhileItWaitsForAnotherProgramsWork_IsNotRun()
        {
            using (var harness = new Harness())
            using (var window = new Window())
            using (var cancel = new CancellationTokenSource())
            using (var working = new ManualResetEventSlim())
            {
                var database = new DxfDatabase("AC1027");

                for (int i = 0; i < 20000; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                }

                var host = new DialogHost();
                CadDocument document = host.Inner.Add(CadDocument.From(database, "A-101.dxf"));
                CadCommandSession session = host.SessionOf(document);
                int now = 0;
                int unheard = 0;
                int heard = 0;
                session.Progress.Clock = () => now += 100;
                session.Progress.CancelPoll = () =>
                {
                    // Held until its own program has heard of the work, however late on a busy machine, and 2 seconds more, in
                    // which the second one waits and gives up.
                    if (
                        working.IsSet
                            ? Interlocked.Increment(ref heard) <= 20
                            : Interlocked.Increment(ref unheard) <= 300
                    )
                    {
                        Thread.Sleep(100);
                    }

                    return false;
                };
                var server = new CadRemoteServer(host, window, harness.Folder, "turn");
                server.Start();

                try
                {
                    using (var one = new CadApplication(harness.Folder))
                    using (var two = new CadApplication(harness.Folder))
                    {
                        CadRemoteDocument first = one.Documents.Single();
                        CadRemoteDocument second = two.Documents.Single();
                        Task audit = Task.Run(() =>
                            one.Watched(() => first.Audit(), new Heard(working.Set), CancellationToken.None)
                        );
                        Assert.True(working.Wait(30000));
                        cancel.CancelAfter(300);

                        Assert.ThrowsAny<OperationCanceledException>(() =>
                            two.Watched(() => second.SendCommand("LINE 0,0 1,1\n\n"), null, cancel.Token)
                        );
                        await audit;
                    }

                    Assert.Equal(20000, document.Database.ModelSpace.Count());
                    Assert.False(document.IsModified);
                }
                finally
                {
                    server.Dispose();
                }
            }
        }
    }
}
