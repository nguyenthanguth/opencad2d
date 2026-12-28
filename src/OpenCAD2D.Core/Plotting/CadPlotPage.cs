using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A plot laid on its sheet: the sheet as it lies, the printable area inside its margins, the part of the space plotted,
    /// the scale and where the plot sits, and the transform from the drawing to the sheet in millimetres, the sheet's lower
    /// left corner at (0, 0) and its Y upward. A PDF page, the preview and a printer draw through it alike.
    /// </summary>
    /// <remarks>
    /// The window from (120, 60) to (7 620, 5 360) of model space on ISO A3 on its side, margins 5, at 1:20 and centred: the
    /// sheet 420 by 297, the printable area (5, 5) to (415, 292), the plot 375 by 265 moved (17.5, 11) from the printable
    /// area's corner, so (120, 60) lands at (22.5, 16) and (7 620, 5 360) at (397.5, 281). Fitted, the same window is
    /// 1 mm to 18.4669 units (410 / 7 500 against 287 / 5 300, the smaller), 406.13 by 287 moved (1.93, 0). Turned upside down,
    /// the sheet is turned half round about its middle after the plot is laid: (120, 60) at (397.5, 281).
    /// </remarks>
    public sealed class CadPlotPage
    {
        /// <summary>The points of a PDF in a millimetre: 72 to the inch of 25.4 mm.</summary>
        public const double PointsPerMillimetre = 72.0 / 25.4;

        private CadPlotPage(
            double width,
            double height,
            DisplayBox printable,
            DisplayBox area,
            double scale,
            double offsetX,
            double offsetY,
            Affine2 drawingToSheet,
            bool isBlank
        )
        {
            SheetWidth = width;
            SheetHeight = height;
            Printable = printable;
            Area = area;
            Scale = scale;
            OffsetX = offsetX;
            OffsetY = offsetY;
            DrawingToSheet = drawingToSheet;
            IsBlank = isBlank;
        }

        /// <summary>
        /// Gets what a plot of this page has to say: that its plot style table is on a server that has not answered, and what
        /// is used instead, as "The plot style table mine.ctb is not read: The server \\plans\ctb has not answered yet. The
        /// plot is made without it."; null where there is nothing to say. Set once the page is drawn.
        /// </summary>
        public string Warning { get; internal set; }

        /// <summary>Gets the width of the sheet as it lies, in millimetres: 420 for ISO A3 on its side, 297 upright.</summary>
        public double SheetWidth { get; }

        /// <summary>Gets the height of the sheet as it lies, in millimetres.</summary>
        public double SheetHeight { get; }

        /// <summary>Gets the width of the sheet in the points of a PDF: 1 190.55 for ISO A3 on its side.</summary>
        public double SheetWidthPoints => SheetWidth * PointsPerMillimetre;

        /// <summary>Gets the height of the sheet in the points of a PDF: 841.89 for ISO A3 on its side.</summary>
        public double SheetHeightPoints => SheetHeight * PointsPerMillimetre;

        /// <summary>Gets the printable area on the sheet, in millimetres from its lower left corner: (5, 5) to (415, 292) for ISO A3 on its side.</summary>
        public DisplayBox Printable { get; }

        /// <summary>Gets the part of the space plotted, in drawing units; empty where there is nothing to plot.</summary>
        public DisplayBox Area { get; }

        /// <summary>Gets the scale, millimetres of the sheet per drawing unit: 0.05 at 1:20.</summary>
        public double Scale { get; }

        /// <summary>Gets how far right of the printable area's corner the plot lies, in millimetres, before it is turned upside down.</summary>
        public double OffsetX { get; }

        /// <summary>Gets how far up of the printable area's corner the plot lies, in millimetres.</summary>
        public double OffsetY { get; }

        /// <summary>Gets the transform from the drawing to the sheet, in millimetres from its lower left corner, Y upward.</summary>
        public Affine2 DrawingToSheet { get; }

        /// <summary>Gets whether there is nothing to plot: an area of no width and no height, or none.</summary>
        public bool IsEmpty =>
            Area.IsEmpty
            || (Area.Width == 0.0 && Area.Height == 0.0)
            || !(Scale > 0.0)
            || double.IsInfinity(Scale)
            || !IsFiniteBox(Area)
            || !Guard.IsFinite(OffsetX)
            || !Guard.IsFinite(OffsetY)
            || !Guard.IsFinite(DrawingToSheet.E)
            || !Guard.IsFinite(DrawingToSheet.F);

        internal static bool IsFiniteBox(DisplayBox box) =>
            Guard.IsFinite(box.MinX)
            && Guard.IsFinite(box.MinY)
            && Guard.IsFinite(box.MaxX)
            && Guard.IsFinite(box.MaxY)
            && Guard.IsFinite(box.Width)
            && Guard.IsFinite(box.Height);

        /// <summary>
        /// Gets whether this page was laid out from the blank-sheet fallback for an empty space plotted by Extents or
        /// Display (so callers such as Remote and MCP report no drawing area box instead of the synthetic fallback box).
        /// </summary>
        internal bool IsBlank { get; }

        /// <summary>
        /// Gets the transform from the drawing to the points of a PDF page, its Y downward from the top as a canvas draws: the
        /// sheet's transform then millimetres to points, turned over.
        /// </summary>
        public Affine2 DrawingToPoints =>
            DrawingToSheet.Then(
                new Affine2(PointsPerMillimetre, 0.0, 0.0, -PointsPerMillimetre, 0.0, SheetHeight * PointsPerMillimetre)
            );

        /// <summary>
        /// Lays a plot of a space on its sheet, as AutoCAD's plot places it. The sheet lies on its side where the settings are
        /// landscape, its margins turning with it; the area is what the view shows (<paramref name="display"/>, or the extents,
        /// or a blank page of the chosen sheet when both are empty, as AutoCAD 2021 plots empty Display), the extents
        /// of the space's display list (or a blank page of the chosen sheet when the space has nothing drawn, as AutoCAD 2021
        /// plots empty Extents), the limits (LIMMIN and LIMMAX of model space, a layout's own), the window, the window of a named view, or a layout's
        /// sheet; a viewport VPMAX has maximized is laid as it was before. Fitted, the scale is the larger that keeps the area in the printable area; else the settings' own. The plot
        /// is centred in the printable area where asked, else moved by the offset from its corner; a layout's sheet plotted as
        /// the layout is placed by its origin, the paper's (0, 0) at the printable corner plus the offset. Upside down turns the
        /// plot half round about the middle of the printable area last. A window that is empty, as a page setup saved with the window (0, 0) to
        /// (0, 0), gives an empty page, which plots nothing, as AutoCAD's -PLOT answers it with Invalid Window.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <param name="settings">How it is plotted.</param>
        /// <param name="display">What the view shows, in drawing units, for <see cref="CadPlotArea.Display"/>; the extents are taken where it is empty.</param>
        /// <returns>The plot laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the space or the settings are null.</exception>
        public static CadPlotPage Compute(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            // A viewport VPMAX has maximized is laid as the layout was before it: the maximizing is a view and is not plotted.
            using (document.MinimizedForOutput())
            {
                return ComputeHeld(document, space, settings, display);
            }
        }

        private static CadPlotPage ComputeHeld(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        )
        {
            DisplayBox printable = PrintableOf(settings, out double width, out double height);
            bool layout = settings.Area == CadPlotArea.Layout && !space.IsModel;
            DisplayBox area = AreaOf(document, space, settings, display, printable, width, height, out bool isBlank);
            double scale = settings.Scale;
            // The Layout area of a layout is the printable area to AutoCAD 2021, so that its fit is 1:1 and lies as at 1:1.
            bool oneToOne = layout && settings.FitToPaper && !settings.FitsLayoutPaper;

            if (oneToOne)
            {
                scale = settings.PaperUnitMillimetres;
            }
            else if (settings.FitToPaper)
            {
                double byWidth = area.Width > 0.0 ? printable.Width / area.Width : double.PositiveInfinity;
                double byHeight = area.Height > 0.0 ? printable.Height / area.Height : double.PositiveInfinity;
                scale = Math.Min(byWidth, byHeight);
                scale = double.IsInfinity(scale) ? 0.0 : scale;
            }

            double offsetX;
            double offsetY;
            double e;
            double f;

            if (layout && (!settings.FitToPaper || oneToOne))
            {
                // The paper's origin at the printable area's corner, moved by the offset and by the page setup's paper image origin,
                // as AutoCAD plots a layout: an origin of (10, 15) on A4 puts (10, 20) at (20, 35), turned with the plot. No other
                // plot area moves by it.
                offsetX = settings.OffsetX;
                offsetY = settings.OffsetY;
                e = printable.MinX + offsetX + settings.PaperImageOrigin.X;
                f = printable.MinY + offsetY + settings.PaperImageOrigin.Y;
            }
            else
            {
                bool centred = settings.Centered || (layout && settings.FitToPaper);
                offsetX = centred ? (printable.Width - area.Width * scale) / 2.0 : settings.OffsetX;
                offsetY = centred ? (printable.Height - area.Height * scale) / 2.0 : settings.OffsetY;
                double minX = area.IsEmpty ? 0.0 : area.MinX;
                double minY = area.IsEmpty ? 0.0 : area.MinY;
                e = printable.MinX + offsetX - minX * scale;
                f = printable.MinY + offsetY - minY * scale;
            }

            // Upside down turns the plot half round about the middle of the printable area, which stays where the sheet has it:
            // margins that differ are not turned with the plot, as AutoCAD 2021's are not. With even margins that is the middle
            // of the sheet.
            Affine2 toSheet = settings.UpsideDown
                ? new Affine2(
                    -scale,
                    0.0,
                    0.0,
                    -scale,
                    width - e + (printable.MinX - (width - printable.MaxX)),
                    height - f + (printable.MinY - (height - printable.MaxY))
                )
                : new Affine2(scale, 0.0, 0.0, scale, e, f);
            return new CadPlotPage(width, height, printable, area, scale, offsetX, offsetY, toSheet, isBlank);
        }

        /// <summary>Whether the plot turns the sheet 90° from its physical orientation.</summary>
        internal static bool IsTurned(CadPlotSettings settings) =>
            settings.Landscape != (settings.Paper.Width >= settings.Paper.Height);

        private static DisplayBox PrintableOf(CadPlotSettings settings, out double width, out double height)
        {
            CadPaper paper = settings.Paper;
            bool turned = IsTurned(settings);
            width = turned ? paper.Height : paper.Width;
            height = turned ? paper.Width : paper.Height;

            // A sheet turned a quarter has its top margin at its left and its left one at its bottom, as in AutoCAD 2021.
            double left = turned ? paper.MarginTop : paper.MarginLeft;
            double bottom = turned ? paper.MarginLeft : paper.MarginBottom;
            double right = turned ? paper.MarginBottom : paper.MarginRight;
            double top = turned ? paper.MarginRight : paper.MarginTop;
            return new DisplayBox(left, bottom, width - right, height - top);
        }

        /// <summary>
        /// The fallback plot area for an empty space plotted by Extents or Display: Model's drawing limits when valid
        /// (positive width and height), a layout's paper bounds when valid, else the sheet's printable size (or full sheet
        /// size) so a blank page of the chosen sheet is laid out, matching AutoCAD 2021.
        /// </summary>
        private static DisplayBox BlankAreaForSheet(
            CadDocument document,
            CadSpace space,
            DisplayBox printable,
            double sheetWidth,
            double sheetHeight
        )
        {
            if (space.IsModel)
            {
                DisplayBox limits = LimitsOf(document, space);

                if (IsFiniteBox(limits) && limits.Width > 0.0 && limits.Height > 0.0)
                {
                    return limits;
                }
            }
            else if (IsFiniteBox(space.PaperBounds) && space.PaperBounds.Width > 0.0 && space.PaperBounds.Height > 0.0)
            {
                return space.PaperBounds;
            }

            if (printable.Width > 0.0 && printable.Height > 0.0)
            {
                return new DisplayBox(0.0, 0.0, printable.Width, printable.Height);
            }

            return new DisplayBox(0.0, 0.0, sheetWidth, sheetHeight);
        }

        private static DisplayBox LimitsOf(CadDocument document, CadSpace space)
        {
            if (space.IsModel)
            {
                GeoPoint2 min = document.Database.Limmin;
                GeoPoint2 max = document.Database.Limmax;
                if (
                    !Guard.IsFinite(min.X)
                    || !Guard.IsFinite(min.Y)
                    || !Guard.IsFinite(max.X)
                    || !Guard.IsFinite(max.Y)
                )
                {
                    return DisplayBox.Empty;
                }

                var box = new DisplayBox(
                    Math.Min(min.X, max.X),
                    Math.Min(min.Y, max.Y),
                    Math.Max(min.X, max.X),
                    Math.Max(min.Y, max.Y)
                );
                return IsFiniteBox(box) ? box : DisplayBox.Empty;
            }

            DisplayBox paper = CadLimits.PaperBox(document, space);
            return IsFiniteBox(paper) ? paper : DisplayBox.Empty;
        }

        /// <summary>The part of a space a plot takes, in drawing units, its corners in order.</summary>
        private static DisplayBox AreaOf(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display,
            DisplayBox printable,
            double sheetWidth,
            double sheetHeight,
            out bool isBlank
        )
        {
            isBlank = false;
            // With the objects of layers that are off, as AutoCAD's EXTMIN and EXTMAX hold them.
            // The list the extents are read from is most of the wait of a large drawing: a plot stopped is heard inside it.
            document.GetDisplayUnder(space, CadProgressMeter.Current);
            DisplayBox extents = CadZoom.ObjectsExtents(document, space);

            switch (settings.Area)
            {
                case CadPlotArea.Display:
                    // A view with a NaN corner is broken, not empty: it plots nothing rather than the extents.
                    if (
                        !display.IsEmpty
                        || double.IsNaN(display.MinX)
                        || double.IsNaN(display.MinY)
                        || double.IsNaN(display.MaxX)
                        || double.IsNaN(display.MaxY)
                    )
                    {
                        return display;
                    }

                    if (!extents.IsEmpty)
                    {
                        return extents;
                    }

                    isBlank = true;
                    return BlankAreaForSheet(document, space, printable, sheetWidth, sheetHeight);
                case CadPlotArea.Window:
                    return settings.HasValidWindow ? settings.Window : DisplayBox.Empty;
                case CadPlotArea.Layout:
                    if (!space.IsModel)
                    {
                        return space.PaperBounds;
                    }

                    if (!extents.IsEmpty)
                    {
                        return extents;
                    }

                    isBlank = true;
                    return BlankAreaForSheet(document, space, printable, sheetWidth, sheetHeight);
                case CadPlotArea.View:
                    return ViewWindow(document, space, settings.ViewName) ?? extents;
                case CadPlotArea.Limits:
                    return LimitsOf(document, space);
                default:
                    if (!extents.IsEmpty)
                    {
                        return extents;
                    }

                    isBlank = true;
                    return BlankAreaForSheet(document, space, printable, sheetWidth, sheetHeight);
            }
        }

        /// <summary>
        /// The window of the named view of a space's kind (model or paper), letters of either case alike: the rectangle of its
        /// width and height about its centre, a view 12 000 wide and 9 000 high about (18 450, 6 200) giving (12 450, 1 700)
        /// to (24 450, 10 700). A twist is not applied: the rectangle is the view's before it is turned. Null where the drawing
        /// has no such view.
        /// </summary>
        private static DisplayBox? ViewWindow(CadDocument document, CadSpace space, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (DxfViewTableRecord view in document.Database.ViewTable)
            {
                if (
                    view.IsPaperspaceView == !space.IsModel
                    && string.Equals(view.Name, name, StringComparison.OrdinalIgnoreCase)
                    && view.Width > 0.0
                    && view.Height > 0.0
                    && Guard.IsFinite(view.Width)
                    && Guard.IsFinite(view.Height)
                    && Guard.IsFinite(view.CenterPoint.X)
                    && Guard.IsFinite(view.CenterPoint.Y)
                )
                {
                    return new DisplayBox(
                        view.CenterPoint.X - view.Width / 2.0,
                        view.CenterPoint.Y - view.Height / 2.0,
                        view.CenterPoint.X + view.Width / 2.0,
                        view.CenterPoint.Y + view.Height / 2.0
                    );
                }
            }

            return null;
        }
    }

    /// <summary>
    /// The plot style tables the presenter makes in code, as AutoCAD's monochrome.ctb and grayscale.ctb colour a plot: no
    /// table file is read. White, AutoCAD's colour 7 on a dark screen, plots black on the white sheet with every table.
    /// </summary>
    public static class CadPlotStyles
    {
        /// <summary>
        /// Gets the colour an object of a colour plots in: black with <see cref="CadPlotStyleTable.Monochrome"/>; with
        /// <see cref="CadPlotStyleTable.Grayscale"/> the grey of its brightness, 0.299 red, 0.587 green and 0.114 blue,
        /// so pure red plots #4C4C4C, green #969696 and blue #1D1D1D; with <see cref="CadPlotStyleTable.None"/> its own.
        /// White, and colours within 2 per cent of it, plot black with each.
        /// </summary>
        /// <param name="table">The table.</param>
        /// <param name="rgb">The colour as 0xRRGGBB.</param>
        /// <returns>The colour plotted, as 0xRRGGBB.</returns>
        public static int Map(CadPlotStyleTable table, int rgb)
        {
            rgb &= 0xFFFFFF;
            return MapColor(table, rgb, IsNearWhite(rgb));
        }

        /// <summary>Maps an RGB colour under a built-in table with an explicit white-to-black inversion flag.</summary>
        internal static int MapColor(CadPlotStyleTable table, int rgb, bool invertWhite)
        {
            rgb &= 0xFFFFFF;

            if (table == CadPlotStyleTable.Monochrome || invertWhite)
            {
                return 0x000000;
            }

            if (table == CadPlotStyleTable.Grayscale)
            {
                return Gray(rgb);
            }

            return rgb;
        }

        /// <summary>Whether a colour is within 2 per cent of white by Rec.709 luminance (white plots black on white paper).</summary>
        internal static bool IsNearWhite(int rgb)
        {
            int r = (rgb >> 16) & 0xFF;
            int g = (rgb >> 8) & 0xFF;
            int b = rgb & 0xFF;
            return (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0 >= 0.98;
        }

        /// <summary>The grey of a colour's brightness by Rec.601 weights (0.299 R + 0.587 G + 0.114 B).</summary>
        internal static int Gray(int rgb)
        {
            int r = (rgb >> 16) & 0xFF;
            int g = (rgb >> 8) & 0xFF;
            int b = rgb & 0xFF;
            int grey = (int)Math.Round(0.299 * r + 0.587 * g + 0.114 * b, MidpointRounding.AwayFromZero);
            return (grey << 16) | (grey << 8) | grey;
        }

        /// <summary>The built-in colour mapping table implied by a plot style sheet name: Monochrome, Grayscale, or None.</summary>
        internal static CadPlotStyleTable LegacyTable(string styleSheet)
        {
            string name = styleSheet ?? string.Empty;
            return name.IndexOf("monochrome", StringComparison.OrdinalIgnoreCase) >= 0 ? CadPlotStyleTable.Monochrome
                : name.IndexOf("grayscale", StringComparison.OrdinalIgnoreCase) >= 0 ? CadPlotStyleTable.Grayscale
                : CadPlotStyleTable.None;
        }
    }
}
