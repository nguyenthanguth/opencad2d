using System;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The start-up window of the app, shown at once when the exe starts and closed when the main window has drawn: its name,
    /// its version, the step the start is at and a bar. It lives on a thread of its own, with its own dispatcher, so that it
    /// paints while the main thread builds the window, loads the plugins and reads the settings; the steps cross to it
    /// without waiting. It is centred on the monitor the main window opens on (<see cref="CadSplashPlacer"/>), shows above no
    /// other window (a question the start asks, as that of an untrusted plugin, comes up over it) and has no fade.
    /// </summary>
    /// <remarks>
    /// An app starts it before anything else and gives <see cref="Report"/> to <see cref="CadAppHost.StartProgress"/>:
    /// <c>using (CadSplash splash = CadSplash.Start(path)) { host.StartProgress = splash.Report; return host.Run(args); }</c>.
    /// A start that fails to show it goes on without it.
    /// </remarks>
    public sealed class CadSplash : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private CadSplashWindow _window;

        private CadSplash(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        /// <summary>
        /// Starts the start-up window: its thread, and on it the window, which is shown a moment later while the caller goes on.
        /// The window shows the first step, "Starting OpenCAD2D…" with the bar empty, until <see cref="Report"/> says another.
        /// </summary>
        /// <param name="settingsPath">
        /// The Global settings file, read for the place the main window was closed at, which is the monitor the start-up window
        /// goes to; one that is missing or has no place puts it in the middle of the screen, as the main window is.
        /// </param>
        /// <returns>The start-up window; dispose it when the start has ended, whatever way.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public static CadSplash Start(string settingsPath)
        {
            if (settingsPath == null)
            {
                throw new ArgumentNullException(nameof(settingsPath));
            }

            Assembly app = Assembly.GetEntryAssembly() ?? typeof(CadSplash).Assembly;
            CadSplash splash = null;
            using (var ready = new ManualResetEventSlim(false))
            {
                var thread = new Thread(() =>
                {
                    splash = new CadSplash(Dispatcher.CurrentDispatcher);

                    // First in the queue, so that every step reported finds the window made.
                    splash._dispatcher.BeginInvoke(new Action(() => splash.Create(settingsPath, app)));
                    ready.Set();
                    Dispatcher.Run();
                })
                {
                    Name = "OpenCAD2D start-up window",
                    IsBackground = true,
                };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                ready.Wait();
            }

            return splash;
        }

        /// <summary>
        /// Shows a step: its line and the bar at its place; the end of the start (<see cref="CadStartStep.IsDone"/>) closes the
        /// window. Called from any thread; it returns at once.
        /// </summary>
        /// <param name="step">The step.</param>
        /// <exception cref="ArgumentNullException">Thrown when the step is null.</exception>
        public void Report(CadStartStep step)
        {
            if (step == null)
            {
                throw new ArgumentNullException(nameof(step));
            }

            _dispatcher.BeginInvoke(new Action(() => Apply(step)));
        }

        /// <summary>Closes the window if it is still open, and ends its thread. Safe to call more than once.</summary>
        public void Dispose() => _dispatcher.BeginInvoke(new Action(Close));

        private void Create(string settingsPath, Assembly app)
        {
            try
            {
                CadWindowPlacement saved = GlobalSettings.Load(settingsPath).MainWindow;
                var window = new CadSplashWindow(app);
                double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;

                if (
                    CadSplashPlacer.TryChooseArea(
                        saved,
                        CadWindowPlacer.Monitors(),
                        scale > 0.0 ? scale : 1.0,
                        out CadScreenArea area
                    )
                )
                {
                    CadSplashPlacer.Centre(area, scale, window.Width, window.Height, out double left, out double top);
                    window.WindowStartupLocation = WindowStartupLocation.Manual;
                    window.Left = left;
                    window.Top = top;
                }

                _window = window;
                window.Show();
            }
            catch (Exception ex)
            {
                // The window is decoration: a start that cannot show it goes on without it.
                GeometryHelperLog.Warn("CadSplash: the start-up window could not be shown.", ex);
                Close();
            }
        }

        private void Apply(CadStartStep step)
        {
            if (step.IsDone)
            {
                Close();
            }
            else
            {
                _window?.Apply(step);
            }
        }

        private void Close()
        {
            _window?.Close();
            _window = null;
            _dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        }
    }
}
