using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Viewer
{
    /// <summary>
    /// Shows a drawing to look at: the middle or the left button drags it, the wheel zooms 1.2 times a notch about the cursor,
    /// and a double click of the middle button zooms to the extents, as AutoCAD does. Nothing is picked or changed. It keeps
    /// what it drew of the list, so the drawing may be edited or closed while it is shown. It needs no WPF window: it works
    /// the same as the child of a Windows Forms <c>ElementHost</c>.
    /// </summary>
    public sealed class CadViewer : FrameworkElement
    {
        private const double WheelFactor = 1.2;

        private const double ExtentsMargin = 0.05;

        /// <summary>Identifies <see cref="Drawing"/>.</summary>
        public static readonly DependencyProperty DrawingProperty = DependencyProperty.Register(
            nameof(Drawing),
            typeof(DisplayList2),
            typeof(CadViewer),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
                ((CadViewer)d).Rebuild(true)
            )
        );

        /// <summary>Identifies <see cref="BackgroundColor"/>.</summary>
        public static readonly DependencyProperty BackgroundColorProperty = DependencyProperty.Register(
            nameof(BackgroundColor),
            typeof(Color),
            typeof(CadViewer),
            new FrameworkPropertyMetadata(
                Color.FromRgb(0x21, 0x28, 0x30),
                FrameworkPropertyMetadataOptions.AffectsRender,
                (d, e) => ((CadViewer)d).Rebuild(false)
            )
        );

        /// <summary>Identifies <see cref="ShowLineWeights"/>.</summary>
        public static readonly DependencyProperty ShowLineWeightsProperty = DependencyProperty.Register(
            nameof(ShowLineWeights),
            typeof(bool),
            typeof(CadViewer),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
                ((CadViewer)d).Rebuild(false)
            )
        );

        // What the scene of the whole drawing may hand WPF, in pixels: single precision is 0.25 pixels at twice this.
        internal const double MostPixels = 2097152.0;

        // How far a window reaches beyond the view on each side, in views.
        private const double WindowViews = 1.5;

        private ViewerScene _scene;

        // The scene of the part around the view, made where the whole one would be drawn off its place.
        private ViewerScene _near;
        private bool _fit;
        private Point _last;
        private bool _dragging;

        /// <summary>Makes a viewer that shows nothing until <see cref="Drawing"/> is set.</summary>
        public CadViewer()
        {
            ClipToBounds = true;

            // Taken at a click, for where Windows sends the wheel to the window with the focus, as inside a form.
            Focusable = true;
            FocusVisualStyle = null;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        }

        /// <summary>
        /// Gets or sets the drawing shown, a list of <see cref="CadDocument.GetDisplay"/> of a document readied by
        /// <see cref="CadDrawing.Prepare"/>; null shows the background alone. Setting it zooms to its extents.
        /// </summary>
        public DisplayList2 Drawing
        {
            get => (DisplayList2)GetValue(DrawingProperty);
            set => SetValue(DrawingProperty, value);
        }

        /// <summary>
        /// Gets or sets the ground the drawing is shown on, AutoCAD's dark model space (33, 40, 48) by default; white for a
        /// layout's sheet. Colour 7 turns black on a light ground.
        /// </summary>
        public Color BackgroundColor
        {
            get => (Color)GetValue(BackgroundColorProperty);
            set => SetValue(BackgroundColorProperty, value);
        }

        /// <summary>Gets or sets whether lines are as wide as their lineweights, true by default.</summary>
        public bool ShowLineWeights
        {
            get => (bool)GetValue(ShowLineWeightsProperty);
            set => SetValue(ShowLineWeightsProperty, value);
        }

        // The part of the drawing shown, in WPF units of the control.
        internal CadView View { get; private set; }

        /// <summary>Shows the whole drawing, a twentieth of the control left round it.</summary>
        public void ZoomExtents()
        {
            _fit = true;
            Fit();
            InvalidateVisual();
        }

        internal void PanBy(double dx, double dy)
        {
            Fit();
            View?.Pan(dx, dy);
            InvalidateVisual();
        }

        internal void ZoomAt(Point at, double factor)
        {
            Fit();
            View?.ZoomAt(at.X, at.Y, factor);
            InvalidateVisual();
        }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext drawingContext)
        {
            var bounds = new Rect(RenderSize);
            var ground = new SolidColorBrush(BackgroundColor);
            ground.Freeze();
            drawingContext.DrawRectangle(ground, null, bounds);
            Fit();

            if (_scene == null || View == null)
            {
                return;
            }

            double scale = View.PixelsPerUnit;
            Affine2 m = View.DrawingToScreen;
            ViewerScene scene = SceneAt(scale, View.VisibleBox);
            double x = scene.OriginX;
            double y = scene.OriginY;

            // The scene is laid out from its origin with y down, the view from the drawing's own origin with y up.
            double u = scene.Unit;
            drawingContext.PushTransform(
                new MatrixTransform(m.A / u, m.B / u, -m.C / u, -m.D / u, m.X(x, y), m.Y(x, y))
            );
            scene.Draw(drawingContext, scale, View.VisibleBox);
            drawingContext.Pop();
        }

        /// <inheritdoc/>
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            View?.Resize(RenderSize.Width, RenderSize.Height);
            InvalidateVisual();
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAt(e.GetPosition(this), Math.Pow(WheelFactor, e.Delta / 120.0));
            e.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Middle)
            {
                return;
            }

            if (e.ChangedButton == MouseButton.Middle && e.ClickCount == 2)
            {
                ZoomExtents();
            }
            else
            {
                Focus();
                _last = e.GetPosition(this);
                _dragging = CaptureMouse();
            }

            e.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (!_dragging)
            {
                return;
            }

            // A button let go where no message of it came, as over another program's window.
            if (e.LeftButton != MouseButtonState.Pressed && e.MiddleButton != MouseButtonState.Pressed)
            {
                ReleaseMouseCapture();
                _dragging = false;
                return;
            }

            Point at = e.GetPosition(this);
            PanBy(at.X - _last.X, at.Y - _last.Y);
            _last = at;
        }

        /// <inheritdoc/>
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);

            if (_dragging && (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Middle))
            {
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _dragging = false;
        }

        // The scene of the whole drawing, or at a deep zoom that of the window round the view.
        private ViewerScene SceneAt(double scale, DisplayBox visible)
        {
            if (!(_scene.Reach * scale > MostPixels))
            {
                _near = null;
                return _scene;
            }

            if (_near == null || !_near.Serves(visible, scale))
            {
                double x = WindowViews * visible.Width;
                double y = WindowViews * visible.Height;
                var window = new ViewerWindow(
                    new DisplayBox(visible.MinX - x, visible.MinY - y, visible.MaxX + x, visible.MaxY + y),
                    scale
                );
                _near = new ViewerScene(Drawing, ViewerScene.RgbOf(BackgroundColor), ShowLineWeights, window, _scene);
            }

            return _near;
        }

        private void Rebuild(bool fit)
        {
            _near = null;
            _scene =
                Drawing == null ? null : new ViewerScene(Drawing, ViewerScene.RgbOf(BackgroundColor), ShowLineWeights);
            _fit |= fit;
        }

        // Fits the extents once there is a size to fit them to, where it was asked for.
        private void Fit()
        {
            double width = RenderSize.Width;
            double height = RenderSize.Height;

            if (_scene == null || !(width > 0.0) || !(height > 0.0))
            {
                return;
            }

            if (View == null)
            {
                View = new CadView(width, height);
                _fit = true;
            }

            View.Resize(width, height);

            if (_fit)
            {
                View.ZoomTo(_scene.Extents, ExtentsMargin);
                _fit = false;
            }
        }
    }
}
