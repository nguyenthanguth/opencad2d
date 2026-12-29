using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D
{
    // The settings of the Display, Open and Save and Plot and Publish tabs of Options that have no place of their own above:
    // the tool tips, the layout elements, the drawing window colours the canvas draws with, how many recent files are kept,
    // the format a new drawing is saved in, and the plot defaults.
    public sealed partial class GlobalSettings
    {
        /// <summary>The key of the colour of the crosshairs in 2D model space (<see cref="SetWindowColor"/>).</summary>
        public const string ModelCrosshairs = "model.crosshairs";

        /// <summary>The key of the colour of the polar and object snap tracking vector in 2D model space.</summary>
        public const string ModelAutotrack = "model.autotrack";

        /// <summary>The key of the colour of the 2D autosnap marker in 2D model space.</summary>
        public const string ModelAutosnap = "model.autosnap";

        /// <summary>The key of the colour of the area round the paper of a layout.</summary>
        public const string LayoutUniform = "layout.uniform";

        /// <summary>The key of the colour of the crosshairs in a layout.</summary>
        public const string LayoutCrosshairs = "layout.crosshairs";

        /// <summary>The key of the colour of the tracking vector in a layout.</summary>
        public const string LayoutAutotrack = "layout.autotrack";

        /// <summary>The key of the colour of the 2D autosnap marker in a layout.</summary>
        public const string LayoutAutosnap = "layout.autosnap";

        /// <summary>The key of the colour of the crosshairs in the Block Editor.</summary>
        public const string BlockCrosshairs = "block.crosshairs";

        /// <summary>The key of the colour of the tracking vector in the Block Editor.</summary>
        public const string BlockAutotrack = "block.autotrack";

        /// <summary>The key of the colour of the 2D autosnap marker in the Block Editor.</summary>
        public const string BlockAutosnap = "block.autosnap";

        /// <summary>The key of the colour behind the picture of a plot preview.</summary>
        public const string PreviewUniform = "preview.uniform";

        /// <summary>The most recent files File Open keeps and the application menu can list: 50.</summary>
        public const int RecentFilesMost = 50;

        /// <summary>The most recent files the start screen lists, AutoCAD's limit for File Open: 9.</summary>
        public const int RecentFilesOpenMost = 9;

        /// <summary>
        /// Gets or sets the tab of the Options dialog shown last, as AutoCAD 2021 keeps its own in the profile; empty before
        /// the first. Kept as <c>options.lastTab</c>.
        /// </summary>
        internal string OptionsTab { get; set; } = string.Empty;

        /// <summary>
        /// Gets the keys of the drawing window colours that are kept as colours chosen by the drawer, in the order Drawing Window
        /// Colors lists them: those of 2D model space, then of the layout, of the Block Editor and of the plot preview. The
        /// background of model space, the paper and the Block Editor's background have their own settings
        /// (<see cref="CanvasBackground"/>, <see cref="Paper"/>, <see cref="BlockEditorBackground"/>).
        /// </summary>
        public static IReadOnlyList<string> WindowColorKeys { get; } =
            Array.AsReadOnly(
                new[]
                {
                    ModelCrosshairs,
                    ModelAutotrack,
                    ModelAutosnap,
                    LayoutUniform,
                    LayoutCrosshairs,
                    LayoutAutotrack,
                    LayoutAutosnap,
                    BlockCrosshairs,
                    BlockAutotrack,
                    BlockAutosnap,
                    PreviewUniform,
                }
            );

        private SortedDictionary<string, int> _windowColors = new SortedDictionary<string, int>(StringComparer.Ordinal);
        private int _recentFilesCount = RecentFilesShown;
        private int _recentFilesInMenu = RecentFilesShown;
        private string _defaultSaveFormat = CadExportJob.Dwg;
        private string _defaultPlotDevice = CadPlotSettings.PdfDevice;
        private string _plotToFileFolder = string.Empty;
        private string _defaultPlotStyleTable = string.Empty;
        private string _defaultLayerPlotStyle = "Normal";
        private string _defaultObjectPlotStyle = "ByLayer";

        /// <summary>Gets or sets whether the app shows tool tips, as AutoCAD's TOOLTIPS: on by default.</summary>
        public bool ShowToolTips { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the tool tips of the status bar's buttons name the key that runs them ("Display grid (GRIDMODE,
        /// F7)", not "Display grid (GRIDMODE)"): on by default, as Options' Show shortcut keys in ToolTips.
        /// </summary>
        public bool ShowShortcutKeysInToolTips { get; set; } = true;

        /// <summary>Gets or sets whether a layout shows its printable area as a dashed rectangle inside the paper: on by default.</summary>
        public bool ShowPrintableArea { get; set; } = true;

        /// <summary>Gets or sets whether a layout shows the paper in its paper colour; off, the paper is the colour round it. On by default.</summary>
        public bool ShowPaperBackground { get; set; } = true;

        /// <summary>Gets or sets whether a layout draws the shadow of its paper: on by default.</summary>
        public bool ShowPaperShadow { get; set; } = true;

        /// <summary>
        /// Gets the colours the drawer chose in Drawing Window Colors for the elements <see cref="WindowColorKeys"/> names, each as
        /// 0xRRGGBB, in the order of their keys; an element with no entry is drawn as it always was.
        /// </summary>
        public IReadOnlyDictionary<string, int> WindowColors => _windowColors;

        /// <summary>Gets the colour the drawer chose for an element of the drawing window.</summary>
        /// <param name="key">One of <see cref="WindowColorKeys"/>.</param>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <returns>Whether the drawer chose one; false draws the element as it always was.</returns>
        public bool TryGetWindowColor(string key, out int rgb) =>
            _windowColors.TryGetValue(key ?? string.Empty, out rgb);

        /// <summary>Chooses the colour of an element of the drawing window, or takes the choice back.</summary>
        /// <param name="key">One of <see cref="WindowColorKeys"/>.</param>
        /// <param name="rgb">The colour as 0xRRGGBB; null to draw the element as it always was.</param>
        /// <exception cref="ArgumentException">Thrown when the key is none of <see cref="WindowColorKeys"/>.</exception>
        public void SetWindowColor(string key, int? rgb)
        {
            if (!WindowColorKeys.Contains(key))
            {
                throw new ArgumentException("No element of the drawing window is called " + key + ".", nameof(key));
            }

            if (rgb.HasValue)
            {
                _windowColors[key] = rgb.Value & 0xFFFFFF;
            }
            else
            {
                _windowColors.Remove(key);
            }
        }

        /// <summary>
        /// Gets or sets how many recent files the start screen lists and the settings keep, 0 to 9: 9 by default, AutoCAD's
        /// File Open "Number of recently-used files". The application menu lists as many as <see cref="RecentFilesInMenu"/> of them.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int RecentFilesCount
        {
            get => _recentFilesCount;
            set => _recentFilesCount = (int)Range(value, 0, RecentFilesOpenMost, nameof(RecentFilesCount));
        }

        /// <summary>
        /// Gets or sets how many recent files the application menu lists, 0 to 50: 9 by default, AutoCAD's Application Menu
        /// "Number of recently-used files". The settings keep the larger of this and <see cref="RecentFilesCount"/>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int RecentFilesInMenu
        {
            get => _recentFilesInMenu;
            set => _recentFilesInMenu = (int)Range(value, 0, RecentFilesMost, nameof(RecentFilesInMenu));
        }

        /// <summary>Gets how many unpinned recent files the settings keep: the larger of <see cref="RecentFilesCount"/> and <see cref="RecentFilesInMenu"/>.</summary>
        internal int RecentFilesKept => Math.Max(_recentFilesCount, _recentFilesInMenu);

        /// <summary>Gets or sets whether the title bar names the whole path of the drawing, not its file name: off by default.</summary>
        public bool ShowFullPathInTitle { get; set; }

        /// <summary>
        /// Gets or sets the type of Save As a drawing with no file yet is offered, one of <see cref="CadExportJob.DwgSaveTypes"/>
        /// or <see cref="CadExportJob.DxfSaveTypes"/>: AutoCAD 2018 Drawing (*.dwg) by default, as Options' File Save "Save as".
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the value is none of those types.</exception>
        public string DefaultSaveFormat
        {
            get => _defaultSaveFormat;
            set => _defaultSaveFormat = OneOf(value, SaveFormats, nameof(DefaultSaveFormat));
        }

        /// <summary>Gets the types of Save As <see cref="DefaultSaveFormat"/> takes: the DWG types, then the DXF types, the newest first.</summary>
        public static IReadOnlyList<string> SaveFormats { get; } =
            Array.AsReadOnly(CadExportJob.DwgSaveTypes.Concat(CadExportJob.DxfSaveTypes).ToArray());

        /// <summary>
        /// Gets or sets whether a layout that was never given a plotter opens the Plot dialog on <see cref="DefaultPlotDevice"/>:
        /// on by default; off, it opens on the plotter the layout last plotted with, the presenter's PDF writer where it has none.
        /// </summary>
        public bool UseDefaultPlotDevice { get; set; } = true;

        /// <summary>
        /// Gets or sets the plotter a layout never given one opens the Plot dialog on while <see cref="UseDefaultPlotDevice"/> is on:
        /// "OpenCAD2D PDF" by default, one of the three writers of the presenter or the name of a printer of Windows; a printer
        /// this computer does not have is left for the PDF writer.
        /// </summary>
        public string DefaultPlotDevice
        {
            get => _defaultPlotDevice;
            set => _defaultPlotDevice = string.IsNullOrWhiteSpace(value) ? CadPlotSettings.PdfDevice : value.Trim();
        }

        /// <summary>Gets or sets the folder a plot to a file starts in, as Options' "Default location for plot to file operations": empty, the default, for the folder of the drawing.</summary>
        public string PlotToFileFolder
        {
            get => _plotToFileFolder;
            set => _plotToFileFolder = (value ?? string.Empty).Trim();
        }

        /// <summary>Gets or sets whether the Plot dialog lists only the presenter's own plotters, not the printers of Windows: off by default.</summary>
        public bool HideSystemPrinters { get; set; }

        /// <summary>
        /// Gets or sets the plot style table a new drawing's layouts plot with, the name of a .ctb or .stb in the plot style folder:
        /// empty, the default, for none.
        /// </summary>
        public string DefaultPlotStyleTable
        {
            get => _defaultPlotStyleTable;
            set => _defaultPlotStyleTable = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets the plot style layer 0 is given in a drawing that plots by named styles, as AutoCAD's DEFLPLSTYLE: Normal by
        /// default.
        /// </summary>
        public string DefaultLayerPlotStyle
        {
            get => _defaultLayerPlotStyle;
            set => _defaultLayerPlotStyle = string.IsNullOrWhiteSpace(value) ? "Normal" : value.Trim();
        }

        /// <summary>
        /// Gets or sets the plot style a new object is given in a drawing that plots by named styles, as AutoCAD's DEFPLSTYLE:
        /// ByLayer by default.
        /// </summary>
        public string DefaultObjectPlotStyle
        {
            get => _defaultObjectPlotStyle;
            set => _defaultObjectPlotStyle = string.IsNullOrWhiteSpace(value) ? "ByLayer" : value.Trim();
        }

        /// <summary>The most milliseconds SHORTCUTMENUDURATION takes, AutoCAD's: 10000.</summary>
        public const int ShortcutMenuDurationMost = 10000;

        /// <summary>The fewest milliseconds SHORTCUTMENUDURATION takes, AutoCAD's: 100.</summary>
        public const int ShortcutMenuDurationLeast = 100;

        private int _shortcutMenuDuration = 250;

        /// <summary>
        /// Gets or sets how long, in milliseconds, the right button is held for the shortcut menu while SHORTCUTMENU's 16 is on
        /// (a shorter click is Enter), as AutoCAD's SHORTCUTMENUDURATION, 100 to 10000: 250 by default, kept on this machine as
        /// AutoCAD keeps it in the registry. Options' Right-Click Customization sets it.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is out of range.</exception>
        public int ShortcutMenuDuration
        {
            get => _shortcutMenuDuration;
            set =>
                _shortcutMenuDuration = (int)Range(
                    value,
                    ShortcutMenuDurationLeast,
                    ShortcutMenuDurationMost,
                    nameof(ShortcutMenuDuration)
                );
        }

        /// <summary>Gets or sets whether the app beeps when an answer typed or picked is refused, as Options' "Beep on error in user input": off by default.</summary>
        public bool BeepOnError { get; set; }

        /// <summary>
        /// Gets or sets whether Help opens the guide on the documentation site when it can be reached, as Options' "Access online
        /// content when available": on by default. While off, or where the site cannot be reached, Help opens the copy of the guide
        /// the setup installed in the help folder beside the exe.
        /// </summary>
        public bool AccessOnlineContent { get; set; } = true;

        /// <summary>
        /// Gets what a system variable the app keeps on this machine was last given, as a whole number, for the settings that read
        /// one without a session (the canvas, the Options window).
        /// </summary>
        /// <param name="name">The variable's name.</param>
        /// <param name="fallback">What is returned where none was kept or the text kept is not a whole number.</param>
        /// <returns>The value kept, or <paramref name="fallback"/>.</returns>
        internal int SavedWhole(string name, int fallback) =>
            _systemVariables.TryGetValue(name ?? string.Empty, out string text)
            && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value
                : fallback;

        private void CopyOptionsTo(GlobalSettings copy)
        {
            copy._windowColors = new SortedDictionary<string, int>(_windowColors, StringComparer.Ordinal);
        }

        private void WriteOptions(JsonText w)
        {
            w.Open("options");
            w.Value("lastTab", OptionsTab);
            w.Value("showToolTips", ShowToolTips);
            w.Value("showShortcutKeysInToolTips", ShowShortcutKeysInToolTips);
            w.Value("showPrintableArea", ShowPrintableArea);
            w.Value("showPaperBackground", ShowPaperBackground);
            w.Value("showPaperShadow", ShowPaperShadow);
            w.Value("recentFilesCount", _recentFilesCount);
            w.Value("recentFilesInMenu", _recentFilesInMenu);
            w.Value("showFullPathInTitle", ShowFullPathInTitle);
            w.Value("defaultSaveFormat", _defaultSaveFormat);
            w.Value("useDefaultPlotDevice", UseDefaultPlotDevice);
            w.Value("defaultPlotDevice", _defaultPlotDevice);
            w.Value("plotToFileFolder", _plotToFileFolder);
            w.Value("hideSystemPrinters", HideSystemPrinters);
            w.Value("defaultPlotStyleTable", _defaultPlotStyleTable);
            w.Value("defaultLayerPlotStyle", _defaultLayerPlotStyle);
            w.Value("defaultObjectPlotStyle", _defaultObjectPlotStyle);
            w.Value("shortcutMenuDuration", _shortcutMenuDuration);
            w.Value("beepOnError", BeepOnError);
            w.Value("accessOnlineContent", AccessOnlineContent);

            if (_windowColors.Count > 0)
            {
                w.Open("windowColors");

                foreach (KeyValuePair<string, int> pair in _windowColors)
                {
                    w.Value(pair.Key, Hex(pair.Value));
                }

                w.Close();
            }

            w.Close();
        }

        // The colours of Drawing Window Colors: a value that is not a colour, or an element this version does not know, is left out.
        private void SetWindowColors(IEnumerable<KeyValuePair<string, string>> colours)
        {
            var read = new SortedDictionary<string, int>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, string> pair in colours ?? throw new ArgumentNullException(nameof(colours)))
            {
                if (WindowColorKeys.Contains(pair.Key) && TryParseHex(pair.Value, out int rgb))
                {
                    read[pair.Key] = rgb;
                }
            }

            _windowColors = read;
        }
    }
}
