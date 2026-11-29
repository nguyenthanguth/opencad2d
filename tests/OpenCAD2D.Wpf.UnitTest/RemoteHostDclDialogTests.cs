using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Work sent from another thread (the Remote channel's, the MCP's, a Python tool's) while a DCL dialog is up: a window it
    /// opens would be enabled over the modal dialog, so it waits for the dialog to close, as it waits for a save.
    /// </summary>
    public sealed class RemoteHostDclDialogTests
    {
        // Pumps the window's dispatcher until the task is done; a hang ends in the give-up seconds, not never.
        private static void PumpUntilDone(Task sent)
        {
            var frame = new DispatcherFrame();
            sent.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
            var timeout = new DispatcherTimer(
                TimeSpan.FromSeconds(PythonWindowKit.GiveUpSeconds),
                DispatcherPriority.Normal,
                (s, e) => frame.Continue = false,
                Dispatcher.CurrentDispatcher
            );
            Dispatcher.PushFrame(frame);
            timeout.Stop();
        }

        [Fact]
        public void RemoteWorkSentWhileADclDialogIsUp_WaitsForTheDialogToClose()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "a.dxf"));
                var host = new CadAppRemoteHost(model, () => "test", Dispatcher.CurrentDispatcher);

                // A routine waits in start_dialog: the interpreter counts the dialog from before its window opens to after it closes.
                model.Session.Lisp.RunningDialogs = 1;
                Assert.True(model.IsDclDialogUp);
                bool ran = false;
                Task sent = Task.Run(() => host.Invoke(() => ran = true));

                // The window's thread runs what the request queued, many times over, and the work has not run.
                var wait = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() =>
                    {
                        var timer = new DispatcherTimer(DispatcherPriority.Normal)
                        {
                            Interval = TimeSpan.FromMilliseconds(300),
                        };
                        timer.Tick += (s, e) =>
                        {
                            timer.Stop();
                            wait.Continue = false;
                        };
                        timer.Start();
                    })
                );
                Dispatcher.PushFrame(wait);

                Assert.False(ran);
                Assert.False(sent.IsCompleted);

                // The dialog closes: the next asking runs the work.
                model.Session.Lisp.RunningDialogs = 0;
                Assert.False(model.IsDclDialogUp);
                PumpUntilDone(sent);

                Assert.True(sent.IsCompleted);
                Assert.True(ran);
            });
        }
    }
}
