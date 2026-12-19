using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The small modal window a sheet set publish to PDF shows while it runs: the app has no background plotting, so this
    /// window shows the run, sheet by sheet, and its Cancel stops it. Its logic is
    /// <see cref="SheetSetPublishProgressViewModel"/>.
    /// </summary>
    public partial class SheetSetPublishProgressWindow : Window
    {
        private bool _finished;
        private bool _waiting;
        private bool _closed;

        /// <summary>Makes the window over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public SheetSetPublishProgressWindow(SheetSetPublishProgressViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
        }

        /// <summary>Gets the view model.</summary>
        public SheetSetPublishProgressViewModel Model { get; }

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>
        /// Publishes a sheet list to PDF with this window shown over an owner, as the publish runs on another thread so that the
        /// window shows each sheet and its Cancel is heard. The window closes when the publish is done.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="list">The sheet list and its options, of PDFs.</param>
        /// <param name="printers">The printers of Windows this computer has; null for none.</param>
        /// <returns>What was done; a cancel is told in its messages.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public static CadPublishResult Run(Window owner, CadPublishList list, IEnumerable<IPlotPrinter> printers) =>
            Run(owner, list, printers, null);

        /// <summary>
        /// Publishes a sheet list to PDF as <see cref="Run(Window, CadPublishList, IEnumerable{IPlotPrinter})"/> does and
        /// registers its cancel and wait handles on <paramref name="host"/> so closing the window or a drawing being published
        /// can wait for or cancel the job cleanly.
        /// </summary>
        internal static CadPublishResult Run(
            Window owner,
            CadPublishList list,
            IEnumerable<IPlotPrinter> printers,
            MainViewModel host
        )
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            // Snapshot every live session view and materialize the printer list on the UI thread before minimized copies
            // swap documents and before Task.Run starts, so the worker only receives plain values.
            IReadOnlyDictionary<CadPublishSheet, DisplayBox> displays = list.CaptureDisplays();
            List<IPlotPrinter> knownPrinters = (printers ?? Array.Empty<IPlotPrinter>()).Where(p => p != null).ToList();
            string multiFile = list.Options.MultiSheet ? list.MultiSheetFile() : null;
            var model = new SheetSetPublishProgressViewModel(
                list.SheetSetName ?? "Sheets",
                multiFile ?? list.OutputFolder()
            );
            var window = new SheetSetPublishProgressWindow(model) { Owner = owner };
            var progress = new Progress<CadPublishProgress>(model.Report);
            Task<CadPublishResult> run = null;

            // Started once the window is shown, so that it is there to close when a quick publish is done.
            window.Loaded += (sender, e) =>
            {
                run = Task.Run(() =>
                    CadPublisher.PublishWithDisplays(list, knownPrinters, progress, model.Token, displays)
                );
                run.ContinueWith(
                    done => window.Dispatcher.BeginInvoke(new Action(window.FinishPublish)),
                    TaskScheduler.Default
                );
            };
            // A drawing with a viewport VPMAX has maximized is published from a copy made here, on this thread, of the layout as it
            // was before, and no hold stays open while the window goes on. The current drawing is read live by the worker (the others
            // from their files): the model
            // is told a publish runs (MainViewModel.IsPublishing), so that the Remote channel's work and autosave wait for it.
            using (list.UsingMinimizedCopies())
            using (
                host?.TrackPublishJob(
                    () => model.Cancel(),
                    () => window.WaitForPublish(run),
                    () => run != null && run.IsCompleted
                )
            )
            {
                // ShowDialog switches off the owner only: a floating palette (Layer Properties, System Variables, ...) would still
                // take input and change the drawing the worker is reading.
                List<Window> off = SwitchOff(
                    (Application.Current?.Windows.OfType<Window>() ?? Enumerable.Empty<Window>()).Where(w =>
                        w.IsVisible && !ReferenceEquals(w, window) && !ReferenceEquals(w, owner)
                    )
                );

                try
                {
                    window.ShowDialog();
                    WaitOnDispatcher(run, window.Dispatcher);
                }
                finally
                {
                    SwitchOn(off);
                }

                return run == null ? new CadPublishResult() : run.GetAwaiter().GetResult();
            }
        }

        /// <summary>Switches the windows that take input off, and says which they were, for <see cref="SwitchOn"/>.</summary>
        /// <param name="windows">The windows to switch off; one already off is left alone.</param>
        /// <returns>The windows this switched off.</returns>
        internal static List<Window> SwitchOff(IEnumerable<Window> windows)
        {
            var off = new List<Window>();

            foreach (Window window in windows)
            {
                if (window.IsEnabled)
                {
                    window.IsEnabled = false;
                    off.Add(window);
                }
            }

            return off;
        }

        /// <summary>Gives the windows <see cref="SwitchOff"/> switched off their input again.</summary>
        /// <param name="windows">The windows it returned.</param>
        internal static void SwitchOn(IEnumerable<Window> windows)
        {
            foreach (Window window in windows)
            {
                window.IsEnabled = true;
            }
        }

        /// <summary>Marks the publish complete and closes the progress window on the UI thread.</summary>
        internal void FinishPublish()
        {
            _finished = true;

            if (!_closed)
            {
                Close();
            }
        }

        /// <summary>
        /// Waits for <paramref name="run"/> on the UI dispatcher without blocking message pumping, preventing re-entrant
        /// waits while still letting the window close once the publish completes.
        /// </summary>
        internal void WaitForPublish(Task run)
        {
            if (_waiting)
            {
                return;
            }

            _waiting = true;

            try
            {
                WaitOnDispatcher(run, Dispatcher);
            }
            finally
            {
                _waiting = false;
            }

            if (run != null && !_closed)
            {
                _finished = true;
                Close();
            }
        }

        /// <summary>
        /// Waits for <paramref name="task"/> without blocking the WPF message pump and without rethrowing worker exceptions
        /// (so a faulted background publish never crashes <see cref="Window.Closing"/>).
        /// </summary>
        internal static void WaitOnDispatcher(Task task, Dispatcher dispatcher)
        {
            if (task == null || task.IsCompleted)
            {
                return;
            }

            var frame = new DispatcherFrame();
            task.ContinueWith(
                _ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)),
                TaskScheduler.Default
            );

            if (!task.IsCompleted)
            {
                Dispatcher.PushFrame(frame);
            }
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        /// <summary>A window closed before the publish is done asks it to stop, and closes when it has.</summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_finished)
            {
                e.Cancel = true;

                if (!_waiting)
                {
                    Model.Cancel();
                }
            }

            base.OnClosing(e);
        }

        /// <inheritdoc />
        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            base.OnClosed(e);
        }

        private void OnCancel(object sender, RoutedEventArgs e) => Model.Cancel();
    }
}
