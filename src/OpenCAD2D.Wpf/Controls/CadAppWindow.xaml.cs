using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The main window of a standalone app of the presenter: the <see cref="CadWorkspace"/> in a frame of its own, the title
    /// bar drawn by the workspace and the window's minimise, maximise and close buttons at its right. OpenCAD2D shows
    /// it as it is; a host that makes model drawings adds them to its workspace.
    /// </summary>
    public partial class CadAppWindow : Window
    {
        /// <summary>Makes the window over a view model.</summary>
        /// <param name="model">The view model; its drawing, if any, is shown.</param>
        /// <param name="appName">
        /// The name of the app, before the drawing's title in the title bar and on the start screen: "OpenCAD2D" gives
        /// the title "OpenCAD2D  plan.dxf" with plan.dxf open.
        /// </param>
        /// <exception cref="ArgumentNullException">Thrown when the view model or the name is null.</exception>
        public CadAppWindow(MainViewModel model, string appName)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            AppName = appName ?? throw new ArgumentNullException(nameof(appName));
            InitializeComponent();
            Workspace.AppName = appName;
            SetBinding(
                TitleProperty,
                new Binding(nameof(MainViewModel.Title))
                {
                    StringFormat = appName.Replace("{", "{{").Replace("}", "}}") + "  {0}",
                }
            );
            DataContext = model;
            StateChanged += (s, e) => KeepInsideScreen();

            // A window made maximised before it is shown (the one the app puts back as it was closed) is laid out as one too.
            Loaded += (s, e) => KeepInsideScreen();

            // The Esc that stopped a routine of AutoLISP is still in the queue when the window's thread is free: dropped, so that it
            // does not cancel the next question as well.
            PreviewKeyDown += (s, e) => e.Handled |= e.Key == Key.Escape && Model.IsStoppedEscape(e.Timestamp);

            // Drawings with changes not saved are asked about once, for all of them, before the window closes.
            Closing += (s, e) => e.Cancel = !Model.ConfirmExit();
        }

        /// <summary>Gets the view model.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets the name of the app the window shows.</summary>
        public string AppName { get; }

        /// <summary>Gets the workspace the window holds.</summary>
        public CadWorkspace WorkspaceView => Workspace;

        /// <summary>The icon of the caption button while the window is not maximised: one square.</summary>
        internal const string MaximiseGlyph = "M6 6h12v12H6z";

        /// <summary>The icon of the caption button while the window is maximised: two squares, one behind the other.</summary>
        internal const string RestoreGlyph = "M6 9h9v9H6zM9 9V6h9v9h-3";

        /// <summary>
        /// Maximised, the resize border of the window lies outside the screen on every side: the workspace is kept that far in,
        /// and the maximise button shows Restore Down (two squares), as Windows' own caption does.
        /// </summary>
        private void KeepInsideScreen()
        {
            bool maximised = WindowState == WindowState.Maximized;
            Workspace.Margin = maximised
                ? new Thickness(ResizeBorder(VisualTreeHelper.GetDpi(this)))
                : new Thickness(0);
            if (MaximiseButton != null)
            {
                CadUiLanguage.Say(
                    MaximiseButton,
                    ToolTipProperty,
                    maximised ? CadTexts.Get("ui.app.tip.restore-down") : CadTexts.Get("ui.app.tip.maximise")
                );
                CadUiLanguage.Say(
                    MaximiseButton,
                    AutomationProperties.NameProperty,
                    maximised ? CadTexts.Get("ui.app.restore") : CadTexts.Get("ui.app.maximize")
                );
            }

            if (MaximiseIcon != null)
            {
                MaximiseIcon.Data = System.Windows.Media.Geometry.Parse(maximised ? RestoreGlyph : MaximiseGlyph);
            }
        }

        /// <summary>
        /// How far a maximised window reaches past its monitor on every side, in device-independent units: the resize frame and
        /// the padded border Windows gives a window at its monitor's scale, 4 and 4 pixels at 96 dpi and 6 and 6 at 144, both 8.
        /// On a Windows older than 10 1607, which has no scale of each monitor to ask by, 7.
        /// </summary>
        internal static double ResizeBorder(DpiScale dpi)
        {
            double scale = dpi.DpiScaleX > 0.0 ? dpi.DpiScaleX : 1.0;
            uint perInch = (uint)Math.Round(96.0 * scale);

            try
            {
                return (GetSystemMetricsForDpi(SizeFrame, perInch) + GetSystemMetricsForDpi(PaddedBorder, perInch))
                    / scale;
            }
            catch (EntryPointNotFoundException)
            {
                return 7.0;
            }
        }

        /// <inheritdoc/>
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            KeepInsideScreen();
        }

        private const int SizeFrame = 32;
        private const int PaddedBorder = 92;

        [DllImport("user32.dll")]
        private static extern int GetSystemMetricsForDpi(int index, uint dpi);

        /// <summary>Gets the caption button that maximises the window and restores it (it sits in the workspace's name scope, so it has no name here).</summary>
        internal Button MaximiseButton { get; private set; }

        /// <summary>Gets the icon of <see cref="MaximiseButton"/>.</summary>
        internal IconView MaximiseIcon { get; private set; }

        private void OnMaximiseButtonMade(object sender, EventArgs e) => MaximiseButton = (Button)sender;

        private void OnMaximiseIconMade(object sender, EventArgs e) => MaximiseIcon = (IconView)sender;

        private void OnMinimise(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void OnMaximise(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void OnClose(object sender, RoutedEventArgs e) => Close();

        /// <inheritdoc/>
        protected override void OnClosed(EventArgs e)
        {
            Workspace.DrawingCanvas.Dispose();
            base.OnClosed(e);
        }
    }
}
