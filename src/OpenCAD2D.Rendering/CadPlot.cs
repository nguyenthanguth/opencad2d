using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Wpf;

namespace OpenCAD2D
{
    /// <summary>
    /// Plots a layout to a PDF as a script wants it: the layout's own page setup, or the sheet and scale given for this plot
    /// alone, with the text of an SHX font also written as invisible text so that a PDF reader's search, and a program that
    /// reads the plot back, find the words. <see cref="CadRender.WritePdf"/> plots as the page setup says and no more; this
    /// takes the changes a call may ask for.
    /// </summary>
    public static class CadPlot
    {
        /// <summary>
        /// Plots a space to a PDF file of one page, replacing a file of the name, with the page setup of the layout as it is, or
        /// with the changes asked for, none of which is written into the drawing. A layout plotted at 1:50 on A3 with nothing
        /// asked for is written at 1:50 on A3; a space never set up (no sheet in its plot settings) is fitted to ISO A3; a sheet
        /// given with no scale is fitted to it. A sheet or a fit asked for here takes a layout's whole paper into the printable
        /// area (an A3 layout asked onto A4 is scaled down), while a page setup's own Fit to paper of the Layout area plots at
        /// 1:1, as in AutoCAD 2021.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout, or <c>Model</c>; the space the drawing was left in where null.</param>
        /// <param name="paper">A sheet of the plotter's list (<see cref="CadLayouts.Paper"/>) for this plot; null for the layout's own.</param>
        /// <param name="scale">A scale for this plot, <c>1:10</c>, <c>2:1</c> or paper millimetres to the unit as <c>0.1</c>; null for the layout's own.</param>
        /// <param name="fit">True to fit the plot to the sheet; not with a scale.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path or the document is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, the sheet is not one the plotter lists, the scale is not above nought, or a scale and fit are both given.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the plot area is empty: there is nothing to plot.</exception>
        public static CadPlotPage WritePdf(
            string path,
            CadDocument document,
            string layout,
            string paper,
            string scale,
            bool fit
        ) => WritePdf(path, document, layout, paper, scale, fit, null);

        /// <summary>
        /// Plots a space to a PDF file as <see cref="WritePdf(string, CadDocument, string, string, string, bool)"/> does, and,
        /// with a window, only that window of the space, as PLOT's Window plot area is: at the scale, or fitted to the sheet, or
        /// placed on the sheet as the layout's setup says (centred where it centres the plot). A window 31 000 by 16 000 at 1:100
        /// on ISO A3 is a plot 310 by 160 mm.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout, or <c>Model</c>; the space the drawing was left in where null.</param>
        /// <param name="paper">A sheet of the plotter's list (<see cref="CadLayouts.Paper"/>) for this plot; null for the layout's own.</param>
        /// <param name="scale">A scale for this plot, <c>1:10</c>, <c>2:1</c> or paper millimetres to the unit as <c>0.1</c>; null for the layout's own.</param>
        /// <param name="fit">True to fit the plot to the sheet; not with a scale.</param>
        /// <param name="window">The part of the space to plot, in the units of the space (millimetres of the sheet for a layout); null for the plot area the layout's setup has.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path or the document is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, the sheet is not one the plotter lists, the scale is not above nought, or a scale and fit are both given.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the plot area is empty: there is nothing to plot.</exception>
        public static CadPlotPage WritePdf(
            string path,
            CadDocument document,
            string layout,
            string paper,
            string scale,
            bool fit,
            DisplayBox? window
        ) => WritePdf(path, document, layout, paper, scale, fit, window, null);

