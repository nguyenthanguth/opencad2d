using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Long work of a command done off the window's thread, so that the status bar's meter moves and Esc is heard: the
    /// other keys and the mouse's buttons are not taken while it runs.
    /// </summary>
    internal static class StoppableWork
    {
        private const int KeyDown = 0x0100;
        private const int LastKey = 0x0109;
        private const int Escape = 0x1B;
        private const int FirstButton = 0x0201;
        private const int LastButton = 0x020E;
        private const int NonClientDown = 0x00A1;

        /// <summary>Runs the work, Esc cancelling its token, and throws what it threw.</summary>
        /// <param name="work">The work, run on another thread.</param>
        /// <param name="progress">Told the work's share done, on this thread.</param>
        internal static void Run(Action<IProgress<double>, CancellationToken> work, IProgress<double> progress)
        {
            using (var stop = new CancellationTokenSource())
            {
                void Heard(ref MSG message, ref bool handled)
                {
                    int what = message.message;

                    if (what == KeyDown && message.wParam.ToInt64() == Escape)
                    {
                        stop.Cancel();
                    }

                    handled |=
                        (what >= KeyDown && what <= LastKey)
                        || (what >= FirstButton && what <= LastButton)
                        || what == NonClientDown;
                }

                var share = new Progress<double>(progress.Report);
                ComponentDispatcher.ThreadPreprocessMessage += Heard;

                try
                {
                    Task task = Task.Run(() => work(share, stop.Token));
                    SheetSetPublishProgressWindow.WaitOnDispatcher(task, Dispatcher.CurrentDispatcher);
                    task.GetAwaiter().GetResult();
                }
                finally
                {
                    ComponentDispatcher.ThreadPreprocessMessage -= Heard;
                }
            }
        }
    }
}
