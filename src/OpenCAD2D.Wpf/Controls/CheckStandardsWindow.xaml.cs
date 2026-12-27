using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// CHECKSTANDARDS, AutoCAD's Check Standards: a problem at a time, its replacements and the preview of a fix. It closes
    /// when every problem has been passed, for <see cref="CheckStandardsCompleteWindow"/>. Its logic is
    /// <see cref="CheckStandardsViewModel"/>.
    /// </summary>
    public partial class CheckStandardsWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public CheckStandardsWindow(CheckStandardsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.Closed += Finish;
            model.Moved += OnMoved;
        }

        /// <summary>Gets the view model.</summary>
        public CheckStandardsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>
        /// Shows Check Standards over a window, then Check Complete, and again for Check Again. A check with nothing to show goes to
        /// Check Complete at once.
        /// </summary>
        /// <param name="owner">The window they are shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, CheckStandardsViewModel model)
        {
            while (true)
            {
                if (!model.IsComplete)
                {
                    var check = new CheckStandardsWindow(model) { Owner = owner };
                    check.ShowDialog();
                    check.Detach();

                    if (!model.IsComplete)
                    {
                        return;
                    }
                }

                if (!CheckStandardsCompleteWindow.Show(owner, model))
                {
                    return;
                }

                model.Start();
            }
        }

        /// <summary>Stops listening to the view model, once the window is gone.</summary>
        internal void Detach()
        {
            Model.Closed -= Finish;
            Model.Moved -= OnMoved;
        }

        private void Finish()
        {
            if (IsVisible)
            {
                Close();
            }
        }

        private void OnMoved()
        {
            if (Model.IsComplete)
            {
                Finish();
            }
        }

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
