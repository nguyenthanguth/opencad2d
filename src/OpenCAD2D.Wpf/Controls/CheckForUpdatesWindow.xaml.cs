using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Check for Updates dialog: one window, owned by the main window and not modal, whose content follows the state of its
    /// view model (<see cref="CheckForUpdatesViewModel"/>). One is open at a time: CHECKUPDATES while it is open brings it to the
    /// front.
    /// </summary>
    public partial class CheckForUpdatesWindow : Window
    {
        private static CheckForUpdatesWindow _open;

        /// <summary>Makes the window over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public CheckForUpdatesWindow(CheckForUpdatesViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            CadDialogFit.KeepCentred(this);
            model.CloseRequested += OnCloseRequested;
            Closed += (s, e) =>
            {
                model.CloseRequested -= OnCloseRequested;
                model.WindowClosed();

                if (ReferenceEquals(_open, this))
                {
                    _open = null;
                }
            };
        }

        /// <summary>Gets the view model.</summary>
        public CheckForUpdatesViewModel Model { get; }

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the window over a window, or brings the one open to the front.</summary>
        /// <param name="owner">The window it is shown over, the main window; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void ShowUpdates(Window owner, CheckForUpdatesViewModel model)
        {
            if (_open != null && ReferenceEquals(_open.Model, model))
            {
                if (_open.WindowState == WindowState.Minimized)
                {
                    _open.WindowState = WindowState.Normal;
                }

                _open.Activate();
                return;
            }

            var window = new CheckForUpdatesWindow(model) { Owner = owner };
            _open = window;
            window.Show();
        }

        private void OnCloseRequested(object sender, EventArgs e) => Close();

        private void OnClose(object sender, RoutedEventArgs e) => Model.Close();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
