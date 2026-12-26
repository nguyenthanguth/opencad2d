using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using OpenCAD2D.Remote;
using OpenCAD2D.TestSupport;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>OPEN of a damaged DWG asks before it recovers it, and Remote does so only where asked to.</summary>
    public sealed class RecoverDamagedDwgWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string Damaged()
        {
            string path = Path.Combine(_folder.FullPath, "plan.dwg");
            LostDwgMap.Write(path);
            return path;
        }

        [Fact]
        public void OpenAsks_AndNoLeavesNothingOpen()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string path = Damaged();
                string asked = null;
                var model = new MainViewModel
                {
                    AskRecover = line =>
                    {
                        asked = line;
                        return false;
                    },
                };

                Assert.False(model.Open(path));

                Assert.Equal("plan.dwg is damaged and cannot be opened as it is. Recover it?", asked);
                Assert.Null(model.Document);
                Assert.Contains(model.History, m => m.StartsWith("Cannot open plan.dwg: ", StringComparison.Ordinal));
            });
        }

        [Fact]
        public void OpenAsks_AndYesShowsTheRecoveredDrawingOfNoFile()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string path = Damaged();
                byte[] before = File.ReadAllBytes(path);
                var model = new MainViewModel { AskRecover = line => true };

                Assert.True(model.Open(path));

                Assert.Equal("plan.dwg (recovered)", model.Document.Title);
                Assert.False(model.Document.HasFile);
                Assert.Equal(LostDwgMap.Lines, model.Document.EntityCount);
                Assert.Equal(before, File.ReadAllBytes(path));
            });
        }

        [Fact]
        public void OpenWithNoOneToAsk_SaysToUseRecover()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel();

                Assert.False(model.Open(Damaged()));

                Assert.Null(model.Document);
                Assert.Contains("Drawing file is not valid.", model.History);
                Assert.Contains("Use RECOVER to open it.", model.History);
            });
        }

        [Fact]
        public void OpenInTheBackground_RecoversOnAYes()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel { AskRecover = line => true };

                Task<bool> opened = model.OpenAsync(Damaged());
                PumpUntil(() => opened.IsCompleted);

                Assert.True(opened.Result);
                Assert.Equal("plan.dwg (recovered)", model.Document.Title);
            });
        }

        [Fact]
        public void EscWhileRecovering_LeavesNothingOpen()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var recovering = new ManualResetEventSlim(false);
                var model = new MainViewModel
                {
                    AskRecover = line => true,
                    RecoverOpening = (path, stop) =>
                    {
                        recovering.Set();
                        stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
                        stop.ThrowIfCancellationRequested();
                        throw new InvalidOperationException("Not stopped.");
                    },
                };

                Task<bool> opened = model.OpenAsync(Damaged());
                PumpUntil(() => recovering.IsSet);
                Assert.True(model.CancelOpening());
                PumpUntil(() => opened.IsCompleted);

                Assert.False(opened.Result);
                Assert.False(model.IsOpening);
                Assert.Null(model.Document);
            });
        }

        private static void PumpUntil(Func<bool> done)
        {
            DateTime end = DateTime.UtcNow + WpfTestSync.GenerousTimeout;

            while (!done())
            {
                Assert.True(DateTime.UtcNow < end, "Not done in time.");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Thread.Sleep(5);
            }
        }

        [Fact]
        public void Remote_RefusesUnlessAskedToRecover_AndNeverWritesOverTheDamagedFile()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string path = Damaged();
                byte[] before = File.ReadAllBytes(path);
                var model = new MainViewModel { AskRecover = line => throw new InvalidOperationException("Asked.") };
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                string files = Path.Combine(_folder.FullPath, "remote");
                var server = new CadRemoteServer(
                    host,
                    host,
                    files,
                    "rcv-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                using (server)
                {
                    WpfTestSync.RunClient(() =>
                    {
                        using (var app = new CadApplication(CadApplication.GetRunning(files).Single()))
                        {
                            CadRemoteException refused = Assert.Throws<CadRemoteException>(() => app.Open(path));
                            Assert.Equal(
                                "plan.dwg is damaged and was not opened: ask for recover to open what can be read of it.",
                                refused.Message
                            );

                            CadRemoteDocument document = app.Open(path, true);
                            Assert.True(document.Recovery.Found > 0);
                            Assert.NotEmpty(document.Recovery.Messages);

                            refused = Assert.Throws<CadRemoteException>(() => document.SaveAs(path));
                            Assert.Contains("it is not written over", refused.Message, StringComparison.Ordinal);
                            document.SaveAs(Path.Combine(_folder.FullPath, "other.dwg"));
                        }

                        return true;
                    });
                }

                Assert.Equal(before, File.ReadAllBytes(path));
                Assert.True(File.Exists(Path.Combine(_folder.FullPath, "other.dwg")));
            });
        }
    }
}
