using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Draws a plot for a printer of Windows: the page the PDF writer writes and the preview shows, drawn by
    /// <see cref="SkiaCanvasRenderer"/> as a plotter draws it (every item, colours through the plot style table, each line at its
    /// lineweight on the sheet), at up to 300 dots to the inch, in bands, and set into a WPF visual that WPF prints. The
    /// printer gets pixels, not vectors: SkiaSharp's XPS writer stops the process with "Must set a PNG encoder" and so is not
    /// used, and WPF takes no Skia canvas.
    /// </summary>
    /// <remarks>
    /// A sheet of A3 (420 by 297) is 4 961 by 3 508 pixels at 300 dots to the inch, 17.4 million; a sheet of A0 (1 189 by 841)
    /// would be 139 million, so a page is drawn at the resolution that keeps it under <see cref="MaxPixels"/>, 40 million:
    /// 160 dots to the inch for A0. Each band is at most 4 million pixels.
    /// </remarks>
    public static class CadPrintWriter
    {
        /// <summary>The dots to the inch a page is drawn at where it fits the budget: 300.</summary>
        public const double MaxDotsPerInch = 300.0;

        /// <summary>The most pixels a page is drawn with, 40 million: a larger sheet is drawn at a lower resolution.</summary>
        public const double MaxPixels = 40000000.0;

        private const double BandPixels = 4000000.0;

        /// <summary>
        /// Gets the dots to the inch a sheet is drawn at: 300, or fewer, whole where at least 1, or a positive fraction where a
        /// sheet's area exceeds <see cref="MaxPixels"/> square inches. The turn of the sheet changes nothing.
        /// </summary>
        /// <param name="widthMm">The width of the sheet in millimetres.</param>
        /// <param name="heightMm">The height of the sheet in millimetres.</param>
        /// <returns>The dots to the inch.</returns>
        public static double DotsPerInch(double widthMm, double heightMm)
        {
            double squareInches = widthMm / 25.4 * (heightMm / 25.4);

            if (!(squareInches > 0.0))
            {
                return MaxDotsPerInch;
            }

            double limit = Math.Sqrt(MaxPixels / squareInches);

            if (limit >= 1.0)
            {
                return Math.Min(MaxDotsPerInch, Math.Floor(limit));
            }

            return limit;
        }

        /// <summary>
        /// Draws a plot of a space on its sheet as a visual to print: units of 1/96 inch, the origin the sheet's upper left
        /// corner, white paper, the plot laid as <see cref="CadPlotPage.Compute"/> lays it. The visual is owned by the calling
        /// thread, the one that prints it.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <param name="settings">How it is plotted.</param>
        /// <param name="display">What the view shows, in drawing units, for a plot of the display; empty for the extents.</param>
        /// <param name="page">The plot as it was laid on its sheet.</param>
        /// <returns>The page.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the space or the settings are null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when there is nothing to plot.</exception>
        public static DrawingVisual CreatePage(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display,
            out CadPlotPage page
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

            // A viewport VPMAX has maximized is printed as the layout was before it: the maximizing is a view.
            using (document.MinimizedForOutput())
            {
                return CreatePageHeld(document, space, settings, display, out page);
            }
        }

        private static DrawingVisual CreatePageHeld(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display,
            out CadPlotPage page
        )
        {
            page = CadPlotPage.Compute(document, space, settings, display);

            if (page.IsEmpty)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("ui.print-writer.nothing-to-plot-the-plot-area", space.Name)
                );
            }

            double dpi = DotsPerInch(page.SheetWidth, page.SheetHeight);

            if (!(dpi > 0.0) || double.IsInfinity(dpi))
            {
                throw new InvalidOperationException(CadTexts.Get("ui.print-writer.the-sheet-is-too-large-to"));
            }

            double perMillimetre = dpi / 25.4;
            int width = Math.Max(1, (int)Math.Min(MaxPixels, Math.Ceiling(page.SheetWidth * perMillimetre)));
            int height = Math.Max(1, (int)Math.Min(MaxPixels, Math.Ceiling(page.SheetHeight * perMillimetre)));
            int bandRows = Math.Max(64, (int)(BandPixels / width));
            double unit = 96.0 / dpi;
            var visual = new DrawingVisual();

            using (SKPicture sheet = Record(document, space, page, settings, width, height, perMillimetre))
            using (DrawingContext context = visual.RenderOpen())
            {
                for (int top = 0; top < height; top += bandRows)
                {
                    int rows = Math.Min(bandRows, height - top);
                    BitmapSource band = Draw(sheet, width, rows, top);
                    context.DrawImage(band, new Rect(0.0, top * unit, width * unit, rows * unit));
                }
            }

            GeometryHelperLog.Info(
                "CadPrintWriter: "
                    + space.Name
                    + " drawn for a printer, "
                    + width.ToString(CultureInfo.InvariantCulture)
                    + " by "
                    + height.ToString(CultureInfo.InvariantCulture)
                    + " pixels at "
                    + dpi.ToString("0.###", CultureInfo.InvariantCulture)
                    + " dots to the inch."
            );
            return visual;
        }

        /// <summary>
        /// The whole sheet drawn once, as a picture to play into each band: laying the drawing out is the cost of a plot, and a band
        /// that drew it again would pay it again for every band, five for an A3 at 300 dots to the inch.
        /// </summary>
        private static SKPicture Record(
            CadDocument document,
            CadSpace space,
            CadPlotPage page,
            CadPlotSettings settings,
            int width,
            int height,
            double perMillimetre
        )
        {
            using (var recorder = new SKPictureRecorder())
            {
                SKCanvas canvas = recorder.BeginRecording(new SKRect(0.0f, 0.0f, width, height));

                using (var renderer = new SkiaCanvasRenderer())
                {
                    // The sheet's millimetres, Y upward from its lower left corner, to the sheet's pixels from its top.
                    renderer.RenderPlot(
                        canvas,
                        document,
                        space,
                        page,
                        settings,
                        new Affine2(perMillimetre, 0.0, 0.0, -perMillimetre, 0.0, page.SheetHeight * perMillimetre)
                    );
                }

                return recorder.EndRecording();
            }
        }

        /// <summary>One band of the page, its rows from <paramref name="top"/>, played from the picture and handed to WPF as its pixels.</summary>
        private static BitmapSource Draw(SKPicture sheet, int width, int rows, int top)
        {
            using (var picture = new SKBitmap(new SKImageInfo(width, rows, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (SKSurface surface = SKSurface.Create(picture.Info, picture.GetPixels(), picture.RowBytes))
                {
                    surface.Canvas.Clear(SKColors.White);
                    surface.Canvas.Translate(0.0f, -top);
                    surface.Canvas.DrawPicture(sheet);
                    surface.Canvas.Flush();
                }

                // WPF copies the pixels, so the bitmap here can go as soon as this returns.
                BitmapSource band = BitmapSource.Create(
                    width,
                    rows,
                    96.0,
                    96.0,
                    PixelFormats.Pbgra32,
                    null,
                    picture.GetPixels(),
                    picture.RowBytes * rows,
                    picture.RowBytes
                );
                band.Freeze();
                return band;
            }
        }
    }
}
