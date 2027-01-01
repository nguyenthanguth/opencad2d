using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using OpenCAD2D.Wpf;

namespace OpenCAD2D
{
    /// <summary>
    /// The pictures, plots and publishes a program asks of a drawing, written once so that every way of asking draws the same
    /// pixels and lays the same page: the MCP server on a drawing file, and the app that answers a program attached to it. A job
    /// takes the words of a request (<c>white</c> or <c>dark</c>, <c>canvas</c>, <c>full</c> or a pixel height for small text, a layout's name, a scale as
    /// <c>1:50</c>) and turns them into what <see cref="CadRender"/> and <see cref="CadPlot"/> take, refusing a word they do not
    /// know in sentences that say what the words are.
    /// </summary>
    public static class CadOutputJobs
    {
        /// <summary>The pixels along the width of a picture where the request gives no size: a size a model reads well.</summary>
        public const int DefaultWidth = 1024;

        /// <summary>The colour of a white ground, as 0xRRGGBB.</summary>
        private const int White = 0xFFFFFF;

        /// <summary>
        /// The ground a request's <c>background</c> asks for, as 0xRRGGBB: <c>white</c> (or none given) is white, on which the
        /// renderer draws colour 7 black, as on paper; <c>dark</c> is the ground of the app's own canvas, on which it draws colour 7
        /// white, as the canvas shows it. Letters of either case count the same.
        /// </summary>
        /// <param name="background">The word, or null.</param>
        /// <returns>The colour.</returns>
        /// <exception cref="ArgumentException">Thrown for any other word.</exception>
        public static int Ground(string background)
        {
            if (
                string.IsNullOrEmpty(background)
                || string.Equals(background, "white", StringComparison.OrdinalIgnoreCase)
            )
            {
                return White;
            }

            if (string.Equals(background, "dark", StringComparison.OrdinalIgnoreCase))
            {
                return new GlobalSettings().CanvasBackground;
            }

            throw new ArgumentException(
                "The background is white or dark, not "
                    + background
                    + ": white draws as on paper, dark as the app's canvas does."
            );
        }

        /// <summary>
        /// The pixel height below which a request's <c>text</c> draws small text as the canvas draws it: <c>canvas</c> (or none
        /// given) returns null (the canvas's own 5-pixel bar threshold); <c>full</c> or <c>0</c> returns 0 (every text in its
        /// letters); any other non-negative finite number returns that threshold in pixels. Letters of either case count the same.
        /// </summary>
        /// <param name="text">The word or pixel-height number, or null.</param>
        /// <returns>The threshold in pixels, or null for the canvas default.</returns>
        /// <exception cref="ArgumentException">Thrown for a negative, NaN, infinite or unrecognised value.</exception>
        public static double? SmallTextPixels(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            string trimmed = text.Trim();

            if (string.Equals(trimmed, "canvas", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(trimmed, "full", StringComparison.OrdinalIgnoreCase))
            {
                return 0.0;
            }

            if (
                double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double pixels)
                && !double.IsNaN(pixels)
                && !double.IsInfinity(pixels)
                && pixels >= 0.0
            )
            {
                return pixels == 0.0 ? 0.0 : pixels;
            }

            throw new ArgumentException(
                "The text is canvas, full, or a non-negative finite number of pixels, not "
                    + text
                    + ": canvas keeps the canvas's 5-pixel bar threshold, full (or 0) draws every text in its letters, and a number draws text below that many pixels as small text."
            );
        }

        /// <summary>
        /// Whether a request's <c>text</c> asks for every text in its letters: <c>full</c> (or <c>0</c>) returns true;
        /// <c>canvas</c> (or none given) or a positive pixel-height threshold returns false. Letters of either case count the same.
        /// </summary>
        /// <param name="text">The word or pixel-height number, or null.</param>
        /// <returns>True for <c>full</c> or <c>0</c>.</returns>
        /// <exception cref="ArgumentException">Thrown for any negative, NaN, infinite or unrecognised value.</exception>
        public static bool EveryText(string text) => SmallTextPixels(text) == 0.0;

