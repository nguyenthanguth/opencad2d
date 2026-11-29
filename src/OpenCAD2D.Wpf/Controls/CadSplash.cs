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
    /// other window and has no fade. A question the start asks (a plugin outside the trusted folders, the packages of a C# plugin)
    /// would be hidden behind it, so the host reports the end of the start as a question is shown and the window closes then,
    /// the report waiting for it to go.
    /// </summary>
    /// <remarks>
    /// An app starts it before anything else and gives <see cref="Report"/> to <see cref="CadAppHost.StartProgress"/>:
    /// <c>using (CadSplash splash = CadSplash.Start(path, name)) { host.StartProgress = splash.Report; return host.Run(args); }</c>.
    /// A start that fails to show it goes on without it.
    /// </remarks>
    internal sealed class CadSplash : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly Thread _thread;
        private CadSplashWindow _window;
        private volatile bool _closed;

        private CadSplash(Dispatcher dispatcher, Thread thread)
        {
            _dispatcher = dispatcher;
            _thread = thread;
        }

        /// <summary>Gets whether the thread of the window still runs.</summary>
        internal bool IsRunning => _thread.IsAlive;

        /// <summary>Waits for the thread of the window to end, as it does once the window is closed.</summary>
        /// <param name="milliseconds">The longest to wait.</param>
        /// <returns>True when the thread has ended.</returns>
        internal bool WaitForEnd(int milliseconds) => _thread.Join(milliseconds);

        /// <summary>
        /// Starts the start-up window: its thread, and on it the window, which is shown a moment later while the caller goes on.
        /// The window shows the first step, "Starting " and the app's name with the bar empty, until <see cref="Report"/> says another.
        /// </summary>
        /// <param name="settingsPath">
        /// The Global settings file, read for the place the main window was closed at, which is the monitor the start-up window
        /// goes to; one that is missing or has no place puts it in the middle of the screen, as the main window is.
        /// </param>
        /// <param name="appName">The name of the app, as "OpenCAD2D", for the first step.</param>
        /// <param name="show">False for a test: the window is made and placed but not shown.</param>
        /// <returns>The start-up window; dispose it when the start has ended, whatever way.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path or the name is null.</exception>
        internal static CadSplash Start(string settingsPath, string appName, bool show = true)
        {
            if (settingsPath == null)
            {
                throw new ArgumentNullException(nameof(settingsPath));
            }

            if (appName == null)
            {
                throw new ArgumentNullException(nameof(appName));
            }

            Assembly app = Assembly.GetEntryAssembly() ?? typeof(CadSplash).Assembly;
            CadSplash splash = null;
            using (var ready = new ManualResetEventSlim(false))
            {
                Thread thread = null;
                thread = new Thread(() =>
                {
                    splash = new CadSplash(Dispatcher.CurrentDispatcher, thread);

                    // A fault of the window is no reason for the start to end: it is written to the log and the window goes.
                    Dispatcher.CurrentDispatcher.UnhandledException += (sender, e) =>
                    {
                        GeometryHelperLog.Warn("CadSplash: the start-up window failed.", e.Exception);
                        e.Handled = true;
                        splash.Close();
                    };

                    // First in the queue, so that every step reported finds the window made.
                    splash._dispatcher.BeginInvoke(new Action(() => splash.Create(settingsPath, app, appName, show)));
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
        /// window; where the end is that of a question (<see cref="CadStartStep.IsQuestion"/>) the call waits (a second at most) for it
        /// to be gone. Called from any thread; any other report returns at once.
        /// </summary>
        /// <param name="step">The step.</param>
        /// <exception cref="ArgumentNullException">Thrown when the step is null.</exception>
        public void Report(CadStartStep step)
        {
            if (step == null)
            {
                throw new ArgumentNullException(nameof(step));
            }

            if (step.IsDone)
            {
                _closed = true;
            }

            if (step.IsQuestion)
            {
                // The thread of the start is about to show a question: the window must be gone before it does.
                _dispatcher.Invoke(new Action(() => Apply(step)), TimeSpan.FromSeconds(1), DispatcherPriority.Send);
            }
            else
            {
                _dispatcher.BeginInvoke(new Action(() => Apply(step)));
            }
        }

        /// <summary>
        /// Closes the window if it is still open, and ends its thread, which it waits for (a second at most). A window not yet made
        /// is never made. Safe to call more than once.
        /// </summary>
        public void Dispose()
        {
            _closed = true;
            _dispatcher.BeginInvoke(new Action(Close));
            _thread.Join(1000);
        }

        private void Create(string settingsPath, Assembly app, string appName, bool show)
        {
            if (_closed)
            {
                Close();
                return;
            }

            try
            {
                CadWindowPlacement saved = GlobalSettings.PeekMainWindow(settingsPath);
                var window = new CadSplashWindow(app, appName);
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

                if (show)
                {
                    window.Show();
                }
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
