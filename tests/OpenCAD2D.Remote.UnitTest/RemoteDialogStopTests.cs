using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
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
    }
}
