using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Where a style preview shows its sample: the point in the middle and the scale, in the preview's own units, and whether the
    /// user moved or zoomed it there (else the whole sample is shown).
    /// </summary>
    internal struct StylePreviewPlace
    {
        internal StylePreviewPlace(double x, double y, double scale, bool zoomed)
        {
            X = x;
            Y = y;
            Scale = scale;
            Zoomed = zoomed;
        }

        internal double X { get; }

        internal double Y { get; }

        internal double Scale { get; }

        internal bool Zoomed { get; }
    }

    /// <summary>What a style preview does for the hand on it (<see cref="StylePreviewGestures"/>): every point and length in device-independent pixels.</summary>
    internal interface IStylePreviewSurface
    {
        /// <summary>Gets whether a sample is drawn, so that it can be moved and zoomed.</summary>
        bool CanMove { get; }

        /// <summary>Gets or sets where the sample is shown; set, nothing is drawn again (<see cref="Redraw"/>).</summary>
        StylePreviewPlace Place { get; set; }

        /// <summary>Draws again.</summary>
        void Redraw();

        /// <summary>Moves the sample by a distance of the screen.</summary>
        void MoveBy(Vector by);

        /// <summary>Zooms about a point by a factor.</summary>
        void ZoomAtDip(Point at, double factor);

        /// <summary>Shows the whole sample.</summary>
        void Fit();

        /// <summary>Lights the part under the pointer and sets the cursor.</summary>
        void PointAt(Point at);

        /// <summary>No part is under the pointer: it left, or it moves the sample.</summary>
        void PointerGone();

        /// <summary>A click: a press and a release on the preview that moved nothing.</summary>
        void Clicked();
    }

    /// <summary>
    /// The hand on a style preview, the one code of the previews of the dimension, multileader and table styles: a drag of the
    /// left or the wheel button moves the sample under the pointer, Esc puts it back; the wheel zooms about the pointer; a double
    /// click shows the whole sample (Fit); with the keyboard focus the arrows move it, + and - zoom and Home shows it whole.
    /// </summary>
    internal sealed class StylePreviewGestures
    {
        /// <summary>The factor one notch of the wheel zooms by.</summary>
        internal const double WheelFactor = 1.2;

        /// <summary>How far, in device-independent pixels, an arrow key moves the sample.</summary>
        private const double KeyStep = 32.0;

        private readonly FrameworkElement _element;
        private readonly IStylePreviewSurface _surface;

        // A press of the left or the wheel button held on the preview: where it went down, what the view was then, where the
        // drag has come to, whether it has moved the sample, and the root of the tree whose Esc is heard meanwhile (the focus
        // stays where the user left it).
        private Point? _pressed;
        private MouseButton _pressedButton;
        private StylePreviewPlace _pressedPlace;
        private Point _dragAt;
        private bool _moving;
        private bool _doubleClicked;
        private UIElement _keysFrom;

        internal StylePreviewGestures(FrameworkElement element, IStylePreviewSurface surface)
        {
            _element = element;
            _surface = surface;
            element.Focusable = true;
            element.Unloaded += (s, e) => End(false);
            element.MouseMove += OnMouseMove;
            element.MouseLeave += (s, e) => _surface.PointerGone();
            element.MouseWheel += OnMouseWheel;
            element.MouseLeftButtonUp += OnLeftUp;
            element.MouseDown += OnMouseDown;
            element.MouseUp += OnMouseUp;
            element.LostMouseCapture += (s, e) => End(false);
            element.LostKeyboardFocus += (s, e) => End(false);
            element.KeyDown += OnKeyDown;
        }

        /// <summary>Gets or sets where the pointer of a mouse event is, instead of asking the event: for a test with no window.</summary>
        internal Func<MouseEventArgs, Point> Pointer { get; set; }

        /// <summary>Gets whether a button held is moving the sample.</summary>
        internal bool IsMoving => _moving;

        private Point PositionOf(MouseEventArgs e) => Pointer != null ? Pointer(e) : e.GetPosition(_element);

        // A press held: the mouse is this preview's until the button is let go, and Esc is heard wherever the focus is.
        private void Begin(Point at, MouseButton button)
        {
            if (_pressed.HasValue || !_surface.CanMove)
            {
                return;
            }

            _pressed = at;
            _pressedButton = button;
            _pressedPlace = _surface.Place;
            _dragAt = at;
            _keysFrom = _element;

            for (DependencyObject d = _element; d != null; d = VisualTreeHelper.GetParent(d))
            {
                _keysFrom = d as UIElement ?? _keysFrom;
            }

            _keysFrom.PreviewKeyDown += OnKeyWhilePressed;
            _element.CaptureMouse();
        }

        /// <summary>
        /// Ends a press however it ends (the button let go, Esc, the mouse or the focus taken, the window gone), the view put back
        /// to what it was before the press where asked.
        /// </summary>
        internal void End(bool putBack)
        {
            if (!_pressed.HasValue)
            {
                return;
            }

            bool moved = _moving;
            _pressed = null;
            _moving = false;
            _keysFrom.PreviewKeyDown -= OnKeyWhilePressed;
            _keysFrom = null;

            if (_element.IsMouseCaptured)
            {
                _element.ReleaseMouseCapture();
            }

            if (!moved)
            {
                return;
            }

            if (putBack)
            {
                _surface.Place = _pressedPlace;
            }

            _element.Cursor = Cursors.Arrow;
            _surface.Redraw();
        }

        private void OnKeyWhilePressed(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _moving)
            {
                End(true);
                e.Handled = true;
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            Point at = PositionOf(e);

            if (_pressed is Point pressed)
            {
                Vector by = at - pressed;

                if (
                    !_moving
                    && (
                        Math.Abs(by.X) > SystemParameters.MinimumHorizontalDragDistance
                        || Math.Abs(by.Y) > SystemParameters.MinimumVerticalDragDistance
                    )
                )
                {
                    _moving = true;
                    _surface.PointerGone();
                    _element.Cursor = Cursors.Hand;
                }

                if (_moving)
                {
                    // From where the drag was last, so that a wheel, a key or Fit in the middle of it is not undone.
                    Vector step = at - _dragAt;
                    _dragAt = at;
                    _surface.MoveBy(step);
                    return;
                }
            }

            _surface.PointAt(at);
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            _surface.ZoomAtDip(PositionOf(e), Math.Pow(WheelFactor, e.Delta / 120.0));
            e.Handled = true;
        }

        /// <summary>The left button pressed, which each preview gives from its override: a double click shows all, else the press is held.</summary>
        internal void LeftDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2)
            {
                _doubleClicked = true;
                _surface.Fit();
                e.Handled = true;
            }
            else
            {
                _doubleClicked = false;
                Begin(PositionOf(e), MouseButton.Left);
            }
        }

        private void OnLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (_doubleClicked)
            {
                _doubleClicked = false;
                return;
            }

            // A click is a press and a release on the preview that moved nothing.
            if (!_pressed.HasValue || _pressedButton != MouseButton.Left)
            {
                return;
            }

            bool moved = _moving;
            End(false);

            // What is under the pointer now: a drag dropped it, and a click may come with no move before it.
            _surface.PointAt(PositionOf(e));

            if (!moved)
            {
                _surface.Clicked();
            }
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle)
            {
                return;
            }

            if (e.ClickCount >= 2)
            {
                _surface.Fit();
            }
            else
            {
                Begin(PositionOf(e), MouseButton.Middle);
            }

            e.Handled = true;
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle && _pressedButton == MouseButton.Middle)
            {
                End(false);
                _surface.PointAt(PositionOf(e));
                e.Handled = true;
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled || !_surface.CanMove)
            {
                return;
            }

            var middle = new Point(_element.ActualWidth / 2.0, _element.ActualHeight / 2.0);

            switch (e.Key)
            {
                case Key.Left:
                    _surface.MoveBy(new Vector(-KeyStep, 0.0));
                    break;
                case Key.Right:
                    _surface.MoveBy(new Vector(KeyStep, 0.0));
                    break;
                case Key.Up:
                    _surface.MoveBy(new Vector(0.0, -KeyStep));
                    break;
                case Key.Down:
                    _surface.MoveBy(new Vector(0.0, KeyStep));
                    break;
                case Key.Add:
                case Key.OemPlus:
                    _surface.ZoomAtDip(middle, WheelFactor);
                    break;
                case Key.Subtract:
                case Key.OemMinus:
                    _surface.ZoomAtDip(middle, 1.0 / WheelFactor);
                    break;
                case Key.Home:
                    _surface.Fit();
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }
    }
}