        /// <summary>
        /// Plots a space to a PDF file as <see cref="WritePdf(string, CadDocument, string, string, string, bool, DisplayBox?)"/>
        /// does, with a plot style table for this plot alone: the page setup is not changed and nothing is written into the
        /// drawing. A drawing with a red layer and an object of a direct colour plotted with <c>monochrome.ctb</c> has every
        /// stroke black, with <c>grayscale.ctb</c> every stroke the grey of its brightness (pure red #4C4C4C), the lineweights
        /// kept either way.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout, or <c>Model</c>; the space the drawing was left in where null.</param>
        /// <param name="paper">A sheet of the plotter's list (<see cref="CadLayouts.Paper"/>) for this plot; null for the layout's own.</param>
        /// <param name="scale">A scale for this plot, <c>1:10</c>, <c>2:1</c> or paper millimetres to the unit as <c>0.1</c>; null for the layout's own.</param>
        /// <param name="fit">True to fit the plot to the sheet; not with a scale.</param>
        /// <param name="window">The part of the space to plot, in the units of the space (millimetres of the sheet for a layout); null for the plot area the layout's setup has.</param>
        /// <param name="plotStyle">The file name of the plot style table (<c>monochrome.ctb</c>, read from the document's <see cref="CadDocument.PlotStyleFolder"/>); empty to plot with no table, in the colours of the objects; null for the table the layout's page setup has. A name that is none of the folder's tables nor one the presenter makes is not refused: it plots as a page setup naming a missing table does, a name with <c>monochrome</c> or <c>grayscale</c> in it as those tables and any other in the colours of the objects.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path or the document is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, the sheet is not one the plotter lists, the scale is not above nought, or a scale and fit are both given.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the plot area is empty: there is nothing to plot.</exception>
        public static CadPlotPage WritePdf(
            string path,
            CadDocument document,
            string layout,
            string paper,
            string scale,
            bool fit,
            DisplayBox? window,
            string plotStyle
        ) => WritePdf(path, document, layout, paper, scale, fit, window, plotStyle, null);

        internal static CadPlotPage WritePdf(
            string path,
            CadDocument document,
            string layout,
            string paper,
            string scale,
            bool fit,
            DisplayBox? window,
            string plotStyle,
            CadCommandSession session
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            document.ThrowIfDryRun();

            if (scale != null && fit)
            {
                throw new ArgumentException(
                    "Give a scale or fit, not both: a scale is how big the drawing is plotted."
                );
            }

            CadSpace space = CadRender.Find(document, layout);

            CadRender.Prepare(document);
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.UseDevice(CadPlotSettings.PdfDevice);

            // The text of an SHX font is written as text no eye can see over its strokes, so that a reader's search (and a program
            // that reads the plot back) finds the words: PDFSHX. The picture is the same.
            settings.PdfShx = true;
            Adjust(document, space, settings, paper, scale, fit, window, plotStyle);
            return CadPdfWriter.Write(path, document, space, settings, CadCommands.DisplayOf(session, document, space));
        }

        /// <summary>
        /// Changes the settings of a plot as <see cref="WritePdf(string, CadDocument, string, string, string, bool, DisplayBox?)"/> is
        /// asked to: the window, the sheet, the scale, the fit or the plot style table, for this plot alone. A multi-sheet PDF (the MCP tool
        /// <c>publish_pdf</c>) changes the settings of each of its sheets with it, so that a sheet plots as a single plot does.
        /// </summary>
        internal static void Adjust(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            string paper,
            string scale,
            bool fit,
            DisplayBox? window,
            string plotStyle
        )
        {
            if (scale != null && fit)
            {
                throw new ArgumentException(
                    "Give a scale or fit, not both: a scale is how big the drawing is plotted."
                );
            }

            if (plotStyle != null)
            {
                // The table of this plot: none where empty, else the named one; the layout's setup keeps its own.
                settings.PlotWithPlotStyles = plotStyle.Length > 0;

                if (plotStyle.Length > 0)
                {
                    settings.StyleSheet = plotStyle;
                }
            }

            if (window.HasValue)
            {
                settings.Area = CadPlotArea.Window;
                settings.Window = window.Value;
            }

            if (paper != null)
            {
                settings.Paper = CadLayouts.Paper(paper);
            }

            if (scale != null)
            {
                CadLayouts.ParseScale(scale, out double sheet, out double units);
                settings.FitToPaper = false;
                settings.PaperUnits = sheet;
                settings.DrawingUnits = units;
            }
            else if (paper != null || fit || !CadRender.HasSheet(document, space))
            {
                // A sheet changed has no scale that suits it, and a space never set up has no sheet at all: both are fitted, as AutoCAD's page setup starts out.
                settings.FitToPaper = true;
                settings.FitsLayoutPaper = true;
            }
        }
    }
}
