using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Drawing Window Colors, as AutoCAD 2021's dialog of Options' Display tab (Colors...) and Drafting tab (the AutoSnap Colors...):
    /// a context, an interface element of it, its colour, the four Restore buttons and a sketch of 2D model space in the colours
    /// chosen, over the settings the Options window edits. Apply &amp; Close keeps what was chosen until Apply or OK of Options takes
    /// it; Cancel gives it back (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class DrawingWindowColorsWindow : Window
    {
        private const string Guide =
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#drawing-window-colors";

        /// <summary>Makes the dialog over the view model of Options, which has begun it (<see cref="GlobalSettingsViewModel.BeginSubDialog"/>).</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null, or when Drawing Window Colors was not begun.</exception>
        public DrawingWindowColorsWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            Colors = model.WindowColors
                ?? throw new ArgumentNullException(nameof(model), "Drawing Window Colors was not begun.");
            InitializeComponent();
            DataContext = Colors;
            Colors.PickColor = PickColor;
        }

        /// <summary>Gets the view model of Options.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the logic of the dialog.</summary>
        public DrawingWindowColorsViewModel Colors { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        // Select Color...: AutoCAD's Select Color dialog on the colour now, the true colour it gives back; null where it was cancelled.
        private int? PickColor(int current)
        {
            var dialog = new SelectColorViewModel(
                GeometryHelper.Dxf.DxfColor.FromRgb((byte)(current >> 16), (byte)(current >> 8), (byte)current),
                false
            );
            dialog.IsTrueColorTab = true;
            return SelectColorWindow.Pick(this, dialog) ? dialog.ColorRgb : (int?)null;
        }

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(Guide);

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
