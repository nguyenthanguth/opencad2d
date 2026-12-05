using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD 2021's Move or Copy dialog (U9 M1, board UicLayoutTabMenu): chooses where to place one or more layouts
    /// (before a layout or at the end) and optionally creates copies. Logic lives in <see cref="MoveCopyLayoutViewModel"/>.
    /// </summary>
    public partial class MoveCopyLayoutWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The dialog's view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="model"/> is null.</exception>
        public MoveCopyLayoutWindow(MoveCopyLayoutViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
        }

        /// <summary>Gets the dialog's view model.</summary>
        public MoveCopyLayoutViewModel Model { get; }

        /// <summary>Gets the dialog's content, so tests can inspect or render it without showing a window.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over <paramref name="owner"/>; returns true when OK was pressed.</summary>
        /// <param name="owner">The owner window; null for none.</param>
        /// <param name="model">The dialog's view model.</param>
        /// <returns><see langword="true"/> when accepted.</returns>
        public static bool Show(Window owner, MoveCopyLayoutViewModel model)
        {
            var dialog = new MoveCopyLayoutWindow(model);

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog.ShowDialog() == true;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DragMove();
            }
        }

        private void OnTargetsDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Model.CanOk)
            {
                DialogResult = true;
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (Model.CanOk)
            {
                DialogResult = true;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
