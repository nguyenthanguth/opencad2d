using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>The steps of the Create Layout wizard, in their order.</summary>
    public enum LayoutWizardStep
    {
        /// <summary>Begin: the layout's name.</summary>
        Begin,

        /// <summary>Printer: the plotter.</summary>
        Printer,

        /// <summary>Paper Size.</summary>
        PaperSize,

        /// <summary>Orientation.</summary>
        Orientation,

        /// <summary>Title Block.</summary>
        TitleBlock,

        /// <summary>Define Viewports.</summary>
        Viewports,

        /// <summary>Pick Location.</summary>
        Location,

        /// <summary>Finish.</summary>
        Finish,
    }

    /// <summary>A step of the wizard's list: its name, whether it is passed and whether the wizard is at it.</summary>
    public sealed class LayoutWizardStepRow
    {
        internal LayoutWizardStepRow(string title, bool isPassed, bool isCurrent)
        {
            Title = title;
            IsPassed = isPassed;
            IsCurrent = isCurrent;
        }

        /// <summary>Gets the step's name, as the title gives it after "Create Layout - ".</summary>
        public string Title { get; }

        /// <summary>Gets whether the step is passed, which its tick says.</summary>
        public bool IsPassed { get; }

        /// <summary>Gets whether the wizard is at this step.</summary>
        public bool IsCurrent { get; }
    }

    /// <summary>A title block of the list: None, or a drawing of the folder.</summary>
    public sealed class LayoutWizardTitleRow : ObservableObject
    {
        private bool _tooLarge;

        internal LayoutWizardTitleRow(string path)
        {
            Path = path;
            Name = path == null ? CadTexts.Get("ui.common.none") : System.IO.Path.GetFileName(path);
        }

        /// <summary>Gets the drawing's file; null for None.</summary>
        public string Path { get; }

        /// <summary>Gets the file's name, or "None".</summary>
        public string Name { get; }

        /// <summary>Gets the size the drawing draws from its origin, null before it is read or where it cannot be.</summary>
        internal DisplayBox? Extents { get; set; }

        /// <summary>The units of the drawing (INSUNITS), read with its size.</summary>
        internal DxfUnits Units { get; set; }

        /// <summary>Gets whether the drawing passes the sheet chosen, which the row says as "too large"; it may still be chosen.</summary>
        public bool IsTooLarge
        {
            get => _tooLarge;
            internal set => Set(ref _tooLarge, value);
        }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>A line of the Finish page's table.</summary>
    public sealed class LayoutWizardSummaryRow
    {
        internal LayoutWizardSummaryRow(string name, string value)
        {
            Name = name;
            Value = value;
        }

        /// <summary>Gets what the line tells.</summary>
        public string Name { get; }

        /// <summary>Gets its value.</summary>
        public string Value { get; }
    }

    /// <summary>
    /// The Create Layout wizard (LAYOUTWIZARD): the eight steps over the request its command hands the window. Nothing is written
    /// before Finish, which closes the wizard with OK; Select location closes it with PickPoint and the command shows it again.
    /// The layout is made by <see cref="CadLayoutWizard"/>.
    /// </summary>
    public sealed class LayoutWizardViewModel : ObservableObject
    {
        private static readonly string[] Titles =
        {
            CadTexts.Get("ui.layout-wizard.step-begin"),
            CadTexts.Get("ui.layout-wizard.step-printer"),
            CadTexts.Get("ui.layout-wizard.paper-size"),
            CadTexts.Get("ui.layout-wizard.step-orientation"),
            CadTexts.Get("ui.layout-wizard.title-block"),
            CadTexts.Get("ui.layout-wizard.define-viewports"),
            CadTexts.Get("ui.layout-wizard.pick-location"),
            CadTexts.Get("ui.layout-wizard.step-finish"),
        };

        private static readonly string ScaledToFit = CadTexts.Get("ui.layout-wizard.scaled-to-fit");

        private readonly List<IPlotPrinter> _printers;
        private readonly Dictionary<string, IReadOnlyList<CadPaper>> _printerPapers = new Dictionary<
            string,
            IReadOnlyList<CadPaper>
        >(StringComparer.OrdinalIgnoreCase);

        private LayoutWizardStep _step;
        private string _folder;
        private LayoutWizardTitleRow _titleBlock;
        private IReadOnlyList<LayoutWizardTitleRow> _titleBlocks;
        private string _rows;
        private string _columns;
        private string _rowSpacing;
        private string _columnSpacing;
        private string _message = string.Empty;

        /// <summary>Makes the wizard over a request.</summary>
        /// <param name="request">The request of LAYOUTWIZARD.</param>
        /// <param name="printers">The printers of Windows; null for none.</param>
        /// <param name="templateFolder">The template folder, whose drawings are the title blocks offered where it holds any.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public LayoutWizardViewModel(
            CadLayoutWizardRequest request,
            IEnumerable<IPlotPrinter> printers,
            string templateFolder
        )
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            _printers = (printers ?? Enumerable.Empty<IPlotPrinter>()).ToList();
            Devices = PlotDialogViewModel.DeviceRows(_printers);

            // The plotter and the sheet of the layout shown, where it is one the wizard lists, else the PDF writer's A3.
            CadSpace shown = request.Document.CurrentSpace;

            if (!shown.IsModel)
            {
                CadPlotSettings current = CadPlotSettings.Read(request.Document, shown);

                if (Devices.Any(d => d.IsEnabled && Same(d.Name, current.DeviceName)))
                {
                    Setup.Device = current.DeviceName;
                    Setup.Paper = current.Paper;
                }
            }

            _rows = Setup.Rows.ToString(CultureInfo.InvariantCulture);
            _columns = Setup.Columns.ToString(CultureInfo.InvariantCulture);
            _rowSpacing = Setup.RowSpacing.ToString(CultureInfo.InvariantCulture);
            _columnSpacing = Setup.ColumnSpacing.ToString(CultureInfo.InvariantCulture);
            TitleFolder =
                Drawings(templateFolder).Any() || CadTitleBlocks.Folder == null
                    ? templateFolder
                    : CadTitleBlocks.Folder;
            BackCommand = new DelegateCommand(_ => Back());
            NextCommand = new DelegateCommand(_ => Next());
        }

        /// <summary>Gets the request.</summary>
        public CadLayoutWizardRequest Request { get; }

        private CadLayoutSetup Setup => Request.Setup;

        /// <summary>Raised when the wizard closes: by Finish, Select location or Cancel, the request's action saying which.</summary>
        public event EventHandler CloseRequested;

        /// <summary>Gets or sets how the window asks a folder of title blocks, given the one now; null where it was cancelled.</summary>
        public Func<string, string> AskFolder { get; set; }

        /// <summary>Gets the command of Back.</summary>
        public ICommand BackCommand { get; }

        /// <summary>Gets the command of Next.</summary>
        public ICommand NextCommand { get; }

        /// <summary>Gets or sets the step shown.</summary>
        public LayoutWizardStep Step
        {
            get => _step;
            private set
            {
                _step = value;
                _message = string.Empty;
                RaiseAll();
            }
        }

        /// <summary>Gets the title: <c>Create Layout - Begin</c> and on.</summary>
        public string Title => CadTexts.Format("ui.layout-wizard.title.create-layout", Titles[(int)_step]);

        /// <summary>Gets the steps of the list; they are not clickable.</summary>
        public IReadOnlyList<LayoutWizardStepRow> Steps =>
            Titles.Select((t, i) => new LayoutWizardStepRow(t, i < (int)_step, i == (int)_step)).ToList();

        /// <summary>Gets whether Begin is shown.</summary>
        public bool IsBegin => _step == LayoutWizardStep.Begin;

        /// <summary>Gets whether Printer is shown.</summary>
        public bool IsPrinterStep => _step == LayoutWizardStep.Printer;

        /// <summary>Gets whether Paper Size is shown.</summary>
        public bool IsPaperSize => _step == LayoutWizardStep.PaperSize;

        /// <summary>Gets whether Orientation is shown.</summary>
        public bool IsOrientation => _step == LayoutWizardStep.Orientation;

        /// <summary>Gets whether Title Block is shown.</summary>
        public bool IsTitleBlockStep => _step == LayoutWizardStep.TitleBlock;

        /// <summary>Gets whether Define Viewports is shown.</summary>
        public bool IsViewportsStep => _step == LayoutWizardStep.Viewports;

        /// <summary>Gets whether Pick Location is shown.</summary>
        public bool IsLocation => _step == LayoutWizardStep.Location;

        /// <summary>Gets whether Finish is shown.</summary>
        public bool IsFinish => _step == LayoutWizardStep.Finish;

        /// <summary>Gets whether Back is offered: on every step but the first.</summary>
        public bool CanBack => _step != LayoutWizardStep.Begin;

        /// <summary>Gets whether Next or Finish is offered: not while the name is empty, taken or bad, or a number does not read.</summary>
        public bool CanNext => Problem() == null;

        /// <summary>Gets the words of the primary button: <c>Next &gt;</c>, and <c>Finish</c> on the last step.</summary>
        public string NextText =>
            IsFinish ? CadTexts.Get("ui.layout-wizard.step-finish") : CadTexts.Get("ui.layout-wizard.next");

        /// <summary>Gets why the wizard cannot go on, told in the footer; empty where it can or the name is just empty.</summary>
        public string Message =>
            _message.Length > 0 ? _message
            : Problem() is string why && why.Length > 0 ? why
            : "";

        private string Problem()
        {
            if (string.IsNullOrWhiteSpace(Setup.Name))
            {
                return string.Empty;
            }

            if (CadLayouts.WhyNotName(Request.Document, Setup.Name) is string name)
            {
                return name;
            }

            if (_step == LayoutWizardStep.Viewports)
            {
                if (IsArray && (!TryCount(_rows, out _) || !TryCount(_columns, out _)))
                {
                    return IsTooMany(_rows) || IsTooMany(_columns)
                        ? CadTexts.Get("ui.layout-wizard.rows-and-columns-are-100-at")
                        : CadTexts.Get("ui.layout-wizard.rows-and-columns-are-whole-numbers");
                }

                if (HasSpacing && (!TrySpace(_rowSpacing, out _) || !TrySpace(_columnSpacing, out _)))
                {
                    return CadTexts.Get("ui.layout-wizard.the-spacing-is-a-number-nought");
                }

                try
                {
                    CadLayoutWizard.Frames(Setup.Area ?? Printable(), Setup);
                }
                catch (ArgumentException exception)
                {
                    return exception.Message;
                }
            }

            return null;
        }

        private static bool IsTooMany(string text) =>
            int.TryParse(
                (text ?? string.Empty).Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int count
            )
            && count > 100;

        private static bool TryCount(string text, out int count) =>
            int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out count)
            && count >= 1
            && count <= 100;

        private static bool TrySpace(string text, out double space) =>
            BlockNumbers.TryRead(text, out space) && space >= 0.0;

        /// <summary>Back: the step before; Pick Location is passed over where there are no viewports.</summary>
        public void Back()
        {
            if (!CanBack)
            {
                return;
            }

            LayoutWizardStep step = _step - 1;
            Step = step == LayoutWizardStep.Location && Setup.Viewports == CadWizardViewports.None ? step - 1 : step;
        }

        /// <summary>Next, and Finish on the last step, which closes the wizard with OK.</summary>
        public void Next()
        {
            if (!CanNext)
            {
                return;
            }

            if (IsFinish)
            {
                Close(CadDialogAction.Ok);
                return;
            }

            LayoutWizardStep step = _step + 1;
            Step = step == LayoutWizardStep.Location && Setup.Viewports == CadWizardViewports.None ? step + 1 : step;

            if (_step == LayoutWizardStep.TitleBlock)
            {
                MarkTooLarge();
            }
        }

        /// <summary>Select location: the wizard closes with PickPoint, and is shown again with the corners picked.</summary>
        public void SelectLocation() => Close(CadDialogAction.PickPoint);

        /// <summary>Cancel, Esc and the title cross: nothing is written.</summary>
        public void Cancel() => Close(CadDialogAction.Cancel);

        private void Close(CadDialogAction action)
        {
            Request.Action = action;
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The window was shown again after a pick: what was picked is told.</summary>
        internal void Shown() => RaiseAll();

        /// <summary>Gets or sets the name of the new layout.</summary>
        public string Name
        {
            get => Setup.Name;
            set
            {
                Setup.Name = value ?? string.Empty;
                Raise(nameof(Name));
                Raise(nameof(CanNext));
                Raise(nameof(Message));
            }
        }

        // ---- Printer and sheet

        /// <summary>Gets the plotters, as the Plot dialog lists them.</summary>
        public IReadOnlyList<PlotDeviceRow> Devices { get; }

        /// <summary>Gets or sets the plotter chosen.</summary>
        public PlotDeviceRow Device
        {
            get => Devices.First(d => Same(d.Name, Setup.Device));
            set
            {
                if (value == null || !value.IsEnabled || Same(value.Name, Setup.Device))
                {
                    return;
                }

                CadPaper before = Setup.Paper;
                Setup.Device = value.Name;
                IReadOnlyList<CadPaper> papers = Papers;
                Setup.Paper = IsRaster
                    ? before.IsPixels
                        ? before
                        : CadPaper.DefaultPixels
                    : CadPaper.ClosestIn(papers, before.IsPixels ? CadPaper.Default : before);
                Setup.Area = null;
                Respace();
                RaiseAll();
            }
        }

        /// <summary>Gets what the plotter chosen does.</summary>
        public string DeviceDescription => PlotDeviceText.Description(Setup.Device, Device.Printer != null);

        /// <summary>Gets whether the plotter is one of the raster ones, whose sheets are in pixels.</summary>
        public bool IsRaster => CadPlotSettings.IsRasterDevice(Setup.Device);

        /// <summary>Gets whether millimetres and inches are offered: not for a sheet in pixels.</summary>
        public bool IsSheetInLengths => !IsRaster;

        /// <summary>Gets the sheets of the plotter chosen.</summary>
        public IReadOnlyList<CadPaper> Papers
        {
            get
            {
                if (IsRaster)
                {
                    return CadPaper.PixelSizes;
                }

                IPlotPrinter printer = _printers.FirstOrDefault(p => Same(p.Name, Setup.Device));

                if (printer == null)
                {
                    return CadPaper.Standard;
                }

                if (!_printerPapers.TryGetValue(printer.Name, out IReadOnlyList<CadPaper> papers))
                {
                    try
                    {
                        papers = printer.GetPapers();
                    }
                    catch (Exception exception)
                    {
                        GeometryHelperLog.Warn("LayoutWizardViewModel: no sheets of " + printer.Name + ".", exception);
                    }

                    _printerPapers[printer.Name] = papers =
                        papers == null || papers.Count == 0 ? CadPaper.Standard : papers;
                }

                return papers;
            }
        }

        /// <summary>Gets or sets the sheet chosen.</summary>
        public CadPaper Paper
        {
            get => Papers.FirstOrDefault(p => p.IsSameAs(Setup.Paper)) ?? Setup.Paper;
            set
            {
                if (value != null && !value.IsSameAs(Setup.Paper))
                {
                    Setup.Paper = value;
                    Setup.Area = null;
                    RaiseAll();
                }
            }
        }

        /// <summary>Gets or sets whether the layout is in millimetres.</summary>
        public bool IsMillimetres
        {
            get => !IsRaster && !Setup.Inches;
            set => Units(value, false);
        }

        /// <summary>Gets or sets whether the layout is in inches.</summary>
        public bool IsInches
        {
            get => !IsRaster && Setup.Inches;
            set => Units(value, true);
        }

        private void Units(bool chosen, bool inches)
        {
            if (chosen && !IsRaster && Setup.Inches != inches)
            {
                Setup.Inches = inches;
                Setup.Area = null;
                Respace();
                RaiseAll();
            }
        }

        // A space that is still the one offered for the other unit is offered again in the unit of the sheet.
        private void Respace()
        {
            bool inches = IsInches;
            double from = inches ? 5.0 : CadLayoutWizard.InchSpacing;
            double to = inches ? CadLayoutWizard.InchSpacing : 5.0;

            if (Setup.RowSpacing == from)
            {
                Setup.RowSpacing = to;
                _rowSpacing = Text(to);
            }

            if (Setup.ColumnSpacing == from)
            {
                Setup.ColumnSpacing = to;
                _columnSpacing = Text(to);
            }
        }

        private string Unit =>
            IsRaster ? "pixels"
            : Setup.Inches ? "in"
            : "mm";

        private string Length(double millimetres) =>
            IsRaster
                ? millimetres.ToString("0", CultureInfo.InvariantCulture)
                : (Setup.Inches ? millimetres / 25.4 : millimetres).ToString("0.00", CultureInfo.InvariantCulture);

        private double SheetWidth => Setup.Landscape ? Setup.Paper.Width : Setup.Paper.Height;

        private double SheetHeight => Setup.Landscape ? Setup.Paper.Height : Setup.Paper.Width;

        // The width and height of the sheet as ISO names it on its side are its longer and shorter sides.
        private double Long => Math.Max(Setup.Paper.Width, Setup.Paper.Height);

        private double Short => Math.Min(Setup.Paper.Width, Setup.Paper.Height);

        /// <summary>Gets the width of the sheet as it lies, with its unit.</summary>
        public string WidthText => Length(Setup.Landscape ? Long : Short) + " " + Unit;

        /// <summary>Gets the height of the sheet as it lies.</summary>
        public string HeightText => Length(Setup.Landscape ? Short : Long) + " " + Unit;

        /// <summary>Gets the sheet's size as it lies: <c>420.00 x 297.00 mm</c>.</summary>
        public string SizeText =>
            Length(Setup.Landscape ? Long : Short) + " x " + Length(Setup.Landscape ? Short : Long) + " " + Unit;

        /// <summary>Gets the sheet in words: <c>ISO A3, Landscape</c>.</summary>
        public string PaperText =>
            CadTexts.Join(
                Setup.Paper.Name + ", ",
                Setup.Landscape ? CadTexts.Get("ui.layout-wizard.landscape") : CadTexts.Get("ui.layout-wizard.portrait")
            );

        /// <summary>Gets the width of the small picture of the sheet, 150 at most.</summary>
        public double PictureWidth => 150.0 * (Setup.Landscape ? 1.0 : Short / Long);

        /// <summary>Gets the height of the small picture.</summary>
        public double PictureHeight => 150.0 * (Setup.Landscape ? Short / Long : 1.0);

        /// <summary>Gets or sets whether the sheet stands upright.</summary>
        public bool IsPortrait
        {
            get => !Setup.Landscape;
            set
            {
                if (value)
                {
                    Turn(false);
                }
            }
        }

        /// <summary>Gets or sets whether the sheet lies on its side.</summary>
        public bool IsLandscape
        {
            get => Setup.Landscape;
            set
            {
                if (value)
                {
                    Turn(true);
                }
            }
        }

        private void Turn(bool landscape)
        {
            if (Setup.Landscape != landscape)
            {
                Setup.Landscape = landscape;
                Setup.Area = null;
                RaiseAll();
            }
        }

        // ---- Title block

        /// <summary>Gets or sets the folder the title blocks are listed from.</summary>
        public string TitleFolder
        {
            get => _folder;
            set
            {
                _folder = value ?? string.Empty;
                _titleBlocks = new[] { new LayoutWizardTitleRow(null) }
                    .Concat(Drawings(_folder).Select(f => new LayoutWizardTitleRow(f)))
                    .ToList();
                _titleBlock = _titleBlocks.FirstOrDefault(t => t.Path != null && Same(t.Path, Setup.TitleBlock))
                    ?? _titleBlocks[0];
                Setup.TitleBlock = _titleBlock.Path;

                if (_step == LayoutWizardStep.TitleBlock)
                {
                    MarkTooLarge();
                }

                Raise(nameof(TitleFolder));
                Raise(nameof(TitleBlocks));
                Raise(nameof(TitleBlock));
                Raise(nameof(HasTitleBlock));
            }
        }

        /// <summary>Gets None and the DWG and DXF files of the folder, by name.</summary>
        public IReadOnlyList<LayoutWizardTitleRow> TitleBlocks => _titleBlocks;

        /// <summary>Gets or sets the title block chosen.</summary>
        public LayoutWizardTitleRow TitleBlock
        {
            get => _titleBlock;
            set
            {
                if (value != null && Set(ref _titleBlock, value))
                {
                    Setup.TitleBlock = value.Path;
                    Raise(nameof(HasTitleBlock));
                }
            }
        }

        /// <summary>Gets whether a title block is chosen, so that its type is offered.</summary>
        public bool HasTitleBlock => Setup.TitleBlock != null;

        /// <summary>Gets or sets whether the title block is inserted as a block.</summary>
        public bool IsBlockType
        {
            get => !Setup.TitleBlockAsXref;
            set
            {
                if (value)
                {
                    Setup.TitleBlockAsXref = false;
                    Raise(nameof(IsXrefType));
                }
            }
        }

        /// <summary>Gets or sets whether the title block is attached as an Xref.</summary>
        public bool IsXrefType
        {
            get => Setup.TitleBlockAsXref;
            set
            {
                if (value)
                {
                    Setup.TitleBlockAsXref = true;
                    Raise(nameof(IsBlockType));
                }
            }
        }

        /// <summary>… beside the folder: asks another.</summary>
        public void BrowseFolder()
        {
            string folder = AskFolder?.Invoke(TitleFolder);

            if (!string.IsNullOrEmpty(folder))
            {
                TitleFolder = folder;
            }
        }

        private static IEnumerable<string> Drawings(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder) || !CadShareProbe.Shared.Answers(folder) || !Directory.Exists(folder))
            {
                return new string[0];
            }

            try
            {
                return Directory
                    .GetFiles(folder)
                    .Where(f =>
                        f.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)
                    )
                    .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(Path.GetFileName, StringComparer.Ordinal)
                    .ToList();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("LayoutWizardViewModel: the folder " + folder + " was not listed.", exception);
                return new string[0];
            }
        }

        // Each drawing is read once, when the step is first come to, and held against the sheet as it lies.
        private void MarkTooLarge()
        {
            double unit = Setup.Inches ? 25.4 : 1.0;

            foreach (LayoutWizardTitleRow row in _titleBlocks.Where(t => t.Path != null))
            {
                if (row.Extents == null)
                {
                    (row.Extents, row.Units) = ExtentsOf(row.Path);
                }

                // As it will be placed: scaled from its units to the drawing's as INSERT scales it, then on the sheet.
                double placed = unit * CadCommands.UnitFactor(row.Units, Request.Document.Database.Insunits);

                row.IsTooLarge =
                    !IsRaster
                    && row.Extents is DisplayBox box
                    && !box.IsEmpty
                    && (
                        box.MaxX * placed > SheetWidth + Tolerance.DefaultEqualPoint
                        || box.MaxY * placed > SheetHeight + Tolerance.DefaultEqualPoint
                    );
            }
        }

        private static (DisplayBox?, DxfUnits) ExtentsOf(string path)
        {
            try
            {
                CadDocument drawing = CadDocument.Open(path);
                return (drawing.GetDisplay(drawing.ModelSpace).ExtentsBounds, drawing.Database.Insunits);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LayoutWizardViewModel: the title block " + path + " was not read.", exception);
                return (null, DxfUnits.Undefined);
            }
        }

        // ---- Viewports

        /// <summary>Gets or sets whether no viewport is made.</summary>
        public bool IsNone
        {
            get => Setup.Viewports == CadWizardViewports.None;
            set => Choose(value, CadWizardViewports.None);
        }

        /// <summary>Gets or sets whether one viewport is made.</summary>
        public bool IsSingle
        {
            get => Setup.Viewports == CadWizardViewports.Single;
            set => Choose(value, CadWizardViewports.Single);
        }

        /// <summary>Gets or sets whether the four engineering views are made.</summary>
        public bool IsEngineering
        {
            get => Setup.Viewports == CadWizardViewports.EngineeringViews;
            set => Choose(value, CadWizardViewports.EngineeringViews);
        }

        /// <summary>Gets or sets whether an array of viewports is made.</summary>
        public bool IsArray
        {
            get => Setup.Viewports == CadWizardViewports.Array;
            set => Choose(value, CadWizardViewports.Array);
        }

        private void Choose(bool chosen, CadWizardViewports viewports)
        {
            if (chosen && Setup.Viewports != viewports)
            {
                Setup.Viewports = viewports;
                RaiseAll();
            }
        }

        /// <summary>Gets whether the spaces between viewports are offered: for an array and the engineering views.</summary>
        public bool HasSpacing => IsArray || IsEngineering;

        /// <summary>Gets whether a scale is offered: not where there is no viewport.</summary>
        public bool HasScale => !IsNone;

        /// <summary>Gets Scaled to Fit and the standard scales.</summary>
        public IReadOnlyList<string> Scales { get; } =
            new[] { ScaledToFit }.Concat(CadViewports.StandardScales).ToList();

        /// <summary>Gets or sets the scale of the viewports.</summary>
        public string Scale
        {
            get => Setup.Scale == "fit" ? ScaledToFit : Setup.Scale;
            set
            {
                if (value != null)
                {
                    Setup.Scale = value == ScaledToFit ? "fit" : value;
                    Raise(nameof(Scale));
                    Raise(nameof(ViewportsText));
                }
            }
        }

        /// <summary>Gets or sets the rows of an array, as typed.</summary>
        public string Rows
        {
            get => _rows;
            set
            {
                _rows = value ?? string.Empty;

                if (TryCount(_rows, out int rows))
                {
                    Setup.Rows = rows;
                }

                RaiseNumbers(nameof(Rows));
            }
        }

        /// <summary>Gets or sets the columns of an array, as typed.</summary>
        public string Columns
        {
            get => _columns;
            set
            {
                _columns = value ?? string.Empty;

                if (TryCount(_columns, out int columns))
                {
                    Setup.Columns = columns;
                }

                RaiseNumbers(nameof(Columns));
            }
        }

        /// <summary>Gets or sets the space between rows, as typed.</summary>
        public string RowSpacing
        {
            get => _rowSpacing;
            set
            {
                _rowSpacing = value ?? string.Empty;

                if (TrySpace(_rowSpacing, out double space))
                {
                    Setup.RowSpacing = space;
                }

                RaiseNumbers(nameof(RowSpacing));
            }
        }

        /// <summary>Gets or sets the space between columns, as typed.</summary>
        public string ColumnSpacing
        {
            get => _columnSpacing;
            set
            {
                _columnSpacing = value ?? string.Empty;

                if (TrySpace(_columnSpacing, out double space))
                {
                    Setup.ColumnSpacing = space;
                }

                RaiseNumbers(nameof(ColumnSpacing));
            }
        }

        private void RaiseNumbers(string name)
        {
            Raise(name);
            Raise(nameof(CanNext));
            Raise(nameof(Message));
            Raise(nameof(Frames));
            Raise(nameof(ViewportsText));
        }

        private const double PreviewWidth = 150.0;

        private const double PreviewHeight = 106.0;

        // Picture units to a paper unit, and where the printable area's middle falls: the middle of the box, as the sheet's.
        private double PreviewScale =>
            Math.Min(PreviewWidth / (SheetWidth / PaperUnit), PreviewHeight / (SheetHeight / PaperUnit));

        private double PaperUnit => IsInches ? 25.4 : 1.0;

        /// <summary>Gets the sheet in the preview's box of 150 by 106.</summary>
        public System.Windows.Rect PreviewSheet => Centred(SheetWidth / PaperUnit, SheetHeight / PaperUnit);

        /// <summary>Gets the sheet's printable area on <see cref="PreviewSheet"/>.</summary>
        public System.Windows.Rect PreviewPrintable
        {
            get
            {
                DisplayBox area = Printable();
                return Centred(area.Width, area.Height);
            }
        }

        private System.Windows.Rect Centred(double width, double height)
        {
            double scale = PreviewScale;
            return new System.Windows.Rect(
                (PreviewWidth - width * scale) / 2.0,
                (PreviewHeight - height * scale) / 2.0,
                width * scale,
                height * scale
            );
        }

        /// <summary>Gets the viewports of the preview, each in the box of <see cref="PreviewSheet"/>.</summary>
        public IReadOnlyList<System.Windows.Rect> Frames
        {
            get
            {
                DisplayBox area = Printable();
                System.Windows.Rect printable = PreviewPrintable;
                double scale = PreviewScale;

                try
                {
                    return CadLayoutWizard
                        .Frames(area, Setup)
                        .Select(f => new System.Windows.Rect(
                            printable.X + (f.MinX - area.MinX) * scale,
                            printable.Y + (area.MaxY - f.MaxY) * scale,
                            f.Width * scale,
                            f.Height * scale
                        ))
                        .ToList();
                }
                catch (ArgumentException)
                {
                    return new System.Windows.Rect[0];
                }
            }
        }

        /// <summary>Gets the viewports in words: <c>2 x 2, 5 mm apart, 1:50</c>.</summary>
        public string ViewportsText
        {
            get
            {
                string apart =
                    Setup.RowSpacing == Setup.ColumnSpacing
                        ? CadTexts.Format("ui.layout-wizard.spacing-apart", Text(Setup.RowSpacing), Unit)
                        : CadTexts.Format(
                            "ui.layout-wizard.spacings-apart",
                            Text(Setup.RowSpacing),
                            Text(Setup.ColumnSpacing),
                            Unit
                        );

                switch (Setup.Viewports)
                {
                    case CadWizardViewports.None:
                        return CadTexts.Get("ui.common.none");
                    case CadWizardViewports.Single:
                        return CadTexts.Format("ui.layout-wizard.viewports-single", Scale);
                    case CadWizardViewports.EngineeringViews:
                        return CadTexts.Format("ui.layout-wizard.viewports-engineering", apart, Scale);
                    default:
                        return CadTexts.Format(
                            "ui.layout-wizard.viewports-array",
                            Setup.Rows,
                            Setup.Columns,
                            apart,
                            Scale
                        );
                }
            }
        }

        private static string Text(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        // ---- Location and Finish

        private DisplayBox Printable()
        {
            (string, bool, bool, string) key = (
                Setup.Paper.Name + Setup.Paper.Width,
                Setup.Landscape,
                Setup.Inches,
                Setup.Device
            );

            if (!key.Equals(_printableKey))
            {
                _printable = CadLayoutWizard.PrintableArea(Setup);
                _printableKey = key;
            }

            return _printable;
        }

        private (string, bool, bool, string) _printableKey;
        private DisplayBox _printable;

        private string Corners(DisplayBox box) =>
            CadTexts.Format(
                "ui.layout-wizard.corners",
                Fixed(box.MinX),
                Fixed(box.MinY),
                Fixed(box.MaxX),
                Fixed(box.MaxY)
            );

        private static string Fixed(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>Gets what was picked, <c>Picked: 45.00, 97.00 to 372.00, 263.00</c>; empty before a pick.</summary>
        public string PickedText =>
            Setup.Area is DisplayBox area ? CadTexts.Format("ui.layout-wizard.picked", Corners(area)) : string.Empty;

        /// <summary>Gets the words over the Finish page's table.</summary>
        public string FinishText => CadTexts.Format("ui.layout-wizard.the-new-layout-is-ready-to", Setup.Name.Trim());

        /// <summary>Gets the table of the Finish page.</summary>
        public IReadOnlyList<LayoutWizardSummaryRow> Summary
        {
            get
            {
                var rows = new List<LayoutWizardSummaryRow>
                {
                    new LayoutWizardSummaryRow(CadTexts.Get("ui.layout-wizard.summary-layout"), Setup.Name.Trim()),
                    new LayoutWizardSummaryRow(CadTexts.Get("ui.layout-wizard.summary-plotter"), Setup.Device),
                    new LayoutWizardSummaryRow(
                        CadTexts.Get("ui.layout-wizard.paper-size-2"),
                        CadTexts.Join(
                            Setup.Paper.Name + ", " + SizeText + ", ",
                            Setup.Landscape
                                ? CadTexts.Get("ui.layout-wizard.landscape")
                                : CadTexts.Get("ui.layout-wizard.portrait")
                        )
                    ),
                    new LayoutWizardSummaryRow(
                        CadTexts.Get("ui.layout-wizard.title-block-2"),
                        Setup.TitleBlock == null ? CadTexts.Get("ui.common.none")
                            : Setup.TitleBlockAsXref
                                ? CadTexts.Format(
                                    "ui.layout-wizard.attached-as-an-xref",
                                    Path.GetFileName(Setup.TitleBlock)
                                )
                            : CadTexts.Format(
                                "ui.layout-wizard.inserted-as-a-block",
                                Path.GetFileName(Setup.TitleBlock)
                            )
                    ),
                    new LayoutWizardSummaryRow(CadTexts.Get("ui.layout-wizard.summary-viewports"), ViewportsText),
                };

                if (!IsNone)
                {
                    rows.Add(
                        new LayoutWizardSummaryRow(
                            CadTexts.Get("ui.layout-wizard.summary-location"),
                            Corners(Setup.Area ?? Printable())
                        )
                    );
                }

                return rows;
            }
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // Every property may have changed: the binding reads them all again.
        private void RaiseAll() => Raise(string.Empty);
    }
}
