using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Check Standards - Check Complete: what the check found, what was fixed, ignored and left, and Check Again.
    /// </summary>
    public partial class CheckStandardsCompleteWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public CheckStandardsCompleteWindow(CheckStandardsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
        }

        /// <summary>Gets the view model.</summary>
        public CheckStandardsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the totals over a window.</summary>
        /// <param name="owner">The window they are shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True for Check Again.</returns>
        public static bool Show(Window owner, CheckStandardsViewModel model) =>
            new CheckStandardsCompleteWindow(model) { Owner = owner }.ShowDialog() == true;

        private void OnAgain(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnClose(object sender, RoutedEventArgs e) => Close();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
