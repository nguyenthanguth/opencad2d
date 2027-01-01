using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What part of a space is plotted, as the What to plot list of AutoCAD's Plot dialog.</summary>
    public enum CadPlotArea
    {
        /// <summary>What the view shows.</summary>
        Display,

        /// <summary>Every object of the space.</summary>
        Extents,

        /// <summary>The drawing's limits, LIMMIN to LIMMAX in model space, the layout's in a layout.</summary>
        Limits,

        /// <summary>A window of two points.</summary>
        Window,

        /// <summary>The sheet of a layout, its origin at the printable area's corner; a layout only.</summary>
        Layout,

        /// <summary>A named view of the drawing, the one <see cref="CadPlotSettings.ViewName"/> names: its window, as the VIEW command saved it.</summary>
        View,
    }

    /// <summary>
    /// The three plot style tables the presenter first made in code, kept as a way in to
    /// <see cref="CadPlotSettings.StyleTable"/>: the files they stand for are monochrome.ctb, grayscale.ctb and none. A table
    /// of another name is <see cref="CadPlotSettings.StyleSheet"/>.
    /// </summary>
    public enum CadPlotStyleTable
    {
        /// <summary>Every colour plots black, as AutoCAD's monochrome.ctb.</summary>
        Monochrome,

        /// <summary>Every colour plots as the grey of its brightness, as AutoCAD's grayscale.ctb.</summary>
        Grayscale,

        /// <summary>Colours plot as they are shown, white turned black on the white sheet.</summary>
        None,
    }

    /// <summary>A scale of the Scale list of the Plot dialog: its name and the paper millimetres to the drawing units they stand for.</summary>
    public sealed class CadPlotScale
    {
        /// <summary>Makes a scale.</summary>
        /// <param name="name">The name shown, as "1:20".</param>
        /// <param name="paperUnits">The millimetres of the paper.</param>
        /// <param name="drawingUnits">The units of the drawing they stand for.</param>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when either number is not a finite number above nought.</exception>
        public CadPlotScale(string name, double paperUnits, double drawingUnits)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));

            if (
                !(paperUnits > 0.0)
                || !(drawingUnits > 0.0)
                || double.IsInfinity(paperUnits)
                || double.IsInfinity(drawingUnits)
            )
            {
                throw new ArgumentException("A scale is of finite numbers above nought.", nameof(paperUnits));
            }

            PaperUnits = paperUnits;
            DrawingUnits = drawingUnits;
        }

        /// <summary>Gets the name shown, as "1:20".</summary>
        public string Name { get; }

        /// <summary>Gets the millimetres of the paper: 1 for 1:20.</summary>
        public double PaperUnits { get; }

        /// <summary>Gets the units of the drawing they stand for: 20 for 1:20.</summary>
        public double DrawingUnits { get; }

        /// <summary>
        /// Gets the scales of the list for a drawing: 1:1, 1:2, 1:5, 1:10, 1:20, 1:50, 1:100, 1:200, 1:500 and 1:1000, then
        /// the drawing's own (its ACAD_SCALELIST) that are none of those, in the drawing's order; 1:25 of a drawing is listed
        /// after 1:1000, its 1:20 not again.
        /// </summary>
        /// <param name="database">The drawing; null for the standard scales alone.</param>
        /// <returns>The scales, a new list.</returns>
        public static IReadOnlyList<CadPlotScale> ListFor(DxfDatabase database)
        {
            var list = new List<CadPlotScale>();

            foreach (double units in new[] { 1.0, 2.0, 5.0, 10.0, 20.0, 50.0, 100.0, 200.0, 500.0, 1000.0 })
            {
                list.Add(new CadPlotScale("1:" + units.ToString(CultureInfo.InvariantCulture), 1.0, units));
            }

            try
            {
                DxfObjectContextCollection scales = database?.ObjectContextManager.GetContextCollection(
                    "ACDB_ANNOTATIONSCALES"
                );

                foreach (
                    DxfObjectContext context in (IEnumerable<DxfObjectContext>)scales ?? Array.Empty<DxfObjectContext>()
                )
                {
                    if (
                        context is DxfAnnotationScale scale
                        && !string.IsNullOrEmpty(scale.Name)
                        && Guard.IsFinite(scale.PaperUnits)
                        && Guard.IsFinite(scale.DrawingUnits)
                        && scale.PaperUnits > 0.0
                        && scale.DrawingUnits > 0.0
                        && !list.Exists(s =>
                            CadPlotSettings.SameRatio(
                                s.PaperUnits,
                                s.DrawingUnits,
                                scale.PaperUnits,
                                scale.DrawingUnits
                            )
                        )
                    )
                    {
                        list.Add(new CadPlotScale(scale.Name, scale.PaperUnits, scale.DrawingUnits));
                    }
                }
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn("CadPlotScale: the drawing's list of scales could not be read.", exception);
            }

            return list;
        }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// How a space is plotted, as AutoCAD's Plot dialog sets it: the plotter, the sheet and its turn, what part of the space,
    /// at what scale and where on the sheet, the plot style table and the lineweights. A drawing keeps it in the plot settings
    /// of each layout (the part AcDbPlotSettings of its LAYOUT, model space's in the layout Model): <see cref="Read"/> takes
    /// them from there and <see cref="ApplyTo"/> writes them back, as Apply to Layout and Save changes to layout do.
    /// </summary>
    /// <remarks>
    /// A plan of model space plotted on ISO A3 on its side at 1:20, the window from (120, 60) to (7 620, 5 360) centred,
    /// is 375 by 265 on a printable area of 410 by 287: the plot is moved 17.5 right and 11 up of the printable area's corner.
    /// <see cref="CadPlotPage.Compute"/> works the sheet out.
    /// </remarks>
    public sealed class CadPlotSettings
    {
        /// <summary>The name of the presenter's own plotter, which writes a PDF: "OpenCAD2D PDF".</summary>
        public const string PdfDevice = "OpenCAD2D PDF";

        /// <summary>The name of the presenter's raster device that writes a PNG, lossless: "OpenCAD2D PNG".</summary>
        public const string PngDevice = "OpenCAD2D PNG";

        /// <summary>The name of the presenter's raster device that writes a JPEG at a quality of 90: "OpenCAD2D JPG".</summary>
        public const string JpgDevice = "OpenCAD2D JPG";

        /// <summary>AutoCAD's canonical name for no output device in <c>AcDbPlotSettings</c> group 2.</summary>
        internal const string NoneDevice = "none_device";

        /// <summary>Gets whether the plotter is explicitly set to AutoCAD's None device (<c>none_device</c>).</summary>
        internal bool IsNoneDevice => string.Equals(DeviceName, NoneDevice, StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets or sets whether the layout read had no plotter (<c>none_device</c> or empty).</summary>
        internal bool HasNoneDevice { get; set; }

        /// <summary>Gets whether the plotter is one of the raster devices, OpenCAD2D PNG or JPG, whose sheet is an image sized in pixels.</summary>
        public bool IsRaster => IsRasterDevice(DeviceName);

        /// <summary>Gets whether a plotter's name is one of the raster devices, either case.</summary>
        /// <param name="name">The name, as "OpenCAD2D PNG".</param>
        /// <returns>True for OpenCAD2D PNG and OpenCAD2D JPG.</returns>
        public static bool IsRasterDevice(string name)
        {
            return string.Equals(name, PngDevice, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, JpgDevice, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Chooses the plotter, as the Name list of the Plot dialog does. A raster device moving from the PDF one starts on
        /// 1920 by 1080 pixels, fitted, centred, with no offset and no plot style table, colours as displayed on white, colour 7
        /// black; the PDF one moving from a raster device goes back to ISO A3 and the monochrome table. Moving between PNG and
        /// JPG keeps everything.
        /// </summary>
        /// <param name="name">The plotter: <see cref="PdfDevice"/>, <see cref="PngDevice"/> or <see cref="JpgDevice"/>.</param>
        /// <exception cref="ArgumentException">Thrown when the name is none of the three.</exception>
        public void UseDevice(string name)
        {
            bool raster = IsRasterDevice(name);

            if (!raster && !string.Equals(name, PdfDevice, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "The presenter plots with " + PdfDevice + ", " + PngDevice + " or " + JpgDevice + ".",
                    nameof(name)
                );
            }

            if (raster && !_paper.IsPixels)
            {
                _paper = CadPaper.DefaultPixels;
                FitToPaper = true;
                Centered = true;
                OffsetX = 0.0;
                OffsetY = 0.0;
                StyleTable = CadPlotStyleTable.None;
                Landscape = true;
            }
            else if (!raster && _paper.IsPixels)
            {
                _paper = CadPaper.Default;
                StyleTable = CadPlotStyleTable.Monochrome;
            }

            DeviceName = raster
                ? (string.Equals(name, JpgDevice, StringComparison.OrdinalIgnoreCase) ? JpgDevice : PngDevice)
                : PdfDevice;
            SavedPlotter = string.Empty;
            HasNoneDevice = false;
            NoneMedia = null;
        }

        /// <summary>Sets the output device to AutoCAD's None device (<c>none_device</c>), valid in -PAGESETUP.</summary>
        internal void UseNoneDevice()
        {
            NoneMediaEntry matched = NoneMedia ?? MatchNoneMedia(null, _paper);

            if (matched == null)
            {
                matched = NoneDeviceMedia[0];
            }

            if (_paper.IsPixels && !matched.IsPixels)
            {
                StyleTable = CadPlotStyleTable.Monochrome;
            }

            NoneMedia = matched;
            _paper = matched.Paper;
            DeviceName = NoneDevice;
            SavedPlotter = string.Empty;
            HasNoneDevice = true;
        }

        /// <summary>
        /// Gets whether the plotter is a printer of Windows, chosen by <see cref="UsePrinter"/>: neither
        /// <see cref="PdfDevice"/> nor a raster device. Its sheets are the printer's own, and a plot goes to its paper.
        /// </summary>
        public bool IsPrinter =>
            !IsRaster
            && !IsNoneDevice
            && !string.IsNullOrEmpty(DeviceName)
            && !string.Equals(DeviceName, PdfDevice, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Chooses a printer of Windows as the plotter, as the Name list of the Plot dialog does. Moving to it from a raster
        /// device gives back ISO A3 and the monochrome table, as moving to the PDF plotter does; the sheet is then one the
        /// printer lists, which the caller sets.
        /// </summary>
        /// <param name="name">The name Windows gives the printer, as <c>Microsoft Print to PDF</c> or <c>\\print\HP LaserJet</c>.</param>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the name is blank.</exception>
        public void UsePrinter(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (name.Trim().Length == 0)
            {
                throw new ArgumentException("A printer has a name.", nameof(name));
            }

            if (_paper.IsPixels)
            {
                _paper = CadPaper.Default;
                StyleTable = CadPlotStyleTable.Monochrome;
            }

            DeviceName = name.Trim();
            SavedPlotter = string.Empty;
            HasNoneDevice = false;
            NoneMedia = null;
        }

        /// <summary>
        /// Gets the plotter the layout or page setup named when these settings were read (group 2), such as
        /// <c>Microsoft Print to PDF</c> or AutoCAD's <c>DWG To PDF.pc3</c>; empty where it named none, or these settings
        /// were not read from a drawing, or a plotter has been chosen since (<see cref="UseDevice"/>, <see cref="UsePrinter"/>).
        /// The Plot dialog chooses it again when it is a printer this computer has.
        /// </summary>
        public string SavedPlotter { get; private set; } = string.Empty;

        private CadPaper _paper = CadPaper.Default;
        private double _paperUnits = 1.0;
        private double _drawingUnits = 1.0;

        // The paper image origin of the page setup (148, 149), in millimetres, and the plotter and sheet it belongs to.
        private GeoPoint2 _imageOrigin;
        private string _imageOriginDevice;
        private double _imageOriginWidth;
        private double _imageOriginHeight;

        /// <summary>
        /// Where a layout plot puts the paper's origin beside the printable area's corner, as the page setup read has it in groups
        /// 148 and 149; (0, 0) once another plotter or sheet is chosen.
        /// </summary>
        internal GeoPoint2 PaperImageOrigin =>
            string.Equals(DeviceName, _imageOriginDevice, StringComparison.OrdinalIgnoreCase)
            && Math.Abs(Paper.Width - _imageOriginWidth) <= Tolerance.Default.EqualPoint
            && Math.Abs(Paper.Height - _imageOriginHeight) <= Tolerance.Default.EqualPoint
                ? _imageOrigin
                : default;

        private void ReadImageOrigin(DxfPlotSettings layout)
        {
            _imageOrigin = StoredImageOrigin(layout);
            _imageOriginDevice = DeviceName;
            _imageOriginWidth = Paper.Width;
            _imageOriginHeight = Paper.Height;
        }

        private static GeoPoint2 StoredImageOrigin(DxfPlotSettings layout)
        {
            DxfItem item = layout.Item;
            double x = 0.0;
            double y = 0.0;

            if (item?.File != null)
            {
                IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);

                foreach (int i in CadLayouts.SubclassGroups(groups, "AcDbPlotSettings", out _))
                {
                    if (
                        (groups[i].TypeCode == 148 || groups[i].TypeCode == 149)
                        && double.TryParse(
                            groups[i].Value,
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double v
                        )
                        && Guard.IsFinite(v)
                    )
                    {
                        x = groups[i].TypeCode == 148 ? v : x;
                        y = groups[i].TypeCode == 149 ? v : y;
                    }
                }
            }

            return new GeoPoint2(x, y);
        }

        /// <summary>Gets or sets the name of the plotter; <see cref="PdfDevice"/> by default, the one the presenter plots with.</summary>
        public string DeviceName { get; set; } = PdfDevice;

        /// <summary>Gets or sets the sheet; ISO A3 by default.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the sheet set is null.</exception>
        public CadPaper Paper
        {
            get => _paper;
            set => _paper = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Gets or sets what part of the space is plotted; what the view shows by default.</summary>
        public CadPlotArea Area { get; set; } = CadPlotArea.Display;

        /// <summary>
        /// Smallest width and height, in drawing units, that AutoCAD 2021 accepts for a plot window (measured by
        /// bisecting -PLOT and -EXPORT on Model and Layout1: 0.999999e-6 is refused as Invalid Window / Invalid Window
        /// Area, while 1e-6 plots).
        /// </summary>
        internal const double MinWindowSize = 1e-6;

        /// <summary>Gets or sets the window plotted where <see cref="Area"/> is <see cref="CadPlotArea.Window"/>, in drawing units.</summary>
        public DisplayBox Window { get; set; } = DisplayBox.Empty;

        /// <summary>
        /// Whether <paramref name="window"/> is a non-empty, finite rectangle whose width and height in doubles are at
        /// least AutoCAD 2021's <see cref="MinWindowSize"/> limit (<c>1e-6</c>, with no subtraction margin).
        /// </summary>
        internal static bool IsValidWindow(DisplayBox window) =>
            !window.IsEmpty
            && !double.IsInfinity(window.Width)
            && !double.IsInfinity(window.Height)
            && window.Width >= MinWindowSize
            && window.Height >= MinWindowSize;

        /// <summary>Gets whether <see cref="Window"/> is a valid plot window per <see cref="IsValidWindow"/>.</summary>
        internal bool HasValidWindow => IsValidWindow(Window);

        private string _viewName = string.Empty;

        /// <summary>
        /// Gets or sets the name of the named view plotted where <see cref="Area"/> is <see cref="CadPlotArea.View"/>, as it is
        /// written in the page setup (group 6 of the plot settings); empty by default. The name is trimmed and kept as given;
        /// <see cref="ViewNames"/> lists the views a drawing offers.
        /// </summary>
        public string ViewName
        {
            get => _viewName;
            set => _viewName = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets the named views a space can plot, as the View list of the Plot dialog offers them: the views of model space for
        /// model space, those of paper space for a layout, in ordinal order of their names, letters of either case the same;
        /// empty where there are none, which is when the dialog greys View.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <returns>The names, a new list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the space is null.</exception>
        public static IReadOnlyList<string> ViewNames(CadDocument document, CadSpace space)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            var names = new List<string>();

            foreach (DxfViewTableRecord view in document.Database.ViewTable)
            {
                if (view.IsPaperspaceView == !space.IsModel && !string.IsNullOrEmpty(view.Name))
                {
                    names.Add(view.Name);
                }
            }

            names.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a, b);
                }
            );
            return names;
        }

        /// <summary>
        /// Gets or sets whether the plot is scaled to fill the printable area; on by default. A layout's own area
        /// (<see cref="CadPlotArea.Layout"/>) is the printable area, as in AutoCAD 2021: fitted it plots at 1:1, placed by the
        /// offset and the paper image origin.
        /// </summary>
        public bool FitToPaper { get; set; } = true;

        /// <summary>
        /// Gets or sets whether a fit takes the whole paper of a layout into the printable area, as a headless plot asked for a
        /// fit does (<c>CadPlot.WritePdf</c>): an A3 layout asked onto A4 is scaled down rather than cut.
        /// </summary>
        internal bool FitsLayoutPaper { get; set; }

        /// <summary>Gets or sets the millimetres of the paper of the scale; 1 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the number set is not a finite number above nought.</exception>
        public double PaperUnits
        {
            get => _paperUnits;
            set
            {
                _paperUnits = Positive(value);
                UseStandardScale = true;
            }
        }

        /// <summary>Gets or sets the drawing units the <see cref="PaperUnits"/> stand for: 20 for 1:20; 1 by default.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the number set is not a finite number above nought.</exception>
        public double DrawingUnits
        {
            get => _drawingUnits;
            set
            {
                _drawingUnits = Positive(value);
                UseStandardScale = true;
            }
        }

        /// <summary>Gets or sets whether the plot is centred on the printable area; on by default. A plot of a layout's sheet is never centred.</summary>
        public bool Centered { get; set; } = true;

        /// <summary>Gets or sets how far right of the printable area's corner the plot is moved, in millimetres, where it is not centred.</summary>
        public double OffsetX { get; set; }

        /// <summary>Gets or sets how far up of the printable area's corner the plot is moved, in millimetres.</summary>
        public double OffsetY { get; set; }

        /// <summary>Gets or sets whether the sheet lies on its side, wider than it is high; on by default.</summary>
        public bool Landscape { get; set; } = true;

        /// <summary>Gets or sets whether the plot is turned half round on the sheet.</summary>
        public bool UpsideDown { get; set; }

        private string _styleSheet = "monochrome.ctb";

        /// <summary>
        /// Gets or sets the plot style table by the name of its file, as AutoCAD's <c>CurrentStyleSheet</c> (group 7 of the
        /// plot settings): <c>monochrome.ctb</c> by default, <c>acad.ctb</c>, <c>mine.stb</c>; empty for none. A plot reads
        /// the file from the document's <see cref="CadDocument.PlotStyleFolder"/> (<see cref="CadPlotStyleResolver"/>); a
        /// full path, as <c>D:/office/site.ctb</c>, is read as given, and where no file is there the folder's table of the
        /// file's name stands in. The name is trimmed and kept as given, in the case the drawing spells it, whether or not a file of it exists.
        /// </summary>
        public string StyleSheet
        {
            get => _styleSheet;
            set => _styleSheet = (value ?? string.Empty).Trim();
        }

        /// <summary>
        /// Gets or sets the plot style table as one of the three the presenter made before tables were files: a name with
        /// <c>monochrome</c> in it is <see cref="CadPlotStyleTable.Monochrome"/>, one with <c>grayscale</c> is
        /// <see cref="CadPlotStyleTable.Grayscale"/>, any other and none are <see cref="CadPlotStyleTable.None"/>. Setting it
        /// sets <see cref="StyleSheet"/> to <c>monochrome.ctb</c>, <c>grayscale.ctb</c> or none. Monochrome by default.
        /// </summary>
        public CadPlotStyleTable StyleTable
        {
            get => CadPlotStyles.LegacyTable(_styleSheet);
            set =>
                _styleSheet =
                    value == CadPlotStyleTable.Monochrome ? "monochrome.ctb"
                    : value == CadPlotStyleTable.Grayscale ? "grayscale.ctb"
                    : string.Empty;
        }

        /// <summary>Gets or sets whether the plot style table is used; off, colours plot as with <see cref="CadPlotStyleTable.None"/>. On by default.</summary>
        public bool PlotWithPlotStyles { get; set; } = true;

        /// <summary>Gets or sets whether the lines plot at their lineweights; off, every line is the thinnest the plotter draws. On by default.</summary>
        public bool PlotLineweights { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the lineweights are scaled with the plot: a line of 0.5 plotted at 1:2 is 0.25 wide, at 2:1 it is
        /// 1 wide, and at 1 inch = 1 unit, or 1 mm = 1 unit, it is 0.5 as it was.
        /// </summary>
        public bool ScaleLineweights { get; set; }

        /// <summary>Gets or sets the paper units stored in group 72 of <c>AcDbPlotSettings</c> (Inches, Millimeters or Pixels).</summary>
        internal DxfPlotPaperUnit PaperUnitsKind { get; set; } = DxfPlotPaperUnit.Millimeters;

        /// <summary>
        /// Gets the millimetres of the sheet that one unit of the paper side of the scale stands for: 25.4 where the scale is set
        /// in inches, else 1 (millimetres, or the pixels of a raster sheet). The scale 1 inch = 1 unit is 25.4 millimetres of
        /// paper to a unit and a ratio of 1 to it: <see cref="Scale"/> over this is the plot scale as the user wrote it.
        /// </summary>
        internal double PaperUnitMillimetres
        {
            get
            {
                bool isPixels = Paper.IsPixels || (IsNoneDevice && NoneMedia != null && NoneMedia.IsPixels);
                return !isPixels && PaperUnitsKind == DxfPlotPaperUnit.Inches ? 25.4 : 1.0;
            }
        }

        /// <summary>Gets or sets whether paper space objects plot before model viewports (inverse of flag 512 <c>DrawViewportsFirst</c>).</summary>
        internal bool PlotPaperSpaceFirst { get; set; }

        /// <summary>Gets or sets whether paper space objects are hidden when plotting (flag 8 <c>PlotHidden</c>).</summary>
        internal bool HidePaperSpaceObjects { get; set; }

        /// <summary>Gets or sets the shade plot mode stored in group 76 of <c>AcDbPlotSettings</c>.</summary>
        internal DxfPlotSettingsShadePlotType ShadePlot { get; set; } = DxfPlotSettingsShadePlotType.AsDisplayed;

        /// <summary>Gets or sets the shade plot quality stored in group 77 of <c>AcDbPlotSettings</c>.</summary>
        internal DxfShadePlotResLevel ShadePlotResLevel { get; set; } = DxfShadePlotResLevel.Normal;

        /// <summary>Gets or sets the custom shade plot DPI stored in group 78 of <c>AcDbPlotSettings</c>.</summary>
        internal short ShadePlotCustomDpi { get; set; } = 300;

        /// <summary>Gets or sets the visual style name selected for <see cref="DxfPlotSettingsShadePlotType.VisualStyle"/>.</summary>
        internal string ShadePlotVisualStyle { get; set; } = string.Empty;

        /// <summary>Gets or sets whether a non-fit scale is marked as a standard scale (flag 16 of group 70).</summary>
        internal bool UseStandardScale { get; set; } = true;

        /// <summary>
        /// Gets or sets the named page setup to write to a layout's group 1 (<see cref="DxfPlotSettings.PlotSettingsName"/>);
        /// null leaves group 1 untouched, empty clears it, and a name records the applied named page setup.
        /// </summary>
        internal string PageSetupName { get; set; }

        /// <summary>Gets or sets the selected <c>none_device</c> media entry when <see cref="IsNoneDevice"/> is true.</summary>
        internal NoneMediaEntry NoneMedia { get; set; }

        /// <summary>Computed <c>StdScale</c> (group 147) when saving <see cref="FitToPaper"/>.</summary>
        private double? _fittedStdScale;

        /// <summary>
        /// Gets or sets whether the transparency of objects and layers is plotted when <see cref="PlotTransparencyOverride"/>
        /// is 1 (the default). A layout and a page setup keep it as AutoCAD 2021 does: in no group of AcDbPlotSettings but in
        /// extended data PLOTTRANSPARENCY, 1071 holding 1 or, once switched off again, 0.
        /// </summary>
        public bool PlotTransparency { get; set; }

        /// <summary>
        /// Gets or sets the PLOTTRANSPARENCYOVERRIDE mode for this plot, as AutoCAD 2021 reads it: 0 never plots transparency,
        /// 1 obeys <see cref="PlotTransparency"/> (the default), and 2 always plots transparency.
        /// </summary>
        public int PlotTransparencyOverride { get; set; } = 1;

        /// <summary>
        /// Gets whether entity and layer transparency is plotted after applying <see cref="PlotTransparencyOverride"/>:
        /// false when 0, true when 2, and <see cref="PlotTransparency"/> otherwise.
        /// </summary>
        public bool EffectivePlotTransparency =>
            PlotTransparencyOverride == 0 ? false
            : PlotTransparencyOverride == 2 ? true
            : PlotTransparency;

        /// <summary>
        /// Gets or sets whether the text of an SHX font is also written to a PDF as text no eye can see, over its strokes, so
        /// that a reader's search finds it: AutoCAD's PDFSHX. Only the PDF writer reads it; the commands set it from PDFSHX,
        /// and a drawing keeps it nowhere. Off by default.
        /// </summary>
        public bool PdfShx { get; set; }

        /// <summary>
        /// Gets or sets whether each hyperlink of an object plotted becomes a link of the PDF over the object's box, as
        /// EXPORTPDF's Include hyperlinks; only the PDF writer reads it. Off by default.
        /// </summary>
        public bool PdfHyperlinks { get; set; }

        /// <summary>
        /// Gets or sets the plot stamp the plot carries, null for none. The commands set a copy of the session's stamp
        /// (<see cref="CadCommandSession.PlotStamp"/>) where it is on; only the PDF writer reads it, and a drawing keeps it
        /// nowhere. Null by default.
        /// </summary>
        public CadPlotStamp PlotStamp { get; set; }

        /// <summary>Gets the plot style table the colours are plotted by: <see cref="StyleTable"/>, or none where <see cref="PlotWithPlotStyles"/> is off.</summary>
        public CadPlotStyleTable EffectiveStyleTable => PlotWithPlotStyles ? StyleTable : CadPlotStyleTable.None;

        /// <summary>Gets the file name of the plot style table the plot reads: <see cref="StyleSheet"/>, or empty where <see cref="PlotWithPlotStyles"/> is off.</summary>
        public string EffectiveStyleSheet => PlotWithPlotStyles ? _styleSheet : string.Empty;

        /// <summary>Gets the scale as millimetres of paper per drawing unit, where the plot is not fitted: 0.05 for 1:20.</summary>
        public double Scale => PaperUnits / DrawingUnits;

        /// <summary>Makes a copy that changes apart from this one.</summary>
        /// <returns>The copy.</returns>
        public CadPlotSettings Clone()
        {
            var copy = (CadPlotSettings)MemberwiseClone();
            copy.PlotStamp = PlotStamp?.Clone();
            return copy;
        }

        /// <summary>
        /// Reads how a space is plotted from the drawing, as AutoCAD's Plot dialog opens on a layout's page setup: the plot
        /// settings of the space's LAYOUT, model space's from the layout Model. The sheet is the standard one of the name the
        /// layout gives and its margins, else one made of the layout's size and margins, ISO A3 where it gives none; a named
        /// view is kept by its name (<see cref="ViewName"/>), a layout's sheet of model space as its extents; the plot style table is kept by the name
        /// of its file (<see cref="StyleSheet"/>), <c>monochrome.ctb</c> reading as <see cref="CadPlotStyleTable.Monochrome"/>
        /// and <c>grayscale.ctb</c> as <see cref="CadPlotStyleTable.Grayscale"/> through <see cref="StyleTable"/>. A space
        /// whose settings cannot be read is given the defaults, a layout plotting its sheet at 1:1.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space.</param>
        /// <returns>The settings, a new object.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the space is null.</exception>
        public static CadPlotSettings Read(CadDocument document, CadSpace space)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            return From(document.Database, LayoutOf(document, space), space.IsModel, space.Name);
        }

        /// <summary>
        /// Gets the page setups of a drawing by name, as the Name list of the Plot dialog's Page setup offers them: the
        /// PLOTSETTINGS of its dictionary ACAD_PLOTSETTINGS, in ordinal order of their names, letters of either case the same.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <returns>The names, a new list; empty where the drawing has none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static IReadOnlyList<string> PageSetupNames(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            var names = new List<string>();

            foreach (KeyValuePair<string, DxfPlotSettings> pair in PageSetups(document.Database))
            {
                names.Add(pair.Key);
            }

            return names;
        }

        /// <summary>
        /// Gets the page setups of a drawing that a space can use, by name, as AutoCAD's Page Setup Manager lists them: the
        /// ones made for model space (flag 1024, see <see cref="PageSetupIsModel"/>) in the Model tab, the others in a layout.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space.</param>
        /// <returns>The names in ordinal order, a new list; empty where the drawing has none of the space's kind.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static IReadOnlyList<string> PageSetupNames(CadDocument document, CadSpace space)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            return PageSetupNames(document.Database, space.IsModel);
        }

        /// <summary>
        /// Gets the page setups of a drawing opened without a document that a kind of space can use, by name, as
        /// <see cref="PageSetupNames(CadDocument, CadSpace)"/> lists them.
        /// </summary>
        /// <param name="database">The drawing, as <see cref="CadDrawingFile.Open(string)"/> opens it.</param>
        /// <param name="isModel">True for the page setups of model space, false for those of a layout.</param>
        /// <returns>The names in ordinal order, a new list; empty where the drawing has none of the kind.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<string> PageSetupNames(DxfDatabase database, bool isModel)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            var names = new List<string>();

            foreach (KeyValuePair<string, DxfPlotSettings> pair in PageSetups(database))
            {
                if (pair.Value.ModelType == isModel)
                {
                    names.Add(pair.Key);
                }
            }

            return names;
        }

        /// <summary>
        /// Says why a space cannot use a page setup, in AutoCAD 2021's words: the page setup of a layout in model space, or the
        /// one of model space in a layout.
        /// </summary>
        /// <param name="setupIsModel">True where the page setup was made for model space.</param>
        /// <param name="isModel">True for model space.</param>
        /// <returns>The reason; null where the space can use it.</returns>
        internal static string PageSetupRefusedIn(bool setupIsModel, bool isModel)
        {
            if (setupIsModel == isModel)
            {
                return null;
            }

            return isModel
                ? CadTexts.Get("cmd.plot-settings.cannot-use-paper-space-setup-in")
                : CadTexts.Get("cmd.plot-settings.cannot-use-model-tab-setup-in");
        }

        /// <summary>
        /// Reads a page setup of the drawing by name, as choosing it in the Page setup list of the Plot dialog applies it to the
        /// space plotted: the settings read as <see cref="Read"/> reads a layout's.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space it is applied to: a layout's sheet is plotted as the layout only in a layout.</param>
        /// <param name="name">The page setup's name, letters of either case the same.</param>
        /// <returns>The settings, a new object; null where the drawing has no page setup of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static CadPlotSettings ReadPageSetup(CadDocument document, CadSpace space, string name)
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            foreach (
                KeyValuePair<string, DxfPlotSettings> pair in PageSetups(
                    (document ?? throw new ArgumentNullException(nameof(document))).Database
                )
            )
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return From(document.Database, pair.Value, space.IsModel, name);
                }
            }

            return null;
        }

        /// <summary>
        /// Gets the page setups of another drawing by name, as Import in the Page Setup Manager lists them: the PLOTSETTINGS of
        /// its dictionary ACAD_PLOTSETTINGS, in ordinal order of their names, letters of either case the same.
        /// </summary>
        /// <param name="database">The drawing, as <see cref="CadDrawingFile.Open(string)"/> opens it.</param>
        /// <returns>The names, a new list; empty where the drawing has none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<string> PageSetupNames(DxfDatabase database)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            var names = new List<string>();

            foreach (KeyValuePair<string, DxfPlotSettings> pair in PageSetups(database))
            {
                names.Add(pair.Key);
            }

            return names;
        }

        /// <summary>
        /// Gets the name of the page setup a space is set to, as the Page Setup Manager shows it as the current one: the name its
        /// LAYOUT keeps (group 1) where the drawing has a page setup of it, written by <see cref="SetCurrentPageSetup"/>.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space.</param>
        /// <returns>The page setup's name as the drawing spells it; empty where the space is set to none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the space is null.</exception>
        public static string CurrentPageSetupName(CadDocument document, CadSpace space)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            string name = LayoutOf(document, space)?.PlotSettingsName?.Trim();
            return string.IsNullOrEmpty(name)
                ? string.Empty
                : PageSetupNamed(document.Database, name)?.Key ?? string.Empty;
        }

        /// <summary>
        /// Says why a name cannot name a page setup, as AutoCAD refuses one: empty, longer than 255 letters, or with a
        /// <c>&lt; &gt; / \ " : ; ? * | , = `</c> in it.
        /// </summary>
        /// <param name="name">The name typed.</param>
        /// <returns>The reason, in a sentence; null where the name is a good one.</returns>
        public static string CheckPageSetupName(string name) => CadPlotStyleSheet.CheckSymbolName(name, true);

        /// <summary>
        /// Writes the settings as a named page setup of a layout, as <see cref="SaveAsPageSetup(CadDocument, string, bool)"/>
        /// does with <c>isModel</c> false.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The page setup's name, trimmed.</param>
        /// <returns>What came of the edit; refused where the name is not a good one (<see cref="CheckPageSetupName"/>).</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadEditResult SaveAsPageSetup(CadDocument document, string name) =>
            SaveAsPageSetup(document, name, false);

        /// <summary>
        /// Writes the settings as a named page setup of the drawing, one undo step named PAGESETUP, as the Plot dialog's Add…
        /// and the Page Setup Manager's New… and Modify… do: the PLOTSETTINGS of the name added to ACAD_PLOTSETTINGS (the
        /// dictionary made where the drawing has none), or replaced where the name, letters of either case the same, is taken.
        /// What is written is as <see cref="ApplyTo"/> writes it into a layout, and the page setup is kept to the space it is
        /// made in: one made in Model carries flag 1024 (<see cref="PageSetupIsModel"/>), which AutoCAD needs to offer it in
        /// the Model tab.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The page setup's name, trimmed.</param>
        /// <param name="isModel">True where the page setup is made in model space, false in a layout.</param>
        /// <returns>What came of the edit; refused where the name is not a good one (<see cref="CheckPageSetupName"/>).</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadEditResult SaveAsPageSetup(CadDocument document, string name, bool isModel)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string refused = CheckPageSetupName(name);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            string key = name.Trim();
            CadPlotSettings settings = Clone();
            return document.ApplyEdit("PAGESETUP", PlannedPageSetup(key), scope =>
            {
                var made = new DxfPlotSettings();
                PageSetupDictionary(scope.Document.Database).SetAt(key, made);
                made.ModelType = isModel;
                settings.Write(scope.Document.Database, made);
            });
        }

        /// <summary>
        /// Sets a space to a page setup of the drawing, as Set Current of the Page Setup Manager does, one undo step named
        /// PAGESETUP: every setting of the page setup copied into the space's LAYOUT, its name with them, as AutoCAD's
        /// <c>CopyFrom</c> copies them.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space.</param>
        /// <param name="name">The page setup's name, letters of either case the same.</param>
        /// <returns>What came of the edit; refused where the drawing has no page setup of the name or the space has no LAYOUT.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static CadEditResult SetCurrentPageSetup(CadDocument document, CadSpace space, string name)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            KeyValuePair<string, DxfPlotSettings>? found = PageSetupNamed(document.Database, name);

            if (found == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.plot-settings.the-drawing-has-no-page-setup", name.Trim())
                );
            }

            if (LayoutOf(document, space) == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.plot-settings.the-space-has-no-layout-to", space.Name)
                );
            }

            string kind = PageSetupRefusedIn(found.Value.Value.ModelType, space.IsModel);

            if (kind != null)
            {
                return CadEditResult.Refuse(kind);
            }

            string key = found.Value.Key;
            string spaceName = space.Name;
            bool isModel = space.IsModel;
            return document.ApplyEdit("PAGESETUP", Planned(space), scope =>
            {
                CadSpace target = SpaceIn(scope.Document, spaceName, isModel);
                DxfLayout layout = LayoutOf(scope.Document, target)
                    ?? throw new InvalidOperationException(
                        CadTexts.Format("cmd.plot-settings.the-space-has-no-layout", spaceName)
                    );
                DxfPlotSettings setup = PageSetupNamed(scope.Document.Database, key)?.Value
                    ?? throw new InvalidOperationException(
                        CadTexts.Format("cmd.plot-settings.the-drawing-has-no-page-setup", key)
                    );
                layout.CopyFrom(setup);
                CopyTransparency(setup, layout);
                layout.PlotSettingsName = key;
                target.ForgetPaper();
                CadLimits.SyncPrimaryPaperLimits(scope.Database, layout);
            });
        }

        /// <summary>
        /// Copies page setups of another drawing into this one, as Import of the Page Setup Manager does, one undo step named
        /// PAGESETUP. A page setup whose name the drawing has already is added as <c>Name (2)</c>, <c>Name (3)</c> and on, so that
        /// none is lost.
        /// </summary>
        /// <param name="document">The document the page setups go into.</param>
        /// <param name="source">The drawing they come from, as <see cref="CadDrawingFile.Open(string)"/> opens it.</param>
        /// <param name="names">The names to copy, letters of either case the same; those the source has not are passed over.</param>
        /// <returns>What came of the edit; refused where none of the names is a page setup of the source.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static CadEditResult ImportPageSetups(
            CadDocument document,
            DxfDatabase source,
            IEnumerable<string> names
        ) => ImportPageSetups(document, source, names, false);

        /// <summary>
        /// Copies page setups of another drawing into this one, one undo step named PAGESETUP: when
        /// <paramref name="overwrite"/> is false (the Page Setup Manager's Import…), a taken name becomes <c>Name (2)</c>,
        /// <c>Name (3)</c> and on; when true (<c>-PSETUPIN</c> after the user chose Redefine = Yes), it replaces the
        /// existing page setup of the name in place.
        /// </summary>
        internal static CadEditResult ImportPageSetups(
            CadDocument document,
            DxfDatabase source,
            IEnumerable<string> names,
            bool overwrite
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (names == null)
            {
                throw new ArgumentNullException(nameof(names));
            }

            var asked = new List<string>(names);
            var wanted = new List<KeyValuePair<string, DxfPlotSettings>>();

            foreach (KeyValuePair<string, DxfPlotSettings> pair in PageSetups(source))
            {
                if (asked.Exists(name => string.Equals(name?.Trim(), pair.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    wanted.Add(pair);
                }
            }

            if (wanted.Count == 0)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.plot-settings.the-drawing-has-none-of-the"));
            }

            return document.ApplyEdit("PAGESETUP", PlannedPageSetup(wanted[0].Key), scope =>
            {
                DxfDBDictionary dictionary = PageSetupDictionary(scope.Document.Database);

                foreach (KeyValuePair<string, DxfPlotSettings> pair in wanted)
                {
                    string key = pair.Key;

                    if (!overwrite)
                    {
                        for (int n = 2; PageSetupNamed(scope.Document.Database, key) != null; n++)
                        {
                            key = pair.Key + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                        }
                    }

                    var made = new DxfPlotSettings();
                    dictionary.SetAt(key, made);
                    made.ModelType = pair.Value.ModelType;
                    made.CopyFrom(pair.Value);
                    CopyTransparency(pair.Value, made);
                    made.PlotSettingsName = key;
                }
            });
        }

        /// <summary>
        /// Gives a page setup of the drawing another name, as Rename on the Page Setup Manager's list does, one undo step
        /// named PAGESETUP. A layout set to the page setup is set to it under its new name. A change of letters alone
        /// (<c>Small</c> to <c>SMALL</c>) is a rename; another page setup's name, in either case, is not allowed.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The page setup's name now, letters of either case the same.</param>
        /// <param name="newName">The new name, trimmed.</param>
        /// <returns>What came of the edit; refused where the drawing has no page setup of the name, the new name is not a good one (<see cref="CheckPageSetupName"/>) or another page setup has it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static CadEditResult RenamePageSetup(CadDocument document, string name, string newName)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (newName == null)
            {
                throw new ArgumentNullException(nameof(newName));
            }

            KeyValuePair<string, DxfPlotSettings>? found = PageSetupNamed(document.Database, name);

            if (found == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.plot-settings.the-drawing-has-no-page-setup", name.Trim())
                );
            }

            string refused = CheckPageSetupName(newName);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            string key = newName.Trim();
            string old = found.Value.Key;
            KeyValuePair<string, DxfPlotSettings>? other = PageSetupNamed(document.Database, key);

            if (other != null && !string.Equals(other.Value.Key, old, StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.plot-settings.the-drawing-has-a-page-setup", other.Value.Key)
                );
            }

            return document.ApplyEdit("PAGESETUP", PlannedPageSetup(key), scope =>
            {
                DxfDatabase database = scope.Document.Database;
                PageSetupDictionary(database).SetName(old, key);
                DxfPlotSettings renamed = PageSetupNamed(database, key)?.Value;

                if (
                    renamed != null
                    && string.Equals(renamed.PlotSettingsName?.Trim(), old, StringComparison.OrdinalIgnoreCase)
                )
                {
                    renamed.PlotSettingsName = key;
                }

                foreach (DxfLayout layout in database.Layouts)
                {
                    if (string.Equals(layout.PlotSettingsName?.Trim(), old, StringComparison.OrdinalIgnoreCase))
                    {
                        layout.PlotSettingsName = key;
                    }
                }
            });
        }

        /// <summary>
        /// Takes a page setup out of the drawing, as Delete on the Page Setup Manager's list does, one undo step named
        /// PAGESETUP. A layout that was set to it keeps its settings and is set to no page setup.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The page setup's name, letters of either case the same.</param>
        /// <returns>What came of the edit; refused where the drawing has no page setup of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static CadEditResult DeletePageSetup(CadDocument document, string name)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            KeyValuePair<string, DxfPlotSettings>? found = PageSetupNamed(document.Database, name);

            if (found == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.plot-settings.the-drawing-has-no-page-setup", name.Trim())
                );
            }

            string key = found.Value.Key;
            return document.ApplyEdit("PAGESETUP", PlannedPageSetup(key), scope =>
            {
                DxfDatabase database = scope.Document.Database;
                PageSetupDictionary(database).Remove(key);

                foreach (DxfLayout layout in database.Layouts)
                {
                    if (string.Equals(layout.PlotSettingsName?.Trim(), key, StringComparison.OrdinalIgnoreCase))
                    {
                        layout.PlotSettingsName = string.Empty;
                    }
                }
            });
        }

        /// <summary>
        /// Reads a page setup of a drawing opened without a document, as Import Page Setups shows the details of the one
        /// chosen: the settings read as <see cref="ReadPageSetup(CadDocument, CadSpace, string)"/> reads them.
        /// </summary>
        /// <param name="database">The drawing, as <see cref="CadDrawingFile.Open(string)"/> opens it.</param>
        /// <param name="name">The page setup's name, letters of either case the same.</param>
        /// <param name="isModel">True to read it as the settings of model space, false as those of a layout.</param>
        /// <returns>The settings, a new object; null where the drawing has no page setup of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the name is null.</exception>
        public static CadPlotSettings ReadPageSetup(DxfDatabase database, string name, bool isModel)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            KeyValuePair<string, DxfPlotSettings>? found = PageSetupNamed(database, name);
            return found == null ? null : From(database, found.Value.Value, isModel, found.Value.Key);
        }

        /// <summary>
        /// Gets whether a page setup of a drawing was made for model space (flag 1024 of its group 70, AutoCAD's
        /// <c>ModelType</c>), the Model that Import Page Setups lists in its Location column; Layout otherwise.
        /// </summary>
        /// <param name="database">The drawing, as <see cref="CadDrawingFile.Open(string)"/> opens it.</param>
        /// <param name="name">The page setup's name, letters of either case the same.</param>
        /// <returns>True when it is model space's; false for a layout's, or where the drawing has no page setup of the name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the name is null.</exception>
        public static bool PageSetupIsModel(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            return PageSetupNamed(database, name)?.Value.ModelType ?? false;
        }

        /// <summary>The change a page setup written by name plans: a setting of the drawing, named by the page setup.</summary>
        private static IReadOnlyList<CadEditRecord> PlannedPageSetup(string name) =>
            new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "Page setup", null, name) }; // not translated: an edit's name, read by programs

        /// <summary>The drawing's dictionary of page setups, made where it has none.</summary>
        private static DxfDBDictionary PageSetupDictionary(DxfDatabase database)
        {
            if (database.PlotSettingsDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_PLOTSETTINGS", new DxfDBDictionary());
            }

            return database.PlotSettingsDictionary;
        }

        /// <summary>The page setup of a name, letters of either case the same, with the name the drawing spells it; null where it has none.</summary>
        private static KeyValuePair<string, DxfPlotSettings>? PageSetupNamed(DxfDatabase database, string name)
        {
            foreach (KeyValuePair<string, DxfPlotSettings> pair in PageSetups(database))
            {
                if (string.Equals(pair.Key, name.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return pair;
                }
            }

            return null;
        }

        /// <summary>The space of a name and kind in a document, as an edit finds it again; null where it has none.</summary>
        private static CadSpace SpaceIn(CadDocument document, string name, bool isModel)
        {
            foreach (CadSpace each in document.Spaces)
            {
                if (string.Equals(each.Name, name, StringComparison.OrdinalIgnoreCase) && each.IsModel == isModel)
                {
                    return each;
                }
            }

            return null;
        }

        /// <summary>The page setups of the drawing's ACAD_PLOTSETTINGS by name, in ordinal order.</summary>
        private static List<KeyValuePair<string, DxfPlotSettings>> PageSetups(DxfDatabase database)
        {
            var found = new List<KeyValuePair<string, DxfPlotSettings>>();

            try
            {
                DxfDBDictionary dictionary = database.PlotSettingsDictionary;

                foreach (
                    DxfDBDictionaryEntry entry in (IEnumerable<DxfDBDictionaryEntry>)dictionary
                        ?? Array.Empty<DxfDBDictionaryEntry>()
                )
                {
                    if (
                        entry.Value is DxfPlotSettings settings
                        && !(entry.Value is DxfLayout)
                        && !string.IsNullOrEmpty(entry.Key)
                    )
                    {
                        found.Add(new KeyValuePair<string, DxfPlotSettings>(entry.Key, settings));
                    }
                }
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn("CadPlotSettings: the drawing's page setups could not be read.", exception);
            }

            found.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Key, b.Key);
                }
            );
            return found;
        }

        /// <summary>The settings of plot settings that stand in no list of the drawing, as a tool's override does.</summary>
        internal static CadPlotSettings Of(DxfDatabase database, DxfPlotSettings settings, bool isModel) =>
            From(database, settings, isModel, "a tool's page setup"); // not translated: for the log

        /// <summary>Settings read from plot settings: a layout's or a page setup's; the defaults of the space where there are none.</summary>
        private static CadPlotSettings From(DxfDatabase database, DxfPlotSettings layout, bool isModel, string what)
        {
            var settings = new CadPlotSettings();

            if (!isModel)
            {
                settings.Area = CadPlotArea.Layout;
                settings.FitToPaper = false;
                settings.Centered = false;
            }

            if (layout == null)
            {
                return settings;
            }

            try
            {
                settings.PlotTransparency = ReadTransparency(layout);
                string saved = (layout.PlotConfigurationName ?? string.Empty).Trim();
                settings.HasNoneDevice =
                    saved.Length == 0 || string.Equals(saved, NoneDevice, StringComparison.OrdinalIgnoreCase);
                settings.SavedPlotter = settings.HasNoneDevice ? string.Empty : saved;
                GeoPoint2 size = layout.PlotPaperSize;
                DxfExtents2d margins = layout.PlotPaperMargins;
                // A raster device's plot settings keep the image's size in pixels (group 72 = 2), as AutoCAD's PublishToWeb PNG.
                bool pixels =
                    layout.PlotPaperUnits == DxfPlotPaperUnit.Pixels && IsRasterDevice(layout.PlotConfigurationName);
                CadPaper paper;

                if (pixels)
                {
                    double rw = Guard.IsFinite(size.X) ? Math.Round(size.X) : 0.0;
                    double rh = Guard.IsFinite(size.Y) ? Math.Round(size.Y) : 0.0;
                    paper =
                        rw >= CadPaper.MinPixels
                        && rw <= CadPaper.MaxPixels
                        && rh >= CadPaper.MinPixels
                        && rh <= CadPaper.MaxPixels
                            ? CadPaper.Pixels((int)rw, (int)rh)
                            : CadPaper.DefaultPixels;
                    settings.DeviceName = string.Equals(saved, JpgDevice, StringComparison.OrdinalIgnoreCase)
                        ? JpgDevice
                        : PngDevice;
                }
                else
                {
                    paper = CadPaper.FromLayout(
                        layout.CanonicalMediaName,
                        size.X,
                        size.Y,
                        margins.MinPoint.X,
                        margins.MinPoint.Y,
                        margins.MaxPoint.X,
                        margins.MaxPoint.Y
                    );

                    if (settings.HasNoneDevice)
                    {
                        NoneMediaEntry noneMedia = MatchNoneMedia(layout.CanonicalMediaName, paper);

                        if (noneMedia != null)
                        {
                            settings.NoneMedia = noneMedia;
                            paper = noneMedia.Paper;
                        }
                    }
                }

                if (paper != null)
                {
                    settings.Paper = paper;
                    settings.PaperUnitsKind = layout.PlotPaperUnits;
                    int turn = (int)layout.PlotRotation;
                    bool turned = turn == 1 || turn == 3;
                    settings.Landscape = (paper.Width >= paper.Height) != turned;
                    settings.UpsideDown = turn >= 2;
                }
                else if (!isModel && !CadHeaderDefaults.IsMetricMeasurement(database))
                {
                    // A layout with no sheet in an imperial drawing, as acad.dwt's Layout1 is, reads as the sheet its
                    // first visit gives it: Letter on its side, in inches.
                    settings.Paper = CadLayouts.Paper("ANSI A");
                    settings.PaperUnitsKind = DxfPlotPaperUnit.Inches;
                    settings.Landscape = true;
                }

                switch (layout.PlotType)
                {
                    case DxfPlotType.Extents:
                        settings.Area = CadPlotArea.Extents;
                        break;
                    case DxfPlotType.Limits:
                        settings.Area = CadPlotArea.Limits;
                        break;
                    case DxfPlotType.Window:
                        settings.Area = CadPlotArea.Window;
                        break;
                    case DxfPlotType.View:
                        settings.Area = CadPlotArea.View;
                        break;
                    case DxfPlotType.Layout:
                        settings.Area = isModel ? CadPlotArea.Extents : CadPlotArea.Layout;
                        break;
                    default:
                        settings.Area = CadPlotArea.Display;
                        break;
                }

                settings.ViewName = layout.PlotViewName;
                DxfExtents2d window = layout.PlotWindowArea;
                settings.Window = new DisplayBox(
                    Math.Min(window.MinPoint.X, window.MaxPoint.X),
                    Math.Min(window.MinPoint.Y, window.MaxPoint.Y),
                    Math.Max(window.MinPoint.X, window.MaxPoint.X),
                    Math.Max(window.MinPoint.Y, window.MaxPoint.Y)
                );

                settings.FitToPaper = layout.UseStandardScale && layout.StdScaleType == DxfStdScaleType.ScaleToFit;
                DxfCustomScale custom = layout.CustomPrintScale;
                double inch = settings.PaperUnitsKind == DxfPlotPaperUnit.Inches ? 25.4 : 1.0;

                if (
                    custom.Numerator > 0.0
                    && custom.Denominator > 0.0
                    && !double.IsInfinity(custom.Numerator * inch)
                    && !double.IsInfinity(custom.Denominator)
                )
                {
                    settings.PaperUnits = custom.Numerator * inch;
                    settings.DrawingUnits = custom.Denominator;
                }

                settings.UseStandardScale = layout.UseStandardScale;

                settings.Centered = layout.PlotCentered;
                GeoPoint2 origin = layout.PlotOrigin;
                settings.OffsetX = Guard.IsFinite(origin.X) ? origin.X : 0.0;
                settings.OffsetY = Guard.IsFinite(origin.Y) ? origin.Y : 0.0;
                settings.StyleSheet = layout.CurrentStyleSheet ?? string.Empty;
                settings.PlotWithPlotStyles = layout.PlotPlotStyles;
                settings.PlotLineweights = layout.PrintLineweights;
                settings.ScaleLineweights = layout.ScaleLineweights;
                settings.PlotPaperSpaceFirst = !layout.DrawViewportsFirst;
                settings.HidePaperSpaceObjects = layout.PlotHidden;
                settings.ShadePlot = layout.ShadePlot;
                settings.ShadePlotResLevel = layout.ShadePlotResLevel;
                settings.ShadePlotCustomDpi = layout.ShadePlotCustomDpi > 0 ? layout.ShadePlotCustomDpi : (short)300;
                settings.ShadePlotVisualStyle = ReadShadePlotVisualStyle(database, layout);
                settings.ReadImageOrigin(layout);
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "CadPlotSettings: the plot settings of " + what + " could not be read; the defaults are taken.",
                    exception
                );
            }

            return settings;
        }

        /// <summary>
        /// Writes the settings into the plot settings of a space's LAYOUT, as Apply to Layout does, one undo step named PLOT:
        /// the plotter's name (group 2), the sheet's name, size and margins in millimetres (4, 40 to 45, 72), its turn (73) as
        /// AutoCAD reckons it from the sheet as named, the offset (46, 47), what is plotted (74) and the window (48, 49, 140,
        /// 141), the scale (142, 143, and 75 with 147 and flag 16 where it is one of AutoCAD's standard scales, scaled to fit
        /// as 75 of 0), centring (flag 4), the table (7) by the name of its file (<see cref="StyleSheet"/>), and the
        /// flags of plot styles (32), lineweights (128) and their scaling (64), and plot transparency as extended data
        /// (<see cref="PlotTransparency"/>). A layout's
        /// limits follow its sheet, as <see cref="DxfLayout"/> makes them.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space.</param>
        /// <returns>What came of the edit; refused where the space has no LAYOUT to write to.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the space is null.</exception>
        public CadEditResult ApplyTo(CadDocument document, CadSpace space)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (LayoutOf(document, space) == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.plot-settings.the-space-has-no-layout-to", space.Name)
                );
            }

            return document.ApplyEdit("PLOT", Planned(space), EditOf(space));
        }

        /// <summary>The change a page setup written to a space plans: a setting of the drawing, named by the space.</summary>
        internal static IReadOnlyList<CadEditRecord> Planned(CadSpace space) =>
            new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "Page setup", null, space.Name) }; // not translated: an edit's name, read by programs

        /// <summary>The edit that writes a copy of the settings as they are now into a space's LAYOUT, found again by name in the drawing the edit sees.</summary>
        internal Action<CadEditScope> EditOf(CadSpace space) => EditOf(space, DisplayBox.Empty, false);

        /// <summary>The edit that writes a copy of the settings into a space's LAYOUT, computing Fit scale and Center offset against <paramref name="display"/>.</summary>
        internal Action<CadEditScope> EditOf(CadSpace space, DisplayBox display) => EditOf(space, display, true);

        private Action<CadEditScope> EditOf(CadSpace space, DisplayBox display, bool computeFitAndCenter)
        {
            string name = space.Name;
            bool isModel = space.IsModel;
            CadPlotSettings settings = Clone();
            return scope =>
            {
                CadSpace target = null;

                foreach (CadSpace each in scope.Document.Spaces)
                {
                    if (
                        target == null
                        && string.Equals(each.Name, name, StringComparison.OrdinalIgnoreCase)
                        && each.IsModel == isModel
                    )
                    {
                        target = each;
                    }
                }

                DxfLayout layout = LayoutOf(scope.Document, target)
                    ?? throw new InvalidOperationException(
                        CadTexts.Format("cmd.plot-settings.the-space-has-no-layout", name)
                    );

                if (computeFitAndCenter)
                {
                    settings.ComputeFitAndCenter(scope.Document, target, display);
                }

                settings.Write(scope.Database, layout);
                target.ForgetPaper();
                CadLimits.SyncPrimaryPaperLimits(scope.Database, layout);
            };
        }

        /// <summary>Whether two ratios are one, to a part in a thousand million.</summary>
        internal static bool SameRatio(double paperA, double drawingA, double paperB, double drawingB)
        {
            double a = paperA / drawingA;
            double b = paperB / drawingB;

            if (!Guard.IsFinite(a) || !Guard.IsFinite(b))
            {
                return false;
            }

            return Math.Abs(a - b) <= 1E-9 * Math.Max(Math.Abs(a), Math.Abs(b));
        }

        /// <summary>The LAYOUT that keeps a space's plot settings: the space's own, the layout Model for model space; null where there is none.</summary>
        internal static DxfLayout LayoutOf(CadDocument document, CadSpace space)
        {
            if (space == null)
            {
                return null;
            }

            if (!space.IsModel)
            {
                return space.Layout;
            }

            DxfLayout found = null;

            foreach (DxfLayout layout in document.Database.Layouts)
            {
                if (
                    found == null
                    && (
                        layout.ModelType
                        || string.Equals(layout.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    found = layout;
                }
            }

            return found;
        }

        /// <summary>
        /// Computes and stores the actual Fit scale (groups 142/143/147) and Center offset (groups 46/47) for saving into
        /// <c>AcDbPlotSettings</c>, matching AutoCAD 2021.
        /// </summary>
        private void ComputeFitAndCenter(CadDocument document, CadSpace space, DisplayBox display)
        {
            _fittedStdScale = null;

            if (!FitToPaper && (!Centered || Area == CadPlotArea.Layout))
            {
                return;
            }

            double unitMm = PaperUnitMillimetres;

            if (FitToPaper && Area == CadPlotArea.Layout && !space.IsModel)
            {
                PaperUnits = unitMm;
                DrawingUnits = 1.0;
                _fittedStdScale = 1.0;
                return;
            }

            CadPlotPage page = CadPlotPage.Compute(document, space, this, display);

            if (page.IsEmpty)
            {
                return;
            }

            if (FitToPaper && page.Scale > 0.0 && Guard.IsFinite(page.Scale))
            {
                double scaleInPaperUnits = page.Scale / unitMm;

                if (scaleInPaperUnits > 0.0 && Guard.IsFinite(1.0 / scaleInPaperUnits))
                {
                    PaperUnits = unitMm;
                    DrawingUnits = 1.0 / scaleInPaperUnits;
                    _fittedStdScale = scaleInPaperUnits;
                }
            }

            if (Centered && Area != CadPlotArea.Layout && Guard.IsFinite(page.OffsetX) && Guard.IsFinite(page.OffsetY))
            {
                OffsetX = page.OffsetX;
                OffsetY = page.OffsetY;
            }
        }

        internal void Write(DxfDatabase database, DxfPlotSettings layout)
        {
            CadPaper paper = Paper;
            bool turned = CadPlotPage.IsTurned(this);

            if (layout is DxfLayout && PageSetupName != null)
            {
                layout.PlotSettingsName = PageSetupName;
            }

            layout.PlotConfigurationName = DeviceName ?? PdfDevice;
            bool isPixels = paper.IsPixels || (IsNoneDevice && NoneMedia != null && NoneMedia.IsPixels);
            DxfPlotPaperUnit paperUnits =
                isPixels ? DxfPlotPaperUnit.Pixels
                : PaperUnitsKind == DxfPlotPaperUnit.Inches ? DxfPlotPaperUnit.Inches
                : DxfPlotPaperUnit.Millimeters;
            layout.PlotPaperUnits = paperUnits;

            // The margins first, checked against the sheet the layout has, then the sheet: margins of 5 fit any sheet listed.
            var margins = new DxfExtents2d(
                new GeoPoint2(paper.MarginLeft, paper.MarginBottom),
                new GeoPoint2(paper.MarginRight, paper.MarginTop)
            );
            GeoPoint2 size = layout.PlotPaperSize;
            string canonicalOverride = IsNoneDevice ? NoneMedia?.CanonicalName : null;

            if (
                size.X > 0.0
                && size.Y > 0.0
                && !(
                    margins.MinPoint.X + margins.MaxPoint.X < size.X && margins.MinPoint.Y + margins.MaxPoint.Y < size.Y
                )
            )
            {
                WritePaper(layout, paper, canonicalOverride);
                layout.PlotPaperMargins = margins;
            }
            else
            {
                layout.PlotPaperMargins = margins;
                WritePaper(layout, paper, canonicalOverride);
            }

            layout.PlotRotation = (DxfPlotRotation)((turned ? 1 : 0) + (UpsideDown ? 2 : 0));
            layout.PlotOrigin = new GeoPoint2(OffsetX, OffsetY);
            GeoPoint2 image = PaperImageOrigin;
            GeoPoint2 stored = StoredImageOrigin(layout);

            // Another plotter or sheet has no use for the origin of the one before.
            if (
                Math.Abs(image.X - stored.X) > Tolerance.Default.EqualPoint
                || Math.Abs(image.Y - stored.Y) > Tolerance.Default.EqualPoint
            )
            {
                CadLayouts.SetSubclassGroups(
                    layout,
                    "AcDbPlotSettings",
                    new[]
                    {
                        new KeyValuePair<int, string>(148, image.X.ToString("R", CultureInfo.InvariantCulture)),
                        new KeyValuePair<int, string>(149, image.Y.ToString("R", CultureInfo.InvariantCulture)),
                    },
                    147,
                    142
                );
            }

            switch (Area)
            {
                case CadPlotArea.Extents:
                    layout.PlotType = DxfPlotType.Extents;
                    break;
                case CadPlotArea.Limits:
                    layout.PlotType = DxfPlotType.Limits;
                    break;
                case CadPlotArea.Window:
                    layout.PlotType = DxfPlotType.Window;
                    break;
                case CadPlotArea.View:
                    layout.PlotType = DxfPlotType.View;
                    break;
                case CadPlotArea.Layout:
                    layout.PlotType = layout.ModelType ? DxfPlotType.Extents : DxfPlotType.Layout;
                    break;
                default:
                    layout.PlotType = DxfPlotType.Display;
                    break;
            }

            layout.PlotViewName = ViewName;

            if (!Window.IsEmpty)
            {
                layout.PlotWindowArea = new DxfExtents2d(
                    new GeoPoint2(Window.MinX, Window.MinY),
                    new GeoPoint2(Window.MaxX, Window.MaxY)
                );
            }

            double unitMm = paperUnits == DxfPlotPaperUnit.Inches ? 25.4 : 1.0;
            double scalePaper = PaperUnits / unitMm;
            layout.CustomPrintScale = new DxfCustomScale(scalePaper, DrawingUnits);
            DxfStdScaleType standard = FitToPaper ? DxfStdScaleType.ScaleToFit : Standard(scalePaper, DrawingUnits);
            bool isStandard = FitToPaper || (UseStandardScale && standard != DxfStdScaleType.ScaleToFit);

            if (isStandard)
            {
                layout.StdScaleType = standard;
            }

            layout.UseStandardScale = isStandard;
            layout.PlotCentered = Centered && Area != CadPlotArea.Layout;
            layout.CurrentStyleSheet = StyleSheet;
            layout.PlotPlotStyles = PlotWithPlotStyles;
            layout.PrintLineweights = PlotLineweights;
            layout.ScaleLineweights = ScaleLineweights;
            WriteExtraPlotFlags(database, layout);
            WriteTransparency(layout, PlotTransparency);
        }

        private const string TransparencyApplication = "PLOTTRANSPARENCY";

        private static bool ReadTransparency(DxfPlotSettings layout) =>
            layout
                .GetXDataForApplication(TransparencyApplication)
                ?.Any(g => g.TypeCode == 1071 && g.Value.Trim() != "0") == true;

        // DxfPlotSettings.CopyFrom copies no extended data: what copies page settings takes this across with them.
        internal static void CopyTransparency(DxfPlotSettings from, DxfPlotSettings to) =>
            WriteTransparency(to, ReadTransparency(from));

        // Settings never given transparency are left with no extended data of it, as AutoCAD leaves them.
        private static void WriteTransparency(DxfPlotSettings layout, bool transparency)
        {
            if (transparency || layout.GetXDataForApplication(TransparencyApplication) != null)
            {
                layout.WriteXData(
                    new[]
                    {
                        new DxfTypedValue(1001, TransparencyApplication),
                        new DxfTypedValue(1071, transparency ? "1" : "0"),
                    },
                    false
                );
            }
        }

        /// <summary>
        /// Writes the <c>AcDbPlotSettings</c> groups that <see cref="DxfPlotSettings"/> exposes read-only: flag 512
        /// (<c>DrawViewportsFirst</c>, inverted for "Plot paper space first?"), flag 8 (<c>PlotHidden</c>), groups 76/77/78
        /// (<c>ShadePlot</c>, <c>ShadePlotResLevel</c>, <c>ShadePlotCustomDpi</c>), group 147 when Fit, and group 333
        /// (Visual Style handle), matching AutoCAD 2021.
        /// </summary>
        private void WriteExtraPlotFlags(DxfDatabase database, DxfPlotSettings layout)
        {
            DxfItem item = layout.Item;

            if (item?.File == null)
            {
                return;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);
            int flags = 0;

            foreach (int i in CadLayouts.SubclassGroups(groups, "AcDbPlotSettings", out _))
            {
                if (
                    groups[i].TypeCode == 70
                    && int.TryParse(
                        groups[i].Value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int parsed
                    )
                )
                {
                    flags = parsed;
                    break;
                }
            }

            if (!layout.ModelType)
            {
                // AutoCAD 2021: Plot paper space first = Yes clears bit 512 (DrawViewportsFirst); No sets bit 512.
                flags = PlotPaperSpaceFirst ? (flags & ~512) : (flags | 512);
            }

            bool hidden = layout.ModelType ? ShadePlot == DxfPlotSettingsShadePlotType.Hidden : HidePaperSpaceObjects;
            flags = hidden ? (flags | 8) : (flags & ~8);

            CadLayouts.SetSubclassGroups(
                layout,
                "AcDbPlotSettings",
                new[] { new KeyValuePair<int, string>(70, flags.ToString(CultureInfo.InvariantCulture)) },
                143
            );

            if (item.File.Supports(1018))
            {
                DxfPlotSettingsShadePlotType shade = layout.ModelType
                    ? ShadePlot
                    : (
                        HidePaperSpaceObjects
                            ? DxfPlotSettingsShadePlotType.Hidden
                            : DxfPlotSettingsShadePlotType.Wireframe
                    );
                CadLayouts.SetSubclassGroups(
                    layout,
                    "AcDbPlotSettings",
                    new[]
                    {
                        new KeyValuePair<int, string>(76, ((int)shade).ToString(CultureInfo.InvariantCulture)),
                        new KeyValuePair<int, string>(
                            77,
                            ((int)ShadePlotResLevel).ToString(CultureInfo.InvariantCulture)
                        ),
                        new KeyValuePair<int, string>(78, ShadePlotCustomDpi.ToString(CultureInfo.InvariantCulture)),
                    },
                    75
                );
            }

            if (FitToPaper && _fittedStdScale.HasValue)
            {
                CadLayouts.SetSubclassGroups(
                    layout,
                    "AcDbPlotSettings",
                    new[]
                    {
                        new KeyValuePair<int, string>(
                            147,
                            _fittedStdScale.Value.ToString("G17", CultureInfo.InvariantCulture)
                        ),
                    },
                    78,
                    77,
                    76,
                    75
                );
            }

            if (layout.ModelType && ShadePlot == DxfPlotSettingsShadePlotType.VisualStyle)
            {
                string handle = EnsureVisualStyleHandle(database, item.File, ShadePlotVisualStyle);

                if (handle != null)
                {
                    CadLayouts.SetSubclassGroups(
                        layout,
                        "AcDbPlotSettings",
                        new[] { new KeyValuePair<int, string>(333, handle) },
                        149,
                        148,
                        147,
                        78,
                        77,
                        76
                    );
                }
            }
            else
            {
                RemovePlotSettingsGroup(item, 333);
            }
        }

        private static string ReadShadePlotVisualStyle(DxfDatabase database, DxfPlotSettings layout)
        {
            DxfItem item = layout?.Item;
            DxfDBDictionary styles = database?.VisualStyleDictionary;

            if (item?.File == null || styles == null)
            {
                return string.Empty;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);
            string handle = null;

            foreach (int i in CadLayouts.SubclassGroups(groups, "AcDbPlotSettings", out _))
            {
                if (groups[i].TypeCode == 333)
                {
                    handle = groups[i].Value.Trim();
                    break;
                }
            }

            if (string.IsNullOrEmpty(handle))
            {
                return string.Empty;
            }

            foreach (DxfDBDictionaryEntry entry in styles)
            {
                if (string.Equals(entry.Value?.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Key ?? string.Empty;
                }
            }

            return string.Empty;
        }

        private static string FindVisualStyleHandle(DxfDatabase database, string name)
        {
            DxfDBDictionary styles = database?.VisualStyleDictionary;

            if (styles == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (DxfDBDictionaryEntry entry in styles)
            {
                if (string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase) && entry.Value != null)
                {
                    return entry.Value.Handle;
                }
            }

            string alias =
                string.Equals(name, "Wireframe", StringComparison.OrdinalIgnoreCase) ? "3dWireframe"
                : string.Equals(name, "Hidden", StringComparison.OrdinalIgnoreCase) ? "3dHidden"
                : null;

            if (alias != null)
            {
                foreach (DxfDBDictionaryEntry entry in styles)
                {
                    if (string.Equals(entry.Key, alias, StringComparison.OrdinalIgnoreCase) && entry.Value != null)
                    {
                        return entry.Value.Handle;
                    }
                }
            }

            return null;
        }

        private static string EnsureVisualStyleHandle(DxfDatabase database, DxfFile file, string name)
        {
            if (database == null || file == null || !file.Supports(1021))
            {
                return null;
            }

            string key = string.IsNullOrWhiteSpace(name) ? "Realistic" : name.Trim();
            string existing = FindVisualStyleHandle(database, key);

            if (existing != null)
            {
                return existing;
            }

            DxfDBDictionary styles = database.VisualStyleDictionary;

            if (styles == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_VISUALSTYLE", new DxfDBDictionary());
                styles = database.VisualStyleDictionary;
            }

            if (styles == null)
            {
                return null;
            }

            DxfItem created = styles.AddSorted(key, "VISUALSTYLE", b => WriteVisualStyle(b, file, key));
            return created?.Handle;
        }

        private readonly struct VisualStylePreset
        {
            public readonly string Name;
            public readonly int TypeCode;
            public readonly string FaceLightingModel;
            public readonly string FaceLightingQuality;
            public readonly string FaceColorMode;
            public readonly int FaceModifiers;
            public readonly string FaceOpacity;
            public readonly string EdgeModel;
            public readonly string EdgeStyles;
            public readonly string EdgeObscuredColor;
            public readonly string EdgeObscuredLinetype;
            public readonly string EdgeCreaseAngle;
            public readonly string EdgeModifiers;
            public readonly string EdgeColor;
            public readonly string EdgeSilhouetteColor;
            public readonly string EdgeSilhouetteTrueColor;
            public readonly string EdgeSilhouetteWidth;
            public readonly string DisplayStyles;
            public readonly bool Is2dWireframe;

            public VisualStylePreset(
                string name,
                int typeCode,
                string faceLightingModel,
                string faceLightingQuality,
                string faceColorMode,
                int faceModifiers,
                string faceOpacity,
                string edgeModel,
                string edgeStyles,
                string edgeObscuredColor,
                string edgeObscuredLinetype,
                string edgeCreaseAngle,
                string edgeModifiers,
                string edgeColor,
                string edgeSilhouetteColor,
                string edgeSilhouetteTrueColor,
                string edgeSilhouetteWidth,
                string displayStyles,
                bool is2dWireframe = false
            )
            {
                Name = name;
                TypeCode = typeCode;
                FaceLightingModel = faceLightingModel;
                FaceLightingQuality = faceLightingQuality;
                FaceColorMode = faceColorMode;
                FaceModifiers = faceModifiers;
                FaceOpacity = faceOpacity;
                EdgeModel = edgeModel;
                EdgeStyles = edgeStyles;
                EdgeObscuredColor = edgeObscuredColor;
                EdgeObscuredLinetype = edgeObscuredLinetype;
                EdgeCreaseAngle = edgeCreaseAngle;
                EdgeModifiers = edgeModifiers;
                EdgeColor = edgeColor;
                EdgeSilhouetteColor = edgeSilhouetteColor;
                EdgeSilhouetteTrueColor = edgeSilhouetteTrueColor;
                EdgeSilhouetteWidth = edgeSilhouetteWidth;
                DisplayStyles = displayStyles;
                Is2dWireframe = is2dWireframe;
            }
        }

        // AutoCAD 2021 built-in AcDbVisualStyle presets, measured from AutoCAD 2021's own ACAD_VISUALSTYLE dictionary.
        private static readonly VisualStylePreset[] VisualStylePresets =
        {
            new VisualStylePreset(
                "2dWireframe",
                4,
                "0",
                "2",
                "0",
                0,
                "0.6",
                "1",
                "4",
                "257",
                "1",
                "1.0",
                "0",
                "257",
                "7",
                null,
                "5",
                "1",
                true
            ),
            new VisualStylePreset(
                "Wireframe",
                5,
                "0",
                "2",
                "0",
                0,
                "0.6",
                "1",
                "4",
                "257",
                "1",
                "1.0",
                "0",
                "257",
                "7",
                null,
                "3",
                "1"
            ),
            new VisualStylePreset(
                "Hidden",
                6,
                "1",
                "2",
                "2",
                0,
                "0.6",
                "2",
                "2",
                "257",
                "2",
                "40.0",
                "0",
                "257",
                "7",
                null,
                "3",
                "1"
            ),
            new VisualStylePreset(
                "Realistic",
                8,
                "2",
                "3",
                "0",
                2,
                "0.6",
                "0",
                "0",
                "257",
                "1",
                "1.0",
                "8",
                "257",
                "7",
                null,
                "3",
                "13"
            ),
            new VisualStylePreset(
                "Conceptual",
                9,
                "3",
                "2",
                "0",
                0,
                "0.6",
                "2",
                "2",
                "257",
                "1",
                "179.0",
                "8",
                "7",
                "7",
                null,
                "3",
                "1"
            ),
            new VisualStylePreset(
                "Shades of Gray", // not translated: the name of a visual style
                23,
                "2",
                "2",
                "3",
                0,
                "0.6",
                "2",
                "2",
                "7",
                "1",
                "40.0",
                "8",
                "7",
                "7",
                null,
                "3",
                "1"
            ),
            new VisualStylePreset(
                "Sketchy",
                24,
                "1",
                "2",
                "2",
                0,
                "0.6",
                "2",
                "2",
                "7",
                "1",
                "40.0",
                "11",
                "7",
                "7",
                null,
                "6",
                "1"
            ),
            new VisualStylePreset(
                "X-Ray",
                25,
                "2",
                "2",
                "1",
                1,
                "0.5",
                "1",
                "0",
                "257",
                "1",
                "1.0",
                "8",
                "7",
                "7",
                null,
                "3",
                "13"
            ),
            new VisualStylePreset(
                "Shaded with edges", // not translated: the name of a visual style
                26,
                "2",
                "2",
                "1",
                2,
                "0.6",
                "1",
                "2",
                "257",
                "2",
                "1.0",
                "8",
                "257",
                "7",
                null,
                "3",
                "5"
            ),
            new VisualStylePreset(
                "Shaded",
                27,
                "2",
                "2",
                "1",
                2,
                "0.6",
                "0",
                "4",
                "257",
                "1",
                "1.0",
                "8",
                "257",
                "8",
                "7895160",
                "3",
                "5"
            ),
        };

        private static VisualStylePreset VisualStylePresetFor(string name, out int typeCode)
        {
            string lookup =
                string.Equals(name, "3dWireframe", StringComparison.OrdinalIgnoreCase) ? "Wireframe"
                : string.Equals(name, "3dHidden", StringComparison.OrdinalIgnoreCase) ? "Hidden"
                : name;

            foreach (VisualStylePreset preset in VisualStylePresets)
            {
                if (string.Equals(preset.Name, lookup, StringComparison.OrdinalIgnoreCase))
                {
                    typeCode = preset.TypeCode;
                    return preset;
                }
            }

            typeCode = 29;
            return VisualStylePresets[3];
        }

        private static (int LegacyCode, int ListedCode, string Value, string TrueColor)[] VisualStyleBaseProperties(
            VisualStylePreset p
        ) =>
            new (int, int, string, string)[]
            {
                (71, 90, p.FaceLightingModel, null),
                (72, 90, p.FaceLightingQuality, null),
                (73, 90, p.FaceColorMode, null),
                (90, 90, p.FaceModifiers.ToString(CultureInfo.InvariantCulture), null),
                (40, 40, p.FaceOpacity, null),
                (41, 40, "30.0", null),
                (63, 62, "7", "16777215"),
                (74, 90, p.EdgeModel, null),
                (91, 90, p.EdgeStyles, null),
                (64, 62, "7", null),
                (65, 62, p.EdgeObscuredColor, null),
                (75, 90, p.EdgeObscuredLinetype, null),
                (175, 90, "1", null),
                (42, 40, p.EdgeCreaseAngle, null),
                (92, 90, p.EdgeModifiers, null),
                (66, 62, p.EdgeColor, null),
                (43, 40, "1.0", null),
                (76, 90, "1", null),
                (77, 90, "6", null),
                (78, 90, "2", null),
                (67, 62, p.EdgeSilhouetteColor, p.EdgeSilhouetteTrueColor),
                (79, 90, p.EdgeSilhouetteWidth, null),
                (170, 90, "0", null),
                (171, 90, "0", null),
                (290, 290, "0", null),
                (93, 90, p.DisplayStyles, null),
                (44, 40, "0.0", null),
                (173, 90, "0", null),
            };

        /// <summary>Writes an AutoCAD 2021 <c>AcDbVisualStyle</c> record for R2007, R2010 or R2013+.</summary>
        private static void WriteVisualStyle(DxfFile.Builder builder, DxfFile file, string name)
        {
            VisualStylePreset preset = VisualStylePresetFor(name, out int typeCode);
            (int LegacyCode, int ListedCode, string Value, string TrueColor)[] baseProps = VisualStyleBaseProperties(
                preset
            );
            builder.Group(100, "AcDbVisualStyle");
            builder.Group(2, name);
            builder.Group(70, typeCode.ToString(CultureInfo.InvariantCulture));

            if (file.Supports(1027))
            {
                List<KeyValuePair<int, string>> tail = DxfVersionConverter.DefaultVisualStyleTail();

                if (preset.Is2dWireframe && tail.Count >= 5)
                {
                    tail[0] = new KeyValuePair<int, string>(290, "1");
                    tail[4] = new KeyValuePair<int, string>(290, "0");
                }

                builder.Group(177, "3");
                builder.Group(291, "0");
                builder.Group(70, (baseProps.Length + 30).ToString(CultureInfo.InvariantCulture));

                foreach ((int LegacyCode, int ListedCode, string Value, string TrueColor) prop in baseProps)
                {
                    builder.Group(prop.ListedCode, prop.Value);

                    if (prop.TrueColor != null)
                    {
                        builder.Group(420, prop.TrueColor);
                    }

                    builder.Group(176, "1");
                }

                foreach (KeyValuePair<int, string> pair in tail)
                {
                    builder.Group(pair.Key, pair.Value);
                }
            }
            else if (file.Supports(1024))
            {
                builder.Group(177, "2");
                builder.Group(291, "0");

                foreach ((int LegacyCode, int ListedCode, string Value, string TrueColor) prop in baseProps)
                {
                    builder.Group(prop.LegacyCode, prop.Value);

                    if (prop.TrueColor != null)
                    {
                        builder.Group(prop.LegacyCode + 358, prop.TrueColor);
                    }

                    builder.Group(176, "1");
                }
            }
            else
            {
                foreach ((int LegacyCode, int ListedCode, string Value, string TrueColor) prop in baseProps)
                {
                    string value = prop.Value;

                    if (
                        (prop.LegacyCode == 40 && (preset.FaceModifiers & 1) == 0)
                        || (prop.LegacyCode == 41 && (preset.FaceModifiers & 2) == 0)
                    )
                    {
                        value = "-" + value;
                    }

                    builder.Group(prop.LegacyCode, value);

                    if (prop.TrueColor != null)
                    {
                        builder.Group(prop.LegacyCode + 358, prop.TrueColor);
                    }

                    if (prop.LegacyCode == 41)
                    {
                        builder.Group(62, "5");
                    }
                    else if (prop.LegacyCode == 290)
                    {
                        builder.Group(174, "0");
                    }
                }

                builder.Group(291, "0");
                builder.Group(45, "0.0");
            }
        }

        private static void RemovePlotSettingsGroup(DxfItem item, int code)
        {
            DxfFile file = item.File;
            IReadOnlyList<DxfTypedValue> groups = file.GroupsOf(item);
            List<int> indices = CadLayouts.SubclassGroups(groups, "AcDbPlotSettings", out int markerIndex);

            if (markerIndex < 0)
            {
                return;
            }

            int targetIndex = -1;

            foreach (int i in indices)
            {
                if (groups[i].TypeCode == code)
                {
                    targetIndex = i;
                    break;
                }
            }

            if (targetIndex < 0)
            {
                return;
            }

            int start = markerIndex + 1;
            List<DxfTypedValue> tail = file.TailOf(item, start);
            int removeOffset = targetIndex - start;

            if (removeOffset < 0 || removeOffset >= tail.Count)
            {
                return;
            }

            var updated = new List<KeyValuePair<int, string>>(tail.Count - 1);

            for (int i = 0; i < tail.Count; i++)
            {
                if (i != removeOffset)
                {
                    updated.Add(new KeyValuePair<int, string>(tail[i].TypeCode, tail[i].Value));
                }
            }

            file.ReplaceTail(item, start, updated);
        }

        // Metric standard scales first (matching AutoCAD 2021 priority where 1:2 shadows 6"=1', 1:4 shadows 3"=1',
        // 1:16 shadows 3/4"=1' and 1:1 shadows 1'=1'), followed by the 14 architectural imperial standard scales.
        private static readonly (double Ratio, DxfStdScaleType Type, string Label)[] StandardScales =
        {
            (1.0, DxfStdScaleType.StdScale1To1, "1:1"),
            (1.0 / 2.0, DxfStdScaleType.StdScale1To2, "1:2"),
            (1.0 / 4.0, DxfStdScaleType.StdScale1To4, "1:4"),
            (1.0 / 5.0, DxfStdScaleType.StdScale1To5, "1:5"),
            (1.0 / 8.0, DxfStdScaleType.StdScale1To8, "1:8"),
            (1.0 / 10.0, DxfStdScaleType.StdScale1To10, "1:10"),
            (1.0 / 16.0, DxfStdScaleType.StdScale1To16, "1:16"),
            (1.0 / 20.0, DxfStdScaleType.StdScale1To20, "1:20"),
            (1.0 / 30.0, DxfStdScaleType.StdScale1To30, "1:30"),
            (1.0 / 40.0, DxfStdScaleType.StdScale1To40, "1:40"),
            (1.0 / 50.0, DxfStdScaleType.StdScale1To50, "1:50"),
            (1.0 / 100.0, DxfStdScaleType.StdScale1To100, "1:100"),
            (2.0, DxfStdScaleType.StdScale2To1, "2:1"),
            (4.0, DxfStdScaleType.StdScale4To1, "4:1"),
            (8.0, DxfStdScaleType.StdScale8To1, "8:1"),
            (10.0, DxfStdScaleType.StdScale10To1, "10:1"),
            (100.0, DxfStdScaleType.StdScale100To1, "100:1"),
            (1000.0, DxfStdScaleType.StdScale1000To1, "1000:1"),
            (1.0 / 1536.0, DxfStdScaleType.StdScale1To128InchIs1ft, "1/128\"=1'"),
            (1.0 / 768.0, DxfStdScaleType.StdScale1To64InchIs1ft, "1/64\"=1'"),
            (1.0 / 384.0, DxfStdScaleType.StdScale1To32InchIs1ft, "1/32\"=1'"),
            (1.0 / 192.0, DxfStdScaleType.StdScale1To16InchIs1ft, "1/16\"=1'"),
            (1.0 / 128.0, DxfStdScaleType.StdScale3To32InchIs1ft, "3/32\"=1'"),
            (1.0 / 96.0, DxfStdScaleType.StdScale1To8InchIs1ft, "1/8\"=1'"),
            (1.0 / 64.0, DxfStdScaleType.StdScale3To16InchIs1ft, "3/16\"=1'"),
            (1.0 / 48.0, DxfStdScaleType.StdScale1To4InchIs1ft, "1/4\"=1'"),
            (1.0 / 32.0, DxfStdScaleType.StdScale3To8InchIs1ft, "3/8\"=1'"),
            (1.0 / 24.0, DxfStdScaleType.StdScale1To2InchIs1ft, "1/2\"=1'"),
            (1.0 / 16.0, DxfStdScaleType.StdScale3To4InchIs1ft, "3/4\"=1'"),
            (1.0 / 12.0, DxfStdScaleType.StdScale1InchIs1ft, "1\"=1'"),
            (1.0 / 4.0, DxfStdScaleType.StdScale3InchIs1ft, "3\"=1'"),
            (1.0 / 2.0, DxfStdScaleType.StdScale6InchIs1ft, "6\"=1'"),
            (1.0, DxfStdScaleType.StdScale1ftIs1ft, "1'=1'"),
        };

        /// <summary>AutoCAD's standard scale of a ratio (metric and imperial); <see cref="DxfStdScaleType.ScaleToFit"/> for custom.</summary>
        internal static DxfStdScaleType Standard(double paper, double drawing)
        {
            foreach ((double Ratio, DxfStdScaleType Type, string Label) entry in StandardScales)
            {
                if (SameRatio(paper, drawing, entry.Ratio, 1.0))
                {
                    return entry.Type;
                }
            }

            return DxfStdScaleType.ScaleToFit;
        }

        /// <summary>AutoCAD 2021's prompt label for a standard scale (e.g. <c>1:2</c>, <c>2:1</c>, <c>1/8"=1'</c>); null for Fit/unknown.</summary>
        internal static string StandardScaleLabel(DxfStdScaleType type)
        {
            foreach ((double Ratio, DxfStdScaleType Type, string Label) entry in StandardScales)
            {
                if (entry.Type == type)
                {
                    return entry.Label;
                }
            }

            return null;
        }

        /// <summary>A media entry of AutoCAD 2021's <c>none_device</c>, with its exact display label, canonical name and margins.</summary>
        internal sealed class NoneMediaEntry
        {
            internal NoneMediaEntry(CadPaper paper, string label, string canonicalName, bool isPixels)
            {
                Paper = paper;
                Label = label;
                CanonicalName = canonicalName;
                IsPixels = isPixels;
            }

            internal CadPaper Paper { get; }
            internal string Label { get; }
            internal string CanonicalName { get; }
            internal bool IsPixels { get; }
        }

        /// <summary>
        /// AutoCAD 2021's 46 media sizes for <c>none_device</c> in exact listing order: Letter and Legal (6.35 mm margins),
        /// ANSI and ARCH inch sheets (6.35 / 19.05 mm margins), ISO and 700mm metric sheets (7.5 / 20.0 mm margins), and
        /// 6 pixel sizes (VGA to Sun Hi-Res).
        /// </summary>
        internal static IReadOnlyList<NoneMediaEntry> NoneDeviceMedia { get; } =
            Array.AsReadOnly(
                new[]
                {
                    NoneInch("Letter", 8.5, 11.0, 6.35, 6.35, "8.50", "11.00"), // not translated: a paper size's name
                    NoneInch("Legal", 8.5, 14.0, 6.35, 6.35, "8.50", "14.0"), // not translated: a paper size's name
                    NoneInch("ANSI A", 8.5, 11.0, 6.35, 19.05, "8.50", "11.00"),
                    NoneInch("ANSI A", 11.0, 8.5, 6.35, 19.05, "11.00", "8.50"),
                    NoneInch("ANSI B", 11.0, 17.0, 6.35, 19.05, "11.00", "17.00"),
                    NoneInch("ANSI B", 17.0, 11.0, 6.35, 19.05, "17.00", "11.00"),
                    NoneInch("ANSI C", 17.0, 22.0, 6.35, 19.05, "17.00", "22.00"),
                    NoneInch("ANSI C", 22.0, 17.0, 6.35, 19.05, "22.00", "17.00"),
                    NoneInch("ANSI D", 22.0, 34.0, 6.35, 19.05, "22.00", "34.00"),
                    NoneInch("ANSI D", 34.0, 22.0, 6.35, 19.05, "34.00", "22.00"),
                    NoneInch("ANSI E", 34.0, 44.0, 6.35, 19.05, "34.00", "44.00"),
                    NoneInch("ANSI E", 44.0, 34.0, 6.35, 19.05, "44.00", "34.00"),
                    NoneInch("ARCH C", 18.0, 24.0, 6.35, 19.05, "18.00", "24.00"),
                    NoneInch("ARCH C", 24.0, 18.0, 6.35, 19.05, "24.00", "18.00"),
                    NoneInch("ARCH D", 24.0, 36.0, 6.35, 19.05, "24.00", "36.00"),
                    NoneInch("ARCH D", 36.0, 24.0, 6.35, 19.05, "36.00", "24.00"),
                    NoneInch("ARCH E", 36.0, 48.0, 6.35, 19.05, "36.00", "48.00"),
                    NoneInch("ARCH E", 48.0, 36.0, 6.35, 19.05, "48.00", "36.00"),
                    NoneInch("ARCH E1", 30.0, 42.0, 6.35, 19.05, "30.00", "42.00"), // not translated: a paper size's name
                    NoneInch("ARCH E1", 42.0, 30.0, 6.35, 19.05, "42.00", "30.00"), // not translated: a paper size's name
                    NoneMm("ISO A4", 210.0, 297.0),
                    NoneMm("ISO A4", 297.0, 210.0),
                    NoneMm("ISO A3", 297.0, 420.0),
                    NoneMm("ISO A3", 420.0, 297.0),
                    NoneMm("ISO A2", 420.0, 594.0),
                    NoneMm("ISO A2", 594.0, 420.0),
                    NoneMm("ISO A1", 594.0, 841.0),
                    NoneMm("ISO A1", 841.0, 594.0),
                    NoneMm("ISO A0", 841.0, 1189.0),
                    NoneMm("ISO A0", 1189.0, 841.0),
                    NoneMm("ISO B5", 182.0, 237.0),
                    NoneMm("ISO B5", 237.0, 182.0),
                    NoneMm("ISO B4", 250.0, 354.0),
                    NoneMm("ISO B4", 354.0, 250.0),
                    NoneMm("ISO B2", 500.0, 707.0),
                    NoneMm("ISO B2", 707.0, 500.0),
                    NoneMm("ISO B1", 707.0, 1000.0),
                    NoneMm("ISO B1", 1000.0, 707.0),
                    NoneMm("ISO C5", 229.0, 162.0),
                    NoneMm("700mm", 700.0, 1000.0),
                    NonePixels("VGA", 480, 640),
                    NonePixels("Super VGA", 600, 800), // not translated: a paper size's name
                    NonePixels("XGA", 768, 1024),
                    NonePixels("Sun Standard", 900, 1152), // not translated: a paper size's name
                    NonePixels("XGA Hi-Res", 1200, 1600), // not translated: a paper size's name
                    NonePixels("Sun Hi-Res", 1280, 1600), // not translated: a paper size's name
                }
            );

        internal static NoneMediaEntry FindNoneMedia(string typed)
        {
            foreach (NoneMediaEntry entry in NoneDeviceMedia)
            {
                if (
                    string.Equals(typed, entry.Label, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, entry.Paper.Name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(typed, entry.CanonicalName, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return entry;
                }
            }

            return null;
        }

        private static NoneMediaEntry MatchNoneMedia(string canonical, CadPaper paper)
        {
            if (paper == null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(canonical))
            {
                foreach (NoneMediaEntry entry in NoneDeviceMedia)
                {
                    if (
                        string.Equals(entry.CanonicalName, canonical.Trim(), StringComparison.OrdinalIgnoreCase)
                        && entry.Paper.IsSameAs(paper)
                    )
                    {
                        return entry;
                    }
                }
            }

            foreach (NoneMediaEntry entry in NoneDeviceMedia)
            {
                if (entry.Paper.IsSameAs(paper))
                {
                    return entry;
                }
            }

            return null;
        }

        private static NoneMediaEntry NoneInch(
            string name,
            double widthInches,
            double heightInches,
            double sideMargin,
            double topBottomMargin,
            string widthText,
            string heightText
        )
        {
            var paper = new CadPaper(
                name,
                Math.Round(widthInches * 25.4, 6),
                Math.Round(heightInches * 25.4, 6),
                sideMargin,
                topBottomMargin,
                sideMargin,
                topBottomMargin
            );
            string label = name + " (" + widthText + " x " + heightText + " Inches)"; // not translated: a paper size's name
            string canonical = name.Replace(' ', '_') + "_(" + widthText + "_x_" + heightText + "_Inches)";
            return new NoneMediaEntry(paper, label, canonical, false);
        }

        private static NoneMediaEntry NoneMm(string name, double width, double height)
        {
            var paper = new CadPaper(name, width, height, 7.5, 20.0, 7.5, 20.0);
            return new NoneMediaEntry(paper, paper.Label, paper.CanonicalName, false);
        }

        private static NoneMediaEntry NonePixels(string name, int width, int height)
        {
            var paper = new CadPaper(name, width, height, 0.0, 0.0, 0.0, 0.0);
            string w = width.ToString("0.00", CultureInfo.InvariantCulture);
            string h = height.ToString("0.00", CultureInfo.InvariantCulture);
            string label = name + " (" + w + " x " + h + " Pixels)"; // not translated: a paper size's name
            string canonical = name.Replace(' ', '_') + "_(" + w + "_x_" + h + "_Pixels)";
            return new NoneMediaEntry(paper, label, canonical, true);
        }

        /// <summary>
        /// Writes the sheet's size (groups 44 and 45), layout limits and canonical name (group 4) to plot settings:
        /// <see cref="DxfPlotSettings.CanonicalMediaName"/> only accepts names ending in <c>_MM)</c>, so an inch or
        /// <c>none_device</c> sheet writes its millimetre size through the setter first and then updates group 4 of
        /// <c>AcDbPlotSettings</c> to AutoCAD's canonical name.
        /// </summary>
        private static void WritePaper(DxfPlotSettings layout, CadPaper paper, string canonicalOverride)
        {
            string mmCanonical = paper.MmCanonicalName;
            layout.CanonicalMediaName = mmCanonical;
            string canonical = canonicalOverride ?? paper.CanonicalName;

            if (string.Equals(canonical, mmCanonical, StringComparison.Ordinal))
            {
                return;
            }

            DxfItem item = layout.Item;
            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);

            foreach (int i in CadLayouts.SubclassGroups(groups, "AcDbPlotSettings", out _))
            {
                if (groups[i].TypeCode == 4)
                {
                    item.File.SetValueAt(item, i, canonical);
                    return;
                }
            }
        }

        private static double Positive(double value)
        {
            if (!(value > 0.0) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "A unit of a scale is a finite number above nought."
                );
            }

            return value;
        }
    }
}
