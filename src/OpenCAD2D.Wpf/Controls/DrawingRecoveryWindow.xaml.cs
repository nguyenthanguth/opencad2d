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
        private static Window _pendingOwner;
        private static DrawingRecoveryViewModel _pendingModel;
        private static Action<DrawingRecoveryWindow> _pendingShow;

        /// <summary>The palette of <see cref="Show"/>, with the showing of a new window left to <paramref name="show"/>.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <param name="show">Shows a window made here; not called for the palette open already.</param>
        /// <returns>The palette that holds the model, or null when deferred until an unshown owner finishes rendering.</returns>
        internal static DrawingRecoveryWindow Open(
            Window owner,
            DrawingRecoveryViewModel model,
            Action<DrawingRecoveryWindow> show
        )
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            if (_open != null)
            {
                if (!ReferenceEquals(_open.Model, model))
                {
                    _open.Model?.CancelScan();
                }

                _open.Model = model;
                _open.DataContext = model;
                _open.Activate();
                return _open;
            }

            // When start-up recovery triggers before the main window is shown, wait until ContentRendered so Owner is valid.
            if (owner != null && !owner.IsVisible)
            {
                if (_pendingOwner != owner)
                {
                    _pendingModel?.CancelScan();
                    ClearPending();
                    _pendingOwner = owner;
                    owner.ContentRendered += OnPendingOwnerRendered;
                    owner.Closed += OnPendingOwnerClosed;
                }
                else if (!ReferenceEquals(_pendingModel, model))
                {
                    _pendingModel?.CancelScan();
                }

                _pendingModel = model;
                _pendingShow = show;
                return null;
            }

            ClearPending();
            var window = new DrawingRecoveryWindow(model) { Owner = owner };
            _open = window;
            window.Closed += (s, e) =>
            {
                window.Model?.CancelScan();
                _open = null;
            };
            show(window);
            return window;
        }

        private static void OnPendingOwnerRendered(object sender, EventArgs e)
        {
            Window owner = _pendingOwner;
            DrawingRecoveryViewModel model = _pendingModel;
            Action<DrawingRecoveryWindow> show = _pendingShow;
            ClearPending();

            if (owner != null && owner.IsVisible && model != null && show != null)
            {
                Open(owner, model, show);
            }
        }

        private static void OnPendingOwnerClosed(object sender, EventArgs e)
        {
            _pendingModel?.CancelScan();
            ClearPending();
        }

        private static void ClearPending()
        {
            if (_pendingOwner != null)
            {
                _pendingOwner.ContentRendered -= OnPendingOwnerRendered;
                _pendingOwner.Closed -= OnPendingOwnerClosed;
                _pendingOwner = null;
            }

            _pendingModel = null;
            _pendingShow = null;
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
