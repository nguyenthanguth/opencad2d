using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Attribute Order dialog, which BATTORDER shows for the block open in the Block Editor: the tags in order, Move Up
    /// and Move Down (Alt with the arrow keys), OK and Cancel. Its logic is <see cref="AttributeOrderViewModel"/>.
    /// </summary>
    public partial class AttributeOrderWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public AttributeOrderWindow(AttributeOrderViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Loaded += (sender, e) => List.Focus();
        }

        /// <summary>Gets the view model.</summary>
        public AttributeOrderViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, AttributeOrderViewModel model)
        {
            var dialog = new AttributeOrderWindow(model);

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            dialog.ShowDialog();
        }

        private void OnListKey(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0)
            {
                return;
            }

            ICommand move =
                e.SystemKey == Key.Up ? Model.MoveUpCommand
                : e.SystemKey == Key.Down ? Model.MoveDownCommand
                : null;

            if (move != null && move.CanExecute(null))
            {
                move.Execute(null);
                e.Handled = true;
            }
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            Model.Ok();
            Close();
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
