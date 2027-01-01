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
    /// callout of the distance a field sets drawn over it as vectors (its words stand under the frame, in the panel) and a
    /// magnifier for a small one, in a frame of its own where the panel gives one, else in a corner that holds no lit part. The
    /// magnifier's zoom is the largest of 2, 3, 4 and 8 at which what it shows is wholly inside it with a margin: the distance
    /// measured, its callout and the lit things at it, as the text "32" whose height DIMTXT sets; a lit line too long to fit even
    /// at 2 is left to run out of it, and words too long for that, "32 [1,260]" with alternate units, are magnified twice.
    /// A drag of the left or the wheel button moves the sample under the pointer, the wheel zooms about the pointer, a double
    /// click shows the whole sample (Fit), and with the keyboard focus the arrows move it, + and - zoom and Home shows it whole;
    /// some of the sample always stays in the frame. The part under the pointer lights with a tooltip and a click on it goes to
    /// the field that sets it.
    /// </summary>
    public sealed class StylePreviewView : FrameworkElement, IStylePreviewSurface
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

        /// <summary>The length on screen, in device-independent pixels, below which a callout gets a magnifier.</summary>
        private const double SmallCallout = 16.0;

        /// <summary>How deep into the frame, in device-independent pixels, something of the sample must reach after a move or a zoom.</summary>
        private const double KeepInSight = 24.0;

        /// <summary>The magnifications of the magnifier, the largest first.</summary>
        private static readonly double[] Magnifications = { 8.0, 4.0, 3.0, 2.0 };

        /// <summary>The room, in device-independent pixels, left between what the magnifier shows and its frame.</summary>
        private const double InsetMargin = 6.0;

        /// <summary>The corner of the magnifier its badge of the magnification covers.</summary>
        private static readonly Rect Badge = new Rect(0.0, 0.0, 26.0, 20.0);

        /// <summary>How far, in device-independent pixels, a lit thing may lie from a distance to be what it measures.</summary>
        private const double TouchReach = 3.0;

        /// <summary>The height of a frame under which the magnifier in its corner starts smaller.</summary>
        private const double LowFrame = 240.0;

        /// <summary>The sizes the magnifier in a corner is tried at, the largest first.</summary>
        private static readonly Size[] CornerSizes =
        {
            StylePreviewOverlay.InsetSize,
            new Size(100.0, 76.0),
            new Size(80.0, 60.0),
        };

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
        private Point _insetCentre;
        private Vector _insetOff;
        private CadStyleMeasure _magnified;
        private Point _pointer;
        private bool _pointerIn;
        private double _drawnDpi;
        private bool _redrawPending;
        private StylePreviewViewModel _subscribed;

        private readonly StylePreviewGestures _hand;

        /// <summary>Makes a preview.</summary>
        public StylePreviewView()
        {
            ClipToBounds = true;
            _hand = new StylePreviewGestures(this, this);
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
        internal Func<MouseEventArgs, Point> Pointer
        {
            get => _hand.Pointer;
            set => _hand.Pointer = value;
        }

        /// <summary>Gets or sets the element the magnifier is drawn in, under the frame; null to draw it in a corner of the frame.</summary>
        internal FrameworkElement InsetHost { get; set; }

        /// <summary>Gets whether a button held on the frame is moving the sample.</summary>
        internal bool IsMoving => _hand.IsMoving;

        /// <summary>Gets the view of the sample the magnifier shows, in device pixels of its frame; null where none is drawn.</summary>
        internal CadView InsetView => _magnified == null ? null : _insetView;

        /// <summary>Gets the callout the magnifier shows, if one is drawn.</summary>
        internal CadStyleMeasure Magnified => _magnified;

        /// <summary>
        /// Gets the rectangle of the magnifier's inset, in device-independent pixels of the frame, or of <see cref="InsetHost"/>
        /// where there is one; empty where none is drawn.
        /// </summary>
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

            _hand.End(false);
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
        public void Fit()
        {
            _zoomed = false;
            Redraw();
        }

        /// <summary>
        /// Draws the sample into a picture of the frame's size in device pixels, the magnifier's inset if a callout is small, and
        /// asks for the overlay to be drawn over it. A change of the sample keeps the view the user moved or zoomed to (the whole
        /// sample stays shown while nobody did), and another tab's sample is shown whole.
        /// </summary>
        public void Redraw()
        {
            if (Rebuild())
            {
                InvalidateVisual();
                InsetHost?.InvalidateVisual();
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

        /// <summary>
        /// Makes the magnifier's inset where the callout of the field active is under 16 device-independent pixels long: none once
        /// the user has zoomed to twice Fit, and none in the frame's corner while the sample moves.
        /// </summary>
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

            // In the frame it would stand in the way of a move, and be made again at every step.
            if ((IsMoving && InsetHost == null) || _ppuDip >= 2.0 * _fitPpuDip * (1.0 - 1E-9))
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

                IReadOnlyList<Rect> near = LitAt(sample, fonts, lit, a, b);
                Framing framing;

                if (InsetHost != null)
                {
                    framing = FramingFor(StylePreviewOverlay.InsetSize, near, a, b);
                    _insetFrame = new Rect(StylePreviewOverlay.InsetSize);
                }
                else
                {
                    _insetFrame = FreeCorner(sample, fonts, lit, near, a, b, out framing);
                }

                if (_insetFrame.IsEmpty)
                {
                    break;
                }

                _insetZoom = framing.Zoom;
                _insetOff = framing.Off;
                _view.ScreenToDrawing(framing.Centre.X * dpi, framing.Centre.Y * dpi, out double x, out double y);
                _insetCentre = new Point(x, y);
                int w = (int)Math.Ceiling(_insetFrame.Width * dpi);
                int h = (int)Math.Ceiling(_insetFrame.Height * dpi);
                _insetView = new CadView(w, h);
                _insetView.Set(x, y, _ppuDip * dpi * _insetZoom);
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
                _magnified = measure;
                break;
            }
        }

        // What a magnifier of a size looks at: how many times, about which point of the frame, and to which side of the distance
        // its callout stands.
        private struct Framing
        {
            internal double Zoom;
            internal Point Centre;
            internal Vector Off;
        }

        // The boxes of the lit things at a distance from a to b, in the frame, one of each thing, the smallest first.
        private IReadOnlyList<Rect> LitAt(
            CadStyleSample sample,
            CadFonts fonts,
            IReadOnlyList<string> lit,
            Point a,
            Point b
        )
        {
            CadDocument document = CadStylePreview.DocumentOf(sample, fonts);
            var handles = new HashSet<string>(lit, StringComparer.Ordinal);
            var boxes = new SortedDictionary<string, Rect>(StringComparer.Ordinal);

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                if (item.Handle == null || item.Bounds.IsEmpty || !handles.Contains(item.Handle))
                {
                    continue;
                }

                var box = new Rect(
                    Dip(_view, item.Bounds.MinX, item.Bounds.MaxY),
                    Dip(_view, item.Bounds.MaxX, item.Bounds.MinY)
                );
                boxes[item.Handle] = boxes.TryGetValue(item.Handle, out Rect had) ? Rect.Union(had, box) : box;
            }

            // The distance is under 16 long, so that five points of it tell whether a box lies on it.
            return boxes
                .Values.Where(box =>
                    Enumerable
                        .Range(0, 5)
                        .Select(i => a + (b - a) * (i / 4.0))
                        .Any(p =>
                            p.X >= box.Left - TouchReach
                            && p.X <= box.Right + TouchReach
                            && p.Y >= box.Top - TouchReach
                            && p.Y <= box.Bottom + TouchReach
                        )
                )
                .OrderBy(box => box.Width * box.Height)
                .ToList();
        }

        /// <summary>
        /// The largest of the magnifications at which the distance, its callout and the lit things at it are wholly inside a
        /// magnifier of a size with a margin, and the point it looks at, so that they stand in its middle. A lit thing that does not
        /// fit even at 2, a long dimension line, is not held, but words or a head that is wider than that is, so that they are
        /// magnified the least. None of what is held lies under the badge: the picture is moved within its frame, or magnified
        /// less.
        /// </summary>
        private static Framing FramingFor(Size size, IReadOnlyList<Rect> near, Point a, Point b)
        {
            Vector line = b - a;
            Vector along = line.Length > 1E-9 ? line / line.Length : new Vector(1.0, 0.0);
            var normal = new Vector(-along.Y, along.X);
            Point middle = a + line / 2.0;
            var shown = new Rect(a, b);
            Vector off = normal;

            // What stands at a magnification: the things, and the callout, which stands off them by the same length at every one.
            Rect At(Rect things, Vector side, double zoom)
            {
                var all = new Rect(things.X * zoom, things.Y * zoom, things.Width * zoom, things.Height * zoom);
                Vector out_ = side * StylePreviewOverlay.CalloutOffset;
                var callout = new Rect((Point)((Vector)a * zoom + out_), (Point)((Vector)b * zoom + out_));
                callout.Inflate(StylePreviewOverlay.TickLength / 2.0, StylePreviewOverlay.TickLength / 2.0);
                all.Union(callout);
                return all;
            }

            // The callout stands on the side away from the middle of the things.
            Vector SideOf(Rect things) =>
                normal * (middle - new Point(things.X + things.Width / 2.0, things.Y + things.Height / 2.0)) >= 0.0
                    ? normal
                    : -normal;

            bool Fits(Rect all) =>
                all.Width <= size.Width - 2.0 * InsetMargin && all.Height <= size.Height - 2.0 * InsetMargin;

            off = SideOf(shown);
            var held = new List<Rect>();

            foreach (Rect box in near)
            {
                Rect more = Rect.Union(shown, box);
                Vector side = SideOf(more);

                // Words or a head that cannot stand whole even at the least are held all the same, so that the least is taken
                // and most of them is seen; a line, whose box is thin, is let run out.
                if (
                    Fits(At(more, side, Magnifications[Magnifications.Length - 1]))
                    || (
                        Math.Min(box.Width, box.Height) > 2.0 * TouchReach
                        && box.Width <= size.Width
                        && box.Height <= size.Height
                    )
                )
                {
                    shown = more;
                    off = side;
                    held.Add(box);
                }
            }

            foreach (double zoom in Magnifications)
            {
                Rect all = At(shown, off, zoom);

                if (!Fits(all))
                {
                    continue;
                }

                // In the middle, else as far right, as far down, or both, as the margin lets it.
                double midX = (size.Width - all.Width) / 2.0;
                double midY = (size.Height - all.Height) / 2.0;
                double farX = size.Width - InsetMargin - all.Width;
                double farY = size.Height - InsetMargin - all.Height;

                foreach ((double left, double top) in new[] { (midX, midY), (farX, midY), (midX, farY), (farX, farY) })
                {
                    bool covered = held.Any(box =>
                        Badge.IntersectsWith(
                            new Rect(
                                box.X * zoom - all.X + left,
                                box.Y * zoom - all.Y + top,
                                box.Width * zoom,
                                box.Height * zoom
                            )
                        )
                    );

                    if (!covered)
                    {
                        return Looking(all, zoom, left, top);
                    }
                }
            }

            double least = Magnifications[Magnifications.Length - 1];
            Rect most = At(shown, off, least);
            Framing middled = Looking(most, least, (size.Width - most.Width) / 2.0, (size.Height - most.Height) / 2.0);

            // Where they do not all stand inside, the distance and its callout do.
            Vector stood = off * ((StylePreviewOverlay.CalloutOffset + StylePreviewOverlay.TickLength / 2.0) / least);
            var distance = new Rect(a, b);
            distance.Union(new Rect(a + stood, b + stood));
            double reachX = (size.Width / 2.0 - InsetMargin) / least;
            double reachY = (size.Height / 2.0 - InsetMargin) / least;
            middled.Centre = new Point(
                Math.Max(distance.Right - reachX, Math.Min(distance.Left + reachX, middled.Centre.X)),
                Math.Max(distance.Bottom - reachY, Math.Min(distance.Top + reachY, middled.Centre.Y))
            );
            return middled;

            // The point of the frame that stands in the middle of the magnifier with the content's top left at (left, top).
            Framing Looking(Rect all, double zoom, double left, double top) =>
                new Framing
                {
                    Zoom = zoom,
                    Centre = new Point(
                        (all.X - left + size.Width / 2.0) / zoom,
                        (all.Y - top + size.Height / 2.0) / zoom
                    ),
                    Off = off,
                };
        }

        /// <summary>
        /// The corner of the frame the inset goes in, at the largest size that leaves every lit part, the callout and the region
        /// magnified uncovered: of the corners that do, the one where the sample draws least under it (by the boxes of its items),
        /// the one farthest from the callout where two draw as little. Empty where every corner holds one of them.
        /// </summary>
        private Rect FreeCorner(
            CadStyleSample sample,
            CadFonts fonts,
            IReadOnlyList<string> lit,
            IReadOnlyList<Rect> near,
            Point a,
            Point b,
            out Framing framing
        )
        {
            framing = default;
            const double Margin = 8.0;
            CadDocument document = CadStylePreview.DocumentOf(sample, fonts);
            var handles = new HashSet<string>(lit, StringComparer.Ordinal);
            var boxes = new List<Rect>();
            var keep = new List<Rect>();

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                var box = new Rect(
                    Dip(_view, item.Bounds.MinX, item.Bounds.MaxY),
                    Dip(_view, item.Bounds.MaxX, item.Bounds.MinY)
                );

                if (item.Handle != null && handles.Contains(item.Handle))
                {
                    keep.Add(box);
                }

                // A straight line across or down has a box of no area, and is drawn all the same.
                box.Inflate(1.0, 1.0);
                boxes.Add(box);
            }

            var callout = new Rect(a, b);
            callout.Inflate(StylePreviewOverlay.CalloutOffset, StylePreviewOverlay.CalloutOffset);
            keep.Add(callout);
            var centre = new Point((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);

            foreach (Size size in CornerSizes)
            {
                if (ActualHeight < LowFrame && size == StylePreviewOverlay.InsetSize)
                {
                    continue;
                }

                Framing look = FramingFor(size, near, a, b);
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

                        // The ring drawn round the region has the radius of half the inset's height in the drawing.
                        double radius = size.Height / 2.0 / look.Zoom;
                        var region = new Rect(
                            look.Centre.X - radius,
                            look.Centre.Y - radius,
                            2.0 * radius,
                            2.0 * radius
                        );

                        if (frame.IntersectsWith(region) || keep.Any(k => frame.IntersectsWith(k)))
                        {
                            continue;
                        }

                        double cost = 0.0;

                        foreach (Rect box in boxes)
                        {
                            Rect common = Rect.Intersect(box, frame);
                            cost += common.IsEmpty ? 0.0 : common.Width * common.Height;
                        }

                        double far = (
                            new Point(frame.X + size.Width / 2.0, frame.Y + size.Height / 2.0) - centre
                        ).Length;

                        if (cost < bestCost - 1E-6 || (cost <= bestCost + 1E-6 && far > bestFar))
                        {
                            best = frame;
                            bestCost = Math.Min(bestCost, cost);
                            bestFar = far;
                        }
                    }
                }

                if (!best.IsEmpty)
                {
                    framing = look;
                    return best;
                }
            }

            return Rect.Empty;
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
            Draw(dc, model, _view, middle);

            if (_magnified != null && _inset != null)
            {
                StylePreviewOverlay.Region(
                    dc,
                    Dip(_view, _insetCentre.X, _insetCentre.Y),
                    _insetFrame.Height / 2.0 / _insetZoom,
                    ground
                );

                if (InsetHost == null)
                {
                    DrawInset(dc);
                }
            }

            if (model.HoverPart != CadStylePart.None && _pointerIn)
            {
                StylePreviewOverlay.Tooltip(
                    dc,
                    model.HoverBody,
                    _pointer,
                    within,
                    dip,
                    model.HoverClicks ? CadTexts.Get("ui.style-preview.click-to-edit-2") : null
                );
            }

            InsetHost?.InvalidateVisual();
        }

        /// <summary>Draws the magnifier's inset at <see cref="InsetFrame"/>, on the frame or in <see cref="InsetHost"/>; nothing where there is none.</summary>
        internal void DrawInset(DrawingContext dc)
        {
            StylePreviewViewModel model = Model;

            if (model != null && _magnified != null && _inset != null)
            {
                StylePreviewGround ground = StylePreviewViewModel.Ground;
                double dip = Dpi;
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
                // The callouts stand to the side the magnifier was framed for: away from a point far on the other one.
                Point from = Dip(_insetView, _magnified.From.X, _magnified.From.Y);
                Point to = Dip(_insetView, _magnified.To.X, _magnified.To.Y);
                Point away = from + (to - from) / 2.0 - _insetOff * local.Width;
                DrawCallouts(dc, model, _insetView, away, true);
                dc.Pop();
                dc.Pop();
            }
        }

        private void Draw(DrawingContext dc, StylePreviewViewModel model, CadView view, Point away)
        {
            DrawCallouts(dc, model, view, away, false);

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
        private void DrawCallouts(DrawingContext dc, StylePreviewViewModel model, CadView view, Point away, bool inset)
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
                        StylePreviewOverlay.ArcCallout(dc, ArcPoints(view, measure), ground);
                    }
                }
                else
                {
                    StylePreviewOverlay.Callout(dc, a, b, away, ground);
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

        /// <summary>Moves the sample by a distance of the screen, in device-independent pixels.</summary>
        private void MoveBy(Vector by)
        {
            _centreX -= by.X / _ppuDip;
            _centreY += by.Y / _ppuDip;
            _zoomed = true;
            Redraw();
        }

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _hand.LeftDown(e);
        }

        bool IStylePreviewSurface.CanMove => _view != null;

        StylePreviewPlace IStylePreviewSurface.Place
        {
            get => new StylePreviewPlace(_centreX, _centreY, _ppuDip, _zoomed);
            set
            {
                _centreX = value.X;
                _centreY = value.Y;
                _ppuDip = value.Scale;
                _zoomed = value.Zoomed;
            }
        }

        void IStylePreviewSurface.MoveBy(Vector by) => MoveBy(by);

        void IStylePreviewSurface.ZoomAtDip(Point at, double factor) => ZoomAtDip(at, factor);

        // The part under the pointer lit, with the hand where a click goes to a field.
        void IStylePreviewSurface.PointAt(Point at) =>
            Cursor = HoverAt(at) != CadStylePart.None && Model.CanEdit ? Cursors.Hand : Cursors.Arrow;

        void IStylePreviewSurface.PointerGone()
        {
            _pointerIn = false;
            Model?.PointerAt(CadStylePart.None);
        }

        // A click on no part takes the keyboard focus, for the keys; a click on a part goes to its field, which takes it.
        void IStylePreviewSurface.Clicked()
        {
            if (Model != null && (Model.HoverPart == CadStylePart.None || !Model.CanEdit))
            {
                Focus();
            }

            Model?.Click();
        }
    }
}
