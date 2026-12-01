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
    /// Work sent from another thread (Remote, MCP, a Python tool) while a style dialog, BATTMAN or FIND is open is refused, "busy",
    /// as it is while a DCL dialog is up: it would join the dialog's one undo step.
    /// </summary>
    public sealed class DialogsRemoteRefusalTests : IDisposable
    {
        private const string Busy = "OpenCAD2D is busy: a dialog is open in the app. Close it and try again.";

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // Runs the client's work on a thread of its own while the window's thread pumps, as the app's does.
        private static T Client<T>(Func<T> work, int seconds = 8)
        {
            Task<T> sent = Task.Run(work);
            var frame = new DispatcherFrame();
            sent.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
            var timeout = new DispatcherTimer(
                TimeSpan.FromSeconds(seconds),
                DispatcherPriority.Normal,
                (s, e) => frame.Continue = false,
                Dispatcher.CurrentDispatcher
            );
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            Assert.True(sent.IsCompleted, "the client's request did not come back");
            return sent.Result;
        }

        [Fact]
        public void ARequestWhileAStyleDialogIsOpen_IsRefused_AndTheDialogsStepStaysOne()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string a = _folder.Write("a.dxf", new DxfDatabase("AC1027"));
                var model = new MainViewModel();
                Assert.True(model.Open(a));
                CadDocument document = model.Document;
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                string files = Path.Combine(_folder.FullPath, "remote");
                var server = new CadRemoteServer(
                    host,
                    host,
                    files,
                    "dlg-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();
                string before = document.Database.ToText();
                Func<System.Windows.Window, bool?> shown = StyleDialogs.ShowModal;
                EventHandler<string> asks = (s, name) => StyleDialogs.Show(null, model, name);

                using (server)
                using (CadApplication app = Client(() => new CadApplication(CadApplication.GetRunning(files).Single())))
                {
                    Assert.False(host.IsDialogUp);
                    model.StyleDialogRequested += asks;
                    StyleDialogs.ShowModal = window =>
                    {
                        var dialog = (TextStyleViewModel)window.DataContext;
                        dialog.AskName = (title, name) => name;
                        dialog.NewCommand.Execute(null);
                        Assert.True(host.IsDialogUp);

                        CadRemoteException refused = Client(() =>
                            Assert.Throws<CadRemoteException>(() => app.Documents.Count())
                        );
                        Assert.Equal(Busy, refused.Message);

                        dialog.WidthFactor = "0.5";
                        Assert.True(dialog.Apply());
                        return false;
                    };

                    try
                    {
                        model.Execute("STYLE");
                    }
                    finally
                    {
                        StyleDialogs.ShowModal = shown;
                        model.StyleDialogRequested -= asks;
                    }

                    Assert.False(host.IsDialogUp);
                    Assert.Equal(1, Client(() => app.Documents.Count()));
                }

                Assert.True(document.Undo());
                Assert.Equal(before, document.Database.ToText());
                Assert.False(document.CanUndo);
            });
        }
    }
}
