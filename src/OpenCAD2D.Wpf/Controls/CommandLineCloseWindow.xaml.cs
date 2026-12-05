using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Confirmation dialog shown when the user clicks the command line's close cross (UI-07 / U7 L5): "Command Line -
    /// Close Window", with "Do not show this message again", Yes (primary, default) and No (cancel).
    /// </summary>
    public partial class CommandLineCloseWindow : Window
    {
        /// <summary>Initializes a new <see cref="CommandLineCloseWindow"/>.</summary>
        public CommandLineCloseWindow()
        {
            InitializeComponent();
        }

        /// <summary>Gets the dialog's content so offscreen tests can measure and render it without showing a window.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Gets the user's choice once closed: <see cref="CommandLineCloseChoice.Cancel"/> unless Yes was pressed.</summary>
        public CommandLineCloseChoice Choice { get; private set; } = CommandLineCloseChoice.Cancel;

        /// <summary>Shows the confirmation dialog over <paramref name="owner"/> and returns the user's choice.</summary>
        /// <param name="owner">The owner window, or <see langword="null"/> when unowned.</param>
        /// <returns>The chosen action.</returns>
        public static CommandLineCloseChoice Ask(Window owner)
        {
            var dialog = new CommandLineCloseWindow();

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            dialog.ShowDialog();
            return dialog.Choice;
        }

        private void OnYes(object sender, RoutedEventArgs e)
        {
            Choice =
                DontShowAgainCheck.IsChecked == true
                    ? CommandLineCloseChoice.HideAndDontAsk
                    : CommandLineCloseChoice.Hide;
            DialogResult = true;
        }

        private void OnNo(object sender, RoutedEventArgs e)
        {
            Choice = CommandLineCloseChoice.Cancel;
            DialogResult = false;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
