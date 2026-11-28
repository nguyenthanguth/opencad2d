using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Drawing Recovery Manager palette, which DRAWINGRECOVERY shows, as a window that stays beside the drawing
    /// until closed; its logic is <see cref="DrawingRecoveryViewModel"/>.
    /// </summary>
    public partial class DrawingRecoveryWindow : Window
    {
        /// <summary>Makes the palette over its view model.</summary>
        /// <param name="model">The view model.</param>
        public DrawingRecoveryWindow(DrawingRecoveryViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
        }

        /// <summary>Gets the view model.</summary>
        public DrawingRecoveryViewModel Model { get; private set; }

        /// <summary>Gets the palette's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>
        /// Shows the palette over a window, not waiting for it to close: the one open already is brought to the front and given
        /// the new list of copies, as AutoCAD shows one Drawing Recovery Manager.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, DrawingRecoveryViewModel model) => Open(owner, model, w => w.Show());

        private static DrawingRecoveryWindow _open;

        /// <summary>The palette of <see cref="Show"/>, with the showing of a new window left to <paramref name="show"/>.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <param name="show">Shows a window made here; not called for the palette open already.</param>
        /// <returns>The palette that holds the model.</returns>
        internal static DrawingRecoveryWindow Open(
            Window owner,
            DrawingRecoveryViewModel model,
            Action<DrawingRecoveryWindow> show
        )
        {
            if (_open != null)
            {
                _open.Model = model ?? throw new ArgumentNullException(nameof(model));
                _open.DataContext = model;
                _open.Activate();
                return _open;
            }

            var window = new DrawingRecoveryWindow(model) { Owner = owner };
            _open = window;
            window.Closed += (s, e) => _open = null;
            show(window);
            return window;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOpen(object sender, RoutedEventArgs e) => Model.Open();

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
