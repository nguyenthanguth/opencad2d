using System;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Grip Colors, as AutoCAD 2021's dialog of Options' Selection tab: the colour of an unselected grip, of one the cursor rests on,
    /// of a selected one and of the grips' outline, each an index colour chosen from a list or from Select Color. OK keeps what was
    /// chosen until Apply or OK of Options takes it; Cancel gives it back (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class GripColorsWindow : Window
    {
        private const string Guide = "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#grip-colors";

        /// <summary>Makes the dialog over the view model of Options, which has begun it (<see cref="GlobalSettingsViewModel.BeginSubDialog"/>).</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null, or when Grip Colors was not begun.</exception>
        public GripColorsWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            Colors = model.GripColors ?? throw new ArgumentNullException(nameof(model), "Grip Colors was not begun.");
            InitializeComponent();
            DataContext = Colors;
            Colors.UsePicker(PickIndex);
        }

        /// <summary>Gets the view model of Options.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the logic of the dialog.</summary>
        public GripColorsViewModel Colors { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        // Select Color...: AutoCAD's Select Color dialog on the index colour now, the index it gives back; null where it was cancelled
        // or a true colour was chosen, which no grip variable can hold.
        private int? PickIndex(int current)
        {
            var dialog = new SelectColorViewModel(DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)current), false);
            return SelectColorWindow.Pick(this, dialog) && dialog.Color.IsByAci && dialog.Color.ColorIndex >= 1
                ? dialog.Color.ColorIndex
                : (int?)null;
        }

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(Guide);

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