        /// <summary>
        /// Makes the options of the renderer: the ground asked for (white by default, so that colour 7 is drawn black, as on paper),
        /// the layout (model space by default) and the part asked for, and the size, 1 024 pixels wide where the request gives none.
        /// </summary>
        /// <param name="request">What is asked for.</param>
        /// <returns>The options.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown for a ground or a text that is not one of the words, or a box that is not four numbers.</exception>
        public static CadRenderOptions OptionsOf(CadRemoteRenderRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (double.IsNaN(request.Dpi) || double.IsInfinity(request.Dpi) || request.Dpi < 0.0)
            {
                throw new ArgumentException(
                    "The pixels to the inch must be above nought: "
                        + request.Dpi.ToString(CultureInfo.InvariantCulture)
                        + ".",
                    nameof(request)
                );
            }

            double? smallText = SmallTextPixels(request.Text);
            DisplayBox? box = WindowOf(request.Box);
            var options = new CadRenderOptions
            {
                Layout = string.IsNullOrEmpty(request.Layout) ? "Model" : request.Layout,
                Width = request.Width,
                Height = request.Height,
                Dpi = request.Dpi > 0.0 ? request.Dpi : 96.0,
                Background = Ground(request.Background),
                EveryTextInLetters = smallText == 0.0,
                SmallTextPixels = smallText,
                PlotPreview = request.PlotPreview,
                PlotStyle = request.PlotStyle,
            };

            if (request.Width == 0 && request.Height == 0 && request.Dpi == 0.0)
            {
                options.Width = DefaultWidth;
            }

            if (box.HasValue)
            {
                options.Box = box.Value;
            }

            return options;
        }

        /// <summary>Draws a layout of a drawing to a PNG, the bytes of the file <see cref="CadRender.WritePng"/> would write.</summary>
        /// <param name="document">The drawing.</param>
        /// <param name="request">The layout, the part, the size and the ground.</param>
        /// <returns>The PNG file's bytes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown for what <see cref="OptionsOf"/> and <see cref="CadRender.Draw"/> refuse.</exception>
        public static byte[] RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
            CadRender.PngBytes(document, OptionsOf(request));

        /// <summary>Draws a layout of a drawing to an SVG file, replacing a file of the name.</summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="request">The layout, the part, the size and the ground.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path, the document or the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown for what <see cref="OptionsOf"/> and <see cref="CadRender.Draw"/> refuse.</exception>
        public static void WriteSvg(string path, CadDocument document, CadRemoteRenderRequest request) =>
            CadRender.WriteSvg(path, document, OptionsOf(request));

        /// <summary>
        /// Plots a layout of a drawing to a PDF file of one page, replacing a file of the name, as <see cref="CadPlot.WritePdf(string, CadDocument, string, string, string, bool, DisplayBox?)"/> does,
        /// the text of an SHX font also written as text no eye can see.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="request">The layout, the window, the sheet, the scale and the fit.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path, the document or the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, the sheet or the scale is not one the plotter knows, or a scale and fit are both given.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the plot area is empty: there is nothing to plot.</exception>
        public static CadPlotPage PlotPdf(string path, CadDocument document, CadRemotePlotRequest request) =>
            PlotPdf(path, document, request, null);

        internal static CadPlotPage PlotPdf(
            string path,
            CadDocument document,
            CadRemotePlotRequest request,
            CadCommandSession session
        )
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            return CadPlot.WritePdf(
                path,
                document,
                string.IsNullOrEmpty(request.Layout) ? "Model" : request.Layout,
                request.Paper,
                request.Scale,
                request.Fit,
                WindowOf(request.Box),
                request.PlotStyle,
                session
            );
        }

        /// <summary>
        /// Plots several sheets of a drawing to one PDF file, a page each, replacing a file of the name, as PUBLISH to a multi-sheet
        /// PDF does: each sheet a space of the drawing with the window, sheet and scale of its own, planned by the sheet list and
        /// written by the writer PUBLISH writes a multi-sheet PDF with, and every sheet checked before any file is written.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The drawing.</param>
        /// <param name="sheets">The sheets, in order.</param>
        /// <returns>Each page as it was laid on its sheet, in the order of the sheets.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path, the document or the sheets are null.</exception>
        /// <exception cref="ArgumentException">Thrown when a sheet names a layout the drawing has not or has nothing to plot (and no window), in words that name the sheet by its place.</exception>
        public static IReadOnlyList<CadPlotPage> PublishPdf(
            string path,
            CadDocument document,
            IReadOnlyList<CadRemotePlotRequest> sheets
        ) => PublishPdf(path, document, sheets, null);

