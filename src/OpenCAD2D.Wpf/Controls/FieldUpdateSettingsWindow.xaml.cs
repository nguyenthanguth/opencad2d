using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Field Update Settings, as AutoCAD 2021's dialog of Options' User Preferences tab: five check boxes for the events at which the
    /// fields of the drawing are updated by themselves (Open, Save, Plot, eTransmit and Regen, FIELDEVAL's bits). Apply &amp; Close
    /// keeps what was chosen until Apply or OK of Options gives it to the drawing; Cancel gives it back
    /// (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class FieldUpdateSettingsWindow : Window
    {
        private const string Guide =
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#field-update-settings";

        /// <summary>Makes the dialog over the view model of Options, which has begun it (<see cref="GlobalSettingsViewModel.BeginSubDialog"/>).</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null, or when Field Update Settings was not begun.</exception>
        public FieldUpdateSettingsWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            Fields = model.FieldUpdate
                ?? throw new ArgumentNullException(nameof(model), "Field Update Settings was not begun.");
            InitializeComponent();
            DataContext = Fields;
        }

        /// <summary>Gets the view model of Options.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the logic of the dialog.</summary>
        public FieldUpdateViewModel Fields { get; }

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
