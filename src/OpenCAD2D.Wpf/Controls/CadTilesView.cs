using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The preview of the Viewports dialog: each tile a dark box in the area, the one picked framed in the accent, each
    /// labelled with the view it will show (*Current* where none is given), as AutoCAD labels them. A click in a tile picks it.
    /// </summary>
    public sealed class CadTilePreview : FrameworkElement
    {
        /// <summary>The words in each tile, in the order of the tiles; *Current* for a tile with none.</summary>
        public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
            nameof(Labels),
            typeof(IReadOnlyList<string>),
            typeof(CadTilePreview),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender)
        );

        /// <summary>The tile picked, by its place in the tiles; framed in the accent.</summary>
        public static readonly DependencyProperty PickedProperty = DependencyProperty.Register(
            nameof(Picked),
            typeof(int),
            typeof(CadTilePreview),
            new FrameworkPropertyMetadata(
                0,
                FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault
            )
        );

        /// <summary>Gets or sets the words in each tile.</summary>
        public IReadOnlyList<string> Labels
        {
            get => (IReadOnlyList<string>)GetValue(LabelsProperty);
            set => SetValue(LabelsProperty, value);
        }

        /// <summary>Gets or sets the tile picked.</summary>
        public int Picked
        {
            get => (int)GetValue(PickedProperty);
            set => SetValue(PickedProperty, value);
        }

        /// <summary>Gets the tile at a point of the preview, by its place in the tiles; -1 for none.</summary>
        /// <param name="point">The point, in device-independent pixels.</param>
        /// <returns>The place of the tile.</returns>
        public int TileAt(Point point)
        {
            IReadOnlyList<DisplayBox> boxes = Boxes;

            for (int i = 0; boxes != null && i < boxes.Count; i++)
            {
                if (CadTilesView.Place(boxes[i], ActualWidth, ActualHeight, 1.5).Contains(point))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            int at = TileAt(e.GetPosition(this));

            if (at >= 0)
            {
                Picked = at;
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) =>
            new PointHitTestResult(this, hitTestParameters.HitPoint);

        /// <summary>The tiles drawn, as shares of the area from (0, 0) at the lower left; the current one first.</summary>
        public static readonly DependencyProperty BoxesProperty = DependencyProperty.Register(
            nameof(Boxes),
            typeof(IReadOnlyList<DisplayBox>),
            typeof(CadTilePreview),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender)
        );

        private static readonly Brush Tile = Frozen(new SolidColorBrush(Color.FromRgb(0x1B, 0x1F, 0x25)));
        private static readonly Brush Text = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB1)));
        private static readonly Pen Accent = Frozen(
            new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x3D, 0x9B, 0xFF))), 2.0)
        );

        /// <summary>Gets or sets the tiles drawn.</summary>
        public IReadOnlyList<DisplayBox> Boxes
        {
            get => (IReadOnlyList<DisplayBox>)GetValue(BoxesProperty);
            set => SetValue(BoxesProperty, value);
        }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext dc)
        {
            IReadOnlyList<DisplayBox> boxes = Boxes;

            if (boxes == null || ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }

            for (int i = 0; i < boxes.Count; i++)
            {
                Rect rect = CadTilesView.Place(boxes[i], ActualWidth, ActualHeight, 1.5);

                if (rect.IsEmpty)
                {
                    continue;
                }

                IReadOnlyList<string> labels = Labels;
                dc.DrawRectangle(Tile, i == Picked ? Accent : null, rect);
                var label = new FormattedText(
                    CadUiLanguage.Show(
                        labels != null && i < labels.Count && !string.IsNullOrEmpty(labels[i])
                            ? labels[i]
                            : CadTexts.Get("ui.cad-tiles-view.current")
                    ),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Consolas"),
                    11,
                    Text,
                    1.0
                );
                dc.DrawText(
                    label,
                    new Point(rect.X + (rect.Width - label.Width) / 2, rect.Y + (rect.Height - label.Height) / 2)
                );
            }
        }

        private static T Frozen<T>(T freezable)
            where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }

    /// <summary>
    /// The tiles of model space beside the canvas (design ModelTiles): each tile but the current one drawn with its own
    /// view, framed, with its label at the upper left, what the canvas has selected drawn selected in it and with its grips,
    /// as the canvas draws them; the current tile is the canvas itself, laid over its place and framed in the accent. A
    /// click in a tile makes it the current one.
    /// </summary>
    public sealed class CadTilesView : FrameworkElement
    {
        private static readonly Brush Border = Frozen(new SolidColorBrush(Color.FromRgb(0x3A, 0x41, 0x4C)));
        private static readonly Brush Label = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB1)));
        private static readonly Pen Accent = Frozen(
            new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x3D, 0x9B, 0xFF))), 2.0)
        );
        private readonly Dictionary<int, Drawn> _pictures = new Dictionary<int, Drawn>();
        private MainViewModel _model;
        private CanvasOptions _options;
        private DispatcherTimer _settle;
        private TimeSpan _lastPass;
        private int _gripSize = 5;
        private int _gripRgb = GripShapes.DefaultGripRgb;
        private Brush _gripBrush = GripShapes.DefaultBrush;
        private int _customGripRgb = -1;
        private Brush _customGripBrush;
        private int _hotGripRgb = GripShapes.DefaultHotRgb;
        private Brush _hotGripBrush = GripShapes.HotBrush;
        private int _hoverGripRgb = GripShapes.DefaultHoverRgb;
        private Brush _hoverGripBrush = GripShapes.HoverBrush;
        private int _contourGripRgb = GripShapes.DefaultContourRgb;
        private Pen _contourGripPen = GripShapes.Contour;
        private Func<IReadOnlyList<KeyValuePair<string, int>>> _hotGrips;
        private int _gripsDrawn;
        private IReadOnlyCollection<string> _cachedSelected;
        private int _cachedSelectedCount = -1;
        private int _cachedSelectedVersion = -1;
        private int _cachedGripLimit = -1;
        private int _cachedGripsMode = -1;
        private IReadOnlyList<string> _cachedFirstHandles;

        /// <summary>Makes the tiled-viewport view.</summary>
        public CadTilesView()
        {
            Unloaded += (s, e) => _settle?.Stop();
            CadUiLanguage.LanguageChanged += OnLanguageChanged;
        }

        // The words of the tiles are drawn, not bound: drawn again in the new language.
        private void OnLanguageChanged(object sender, EventArgs e) => InvalidateVisual();

        /// <summary>Gets the place of a tile in an area, in device-independent pixels, with a gap between tiles.</summary>
        /// <param name="box">The tile as shares of the area, from (0, 0) at the lower left.</param>
        /// <param name="width">The width of the area.</param>
        /// <param name="height">The height of the area.</param>
        /// <param name="gap">Half the gap left between tiles.</param>
        /// <returns>The rectangle, with y down; empty where nothing is left of it.</returns>
        public static Rect Place(DisplayBox box, double width, double height, double gap)
        {
            double left = Math.Round(box.MinX * width) + (box.MinX > 0.0 ? gap : 0.0);
            double right = Math.Round(box.MaxX * width) - (box.MaxX < 1.0 ? gap : 0.0);
            double top = Math.Round((1.0 - box.MaxY) * height) + (box.MaxY < 1.0 ? gap : 0.0);
            double bottom = Math.Round((1.0 - box.MinY) * height) - (box.MinY > 0.0 ? gap : 0.0);
            return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : Rect.Empty;
        }

        /// <summary>Gets the place of the current tile, where the canvas is laid; the whole area where model space is not tiled.</summary>
        public Rect CurrentPlace
        {
            get
            {
                CadTiledViewports tiles = _model?.ModelTiles;
                return tiles == null || !tiles.IsTiled
                    ? new Rect(0, 0, ActualWidth, ActualHeight)
                    : Place(Box(tiles.Current), ActualWidth, ActualHeight, 1.0);
            }
        }

        /// <summary>Follows a view model, drawing with the options of the canvas.</summary>
        /// <param name="model">The view model.</param>
        /// <param name="options">The options the canvas draws with.</param>
        public void Attach(MainViewModel model, CanvasOptions options)
        {
            if (_model != null)
            {
                PropertyChangedEventManager.RemoveHandler(
                    _model,
                    OnModelPropertyChanged,
                    nameof(MainViewModel.Document)
                );
            }

            _model = model;
            _options = options;
            ClearPictures();

            if (_model != null)
            {
                PropertyChangedEventManager.AddHandler(_model, OnModelPropertyChanged, nameof(MainViewModel.Document));
            }
        }

        /// <summary>Follows the hot grips of the active canvas so Shift-clicked hot grips also show hot in the other tiles.</summary>
        /// <param name="hotGrips">Provides the canvas's hot grips; null for the running GRIP edit's hot grips alone.</param>
        internal void AttachHotGrips(Func<IReadOnlyList<KeyValuePair<string, int>>> hotGrips) => _hotGrips = hotGrips;

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_options != null)
            {
                _options.Selected = null;
            }

            ClearPictures();
        }

        private void ClearPictures()
        {
            _pictures.Clear();
            _settle?.Stop();
            _cachedSelected = null;
            _cachedSelectedCount = -1;
            _cachedSelectedVersion = -1;
            _cachedFirstHandles = null;
        }

        /// <summary>
        /// Draws the tiles again, as after the tiles were laid out anew. A tile's picture is made anew only where what it shows
        /// changed since it was made (the drawing, the view, its size or what is drawn highlighted), so that panning or zooming
        /// the current tile, which changes none of them, makes none.
        /// </summary>
        public void Refresh() => InvalidateVisual();

        /// <summary>
        /// Draws the tiles again where a tile shows something other than its picture does: the drawing, its view or the highlight
        /// changed. Where the last pass that made pictures took <see cref="SlowAfter"/> or more (3 tiles over 100 000 lines take
        /// about 0.4 s), the tiles keep their old pictures and are drawn <see cref="SettleFor"/> after the last edit instead, so
        /// that a run of edits (Undo held down, a script) costs one pass and not one for each.
        /// </summary>
        internal void RefreshIfChanged()
        {
            CadTiledViewports tiles = _model?.ModelTiles;

            if (tiles == null || !tiles.IsTiled)
            {
                _pictures.Clear();
                return;
            }

            if (ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }

            foreach (CadTiledViewport tile in tiles.Tiles.Skip(1))
            {
                Rect rect = Place(Box(tile), ActualWidth, ActualHeight, 1.0);

                if (
                    !rect.IsEmpty && (!_pictures.TryGetValue(tile.Id, out Drawn kept) || !kept.Shows(KeyOf(tile, rect)))
                )
                {
                    if (_lastPass < SlowAfter)
                    {
                        InvalidateVisual();
                    }
                    else
                    {
                        Wait();
                    }

                    return;
                }
            }

            // The grips are drawn over the pictures and cost next to nothing: never waited for.
            if (GripsKey() != _gripsDrawn)
            {
                InvalidateVisual();
            }
        }

        /// <summary>Gets whether the grips of the selection are drawn: while no command runs but a grip edit, as on the canvas.</summary>
        private bool GripsShown
        {
            get
            {
                CadCommandSession session = _model?.Session;
                return _options?.Selected != null
                    && _options.Selected.Count > 0
                    && !(session != null && session.IsRunning && !session.IsGripEditing);
            }
        }

        /// <summary>Gets the hot grips currently shown hot across all model tiles: the running GRIP edit's hot grips, or any Shift-clicked hot grips on the canvas.</summary>
        private IReadOnlyList<KeyValuePair<string, int>> HotGrips()
        {
            IReadOnlyList<KeyValuePair<string, int>> sessionHot = _model?.Session?.HotGrips;

            if (sessionHot != null && sessionHot.Count > 0)
            {
                return sessionHot;
            }

            return _hotGrips?.Invoke() ?? Array.Empty<KeyValuePair<string, int>>();
        }

        /// <summary>A number that changes whenever what the grips are drawn from does: the selection, whether they are shown, their size, colours, hot set and the drawing.</summary>
        private int GripsKey()
        {
            unchecked
            {
                int hash = Fingerprint(_options);
                CadDocument doc = _model?.Document;
                hash = hash * 31 + (GripsShown ? 1 : 0);
                hash = hash * 31 + _gripSize;
                hash = hash * 31 + (_options?.CustomGripColor ?? 0);
                hash = hash * 31 + (_options?.GripHotColor ?? 0);
                hash = hash * 31 + (_options?.GripHoverColor ?? 0);
                hash = hash * 31 + (_options?.GripContourColor ?? 0);
                hash = hash * 31 + (doc?.Grips ?? 2);
                hash = hash * 31 + (doc?.GripObjLimit ?? 100);
                hash = hash * 31 + (doc?.GripColor ?? 150);
                hash = hash * 31 + (doc?.GripHot ?? 12);
                hash = hash * 31 + (doc?.GripHover ?? 11);
                hash = hash * 31 + (doc?.GripContour ?? 251);
                hash = hash * 31 + (doc?.GripDynamicColor ?? 140);
                hash = hash * 31 + (_model?.DrawingRevision ?? 0);
                IReadOnlyList<KeyValuePair<string, int>> hot = HotGrips();

                for (int i = 0; i < hot.Count; i++)
                {
                    hash = hash * 31 + (hot[i].Key?.GetHashCode() ?? 0);
                    hash = hash * 31 + hot[i].Value;
                }

                return hash * 31 + hot.Count;
            }
        }

        /// <summary>Waits <see cref="SettleFor"/> after the last edit before the tiles are drawn again, each edit in the meantime starting the wait over, so that a run of edits costs one pass.</summary>
        private void Wait()
        {
            if (_settle == null)
            {
                _settle = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
                _settle.Tick += (sender, e) =>
                {
                    _settle.Stop();
                    InvalidateVisual();
                };
            }

            _settle.Stop();
            _settle.Interval = SettleFor;
            _settle.Start();
        }

        /// <summary>Gets or sets the size of the grips drawn in the tiles, 1 to 255 (GRIPSIZE, as <see cref="CadCanvas.GripSize"/>); 5.</summary>
        internal int GripSize
        {
            get => _gripSize;
            set
            {
                value = Math.Min(255, Math.Max(1, value));

                if (value != _gripSize)
                {
                    _gripSize = value;
                    InvalidateVisual();
                }
            }
        }

        /// <summary>Gets or sets how long a pass over the tiles may take before the next one waits for the edits to settle; 50 ms.</summary>
        internal TimeSpan SlowAfter { get; set; } = TimeSpan.FromMilliseconds(50);

        /// <summary>Gets or sets how long the tiles wait after the last edit before they are drawn again, once a pass was slow; 250 ms.</summary>
        internal TimeSpan SettleFor { get; set; } = TimeSpan.FromMilliseconds(250);

        /// <summary>Gets whether the tiles wait for the edits to settle before they are drawn again.</summary>
        internal bool IsWaiting => _settle != null && _settle.IsEnabled;

        /// <summary>Gets how many tile pictures were made since the view was made, for the tests and the timings.</summary>
        internal int PicturesMade { get; private set; }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            CadTiledViewports tiles = _model?.ModelTiles;

            if (tiles == null || !tiles.IsTiled)
            {
                _pictures.Clear();
                return;
            }

            if (ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }

            dc.DrawRectangle(Border, null, new Rect(0, 0, ActualWidth, ActualHeight));
            tiles.AreaAspect = ActualWidth / ActualHeight;
            int made = PicturesMade;
            long began = Stopwatch.GetTimestamp();

            // The selection's grips, found for each tile (an xline's stand a number of pixels off its base point, which a tile's
            // zoom changes), drawn in it over its picture.
            _gripsDrawn = GripsKey();

            foreach (CadTiledViewport tile in tiles.Tiles.Skip(1))
            {
                Rect rect = Place(Box(tile), ActualWidth, ActualHeight, 1.0);

                if (rect.IsEmpty)
                {
                    continue;
                }

                dc.DrawImage(Picture(tile, rect), rect);
                DrawGrips(
                    dc,
                    tile,
                    rect,
                    GripsShown ? Grips(tile.Height > 0.0 ? tile.Height / rect.Height : 0.0) : null
                );
                dc.DrawText(
                    new FormattedText(
                        CadUiLanguage.Show(MainViewModel.ViewportText),
                        CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        new Typeface("Consolas"),
                        11,
                        Label,
                        VisualTreeHelper.GetDpi(this).PixelsPerDip
                    ),
                    new Point(rect.X + 10, rect.Y + 8)
                );
            }

            // What a pass that made pictures took says whether the next one waits for the edits to settle.
            if (PicturesMade != made)
            {
                _lastPass = TimeSpan.FromSeconds((Stopwatch.GetTimestamp() - began) / (double)Stopwatch.Frequency);
            }

            Rect current = CurrentPlace;

            if (!current.IsEmpty)
            {
                current.Inflate(-1.0, -1.0);

                if (!current.IsEmpty)
                {
                    dc.DrawRectangle(null, Accent, current);
                }
            }
        }

        /// <summary>The grips of what is highlighted (the selection), honouring GRIPS, GRIPOBJLIMIT and locked layers as the canvas does.</summary>
        private List<KeyValuePair<string, CadGrip>> Grips(double unitsPerPixel) =>
            CadCanvas.ShownGrips(_model.Document, FirstSelectedHandles(), unitsPerPixel, _gripSize);

        /// <summary>The selected handles eligible for grip display (empty when GRIPS is 0 or GRIPOBJLIMIT is exceeded), computed once per selection change.</summary>
        private IReadOnlyList<string> FirstSelectedHandles()
        {
            IReadOnlyCollection<string> selected = _options?.Selected;
            CadDocument document = _model?.Document;
            int gripsMode = document?.Grips ?? 2;
            int limit = document?.GripObjLimit ?? 100;

            if (selected == null || selected.Count == 0 || gripsMode == 0 || (limit > 0 && selected.Count > limit))
            {
                _cachedSelected = selected;
                _cachedSelectedCount = selected?.Count ?? 0;
                _cachedSelectedVersion = -1;
                _cachedGripLimit = limit;
                _cachedGripsMode = gripsMode;
                _cachedFirstHandles = Array.Empty<string>();
                return _cachedFirstHandles;
            }

            CadSelection selection = document?.Selection;
            int version = selection != null && ReferenceEquals(selected, selection.Handles) ? selection.Version : -1;

            if (
                _cachedFirstHandles != null
                && ReferenceEquals(selected, _cachedSelected)
                && selected.Count == _cachedSelectedCount
                && version == _cachedSelectedVersion
                && limit == _cachedGripLimit
                && gripsMode == _cachedGripsMode
            )
            {
                return _cachedFirstHandles;
            }

            _cachedSelected = selected;
            _cachedSelectedCount = selected.Count;
            _cachedSelectedVersion = version;
            _cachedGripLimit = limit;
            _cachedGripsMode = gripsMode;
            _cachedFirstHandles = CadCanvas.FirstHandles(selected, selected.Count);
            return _cachedFirstHandles;
        }

        /// <summary>
        /// Draws the grips of the selection in a tile, over its picture and within it, sharing <see cref="GripShapes.DrawGrip"/>
        /// with <see cref="CadCanvas"/> so every grip shape (plain square, segment-middle bar, table, MTEXT and dynamic block
        /// custom grips) and the hot grips of the running GRIP edit match the canvas; hover stays per tile.
        /// </summary>
        private void DrawGrips(
            DrawingContext dc,
            CadTiledViewport tile,
            Rect rect,
            List<KeyValuePair<string, CadGrip>> grips
        )
        {
            if (grips == null || grips.Count == 0)
            {
                return;
            }

            var view = new CadView(rect.Width, rect.Height);

            if (tile.Height > 0.0)
            {
                view.ZoomToHeight(tile.Center.X, tile.Center.Y, tile.Height);
            }

            CadDocument doc = _model?.Document;
            Brush gripBrush = GripShapes.BrushOf(
                GripShapes.ColorOf(doc?.GripColor ?? 150, 150, _options.GripColor),
                ref _gripRgb,
                ref _gripBrush
            );
            Brush customGripBrush = GripShapes.BrushOf(
                GripShapes.ColorOf(doc?.GripDynamicColor ?? 140, 140, _options.CustomGripColor),
                ref _customGripRgb,
                ref _customGripBrush
            );
            Brush hotBrush = GripShapes.BrushOf(
                GripShapes.ColorOf(doc?.GripHot ?? 12, 12, _options.GripHotColor),
                ref _hotGripRgb,
                ref _hotGripBrush
            );
            Brush hoverBrush = GripShapes.BrushOf(
                GripShapes.ColorOf(doc?.GripHover ?? 11, 11, _options.GripHoverColor),
                ref _hoverGripRgb,
                ref _hoverGripBrush
            );
            Pen contourPen = GripShapes.PenOf(
                GripShapes.ColorOf(doc?.GripContour ?? 251, 251, _options.GripContourColor),
                ref _contourGripRgb,
                ref _contourGripPen
            );
            IReadOnlyList<KeyValuePair<string, int>> hotGrips = HotGrips();
            dc.PushClip(new RectangleGeometry(rect));

            foreach (KeyValuePair<string, CadGrip> pair in grips)
            {
                bool hot = GripShapes.Contains(hotGrips, pair.Key, pair.Value.Index);
                GripShapes.DrawGrip(
                    dc,
                    view,
                    1.0,
                    rect.TopLeft,
                    _gripSize,
                    pair.Value,
                    gripBrush,
                    customGripBrush,
                    hot,
                    hovered: false,
                    hotBrush,
                    hoverBrush,
                    contourPen
                );
            }

            dc.Pop();
        }

        /// <inheritdoc/>
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);

            // The pictures of the tiles are made in the pixels of the monitor: made again in those of the one come to.
            InvalidateVisual();
        }

        /// <inheritdoc/>
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _pictures.Clear();
        }

        /// <inheritdoc/>
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            CadTiledViewports tiles = _model?.ModelTiles;

            if (tiles == null || !tiles.IsTiled)
            {
                return;
            }

            Point at = e.GetPosition(this);
            CadTiledViewport hit = tiles
                .Tiles.Skip(1)
                .FirstOrDefault(t => Place(Box(t), ActualWidth, ActualHeight, 0.0).Contains(at));

            if (hit != null)
            {
                _model.ActivateTile(hit.Id);
                e.Handled = true;
            }
        }

        private BitmapSource Picture(CadTiledViewport tile, Rect rect)
        {
            Drawn key = KeyOf(tile, rect);

            if (_pictures.TryGetValue(tile.Id, out Drawn kept) && kept.Shows(key))
            {
                return kept.Picture;
            }

            PicturesMade++;

            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var view = new CadView(Math.Max(1.0, rect.Width * scale), Math.Max(1.0, rect.Height * scale));

            if (tile.Height > 0.0)
            {
                view.ZoomToHeight(tile.Center.X, tile.Center.Y, tile.Height);
            }

            CadDocument document = _model.Document;

            using (
                SKBitmap drawn = CadRasterWriter.DrawSelected(
                    document,
                    document.ModelSpace,
                    view,
                    _options ?? new CanvasOptions { FadeLockedLayers = true },
                    _options?.Selected
                )
            )
            {
                BitmapSource picture = BitmapSource.Create(
                    drawn.Width,
                    drawn.Height,
                    96.0 * scale,
                    96.0 * scale,
                    PixelFormats.Pbgra32,
                    null,
                    drawn.GetPixels(),
                    drawn.ByteCount,
                    drawn.RowBytes
                );
                picture.Freeze();
                key.Picture = picture;
                _pictures[tile.Id] = key;
                return picture;
            }
        }

        /// <summary>What a tile's picture shows, as of now: the drawing and how often it changed, the tile's view, the size in pixels and what is highlighted.</summary>
        private Drawn KeyOf(CadTiledViewport tile, Rect rect)
        {
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            return new Drawn
            {
                Document = _model.Document,
                Revision = _model.DrawingRevision,
                CenterX = tile.Center.X,
                CenterY = tile.Center.Y,
                ViewHeight = tile.Height,
                PixelWidth = Math.Max(1.0, rect.Width * scale),
                PixelHeight = Math.Max(1.0, rect.Height * scale),
                Options = Fingerprint(_options),
            };
        }

        /// <summary>A number that changes whenever an option the tiles are drawn with does, the selection and the entity under the cursor among them.</summary>
        private static int Fingerprint(CanvasOptions options)
        {
            if (options == null)
            {
                return 0;
            }
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + options.Background;
                hash = hash * 31 + options.Paper;
                hash = hash * 31 + options.SelectionColor;
                hash = hash * 31 + (options.ShowLineWeights ? 1 : 0);
                hash = hash * 31 + options.LineweightScale.GetHashCode();
                hash = hash * 31 + (options.SmallTextAsBars ? 1 : 0);
                hash = hash * 31 + (options.FontName?.GetHashCode() ?? 0);
                hash = hash * 31 + options.VisibleLineColor;
                hash = hash * 31 + options.GripColor;
                hash = hash * 31 + (options.Hover?.GetHashCode() ?? 0);

                if (options.Selected != null)
                {
                    hash = hash * 31 + options.Selected.Count;

                    foreach (string handle in options.Selected)
                    {
                        hash = hash * 31 + handle.GetHashCode();
                    }
                }

                return hash;
            }
        }

        /// <summary>A tile's picture with what it was made from.</summary>
        private sealed class Drawn
        {
            internal BitmapSource Picture;
            internal CadDocument Document;
            internal int Revision;
            internal double CenterX;
            internal double CenterY;
            internal double ViewHeight;
            internal double PixelWidth;
            internal double PixelHeight;
            internal int Options;

            /// <summary>Whether this picture, made from what it records, shows what another record says.</summary>
            internal bool Shows(Drawn now) =>
                ReferenceEquals(Document, now.Document)
                && Revision == now.Revision
                && CenterX == now.CenterX
                && CenterY == now.CenterY
                && ViewHeight == now.ViewHeight
                && PixelWidth == now.PixelWidth
                && PixelHeight == now.PixelHeight
                && Options == now.Options;
        }

        private static DisplayBox Box(CadTiledViewport t) => new DisplayBox(t.Left, t.Bottom, t.Right, t.Top);

        private static T Frozen<T>(T freezable)
            where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }
}
