using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// STANDARDS, AutoCAD's Configure Standards: the Standards tab with the drawing's .dws files and the Plug-ins tab. Its logic
    /// is <see cref="ConfigureStandardsViewModel"/>.
    /// </summary>
    public partial class ConfigureStandardsWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public ConfigureStandardsWindow(ConfigureStandardsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.PickFiles = () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = CadUiLanguage.Show(CadTexts.Get("ui.configure-standards.title.select-standards-file")),
                    Filter = CadUiLanguage.Show(CadTexts.Get("ui.configure-standards.standards-dws-dws")),
                    Multiselect = true,
                };
                return dialog.ShowDialog(this) == true ? dialog.FileNames : null;
            };
            model.Closed += ok => Finish(ok);
        }

        /// <summary>Gets the view model.</summary>
        public ConfigureStandardsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, ConfigureStandardsViewModel model) =>
            new ConfigureStandardsWindow(model) { Owner = owner }.ShowDialog();

        private void Finish(bool ok)
        {
            if (IsVisible)
            {
                DialogResult = ok;
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Model.CancelCommand.Execute(null);

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(PlotHelp.CadStandards);

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
