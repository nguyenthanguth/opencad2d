using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Right-Click Customization, as AutoCAD 2021's dialog of Options' User Preferences tab: whether a quick right-click is Enter and a
    /// longer one the shortcut menu (and how long that is, in milliseconds), and what a right-click means with nothing selected,
    /// with objects selected and while a command runs. Apply &amp; Close keeps what was chosen until Apply or OK of Options takes it;
    /// Cancel gives it back (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class RightClickCustomizationWindow : Window
    {
        private const string Guide =
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#right-click-customization";

        /// <summary>Makes the dialog over the view model of Options, which has begun it (<see cref="GlobalSettingsViewModel.BeginSubDialog"/>).</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null, or when Right-Click Customization was not begun.</exception>
        public RightClickCustomizationWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            RightClick = model.RightClick
                ?? throw new ArgumentNullException(nameof(model), "Right-Click Customization was not begun.");
            InitializeComponent();
            DataContext = RightClick;
        }

        /// <summary>Gets the view model of Options.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the logic of the dialog.</summary>
        public RightClickViewModel RightClick { get; }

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
