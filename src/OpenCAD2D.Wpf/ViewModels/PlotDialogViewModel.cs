using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>A plotter of the Printer/plotter list: the built-in PDF and image writers, None (shown, not chosen), or a printer of Windows.</summary>
    public sealed class PlotDeviceRow
    {
        internal PlotDeviceRow(string name, string kind, bool isEnabled, bool startsGroup, IPlotPrinter printer = null)
        {
            Name = name;
            Kind = kind;
            IsEnabled = isEnabled;
            StartsGroup = startsGroup;
            Printer = printer;
        }

        /// <summary>Gets the printer of Windows this row is; null for a plotter of the presenter's own and None.</summary>
        public IPlotPrinter Printer { get; }

        /// <summary>Gets the name: OpenCAD2D PDF, None, or the name Windows gives a printer.</summary>
        public string Name { get; }

        /// <summary>Gets what it is, shown after it: "built in", "Windows", "Windows · network".</summary>
        public string Kind { get; }

        /// <summary>Gets whether it can be chosen: every one but None, which is shown greyed.</summary>
        public bool IsEnabled { get; }

        /// <summary>Gets whether a line is drawn above it: the first printer of Windows.</summary>
        public bool StartsGroup { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>An entry of the What to plot list: the area and the hint shown after it, "every object" for Extents.</summary>
    public sealed class PlotAreaRow
    {
        internal PlotAreaRow(CadPlotArea area, string hint, bool isEnabled = true)
        {
            Area = area;
            Hint = hint;
            IsEnabled = isEnabled;
        }

        /// <summary>Gets the area.</summary>
        public CadPlotArea Area { get; }

        /// <summary>Gets its name: Display, Extents, Limits, View, Window, Layout.</summary>
        public string Name =>
            Area switch
            {
                CadPlotArea.Display => CadTexts.Get("ui.plot-dialog.area-display"),
                CadPlotArea.Extents => CadTexts.Get("ui.plot-dialog.area-extents"),
                CadPlotArea.Limits => CadTexts.Get("ui.plot-dialog.area-limits"),
                CadPlotArea.View => CadTexts.Get("ui.plot-dialog.area-view"),
                CadPlotArea.Window => CadTexts.Get("ui.plot-dialog.area-window"),
                CadPlotArea.Layout => CadTexts.Get("ui.plot-dialog.area-layout"),
                _ => Area.ToString(),
            };

        /// <summary>Gets the hint shown after it.</summary>
        public string Hint { get; }

        /// <summary>Gets whether it can be chosen: every one but View of a drawing with no named view, which is shown greyed.</summary>
        public bool IsEnabled { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// AutoCAD's Plot dialog in its expanded form, which PLOT (Ctrl+P) shows, and its Page Setup form, which PAGESETUP shows:
    /// the page setup, the plotter, the sheet, what to plot, the offset and the scale on the left; the plot style table, the
    /// shaded viewport options, the plot options and the orientation on the right. It edits a copy of the space's page setup
    /// (<see cref="Settings"/>); Apply to Layout writes it into the drawing as one undo step, OK plots it to a PDF or an image
    /// or prints it on a printer of Windows (or, in the Page Setup form, writes it), Add… keeps it as a named page setup, and
    /// Window&lt; closes the dialog for a window to be picked on the canvas.
    /// </summary>
    public sealed class PlotDialogViewModel : ObservableObject
    {
        private static readonly string NoPageSetup = CadTexts.Get("ui.common.no-page-setup");
        private const string CustomScale = "Custom";

        private static readonly NumberFormatInfo Spaced = new NumberFormatInfo
        {
            NumberGroupSeparator = " ",
            NumberDecimalSeparator = ".",
        };

        private readonly CadPlotJob _job;
        private readonly List<CadPaper> _customSizes;
        private readonly List<IPlotPrinter> _printers;
        private readonly Dictionary<string, IReadOnlyList<CadPaper>> _printerPapers = new Dictionary<
            string,
            IReadOnlyList<CadPaper>
        >(StringComparer.OrdinalIgnoreCase);
        private int _copies = 1;
        private string _copiesText;
        private string _typedScaleBox;
        private bool _plotToFile;
        private string _notice;
        private CadPaper _mmPaper;
        private CadPlotSettings _settings;
        private string _pageSetup = NoPageSetup;
        private string _offsetXText;
        private string _offsetYText;
        private string _paperUnitsText;
        private string _drawingUnitsText;
        private bool _saveChanges;
        private bool _openedFromManager;

        /// <summary>Makes the dialog of a plot a command handed to the window.</summary>
        /// <param name="document">The document.</param>
        /// <param name="job">The space and its page setup; the dialog edits a copy of the settings.</param>
        /// <param name="isPageSetup">True for PAGESETUP's form: titled Page Setup, OK writing the page setup instead of plotting.</param>
        /// <param name="windowsPrinters">The printers of Windows to list after the presenter's own plotters, by name; null for none.</param>
        /// <param name="customPixelSizes">The sizes of an image of the user's own a raster device lists after those built in, the newest first; null for none.</param>
        /// <param name="editsPageSetup">
        /// The name of the page setup of the drawing this form edits, as the Page Setup Manager's Modify… and New… do: OK then
        /// writes it with <see cref="SaveToPageSetup"/> and not into the layout, and Window&lt; is not offered. Null for the
        /// layout's own.
        /// </param>
        /// <exception cref="ArgumentNullException">Thrown when the document or the job is null.</exception>
        public PlotDialogViewModel(
            CadDocument document,
            CadPlotJob job,
            bool isPageSetup = false,
            IEnumerable<IPlotPrinter> windowsPrinters = null,
            IEnumerable<CadPaper> customPixelSizes = null,
            string editsPageSetup = null
        )
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            _job = job ?? throw new ArgumentNullException(nameof(job));
            IsPageSetup = isPageSetup;
            PageSetupName = editsPageSetup;
            _pageSetup = editsPageSetup ?? NoPageSetup;
            _printers = (windowsPrinters ?? Array.Empty<IPlotPrinter>())
                .Where(p => p != null)
                .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Name, StringComparer.Ordinal)
                .ToList();
            _settings = job.Settings.Clone();
            UseKnownDevice(_settings);
            _customSizes = (customPixelSizes ?? Array.Empty<CadPaper>())
                .Where(p => p != null && p.IsPixels && !p.IsCustomChoice)
                .ToList();

            List<PlotDeviceRow> devices = DeviceRows(_printers);

            Devices = devices;
            _mmPaper = _settings.Paper.IsPixels || _settings.IsPrinter ? CadPaper.Default : _settings.Paper;
            Papers = PapersOf(_settings);
            ViewNames = CadPlotSettings.ViewNames(document, Space);
            Areas = AreasOf();

            if (Space.IsModel && _settings.Area == CadPlotArea.Layout)
            {
                _settings.Area = CadPlotArea.Extents;
            }

            DropUnpickableWindow();

            ChooseView();

            Scales = CadPlotScale.ListFor(document.Database);
            ScaleNames = Scales.Select(s => s.Name).Concat(new[] { CustomScale }).ToList();
            PageSetups = PageSetupList();
            StyleTables = new[] { CadPlotStyleTable.Monochrome, CadPlotStyleTable.Grayscale, CadPlotStyleTable.None };
            StyleSheets = StyleSheetsOf();
            Refresh();
        }

        /// <summary>
        /// Gets or sets how the window shows Custom Image Size, for the Custom… entry of a raster device's Paper size list:
        /// true where OK was pressed. Null for none, when Custom… does nothing.
        /// </summary>
        public Func<CustomImageSizeViewModel, bool> ShowCustomSize { get; set; }

        /// <summary>Raised when Custom Image Size made a size of the user's own, so that the window keeps it between sessions (<see cref="GlobalSettings.CustomPixelSizes"/>).</summary>
        public event EventHandler<CadPaper> CustomSizeMade;

        /// <summary>Gets whether the plotter is a raster device, OpenCAD2D PNG or JPG: sizes in pixels, Plot to file always, the DPI grey.</summary>
        public bool IsRaster => _settings.IsRaster;

        /// <summary>Gets whether the plotter is a printer of Windows: the plot is printed on its paper, not written to a file.</summary>
        public bool IsPrinter => _settings.IsPrinter;

        /// <summary>Gets the printer of Windows chosen; null for a plotter of the presenter's own.</summary>
        internal IPlotPrinter SelectedPrinter => IsPrinter ? PrinterNamed(_settings.DeviceName) : null;

        /// <summary>
        /// Gets or sets whether Plot to file is ticked: always for the PDF writer and a raster device, which write a file. For a
        /// printer of Windows it is the user's to tick, unticked to begin with; ticked, OK says that a plot to file is not
        /// supported for this printer (<see cref="TryAccept"/>) and prints nothing.
        /// </summary>
        public bool PlotsToFile
        {
            get => !IsPrinter || _plotToFile;
            set
            {
                if (IsPrinter && Set(ref _plotToFile, value))
                {
                    Notice = null;
                }
            }
        }

        /// <summary>Gets whether the Plot to file box can be ticked: for a printer of Windows, as AutoCAD leaves it; the file writers always plot to a file.</summary>
        public bool IsPlotToFileEnabled => IsPrinter;

        /// <summary>Gets the words of the Plot to file box: plain for a printer, which may be ticked, and with its reason for a file writer, where it is always ticked.</summary>
        public string PlotToFileText =>
            IsPrinter ? CadTexts.Get("ui.plot-dialog.plot-to-file")
            : IsRaster ? CadTexts.Get("ui.plot-dialog.plot-to-file-always-for-a")
            : CadTexts.Get("ui.plot-dialog.plot-to-file-always-for-pdf");

        /// <summary>Gets what the dialog says in its footer in place of the drawing and space, for OK that was refused; null for nothing.</summary>
        public string Notice
        {
            get => _notice;
            private set
            {
                if (Set(ref _notice, value))
                {
                    Raise(nameof(HasNotice));
                    Raise(nameof(FooterText));
                }
            }
        }

        /// <summary>Gets whether there is a notice to show.</summary>
        public bool HasNotice => !string.IsNullOrEmpty(_notice);

        /// <summary>Gets the words of the footer: the notice where there is one, else the drawing and space (<see cref="Footer"/>).</summary>
        public string FooterText => HasNotice ? _notice : Footer;

        /// <summary>
        /// Asks whether OK can go on: it cannot where a printer of Windows is chosen with Plot to file ticked, a plot written
        /// through the printer's driver to a file not being supported, and the footer then says so (<see cref="Notice"/>). The Page Setup form, which plots nothing, is not held back.
        /// </summary>
        /// <returns>True when the dialog may close with OK.</returns>
        public bool TryAccept()
        {
            if (!IsPageSetup && IsPrinter && _plotToFile)
            {
                Notice = CadTexts.Get("ui.plot-dialog.plot-to-file-is-not-supported");
                return false;
            }

            Notice = null;
            return true;
        }

        /// <summary>Gets the page of the guide the Help button opens.</summary>
        public string HelpUrl => PlotHelp.PlotDialog;

        /// <summary>Gets whether the number of copies can be typed: for a printer of Windows alone.</summary>
        public bool IsCopiesEnabled => IsPrinter;

        /// <summary>Gets the number of copies printed: what was typed for a printer, 1 for a file.</summary>
        public int Copies => IsPrinter ? _copies : 1;

        /// <summary>
        /// Gets or sets the number of copies as typed; a number from 1 to 999 is taken. Anything else stays in the box as typed,
        /// so that a "1" can be cleared and a "2" typed in its place, and the copies stay what they were until the box
        /// holds a number again; Print and a change of printer show the copies used.
        /// </summary>
        public string CopiesText
        {
            get => _copiesText ?? Copies.ToString(CultureInfo.InvariantCulture);
            set
            {
                _copiesText = IsPrinter ? value : null;

                if (
                    IsPrinter
                    && int.TryParse(
                        (value ?? string.Empty).Trim(),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int copies
                    )
                    && copies >= 1
                    && copies <= 999
                )
                {
                    _copies = copies;
                }

                Raise(nameof(CopiesText));
            }
        }

        /// <summary>Gets the unit of the offsets: "mm", or "pixels" for a raster device.</summary>
        public string OffsetUnit => IsRaster ? "pixels" : "mm";

        /// <summary>Gets the unit of the paper side of the scale: "mm =", or "pixels =" for a raster device.</summary>
        public string ScaleUnit => IsRaster ? "pixels =" : "mm =";

        /// <summary>Gets what the DPI box shows: 300 for the PDF plotter, 96 for a raster device, whose size is in pixels.</summary>
        public string DpiText => IsRaster ? "96" : "300";

        /// <summary>Gets the words under the shaded viewport options.</summary>
        public string ShadeNote =>
            IsRaster
                ? CadTexts.Get("ui.plot-dialog.grey-for-a-raster-device-the")
                : CadTexts.Get("ui.plot-dialog.2d-only-kept-grey-as-autocad");

        /// <summary>
        /// Gets the words under the plot style table: for a raster device what its image is; else the table's description, or
        /// where it has none, that the table is the one chosen; none says colours plot as displayed; a table not in the folder
        /// says so.
        /// </summary>
        public string StyleNote
        {
            get
            {
                if (IsRaster)
                {
                    return CadTexts.Get("ui.plot-dialog.the-image-is-drawn-on-white");
                }

                string name = _settings.StyleSheet;

                if (name.Length == 0)
                {
                    return CadTexts.Get("ui.plot-dialog.no-table-colours-plot-as-displayed");
                }

                string silent = CadPlotStyleFolder.Silent(Document, name);

                if (silent != null)
                {
                    return silent;
                }

                CadPlotStyleSheet sheet = CadPlotStyleFolder.LoadFor(Document, name);
                return sheet == null ? CadTexts.Format("ui.plot-dialog.is-not-in-the-plot-style", name)
                    : sheet.Description.Length > 0 ? sheet.Description
                    : name;
            }
        }

        /// <summary>Gets the word the Plot style table list shows for no table: None.</summary>
        public const string NoStyleSheet = "None";

        private static readonly string NoStyleSheetText = CadTexts.Get("ui.common.none");

        /// <summary>
        /// Gets the plot style tables to choose from, as AutoCAD's list: None, then the files of the document's plot style
        /// folder of the kind the drawing plots by (.ctb for colour-dependent plot styles, .stb for named ones), and the
        /// table the settings name where it is not among them (a page setup of another drawing).
        /// </summary>
        public IReadOnlyList<string> StyleSheets { get; private set; }

        /// <summary>
        /// Gets or sets the plot style table by its file name, or <see cref="NoStyleSheet"/>; a name that is not in
        /// <see cref="StyleSheets"/> is dropped. <see cref="StyleTable"/> is the same choice as one of the three tables first made in code.
        /// </summary>
        public string StyleSheet
        {
            get => _settings.StyleSheet.Length == 0 ? NoStyleSheetText : _settings.StyleSheet;
            set
            {
                if (value != null && StyleSheets.Contains(value))
                {
                    _settings.StyleSheet = value == NoStyleSheet ? string.Empty : value;
                    RaiseStyleSheet();
                }
                else
                {
                    Raise(nameof(StyleSheet));
                }
            }
        }

        /// <summary>Gets whether the drawing plots by named plot styles (.stb tables) rather than by colour (.ctb).</summary>
        public bool PlotsByName => !Document.Database.PlotStyleMode;

        /// <summary>Gets whether Edit… can be pressed: the table chosen is a file of the plot style folder.</summary>
        public bool CanEditStyleSheet => IsEditableStyleSheet(Document.PlotStyleFolder, _settings.StyleSheet);

        /// <summary>Whether a table's editor can open: the table named is a file of the plot style folder.</summary>
        internal static bool IsEditableStyleSheet(string folder, string table) =>
            !string.IsNullOrWhiteSpace(folder)
            && table.Length > 0
            && CadPlotStyleFolder
                .Names(folder, table.EndsWith(".stb", StringComparison.OrdinalIgnoreCase))
                .Any(n => string.Equals(n, table, StringComparison.OrdinalIgnoreCase));

        /// <summary>Gets whether New… can be pressed: the document has a plot style folder to make the table in.</summary>
        public bool CanNewStyleSheet => !string.IsNullOrWhiteSpace(Document.PlotStyleFolder);

        /// <summary>Gets or sets how the window shows the Plot Style Table Editor: true when the table was saved. Null for none, when Edit… does nothing.</summary>
        public Func<PlotStyleEditorViewModel, bool> ShowStyleEditor { get; set; }

        /// <summary>Gets or sets how the window shows the Add Plot Style Table dialog: true when OK was pressed, which has made the file. Null for none, when New… does nothing.</summary>
        public Func<PlotStyleNewViewModel, bool> ShowNewStyleSheet { get; set; }

        /// <summary>
        /// Edit… of the Plot style table box: the Plot Style Table Editor (<see cref="ShowStyleEditor"/>) over the table chosen,
        /// read from the plot style folder. The list and the note are made again after, a table saved changing how the plot looks.
        /// </summary>
        /// <returns>True when the editor was shown.</returns>
        public bool EditStyleSheet()
        {
            if (ShowStyleEditor == null || !CanEditStyleSheet)
            {
                return false;
            }

            CadPlotStyleSheet sheet = CadPlotStyleFolder.LoadFor(Document, _settings.StyleSheet);

            if (sheet == null)
            {
                Notice = CadTexts.Format("ui.plot-dialog.the-plot-style-table-could-not", _settings.StyleSheet);
                return false;
            }

            Notice = null;
            ShowStyleEditor(new PlotStyleEditorViewModel(sheet, Document.PlotStyleFolder));
            RaiseStyleSheet();
            return true;
        }

        /// <summary>
        /// New… of the Plot style table box: the Add Plot Style Table dialog (<see cref="ShowNewStyleSheet"/>) for a table of
        /// the kind the drawing plots by; the table made is chosen and the Plot Style Table Editor opens on it.
        /// </summary>
        /// <returns>True when a table was made.</returns>
        public bool NewStyleSheet()
        {
            if (ShowNewStyleSheet == null || !CanNewStyleSheet)
            {
                return false;
            }

            var dialog = new PlotStyleNewViewModel(Document.PlotStyleFolder, PlotsByName);

            if (!ShowNewStyleSheet(dialog) || dialog.CreatedFileName.Length == 0)
            {
                return false;
            }

            _settings.StyleSheet = dialog.CreatedFileName;
            RaiseStyleSheet();
            EditStyleSheet();
            return true;
        }

        internal static List<string> StyleSheetsOf(
            string plotStyleFolder,
            bool plotsByName,
            string currentStyleSheet,
            string drawingFolder = null
        )
        {
            var list = new List<string> { NoStyleSheetText };
            // A folder on a share that does not answer lists nothing rather than hold the dialog.
            if (CadShareProbe.Shared.Answers(plotStyleFolder))
            {
                list.AddRange(CadPlotStyleFolder.Names(plotStyleFolder, plotsByName));
            }

            // Those beside the drawing are plotted by too, and listed after the folder's.
            if (CadShareProbe.Shared.Answers(drawingFolder))
            {
                list = new List<string>(CadCommands.StyleTablesListed(list, drawingFolder, plotsByName));
            }

            if (
                !string.IsNullOrEmpty(currentStyleSheet)
                && !list.Contains(currentStyleSheet, StringComparer.OrdinalIgnoreCase)
            )
            {
                list.Add(currentStyleSheet);
            }

            return list;
        }

        private List<string> StyleSheetsOf() =>
            StyleSheetsOf(Document.PlotStyleFolder, PlotsByName, _settings.StyleSheet, Document.DrawingFolder);

        /// <summary>The table chosen has changed, or what is in the folder: the list, the choice, the note and the buttons are read again.</summary>
        private void RaiseStyleSheet()
        {
            StyleSheets = StyleSheetsOf();

            foreach (
                string name in new[]
                {
                    nameof(StyleSheets),
                    nameof(StyleSheet),
                    nameof(StyleTable),
                    nameof(StyleNote),
                    nameof(CanEditStyleSheet),
                    nameof(CanNewStyleSheet),
                }
            )
            {
                Raise(name);
            }
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the space plotted.</summary>
        public CadSpace Space => _job.Space;

        /// <summary>The box a plot of Display takes, as the job that opened the dialog gives it (for tests).</summary>
        internal DisplayBox JobDisplay => _job.Display;

        /// <summary>Gets whether this is PAGESETUP's form.</summary>
        public bool IsPageSetup { get; }

        /// <summary>Gets the page setup as the dialog has it, a copy apart from the drawing's.</summary>
        public CadPlotSettings Settings => _settings;

        /// <summary>Gets the name of the page setup of the drawing this form edits (the Page Setup Manager's Modify… and New…); null for the layout's own.</summary>
        public string PageSetupName { get; }

        /// <summary>
        /// Gets or sets whether the Page Setup Manager opened this form, as Modify… and New… do: Window&lt; and Add… are then
        /// greyed, there being no canvas to pick on and the page setup being kept by OK. Set by the manager before it is shown.
        /// </summary>
        public bool OpenedFromManager
        {
            get => _openedFromManager;
            set
            {
                if (Set(ref _openedFromManager, value))
                {
                    Raise(nameof(CanPickWindow));
                    Raise(nameof(CanAddPageSetup));
                    RefreshAreas();
                }
            }
        }

        /// <summary>Gets whether Window&lt; can be pressed: not while a named page setup is edited, which has no canvas to pick on.</summary>
        public bool CanPickWindow => PageSetupName == null && !OpenedFromManager;

        /// <summary>Gets whether Add… is offered: not while a named page setup is edited, which is kept by OK.</summary>
        public bool CanAddPageSetup => PageSetupName == null && !OpenedFromManager;

        /// <summary>
        /// Gets or sets how the window asks the name of a new page setup (Add Page Setup): true where OK was pressed. Null for
        /// none, when <see cref="AskAndAddPageSetup"/> does nothing.
        /// </summary>
        public Func<PageSetupNameViewModel, bool> ShowPageSetupName { get; set; }

        /// <summary>Gets the title: "Plot - Model", or "Page Setup - Model" in PAGESETUP's form.</summary>
        public string Title =>
            IsPageSetup
                ? CadTexts.Format("ui.plot-dialog.title.page-setup-of", Space.Name)
                : CadTexts.Format("ui.plot-dialog.title.plot-of", Space.Name);

        /// <summary>Gets the words of the footer: the drawing's file and the space, "plan-level2.dxf · Model".</summary>
        public string Footer => Document.Title + " · " + Space.Name;

        /// <summary>Gets the page setups to choose from: &lt;None&gt;, then the drawing's by name.</summary>
        public IReadOnlyList<string> PageSetups { get; private set; }

        /// <summary>Gets or sets the page setup chosen; one of the drawing's sets the dialog to it.</summary>
        public string PageSetup
        {
            get => _pageSetup;
            set
            {
                if (value == null || !Set(ref _pageSetup, value) || value == NoPageSetup)
                {
                    return;
                }

                CadPlotSettings named = CadPlotSettings.ReadPageSetup(Document, Space, value);

                if (named != null)
                {
                    UseKnownDevice(named);

                    // The plot stamp, SHX text and transparency override are the session's, not the page setup's: they stay.
                    named.PlotStamp = _settings.PlotStamp;
                    named.PdfShx = _settings.PdfShx;
                    named.PlotTransparencyOverride = _settings.PlotTransparencyOverride;
                    _settings = named;
                    ChooseView();
                    Areas = AreasOf();
                    DropUnpickableWindow();
                    Raise(nameof(Areas));
                    RefreshDevice();
                }
            }
        }

        /// <summary>
        /// Gets or sets whether choosing a printer takes the sheet the printer lists first, as PAPERUPDATE 1 says; false, the
        /// default, keeps the layout's paper size where the printer has it.
        /// </summary>
        internal bool UsesDevicePaper { get; set; }

        /// <summary>Gets or sets the colour behind the sheet of the preview this dialog opens, as 0xRRGGBB; null for the preview's own grey.</summary>
        internal int? PreviewGround { get; set; }

        /// <summary>
        /// Gets the plotters of the Printer/plotter list: None greyed, OpenCAD2D PDF, PNG and JPG, then the printers of
        /// Windows, to choose from.
        /// </summary>
        public IReadOnlyList<PlotDeviceRow> Devices { get; }

        /// <summary>
        /// Gets or sets the plotter chosen, OpenCAD2D PDF, PNG or JPG, or a printer of Windows; None is greyed and not
        /// taken. A raster device starts on 1920 by 1080 pixels, fitted and centred, with no plot style table; going back to the
        /// PDF one gives the sheet it had. A printer takes the sheets it lists, the one of the size the plot was on where it has
        /// it, else its first.
        /// </summary>
        public PlotDeviceRow Device
        {
            get => Devices.First(d => string.Equals(d.Name, _settings.DeviceName, StringComparison.OrdinalIgnoreCase));
            set
            {
                if (
                    value != null
                    && value.IsEnabled
                    && !string.Equals(value.Name, _settings.DeviceName, StringComparison.OrdinalIgnoreCase)
                )
                {
                    bool wasFile = !_settings.IsPrinter;
                    bool wasRaster = _settings.IsRaster;
                    _plotToFile = false;
                    Notice = null;

                    if (value.Printer != null)
                    {
                        CadPaper wanted = _settings.Paper.IsPixels ? _mmPaper : _settings.Paper;
                        _settings.UsePrinter(value.Name);
                        ForgetPapers(value.Printer);
                        IReadOnlyList<CadPaper> sheets = PrinterPapers(value.Printer);
                        _settings.Paper =
                            UsesDevicePaper && sheets.Count > 0 ? sheets[0] : ClosestPaper(sheets, wanted);
                    }
                    else
                    {
                        bool wasPrinter = _settings.IsPrinter;
                        _settings.UseDevice(value.Name);

                        if ((wasRaster || wasPrinter) && !_settings.IsRaster)
                        {
                            _settings.Paper = _mmPaper;
                        }
                    }

                    if (wasFile && value.Printer != null && !_settings.Paper.IsPixels)
                    {
                        _copies = 1;
                    }

                    RefreshDevice();
                }
                else
                {
                    Raise(nameof(Device));
                }
            }
        }

        /// <summary>Gets what the plotter is: "OpenCAD2D PDF · vector, built in", "OpenCAD2D PNG · raster, built in".</summary>
        public string PlotterText => PlotDeviceText.Plotter(_settings.DeviceName, IsRaster, IsPrinter);

        /// <summary>
        /// Gets where it writes: File, or for a printer of Windows its port or share where it says
        /// (<c>USB001</c>, <c>\\office-srv\Office printer</c>), else Printer, or Network printer when it is on the network.
        /// </summary>
        public string WhereText =>
            IsPrinter
                ? (
                    SelectedPrinter == null
                        ? CadTexts.Get("ui.plot-dialog.where-printer")
                        : PlotDeviceText.Where(SelectedPrinter)
                )
                : CadTexts.Get("ui.plot-dialog.where-file");

        /// <summary>Gets what it does.</summary>
        public string DescriptionText => PlotDeviceText.Description(_settings.DeviceName, IsPrinter);

        /// <summary>
        /// Gets the entries of the Paper size list: the ISO and ANSI sheets for the PDF plotter; for a raster device the sizes
        /// in pixels built in, those of the user's own, and Custom… last (<see cref="CadPaper.CustomPixelsChoice"/>).
        /// </summary>
        public IReadOnlyList<CadPaper> Papers { get; private set; }

        /// <summary>
        /// Gets or sets the sheet chosen. Custom… shows Custom Image Size (<see cref="ShowCustomSize"/>): OK adds the size to
        /// the list, chooses it and raises <see cref="CustomSizeMade"/>; Cancel keeps the size chosen before.
        /// </summary>
        public CadPaper Paper
        {
            get => Papers.FirstOrDefault(p => p.IsSameAs(_settings.Paper)) ?? _settings.Paper;
            set
            {
                if (value == null || value.IsSameAs(_settings.Paper))
                {
                    return;
                }

                if (value.IsCustomChoice)
                {
                    var custom = new CustomImageSizeViewModel(_settings.Paper);

                    if (ShowCustomSize != null && ShowCustomSize(custom) && custom.CanOk)
                    {
                        CadPaper made = custom.Size;

                        if (!CadPaper.PixelSizes.Contains(made))
                        {
                            _customSizes.RemoveAll(p => p.IsSameAs(made));
                            _customSizes.Insert(0, made);
                            CustomSizeMade?.Invoke(this, made);
                        }

                        _settings.Paper = made;
                        Papers = PapersOf(_settings);
                        Raise(nameof(Papers));
                    }

                    Refresh();
                    return;
                }

                _settings.Paper = value;

                if (!value.IsPixels && !_settings.IsPrinter)
                {
                    _mmPaper = value;
                }

                Refresh();
            }
        }

        /// <summary>Gets the width of the sheet as it lies, over the small picture of it: "420 MM", or for an image "1920 PIXELS".</summary>
        public string SheetWidthText => Whole(Page.SheetWidth) + (IsRaster ? " PIXELS" : " MM");

        /// <summary>Gets the height of the sheet as it lies, beside the picture: "297".</summary>
        public string SheetHeightText => Whole(Page.SheetHeight);

        /// <summary>Gets the width of the small picture of the sheet, in pixels: the sheet's shape within 92 by 66.</summary>
        public double SheetPictureWidth => PictureScale * Page.SheetWidth;

        /// <summary>Gets the height of the small picture of the sheet, in pixels.</summary>
        public double SheetPictureHeight => PictureScale * Page.SheetHeight;

        /// <summary>Gets the printable area inside the picture, as the margins in pixels: left, top, right, bottom.</summary>
        public System.Windows.Thickness SheetPictureMargins
        {
            get
            {
                CadPlotPage page = Page;
                double k = PictureScale;
                return new System.Windows.Thickness(
                    page.Printable.MinX * k,
                    (page.SheetHeight - page.Printable.MaxY) * k,
                    (page.SheetWidth - page.Printable.MaxX) * k,
                    page.Printable.MinY * k
                );
            }
        }

        /// <summary>Gets the entries of the What to plot list: Display, Extents, Limits and Window (omitted in the Page Setup Manager's form when no window is saved), Layout in place of Limits in a layout.</summary>
        public IReadOnlyList<PlotAreaRow> Areas { get; private set; }

        /// <summary>Gets or sets the entry chosen.</summary>
        public PlotAreaRow Area
        {
            get => Areas.FirstOrDefault(a => a.Area == _settings.Area) ?? Areas[0];
            set
            {
                if (value != null && value.IsEnabled && value.Area != _settings.Area)
                {
                    _settings.Area = value.Area;
                    ChooseView();
                    Refresh();
                }
            }
        }

        /// <summary>Gets whether the area is a window: the Window&lt; button and its corners are shown.</summary>
        public bool IsWindow => _settings.Area == CadPlotArea.Window;

        /// <summary>Gets the named views the plot can take, as the View list of the Plot area shows them: those of the space's kind, by name; empty where there are none, which greys View in What to plot.</summary>
        public IReadOnlyList<string> ViewNames { get; }

        /// <summary>Gets whether the area is a named view: the View list is shown.</summary>
        public bool IsView => _settings.Area == CadPlotArea.View;

        /// <summary>Gets or sets the named view plotted; the first of <see cref="ViewNames"/> when View is chosen first.</summary>
        public string ViewName
        {
            get => _settings.ViewName;
            set
            {
                string found = ViewNames.FirstOrDefault(v =>
                    string.Equals(v, value, StringComparison.OrdinalIgnoreCase)
                );

                if (found != null && found != _settings.ViewName)
                {
                    _settings.ViewName = found;
                    Refresh();
                }
            }
        }

        /// <summary>
        /// Makes the settings' view one of the drawing's where the area is View: the name it has as the drawing spells it, else
        /// the first view; with no view the area falls back to the display, as View is greyed then.
        /// </summary>
        private void ChooseView()
        {
            if (_settings.Area != CadPlotArea.View)
            {
                return;
            }

            if (ViewNames.Count == 0)
            {
                _settings.Area = CadPlotArea.Display;
                return;
            }

            _settings.ViewName = ViewNames.FirstOrDefault(v =>
                string.Equals(v, _settings.ViewName, StringComparison.OrdinalIgnoreCase)
            ) ?? ViewNames[0];
        }

        /// <summary>Gets the corners of the window, as "From (120, 60) to (7 620, 5 360)"; empty where none is picked.</summary>
        public string WindowText
        {
            get
            {
                DisplayBox w = _settings.Window;
                return w.IsEmpty
                    ? string.Empty
                    : CadTexts.Format(
                        "ui.plot-dialog.from-to",
                        Spaced0(w.MinX),
                        Spaced0(w.MinY),
                        Spaced0(w.MaxX),
                        Spaced0(w.MaxY)
                    );
            }
        }

        /// <summary>
        /// Gets or sets whether the dialog closes for a window to be picked on the canvas, as Window&lt; does: the window then
        /// passes the settings back to the command, which asks the two corners and shows the dialog again.
        /// </summary>
        public bool PicksWindow { get; set; }

        /// <summary>Gets or sets whether the plot is centred on the printable area.</summary>
        public bool Centered
        {
            get => _settings.Centered && _settings.Area != CadPlotArea.Layout;
            set
            {
                _settings.Centered = value;
                Refresh();
            }
        }

        /// <summary>Gets whether Center the plot can be ticked: not for a layout plotted as its sheet.</summary>
        public bool IsCenterEnabled => _settings.Area != CadPlotArea.Layout;

        /// <summary>Gets whether the offsets are typed: where the plot is not centred.</summary>
        public bool IsOffsetEnabled => !Centered;

        /// <summary>Gets or sets the offset to the right, in millimetres, "0.00"; the one centring gives where the plot is centred.</summary>
        public string OffsetXText
        {
            get => _offsetXText;
            set
            {
                _offsetXText = value;

                if (TryNumber(value, out double x))
                {
                    _settings.OffsetX = x;
                    RefreshPicture();
                }

                Raise(nameof(OffsetXText));
            }
        }

        /// <summary>Gets or sets the offset upward, in millimetres.</summary>
        public string OffsetYText
        {
            get => _offsetYText;
            set
            {
                _offsetYText = value;

                if (TryNumber(value, out double y))
                {
                    _settings.OffsetY = y;
                    RefreshPicture();
                }

                Raise(nameof(OffsetYText));
            }
        }

        /// <summary>Gets or sets whether the plot fills the printable area.</summary>
        public bool FitToPaper
        {
            get => _settings.FitToPaper;
            set
            {
                _settings.FitToPaper = value;
                Refresh();
            }
        }

        /// <summary>Gets whether a scale is chosen or typed: where the plot is not fitted.</summary>
        public bool IsScaleEnabled => !_settings.FitToPaper;

        /// <summary>Gets the scales of the list: 1:1 to 1:1000, the drawing's own, then Custom.</summary>
        public IReadOnlyList<CadPlotScale> Scales { get; }

        /// <summary>Gets the names the Scale list shows.</summary>
        public IReadOnlyList<string> ScaleNames { get; }

        /// <summary>Gets or sets the scale chosen by its name; Custom where the units typed are none of the list's.</summary>
        public string ScaleName
        {
            get
            {
                double ratio = _settings.PaperUnits / _settings.DrawingUnits;
                CadPlotScale scale = Scales.FirstOrDefault(s =>
                    Math.Abs(s.PaperUnits / s.DrawingUnits - ratio) <= 1E-9 * ratio
                );
                return _settings.FitToPaper || scale == null ? CustomScale : scale.Name;
            }
            set
            {
                CadPlotScale scale = Scales.FirstOrDefault(s => s.Name == value);

                if (scale != null)
                {
                    _settings.PaperUnits = scale.PaperUnits;
                    _settings.DrawingUnits = scale.DrawingUnits;
                    Refresh();
                }
            }
        }

        /// <summary>Gets or sets the millimetres of the scale, "1"; that of the fitted scale where the plot is fitted.</summary>
        public string PaperUnitsText
        {
            get => _paperUnitsText;
            set
            {
                _paperUnitsText = value;

                if (TryNumber(value, out double units) && units > 0.0)
                {
                    _settings.PaperUnits = units;
                    HoldTyped(nameof(PaperUnitsText));
                }

                Raise(nameof(PaperUnitsText));
            }
        }

        /// <summary>Gets or sets the drawing units of the scale, "20"; those of the fitted scale where the plot is fitted, as "18.47".</summary>
        public string DrawingUnitsText
        {
            get => _drawingUnitsText;
            set
            {
                _drawingUnitsText = value;

                if (TryNumber(value, out double units) && units > 0.0)
                {
                    _settings.DrawingUnits = units;
                    HoldTyped(nameof(DrawingUnitsText));
                }

                Raise(nameof(DrawingUnitsText));
            }
        }

        /// <summary>Gets or sets whether the lineweights are scaled with the plot.</summary>
        public bool ScaleLineweights
        {
            get => _settings.ScaleLineweights;
            set
            {
                _settings.ScaleLineweights = value;
                Raise(nameof(ScaleLineweights));
            }
        }

        /// <summary>Gets the plot style tables: Monochrome, Grayscale, None.</summary>
        public IReadOnlyList<CadPlotStyleTable> StyleTables { get; }

        /// <summary>Gets or sets the plot style table.</summary>
        public CadPlotStyleTable StyleTable
        {
            get => _settings.StyleTable;
            set
            {
                _settings.StyleTable = value;
                RaiseStyleSheet();
            }
        }

        /// <summary>Gets or sets whether the lines plot at their lineweights (Plot object lineweights).</summary>
        public bool PlotLineweights
        {
            get => _settings.PlotLineweights;
            set
            {
                _settings.PlotLineweights = value;
                Raise(nameof(PlotLineweights));
            }
        }

        /// <summary>Gets or sets whether transparency is plotted; the plot is the same either way, the display lists holding none.</summary>
        public bool PlotTransparency
        {
            get => _settings.PlotTransparency;
            set
            {
                _settings.PlotTransparency = value;
                Raise(nameof(PlotTransparency));
            }
        }

        /// <summary>
        /// Gets or sets the session's plot stamp, which "Plot stamp on" switches and the Plot Stamp Settings button edits; the
        /// window gives it, and with none a stamp of AutoCAD's start-up values is used.
        /// </summary>
        public CadPlotStamp SessionStamp { get; set; }

        /// <summary>Gets or sets how the window shows the Plot Stamp dialog: true when OK was pressed.</summary>
        public Func<PlotStampViewModel, bool> EditPlotStamp { get; set; }

        private CadPlotStamp _localStamp;

        /// <summary>Gets or sets whether the plot is stamped (Plot stamp on); the plot carries a copy of the session's stamp.</summary>
        public bool PlotStampOn
        {
            get => _settings.PlotStamp != null;
            set
            {
                CadPlotStamp stamp = null;

                if (value)
                {
                    stamp = (SessionStamp ?? _localStamp ?? new CadPlotStamp()).Clone();
                    stamp.On = true;
                }

                _settings.PlotStamp = stamp;
                Raise(nameof(PlotStampOn));
            }
        }

        /// <summary>Plot Stamp Settings…: the Plot Stamp dialog over the session's stamp; on OK the stamp and this plot take what it set.</summary>
        /// <returns>True where OK was pressed.</returns>
        public bool PlotStampSettings()
        {
            if (EditPlotStamp == null)
            {
                return false;
            }

            CadPlotStamp edited = (SessionStamp ?? _localStamp ?? _settings.PlotStamp ?? new CadPlotStamp()).Clone();

            if (!EditPlotStamp(new PlotStampViewModel(edited)))
            {
                return false;
            }

            if (SessionStamp != null)
            {
                SessionStamp.CopyFrom(edited);
            }
            else
            {
                _localStamp = edited;
            }

            PlotStampOn = PlotStampOn;
            return true;
        }

        /// <summary>Gets or sets whether the plot style table is used (Plot with plot styles).</summary>
        public bool PlotWithPlotStyles
        {
            get => _settings.PlotWithPlotStyles;
            set
            {
                _settings.PlotWithPlotStyles = value;
                Raise(nameof(PlotWithPlotStyles));
            }
        }

        /// <summary>Gets or sets whether OK writes the page setup into the layout too (Save changes to layout).</summary>
        public bool SaveChangesToLayout
        {
            get => _saveChanges;
            set => Set(ref _saveChanges, value);
        }

        /// <summary>Gets or sets whether the sheet lies on its side.</summary>
        public bool Landscape
        {
            get => _settings.Landscape;
            set
            {
                if (value != _settings.Landscape)
                {
                    _settings.Landscape = value;
                    Refresh();
                }
            }
        }

        /// <summary>Gets or sets whether the sheet stands upright.</summary>
        public bool Portrait
        {
            get => !_settings.Landscape;
            set => Landscape = !value;
        }

        /// <summary>Gets or sets whether the plot is turned half round.</summary>
        public bool UpsideDown
        {
            get => _settings.UpsideDown;
            set
            {
                _settings.UpsideDown = value;
                Refresh();
            }
        }

        /// <summary>Gets the turn of the letter A beside the orientation: 0 for landscape, 90 upright, 180 more upside down.</summary>
        public double OrientationAngle => (_settings.Landscape ? 0.0 : 90.0) + (_settings.UpsideDown ? 180.0 : 0.0);

        /// <summary>Gets the plot as the dialog lays it on its sheet now.</summary>
        public CadPlotPage Page
        {
            get
            {
                if (_pageHolds == 0)
                {
                    return CadPlotPage.Compute(Document, Space, _settings, _job.Display);
                }

                return _heldPage ?? (_heldPage = CadPlotPage.Compute(Document, Space, _settings, _job.Display));
            }
        }

        /// <summary>How many refreshes are running; the page is laid once for all of them, as the settings do not change in them, and not kept after.</summary>
        private int _pageHolds;

        private CadPlotPage _heldPage;

        /// <summary>Runs a refresh with the page laid once: it reads the page a dozen times, each a layout drawn again where a viewport is maximized.</summary>
        private void WithPageHeld(Action refresh)
        {
            _pageHolds++;

            try
            {
                refresh();
            }
            finally
            {
                if (--_pageHolds == 0)
                {
                    _heldPage = null;
                }
            }
        }

        private void Refresh() => WithPageHeld(RefreshAll);

        private void RefreshScale() => WithPageHeld(RefreshScaleOnly);

        /// <summary>The scale refreshed from a box being typed in: that box keeps its text, so "25." is not cut to "25".</summary>
        private void HoldTyped(string box)
        {
            _typedScaleBox = box;

            try
            {
                RefreshScale();
            }
            finally
            {
                _typedScaleBox = null;
            }
        }

        private void RefreshPicture() => WithPageHeld(RefreshPictureOnly);

        /// <summary>Gets whether there is something to plot.</summary>
        public bool CanPlot => !Page.IsEmpty;

        /// <summary>Gets whether OK can be pressed: always in PAGESETUP's form (even on an empty drawing), else where there is something to plot (<see cref="CanPlot"/>).</summary>
        public bool CanAccept => IsPageSetup || CanPlot;

        /// <summary>Gets the file a plot is offered as: the drawing's name and the space's, "plan-level2-Model.pdf".</summary>
        public string SuggestedFileName
        {
            get
            {
                string extension =
                    string.Equals(_settings.DeviceName, CadPlotSettings.PngDevice, StringComparison.OrdinalIgnoreCase)
                        ? ".png"
                    : string.Equals(_settings.DeviceName, CadPlotSettings.JpgDevice, StringComparison.OrdinalIgnoreCase)
                        ? ".jpg"
                    : ".pdf";
                string name = System.IO.Path.GetFileNameWithoutExtension(Document.Title) + "-" + Space.Name + extension;

                foreach (char bad in System.IO.Path.GetInvalidFileNameChars())
                {
                    name = name.Replace(bad, '_');
                }

                return name;
            }
        }

        /// <summary>Gets the folder a plot is offered in: the drawing's, none for a drawing of no file.</summary>
        public string SuggestedFolder => Document.HasFile ? System.IO.Path.GetDirectoryName(Document.FileName) : null;

        /// <summary>
        /// Writes the page setup into the space's layout as Apply to Layout does: one undo step named PLOT, the layout's sheet
        /// moved with it.
        /// </summary>
        /// <returns>What came of the edit.</returns>
        public CadEditResult ApplyToLayout() => _settings.ApplyTo(Document, Space);

        /// <summary>
        /// Writes the page setup as it is into the named page setup this form edits (<see cref="PageSetupName"/>), one undo step
        /// named PAGESETUP: what OK does in the Page Setup Manager's Modify… and New….
        /// </summary>
        /// <returns>What came of the edit; refused where this form edits the layout's own page setup.</returns>
        public CadEditResult SaveToPageSetup() =>
            PageSetupName == null
                ? CadEditResult.Refuse(CadTexts.Get("ui.plot-dialog.this-page-setup-is-the-layouts"))
                : _settings.SaveAsPageSetup(Document, PageSetupName, Space.IsModel);

        /// <summary>
        /// Keeps the page setup as the dialog has it as a named page setup of the drawing, as Add… does, one undo step named
        /// PAGESETUP; the name is then the one chosen in the Page setup list. A name the drawing has is replaced.
        /// </summary>
        /// <param name="name">The name, trimmed.</param>
        /// <returns>What came of the edit; refused where the name is not a good one.</returns>
        public CadEditResult AddPageSetup(string name)
        {
            CadEditResult result = _settings.SaveAsPageSetup(Document, name, Space.IsModel);

            if (result.Succeeded)
            {
                PageSetups = PageSetupList();
                _pageSetup = CadPlotSettings
                    .PageSetupNames(Document)
                    .First(n => string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));
                Raise(nameof(PageSetups));
                Raise(nameof(PageSetup));
            }

            return result;
        }

        /// <summary>
        /// Asks the name of a new page setup (<see cref="ShowPageSetupName"/>) and keeps the page setup as the dialog has it
        /// under it, as Add… does.
        /// </summary>
        /// <returns>What came of the edit; null where no name was given or the window does not ask.</returns>
        public CadEditResult AskAndAddPageSetup()
        {
            if (ShowPageSetupName == null || !CanAddPageSetup)
            {
                return null;
            }

            var asked = new PageSetupNameViewModel(
                CadTexts.Get("ui.plot-dialog.title.add-page-setup"),
                CadPlotSettings.PageSetupNames(Document)
            );

            if (AskImportFile != null && ShowImport != null)
            {
                asked.ImportPageSetups = ImportPageSetups;
            }

            return ShowPageSetupName(asked) && asked.CanOk ? AddPageSetup(asked.Name) : null;
        }

        /// <summary>
        /// Gets or sets how the window asks the drawing Import… of Add Page Setup copies page setups from, as its Select File
        /// dialog: the path, or null where it was cancelled. Null for none, when Import… is not offered.
        /// </summary>
        public Func<string> AskImportFile { get; set; }

        /// <summary>Gets or sets how the window shows Import Page Setups: true where OK was pressed. Null for none, when Import… is not offered.</summary>
        public Func<ImportPageSetupsViewModel, bool> ShowImport { get; set; }

        /// <summary>
        /// Import… of Add Page Setup: copies page setups of another drawing in, as the Page Setup Manager's Import… does, and
        /// lists them in the Page setup list.
        /// </summary>
        /// <returns>The names the drawing has now, for the name box to refuse; null where nothing was imported.</returns>
        private IEnumerable<string> ImportPageSetups()
        {
            var manager = new PageSetupManagerViewModel(Document, Space, _printers)
            {
                AskImportFile = AskImportFile,
                ShowImport = ShowImport,
            };
            CadEditResult result = manager.Import();

            if (result == null || !result.Succeeded)
            {
                return null;
            }

            PageSetups = PageSetupList();
            Raise(nameof(PageSetups));
            Raise(nameof(PageSetup));
            return CadPlotSettings.PageSetupNames(Document);
        }

        /// <summary>
        /// Prints the plot on the printer of Windows chosen, as OK does for one: the page drawn on its sheet and handed to the
        /// printer with the paper, the turn and the copies; the page setup written into the layout first where Save changes
        /// to layout is ticked. No file is written.
        /// </summary>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no printer of Windows is chosen, Plot to file is ticked for it (not supported), there is nothing to plot, or the printer cannot take the job.</exception>
        public CadPlotPage Print()
        {
            IPlotPrinter printer = SelectedPrinter
                ?? throw new InvalidOperationException(CadTexts.Get("ui.plot-dialog.no-printer-of-windows-is-chosen"));

            if (_plotToFile)
            {
                throw new InvalidOperationException(CadTexts.Get("ui.plot-dialog.plot-to-file-is-not-supported-2"));
            }

            if (_saveChanges)
            {
                ApplyToLayout();
            }

            _copiesText = null;
            Raise(nameof(CopiesText));
            DrawingVisual visual = CadPrintWriter.CreatePage(
                Document,
                Space,
                _settings,
                _job.Display,
                out CadPlotPage page
            );
            printer.Print(
                new PlotPrintJob(
                    Document.Title + " - " + Space.Name,
                    _settings.Paper,
                    page.SheetWidth,
                    page.SheetHeight,
                    Copies,
                    visual
                )
            );
            return page;
        }

        /// <summary>
        /// Plots as OK does, to a PDF or, with a raster device, to a PNG or a JPEG of the size in pixels: the file written,
        /// and the page setup written into the layout first where Save changes to layout is ticked.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when there is nothing to plot.</exception>
        public CadPlotPage Plot(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (_saveChanges)
            {
                ApplyToLayout();
            }

            return Write(path, Document, Space, _settings, _job.Display);
        }

        // The telling of a plot to a printer, which no writer of a file sees: null where nobody listens.
        internal CadPlotListening.Told Listened() =>
            CadPlotListening.File(
                new[] { Document },
                new[] { new CadPlotJob(Space, _settings, _job.Display, null) },
                string.Empty
            );

        /// <summary>A plot written by the writer of its device: the image writer for OpenCAD2D PNG and JPG, else the PDF writer.</summary>
        internal static CadPlotPage Write(
            string path,
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        ) =>
            settings.IsRaster
                ? CadRasterWriter.WritePlot(path, document, space, settings, display)
                : CadPdfWriter.Write(path, document, space, settings, display);

        /// <summary>Makes the preview of the plot as the dialog has it, as Preview… shows it.</summary>
        /// <returns>The preview.</returns>
        public PlotPreviewViewModel CreatePreview() =>
            new PlotPreviewViewModel(Document, Space, _settings, _job.Display) { GroundRgb = PreviewGround };

        /// <summary>
        /// Gets or sets how the window shows the preview of Preview…, over the dialog and left open on its Plot or Close: true
        /// where Plot was chosen. Null for none, when Preview… does nothing.
        /// </summary>
        public Func<PlotPreviewViewModel, bool> ShowPreview { get; set; }

        /// <summary>Hands the settings back to the command where the dialog closed to have a window picked, or with FILEDIA 0 for the command to ask the file.</summary>
        internal void HandBack(bool asksFile = false)
        {
            _job.Settings = _settings.Clone();
            _job.PicksWindow = PicksWindow;
            _job.AsksFile = asksFile;
        }

        /// <summary>The Page setup list: &lt;None&gt;, then the drawing's by name.</summary>
        private IReadOnlyList<string> PageSetupList() =>
            new[] { NoPageSetup }.Concat(CadPlotSettings.PageSetupNames(Document, Space)).ToList();

        /// <summary>The rows of a list of plotters: None greyed, OpenCAD2D PDF, PNG and JPG, then the printers of Windows.</summary>
        internal static List<PlotDeviceRow> DeviceRows(IEnumerable<IPlotPrinter> printers)
        {
            var devices = new List<PlotDeviceRow>
            {
                new PlotDeviceRow(NoStyleSheetText, string.Empty, false, false),
                new PlotDeviceRow(
                    CadPlotSettings.PdfDevice,
                    CadTexts.Get("ui.plot-dialog.built-in-vector"),
                    true,
                    false
                ),
                new PlotDeviceRow(
                    CadPlotSettings.PngDevice,
                    CadTexts.Get("ui.plot-dialog.built-in-raster"),
                    true,
                    false
                ),
                new PlotDeviceRow(
                    CadPlotSettings.JpgDevice,
                    CadTexts.Get("ui.plot-dialog.built-in-raster"),
                    true,
                    false
                ),
            };

            bool first = true;

            foreach (IPlotPrinter printer in printers)
            {
                devices.Add(new PlotDeviceRow(printer.Name, PlotDeviceText.Hint(printer), true, first, printer));
                first = false;
            }

            return devices;
        }

        /// <summary>The printer of Windows of a name, letters of either case the same; null for none, or a plotter of the presenter's own.</summary>
        private IPlotPrinter PrinterNamed(string name) =>
            string.IsNullOrEmpty(name)
                ? null
                : _printers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// The printer picked is asked for its sheets again, as AutoCAD reads a device's media when the device is picked: a
        /// sheet added to the driver in Windows shows when the printer is chosen again. The other printers keep theirs.
        /// </summary>
        private void ForgetPapers(IPlotPrinter printer)
        {
            _printerPapers.Remove(printer.Name);
            (printer as IPlotPaperKeeper)?.ForgetPapers();
        }

        /// <summary>The sheets a printer lists, asked once; the PDF plotter's where it lists none or cannot say.</summary>
        private IReadOnlyList<CadPaper> PrinterPapers(IPlotPrinter printer)
        {
            if (printer == null)
            {
                return CadPaper.Standard;
            }

            if (!_printerPapers.TryGetValue(printer.Name, out IReadOnlyList<CadPaper> papers))
            {
                try
                {
                    papers = printer.GetPapers() ?? Array.Empty<CadPaper>();
                }
                catch (Exception exception)
                {
                    GeometryHelperLog.Warn(
                        "PlotDialogViewModel: the sheets of " + printer.Name + " could not be listed.",
                        exception
                    );
                    papers = Array.Empty<CadPaper>();
                }

                _printerPapers[printer.Name] = papers.Count == 0 ? CadPaper.Standard : papers;
            }

            return _printerPapers[printer.Name];
        }

        /// <summary>The sheet of a list that is the size of a wanted one in either turn, to a millimetre; else the list's first.</summary>
        internal static CadPaper ClosestPaper(IReadOnlyList<CadPaper> papers, CadPaper wanted) =>
            CadPaper.ClosestIn(papers, wanted);

        /// <summary>
        /// Settings made to use a plotter this dialog has: the printer of Windows they were read with (or already use) where
        /// the computer has it, on a sheet of its list; else the presenter's own plotter, a raster device as it was and the
        /// PDF one for anything else.
        /// </summary>
        private void UseKnownDevice(CadPlotSettings settings)
        {
            IPlotPrinter printer = PrinterNamed(
                settings.IsPrinter ? settings.DeviceName
                : settings.IsRaster ? null
                : settings.SavedPlotter
            );

            if (printer != null)
            {
                CadPaper wanted = settings.Paper.IsPixels ? CadPaper.Default : settings.Paper;
                settings.UsePrinter(printer.Name);
                settings.Paper = ClosestPaper(PrinterPapers(printer), wanted);
            }
            else
            {
                settings.UseDevice(settings.IsRaster ? settings.DeviceName : CadPlotSettings.PdfDevice);
            }
        }

        private double PictureScale
        {
            get
            {
                CadPlotPage page = Page;
                return Math.Min(92.0 / page.SheetWidth, 66.0 / page.SheetHeight);
            }
        }

        /// <summary>The entries of the Paper size list for the settings' device.</summary>
        private IReadOnlyList<CadPaper> PapersOf(CadPlotSettings settings)
        {
            var papers = new List<CadPaper>(
                settings.IsRaster ? CadPaper.PixelSizes.Concat(_customSizes)
                : settings.IsPrinter ? PrinterPapers(PrinterNamed(settings.DeviceName))
                : CadPaper.Standard
            );

            CadPaper.IncludeIn(papers, settings.Paper);

            if (settings.IsRaster)
            {
                papers.Add(CadPaper.CustomPixelsChoice);
            }

            return papers;
        }

        /// <summary>The plotter changed: the Paper size list made again for it, then every field.</summary>
        private void RefreshDevice()
        {
            Papers = PapersOf(_settings);
            Raise(nameof(Papers));
            _copiesText = null;

            foreach (
                string name in new[]
                {
                    nameof(Device),
                    nameof(IsRaster),
                    nameof(IsPrinter),
                    nameof(PlotsToFile),
                    nameof(IsPlotToFileEnabled),
                    nameof(PlotToFileText),
                    nameof(IsCopiesEnabled),
                    nameof(CopiesText),
                    nameof(WhereText),
                    nameof(PlotterText),
                    nameof(DescriptionText),
                    nameof(OffsetUnit),
                    nameof(ScaleUnit),
                    nameof(DpiText),
                    nameof(ShadeNote),
                    nameof(StyleNote),
                    nameof(SuggestedFileName),
                }
            )
            {
                Raise(name);
            }

            Refresh();
        }

        /// <summary>Every field read again from the settings, the offsets and a fitted scale as the sheet now gives them.</summary>
        private void RefreshAll()
        {
            RefreshScale();
            CadPlotPage page = Page;
            double x = Centered ? page.OffsetX : _settings.OffsetX;
            double y = Centered ? page.OffsetY : _settings.OffsetY;
            _offsetXText = x.ToString("0.00", CultureInfo.InvariantCulture);
            _offsetYText = y.ToString("0.00", CultureInfo.InvariantCulture);

            foreach (
                string name in new[]
                {
                    nameof(Paper),
                    nameof(Area),
                    nameof(IsWindow),
                    nameof(IsView),
                    nameof(ViewName),
                    nameof(WindowText),
                    nameof(Centered),
                    nameof(IsCenterEnabled),
                    nameof(IsOffsetEnabled),
                    nameof(OffsetXText),
                    nameof(OffsetYText),
                    nameof(FitToPaper),
                    nameof(PlotLineweights),
                    nameof(PlotTransparency),
                    nameof(PlotWithPlotStyles),
                    nameof(Landscape),
                    nameof(Portrait),
                    nameof(UpsideDown),
                    nameof(OrientationAngle),
                    nameof(ScaleLineweights),
                }
            )
            {
                Raise(name);
            }

            RaiseStyleSheet();
            RefreshPicture();
        }

        private void RefreshScaleOnly()
        {
            string typedPaper = _paperUnitsText;
            string typedDrawing = _drawingUnitsText;

            if (_settings.FitToPaper)
            {
                CadPlotPage page = Page;
                _paperUnitsText = "1";
                _drawingUnitsText = page.IsEmpty
                    ? string.Empty
                    : (1.0 / page.Scale).ToString("0.##", CultureInfo.InvariantCulture);
            }
            else
            {
                _paperUnitsText = _settings.PaperUnits.ToString("0.####", CultureInfo.InvariantCulture);
                _drawingUnitsText = _settings.DrawingUnits.ToString("0.####", CultureInfo.InvariantCulture);
            }

            if (_typedScaleBox == nameof(PaperUnitsText))
            {
                _paperUnitsText = typedPaper;
            }
            else if (_typedScaleBox == nameof(DrawingUnitsText))
            {
                _drawingUnitsText = typedDrawing;
            }

            Raise(nameof(PaperUnitsText));
            Raise(nameof(DrawingUnitsText));
            Raise(nameof(ScaleName));
            Raise(nameof(IsScaleEnabled));
            RefreshPicture();
        }

        private bool HasSavedWindow => _settings.HasValidWindow;

        private void DropUnpickableWindow()
        {
            if (_settings.Area == CadPlotArea.Window && !CanPickWindow && !HasSavedWindow)
            {
                _settings.Area = Space.IsModel ? CadPlotArea.Extents : CadPlotArea.Layout;
            }
        }

        private IReadOnlyList<PlotAreaRow> AreasOf()
        {
            var view = new PlotAreaRow(
                CadPlotArea.View,
                ViewNames.Count > 0
                    ? CadTexts.Get("ui.plot-dialog.a-named-view")
                    : CadTexts.Get("ui.plot-dialog.no-named-view"),
                ViewNames.Count > 0
            );
            var list = Space.IsModel
                ? new List<PlotAreaRow>
                {
                    new PlotAreaRow(CadPlotArea.Display, CadTexts.Get("ui.plot-dialog.what-the-view-shows")),
                    new PlotAreaRow(CadPlotArea.Extents, CadTexts.Get("ui.plot-dialog.every-object")),
                    new PlotAreaRow(CadPlotArea.Limits, CadTexts.Get("ui.plot-dialog.limmin-to-limmax")),
                    view,
                }
                : new List<PlotAreaRow>
                {
                    new PlotAreaRow(CadPlotArea.Display, CadTexts.Get("ui.plot-dialog.what-the-view-shows")),
                    new PlotAreaRow(CadPlotArea.Extents, CadTexts.Get("ui.plot-dialog.every-object")),
                    new PlotAreaRow(CadPlotArea.Layout, CadTexts.Get("ui.plot-dialog.the-sheet")),
                    view,
                };

            if (CanPickWindow || HasSavedWindow)
            {
                list.Add(new PlotAreaRow(CadPlotArea.Window, CadTexts.Get("ui.plot-dialog.two-points")));
            }

            return list;
        }

        private void RefreshAreas()
        {
            Areas = AreasOf();
            DropUnpickableWindow();
            Raise(nameof(Areas));
            Raise(nameof(Area));
            Raise(nameof(IsWindow));
            RefreshPicture();
        }

        private void RefreshPictureOnly()
        {
            Raise(nameof(SheetWidthText));
            Raise(nameof(SheetHeightText));
            Raise(nameof(SheetPictureWidth));
            Raise(nameof(SheetPictureHeight));
            Raise(nameof(SheetPictureMargins));
            Raise(nameof(CanPlot));
            Raise(nameof(CanAccept));
        }

        private static bool TryNumber(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        private static string Whole(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        private static string Spaced0(double value) => value.ToString("#,0.##", Spaced);
    }
}
