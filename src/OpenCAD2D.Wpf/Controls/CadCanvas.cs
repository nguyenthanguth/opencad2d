using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>The point of the drawing under the cursor, in drawing units.</summary>
    public sealed class CadCursorEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="x">The X of the drawing point.</param>
        /// <param name="y">The Y of the drawing point.</param>
        public CadCursorEventArgs(double x, double y)
            : this(x, y, x, y) { }

        /// <summary>Makes the arguments of a cursor whose rubber band ends elsewhere, as at a snap.</summary>
        /// <param name="x">The X of the drawing point.</param>
        /// <param name="y">The Y of the drawing point.</param>
        /// <param name="bandX">The X of the point the rubber band ends at.</param>
        /// <param name="bandY">The Y of the point the rubber band ends at.</param>
        public CadCursorEventArgs(double x, double y, double bandX, double bandY)
        {
            X = x;
            Y = y;
            BandX = bandX;
            BandY = bandY;
        }

        /// <summary>Gets the X of the drawing point.</summary>
        public double X { get; }

        /// <summary>Gets the Y of the drawing point.</summary>
        public double Y { get; }

        /// <summary>
        /// Gets the X of the point the rubber band ends at, which a click takes: at a point prompt the snap's, an endpoint, ortho
        /// or polar, where one holds the cursor; else the cursor's own, <see cref="X"/>.
        /// </summary>
        public double BandX { get; }

        /// <summary>Gets the Y of the point the rubber band ends at, as <see cref="BandX"/> says of the X.</summary>
        public double BandY { get; }
    }

    /// <summary>The objects an event of the canvas is about, as those dragged out of it.</summary>
    public sealed class CadObjectsEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="handles">The handles of the objects, in ordinal order.</param>
        public CadObjectsEventArgs(IReadOnlyList<string> handles)
        {
            Handles = handles;
        }

        /// <summary>Gets the handles of the objects.</summary>
        public IReadOnlyList<string> Handles { get; }
    }

    /// <summary>The object an event of the canvas is about, as the one double-clicked.</summary>
    public sealed class CadObjectEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="handle">The handle of the object.</param>
        public CadObjectEventArgs(string handle)
        {
            Handle = handle;
        }

        /// <summary>Gets the handle of the object.</summary>
        public string Handle { get; }

        /// <summary>The point of the drawing a double click was at; null where the event has none.</summary>
        internal GeoPoint2? At { get; set; }

        /// <summary>How far from <see cref="At"/> the pick box reaches, in the drawing.</summary>
        internal double Aperture { get; set; }
    }

    /// <summary>The arguments of a custom grip clicked: the handle of its block reference and the grip's index.</summary>
    public sealed class CadGripEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="handle">The handle of the block reference.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        public CadGripEventArgs(string handle, int gripIndex)
        {
            Handle = handle;
            GripIndex = gripIndex;
        }

        /// <summary>Gets the handle of the block reference.</summary>
        public string Handle { get; }

        /// <summary>Gets the index of the grip, as <see cref="CadGrips.Of"/> gives it.</summary>
        public int GripIndex { get; }
    }

    /// <summary>
    /// The canvas of the presenter: one space of a <see cref="CadDocument"/> drawn through <see cref="SkiaCanvasRenderer"/> into
    /// a bitmap of the device's pixels, and handled with the mouse as AutoCAD is. The wheel zooms about the cursor, 1.2 times
    /// a notch; dragging with the middle button pans and double-clicking it zooms to the extents. With no command running a
    /// left click picks within 5 pixels (Shift+click adds or removes), and a click on nothing starts a box, as AutoCAD does
    /// with PICKDRAG 0: the box follows the cursor to the click that ends it, left to right a solid blue window that takes
    /// what lies wholly inside, right to left a dashed green crossing that takes what it touches, Esc dropping it; the first
    /// corner stays on its point of the drawing while the wheel zooms or the middle button pans. <see cref="SelectByDragging"/>
    /// lets a box be dragged too; with it off, a press on nothing dragged draws a lasso, as AutoCAD's: drawn clockwise a window,
    /// counter-clockwise a crossing. With <see cref="DragEndsBox"/> on (PICKDRAG 2) a press on nothing is the first click of a box
    /// until the button has been held: let go within half a second the box waits for its second click however far the pointer
    /// went, held longer it is a press and drag once the pointer is far enough. The selected entities show their grips, which drag. With a
    /// command of <see cref="Session"/> running a click answers its prompt: a point prompt takes the point
    /// <see cref="Snap"/> gives, drawn with its marker and a rubber band from the prompt's base point, and "Select objects:"
    /// takes a click or a box; while MOVE, COPY, ROTATE, SCALE or MIRROR waits for its second point, a dashed ghost of the
    /// objects follows the cursor. A right click is Enter; Shift+right-click while a point is asked asks for the object snap
    /// menu (<see cref="SnapMenuRequested"/>); Esc cancels. <see cref="ShowGrid"/> draws grid lines under the drawing.
    /// <para>
    /// The drawing is kept as a picture and drawn again only when what it shows changes: the drawing, its layers, the view,
    /// the size or the colours. The selection is drawn over a copy of that picture and the entity under the cursor over the
    /// selection, so moving the mouse over a sheet of 100 000 items costs a copy of the picture and the one entity. While
    /// the wheel zooms or the middle button pans, the picture is moved and scaled with the view and drawn again once the
    /// view has been still for 80 milliseconds.
    /// </para>
    /// </summary>
    public sealed partial class CadCanvas : FrameworkElement, IDisposable
    {
        /// <summary>Identifies the <see cref="Document"/> property.</summary>
        public static readonly DependencyProperty DocumentProperty = DependencyProperty.Register(
            nameof(Document),
            typeof(CadDocument),
            typeof(CadCanvas),
            new PropertyMetadata(null, OnDocumentChanged)
        );

        /// <summary>Identifies the <see cref="Space"/> property.</summary>
        public static readonly DependencyProperty SpaceProperty = DependencyProperty.Register(
            nameof(Space),
            typeof(CadSpace),
            typeof(CadCanvas),
            new PropertyMetadata(null, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="View"/> property.</summary>
        public static readonly DependencyProperty ViewProperty = DependencyProperty.Register(
            nameof(View),
            typeof(CadView),
            typeof(CadCanvas),
            new PropertyMetadata(null, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="Revision"/> property.</summary>
        public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
            nameof(Revision),
            typeof(int),
            typeof(CadCanvas),
            new PropertyMetadata(0, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="Session"/> property.</summary>
        public static readonly DependencyProperty SessionProperty = DependencyProperty.Register(
            nameof(Session),
            typeof(CadCommandSession),
            typeof(CadCanvas),
            new PropertyMetadata(null, OnSessionChanged)
        );

        /// <summary>Identifies the <see cref="Snap"/> property.</summary>
        public static readonly DependencyProperty SnapProperty = DependencyProperty.Register(
            nameof(Snap),
            typeof(ObjectSnap),
            typeof(CadCanvas),
            new PropertyMetadata(null)
        );

        /// <summary>Identifies the <see cref="ShowGrid"/> property.</summary>
        public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
            nameof(ShowGrid),
            typeof(bool),
            typeof(CadCanvas),
            new PropertyMetadata(false, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="GridSpacing"/> property.</summary>
        public static readonly DependencyProperty GridSpacingProperty = DependencyProperty.Register(
            nameof(GridSpacing),
            typeof(double),
            typeof(CadCanvas),
            new PropertyMetadata(10.0, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="GridSpacingY"/> property.</summary>
        public static readonly DependencyProperty GridSpacingYProperty = DependencyProperty.Register(
            nameof(GridSpacingY),
            typeof(double),
            typeof(CadCanvas),
            new PropertyMetadata(10.0, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="GridMajor"/> property.</summary>
        public static readonly DependencyProperty GridMajorProperty = DependencyProperty.Register(
            nameof(GridMajor),
            typeof(int),
            typeof(CadCanvas),
            new PropertyMetadata(5, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="GridStyle"/> property.</summary>
        public static readonly DependencyProperty GridStyleProperty = DependencyProperty.Register(
            nameof(GridStyle),
            typeof(int),
            typeof(CadCanvas),
            new PropertyMetadata(0, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="GridDisplay"/> property.</summary>
        public static readonly DependencyProperty GridDisplayProperty = DependencyProperty.Register(
            nameof(GridDisplay),
            typeof(int),
            typeof(CadCanvas),
            new PropertyMetadata(3, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="SnapBase"/> property.</summary>
        public static readonly DependencyProperty SnapBaseProperty = DependencyProperty.Register(
            nameof(SnapBase),
            typeof(GeoPoint2),
            typeof(CadCanvas),
            new PropertyMetadata(GeoPoint2.Origin, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="SnapAngle"/> property.</summary>
        public static readonly DependencyProperty SnapAngleProperty = DependencyProperty.Register(
            nameof(SnapAngle),
            typeof(double),
            typeof(CadCanvas),
            new PropertyMetadata(0.0, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="Isoplane"/> property.</summary>
        public static readonly DependencyProperty IsoplaneProperty = DependencyProperty.Register(
            nameof(Isoplane),
            typeof(CadIsoplane?),
            typeof(CadCanvas),
            new PropertyMetadata(null, OnSceneChanged)
        );

        /// <summary>Identifies the <see cref="SnapGridLegacy"/> property.</summary>
        public static readonly DependencyProperty SnapGridLegacyProperty = DependencyProperty.Register(
            nameof(SnapGridLegacy),
            typeof(bool),
            typeof(CadCanvas),
            new PropertyMetadata(false)
        );

        /// <summary>Identifies the <see cref="DynamicInput"/> property.</summary>
        public static readonly DependencyProperty DynamicInputProperty = DependencyProperty.Register(
            nameof(DynamicInput),
            typeof(bool),
            typeof(CadCanvas),
            new PropertyMetadata(false, (d, e) => ((CadCanvas)d).InvalidateVisual())
        );

        private const double GridPixels = 6.0;
        private const double DragPixels = 4.0;

        // PICKDRAG 2's press on nothing is the first click of a box until the button has been held, as AutoCAD 2021 (measured in
        // its window, 2026-12-29): let go within half a second (the system's double-click time there) it is a click and click
        // however far the pointer went; from half a second it is a press and drag past 30 pixels, from one second past 5, across
        // and down each by itself.
        private const int HoldMilliseconds = 500;
        private const double HoldPixels = 30.0;
        private const int LongHoldMilliseconds = 1000;
        private const double LongHoldPixels = 5.0;
        private const int SettleMilliseconds = 80;

        /// <summary>How long the cursor rests on a point before it is acquired for tracking, Extension or Parallel: half a second.</summary>
        private const int RestMilliseconds = 500;

        /// <summary>The most objects a window, crossing or lasso preview highlights: a frame over 300 000 lines took 250 ms, over 100 000 88 ms. Above it the first by the value of the handle.</summary>
        internal const int PreviewCeiling = 100_000;
        private const double GripHoverDelay = 400.0;
        private const double UcsIconArm = 44.0;
        private const double UcsIconLetter = 12.0;
        private const double UcsIconMargin = 12.0;

        /// <summary>The share of their own colour the objects a command is about to move keep while faded: a fifth, as AutoCAD 2021's SCALE shows them.</summary>
        private const double FadedShare = 0.2;

        // A window blue and a crossing green a quarter strong over the drawing, edged in the crosshair's colour, solid for a
        // window and dashed 4 on 2 off for a crossing, as AutoCAD 2021 draws them on its dark background (0, 24, 61 and 0, 61, 12).
        private static readonly Brush WindowFill = Frozen(new SolidColorBrush(Color.FromArgb(64, 0x00, 0x60, 0xF4)));
        private static readonly Brush CrossingFill = Frozen(new SolidColorBrush(Color.FromArgb(64, 0x00, 0xF4, 0x30)));

        // The cursor badges of a window and a crossing, in the colours of their boxes at full strength.
        private static readonly Brush BadgeWindow = Solid(0x0060F4);
        private static readonly Brush BadgeCrossingMiddle = Solid(0x00F430);
        private static readonly Pen CrossingPenLight = Frozen(
            new Pen(Solid(0xE6E9ED), 1.0)
            {
                DashStyle = new DashStyle(new[] { 4.0, 2.0 }, 0.0),
                DashCap = PenLineCap.Flat,
            }
        );
        private static readonly Pen CrossingPenDark = Frozen(
            new Pen(Solid(0x1A1A1A), 1.0)
            {
                DashStyle = new DashStyle(new[] { 4.0, 2.0 }, 0.0),
                DashCap = PenLineCap.Flat,
            }
        );
        private static readonly Brush GripTipFill = Solid(0x262B33);
        private static readonly Pen GripTipEdge = Frozen(new Pen(Solid(0x3A414C), 1.0));
        private static readonly Brush GripTipInk = Solid(0xC9D1DB);
        private static readonly Typeface GripTipFace = new Typeface(
            // not translated: a font
            new FontFamily("JetBrains Mono, Consolas"),
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal
        );
        private static readonly Brush CellFill = Frozen(new SolidColorBrush(Color.FromArgb(46, 0x3D, 0x9B, 0xFF)));
        private static readonly Pen CellPen = Frozen(new Pen(Solid(0x3D9BFF), 3.0));
        private static readonly Brush CellBrush = Solid(0x3D9BFF);
        private static readonly Brush BandHot = Frozen(new SolidColorBrush(Color.FromArgb(153, 0xD2, 0x99, 0x22)));
        private static readonly Pen CrossPenLight = Frozen(new Pen(Solid(0xE6E9ED), 1.0));
        private static readonly Pen CrossPenDark = Frozen(new Pen(Solid(0x1A1A1A), 1.0));

        // The rubber band from the base point, dashed amber 16 on 9 off, as AutoCAD 2021 draws it while SCALE asks its factor.
        private static readonly Pen RubberPen = Frozen(
            new Pen(Solid(0xD39E1A), 1.0)
            {
                DashStyle = new DashStyle(new[] { 16.0, 9.0 }, 0.0),
                DashCap = PenLineCap.Flat,
            }
        );

        // The dashed rubber band requested by AutoLISP (initget 32), reusing RubberPen's colour with shorter 4 on 4 off dashes.
        private static readonly Pen DashedRubberPen = Frozen(
            new Pen(RubberPen.Brush, 1.0)
            {
                DashStyle = new DashStyle(new[] { 4.0, 4.0 }, 0.0),
                DashCap = PenLineCap.Flat,
            }
        );
        private static readonly Pen DarkMarkerPen = Frozen(new Pen(Solid(0xFFFF00), CadSnapMarker.LineWidth));
        private static readonly Pen LightMarkerPen = Frozen(new Pen(Solid(0x1A1A1A), CadSnapMarker.LineWidth));
        private static readonly Pen DarkDottedPen = Frozen(
            new Pen(Solid(0xFFFF00), 1.0) { DashStyle = new DashStyle(new[] { 1.0, 2.0 }, 0.0) }
        );
        private static readonly Pen LightDottedPen = Frozen(
            new Pen(Solid(0x1A1A1A), 1.0) { DashStyle = new DashStyle(new[] { 1.0, 2.0 }, 0.0) }
        );
        private static readonly Pen ActiveFrameLight = Frozen(new Pen(Solid(0xE6E9ED), 3.0));
        private static readonly Pen ActiveFrameDark = Frozen(new Pen(Solid(0x1A1A1A), 3.0));
        private static readonly Brush TipFill = Solid(0x1A1E24);
        private static readonly Pen TipPen = Frozen(new Pen(Solid(0x3A414C), 1.0));
        private static readonly Brush TipInk = Solid(0xE6E9ED);
        private static readonly Brush TagInk = Solid(0x0B1220);
        private static readonly Typeface TipFace = new Typeface(
            // not translated: a font
            new FontFamily("Inter, Segoe UI"),
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal
        );
        private static readonly Typeface TagFace = new Typeface(
            // not translated: a font
            new FontFamily("Inter, Segoe UI"),
            FontStyles.Normal,
            FontWeights.SemiBold,
            FontStretches.Normal
        );

        private readonly SkiaCanvasRenderer _renderer = new SkiaCanvasRenderer();
        private readonly List<GripAt> _grips = new List<GripAt>();
        private readonly List<ViewportTag> _tags = new List<ViewportTag>();
        private readonly CadGhost _ghost = new CadGhost();
        private WriteableBitmap _bitmap;
        private SKBitmap _scene;
        private SKBitmap _marked;
        private int[] _gridPixels;
        private int[] _gridBefore;
        private SceneKey _sceneKey;
        private string _marking;
        private bool _markedDirty = true;
        private double[] _shown;
        private DispatcherTimer _settle;
        private bool _renderQueued;
        private Point? _panFrom;

        // The button that drags the view (_panFrom): the middle one always, the left one in real-time pan and zoom; and whether the drag zooms.
        private MouseButton _panButton;
        private bool _dragZooms;
        private CadRealtimeMode _realtimeShown;
        private Point? _boxFrom;
        private readonly CadSelectionCycler _cycler = new CadSelectionCycler();
        private GeoPoint2 _boxCorner;
        private List<GeoPoint2> _lasso;

        // What Space has made the lasso being drawn; null until then, the way it winds deciding. Whether its kind has been said.
        private CadLassoKind? _lassoKind;
        private bool _lassoSaid;

        // The freehand path of a press on nothing dragged at the prompt of TRIM or EXTEND in Quick mode, in drawing units.
        private List<GeoPoint2> _path;
        private Point _boxTo;
        private bool _boxing;
        private bool _boxOpen;
        private bool _pressOnObject;

        // PICKDRAG 2: when the button went down and when the pointer last moved (the times the events carry), the path the pointer has taken since, which the
        // lasso begins with, and the wait that turns the box into the lasso while the pointer rests, for so long held in all.
        private int _boxPressedAt;
        private int _movedAt;
        private List<GeoPoint2> _trail;
        private DispatcherTimer _hold;
        private int _holdFor;

        // The press was on an object selected, with no command running: dragged, it drags that object.
        private bool _pressOnSelected;
        private bool _swallowUp;
        private Point? _pointDown;
        private GeoPoint2? _cursor;

        // Whether the grid was left out of the last picture as too dense to display, so that the message is said once.
        private bool _gridTooDense;
        private string _typed;
        private Point? _mouse;
        private double _crosshairPercent;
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
        private CadSnapResult _snapped;
        private DispatcherTimer _rest;
        private GeoPoint2? _restAt;
        private double _restAperture;
        private int _hotGrip = -1;
        private int _gripSize = 5;
        private int _gripMultifunctional = 3;
        private int _selectionPreview = 3;
        private int _previewFilter = 3;

        // The hover menu of the grip under the cursor: its items, the grip it is of, its box and the box the cursor may move in
        // without closing it (the menu and the grip), the row under the cursor, and the wait before it opens.
        private IReadOnlyList<CadGripMenuItem> _menu;
        private int _menuGrip = -1;
        private GripAt _menuAt;
        private Rect _menuBox;
        private Rect _menuArea;
        private int _menuRow = -1;
        private DispatcherTimer _menuTimer;
        private bool _disposed;

        // The tip of the custom grip under the cursor: "Width = 900.00 · snaps 800 / 900 / 1000"; null for none.
        private string _gripTip;

        // Where the cursor was when a tool that follows it last answered.
        private Point _watchAt;

        // The tooltip of the object with a hyperlink the cursor is over, and where the cursor is; null for none.
        private string _linkTip;
        private Point _linkTipAt;

        /// <summary>The tooltip shown over the object under the cursor that has a hyperlink; null for none.</summary>
        internal string LinkTip => _linkTip;

        // The hot grips, each the handle of its object and its index there, the one a grip edit starts from first; a grip
        // Shift+clicked turns hot, and a grip edit runs while _gripEditing.
        private readonly List<KeyValuePair<string, int>> _hot = new List<KeyValuePair<string, int>>();

        /// <summary>Gets the hot grips of the canvas, shared with the other tiles of model space.</summary>
        internal IReadOnlyList<KeyValuePair<string, int>> HotGrips => _hot;
        private bool _gripEditing;
        private Point? _gripPress;

        // Ctrl cycling is going on: the grip command ends and the next option starts, which does not make the hot grips cold.
        private bool _cyclingGrip;

        // Ctrl is down and nothing else has been pressed with it.
        private bool _controlTap;

        // Through a viewport: its view in model units as the picture was drawn, and as the wheel or the middle button has
        // moved it since, written into the viewport as one undo step once the view is still.
        private CadView _throughDrawn;
        private CadView _throughNow;
        private string _throughName;

        // On the paper or in model space: the part of the space the view showed when the wheel or the middle button began to
        // move it, recorded as one undo step and one ZOOM Previous entry once the view is still.
        private DisplayBox? _gestureBefore;
        private CadSpace _gestureSpace;
        private CadView _gestureView;
        private string _gestureName;

        /// <summary>Makes an empty canvas.</summary>
        public CadCanvas()
        {
            Focusable = true;
            FocusVisualStyle = null;
            ClipToBounds = true;

            // Commands are typed as letters over the canvas: no input method composes them.
            InputMethod.SetIsInputMethodEnabled(this, false);
            Cursor = IdleCursor;
            _ghost.Letters = text => _renderer.LetterRings(text, Options);

            // The pictures of images are decoded off the window's thread; the canvas draws again as each is ready.
            _renderer.LazyImages = true;
            _pictureDecoded = ListenWeakly(new WeakReference<CadCanvas>(this));
            Loaded += (s, e) =>
            {
                if (_disposed)
                {
                    return;
                }

                _unloaded = false;
                CadImageCache.Decoded -= _pictureDecoded;
                CadImageCache.Decoded += _pictureDecoded;
                AttachDocument(Document);
                AttachSession(Session);
                RequestRender();
            };
            Unloaded += (s, e) =>
            {
                _unloaded = true;
                CadImageCache.Decoded -= _pictureDecoded;
                DetachDocument(Document);
                DetachSession(Session);
                _renderQueued = false;
                StopQueue();
                _settle?.Stop();
                _rest?.Stop();
                _menuTimer?.Stop();
                _hold?.Stop();
                _scene?.Dispose();
                _scene = null;
                _marked?.Dispose();
                _marked = null;
                _gridPixels = null;
                _gridBefore = null;
                _sceneKey = null;
            };
        }

        /// <summary>Raised when a click, a box, a grip or Esc on the canvas has changed the selection or answered a command.</summary>
        public event EventHandler SelectionChanged;

        /// <summary>
        /// Raised, while the canvas draws, once it has taken what it draws highlighted (<see cref="CanvasOptions.Selected"/>) and its
        /// grips anew: the selection or a command changed. The other tiles of model space show the same.
        /// </summary>
        internal event EventHandler HighlightChanged;

        /// <summary>Raised when the cursor moves over the canvas, with the point of the drawing under it.</summary>
        public event EventHandler<CadCursorEventArgs> CursorMoved;

        /// <summary>Raised when the wheel or the middle button has zoomed or panned the view.</summary>
        public event EventHandler ViewChanged;

        /// <summary>Raised when the canvas takes a new size in device pixels, after <see cref="View"/> has been resized to it.</summary>
        public event EventHandler PixelSizeChanged;

        /// <summary>Raised when the canvas has written a line into the session's history, as a grip drag refused.</summary>
        public event EventHandler HistoryWritten;

        /// <summary>Raised by Shift+right-click while a point is asked: the window shows the object snap menu at the cursor.</summary>
        public event EventHandler SnapMenuRequested;

        /// <summary>
        /// Raised by a click on a dynamic block's flip, visibility or lookup grip, or on the arrow of a clip boundary, as AutoCAD's: the window flips the block, or
        /// shows the grip's list at the cursor. A drag grip starts the grip edit instead.
        /// </summary>
        public event EventHandler<CadGripEventArgs> CustomGripClicked;

        /// <summary>
        /// Raised by a right-click while no command runs, or while one runs whose prompt offers options or a grip edit: the
        /// window shows AutoCAD's Default, Edit, Command or Grips menu at the cursor. A right-click at a prompt with no options
        /// is Enter, as it is with no handler at all.
        /// </summary>
        public event EventHandler ShortcutMenuRequested;

        /// <summary>
        /// Raised by a right-click that is Enter (a command runs and SHORTCUTMENU gives its prompt no menu, or a quick click with
        /// SHORTCUTMENU's 16): the window answers it as the key Enter does, taking a value typed in the command line and a field
        /// of dynamic input locked by Tab. With no handler the canvas gives the session an Enter itself.
        /// </summary>
        public event EventHandler EnterRequested;

        /// <summary>Raised by a double click on an object with no command running: the window edits a text in place, as AutoCAD's double click runs TEXTEDIT.</summary>
        public event EventHandler<CadObjectEventArgs> ObjectDoubleClicked;

        /// <summary>Gets or sets whether a press on an object selected, dragged, is a drag of the objects out of the canvas (onto a tool palette): the window sets it while a place that takes them is open; null for never.</summary>
        public Func<bool> ObjectDragWanted { get; set; }

        /// <summary>Raised when objects selected are dragged out of the canvas with no command running, where <see cref="ObjectDragWanted"/> allows it: the window starts the drag.</summary>
        public event EventHandler<CadObjectsEventArgs> ObjectsDragged;

        /// <summary>Raised by a Ctrl+click on an object that has a hyperlink with no command running: the window follows the link, as AutoCAD's Ctrl+click does.</summary>
        public event EventHandler<CadObjectEventArgs> HyperlinkClicked;

        /// <summary>
        /// Gets or sets what the tooltip over an object with a hyperlink says, given the object's handle: the words of its link and "CTRL + click to follow link" under them; null for an object with none. Null for no tooltips and no Ctrl+click.
        /// </summary>
        public Func<string, string> HyperlinkTooltip { get; set; }

        /// <summary>
        /// Gets or sets what a click with no command running inside a cell of a table does (the point, whether Shift was held):
        /// true where it selected the cell, and the click selects nothing else. A click on a line of the table's grid, within the
        /// pick box, picks the table as any object. Set by the window.
        /// </summary>
        public Func<GeoPoint2, bool, bool> CellClicked { get; set; }

        /// <summary>Gets or sets what a double click with no command running inside a cell of a table does: true where it opened the cell for typing. Set by the window.</summary>
        public Func<GeoPoint2, bool> CellDoubleClicked { get; set; }

        /// <summary>Gets or sets what a click with no command running outside every cell does: the cells of a table selected let go. Set by the window.</summary>
        public Action CellsLetGo { get; set; }

        /// <summary>Gets or sets what gives the corners of the cells of a table selected and of their table, which the canvas draws; null for none. Set by the window.</summary>
        public Func<GeoPoint2[][]> CellOutline { get; set; }

        /// <summary>
        /// Gets or sets what gives the pieces after the first of a broken table whose cells are selected, for the bands of letters
        /// and numbers each of them has; null or none for a table that is not broken. Set by the window.
        /// </summary>
        public Func<TableBandPiece[]> CellBands { get; set; }

        /// <summary>
        /// Gets or sets what a click on a band of letters or numbers does, given the range it picks (first row, first column,
        /// last row, last column, whether Shift was held): the column of the letter in its piece, or the row of the number.
        /// True where the range was selected. Set by the window.
        /// </summary>
        public Func<int, int, int, int, bool, bool> CellBandClicked { get; set; }

        /// <summary>Gets or sets the document shown.</summary>
        public CadDocument Document
        {
            get => (CadDocument)GetValue(DocumentProperty);
            set => SetValue(DocumentProperty, value);
        }

        /// <summary>Gets or sets the space of the document shown.</summary>
        public CadSpace Space
        {
            get => (CadSpace)GetValue(SpaceProperty);
            set => SetValue(SpaceProperty, value);
        }

        /// <summary>
        /// Gets or sets the view: the part of the space shown and its zoom, in device pixels. The canvas resizes it to its own
        /// size and changes it as the user zooms and pans.
        /// </summary>
        public CadView View
        {
            get => (CadView)GetValue(ViewProperty);
            set => SetValue(ViewProperty, value);
        }

        /// <summary>Gets or sets a number that, changed, makes the canvas draw again: a view model raises it after it has changed the view or the drawing.</summary>
        public int Revision
        {
            get => (int)GetValue(RevisionProperty);
            set => SetValue(RevisionProperty, value);
        }

        /// <summary>Gets or sets the command line of the document, whose prompts the clicks answer; null for a canvas that only selects.</summary>
        public CadCommandSession Session
        {
            get => (CadCommandSession)GetValue(SessionProperty);
            set => SetValue(SessionProperty, value);
        }

        /// <summary>Gets or sets the object snaps, ortho, polar and grid snap a point is taken through; null for none.</summary>
        public ObjectSnap Snap
        {
            get => (ObjectSnap)GetValue(SnapProperty);
            set => SetValue(SnapProperty, value);
        }

        /// <summary>
        /// The snaps a point is taken through now: none while the implied window runs, whose corners and points are where the
        /// cursor is, as AutoCAD's, unless an object snap override is waiting (END typed or chosen from the Shift+right-click
        /// menu for the corner), which snaps it as it snaps any point.
        /// </summary>
        private ObjectSnap PointSnap =>
            Session != null && Session.IsWindowing && (Snap?.Override ?? CadSnapModes.None) == CadSnapModes.None
                ? null
                : Snap;

        /// <summary>
        /// Gets or sets whether model space and the Block Editor show the grid (GRID, F7): lines across and up a little lighter
        /// than the background, a major line every <see cref="GridMajor"/> a little stronger as AutoCAD's, under the drawing,
        /// every <see cref="GridSpacing"/> units or, where those would come closer than 6 pixels, at the major lines alone,
        /// then 2, 5, 2 and on times them: every 5, 10, 50, 100 times the spacing with a GRIDMAJOR of 5. Dots in their place
        /// and the reach of the grid follow <see cref="GridStyle"/> and <see cref="GridDisplay"/>.
        /// </summary>
        public bool ShowGrid
        {
            get => (bool)GetValue(ShowGridProperty);
            set => SetValue(ShowGridProperty, value);
        }

        /// <summary>
        /// Gets or sets whether the box of dynamic input (DYN) is shown beside the cursor, which then gives the distance and
        /// angle: the tip of a point prompt names an object snap alone, "Endpoint", above the cursor, and the grid, ortho and
        /// polar none, as AutoCAD shows one tip. Off, the tip shows the distance and angle from the base point too,
        /// "Grid · 215.4 &lt; 22°".
        /// </summary>
        public bool DynamicInput
        {
            get => (bool)GetValue(DynamicInputProperty);
            set => SetValue(DynamicInputProperty, value);
        }

        /// <summary>
        /// Gets the tip a point prompt shows beside the cursor now; empty for none. A test reads it. With dynamic input shown
        /// it names an object snap alone, as AutoCAD's: the grid, ortho and polar give none.
        /// </summary>
        internal string PromptTip
        {
            get
            {
                if (!CadPicking.WantsPoint(Session) || !_cursor.HasValue)
                {
                    return string.Empty;
                }

                // AUTOSNAP 2 off leaves out the name of an object snap, and 32 off the tip where ortho, polar or tracking hold the cursor.
                ObjectSnap snap = Snap;
                bool tracked =
                    _snapped != null
                    && (
                        _snapped.Kind == CadSnapKind.Ortho
                        || _snapped.Kind == CadSnapKind.Polar
                        || _snapped.Kind == CadSnapKind.Tracking
                        || _snapped.Tracks.Count > 0
                    );
                bool shown = snap == null || (tracked ? snap.ShowsTrackingTip : snap.ShowsSnapTip);

                if (DynamicInput)
                {
                    CadSnapKind kind = _snapped?.Kind ?? CadSnapKind.None;
                    return
                        !shown
                        || kind == CadSnapKind.None
                        || kind == CadSnapKind.Grid
                        || kind == CadSnapKind.Ortho
                        || kind == CadSnapKind.Polar
                        ? string.Empty
                        : SnapName(_snapped);
                }

                if (tracked && !shown)
                {
                    return string.Empty;
                }

                if (_snapped?.Kind == CadSnapKind.Polar && Session.Prompt.BasePoint.HasValue)
                {
                    return PolarTipText(Session.Prompt.BasePoint.Value, _snapped.Point, Session, snap);
                }

                return TipText(
                    shown ? _snapped : null,
                    Session.Prompt.BasePoint,
                    _snapped?.Point ?? _cursor.Value,
                    Session
                );
            }
        }

        /// <summary>
        /// The tip while polar tracking holds the cursor, as AutoCAD 2021's with DYN off: "Polar: 183.8478 &lt; 45°", the distance
        /// from the base point in LUNITS and LUPREC and the angle in AUNITS and AUPREC counted from the X axis of the UCS; and
        /// "Relative Polar: 100.0000 &lt; 90°", the angle counted from the last segment, where the polar angles are counted from
        /// it (POLARMODE 1 with a segment drawn).
        /// </summary>
        internal static string PolarTipText(
            GeoPoint2 basePoint,
            GeoPoint2 target,
            CadCommandSession session,
            ObjectSnap snap
        )
        {
            CadUcs ucs = snap?.Ucs ?? session.Ucs;
            GeoVector2 way = ucs.ToUcs(target - basePoint);
            double angle = Math.Atan2(way.Y, way.X);
            bool relative = false;

            if (snap != null && snap.PolarFromLastSegment && snap.LastSegment.HasValue)
            {
                GeoVector2 last = ucs.ToUcs(snap.LastSegment.Value);

                if (last.Length > 1E-9)
                {
                    angle -= Math.Atan2(last.Y, last.X);
                    relative = true;
                }
            }

            angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;

            if (angle >= 2.0 * Math.PI - 1E-12)
            {
                angle = 0.0;
            }

            DxfDatabase database = session.Document.Database;
            int aunits = database.Aunits;
            string written = CadUnits.Angle(angle, aunits, database.Auprec);
            written =
                aunits == 0 ? written + "°"
                : aunits == 1 ? written.Replace('d', '°')
                : written;
            string length = CadUnits.Length(way.Length, database.Lunits, database.Luprec);
            return relative
                ? CadTexts.Format("ui.canvas.relative-polar", length, written)
                : CadTexts.Format("ui.canvas.polar", length, written);
        }

        /// <summary>Whether a snap is an object snap, whose marker the magnet holds the cursor on: not the grid, ortho, polar or a tracking line.</summary>
        private static bool IsObjectSnap(CadSnapKind kind) =>
            kind != CadSnapKind.None
            && kind != CadSnapKind.Grid
            && kind != CadSnapKind.Ortho
            && kind != CadSnapKind.Polar
            && kind != CadSnapKind.Tracking;

        /// <summary>Gets or sets the spacing of the grid across, in drawing units; 10 by default, as the snap grid.</summary>
        public double GridSpacing
        {
            get => (double)GetValue(GridSpacingProperty);
            set => SetValue(GridSpacingProperty, value);
        }

        /// <summary>Gets or sets the spacing of the grid up, in drawing units, as the Y of GRIDUNIT; 10 by default.</summary>
        public double GridSpacingY
        {
            get => (double)GetValue(GridSpacingYProperty);
            set => SetValue(GridSpacingYProperty, value);
        }

        /// <summary>
        /// Gets or sets how many lines of the grid lie between its major lines, as AutoCAD's GRIDMAJOR; 5 by default. A grid of
        /// 10 with 4 draws a stronger line every 40 units.
        /// </summary>
        public int GridMajor
        {
            get => (int)GetValue(GridMajorProperty);
            set => SetValue(GridMajorProperty, value);
        }

        /// <summary>
        /// Gets or sets the bits of AutoCAD's GRIDSTYLE, 0 to 7: the grid drawn as dots where lines would cross in 1 model
        /// space, 2 the Block Editor and 4 the layouts, as lines elsewhere; 0, all lines, by default.
        /// </summary>
        public int GridStyle
        {
            get => (int)GetValue(GridStyleProperty);
            set => SetValue(GridStyleProperty, value);
        }

        /// <summary>
        /// Gets or sets the bits of AutoCAD's GRIDDISPLAY, 0 to 15: 1 the grid drawn beyond the limits (LIMMIN, LIMMAX) of
        /// model space, else within them alone; 2 adaptive, its lines thinned out as the view zooms out, else not drawn where
        /// they would lie closer than 6 pixels; 4, with 2, more lines added between them as it zooms in, GRIDMAJOR to a step;
        /// 8 the grid following the dynamic UCS, kept but not drawn by. 3 by default.
        /// </summary>
        public int GridDisplay
        {
            get => (int)GetValue(GridDisplayProperty);
            set => SetValue(GridDisplayProperty, value);
        }

        /// <summary>
        /// Gets or sets whether SNAP holds the cursor on the snap grid with no point asked too, as AutoCAD's SNAPGRIDLEGACY 1:
        /// with SNAP on, the crosshair, the point the status bar shows, the object under it and a click or a box corner go from
        /// one grid point to the next, a cursor at (13, 7) over a snap of 10 being at (10, 10). Off by default, when the snap
        /// holds the cursor only while a point is asked.
        /// </summary>
        public bool SnapGridLegacy
        {
            get => (bool)GetValue(SnapGridLegacyProperty);
            set => SetValue(SnapGridLegacyProperty, value);
        }

        /// <summary>Gets or sets the point the grid is laid from, in the coordinates of the UCS, as AutoCAD's SNAPBASE; the origin by default.</summary>
        public GeoPoint2 SnapBase
        {
            get => (GeoPoint2)GetValue(SnapBaseProperty);
            set => SetValue(SnapBaseProperty, value);
        }

        /// <summary>
        /// Gets or sets the angle the grid and the crosshair are turned by, in radians from the X axis of the UCS, as AutoCAD's
        /// SNAPANG; nought by default.
        /// </summary>
        public double SnapAngle
        {
            get => (double)GetValue(SnapAngleProperty);
            set => SetValue(SnapAngleProperty, value);
        }

        /// <summary>
        /// Gets or sets the plane of an isometric snap, as AutoCAD's SNAPISOPAIR while SNAPSTYL is 1: the grid is drawn on the
        /// two axes of the plane, its lines through points twice <see cref="GridSpacingY"/> apart, and the crosshair along
        /// them; null, by default, for the rectangular grid and crosshair.
        /// </summary>
        public CadIsoplane? Isoplane
        {
            get => (CadIsoplane?)GetValue(IsoplaneProperty);
            set => SetValue(IsoplaneProperty, value);
        }

        /// <summary>Gets how the space is drawn: background, paper and selection colours, the entity under the cursor.</summary>
        public CanvasOptions Options { get; } = new CanvasOptions { FadeLockedLayers = true };

        /// <summary>The options the space shown is drawn with: <see cref="Options"/>, or for a layout where the drawer chose the colour round the paper or turned the paper off, a copy with that.</summary>
        private CanvasOptions RenderOptions => Options.ForSpace(Space);

        /// <summary>Whether the object under the cursor glows, as SELECTIONEFFECT says; what a box dragged would take does not.</summary>
        internal bool RolloverGlow { get; set; } = true;

        /// <summary>Gets or sets how much a notch of the wheel zooms: 1.2 by default, as AutoCAD's ZOOMFACTOR (Options › OpenCAD2D).</summary>
        public double WheelZoomFactor { get; set; } = 1.2;

        /// <summary>Gets or sets whether the wheel turned forward zooms out, as AutoCAD's ZOOMWHEEL 1; off by default, forward zooms in (Options › OpenCAD2D).</summary>
        public bool WheelReversed { get; set; }

        /// <summary>Gets or sets how far from the cursor a click picks an entity, in device-independent pixels: 5 by default, as AutoCAD's PICKBOX.</summary>
        public double PickboxPixels { get; set; } = 5.0;

        /// <summary>
        /// Gets or sets the size of the grips, 1 to 255: 5 by default, as AutoCAD's GRIPSIZE (Options › Selection ›
        /// Grips). A plain grip is a square <c>2 × size + 5</c> device-independent pixels across (15 at 5, 25 at 10); the bar
        /// of a polyline's segment middle is 22 by 6 at 5, and the table, MTEXT and dynamic block grips scale with it.
        /// </summary>
        public int GripSize
        {
            get => _gripSize;
            set
            {
                value = Math.Min(255, Math.Max(1, value));

                if (value != _gripSize)
                {
                    _gripSize = value;
                    CloseGripMenu();
                    FindGrips();
                    InvalidateVisual();
                }
            }
        }

        /// <summary>
        /// Gets or sets which ways to the options of a multi-functional grip are on, 0 to 3: 3 by default, as AutoCAD's
        /// GRIPMULTIFUNCTIONAL. Bit 2 shows the hover menu once the cursor has rested <see cref="GripMenuDelay"/> on the grip;
        /// bit 1 is Ctrl cycling: each tap of Ctrl while a grip edit of one hot grip waits for its first point goes on to the
        /// grip's next option (<see cref="OnControlUp"/>).
        /// </summary>
        public int GripMultifunctional
        {
            get => _gripMultifunctional;
            set
            {
                _gripMultifunctional = Math.Min(3, Math.Max(0, value));

                if ((_gripMultifunctional & 2) == 0)
                {
                    CloseGripMenu();
                }
            }
        }

        /// <summary>Gets how long the cursor rests on a multi-functional grip before its menu opens: 400 milliseconds.</summary>
        public static TimeSpan GripMenuDelay => TimeSpan.FromMilliseconds(GripHoverDelay);

        /// <summary>Gets the side of the square of a plain grip, in device-independent pixels (<see cref="GripShapes.Square"/>).</summary>
        private double GripSquare => GripShapes.Square(_gripSize);

        /// <summary>Gets or sets how far from the cursor a point snaps, in device-independent pixels: 10 by default, as AutoCAD's APERTURE.</summary>
        public double AperturePixels { get; set; } = 10.0;

        /// <summary>
        /// Gets or sets whether a box can also be dragged, pressed at one corner and released at the other, as AutoCAD's
        /// PICKDRAG 1: off by default, when a box is only clicked at one corner and then at the other, as PICKDRAG 0. Off, a
        /// click on nothing starts a box that the next click ends; on, a box is only dragged, and a click on nothing starts
        /// none.
        /// </summary>
        public bool SelectByDragging { get; set; }

        /// <summary>
        /// Gets or sets whether, with <see cref="SelectByDragging"/> off, a box dragged is made as the button is let go, a
        /// box clicked at its two corners being made as well: AutoCAD's PICKDRAG 2 where it draws no lasso
        /// (<see cref="LassoSelection"/> off). Off by default, when the box dragged stays open for the click that ends it, as
        /// PICKDRAG 0. A press on an object dragged starts a box or a lasso too where <see cref="DragOnObject"/> is on.
        /// <para>
        /// On, a press on nothing drags only once the button has been held, as AutoCAD 2021's: let go within 500 ms it is a
        /// click and click; from 500 ms it is a press and drag past 30 pixels, from 1000 ms past 5.
        /// </para>
        /// </summary>
        public bool DragEndsBox { get; set; }

        /// <summary>
        /// Gets or sets whether a press and drag on nothing, with no box dragged (<see cref="SelectByDragging"/> off), draws a lasso: on
        /// by default, as PICKDRAG 2 with PICKAUTO's 4 on. Off for PICKDRAG 0, where a box is only clicked at its two corners, or with
        /// PICKAUTO's 4 off.
        /// </summary>
        public bool LassoSelection { get; set; } = true;

        /// <summary>
        /// Gets or sets whether a click on nothing starts a selection window by itself at the "Select objects:" prompt of a command,
        /// and a press and drag on nothing draws one (<see cref="SelectByDragging"/>), as PICKAUTO's 1, implied windowing: on by
        /// default. At the Command prompt a window is made whatever it says, as AutoCAD's documentation scopes the bit to
        /// "Select objects:" (<see cref="ImpliedWindowNow"/>).
        /// </summary>
        public bool ImpliedWindow { get; set; } = true;

        /// <summary>Whether a click on nothing makes a window now: always at the Command prompt, where PICKAUTO's 1 does not reach, and as <see cref="ImpliedWindow"/> says while a command runs.</summary>
        private bool ImpliedWindowNow => ImpliedWindow || !IsRunning;

        /// <summary>
        /// Gets or sets whether a press that begins on an object, dragged, draws a selection window where <see cref="SelectByDragging"/>
        /// or <see cref="DragEndsBox"/> is on, as PICKAUTO's 2: on until set, as the canvas always was; the window's settings give
        /// it PICKAUTO's own, off by default.
        /// </summary>
        public bool DragOnObject { get; set; } = true;

        /// <summary>Gets or sets whether a double click edits the object under it (text in its editor, attributes, a table cell), as AutoCAD's DBLCLKEDIT: on by default.</summary>
        public bool DoubleClickEdit { get; set; } = true;

        /// <summary>Gets or sets how long, in milliseconds, the right button is held for the shortcut menu while SHORTCUTMENU's 16 is on, as SHORTCUTMENUDURATION: 250 by default.</summary>
        public int ShortcutMenuDuration { get; set; } = 250;

        /// <summary>Gets or sets whether the aperture box, a square the size of <see cref="AperturePixels"/>, is drawn at the cursor while a point is asked and an object snap is on, as AutoCAD's APBOX: off by default.</summary>
        public bool ApertureBox { get; set; }

        /// <summary>Gets or sets the size of the AutoSnap marker, 1 to 20, as AUTOSNAPSIZE: 5 draws it 9 pixels across, as the canvas always did.</summary>
        public int MarkerSize { get; set; } = 5;

        /// <summary>Gets or sets which alignment paths are drawn, as TRACKPATH: 1 an object snap tracking path only between the point acquired and the cursor, 2 no polar tracking path; 0, the default, the full-length object snap tracking paths and the polar one.</summary>
        public int TrackPath { get; set; }

        /// <summary>
        /// Gets or sets which objects selection preview and the highlight under the cursor leave out, 0 to 63, as AutoCAD 2021's
        /// PREVIEWFILTER: 1 objects on locked layers, 2 objects in external references (a reference to one), 4 tables, 8 multiline
        /// text, 16 hatches, 32 objects in groups. 3 by default.
        /// </summary>
        public int PreviewFilter
        {
            get => _previewFilter;
            set
            {
                int clamped = Math.Min(63, Math.Max(0, value));

                if (clamped == _previewFilter)
                {
                    return;
                }

                _previewFilter = clamped;
                ClearPreview();
            }
        }

        /// <summary>
        /// Gets or sets when selection preview highlights objects under the cursor or inside a selection box, 0 to 3: 3 by
        /// default, as AutoCAD 2021's SELECTIONPREVIEW (bit 1 when no command is active, bit 2 when a command asks for
        /// objects). At prompts that do not ask for objects, no preview is shown whatever the value.
        /// </summary>
        public int SelectionPreview
        {
            get => _selectionPreview;
            set
            {
                int clamped = Math.Min(3, Math.Max(0, value));

                if (clamped == _selectionPreview)
                {
                    return;
                }

                _selectionPreview = clamped;

                if (!IsPreviewEnabled(Session))
                {
                    ClearPreview();
                }
                else if (_boxing || _lasso != null)
                {
                    RequestRender();
                }
            }
        }

        /// <summary>
        /// Gets or sets the size of the crosshair drawn at the cursor, in per cent of the canvas's larger side, with the pickbox
        /// at its middle while no point is asked for, as AutoCAD's CURSORSIZE: 0, the default, for the system's cross. At 100 the
        /// lines run across the whole canvas whatever the cursor position (through a viewport, across its frame).
        /// </summary>
        public double CrosshairPercent
        {
            get => _crosshairPercent;
            set
            {
                _crosshairPercent = Math.Max(0.0, Math.Min(100.0, value));
                Cursor = IdleCursor;
                InvalidateVisual();
            }
        }

        /// <summary>The cursor while nothing is dragged: none where the crosshair is drawn, else the system's cross.</summary>
        private Cursor IdleCursor =>
            RealtimeMode == CadRealtimeMode.Pan ? Cursors.Hand
            : RealtimeMode == CadRealtimeMode.Zoom ? CadCursors.Magnifier
            : _crosshairPercent > 0.0 ? Cursors.None
            : Cursors.Cross;

        /// <summary>The real-time mode the command running asks the canvas for (PAN, ZOOM's Enter): a drag of the left button moves the view by the drag, or zooms it about its centre; none while no such prompt waits.</summary>
        private CadRealtimeMode RealtimeMode =>
            Session != null && Session.IsRunning && Session.Prompt != null
                ? Session.Prompt.Realtime
                : CadRealtimeMode.None;

        /// <summary>The brush of the grips, in the colour of GRIPCOLOR or <see cref="CanvasOptions.GripColor"/>.</summary>
        private Brush GripBrush =>
            GripShapes.BrushOf(
                GripShapes.ColorOf(Document?.GripColor ?? 150, 150, Options.GripColor),
                ref _gripRgb,
                ref _gripBrush
            );

        /// <summary>The brush of a dynamic block's custom grips, in the colour of GRIPDYNCOLOR or <see cref="CanvasOptions.CustomGripColor"/>.</summary>
        private Brush CustomGripBrush =>
            GripShapes.BrushOf(
                GripShapes.ColorOf(Document?.GripDynamicColor ?? 140, 140, Options.CustomGripColor),
                ref _customGripRgb,
                ref _customGripBrush
            );

        /// <summary>The brush of hot (selected) grips, in the colour of GRIPHOT or <see cref="CanvasOptions.GripHotColor"/>.</summary>
        private Brush HotGripBrush =>
            GripShapes.BrushOf(
                GripShapes.ColorOf(Document?.GripHot ?? 12, 12, Options.GripHotColor),
                ref _hotGripRgb,
                ref _hotGripBrush
            );

        /// <summary>The brush of hovered grips, in the colour of GRIPHOVER or <see cref="CanvasOptions.GripHoverColor"/>.</summary>
        private Brush HoverGripBrush =>
            GripShapes.BrushOf(
                GripShapes.ColorOf(Document?.GripHover ?? 11, 11, Options.GripHoverColor),
                ref _hoverGripRgb,
                ref _hoverGripBrush
            );

        /// <summary>The pen of the outline round a plain grip, in the colour of GRIPCONTOUR or <see cref="CanvasOptions.GripContourColor"/>.</summary>
        private Pen ContourGripPen =>
            GripShapes.PenOf(
                GripShapes.ColorOf(Document?.GripContour ?? 251, 251, Options.GripContourColor),
                ref _contourGripRgb,
                ref _contourGripPen
            );

        /// <summary>Recomputes the grips shown for the current selection and schedules a redraw (called when GRIPS, GRIPOBJLIMIT, GRIPTIPS or grip colours change).</summary>
        internal void RefreshGrips()
        {
            FindGrips();
            InvalidateVisual();
        }

        /// <summary>
        /// Gets the spacing the grid is drawn at: the spacing asked, times 5, 10, 50, 100 and on, the first whose lines lie at
        /// least a number of pixels apart. A grid of 10 at 0.18 pixels to the unit is drawn every 50, 9 pixels apart.
        /// </summary>
        /// <param name="pixelsPerUnit">The zoom.</param>
        /// <param name="spacing">The spacing asked, in drawing units.</param>
        /// <param name="leastPixels">The least distance between lines, in pixels.</param>
        /// <returns>The spacing drawn, in drawing units; 0 where the spacing or the zoom is not above nought.</returns>
        public static double GridStep(double pixelsPerUnit, double spacing, double leastPixels) =>
            AdaptiveStep(pixelsPerUnit, spacing, leastPixels, 5);

        /// <summary>
        /// The spacing the grid is drawn at with a major line every so many: the spacing asked, then the major lines alone,
        /// then 2, 5, 2 and on times that, the first whose lines lie at least a number of pixels apart; with 5, as
        /// <see cref="GridStep"/> gives.
        /// </summary>
        private static double AdaptiveStep(double pixelsPerUnit, double spacing, double leastPixels, int major)
        {
            if (
                !(spacing > 0.0)
                || !(pixelsPerUnit > 0.0)
                || double.IsInfinity(spacing)
                || double.IsInfinity(pixelsPerUnit)
            )
            {
                return 0.0;
            }

            double step = spacing;

            for (int i = 0; step * pixelsPerUnit < leastPixels && i < 60; i++)
            {
                step *=
                    i == 0 && major > 1 ? major
                    : i % 2 == 0 ? 5.0
                    : 2.0;
            }

            return step * pixelsPerUnit >= leastPixels && !double.IsInfinity(step) ? step : 0.0;
        }

        /// <summary>Gets the width of the canvas in device pixels.</summary>
        public int PixelWidth { get; private set; }

        /// <summary>Gets the height of the canvas in device pixels.</summary>
        public int PixelHeight { get; private set; }

        /// <summary>Gets the snap the cursor takes now, while a point prompt waits; null otherwise.</summary>
        public CadSnapResult CurrentSnap => _snapped;

        /// <summary>Gets the number of grips drawn: those of the selected entities while no command runs, 100 entities at most.</summary>
        public int GripCount => _grips.Count;

        /// <summary>Gets the device pixels to one WPF unit: 1 at 96 dots per inch, 1.5 at 144, and 1 where the canvas is in no window.</summary>
        public double PixelScale
        {
            get
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                return source?.CompositionTarget == null ? 1.0 : source.CompositionTarget.TransformToDevice.M11;
            }
        }

        /// <summary>Gets the point of the drawing under a point of the canvas, as a block dropped there is placed.</summary>
        /// <param name="p">The point, in WPF units of the canvas.</param>
        /// <returns>The drawing point; null where no drawing is shown.</returns>
        public GeoPoint2? DrawingPointAt(Point p)
        {
            CadView view = WorkView;

            if (view == null)
            {
                return null;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            return new GeoPoint2(x, y);
        }

        /// <summary>
        /// Puts the cursor on a point of the drawing, as moving the mouse there does: the snap, the rubber band and the hover
        /// follow it. A screenshot taken with no mouse uses it to show a command in progress.
        /// </summary>
        /// <param name="x">The X of the drawing point.</param>
        /// <param name="y">The Y of the drawing point.</param>
        public void MoveCursorTo(double x, double y)
        {
            CadView view = WorkView;

            if (view == null)
            {
                return;
            }

            view.DrawingToPixel(x, y, out double px, out double py);
            double scale = PixelScale;
            var at = new Point(px / scale, py / scale);
            Track(at);

            if (_crosshairPercent > 0.0)
            {
                _mouse = at;
                InvalidateVisual();
            }
        }

        /// <summary>Gets how many times the drawing itself has been drawn, not counting the selection and the hover drawn over it; a test reads it.</summary>
        internal int SceneRenders { get; private set; }

        /// <summary>
        /// Gets or sets how many bands the drawing is drawn in (<see cref="SkiaCanvasRenderer.ForceBands"/>): nought, the default,
        /// leaves it to the frame; 1 draws on the window's thread alone. A test or a timing sets it to compare the two.
        /// </summary>
        internal int SceneBands
        {
            get => _renderer.ForceBands;
            set => _renderer.ForceBands = value;
        }

        /// <summary>Gets whether the view has moved since the picture was drawn and the canvas waits for it to be still before drawing it again.</summary>
        internal bool IsSettling => _settle != null && _settle.IsEnabled;

        /// <summary>
        /// Draws the space now rather than at the next frame, as a screenshot taken with no window showing needs. The drawing
        /// itself is drawn again only where what it shows has changed; the selection and the entity under the cursor always. A
        /// view of a viewport zoomed or panned through it and not yet written is written first, one undo step.
        /// </summary>
        public void RenderNow()
        {
            if (_disposed)
            {
                return;
            }

            _renderQueued = false;
            StopQueue();
            _settle?.Stop();
            CommitView();
            double scale = PixelScale;
            int width = (int)Math.Ceiling(ActualWidth * scale);
            int height = (int)Math.Ceiling(ActualHeight * scale);

            if (width <= 0 || height <= 0)
            {
                return;
            }

            if (width != PixelWidth || height != PixelHeight)
            {
                PixelWidth = width;
                PixelHeight = height;
                View?.Resize(width, height);
                PixelSizeChanged?.Invoke(this, EventArgs.Empty);

                // What the handlers changed is drawn now, not at the next frame.
                _renderQueued = false;
                StopQueue();
            }

            DrawFrame(width, height, scale);
        }

        /// <summary>The frame of the canvas drawn, as <see cref="RenderNow"/> does once the view is committed and the size known: the drawing, the marks over it and the bitmap the window shows.</summary>
        private void DrawFrame(int width, int height, double scale)
        {
            // With no window there is no render pass to copy a drawn bitmap to the screen's side, so a screenshot or a test
            // would see the bitmap as first drawn: there each drawing takes a bitmap of its own.
            bool fresh =
                _bitmap == null
                || _bitmap.PixelWidth != width
                || _bitmap.PixelHeight != height
                || PresentationSource.FromVisual(this) == null;

            if (fresh)
            {
                _bitmap = new WriteableBitmap(width, height, 96.0 * scale, 96.0 * scale, PixelFormats.Pbgra32, null);
            }

            CadView view = View;

            if (view != null && (Math.Abs(view.Width - width) > 0.5 || Math.Abs(view.Height - height) > 0.5))
            {
                view.Resize(width, height);
            }

            CadDocument document = Document;
            CadSpace space = Space;
            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            bool empty = document == null || space == null || view == null;

            if (!empty)
            {
                UpdateBoxPreview(document);
                DrawScene(document, space, view, info, scale);
                DrawMarked(document, space, view, info);
            }

            _bitmap.Lock();

            try
            {
                using (SKSurface surface = SKSurface.Create(info, _bitmap.BackBuffer, _bitmap.BackBufferStride))
                {
                    if (empty)
                    {
                        int rgb = Options.ForSpace(Space).Background;
                        surface.Canvas.Clear(new SKColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
                    }
                    else
                    {
                        Copy(_marked ?? _scene, info, _bitmap.BackBuffer, _bitmap.BackBufferStride);
                        IReadOnlyCollection<string> preview = HighlightPreviewHandles();

                        if (preview.Count > 0)
                        {
                            using (var pixels = new SKPixmap(info, _bitmap.BackBuffer, _bitmap.BackBufferStride))
                            {
                                Highlight(surface.Canvas, document, preview, true, pixels);
                            }
                        }
                    }

                    surface.Canvas.Flush();
                }

                _bitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));
            }
            finally
            {
                _bitmap.Unlock();
            }

            if (empty)
            {
                _sceneKey = null;
                _shown = null;
                FindGrips();
            }
            else
            {
                _shown = new[] { view.CenterX, view.CenterY, view.PixelsPerUnit, view.Width, view.Height };
                _throughDrawn = Through is DxfViewport through ? CadViewports.ModelView(view, through) : null;
            }

            InvalidateVisual();
        }

        /// <summary>
        /// Draws the space again with the pictures of its images read at once, not on a worker thread that a screenshot taken
        /// with no window never waits for, so that an image is in the picture and not its frame alone.
        /// </summary>
        internal void RenderNowWithImages()
        {
            if (_disposed)
            {
                return;
            }

            _renderer.LazyImages = false;
            _sceneKey = null;

            try
            {
                RenderNow();
            }
            finally
            {
                _renderer.LazyImages = true;
            }
        }

        /// <summary>
        /// The canvas's own picture as last drawn, a PNG of 8-bit red, green and blue: the pixels the window composes its overlays
        /// over, which <c>--screenshot --canvas</c> writes for the tests of the headless render to compare. Null before the
        /// canvas has drawn.
        /// </summary>
        internal byte[] BitmapPng()
        {
            if (_bitmap == null)
            {
                return null;
            }

            _bitmap.Lock();

            try
            {
                var info = new SKImageInfo(
                    _bitmap.PixelWidth,
                    _bitmap.PixelHeight,
                    SKColorType.Bgra8888,
                    SKAlphaType.Premul
                );

                using (var picture = new SKBitmap())
                {
                    picture.InstallPixels(info, _bitmap.BackBuffer, _bitmap.BackBufferStride);
                    return CadRasterWriter.Encode(picture, CadImageFormat.Png);
                }
            }
            finally
            {
                _bitmap.Unlock();
            }
        }

        /// <summary>
        /// <see cref="BitmapPng"/> of a drawing drawn by one thread: where the canvas drew the drawing in bands (a frame of 2 500
        /// items or more), the frame is drawn again with one band first, so that a picture sent to a program (Remote, MCP) is the
        /// one <c>CadRender</c> and a screenshot give, byte for byte, not the live picture whose bands differ from it beside their
        /// seams. The view is not committed and nothing is drawn where a frame is already waiting to be drawn (the picture is
        /// then as last drawn), as a request to look must change nothing.
        /// </summary>
        internal byte[] BitmapPngOfOneBand()
        {
            if (
                _bitmap != null
                && _renderer.LastBands > 1
                && !_renderQueued
                && !IsSettling
                && Document != null
                && Space != null
                && View != null
            )
            {
                int bands = SceneBands;
                SceneBands = 1;
                _sceneKey = null;

                try
                {
                    DrawFrame(PixelWidth, PixelHeight, PixelScale);
                }
                finally
                {
                    SceneBands = bands;
                }
            }

            return BitmapPng();
        }

        /// <summary>The drawing and its grid, into the kept picture, where what it shows has changed since it was last drawn.</summary>
        private void DrawScene(CadDocument document, CadSpace space, CadView view, SKImageInfo info, double scale)
        {
            var o = Options;
            DisplayBox paper = space.PaperBounds;
            CadUcs ucs = document.Ucs.WorkingOf(space);
            List<DxfViewport> grids = ViewportsWithGrid(space, Through).ToList();
            string numbers = string.Join(
                "|",
                new object[]
                {
                    view.CenterX,
                    view.CenterY,
                    view.PixelsPerUnit,
                    view.Width,
                    view.Height,
                    info.Width,
                    info.Height,
                    scale,
                    o.Background,
                    o.Paper,
                    o.ForSpace(space).Background,
                    o.ForSpace(space).Paper,
                    o.ShowPaperShadow,
                    o.ShowPrintableArea,
                    o.XrefFade,
                    o.BlockEditorBackground,
                    o.ShowLineWeights,
                    o.LineweightScale,
                    o.SmallTextAsBars,
                    o.FontName,
                    o.VisibleLineColor,
                    ShowGrid,
                    GridSpacing,
                    GridSpacingY,
                    GridMajor,
                    GridStyle,
                    GridDisplay,
                    GridLimitsKey(document),
                    SnapBase.X,
                    SnapBase.Y,
                    SnapAngle,
                    Isoplane,
                    paper.MinX,
                    paper.MinY,
                    paper.MaxX,
                    paper.MaxY,
                    ucs.Origin.X,
                    ucs.Origin.Y,
                    ucs.Angle,
                    CadImageCache.Version,
                    Through == null,
                    OwnGridKey(space),
                    string.Join("|", grids.Select(v => GridKey(v, true))),
                    document.LayerLockFadeControl > 0 ? document.LayerLockFadeControl : 0,
                    document.LayerLockFadeControl > 0
                        ? string.Join(",", document.Database.LayerTable.Where(l => l.IsLocked).Select(l => l.Name))
                        : string.Empty,
                }.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))
            );
            var key = new SceneKey(document.GetShownDisplay(space), numbers);

            if (_scene != null && _scene.Width == info.Width && _scene.Height == info.Height && key.Same(_sceneKey))
            {
                return;
            }

            Fit(ref _scene, info);

            _renderer.RenderSceneBanded(
                info,
                _scene.GetPixels(),
                _scene.RowBytes,
                document,
                space,
                view,
                Options.ForSpace(space)
            );

            // In a layout, the grid of each viewport whose grid is on, each in its frame, as AutoCAD keeps a grid by viewport;
            // then the grid of model space and the Block Editor, of a layout's paper space, or of the viewport worked through.
            foreach (DxfViewport other in grids)
            {
                DrawGrid(_scene, view, scale, ucs, space, other);
            }

            bool dense = ShowGrid && DrawGrid(_scene, view, scale, ucs, space, Through);

            // As AutoCAD says it, once as the grid comes on or the view goes to where it is too dense, not at each redraw.
            if (dense && !_gridTooDense && Session != null)
            {
                Session.Write(CadTexts.Get("ui.canvas.grid-too-dense-to-display"));
                HistoryWritten?.Invoke(this, EventArgs.Empty);
            }

            _gridTooDense = dense;
            _sceneKey = key;
            _markedDirty = true;
            SceneRenders++;
        }

        /// <summary>
        /// The snap and grid of the viewport whose grid a layout shows, its viewport 1 or the one worked through, and where the
        /// one worked through lies and looks, as the kept picture's key holds them, so that GRIDUNIT set there or the
        /// viewport's view changed draws the grid again; empty in model space and the Block Editor.
        /// </summary>
        private string OwnGridKey(CadSpace space)
        {
            DxfViewport through = space.IsModel ? null : Through;
            DxfViewport own = space.IsModel ? null : through ?? SheetViewport(space);
            return own == null ? string.Empty : GridKey(own, through != null);
        }

        /// <summary>
        /// The snap and grid of a viewport as the kept picture's key holds them, with where it lies and looks for one whose grid
        /// is drawn through it: the one worked through, or another whose grid is on (<see cref="ViewportsWithGrid"/>), so that a
        /// grid switched or set in one of them, or its view changed, draws them again.
        /// </summary>
        private static string GridKey(DxfViewport own, bool through)
        {
            GeoVector2 grid = own.GridIncrement;
            GeoVector2 snap = own.SnapIncrement;
            GeoPoint2 origin = own.SnapBasePoint;
            var numbers = new List<object>
            {
                own.Handle,
                grid.X,
                grid.Y,
                snap.X,
                snap.Y,
                own.GridMajor,
                SheetGridDisplay(own),
                origin.X,
                origin.Y,
                own.SnapAngle,
                own.SnapIsometric,
                own.SnapIsoPair,
            };

            if (through)
            {
                GeoPoint3 centre = own.CenterPoint;
                GeoPoint2 middle = own.ViewCenter;
                numbers.AddRange(
                    new object[]
                    {
                        centre.X,
                        centre.Y,
                        own.Width,
                        own.Height,
                        middle.X,
                        middle.Y,
                        own.ViewHeight,
                        own.TwistAngle,
                    }
                );
            }

            return string.Join(",", numbers.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
        }

        /// <summary>The limits of model space as the kept picture's key holds them, so that LIMITS changed draws the grid again.</summary>
        private static string GridLimitsKey(CadDocument document)
        {
            DxfDatabase database = document.Database;
            return string.Join(
                ",",
                new[] { database.Limmin.X, database.Limmin.Y, database.Limmax.X, database.Limmax.Y }.Select(v =>
                    v.ToString("R", CultureInfo.InvariantCulture)
                )
            );
        }

        private static readonly Pen UcsPenLight = Frozen(new Pen(Brushes.White, 1.5));
        private static readonly Pen UcsPenDark = Frozen(new Pen(Brushes.Black, 1.5));

        private CadDocument _refEditLockedDocument;
        private CadRefEdit _refEditLockedSession;
        private DxfDatabase _refEditLockedDatabase;
        private DisplayList2 _refEditLockedDisplay;
        private IReadOnlyList<string> _refEditLockedHandles = Array.Empty<string>();

        private int _backgroundRgb = -1;
        private SolidColorBrush _backgroundBrush;

        private bool _ucsTextLight;
        private double _ucsTextDip = double.NaN;
        private FormattedText _ucsTextX;
        private FormattedText _ucsTextY;
        private FormattedText _ucsTextW;
        private Point _ucsGeomCorner;
        private Vector _ucsGeomXArm;
        private StreamGeometry _ucsHeadX;
        private StreamGeometry _ucsHeadY;
        private StreamGeometry _ucsBox;

        private int _gripsVersion;

        /// <summary>
        /// The objects outside the working set of a reference edited in place, cached by session and database edit count so
        /// hover-only frames during REFEDIT do not scan and sort the entire drawing on every mouse move.
        /// </summary>
        private IReadOnlyList<string> RefEditLockedHandlesFor(CadDocument document, CadSpace space)
        {
            CadRefEdit edit = document.RefEdit;

            if (edit == null || Space != document.ModelSpace)
            {
                return Array.Empty<string>();
            }

            DxfDatabase db = document.Database;
            DisplayList2 display = document.GetDisplay(space);

            if (
                ReferenceEquals(document, _refEditLockedDocument)
                && ReferenceEquals(edit, _refEditLockedSession)
                && ReferenceEquals(db, _refEditLockedDatabase)
                && ReferenceEquals(display, _refEditLockedDisplay)
            )
            {
                return _refEditLockedHandles;
            }

            IReadOnlyList<string> handles = document.RefEditLockedHandles();
            _refEditLockedDocument = document;
            _refEditLockedSession = edit;
            _refEditLockedDatabase = db;
            _refEditLockedDisplay = display;
            _refEditLockedHandles = handles;
            return handles;
        }

        private void ClearRefEditLockedCache()
        {
            _refEditLockedDocument = null;
            _refEditLockedSession = null;
            _refEditLockedDatabase = null;
            _refEditLockedDisplay = null;
            _refEditLockedHandles = Array.Empty<string>();
        }

        /// <summary>
        /// The selection, and while "Select objects:" waits the objects it has gathered, drawn over a copy of the kept picture
        /// where either or the picture has changed; nothing kept where nothing is highlighted. The grips follow.
        /// </summary>
        private void DrawMarked(CadDocument document, CadSpace space, CadView view, SKImageInfo info)
        {
            CadCommandSession session = Session;
            IReadOnlyList<string> faded = Faded();

            // The objects outside the working set of a reference edited in place stay faded, as AutoCAD fades them by XFADECTL.
            IReadOnlyList<string> locked = RefEditLockedHandlesFor(document, space);
            CadTableLive live = Through == null && IsRunning ? session.Prompt?.InPlace?.TableLive : null;
            IReadOnlyList<DisplayItem2> typed = live != null ? live.Items : Array.Empty<DisplayItem2>();
            string marking = string.Join(
                "|",
                Options.SelectionColor,
                Options.ShowLineWeights,
                Options.LineweightScale,
                Options.SmallTextAsBars,
                IsRunning,
                document.Selection.Count,
                session?.Gathering.Count ?? 0,
                faded.Count,
                locked.Count,
                document.XFadeControl,
                typed.Count > 0 ? live.Version : -1
            );

            if (
                !_markedDirty
                && marking == _marking
                && (_marked == null || (_marked.Width == info.Width && _marked.Height == info.Height))
            )
            {
                return;
            }

            IReadOnlyCollection<string> highlighted = Highlighted(document);

            if (faded.Count > 0)
            {
                // The objects a command is about to move are drawn faded where they stand, not highlighted.
                var kept = new HashSet<string>(highlighted, StringComparer.OrdinalIgnoreCase);
                kept.ExceptWith(faded);
                highlighted = kept;
            }

            if (typed.Count > 0)
            {
                // The table drawn from the words typed is not drawn again, highlighted, from the table in the drawing.
                var kept = new HashSet<string>(highlighted, StringComparer.OrdinalIgnoreCase);
                kept.Remove(live.Handle);
                highlighted = kept;
            }

            Options.Selected = highlighted;

            if (typed.Count > 0)
            {
                // A table whose cell is typed in: its rows as the words typed lay them out, drawn over the table blanked out.
                Fit(ref _marked, info);

                using (SKSurface surface = SKSurface.Create(info, _marked.GetPixels(), _marked.RowBytes))
                using (SKPixmap pixels = _marked.PeekPixels())
                {
                    Copy(_scene, info, _marked.GetPixels(), _marked.RowBytes);
                    Fade(surface.Canvas, document, locked, LockedShare(document));
                    _renderer.RenderFaded(
                        surface.Canvas,
                        document,
                        Space,
                        View,
                        RenderOptions,
                        new[] { live.Handle },
                        0.0
                    );
                    _renderer.RenderItems(surface.Canvas, document, Space, View, RenderOptions, typed);
                    Highlight(surface.Canvas, document, highlighted, false, pixels);
                    surface.Canvas.Flush();
                }
            }
            else if (faded.Count > 0)
            {
                Fit(ref _marked, info);

                using (SKSurface surface = SKSurface.Create(info, _marked.GetPixels(), _marked.RowBytes))
                using (SKPixmap pixels = _marked.PeekPixels())
                {
                    Copy(_scene, info, _marked.GetPixels(), _marked.RowBytes);
                    Fade(surface.Canvas, document, locked, LockedShare(document));
                    Fade(surface.Canvas, document, faded);
                    Highlight(surface.Canvas, document, highlighted, false, pixels);
                    surface.Canvas.Flush();
                }
            }
            else if (highlighted.Count == 0 && locked.Count == 0)
            {
                _marked?.Dispose();
                _marked = null;
            }
            else
            {
                Fit(ref _marked, info);

                using (SKSurface surface = SKSurface.Create(info, _marked.GetPixels(), _marked.RowBytes))
                using (SKPixmap pixels = _marked.PeekPixels())
                {
                    Copy(_scene, info, _marked.GetPixels(), _marked.RowBytes);
                    Fade(surface.Canvas, document, locked, LockedShare(document));

                    if (highlighted.Count > 0)
                    {
                        Highlight(surface.Canvas, document, highlighted, false, pixels);
                    }

                    surface.Canvas.Flush();
                }
            }

            _marking = marking;
            _markedDirty = false;
            FindGrips();
            HighlightChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>A kept picture of the canvas's size, made anew where it has none or one of another size.</summary>
        private static void Fit(ref SKBitmap bitmap, SKImageInfo info)
        {
            if (bitmap != null && bitmap.Width == info.Width && bitmap.Height == info.Height)
            {
                return;
            }

            bitmap?.Dispose();
            bitmap = new SKBitmap(info);
        }

        /// <summary>Copies a kept picture, pixel for pixel, into a buffer of the same size.</summary>
        private static void Copy(SKBitmap from, SKImageInfo info, IntPtr to, int rowBytes)
        {
            using (SKPixmap pixels = from.PeekPixels())
            {
                pixels.ReadPixels(info, to, rowBytes);
            }
        }

        /// <summary>
        /// How the picture shown has to move to follow a view zoomed or panned since it was drawn, in device-independent
        /// units: scaled by the change of zoom about the canvas's corner and moved by the change of centre; null where the
        /// view is the one it was drawn at.
        /// </summary>
        private Transform MovedSinceDrawn(CadView view, double scale)
        {
            double[] shown = _shown;

            if (
                view == null
                || shown == null
                || (
                    shown[0] == view.CenterX
                    && shown[1] == view.CenterY
                    && shown[2] == view.PixelsPerUnit
                    && shown[3] == view.Width
                    && shown[4] == view.Height
                )
            )
            {
                return null;
            }

            double s = view.PixelsPerUnit / shown[2];
            double tx = view.Width / 2.0 + (shown[0] - view.CenterX) * view.PixelsPerUnit - shown[3] / 2.0 * s;
            double ty = view.Height / 2.0 - (shown[1] - view.CenterY) * view.PixelsPerUnit - shown[4] / 2.0 * s;
            var moved = new MatrixTransform(s, 0.0, 0.0, s, tx / scale, ty / scale);
            moved.Freeze();
            return moved;
        }

        /// <summary>The view zoomed or panned by the mouse: the picture follows it at once and is drawn again once the view is still.</summary>
        private void ViewMoved()
        {
            ViewChanged?.Invoke(this, EventArgs.Empty);

            if (_settle == null)
            {
                _settle = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(SettleMilliseconds),
                };
                _settle.Tick += (s, e) =>
                {
                    _settle.Stop();
                    RenderNow();
                };
            }

            _settle.Stop();
            _settle.Start();
            InvalidateVisual();
        }

        /// <summary>
        /// Esc on the canvas: stops a box or a grip being dragged; else ends the command running; else clears the selection.
        /// </summary>
        public void Cancel()
        {
            CadCommandSession session = Session;
            bool window = IsWindowDrawn;

            if (CancelGesture())
            {
                // The implied window ends with its box, "*Cancel*" after its prompt.
                if (window)
                {
                    session.Escape();
                }

                return;
            }

            if (session != null && (session.IsRunning || session.IsAwaitingLisp))
            {
                session.Escape();
            }
            else
            {
                Document?.Selection.Clear();
            }

            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Gets whether the box of the implied window follows the cursor, its opposite corner asked.</summary>
        internal bool IsWindowDrawn => _boxOpen && Session != null && Session.IsWindowOpen;

        /// <summary>Stops a pan, a box being dragged, or turns the grips Shift made hot cold, as the first Esc does.</summary>
        /// <returns>Whether there was one to stop.</returns>
        public bool CancelGesture() => CancelGesture(true);

        // The click that ends a press keeps selection cycling armed, for it is what the cycling takes; Esc disarms it.
        private bool CancelGesture(bool disarm)
        {
            // Esc in the middle of a drag of real-time pan or zoom ends the drag and, not counted here, goes on to end the command.
            bool realtimeDrag =
                _panFrom.HasValue && _panButton == MouseButton.Left && RealtimeMode != CadRealtimeMode.None;
            bool any =
                _menu != null
                || (_panFrom.HasValue && !realtimeDrag)
                || _boxFrom.HasValue
                || _cycler.IsArmed
                || (_hot.Count > 0 && !_gripEditing)
                || _tableDrag != null
                || IsDraggingSelection
                || _cellPress.HasValue;
            DropSelectionDrag();
            CancelTableGesture();
            CloseGripMenu();

            if (disarm)
            {
                _cycler.Disarm();
            }

            if (_panFrom.HasValue)
            {
                EndPan();

                if (realtimeDrag)
                {
                    ReleaseMouseCapture();
                }
            }

            bool clearingPreview = _boxing || _lasso != null || (Options.Preview != null && Options.Preview.Count > 0);
            _hold?.Stop();
            _boxFrom = null;
            _lasso = null;
            _path = null;
            _boxing = false;
            _boxOpen = false;

            // A grip held pressed holds the mouse too: let go of it, Esc ending the press before the button is up.
            bool gripPressed = _gripPress.HasValue;
            _gripPress = null;

            if (gripPressed)
            {
                ReleaseMouseCapture();
            }

            if (clearingPreview)
            {
                ClearPreview();
            }

            bool clearedHot = !_gripEditing && _hot.Count > 0;

            if (!_gripEditing)
            {
                _hot.Clear();
            }

            if (clearedHot)
            {
                HighlightChanged?.Invoke(this, EventArgs.Empty);
            }

            if (any)
            {
                ReleaseMouseCapture();
                InvalidateVisual();
            }

            return any;
        }

        /// <summary>Ends a pan: the idle cursor back, and the picture drawn at the next frame rather than after the wait.</summary>
        private void EndPan()
        {
            _panFrom = null;
            _dragZooms = false;
            Cursor = IdleCursor;

            if (IsSettling)
            {
                _settle.Stop();
                RequestRender();
            }
        }

        /// <summary>
        /// The mouse taken from the canvas while a button is held (Alt+Tab, the Windows key, a prompt of another program): the
        /// button-up goes elsewhere, so a pan ends here, or the view would follow the mouse with no button held. A press that
        /// began a box or a grip stretch is dropped too, once the handlers that released the capture themselves have run.
        /// </summary>
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);

            if (_panFrom.HasValue)
            {
                EndPan();
            }

            if (
                _gripPress.HasValue
                || (_boxFrom.HasValue && !_boxOpen)
                || _cellPress.HasValue
                || _cellDragging
                || _tableDragPress.HasValue
                || DragHoldsMouse
            )
            {
                Dispatcher.BeginInvoke(new Action(DropPressWithoutCapture));
            }
        }

        /// <summary>Says whether the left button is held now; the test of <see cref="DropPressWithoutCapture"/>, replaceable in a test.</summary>
        internal Func<bool> LeftButtonHeld { get; set; } = () => Mouse.LeftButton == MouseButtonState.Pressed;

        /// <summary>
        /// A press of the left button that no longer holds the mouse and was not ended by a button-up: dropped. Where the left
        /// button is still held (the capture went to a middle-button pan that ended) the press goes on. A drag of the objects
        /// selected is dropped whatever is held: its own pan keeps the mouse for it, so something else has taken it, and a
        /// release it never hears of would leave the objects to be moved by the next click.
        /// </summary>
        private void DropPressWithoutCapture()
        {
            if (
                !IsMouseCaptured
                && (
                    DragHoldsMouse
                    || (
                        !LeftButtonHeld()
                        && (
                            _gripPress.HasValue
                            || (_boxFrom.HasValue && !_boxOpen)
                            || _cellPress.HasValue
                            || _cellDragging
                            || _tableDragPress.HasValue
                        )
                    )
                )
            )
            {
                CancelGesture();
            }
        }

        // The event is static: a canvas held by it directly stays for good where its Unloaded never fires, as of a window ended
        // without being closed. The handler holds it weakly and takes itself off once the canvas is gone.
        private static EventHandler ListenWeakly(WeakReference<CadCanvas> canvas)
        {
            EventHandler handler = null;
            handler = (sender, e) =>
            {
                if (canvas.TryGetTarget(out CadCanvas listening))
                {
                    listening.OnPictureDecoded(sender, e);
                }
                else
                {
                    CadImageCache.Decoded -= handler;
                }
            };
            return handler;
        }

        /// <summary>A picture decoded on a worker thread: the canvas draws again on its own thread.</summary>
        private void OnPictureDecoded(object sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (!_disposed && IsLoaded)
                    {
                        RequestRender();
                    }
                })
            );
        }

        /// <summary>Releases the typefaces of the renderer and the kept pictures.</summary>
        public void Dispose()
        {
            _disposed = true;
            CadImageCache.Decoded -= _pictureDecoded;
            DetachDocument(Document);
            DetachSession(Session);
            _ghost.Follow(null);
            _renderQueued = false;
            StopQueue();
            _settle?.Stop();
            _rest?.Stop();
            _menuTimer?.Stop();
            _hold?.Stop();
            _renderer.Dispose();
            _scene?.Dispose();
            _scene = null;
            _marked?.Dispose();
            _marked = null;
            _gridPixels = null;
            _gridBefore = null;
            _sceneKey = null;
            ClearRefEditLockedCache();
        }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext drawingContext)
        {
            var whole = new Rect(0, 0, ActualWidth, ActualHeight);
            int rgb = Space != null && Space.IsBlockEditor ? Options.BlockEditorBackground : RenderOptions.Background;

            if (_backgroundBrush == null || _backgroundRgb != rgb)
            {
                _backgroundBrush = Frozen(
                    new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb))
                );
                _backgroundRgb = rgb;
            }

            drawingContext.DrawRectangle(_backgroundBrush, null, whole);
            double scale = PixelScale;

            CadView view = View;

            if (_bitmap != null)
            {
                Transform moved = MovedSinceDrawn(view, scale);

                if (moved != null)
                {
                    drawingContext.PushTransform(moved);
                }

                drawingContext.DrawImage(
                    _bitmap,
                    new Rect(0, 0, _bitmap.PixelWidth / scale, _bitmap.PixelHeight / scale)
                );

                if (moved != null)
                {
                    drawingContext.Pop();
                }

                DrawMovedThrough(drawingContext, scale);
            }

            // Through a viewport, what follows the cursor is drawn in model units, as the viewport shows them.
            CadView work = WorkView;

            if (view != null)
            {
                DrawUcsIcon(drawingContext, work, scale);
                DrawAuthoring(drawingContext, work, scale);
                DrawTags(drawingContext, view, scale);
                DrawActiveFrame(drawingContext);
                DrawTemporaryGraphics(drawingContext, work, scale);
                DrawTransients(drawingContext, work, scale);
                DrawWatched(drawingContext, work, scale);
                DrawGrips(drawingContext, work, scale);
                DrawConstraintBars(drawingContext, work, scale);
                DrawCells(drawingContext, work, scale);
                DrawTableDrag(drawingContext, work, scale);
                DrawMark(drawingContext, work, scale);
                _viewportDrawn = false;
                _copiesDrawn = false;
                LastGhostFiguresDrawn = 0;
                LastGhostPathsDrawn = 0;
                _dashesSpent = 0.0;
                _dashesFull = false;
                LastGhostFiguresDashed = 0;
                DrawPrompt(drawingContext, work, scale);

                // The geometry of a drag is kept only while a drag is drawn.
                if (!_copiesDrawn)
                {
                    _copiesKept = null;
                }

                if (!_viewportDrawn && _viewportFigures.Count > 0)
                {
                    _viewportFigures.Clear();
                }

                DrawBand(drawingContext, work, scale);
                DrawCrosshair(drawingContext);
                DrawLinkTip(drawingContext);
            }

            if (_path != null && view != null)
            {
                DrawPath(drawingContext, work, scale);
            }
            else if (_lasso != null && view != null)
            {
                DrawLasso(drawingContext, work, scale);
            }
            else if (_boxing && _boxFrom.HasValue)
            {
                Point a = BoxCorner();
                bool crossing = _boxTo.X < a.X;
                drawingContext.DrawRectangle(
                    crossing ? CrossingFill : WindowFill,
                    BoxPen(crossing),
                    new Rect(a, _boxTo)
                );
            }
        }

        /// <inheritdoc/>
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            RequestRender();
        }

        /// <summary>Raised when the canvas comes to a monitor of another scale, with the factor the view shown was zoomed by.</summary>
        internal event Action<double> MonitorScaleChanged;

        /// <inheritdoc/>
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);

            // The canvas holds more or fewer pixels for the same size on screen: the view takes as many more or fewer to the
            // unit, so that a window carried to a monitor of another scale shows the same part of the drawing.
            if (View is CadView view && oldDpi.DpiScaleX > 0.0 && newDpi.DpiScaleX > 0.0)
            {
                view.ZoomAt(view.Width / 2.0, view.Height / 2.0, newDpi.DpiScaleX / oldDpi.DpiScaleX);
                MonitorScaleChanged?.Invoke(newDpi.DpiScaleX / oldDpi.DpiScaleX);
            }

            RequestRender();
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            CadView view = View;

            if (view == null)
            {
                return;
            }

            Point p = PositionOf(e);
            double scale = PixelScale;
            double factor = Math.Pow(WheelZoomFactor, (WheelReversed ? -e.Delta : e.Delta) / 120.0);

            // Through a viewport its view zooms, the paper staying; through one whose display is locked, the paper zooms.
            if (MovesThrough)
            {
                CadView model = WorkView;
                model.ZoomAt(p.X * scale, p.Y * scale, factor);
                _throughNow = model;
                _throughName = "ZOOM";
            }
            else
            {
                BeginGesture(view, "ZOOM");
                view.ZoomAt(p.X * scale, p.Y * scale, factor);
            }

            e.Handled = true;
            ViewMoved();
        }

        /// <inheritdoc/>
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            _controlTap = false;
            HoldOrtho();
            Focus();
            Point p = e.ChangedButton == MouseButton.Left ? OnLegacyGrid(PositionOf(e)) : PositionOf(e);

            if (e.ChangedButton == MouseButton.Right)
            {
                _rightPressedAt = e.Timestamp;
            }

            // A click on a row of the hover menu chooses it; a click anywhere else closes the menu and goes on.
            if (_menu != null)
            {
                int row = e.ChangedButton == MouseButton.Left ? MenuRowAt(p) : -1;

                if (row >= 0)
                {
                    ChooseGripMenuRow(row);
                    _swallowUp = true;
                    e.Handled = true;
                    return;
                }

                CloseGripMenu();
            }

            if (e.ChangedButton != MouseButton.Middle && SecondButton(e.ChangedButton))
            {
                e.Handled = true;
                return;
            }

            // A tool of OpenCAD2D.Mgd hears of a double click before what it does.
            if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2 && Document != null)
            {
                CadCodeHost.DoubleClicked?.Invoke(Document, DrawingAt(p));
            }

            if (e.ChangedButton == MouseButton.Right && !IsRunning)
            {
                PressRightDrag(p);
            }

            if (TableMouseDown(e.ChangedButton, p))
            {
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Middle)
            {
                if (e.ClickCount == 2)
                {
                    ZoomExtents();
                }
                else if (!_panFrom.HasValue)
                {
                    _panFrom = p;
                    _panButton = MouseButton.Middle;
                    _dragZooms = false;
                    CaptureMouse();
                    Cursor = Cursors.SizeAll;
                }

                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && RealtimeMode != CadRealtimeMode.None)
            {
                // Real-time pan and zoom: the left button drags the view, and a click answers nothing; a drag of the middle button
                // going on is left to finish.
                if (!_panFrom.HasValue)
                {
                    _panFrom = p;
                    _panButton = MouseButton.Left;
                    _dragZooms = RealtimeMode == CadRealtimeMode.Zoom;
                    CaptureMouse();
                }

                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && ViewportClick(p, e.ClickCount == 2))
            {
                CancelGesture();
                _swallowUp = true;
                e.Handled = true;
            }
            else if (
                e.ChangedButton == MouseButton.Left
                && e.ClickCount == 2
                && !IsRunning
                && DoubleClickEdit
                && CellDoubleClicked != null
                && InsideCell(p)
                && CellDoubleClicked(DrawingAt(p))
            )
            {
                CancelGesture();
                _swallowUp = true;
                e.Handled = true;
            }
            else if (
                e.ChangedButton == MouseButton.Left
                && (Modifiers & ModifierKeys.Control) != 0
                && !IsRunning
                && HyperlinkClicked != null
                && HyperlinkTooltip != null
                && ObjectAt(p) is string linked
                && HyperlinkTooltip(linked) != null
            )
            {
                // Ctrl+click on an object with a hyperlink follows it, and selects nothing.
                CancelGesture();
                _swallowUp = true;
                HyperlinkClicked(this, new CadObjectEventArgs(linked));
                e.Handled = true;
            }
            else if (
                e.ChangedButton == MouseButton.Left
                && e.ClickCount == 2
                && !IsRunning
                && DoubleClickEdit
                && EditAttributesAt(p)
            )
            {
                _swallowUp = true;
                e.Handled = true;
            }
            else if (
                e.ChangedButton == MouseButton.Left
                && e.ClickCount == 2
                && !IsRunning
                && DoubleClickEdit
                && ObjectDoubleClicked != null
                && (ObjectAt(p) ?? BlockTableAt(p)) is string handle
            )
            {
                CancelGesture();
                _swallowUp = true;
                ObjectDoubleClicked(
                    this,
                    new CadObjectEventArgs(handle)
                    {
                        At = DrawingAt(p),
                        Aperture = PickboxPixels * PixelScale / WorkView.PixelsPerUnit,
                    }
                );
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left)
            {
                Track(p);

                if (_boxOpen && _boxFrom.HasValue)
                {
                    // The click that ends a box started by a click; its release is not a click of its own. The implied window
                    // the command line asks about ends with it, the box shown selecting.
                    Point from = BoxCorner();
                    GeoPoint2 corner = _boxCorner;

                    // An object snap override waiting snaps the corner the click ends the box at; read before the window ends.
                    Point end = p;

                    if (WorkView != null && TryOverride(DrawingAt(p), out GeoPoint2 snapped))
                    {
                        end = ToScreen(WorkView, snapped, PixelScale);
                    }

                    CancelGesture();
                    Session?.EndWindow();
                    _swallowUp = true;
                    SelectBox(corner, from, end, (Modifiers & ModifierKeys.Shift) != 0);
                }
                else if (CadPicking.WantsPoint(Session) || ReadsInput)
                {
                    _pointDown = p;
                }
                else if (!IsRunning && _hotGrip >= 0)
                {
                    // Shift+click makes a grip hot, or cold again; a click starts the grip edit from the grip clicked, the
                    // grips made hot before going with it, as AutoCAD's. Let go away from where it was pressed, the grip is
                    // dragged there.
                    var grip = new KeyValuePair<string, int>(_grips[_hotGrip].Handle, _grips[_hotGrip].Grip.Index);
                    CadGripKind kind = _grips[_hotGrip].Grip.Kind;

                    if (
                        (Modifiers & ModifierKeys.Shift) == 0
                        && _grips[_hotGrip].Grip.Tool is { ClickOpensMenu: true }
                        && OpenGripMenuNow(true)
                    )
                    {
                        _swallowUp = true;
                    }
                    else if (
                        (Modifiers & ModifierKeys.Shift) == 0
                        && _grips[_hotGrip].Grip.Tool is { } tool
                        && tool.Clicked(Document)
                    )
                    {
                        // The tool did what a click on its grip does: no grip edit starts.
                        _hot.Clear();
                        _swallowUp = true;
                    }
                    else if (
                        (Modifiers & ModifierKeys.Shift) == 0
                        && (
                            kind == CadGripKind.CustomFlip
                            || kind == CadGripKind.CustomList
                            || kind == CadGripKind.ClipFlip
                        )
                    )
                    {
                        // A dynamic block's flip grip flips it and a visibility or lookup grip lists its values, as AutoCAD's; the arrow of a clip boundary turns the clip inside out.
                        _hot.Clear();
                        _swallowUp = true;
                        CustomGripClicked?.Invoke(this, new CadGripEventArgs(grip.Key, grip.Value));
                    }
                    else if ((Modifiers & ModifierKeys.Shift) == 0 && kind == CadGripKind.SplineMethod)
                    {
                        // A spline's method-switch triangle lists its method menu when clicked rather than starting a STRETCH.
                        _hot.Clear();
                        _swallowUp = true;
                        OpenGripMenuNow(onClick: true);
                    }
                    else if ((Modifiers & ModifierKeys.Shift) != 0)
                    {
                        if (!_hot.Remove(grip))
                        {
                            _hot.Add(grip);
                        }

                        _swallowUp = true;
                        HighlightChanged?.Invoke(this, EventArgs.Empty);
                    }
                    else
                    {
                        _hot.Remove(grip);
                        _hot.Insert(0, grip);
                        _gripEditing = Session != null && Session.StartGripEdit(_hot);

                        if (_gripEditing)
                        {
                            _gripPress = p;
                            CaptureMouse();
                        }
                        else
                        {
                            _hot.Clear();
                        }
                    }

                    InvalidateVisual();
                }
                else
                {
                    _boxFrom = p;
                    _boxCorner = DrawingAt(p);
                    _boxTo = p;
                    _boxing = false;
                    _pressOnObject = IsObjectAt(p);
                    // With Shift held the drag takes away, so it starts a box or a lasso there as anywhere.
                    _pressOnSelected = _pressOnObject && (Modifiers & ModifierKeys.Shift) == 0 && SelectedAt(p);
                    CaptureMouse();
                    PressInCell(p);
                    _boxPressedAt = e.Timestamp;
                    _trail = new List<GeoPoint2> { _boxCorner };

                    if (LassoSelection && AwaitsHold)
                    {
                        ArmHold(HoldMilliseconds, HoldMilliseconds);
                    }
                }

                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point at = OnLegacyGrid(PositionOf(e));
            _movedAt = e.Timestamp;

            if (TableMouseMove(at))
            {
                return;
            }

            Track(at);

            // Through a viewport the cursor is an arrow off its frame, as AutoCAD's.
            if (!_panFrom.HasValue && Through is DxfViewport through)
            {
                Cursor = InsideFrame(through, at) ? IdleCursor : Cursors.Arrow;
            }

            if (_crosshairPercent > 0.0)
            {
                _mouse = at;
                InvalidateVisual();
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            Point at = e.ChangedButton == MouseButton.Left ? OnLegacyGrid(PositionOf(e)) : PositionOf(e);

            if (e.ChangedButton == MouseButton.Left)
            {
                _hold?.Stop();
            }

            if (ReleaseSelectionDrag(e.ChangedButton, at))
            {
                e.Handled = true;
            }
            else if (IsDraggingSelection && !(e.ChangedButton == _panButton && _panFrom.HasValue))
            {
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && TableMouseUp(at))
            {
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Right && ReadsInput)
            {
                // grread is told of the right button: no menu opens and no Enter is made of it.
                Session.FeedRightClick(GrReadPoint(DrawingAt(at)), (int)Math.Round(at.X * PixelScale), ShortcutMenu);
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Right && !IsRunning && ConstraintBarMenu(at))
            {
                // A right click on an icon of a constraint bar: its menu, whatever the shortcut menu is.
                e.Handled = true;
            }
            else if (e.ChangedButton == _panButton && _panFrom.HasValue)
            {
                EndPan();

                // A pan of the middle button in a drag of the objects selected leaves the drag the mouse it holds.
                if (!DragHoldsMouse)
                {
                    LetGoOfMouse();
                }

                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && _gripPress.HasValue)
            {
                // The press that started a grip edit: let go where it was pressed, the grip waits for a click; dragged away,
                // the point it is let go at, snapped, is the stretch point.
                Vector moved = at - _gripPress.Value;
                _gripPress = null;
                ReleaseMouseCapture();

                if (Math.Abs(moved.X) > DragPixels || Math.Abs(moved.Y) > DragPixels)
                {
                    Track(at);
                    Click(at, false);
                    HistoryWritten?.Invoke(this, EventArgs.Empty);
                }

                InvalidateVisual();
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && _pointDown.HasValue)
            {
                _pointDown = null;
                Click(at, false);
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && _swallowUp)
            {
                _swallowUp = false;
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && _boxFrom.HasValue && !_boxOpen)
            {
                Point from = BoxCorner();
                Point pressed = _boxFrom.Value;
                GeoPoint2 corner = _boxCorner;
                bool boxing = _boxing;

                // PICKDRAG 2: a press and drag only where it was held long enough for as far as the pointer is now; the lasso
                // of one that no move and no wait has begun yet begins here.
                bool waits = AwaitsHold;
                bool dragged = !waits || Dragged(at - pressed, unchecked(e.Timestamp - _boxPressedAt));

                if (waits && dragged && LassoSelection && _lasso == null && _path == null)
                {
                    TrailTo(DrawingAt(at));
                    StartLasso();
                }

                List<GeoPoint2> lasso = _lasso;
                List<GeoPoint2> path = _path;
                _lasso = null;
                _path = null;
                ReleaseMouseCapture();
                bool shift = (Modifiers & ModifierKeys.Shift) != 0;

                if (path != null && path.Count >= 2)
                {
                    // A path dragged on nothing at TRIM or EXTEND in Quick mode is a fence: each object it crossed is cut or run on.
                    CancelGesture();
                    Session.FeedPath(path);
                    SelectionChanged?.Invoke(this, EventArgs.Empty);
                }
                else if (lasso != null && CadPicking.TakesLasso(lasso, _lassoKind))
                {
                    // A lasso drawn clockwise takes what it holds whole, counter-clockwise what it touches, unless Space has
                    // made it a window, a crossing or a fence.
                    CancelGesture();

                    if (Document != null && WorkSpace != null)
                    {
                        CadPicking.LassoDone(Document, WorkSpace, Session, lasso, shift, _lassoKind);
                        SelectionChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
                else if (boxing && (SelectByDragging || (DragEndsBox && dragged)) && ImpliedWindowNow)
                {
                    // An object snap override waiting snaps the corner the drag began at, as it snaps the first corner of a box
                    // clicked, and is spent there: the corner the button is let go at is taken as it lies.
                    if (TryOverride(corner, out GeoPoint2 overridden))
                    {
                        corner = overridden;
                    }

                    CancelGesture();
                    SelectBox(corner, from, at, shift);
                }
                else if (_pressOnObject || !TakesBox || !ImpliedWindowNow || SelectByDragging)
                {
                    // An object pressed is the one picked, wherever the button is let go. With a box only dragged (PICKDRAG
                    // 1) a click on nothing is a click on nothing: no box is left open.
                    CancelGesture(false);
                    Click(_pressOnObject ? pressed : at, shift);
                }
                else
                {
                    // A press on nothing leaves the box open, following the cursor to the click that ends it; at the Command
                    // prompt the command line asks for its opposite corner, F, WP and CP turning it into a fence or a polygon.
                    // An object snap override waiting (END typed or chosen from the menu) snaps the first corner.
                    if (TryOverride(corner, out GeoPoint2 overridden))
                    {
                        corner = overridden;
                        _boxCorner = overridden;
                    }

                    // A "Select objects:" that takes no window (ssget ":E", ":E:S") answers a click on nothing itself: nil at once for ":E:S", "0 found" for ":E".
                    if (Session != null && !Session.StartWindow(corner))
                    {
                        CancelGesture(false);
                        Click(at, shift);
                    }
                    else
                    {
                        _boxOpen = true;
                        _boxing = true;
                        _boxTo = at;
                        Options.Hover = null;
                        RequestRender();
                        InvalidateVisual();
                    }
                }

                e.Handled = true;
            }
            else if (
                e.ChangedButton == MouseButton.Right
                && (Modifiers & ModifierKeys.Shift) != 0
                && CadPicking.WantsModifiers(Session)
            )
            {
                // Shift+right-click while a point or objects are asked: the object snap menu, as AutoCAD's, its choice for that point alone.
                SnapMenuRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
            else if (
                e.ChangedButton == MouseButton.Right
                && (
                    IsQuickRightClick(e)
                    || (
                        IsRunning
                        && (ShortcutMenuRequested == null || !CadPicking.WantsCommandMenu(Session, ShortcutMenu))
                    )
                )
            )
            {
                // A right click is Enter while a command runs and SHORTCUTMENU gives its prompt no menu, as with AutoCAD's
                // 11 where it offers no options; with SHORTCUTMENU's 16 a click shorter than ShortcutMenuDuration milliseconds is Enter.
                // The window's handler takes what is typed and the field of dynamic input locked by Tab, as the key Enter does.
                if (EnterRequested != null)
                {
                    EnterRequested(this, EventArgs.Empty);
                }
                else
                {
                    Session?.Enter();
                }

                SelectionChanged?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Right && ShortcutMenuRequested != null)
            {
                // The Default or Edit menu with no command running, the Command or Grips menu while one runs, as AutoCAD's.
                ShortcutMenuRequested(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        /// <summary>
        /// Gets or sets what a right-click shows, as AutoCAD's SHORTCUTMENU (<see cref="GlobalSettings.ShortcutMenu"/>): while a
        /// command runs, the Command or Grips menu with 4, or with 8 where the prompt offers options, else Enter; with 16 a
        /// click shorter than <see cref="ShortcutMenuDuration"/> milliseconds is Enter whatever runs. With no command running the window's handler of
        /// <see cref="ShortcutMenuRequested"/> weighs 1 and 2. 11 until set, as AutoCAD 2021 starts.
        /// </summary>
        public int ShortcutMenu { get; set; } = 11;

        // When the right button was last pressed, by the event's clock in milliseconds; null before any press.
        private int? _rightPressedAt;

        /// <summary>Whether SHORTCUTMENU's 16 makes a right-click let go of before <see cref="ShortcutMenuDuration"/> milliseconds Enter.</summary>
        private bool IsQuickRightClick(MouseButtonEventArgs e) =>
            (ShortcutMenu & 16) != 0
            && (!_rightPressedAt.HasValue || unchecked(e.Timestamp - _rightPressedAt.Value) < ShortcutMenuDuration);

        /// <inheritdoc/>
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _rest?.Stop();
            _restAt = null;
            CloseGripMenu();

            if (Session?.LeaveWatched() == true)
            {
                InvalidateVisual();
            }

            if (_linkTip != null)
            {
                _linkTip = null;
                InvalidateVisual();
            }

            if (_mouse.HasValue)
            {
                _mouse = null;
                InvalidateVisual();
            }

            if (!_boxing && _lasso == null && _path == null)
            {
                ClearPreview();
            }
        }

        /// <inheritdoc/>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.Key == Key.Escape)
            {
                Cancel();
                e.Handled = true;
            }
        }

        /// <summary>Ctrl pressed, not repeating: a tap begins, which any other key or a mouse button pressed before Ctrl is let go ends.</summary>
        internal void OnControlDown() => _controlTap = true;

        /// <summary>Another key or a mouse button pressed: Ctrl held with it is a shortcut or a click, not a tap.</summary>
        internal void OnOtherInput() => _controlTap = false;

        /// <summary>
        /// Ctrl let go: a lone tap (no other key and no mouse button pressed while it was held) goes on, with GRIPMULTIFUNCTIONAL's
        /// bit 1 set and a grip edit of one hot grip waiting for its first point, to the next option of the grip
        /// (<see cref="CadCommandSession.CycleGripOption"/>), the hot grip staying hot. Ctrl held for a click (Copy) or for a
        /// shortcut (Ctrl+Z) never cycles.
        /// </summary>
        /// <returns>Whether an option was cycled to.</returns>
        internal bool OnControlUp()
        {
            bool tap = _controlTap;
            _controlTap = false;
            return tap && (CycleGrip() || CycleInsertionPoint());
        }

        // A tap of Ctrl while INSERT drags a dynamic block takes the insertion point to its next cycling grip.
        private bool CycleInsertionPoint()
        {
            if (Session?.Prompt?.Drag?.CycleInsertionPoint() != true)
            {
                return false;
            }

            InvalidateVisual();
            return true;
        }

        private bool CycleGrip()
        {
            if ((_gripMultifunctional & 1) == 0 || !_gripEditing || Session == null)
            {
                return false;
            }

            _cyclingGrip = true;

            try
            {
                return Session.CycleGripOption();
            }
            finally
            {
                _cyclingGrip = false;
            }
        }

        /// <summary>Shift pressed or released: a preview that follows it, as TRIM's, is drawn anew.</summary>
        internal void OnShiftChanged()
        {
            HoldOrtho();

            // The rubber band follows the key at once, the cursor where it is.
            if (IsRunning && _trackedAt is Point at)
            {
                Track(at);
                InvalidateVisual();
            }

            if (Session?.Prompt?.Preview != null)
            {
                InvalidateVisual();
            }
        }

        /// <summary>Gets or sets the text typed so far in the command line, which a preview of a line of text draws, as TEXT's at "Enter text".</summary>
        internal string Typed
        {
            get => _typed;
            set
            {
                _typed = value;

                if (Session?.Prompt?.Kind == CadPromptKind.String && Session.Prompt.Preview != null)
                {
                    InvalidateVisual();
                }
            }
        }

        /// <summary>
        /// Gets or sets what takes the words typed in the command line for the click that ends a line of TEXT, clearing the
        /// command line, and gives them; null reads <see cref="Typed"/>.
        /// </summary>
        internal Func<string> TakeTyped { get; set; }

        /// <summary>
        /// Gets or sets what holds the point of a prompt in place of the cursor, as the fields of dynamic input do once one
        /// holds a number: given the cursor, snapped, and whether a click takes the point now, the point held, or null to
        /// leave the cursor free. Null for none.
        /// </summary>
        internal Func<GeoPoint2, bool, GeoPoint2?> HeldAt { get; set; }

        /// <summary>Gets or sets where a mouse event happened; null for the mouse itself. A test sets it, having no mouse to move.</summary>
        internal Func<MouseEventArgs, Point> Pointer { get; set; }

        /// <summary>The modifier keys held, which a test sets in place of the keyboard's; null reads the keyboard.</summary>
        internal Func<ModifierKeys> KeysHeld { get; set; }

        private ModifierKeys Modifiers => KeysHeld != null ? KeysHeld() : Keyboard.Modifiers;

        private bool IsRunning => Session != null && Session.IsRunning;

        /// <summary>
        /// The point <c>grread</c> is given for a cursor: on the grid snap where SNAPMODE is on (AutoCAD 2021, window), with no
        /// object snap, ortho or polar, since none is looked for with no aperture and no base point.
        /// </summary>
        private GeoPoint2 GrReadPoint(GeoPoint2 cursor) =>
            Snap == null || Document == null || WorkSpace == null
                ? cursor
                : Snap.Snap(Document.GetPickIndex(WorkSpace), cursor, 0.0).Point;

        /// <summary>Whether a routine waits in <c>grread</c>, which reads the cursor and the buttons as they come (<see cref="CadPrompt.ReadsInput"/>).</summary>
        private bool ReadsInput => Session?.Prompt?.ReadsInput ?? false;

        private Point PositionOf(MouseEventArgs e) => Pointer != null ? Pointer(e) : e.GetPosition(this);

        private static SolidColorBrush Solid(int rgb) =>
            Frozen(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)));

        private static T Frozen<T>(T freezable)
            where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        private readonly EventHandler _pictureDecoded;
        private bool _unloaded;

        private void AttachDocument(CadDocument document)
        {
            if (document == null || _disposed)
            {
                return;
            }

            document.Selection.Changed -= OnSelectionChanged;
            document.Selection.Changed += OnSelectionChanged;
            document.ActiveViewportChanged -= OnActiveViewportChanged;
            document.ActiveViewportChanged += OnActiveViewportChanged;
            document.Changed -= OnDocumentEdited;
            document.Changed += OnDocumentEdited;
            document.RefEditChanged -= OnDocumentRefEditChanged;
            document.RefEditChanged += OnDocumentRefEditChanged;
            document.ShownChanged -= OnShownChanged;
            document.ShownChanged += OnShownChanged;
        }

        private void DetachDocument(CadDocument document)
        {
            if (document == null)
            {
                return;
            }

            document.Selection.Changed -= OnSelectionChanged;
            document.ActiveViewportChanged -= OnActiveViewportChanged;
            document.Changed -= OnDocumentEdited;
            document.RefEditChanged -= OnDocumentRefEditChanged;
            document.ShownChanged -= OnShownChanged;
        }

        // An overrule added or removed, or a transient, changes what is looked at with no edit of the drawing.
        private void OnShownChanged(object sender, EventArgs e)
        {
            // A tool may show something from the thread its command runs on.
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnShownChanged(sender, e)));
                return;
            }

            if (Document != null && Document.Selection.Count > 0)
            {
                _markedDirty = true;
            }

            RequestRender();
            InvalidateVisual();
        }

        private void OnDocumentEdited(object sender, CadDocumentChangedEventArgs e)
        {
            ClearRefEditLockedCache();

            if (Document != null && Document.Selection.Count > 0)
            {
                _markedDirty = true;
                InvalidateVisual();
            }
        }

        private void OnDocumentRefEditChanged(object sender, EventArgs e) => ClearRefEditLockedCache();

        private void AttachSession(CadCommandSession session)
        {
            if (session == null || _disposed)
            {
                return;
            }

            session.PromptChanged -= OnPromptChanged;
            session.PromptChanged += OnPromptChanged;
            session.UiRequested -= OnImageRequested;
            session.UiRequested += OnImageRequested;
            session.TemporaryGraphicsChanged -= OnTemporaryGraphicsChanged;
            session.TemporaryGraphicsChanged += OnTemporaryGraphicsChanged;
        }

        private void DetachSession(CadCommandSession session)
        {
            if (session == null)
            {
                return;
            }

            session.PromptChanged -= OnPromptChanged;
            session.UiRequested -= OnImageRequested;
            session.TemporaryGraphicsChanged -= OnTemporaryGraphicsChanged;
        }

        private static void OnDocumentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var canvas = (CadCanvas)d;

            // A gesture of the drawing left is not recorded in the one shown.
            canvas._gestureBefore = null;
            canvas.ClearRefEditLockedCache();
            canvas._renderer.ClearAlternateScaleCache();
            canvas.DetachDocument(e.OldValue as CadDocument);

            if (!canvas._unloaded)
            {
                canvas.AttachDocument(e.NewValue as CadDocument);
            }

            canvas.Options.Hover = null;
            canvas.Options.Preview = Array.Empty<string>();
            canvas.Options.Selected = null;
            canvas.CancelGesture();
            canvas.RequestRender();
        }

        private static void OnSessionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var canvas = (CadCanvas)d;
            canvas.DetachSession(e.OldValue as CadCommandSession);

            if (!canvas._unloaded)
            {
                canvas.AttachSession(e.NewValue as CadCommandSession);
            }

            canvas._ghost.Follow(canvas._disposed ? null : e.NewValue as CadCommandSession);
            canvas.RefreshRealtime();

            canvas.RequestRender();
        }

        /// <summary>
        /// IMAGEOUT, the image of PNGOUT, JPGOUT or BMPOUT: the scene the canvas keeps, drawn anew at its view and size with its
        /// colours, its grid where all objects are written, and none of what is drawn over it (cursor, grips, highlight, the
        /// UCS icon); with objects selected, those alone on the background.
        /// </summary>
        private void OnImageRequested(object sender, CadUiRequestEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            CadImageJob job = e.Image;
            CadView view = View;

            if (
                e.Name != "IMAGEOUT"
                || job?.FileName == null
                || view == null
                || Document == null
                || e.Document != Document
            )
            {
                return;
            }

            e.Handled = true;

            try
            {
                // Under a meter that Esc stops, as a program's cancel does: nothing is written then.
                using (
                    CadProgressMeter meter = ((CadCommandSession)sender)
                        .Progress.Start(
                            CadTexts.Format("ui.canvas.writing", Path.GetFileName(job.FileName)),
                            null,
                            true
                        )
                        .MakeCurrent()
                )
                using (
                    SKBitmap picture = CadRasterWriter.Draw(
                        Document,
                        job.Space,
                        view,
                        Options.ForSpace(job.Space).WithoutPrintableArea(),
                        job.Handles,
                        meter
                    )
                )
                {
                    if (job.Handles == null && ShowGrid && (job.Space.IsModel || job.Space.IsBlockEditor))
                    {
                        DrawGrid(picture, view, PixelScale, Document.Ucs.WorkingOf(job.Space), job.Space, null);
                    }

                    byte[] encoded = CadRasterWriter.Encode(picture, job.Format);
                    meter.ThrowIfCancelled();
                    CadSettingsFile.ReplacingBytes(job.FileName, encoded);
                }
            }
            catch (OperationCanceledException)
            {
                ((CadCommandSession)sender).Write(CadTexts.Get("cmd.common.cancel"));
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Warn("CadCanvas: the image " + job.FileName + " was not written.", exception);
                ((CadCommandSession)sender).Write(
                    CadTexts.Format("ui.canvas.the-image-was-not-written", exception.Message)
                );
            }
        }

        private static void OnSceneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var canvas = (CadCanvas)d;

            if (e.Property == SpaceProperty)
            {
                canvas.Options.Hover = null;
                canvas.Options.Preview = Array.Empty<string>();
                canvas.CancelGesture();
            }

            canvas.RequestRender();
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            // Other objects selected while these are held, by a key or a program: nothing is dragged.
            DropSelectionDrag();
            CloseGripMenu();
            _markedDirty = true;
            RequestRender();
        }

        /// <summary>The hand or the magnifier while a real-time prompt waits; a drag of it left running when the prompt ends is dropped.</summary>
        private void RefreshRealtime()
        {
            CadRealtimeMode realtime = RealtimeMode;

            if (realtime == _realtimeShown)
            {
                return;
            }

            _realtimeShown = realtime;

            if (realtime == CadRealtimeMode.None && _panFrom.HasValue && _panButton == MouseButton.Left)
            {
                EndPan();
                ReleaseMouseCapture();
            }

            Cursor = IdleCursor;
        }

        private void OnPromptChanged(object sender, EventArgs e)
        {
            CloseGripMenu();
            RefreshRealtime();

            if (IsRunning)
            {
                DropSelectionDrag();
            }

            _snapped = null;
            _ghost.Follow(Session);
            _markedDirty = true;

            // The hot grips go cold once their grip edit has ended, as AutoCAD's.
            if (_gripEditing && !_cyclingGrip && Session != null && !Session.IsGripEditing)
            {
                _gripEditing = false;
                _hot.Clear();
            }

            if (_boxOpen)
            {
                // A command started or a prompt answered drops a box waiting for its second corner.
                CancelGesture();
            }

            if (!IsPreviewEnabled(Session))
            {
                Options.Hover = null;
                Options.Preview = Array.Empty<string>();
            }

            RequestRender();
        }

        /// <summary>
        /// The grid's lines, across and up, put into the picture of the drawing only where it shows the background, so that
        /// they lie under the drawing: one pixel wide, 8 per cent lighter than the background, a major line every
        /// <see cref="GridMajor"/> from the base point 18 per cent lighter, as AutoCAD draws its major lines; turned by
        /// <see cref="SnapAngle"/> about <see cref="SnapBase"/>, or on the two axes of the isometric plane, as AutoCAD lays
        /// them. Where <see cref="GridStyle"/> asks dots for the space, only the pixels where two lines cross; where
        /// <see cref="GridDisplay"/> keeps the grid within the limits, none outside them in model space. In a layout's paper
        /// space the grid of its sheet, as AutoCAD 2021 draws it apart from model space's: the spacing, major lines, GRIDDISPLAY
        /// bits, base point, angle and isometric plane of the layout's viewport 1 (those of this canvas where it has none),
        /// within the layout's limits without GRIDDISPLAY 1, on the paper 8 and 18 per cent darker than it. Through a viewport
        /// (MSPACE), or another whose grid is on, that viewport's own grid, laid in model space as the viewport shows it and
        /// drawn inside its frame alone, within the limits of model space without GRIDDISPLAY 1, turned with a twisted view,
        /// and in dots where <see cref="GridStyle"/> asks them for 2D model space (1), which it shows; the sheet's is not
        /// drawn while one is worked through.
        /// </summary>
        /// <param name="picture">The picture drawn into.</param>
        /// <param name="view">The view of the space shown.</param>
        /// <param name="scale">The pixels of the picture to a pixel of the screen.</param>
        /// <param name="ucs">The UCS the space shown works in.</param>
        /// <param name="space">The space shown.</param>
        /// <param name="through">The viewport of the layout whose grid is drawn through it; null for the space's own.</param>
        /// <returns>Whether the grid was left out as too dense to display, its lines closer than 6 pixels without GRIDDISPLAY 2.</returns>
        private bool DrawGrid(
            SKBitmap picture,
            CadView view,
            double scale,
            CadUcs ucs,
            CadSpace space,
            DxfViewport through
        )
        {
            bool paper = !space.IsModel;
            through = paper ? through : null;
            DxfViewport own = paper ? through ?? SheetViewport(space) : null;
            CadView sheetView = view;

            // Through a viewport the grid is laid in model space, as the viewport shows it, by the UCS model space works in.
            if (through != null)
            {
                view = CadViewports.ModelView(view, through);
                ucs = Document.Ucs.WorkingOf(Document.ModelSpace);
            }

            int every = Math.Max(1, own != null ? (int)own.GridMajor : GridMajor);
            CadIsoplane? isoplane =
                own == null ? Isoplane
                : own.SnapIsometric ? (CadIsoplane)own.SnapIsoPair
                : (CadIsoplane?)null;
            int display = own != null ? SheetGridDisplay(own) : GridDisplay;
            GeoVector2 ownSpacing = own != null ? SheetGridSpacing(own) : default;
            double spacingX = own != null ? ownSpacing.X : GridSpacing;
            double spacingY = own != null ? ownSpacing.Y : GridSpacingY;
            double snapAngle = own != null ? own.SnapAngle : SnapAngle;
            GeoPoint2 snapBase = own != null ? own.SnapBasePoint : SnapBase;
            int dottedIn =
                space.IsBlockEditor ? 2
                : space.IsModel || through != null ? 1
                : 4;
            bool dots = (GridStyle & dottedIn) != 0;

            // An isometric grid has its lines through points twice the Y spacing apart, as AutoCAD keeps half of it, the
            // lines of each way that far times the cosine of 30 degrees apart.
            double across = isoplane.HasValue ? 2.0 * spacingY * Math.Sqrt(3.0) / 2.0 : spacingX;
            double up = isoplane.HasValue ? across : spacingY;
            double step = ShownStep(view.PixelsPerUnit, across, GridPixels * scale, every, display);
            double stepY = ShownStep(view.PixelsPerUnit, up, GridPixels * scale, every, display);

            if (step <= 0.0 || stepY <= 0.0)
            {
                return across > 0.0 && up > 0.0;
            }

            int width = picture.Width;
            int height = picture.Height;
            int stride = picture.RowBytes / 4;
            int rgb =
                (
                    paper ? RenderOptions.Paper
                    : Space != null && Space.IsBlockEditor ? Options.BlockEditorBackground
                    : RenderOptions.Background
                ) & 0xFFFFFF;
            int background = unchecked((int)0xFF000000) | rgb;
            int Lighter(double share) =>
                unchecked((int)0xFF000000)
                | (Lift((rgb >> 16) & 0xFF, share) << 16)
                | (Lift((rgb >> 8) & 0xFF, share) << 8)
                | Lift(rgb & 0xFF, share);

            // On the paper, white by default, the lines are darker than it, as AutoCAD draws a layout's grid.
            int Darker(double share) =>
                unchecked((int)0xFF000000)
                | (Lower((rgb >> 16) & 0xFF, share) << 16)
                | (Lower((rgb >> 8) & 0xFF, share) << 8)
                | Lower(rgb & 0xFF, share);
            int minor = paper ? Darker(0.08) : Lighter(0.08);
            int major = paper ? Darker(0.18) : Lighter(0.18);
            int count = stride * height;

            if (_gridPixels == null || _gridPixels.Length < count)
            {
                _gridPixels = new int[count];
            }

            int[] pixels = _gridPixels;
            Marshal.Copy(picture.GetPixels(), pixels, 0, count);
            DisplayBox visible = view.VisibleBox;
            Tolerance tolerance = Snap?.Tolerance ?? Tolerance.Default;
            bool turned = Math.Abs(Math.IEEERemainder(snapAngle, 2.0 * Math.PI)) > tolerance.EqualAngleRad;
            bool based = snapBase.DistanceTo(GeoPoint2.Origin) > tolerance.EqualPoint;

            // GRIDDISPLAY without 1: the grid kept within the limits, of model space (through a viewport too) or of the
            // layout, the pixels outside put back after; through a viewport, those outside its frame as well.
            int[] before = null;
            DxfDatabase database = Document?.Database;
            bool onSheet = paper && through == null;
            DxfLayout layout = onSheet ? space.Layout : null;
            bool limited =
                (display & 1) == 0
                && (
                    onSheet ? layout != null
                    : through != null ? database != null
                    : space.IsModel && database != null
                );

            if (limited || through != null)
            {
                if (_gridBefore == null || _gridBefore.Length < count)
                {
                    _gridBefore = new int[count];
                }

                before = _gridBefore;
                Array.Copy(pixels, before, count);
            }

            void Put()
            {
                if (limited && Math.Abs(Math.IEEERemainder(view.Twist, 2.0 * Math.PI)) > tolerance.EqualAngleRad)
                {
                    KeepWithinTurnedLimits(
                        pixels,
                        before,
                        width,
                        height,
                        stride,
                        view,
                        onSheet ? layout.Limits.MinPoint : database.Limmin,
                        onSheet ? layout.Limits.MaxPoint : database.Limmax
                    );
                }
                else if (limited)
                {
                    KeepWithinLimits(
                        pixels,
                        before,
                        width,
                        height,
                        stride,
                        view,
                        onSheet ? layout.Limits.MinPoint : database.Limmin,
                        onSheet ? layout.Limits.MaxPoint : database.Limmax
                    );
                }

                // A viewport clipped by an entity keeps its grid inside the entity's outline, as it keeps its picture.
                DisplayClip2 outline = through == null ? null : Document.ShownClipOutline(through);

                if (outline != null)
                {
                    KeepWithinOutline(
                        pixels,
                        before,
                        width,
                        height,
                        stride,
                        sheetView,
                        outline.FlattenAll(0.1 / sheetView.PixelsPerUnit)
                    );
                }
                else if (through != null)
                {
                    GeoPoint3 centre = through.CenterPoint;
                    KeepWithinLimits(
                        pixels,
                        before,
                        width,
                        height,
                        stride,
                        sheetView,
                        new GeoPoint2(centre.X - through.Width / 2.0, centre.Y - through.Height / 2.0),
                        new GeoPoint2(centre.X + through.Width / 2.0, centre.Y + through.Height / 2.0)
                    );
                }

                Marshal.Copy(pixels, 0, picture.GetPixels(), count);
            }

            // Through a viewport, which may be twisted, the lines are found pixel by pixel.
            if (isoplane.HasValue || turned || based || dots || through != null)
            {
                // The lines of each way, given by the angle they run at in the world, through the base point: those up the
                // grid the X spacing apart, those across it the Y spacing.
                double angle = (ucs.IsWorld ? 0.0 : ucs.Angle) + (turned ? snapAngle : 0.0);
                SnapAxes(isoplane, out double first, out double second);
                GeoPoint2 origin = ucs.ToWorld(snapBase);
                DrawLineGrid(
                    pixels,
                    width,
                    height,
                    stride,
                    view,
                    origin,
                    angle + second,
                    step,
                    angle + first,
                    stepY,
                    background,
                    minor,
                    major,
                    every,
                    dots
                );
                Put();
                return false;
            }

            if (!ucs.IsWorld)
            {
                DrawUcsGrid(pixels, width, height, stride, view, step, stepY, ucs, background, minor, major, every);
                Put();
                return false;
            }

            // Indices above 2^52 cannot represent consecutive grid lines distinctly in IEEE 754 double and would risk
            // overflowing long when casting Math.Ceiling(visible / step); cap the loop count to the canvas dimensions.
            const double maxGridIndex = 1L << 52;
            double minKx = Math.Ceiling(visible.MinX / step);
            double maxKx = Math.Floor(visible.MaxX / step);

            if (
                !double.IsNaN(minKx)
                && !double.IsNaN(maxKx)
                && Math.Abs(minKx) <= maxGridIndex
                && Math.Abs(maxKx) <= maxGridIndex
                && maxKx >= minKx
                && maxKx - minKx <= width + 2
            )
            {
                for (long k = (long)minKx; k <= (long)maxKx; k++)
                {
                    view.DrawingToPixel(k * step, 0.0, out double px, out _);
                    int ix = (int)Math.Round(px);
                    int color = k % every == 0 ? major : minor;

                    for (int iy = 0; ix >= 0 && ix < width && iy < height; iy++)
                    {
                        if (pixels[iy * stride + ix] == background)
                        {
                            pixels[iy * stride + ix] = color;
                        }
                    }
                }
            }

            double minKy = Math.Ceiling(visible.MinY / stepY);
            double maxKy = Math.Floor(visible.MaxY / stepY);

            if (
                !double.IsNaN(minKy)
                && !double.IsNaN(maxKy)
                && Math.Abs(minKy) <= maxGridIndex
                && Math.Abs(maxKy) <= maxGridIndex
                && maxKy >= minKy
                && maxKy - minKy <= height + 2
            )
            {
                for (long k = (long)minKy; k <= (long)maxKy; k++)
                {
                    view.DrawingToPixel(0.0, k * stepY, out _, out double py);
                    int iy = (int)Math.Round(py);
                    int color = k % every == 0 ? major : minor;

                    for (int ix = 0; iy >= 0 && iy < height && ix < width; ix++)
                    {
                        if (pixels[iy * stride + ix] == background)
                        {
                            pixels[iy * stride + ix] = color;
                        }
                    }
                }
            }

            Put();
            return false;
        }

        /// <summary>The viewport 1 of a layout, which shows its sheet and holds its snap and grid; null where it has none.</summary>
        private static DxfViewport SheetViewport(CadSpace space) =>
            space.Layout?.GetViewports().FirstOrDefault(v => v.Number == 1 && !v.IsErased);

        /// <summary>
        /// The viewports of a layout whose own grid is drawn in their frames besides the space's: each switched on, showing a
        /// plan, with its grid on (GRIDMODE kept in it), but the one worked through, in the order the layout holds them; none
        /// in model space and the Block Editor.
        /// </summary>
        private static IEnumerable<DxfViewport> ViewportsWithGrid(CadSpace space, DxfViewport through) =>
            space.IsModel || space.Layout == null
                ? Enumerable.Empty<DxfViewport>()
                : space
                    .Layout.GetViewports()
                    .Where(v => !ReferenceEquals(v, through) && CadViewports.CanWorkThrough(v) && v.On && v.GridOn);

        /// <summary>
        /// The GRIDDISPLAY of a viewport, a layout's viewport 1 or one worked through, as AutoCAD reads it from its flags: 1
        /// beyond the limits, 2 adaptive, 4 subdivided, 8 following the UCS.
        /// </summary>
        private static int SheetGridDisplay(DxfViewport sheet) =>
            (sheet.GridBoundToLimits ? 0 : 1)
            | (sheet.GridAdaptive ? 2 : 0)
            | (sheet.GridSubdivisionRestricted ? 0 : 4)
            | (sheet.GridFollow ? 8 : 0);

        /// <summary>The grid spacing of a viewport, as its GRIDUNIT, the snap spacing taken along an axis where it is nought.</summary>
        private static GeoVector2 SheetGridSpacing(DxfViewport sheet)
        {
            GeoVector2 grid = sheet.GridIncrement;
            GeoVector2 snap = sheet.SnapIncrement;
            return new GeoVector2(grid.X > 0.0 ? grid.X : snap.X, grid.Y > 0.0 ? grid.Y : snap.Y);
        }

        /// <summary>
        /// The spacing the grid is drawn at, by the bits of GRIDDISPLAY: with 2, adaptive, <see cref="AdaptiveStep"/>, and with
        /// 4 as well divided by the major count while the lines so added would lie at least the least distance apart; without
        /// 2, the spacing asked, or nought, no grid, where its lines would lie closer than that, as AutoCAD shows no grid too
        /// dense to display.
        /// </summary>
        private static double ShownStep(
            double pixelsPerUnit,
            double spacing,
            double leastPixels,
            int every,
            int display
        )
        {
            if ((display & 2) == 0)
            {
                return spacing > 0.0 && spacing * pixelsPerUnit >= leastPixels ? spacing : 0.0;
            }

            double step = AdaptiveStep(pixelsPerUnit, spacing, leastPixels, every);

            for (
                int i = 0;
                (display & 4) != 0 && every > 1 && step / every * pixelsPerUnit >= leastPixels && i < 60;
                i++
            )
            {
                step /= every;
            }

            return step;
        }

        /// <summary>
        /// The pixels of the grid outside the limits of model space (LIMMIN, LIMMAX) put back as they were before the grid,
        /// as AutoCAD keeps the grid within them where GRIDDISPLAY has no 1; also those outside the frame of a viewport
        /// worked through, whose grid is drawn inside it alone.
        /// </summary>
        private static void KeepWithinLimits(
            int[] pixels,
            int[] before,
            int width,
            int height,
            int stride,
            CadView view,
            GeoPoint2 least,
            GeoPoint2 most
        )
        {
            view.DrawingToPixel(least.X, least.Y, out double ax, out double ay);
            view.DrawingToPixel(most.X, most.Y, out double bx, out double by);
            double left = Math.Min(ax, bx) - 0.5;
            double right = Math.Max(ax, bx) + 0.5;
            double top = Math.Min(ay, by) - 0.5;
            double bottom = Math.Max(ay, by) + 0.5;

            for (int iy = 0; iy < height; iy++)
            {
                bool rowIn = iy >= top && iy <= bottom;

                for (int ix = 0; ix < width; ix++)
                {
                    if (!rowIn || ix < left || ix > right)
                    {
                        int at = iy * stride + ix;
                        pixels[at] = before[at];
                    }
                }
            }
        }

        /// <summary>
        /// The pixels of the grid outside the outline of a clipped viewport put back as they were before the grid, each pixel kept
        /// that lies inside the rings (paper units, filled even-odd so that a hole of a region is left out) or within half a pixel
        /// of their edges, as <see cref="KeepWithinLimits"/> keeps those of a rectangle.
        /// </summary>
        private static void KeepWithinOutline(
            int[] pixels,
            int[] before,
            int width,
            int height,
            int stride,
            CadView view,
            IReadOnlyList<double[]> rings
        )
        {
            using (var mask = new SKBitmap(new SKImageInfo(width, height, SKColorType.Alpha8, SKAlphaType.Premul)))
            using (var canvas = new SKCanvas(mask))
            using (var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd })
            using (var paint = new SKPaint { IsAntialias = false, Color = SKColors.White })
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(0.5f, 0.5f);

                foreach (double[] ring in rings)
                {
                    for (int i = 0; i < ring.Length / 2; i++)
                    {
                        view.DrawingToPixel(ring[2 * i], ring[2 * i + 1], out double px, out double py);

                        if (i == 0)
                        {
                            builder.MoveTo((float)px, (float)py);
                        }
                        else
                        {
                            builder.LineTo((float)px, (float)py);
                        }
                    }

                    builder.Close();
                }

                SKPath path = builder.Detach();
                canvas.DrawPath(path, paint);
                paint.IsStroke = true;
                paint.StrokeWidth = 1f;
                canvas.DrawPath(path, paint);
                path.Dispose();
                var alpha = new byte[mask.RowBytes * height];
                Marshal.Copy(mask.GetPixels(), alpha, 0, alpha.Length);

                for (int iy = 0; iy < height; iy++)
                {
                    for (int ix = 0; ix < width; ix++)
                    {
                        if (alpha[iy * mask.RowBytes + ix] == 0)
                        {
                            int at = iy * stride + ix;
                            pixels[at] = before[at];
                        }
                    }
                }
            }
        }

        /// <summary>
        /// The pixels of the grid outside the limits of model space put back as they were before the grid, where the view is
        /// twisted, as a viewport turned by DVIEW TWist shows them: the limits a turned rectangle on the screen, each pixel kept
        /// that lies inside it or within half a pixel of its edges, as <see cref="KeepWithinLimits"/> keeps those of a level
        /// view.
        /// </summary>
        private static void KeepWithinTurnedLimits(
            int[] pixels,
            int[] before,
            int width,
            int height,
            int stride,
            CadView view,
            GeoPoint2 least,
            GeoPoint2 most
        )
        {
            var xs = new double[4];
            var ys = new double[4];
            view.DrawingToPixel(least.X, least.Y, out xs[0], out ys[0]);
            view.DrawingToPixel(most.X, least.Y, out xs[1], out ys[1]);
            view.DrawingToPixel(most.X, most.Y, out xs[2], out ys[2]);
            view.DrawingToPixel(least.X, most.Y, out xs[3], out ys[3]);

            // Each edge as a line ax + by + c = 0 whose a and b are of unit length and whose value is above nought inside.
            double turn = (xs[1] - xs[0]) * (ys[2] - ys[1]) - (ys[1] - ys[0]) * (xs[2] - xs[1]);
            double sign = turn >= 0.0 ? 1.0 : -1.0;
            var a = new double[4];
            var b = new double[4];
            var c = new double[4];

            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                double dx = xs[j] - xs[i];
                double dy = ys[j] - ys[i];
                double length = Math.Sqrt(dx * dx + dy * dy);

                if (!(length > 0.0))
                {
                    // Limits of no size: the grid kept nowhere.
                    Array.Copy(before, pixels, stride * height);
                    return;
                }

                a[i] = -dy / length * sign;
                b[i] = dx / length * sign;
                c[i] = -(a[i] * xs[i] + b[i] * ys[i]);
            }

            for (int iy = 0; iy < height; iy++)
            {
                for (int ix = 0; ix < width; ix++)
                {
                    bool inside = true;

                    for (int i = 0; i < 4 && inside; i++)
                    {
                        inside = a[i] * ix + b[i] * iy + c[i] >= -0.5;
                    }

                    if (!inside)
                    {
                        int at = iy * stride + ix;
                        pixels[at] = before[at];
                    }
                }
            }
        }

        /// <summary>
        /// The grid of a UCS other than the world's, as AutoCAD draws it: its lines along the axes of the UCS and through its
        /// origin, each pixel of the background within half a pixel of one taken, a major line every so many (GRIDMAJOR) from
        /// the origin the stronger.
        /// </summary>
        private static void DrawUcsGrid(
            int[] pixels,
            int width,
            int height,
            int stride,
            CadView view,
            double step,
            double stepY,
            CadUcs ucs,
            int background,
            int minor,
            int major,
            int every
        )
        {
            // The UCS coordinates of a pixel, in steps of the grid, are linear in its column and row: those of the corner and
            // the steps across and down.
            view.ScreenToDrawing(0.0, 0.0, out double x0, out double y0);
            view.ScreenToDrawing(1.0, 0.0, out double x1, out double y1);
            view.ScreenToDrawing(0.0, 1.0, out double x2, out double y2);
            GeoPoint2 corner = ucs.ToUcs(new GeoPoint2(x0, y0));
            GeoVector2 right = ucs.ToUcs(new GeoVector2(x1 - x0, y1 - y0));
            GeoVector2 below = ucs.ToUcs(new GeoVector2(x2 - x0, y2 - y0));
            var across = new GeoVector2(right.X / step, right.Y / stepY);
            var down = new GeoVector2(below.X / step, below.Y / stepY);
            double halfU = 0.5 / (view.PixelsPerUnit * step);
            double halfV = 0.5 / (view.PixelsPerUnit * stepY);

            for (int iy = 0; iy < height; iy++)
            {
                double u = corner.X / step + iy * down.X;
                double v = corner.Y / stepY + iy * down.Y;

                for (int ix = 0; ix < width; ix++, u += across.X, v += across.Y)
                {
                    int at = iy * stride + ix;

                    if (pixels[at] != background)
                    {
                        continue;
                    }

                    double ku = Math.Round(u);
                    double kv = Math.Round(v);
                    bool onU = Math.Abs(u - ku) <= halfU;
                    bool onV = Math.Abs(v - kv) <= halfV;

                    if (onU || onV)
                    {
                        bool strong =
                            (onU && Math.Abs(Math.IEEERemainder(ku, every)) < 0.5)
                            || (onV && Math.Abs(Math.IEEERemainder(kv, every)) < 0.5);
                        pixels[at] = strong ? major : minor;
                    }
                }
            }
        }

        /// <summary>
        /// A grid of two ways of lines through a point of the world, each given by the angle it runs at and how far apart its
        /// lines lie, as AutoCAD draws the grid turned by SNAPANG from SNAPBASE, and the isometric grid on the two axes of its
        /// plane: each pixel of the background within half a pixel of a line taken, a major line every so many (GRIDMAJOR)
        /// from the point the stronger; for a dotted grid (GRIDSTYLE) only those within half a pixel of a line of each way,
        /// all as strong as a major line.
        /// </summary>
        private static void DrawLineGrid(
            int[] pixels,
            int width,
            int height,
            int stride,
            CadView view,
            GeoPoint2 origin,
            double angleU,
            double stepU,
            double angleV,
            double stepV,
            int background,
            int minor,
            int major,
            int every,
            bool dots
        )
        {
            // How many steps a point lies off the line of each way through the origin is linear in the pixel's column and row.
            view.ScreenToDrawing(0.0, 0.0, out double x0, out double y0);
            view.ScreenToDrawing(1.0, 0.0, out double x1, out double y1);
            view.ScreenToDrawing(0.0, 1.0, out double x2, out double y2);
            double nux = -Math.Sin(angleU) / stepU;
            double nuy = Math.Cos(angleU) / stepU;
            double nvx = -Math.Sin(angleV) / stepV;
            double nvy = Math.Cos(angleV) / stepV;
            double u0 = (x0 - origin.X) * nux + (y0 - origin.Y) * nuy;
            double v0 = (x0 - origin.X) * nvx + (y0 - origin.Y) * nvy;
            double uAcross = (x1 - x0) * nux + (y1 - y0) * nuy;
            double vAcross = (x1 - x0) * nvx + (y1 - y0) * nvy;
            double uDown = (x2 - x0) * nux + (y2 - y0) * nuy;
            double vDown = (x2 - x0) * nvx + (y2 - y0) * nvy;
            double halfU = 0.5 / (view.PixelsPerUnit * stepU);
            double halfV = 0.5 / (view.PixelsPerUnit * stepV);

            for (int iy = 0; iy < height; iy++)
            {
                double u = u0 + iy * uDown;
                double v = v0 + iy * vDown;

                for (int ix = 0; ix < width; ix++, u += uAcross, v += vAcross)
                {
                    int at = iy * stride + ix;

                    if (pixels[at] != background)
                    {
                        continue;
                    }

                    double ku = Math.Round(u);
                    double kv = Math.Round(v);
                    bool onU = Math.Abs(u - ku) <= halfU;
                    bool onV = Math.Abs(v - kv) <= halfV;

                    if (dots)
                    {
                        if (onU && onV)
                        {
                            pixels[at] = major;
                        }
                    }
                    else if (onU || onV)
                    {
                        bool strong =
                            (onU && Math.Abs(Math.IEEERemainder(ku, every)) < 0.5)
                            || (onV && Math.Abs(Math.IEEERemainder(kv, every)) < 0.5);
                        pixels[at] = strong ? major : minor;
                    }
                }
            }
        }

        /// <summary>
        /// The two axes of the snap, in radians from its X axis: across and up for the rectangular snap; for an isometric one
        /// those of its plane, 90 and 150 degrees on the left, 30 and 150 on the top, 30 and 90 on the right.
        /// </summary>
        private static void SnapAxes(CadIsoplane? isoplane, out double first, out double second)
        {
            switch (isoplane)
            {
                case CadIsoplane.Left:
                    first = Math.PI / 2.0;
                    second = 5.0 * Math.PI / 6.0;
                    break;
                case CadIsoplane.Top:
                    first = Math.PI / 6.0;
                    second = 5.0 * Math.PI / 6.0;
                    break;
                case CadIsoplane.Right:
                    first = Math.PI / 6.0;
                    second = Math.PI / 2.0;
                    break;
                default:
                    first = 0.0;
                    second = Math.PI / 2.0;
                    break;
            }
        }

        /// <summary>A channel of a colour taken a share of the way to white.</summary>
        private static int Lift(int channel, double share) => channel + (int)((255 - channel) * share);

        private static int Lower(int channel, double share) => channel - (int)(channel * share);

        /// <summary>Gets whether a box may start here: with no command running, or while "Select objects:" waits.</summary>
        private bool TakesBox => !IsRunning || Session.Prompt?.Kind == CadPromptKind.Selection;

        /// <summary>
        /// A double click with no command running on an INSERT with attributes: the Enhanced Attribute Editor, as AutoCAD opens
        /// it, by EATTEDIT started once the click is done with and given the INSERT; false where no such INSERT is there.
        /// </summary>
        private bool EditAttributesAt(Point p)
        {
            CadDocument document = Document;
            CadView view = WorkView;
            CadCommandSession session = Session;

            if (document == null || WorkSpace == null || view == null || session == null || session.IsRunning)
            {
                return false;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            IReadOnlyList<string> picked = document
                .GetPickIndex(WorkSpace)
                .Pick(x, y, PickboxPixels * scale / view.PixelsPerUnit);

            if (
                picked.Count == 0
                || !(document.FindEntity(picked[0]) is DxfBlockReference insert)
                || insert.AttributeCollection.Count == 0
            )
            {
                return false;
            }

            CancelGesture();
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    session.Start("EATTEDIT");
                    session.FeedSelection(new[] { insert.Handle });
                })
            );
            return true;
        }

        /// <summary>Whether an entity lies within the pickbox of a point of the canvas.</summary>
        /// <summary>The object under the pointer of a mouse event within the pick box, or null.</summary>
        internal string ObjectUnder(MouseEventArgs e) => ObjectAt(PositionOf(e));

        /// <summary>The object nearest a point of the canvas within the pick box, or null.</summary>
        private string ObjectAt(Point p)
        {
            CadDocument document = Document;
            CadView view = WorkView;

            if (document == null || WorkSpace == null || view == null)
            {
                return null;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            IReadOnlyList<string> found = document
                .GetPickIndex(WorkSpace)
                .Pick(x, y, PickboxPixels * scale / view.PixelsPerUnit);
            return found.Count > 0 ? found[0] : null;
        }

        // The block properties table's symbol under a point of the Block Editor, which a double click edits as it does an object.
        private string BlockTableAt(Point p)
        {
            CadDocument document = Document;
            CadView view = WorkView;

            if (
                document?.BlockEditor == null
                || view == null
                || !ReferenceEquals(document.BlockEditor.Space, WorkSpace)
            )
            {
                return null;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            return CadBlockAuthoring
                .ElementAt(document.BlockEditor, new GeoPoint2(x, y), PickboxPixels * scale / view.PixelsPerUnit, e =>
                    e.IsBlockTable
                )
                ?.Handle;
        }

        /// <summary>Starts a drag of the objects selected where the press was on one of them; false, nothing done, where it was not or no place takes them.</summary>
        private bool TryDragObjects()
        {
            CadDocument document = Document;

            if (document == null || IsRunning || ObjectsDragged == null || ObjectDragWanted?.Invoke() != true)
            {
                return false;
            }

            if (!SelectedAt(_boxFrom.Value))
            {
                return false;
            }

            var handles = new List<string>(document.Selection.Handles);
            handles.Sort(StringComparer.OrdinalIgnoreCase);
            CancelGesture();
            ReleaseMouseCapture();
            ObjectsDragged(this, new CadObjectsEventArgs(handles));
            return true;
        }

        // Whether the object at a point is one selected, with no command running.
        private bool SelectedAt(Point p) =>
            !IsRunning && ObjectAt(p) is string handle && Document.Selection.Handles.Contains(handle);

        private bool IsObjectAt(Point p)
        {
            CadDocument document = Document;
            CadView view = WorkView;

            if (document == null || WorkSpace == null || view == null)
            {
                return false;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            double aperture = PickboxPixels * scale / view.PixelsPerUnit;

            return document.GetPickIndex(WorkSpace).Pick(x, y, aperture).Count > 0
                || (
                    ReferenceEquals(document.BlockEditor?.Space, WorkSpace)
                    && CadBlockAuthoring.ElementAt(document.BlockEditor, new GeoPoint2(x, y), aperture) != null
                );
        }

        /// <summary>
        /// The ghost copy of the objects a transforming command took, in their own colours, under the transformation the cursor
        /// gives; or the block INSERT drags, placed as the cursor would place it.
        /// </summary>
        private void DrawGhost(DrawingContext dc, CadView view, double scale, GeoPoint2 target)
        {
            CadBlockDrag drag = Session?.Prompt?.Drag;

            // A prompt with a preview of its own draws that in place of the ghost its message would give.
            if (drag == null && Session?.Prompt?.Preview != null)
            {
                return;
            }

            Affine2? moved = drag != null ? drag.Transform(target) : CadGhost.Transform(Session, target);

            if (!moved.HasValue || Document == null || WorkSpace == null)
            {
                return;
            }

            Affine2 m = moved.Value;
            double tolerance = 0.5 * scale / view.PixelsPerUnit;
            IReadOnlyList<double[]> paths;
            IReadOnlyList<double[]> rays;

            // An XLINE or a RAY is cut, once transformed, to the view grown by a few pixels, so that its ends lie off the canvas.
            DisplayBox grown = view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit);

            if (drag != null)
            {
                // Outlined in the block's own units, as SCALE's ghost is outlined before it is scaled.
                paths = _ghost.Paths(drag, tolerance, m.Scale);
                rays = _ghost.DragRays(m, grown);
            }
            else
            {
                paths = _ghost.Paths(Document, WorkSpace, tolerance);
                rays = _ghost.Rays(m, grown);
            }

            if (paths.Count == 0 && rays.Count == 0)
            {
                return;
            }

            DrawCopies(dc, view, scale, paths, new[] { m }, (n, colours) =>
                drag != null ? _ghost.DragRays(n, grown, colours) : _ghost.Rays(n, grown, colours)
            );

            // The model a viewport shows goes with it, as the edit will leave it.
            if (drag == null)
            {
                foreach (DisplayViewport2 viewport in _ghost.Viewports(m))
                {
                    DrawViewportContent(dc, view, scale, viewport, tolerance);
                }
            }
        }

        /// <summary>
        /// The copies of objects a command drags, as AutoCAD 2021 drags them: each outline in its object's colour as the drawing
        /// shows it, one pixel wide, the letters of a text filled as the canvas fills them, under each transformation given,
        /// with the XLINEs and RAYs the transformation places; a red line moved by MOVE is drawn red at the cursor. The outlines
        /// are grouped spatially once per colour (about 256 outlines per group; fewer for small drags; a letter's rings stay
        /// together, packed along <see cref="CadRTree.PackOrder"/> tiles) with a precomputed box per group, and each move of the
        /// cursor draws only the groups whose transformed box meets the visible view, building each group's geometry once the
        /// first time it enters the view: nothing in view is dropped, figures off screen are not drawn, and antialiased edges
        /// where same-colour lines in different groups overlap may appear slightly stronger in this transient preview.
        /// </summary>
        private void DrawCopies(
            DrawingContext dc,
            CadView view,
            double scale,
            IReadOnlyList<double[]> paths,
            IReadOnlyList<Affine2> moves,
            Func<Affine2, List<int>, IReadOnlyList<double[]>> rays
        )
        {
            int background = Options.ForSpace(WorkSpace).BackgroundOf(WorkSpace);
            Affine2 screen = ScreenOf(view, scale);
            DisplayBox visible = view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit);
            int stamp = _ghost.StampOf(paths);
            _copiesDrawn = true;

            foreach (Affine2 m in moves)
            {
                if (!(m.Scale > 1E-9))
                {
                    // A move that flattens the objects (a scale of nought) leaves nothing to draw.
                    continue;
                }

                CopiesKept kept = _copiesKept;

                // The groups and their boxes are built once under the first move, so that geometry lies where the copy does
                // (a block placed at 10 million millimetres from the origin is not drawn in WPF's single-precision
                // transformation from the block's own units), and kept while the objects, the zoom and the background stay
                // and each move carries it, turned, scaled and panned, by a factor of 4 at most and a million pixels at most.
                if (
                    kept == null
                    || !ReferenceEquals(kept.Paths, paths)
                    || kept.Stamp != stamp
                    || kept.Background != background
                    || !Alike(kept.Screen.A, screen.A)
                    || !Alike(kept.Screen.B, screen.B)
                    || !Alike(kept.Screen.C, screen.C)
                    || !Alike(kept.Screen.D, screen.D)
                )
                {
                    kept = BuildCopies(
                        view,
                        scale,
                        paths,
                        _ghost.ColoursOf(paths),
                        _ghost.FilledOf(paths),
                        m,
                        background,
                        stamp,
                        screen,
                        _ghost.StylesOf(paths)
                    );
                    _copiesKept = kept;
                }

                if (!TransformBox(kept.Bounds, m).Intersects(visible))
                {
                    continue;
                }

                // The geometry kept is drawn under the move from where it was made, carried from the screen it was made at to
                // the screen now (so that a pan carries it too, however far from the origin the view is); the pen takes back
                // the scale it is drawn under, so that a line stays a pixel wide.
                Affine2 carried = Inverse(kept.Screen).Then(Inverse(kept.Base)).Then(m).Then(screen);

                if (!Carries(carried))
                {
                    kept = BuildCopies(
                        view,
                        scale,
                        paths,
                        _ghost.ColoursOf(paths),
                        _ghost.FilledOf(paths),
                        m,
                        background,
                        stamp,
                        screen,
                        _ghost.StylesOf(paths)
                    );
                    _copiesKept = kept;
                    carried = Affine2.Identity;
                }

                DrawFigures(dc, kept, m, visible, carried);
            }

            foreach (Affine2 m in moves)
            {
                var rayColours = new List<int>();
                IReadOnlyList<double[]> parts = rays(m, rayColours);

                if (parts.Count > 0)
                {
                    CopiesKept rayCopies = BuildCopies(
                        view,
                        scale,
                        parts,
                        rayColours,
                        Array.Empty<bool>(),
                        Affine2.Identity,
                        background,
                        0,
                        screen
                    );
                    DrawFigures(dc, rayCopies, Affine2.Identity, visible, Affine2.Identity);
                }
            }
        }

        /// <summary>Whether geometry made at one place on the screen can be drawn at another under a transformation: it scales by a factor of 4 or less either way and moves a million pixels at most.</summary>
        private static bool Carries(Affine2 carried) =>
            carried.Scale >= 0.25 && carried.Scale <= 4.0 && Math.Abs(carried.E) <= 1E6 && Math.Abs(carried.F) <= 1E6;

        private bool _copiesDrawn;

        /// <summary>Gets how many ghost figure groups the last render drew, which a test reads.</summary>
        internal int LastGhostFiguresDrawn { get; private set; }

        /// <summary>
        /// The most dashes the ghost of one frame is drawn with, as the dashes are counted for a figure group (the length of each
        /// outline's box over the length of the pattern, times its dashes, times the scale of the move, as a dash is a fixed length
        /// on the screen): 40 000, a drag of about 2 000 DASHED lines 300 long at a pattern of 20 pixels. The groups are taken in
        /// drawing order; the first that would take the frame past it and every one after it are drawn solid.
        /// </summary>
        internal const double DashesPerFrame = 40000.0;

        // The dashes the figure groups of the frame being drawn have spent so far of DashesPerFrame.
        private double _dashesSpent;

        // Whether a group has been refused its dashes in the frame being drawn, which leaves the rest of its groups solid.
        private bool _dashesFull;

        /// <summary>Gets how many figure groups of the ghost of the last render were drawn dashed, which a test reads.</summary>
        internal int LastGhostFiguresDashed { get; private set; }

        /// <summary>Gets how many dashes the ghost of the last render was drawn with, as they are counted against <see cref="DashesPerFrame"/>, which a test reads.</summary>
        internal double LastGhostDashesDrawn => _dashesSpent;

        /// <summary>Gets how many ghost outlines the last render drew, which a test reads.</summary>
        internal int LastGhostPathsDrawn { get; private set; }

        /// <summary>The geometry of the copies a drag draws, as it was made, and what it was made from and for.</summary>
        private sealed class CopiesKept
        {
            /// <summary>The list of outlines it was made from.</summary>
            public IReadOnlyList<double[]> Paths { get; set; }

            /// <summary>The ghost's stamp of that list when it was made.</summary>
            public int Stamp { get; set; }

            /// <summary>The background the colours were shown against.</summary>
            public int Background { get; set; }

            /// <summary>A snapshot of the view the geometry is built in.</summary>
            public CadView View { get; set; }

            /// <summary>The pixel scale of the view the geometry is built in.</summary>
            public double Scale { get; set; }

            /// <summary>The transformation of the drawing to the canvas it was made for.</summary>
            public Affine2 Screen { get; set; }

            /// <summary>The move the geometry was made under.</summary>
            public Affine2 Base { get; set; }

            /// <summary>The union of all figure boxes in original drawing units.</summary>
            public DisplayBox Bounds { get; set; }

            /// <summary>Path indices partitioned per figure group, each group's slice sorted in original order.</summary>
            public int[] Order { get; set; }

            /// <summary>The spatial figure groups, ordered by first-appearance colour with filled rings before lines.</summary>
            public List<CopyFigure> Figures { get; set; }

            /// <summary>The looks (dashes and line weight) the figures refer to, the first of them numbered 1.</summary>
            public IReadOnlyList<PenLook> Looks { get; set; }
        }

        /// <summary>One spatially grouped set of lines or filled letter rings of a single colour of the copies a drag draws.</summary>
        private sealed class CopyFigure
        {
            /// <summary>The colour, as 0xRRGGBB.</summary>
            public int Rgb { get; set; }

            /// <summary>The look of the pen the lines are stroked with (<see cref="CopiesKept.Looks"/>), nought for one solid pixel.</summary>
            public int Look { get; set; }

            /// <summary>About how many dashes the lines are drawn with (nought for a solid pen), which a frame keeps within <see cref="DashesPerFrame"/>.</summary>
            public double Dashes { get; set; }

            /// <summary>Whether this group holds filled letter rings (non-zero rule) rather than stroked lines.</summary>
            public bool IsRing { get; set; }

            /// <summary>Start index into <see cref="CopiesKept.Order"/>.</summary>
            public int Start { get; set; }

            /// <summary>Number of outlines in this group.</summary>
            public int Count { get; set; }

            /// <summary>The tight box of this group's outlines in original drawing units.</summary>
            public DisplayBox Box { get; set; }

            /// <summary>The frozen WPF geometry, built once the first time this group meets the visible view.</summary>
            public StreamGeometry Geometry { get; set; }
        }

        private sealed class RingCluster
        {
            public DisplayBox Box;
            public List<int> Members;
        }

        private CopiesKept _copiesKept;

        /// <summary>Gets whether the canvas holds the geometry or the outlines of a drag it drew, which a test reads.</summary>
        internal bool HoldsDragGeometry => _copiesKept != null || _ghost.HoldsOutlines;

        private static DisplayBox[] BoxesOf(List<CopyFigure> figures)
        {
            var result = new DisplayBox[figures.Count];

            for (int i = 0; i < figures.Count; i++)
            {
                result[i] = figures[i].Box;
            }

            return result;
        }

        /// <summary>Gets the precomputed boxes of the current drag ghost's figure groups, which a test reads.</summary>
        internal DisplayBox[] LastGhostGroupBoxes =>
            _copiesKept == null ? Array.Empty<DisplayBox>() : BoxesOf(_copiesKept.Figures);

        /// <summary>Builds the ghost figure groups for a list of outlines and returns how many groups were made, which a test reads.</summary>
        internal static int BuildGhostGroupCount(
            CadView view,
            IReadOnlyList<double[]> paths,
            IReadOnlyList<int> colours,
            IReadOnlyList<bool> rings
        ) =>
            BuildCopies(
                view,
                1.0,
                paths,
                colours,
                rings,
                Affine2.Identity,
                0x000000,
                1,
                Affine2.Identity
            ).Figures.Count;

        /// <summary>Builds the ghost figure groups for a list of outlines and returns each group's box and packed outline order, which a test reads.</summary>
        internal static DisplayBox[] BuildGhostGroupBoxes(
            CadView view,
            IReadOnlyList<double[]> paths,
            IReadOnlyList<int> colours,
            IReadOnlyList<bool> rings,
            out int[] packedOrder
        )
        {
            CopiesKept kept = BuildCopies(
                view,
                1.0,
                paths,
                colours,
                rings,
                Affine2.Identity,
                0x000000,
                1,
                Affine2.Identity
            );
            packedOrder = kept.Order;
            return BoxesOf(kept.Figures);
        }

        /// <summary>
        /// Groups the outlines spatially by colour (in first-appearance colour order, filled rings before lines) with a
        /// precomputed <see cref="DisplayBox"/> per group in original drawing units; each group's <see cref="StreamGeometry"/>
        /// is built lazily the first time its transformed box meets the visible view. Lines with a linetype or a line weight
        /// (<paramref name="styles"/>, one for each outline, null for a solid pixel) are grouped apart from those without, by
        /// colour and look, so that each group is drawn with one pen.
        /// </summary>
        private static CopiesKept BuildCopies(
            CadView view,
            double scale,
            IReadOnlyList<double[]> paths,
            IReadOnlyList<int> colours,
            IReadOnlyList<bool> rings,
            Affine2 baseMove,
            int background,
            int stamp,
            Affine2 screen,
            IReadOnlyList<DisplayStyle> styles = null
        )
        {
            var baseView = new CadView(view.Width, view.Height);
            baseView.Set(view.CenterX, view.CenterY, view.PixelsPerUnit, view.Twist);

            var colourOrder = new List<FigureKey>();
            var ringLists = new Dictionary<FigureKey, List<int>>();
            var lineLists = new Dictionary<FigureKey, List<int>>();
            var looks = new PenLook.Table();
            var boxes = new DisplayBox[paths.Count];
            DisplayBox total = DisplayBox.Empty;
            int nonEmpty = 0;

            for (int k = 0; k < paths.Count; k++)
            {
                DisplayBox box = PathBox(paths[k]);
                boxes[k] = box;

                if (
                    box.IsEmpty
                    || double.IsNaN(box.MinX)
                    || double.IsNaN(box.MinY)
                    || double.IsNaN(box.MaxX)
                    || double.IsNaN(box.MaxY)
                )
                {
                    continue;
                }

                nonEmpty++;
                total = total.Union(box);
                bool ring = k < rings.Count && rings[k];
                var shown = new FigureKey(
                    PreviewColor(k < colours.Count ? colours[k] : 0xFFFFFF, background),
                    !ring && styles != null && k < styles.Count ? looks.IdOf(styles[k]) : 0
                );

                if (!lineLists.TryGetValue(shown, out List<int> lines))
                {
                    colourOrder.Add(shown);
                    lines = new List<int>();
                    lineLists[shown] = lines;
                    ringLists[shown] = new List<int>();
                }

                if (ring)
                {
                    ringLists[shown].Add(k);
                }
                else
                {
                    lines.Add(k);
                }
            }

            var order = nonEmpty > 0 ? new int[nonEmpty] : Array.Empty<int>();
            var figures = new List<CopyFigure>();
            int cursor = 0;
            int leafSize = Math.Max(32, Math.Min(256, nonEmpty / 256));

            foreach (FigureKey key in colourOrder)
            {
                List<int> colourRings = ringLists[key];

                if (colourRings.Count > 0)
                {
                    AddRingFigures(colourRings, boxes, key.Rgb, leafSize, order, ref cursor, figures);
                }

                List<int> colourLines = lineLists[key];

                if (colourLines.Count > 0)
                {
                    AddLineFigures(
                        colourLines,
                        boxes,
                        key,
                        DashesPerUnit(key.Look == 0 ? null : looks.Looks[key.Look - 1], view.PixelsPerUnit),
                        leafSize,
                        order,
                        ref cursor,
                        figures
                    );
                }
            }

            return new CopiesKept
            {
                Paths = paths,
                Stamp = stamp,
                Background = background,
                View = baseView,
                Scale = scale,
                Screen = screen,
                Base = baseMove,
                Bounds = total,
                Order = order,
                Figures = figures,
                Looks = looks.Looks,
            };
        }

        /// <summary>The colour and the look (<see cref="PenLook.Table"/>; 0 for a solid pixel) a group of outlines is drawn with.</summary>
        private readonly struct FigureKey : IEquatable<FigureKey>
        {
            public FigureKey(int rgb, int look)
            {
                Rgb = rgb;
                Look = look;
            }

            public int Rgb { get; }

            public int Look { get; }

            public bool Equals(FigureKey other) => Rgb == other.Rgb && Look == other.Look;

            public override bool Equals(object obj) => obj is FigureKey other && Equals(other);

            public override int GetHashCode() => Rgb * 397 ^ Look;
        }

        /// <summary>
        /// Groups line outlines of one colour spatially using <see cref="CadRTree.PackOrder"/> into figures of at most
        /// <paramref name="leafSize"/> outlines, keeping original path order inside each group.
        /// </summary>
        private static void AddLineFigures(
            List<int> lineIndices,
            DisplayBox[] boxes,
            FigureKey key,
            double dashesPerUnit,
            int leafSize,
            int[] order,
            ref int cursor,
            List<CopyFigure> figures
        )
        {
            int count = lineIndices.Count;
            int[] packed = null;

            if (count > leafSize)
            {
                double[] coords = BoxCoords(count, i => boxes[lineIndices[i]]);
                packed = CadRTree.PackOrder(coords, count, leafSize);
            }

            for (int from = 0; from < count; from += leafSize)
            {
                int groupCount = Math.Min(leafSize, count - from);
                int groupStart = cursor;
                DisplayBox groupBox = DisplayBox.Empty;
                double dashes = 0.0;

                for (int i = 0; i < groupCount; i++)
                {
                    int idx = lineIndices[packed != null ? packed[from + i] : from + i];
                    order[cursor++] = idx;
                    groupBox = groupBox.Union(boxes[idx]);
                    dashes += (boxes[idx].Width + boxes[idx].Height) * dashesPerUnit;
                }

                Array.Sort(order, groupStart, groupCount);
                figures.Add(
                    new CopyFigure
                    {
                        Rgb = key.Rgb,
                        Look = key.Look,
                        Dashes = dashes,
                        IsRing = false,
                        Start = groupStart,
                        Count = groupCount,
                        Box = groupBox,
                    }
                );
            }
        }

        /// <summary>
        /// Groups filled letter rings of one colour into spatial figures while keeping overlapping rings (such as a glyph's
        /// outer contour and its holes, or overlapping texts under the non-zero rule) together in the same geometry, using
        /// <see cref="CadRTree"/> overlap queries, union-find keyed by smallest ring index, and <see cref="CadRTree.PackOrder"/>
        /// tile boundaries so no ring group spans two vertical strips.
        /// </summary>
        private static void AddRingFigures(
            List<int> ringIndices,
            DisplayBox[] boxes,
            int rgb,
            int leafSize,
            int[] order,
            ref int cursor,
            List<CopyFigure> figures
        )
        {
            int count = ringIndices.Count;
            double[] coords = BoxCoords(count, i => boxes[ringIndices[i]]);

            var tree = new CadRTree(coords, count);
            var parent = new int[count];

            for (int i = 0; i < count; i++)
            {
                parent[i] = i;
            }

            var hits = new List<int>();

            for (int i = 0; i < count; i++)
            {
                hits.Clear();
                tree.Search(coords[4 * i], coords[4 * i + 1], coords[4 * i + 2], coords[4 * i + 3], hits);

                for (int h = 0; h < hits.Count; h++)
                {
                    int other = hits[h];

                    if (other != i)
                    {
                        UnionSmallest(parent, i, other);
                    }
                }
            }

            // Walking i in ascending order with smallest-index roots orders every cluster deterministically by its first ring.
            var byRoot = new Dictionary<int, RingCluster>();
            var clusters = new List<RingCluster>();

            for (int i = 0; i < count; i++)
            {
                int root = FindRoot(parent, i);
                int pathIndex = ringIndices[i];
                DisplayBox box = boxes[pathIndex];

                if (!byRoot.TryGetValue(root, out RingCluster cluster))
                {
                    cluster = new RingCluster
                    {
                        Box = box,
                        Members = new List<int> { pathIndex },
                    };
                    byRoot[root] = cluster;
                    clusters.Add(cluster);
                }
                else
                {
                    cluster.Box = cluster.Box.Union(box);
                    cluster.Members.Add(pathIndex);
                }
            }

            int[] packed = null;
            int clustersPerGroup = 0;

            if (count > leafSize && clusters.Count > 1)
            {
                double[] clusterCoords = BoxCoords(clusters.Count, i => clusters[i].Box);
                clustersPerGroup = Math.Max(1, (int)((long)leafSize * clusters.Count / count));
                packed = CadRTree.PackOrder(clusterCoords, clusters.Count, clustersPerGroup);
            }

            int clusterIndex = 0;

            while (clusterIndex < clusters.Count)
            {
                int groupStart = cursor;
                DisplayBox groupBox = DisplayBox.Empty;
                int groupCount = 0;

                while (clusterIndex < clusters.Count)
                {
                    if (groupCount > 0 && clustersPerGroup > 0 && clusterIndex % clustersPerGroup == 0)
                    {
                        break;
                    }

                    RingCluster cluster = clusters[packed != null ? packed[clusterIndex] : clusterIndex];

                    if (groupCount > 0 && groupCount + cluster.Members.Count > leafSize)
                    {
                        break;
                    }

                    for (int j = 0; j < cluster.Members.Count; j++)
                    {
                        order[cursor++] = cluster.Members[j];
                    }

                    groupBox = groupBox.Union(cluster.Box);
                    groupCount += cluster.Members.Count;
                    clusterIndex++;
                }

                Array.Sort(order, groupStart, groupCount);
                figures.Add(
                    new CopyFigure
                    {
                        Rgb = rgb,
                        IsRing = true,
                        Start = groupStart,
                        Count = groupCount,
                        Box = groupBox,
                    }
                );
            }
        }

        /// <summary>Packs <paramref name="count"/> boxes into a flat <c>[minX, minY, maxX, maxY, ...]</c> array for <see cref="CadRTree"/>.</summary>
        private static double[] BoxCoords(int count, Func<int, DisplayBox> boxAt)
        {
            var coords = new double[count * 4];

            for (int i = 0; i < count; i++)
            {
                DisplayBox b = boxAt(i);
                coords[4 * i] = b.MinX;
                coords[4 * i + 1] = b.MinY;
                coords[4 * i + 2] = b.MaxX;
                coords[4 * i + 3] = b.MaxY;
            }

            return coords;
        }

        private static int FindRoot(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        private static void UnionSmallest(int[] parent, int a, int b)
        {
            int ra = FindRoot(parent, a);
            int rb = FindRoot(parent, b);

            if (ra == rb)
            {
                return;
            }

            if (ra < rb)
            {
                parent[rb] = ra;
            }
            else
            {
                parent[ra] = rb;
            }
        }

        /// <summary>The tight axis-aligned box of an XY coordinate run, or <see cref="DisplayBox.Empty"/> when it holds no point.</summary>
        private static DisplayBox PathBox(double[] xy)
        {
            DisplayBox box = DisplayBox.Empty;

            if (xy == null)
            {
                return box;
            }

            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                box = box.Add(xy[i], xy[i + 1]);
            }

            return box;
        }

        /// <summary>The axis-aligned box enclosing the four corners of <paramref name="box"/> after <paramref name="m"/>.</summary>
        private static DisplayBox TransformBox(DisplayBox box, Affine2 m)
        {
            if (box.IsEmpty)
            {
                return box;
            }

            return DisplayBox
                .Empty.Add(m.X(box.MinX, box.MinY), m.Y(box.MinX, box.MinY))
                .Add(m.X(box.MaxX, box.MinY), m.Y(box.MaxX, box.MinY))
                .Add(m.X(box.MaxX, box.MaxY), m.Y(box.MaxX, box.MaxY))
                .Add(m.X(box.MinX, box.MaxY), m.Y(box.MinX, box.MaxY));
        }

        /// <summary>Builds and freezes the WPF geometry of one figure group in the base view and move of <paramref name="kept"/>.</summary>
        private StreamGeometry BuildFigureGeometry(CopiesKept kept, CopyFigure figure)
        {
            var geometry = figure.IsRing ? new StreamGeometry { FillRule = FillRule.Nonzero } : new StreamGeometry();

            using (StreamGeometryContext context = geometry.Open())
            {
                int end = figure.Start + figure.Count;

                for (int i = figure.Start; i < end; i++)
                {
                    Trace(context, kept.View, kept.Scale, kept.Paths[kept.Order[i]], kept.Base, figure.IsRing);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>About how many dashes a line is drawn with for each unit of its box's width and height: the dashes of the pattern over its length, nought for a solid line.</summary>
        private static double DashesPerUnit(PenLook look, double pixelsPerUnit)
        {
            if (look?.Dashes == null || SkiaCanvasRenderer.DashIntervals(look.Dashes, pixelsPerUnit, out _) == null)
            {
                return 0.0;
            }

            double period = 0.0;

            foreach (double length in look.Dashes)
            {
                period += Math.Abs(length);
            }

            return period > 0.0
                ? (look.Dashes.Length % 2 == 0 ? look.Dashes.Length / 2 : look.Dashes.Length) / period
                : 0.0;
        }

        /// <summary>
        /// The pen of a figure group with a look: as wide as the line weight is drawn on the canvas (a pixel at the least) and
        /// dashed as the linetype is, the lengths of the dashes those the pattern has at the zoom the geometry was made at, so
        /// that under a move that scales the copy they stay as long on the screen. The pen takes back the scale the geometry is
        /// drawn under (<paramref name="carried"/>), as a pen of one pixel does.
        /// </summary>
        private Pen LookPen(int rgb, CopiesKept kept, int look, Affine2 carried, bool dashed)
        {
            PenLook pen = kept.Looks[look - 1];
            double width = pen.Width(Options, kept.Scale);
            return LookedPen(
                Solid(rgb),
                dashed ? pen : new PenLook(pen.LineWeight, null),
                width,
                width / carried.Scale,
                kept.View.PixelsPerUnit,
                kept.Scale
            );
        }

        /// <summary>A pen of a look: <paramref name="thickness"/> wide as drawn (the geometry may be drawn under a scale), dashed as the pattern is at a zoom, of the on-screen width <paramref name="width"/>.</summary>
        private static Pen LookedPen(
            Brush brush,
            PenLook look,
            double width,
            double thickness,
            double pixelsPerUnit,
            double scale
        )
        {
            var pen = new Pen(brush, thickness);
            DashStyle dashes = look.DashStyleFor(pixelsPerUnit, scale, width);

            if (dashes != null)
            {
                pen.DashStyle = dashes;
                pen.DashCap = PenLineCap.Flat;
            }

            return pen;
        }

        /// <summary>Draws only the figure groups whose transformed box meets <paramref name="visible"/>, in colour and figure order.</summary>
        private void DrawFigures(DrawingContext dc, CopiesKept kept, Affine2 move, DisplayBox visible, Affine2 carried)
        {
            bool needsTransform = !carried.IsIdentity;
            bool pushed = false;
            double thickness = 1.0 / carried.Scale;
            int penRgb = -1;
            int penLook = -1;
            bool penDashed = false;
            Pen pen = null;

            foreach (CopyFigure figure in kept.Figures)
            {
                if (!TransformBox(figure.Box, move).Intersects(visible))
                {
                    continue;
                }

                StreamGeometry geometry = figure.Geometry;

                if (geometry == null)
                {
                    geometry = BuildFigureGeometry(kept, figure);
                    figure.Geometry = geometry;
                }

                if (needsTransform && !pushed)
                {
                    dc.PushTransform(
                        new MatrixTransform(carried.A, carried.B, carried.C, carried.D, carried.E, carried.F)
                    );
                    pushed = true;
                }

                if (figure.IsRing)
                {
                    dc.DrawGeometry(Solid(figure.Rgb), null, geometry);
                }
                else
                {
                    // A frame draws about DashesPerFrame dashes at most: the groups that would pass it are drawn solid.
                    bool dashed = false;

                    if (figure.Dashes > 0.0 && !_dashesFull)
                    {
                        // A dash is a fixed length on the screen, so a move that scales the copy by 30 draws 30 times the dashes.
                        double cost = figure.Dashes * Math.Abs(move.Scale);

                        if (_dashesSpent + cost <= DashesPerFrame)
                        {
                            _dashesSpent += cost;
                            dashed = true;
                            LastGhostFiguresDashed++;
                        }
                        else
                        {
                            _dashesFull = true;
                        }
                    }

                    if (pen == null || penRgb != figure.Rgb || penLook != figure.Look || penDashed != dashed)
                    {
                        penRgb = figure.Rgb;
                        penLook = figure.Look;
                        penDashed = dashed;
                        pen =
                            figure.Look == 0
                                ? new Pen(Solid(penRgb), thickness)
                                : LookPen(penRgb, kept, figure.Look, carried, dashed || figure.Dashes <= 0.0);
                        pen.Freeze();
                    }

                    dc.DrawGeometry(null, pen, geometry);
                }

                LastGhostFiguresDrawn++;
                LastGhostPathsDrawn += figure.Count;
            }

            if (pushed)
            {
                dc.Pop();
            }
        }

        /// <summary>
        /// The outlines of the model space a viewport shows, drawn at the screen under one view and one scale of the model, in
        /// geometries kept while a command drags: built once, then drawn under a transformation of the screen as the viewport is
        /// moved or turned, so that a drag costs the drawing of the geometry and not its making.
        /// </summary>
        private sealed class ViewportFigures
        {
            /// <summary>The model's display list the outlines are of.</summary>
            public DisplayList2 Model { get; set; }

            /// <summary>The layers frozen in the viewport, which the outlines leave out.</summary>
            public ISet<string> Frozen { get; set; }

            /// <summary>The transformation of model space to the sheet the outlines were made under.</summary>
            public Affine2 Matrix { get; set; }

            /// <summary>The transformation of the sheet to the screen the outlines were made under.</summary>
            public Affine2 Screen { get; set; }

            /// <summary>The farthest a chord lies from its arc, in sheet units.</summary>
            public double Tolerance { get; set; }

            /// <summary>The box of model space the outlines hold the objects of.</summary>
            public DisplayBox Region { get; set; }

            /// <summary>The outlines of each colour, in the order the colours first came.</summary>
            public List<KeyValuePair<int, StreamGeometry>> Figures { get; } =
                new List<KeyValuePair<int, StreamGeometry>>();
        }

        private const int ViewportFiguresKept = 8;

        // The most outlines of the model a viewport's preview draws: 50 000 took a third of a second a move in WPF's software
        // renderer, and over that the frame goes alone.
        private const int ViewportOutlinesLimit = 50000;
        private readonly List<ViewportFigures> _viewportFigures = new List<ViewportFigures>();
        private bool _viewportDrawn;

        /// <summary>The transformation of the sheet to the canvas the view gives, as the points it puts the origin and the two unit steps at.</summary>
        private Affine2 ScreenOf(CadView view, double scale)
        {
            Point o = ToScreen(view, new GeoPoint2(0, 0), scale);
            Point x = ToScreen(view, new GeoPoint2(1, 0), scale);
            Point y = ToScreen(view, new GeoPoint2(0, 1), scale);
            return new Affine2(x.X - o.X, x.Y - o.Y, y.X - o.X, y.Y - o.Y, o.X, o.Y);
        }

        /// <summary>The transformation that undoes another.</summary>
        private static Affine2 Inverse(Affine2 a)
        {
            double det = a.Determinant;
            double ia = a.D / det;
            double ib = -a.B / det;
            double ic = -a.C / det;
            double id = a.A / det;
            return new Affine2(ia, ib, ic, id, -(ia * a.E + ic * a.F), -(ib * a.E + id * a.F));
        }

        private static bool Alike(double a, double b) => Math.Abs(a - b) <= 1E-9 * (1.0 + Math.Abs(a) + Math.Abs(b));

        /// <summary>
        /// The model space a viewport shows, as AutoCAD 2021 drags it with the viewport: the outlines of the model's objects in
        /// their own colours under the viewport's transformation, cut to the frame (or the outline it is clipped to) as the
        /// canvas cuts them; the frame itself is drawn by the caller. Only the objects whose box meets what frame and view hold
        /// are outlined, once for a drag: the outlines are kept, and drawn moved or turned by the screen's transformation that
        /// takes the viewport's model from where they were made to where it now stands, which a move, a turn and a mirror
        /// leave as they are, and a scale or a stretch (the model standing still) as they were.
        /// </summary>
        private void DrawViewportContent(
            DrawingContext dc,
            CadView view,
            double scale,
            DisplayViewport2 viewport,
            double tolerance
        )
        {
            DisplayBox frame = viewport.Bounds;
            DisplayBox seen = view.VisibleBox;
            double minX = Math.Max(frame.MinX, seen.MinX);
            double minY = Math.Max(frame.MinY, seen.MinY);
            double maxX = Math.Min(frame.MaxX, seen.MaxX);
            double maxY = Math.Min(frame.MaxY, seen.MaxY);

            if (minX > maxX || minY > maxY)
            {
                return;
            }

            // The part of model space that frame and view hold: the box of their corners taken back through the viewport.
            Affine2 toPaper = viewport.ModelToPaper;
            DisplayBox wanted = TransformBox(new DisplayBox(minX, minY, maxX, maxY), Inverse(toPaper));

            Affine2 screen = ScreenOf(view, scale);
            ViewportFigures figures = null;

            foreach (ViewportFigures kept in _viewportFigures)
            {
                if (
                    ReferenceEquals(kept.Model, viewport.Model)
                    && kept.Frozen.SetEquals(viewport.FrozenLayers)
                    && Alike(kept.Matrix.Scale, toPaper.Scale)
                    && tolerance <= kept.Tolerance * 2.0
                    && tolerance >= kept.Tolerance / 2.0
                    && Alike(kept.Screen.A, screen.A)
                    && Alike(kept.Screen.B, screen.B)
                    && Alike(kept.Screen.C, screen.C)
                    && Alike(kept.Screen.D, screen.D)
                    && Alike(kept.Screen.E, screen.E)
                    && Alike(kept.Screen.F, screen.F)
                    && kept.Region.MinX <= wanted.MinX
                    && kept.Region.MinY <= wanted.MinY
                    && kept.Region.MaxX >= wanted.MaxX
                    && kept.Region.MaxY >= wanted.MaxY
                )
                {
                    figures = kept;
                    break;
                }
            }

            if (figures == null)
            {
                figures = BuildFigures(
                    view,
                    scale,
                    viewport,
                    tolerance,
                    wanted.Inflate(0.25 * Math.Max(wanted.Width, wanted.Height)),
                    screen
                );

                if (_viewportFigures.Count >= ViewportFiguresKept)
                {
                    _viewportFigures.RemoveAt(0);
                }

                _viewportFigures.Add(figures);
            }

            _viewportDrawn = true;

            if (figures.Figures.Count == 0)
            {
                return;
            }

            // The sheet carries the model from where the outlines were made to where the viewport has it now; on the screen
            // that is the same carried through the screen's own transformation.
            Affine2 carried = Inverse(figures.Screen).Then(Inverse(figures.Matrix).Then(toPaper)).Then(figures.Screen);
            var clip = new StreamGeometry { FillRule = FillRule.EvenOdd };

            using (StreamGeometryContext context = clip.Open())
            {
                foreach (double[] ring in CadGhost.FrameRings(viewport, tolerance))
                {
                    Trace(context, view, scale, ring, Affine2.Identity, true);
                }
            }

            clip.Freeze();
            dc.PushClip(clip);
            dc.PushTransform(new MatrixTransform(carried.A, carried.B, carried.C, carried.D, carried.E, carried.F));

            foreach (KeyValuePair<int, StreamGeometry> figure in figures.Figures)
            {
                var pen = new Pen(Solid(figure.Key), 1.0);
                pen.Freeze();
                dc.DrawGeometry(null, pen, figure.Value);
            }

            dc.Pop();
            dc.Pop();
        }

        /// <summary>The outlines of the objects of a viewport's model that lie in a box of model space, in their colours, under the viewport's transformation to the sheet and the screen's.</summary>
        private ViewportFigures BuildFigures(
            CadView view,
            double scale,
            DisplayViewport2 viewport,
            double tolerance,
            DisplayBox region,
            Affine2 screen
        )
        {
            var paths = new List<double[]>();
            var colours = new List<int>();
            var rays = new List<DisplayRay2>();

            foreach (DisplayItem2 item in viewport.Model.Items)
            {
                DisplayBox box = item.Bounds;

                if (
                    box.IsEmpty
                    || box.MaxX < region.MinX
                    || box.MinX > region.MaxX
                    || box.MaxY < region.MinY
                    || box.MinY > region.MaxY
                    || item.IsHiddenBy(viewport.FrozenLayers)
                )
                {
                    continue;
                }

                CadGhost.Outline(item, tolerance / viewport.Scale, paths, colours, rays);
            }

            var figures = new ViewportFigures
            {
                Model = viewport.Model,
                Frozen = viewport.FrozenLayers,
                Matrix = viewport.ModelToPaper,
                Screen = screen,
                Tolerance = tolerance,
                Region = region,
            };

            // A drawing too dense to draw at every move of the cursor leaves the frame alone to follow it.
            if (paths.Count > ViewportOutlinesLimit)
            {
                return figures;
            }

            int background = Options.ForSpace(WorkSpace).BackgroundOf(WorkSpace);
            var order = new List<int>();
            var geometries = new Dictionary<int, StreamGeometry>();
            var contexts = new Dictionary<int, StreamGeometryContext>();

            for (int k = 0; k < paths.Count; k++)
            {
                int shown = PreviewColor(k < colours.Count ? colours[k] : 0xFFFFFF, background);

                if (!contexts.TryGetValue(shown, out StreamGeometryContext context))
                {
                    order.Add(shown);
                    geometries[shown] = new StreamGeometry();
                    context = geometries[shown].Open();
                    contexts[shown] = context;
                }

                Trace(context, view, scale, paths[k], figures.Matrix, false);
            }

            foreach (int rgb in order)
            {
                contexts[rgb].Close();
                geometries[rgb].Freeze();
                figures.Figures.Add(new KeyValuePair<int, StreamGeometry>(rgb, geometries[rgb]));
            }

            return figures;
        }

        /// <summary>
        /// What the prompt waiting previews with the cursor at a point (<see cref="CadPrompt.Preview"/>), as AutoCAD 2021 drags
        /// the object about to be made: the entities the command would make, each in its own colour as it will be drawn, and
        /// the copies of the objects it would move, in their own colours as the ghost of MOVE. False where the prompt has no
        /// preview or one drawn without the rubber band.
        /// </summary>
        private bool DrawPreview(DrawingContext dc, CadView view, double scale, GeoPoint2 target)
        {
            CadPreview preview = Session?.Prompt?.Preview;

            if (preview == null || Document == null || WorkSpace == null)
            {
                return true;
            }

            // TRIM and EXTEND preview the other's result while Shift is held, as a pick with it gives; a path dragged on nothing
            // previews what its fence cuts, which takes no Shift.
            bool dragging = _path != null && _path.Count >= 2;
            preview.Dragged = dragging ? _path : null;
            preview.Shift = !dragging && (Modifiers & ModifierKeys.Shift) != 0;
            double tolerance = 0.5 * scale / view.PixelsPerUnit;
            DisplayBox grown = view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit);
            IReadOnlyList<Affine2> moves = preview.Moves(target);

            if (moves.Count > 0 && preview.Handles.Count > 0 && Session.DragsObjects)
            {
                IReadOnlyList<double[]> paths = _ghost.Paths(Document, WorkSpace, preview.Handles, tolerance);
                DrawCopies(dc, view, scale, paths, moves, (m, colours) => _ghost.MovedRays(m, grown, colours));

                foreach (Affine2 m in moves)
                {
                    foreach (DisplayViewport2 viewport in _ghost.MovedViewports(m))
                    {
                        DrawViewportContent(dc, view, scale, viewport, tolerance);
                    }
                }
            }

            IReadOnlyList<DisplayItem2> items = preview.Items(target);

            if (items.Count > 0)
            {
                DrawLoose(dc, view, scale, items, grown, preview.Fades, null);
            }

            return preview.ShowsBand;
        }

        /// <summary>What a tool that follows the cursor drew at its last move, and its words beside the cursor.</summary>
        private void DrawWatched(DrawingContext dc, CadView view, double scale)
        {
            if (Session?.PointSeen is not { } seen || WorkSpace == null)
            {
                return;
            }

            if (seen.Items is { Count: > 0 } items)
            {
                DrawLoose(
                    dc,
                    view,
                    scale,
                    items,
                    view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit),
                    false,
                    null
                );
            }

            if (string.IsNullOrEmpty(seen.ToolTip))
            {
                return;
            }

            var text = new FormattedText(
                CadUiLanguage.Show(seen.ToolTip),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                GripTipFace,
                11.0,
                GripTipInk,
                VisualTreeHelper.GetDpi(this).PixelsPerDip
            );
            var box = new Rect(_watchAt.X + 16.0, _watchAt.Y + 18.0, text.Width + 16.0, text.Height + 6.0);

            if (box.Right > ActualWidth && _watchAt.X - 16.0 - box.Width >= 0.0)
            {
                box.X = _watchAt.X - 16.0 - box.Width;
            }

            dc.DrawRoundedRectangle(GripTipFill, GripTipEdge, box, 2.0, 2.0);
            dc.DrawText(text, new Point(box.X + 8.0, box.Y + 3.0));
        }

        /// <summary>Draws items that are in no display list, as a preview's are: each in its colour, or all in <paramref name="tint"/>; faded where a piece is about to be cut away.</summary>
        private void DrawLoose(
            DrawingContext dc,
            CadView view,
            double scale,
            IReadOnlyList<DisplayItem2> items,
            DisplayBox grown,
            bool fades,
            int? tint
        )
        {
            double tolerance = 0.5 * scale / view.PixelsPerUnit;
            int background = Options.ForSpace(WorkSpace).BackgroundOf(WorkSpace);

            // One figure of lines and one of fills for each colour, drawn in the order the colours first come.
            var colours = new List<int>();
            var lines = new Dictionary<int, StreamGeometry>();
            var fills = new Dictionary<int, StreamGeometry>();
            var contexts = new Dictionary<int, StreamGeometryContext>();
            var fillContexts = new Dictionary<int, StreamGeometryContext>();

            // The letters of texts, filled by the non-zero rule so that texts laid over one another stay filled; the areas
            // of fills by the even-odd rule, which their islands need.
            var letters = new Dictionary<int, StreamGeometry>();
            var letterContexts = new Dictionary<int, StreamGeometryContext>();
            var viewports = new List<DisplayViewport2>();

            // The lines with a linetype or a line weight, one figure for each colour and look, drawn after the colour's solid lines.
            var looks = new PenLook.Table();
            var looked = new List<FigureKey>();
            var lookedLines = new Dictionary<FigureKey, StreamGeometry>();
            var lookedContexts = new Dictionary<FigureKey, StreamGeometryContext>();

            foreach (DisplayItem2 item in WithRuns(items))
            {
                int rgb = tint ?? PreviewColor(item.Style?.Rgb ?? 0xFFFFFF, background);

                if (!lines.ContainsKey(rgb))
                {
                    colours.Add(rgb);
                    lines[rgb] = new StreamGeometry();
                    contexts[rgb] = lines[rgb].Open();
                    fills[rgb] = new StreamGeometry { FillRule = FillRule.EvenOdd };
                    fillContexts[rgb] = fills[rgb].Open();
                    letters[rgb] = new StreamGeometry { FillRule = FillRule.Nonzero };
                    letterContexts[rgb] = letters[rgb].Open();
                }

                StreamGeometryContext context = contexts[rgb];
                StreamGeometryContext lineContext = context;
                int look = looks.IdOf(PenLook.StyleOf(item));

                if (look != 0)
                {
                    var key = new FigureKey(rgb, look);

                    if (!lookedContexts.TryGetValue(key, out lineContext))
                    {
                        looked.Add(key);
                        lookedLines[key] = new StreamGeometry();
                        lineContext = lookedLines[key].Open();
                        lookedContexts[key] = lineContext;
                    }
                }

                switch (item)
                {
                    case DisplayPolyline2 chain:
                        double[] xy = CadGhost.PolylineCoordinates(chain);

                        if (xy != null)
                        {
                            Trace(lineContext, view, scale, xy, Affine2.Identity, false);
                        }

                        break;
                    case DisplaySegments2 segments:
                        // Walked: a preview may give a large hatch anew at every move of the cursor, as a paste does.
                        StreamGeometryContext into = lineContext;
                        segments.Walk(
                            (ax, ay, bx, by) =>
                            {
                                Trace(into, view, scale, new[] { ax, ay, bx, by }, Affine2.Identity, false);
                                return true;
                            }
                        );

                        break;
                    case DisplayArc2 arc:
                        Trace(lineContext, view, scale, arc.Flatten(tolerance), Affine2.Identity, false);
                        break;
                    case DisplayRay2 ray:
                        if (ray.TryClip(grown, out double x0, out double y0, out double x1, out double y1))
                        {
                            Trace(lineContext, view, scale, new[] { x0, y0, x1, y1 }, Affine2.Identity, false);
                        }

                        break;
                    case DisplayFill2 fill:
                        foreach (double[] ring in fill.Rings)
                        {
                            Trace(fillContexts[rgb], view, scale, ring, Affine2.Identity, true);
                        }

                        break;
                    case DisplayText2 text when text.Strokes != null:
                        foreach (double[] stroke in text.Strokes)
                        {
                            Trace(context, view, scale, stroke, Affine2.Identity, false);
                        }

                        break;
                    case DisplayText2 text when !text.IsQuick:
                        // A text in a TrueType font: its letters filled, as the finished text is drawn.
                        foreach (double[] ring in _renderer.LetterRings(text, Options))
                        {
                            Trace(letterContexts[rgb], view, scale, ring, Affine2.Identity, true);
                        }

                        break;
                    case DisplayViewport2 viewport:
                        // A viewport as the edit will leave it: its frame here, and the model it shows once these are drawn.
                        foreach (double[] ring in CadGhost.FrameRings(viewport, tolerance))
                        {
                            Trace(context, view, scale, ring, Affine2.Identity, false);
                        }

                        viewports.Add(viewport);
                        break;
                    default:
                        // A text of QTEXTMODE 1 or an image: its box, as the ghost of MOVE draws a text.
                        DisplayBox box = item.Bounds;

                        if (!box.IsEmpty)
                        {
                            Trace(
                                context,
                                view,
                                scale,
                                new[]
                                {
                                    box.MinX,
                                    box.MinY,
                                    box.MaxX,
                                    box.MinY,
                                    box.MaxX,
                                    box.MaxY,
                                    box.MinX,
                                    box.MaxY,
                                    box.MinX,
                                    box.MinY,
                                },
                                Affine2.Identity,
                                false
                            );
                        }

                        break;
                }
            }

            foreach (FigureKey key in looked)
            {
                lookedContexts[key].Close();
                lookedLines[key].Freeze();
            }

            foreach (int rgb in colours)
            {
                contexts[rgb].Close();
                fillContexts[rgb].Close();
                letterContexts[rgb].Close();
                lines[rgb].Freeze();
                fills[rgb].Freeze();
                letters[rgb].Freeze();
                int shade = rgb;

                if (fades)
                {
                    // A piece about to be cut away: the object drawn there blanked out, and the piece drawn a third of its colour.
                    var blank = new SolidColorBrush(
                        Color.FromRgb((byte)(background >> 16), (byte)(background >> 8), (byte)background)
                    );
                    blank.Freeze();
                    var cover = new Pen(blank, 3.0);
                    cover.Freeze();
                    dc.DrawGeometry(null, cover, lines[rgb]);

                    foreach (FigureKey key in looked)
                    {
                        if (key.Rgb == rgb)
                        {
                            // A line wider than the cover is blanked out by a pen two units wider than the line.
                            double wide = looks.Looks[key.Look - 1].Width(Options, scale) + 2.0;
                            Pen coverLooked = wide > 3.0 ? new Pen(blank, wide) : cover;
                            coverLooked.Freeze();
                            dc.DrawGeometry(null, coverLooked, lookedLines[key]);
                        }
                    }

                    shade = Blend(rgb, background, 1.0 / 3.0);
                }

                var brush = new SolidColorBrush(Color.FromRgb((byte)(shade >> 16), (byte)(shade >> 8), (byte)shade));
                brush.Freeze();
                dc.DrawGeometry(brush, null, fills[rgb]);
                dc.DrawGeometry(brush, null, letters[rgb]);
                var pen = new Pen(brush, 1.0);
                pen.Freeze();
                dc.DrawGeometry(null, pen, lines[rgb]);

                foreach (FigureKey key in looked)
                {
                    if (key.Rgb == rgb)
                    {
                        PenLook look = looks.Looks[key.Look - 1];
                        double width = look.Width(Options, scale);
                        Pen lookedPen = LookedPen(brush, look, width, width, view.PixelsPerUnit, scale);
                        lookedPen.Freeze();
                        dc.DrawGeometry(null, lookedPen, lookedLines[key]);
                    }
                }
            }

            foreach (DisplayViewport2 viewport in viewports)
            {
                DrawViewportContent(dc, view, scale, viewport, tolerance);
            }
        }

        /// <summary>The items of a preview, a text of several runs (an MTEXT, as a dimension's words are) by its runs and their lines, each in its own colour, as the canvas draws it; the box of a text shown by its box alone (QTEXTMODE 1) stays one item.</summary>
        private static IEnumerable<DisplayItem2> WithRuns(IEnumerable<DisplayItem2> items)
        {
            foreach (DisplayItem2 item in items)
            {
                if (item is DisplayText2 text && text.Parts != null && !text.IsQuick)
                {
                    foreach (DisplayItem2 part in WithRuns(text.Parts))
                    {
                        yield return part;
                    }
                }
                else
                {
                    yield return item;
                }
            }
        }

        /// <summary>A run of X and Y in drawing units, under a transformation, added to a figure as one line, or one ring where it is filled.</summary>
        private void Trace(
            StreamGeometryContext context,
            CadView view,
            double scale,
            double[] xy,
            Affine2 m,
            bool filled
        )
        {
            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                Point p = ToScreen(view, new GeoPoint2(m.X(xy[i], xy[i + 1]), m.Y(xy[i], xy[i + 1])), scale);

                if (i == 0)
                {
                    context.BeginFigure(p, filled, filled);
                }
                else
                {
                    context.LineTo(p, !filled, false);
                }
            }
        }

        /// <summary>The colour a preview draws an item in: its own, white turned black on a light background and black white on a dark one, as the drawing shows colour 7.</summary>
        private static int PreviewColor(int rgb, int background)
        {
            double Luminance(int c) =>
                (0.2126 * ((c >> 16) & 0xFF) + 0.7152 * ((c >> 8) & 0xFF) + 0.0722 * (c & 0xFF)) / 255.0;

            if (Luminance(background) > 0.6 && Luminance(rgb) >= 0.98)
            {
                return 0x000000;
            }

            return Luminance(background) < 0.4 && Luminance(rgb) <= 0.02 ? 0xFFFFFF : rgb;
        }

        /// <summary>A colour mixed into the background, its own share of it given: a third of white on black is a dark grey.</summary>
        private static int Blend(int rgb, int background, double share)
        {
            int Channel(int shift) =>
                (int)Math.Round(share * ((rgb >> shift) & 0xFF) + (1.0 - share) * ((background >> shift) & 0xFF));
            return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        /// <summary>The selection, and while "Select objects:" waits the objects it has gathered, drawn highlighted.</summary>
        private IReadOnlyCollection<string> Highlighted(CadDocument document)
        {
            CadCommandSession session = Session;

            if (session == null || session.Gathering.Count == 0)
            {
                return document.Selection.Handles;
            }

            var all = new HashSet<string>(document.Selection.Handles, StringComparer.OrdinalIgnoreCase);
            all.UnionWith(session.Gathering);
            return all;
        }

        /// <summary>
        /// The pointer held on the snap grid with <see cref="SnapGridLegacy"/>, as AutoCAD's SNAPGRIDLEGACY 1 holds it: with SNAP
        /// on, the grid not stepped by PolarSnap and no point asked, the place on the canvas of the grid point nearest it; else
        /// the pointer as it is, a point prompt snapping its own way.
        /// </summary>
        private Point OnLegacyGrid(Point p)
        {
            ObjectSnap snap = Snap;
            CadView view = WorkView;
            CadDocument document = Document;

            if (
                !SnapGridLegacy
                || snap == null
                || !snap.GridSnap
                || snap.PolarSnap
                || view == null
                || document == null
                || WorkSpace == null
                || _panFrom.HasValue
                || CadPicking.WantsPoint(Session)
            )
            {
                return p;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);

            // No aperture and no base point: the snap gives the grid point alone, no object snap, ortho or polar.
            GeoPoint2 grid = snap.Snap(document.GetPickIndex(WorkSpace), new GeoPoint2(x, y), 0.0).Point;
            view.DrawingToPixel(grid.X, grid.Y, out double px, out double py);
            return new Point(px / scale, py / scale);
        }

        // Where the cursor last was in the control, for Retrack.
        private Point? _trackedAt;

        /// <summary>
        /// Follows the cursor again where it last was, as a move of the mouse to the same place does: the snap is worked out anew,
        /// so that a point a Python tool's snap has just answered shows with no other move. Nothing where the cursor has not been
        /// over the drawing yet, or no point is asked for (a prompt that follows every move, or reads them, is not fed one twice).
        /// </summary>
        internal void Retrack()
        {
            CadCommandSession session = Session;

            if (
                _trackedAt.HasValue
                && CadPicking.WantsPoint(session)
                && !session.Prompt.Tracks
                && !session.Prompt.ReadsMoves
            )
            {
                Track(_trackedAt.Value);
            }
        }

        /// <summary>Follows the cursor: its drawing point, the session's cursor and aperture, the snap, the grip under it, the hover.</summary>
        // Shift held while a command asks turns ORTHO about for as long (AutoCAD 2021's TEMPOVERRIDES).
        private void HoldOrtho()
        {
            if (Snap != null)
            {
                Snap.FlipsOrtho =
                    IsRunning
                    && (Modifiers & ModifierKeys.Shift) != 0
                    && !(Session.Remembered.TryGetValue("tempoverrides", out double on) && on == 0.0);
            }
        }

        private void Track(Point p)
        {
            HoldOrtho();

            CadView view = WorkView;
            CadDocument document = Document;

            if (view == null || document == null || WorkSpace == null)
            {
                return;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            var cursor = new GeoPoint2(x, y);
            _cursor = cursor;
            _trackedAt = p;
            double pick = PickboxPixels * scale / view.PixelsPerUnit;
            double aperture = AperturePixels * scale / view.PixelsPerUnit;
            CadCommandSession session = Session;

            // At a point prompt the snap is found first, so that what follows the cursor, the fields of dynamic input and a
            // distance typed along the band, measures to the point the rubber band ends at: snapped, ortho or polar.
            bool pointing =
                CadPicking.WantsPoint(session)
                && !session.Prompt.Tracks
                && !_panFrom.HasValue
                && !_boxFrom.HasValue
                && (Through == null || InsideFrame(Through, p));

            if (pointing)
            {
                _snapped = CadPicking.Snap(
                    document,
                    WorkSpace,
                    PointSnap,
                    cursor,
                    aperture,
                    session.Prompt.BasePoint,
                    session.Prompt.SnapFrom,
                    session
                );
            }

            GeoPoint2 band = pointing ? BandEnd(cursor) : cursor;

            // What a tool makes of the move: its filter may move the point, and what it draws stands until the next one.
            if (session != null && !_panFrom.HasValue && (CadPointWatch.Current != null || session.PointSeen != null))
            {
                IReadOnlyList<string> under = document.GetPickIndex(WorkSpace).Pick(x, y, pick);
                band = session.WatchCursor(
                    new CadPointAt
                    {
                        Raw = cursor,
                        Computed = band,
                        Snap = pointing ? _snapped?.Kind ?? CadSnapKind.None : CadSnapKind.None,
                        Aperture = pick,
                        UnitsPerPixel = scale / view.PixelsPerUnit,
                    },
                    under.Count > 0 ? under[0] : null
                );
                _watchAt = p;
                InvalidateVisual();
            }

            if (session != null)
            {
                session.Cursor = band;
                session.PickAperture = pick;
                session.SnapAperture = aperture;
            }

            // Over a grip's box the crosshair sits on the grip, and the status bar shows its point, as AutoCAD's.
            int pulled = GripUnder(view, scale, p);

            if (pulled >= 0)
            {
                GeoPoint2 at = _grips[pulled].Grip.Point;
                CursorMoved?.Invoke(this, new CadCursorEventArgs(at.X, at.Y, at.X, at.Y));
            }
            else
            {
                CursorMoved?.Invoke(this, new CadCursorEventArgs(x, y, band.X, band.Y));
            }

            // A prompt that follows the cursor, as REVCLOUD's Freehand, takes each point the cursor moves to.
            if (session != null && session.Prompt != null && session.Prompt.Tracks && !_panFrom.HasValue)
            {
                session.Feed(cursor);
            }

            // grread with track reads each move as it is: the point under the cursor on the grid snap, with no object snap; a pan gives nothing.
            if (session != null && session.Prompt != null && session.Prompt.ReadsMoves && !_panFrom.HasValue)
            {
                session.FeedMove(GrReadPoint(cursor));
            }

            if (_panFrom.HasValue)
            {
                Point from = _panFrom.Value;

                // Real-time zoom: dragging from the centre of the view to the top of the window doubles the scale, to the bottom halves
                // it; through a viewport, the view is the frame's, about the middle of the frame on the canvas.
                Rect frame = MovesThrough
                    ? FrameOnScreen(Through)
                    : new Rect(0.0, 0.0, view.Width / scale, view.Height / scale);
                double factor = _dragZooms ? Math.Pow(2.0, (from.Y - p.Y) * 2.0 / frame.Height) : 1.0;
                double aboutX = (frame.X + frame.Width / 2.0) * scale;
                double aboutY = (frame.Y + frame.Height / 2.0) * scale;

                // Through a viewport its view pans, the paper staying; through one whose display is locked, the paper pans.
                if (MovesThrough)
                {
                    if (_dragZooms)
                    {
                        view.ZoomAt(aboutX, aboutY, factor);
                    }
                    else
                    {
                        view.Pan((p.X - from.X) * scale, (p.Y - from.Y) * scale);
                    }

                    _throughNow = view;
                    _throughName = _dragZooms ? "ZOOM" : "PAN";
                }
                else
                {
                    BeginGesture(View, _dragZooms ? "ZOOM" : "PAN");

                    if (_dragZooms)
                    {
                        View.ZoomAt(aboutX, aboutY, factor);
                    }
                    else
                    {
                        View.Pan((p.X - from.X) * scale, (p.Y - from.Y) * scale);
                    }
                }

                _panFrom = p;
                ViewMoved();
                return;
            }

            // Through a viewport the cursor works inside its frame alone, as AutoCAD's crosshair shows only there.
            if (TrackSelectionDrag(p))
            {
                return;
            }

            if (Through != null && !_boxFrom.HasValue && !InsideFrame(Through, p))
            {
                _cursor = null;
                _snapped = null;
                SetHover(null);
                InvalidateVisual();
                return;
            }

            if (_boxFrom.HasValue)
            {
                _boxTo = p;
                Vector moved = p - BoxCorner();
                bool far = Math.Abs(moved.X) > DragPixels || Math.Abs(moved.Y) > DragPixels;

                // A selected object pressed and dragged is a drag of the objects selected, not a box; with PICKFIRST 0, or
                // only locked objects selected, it is still one a place open that takes objects (the tool palettes) takes.
                if (!_boxOpen && _pressOnSelected && BeginSelectionDrag(p))
                {
                    return;
                }

                if (far && !_boxOpen && _pressOnObject && PastDragDistance(_boxFrom.Value, p) && TryDragObjects())
                {
                    return;
                }

                // TRIM and EXTEND in Quick mode: a press on nothing dragged draws a freehand path, as AutoCAD 2021's, its points
                // kept in drawing units, one every 2 pixels.
                if (
                    _path == null
                    && far
                    && !_boxOpen
                    && !_pressOnObject
                    && session != null
                    && session.IsRunning
                    && session.Prompt?.StartsFenceOnMiss == true
                )
                {
                    _path = new List<GeoPoint2> { _boxCorner };
                }

                if (_path != null)
                {
                    if ((p - ToScreen(view, _path[_path.Count - 1], scale)).Length >= 2.0)
                    {
                        _path.Add(cursor);
                    }

                    InvalidateVisual();
                    return;
                }

                // PICKDRAG 2's press on nothing keeps its path, and draws the box meanwhile, until it has been held.
                bool waits = !_boxOpen && AwaitsHold;

                if (waits && LassoSelection && _lasso == null)
                {
                    TrailTo(cursor);

                    if (Dragged(p - _boxFrom.Value, unchecked(_movedAt - _boxPressedAt)))
                    {
                        StartLasso();
                    }
                }

                // Select by dragging off, a press on nothing dragged draws a lasso, as AutoCAD's: its points kept in drawing
                // units, one every 2 pixels.
                if (
                    _lasso == null
                    && !waits
                    && far
                    && !_boxOpen
                    && !SelectByDragging
                    && LassoSelection
                    && (!_pressOnObject || (DragOnObject && DragEndsBox))
                    && !_pressOnSelected
                    && TakesBox
                )
                {
                    _lasso = new List<GeoPoint2> { _boxCorner };
                    _lassoKind = null;
                    _lassoSaid = false;
                }

                if (_lasso != null)
                {
                    if ((p - ToScreen(view, _lasso[_lasso.Count - 1], scale)).Length >= 2.0)
                    {
                        _lasso.Add(cursor);
                    }

                    if (!_lassoSaid && CadPicking.IsLoop(_lasso))
                    {
                        SayLasso();
                    }

                    RequestRender();
                    InvalidateVisual();
                    return;
                }

                // A press on an object picks it unless a box may be dragged.
                bool wasBoxing = _boxing;
                _boxing |=
                    ImpliedWindowNow
                    && far
                    && !_pressOnSelected
                    && (!_pressOnObject || ((SelectByDragging || DragEndsBox) && DragOnObject));

                if (_boxing)
                {
                    if (!wasBoxing)
                    {
                        Options.Hover = null;
                    }

                    RequestRender();
                    InvalidateVisual();
                }

                return;
            }

            if (CadPicking.WantsPoint(session))
            {
                if (!pointing)
                {
                    _snapped = CadPicking.Snap(
                        document,
                        WorkSpace,
                        PointSnap,
                        cursor,
                        aperture,
                        session.Prompt.BasePoint,
                        session.Prompt.SnapFrom,
                        session
                    );
                }

                _linkTip = null;
                SetHover(null);
                RestartRest(cursor, aperture);
                InvalidateVisual();
                return;
            }

            _snapped = null;

            // The cursor on the hover menu, or between it and its grip, keeps it open and the grip hovered.
            if (_menu != null && TrackMenu(p))
            {
                return;
            }

            int hot = GripUnder(view, scale, p);

            if (hot != _hotGrip)
            {
                _hotGrip = hot;
                _gripTip = hot >= 0 && document.GripTips != 0 ? GripTip(document, _grips[hot]) : null;

                if (hot >= 0)
                {
                    _grips[hot].Grip.Tool?.Hovered(document);
                }

                CloseGripMenu();
                WaitForGripMenu();
                InvalidateVisual();
            }

            IReadOnlyList<string> found = document.GetPickIndex(WorkSpace).Pick(x, y, pick);
            string hovered = null;

            if (found.Count > 0 && IsPreviewEnabled(session))
            {
                Func<DxfEntity, bool> filter =
                    session != null && session.IsRunning ? session.Prompt?.EntityFilter : null;

                if (CanPreviewEntity(document, filter, found[0], _previewFilter, grouped: null))
                {
                    hovered = found[0];
                }
            }

            SetHover(hovered);
            string linkTip =
                (session == null || !session.IsRunning) && found.Count > 0 ? HyperlinkTooltip?.Invoke(found[0]) : null;

            if (linkTip != null || _linkTip != null)
            {
                _linkTip = linkTip;
                _linkTipAt = p;
                InvalidateVisual();
            }

            if (session != null && session.Prompt != null)
            {
                InvalidateVisual();
            }
        }

        // PICKDRAG 2's press on nothing where a box is taken: a click and click until it has been held.
        private bool AwaitsHold => DragEndsBox && !SelectByDragging && !_pressOnObject && TakesBox;

        // Whether a press held so long, the pointer now so far from it, is a press and drag.
        private static bool Dragged(Vector moved, int held)
        {
            double past =
                held >= LongHoldMilliseconds ? LongHoldPixels
                : held >= HoldMilliseconds ? HoldPixels
                : double.PositiveInfinity;
            return Math.Abs(moved.X) > past || Math.Abs(moved.Y) > past;
        }

        // The path of a press that waits goes on to a point, one point every 2 pixels.
        private void TrailTo(GeoPoint2 point)
        {
            CadView view = WorkView;

            if (
                view != null
                && (ToScreen(view, point, PixelScale) - ToScreen(view, _trail[_trail.Count - 1], PixelScale)).Length
                    >= 2.0
            )
            {
                _trail.Add(point);
            }
        }

        // The box of a press held long enough becomes a lasso: the path drawn since the press, from the corner pressed.
        private void StartLasso()
        {
            _hold?.Stop();
            _lasso = _trail;
            _lassoKind = null;
            _lassoSaid = false;
            _boxing = false;
            Options.Hover = null;

            if (CadPicking.IsLoop(_lasso))
            {
                SayLasso();
            }

            RequestRender();
            InvalidateVisual();
        }

        // Waits the milliseconds left until a press has been held for so long in all, so that the lasso shows though the pointer
        // rests.
        private void ArmHold(int held, int wait)
        {
            if (_hold == null)
            {
                _hold = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
                _hold.Tick += (s, e) => HoldElapsed(_holdFor);
            }

            _holdFor = held;
            _hold.Interval = TimeSpan.FromMilliseconds(wait);
            _hold.Start();
        }

        /// <summary>Gets whether a lasso is being drawn.</summary>
        internal bool IsLassoing => _lasso != null;

        /// <summary>Gets whether a press is waiting for its time to pass.</summary>
        internal bool IsHoldPending => _hold?.IsEnabled == true;

        /// <summary>
        /// The button has been held for so many milliseconds, as the wait of the press says: the box becomes a lasso where the
        /// pointer is far enough from the press for that long, else the wait goes on to the second time.
        /// </summary>
        /// <param name="milliseconds">How long the button has been held.</param>
        internal void HoldElapsed(int milliseconds)
        {
            _hold?.Stop();

            if (!_boxFrom.HasValue || _boxOpen || _lasso != null || _path != null || !LassoSelection || !AwaitsHold)
            {
                return;
            }

            // How far the pointer went from where it was pressed, not from the corner, which a zoom moves under it.
            if (Dragged(_boxTo - _boxFrom.Value, milliseconds))
            {
                StartLasso();
            }
            else if (milliseconds < LongHoldMilliseconds)
            {
                ArmHold(LongHoldMilliseconds, LongHoldMilliseconds - milliseconds);
            }
        }

        /// <summary>The cursor moved at a point prompt: the wait for it to rest starts again, where tracking, Extension or Parallel can use a rest.</summary>
        private void RestartRest(GeoPoint2 cursor, double aperture)
        {
            ObjectSnap snap = Snap;
            _rest?.Stop();
            _restAt = null;

            if (
                snap == null
                || !(
                    snap.Tracking
                    || (
                        (snap.Override ?? (snap.IsOn ? snap.Modes : CadSnapModes.None))
                        & (CadSnapModes.Extension | CadSnapModes.Parallel)
                    ) != 0
                )
            )
            {
                return;
            }

            if (_rest == null)
            {
                _rest = new DispatcherTimer(DispatcherPriority.Input, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(RestMilliseconds),
                };
                _rest.Tick += (s, e) => AcquireAtRest();
            }

            _restAt = cursor;
            _restAperture = aperture;
            _rest.Start();
        }

        /// <summary>
        /// The cursor has rested for <see cref="RestMilliseconds"/> at a point prompt: the point under it is acquired, or let go,
        /// as AutoCAD acquires one when the cursor pauses on it, and the snap is worked out again from it; only with Shift held
        /// where the snap acquires so (<see cref="ObjectSnap.AcquiresWithShift"/>, POLARMODE 8).
        /// </summary>
        /// <returns>Whether a point was acquired or let go.</returns>
        internal bool AcquireAtRest()
        {
            _rest?.Stop();
            CadCommandSession session = Session;
            CadDocument document = Document;

            if (!_restAt.HasValue || document == null || WorkSpace == null || !CadPicking.WantsPoint(session))
            {
                return false;
            }

            if (Snap != null && Snap.AcquiresWithShift && (Modifiers & ModifierKeys.Shift) == 0)
            {
                return false;
            }

            GeoPoint2 at = _restAt.Value;
            _restAt = null;

            if (!CadPicking.Acquire(document, WorkSpace, PointSnap, at, _restAperture, session.Prompt.BasePoint))
            {
                return false;
            }

            _snapped = CadPicking.Snap(
                document,
                WorkSpace,
                PointSnap,
                at,
                _restAperture,
                session.Prompt.BasePoint,
                session.Prompt.SnapFrom,
                session
            );
            InvalidateVisual();
            return true;
        }

        private bool IsPreviewEnabled(CadCommandSession session)
        {
            if (session == null || !session.IsRunning || session.IsImpliedWindow)
            {
                return (_selectionPreview & 1) != 0;
            }

            return (CadPicking.WantsObjects(session) || session.IsWindowOpen) && (_selectionPreview & 2) != 0;
        }

        private static readonly HashSet<string> NoLockedLayers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static HashSet<string> LockedLayers(DxfDatabase database)
        {
            HashSet<string> locked = null;

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                if (layer.IsLocked)
                {
                    if (locked == null)
                    {
                        locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    locked.Add(layer.Name);
                }
            }

            return locked;
        }

        private static bool CanPreviewEntity(
            CadDocument document,
            Func<DxfEntity, bool> filter,
            string handle,
            int excluded,
            HashSet<string> lockedLayers = null,
            HashSet<string> grouped = null
        )
        {
            DxfEntity entity = document.FindEntity(handle);

            if (entity == null)
            {
                return false;
            }

            if ((excluded & 1) != 0)
            {
                bool isLocked =
                    lockedLayers != null
                        ? (lockedLayers.Count > 0 && entity.Layer != null && lockedLayers.Contains(entity.Layer))
                        : CadLayerEditor.IsLocked(document.Database, entity.Layer);

                if (isLocked)
                {
                    return false;
                }
            }

            if (IsLeftOutOfPreview(document, entity, excluded, grouped))
            {
                return false;
            }

            return filter == null || filter(entity);
        }

        /// <summary>
        /// Whether PREVIEWFILTER leaves an entity out by what it is: a reference to an external reference (bit 2), a table (4),
        /// multiline text (8), a hatch (16) or a member of a group (32).
        /// </summary>
        private static bool IsLeftOutOfPreview(
            CadDocument document,
            DxfEntity entity,
            int excluded,
            HashSet<string> grouped
        )
        {
            if ((excluded & 62) == 0)
            {
                return false;
            }

            if (
                (excluded & 2) != 0
                && entity is DxfBlockReference reference
                && reference.BlockTableRecord != null
                && reference.BlockTableRecord.IsFromExternalReference
            )
            {
                return true;
            }

            if (
                ((excluded & 4) != 0 && entity is DxfTable)
                || ((excluded & 8) != 0 && entity is DxfMText)
                || ((excluded & 16) != 0 && entity is DxfHatch)
            )
            {
                return true;
            }

            return (excluded & 32) != 0
                && entity.Handle != null
                && (grouped ?? GroupedHandles(document)).Contains(entity.Handle);
        }

        /// <summary>The handles of every member of every group of the drawing, made once for a pass of the preview.</summary>
        private static HashSet<string> GroupedHandles(CadDocument document)
        {
            var handles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfGroup group in document.Groups())
            {
                foreach (DxfEntity member in group.GetAllEntityIds())
                {
                    if (member.Handle != null)
                    {
                        handles.Add(member.Handle);
                    }
                }
            }

            return handles;
        }

        private void ClearPreview()
        {
            bool changed = Options.Hover != null || (Options.Preview != null && Options.Preview.Count > 0);
            Options.Hover = null;
            Options.Preview = Array.Empty<string>();

            if (changed)
            {
                RequestRender();
            }
        }

        private void SetHover(string hover)
        {
            bool sameHover = string.Equals(hover, Options.Hover, StringComparison.OrdinalIgnoreCase);
            bool samePreview =
                hover == null
                    ? Options.Preview == null || Options.Preview.Count == 0
                    : Options.Preview is IReadOnlyList<string> list
                        && list.Count == 1
                        && string.Equals(list[0], hover, StringComparison.OrdinalIgnoreCase);

            if (!sameHover || !samePreview)
            {
                Options.Hover = hover;
                Options.Preview = hover == null ? Array.Empty<string>() : new[] { hover };
                RequestRender();
            }
        }

        /// <summary>
        /// Computes the handles highlighted for the current hover and selection preview, excluding objects already drawn in
        /// the selection colour.
        /// </summary>
        private IReadOnlyCollection<string> HighlightPreviewHandles()
        {
            IReadOnlyCollection<string> preview = Options.Preview;
            string hover = Options.Hover;
            bool hasPreview = preview != null && preview.Count > 0;

            if (!hasPreview && hover == null)
            {
                return Array.Empty<string>();
            }

            var marked = Options.Selected as ICollection<string>;
            bool hasMarked = marked != null && marked.Count > 0;

            if (!hasMarked)
            {
                if (hover == null)
                {
                    return preview;
                }

                if (!hasPreview)
                {
                    return new[] { hover };
                }

                if (
                    preview is IReadOnlyList<string> single
                    && single.Count == 1
                    && string.Equals(single[0], hover, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return preview;
                }
            }

            var handles = new List<string>((preview?.Count ?? 0) + (hover != null ? 1 : 0));
            bool hoverSeen = false;

            if (hasPreview)
            {
                foreach (string handle in preview)
                {
                    if (hover != null && string.Equals(handle, hover, StringComparison.OrdinalIgnoreCase))
                    {
                        hoverSeen = true;
                    }

                    if (!hasMarked || !marked.Contains(handle))
                    {
                        handles.Add(handle);
                    }
                }
            }

            if (hover != null && !hoverSeen && (!hasMarked || !marked.Contains(hover)))
            {
                handles.Add(hover);
            }

            return handles;
        }

        /// <summary>
        /// Resolves the drawing geometry of a selection box from <paramref name="corner"/> (shown at <paramref name="a"/>)
        /// to <paramref name="b"/>: an axis-aligned box when untwisted, or an oriented four-point ring when twisted. Shared
        /// by <see cref="SelectBox"/> and <see cref="UpdateBoxPreview"/>.
        /// </summary>
        private void BoxRegion(
            CadView view,
            GeoPoint2 corner,
            Point a,
            Point b,
            out DisplayBox box,
            out GeoPoint2 endCorner,
            out bool crossing,
            out List<GeoPoint2> twistedRing
        )
        {
            double scale = PixelScale;
            double x0 = corner.X;
            double y0 = corner.Y;
            view.ScreenToDrawing(b.X * scale, b.Y * scale, out double x1, out double y1);
            endCorner = new GeoPoint2(x1, y1);
            crossing = b.X < a.X;

            // Through a twisted viewport the box on the screen is a turned one in model space, taken as a polygon of its four
            // corners: counter-clockwise for a crossing, clockwise for a window, as a lasso is.
            if (view.Twist != 0.0)
            {
                view.ScreenToDrawing(b.X * scale, a.Y * scale, out double x2, out double y2);
                view.ScreenToDrawing(a.X * scale, b.Y * scale, out double x3, out double y3);
                twistedRing = new List<GeoPoint2>
                {
                    new GeoPoint2(x0, y0),
                    new GeoPoint2(x2, y2),
                    new GeoPoint2(x1, y1),
                    new GeoPoint2(x3, y3),
                };

                if (CadPicking.SignedArea(twistedRing) > 0.0 != crossing)
                {
                    twistedRing.Reverse();
                }

                box = DisplayBox.Empty;
                return;
            }

            twistedRing = null;
            box = new DisplayBox(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
        }

        /// <summary>
        /// Updates <see cref="CanvasOptions.Preview"/> on each render tick while a selection box or lasso is active, reusing
        /// the exact window/crossing/lasso path of <see cref="SelectBox"/>, excluding locked layers and prompt-filtered
        /// entities, in the order the box or lasso found them (the ordinal order of their handles). Above <see cref="PreviewCeiling"/>
        /// objects the list is the first <see cref="PreviewCeiling"/> by the value of the handle: the shorter handles in the ordinal order found, then those of the longest length kept, the same at every frame.
        /// </summary>
        private void UpdateBoxPreview(CadDocument document)
        {
            bool hasLasso = _lasso != null && _boxFrom.HasValue;
            bool hasBox = _boxing && _boxFrom.HasValue && _lasso == null;

            if (!hasBox && !hasLasso)
            {
                return;
            }

            Options.Hover = null;
            CadCommandSession session = Session;
            CadView work = WorkView;

            bool windowOpen = session != null && session.IsWindowOpen;

            if (work == null || WorkSpace == null || (!TakesBox && !windowOpen) || !IsPreviewEnabled(session))
            {
                Options.Preview = Array.Empty<string>();
                return;
            }

            IReadOnlyList<string> candidates;

            if (hasLasso)
            {
                if (!CadPicking.TakesLasso(_lasso, _lassoKind))
                {
                    Options.Preview = Array.Empty<string>();
                    return;
                }

                candidates = CadPicking.LassoHandles(document, WorkSpace, _lasso, includeGroups: true, _lassoKind);
            }
            else
            {
                BoxRegion(
                    work,
                    _boxCorner,
                    BoxCorner(),
                    _boxTo,
                    out DisplayBox box,
                    out _,
                    out bool crossing,
                    out List<GeoPoint2> twistedRing
                );
                candidates =
                    twistedRing != null
                        ? CadPicking.LassoHandles(document, WorkSpace, twistedRing, includeGroups: true)
                        : CadPicking.BoxHandles(document, WorkSpace, box, crossing, includeGroups: true);
            }

            if (candidates.Count == 0)
            {
                Options.Preview = Array.Empty<string>();
                return;
            }

            bool running = session != null && session.IsRunning && !session.IsImpliedWindow;
            Func<DxfEntity, bool> filter = running ? session.Prompt?.EntityFilter : null;
            HashSet<string> lockedLayers = (_previewFilter & 1) != 0 ? LockedLayers(document.Database) : null;

            if (filter == null && lockedLayers == null && (_previewFilter & 62) == 0)
            {
                Options.Preview = Ceilinged(candidates);
                return;
            }

            HashSet<string> knownLocked = lockedLayers ?? NoLockedLayers;
            HashSet<string> grouped = (_previewFilter & 32) != 0 ? GroupedHandles(document) : null;
            var accepted = new List<string>(candidates.Count);

            foreach (string handle in candidates)
            {
                if (CanPreviewEntity(document, filter, handle, _previewFilter, knownLocked, grouped))
                {
                    accepted.Add(handle);
                }
            }

            Options.Preview = Ceilinged(accepted);
        }

        /// <summary>
        /// The handles a preview highlights: all of them up to <see cref="PreviewCeiling"/>, above it the first
        /// <see cref="PreviewCeiling"/> by the value of the handle (<see cref="NumericHandleOrder"/>), so that a window over
        /// 120 000 lines highlights the 100 000 made first, the same ones at every frame.
        /// </summary>
        private static IReadOnlyList<string> Ceilinged(IReadOnlyList<string> handles)
        {
            if (handles.Count <= PreviewCeiling)
            {
                return handles;
            }

            // By the value of the handle the shorter come first, and of one length the digits decide: every handle shorter than
            // the length the ceiling falls in is taken, and of that length the first by digits, found without a heap (the pick
            // index gives them in digit order already, which is checked, and sorted where it is not).
            // A handle is at most 16 digits; a text longer than 63 is no handle, and the heap of FirstHandles orders such a list.
            var perLength = new int[64];

            foreach (string handle in handles)
            {
                if (handle.Length >= perLength.Length)
                {
                    return FirstHandles(handles, PreviewCeiling, NumericHandleOrder.Instance);
                }

                perLength[handle.Length]++;
            }

            int whole = 0;
            int last = 0;

            for (int length = 0; length < perLength.Length; length++)
            {
                if (perLength[length] == 0)
                {
                    continue;
                }

                last = length;

                if (whole + perLength[length] > PreviewCeiling)
                {
                    break;
                }

                whole += perLength[length];
            }

            var taken = new List<string>(PreviewCeiling);
            var inLast = new List<string>(perLength[last]);

            foreach (string handle in handles)
            {
                if (handle.Length < last)
                {
                    taken.Add(handle);
                }
                else if (handle.Length == last)
                {
                    inLast.Add(handle);
                }
            }

            bool ordered = true;

            for (int i = 1; i < inLast.Count && ordered; i++)
            {
                ordered = NumericHandleOrder.Instance.Compare(inLast[i - 1], inLast[i]) <= 0;
            }

            if (!ordered)
            {
                inLast.Sort(NumericHandleOrder.Instance);
            }

            for (int i = 0; taken.Count < PreviewCeiling; i++)
            {
                taken.Add(inLast[i]);
            }

            return taken;
        }

        private void Click(Point p, bool shift)
        {
            CadDocument document = Document;
            CadView view = WorkView;

            if (document == null || WorkSpace == null || view == null)
            {
                return;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            double aperture =
                (CadPicking.WantsPoint(Session) ? AperturePixels : PickboxPixels) * scale / view.PixelsPerUnit;
            var at = new GeoPoint2(x, y);

            // grread is given the point on the grid snap and in the UCS: no object snap, no ortho, no object picked, no field of dynamic input.
            if (ReadsInput)
            {
                Session.Feed(GrReadPoint(at));
                _snapped = null;
                InvalidateVisual();
                return;
            }

            // A click inside a cell of a table, away from its lines, selects the cell, as AutoCAD's.
            if ((Session == null || !Session.IsRunning) && !_cycler.IsArmed && CellClicked != null)
            {
                if (InsideCell(p) && CellClicked(at, shift))
                {
                    SelectionChanged?.Invoke(this, EventArgs.Empty);
                    InvalidateVisual();
                    return;
                }

                // A click anywhere else lets the cells go, as AutoCAD's does.
                CellsLetGo?.Invoke();
            }

            // Shift+Space armed: each click at one place takes the next object there, as AutoCAD's cycling.
            if (
                _cycler.IsArmed
                && (Session == null || !Session.IsRunning || Session.Prompt?.Kind == CadPromptKind.Selection)
            )
            {
                _cycler.Next(document, WorkSpace, at, aperture, Session);
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
                return;
            }

            // SELECTIONCYCLING 2: where several objects lie under the pick, the list of them to choose from.
            IReadOnlyList<string> overlapping = CadPicking.Overlapping(document, WorkSpace, Session, at, aperture);

            if (overlapping.Count > 1)
            {
                ShowCycleList(document, overlapping, shift);
                return;
            }

            // A field of dynamic input that holds a number gives the point, the click its direction or its distance.
            bool control = (Modifiers & ModifierKeys.Control) != 0;
            GeoPoint2? fields =
                HeldAt != null && CadPicking.WantsPoint(Session)
                    ? HeldAt(
                        CadPicking
                            .Snap(
                                document,
                                WorkSpace,
                                PointSnap,
                                at,
                                aperture,
                                Session.Prompt.BasePoint,
                                Session.Prompt.SnapFrom
                            )
                            ?.Point
                            ?? at,
                        true
                    )
                    : null;

            // TEXT: a click while a line is typed ends it with the words typed so far, which the point then starts the next line after.
            if (Session != null && Session.IsRunning && Session.Prompt?.TakesPointAtText == true)
            {
                string words = TakeTyped != null ? TakeTyped() : Typed;
                Typed = string.Empty;

                if (!string.IsNullOrWhiteSpace(words))
                {
                    Session.Feed(words);
                }
            }

            if (
                fields.HasValue
                    ? Session.Feed(fields.Value, false, control)
                    : CadPicking.Click(document, WorkSpace, Session, PointSnap, at, aperture, shift, control)
            )
            {
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }

            _snapped = null;
            InvalidateVisual();
        }

        private Point? _cycleListStaticPosition;

        /// <summary>Gets or sets the cursor-relative quadrant for the Selection Cycling list box (<see cref="GlobalSettings.SelectionCyclingQuadrant"/>).</summary>
        public string SelectionCyclingQuadrant { get; set; } = "Top-Right";

        /// <summary>Gets or sets the cursor distance in pixels (0–400) for the Selection Cycling list box (<see cref="GlobalSettings.SelectionCyclingDistance"/>).</summary>
        public int SelectionCyclingDistance { get; set; } = 25;

        /// <summary>Gets or sets whether the Selection Cycling list box opens at a static position (<see cref="GlobalSettings.SelectionCyclingStatic"/>).</summary>
        public bool SelectionCyclingStatic { get; set; }

        /// <summary>Gets or sets whether the Selection Cycling list box shows its "Selection" title bar (<see cref="GlobalSettings.SelectionCyclingTitleBar"/>).</summary>
        public bool SelectionCyclingTitleBar { get; set; } = true;

        /// <summary>
        /// The Selection list of SELECTIONCYCLING 2: a row for each object under the pick, "Line · WALLS", the nearest
        /// first, placed by quadrant/distance or static position and optionally headed by a "Selection" title bar.
        /// </summary>
        private void ShowCycleList(CadDocument document, IReadOnlyList<string> handles, bool shift)
        {
            Point cursorDip = CadWindowPlacer.PointToScreenDip(this, Mouse.GetPosition(this));
            Window owner = Window.GetWindow(this);
            Rect workArea = owner != null ? CadWindowPlacer.MonitorWorkArea(owner) : SystemParameters.WorkArea;
            System.Windows.Controls.ContextMenu menu = BuildCycleMenu(document, handles, shift, cursorDip, workArea);
            menu.PlacementTarget = this;
            menu.IsOpen = true;
        }

        /// <summary>Builds and places the Selection Cycling context menu using the current quadrant, distance, static and title-bar settings.</summary>
        internal System.Windows.Controls.ContextMenu BuildCycleMenu(
            CadDocument document,
            IReadOnlyList<string> handles,
            bool shift,
            Point cursorDip,
            Rect workArea
        )
        {
            var items = new List<CadMenuItemViewModel>();

            foreach (string handle in handles)
            {
                string chosen = handle;
                items.Add(new CadMenuItemViewModel(CadPicking.CycleLabel(document, handle), () =>
                    {
                        CadPicking.Choose(document, Session, chosen, shift);
                        SelectionChanged?.Invoke(this, EventArgs.Empty);
                        InvalidateVisual();
                    }));
            }

            System.Windows.Controls.ContextMenu menu = CadMenus.Make(items);

            // The row under the cursor, or chosen by the arrow keys, highlights its object, as AutoCAD 2021's list does.
            for (int i = 0; i < menu.Items.Count && i < handles.Count; i++)
            {
                if (menu.Items[i] is System.Windows.Controls.MenuItem row)
                {
                    string shown = handles[i];
                    row.MouseEnter += (_, __) => SetHover(shown);
                    row.GotKeyboardFocus += (_, __) => SetHover(shown);
                }
            }

            menu.Closed += (_, __) => ClearPreview();

            if (SelectionCyclingTitleBar)
            {
                var borderFactory = new FrameworkElementFactory(typeof(System.Windows.Controls.Border));
                borderFactory.SetValue(
                    System.Windows.Controls.Border.BackgroundProperty,
                    new SolidColorBrush(Color.FromRgb(0x2E, 0x34, 0x3D))
                );
                borderFactory.SetValue(
                    System.Windows.Controls.Border.BorderBrushProperty,
                    new SolidColorBrush(Color.FromRgb(0x3A, 0x41, 0x4C))
                );
                borderFactory.SetValue(
                    System.Windows.Controls.Border.BorderThicknessProperty,
                    new Thickness(0, 0, 0, 1)
                );
                borderFactory.SetValue(System.Windows.Controls.Border.PaddingProperty, new Thickness(10, 4, 10, 4));
                var presenterFactory = new FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
                presenterFactory.SetValue(System.Windows.Controls.ContentPresenter.ContentSourceProperty, "Header");
                borderFactory.AppendChild(presenterFactory);

                var header = new System.Windows.Controls.MenuItem
                {
                    Tag = "CycleListTitleBar",
                    Focusable = false,
                    IsHitTestVisible = false,
                    StaysOpenOnClick = true,
                    Template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.MenuItem))
                    {
                        VisualTree = borderFactory,
                    },
                    Header = new System.Windows.Controls.TextBlock
                    {
                        Text = CadUiLanguage.Show(CadTexts.Get("ui.canvas.selection")),
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB1)),
                    },
                };
                menu.Items.Insert(0, header);
            }

            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = menu.DesiredSize.Width > 0 ? menu.DesiredSize.Width : 180.0;
            double height =
                menu.DesiredSize.Height > 0
                    ? menu.DesiredSize.Height
                    : handles.Count * 24.0 + (SelectionCyclingTitleBar ? 24.0 : 0.0);
            Point placed = CadWorkspace.PlacePopup(
                cursorDip,
                new Size(width, height),
                workArea,
                SelectionCyclingQuadrant,
                SelectionCyclingDistance,
                SelectionCyclingStatic,
                _cycleListStaticPosition
            );

            if (SelectionCyclingStatic && !_cycleListStaticPosition.HasValue)
            {
                _cycleListStaticPosition = placed;
            }

            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = placed.X;
            menu.VerticalOffset = placed.Y;
            return menu;
        }

        /// <summary>
        /// Turns the lasso being drawn to the next of Window, Crossing and Fence, as Space does in AutoCAD 2021; a fence is the
        /// line drawn, not closed back.
        /// </summary>
        /// <returns>Whether a lasso is being drawn.</returns>
        internal bool CycleLasso()
        {
            if (_lasso == null)
            {
                return false;
            }

            _lassoKind = (CadLassoKind)(((int)LassoKindNow + 1) % 3);
            SayLasso();
            RequestRender();
            InvalidateVisual();
            return true;
        }

        private CadLassoKind LassoKindNow =>
            _lassoKind ?? (CadPicking.SignedArea(_lasso) > 0.0 ? CadLassoKind.Crossing : CadLassoKind.Window);

        // "Window Lasso  Press Spacebar to cycle options", as AutoCAD 2021 writes it.
        private void SayLasso()
        {
            _lassoSaid = true;

            if (Session != null)
            {
                Session.Write(
                    LassoKindNow == CadLassoKind.Window ? CadTexts.Get("ui.canvas.window-lasso")
                    : LassoKindNow == CadLassoKind.Crossing ? CadTexts.Get("ui.canvas.crossing-lasso")
                    : CadTexts.Get("ui.canvas.fence-lasso")
                );
                HistoryWritten?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Arms selection cycling, as Shift+Space does in AutoCAD: each click at one place then takes the next object there.</summary>
        public void ArmCycling() => _cycler.Arm();

        /// <summary>Whether Shift+Space armed selection cycling and nothing disarmed it since.</summary>
        internal bool IsCyclingArmed => _cycler.IsArmed;

        /// <summary>A box ended: its first corner kept in drawing units and shown at <paramref name="a"/>, its second at <paramref name="b"/>.</summary>
        private void SelectBox(GeoPoint2 corner, Point a, Point b, bool remove)
        {
            CadDocument document = Document;
            CadView view = WorkView;

            if (document == null || WorkSpace == null || view == null)
            {
                return;
            }

            BoxRegion(
                view,
                corner,
                a,
                b,
                out DisplayBox box,
                out GeoPoint2 endCorner,
                out bool crossing,
                out List<GeoPoint2> twistedRing
            );

            if (twistedRing != null)
            {
                CadPicking.LassoDone(document, WorkSpace, Session, twistedRing, remove);
                SelectionChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            CadPicking.BoxDone(document, WorkSpace, Session, box, crossing, remove, corner, endCorner);
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ZoomExtents()
        {
            CadDocument document = Document;
            CadView view = View;

            if (document == null || Space == null || view == null)
            {
                return;
            }

            // Through a viewport, its view is fitted to what model space draws, one undo step.
            if (MovesThrough)
            {
                DxfViewport through = Through;
                DisplayBox extents = document.GetDisplay(document.ModelSpace).Bounds;

                if (!extents.IsEmpty)
                {
                    _throughNow = null;
                    CadViewports.Fit(through, extents, out GeoPoint2 center, out double height);
                    Report(document.SetViewportView(through.Handle, center, height, "ZOOM"));
                }

                RequestRender();
                return;
            }

            CommitGesture();
            DisplayBox was = view.VisibleBox;
            view.ZoomTo(CadZoom.Extents(document, Space), CadZoom.ExtentsMarginFraction);
            ViewChanged?.Invoke(this, EventArgs.Empty);
            RequestRender();

            // In real-time pan or zoom the command records the whole session, this move with it.
            if (RealtimeMode == CadRealtimeMode.None)
            {
                Report(document.RecordSpaceView(Space, view, was, "ZOOM", false));
            }
        }

        /// <summary>The viewport of the layout shown that is worked through (MSPACE); null on the paper and in model space.</summary>
        private DxfViewport Through
        {
            get
            {
                CadDocument document = Document;
                return
                    document != null && Space != null && !Space.IsModel && ReferenceEquals(Space, document.CurrentSpace)
                    ? document.ActiveViewport
                    : null;
            }
        }

        /// <summary>
        /// Whether the wheel and the middle button change the view of the viewport worked through: one is, its display not locked
        /// (one VPMAX has maximized counts as not locked).
        /// </summary>
        private bool MovesThrough => Through is DxfViewport through && !Document.IsViewLocked(through);

        /// <summary>The space picks, snaps and grips work in: model space through a viewport, else the space shown.</summary>
        private CadSpace WorkSpace => Through != null ? Document.ModelSpace : Space;

        /// <summary>The view picks, snaps and grips work in: through a viewport, the paper's view in model units; else <see cref="View"/>.</summary>
        private CadView WorkView
        {
            get
            {
                CadView view = View;
                DxfViewport through = Through;

                if (view == null || through == null)
                {
                    return view;
                }

                return _throughNow ?? CadViewports.ModelView(view, through);
            }
        }

        /// <summary>Gets the handle of the viewport worked through, as the canvas shows it; null on the paper. A test reads it.</summary>
        internal string ThroughHandle => Through?.Handle;

        /// <summary>A viewport's frame on the canvas, in device-independent pixels.</summary>
        private Rect FrameOnScreen(DxfViewport viewport)
        {
            double scale = PixelScale;
            GeoPoint3 c = viewport.CenterPoint;
            Point a = ToScreen(View, new GeoPoint2(c.X - viewport.Width / 2.0, c.Y - viewport.Height / 2.0), scale);
            Point b = ToScreen(View, new GeoPoint2(c.X + viewport.Width / 2.0, c.Y + viewport.Height / 2.0), scale);
            return new Rect(a, b);
        }

        /// <summary>
        /// The rings of the outline of a viewport clipped by an entity on the canvas, in device-independent pixels, arcs kept to a
        /// tenth of a pixel, the ring of the entity first and then the holes and other faces of a region; null for a viewport that
        /// is its frame, or with no view to put it in.
        /// </summary>
        private Point[][] OutlineOnScreen(DxfViewport viewport)
        {
            CadView view = View;
            DisplayClip2 clip = view == null ? null : Document.ShownClipOutline(viewport);

            if (clip == null)
            {
                return null;
            }

            double scale = PixelScale;
            IReadOnlyList<double[]> flat = clip.FlattenAll(0.1 * scale / view.PixelsPerUnit);
            var rings = new Point[flat.Count][];

            for (int r = 0; r < rings.Length; r++)
            {
                double[] ring = flat[r];
                rings[r] = new Point[ring.Length / 2];

                for (int i = 0; i < rings[r].Length; i++)
                {
                    rings[r][i] = ToScreen(view, new GeoPoint2(ring[2 * i], ring[2 * i + 1]), scale);
                }
            }

            return rings;
        }

        /// <summary>The frame of a viewport as a shape to clip to: its rectangle, or the outline of the entity that clips it, filled even-odd so that a hole of a region is left out.</summary>
        private System.Windows.Media.Geometry FrameGeometry(DxfViewport viewport)
        {
            Point[][] outline = OutlineOnScreen(viewport);

            if (outline == null || outline[0].Length < 3)
            {
                return new RectangleGeometry(FrameOnScreen(viewport));
            }

            var figures = new List<PathFigure>();

            foreach (Point[] ring in outline)
            {
                if (ring.Length < 3)
                {
                    continue;
                }

                var figure = new PathFigure
                {
                    StartPoint = ring[0],
                    IsClosed = true,
                    IsFilled = true,
                };
                figure.Segments.Add(new PolyLineSegment(ring.Skip(1), true));
                figures.Add(figure);
            }

            return new PathGeometry(figures, FillRule.EvenOdd, Transform.Identity);
        }

        /// <summary>The frame of a viewport as a path of the picture being drawn, in pixels of the picture; null for a rectangle.</summary>
        private SKPath FrameSkPath(DxfViewport viewport, double scale)
        {
            Point[][] outline = OutlineOnScreen(viewport);

            if (outline == null || outline[0].Length < 3)
            {
                return null;
            }

            using (var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd })
            {
                foreach (Point[] ring in outline)
                {
                    if (ring.Length < 3)
                    {
                        continue;
                    }

                    builder.MoveTo((float)(ring[0].X * scale), (float)(ring[0].Y * scale));

                    for (int i = 1; i < ring.Length; i++)
                    {
                        builder.LineTo((float)(ring[i].X * scale), (float)(ring[i].Y * scale));
                    }

                    builder.Close();
                }

                return builder.Detach();
            }
        }

        /// <summary>Clips a picture being drawn to the frame of a viewport: its rectangle, or the outline of the entity that clips it.</summary>
        private void ClipToFrame(SKCanvas canvas, DxfViewport viewport)
        {
            double scale = PixelScale;

            using (SKPath outline = FrameSkPath(viewport, scale))
            {
                if (outline != null)
                {
                    canvas.ClipPath(outline, SKClipOperation.Intersect, true);
                    return;
                }
            }

            Rect frame = FrameOnScreen(viewport);
            canvas.ClipRect(
                new SKRect(
                    (float)(frame.Left * scale),
                    (float)(frame.Top * scale),
                    (float)(frame.Right * scale),
                    (float)(frame.Bottom * scale)
                )
            );
        }

        private bool InsideFrame(DxfViewport viewport, Point p)
        {
            if (View == null)
            {
                return false;
            }

            Point[][] outline = OutlineOnScreen(viewport);

            if (outline == null || outline[0].Length < 3)
            {
                return FrameOnScreen(viewport).Contains(p);
            }

            // Inside an odd number of the rings: a hole of a region is a ring inside the first.
            bool inside = false;

            foreach (Point[] ring in outline)
            {
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                {
                    if (
                        (ring[i].Y > p.Y) != (ring[j].Y > p.Y)
                        && p.X < (ring[j].X - ring[i].X) * (p.Y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X
                    )
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        /// <summary>The viewport of the layout shown whose frame holds a point of the canvas, the one drawn last where frames overlap; null for none.</summary>
        private DxfViewport FrameAt(Point p)
        {
            IReadOnlyList<DxfViewport> all = Document.EnterableViewports;

            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (InsideFrame(all[i], p))
                {
                    return all[i];
                }
            }

            return null;
        }

        /// <summary>
        /// A click of the left button in a layout, as AutoCAD takes it about viewports: on the paper a double click inside a
        /// viewport's frame, on no object of the paper, works through it (MSPACE); through a viewport a click inside another's
        /// frame works through that one, a double click off every frame goes back to the paper (PSPACE), and any other click
        /// off the frame worked through is taken by nothing. False where the click is left to the rest of the canvas.
        /// </summary>
        internal bool ViewportClick(Point p, bool twice)
        {
            CadDocument document = Document;

            if (
                document == null
                || Space == null
                || Space.IsModel
                || View == null
                || !ReferenceEquals(Space, document.CurrentSpace)
            )
            {
                return false;
            }

            DxfViewport through = Through;

            if (through != null)
            {
                if (InsideFrame(through, p))
                {
                    return false;
                }

                if (IsRunning)
                {
                    return true;
                }

                // A viewport VPMAX maximized has no paper to go back to by a click: leaving it would leave the layout half
                // maximized, the others off. VPMIN is the way back.
                if (document.IsViewportMaximized)
                {
                    return true;
                }

                DxfViewport other = FrameAt(p);

                if (other != null)
                {
                    document.EnterViewport(other.Handle);
                }
                else if (twice)
                {
                    document.LeaveViewport();
                }

                return true;
            }

            // The first click of the double click, on nothing, has started the implied window: that is no command running.
            if (!twice || (IsRunning && !Session.IsImpliedWindow))
            {
                return false;
            }

            DxfViewport at = FrameAt(p);

            if (at == null || (ObjectAt(p) is string handle && !(document.FindEntity(handle) is DxfViewport)))
            {
                return false;
            }

            if (Session != null && Session.IsImpliedWindow)
            {
                CancelGesture();
                Session.EndWindow();
            }

            return document.EnterViewport(at.Handle);
        }

        /// <summary>Model space entered through a viewport or left: what follows the cursor and the selection drawn anew.</summary>
        private void OnActiveViewportChanged(object sender, EventArgs e)
        {
            _throughNow = null;
            Options.Hover = null;
            Options.Preview = Array.Empty<string>();
            _snapped = null;
            CancelGesture();
            Cursor = IdleCursor;
            _markedDirty = true;
            RequestRender();
        }

        /// <summary>
        /// Records the view the wheel or the middle button gave the paper, model space or a viewport, which is not recorded yet:
        /// one undo step and one ZOOM Previous entry for the gesture. The canvas does it once the view is still, and before it
        /// draws; a shortcut that undoes or redoes does it first, so that it takes the gesture just made.
        /// </summary>
        internal void CommitView()
        {
            CommitGesture();
            CommitThrough();
        }

        /// <summary>Remembers the part of a space the view shows, before the wheel or the middle button moves it; kept from the first move until the gesture is recorded.</summary>
        private void BeginGesture(CadView view, string name)
        {
            // Real-time pan and zoom is one view change, recorded by the command when it ends, not one for each pause.
            if (_gestureBefore.HasValue || view == null || RealtimeMode != CadRealtimeMode.None)
            {
                return;
            }

            _gestureBefore = view.VisibleBox;
            _gestureSpace = Space;
            _gestureView = view;
            _gestureName = name;
        }

        /// <summary>Records the gesture begun on the paper or in model space, named ZOOM or PAN after the move it began with; a refusal written on the command line.</summary>
        private void CommitGesture()
        {
            if (!_gestureBefore.HasValue)
            {
                return;
            }

            DisplayBox before = _gestureBefore.Value;
            CadSpace space = _gestureSpace;
            CadView view = _gestureView;
            string name = _gestureName;
            _gestureBefore = null;
            _gestureSpace = null;
            _gestureView = null;
            CadDocument document = Document;

            if (document != null && space != null && view != null)
            {
                Report(document.RecordSpaceView(space, view, before, name, true));
            }
        }

        /// <summary>
        /// Writes into the viewport worked through the view the wheel or the middle button gave it, named ZOOM or PAN, one undo
        /// step with the real-time zooms and pans made straight before it; a refusal written on the command line.
        /// </summary>
        private void CommitThrough()
        {
            CadView model = _throughNow;
            _throughNow = null;
            DxfViewport through = Through;
            CadView paper = View;

            if (model == null || through == null || paper == null)
            {
                return;
            }

            CadViewports.ViewOf(paper, model, through, out GeoPoint2 center, out double height);
            Report(Document.SetViewportView(through.Handle, center, height, _throughName ?? "ZOOM", true));
        }

        private void Report(CadEditResult result)
        {
            if (result != null && !result.Succeeded && Session != null)
            {
                Session.Write(result.Message);
                HistoryWritten?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// While the view of a viewport is zoomed or panned and not yet drawn again: the picture inside its frame moved and
        /// scaled with the view, as the whole picture follows a view of the paper.
        /// </summary>
        private void DrawMovedThrough(DrawingContext dc, double scale)
        {
            CadView drawn = _throughDrawn;
            CadView now = _throughNow;
            DxfViewport through = Through;

            if (drawn == null || now == null || through == null)
            {
                return;
            }

            double s = now.PixelsPerUnit / drawn.PixelsPerUnit;
            double tx = now.Width / 2.0 + (drawn.CenterX - now.CenterX) * now.PixelsPerUnit - drawn.Width / 2.0 * s;
            double ty = now.Height / 2.0 - (drawn.CenterY - now.CenterY) * now.PixelsPerUnit - drawn.Height / 2.0 * s;

            // Through a twisted viewport the step between the two centres is the canvas's, turned with the view.
            if (now.Twist != 0.0)
            {
                now.DrawingToPixel(drawn.CenterX, drawn.CenterY, out double cx, out double cy);
                tx = cx - drawn.Width / 2.0 * s;
                ty = cy - drawn.Height / 2.0 * s;
            }
            var moved = new MatrixTransform(s, 0.0, 0.0, s, tx / scale, ty / scale);
            moved.Freeze();
            dc.PushClip(FrameGeometry(through));
            dc.PushTransform(moved);
            dc.DrawImage(_bitmap, new Rect(0, 0, _bitmap.PixelWidth / scale, _bitmap.PixelHeight / scale));
            dc.Pop();
            dc.Pop();
        }

        /// <summary>The frame of the viewport worked through drawn thick, as AutoCAD shows the current viewport, in the ink that shows on the paper.</summary>
        private void DrawActiveFrame(DrawingContext dc)
        {
            DxfViewport through = Through;

            if (through == null)
            {
                return;
            }

            int rgb = RenderOptions.Paper;
            double luminance =
                (0.2126 * ((rgb >> 16) & 0xFF) + 0.7152 * ((rgb >> 8) & 0xFF) + 0.0722 * (rgb & 0xFF)) / 255.0;
            Pen pen = luminance < 0.5 ? ActiveFrameLight : ActiveFrameDark;
            Point[][] outline = OutlineOnScreen(through);

            if (outline == null || outline[0].Length < 3)
            {
                dc.DrawRectangle(null, pen, FrameOnScreen(through));
                return;
            }

            dc.DrawGeometry(null, pen, FrameGeometry(through));
        }

        /// <summary>
        /// Draws entities highlighted over a picture: through a viewport those of model space, inside its frame alone. Given the
        /// picture's pixels, many are drawn by several threads (<see cref="SkiaCanvasRenderer.RenderHighlight"/>).
        /// </summary>
        private void Highlight(
            SKCanvas canvas,
            CadDocument document,
            IReadOnlyCollection<string> handles,
            bool hover,
            SKPixmap pixels = null
        )
        {
            DxfViewport through = Through;

            // The glow of the rollover is as wide on any monitor; a box or lasso dragged previews without it.
            Options.RolloverGlow = RolloverGlow && !_boxing && _lasso == null;
            Options.RolloverScale = (float)VisualTreeHelper.GetDpi(this).DpiScaleX;

            if (through == null)
            {
                _renderer.RenderHighlight(canvas, document, Space, View, RenderOptions, handles, hover, pixels);
                return;
            }

            canvas.Save();
            ClipToFrame(canvas, through);
            _renderer.RenderHighlight(canvas, document, document.ModelSpace, WorkView, RenderOptions, handles, hover);
            canvas.Restore();
        }

        /// <summary>Draws entities faded over the canvas, as <see cref="Highlight"/> draws them highlighted; through a viewport, within its frame.</summary>
        private void Fade(
            SKCanvas canvas,
            CadDocument document,
            IReadOnlyCollection<string> handles,
            double share = FadedShare
        )
        {
            DxfViewport through = Through;

            if (through == null)
            {
                _renderer.RenderFaded(canvas, document, Space, View, RenderOptions, handles, share);
                return;
            }

            _renderer.RenderFadedThrough(
                canvas,
                document,
                Space,
                through,
                View,
                WorkView,
                RenderOptions,
                handles,
                share
            );
        }

        /// <summary>
        /// The share of their own colour the objects outside the working set of a reference edited in place keep: what XFADECTL
        /// leaves, 30 per cent at AutoCAD's 70.
        /// </summary>
        private static double LockedShare(CadDocument document) =>
            1.0 - Math.Max(0, Math.Min(90, document.XFadeControl)) / 100.0;

        /// <summary>
        /// The objects the prompt waiting is about to move away from where they stand, drawn faded there while their copy
        /// follows the cursor, as AutoCAD 2021 draws them: those of a preview that says so (<see cref="CadPreview.FadesOriginals"/>,
        /// SCALE and ROTATE without Copy), and those MOVE drags to its second point. Empty for any other prompt, COPY's and
        /// MIRROR's among them, whose objects stay.
        /// </summary>
        internal IReadOnlyList<string> Faded()
        {
            if (IsDraggingSelection)
            {
                return DraggedHandles;
            }

            CadCommandSession session = Session;
            CadPrompt prompt = session?.Prompt;

            // DRAGMODE other than 2 draws no copies, so the originals stay as they are.
            if (prompt == null || !session.IsRunning || prompt.Drag != null || !session.DragsObjects)
            {
                return Array.Empty<string>();
            }

            if (prompt.Preview != null)
            {
                return prompt.Preview.FadesOriginals ? prompt.Preview.Handles : Array.Empty<string>();
            }

            bool moving =
                !session.IsGripEditing
                && session.Current?.Name == "MOVE"
                && prompt.BasePoint.HasValue
                && CadGhost.Transform(session, prompt.BasePoint.Value).HasValue;
            return moving ? _ghost.Handles : Array.Empty<string>();
        }

        /// <summary>
        /// The grips of the entities of a list of handles, each with the handle of its entity, in the order of the list:
        /// those the canvas draws, and those the tiles of model space draw for the selection. Returns empty when GRIPS is 0
        /// or when GRIPOBJLIMIT is positive and <paramref name="handles"/> exceeds it (AutoCAD 2021 parity); objects on
        /// locked layers yield no grips.
        /// </summary>
        internal static List<KeyValuePair<string, CadGrip>> ShownGrips(
            CadDocument document,
            IReadOnlyList<string> handles,
            double unitsPerPixel = 0.0,
            int gripSize = 5
        )
        {
            var grips = new List<KeyValuePair<string, CadGrip>>();

            if (
                document == null
                || handles == null
                || handles.Count == 0
                || document.Grips == 0
                || (document.GripObjLimit > 0 && handles.Count > document.GripObjLimit)
            )
            {
                return grips;
            }

            for (int i = 0; i < handles.Count; i++)
            {
                DxfEntity entity = document.FindEntity(handles[i]);

                // The frame of an OLE object must be shown for its grips to be, as OLEFRAME says.
                if (entity == null || (entity is DxfOle2Frame && document.OleFrame == 0))
                {
                    continue;
                }

                foreach (CadGrip grip in CadGrips.ShownAt(document, entity, unitsPerPixel, gripSize))
                {
                    grips.Add(new KeyValuePair<string, CadGrip>(handles[i], grip));
                }
            }

            return grips;
        }

        /// <summary>
        /// The first <paramref name="limit"/> handles of <paramref name="handles"/> ordered by
        /// <paramref name="comparer"/> (<see cref="StringComparer.OrdinalIgnoreCase"/> with <see cref="StringComparer.Ordinal"/>
        /// as a full tie-break by default), kept in a bounded max-heap when the collection exceeds the limit so a large
        /// set is neither copied nor sorted whole.
        /// </summary>
        internal static IReadOnlyList<string> FirstHandles(
            IReadOnlyCollection<string> handles,
            int limit = 100,
            IComparer<string> comparer = null
        )
        {
            if (handles == null || handles.Count == 0 || limit <= 0)
            {
                return Array.Empty<string>();
            }

            comparer = comparer ?? HandleComparer.Instance;

            if (handles.Count <= limit)
            {
                var all = new List<string>(handles);
                all.Sort(comparer);
                return all;
            }

            var heap = new string[Math.Min(limit, handles.Count)];
            int count = 0;

            foreach (string handle in handles)
            {
                if (count == limit && comparer.Compare(handle, heap[0]) >= 0)
                {
                    continue;
                }

                if (count < limit)
                {
                    heap[count++] = handle;

                    if (count == limit)
                    {
                        for (int i = (limit >> 1) - 1; i >= 0; i--)
                        {
                            SiftDown(heap, limit, i, comparer);
                        }
                    }
                }
                else
                {
                    heap[0] = handle;
                    SiftDown(heap, limit, 0, comparer);
                }
            }

            if (count == 0)
            {
                return Array.Empty<string>();
            }

            if (count < heap.Length)
            {
                Array.Resize(ref heap, count);
            }

            Array.Sort(heap, comparer);
            return heap;
        }

        /// <summary>
        /// Orders handles by their value: a handle is hex digits with no leading nought, so a shorter one is the smaller, and of
        /// one length the digits decide ("FF" before "100", not after it as text puts it); case does not count, and where two
        /// differ only in case the ordinal order is the full tie-break.
        /// </summary>
        private sealed class NumericHandleOrder : IComparer<string>
        {
            internal static readonly NumericHandleOrder Instance = new NumericHandleOrder();

            public int Compare(string x, string y)
            {
                int cmp = x.Length.CompareTo(y.Length);

                if (cmp != 0)
                {
                    return cmp;
                }

                cmp = StringComparer.OrdinalIgnoreCase.Compare(x, y);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(x, y);
            }
        }

        private sealed class HandleComparer : IComparer<string>
        {
            internal static readonly HandleComparer Instance = new HandleComparer();

            public int Compare(string x, string y)
            {
                int cmp = StringComparer.OrdinalIgnoreCase.Compare(x, y);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(x, y);
            }
        }

        private static void SiftDown(string[] heap, int count, int index, IComparer<string> comparer)
        {
            string value = heap[index];
            int half = count >> 1;

            while (index < half)
            {
                int child = (index << 1) + 1;
                int right = child + 1;

                if (right < count && comparer.Compare(heap[right], heap[child]) > 0)
                {
                    child = right;
                }

                if (comparer.Compare(heap[child], value) <= 0)
                {
                    break;
                }

                heap[index] = heap[child];
                index = child;
            }

            heap[index] = value;
        }

        /// <summary>The grips of the selected entities while no command runs, and the tags of the selected viewports.</summary>
        private void FindGrips()
        {
            _grips.Clear();
            _tags.Clear();
            _gripsVersion++;
            CadDocument document = Document;

            // A grip edit keeps the grips shown, its hot grips among them, as AutoCAD's.
            if (
                document == null
                || WorkSpace == null
                || (IsRunning && !Session.IsGripEditing)
                || document.Selection.Count == 0
            )
            {
                _hotGrip = -1;
                _gripTip = null;
                CloseGripMenu();
                return;
            }

            // The grips of an xline and a ray stand a fixed number of pixels off their base point, as this view shows them.
            CadView shown = WorkView;
            double unit = shown == null || !(shown.PixelsPerUnit > 0.0) ? 0.0 : PixelScale / shown.PixelsPerUnit;

            if (Session != null)
            {
                Session.GripUnitsPerPixel = unit;
                Session.GripSize = _gripSize;
            }

            // AutoCAD 2021: GRIPS = 0 hides all grips; GRIPOBJLIMIT > 0 suppresses all grips when selection count exceeds it;
            // GRIPOBJLIMIT = 0 always shows grips for every selected object.
            int limit = document.GripObjLimit;

            if (document.Grips > 0 && (limit == 0 || document.Selection.Count <= limit))
            {
                IReadOnlyList<string> handles = FirstHandles(document.Selection.Handles, document.Selection.Count);

                foreach (KeyValuePair<string, CadGrip> grip in ShownGrips(document, handles, unit, _gripSize))
                {
                    _grips.Add(new GripAt(grip.Key, grip.Value));
                }
            }

            if (!WorkSpace.IsModel)
            {
                DisplayList2 display = document.GetDisplay(WorkSpace);
                IReadOnlyList<DisplayItem2> items = display.Items;

                if (PickIndex.LookUpByHandle(document.Selection.Count, items.Count))
                {
                    List<string> viewportHandles = null;

                    foreach (string handle in document.Selection.Handles)
                    {
                        if (document.FindEntity(handle) is DxfViewport)
                        {
                            if (viewportHandles == null)
                            {
                                viewportHandles = new List<string>();
                            }

                            viewportHandles.Add(handle);
                        }
                    }

                    if (viewportHandles != null)
                    {
                        List<int> places = document.GetPickIndex(WorkSpace).IndicesOfHandles(viewportHandles);

                        for (int i = 0; i < places.Count; i++)
                        {
                            if (items[places[i]] is DisplayViewport2 viewport)
                            {
                                _tags.Add(new ViewportTag(viewport.Bounds, ScaleText(viewport.Scale)));
                            }
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (
                            items[i] is DisplayViewport2 viewport
                            && viewport.Handle != null
                            && document.Selection.Contains(viewport.Handle)
                        )
                        {
                            _tags.Add(new ViewportTag(viewport.Bounds, ScaleText(viewport.Scale)));
                        }
                    }
                }
            }

            if (_hotGrip >= _grips.Count)
            {
                _hotGrip = -1;
            }

            KeepGripMenuIfSame();

            // The tip reads the values anew, as an edit may have changed them; GRIPTIPS = 0 hides tips.
            _gripTip = _hotGrip >= 0 && document.GripTips != 0 ? GripTip(document, _grips[_hotGrip]) : null;
        }

        private static string ScaleText(double scale)
        {
            if (scale <= 0.0)
            {
                return "VIEWPORT";
            }

            return scale < 1.0
                ? CadTexts.Format("ui.canvas.viewport-1", (1.0 / scale).ToString("0.##", CultureInfo.InvariantCulture))
                : CadTexts.Format("ui.canvas.viewport-1-2", scale.ToString("0.##", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The point an object snap override waiting (END typed or chosen from the Shift+right-click menu) gives a corner of the
        /// implied window, as AutoCAD 2021 snaps the corners of a window like any point; the window itself takes none of the
        /// snaps that are on (<see cref="PointSnap"/>).
        /// </summary>
        /// <param name="at">The corner, in the coordinates of the space.</param>
        /// <param name="snapped">The point the snap found.</param>
        /// <returns>Whether an override is waiting and found one.</returns>
        private bool TryOverride(GeoPoint2 at, out GeoPoint2 snapped)
        {
            snapped = at;
            CadView view = WorkView;

            if (
                Document == null
                || WorkSpace == null
                || view == null
                || Session == null
                || (Snap?.Override ?? CadSnapModes.None) == CadSnapModes.None
            )
            {
                return false;
            }

            CadSnapResult result = CadPicking.Snap(
                Document,
                WorkSpace,
                Snap,
                at,
                AperturePixels * PixelScale / view.PixelsPerUnit,
                null
            );

            if (result == null || result.Kind == CadSnapKind.None)
            {
                return false;
            }

            snapped = result.Point;
            return true;
        }

        private Point ToScreen(CadView view, GeoPoint2 point, double scale) => GripShapes.ToScreen(view, point, scale);

        /// <summary>The point of the drawing under a point of the canvas; the origin with no view.</summary>
        private GeoPoint2 DrawingAt(Point p)
        {
            CadView view = WorkView;

            if (view == null)
            {
                return default;
            }

            double scale = PixelScale;
            view.ScreenToDrawing(p.X * scale, p.Y * scale, out double x, out double y);
            return new GeoPoint2(x, y);
        }

        /// <summary>
        /// Where the canvas shows the first corner of a box now: the corner is kept in drawing units, so that a wheel zoom or a
        /// pan while a box waits for its second click keeps it on the same point of the drawing.
        /// </summary>
        private Point BoxCorner()
        {
            CadView view = WorkView;
            return view == null ? _boxFrom.Value : ToScreen(view, _boxCorner, PixelScale);
        }

        /// <summary>The freehand path of TRIM or EXTEND being dragged, dashed green and open as a fence is drawn.</summary>
        private void DrawPath(DrawingContext dc, CadView view, double scale)
        {
            if (_path.Count < 2)
            {
                return;
            }

            var geometry = new StreamGeometry();

            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(ToScreen(view, _path[0], scale), false, false);

                for (int i = 1; i < _path.Count; i++)
                {
                    context.LineTo(ToScreen(view, _path[i], scale), true, false);
                }
            }

            geometry.Freeze();
            dc.DrawGeometry(null, BoxPen(true), geometry);
        }

        /// <summary>
        /// The lasso being drawn: a window, solid blue, or a crossing, dashed green, closed back to its start; a fence, the
        /// dashed green line drawn.
        /// </summary>
        private void DrawLasso(DrawingContext dc, CadView view, double scale)
        {
            if (_lasso.Count < 2)
            {
                return;
            }

            bool fence = LassoKindNow == CadLassoKind.Fence;
            bool crossing = LassoKindNow != CadLassoKind.Window;
            var geometry = new StreamGeometry();

            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(ToScreen(view, _lasso[0], scale), !fence, !fence);

                for (int i = 1; i < _lasso.Count; i++)
                {
                    context.LineTo(ToScreen(view, _lasso[i], scale), true, false);
                }
            }

            geometry.Freeze();
            dc.DrawGeometry(
                fence ? null
                    : crossing ? CrossingFill
                    : WindowFill,
                BoxPen(crossing),
                geometry
            );
        }

        /// <summary>
        /// The band an option of "Select objects:" draws while it asks its next point (<see cref="CadPrompt.Band"/>), to the
        /// snapped cursor: the box of Window, Crossing and BOX as a box dragged is drawn, solid blue for a window and dashed
        /// green for a crossing; the line of Fence dashed green, not closed; the polygon of WPolygon solid blue and of CPolygon
        /// dashed green, closed back to its first point.
        /// </summary>
        private void DrawBand(DrawingContext dc, CadView view, double scale)
        {
            CadSelectionBand band = Session?.Prompt?.Band;

            // The box of the implied window is the one the canvas drags, drawn once.
            if (band == null || band.Points.Count == 0 || !_cursor.HasValue || _boxFrom.HasValue)
            {
                return;
            }

            GeoPoint2 cursor = _snapped?.Point ?? _cursor.Value;
            GeoPoint2 first = band.Points[0];
            bool crossing;

            switch (band.Kind)
            {
                case CadSelectionBandKind.Window:
                case CadSelectionBandKind.Crossing:
                case CadSelectionBandKind.Box:
                    crossing =
                        band.Kind == CadSelectionBandKind.Crossing
                        || (band.Kind == CadSelectionBandKind.Box && cursor.X < first.X);
                    dc.DrawRectangle(
                        crossing ? CrossingFill : WindowFill,
                        BoxPen(crossing),
                        new Rect(ToScreen(view, first, scale), ToScreen(view, cursor, scale))
                    );
                    return;
            }

            bool closed = band.Kind != CadSelectionBandKind.Fence;
            crossing = band.Kind != CadSelectionBandKind.WindowPolygon;
            var geometry = new StreamGeometry();

            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(ToScreen(view, first, scale), closed, closed);

                for (int i = 1; i < band.Points.Count; i++)
                {
                    context.LineTo(ToScreen(view, band.Points[i], scale), true, false);
                }

                context.LineTo(ToScreen(view, cursor, scale), true, false);
            }

            geometry.Freeze();
            dc.DrawGeometry(closed ? (crossing ? CrossingFill : WindowFill) : null, BoxPen(crossing), geometry);
        }

        /// <summary>The edge of a selection window, lasso or polygon: in the crosshair's colour for the background, solid for a window and dashed for a crossing.</summary>
        private Pen BoxPen(bool crossing)
        {
            int rgb = Space != null ? RenderOptions.BackgroundOf(Space) : Options.Background;
            double luminance =
                (0.2126 * ((rgb >> 16) & 0xFF) + 0.7152 * ((rgb >> 8) & 0xFF) + 0.0722 * (rgb & 0xFF)) / 255.0;
            return luminance < 0.5 ? (crossing ? CrossingPenLight : CrossPenLight)
                : crossing ? CrossingPenDark
                : CrossPenDark;
        }

        /// <summary>
        /// The crosshair at the cursor, as AutoCAD draws it: two lines across a share of the canvas, in the colour that shows on
        /// its background, and the pickbox square at their meeting while no point is asked for and no window or lasso is being
        /// dragged: the cursor of a window being dragged is the cross alone, as AutoCAD's. Over the box of a grip it is drawn with
        /// its centre on the grip's point, as AutoCAD pulls it there.
        /// </summary>
        private void DrawCrosshair(DrawingContext dc)
        {
            if (
                _crosshairPercent <= 0.0
                || !_mouse.HasValue
                || _panFrom.HasValue
                || RealtimeMode != CadRealtimeMode.None
                || (Through is DxfViewport through && !InsideFrame(through, _mouse.Value))
            )
            {
                return;
            }

            int rgb = Space != null ? RenderOptions.BackgroundOf(Space) : Options.Background;
            bool onDark = CanvasOptions.AutomaticCrosshair(rgb) == 0xE6E9ED;
            Pen pen = CrosshairPenOn(rgb);
            Point at = _mouse.Value;

            // Over a grip's box the crosshair is drawn on the grip, as AutoCAD pulls it; the pointer of the system stays put.
            CadView work = WorkView;

            if (work != null)
            {
                double pixel = PixelScale;
                int pulled = GripUnder(work, pixel, at);

                if (pulled >= 0)
                {
                    at = ToScreen(work, _grips[pulled].Grip.Point, pixel);
                }
            }

            // At 100 the lines are infinite, as AutoCAD's: long enough to leave the canvas, turned or not, from any cursor
            // position; the canvas clips them. Below it they are that share of the canvas's larger side long.
            double half =
                _crosshairPercent >= 100.0
                    ? Math.Sqrt(ActualWidth * ActualWidth + ActualHeight * ActualHeight)
                    : _crosshairPercent / 100.0 * Math.Max(ActualWidth, ActualHeight) / 2.0;
            double box = PickboxPixels;
            bool windowing = (_boxing && _boxFrom.HasValue) || _lasso != null;
            bool picking = !CadPicking.WantsPoint(Session) && !windowing;
            double gap = picking ? box : 0.0;

            // The lines run along the axes of the UCS, as AutoCAD's crosshair does; across and up in the world's. Turned by
            // SNAPANG they follow the snap, and with an isometric snap they run on the two axes of its plane.
            Vector along = CrosshairAxis();
            var up = new Vector(along.Y, -along.X);
            CadIsoplane? isoplane = Isoplane;
            Tolerance tolerance = Snap?.Tolerance ?? Tolerance.Default;

            if (isoplane.HasValue || Math.Abs(Math.IEEERemainder(SnapAngle, 2.0 * Math.PI)) > tolerance.EqualAngleRad)
            {
                double axis = Math.Atan2(-along.Y, along.X) + SnapAngle;
                SnapAxes(isoplane, out double first, out double second);
                along = new Vector(Math.Cos(axis + first), -Math.Sin(axis + first));
                up = new Vector(Math.Cos(axis + second), -Math.Sin(axis + second));
            }

            // Through a viewport the lines stop at its frame, as AutoCAD's crosshair shows in the current viewport alone.
            DxfViewport frame = Through;

            if (frame != null)
            {
                dc.PushClip(FrameGeometry(frame));
            }
            dc.DrawLine(pen, at - half * along, at - gap * along);
            dc.DrawLine(pen, at + gap * along, at + half * along);
            dc.DrawLine(pen, at + half * up, at + gap * up);
            dc.DrawLine(pen, at - gap * up, at - half * up);

            if (frame != null)
            {
                dc.Pop();
            }

            if (picking)
            {
                dc.DrawRectangle(null, pen, new Rect(at.X - box, at.Y - box, 2.0 * box, 2.0 * box));
            }
            else if (ApertureBox && !windowing && Snap != null && Snap.IsOn && Snap.Modes != CadSnapModes.None)
            {
                // APBOX: the box a snap is looked for in, a square the size of the aperture, while a point is asked and a snap is on.
                double side = AperturePixels;
                dc.DrawRectangle(null, pen, new Rect(at.X - side, at.Y - side, 2.0 * side, 2.0 * side));
            }

            DrawBadge(dc, at, onDark);
        }

        /// <summary>
        /// AutoCAD's cursor badge, a square 9 pixels across up and to the right of the cursor, its corner 12 pixels right of it
        /// and 21 above: while a box is dragged, edged solid and filled blue for a window, edged dashed round a green middle for
        /// a crossing; while SCALE runs, a square with a smaller one filled in its lower left corner. None otherwise.
        /// </summary>
        private void DrawBadge(DrawingContext dc, Point at, bool light)
        {
            var badge = new Rect(Math.Round(at.X) + 12.5, Math.Round(at.Y) - 20.5, 9.0, 9.0);

            if (_boxing && _boxFrom.HasValue && _lasso == null)
            {
                if (_boxTo.X < BoxCorner().X)
                {
                    dc.DrawRectangle(null, light ? CrossingPenLight : CrossingPenDark, badge);
                    dc.DrawRectangle(BadgeCrossingMiddle, null, new Rect(badge.X + 3.0, badge.Y + 3.0, 3.0, 3.0));
                }
                else
                {
                    dc.DrawRectangle(BadgeWindow, light ? CrossPenLight : CrossPenDark, badge);
                }
            }
            else if (Session?.Current?.Name == "SCALE")
            {
                Pen pen = light ? CrossPenLight : CrossPenDark;
                dc.DrawRectangle(null, pen, badge);
                dc.DrawRectangle(pen.Brush, null, new Rect(badge.X, badge.Bottom - 4.0, 4.0, 4.0));
            }
        }

        /// <summary>
        /// The way the X axis of the UCS runs on the canvas, of unit length: to the right for the world's, Y being down on the
        /// screen; through a twisted viewport turned with its view, as AutoCAD turns the crosshair and the icon there.
        /// </summary>
        private Vector CrosshairAxis()
        {
            CadDocument document = Document;
            CadUcs ucs = document == null || WorkSpace == null ? CadUcs.World : document.Ucs.WorkingOf(WorkSpace);
            double twist = Through?.TwistAngle ?? 0.0;

            if (twist == 0.0)
            {
                return ucs.IsWorld ? new Vector(1.0, 0.0) : new Vector(Math.Cos(ucs.Angle), -Math.Sin(ucs.Angle));
            }

            double angle = (ucs.IsWorld ? 0.0 : ucs.Angle) + twist;
            return new Vector(Math.Cos(angle), -Math.Sin(angle));
        }

        /// <summary>
        /// Where the UCS icon is drawn, in device-independent pixels: the corner its arms leave and the way of its X arm, at the
        /// origin of the UCS where UCSICON ORigin is on and the whole icon fits there, else at the lower left corner, as
        /// AutoCAD places it. False where UCSICON is off. A test reads it.
        /// </summary>
        internal bool TryPlaceUcsIcon(out Point corner, out Vector xArm, out bool atOrigin)
        {
            corner = default;
            atOrigin = false;
            xArm = CrosshairAxis();
            CadDocument document = Document;
            CadView view = WorkView;

            DxfViewport through = Through;

            if (
                document == null
                || Space == null
                || WorkSpace == null
                || view == null
                || !document.Ucs.IconOnOf(Space, through)
            )
            {
                return false;
            }

            // The box the arms and their letters take about the corner.
            var yArm = new Vector(xArm.Y, -xArm.X);
            double armLetter = UcsIconArm + UcsIconLetter;
            double vx1 = xArm.X * armLetter;
            double vy1 = xArm.Y * armLetter;
            double vx2 = yArm.X * armLetter;
            double vy2 = yArm.Y * armLetter;
            double vx3 = (xArm.X + yArm.X) * UcsIconArm;
            double vy3 = (xArm.Y + yArm.Y) * UcsIconArm;
            double pad = UcsIconLetter / 2.0;
            double minX = Math.Min(Math.Min(0.0, vx1), Math.Min(vx2, vx3)) - pad;
            double maxX = Math.Max(Math.Max(0.0, vx1), Math.Max(vx2, vx3)) + pad;
            double minY = Math.Min(Math.Min(0.0, vy1), Math.Min(vy2, vy3)) - pad;
            double maxY = Math.Max(Math.Max(0.0, vy1), Math.Max(vy2, vy3)) + pad;
            CadUcs ucs = document.Ucs.WorkingOf(WorkSpace);

            // In the Block Editor the icon stands at the block's base point, as AutoCAD's.
            CadBlockEditor editor = WorkSpace.IsBlockEditor ? document.BlockEditor : null;

            if (document.Ucs.IconAtOriginOf(Space, through) || editor != null)
            {
                GeoPoint2 at =
                    editor != null
                        ? new GeoPoint2(editor.BasePoint.X, editor.BasePoint.Y)
                        : new GeoPoint2(ucs.Origin.X, ucs.Origin.Y);
                Point origin = ToScreen(view, at, PixelScale);

                if (
                    origin.X + minX >= UcsIconMargin
                    && origin.X + maxX <= ActualWidth - UcsIconMargin
                    && origin.Y + minY >= UcsIconMargin
                    && origin.Y + maxY <= ActualHeight - UcsIconMargin
                )
                {
                    corner = origin;
                    atOrigin = true;
                    return true;
                }
            }

            corner = new Point(UcsIconMargin - minX, ActualHeight - UcsIconMargin - maxY);
            return true;
        }

        /// <summary>
        /// The UCS icon, as AutoCAD's 2D icon: the X and Y arms with their arrows and letters along the axes of the UCS, a small
        /// box at their corner with a + in it where the icon is at the origin, and a W by the Y arm while the UCS is the world;
        /// white on a dark background, dark on a light one.
        /// </summary>
        private void DrawUcsIcon(DrawingContext dc, CadView view, double scale)
        {
            if (!TryPlaceUcsIcon(out Point corner, out Vector xArm, out bool atOrigin))
            {
                return;
            }

            int rgb = RenderOptions.BackgroundOf(Space);
            double luminance =
                (0.2126 * ((rgb >> 16) & 0xFF) + 0.7152 * ((rgb >> 8) & 0xFF) + 0.0722 * (rgb & 0xFF)) / 255.0;
            bool light = luminance < 0.5;
            Brush ink = light ? Brushes.White : Brushes.Black;
            Pen pen = light ? UcsPenLight : UcsPenDark;
            var yArm = new Vector(xArm.Y, -xArm.X);
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            if (_ucsTextX == null || _ucsTextLight != light || _ucsTextDip != dip)
            {
                _ucsTextX = new FormattedText(
                    "X",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    TagFace,
                    11.0,
                    ink,
                    dip
                );
                _ucsTextY = new FormattedText(
                    "Y",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    TagFace,
                    11.0,
                    ink,
                    dip
                );
                _ucsTextW = new FormattedText(
                    "W",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    TagFace,
                    10.0,
                    ink,
                    dip
                );
                _ucsTextLight = light;
                _ucsTextDip = dip;
            }

            if (_ucsBox == null || _ucsGeomCorner != corner || _ucsGeomXArm != xArm)
            {
                _ucsHeadX = BuildUcsHead(corner, xArm);
                _ucsHeadY = BuildUcsHead(corner, yArm);
                var box = new StreamGeometry();

                using (StreamGeometryContext context = box.Open())
                {
                    context.BeginFigure(corner, false, true);
                    context.LineTo(corner + xArm * 8.0, true, false);
                    context.LineTo(corner + (xArm + yArm) * 8.0, true, false);
                    context.LineTo(corner + yArm * 8.0, true, false);
                }

                box.Freeze();
                _ucsBox = box;
                _ucsGeomCorner = corner;
                _ucsGeomXArm = xArm;
            }

            double letterDist = UcsIconArm + UcsIconLetter / 2.0 + 2.0;
            Point tipX = corner + xArm * UcsIconArm;
            dc.DrawLine(pen, corner, tipX - xArm * 8.0);
            dc.DrawGeometry(ink, null, _ucsHeadX);
            Point atX = corner + xArm * letterDist;
            dc.DrawText(_ucsTextX, new Point(atX.X - _ucsTextX.Width / 2.0, atX.Y - _ucsTextX.Height / 2.0));

            Point tipY = corner + yArm * UcsIconArm;
            dc.DrawLine(pen, corner, tipY - yArm * 8.0);
            dc.DrawGeometry(ink, null, _ucsHeadY);
            Point atY = corner + yArm * letterDist;
            dc.DrawText(_ucsTextY, new Point(atY.X - _ucsTextY.Width / 2.0, atY.Y - _ucsTextY.Height / 2.0));

            // The box at the corner, along the arms.
            dc.DrawGeometry(null, pen, _ucsBox);

            if (atOrigin)
            {
                Point middle = corner + (xArm + yArm) * 4.0;
                dc.DrawLine(pen, middle - xArm * 2.5, middle + xArm * 2.5);
                dc.DrawLine(pen, middle - yArm * 2.5, middle + yArm * 2.5);
            }

            if (Document.Ucs.WorkingOf(WorkSpace).IsWorld)
            {
                Point atW = corner + yArm * 20.0 + xArm * 10.0;
                dc.DrawText(_ucsTextW, new Point(atW.X - _ucsTextW.Width / 2.0, atW.Y - _ucsTextW.Height / 2.0));
            }
        }

        private static StreamGeometry BuildUcsHead(Point corner, Vector arm)
        {
            var side = new Vector(-arm.Y, arm.X);
            Point tip = corner + arm * UcsIconArm;
            var head = new StreamGeometry();

            using (StreamGeometryContext context = head.Open())
            {
                context.BeginFigure(tip, true, true);
                context.LineTo(tip - arm * 9.0 + side * 3.5, true, false);
                context.LineTo(tip - arm * 9.0 - side * 3.5, true, false);
            }

            head.Freeze();
            return head;
        }

        /// <summary>Whether a point of the canvas falls in one cell of a table of the space shown, the pick box about it in that cell too, away from its lines.</summary>
        private bool InsideCell(Point p)
        {
            CadView view = WorkView;

            if (Document == null || WorkSpace == null || view == null)
            {
                return false;
            }

            GeoPoint2 at = DrawingAt(p);
            double aperture = PickboxPixels * PixelScale / view.PixelsPerUnit;

            if (!CadTableEditor.TryCellAt(WorkSpace, at, out string handle, out int row, out int column))
            {
                return false;
            }

            foreach (
                GeoPoint2 near in new[]
                {
                    new GeoPoint2(at.X - aperture, at.Y),
                    new GeoPoint2(at.X + aperture, at.Y),
                    new GeoPoint2(at.X, at.Y - aperture),
                    new GeoPoint2(at.X, at.Y + aperture),
                }
            )
            {
                if (
                    !CadTableEditor.TryCellAt(WorkSpace, near, out string other, out int r, out int c)
                    || other != handle
                    || r != row
                    || c != column
                )
                {
                    return false;
                }
            }

            return true;
        }

        private void DrawGrips(DrawingContext dc, CadView view, double scale)
        {
            IReadOnlyList<KeyValuePair<string, int>> sessionHot = Session?.HotGrips;
            Brush gripBrush = GripBrush;
            Brush customGripBrush = CustomGripBrush;
            Brush hotBrush = HotGripBrush;
            Brush hoverBrush = HoverGripBrush;
            Pen contourPen = ContourGripPen;

            for (int i = 0; i < _grips.Count; i++)
            {
                bool clicked =
                    GripShapes.Contains(_hot, _grips[i].Handle, _grips[i].Grip.Index)
                    || GripShapes.Contains(sessionHot, _grips[i].Handle, _grips[i].Grip.Index);

                // What a tool draws for its grip stands in place of the square.
                if (
                    _grips[i]
                        .Grip.Tool?.Picture(Document, scale / view.PixelsPerUnit, _gripSize, i == _hotGrip, clicked) is
                    { } picture
                )
                {
                    DrawLoose(
                        dc,
                        view,
                        scale,
                        picture,
                        view.VisibleBox.Inflate(4.0 * scale / view.PixelsPerUnit),
                        false,
                        null
                    );
                    continue;
                }

                GripShapes.DrawGrip(
                    dc,
                    view,
                    scale,
                    default,
                    _gripSize,
                    _grips[i].Grip,
                    gripBrush,
                    customGripBrush,
                    clicked,
                    i == _hotGrip,
                    hotBrush,
                    hoverBrush,
                    contourPen
                );
            }

            DrawGripMenu(dc);

            // The tip of a custom grip hovered, beside it, as the design shows: the values it drives and the steps they snap to.
            if (
                _gripTip != null
                && (Document == null || Document.GripTips != 0)
                && _hotGrip >= 0
                && _hotGrip < _grips.Count
            )
            {
                Point at = ToScreen(view, _grips[_hotGrip].Grip.Point, scale);
                double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var text = new FormattedText(
                    CadUiLanguage.Show(_gripTip),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    GripTipFace,
                    11.0,
                    GripTipInk,
                    dip
                );
                var box = new Rect(at.X + 14.0, at.Y + 10.0, text.Width + 16.0, text.Height + 6.0);

                // Kept on the canvas: to the left of the grip where it would run off the right.
                if (box.Right > ActualWidth && at.X - 14.0 - box.Width >= 0.0)
                {
                    box.X = at.X - 14.0 - box.Width;
                }

                dc.DrawRoundedRectangle(GripTipFill, GripTipEdge, box, 2.0, 2.0);
                dc.DrawText(text, new Point(box.X + 8.0, box.Y + 3.0));
            }
        }

        /// <summary>The tooltip of an object with a hyperlink, beside the cursor: the words of its link, then "CTRL + click to follow link", as the grip tips are drawn.</summary>
        private void DrawLinkTip(DrawingContext dc)
        {
            if (_linkTip == null)
            {
                return;
            }

            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var text = new FormattedText(
                _linkTip,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                GripTipFace,
                11.0,
                GripTipInk,
                dip
            );
            var box = new Rect(_linkTipAt.X + 16.0, _linkTipAt.Y + 18.0, text.Width + 16.0, text.Height + 6.0);

            // Kept on the canvas: left of the cursor where it would run off the right, above it where it would run off the bottom.
            if (box.Right > ActualWidth && _linkTipAt.X - 16.0 - box.Width >= 0.0)
            {
                box.X = _linkTipAt.X - 16.0 - box.Width;
            }

            if (box.Bottom > ActualHeight && _linkTipAt.Y - 18.0 - box.Height >= 0.0)
            {
                box.Y = _linkTipAt.Y - 18.0 - box.Height;
            }

            dc.DrawRoundedRectangle(GripTipFill, GripTipEdge, box, 2.0, 2.0);
            dc.DrawText(text, new Point(box.X + 8.0, box.Y + 3.0));
        }

        /// <summary>
        /// The tip of a custom grip: each property it drives and its value, a distance to 2 places and an angle in degrees, and
        /// the values of the first's list it snaps to, as "Door width = 900.00 · snaps 800 / 900 / 1000"; null for a grip of
        /// no dynamic block, or one whose properties cannot be read.
        /// </summary>
        private static string GripTip(CadDocument document, GripAt grip)
        {
            // A tool's grip says its own words.
            if (grip.Grip.Tool is { } tool)
            {
                return tool.Tooltip;
            }

            if (grip.Grip.Kind == CadGripKind.TableBreak)
            {
                return CadTexts.Get("ui.canvas.table-breaking");
            }

            if (grip.Grip.Custom == null || !(document?.FindEntity(grip.Handle) is DxfBlockReference insert))
            {
                return null;
            }

            try
            {
                IReadOnlyList<DxfDynamicBlockReferenceProperty> properties =
                    insert.DynamicBlockReferencePropertyCollection;
                var parts = new List<string>();
                string snaps = null;

                foreach (string name in grip.Grip.Custom.PropertyNames)
                {
                    DxfDynamicBlockReferenceProperty property = properties.FirstOrDefault(p => p.PropertyName == name);

                    if (property == null)
                    {
                        continue;
                    }

                    parts.Add(name + " = " + TipText(property, property.Value));
                    object[] allowed = property.GetAllowedValues();

                    if (snaps == null && allowed.Length > 0 && allowed[0] is double)
                    {
                        string values = string.Join(
                            " / ",
                            allowed.Select(v => ((double)v).ToString("0.##", CultureInfo.InvariantCulture))
                        );
                        // Shown before it is joined to the values of the grip, which are the drawing's.
                        snaps = " " + CadUiLanguage.Show(CadTexts.Format("ui.canvas.snaps", values));
                    }
                }

                return parts.Count == 0 ? null : string.Join(", ", parts) + snaps;
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                return null;
            }
        }

        /// <summary>A value of a property as the tip writes it: a distance to 2 places, an angle in degrees, a flip's state by its name.</summary>
        private static string TipText(DxfDynamicBlockReferenceProperty property, object value)
        {
            switch (value)
            {
                case double angle when property.UnitsType == DxfDynamicBlockReferencePropertyUnitsType.Angular:
                    return (angle * 180.0 / Math.PI).ToString("0.##", CultureInfo.InvariantCulture) + "°";
                case double distance:
                    return distance.ToString("0.00", CultureInfo.InvariantCulture);
                case short state when property.StateNames.Count == 2 && (state == 0 || state == 1):
                    return property.StateNames[state];
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        private void DrawTags(DrawingContext dc, CadView view, double scale)
        {
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            foreach (ViewportTag tag in _tags)
            {
                Point corner = ToScreen(view, new GeoPoint2(tag.Frame.MinX, tag.Frame.MaxY), scale);
                var text = new FormattedText(
                    CadUiLanguage.Show(tag.Text),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    TagFace,
                    9.0,
                    TagInk,
                    dip
                );
                var box = new Rect(corner.X, corner.Y - 20.0, text.Width + 12.0, 16.0);
                dc.DrawRoundedRectangle(GripBrush, null, box, 2.0, 2.0);
                dc.DrawText(text, new Point(box.X + 6.0, box.Y + (16.0 - text.Height) / 2.0));
            }
        }

        /// <summary>
        /// Where the rubber band ends with the cursor at a point: at the snap found, an object snap, ortho or polar; at the cursor
        /// with no snap, or without the magnet (AUTOSNAP 4) while an object snap is shown.
        /// </summary>
        private GeoPoint2 BandEnd(GeoPoint2 cursor) =>
            _snapped != null && (Snap == null || Snap.Magnet || !IsObjectSnap(_snapped.Kind)) ? _snapped.Point : cursor;

        /// <summary>While a point prompt waits: the rubber band from the base point to the snapped cursor, the snap's marker and its tip.</summary>
        private void DrawPrompt(DrawingContext dc, CadView view, double scale)
        {
            CadCommandSession session = Session;
            DrawDragged(dc, view, scale);

            // A prompt for a line of text previews the words typed so far, wherever the cursor is.
            if (session?.Prompt?.Kind == CadPromptKind.String && session.Prompt.Preview != null)
            {
                session.Prompt.Preview.Typed = Typed;
                DrawPreview(dc, view, scale, _cursor ?? default(GeoPoint2));
                return;
            }

            // A prompt for objects previews what the object under the cursor would give, as FILLET its arc; a prompt for a
            // keyword what Enter would, as -ARRAY's copies while it asks whether to rotate them.
            if (
                (CadPicking.WantsObjects(session) || session?.Prompt?.Kind == CadPromptKind.Keyword) && _cursor.HasValue
            )
            {
                DrawPreview(dc, view, scale, _cursor.Value);
                return;
            }

            if (!CadPicking.WantsPoint(session) || !_cursor.HasValue)
            {
                return;
            }

            GeoPoint2 target = BandEnd(_cursor.Value);

            // A field of dynamic input that holds a number holds the rubber band and the preview with it.
            target = HeldAt?.Invoke(target, false) ?? target;
            Point to = ToScreen(view, target, scale);
            GeoPoint2? basePoint = session.Prompt.BasePoint;
            DrawGhost(dc, view, scale, target);
            bool band = DrawPreview(dc, view, scale, target);

            // The window or polygon of "Select objects:" is drawn alone, as AutoCAD's: no rubber band inside it. A preview drawn
            // alone, as RECTANG's rectangle, has no rubber band beside it. No prompt marks its base point, as none of AutoCAD's
            // does: SCALE's factor shows the band alone from it.
            if (basePoint.HasValue && session.Prompt.Band == null && band)
            {
                Pen pen = session.Prompt.DashedBand ? DashedRubberPen : RubberPen;

                // A prompt for the opposite corner of a box draws the rectangle the corners make, as AutoCAD's ZOOM Window does.
                if (session.Prompt.AsksCorner)
                {
                    dc.DrawRectangle(null, pen, new Rect(ToScreen(view, basePoint.Value, scale), to));
                }
                else
                {
                    dc.DrawLine(pen, ToScreen(view, basePoint.Value, scale), to);
                }
            }

            DrawTracking(dc, view, scale, Session?.Prompt?.BasePoint);

            if (_snapped != null && (Snap == null || Snap.ShowsMarker))
            {
                DrawMarker(dc, _snapped, ToScreen(view, _snapped.Point, scale));
            }

            string tip = PromptTip;

            if (tip.Length > 0)
            {
                var text = new FormattedText(
                    CadUiLanguage.Show(tip),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    TipFace,
                    10.0,
                    TipInk,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip
                );
                double w = text.Width + 16.0;

                // Beside the cursor, below and to the right; turned to the other side where the canvas ends. With the box of
                // dynamic input below the cursor, the name of the snap goes above it.
                double left = to.X + 16.0 + w > ActualWidth ? to.X - 16.0 - w : to.X + 16.0;
                double top = DynamicInput || to.Y + 14.0 + 22.0 > ActualHeight ? to.Y - 14.0 - 22.0 : to.Y + 14.0;
                var box = new Rect(left, top, w, 22.0);
                dc.DrawRoundedRectangle(TipFill, TipPen, box, 2.0, 2.0);
                dc.DrawText(text, new Point(box.X + 8.0, box.Y + (22.0 - text.Height) / 2.0));
            }
        }

        /// <summary>
        /// The points acquired, as AutoCAD marks them: a small cross, 7 pixels across, a line acquired for Parallel by the
        /// marker of Parallel; and the dotted paths of the snap to its point (an extension, a parallel, tracking lines), polar
        /// tracking's from the base point given.
        /// </summary>
        private void DrawTracking(DrawingContext dc, CadView view, double scale, GeoPoint2? basePoint)
        {
            Pen pen = MarkerPenOf("autotrack");
            ObjectSnap snap = Snap;

            if (snap != null)
            {
                foreach (CadAcquiredPoint acquired in snap.Acquired)
                {
                    Point at = ToScreen(view, acquired.Point, scale);

                    if (acquired.Kind == CadSnapKind.Parallel)
                    {
                        DrawMarker(dc, CadSnapKind.Parallel, at, pen);
                        continue;
                    }

                    dc.DrawLine(pen, new Point(at.X - 3.5, at.Y), new Point(at.X + 3.5, at.Y));
                    dc.DrawLine(pen, new Point(at.X, at.Y - 3.5), new Point(at.X, at.Y + 3.5));
                }
            }

            if (_snapped == null)
            {
                return;
            }

            foreach (IReadOnlyList<GeoPoint2> track in _snapped.Tracks)
            {
                for (int i = 1; i < track.Count; i++)
                {
                    dc.DrawLine(DottedPen(pen), ToScreen(view, track[i - 1], scale), ToScreen(view, track[i], scale));
                }

                // TRACKPATH 0: an object snap tracking path runs on across the whole canvas, both ways from the point acquired and the
                // cursor's, as AutoCAD's does; with TRACKPATH's 1 it stays between them. Only a path that starts at a point acquired:
                // where a tracking path meets the polar path, the leg that starts at the base point is the polar path's, drawn or not
                // by TRACKPATH's 2, and is not run on backwards through the base point.
                if (
                    (TrackPath & 1) == 0
                    && _snapped.Kind == CadSnapKind.Tracking
                    && track.Count >= 2
                    && snap != null
                    && snap.Acquired.Any(a =>
                        (ToScreen(view, a.Point, scale) - ToScreen(view, track[0], scale)).Length < 0.5
                    )
                )
                {
                    Point first = ToScreen(view, track[0], scale);
                    Point last = ToScreen(view, track[track.Count - 1], scale);
                    DrawBeyond(dc, DottedPen(pen), last, last - ToScreen(view, track[track.Count - 2], scale));
                    DrawBeyond(dc, DottedPen(pen), first, first - ToScreen(view, track[1], scale));
                }
            }

            // Polar tracking: the alignment path from the base point through the cursor on to the edge of the view.
            if (_snapped.Kind == CadSnapKind.Polar && basePoint.HasValue && (TrackPath & 2) == 0)
            {
                Point from = ToScreen(view, basePoint.Value, scale);
                Point through = ToScreen(view, _snapped.Point, scale);
                Vector way = through - from;

                if (way.Length > 0.5)
                {
                    way.Normalize();
                    double reach = 2.0 * (ActualWidth + ActualHeight) + (from - new Point()).Length;
                    dc.DrawLine(DottedPen(pen), from, from + way * reach);
                }
            }
        }

        /// <summary>Draws a dotted path on from a point in a direction (a way of the screen, not one of length 1) to the far edge of the canvas; none where the way has no length.</summary>
        private void DrawBeyond(DrawingContext dc, Pen pen, Point from, Vector way)
        {
            if (way.Length <= 0.5)
            {
                return;
            }

            way.Normalize();
            double reach = 2.0 * (ActualWidth + ActualHeight) + (from - new Point()).Length;
            dc.DrawLine(pen, from, from + way * reach);
        }

        /// <summary>The point the prompt waiting marks (<see cref="CadPrompt.Mark"/>), as -ATTEDIT marks the attribute it edits: a cross, 10 pixels across, in the colour of the snap markers.</summary>
        private void DrawMark(DrawingContext dc, CadView view, double scale)
        {
            GeoPoint2? mark = Session?.Prompt?.Mark;

            if (!mark.HasValue)
            {
                return;
            }

            Pen pen = MarkerPen(RenderOptions.Background);
            Point at = ToScreen(view, mark.Value, scale);
            dc.DrawLine(pen, new Point(at.X - 5.0, at.Y - 5.0), new Point(at.X + 5.0, at.Y + 5.0));
            dc.DrawLine(pen, new Point(at.X - 5.0, at.Y + 5.0), new Point(at.X + 5.0, at.Y - 5.0));
        }

        /// <summary>The name a snap's tip says: AutoCAD's for a built-in snap, the snap's own name for one of a plugin.</summary>
        private static string SnapName(CadSnapResult snapped) =>
            snapped.Kind == CadSnapKind.Custom && snapped.CustomSnap != null
                ? snapped.CustomSnap.Name
                : CadSnapMarker.NameOf(snapped.Kind);

        /// <summary>The tip by the cursor, as AutoCAD's dynamic input: the snap's name, the distance and the angle from the base point, the angle counted as the drawing counts angles (from the X axis of the UCS turned by ANGBASE, clockwise with ANGDIR 1).</summary>
        private static string TipText(
            CadSnapResult snapped,
            GeoPoint2? basePoint,
            GeoPoint2 target,
            CadCommandSession session
        )
        {
            string kind = snapped == null ? string.Empty : CadUiLanguage.Show(SnapName(snapped));

            if (!basePoint.HasValue)
            {
                return kind;
            }

            GeoVector2 way = session.Ucs.ToUcs(target - basePoint.Value);
            double degrees = session.CountAngle(Math.Atan2(way.Y, way.X)) * 180.0 / Math.PI;
            string measured =
                way.Length.ToString("0.0", CultureInfo.InvariantCulture)
                + " < "
                + degrees.ToString("0", CultureInfo.InvariantCulture)
                + "°";
            return kind.Length == 0 ? measured : kind + " · " + measured;
        }

        /// <summary>
        /// The marker of a snap over the kept picture, as AutoCAD draws it (<see cref="CadSnapMarker"/>): its shape 9 pixels
        /// across, 1.5 wide, yellow on a dark background and dark on a light one.
        /// </summary>
        private void DrawMarker(DrawingContext dc, CadSnapResult snapped, Point p)
        {
            if (snapped == null)
            {
                return;
            }

            // A plugin's snap draws its own glyph, or the default one where it has none.
            DrawMarker(
                dc,
                snapped.Kind == CadSnapKind.Custom && snapped.CustomSnap != null
                    ? CadSnapMarker.StrokesOf(snapped.CustomSnap)
                    : CadSnapMarker.Strokes(snapped.Kind),
                p,
                MarkerPenOf("autosnap"),
                MarkerSize / 5.0
            );
        }

        /// <summary>Draws a snap kind's marker about a point with a pen, as the canvas and Drafting Settings draw it.</summary>
        internal static void DrawMarker(DrawingContext dc, CadSnapKind kind, Point p, Pen pen) =>
            DrawMarker(dc, CadSnapMarker.Strokes(kind), p, pen);

        /// <summary>Draws strokes in pixels about a point with a pen, each stroke's points <paramref name="scale"/> times as far from it (1 draws them as they are): a snap kind's marker, or the glyph of a plugin's snap.</summary>
        internal static void DrawMarker(
            DrawingContext dc,
            IReadOnlyList<CadMarkerStroke> strokes,
            Point p,
            Pen pen,
            double scale = 1.0
        )
        {
            foreach (CadMarkerStroke stroke in strokes)
            {
                // A plugin's glyph may hold a null stroke or an empty one; there is nothing to draw of it.
                if (stroke == null || stroke.Points.Count == 0)
                {
                    continue;
                }

                var figure = new PathFigure
                {
                    StartPoint = new Point(p.X + stroke.Points[0].X * scale, p.Y + stroke.Points[0].Y * scale),
                    IsClosed = stroke.IsClosed,
                    IsFilled = stroke.IsFilled,
                };

                for (int i = 1; i < stroke.Points.Count; i++)
                {
                    figure.Segments.Add(
                        new LineSegment(
                            new Point(p.X + stroke.Points[i].X * scale, p.Y + stroke.Points[i].Y * scale),
                            true
                        )
                    );
                }

                var geometry = new PathGeometry(new[] { figure });
                geometry.Freeze();
                dc.DrawGeometry(stroke.IsFilled ? pen.Brush : null, stroke.IsDotted ? DottedPen(pen) : pen, geometry);
            }
        }

        /// <summary>The pen of the markers on a background: AutoCAD's yellow on a dark one, dark grey on a light one.</summary>
        internal static Pen MarkerPen(int background)
        {
            int rgb = CadSnapMarker.ColorOn(background);
            return rgb == 0xFFFF00 ? DarkMarkerPen : LightMarkerPen;
        }

        private static Pen DottedPen(Pen pen) =>
            pen == LightMarkerPen ? LightDottedPen
            : pen == DarkMarkerPen ? DarkDottedPen
            : DottedChosen.GetValue(pen, p =>
                Frozen(new Pen(p.Brush, 1.0) { DashStyle = new DashStyle(new[] { 1.0, 2.0 }, 0.0) })
            );

        // The dotted pens of the colours the drawer chose, one for each pen of a colour chosen.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pen, Pen> DottedChosen =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Pen, Pen>();

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<long, Pen> ChosenPens =
            new System.Collections.Concurrent.ConcurrentDictionary<long, Pen>();

        /// <summary>A pen of a colour the drawer chose in Drawing Window Colors, of a width.</summary>
        private static Pen ChosenPen(int rgb, double width) =>
            ChosenPens.GetOrAdd(((long)(rgb & 0xFFFFFF) << 8) | (long)Math.Round(width * 10.0), key =>
                Frozen(new Pen(Solid(rgb & 0xFFFFFF), width))
            );

        /// <summary>The pen of the crosshairs on a background: the colour the drawer chose for the space shown, else light on a dark background and dark on a light one.</summary>
        internal Pen CrosshairPenOn(int background)
        {
            int? chosen = Options.WindowColorOf(Space, "crosshairs");
            return chosen.HasValue ? ChosenPen(chosen.Value, 1.0)
                : CanvasOptions.AutomaticCrosshair(background) == 0xE6E9ED ? CrossPenLight
                : CrossPenDark;
        }

        /// <summary>The pen of the autosnap marker or the tracking vector: the colour chosen for the space shown, else the one that shows on the canvas.</summary>
        internal Pen MarkerPenOf(string element)
        {
            int? chosen = Options.WindowColorOf(Space, element);
            return chosen.HasValue
                ? ChosenPen(chosen.Value, CadSnapMarker.LineWidth)
                : MarkerPen(RenderOptions.Background);
        }

        private void RequestRender()
        {
            if (_disposed || _unloaded || _renderQueued)
            {
                return;
            }

            _renderQueued = true;
            CompositionTarget.Rendering += OnRendering;
        }

        private void StopQueue()
        {
            CompositionTarget.Rendering -= OnRendering;
        }

        private void OnRendering(object sender, EventArgs e)
        {
            StopQueue();

            if (IsSettling)
            {
                // The view is moving: the picture follows it and is drawn once the view is still.
                _renderQueued = false;
                return;
            }

            if (_renderQueued)
            {
                RenderNow();
            }
        }

        /// <summary>
        /// What the kept picture shows: the display list, which the document makes anew when the drawing or its layers
        /// change, and the view, the size, the colours and the grid, written out.
        /// </summary>
        private sealed class SceneKey
        {
            private readonly DisplayList2 _list;
            private readonly string _numbers;

            public SceneKey(DisplayList2 list, string numbers)
            {
                _list = list;
                _numbers = numbers;
            }

            public bool Same(SceneKey other) =>
                other != null
                && ReferenceEquals(_list, other._list)
                && string.Equals(_numbers, other._numbers, StringComparison.Ordinal);
        }

        /// <summary>A grip of a selected entity.</summary>
        private sealed class GripAt
        {
            public GripAt(string handle, CadGrip grip)
            {
                Handle = handle;
                Grip = grip;
            }

            public string Handle { get; }

            public CadGrip Grip { get; }
        }

        /// <summary>The tag over a selected viewport: its frame on the sheet and its scale.</summary>
        private sealed class ViewportTag
        {
            public ViewportTag(DisplayBox frame, string text)
            {
                Frame = frame;
                Text = text;
            }

            public DisplayBox Frame { get; }

            public string Text { get; }
        }
    }
}
