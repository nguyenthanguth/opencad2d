using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The preview of a dimension or multileader style, drawn at the real size and the real scale of the display: the sample of a
    /// <see cref="StylePreviewViewModel"/> rendered by the canvas's renderer into a picture of as many device pixels as the frame
    /// has (shown one pixel to a pixel, so lines stay sharp at 150 %), the lit parts in the accent and the rest faded, with the
    /// callout of the distance a field sets and a magnifier for a small one drawn over it as vectors. A drag of the left or the
    /// wheel button moves the sample under the pointer, the wheel zooms about the pointer, a double click shows the whole sample
    /// (Fit), and with the keyboard focus the arrows move it, + and - zoom and Home shows it whole; some of the sample always
    /// stays in the frame. The part under the pointer lights with a tooltip and a click on it goes to the field that sets it.
    /// </summary>
    public sealed class StylePreviewView : FrameworkElement
    {
        /// <summary>The view model drawn.</summary>
        public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
            nameof(Model),
            typeof(StylePreviewViewModel),
            typeof(StylePreviewView),
            new FrameworkPropertyMetadata(null, (d, e) => ((StylePreviewView)d).OnModelChanged(e))
        );

        /// <summary>How far, in device-independent pixels, a part may lie from the pointer to be the one hovered.</summary>
        private const double HoverReach = 6.0;

        /// <summary>The factor one notch of the wheel zooms by.</summary>
        private const double WheelFactor = 1.2;

        /// <summary>The length on screen, in device-independent pixels, below which a callout gets a magnifier.</summary>
        private const double SmallCallout = 16.0;

        /// <summary>How far, in device-independent pixels, an arrow key moves the sample.</summary>
        private const double KeyStep = 32.0;

        /// <summary>How deep into the frame, in device-independent pixels, something of the sample must reach after a move or a zoom.</summary>
        private const double KeepInSight = 24.0;

        private CadView _view;
        private CadStyleSample _shown;
        private DisplayBox _fitBounds = DisplayBox.Empty;
        private bool _zoomed;
        private double _centreX;
        private double _centreY;
        private double _ppuDip = 1.0;
        private double _fitPpuDip = 1.0;
        private BitmapSource _picture;
        private BitmapSource _inset;
        private CadView _insetView;
        private Rect _insetFrame;
        private double _insetZoom;
        private CadStyleMeasure _magnified;
        private Point _pointer;
        private bool _pointerIn;
        private double _drawnDpi;
        private bool _redrawPending;
        private StylePreviewViewModel _subscribed;

        // A press of the left or the wheel button held on the frame: where it went down, what the view was then, whether it has
        // moved the sample, and the root of the tree whose Esc is heard meanwhile (the focus stays where the user left it).
        private Point? _pressed;
        private MouseButton _pressedButton;
        private double _pressedCentreX;
        private double _pressedCentreY;
        private bool _pressedZoomed;
        private bool _moving;
        private UIElement _keysFrom;

        /// <summary>Makes a preview.</summary>
        public StylePreviewView()
        {
            ClipToBounds = true;
            Focusable = true;
            Unloaded += (s, e) => EndPress(false);
            SnapsToDevicePixels = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        /// <summary>Gets or sets the view model drawn.</summary>
        public StylePreviewViewModel Model
        {
            get => (StylePreviewViewModel)GetValue(ModelProperty);
            set => SetValue(ModelProperty, value);
        }

        /// <summary>Gets the picture of the sample as last drawn, as many device pixels as the frame has; null before the first draw.</summary>
        internal BitmapSource Picture => _picture;

        /// <summary>Gets the view of the sample as last drawn, in device pixels; null before the first draw.</summary>
        internal CadView View => _view;

        /// <summary>Gets the display's scale this preview is drawn at: 1 at 96 dots an inch, 1.5 at 150 %.</summary>
        internal double Dpi => DpiOverride ?? VisualTreeHelper.GetDpi(this).DpiScaleX;

        /// <summary>Gets or sets a scale to draw at instead of the display's, for a preview that is drawn with no window to give it one (a test, a screenshot); null for the display's.</summary>
        internal double? DpiOverride { get; set; }

        /// <summary>Gets or sets where the pointer of a mouse event is, instead of asking the event: for a test with no window.</summary>
        internal Func<MouseEventArgs, Point> Pointer { get; set; }

        /// <summary>Gets whether a button held on the frame is moving the sample.</summary>
        internal bool IsMoving => _moving;

        /// <summary>Gets the callout the magnifier shows, if one is drawn.</summary>
        internal CadStyleMeasure Magnified => _magnified;

        /// <summary>Gets the rectangle of the magnifier's inset, in device-independent pixels; empty where none is drawn.</summary>
        internal Rect InsetFrame => _magnified == null ? Rect.Empty : _insetFrame;

        /// <summary>Gets how many times the magnifier magnifies; 0 where none is drawn.</summary>
        internal double InsetZoom => _magnified == null ? 0.0 : _insetZoom;

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize) =>
            new Size(
                double.IsInfinity(availableSize.Width) ? 432.0 : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? 340.0 : availableSize.Height
            );

        /// <inheritdoc/>
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            Redraw();
        }

        /// <inheritdoc/>
        protected override void OnDpiChanged(DpiScale oldDpiScaleInfo, DpiScale newDpiScaleInfo)
        {
            base.OnDpiChanged(oldDpiScaleInfo, newDpiScaleInfo);
            Redraw();
        }

        private void OnModelChanged(DependencyPropertyChangedEventArgs e)
        {
            if (_subscribed != null)
            {
                _subscribed.PropertyChanged -= OnModelPropertyChanged;
                _subscribed.FitRequested -= OnFitRequested;
            }

            EndPress(false);
            _zoomed = false;
            _subscribed = e.NewValue as StylePreviewViewModel;

            if (_subscribed != null)
            {
                _subscribed.PropertyChanged += OnModelPropertyChanged;
                _subscribed.FitRequested += OnFitRequested;
            }

            RequestRedraw();
        }

        private void OnFitRequested(object sender, EventArgs e) => Fit();

        // The zoom percent is what a redraw reports (Rebuild sets it), not something to draw again for.
        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(StylePreviewViewModel.ZoomPercent))
            {
                RequestRedraw();
            }
        }

        /// <summary>Draws again soon, once for however many changes come together (a keystroke changes the sample and the parts lit).</summary>
        private void RequestRedraw()
        {
            if (_redrawPending)
            {
                return;
            }

            _redrawPending = true;
            Dispatcher.BeginInvoke(
                DispatcherPriority.Render,
                new Action(() =>
                {
                    _redrawPending = false;
                    Redraw();
                })
            );
        }

        /// <summary>Shows the whole sample again.</summary>
        internal void Fit()
        {
            _zoomed = false;
            Redraw();
        }

        /// <summary>
        /// Draws the sample into a picture of the frame's size in device pixels, the magnifier's inset if a callout is small, and
        /// asks for the overlay to be drawn over it. A change of the sample keeps the view the user moved or zoomed to (the whole
        /// sample stays shown while nobody did), and another tab's sample is shown whole.
        /// </summary>
        internal void Redraw()
        {
            if (Rebuild())
            {
                InvalidateVisual();
            }
        }

        /// <summary>Makes the picture and the magnifier; false where there is nothing to draw yet (no view model, no size).</summary>
        private bool Rebuild()
        {
            StylePreviewViewModel model = Model;

            if (model == null || ActualWidth < 1.0 || ActualHeight < 1.0)
            {
                return false;
            }

            double dpi = Dpi;
            _drawnDpi = dpi;
            int width = (int)Math.Ceiling(ActualWidth * dpi);
            int height = (int)Math.Ceiling(ActualHeight * dpi);
            CadStyleSample sample = model.Sample;
            CadFonts fonts = model.Fonts;
            DisplayBox bounds = CadStylePreview.BoundsOf(sample, fonts);
            bool refit = !_zoomed || _shown == null || _shown.Kind != sample.Kind;

            if (!ReferenceEquals(_shown, sample))
            {
                _shown = sample;
                _fitBounds = bounds;
            }

            var fit = new CadView(width, height);

            if (!bounds.IsEmpty)
            {
                fit.ZoomTo(bounds, 0.08);
            }

            _fitPpuDip = fit.PixelsPerUnit / dpi;

            if (refit)
            {
                _zoomed = false;
                _centreX = fit.CenterX;
                _centreY = fit.CenterY;
                _ppuDip = _fitPpuDip;
            }
            else
            {
                KeepSampleInSight(sample, fonts);
            }

            _view = new CadView(width, height);
            _view.Set(_centreX, _centreY, _ppuDip * dpi);
            model.ZoomPercent = Math.Round(_ppuDip / _fitPpuDip * 100.0);
            IReadOnlyList<string> lit = model.LitHandles;
            _picture = CadStylePreview.Render(
                sample,
                fonts,
                _view,
                StylePreviewViewModel.Ground,
                lit,
                width,
                height,
                dpi,
                model.HoverPart != CadStylePart.None
            );
            DrawMagnifier(model, sample, fonts, lit, dpi);
            return true;
        }

        /// <summary>
        /// Moves the middle of the view as little as it takes for something of the sample to reach <see cref="KeepInSight"/> into
        /// the frame, so that no move and no zoom leaves an empty frame.
        /// </summary>
        private void KeepSampleInSight(CadStyleSample sample, CadFonts fonts)
        {
            double halfX = (ActualWidth / 2.0 - Math.Min(KeepInSight, ActualWidth / 4.0)) / _ppuDip;
            double halfY = (ActualHeight / 2.0 - Math.Min(KeepInSight, ActualHeight / 4.0)) / _ppuDip;
            CadDocument document = CadStylePreview.DocumentOf(sample, fonts);
            double x = _centreX;
            double y = _centreY;
            double best = double.PositiveInfinity;

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                DisplayBox box = item.Bounds;

                if (box.IsEmpty)
                {
                    continue;
                }

                double toX = Math.Max(box.MinX - halfX, Math.Min(box.MaxX + halfX, _centreX));
                double toY = Math.Max(box.MinY - halfY, Math.Min(box.MaxY + halfY, _centreY));
                double far = (toX - _centreX) * (toX - _centreX) + (toY - _centreY) * (toY - _centreY);

                if (far < best)
                {
                    best = far;
                    x = toX;
                    y = toY;
                }
            }

            _centreX = x;
            _centreY = y;
        }

        /// <summary>Makes the magnifier's inset where the callout of the field active is under 16 device-independent pixels long.</summary>
        private void DrawMagnifier(
            StylePreviewViewModel model,
            CadStyleSample sample,
            CadFonts fonts,
            IReadOnlyList<string> lit,
            double dpi
        )
        {
            _magnified = null;
            _inset = null;

            // Not while the sample moves: it would stand in the way, and be made again at every step.
            if (_moving)
            {
                return;
            }

            foreach (CadStyleMeasure measure in model.Measures)
            {
                if (StylePreviewSource.IsGhost(measure.Key) || measure.Angle.HasValue)
                {
                    continue;
                }

                Point a = Dip(_view, measure.From.X, measure.From.Y);
                Point b = Dip(_view, measure.To.X, measure.To.Y);
                double length = (b - a).Length;

                if (length >= SmallCallout)
                {
                    break;
                }

                _insetZoom = length < 6.0 ? 8.0 : 4.0;
                var middle = new Point((measure.From.X + measure.To.X) / 2.0, (measure.From.Y + measure.To.Y) / 2.0);
                Size size = StylePreviewOverlay.InsetSize;
                int w = (int)Math.Ceiling(size.Width * dpi);
                int h = (int)Math.Ceiling(size.Height * dpi);
                _insetView = new CadView(w, h);
                _insetView.Set(middle.X, middle.Y, _ppuDip * dpi * _insetZoom);
                _inset = CadStylePreview.Render(
                    sample,
                    fonts,
                    _insetView,
                    StylePreviewViewModel.Ground,
                    lit,
                    w,
                    h,
                    dpi
                );
                Point centre = new Point((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);
                _insetFrame = FreeCorner(sample, fonts, size, centre);
                _magnified = measure;
                break;
            }
        }

        /// <summary>
        /// The corner of the frame the inset goes in: the one where the sample draws least under it (by the boxes of its items), the one
        /// farthest from the callout where two draw as little.
        /// </summary>
        private Rect FreeCorner(CadStyleSample sample, CadFonts fonts, Size size, Point callout)
        {
            const double Margin = 8.0;
            CadDocument document = CadStylePreview.DocumentOf(sample, fonts);
            var boxes = new List<Rect>();

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                Point p = Dip(_view, item.Bounds.MinX, item.Bounds.MaxY);
                Point q = Dip(_view, item.Bounds.MaxX, item.Bounds.MinY);
                boxes.Add(new Rect(p, q));
            }

            Rect best = Rect.Empty;
            double bestCost = double.PositiveInfinity;
            double bestFar = -1.0;

            foreach (bool right in new[] { false, true })
            {
                foreach (bool bottom in new[] { false, true })
                {
                    var frame = new Rect(
                        new Point(
                            right ? ActualWidth - size.Width - Margin : Margin,
                            bottom ? ActualHeight - size.Height - Margin : Margin
                        ),
                        size
                    );
                    double cost = 0.0;

                    foreach (Rect box in boxes)
                    {
                        Rect common = Rect.Intersect(box, frame);
                        cost += common.IsEmpty ? 0.0 : common.Width * common.Height;
                    }

                    double far = (new Point(frame.X + size.Width / 2.0, frame.Y + size.Height / 2.0) - callout).Length;

                    if (cost < bestCost - 1E-6 || (cost <= bestCost + 1E-6 && far > bestFar))
                    {
                        best = frame;
                        bestCost = Math.Min(bestCost, cost);
                        bestFar = far;
                    }
                }
            }

            return best;
        }

        private Point Dip(CadView view, double x, double y)
        {
            view.DrawingToPixel(x, y, out double px, out double py);
            double dpi = Dpi;
            return new Point(px / dpi, py / dpi);
        }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext dc)
        {
            // Where the display's scale reached the preview after its picture was made (a window shown on another screen, the root
            // scale set late), the picture is made again at the scale it is drawn at, so that no frame is drawn scaled.
            if (_picture != null && Math.Abs(Dpi - _drawnDpi) > 1E-9)
            {
                Rebuild();
            }

            StylePreviewGround ground = StylePreviewViewModel.Ground;
            var within = new Rect(0.0, 0.0, ActualWidth, ActualHeight);
            dc.DrawRectangle(
                new SolidColorBrush(
                    Color.FromRgb(
                        (byte)(CadStylePreview.GroundColour(ground) >> 16),
                        (byte)(CadStylePreview.GroundColour(ground) >> 8),
                        (byte)CadStylePreview.GroundColour(ground)
                    )
                ),
                null,
                within
            );
            StylePreviewViewModel model = Model;

            if (_picture == null || model == null || _view == null)
            {
                return;
            }

            double dip = Dpi;
            dc.DrawImage(_picture, new Rect(0.0, 0.0, _picture.Width, _picture.Height));
            var middle = Dip(
                _view,
                (_fitBounds.MinX + _fitBounds.MaxX) / 2.0,
                (_fitBounds.MinY + _fitBounds.MaxY) / 2.0
            );
            Draw(dc, model, _view, middle, within, dip);

            if (_magnified != null && _inset != null)
            {
                StylePreviewOverlay.Region(
                    dc,
                    Dip(
                        _view,
                        (_magnified.From.X + _magnified.To.X) / 2.0,
                        (_magnified.From.Y + _magnified.To.Y) / 2.0
                    ),
                    StylePreviewOverlay.InsetSize.Height / 2.0 / _insetZoom,
                    ground
                );
                StylePreviewOverlay.Inset(
                    dc,
                    _insetFrame,
                    _inset,
                    "x" + _insetZoom.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
                    ground,
                    dip
                );
                dc.PushClip(new RectangleGeometry(_insetFrame));
                var origin = new Vector(_insetFrame.X, _insetFrame.Y);
                dc.PushTransform(new TranslateTransform(origin.X, origin.Y));
                var local = new Rect(0.0, 0.0, _insetFrame.Width, _insetFrame.Height);
                Point centre = new Point(local.Width / 2.0, local.Height);
                DrawCallouts(dc, model, _insetView, centre, local, dip, true);
                dc.Pop();
                dc.Pop();
            }

            if (model.Chip.Length > 0)
            {
                var box = StylePreviewOverlay.ChipBox(model.Chip, new Point(0, 0), dip, within, out _);
                Rect beside = model.ChipBesideLit ? LitBox(model) : Rect.Empty;

                if (!beside.IsEmpty)
                {
                    // Above the parts lit, below them where there is no room above.
                    double above = beside.Top - 8.0 - box.Height / 2.0;
                    StylePreviewOverlay.Chip(
                        dc,
                        model.Chip,
                        new Point(
                            beside.Left + beside.Width / 2.0,
                            above - box.Height / 2.0 < 2.0 ? beside.Bottom + 8.0 + box.Height / 2.0 : above
                        ),
                        ground,
                        dip,
                        within
                    );
                }
                else
                {
                    StylePreviewOverlay.Chip(
                        dc,
                        model.Chip,
                        new Point(8.0 + box.Width / 2.0, ActualHeight - 8.0 - box.Height / 2.0),
                        ground,
                        dip,
                        within
                    );
                }
            }

            if (model.HoverPart != CadStylePart.None && _pointerIn)
            {
                StylePreviewOverlay.Tooltip(dc, model.HoverText, _pointer, within, dip);
            }
        }

        private void Draw(
            DrawingContext dc,
            StylePreviewViewModel model,
            CadView view,
            Point away,
            Rect within,
            double dip
        )
        {
            DrawCallouts(dc, model, view, away, within, dip, false);

            if (model.GhostsWordsBox)
            {
                DisplayBox words = WordsBox(model);

                if (!words.IsEmpty)
                {
                    Point p = Dip(view, words.MinX, words.MaxY);
                    Point q = Dip(view, words.MaxX, words.MinY);
                    var box = new Rect(p, q);
                    box.Inflate(2.0, 2.0);
                    StylePreviewOverlay.GhostBox(dc, box, StylePreviewViewModel.Ground);
                }
            }
        }

        /// <summary>Draws the callouts and the ghosts of the field active, over a view of the sample.</summary>
        private void DrawCallouts(
            DrawingContext dc,
            StylePreviewViewModel model,
            CadView view,
            Point away,
            Rect within,
            double dip,
            bool inset
        )
        {
            StylePreviewGround ground = StylePreviewViewModel.Ground;

            foreach (CadStyleMeasure measure in model.Measures)
            {
                Point a = Dip(view, measure.From.X, measure.From.Y);
                Point b = Dip(view, measure.To.X, measure.To.Y);

                if (StylePreviewSource.IsGhost(measure.Key))
                {
                    StylePreviewOverlay.Ghost(dc, a, b, ground);
                }
                else if (measure.Angle.HasValue)
                {
                    if (!inset)
                    {
                        StylePreviewOverlay.ArcCallout(
                            dc,
                            ArcPoints(view, measure),
                            measure.Label,
                            ground,
                            dip,
                            within
                        );
                    }
                }
                else
                {
                    StylePreviewOverlay.Callout(dc, a, b, away, measure.Label, ground, dip, within);
                }
            }
        }

        /// <summary>The points of an angle callout's arc, in device-independent pixels.</summary>
        private IReadOnlyList<Point> ArcPoints(CadView view, CadStyleMeasure measure)
        {
            double dx = measure.To.X - measure.From.X;
            double dy = measure.To.Y - measure.From.Y;
            double radius = Math.Sqrt(dx * dx + dy * dy);
            double start = Math.Atan2(dy, dx);
            double sweep = measure.Angle ?? 0.0;
            const int steps = 24;
            var points = new List<Point>(steps + 1);

            for (int i = 0; i <= steps; i++)
            {
                double t = start + sweep * i / steps;
                points.Add(Dip(view, measure.From.X + radius * Math.Cos(t), measure.From.Y + radius * Math.Sin(t)));
            }

            return points;
        }

        /// <summary>The box of the parts lit, in device-independent pixels; empty where none is lit.</summary>
        private Rect LitBox(StylePreviewViewModel model)
        {
            CadDocument document = CadStylePreview.DocumentOf(model.Sample, model.Fonts);
            var handles = new HashSet<string>(model.LitHandles, StringComparer.Ordinal);
            Rect box = Rect.Empty;

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                if (item.Handle != null && handles.Contains(item.Handle))
                {
                    box.Union(
                        new Rect(
                            Dip(_view, item.Bounds.MinX, item.Bounds.MaxY),
                            Dip(_view, item.Bounds.MaxX, item.Bounds.MinY)
                        )
                    );
                }
            }

            return box;
        }

        /// <summary>The box of the words of the sample, for the ghost of the frame or fill they lack.</summary>
        private DisplayBox WordsBox(StylePreviewViewModel model)
        {
            CadStyleSample sample = model.Sample;
            CadDocument document = CadStylePreview.DocumentOf(sample, model.Fonts);
            var handles = new HashSet<string>(
                sample.Parts.Where(p => p.Part == CadStylePart.Text).SelectMany(p => p.Handles),
                StringComparer.Ordinal
            );
            DisplayBox box = DisplayBox.Empty;

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                if (item.Handle != null && handles.Contains(item.Handle))
                {
                    box = box.Union(item.Bounds);
                }
            }

            return box;
        }

        /// <summary>The part under a point of the frame, as the pointer moved to it finds it; tells the view model.</summary>
        internal CadStylePart HoverAt(Point dip)
        {
            StylePreviewViewModel model = Model;

            if (model == null || _view == null)
            {
                return CadStylePart.None;
            }

            double dpi = Dpi;
            CadStylePart part = CadStylePreview.PartAt(
                model.Sample,
                CadStylePreview.DocumentOf(model.Sample, model.Fonts),
                _view,
                dip.X * dpi,
                dip.Y * dpi,
                HoverReach * dpi
            );
            _pointer = dip;
            _pointerIn = true;
            model.PointerAt(part);
            return part;
        }

        /// <summary>Zooms about a point of the frame by a factor, as a notch of the wheel does.</summary>
        internal void ZoomAtDip(Point dip, double factor)
        {
            if (_view == null)
            {
                return;
            }

            double dpi = Dpi;
            // A view kept through a change of the style may lie outside the limits: a notch then never jumps back into them.
            double next = Math.Max(
                Math.Min(0.25 * _fitPpuDip, _ppuDip),
                Math.Min(Math.Max(40.0 * _fitPpuDip, _ppuDip), _ppuDip * factor)
            );
            _view.ZoomAt(dip.X * dpi, dip.Y * dpi, next / _ppuDip);
            _centreX = _view.CenterX;
            _centreY = _view.CenterY;
            _ppuDip = _view.PixelsPerUnit / dpi;
            _zoomed = true;
            Redraw();
        }

        /// <summary>Moves the sample by a distance of the screen, in device-independent pixels, from where the view's middle is given.</summary>
        private void MoveBy(double fromX, double fromY, Vector by)
        {
            _centreX = fromX - by.X / _ppuDip;
            _centreY = fromY + by.Y / _ppuDip;
            _zoomed = true;
            Redraw();
        }

        private Point PositionOf(MouseEventArgs e) => Pointer != null ? Pointer(e) : e.GetPosition(this);

        // A press held: the mouse is this preview's until the button is let go, and Esc is heard wherever the focus is.
        private void BeginPress(Point at, MouseButton button)
        {
            if (_pressed.HasValue || _view == null)
            {
                return;
            }

            _pressed = at;
            _pressedButton = button;
            _pressedCentreX = _centreX;
            _pressedCentreY = _centreY;
            _pressedZoomed = _zoomed;
            _keysFrom = this;

            for (DependencyObject d = this; d != null; d = VisualTreeHelper.GetParent(d))
            {
                _keysFrom = d as UIElement ?? _keysFrom;
            }

            _keysFrom.PreviewKeyDown += OnKeyWhilePressed;
            CaptureMouse();
        }

        // Ends a press however it ends (the button let go, Esc, the mouse or the focus taken, the window gone), the view put back
        // to what it was before the press where asked.
        private void EndPress(bool putBack)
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

            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }

            if (!moved)
            {
                return;
            }

            if (putBack)
            {
                _centreX = _pressedCentreX;
                _centreY = _pressedCentreY;
                _zoomed = _pressedZoomed;
            }

            Cursor = Cursors.Arrow;
            Redraw();
        }

        private void OnKeyWhilePressed(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _moving)
            {
                EndPress(true);
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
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
                    _pointerIn = false;
                    Model?.PointerAt(CadStylePart.None);
                    Cursor = Cursors.Hand;
                }

                if (_moving)
                {
                    MoveBy(_pressedCentreX, _pressedCentreY, by);
                    return;
                }
            }

            Cursor = HoverAt(at) != CadStylePart.None && Model.CanEdit ? Cursors.Hand : Cursors.Arrow;
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _pointerIn = false;
            Model?.PointerAt(CadStylePart.None);
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomAtDip(PositionOf(e), Math.Pow(WheelFactor, e.Delta / 120.0));
            e.Handled = true;
        }

        private bool _doubleClicked;

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);

            if (e.ClickCount >= 2)
            {
                _doubleClicked = true;
                Fit();
                e.Handled = true;
            }
            else
            {
                _doubleClicked = false;
                BeginPress(PositionOf(e), MouseButton.Left);
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);

            if (_doubleClicked)
            {
                _doubleClicked = false;
                return;
            }

            // A click is a press and a release on the frame that moved nothing.
            if (!_pressed.HasValue || _pressedButton != MouseButton.Left)
            {
                return;
            }

            bool moved = _moving;
            EndPress(false);

            if (moved)
            {
                return;
            }

            // A click on no part takes the keyboard focus, for the keys; a click on a part goes to its field, which takes it.
            if (Model != null && (Model.HoverPart == CadStylePart.None || !Model.CanEdit))
            {
                Focus();
            }

            Model?.Click();
        }

        /// <inheritdoc/>
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.ChangedButton != MouseButton.Middle)
            {
                return;
            }

            if (e.ClickCount >= 2)
            {
                Fit();
            }
            else
            {
                BeginPress(PositionOf(e), MouseButton.Middle);
            }

            e.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.ChangedButton == MouseButton.Middle && _pressedButton == MouseButton.Middle)
            {
                EndPress(false);
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            EndPress(false);
        }

        /// <inheritdoc/>
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            EndPress(false);
        }

        /// <inheritdoc/>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.Handled || _view == null)
            {
                return;
            }

            var middle = new Point(ActualWidth / 2.0, ActualHeight / 2.0);

            switch (e.Key)
            {
                case Key.Left:
                    MoveBy(_centreX, _centreY, new Vector(-KeyStep, 0.0));
                    break;
                case Key.Right:
                    MoveBy(_centreX, _centreY, new Vector(KeyStep, 0.0));
                    break;
                case Key.Up:
                    MoveBy(_centreX, _centreY, new Vector(0.0, -KeyStep));
                    break;
                case Key.Down:
                    MoveBy(_centreX, _centreY, new Vector(0.0, KeyStep));
                    break;
                case Key.Add:
                case Key.OemPlus:
                    ZoomAtDip(middle, WheelFactor);
                    break;
                case Key.Subtract:
                case Key.OemMinus:
                    ZoomAtDip(middle, 1.0 / WheelFactor);
                    break;
                case Key.Home:
                    Fit();
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }
    }
}
