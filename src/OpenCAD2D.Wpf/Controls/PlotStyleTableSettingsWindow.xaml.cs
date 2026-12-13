using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Plot Style Table Settings, as AutoCAD 2021's dialog of Options' Plot and Publish tab: whether new drawings plot by colour or
    /// by named styles (PSTYLEPOLICY), the plot style table they start with, the default styles of layer 0 and of objects
    /// (DEFLPLSTYLE and DEFPLSTYLE, which a drawing plotted by colour has no use for) and Add or Edit Plot Style Tables..., which
    /// opens the Plot Styles folder (STYLESMANAGER). OK keeps what was chosen until Apply or OK of Options takes it; Cancel gives
    /// it back (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class PlotStyleTableSettingsWindow : Window
    {
        private const string Guide =
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#plot-style-table-settings";

        private readonly Func<PlotStylesManagerViewModel, bool> _showBefore;

        /// <summary>Makes the dialog over the view model of Options.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null.</exception>
        public PlotStyleTableSettingsWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;

            // The Plot Styles folder opens over this dialog while it is open, and over Options again once it is closed.
            _showBefore = model.ShowPlotStyles;
            model.ShowPlotStyles = dialog =>
            {
                dialog.ShowEditor = editor => PlotStyleEditorWindow.Show(this, editor);
                dialog.ShowNew = made => PlotStyleNewWindow.Show(this, made);
                return PlotStylesWindow.Show(this, dialog);
            };
            Closed += (s, e) => model.ShowPlotStyles = _showBefore;
        }

        /// <summary>Gets the view model.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(Guide);

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