        internal static IReadOnlyList<CadPlotPage> PublishPdf(
            string path,
            CadDocument document,
            IReadOnlyList<CadRemotePlotRequest> sheets,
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

            if (sheets == null)
            {
                throw new ArgumentNullException(nameof(sheets));
            }

            if (sheets.Count == 0)
            {
                throw new ArgumentException("A PDF has a page at least.", nameof(sheets));
            }

            CadRender.Prepare(document);

            // The sheet list is PUBLISH's: each sheet a space of the drawing with the window, sheet and scale of its own, planned
            // by the list and written by the writer PUBLISH writes a multi-sheet PDF with.
            var list = new CadPublishList(document) { PdfShx = true, Session = session };

            for (int i = 0; i < sheets.Count; i++)
            {
                CadRemotePlotRequest sheet = sheets[i];
                string prefix = "Sheet " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": "; // not translated: the PDF's own syntax or names, a fault of the writer, or what Remote reads

                if (sheet == null)
                {
                    throw new ArgumentException(prefix + "the sheet is null.", nameof(sheets));
                }

                string layout = string.IsNullOrEmpty(sheet.Layout) ? "Model" : sheet.Layout;

                // A layout the app deleted since the sheet was checked is refused as the check refuses it.
                CadSpace space = CadRender.FindOrNull(document, layout)
                    ?? throw new ArgumentException(prefix + "the drawing has no layout named " + layout + ".");
                DisplayBox? window;

                try
                {
                    window = WindowOf(sheet.Box);
                }
                catch (ArgumentException exception)
                {
                    throw new ArgumentException(prefix + exception.Message, exception);
                }

                list.AddSheet(document, space, "Sheet " + (i + 1).ToString(CultureInfo.InvariantCulture), settings => // not translated: the PDF's own syntax or names, a fault of the writer, or what Remote reads
                {
                    // The plotter first, as plot_pdf sets it: a page setup that names a raster device is put back on the PDF one before the sheet and scale are applied.
                    settings.UseDevice(CadPlotSettings.PdfDevice);

                    try
                    {
                        CadPlot.Adjust(
                            document,
                            space,
                            settings,
                            sheet.Paper,
                            sheet.Scale,
                            sheet.Fit,
                            window,
                            sheet.PlotStyle
                        );
                    }
                    catch (ArgumentException exception)
                    {
                        throw new ArgumentException(prefix + exception.Message, exception);
                    }
                });
            }

            IReadOnlyList<CadPublishStep> steps = list.Plan(null);

            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].Skipped != null)
                {
                    // Refused before the file's folder is made: a space with nothing to plot (and no box) plots nothing.
                    throw new ArgumentException(
                        "Sheet " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + steps[i].Skipped
                    );
                }
            }

            // Every sheet is planned before the file's folder is made: a publish that is refused leaves no folder.
            string folder = Path.GetDirectoryName(path);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(CadSettingsFile.LongIfNeeded(Path.GetFullPath(folder)));
            }

            return CadPdfWriter.WritePages(
                path,
                steps.Select(s => s.Sheet.Document).ToList(),
                steps.Select(s => new CadPlotJob(s.Sheet.Space, s.Settings, s.Display, path)).ToList()
            );
        }

        /// <summary>The window of a box given as <c>[minX, minY, maxX, maxY]</c>; null for none.</summary>
        private static DisplayBox? WindowOf(double[] box)
        {
            if (box == null)
            {
                return null;
            }

            if (box.Length != 4)
            {
                throw new ArgumentException("A box is four numbers: [minX, minY, maxX, maxY].", nameof(box));
            }

            for (int i = 0; i < 4; i++)
            {
                if (!CadRender.IsFinite(box[i]))
                {
                    throw new ArgumentException("A box must have finite coordinates.", nameof(box));
                }
            }

            var result = new DisplayBox(box[0], box[1], box[2], box[3]);

            if (!result.IsEmpty && (!CadRender.IsFinite(result.Width) || !CadRender.IsFinite(result.Height)))
            {
                throw new ArgumentException("A box must have finite width and height.", nameof(box));
            }

            return result;
        }
    }
}
