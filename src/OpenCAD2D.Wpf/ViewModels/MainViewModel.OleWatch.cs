using System;
using System.Linq;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The workbooks an application saved of the embedded OLE objects OLEOPEN opened, put back into their drawings on the
    /// window's thread (<see cref="CadOleWatch"/> finds them on a thread of the pool and says so).
    /// </summary>
    public sealed partial class MainViewModel
    {
        // How long a change waits when a command was running, before it is tried again.
        private static readonly TimeSpan OleRetry = TimeSpan.FromSeconds(1);

        /// <summary>Follows what is saved of the objects of a drawing opened in their application: each change is put into the drawing on the window's thread.</summary>
        private void WatchOleObjects(CadDocument document)
        {
            Dispatcher dispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            document.OleWatch.Changed += (sender, e) =>
                dispatcher.BeginInvoke(new Action(() => ApplyOleChanges(document)));
        }

        /// <summary>
        /// Puts the changes saved of a drawing's OLE objects into it and says so on its command line, one line for each object; where a
        /// command was running, which the change would join, it tries again a second later. Nothing for a drawing closed.
        /// </summary>
        internal void ApplyOleChanges(CadDocument document)
        {
            KnownFile file = _files.Values.FirstOrDefault(f => f.Document == document);

            if (file?.Session == null)
            {
                return;
            }

            foreach (string line in document.OleWatch.Apply())
            {
                file.Session.Write(line);
            }

            if (file == _current)
            {
                SyncHistory();
            }

            if (document.OleWatch.HasPending)
            {
                var timer = new DispatcherTimer { Interval = OleRetry };
                timer.Tick += (sender, e) =>
                {
                    timer.Stop();
                    ApplyOleChanges(document);
                };
                timer.Start();
            }
        }
    }
}
