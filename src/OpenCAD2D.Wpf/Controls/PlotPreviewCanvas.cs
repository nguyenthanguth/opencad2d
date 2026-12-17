using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The sheet of the plot preview, drawn with SkiaSharp as the plot will be: on grey (#5B6573) with its shadow, the printable
    /// area dashed in #9AA4B1, the plot drawn as the PDF writer draws it. A drag pans, zooms in real time or frames a window,
    /// as <see cref="PlotPreviewViewModel.Mode"/> says; the wheel zooms about the cursor. While the sheet is panned or
    /// zoomed the last picture of the plot follows it, moved and scaled, and the plot is drawn again when the button of a drag
    /// is let go, or once the wheel has been still for 80 milliseconds, never under a button held still: drawing the plot of a
    /// large drawing takes half a second or more, a step of a pan must not.
    /// </summary>
    public sealed class PlotPreviewCanvas : FrameworkElement
    {
        /// <summary>The preview the canvas shows.</summary>
        public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
            nameof(Model),
            typeof(PlotPreviewViewModel),
            typeof(PlotPreviewCanvas),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender)
        );

        private const int SettleMilliseconds = 80;

        private SkiaCanvasRenderer _renderer = new SkiaCanvasRenderer();
        private Point? _from;
        private Point _to;
        private bool _sized;

        // The last picture drawn with the sheet at rest, without the frame of a zoom window, and what it was drawn for.
        private SKImage _picture;
        private PlotPreviewViewModel _pictureModel;
        private int? _pictureGround;
        private int _pictureWidth;
        private int _pictureHeight;
        private Affine2 _pictureView;
        private bool _moving;
        private DispatcherTimer _settle;

        /// <summary>Makes the canvas.</summary>
        public PlotPreviewCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
            Cursor = Cursors.Hand;

            // The renderer's pictures are the preview's own while it shows: when the preview goes, they are no one's.
            Unloaded += (sender, e) =>
            {
                _settle?.Stop();
                _moving = false;
                _picture?.Dispose();
                _picture = null;
                _renderer.Dispose();
                _renderer = new SkiaCanvasRenderer();
            };
        }

        /// <summary>Gets how many times the plot has been drawn, by <see cref="Draw"/> and for the screen.</summary>
        internal int RenderCount { get; private set; }

        /// <summary>Gets or sets the preview the canvas shows.</summary>
        public PlotPreviewViewModel Model
        {
            get => (PlotPreviewViewModel)GetValue(ModelProperty);
            set => SetValue(ModelProperty, value);
        }

        /// <summary>Shows the whole sheet, as Zoom Original does.</summary>
        public void ZoomOriginal()
        {
            Model?.ZoomOriginal(ActualWidth, ActualHeight);
            Settle();
            InvalidateVisual();
        }

        /// <summary>Draws the sheet and the plot into a bitmap of the size given, as the screen shows them.</summary>
        /// <param name="width">The width in pixels.</param>
        /// <param name="height">The height in pixels.</param>
        /// <returns>The bitmap; the caller disposes of it.</returns>
        internal SKBitmap Draw(int width, int height)
        {
            SKBitmap bitmap = DrawPlot(width, height);
            DrawBand(bitmap);
            return bitmap;
        }

        /// <summary>The sheet and the plot, drawn from the start, without the frame of a zoom window.</summary>
        private SKBitmap DrawPlot(int width, int height)
        {
            RenderCount++;
            var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));

            using (var canvas = new SKCanvas(bitmap))
            {
                PlotPreviewViewModel model = Model;
                int ground = model?.GroundRgb ?? 0x5B6573;
                canvas.Clear(new SKColor((byte)(ground >> 16), (byte)(ground >> 8), (byte)ground));

                if (model != null)
                {
                    if (!(model.PixelsPerMillimetre > 0.0))
                    {
                        model.ZoomOriginal(width, height);
                    }

                    CadPlotPage page = model.Page;
                    Affine2 m = model.SheetToScreen(width, height);
                    SKRect sheet = Rect(m, 0.0, 0.0, page.SheetWidth, page.SheetHeight);

                    using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 89) })
                    using (var paper = new SKPaint { Color = SKColors.White })
                    using (var dashes = SKPathEffect.CreateDash(new[] { 4f, 3f }, 0f))
                    using (
                        var frame = new SKPaint
                        {
                            Color = new SKColor(0x9A, 0xA4, 0xB1),
                            IsStroke = true,
                            StrokeWidth = 1f,
                            PathEffect = dashes,
                        }
                    )
                    {
                        canvas.DrawRect(
                            new SKRect(sheet.Left + 6f, sheet.Top + 6f, sheet.Right + 6f, sheet.Bottom + 6f),
                            shadow
                        );
                        canvas.DrawRect(sheet, paper);
                        canvas.DrawRect(
                            Rect(m, page.Printable.MinX, page.Printable.MinY, page.Printable.MaxX, page.Printable.MaxY),
                            frame
                        );
                    }

                    // A viewport VPMAX has maximized is shown as the plot will have it: as the layout was before.
                    using (model.Document.MinimizedForOutput())
                    {
                        _renderer.RenderPlot(canvas, model.Document, model.Space, page, model.Settings, m);
                    }
                }

                canvas.Flush();
            }

            return bitmap;
        }

        /// <summary>The frame of the window a Zoom Window drag is framing, drawn over the bitmap.</summary>
        private void DrawBand(SKBitmap bitmap)
        {
            if (!_from.HasValue || Model == null || Model.Mode != PlotPreviewMode.ZoomWindow)
            {
                return;
            }

            using (var canvas = new SKCanvas(bitmap))
            using (
                var band = new SKPaint
                {
                    Color = new SKColor(0x3D, 0x9B, 0xFF),
                    IsStroke = true,
                    StrokeWidth = 1f,
                }
            )
            {
                canvas.DrawRect(
                    new SKRect(
                        (float)Math.Min(_from.Value.X, _to.X),
                        (float)Math.Min(_from.Value.Y, _to.Y),
                        (float)Math.Max(_from.Value.X, _to.X),
                        (float)Math.Max(_from.Value.Y, _to.Y)
                    ),
                    band
                );
                canvas.Flush();
            }
        }

        /// <summary>
        /// The picture the screen shows: the plot drawn again where the sheet is at rest and the view is not the one of the last
        /// picture; else the last picture, moved and scaled to follow the view while the sheet is being panned or zoomed. At
        /// rest it is what <see cref="Draw"/> gives, pixel for pixel.
        /// </summary>
        /// <param name="width">The width in pixels.</param>
        /// <param name="height">The height in pixels.</param>
        /// <param name="moving">Whether the sheet is being panned or zoomed.</param>
        /// <returns>The bitmap; the caller disposes of it.</returns>
        internal SKBitmap Present(int width, int height, bool moving)
        {
            PlotPreviewViewModel model = Model;

            if (
                model != null
                && _picture != null
                && ReferenceEquals(_pictureModel, model)
                && _pictureGround == model.GroundRgb
                && _pictureWidth == width
                && _pictureHeight == height
                && model.PixelsPerMillimetre > 0.0
            )
            {
                Affine2 now = model.SheetToScreen(width, height);
                double scale = now.A / _pictureView.A;
                double dx = now.E - scale * _pictureView.E;
                double dy = now.F - scale * _pictureView.F;
                bool still =
                    Math.Abs(scale - 1.0) <= ViewTolerance
                    && Math.Abs(dx) <= ViewTolerance
                    && Math.Abs(dy) <= ViewTolerance;

                if (still || moving)
                {
                    var shown = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));

                    using (var canvas = new SKCanvas(shown))
                    {
                        int ground = model.GroundRgb ?? 0x5B6573;
                        canvas.Clear(new SKColor((byte)(ground >> 16), (byte)(ground >> 8), (byte)ground));

                        if (still)
                        {
                            canvas.DrawImage(_picture, 0f, 0f, Whole);
                        }
                        else if (Math.Abs(scale - 1.0) <= ViewTolerance)
                        {
                            // A pan is a copy of whole pixels.
                            canvas.DrawImage(_picture, (float)Math.Round(dx), (float)Math.Round(dy), Whole);
                        }
                        else
                        {
                            canvas.Translate((float)dx, (float)dy);
                            canvas.Scale((float)scale);
                            canvas.DrawImage(
                                _picture,
                                0f,
                                0f,
                                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)
                            );
                        }

                        canvas.Flush();
                    }

                    DrawBand(shown);
                    return shown;
                }
            }

            SKBitmap drawn = DrawPlot(width, height);

            if (model != null)
            {
                _picture?.Dispose();
                _picture = SKImage.FromBitmap(drawn);
                _pictureModel = model;
                _pictureGround = model.GroundRgb;
                _pictureWidth = width;
                _pictureHeight = height;
                _pictureView = model.SheetToScreen(width, height);
            }

            DrawBand(drawn);
            return drawn;
        }

        /// <summary>Gets whether the sheet is being panned or zoomed, and the picture of the plot follows it.</summary>
        internal bool IsMoving => _moving;

        /// <summary>Gets whether the sheet has been moved by the wheel and the plot waits for it to be still to be drawn again.</summary>
        internal bool IsSettling => _settle != null && _settle.IsEnabled;

        /// <summary>The sheet is dragged: the picture follows it until the button is let go, however long it is held still.</summary>
        private void MovedByDrag()
        {
            _moving = true;
            _settle?.Stop();
        }

        /// <summary>The wheel moved the sheet: the picture follows it, and the plot is drawn again once it has been still a moment.</summary>
        private void MovedByWheel()
        {
            _moving = true;

            if (_settle == null)
            {
                _settle = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(SettleMilliseconds),
                };

                // A drag held still is settled by the button, not by the clock: the plot is not drawn under the held button.
                _settle.Tick += (s, e) =>
                {
                    _settle.Stop();

                    if (!_from.HasValue)
                    {
                        Settle();
                    }
                };
            }

            _settle.Stop();
            _settle.Start();
        }

        /// <summary>The sheet is still: the plot is drawn again for the view it has.</summary>
        internal void Settle()
        {
            _settle?.Stop();

            if (_moving)
            {
                _moving = false;
                InvalidateVisual();
            }
        }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext drawingContext)
        {
            int width = (int)Math.Ceiling(ActualWidth);
            int height = (int)Math.Ceiling(ActualHeight);

            if (width <= 0 || height <= 0)
            {
                return;
            }

            if (!_sized && Model != null)
            {
                Model.ZoomOriginal(width, height);
                _sized = true;
            }

            using (SKBitmap drawn = Present(width, height, _moving))
            {
                var bitmap = new WriteableBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32, null);
                bitmap.WritePixels(
                    new Int32Rect(0, 0, width, height),
                    drawn.GetPixels(),
                    drawn.ByteCount,
                    drawn.RowBytes
                );
                drawingContext.DrawImage(bitmap, new Rect(0, 0, width, height));
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            _from = e.GetPosition(this);
            _to = _from.Value;
            CaptureMouse();
            e.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PlotPreviewViewModel model = Model;

            if (!_from.HasValue || model == null)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _from = null;
                ReleaseMouseCapture();
                Settle();
                InvalidateVisual();
                return;
            }

            DragTo(e.GetPosition(this));
        }

        /// <summary>The cursor, with the button held, is at a point of the window: the sheet is panned, zoomed or the window framed.</summary>
        /// <param name="at">The point, in pixels from the window's upper left corner.</param>
        internal void DragTo(Point at)
        {
            PlotPreviewViewModel model = Model;

            if (!_from.HasValue || model == null)
            {
                return;
            }

            if (model.Mode == PlotPreviewMode.Pan)
            {
                model.PanBy(at.X - _to.X, at.Y - _to.Y);
            }
            else if (model.Mode == PlotPreviewMode.Zoom)
            {
                // A drag up of 100 pixels zooms in twice, as AutoCAD's real-time zoom does about the window's middle.
                model.ZoomAt(
                    ActualWidth / 2.0,
                    ActualHeight / 2.0,
                    Math.Pow(2.0, (_to.Y - at.Y) / 100.0),
                    ActualWidth,
                    ActualHeight
                );
            }

            _to = at;

            if (model.Mode != PlotPreviewMode.ZoomWindow)
            {
                MovedByDrag();
            }

            InvalidateVisual();
        }

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            PlotPreviewViewModel model = Model;

            if (_from.HasValue && model != null && model.Mode == PlotPreviewMode.ZoomWindow)
            {
                model.ZoomWindow(_from.Value.X, _from.Value.Y, _to.X, _to.Y, ActualWidth, ActualHeight);
            }

            _from = null;
            ReleaseMouseCapture();
            Settle();
            InvalidateVisual();
        }

        /// <inheritdoc/>
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);

            if (_from.HasValue)
            {
                _from = null;
                Settle();
                InvalidateVisual();
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Wheel(e.GetPosition(this), e.Delta);
            e.Handled = true;
        }

        /// <summary>The wheel is turned with the cursor at a point of the window: the sheet is zoomed about the cursor.</summary>
        /// <param name="at">The cursor, in pixels from the window's upper left corner.</param>
        /// <param name="delta">The turn of the wheel: above nought zooms in.</param>
        internal void Wheel(Point at, int delta)
        {
            Model?.ZoomAt(at.X, at.Y, delta > 0 ? 1.25 : 0.8, ActualWidth, ActualHeight);
            MovedByWheel();
            InvalidateVisual();
        }

        /// <summary>The pixels, and the scale, by which a view may differ from that of the last picture and be called the same.</summary>
        private const double ViewTolerance = 1E-6;

        private static readonly SKSamplingOptions Whole = new SKSamplingOptions(
            SKFilterMode.Nearest,
            SKMipmapMode.None
        );

        private static SKRect Rect(Affine2 m, double x0, double y0, double x1, double y1)
        {
            float left = (float)m.X(x0, y1);
            float top = (float)m.Y(x0, y1);
            float right = (float)m.X(x1, y0);
            float bottom = (float)m.Y(x1, y0);
            return new SKRect(
                Math.Min(left, right),
                Math.Min(top, bottom),
                Math.Max(left, right),
                Math.Max(top, bottom)
            );
        }
    }
}
