using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Transparency… of the floating command line: one slider for how see-through its bar is at rest, 0 to 80 percent.
    /// </summary>
    public partial class CommandLineTransparencyWindow : Window
    {
        /// <summary>Initializes a new <see cref="CommandLineTransparencyWindow"/>.</summary>
        /// <param name="percent">The transparency the slider starts at, 0 to 80.</param>
        public CommandLineTransparencyWindow(int percent)
        {
            InitializeComponent();
            Amount.Value = percent;
        }

        /// <summary>Gets the dialog's content so offscreen tests can measure and render it without showing a window.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over <paramref name="owner"/> and returns the transparency chosen.</summary>
        /// <param name="owner">The owner window, or <see langword="null"/> when unowned.</param>
        /// <param name="percent">The transparency now, 0 to 80.</param>
        /// <returns>The transparency chosen, or <see langword="null"/> where the dialog was cancelled.</returns>
        public static int? Ask(Window owner, int percent)
        {
            var dialog = new CommandLineTransparencyWindow(percent);

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog.ShowDialog() == true ? (int?)(int)dialog.Amount.Value : null;
        }

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
