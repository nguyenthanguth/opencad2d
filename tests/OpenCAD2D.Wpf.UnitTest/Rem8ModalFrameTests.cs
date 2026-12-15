using System;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Work sent from another thread (Remote, MCP, a Python tool) while any window is shown modally on the window's thread (PLOT,
    /// OPTIONS, a message box: <c>ShowDialog</c> pushes a modal state and a message loop of its own) is refused, "busy", as it is
    /// while a DCL dialog is up: it would run in that loop and could close or change the drawing the dialog is about (F01). The
    /// modal state is set with <c>ComponentDispatcher.PushModal</c>, as <c>ShowDialog</c> does, with no window shown.
    /// </summary>
    public sealed class Rem8ModalFrameTests : IDisposable
    {
        private const string Busy = "OpenCAD2D is busy: a dialog is open in the app. Close it and try again.";

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void AWindowShownModally_MakesTheHostSayADialogIsUp_UntilItIsClosed()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel();
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                Assert.False(host.IsDialogUp);

                ComponentDispatcher.PushModal();

                try
                {
                    Assert.True(host.IsDialogUp);
                }
                finally
                {
                    ComponentDispatcher.PopModal();
                }

                Assert.False(host.IsDialogUp);
            });
        }

        [Fact]
        public void ARequestWhileAWindowIsShownModally_IsRefusedBusy_AndTheDrawingIsNotClosed()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string path = _folder.Write("a.dxf", new DxfDatabase("AC1027"));
                var model = new MainViewModel();
                Assert.True(model.Open(path));
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);
                string files = Path.Combine(_folder.FullPath, "remote");
                var server = new CadRemoteServer(
                    host,
                    host,
                    files,
                    "modal-" + Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();

                using (server)
                using (
                    CadApplication app = WpfTestSync.RunClient(() =>
                        new CadApplication(CadApplication.GetRunning(files).Single())
                    )
                )
                {
                    ComponentDispatcher.PushModal();

                    try
                    {
                        CadRemoteException refused = WpfTestSync.RunClient(() =>
                            Assert.Throws<CadRemoteException>(() => app.Documents.Single().Close())
                        );
                        Assert.Equal(Busy, refused.Message);
                    }
                    finally
                    {
                        ComponentDispatcher.PopModal();
                    }

                    Assert.Single(model.OpenDocuments);
                    Assert.Equal(1, WpfTestSync.RunClient(() => app.Documents.Count()));
                }
            });
        }
    }
}
