using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The presenter's Global settings (16-settings.md, D13): what applies to the whole app and every drawing on this machine,
    /// kept as JSON in the user's file <see cref="DefaultPath"/>. Every setting has its default in code, so deleting the file
    /// gives the defaults back; a value read that is not valid (a colour that does not read, a pickbox of 500 pixels) falls
    /// back to its default with a Warn in the log, and reading never throws.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The categories of the presenter's dialog are Appearance, Canvas and cursor, Units and rounding, Text and fonts,
    /// Folder preference, Shortcuts, and Save and export. The settings of drawings made from a model
    /// (the preset, sheet, orientation and projection of a new drawing, the model-change check, the DXF layout and opening
    /// the folder after an export, the colour of hidden lines, the decimals of dimensions and the height of view titles)
    /// are kept in the file too, for a host that makes them, though neither that dialog nor the presenter shows or applies
    /// them. A setter refuses a value out of its range, so that the
    /// dialog can say why: a wheel zoom factor of 0.5 is refused, it would zoom out on the wheel turned in.
    /// </para>
    /// <para>
    /// The defaults are AutoCAD's where it has one: a black canvas, white paper, selection and grips #3D9BFF, a pickbox of 5
    /// pixels, a wheel zoom of 1.5 times, the object snaps of OSMODE 4133, AutoCAD's aliases and keys (<see cref="CadShortcuts.Default"/>).
    /// </para>
    /// </remarks>
    public sealed partial class GlobalSettings
    {
        /// <summary>The DXF export layouts, as Drawing defaults names them: layout and viewports, or the sheet in model space (D10).</summary>
        public static readonly IReadOnlyList<string> ExportLayouts = new[]
        {
            "LayoutAndViewports",
            "SheetInModelSpace",
        };

        /// <summary>The formats autosave writes its copy in, as Global settings' Autosave format names them: DXF or DWG.</summary>
        public static readonly IReadOnlyList<string> AutosaveFormats = new[] { "DXF", "DWG" };

        /// <summary>
        /// What a message hidden by its Always perform my current choice does instead of asking: Ask shows it, Yes and No give
        /// that answer at once, as AutoCAD's Hidden Message Settings keep them.
        /// </summary>
        public static readonly IReadOnlyList<string> HiddenMessageChoices = new[] { "Ask", "Yes", "No" };

        /// <summary>The presets of a new drawing.</summary>
        public static readonly IReadOnlyList<string> Presets = new[] { "Part", "Assembly", "General" };

        /// <summary>The sheet sizes of a new drawing.</summary>
        public static readonly IReadOnlyList<string> SheetSizes = new[] { "A0", "A1", "A2", "A3", "A4" };

        /// <summary>The separators of thousands: a space, none, a comma, a point.</summary>
        public static readonly IReadOnlyList<string> ThousandsSeparators = new[] { "Space", "None", "Comma", "Point" };

        /// <summary>The cursor-relative quadrants of Quick Properties and Selection Cycling: Top-Right, Top-Left, Bottom-Right, Bottom-Left.</summary>
        public static readonly IReadOnlyList<string> CursorQuadrants = new[]
        {
            "Top-Right",
            "Top-Left",
            "Bottom-Right",
            "Bottom-Left",
        };

        private const int Format = 1;

        // The file Load could not open, where it could not: Save leaves that file alone while it is there.
        private string _notRead;
        private string _savedJson;

        /// <summary>
        /// Gets the path of the file <see cref="Load"/> could not open (for example, held exclusively by another program or on
        /// an unreachable share), or null when the file was read or did not exist.
        /// </summary>
        public string UnreadPath => _notRead;

        /// <summary>Preserves the unread-file path from <paramref name="other"/> when resetting settings to defaults.</summary>
        internal void KeepUnreadFrom(GlobalSettings other)
        {
            if (_notRead == null && other?._notRead != null)
            {
                _notRead = other._notRead;
            }
        }

        /// <summary>
        /// Gets whether the last call to <see cref="Save"/> was skipped because the file could not be opened when
        /// <see cref="Load"/> read it.
        /// </summary>
        public bool LastSaveSkipped { get; private set; }

        /// <summary>
        /// Raised when <see cref="Save"/> skips writing a file because <see cref="Load"/> could not open it; the argument is
        /// the path left alone.
        /// </summary>
        public event EventHandler<string> SaveSkipped;

        /// <summary>
        /// Gets whether <see cref="Load"/> found the file but its content did not read (not JSON, or cut off): what the settings
        /// hold is then the defaults, not what the user had. A file that could not be opened is not this (see <see cref="Save"/>).
        /// </summary>
        internal bool DidNotParse { get; private set; }

        /// <summary>Gets the copy kept of a file that did not read, or null where none was made (see <see cref="DidNotParse"/>).</summary>
        internal string KeptAsidePath { get; private set; }

        private int _background;
        private int _paper = 0xFFFFFF;
        private int _blockEditor = 0x3B4049;
        private int _visibleLines = 0xFFFFFF;
        private int _hiddenLines = 0x9AA4B1;
        private int _selection = 0x3D9BFF;
        private int _grip = 0x3D9BFF;
        private int _tableIndicator = 0x5B6573;
        private int _gripDynamicColor = 140;
        private double _crosshairPercent = 5.0;
        private int _pickboxPixels = 5;
        private int _gripSize = 5;
        private int _gripMultifunctional = 3;
        private int _selectionPreview = 3;
        private int _defaultLineweight = 25;
        private double _lineweightDisplayScale = 1.0;
        private int _aperturePixels = 10;
        private int _shortcutMenu = 11;
        private int _inputHistoryMode = 15;
        private double _polarAngle = 90.0;
        private int _polarMode;
        private string _polarAddedAngles = string.Empty;
        private double _polarDistance;
        private int _gridStyle;
        private double _wheelZoomFactor = 1.5;
        private string _preset = "Assembly";
        private string _sheetSize = "A2";
        private string _orientation = "Landscape";
        private string _projection = "Third angle"; // not translated: a value the settings file keeps
        private int _coordinateDecimals = 2;
        private int _dimensionDecimals;
        private int _angleDecimals = 1;
        private string _thousands = "Space";
        private string _decimal = "Point";
        private string _uiFont = "Inter";
        private string _drawingFont = "Arial";
        private double _textHeight = 2.5;
        private double _titleTextHeight = 5.0;
        private List<string> _fontFolders = new List<string>(CadFonts.DefaultFolders);
        private string _replacementFont = CadFonts.BuiltInName;
        private string _fontMapFile = string.Empty;
        private List<string> _supportFolders = new List<string>(CadSupportFiles.DefaultFolders);
        private List<string> _lispStartupSuite = new List<string>();
        private List<string> _pythonStartupSuite = new List<string>();
        private List<string> _customizationFiles = new List<string>();
        private SortedDictionary<string, string> _knownApplications = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private List<string> _pluginSnaps = new List<string>();
        private List<string> _pluginSettings = new List<string>();
        private string _appLoadFolder = string.Empty;
        private double _revcloudMinimumArcLength;
        private double _revcloudMaximumArcLength;
        private int _arrayAssociativity = 1;
        private int _layerIsolate = 1;
        private int _plotTransparencyOverride = 1;
        private SortedDictionary<string, string> _lispEnvironment = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private SortedDictionary<string, string> _systemVariables = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private string _pythonPath = string.Empty;
        private string _plotStyleFolder = string.Empty;
        private int _secureLoad = 1;
        private string _trustedPaths = string.Empty;
        private List<string> _alwaysLoaded = new List<string>();
        private List<string> _statusBarItems = new List<string> { "Quick Properties", "Selection Cycling" }; // not translated: a value the settings file keeps
        private SortedDictionary<string, string> _fontSubstitutions = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private int _checkEverySeconds = 30;
        private string _saveFolder = string.Empty;
        private string _templateFolder = string.Empty;
        private string _qnewTemplate = string.Empty;
        private int _autosaveMinutes = 10;
        private string _autosaveFormat = "DXF";
        private string _autosaveFolder = string.Empty;
        private string _exportLayout = "LayoutAndViewports";
        private string _mtextUnsavedChanges = "Ask";
        private string _currentLayerOff = "Ask";
        private int _quickPropertiesMinRows = 3;
        private string _quickPropertiesQuadrant = "Top-Right";
        private int _quickPropertiesDistance = 50;
        private string _selectionCyclingQuadrant = "Top-Right";
        private int _selectionCyclingDistance = 25;
        private SortedDictionary<string, string> _aliases = Copy(CadShortcuts.Default.Aliases);
        private SortedDictionary<string, string> _keys = Copy(CadShortcuts.Default.Keys);

        /// <summary>Gets the file the settings are kept in: %AppData%\OpenCAD2D\settings.json.</summary>
        public static string DefaultPath =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OpenCAD2D",
                "settings.json"
            );

        // ---- Appearance

        /// <summary>Gets the mode: Dark; Light comes later.</summary>
        public string Mode => "Dark";

        /// <summary>Gets or sets the colour of the canvas behind a drawing, 0xRRGGBB: black by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int CanvasBackground
        {
            get => _background;
            set => _background = Colour(value, nameof(CanvasBackground));
        }

        /// <summary>Gets or sets the colour of the paper of a layout: white by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int Paper
        {
            get => _paper;
            set => _paper = Colour(value, nameof(Paper));
        }

        /// <summary>Gets or sets the colour of the canvas behind a block open in the Block Editor (BEDIT): #3B4049 by default, a grey no drawing's canvas is taken for.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int BlockEditorBackground
        {
            get => _blockEditor;
            set => _blockEditor = Colour(value, nameof(BlockEditorBackground));
        }

        /// <summary>Gets or sets the colour of a drawing's visible lines of colour 7 on a dark canvas: white by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int VisibleLines
        {
            get => _visibleLines;
            set => _visibleLines = Colour(value, nameof(VisibleLines));
        }

        /// <summary>Gets or sets the colour of the hidden lines of a model drawing: #9AA4B1 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int HiddenLines
        {
            get => _hiddenLines;
            set => _hiddenLines = Colour(value, nameof(HiddenLines));
        }

        /// <summary>Gets or sets the colour of the objects selected: #3D9BFF by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int Selection
        {
            get => _selection;
            set => _selection = Colour(value, nameof(Selection));
        }

        /// <summary>Gets or sets the colour of the grips: #3D9BFF by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int Grip
        {
            get => _grip;
            set => _grip = Colour(value, nameof(Grip));
        }

        /// <summary>
        /// Gets or sets the fill of the bands of column letters and row numbers drawn round a table while its cells are
        /// selected, as AutoCAD's Table Indicator Color: #5B6573 by default. The letters stay white.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a colour of 0 to 0xFFFFFF.</exception>
        public int TableIndicatorColor
        {
            get => _tableIndicator;
            set => _tableIndicator = Colour(value, nameof(TableIndicatorColor));
        }

        /// <summary>
        /// Gets or sets whether the column letters and row numbers are drawn round a table while its cells are selected, as
        /// AutoCAD's TABLEINDICATOR 1, kept on this machine as AutoCAD keeps it in the registry: on by default, as AutoCAD 2021
        /// starts.
        /// </summary>
        public bool TableIndicator { get; set; } = true;

        /// <summary>
        /// Gets or sets the colour of a dynamic block's custom grips, as AutoCAD's GRIPDYNCOLOR: an index of AutoCAD's colours,
        /// 1 to 255, kept on this machine as AutoCAD keeps it in the registry: 140 by default, as AutoCAD 2021 starts, the
        /// light blue #00BFFF. AutoCAD 2021 took 1 to 255 and wrote no GRIPDYNCOLOR into a drawing (plugin GhDb1).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int GripDynamicColor
        {
            get => _gripDynamicColor;
            set => _gripDynamicColor = (int)Range(value, 1, 255, nameof(GripDynamicColor));
        }

        /// <summary>Gets or sets the size of the crosshair in per cent of the screen, 1 to 100: 5 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double CrosshairPercent
        {
            get => _crosshairPercent;
            set => _crosshairPercent = Range(value, 1.0, 100.0, nameof(CrosshairPercent));
        }

        /// <summary>Gets or sets how far from the cursor a click picks, in pixels, 0 to 50: 5 by default, as AutoCAD's PICKBOX.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int PickboxPixels
        {
            get => _pickboxPixels;
            set => _pickboxPixels = (int)Range(value, 0, 50, nameof(PickboxPixels));
        }

        /// <summary>
        /// Gets or sets the size of the grips, 1 to 255: 5 by default, as AutoCAD's GRIPSIZE. A grip is a square 2 × size + 5
        /// pixels across (15 at the default, 25 at 10), the bar on the middle of a polyline segment 22 by 6 at the default.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int GripSize
        {
            get => _gripSize;
            set => _gripSize = (int)Range(value, 1, 255, nameof(GripSize));
        }

        /// <summary>
        /// Gets or sets which of the ways to the options of a multi-functional grip are on, 0 to 3: 3 by default, as AutoCAD's
        /// GRIPMULTIFUNCTIONAL. Bit 2 shows the hover menu when the cursor rests on the grip; bit 1 is AutoCAD's Ctrl cycling,
        /// which the presenter keeps but does not act on (Ctrl on the first click turns Copy on, as before).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int GripMultifunctional
        {
            get => _gripMultifunctional;
            set => _gripMultifunctional = (int)Range(value, 0, 3, nameof(GripMultifunctional));
        }

        /// <summary>Gets or sets whether the canvas shows its dot grid at start (F7): off by default.</summary>
        public bool Grid { get; set; }

        /// <summary>Gets or sets whether lines are drawn with their lineweights: on by default.</summary>
        public bool ShowLineWeights { get; set; } = true;

        /// <summary>
        /// Gets or sets AutoCAD's TRANSPARENCYDISPLAY: whether the canvas draws the transparency of objects, layers and
        /// viewports; true by default. Saved as <c>appearance.transparencyDisplay</c>.
        /// </summary>
        public bool TransparencyDisplay { get; set; } = true;

        /// <summary>Gets or sets whether the file tabs stand over the canvas (FILETAB). Saved as <c>appearance.fileTabsShown</c>.</summary>
        public bool FileTabsShown { get; set; } = true;

        /// <summary>
        /// Gets or sets how the Start tab sorts the recent drawings: 0 by the date opened, 1 by name, 2 by size. Saved as
        /// <c>appearance.recentSort</c>.
        /// </summary>
        public int RecentSort { get; set; }

        /// <summary>Gets or sets AutoCAD's FILETABPREVIEW: pictures over a file tab, or a list of names. Saved as <c>appearance.fileTabPreview</c>.</summary>
        public bool FileTabPreview { get; set; } = true;

        /// <summary>Gets or sets AutoCAD's STARTMODE: whether the Start tab stands first. Saved as <c>appearance.startTabShown</c>.</summary>
        public bool StartTabShown { get; set; } = true;

        /// <summary>
        /// Gets or sets whether a text too small to read on the canvas is drawn as a solid bar of its colour, as AutoCAD draws it:
        /// on by default, a text under 5 pixels high is a bar the size of its box (at least a pixel each way), so that the lines of
        /// a sheet zoomed out to its extents still show where the words are. Off, a text under 3 pixels high is left out and one of
        /// 3 to 5 pixels is drawn in its letters, which is faster over a drawing of many thousands of texts.
        /// </summary>
        public bool SmallTextAsBars { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the Lineweight Settings dialog lists lineweights in inches, as AutoCAD's LWUNITS 0; false, the
        /// default, lists them in millimetres (LWUNITS 1).
        /// </summary>
        public bool LineweightsInInches { get; set; }

        /// <summary>
        /// Gets or sets the width a lineweight of Default is drawn with, in hundredths of a millimetre, as AutoCAD's LWDEFAULT:
        /// 25 (0.25 mm) by default, one of AutoCAD's 24 widths from 0 to 211.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not one of AutoCAD's lineweights.</exception>
        public int DefaultLineweight
        {
            get => _defaultLineweight;
            set
            {
                if (!Lineweights.Contains(value))
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(DefaultLineweight),
                        value,
                        "Not one of AutoCAD's lineweights."
                    );
                }

                _defaultLineweight = value;
            }
        }

        /// <summary>
        /// Gets or sets how much wider than their printed width lineweights are drawn on screen, 0.5 to 2: 1 by default, the
        /// Adjust Display Scale slider of Lineweight Settings. A 0.50 mm line is about 2 pixels wide at 1 and 4 at 2.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double LineweightDisplayScale
        {
            get => _lineweightDisplayScale;
            set => _lineweightDisplayScale = Range(value, 0.5, 2.0, nameof(LineweightDisplayScale));
        }

        /// <summary>Gets or sets whether the Model and layout tabs are shown (LAYOUTTAB): on by default.</summary>
        public bool ShowLayoutTabs { get; set; } = true;

        /// <summary>Gets or sets whether the Model and layout tabs dock in their own 24-high row above the status bar rather than inline with it: off by default.</summary>
        public bool LayoutTabsAbove { get; set; }

        /// <summary>Gets AutoCAD's 24 lineweights, in hundredths of a millimetre, from 0 to 211.</summary>
        public static IReadOnlyList<int> Lineweights { get; } =
            new[]
            {
                0,
                5,
                9,
                13,
                15,
                18,
                20,
                25,
                30,
                35,
                40,
                50,
                53,
                60,
                70,
                80,
                90,
                100,
                106,
                120,
                140,
                158,
                200,
                211,
            };

        // ---- Canvas and cursor

        /// <summary>Gets or sets how much a notch of the wheel zooms, 1.01 to 4: 1.5 by default; a file that holds another keeps it.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public double WheelZoomFactor
        {
            get => _wheelZoomFactor;
            set => _wheelZoomFactor = Range(value, 1.01, 4.0, nameof(WheelZoomFactor));
        }

        /// <summary>Gets or sets whether the wheel turned forward zooms out and backward zooms in, the other way about: off by default, as AutoCAD's ZOOMWHEEL 0.</summary>
        public bool WheelZoomReversed { get; set; }

        // OSMODE 4133, as AutoCAD's: what a new profile starts with. A settings file keeps the snaps it was written with.
        internal const CadSnapModes NewProfileSnaps =
            CadSnapModes.Endpoint | CadSnapModes.Center | CadSnapModes.Intersection | CadSnapModes.Extension;

        /// <summary>
        /// Gets or sets the object snaps on: Endpoint, Center, Intersection and Extension by default (OSMODE 4133, as a new
        /// AutoCAD profile has them). A settings file that was saved keeps its own.
        /// </summary>
        public CadSnapModes Snaps { get; set; } = NewProfileSnaps;

        /// <summary>
        /// Gets or sets the user's choice for the object snaps plugins add, one entry per keyword, as "CTOP=1" for on and
        /// "BOLT=0" for off; empty by default, and a keyword never chosen starts as the snap's
        /// <see cref="Plugins.CadCustomSnap.IsOnByDefault"/>. Entries of plugins not loaded are kept, so that the choice
        /// is there when the plugin is loaded again. Null sets an empty list. Saved in the settings file.
        /// </summary>
        public List<string> PluginSnaps
        {
            get => _pluginSnaps;
            set => _pluginSnaps = value ?? new List<string>();
        }

        /// <summary>
        /// Gets or sets the values the user gave to the settings plugins declare, one entry per setting as
        /// <c>Circles/textHeight=2.5</c>: the plugin's name as the Load/Unload Applications window shows it, a slash, the
        /// setting's name, an equals sign and the value in the invariant culture (<c>True</c> or <c>False</c> for a yes or no,
        /// the name of a choice). A setting set to its default has no entry, and entries of plugins not loaded are kept, so
        /// that the values are there when the plugin is loaded again. Empty by default; null sets an empty list. Saved in the
        /// settings file.
        /// </summary>
        public List<string> PluginSettings
        {
            get => _pluginSettings;
            set => _pluginSettings = value ?? new List<string>();
        }

        /// <summary>Gets or sets how near the cursor a snap is taken, in pixels, 1 to 50: 10 by default, as AutoCAD's APERTURE.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int AperturePixels
        {
            get => _aperturePixels;
            set => _aperturePixels = (int)Range(value, 1, 50, nameof(AperturePixels));
        }

        /// <summary>
        /// Gets or sets what a right-click on the canvas shows, as AutoCAD's SHORTCUTMENU, kept on this machine as AutoCAD keeps
        /// it in the registry, 0 to 31 as AutoCAD 2021 takes it: 1 the Default menu with nothing selected, 2 the Edit menu with
        /// objects selected, 4 the Command menu whenever a command runs, 8 the Command menu only where the prompt offers
        /// options, 16 a menu only for a right-click held <see cref="ShortcutMenuDuration"/> milliseconds or longer (250 by default), a shorter one Enter. A right-click
        /// no bit gives a menu is Enter. 11 by default, as AutoCAD 2021 starts: Default, Edit, and Command where it has options.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int ShortcutMenu
        {
            get => _shortcutMenu;
            set => _shortcutMenu = (int)Range(value, 0, 31, nameof(ShortcutMenu));
        }

        /// <summary>
        /// Gets or sets what the Recent Input of the Command menu offers, as AutoCAD's INPUTHISTORYMODE, 0 to 15 and 15 by
        /// default, kept on this machine as AutoCAD keeps it in the registry (not in the drawing: a drawing saved with it
        /// set has no such variable in its header): 2 the entries of the prompt's own kind, 4 those from other input, both for
        /// 15; with neither the item is not shown. Bit 1 is said to be the history of the command line and dynamic input and bit 8
        /// markers for the recent points; neither is built, and AutoCAD 2021's menu showed no difference for them.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int InputHistoryMode
        {
            get => _inputHistoryMode;
            set => _inputHistoryMode = (int)Range(value, 0, 15, nameof(InputHistoryMode));
        }

        /// <summary>
        /// Gets or sets the polar tracking increment in degrees, as AutoCAD's POLARANG: nought to 360; 90 by
        /// default, so that POLAR holds the cursor every quarter turn, and 45 every eighth.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not from nought to 360.</exception>
        public double PolarAngle
        {
            get => _polarAngle;
            set =>
                _polarAngle =
                    value >= 0.0 && value <= 360.0
                        ? value
                        : throw new ArgumentOutOfRangeException(
                            nameof(PolarAngle),
                            value,
                            "The polar angle has to be from 0 to 360 degrees."
                        );
        }

        /// <summary>
        /// Gets or sets the bits of AutoCAD's POLARMODE, 0 to 15: 1 polar angles measured from the last segment, 2 object snap
        /// tracking on every polar angle (else level and upright alone), 4 additional polar angles, 8 points acquired only with
        /// Shift held; 0 by default, as AutoCAD's.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int PolarMode
        {
            get => _polarMode;
            set => _polarMode = (int)Range(value, 0, 15, nameof(PolarMode));
        }

        /// <summary>
        /// Gets or sets the additional polar angles, as AutoCAD's POLARADDANG: up to ten angles parted by semicolons, a number
        /// in degrees or an angle with its own mark, "10;33.5;50g", as <see cref="CadUnits.TryAngles"/> reads them; empty, as by
        /// default, for none. They are held while POLARMODE has its bit 4.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not such a list.</exception>
        public string PolarAddedAngles
        {
            get => _polarAddedAngles;
            set =>
                _polarAddedAngles = CadUnits.TryAngles(value, 0, out _)
                    ? (value ?? string.Empty)
                    : throw new ArgumentException(
                        "The additional polar angles are up to ten angles parted by semicolons: " + value + ".",
                        nameof(value)
                    );
        }

        /// <summary>
        /// Gets or sets whether SNAP steps along the polar angles in place of the grid, as AutoCAD's SNAPTYPE 1 (PolarSnap);
        /// off by default, as SNAPTYPE 0 (Grid snap).
        /// </summary>
        public bool PolarSnap { get; set; }

        /// <summary>
        /// Gets or sets the step of PolarSnap in drawing units, as AutoCAD's POLARDIST: nought by default, when the snap X
        /// spacing is the step, as it is for a value below nought, which AutoCAD 2021 keeps as typed (SETVAR POLARDIST -1).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not finite.</exception>
        public double PolarDistance
        {
            get => _polarDistance;
            set => _polarDistance = Range(value, -double.MaxValue, double.MaxValue, nameof(PolarDistance));
        }

        /// <summary>
        /// Gets or sets the bits of AutoCAD's GRIDSTYLE, 0 to 7: the grid drawn as dots in 1 model space, 2 the Block Editor and
        /// 4 the layouts, as lines where its bit is clear; 0 by default, lines everywhere.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int GridStyle
        {
            get => _gridStyle;
            set => _gridStyle = (int)Range(value, 0, 7, nameof(GridStyle));
        }

        /// <summary>
        /// Gets or sets whether SNAP holds the cursor on the snap grid at all times, as AutoCAD's SNAPGRIDLEGACY 1 (SNAP Legacy
        /// Yes): with no point asked too, so that the crosshair and the objects picked go from one grid point to the next; off
        /// by default, as SNAPGRIDLEGACY 0, when SNAP holds the cursor only while a point is asked.
        /// </summary>
        public bool SnapGridLegacy { get; set; }

        /// <summary>Gets or sets whether F3 switches the snaps: on by default.</summary>
        public bool F3TogglesSnaps { get; set; } = true;

        /// <summary>
        /// Gets or sets whether a selection box is dragged, pressed at one corner and let go at the other, as AutoCAD's PICKDRAG
        /// 1. It is the same store as PICKDRAG, which Options' Window selection method also sets: reading it is whether PICKDRAG
        /// is 1, setting it makes PICKDRAG 1, or 2 (a box clicked at one corner and then at the other, a press and drag on
        /// nothing a lasso, as AutoCAD's default). A settings file older than PICKDRAG's merge, which kept a flag of its own,
        /// reads as PICKDRAG 1 where the flag was on and no PICKDRAG was kept.
        /// </summary>
        public bool SelectByDragging
        {
            get => SavedWhole("PICKDRAG", 2) == 1;
            set => _systemVariables["PICKDRAG"] = value ? "1" : "2";
        }

        /// <summary>
        /// Gets or sets when selection preview highlights objects under the cursor or inside a selection box, 0 to 3, as
        /// AutoCAD 2021's SELECTIONPREVIEW (registry variable): bit 1 when no command is active, bit 2 when a command prompts
        /// for object selection, 3 (default) for both, 0 for off.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int SelectionPreview
        {
            get => _selectionPreview;
            set => _selectionPreview = (int)Range(value, 0, 3, nameof(SelectionPreview));
        }

        /// <summary>
        /// Gets or sets whether dynamic input is on (DYN, F12), as AutoCAD's DYNMODE: the prompt of the command running and the
        /// cursor's coordinates, or its distance and angle from the base point, shown beside the cursor. On by default, as in AutoCAD.
        /// </summary>
        public bool DynamicInput { get; set; } = true;

        /// <summary>
        /// Gets or sets whether command prompting and command input are shown near the crosshairs while dynamic input is on,
        /// as AutoCAD's DYNPROMPT (0 or 1): true (1) by default. Saved as <c>canvas.dynamicPrompt</c>.
        /// </summary>
        public bool DynamicPrompt { get; set; } = true;

        /// <summary>
        /// Gets or sets the cursor-relative quadrant where the Quick Properties panel opens when QPLOCATION is 0
        /// (<see cref="CursorQuadrants"/>): <c>Top-Right</c> by default. Saved as <c>panels.quickPropertiesQuadrant</c>.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="CursorQuadrants"/>.</exception>
        public string QuickPropertiesQuadrant
        {
            get => _quickPropertiesQuadrant;
            set => _quickPropertiesQuadrant = OneOf(value, CursorQuadrants, nameof(QuickPropertiesQuadrant));
        }

        /// <summary>
        /// Gets or sets how far from the cursor the Quick Properties panel opens when QPLOCATION is 0, in pixels, 0 to 400:
        /// 50 by default. Saved as <c>panels.quickPropertiesDistance</c>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not from 0 to 400.</exception>
        public int QuickPropertiesDistance
        {
            get => _quickPropertiesDistance;
            set => _quickPropertiesDistance = (int)Range(value, 0, 400, nameof(QuickPropertiesDistance));
        }

        /// <summary>
        /// Gets or sets whether the Quick Properties panel opens collapsed to the first
        /// <see cref="QuickPropertiesMinRows"/> rows with a grip at its bottom and unrolls when the mouse enters it, as
        /// AutoCAD's Drafting Settings › Quick Properties Collapse palette automatically option: true by default. Saved as
        /// <c>panels.quickPropertiesCollapse</c>.
        /// </summary>
        public bool QuickPropertiesCollapse { get; set; } = true;

        /// <summary>
        /// Gets or sets how many rows the Quick Properties panel shows while collapsed (<see cref="QuickPropertiesCollapse"/>),
        /// 1 to 30: 3 by default, as AutoCAD's Drafting Settings › Quick Properties Minimum number of rows. Saved as
        /// <c>panels.quickPropertiesMinRows</c>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not from 1 to 30.</exception>
        public int QuickPropertiesMinRows
        {
            get => _quickPropertiesMinRows;
            set => _quickPropertiesMinRows = (int)Range(value, 1, 30, nameof(QuickPropertiesMinRows));
        }

        /// <summary>
        /// Gets or sets the cursor-relative quadrant where the Selection Cycling list box opens when
        /// <see cref="SelectionCyclingStatic"/> is false (<see cref="CursorQuadrants"/>): <c>Top-Right</c> by default.
        /// Saved as <c>panels.selectionCyclingQuadrant</c>.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="CursorQuadrants"/>.</exception>
        public string SelectionCyclingQuadrant
        {
            get => _selectionCyclingQuadrant;
            set => _selectionCyclingQuadrant = OneOf(value, CursorQuadrants, nameof(SelectionCyclingQuadrant));
        }

        /// <summary>
        /// Gets or sets how far from the cursor the Selection Cycling list box opens when
        /// <see cref="SelectionCyclingStatic"/> is false, in pixels, 0 to 400: 25 by default. Saved as
        /// <c>panels.selectionCyclingDistance</c>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not from 0 to 400.</exception>
        public int SelectionCyclingDistance
        {
            get => _selectionCyclingDistance;
            set => _selectionCyclingDistance = (int)Range(value, 0, 400, nameof(SelectionCyclingDistance));
        }

        /// <summary>
        /// Gets or sets whether the Selection Cycling list box opens at a static position rather than relative to the cursor:
        /// false (cursor-dependent) by default. Saved as <c>panels.selectionCyclingStatic</c>.
        /// </summary>
        public bool SelectionCyclingStatic { get; set; }

        /// <summary>
        /// Gets or sets whether the Selection Cycling list box shows its "Selection" title bar: true by default. Saved as
        /// <c>panels.selectionCyclingTitleBar</c>.
        /// </summary>
        public bool SelectionCyclingTitleBar { get; set; } = true;

        // ---- Drawing defaults (model drawings)

        /// <summary>Gets or sets the preset of a new drawing: Part, Assembly or General; Assembly by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="Presets"/>.</exception>
        public string DefaultPreset
        {
            get => _preset;
            set => _preset = OneOf(value, Presets, nameof(DefaultPreset));
        }

        /// <summary>Gets or sets the sheet of a new drawing: A0 to A4; A2 by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="SheetSizes"/>.</exception>
        public string DefaultSheetSize
        {
            get => _sheetSize;
            set => _sheetSize = OneOf(value, SheetSizes, nameof(DefaultSheetSize));
        }

        /// <summary>Gets or sets which way round the sheet lies: Landscape or Portrait; Landscape by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is neither.</exception>
        public string DefaultOrientation
        {
            get => _orientation;
            set => _orientation = OneOf(value, new[] { "Landscape", "Portrait" }, nameof(DefaultOrientation));
        }

        /// <summary>Gets or sets the projection method (D9): Third angle or First angle; Third angle by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is neither.</exception>
        public string DefaultProjection
        {
            get => _projection;
            set => _projection = OneOf(value, new[] { "Third angle", "First angle" }, nameof(DefaultProjection)); // not translated: a value the settings file keeps
        }

        // ---- Units and rounding

        /// <summary>Gets or sets the decimals of the coordinates the status bar shows, 0 to 8: 2 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int CoordinateDecimals
        {
            get => _coordinateDecimals;
            set => _coordinateDecimals = (int)Range(value, 0, 8, nameof(CoordinateDecimals));
        }

        /// <summary>Gets or sets the decimals of the dimensions of a new model drawing, 0 to 8: 0 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int DimensionDecimals
        {
            get => _dimensionDecimals;
            set => _dimensionDecimals = (int)Range(value, 0, 8, nameof(DimensionDecimals));
        }

        /// <summary>Gets or sets the decimals of angles shown, 0 to 8: 1 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int AngleDecimals
        {
            get => _angleDecimals;
            set => _angleDecimals = (int)Range(value, 0, 8, nameof(AngleDecimals));
        }

        /// <summary>Gets or sets what parts the thousands: Space, None, Comma or Point; Space by default, as "12 345".</summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="ThousandsSeparators"/>, or is the decimal separator.</exception>
        public string ThousandsSeparator
        {
            get => _thousands;
            set
            {
                string v = OneOf(value, ThousandsSeparators, nameof(ThousandsSeparator));
                _thousands =
                    v == _decimal
                        ? throw new ArgumentException(
                            "The thousands cannot be parted by the decimal separator.",
                            nameof(ThousandsSeparator)
                        )
                        : v;
            }
        }

        /// <summary>Gets or sets the decimal separator: Point or Comma; Point by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is neither, or is the thousands separator.</exception>
        public string DecimalSeparator
        {
            get => _decimal;
            set
            {
                string v = OneOf(value, new[] { "Point", "Comma" }, nameof(DecimalSeparator));
                _decimal =
                    v == _thousands
                        ? throw new ArgumentException(
                            "The decimal separator cannot be the thousands separator.",
                            nameof(DecimalSeparator)
                        )
                        : v;
            }
        }

        // ---- Text and fonts

        /// <summary>Gets or sets the font of the app: Inter by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is empty.</exception>
        public string UiFont
        {
            get => _uiFont;
            set => _uiFont = Name(value, nameof(UiFont));
        }

        /// <summary>Gets or sets the font text is drawn in where its style's font is missing and <see cref="ReplacementFont"/> is not found either: Arial by default.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is empty.</exception>
        public string DrawingFont
        {
            get => _drawingFont;
            set => _drawingFont = Name(value, nameof(DrawingFont));
        }

        /// <summary>
        /// Gets or sets the height of the text of a new model drawing on paper, in millimetres: the <c>$TEXTSIZE</c> of a new
        /// drawing made from the built-in metric template, from which TEXT and MTEXT start, and the DIMTXT of its current
        /// dimension style: 2.5 by default. A drawing already open keeps its own TEXTSIZE and DIMTXT.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not above 0 and up to 100.</exception>
        public double TextHeight
        {
            get => _textHeight;
            set => _textHeight = Range(value, 0.1, 100.0, nameof(TextHeight));
        }

        /// <summary>Gets or sets the height of the titles of views on paper, in millimetres: 5 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not above 0 and up to 100.</exception>
        public double TitleTextHeight
        {
            get => _titleTextHeight;
            set => _titleTextHeight = Range(value, 0.1, 100.0, nameof(TitleTextHeight));
        }

        // ---- Fonts

        /// <summary>
        /// Gets or sets the folders the fonts of text styles are looked for in, in order, before the Fonts folder beside
        /// OpenCAD2D.Core.dll (<see cref="CadSupportFolders"/>), as AutoCAD's support file search path: none by default
        /// (<see cref="CadFonts.DefaultFolders"/>), so that an SHX font is read only from the folders the user lists and the one beside the dll, and AutoCAD's Fonts folders are never looked
        /// for; a TrueType file is looked for in the Fonts folder of Windows as well. A list saved before keeps the folders it
        /// holds. Blank entries are left out and a folder given twice is kept once.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the value is null.</exception>
        public IReadOnlyList<string> FontSearchFolders
        {
            get => _fontFolders.AsReadOnly();
            set => _fontFolders = NormalizePaths(value ?? throw new ArgumentNullException(nameof(value)));
        }

        /// <summary>
        /// Gets or sets the font text is drawn in where its style's font is not found, as AutoCAD's FONTALT: an SHX file, a
        /// TrueType file or a typeface, and after a comma the big font a style's big font not found is drawn in
        /// (simplex.shx,gbcbig.shx); by default the presenter's own single-stroke font, OpenCAD2D ISO
        /// (<see cref="CadFonts.BuiltInName"/>). Empty, or a font not found either, draws it in <see cref="DrawingFont"/>. A
        /// settings file that saved exactly ghsimplex or ghsimplex.shx, the name of the built-in font before OpenCAD2D ISO, is
        /// read as opencad2d as it loads; set in code, any value is kept as it is.
        /// </summary>
        public string ReplacementFont
        {
            get => _replacementFont;
            set => _replacementFont = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets the font mapping file, as AutoCAD's FONTMAP: the path of a .fmp file of a line <c>oldfont;newfont</c>
        /// for each font drawn in another, its pairs read into <see cref="FontSubstitutions"/> as the drawings are given their
        /// fonts, a font the table names as well drawn as the table says; empty, the default, for none.
        /// </summary>
        public string FontMapFile
        {
            get => _fontMapFile;
            set => _fontMapFile = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets whether the Missing SHX files dialog is shown once as a drawing opens whose text styles name SHX fonts
        /// not found, as AutoCAD shows it, or whose styles and MTEXTs name TrueType fonts the machine has not (it is then
        /// titled Missing Fonts): on by default; its Do not show again turns it off, and the Fonts section of Global settings
        /// turns it on again. The command line says the missing files in one line either way. Saved as
        /// <c>showMissingShxDialog</c>, the key it has always had.
        /// </summary>
        public bool ShowMissingShxDialog { get; set; } = true;

        /// <summary>
        /// Gets or sets the support file search folders: the user's own folders where linetype files (.lin) and hatch pattern
        /// files (.pat) are looked for, in order, before the Linetypes and Hatches folders beside the dll, as AutoCAD's support path; none by default
        /// (<see cref="CadSupportFiles.DefaultFolders"/>), the presenter's own linetypes and patterns then the only ones, and
        /// AutoCAD's Support folders never looked for. Blank entries are left out and a folder given twice is kept once.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the value is null.</exception>
        public IReadOnlyList<string> SupportSearchFolders
        {
            get => _supportFolders.AsReadOnly();
            set => _supportFolders = NormalizePaths(value ?? throw new ArgumentNullException(nameof(value)));
        }

        /// <summary>
        /// Gets or sets the Startup Suite: the AutoLISP files loaded, in this order, each time a drawing is opened, after
        /// <c>acad.lsp</c> and <c>acaddoc.lsp</c> and before <c>S::STARTUP</c> runs; empty by default. Blank entries are left
        /// out and a file given twice is kept once. Saved in the settings file.
        /// </summary>
        public IReadOnlyList<string> LispStartupSuite
        {
            get => _lispStartupSuite.AsReadOnly();
            set => _lispStartupSuite = NormalizePaths(value ?? Array.Empty<string>());
        }

        /// <summary>
        /// Gets or sets the Python Startup Suite: the Python files loaded, in this order, once when the app starts, after the
        /// <c>.py</c> files of the Pythons folder; full paths, empty by default. Kept apart from <see cref="LispStartupSuite"/>,
        /// which AutoLISP loads. Blank entries are left out and a file given twice is kept once. Saved in the settings file.
        /// </summary>
        public IReadOnlyList<string> PythonStartupSuite
        {
            get => _pythonStartupSuite.AsReadOnly();
            set => _pythonStartupSuite = NormalizePaths(value ?? Array.Empty<string>());
        }

        /// <summary>
        /// Gets or sets the CUIX files CUILOAD loaded and CUIUNLOAD has not taken off, which are loaded again at the next start,
        /// in the order they are shown; full paths, empty by default. Saved in the settings file.
        /// </summary>
        public IReadOnlyList<string> CustomizationFiles
        {
            get => _customizationFiles.AsReadOnly();
            set => _customizationFiles = NormalizePaths(value ?? Array.Empty<string>());
        }

        /// <summary>
        /// Gets the applications Load/Unload Applications (APPLOAD) lists though they are not loaded, as AutoCAD keeps the
        /// History list: the full path of each AutoLISP file or plugin that was loaded, with the commands it last defined
        /// (<c>AA, BB</c>, without <c>c:</c>; empty where it defined none), sorted by path, either case the same. A file the
        /// user takes out of the list with Remove leaves it. Empty by default. Saved in the settings file.
        /// </summary>
        public IReadOnlyDictionary<string, string> KnownApplications => _knownApplications;

        /// <summary>Sets the known applications: a blank path is left out, a path given twice (either case) the last kept; an empty text of commands is kept.</summary>
        /// <param name="entries">The full paths and the commands each last defined.</param>
        /// <exception cref="ArgumentNullException">Thrown when the entries are null.</exception>
        public void SetKnownApplications(IEnumerable<KeyValuePair<string, string>> entries)
        {
            var table = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in entries ?? throw new ArgumentNullException(nameof(entries)))
            {
                if (!string.IsNullOrWhiteSpace(pair.Key))
                {
                    table[pair.Key.Trim()] = pair.Value ?? string.Empty;
                }
            }

            _knownApplications = table;
        }

        /// <summary>
        /// Gets what AutoLISP's <c>setenv</c> and <c>setcfg</c> keep, which AutoCAD keeps in the registry: each name to its text,
        /// the entries of <c>setcfg</c> under <c>cfg:</c> and their path. None by default. Saved in the settings file.
        /// </summary>
        public IReadOnlyDictionary<string, string> LispEnvironment => _lispEnvironment;

        /// <summary>Sets what AutoLISP's <c>setenv</c> and <c>setcfg</c> keep: a blank name is left out, a name given twice the last kept; an empty text is kept, as <c>setcfg</c> keeps one.</summary>
        /// <param name="entries">The names and their texts.</param>
        /// <exception cref="ArgumentNullException">Thrown when the entries are null.</exception>
        public void SetLispEnvironment(IEnumerable<KeyValuePair<string, string>> entries)
        {
            var table = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in entries ?? throw new ArgumentNullException(nameof(entries)))
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value != null)
                {
                    table[pair.Key] = pair.Value;
                }
            }

            _lispEnvironment = table;
        }

        /// <summary>
        /// Gets or sets the folder Load/Unload Applications (APPLOAD) shows first: the one it loaded from last. Empty by
        /// default, which shows the first support folder, or Documents where there is none. Saved in the settings file.
        /// </summary>
        public string AppLoadFolder
        {
            get => _appLoadFolder;
            set => _appLoadFolder = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets the shortest arc of a revision cloud, REVCLOUDMINARCLENGTH, which AutoCAD keeps in the profile between
        /// sessions: a cloud drawn by a routine's command, with the older prompts, offers it as <c>Specify minimum length of arc</c>.
        /// 0 by default, which keeps none. Saved in the settings file.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below nought or not a finite number.</exception>
        public double RevcloudMinimumArcLength
        {
            get => _revcloudMinimumArcLength;
            set => _revcloudMinimumArcLength = Range(value, 0.0, double.MaxValue, nameof(RevcloudMinimumArcLength));
        }

        /// <summary>
        /// Gets or sets the longest arc of a revision cloud, REVCLOUDMAXARCLENGTH, kept between sessions as
        /// <see cref="RevcloudMinimumArcLength"/> is. 0 by default, which keeps none. Saved in the settings file.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below nought or not a finite number.</exception>
        public double RevcloudMaximumArcLength
        {
            get => _revcloudMaximumArcLength;
            set => _revcloudMaximumArcLength = Range(value, 0.0, double.MaxValue, nameof(RevcloudMaximumArcLength));
        }

        /// <summary>
        /// Gets or sets whether ARRAYRECT, ARRAYPOLAR and ARRAYPATH (and ARRAY) create associative arrays by default, as
        /// AutoCAD 2021's ARRAYASSOCIATIVITY (1 associative, 0 separate objects), kept in the user profile between drawings
        /// and sessions. 1 by default. Saved in the settings file.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is neither 0 nor 1.</exception>
        public int ArrayAssociativity
        {
            get => _arrayAssociativity;
            set => _arrayAssociativity = (int)Range(value, 0, 1, nameof(ArrayAssociativity));
        }

        /// <summary>
        /// Gets or sets what LAYISO does to the layers it does not isolate, kept between sessions as AutoCAD keeps it in the
        /// profile (its <c>ISO_Vpfreeze</c> value): 0 turns them off, and in a paper space viewport turns them off as well; 1
        /// turns them off, and in a viewport freezes them there (Viewports=Vpfreeze); 2 locks and fades them. 1 by default,
        /// the setting AutoCAD 2021 shows on a profile that has never changed it. Saved in the settings file.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not 0, 1 or 2.</exception>
        public int LayerIsolate
        {
            get => _layerIsolate;
            set => _layerIsolate = (int)Range(value, 0, 2, nameof(LayerIsolate));
        }

        /// <summary>
        /// Gets or sets whether plotting overrides each layout's Plot transparency setting, as AutoCAD 2021's
        /// PLOTTRANSPARENCYOVERRIDE (0 never, 1 obey the plot setting, 2 always), kept in the user profile between drawings
        /// and sessions. 1 by default. Saved in the settings file.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is outside 0 to 2.</exception>
        public int PlotTransparencyOverride
        {
            get => _plotTransparencyOverride;
            set => _plotTransparencyOverride = (int)Range(value, 0, 2, nameof(PlotTransparencyOverride));
        }

        /// <summary>
        /// Gets or sets the Python the app runs scripts with: the <c>python.exe</c> of a virtual environment or of an
        /// installation, or the folder that holds it. Empty by default, which finds the newest 64-bit CPython 3.11 to 3.15
        /// registered on the machine (PEP 514), and where there is none the Python the setup carries. It takes effect at the
        /// next start of the app once Python has started. Saved in the settings file.
        /// </summary>
        public string PythonPath
        {
            get => _pythonPath;
            set => _pythonPath = value ?? string.Empty;
        }

        /// <summary>
        /// Gets or sets the folder of plot style tables (.ctb and .stb) the Plot and Page Setup dialogs list and a plot reads,
        /// as AutoCAD's Plot Styles folder in its Files options: empty, the default, for the folder the presenter makes
        /// (<see cref="CadPlotStyleFolder.DefaultPath"/>), holding its own tables (<see cref="CadPlotStyleFolder.BuiltIn"/>);
        /// a path to use another folder, the presenter's tables written into it where it lacks them. Kept on this machine.
        /// </summary>
        public string PlotStyleFolder
        {
            get => _plotStyleFolder;
            set => _plotStyleFolder = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets SECURELOAD, what happens to a file of code outside the trusted folders: 0 loads it, 1, the default, asks
        /// with AutoCAD's warning (Always Load, Load Once, Do Not Load) and 2 refuses it. Saved in the settings file; the window
        /// gives it to the <see cref="CadLoadSecurity"/> of its drawings.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not 0, 1 or 2.</exception>
        public int SecureLoad
        {
            get => _secureLoad;
            set =>
                _secureLoad =
                    value >= 0 && value <= 2
                        ? value
                        : throw new ArgumentOutOfRangeException(nameof(value), value, "SECURELOAD is 0, 1 or 2.");
        }

        /// <summary>
        /// Gets or sets TRUSTEDPATHS, the folders trusted for files of code besides the app's own, parted by <c>;</c>, an entry
        /// ending in <c>\...</c> trusting its subfolders too (<see cref="CadLoadSecurity.TrustedPaths"/>). Empty by default;
        /// null is taken as empty. Saved in the settings file.
        /// </summary>
        public string TrustedPaths
        {
            get => _trustedPaths;
            set => _trustedPaths = value ?? string.Empty;
        }

        /// <summary>
        /// Gets or sets LEGACYCODESEARCH: whether a search for a file of code looks in the current and the drawing folder before
        /// the support folders (<see cref="CadLoadSecurity.LegacyCodeSearch"/>). Off by default. Saved in the settings file.
        /// </summary>
        public bool LegacyCodeSearch { get; set; }

        /// <summary>
        /// Gets or sets the files answered Always Load, each the SHA-256 of its bytes in lower-case hexadecimal, a bar and its full
        /// path (<see cref="CadLoadSecurity.AlwaysLoaded"/>); empty by default. Blank entries are left out and an entry given
        /// twice is kept once. Saved in the settings file.
        /// </summary>
        public IReadOnlyList<string> AlwaysLoadedFiles
        {
            get => _alwaysLoaded.AsReadOnly();
            set => _alwaysLoaded = NormalizePaths(value ?? Array.Empty<string>());
        }

        private static List<string> NormalizePaths(IEnumerable<string> values) =>
            values
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        /// <summary>Gets the fonts drawn in others, as AutoCAD's font mapping file gives them: each name to the name it is drawn in (romans.shx to isocp.shx); none by default.</summary>
        public IReadOnlyDictionary<string, string> FontSubstitutions => _fontSubstitutions;

        /// <summary>Sets the fonts drawn in others, each name to the name it is drawn in; a pair of a blank name is left out, a name given twice the last kept.</summary>
        /// <param name="substitutions">The pairs.</param>
        /// <exception cref="ArgumentNullException">Thrown when the pairs are null.</exception>
        public void SetFontSubstitutions(IEnumerable<KeyValuePair<string, string>> substitutions)
        {
            var table = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (
                KeyValuePair<string, string> pair in substitutions
                    ?? throw new ArgumentNullException(nameof(substitutions))
            )
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    table[pair.Key.Trim()] = pair.Value.Trim();
                }
            }

            _fontSubstitutions = table;
        }

        // ---- Data sources (model drawings)

        /// <summary>Gets or sets whether the sources are asked for changes of the model: on by default.</summary>
        public bool CheckForModelChanges { get; set; } = true;

        /// <summary>Gets or sets how often the sources are asked, in seconds, 5 to 3 600: 30 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int CheckEverySeconds
        {
            get => _checkEverySeconds;
            set => _checkEverySeconds = (int)Range(value, 5, 3600, nameof(CheckEverySeconds));
        }

        // ---- Shortcuts

        /// <summary>Gets the aliases, each to a command's name: AutoCAD's by default.</summary>
        public IReadOnlyDictionary<string, string> Aliases => _aliases;

        /// <summary>Gets the keys, each to a command's name or a toggle: AutoCAD's by default.</summary>
        public IReadOnlyDictionary<string, string> Keys => _keys;

        // ---- Save and export

        /// <summary>Gets or sets the folder drawings are saved and exported to; empty, the default, for the user's Documents.</summary>
        public string SaveFolder
        {
            get => _saveFolder;
            set => _saveFolder = (value ?? string.Empty).Trim();
        }

        // ---- Template settings

        /// <summary>
        /// Gets the folder the templates are kept in where <see cref="TemplateFolder"/> names none: the DrawingTemplates folder
        /// beside OpenCAD2D.Core.dll (<see cref="CadSupportKind.DrawingTemplates"/>), where a user puts the drawings saved
        /// as .dwt. The Template folder beside the settings file (%AppData%\OpenCAD2D\Template), where templates
        /// were kept before, is taken in its place only while it holds a template and DrawingTemplates holds none.
        /// </summary>
        public static string DefaultTemplateFolder =>
            ResolveDefaultTemplateFolder(
                CadSupportFolders.Default,
                Path.Combine(Path.GetDirectoryName(DefaultPath), "Template")
            );

        /// <summary>
        /// Gets or sets the folder NEW's Select Template dialog starts in and a template named with no folder is looked for in,
        /// as AutoCAD's Template Settings (TEMPLATEPATH); empty, the default, for <see cref="DefaultTemplateFolder"/>.
        /// </summary>
        public string TemplateFolder
        {
            get => _templateFolder;
            set => _templateFolder = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets the template QNEW starts a new drawing from, as AutoCAD's Default Template File Name for QNEW: a .dwt,
        /// .dwg or .dxf, with its folder or in <see cref="TemplateFolder"/>; empty, the default, for the presenter's own
        /// metric template. A file that is not found is said on the command line and the own template used.
        /// </summary>
        public string QnewTemplate
        {
            get => _qnewTemplate;
            set => _qnewTemplate = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Works out the folder <see cref="DefaultTemplateFolder"/> names: the DrawingTemplates folder beside the program,
        /// except where the Template folder beside the settings file holds a template and DrawingTemplates holds none (a user
        /// who kept templates there before DrawingTemplates came keeps finding them), or where the program has no folder.
        /// </summary>
        /// <param name="roots">The default support folders.</param>
        /// <param name="userFolder">The Template folder beside the settings file.</param>
        /// <returns>The folder.</returns>
        internal static string ResolveDefaultTemplateFolder(CadSupportFolders roots, string userFolder)
        {
            string program = roots.FolderOf(CadSupportKind.DrawingTemplates);

            if (program == null)
            {
                return userFolder;
            }

            return CadTemplate.FindIn(program).Count == 0 && CadTemplate.FindIn(userFolder).Count > 0
                ? userFolder
                : program;
        }

        /// <summary>Gets the folder the templates are looked for in: <see cref="TemplateFolder"/>, or <see cref="DefaultTemplateFolder"/> where it names none.</summary>
        public string EffectiveTemplateFolder => _templateFolder.Length == 0 ? DefaultTemplateFolder : _templateFolder;

        /// <summary>Gets or sets how often a drawing with changes is saved aside, in minutes, 0 (never) to 600 as SAVETIME takes it: 10 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int AutosaveMinutes
        {
            get => _autosaveMinutes;
            set => _autosaveMinutes = (int)Range(value, 0, 600, nameof(AutosaveMinutes));
        }

        /// <summary>
        /// Gets or sets the format of the copy autosave keeps beside a drawing (or in <see cref="EffectiveAutosaveFolder"/> for
        /// an untitled drawing), one of <see cref="AutosaveFormats"/>: DXF, the
        /// default, writes plan.autosave.dxf; DWG writes plan.autosave.dwg with the presenter's DWG writer, in the version the
        /// drawing is saved as, or AutoCAD 2018 for a drawing that was never saved as a DWG. The one copy is written over at
        /// each autosave.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="AutosaveFormats"/>.</exception>
        public string AutosaveFormat
        {
            get => _autosaveFormat;
            set => _autosaveFormat = OneOf(value, AutosaveFormats, nameof(AutosaveFormat));
        }

        /// <summary>
        /// Gets the folder autosave writes copies of untitled drawings to where <see cref="AutosaveFolder"/> names none:
        /// %LocalAppData%\OpenCAD2D\Autosave.
        /// </summary>
        public static string DefaultAutosaveFolder =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "Autosave"
            );

        /// <summary>
        /// Gets or sets the folder autosave writes copies of untitled drawings to, as AutoCAD's SAVEFILEPATH; empty, the
        /// default, for <see cref="DefaultAutosaveFolder"/>.
        /// </summary>
        public string AutosaveFolder
        {
            get => _autosaveFolder;
            set => _autosaveFolder = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets the folder autosave writes copies of untitled drawings to: <see cref="AutosaveFolder"/> when it is a rooted
        /// path, or <see cref="DefaultAutosaveFolder"/> where it is empty, relative or malformed.
        /// </summary>
        public string EffectiveAutosaveFolder => RootedFolder(_autosaveFolder) ?? DefaultAutosaveFolder;

        /// <summary>Returns the full path of a rooted folder, or null when empty, relative or malformed.</summary>
        internal static string RootedFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return null;
            }

            try
            {
                if (!CadSettingsFile.IsFullyQualifiedPath(folder))
                {
                    return null;
                }

                return Path.GetFullPath(folder);
            }
            catch (Exception ex)
                when (ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is PathTooLongException
                    || ex is System.Security.SecurityException
                )
            {
                return null;
            }
        }

        /// <summary>
        /// Gets or sets whether QSAVE, SAVEAS and SAVE keep the file they replace as the .bak of the same name beside it (<c>plan.bak</c>
        /// for <c>plan.dxf</c> and <c>plan.dwg</c>), as AutoCAD's ISAVEBAK does and keeps it for every drawing and session: true by
        /// default; the ISAVEBAK variable sets it, 1 or 0.
        /// </summary>
        public bool SaveBackup { get; set; } = true;

        /// <summary>Gets or sets how a model drawing's DXF is laid out (D10): LayoutAndViewports, the default, or SheetInModelSpace.</summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="ExportLayouts"/>.</exception>
        public string ExportLayout
        {
            get => _exportLayout;
            set => _exportLayout = OneOf(value, ExportLayouts, nameof(ExportLayout));
        }

        /// <summary>Gets or sets whether the folder is opened after an export: off by default.</summary>
        public bool OpenAfterExport { get; set; }

        // ---- Other programs

        /// <summary>
        /// Gets or sets whether other programs on this computer may connect to the app and drive its drawings, as a program
        /// built on OpenCAD2D.Remote does (<see cref="CadRemoteServer"/>): on by default. Switched off, the app
        /// closes its pipe and takes down the file that announces it, and no program finds it; switched on, it opens them
        /// again, with no restart.
        /// </summary>
        public bool AllowRemoteConnections { get; set; } = true;

        // ---- Hidden messages

        /// <summary>
        /// Gets or sets what Esc in the MTEXT editor with changes does, one of <see cref="HiddenMessageChoices"/>: Ask, the
        /// default, shows Multiline Text - Unsaved Changes; Yes saves the changes and No drops them with no question, as
        /// AutoCAD remembers the answer given with Always perform my current choice ticked. Cancel is never remembered.
        /// Setting it back to Ask, or Global settings' Reset to defaults, shows the question again.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="HiddenMessageChoices"/>.</exception>
        public string MTextUnsavedChanges
        {
            get => _mtextUnsavedChanges;
            set => _mtextUnsavedChanges = OneOf(value, HiddenMessageChoices, nameof(MTextUnsavedChanges));
        }

        /// <summary>
        /// Gets or sets what the window does when the current layer is turned off in the Layer manager or by the light bulb of
        /// the Layer box, one of <see cref="HiddenMessageChoices"/>: Ask, the default, shows Layer - Current Layer Off; Yes turns
        /// the current layer off and No keeps it on with no question, as AutoCAD remembers the answer given with Always perform
        /// my current choice ticked. Closing the question is never remembered. Setting it back to Ask, or Global settings' Reset
        /// to defaults, shows the question again.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is not one of <see cref="HiddenMessageChoices"/>.</exception>
        public string CurrentLayerOff
        {
            get => _currentLayerOff;
            set => _currentLayerOff = OneOf(value, HiddenMessageChoices, nameof(CurrentLayerOff));
        }

        /// <summary>
        /// Sets the aliases and keys: each alias and key to a command's name, letters of either case the same. A key given to
        /// two commands is kept, and said by <see cref="ShortcutConflicts"/>.
        /// </summary>
        /// <param name="aliases">The aliases.</param>
        /// <param name="keys">The keys.</param>
        /// <exception cref="ArgumentNullException">Thrown when either is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an alias or key, or its command, is empty.</exception>
        public void SetShortcuts(
            IEnumerable<KeyValuePair<string, string>> aliases,
            IEnumerable<KeyValuePair<string, string>> keys
        )
        {
            var shortcuts = new CadShortcuts(
                aliases ?? throw new ArgumentNullException(nameof(aliases)),
                keys ?? throw new ArgumentNullException(nameof(keys))
            );
            _aliases = Copy(shortcuts.Aliases);
            _keys = Copy(shortcuts.Keys);
        }

        /// <summary>Gets the aliases and keys as the command line takes them.</summary>
        /// <returns>The shortcuts.</returns>
        public CadShortcuts ToShortcuts() => new CadShortcuts(_aliases, _keys);

        /// <summary>
        /// Gets the fonts a document's text is drawn in, as the font settings give them: the pairs of <see cref="FontMapFile"/>
        /// read into <see cref="FontSubstitutions"/>, a font the table names as well drawn as the table says.
        /// </summary>
        /// <param name="familyExists">Whether the canvas has a TrueType typeface of a name; null to take every typeface as there.</param>
        /// <returns>The fonts.</returns>
        public CadFonts ToFonts(Func<string, bool> familyExists = null) =>
            new CadFonts(
                _fontFolders,
                _replacementFont,
                CadFonts.ReadFontMap(_fontMapFile).Concat(_fontSubstitutions),
                familyExists
            );

        /// <summary>
        /// Says the shortcuts that clash: an alias that is a command's own name of another command, written "DU is the name of
        /// the command DU"; none where nothing clashes. Keys cannot clash here, a key reaching one command; the dialog says where
        /// two rows ask for one key.
        /// </summary>
        /// <param name="commandNames">The names of the commands known.</param>
        /// <returns>A line per clash, in ordinal order.</returns>
        public IReadOnlyList<string> ShortcutConflicts(IEnumerable<string> commandNames)
        {
            var names = new HashSet<string>(
                commandNames ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase
            );
            return _aliases
                .Where(a => names.Contains(a.Key) && !string.Equals(a.Key, a.Value, StringComparison.OrdinalIgnoreCase))
                .Select(a =>
                    CadTexts.Format("cmd.global-settings.the-alias-is-the-name-of", a.Key, a.Key.ToUpperInvariant())
                )
                .ToList();
        }

        /// <summary>
        /// Gets or sets the names of status bar items hidden via the Customization menu (sorted): Quick Properties and Selection
        /// Cycling start hidden by default, while LineWeight and the rest start shown. Transparency is hidden until asked for,
        /// and is then listed the other way round, as "+Transparency": so a list saved before it was there leaves it hidden.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the value is null.</exception>
        public IReadOnlyList<string> StatusBarItems
        {
            get => _statusBarItems;
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                var unique = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (string name in value)
                {
                    string trimmed = (name ?? string.Empty).Trim();

                    if (trimmed.Length > 0 && !unique.ContainsKey(trimmed))
                    {
                        unique[trimmed] = trimmed;
                    }
                }

                List<string> sorted = unique.Values.ToList();
                sorted.Sort(
                    (a, b) =>
                    {
                        int c = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                        return c != 0 ? c : StringComparer.Ordinal.Compare(a, b);
                    }
                );
                _statusBarItems = sorted;
            }
        }

        /// <summary>Registry-stored system variables kept across sessions (by uppercase variable name and invariant text value).</summary>
        internal SortedDictionary<string, string> SavedVariables => _systemVariables;

        internal void SetSavedVariables(IEnumerable<KeyValuePair<string, string>> values)
        {
            _systemVariables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (values == null)
            {
                return;
            }

            foreach (KeyValuePair<string, string> pair in values)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value != null)
                {
                    _systemVariables[pair.Key.Trim().ToUpperInvariant()] = pair.Value;
                }
            }
        }

        /// <summary>Makes a copy that shares nothing with these settings.</summary>
        /// <returns>The copy.</returns>
        public GlobalSettings Clone()
        {
            var copy = (GlobalSettings)MemberwiseClone();
            copy.SaveSkipped = null;
            copy.LastSaveSkipped = false;
            copy._fontFolders = new List<string>(_fontFolders);
            copy._supportFolders = new List<string>(_supportFolders);
            copy._lispStartupSuite = new List<string>(_lispStartupSuite);
            copy._pythonStartupSuite = new List<string>(_pythonStartupSuite);
            copy._customizationFiles = new List<string>(_customizationFiles);
            copy._knownApplications = Copy(_knownApplications);
            copy._alwaysLoaded = new List<string>(_alwaysLoaded);
            copy._statusBarItems = new List<string>(_statusBarItems);
            copy._pluginSnaps = new List<string>(_pluginSnaps);
            copy._pluginSettings = new List<string>(_pluginSettings);
            copy._fontSubstitutions = Copy(_fontSubstitutions);
            copy._lispEnvironment = Copy(_lispEnvironment);
            copy._systemVariables = Copy(_systemVariables);
            CopyOptionsTo(copy);
            CopyPalettesTo(copy);
            copy._openPalettes = new List<string>(_openPalettes);
            copy._aliases = Copy(_aliases);
            copy._keys = Copy(_keys);
            CopyRecordsInto(copy);
            return copy;
        }

        /// <summary>Formats a number as the units say: decimals, the thousands parted, the decimal separator: 12 345.68.</summary>
        /// <param name="value">The number.</param>
        /// <param name="decimals">The decimals.</param>
        /// <returns>The text.</returns>
        public string FormatNumber(double value, int decimals)
        {
            var format = new NumberFormatInfo
            {
                NumberGroupSeparator =
                    _thousands == "Space" ? " "
                    : _thousands == "Comma" ? ","
                    : _thousands == "Point" ? "."
                    : string.Empty,
                NumberDecimalSeparator = _decimal == "Comma" ? "," : ".",
            };
            return value.ToString("#,0" + (decimals > 0 ? "." + new string('0', decimals) : string.Empty), format);
        }

        /// <summary>
        /// Reads settings from a JSON file, never throwing: no file gives the defaults; a file that does not read gives the
        /// defaults, said once in the log and, where the content is what is wrong (still so after three more reads 150 ms apart:
        /// another program may be writing it), kept beside the file as <c>.bad</c>; a file that cannot be opened (held by another
        /// program, on a share that is away) gives the defaults too, and <see cref="Save"/> leaves it alone while it is there; each value that is missing keeps its default, and each that is not valid falls back
        /// to its default with a Warn naming it.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The settings.</returns>
        public static GlobalSettings Load(string path) => LoadWithRetry(path, null);

        internal static GlobalSettings LoadWithRetry(string path, Action onRetry)
        {
            var settings = new GlobalSettings();
            string target = string.IsNullOrEmpty(path) ? null : CadSettingsFile.LongIfNeeded(path);

            if (target == null || !File.Exists(target))
            {
                settings.IsFirstStart = target != null;
                settings._savedJson = settings.ToJson();
                return settings;
            }

            JsonObject root;

            try
            {
                // A file cut short may be one another program is writing over: read again before it is given up.
                root = CadSettingsFile.ReadWithRetry(
                    () => ParseJsonObject(File.ReadAllBytes(target)),
                    onRetry,
                    e => e is FormatException || e is ArgumentException || e is InvalidOperationException
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is FormatException
                    || exception is ArgumentException
                    || exception is InvalidOperationException
                )
            {
                GeometryHelperLog.Warn("GlobalSettings: " + path + " does not read; the defaults are used.", exception);
                string aside = CadSettingsFile.KeepAside(path);

                // A file that could not be opened (held by another program, on a share that is away) was not read at all: a copy of
                // it may not be made either, and the next save must not put the defaults over it.
                if (exception is IOException || exception is UnauthorizedAccessException)
                {
                    settings._notRead = path;
                }
                else
                {
                    settings.DidNotParse = true;
                    settings.KeptAsidePath = aside;

                    // The defaults are what a change is told from: the file may be good again when the first save comes, and
                    // only what was changed since goes into it.
                    settings._savedJson = settings.ToJson();
                }

                return settings;
            }

            new Reader(root, path, settings).ReadAll();
            settings._savedJson = settings.ToJson();
            return settings;
        }

        /// <summary>Reads settings from a JSON text string, reusing <see cref="Reader"/>.</summary>
        internal static GlobalSettings FromJson(string json, string path = "")
        {
            var settings = new GlobalSettings();
            JsonObject root = ParseJsonObject(new UTF8Encoding(false).GetBytes(json ?? string.Empty));
            new Reader(root, path ?? string.Empty, settings).ReadAll();
            settings._savedJson = settings.ToJson();
            return settings;
        }

        internal static JsonObject ParseJsonObject(byte[] bytes)
        {
            if (!CadSettingsFile.IsWhole(bytes))
            {
                throw new FormatException(CadTexts.Get("cmd.global-settings.the-file-ends-before-its-objects"));
            }

            string text = CadSettingsFile.DecodeText(bytes);

            if (!(RemoteJson.Parse(text) is JsonObject root))
            {
                throw new FormatException(CadTexts.Get("cmd.global-settings.the-settings-file-root-must-be"));
            }

            return root;
        }

        /// <summary>
        /// Writes the settings to a JSON file, the folder made where it is missing; LF line ends, two spaces of indent. Nothing is
        /// written (and a warning is logged) to the file <see cref="Load"/> could not open, while that file is there: the settings
        /// are its defaults, not what it holds.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written.</exception>
        public void Save(string path) => SaveCore(path, "saved to", () => // not translated: a value the settings file keeps
            {
                string json = ToJson();
                CadSettingsFile.Write(path, json, new UTF8Encoding(false));
                _savedJson = json;
            });

        /// <summary>
        /// Saves what changed since this instance was last loaded or saved: acquires the settings file lock, reads the current
        /// file on disk, applies only those changes to it and writes it back, so that what another running copy saved stays. A
        /// value is merged by itself, a section key by key (the counts of <c>commandUses</c> added up), a list entry by entry,
        /// and a list of what was used last keeps the newest first: with LINE used in one copy and CIRCLE then saved by another,
        /// Recent Commands holds CIRCLE, LINE. A key the file has that this version does not know, one a newer version wrote, stays.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written.</exception>
        internal void SaveChanged(string path) => SaveCore(path, "saved changes to", () => // not translated: a value the settings file keeps
            {
                string currentJson = ToJson();
                string outputJson = currentJson;

                if (_savedJson != null && File.Exists(CadSettingsFile.LongIfNeeded(path)))
                {
                    GlobalSettings onDisk = Load(path);

                    if (onDisk._notRead != null)
                    {
                        throw new IOException(
                            CadTexts.Format("cmd.global-settings.the-settings-file-could-not-be", path)
                        );
                    }

                    if (!onDisk.DidNotParse)
                    {
                        // What the file holds as it is, and as this version reads it: the difference is what a newer version wrote.
                        JsonObject raw = ParseJsonObject(File.ReadAllBytes(CadSettingsFile.LongIfNeeded(path)));
                        var understood = RemoteJson.Parse(onDisk.ToJson()) as JsonObject;
                        var baseline = RemoteJson.Parse(_savedJson) as JsonObject;
                        var current = RemoteJson.Parse(currentJson) as JsonObject;
                        var disk = RemoteJson.Parse(onDisk.ToJson()) as JsonObject;

                        if (baseline != null && current != null && disk != null)
                        {
                            MergeSettings(baseline, current, disk);
                            outputJson = FromJson(RemoteJson.Write(disk), path).ToJson();
                            var output = RemoteJson.Parse(outputJson) as JsonObject;

                            // The flag of a file older than PICKDRAG's merge is known too: it is written as that variable.
                            (raw.Get("canvas") as JsonObject)?.Remove("selectByDragging");

                            if (KeepUnknown(raw, understood, output))
                            {
                                outputJson = JsonText.Of(output);
                            }
                        }
                    }
                }

                CadSettingsFile.Write(path, outputJson, new UTF8Encoding(false));
                _savedJson = currentJson;
            });

        private void SaveCore(string path, string logVerb, Action writeUnderLock)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (CadSettingsFile.IsLeftAlone(_notRead, path))
            {
                LastSaveSkipped = true;
                SaveSkipped?.Invoke(this, path);
                return;
            }

            LastSaveSkipped = false;
            CadSettingsFile.EnsureDirectory(CadSettingsFile.DirectoryOf(CadSettingsFile.FullPath(path)));
            CadSettingsFile.WithLock(path, writeUnderLock);
            _notRead = null;
            GeometryHelperLog.Info("GlobalSettings: " + logVerb + " " + path + ".");
        }

        /// <summary>
        /// Returns a copy of <paramref name="target"/> with only the keys changed between <paramref name="baselineJson"/> and
        /// this instance overlaid, preserving every key changed elsewhere in <paramref name="target"/> and keeping
        /// <paramref name="target"/>'s saved-file baseline (<c>_savedJson</c>, or <paramref name="baselineJson"/> when none was
        /// loaded yet) so <see cref="SaveChanged"/> writes only what changed.
        /// </summary>
        /// <param name="baselineJson">The JSON snapshot captured when editing began or was last applied.</param>
        /// <param name="target">The live settings to merge dialog changes onto.</param>
        /// <returns>The merged settings copy.</returns>
        internal GlobalSettings WithChangesAppliedTo(string baselineJson, GlobalSettings target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (string.IsNullOrEmpty(baselineJson))
            {
                return Clone();
            }

            var baseline = RemoteJson.Parse(baselineJson) as JsonObject;
            var current = RemoteJson.Parse(ToJson()) as JsonObject;
            var live = RemoteJson.Parse(target.ToJson()) as JsonObject;

            if (baseline == null || current == null || live == null)
            {
                return Clone();
            }

            MergeSettings(baseline, current, live);
            GlobalSettings merged = FromJson(RemoteJson.Write(live));
            merged.KeepUnreadFrom(target);
            merged.KeepUnreadFrom(this);
            merged._savedJson = target._savedJson ?? baselineJson;
            return merged;
        }

        private static readonly HashSet<string> CaseInsensitiveSections = new HashSet<string>(
            new[] { "commandUses", "lispEnvironment", "aliases", "keys", "substitutions", "knownApplications" },
            StringComparer.Ordinal
        );

        // The lists of what was used last, the newest first. Every other list of the file is merged entry by entry.
        private static readonly HashSet<string> LastUsedLists = new HashSet<string>(
            new[] { "recentCommands", "recentSheetSets", "customPixelSizes" },
            StringComparer.Ordinal
        );

        // Puts into the output the members of the file that reading it gave no member for, object by object; whether any was.
        private static bool KeepUnknown(JsonObject raw, JsonObject understood, JsonObject output)
        {
            bool kept = false;

            foreach (KeyValuePair<string, object> member in raw.Members)
            {
                string read = FindKey(understood, member.Key, true);
                string written = FindKey(output, member.Key, true);

                if (read == null)
                {
                    if (written == null)
                    {
                        output.Set(member.Key, member.Value);
                        kept = true;
                    }
                }
                else if (
                    member.Value is JsonObject inner
                    && understood.Get(read) is JsonObject known
                    && written != null
                    && output.Get(written) is JsonObject target
                )
                {
                    kept |= KeepUnknown(inner, known, target);
                }
            }

            return kept;
        }

        // The sections the file leaves out while they hold nothing: one that is not there is empty, not taken away.
        private static readonly string[] SectionsLeftOutWhenEmpty = { "systemVariables", "windowColors" };

        private static string FindKey(JsonObject obj, string key, bool ignoreCase)
        {
            if (!ignoreCase)
            {
                return obj.ContainsKey(key) ? key : null;
            }

            foreach (KeyValuePair<string, object> member in obj.Members)
            {
                if (string.Equals(member.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return member.Key;
                }
            }

            return null;
        }

        // Merges a whole settings file: key by key and list by list, then what goes with another value.
        private static void MergeSettings(JsonObject baseline, JsonObject current, JsonObject disk)
        {
            (object, object) notes = (disk.Get("designCenterWidened"), disk.Get("designCenterWidthSet"));

            MergeChanged(baseline, current, disk, additiveCounters: false, ignoreCase: false);
            MergeColumnNotes(baseline, current, notes, disk);
        }

        private static void MergeChanged(
            JsonObject baseline,
            JsonObject current,
            JsonObject disk,
            bool additiveCounters,
            bool ignoreCase
        )
        {
            foreach (string section in SectionsLeftOutWhenEmpty)
            {
                if (baseline.ContainsKey(section) && !current.ContainsKey(section))
                {
                    current.Set(section, new JsonObject());
                }
            }

            foreach (KeyValuePair<string, object> member in current.Members)
            {
                string key = member.Key;
                object curVal = member.Value;
                string baseKey = FindKey(baseline, key, ignoreCase);
                bool hadBase = baseKey != null;
                object baseVal = hadBase ? baseline.Get(baseKey) : null;
                bool childIgnoreCase = CaseInsensitiveSections.Contains(key);

                if (hadBase && JsonEquals(baseVal, curVal, childIgnoreCase))
                {
                    continue;
                }

                string diskKey = FindKey(disk, key, ignoreCase);

                if (diskKey == null && SectionsLeftOutWhenEmpty.Contains(key))
                {
                    disk.Set(key, new JsonObject());
                    diskKey = key;
                }

                if (additiveCounters && curVal is long curCount)
                {
                    long baseCount = baseVal is long b ? b : 0L;
                    long delta = curCount - baseCount;
                    long diskCount = diskKey != null && disk.Get(diskKey) is long existing ? existing : 0L;
                    long merged = Math.Min(int.MaxValue, Math.Max(0L, diskCount + delta));

                    if (diskKey != null && !string.Equals(diskKey, key, StringComparison.Ordinal))
                    {
                        disk.Remove(diskKey);
                    }

                    if (merged > 0L)
                    {
                        disk.Set(key, merged);
                    }
                    else
                    {
                        disk.Remove(key);
                    }

                    continue;
                }

                if (curVal is JsonObject curObj && diskKey != null && disk.Get(diskKey) is JsonObject diskObj)
                {
                    MergeChanged(
                        baseVal as JsonObject ?? new JsonObject(),
                        curObj,
                        diskObj,
                        string.Equals(key, "commandUses", StringComparison.Ordinal),
                        childIgnoreCase
                    );
                }
                else if (
                    key == "trustedPaths"
                    && curVal is string folders
                    && diskKey != null
                    && disk.Get(diskKey) is string theirs
                    && !JsonEquals(baseVal, theirs)
                )
                {
                    JsonArray merged = MergeByName(key, Folders(baseVal), Folders(folders), Folders(theirs), 0);
                    disk.Set(key, string.Join(";", merged.OfType<string>()));
                }
                else if (curVal is JsonArray curList && diskKey != null && disk.Get(diskKey) is JsonArray diskList)
                {
                    JsonArray baseList = baseVal as JsonArray ?? new JsonArray();
                    disk.Set(
                        key,
                        LastUsedLists.Contains(key)
                            ? MergeLastUsed(key, baseList, curList, diskList)
                            : MergeByName(key, baseList, curList, diskList, RecentFilesRoom(current))
                    );
                }
                else
                {
                    if (diskKey != null && !string.Equals(diskKey, key, StringComparison.Ordinal))
                    {
                        disk.Remove(diskKey);
                    }

                    disk.Set(key, curVal);
                }
            }

            foreach (KeyValuePair<string, object> member in baseline.Members)
            {
                if (FindKey(current, member.Key, ignoreCase) == null)
                {
                    string diskKey = FindKey(disk, member.Key, ignoreCase);

                    if (diskKey != null)
                    {
                        disk.Remove(diskKey);
                    }
                }
            }
        }

        /// <summary>
        /// Merges a list entry by entry, each known by <see cref="NameOf"/>, against what this running copy read last: an
        /// entry it added or changed is written, one it deleted goes, and every other one stays as the file has it, those
        /// this copy has never seen among them. The order is the file's, an entry added here standing after the one it
        /// follows here; where the order was changed here it is this copy's, and the entries unknown here come last. Of a
        /// recent file or a correction both changed, each field is merged, so that a file pinned in one copy stays pinned
        /// when another opens it. Both lists also drop entries by themselves as they fill up: a correction that another copy
        /// counted since it was read here stays, and so does a recent file pushed out of this copy's full list
        /// (<paramref name="room"/> files not pinned); any other recent file gone from the list here was taken off by hand.
        /// </summary>
        private static JsonArray MergeByName(
            string list,
            JsonArray baseline,
            JsonArray current,
            JsonArray disk,
            int room
        )
        {
            List<string> wasNames = baseline.Select(e => NameOf(list, e)).ToList();
            List<string> hereNames = current.Select(e => NameOf(list, e)).ToList();
            List<string> thereNames = disk.Select(e => NameOf(list, e)).ToList();
            Dictionary<string, object> was = ByName(wasNames, baseline);
            Dictionary<string, object> here = ByName(hereNames, current);
            Dictionary<string, object> there = ByName(thereNames, disk);
            bool records = list == "recentFiles" || list == "autoCorrections";
            var kept = new Dictionary<string, object>(StringComparer.Ordinal);
            List<string> unpinned = current
                .OfType<JsonObject>()
                .Where(f => !IsPinned(f))
                .Select(f => f.Get("opened") as string)
                .ToList();

            // Pushed out: not pinned, this copy's list full, and older than every file not pinned that is still in it.
            bool PushedOut(object entry) =>
                entry is JsonObject file
                && !IsPinned(file)
                && unpinned.Count >= room
                && unpinned.All(o => string.CompareOrdinal(file.Get("opened") as string, o) < 0);

            foreach (string name in thereNames)
            {
                bool known = was.TryGetValue(name, out object before);

                if (here.TryGetValue(name, out object mine))
                {
                    if (known && JsonEquals(before, mine))
                    {
                        kept[name] = there[name];
                    }
                    else if (records && before is JsonObject old && there[name] is JsonObject theirs)
                    {
                        MergeChanged(old, (JsonObject)mine, theirs, additiveCounters: false, ignoreCase: false);
                        kept[name] = theirs;
                    }
                    else
                    {
                        kept[name] = mine;
                    }
                }
                else if (
                    !known
                    || (list == "recentFiles" && PushedOut(before))
                    || (list == "autoCorrections" && !JsonEquals(before, there[name]))
                )
                {
                    kept[name] = there[name];
                }
            }

            foreach (string name in hereNames.Where(n => !there.ContainsKey(n)))
            {
                // Added here, or changed here after another copy deleted it. A trusted folder spelled another way is not
                // changed: its name is all there is to it.
                if (
                    !was.TryGetValue(name, out object before)
                    || (list != "trustedPaths" && !JsonEquals(before, here[name]))
                )
                {
                    kept[name] = here[name];
                }
            }

            if (list == "recentFiles")
            {
                // Only the order of the pinned files is the user's: the reader orders the others by date. A file pinned
                // here goes after the pins of the file, unless the pins were put in another order here.
                List<string> wasPins = wasNames.Where(n => IsPinned(was[n])).ToList();
                List<string> herePins = hereNames.Where(n => IsPinned(here[n])).ToList();
                List<string> added = herePins.Except(wasPins).ToList();
                bool moved = !wasPins.Where(herePins.Contains).SequenceEqual(herePins.Where(wasPins.Contains));
                IEnumerable<string> pins = moved ? herePins : thereNames.Except(added).Concat(added);
                return new JsonArray(
                    pins.Concat(thereNames).Concat(hereNames).Where(kept.ContainsKey).Distinct().Select(n => kept[n])
                );
            }

            bool reordered = !wasNames.Where(here.ContainsKey).SequenceEqual(hereNames.Where(was.ContainsKey));
            var order = new LinkedList<string>();
            var placed = new Dictionary<string, LinkedListNode<string>>(StringComparer.Ordinal);

            foreach (string name in (reordered ? hereNames.Concat(thereNames) : thereNames).Where(kept.ContainsKey))
            {
                if (!placed.ContainsKey(name))
                {
                    placed.Add(name, order.AddLast(name));
                }
            }

            if (!reordered)
            {
                LinkedListNode<string> after = null;

                foreach (string name in hereNames.Where(kept.ContainsKey))
                {
                    if (!placed.TryGetValue(name, out LinkedListNode<string> node))
                    {
                        node = after == null ? order.AddFirst(name) : order.AddAfter(after, name);
                        placed.Add(name, node);
                    }

                    after = node;
                }
            }

            return new JsonArray(order.Select(n => kept[n]));
        }

        /// <summary>
        /// Merges a list of what was used last, the newest first (the commands, the sheet sets, the sizes of an image): what
        /// this running copy used since it read the file goes to the head of the file's list, each once. That is what stands
        /// before the part of its list still in the order read. The reader then cuts the list to its length; nothing is taken
        /// out of these lists by hand.
        /// </summary>
        private static JsonArray MergeLastUsed(string list, JsonArray baseline, JsonArray current, JsonArray disk)
        {
            var was = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (object entry in baseline)
            {
                was[NameOf(list, entry)] = was.Count;
            }

            List<object> here = current.ToList();
            int head = here.Count;
            int below = was.Count;

            while (head > 0 && was.TryGetValue(NameOf(list, here[head - 1]), out int at) && at < below)
            {
                below = at;
                head--;
            }

            List<object> used = here.GetRange(0, head);
            var names = new HashSet<string>(used.Select(e => NameOf(list, e)), StringComparer.Ordinal);
            return new JsonArray(used.Concat(disk.Where(e => !names.Contains(NameOf(list, e)))));
        }

        // What an entry of a list is known by, in capitals where the letters of either case are the same: the name of a
        // workspace, a setup or a content type, the path of a recent file or of a file always loaded (as CadLoadSecurity
        // tells files apart), the two words of a correction, the keyword of a plugin's snap, the plugin and setting of a
        // plugin's setting (the setting's own letters kept), a trusted folder, else the whole text.
        private static string NameOf(string list, object entry)
        {
            if (entry is JsonObject item)
            {
                // Several favorite blocks are of one drawing.
                if (list == "favoriteBlocks")
                {
                    return (item.Get("path") + "\n" + item.Get("block")).ToUpperInvariant();
                }

                string named = item.Get("name") as string ?? item.Get("path") as string;
                return (named ?? item.Get("typed") + "\n" + item.Get("command")).ToUpperInvariant();
            }

            string text = entry as string ?? string.Empty;

            if (list == "alwaysLoaded")
            {
                string file = CadLoadSecurity.StripExtendedPrefix(text.Substring(text.IndexOf('|') + 1));
                return CadRemoteServer.LongPath(CadLoadSecurity.Full(file) ?? file).ToUpperInvariant();
            }

            if (list == "trustedPaths")
            {
                return CadLoadSecurity.FolderKey(text);
            }

            if (list == "pluginSnaps")
            {
                return text.Split('=')[0].Trim().ToUpperInvariant();
            }

            if (list != "pluginSettings")
            {
                return text.ToUpperInvariant();
            }

            // The plugin's name may hold an equals sign, never a slash: the setting's value starts after the first one past it.
            int slash = text.IndexOf('/');
            int equals = text.IndexOf('=', slash + 1);
            string key = equals < 0 ? text : text.Substring(0, equals);
            return slash < 0
                ? key.ToUpperInvariant()
                : key.Substring(0, slash).ToUpperInvariant() + key.Substring(slash);
        }

        private static bool IsPinned(object file) => (file as JsonObject)?.Get("pinned") is true;

        // The folders of TRUSTEDPATHS, which parts them with semicolons.
        private static JsonArray Folders(object text) =>
            new JsonArray((text as string ?? string.Empty).Split(';').Select(f => f.Trim()).Where(f => f.Length > 0));

        // How many files not pinned the copy whose settings these are keeps: GlobalSettings.RecentFilesKept of them.
        private static int RecentFilesRoom(JsonObject settings) =>
            settings.Get("options") is JsonObject options
                ? (int)
                    Math.Max(
                        Convert.ToInt64(options.Get("recentFilesCount"), CultureInfo.InvariantCulture),
                        Convert.ToInt64(options.Get("recentFilesInMenu"), CultureInfo.InvariantCulture)
                    )
                : 0;

        private static Dictionary<string, object> ByName(List<string> names, JsonArray list)
        {
            var entries = new Dictionary<string, object>(StringComparer.Ordinal);
            int index = 0;

            foreach (object entry in list)
            {
                entries[names[index++]] = entry;
            }

            return entries;
        }

        private static bool JsonEquals(object left, object right, bool ignoreCase = false)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null)
            {
                return false;
            }

            if (left is JsonObject leftObj && right is JsonObject rightObj)
            {
                if (leftObj.Members.Count != rightObj.Members.Count)
                {
                    return false;
                }

                foreach (KeyValuePair<string, object> member in leftObj.Members)
                {
                    string rightKey = FindKey(rightObj, member.Key, ignoreCase);

                    if (
                        rightKey == null
                        || !JsonEquals(
                            member.Value,
                            rightObj.Get(rightKey),
                            CaseInsensitiveSections.Contains(member.Key)
                        )
                    )
                    {
                        return false;
                    }
                }

                return true;
            }

            if (left is JsonArray leftArr && right is JsonArray rightArr)
            {
                if (leftArr.Count != rightArr.Count)
                {
                    return false;
                }

                for (int i = 0; i < leftArr.Count; i++)
                {
                    if (!JsonEquals(leftArr[i], rightArr[i]))
                    {
                        return false;
                    }
                }

                return true;
            }

            return left.Equals(right);
        }

        /// <summary>Gives the settings as the JSON text <see cref="Save"/> writes.</summary>
        /// <returns>The text.</returns>
        public string ToJson()
        {
            var w = new JsonText();
            w.Open(null);
            w.Value("format", Format);

            if (Language != null)
            {
                w.Value("language", Language);
            }

            w.Open("appearance");
            w.Value("mode", Mode);
            w.Value("canvasBackground", Hex(_background));
            w.Value("paper", Hex(_paper));
            w.Value("blockEditorBackground", Hex(_blockEditor));
            w.Value("visibleLines", Hex(_visibleLines));
            w.Value("hiddenLines", Hex(_hiddenLines));
            w.Value("selection", Hex(_selection));
            w.Value("grip", Hex(_grip));
            w.Value("tableIndicatorColor", Hex(_tableIndicator));
            w.Value("tableIndicator", TableIndicator);
            w.Value("gripDynamicColor", _gripDynamicColor);
            w.Value("crosshairPercent", _crosshairPercent);
            w.Value("pickboxPixels", _pickboxPixels);
            w.Value("gripSize", _gripSize);
            w.Value("gripMultifunctional", _gripMultifunctional);
            w.Value("grid", Grid);
            w.Value("showLineWeights", ShowLineWeights);
            w.Value("smallTextAsBars", SmallTextAsBars);
            w.Value("lineweightsInInches", LineweightsInInches);
            w.Value("defaultLineweight", _defaultLineweight);
            w.Value("lineweightDisplayScale", _lineweightDisplayScale);
            w.Value("showLayoutTabs", ShowLayoutTabs);
            w.Value("transparencyDisplay", TransparencyDisplay);
            w.Value("fileTabsShown", FileTabsShown);
            w.Value("recentSort", RecentSort);
            w.Value("fileTabPreview", FileTabPreview);
            w.Value("startTabShown", StartTabShown);
            w.Value("layoutTabsAbove", LayoutTabsAbove);
            w.Close();
            w.Open("canvas");
            w.Value("wheelZoomFactor", _wheelZoomFactor);
            w.Value("wheelZoomReversed", WheelZoomReversed);
            w.Value("shortcutMenu", _shortcutMenu);
            w.Value("inputHistoryMode", _inputHistoryMode);
            w.Value("snaps", string.Join(",", SnapNames(Snaps)));
            w.OpenList("pluginSnaps");

            foreach (string entry in _pluginSnaps)
            {
                w.Value(null, entry);
            }

            w.CloseList();
            w.OpenList("pluginSettings");

            foreach (string entry in _pluginSettings)
            {
                w.Value(null, entry);
            }

            w.CloseList();
            w.Value("aperturePixels", _aperturePixels);
            w.Value("polarAngle", _polarAngle);
            w.Value("polarMode", _polarMode);
            w.Value("polarAddedAngles", _polarAddedAngles);
            w.Value("polarSnap", PolarSnap);
            w.Value("polarDistance", _polarDistance);
            w.Value("gridStyle", _gridStyle);
            w.Value("snapGridLegacy", SnapGridLegacy);
            w.Value("f3TogglesSnaps", F3TogglesSnaps);
            w.Value("selectionPreview", _selectionPreview);
            w.Value("dynamicInput", DynamicInput);
            w.Value("dynamicPrompt", DynamicPrompt);
            w.Close();
            w.Open("drawingDefaults");
            w.Value("preset", _preset);
            w.Value("sheetSize", _sheetSize);
            w.Value("orientation", _orientation);
            w.Value("projection", _projection);
            w.Close();
            w.Open("units");
            w.Value("coordinateDecimals", _coordinateDecimals);
            w.Value("dimensionDecimals", _dimensionDecimals);
            w.Value("angleDecimals", _angleDecimals);
            w.Value("thousandsSeparator", _thousands);
            w.Value("decimalSeparator", _decimal);
            w.Close();
            w.Open("text");
            w.Value("uiFont", _uiFont);
            w.Value("drawingFont", _drawingFont);
            w.Value("textHeight", _textHeight);
            w.Value("titleTextHeight", _titleTextHeight);
            w.Close();
            w.Open("hiddenMessages");
            w.Value("mtextUnsavedChanges", _mtextUnsavedChanges);
            w.Value("currentLayerOff", _currentLayerOff);
            w.Close();
            w.Open("fonts");
            w.OpenList("searchFolders");

            foreach (string folder in _fontFolders)
            {
                w.Value(null, folder);
            }

            w.CloseList();
            w.Value("replacement", _replacementFont);
            w.Value("fontMap", _fontMapFile);
            w.Value("showMissingShxDialog", ShowMissingShxDialog);
            w.Open("substitutions");

            foreach (KeyValuePair<string, string> pair in _fontSubstitutions)
            {
                w.Value(pair.Key, pair.Value);
            }

            w.Close();
            w.Close();
            w.Open("support");
            w.OpenList("searchFolders");

            foreach (string folder in _supportFolders)
            {
                w.Value(null, folder);
            }

            w.CloseList();
            w.OpenList("lispStartupSuite");

            foreach (string file in _lispStartupSuite)
            {
                w.Value(null, file);
            }

            w.CloseList();
            w.OpenList("pythonStartupSuite");

            foreach (string file in _pythonStartupSuite)
            {
                w.Value(null, file);
            }

            w.CloseList();
            w.OpenList("customizationFiles");

            foreach (string file in _customizationFiles)
            {
                w.Value(null, file);
            }

            w.CloseList();
            w.Open("knownApplications");

            foreach (KeyValuePair<string, string> pair in _knownApplications)
            {
                w.Value(pair.Key, pair.Value);
            }

            w.Close();
            w.Value("appLoadFolder", _appLoadFolder);
            w.Value("revcloudMinArcLength", _revcloudMinimumArcLength);
            w.Value("revcloudMaxArcLength", _revcloudMaximumArcLength);
            w.Value("arrayAssociativity", _arrayAssociativity);
            w.Value("layerIsolate", _layerIsolate);
            w.Value("plotTransparencyOverride", _plotTransparencyOverride);
            w.Open("lispEnvironment");

            foreach (KeyValuePair<string, string> pair in _lispEnvironment)
            {
                w.Value(pair.Key, pair.Value);
            }

            w.Close();

            if (_systemVariables.Count > 0)
            {
                w.Open("systemVariables");

                foreach (KeyValuePair<string, string> pair in _systemVariables)
                {
                    w.Value(pair.Key, pair.Value);
                }

                w.Close();
            }
            w.Value("pythonPath", _pythonPath);
            w.Value("plotStyleFolder", _plotStyleFolder);
            w.Close();
            w.Open("dataSources");
            w.Value("checkForModelChanges", CheckForModelChanges);
            w.Value("checkEverySeconds", _checkEverySeconds);
            w.Close();
            w.Open("shortcuts");
            w.Open("aliases");

            foreach (KeyValuePair<string, string> alias in _aliases)
            {
                w.Value(alias.Key, alias.Value);
            }

            w.Close();
            w.Open("keys");

            foreach (KeyValuePair<string, string> key in _keys)
            {
                w.Value(key.Key, key.Value);
            }

            w.Close();
            w.OpenList("knownDefaultKeys");

            foreach (string key in CadShortcuts.Default.Keys.Keys)
            {
                w.Value(null, key);
            }

            w.CloseList();
            w.OpenList("knownDefaultAliases");

            foreach (string alias in CadShortcuts.Default.Aliases.Keys)
            {
                w.Value(null, alias);
            }

            w.CloseList();
            w.Close();
            w.Open("saveAndExport");
            w.Value("saveFolder", _saveFolder);
            w.Value("autosaveMinutes", _autosaveMinutes);
            w.Value("autosaveFormat", _autosaveFormat);
            w.Value("autosaveFolder", _autosaveFolder);
            w.Value("saveBackup", SaveBackup);
            w.Value("exportLayout", _exportLayout);
            w.Value("openAfterExport", OpenAfterExport);
            w.Close();
            w.Open("remote");
            w.Value("allowRemoteConnections", AllowRemoteConnections);
            w.Close();
            WriteUpdates(w);
            WriteStandards(w);
            WriteSheetSets(w);
            WriteOptions(w);
            w.Open("templates");
            w.Value("folder", _templateFolder);
            w.Value("qnew", _qnewTemplate);
            w.Close();
            w.Open("newSheetSet");
            w.Value("fromDrawings", NewSheetSetFromDrawings);
            w.Value("prefixTitles", SheetImportPrefixTitles);
            w.Value("subsetsFromFolders", SheetImportSubsetsFromFolders);
            w.Value("ignoreTopFolder", SheetImportIgnoreTopFolder);
            w.Close();
            WriteTransmittal(w);
            w.Open("security");
            w.Value("secureLoad", _secureLoad);
            w.Value("trustedPaths", _trustedPaths);
            w.Value("legacyCodeSearch", LegacyCodeSearch);
            w.OpenList("alwaysLoaded");

            foreach (string file in _alwaysLoaded)
            {
                w.Value(null, file);
            }

            w.CloseList();
            w.Close();
            w.Open("panels");
            w.Value("fileListWidth", _fileListWidth);
            w.Value("propertiesWidth", _propertiesWidth);
            w.Value("sidePanelWidth", _sidePanelWidth);
            w.Value("fileListOnRight", FileListOnRight);
            w.Value("propertiesOnLeft", PropertiesOnLeft);
            w.Value("drawingsShowOpenOnly", DrawingsShowOpenOnly);
            w.OpenList("statusBarItems");

            foreach (string item in _statusBarItems)
            {
                w.Value(null, item);
            }

            w.CloseList();
            w.Value("quickPropertiesCollapse", QuickPropertiesCollapse);
            w.Value("quickPropertiesMinRows", _quickPropertiesMinRows);
            w.Value("quickPropertiesQuadrant", _quickPropertiesQuadrant);
            w.Value("quickPropertiesDistance", _quickPropertiesDistance);
            w.Value("selectionCyclingQuadrant", _selectionCyclingQuadrant);
            w.Value("selectionCyclingDistance", _selectionCyclingDistance);
            w.Value("selectionCyclingStatic", SelectionCyclingStatic);
            w.Value("selectionCyclingTitleBar", SelectionCyclingTitleBar);
            w.Value("layerManagerDock", _layerManagerDock);
            w.Value("layerManagerWidth", _layerManagerWidth);
            w.Value("layerManagerOpen", LayerManagerOpen);
            w.Value("paletteColumnWidth", _paletteColumnWidth);
            w.Close();
            WritePalettes(w);
            WriteCommandLine(w);
            WriteMainWindow(w);
            WriteWindowStateAndWorkspaces(w);
            WriteInputAndRecords(w);
            w.Close();
            return w.ToString();
        }

        /// <summary>Writes a colour as #RRGGBB.</summary>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <returns>The text.</returns>
        public static string Hex(int rgb) => "#" + (rgb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

        /// <summary>Reads a colour written #RRGGBB or RRGGBB.</summary>
        /// <param name="text">The text.</param>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <returns>Whether it read.</returns>
        public static bool TryParseHex(string text, out int rgb)
        {
            string hex = (text ?? string.Empty).Trim();

            if (hex.StartsWith("#", StringComparison.Ordinal))
            {
                hex = hex.Substring(1);
            }

            rgb = 0;
            return hex.Length == 6
                && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
        }

        /// <summary>The names of the snaps on, in the order they came to the presenter.</summary>
        internal static IEnumerable<string> SnapNames(CadSnapModes modes) =>
            new[]
            {
                CadSnapModes.Endpoint,
                CadSnapModes.Midpoint,
                CadSnapModes.Center,
                CadSnapModes.Quadrant,
                CadSnapModes.Intersection,
                CadSnapModes.Perpendicular,
                CadSnapModes.Tangent,
                CadSnapModes.Nearest,
                CadSnapModes.Node,
                CadSnapModes.GeometricCenter,
                CadSnapModes.Extension,
                CadSnapModes.Insertion,
                CadSnapModes.ApparentIntersection,
                CadSnapModes.Parallel,
            }
                .Where(m => (modes & m) != 0)
                .Select(m => m.ToString());

        internal static int Colour(int value, string name) =>
            value >= 0 && value <= 0xFFFFFF
                ? value
                : throw new ArgumentOutOfRangeException(name, value, "A colour is 0 to 0xFFFFFF, #000000 to #FFFFFF.");

        internal static double Range(double value, double min, double max, string name) =>
            value >= min && value <= max
                ? value
                : throw new ArgumentOutOfRangeException(
                    name,
                    value,
                    "The value has to be from "
                        + min.ToString(CultureInfo.InvariantCulture)
                        + " to "
                        + max.ToString(CultureInfo.InvariantCulture)
                        + "."
                );

        private static string OneOf(string value, IEnumerable<string> allowed, string name) =>
            allowed.FirstOrDefault(a =>
                string.Equals(a, (value ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
            ) ?? throw new ArgumentException("The value has to be one of " + string.Join(", ", allowed) + ".", name);

        private static string Name(string value, string name) =>
            string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("The value needs a name.", name)
                : value.Trim();

        private static SortedDictionary<string, string> Copy(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var copy = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in pairs)
            {
                copy[pair.Key] = pair.Value;
            }

            return copy;
        }

        /// <summary>Reads the values of the JSON file, each on its own: a value that is not valid falls back to its default with a Warn.</summary>
        private sealed partial class Reader
        {
            private readonly JsonObject _root;
            private readonly string _path;
            private readonly GlobalSettings _s;

            public Reader(JsonObject root, string path, GlobalSettings settings)
            {
                _root = root;
                _path = path;
                _s = settings;
            }

            public void ReadAll()
            {
                _s.Language = _root.GetString("language");

                Colour("appearance", "canvasBackground", v => _s.CanvasBackground = v);
                Colour("appearance", "paper", v => _s.Paper = v);
                Colour("appearance", "blockEditorBackground", v => _s.BlockEditorBackground = v);
                Colour("appearance", "visibleLines", v => _s.VisibleLines = v);
                Colour("appearance", "hiddenLines", v => _s.HiddenLines = v);
                Colour("appearance", "selection", v => _s.Selection = v);
                Colour("appearance", "grip", v => _s.Grip = v);
                Colour("appearance", "tableIndicatorColor", v => _s.TableIndicatorColor = v);
                Flag("appearance", "tableIndicator", v => _s.TableIndicator = v);
                Number("appearance", "gripDynamicColor", v => _s.GripDynamicColor = Whole(v));
                Number("appearance", "crosshairPercent", v => _s.CrosshairPercent = v);
                Number("appearance", "pickboxPixels", v => _s.PickboxPixels = Whole(v));
                Number("appearance", "gripSize", v => _s.GripSize = Whole(v));
                Number("appearance", "gripMultifunctional", v => _s.GripMultifunctional = Whole(v));
                Flag("appearance", "grid", v => _s.Grid = v);
                Flag("appearance", "showLineWeights", v => _s.ShowLineWeights = v);
                Flag("appearance", "smallTextAsBars", v => _s.SmallTextAsBars = v);
                Flag("appearance", "lineweightsInInches", v => _s.LineweightsInInches = v);
                Number("appearance", "defaultLineweight", v => _s.DefaultLineweight = Whole(v));
                Number("appearance", "lineweightDisplayScale", v => _s.LineweightDisplayScale = v);
                Flag("appearance", "showLayoutTabs", v => _s.ShowLayoutTabs = v);
                Flag("appearance", "transparencyDisplay", v => _s.TransparencyDisplay = v);
                Flag("appearance", "fileTabsShown", v => _s.FileTabsShown = v);
                Number("appearance", "recentSort", v => _s.RecentSort = Whole(v));
                Flag("appearance", "fileTabPreview", v => _s.FileTabPreview = v);
                Flag("appearance", "startTabShown", v => _s.StartTabShown = v);
                Flag("appearance", "layoutTabsAbove", v => _s.LayoutTabsAbove = v);
                Number("canvas", "wheelZoomFactor", v => _s.WheelZoomFactor = v);
                Flag("canvas", "wheelZoomReversed", v => _s.WheelZoomReversed = v);
                Number("canvas", "shortcutMenu", v => _s.ShortcutMenu = Whole(v));
                Number("canvas", "inputHistoryMode", v => _s.InputHistoryMode = Whole(v));
                Text("canvas", "snaps", v => _s.Snaps = Snaps(v));
                Strings("canvas", "pluginSnaps", v => _s.PluginSnaps = v);
                Strings("canvas", "pluginSettings", v => _s.PluginSettings = v);
                Number("canvas", "aperturePixels", v => _s.AperturePixels = Whole(v));
                Number("canvas", "polarAngle", v => _s.PolarAngle = v);
                Number("canvas", "polarMode", v => _s.PolarMode = Whole(v));
                Text("canvas", "polarAddedAngles", v => _s.PolarAddedAngles = v);
                Flag("canvas", "polarSnap", v => _s.PolarSnap = v);
                Number("canvas", "polarDistance", v => _s.PolarDistance = v);
                Number("canvas", "gridStyle", v => _s.GridStyle = Whole(v));
                Flag("canvas", "snapGridLegacy", v => _s.SnapGridLegacy = v);
                Flag("canvas", "f3TogglesSnaps", v => _s.F3TogglesSnaps = v);
                // The flag of a file older than the merge into PICKDRAG: read once the variables are, below.
                bool draggedBefore = false;
                Flag("canvas", "selectByDragging", v => draggedBefore = v);
                Number("canvas", "selectionPreview", v => _s.SelectionPreview = Whole(v));
                Flag("canvas", "dynamicInput", v => _s.DynamicInput = v);
                Flag("canvas", "dynamicPrompt", v => _s.DynamicPrompt = v);
                Text("drawingDefaults", "preset", v => _s.DefaultPreset = v);
                Text("drawingDefaults", "sheetSize", v => _s.DefaultSheetSize = v);
                Text("drawingDefaults", "orientation", v => _s.DefaultOrientation = v);
                Text("drawingDefaults", "projection", v => _s.DefaultProjection = v);
                Number("units", "coordinateDecimals", v => _s.CoordinateDecimals = Whole(v));
                Number("units", "dimensionDecimals", v => _s.DimensionDecimals = Whole(v));
                Number("units", "angleDecimals", v => _s.AngleDecimals = Whole(v));
                Text("units", "decimalSeparator", v => _s.DecimalSeparator = v);
                Text("units", "thousandsSeparator", v => _s.ThousandsSeparator = v);
                Text("text", "uiFont", v => _s.UiFont = v);
                Text("text", "drawingFont", v => _s.DrawingFont = v);
                Number("text", "textHeight", v => _s.TextHeight = v);
                Number("text", "titleTextHeight", v => _s.TitleTextHeight = v);
                Text("hiddenMessages", "mtextUnsavedChanges", v => _s.MTextUnsavedChanges = v);
                Text("hiddenMessages", "currentLayerOff", v => _s.CurrentLayerOff = v);
                Text("fonts", "replacement", v => _s.ReplacementFont = Replacement(v));
                Text("fonts", "fontMap", v => _s.FontMapFile = v);
                Flag("fonts", "showMissingShxDialog", v => _s.ShowMissingShxDialog = v);
                Strings("fonts", "searchFolders", v => _s.FontSearchFolders = v);
                Map("fonts", "substitutions", v => _s.SetFontSubstitutions(v));
                Strings("support", "searchFolders", v => _s.SupportSearchFolders = v);
                Strings("support", "lispStartupSuite", v => _s.LispStartupSuite = v);
                Strings("support", "pythonStartupSuite", v => _s.PythonStartupSuite = v);
                Strings("support", "customizationFiles", v => _s.CustomizationFiles = v);
                Map("support", "knownApplications", v => _s.SetKnownApplications(v));
                Text("support", "appLoadFolder", v => _s.AppLoadFolder = v);
                Number("support", "revcloudMinArcLength", v => _s.RevcloudMinimumArcLength = v);
                Number("support", "revcloudMaxArcLength", v => _s.RevcloudMaximumArcLength = v);
                Number("support", "arrayAssociativity", v => _s.ArrayAssociativity = Whole(v));
                Number("support", "layerIsolate", v => _s.LayerIsolate = Whole(v));
                Number("support", "plotTransparencyOverride", v => _s.PlotTransparencyOverride = Whole(v));
                Map("support", "lispEnvironment", v => _s.SetLispEnvironment(v));
                Map("support", "systemVariables", v => _s.SetSavedVariables(v));
                Text("support", "pythonPath", v => _s.PythonPath = v);
                Text("support", "plotStyleFolder", v => _s.PlotStyleFolder = v);
                Flag("dataSources", "checkForModelChanges", v => _s.CheckForModelChanges = v);
                Number("dataSources", "checkEverySeconds", v => _s.CheckEverySeconds = Whole(v));
                Text("saveAndExport", "saveFolder", v => _s.SaveFolder = v);
                Number("saveAndExport", "autosaveMinutes", v => _s.AutosaveMinutes = Whole(v));
                Text("saveAndExport", "autosaveFormat", v => _s.AutosaveFormat = v);
                Text("saveAndExport", "autosaveFolder", v => _s.AutosaveFolder = v);
                Flag("saveAndExport", "saveBackup", v => _s.SaveBackup = v);
                Text("saveAndExport", "exportLayout", v => _s.ExportLayout = v);
                Flag("saveAndExport", "openAfterExport", v => _s.OpenAfterExport = v);
                Flag("remote", "allowRemoteConnections", v => _s.AllowRemoteConnections = v);
                Flag("updates", "checkAtStart", v => _s.CheckForUpdates = v);
                Text("updates", "lastChecked", v => _s.LastUpdateCheck = ReadUpdateCheck(v));
                Text("updates", "skippedVersion", v => _s.SkippedUpdateVersion = v);
                Number("standards", "notification", v => _s.StandardsNotification = Whole(v));
                Flag("standards", "autoFix", v => _s.StandardsAutoFix = v);
                Flag("standards", "showIgnored", v => _s.StandardsShowIgnored = v);
                Text("standards", "preferredFile", v => _s.StandardsPreferredFile = v);
                Flag("standards", "checkDimensionStyles", v => _s.StandardsCheckDimensionStyles = v);
                Flag("standards", "checkLayers", v => _s.StandardsCheckLayers = v);
                Flag("standards", "checkLinetypes", v => _s.StandardsCheckLinetypes = v);
                Flag("standards", "checkMultileaderStyles", v => _s.StandardsCheckMultileaderStyles = v);
                Flag("standards", "checkTextStyles", v => _s.StandardsCheckTextStyles = v);
                Flag("options", "showToolTips", v => _s.ShowToolTips = v);
                Text("options", "lastTab", v => _s.OptionsTab = v);
                Flag("options", "showShortcutKeysInToolTips", v => _s.ShowShortcutKeysInToolTips = v);
                Flag("options", "showPrintableArea", v => _s.ShowPrintableArea = v);
                Flag("options", "showPaperBackground", v => _s.ShowPaperBackground = v);
                Flag("options", "showPaperShadow", v => _s.ShowPaperShadow = v);
                Number("options", "recentFilesCount", v => _s.RecentFilesCount = Whole(v));
                Number("options", "recentFilesInMenu", v => _s.RecentFilesInMenu = Whole(v));
                Flag("options", "showFullPathInTitle", v => _s.ShowFullPathInTitle = v);
                Text("options", "defaultSaveFormat", v => _s.DefaultSaveFormat = v);
                Flag("options", "useDefaultPlotDevice", v => _s.UseDefaultPlotDevice = v);
                Text("options", "defaultPlotDevice", v => _s.DefaultPlotDevice = v);
                Text("options", "plotToFileFolder", v => _s.PlotToFileFolder = v);
                Flag("options", "hideSystemPrinters", v => _s.HideSystemPrinters = v);
                Text("options", "defaultPlotStyleTable", v => _s.DefaultPlotStyleTable = v);
                Text("options", "defaultLayerPlotStyle", v => _s.DefaultLayerPlotStyle = v);
                Text("options", "defaultObjectPlotStyle", v => _s.DefaultObjectPlotStyle = v);
                Number("options", "shortcutMenuDuration", v => _s.ShortcutMenuDuration = Whole(v));
                Flag("options", "beepOnError", v => _s.BeepOnError = v);
                Flag("options", "accessOnlineContent", v => _s.AccessOnlineContent = v);
                Map("options", "windowColors", v => _s.SetWindowColors(v));
                Flag("sheetSets", "locate", v => _s.SheetSetLocate = v);
                Flag("sheetSets", "autoOpen", v => _s.SheetSetAutoOpen = v);
                Number("sheetSets", "pollSeconds", v => _s.SheetSetPollSeconds = Whole(v));
                Number("sheetSets", "sheetStatus", v => _s.SheetSetStatus = Whole(v));
                Text("sheetSets", "storeFolder", v => _s.SheetSetStoreFolder = v);
                Text("templates", "folder", v => _s.TemplateFolder = v);
                Text("templates", "qnew", v => _s.QnewTemplate = v);
                Flag("newSheetSet", "fromDrawings", v => _s.NewSheetSetFromDrawings = v);
                Flag("newSheetSet", "prefixTitles", v => _s.SheetImportPrefixTitles = v);
                Flag("newSheetSet", "subsetsFromFolders", v => _s.SheetImportSubsetsFromFolders = v);
                Flag("newSheetSet", "ignoreTopFolder", v => _s.SheetImportIgnoreTopFolder = v);
                Number("security", "secureLoad", v => _s.SecureLoad = Whole(v));
                Text("security", "trustedPaths", v => _s.TrustedPaths = v);
                Flag("security", "legacyCodeSearch", v => _s.LegacyCodeSearch = v);
                Strings("security", "alwaysLoaded", v => _s.AlwaysLoadedFiles = v);
                Flag("panels", "drawingsShowOpenOnly", v => _s.DrawingsShowOpenOnly = v);
                Flag("panels", "quickPropertiesCollapse", v => _s.QuickPropertiesCollapse = v);
                Number("panels", "quickPropertiesMinRows", v => _s.QuickPropertiesMinRows = Whole(v));
                Text("panels", "quickPropertiesQuadrant", v => _s.QuickPropertiesQuadrant = v);
                Number("panels", "quickPropertiesDistance", v => _s.QuickPropertiesDistance = Whole(v));
                Text("panels", "selectionCyclingQuadrant", v => _s.SelectionCyclingQuadrant = v);
                Number("panels", "selectionCyclingDistance", v => _s.SelectionCyclingDistance = Whole(v));
                Flag("panels", "selectionCyclingStatic", v => _s.SelectionCyclingStatic = v);
                Flag("panels", "selectionCyclingTitleBar", v => _s.SelectionCyclingTitleBar = v);
                ReadMainWindow();
                ReadSystemVariablesWindow();
                ReadArrangement();
                ReadWindowState();
                ReadWorkspaces();
                Flag("input", "autoComplete", v => _s.AutoComplete = v);
                Flag("input", "autoCorrect", v => _s.AutoCorrect = v);
                Flag("input", "searchSystemVariables", v => _s.SearchSystemVariables = v);
                Flag("input", "searchContent", v => _s.SearchContent = v);
                Flag("input", "midStringSearch", v => _s.MidStringSearch = v);
                Number("input", "historyLines", v => _s.CommandLineHistoryLines = Whole(v));
                Number("input", "historyKept", v => _s.CommandHistoryLinesKept = Whole(v));
                Number("input", "delayMilliseconds", v => _s.AutoCompleteDelay = Whole(v));
                Flag("input", "sortAlphabetically", v => _s.SortAlphabetically = v);
                Flag("input", "separateSystemVariables", v => _s.SeparateSystemVariables = v);
                Number("input", "autoCorrectMistypes", v => _s.AutoCorrectMistypes = Whole(v));
                Flag("input", "askBeforeHidingCommandLine", v => _s.AskBeforeHidingCommandLine = v);
                ReadShortcuts();

                if (draggedBefore && !_s._systemVariables.ContainsKey("PICKDRAG"))
                {
                    _s.SelectByDragging = true;
                }

                _s.ReadRecords(_root, _path);
                _s.ReadTransmittal(_root, _path);
            }

            // The values of the window, under the same groups in the file and in a workspace's entry.
            private void ReadArrangement()
            {
                Number("panels", "fileListWidth", v => _s.FileListWidth = v);
                Number("panels", "propertiesWidth", v => _s.PropertiesWidth = v);
                Number("panels", "sidePanelWidth", v => _s.SidePanelWidth = v);
                Flag("panels", "fileListOnRight", v => _s.FileListOnRight = v);
                Flag("panels", "propertiesOnLeft", v => _s.PropertiesOnLeft = v);
                Strings("panels", "statusBarItems", v => _s.StatusBarItems = v);
                Text("panels", "layerManagerDock", v => _s.LayerManagerDock = v);
                Number("panels", "layerManagerWidth", v => _s.LayerManagerWidth = v);
                Flag("panels", "layerManagerOpen", v => _s.LayerManagerOpen = v);
                ReadLayerManagerBounds();
                ReadPaletteWindows();
                Number("panels", "paletteColumnWidth", v => _s.PaletteColumnWidth = v);
                ReadPalettes();
                ReadCommandLine();
            }

            private static int Whole(double value) =>
                value == Math.Floor(value) && value >= int.MinValue && value <= int.MaxValue
                    ? (int)value
                    : throw new ArgumentException("A whole number is needed.");

            // A FONTALT saved as exactly ghsimplex or ghsimplex.shx, the built-in font before OpenCAD2D ISO, is read as the
            // built-in font now; any other value, a list with a big font too among them, is read as it was.
            private static string Replacement(string saved)
            {
                string trimmed = saved.Trim();

                return
                    string.Equals(trimmed, "ghsimplex", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, "ghsimplex.shx", StringComparison.OrdinalIgnoreCase)
                    ? CadFonts.BuiltInName
                    : saved;
            }

            private static CadSnapModes Snaps(string names)
            {
                CadSnapModes modes = CadSnapModes.None;

                foreach (string name in names.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string trimmed = name.Trim();
                    modes |=
                        trimmed.Length > 0
                        && char.IsLetter(trimmed[0])
                        && Enum.TryParse(trimmed, true, out CadSnapModes mode)
                        && Enum.IsDefined(typeof(CadSnapModes), mode)
                        && mode != CadSnapModes.All
                            ? mode
                            : throw new ArgumentException("No snap is called " + trimmed + ".");
                }

                return modes;
            }

            private bool TryFind(string group, string name, out object value)
            {
                if (_root.Get(group) is JsonObject section && section.ContainsKey(name))
                {
                    value = section.Get(name);
                    return true;
                }

                value = null;
                return false;
            }

            private void Take(string group, string name, Action<object> set)
            {
                if (!TryFind(group, name, out object value))
                {
                    return;
                }

                try
                {
                    set(value);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is FormatException
                        || exception is OverflowException
                    )
                {
                    GeometryHelperLog.Warn(
                        "GlobalSettings: "
                            + group
                            + "."
                            + name
                            + " = \""
                            + FormatValue(value)
                            + "\" of "
                            + _path
                            + " is not valid ("
                            + exception.Message.Split('\n')[0].Trim()
                            + "); its default is used."
                    );
                }
            }

            private static string FormatValue(object value) =>
                value == null ? "null"
                : value is string s ? s
                : value is bool b ? (b ? "true" : "false")
                : value is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture)
                : value.GetType().Name;

            private static double AsDouble(object value)
            {
                switch (value)
                {
                    case long l:
                        return l;
                    case double d:
                        return d;
                    case int i:
                        return i;
                    case string s:
                        return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
                    default:
                        throw new FormatException(CadTexts.Get("cmd.global-settings.a-number-is-needed"));
                }
            }

            private static bool AsBool(object value)
            {
                switch (value)
                {
                    case bool b:
                        return b;
                    case string s:
                        return bool.Parse(s);
                    default:
                        throw new FormatException(CadTexts.Get("cmd.global-settings.a-boolean-is-needed"));
                }
            }

            private static string AsString(object value) =>
                TryScalarText(value, out string text)
                    ? text
                    : throw new FormatException(CadTexts.Get("cmd.global-settings.a-text-value-is-needed"));

            private void Colour(string group, string name, Action<int> set) =>
                Take(group, name, v =>
                    set(
                        TryScalarText(v, out string s) && TryParseHex(s, out int rgb)
                            ? rgb
                            : throw new FormatException(CadTexts.Get("cmd.global-settings.a-colour-is-written-rrggbb"))
                    )
                );

            private void Number(string group, string name, Action<double> set) =>
                Take(group, name, v => set(AsDouble(v)));

            private void Flag(string group, string name, Action<bool> set) => Take(group, name, v => set(AsBool(v)));

            private void Text(string group, string name, Action<string> set) =>
                Take(group, name, v => set(AsString(v)));

            private void Strings(string group, string name, Action<List<string>> set) => Take(group, name, v =>
                {
                    if (!(v is JsonArray array))
                    {
                        throw new FormatException(CadTexts.Get("cmd.global-settings.a-list-is-needed"));
                    }

                    var items = new List<string>(array.Count);

                    foreach (object item in array)
                    {
                        if (TryScalarText(item, out string text))
                        {
                            items.Add(text);
                        }
                        else
                        {
                            GeometryHelperLog.Warn(
                                "GlobalSettings: an entry of "
                                    + group
                                    + "."
                                    + name
                                    + " in "
                                    + _path
                                    + " is not text; it is left out."
                            );
                        }
                    }

                    set(items);
                });

            private void Map(string group, string name, Action<IEnumerable<KeyValuePair<string, string>>> set) =>
                Take(group, name, v =>
                {
                    if (!(v is JsonObject obj))
                    {
                        throw new FormatException(CadTexts.Get("cmd.global-settings.an-object-is-needed"));
                    }

                    set(Pairs(obj, group + "." + name));
                });

            // Each value of a palette's group is taken over the state it would have without it; PropertiesOnLeft is read first.
            private void ReadPalettes()
            {
                foreach (string name in PaletteNames)
                {
                    ReadPalette(name);
                }

                ReadToolPalettes();

                double from = 0.0;
                bool ofProperties = false;
                Number("designCenterWidened", "from", v => from = v);
                Flag("designCenterWidened", "ofProperties", v => ofProperties = v);
                // A width outside what a column can have would be refused when it is put back: it is not taken.
                _s.DesignCenterWidened =
                    from >= 180.0 && from <= 600.0 ? ((double, bool)?)(from, ofProperties) : _s.DesignCenterWidened;
                Flag("designCenterWidthSet", "properties", v => _s.PropertiesWidthSetWithDesignCenter = v);
                Flag("designCenterWidthSet", "column", v => _s.PaletteColumnWidthSetWithDesignCenter = v);
            }

            private void ReadPalette(string name)
            {
                string group = StateGroup + name;

                if (!_root.ContainsKey(group))
                {
                    return;
                }

                CadPaletteState was = _s.PaletteState(name);
                string dock = was.Dock;
                string side = was.Side;
                int order = was.Order;
                double share = was.Share;
                bool allow = was.AllowDocking;
                Text(group, "dock", v => dock = v);
                Text(group, "side", v => side = v);
                Number(group, "order", v => order = Whole(v));
                Number(group, "share", v => share = v);
                Flag(group, "allowDocking", v => allow = v);
                _s.KeepPaletteState(name, new CadPaletteState(dock, side, order, share, allow));
            }

            // Each value of the command line is taken alone; its place is taken where the group says where it is docked.
            private void ReadCommandLine()
            {
                const string group = "commandLine";
                Number(group, "promptLines", v => _s.CommandPromptLines = Whole(v));
                Number(group, "transparency", v => _s.CommandLineTransparency = Whole(v));
                string dock = null;
                double left = 0.0;
                double bottom = 0.0;
                double width = 0.0;
                Text(group, "dock", v => dock = v);
                Number(group, "left", v => left = v);
                Number(group, "bottom", v => bottom = v);
                Number(group, "width", v => width = v);

                if (dock != null)
                {
                    _s.CommandLinePlace = new CadCommandLinePlace(dock, left, bottom, width);
                }
            }

            // The group of the main window is read whole: a file with a value of it missing or not valid keeps no placement.
            internal void ReadMainWindow() => _s.MainWindow = ReadPlacement("mainWindow") ?? _s.MainWindow;

            // The same for the System Variables window.
            private void ReadSystemVariablesWindow() =>
                _s.SystemVariablesWindow = ReadPlacement("systemVariablesWindow") ?? _s.SystemVariablesWindow;

            // The same for the floating Layer Properties Manager palette.
            private void ReadLayerManagerBounds() =>
                _s.LayerManagerBounds = ReadPlacement("layerManagerBounds") ?? _s.LayerManagerBounds;

            // The same for each palette that opens where it was left.
            private void ReadPaletteWindows()
            {
                _s.DesignCenterWindow = ReadPlacement("designCenterWindow") ?? _s.DesignCenterWindow;
                _s.ExternalReferencesWindow = ReadPlacement("externalReferencesWindow") ?? _s.ExternalReferencesWindow;
                _s.QuickCalcWindow = ReadPlacement("quickCalcWindow") ?? _s.QuickCalcWindow;
                _s.SheetSetWindow = ReadPlacement("sheetSetWindow") ?? _s.SheetSetWindow;
                _s.BlocksPaletteWindow = ReadPlacement("blocksPaletteWindow") ?? _s.BlocksPaletteWindow;
                _s.PropertiesPaletteWindow = ReadPlacement("propertiesPaletteWindow") ?? _s.PropertiesPaletteWindow;
                _s.ToolPalettesWindow = ReadPlacement("toolPalettesWindow") ?? _s.ToolPalettesWindow;
            }

            private CadWindowPlacement ReadPlacement(string name)
            {
                if (!_root.ContainsKey(name))
                {
                    return null;
                }

                try
                {
                    if (!(_root.Get(name) is JsonObject group))
                    {
                        throw new ArgumentException(name + " is not an object.");
                    }

                    object Field(string field) =>
                        group.ContainsKey(field)
                            ? group.Get(field)
                            : throw new ArgumentException(name + "." + field + " is missing.");

                    return new CadWindowPlacement(
                        Whole(AsDouble(Field("left"))),
                        Whole(AsDouble(Field("top"))),
                        Whole(AsDouble(Field("width"))),
                        Whole(AsDouble(Field("height"))),
                        AsBool(Field("maximized")),
                        AsDouble(Field("dpiScale"))
                    );
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is FormatException
                        || exception is OverflowException
                    )
                {
                    GeometryHelperLog.Warn(
                        "GlobalSettings: "
                            + name
                            + " of "
                            + _path
                            + " is not valid ("
                            + exception.Message.Split('\n')[0].Trim()
                            + "); the window opens at its own place."
                    );
                    return null;
                }
            }

            private void ReadShortcuts()
            {
                if (!_root.ContainsKey("shortcuts"))
                {
                    return;
                }

                try
                {
                    if (!(_root.Get("shortcuts") is JsonObject shortcuts))
                    {
                        throw new ArgumentException("shortcuts is not an object.");
                    }

                    _s.SetShortcuts(
                        PairsOrNull(shortcuts, "aliases", "shortcuts.aliases") ?? _s.Aliases,
                        PairsOrNull(shortcuts, "keys", "shortcuts.keys") ?? _s.Keys
                    );
                    MergeNewDefaultKeys(shortcuts.Get("knownDefaultKeys") as JsonArray);
                    MergeNewDefaultAliases(shortcuts.Get("knownDefaultAliases") as JsonArray);
                }
                catch (Exception exception) when (exception is ArgumentException || exception is FormatException)
                {
                    GeometryHelperLog.Warn(
                        "GlobalSettings: the shortcuts of "
                            + _path
                            + " are not valid ("
                            + exception.Message.Split('\n')[0].Trim()
                            + "); AutoCAD's are used."
                    );
                }
            }

            /// <summary>
            /// Gives the file the default keys added since it was saved. The file lists the default keys it has seen
            /// (<c>knownDefaultKeys</c>); one not on the list is added when its key is free and no key is bound to its command
            /// yet (a toggle, as ORTHO, may have a second key beside F8), so a key the user cleared or gave away is never put back.
            /// A file with no list has seen the defaults but the keys AutoCAD 2021 added after it (<see cref="KeysOfAutoCad2021"/>), which get them once: a
            /// file saved with Ctrl+1 and F3 alone also has Ctrl+2, ADCENTER, after it is read. A file saved before Ctrl+2 and Ctrl+3
            /// ran ADCENTER and TOOLPALETTES (its list has no Ctrl+4) and still holds the old Ctrl+2, DRAWINGS, and Ctrl+3, RIBBON, takes AutoCAD's
            /// in their place, once, where the key is theirs to take (AutoCAD's command is not on another key already); any other command on those keys
            /// is the user's own and stays.
            /// </summary>
            private void MergeNewDefaultKeys(JsonArray known)
            {
                IReadOnlyDictionary<string, string> defaults = CadShortcuts.Default.Keys;
                var seen = new HashSet<string>(
                    known != null ? ScalarItems(known) : defaults.Keys.Where(k => !KeysOfAutoCad2021.Contains(k)),
                    StringComparer.OrdinalIgnoreCase
                );
                var keys = _s.Keys.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                bool added = false;

                if (!seen.Contains("Ctrl+4"))
                {
                    foreach (KeyValuePair<string, string> old in OldCtrlTwoAndThree)
                    {
                        // Only where AutoCAD's command will take the key: a file that gave ADCENTER another key keeps its DRAWINGS.
                        if (
                            keys.TryGetValue(old.Key, out string command)
                            && string.Equals(command, old.Value, StringComparison.OrdinalIgnoreCase)
                            && !keys.Values.Contains(defaults[old.Key], StringComparer.OrdinalIgnoreCase)
                        )
                        {
                            keys.Remove(old.Key);
                            seen.Remove(old.Key);
                            added = true;
                        }
                    }
                }

                foreach (KeyValuePair<string, string> pair in defaults)
                {
                    if (
                        !seen.Contains(pair.Key)
                        && !keys.ContainsKey(pair.Key)
                        && (
                            ToggleKeys.Contains(pair.Value)
                            || !keys.Values.Contains(pair.Value, StringComparer.OrdinalIgnoreCase)
                        )
                    )
                    {
                        keys[pair.Key] = pair.Value;
                        added = true;
                    }
                }

                if (added)
                {
                    _s.SetShortcuts(_s.Aliases, keys);
                }
            }

            /// <summary>The default keys AutoCAD 2021's table gave the presenter after the first files were saved: Ctrl+2 and Ctrl+3 (once DRAWINGS and RIBBON) and Ctrl+4, 8, B, F, G, K, L, Q and U.</summary>
            private static readonly HashSet<string> KeysOfAutoCad2021 = new HashSet<string>(
                new[]
                {
                    "Ctrl+2",
                    "Ctrl+3",
                    "Ctrl+4",
                    "Ctrl+8",
                    "Ctrl+B",
                    "Ctrl+F",
                    "Ctrl+G",
                    "Ctrl+K",
                    "Ctrl+L",
                    "Ctrl+Q",
                    "Ctrl+U",
                },
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>What Ctrl+2 and Ctrl+3 ran by default before AutoCAD's ADCENTER and TOOLPALETTES took them.</summary>
            private static readonly KeyValuePair<string, string>[] OldCtrlTwoAndThree =
            {
                new KeyValuePair<string, string>("Ctrl+2", "DRAWINGS"),
                new KeyValuePair<string, string>("Ctrl+3", "RIBBON"),
            };

            /// <summary>The toggles of the status bar, which F3, F7, F8, F9 and F10 already have and AutoCAD gives a Ctrl key as well.</summary>
            private static readonly HashSet<string> ToggleKeys = new HashSet<string>(
                new[] { "OSNAP", "GRID", "ORTHO", "SNAP", "POLAR" },
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>
            /// Gives the file the default aliases added since it was saved, as <see cref="MergeNewDefaultKeys"/> does for keys.
            /// The file lists the default aliases it has seen (<c>knownDefaultAliases</c>); one not on the list is added when the
            /// file has no alias of that name, so an alias the user cleared, or gave to another command, is never put back or
            /// overwritten. A file with no list has seen the defaults but 1 LAYISO, 2 LAYERP, 22 LAYON and 3 LAYOFF, which get
            /// them once: a file saved with the one alias M also has those four after it is read.
            /// </summary>
            private void MergeNewDefaultAliases(JsonArray known)
            {
                IReadOnlyDictionary<string, string> defaults = CadShortcuts.Default.Aliases;
                var seen = new HashSet<string>(
                    known != null ? ScalarItems(known) : defaults.Keys.Where(a => !NewInLayerp.Contains(a)),
                    StringComparer.OrdinalIgnoreCase
                );
                var aliases = _s.Aliases.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                bool added = false;

                foreach (KeyValuePair<string, string> pair in defaults)
                {
                    if (!seen.Contains(pair.Key) && !aliases.ContainsKey(pair.Key))
                    {
                        aliases[pair.Key] = pair.Value;
                        added = true;
                    }
                }

                if (added)
                {
                    _s.SetShortcuts(aliases, _s.Keys);
                }
            }

            /// <summary>The default aliases a file saved before the list <c>knownDefaultAliases</c> has not seen.</summary>
            private static readonly HashSet<string> NewInLayerp = new HashSet<string>(
                new[] { "1", "2", "22", "3" },
                StringComparer.OrdinalIgnoreCase
            );

            private IEnumerable<KeyValuePair<string, string>> PairsOrNull(JsonObject parent, string key, string section)
            {
                if (!parent.ContainsKey(key))
                {
                    return null;
                }

                if (!(parent.Get(key) is JsonObject obj))
                {
                    throw new FormatException(CadTexts.Format("cmd.global-settings.is-not-an-object", key));
                }

                return Pairs(obj, section);
            }

            /// <summary>The scalar members of a JSON object; non-scalar or null entries are skipped with a Warn rather than dropping the whole map.</summary>
            private IEnumerable<KeyValuePair<string, string>> Pairs(JsonObject obj, string section)
            {
                var pairs = new List<KeyValuePair<string, string>>(obj.Members.Count);

                foreach (KeyValuePair<string, object> member in obj.Members)
                {
                    if (TryScalarText(member.Value, out string text))
                    {
                        pairs.Add(new KeyValuePair<string, string>(member.Key, text));
                    }
                    else
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: "
                                + section
                                + "."
                                + member.Key
                                + " = \""
                                + FormatValue(member.Value)
                                + "\" of "
                                + _path
                                + " is not valid; it is left out."
                        );
                    }
                }

                return pairs;
            }
        }

        private static bool TryScalarText(object value, out string text)
        {
            switch (value)
            {
                case string s:
                    text = s;
                    return true;
                case long l:
                    text = l.ToString(CultureInfo.InvariantCulture);
                    return true;
                case int i:
                    text = i.ToString(CultureInfo.InvariantCulture);
                    return true;
                case double d:
                    text = d.ToString("R", CultureInfo.InvariantCulture);
                    return true;
                case bool b:
                    text = b ? "true" : "false";
                    return true;
                default:
                    text = null;
                    return false;
            }
        }

        private static IEnumerable<string> ScalarItems(JsonArray array)
        {
            foreach (object item in array)
            {
                if (TryScalarText(item, out string text))
                {
                    yield return text;
                }
            }
        }

        /// <summary>Writes JSON by hand, its members in the order written, two spaces of indent and LF line ends.</summary>
        private sealed class JsonText
        {
            private readonly StringBuilder _text = new StringBuilder();
            private readonly Stack<bool> _first = new Stack<bool>();

            public void Open(string name) => Begin(name, "{");

            public void OpenList(string name) => Begin(name, "[");

            public void Close() => End("}");

            public void CloseList() => End("]");

            public void Value(string name, string value) => Member(name, Quote(value));

            public void Value(string name, double value) =>
                Member(name, value.ToString("R", CultureInfo.InvariantCulture));

            public void Value(string name, int value) => Member(name, value.ToString(CultureInfo.InvariantCulture));

            public void Value(string name, bool value) => Member(name, value ? "true" : "false");

            public override string ToString() => _text.ToString() + "\n";

            /// <summary>A whole object read from JSON, laid out as <see cref="GlobalSettings.ToJson"/> lays it out.</summary>
            internal static string Of(JsonObject root)
            {
                var text = new JsonText();
                text.Any(null, root);
                return text.ToString();
            }

            private void Any(string name, object value)
            {
                if (value is JsonObject item)
                {
                    Open(name);

                    foreach (KeyValuePair<string, object> member in item.Members)
                    {
                        Any(member.Key, member.Value);
                    }

                    Close();
                }
                else if (value is JsonArray list)
                {
                    OpenList(name);

                    foreach (object entry in list)
                    {
                        Any(null, entry);
                    }

                    CloseList();
                }
                else if (value is string words)
                {
                    Value(name, words);
                }
                else
                {
                    Member(name, RemoteJson.Write(value));
                }
            }

            private void Begin(string name, string bracket)
            {
                Member(name, bracket);
                _first.Push(true);
            }

            private void End(string bracket)
            {
                bool empty = _first.Pop();
                _text.Append(empty ? string.Empty : "\n" + new string(' ', 2 * _first.Count)).Append(bracket);
            }

            private void Member(string name, string value)
            {
                if (_first.Count > 0)
                {
                    _text.Append(_first.Peek() ? "\n" : ",\n").Append(' ', 2 * _first.Count);
                    _first.Pop();
                    _first.Push(false);
                }

                if (name != null)
                {
                    _text.Append(Quote(name)).Append(": ");
                }

                _text.Append(value);
            }

            private static string Quote(string text)
            {
                var quoted = new StringBuilder("\"");

                foreach (char c in text ?? string.Empty)
                {
                    switch (c)
                    {
                        case '"':
                            quoted.Append("\\\"");
                            break;
                        case '\\':
                            quoted.Append("\\\\");
                            break;
                        default:
                            if (c < ' ')
                            {
                                quoted.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                quoted.Append(c);
                            }

                            break;
                    }
                }

                return quoted.Append('"').ToString();
            }
        }
    }
}
