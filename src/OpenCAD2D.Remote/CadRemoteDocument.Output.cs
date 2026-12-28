using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// Pictures, plots and copies the app makes of the drawing as it stands and writes to a file or sends back as a picture, so that
    /// the drawing itself never crosses the pipe. Each needs the feature of its name in <see cref="CadApplication.Features"/>
    /// (<c>renderPng</c>, <c>plotPdf</c>, <c>publishPdf</c>, <c>exportSvg</c>, <c>saveCopy</c>, <c>audit</c>, <c>timings</c>, and <c>exportPath</c> for <see cref="ExportToFile(string, string, double, string, bool)"/>); an
    /// older app refuses the request, and so does a host that has no drawing of its own.
    /// </summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>
        /// Draws a layout of the drawing as the app has it now (the changes not saved included) to a PNG, in the app, from the display
        /// the app keeps: 8-bit red, green and blue, as PNGOUT writes it. Nothing in the drawing changes and nothing is added to its
        /// undo steps. The app does the drawing on its window's thread, so the window does not answer for as long as it takes.
        /// </summary>
        /// <param name="request">The layout, the part, the size and the ground; null for model space at 1 024 pixels wide on white.</param>
        /// <returns>The PNG file's bytes.</returns>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, the layout is not in it, a size is over 16 384 pixels a side or 100 000 000 pixels in all, the app is of a version that does not draw from outside, or its host has no drawing of its own.</exception>
        public byte[] RenderPng(CadRemoteRenderRequest request) =>
            CadApplication.DecodeBase64(
                Ask(RemoteOps.RenderPng, r => SetRender(r, request ?? new CadRemoteRenderRequest())),
                "png"
            );

        /// <summary>
        /// Draws a layout of the drawing as the app has it now to an SVG file the app writes: the picture of <see cref="RenderPng"/> in
        /// vectors, at the level of detail of the canvas.
        /// </summary>
        /// <param name="path">The full path of the file, with the extension <c>.svg</c>.</param>
        /// <param name="overwrite">Whether a file that is there may be replaced.</param>
        /// <param name="request">The layout, the part, the size and the ground; null for model space.</param>
        /// <returns>The file written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="CadRemoteException">Thrown as <see cref="RenderPng"/> is, and when the file is there and not to be replaced, is the drawing's own file, or cannot be written.</exception>
        public CadRemoteFileResult ExportSvg(string path, bool overwrite, CadRemoteRenderRequest request)
        {
            JsonObject answer = Ask(RemoteOps.ExportSvg, r =>
                SetRender(r, request ?? new CadRemoteRenderRequest())
                    .Set("path", path ?? throw new ArgumentNullException(nameof(path)))
                    .Set("overwrite", overwrite)
            );
            return new CadRemoteFileResult(answer.GetString("path"), answer.GetLong("bytes"));
        }

        /// <summary>
        /// Plots a layout of the drawing as the app has it now to a PDF file of one page the app writes, as PLOT to the PDF plotter does:
        /// the layout's page setup, or the sheet, scale or fit given for this plot only, none written into the drawing.
        /// </summary>
        /// <param name="path">The full path of the file, with the extension <c>.pdf</c>.</param>
        /// <param name="overwrite">Whether a file that is there may be replaced.</param>
        /// <param name="request">What to plot; null for model space as its setup has it.</param>
        /// <returns>The file written and the page.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, the layout is not in it, the sheet or the scale is not one the plotter knows, a scale and fit are both given, there is nothing to plot, the file is there and not to be replaced, or the app does not do the request.</exception>
        public CadRemotePlotResult PlotPdf(string path, bool overwrite, CadRemotePlotRequest request)
        {
            JsonObject answer = Ask(RemoteOps.PlotPdf, r =>
                SetPlot(
                    r.Set("path", path ?? throw new ArgumentNullException(nameof(path))).Set("overwrite", overwrite),
                    request ?? new CadRemotePlotRequest()
                )
            );
            return PlotResultOf(answer);
        }

        /// <summary>
        /// Plots several sheets of the drawing as the app has it now to one PDF file the app writes, a page for each, in the order
        /// given, as PUBLISH to a multi-sheet PDF does.
        /// </summary>
        /// <param name="path">The full path of the file, with the extension <c>.pdf</c>.</param>
        /// <param name="overwrite">Whether a file that is there may be replaced.</param>
        /// <param name="sheets">The sheets, 1 to 100.</param>
        /// <returns>The file written and its pages.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path or the sheets are null.</exception>
        /// <exception cref="CadRemoteException">Thrown as <see cref="PlotPdf"/> is, and when no sheet is given or more than 100.</exception>
        public CadRemotePlotResult PublishPdf(string path, bool overwrite, IEnumerable<CadRemotePlotRequest> sheets) =>
            PublishPdfWithDefaultStyle(path, overwrite, sheets, null);

        internal CadRemotePlotResult PublishPdfWithDefaultStyle(
            string path,
            bool overwrite,
            IEnumerable<CadRemotePlotRequest> sheets,
            string defaultPlotStyle
        )
        {
            if (sheets == null)
            {
                throw new ArgumentNullException(nameof(sheets));
            }

            var list = new JsonArray();

            foreach (CadRemotePlotRequest sheet in sheets)
            {
                list.Add(SetPlot(new JsonObject(), sheet ?? new CadRemotePlotRequest()));
            }

            JsonObject answer = Ask(RemoteOps.PublishPdf, r =>
            {
                r.Set("path", path ?? throw new ArgumentNullException(nameof(path)))
                    .Set("overwrite", overwrite)
                    .Set("sheets", list);

                if (defaultPlotStyle != null)
                {
                    r.Set("plotStyle", defaultPlotStyle);
                }
            });
            return PlotResultOf(answer);
        }

        /// <summary>
        /// Writes a copy of the drawing as the app has it now (the changes not saved included) as a DXF or a DWG file the app writes,
        /// and leaves the open drawing as it is: its own file, its name and its changes not saved.
        /// </summary>
        /// <param name="path">The full path of the file.</param>
        /// <param name="format"><c>dxf</c> or <c>dwg</c>.</param>
        /// <param name="version">The version as <c>AC1027</c>; null for the drawing's own for a DXF and AC1032 (2018) for a DWG.</param>
        /// <param name="overwrite">Whether a file that is there may be replaced.</param>
        /// <returns>The file written and what it could not hold.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path or the format is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, the format or version is not known, the file is there and not to be replaced, or is the drawing's own file, or the app does not do the request.</exception>
        public CadRemoteSavedCopy SaveCopy(string path, string format, string version, bool overwrite) =>
            SaveCopy(path, format, version, overwrite, quiet: false);

        /// <summary><see cref="SaveCopy(string, string, string, bool)"/>; <paramref name="quiet"/> for a file a tool writes for
        /// its own reading, of which the app's save events are not told.</summary>
        internal CadRemoteSavedCopy SaveCopy(string path, string format, string version, bool overwrite, bool quiet)
        {
            JsonObject answer = Ask(RemoteOps.SaveCopy, r =>
                r.Set("path", path ?? throw new ArgumentNullException(nameof(path)))
                    .Set("format", format ?? throw new ArgumentNullException(nameof(format)))
                    .Set("version", version)
                    .Set("overwrite", overwrite)
                    .Set("quiet", quiet)
            );
            return new CadRemoteSavedCopy(
                answer.GetString("path"),
                answer.GetLong("bytes"),
                StringsOf(answer.GetArray("leftOut"))
            );
        }

        /// <summary>
        /// Checks the drawing as the app has it now, as AUDIT does, in the app. Nothing is fixed, changed or written.
        /// </summary>
        /// <returns>How many errors there are, of what kinds, and the sentences of the first 20.</returns>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed or the app does not do the request.</exception>
        public CadRemoteAuditReport Audit()
        {
            JsonObject answer = Ask(RemoteOps.Audit);
            var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
            object rawKinds = answer.Get("kinds");

            if (rawKinds != null && !(rawKinds is JsonObject))
            {
                throw new CadRemoteException("The app sent a malformed audit kinds answer.");
            }

            foreach (KeyValuePair<string, object> member in ((JsonObject)rawKinds ?? new JsonObject()).Members)
            {
                kinds[member.Key] = JsonObject.ClampInt(JsonObject.ToLong(member.Value));
            }

            return new CadRemoteAuditReport(answer.GetInt("found"), kinds, StringsOf(answer.GetArray("messages")));
        }

        /// <summary>
        /// Times a thing in the app, in milliseconds a run, as the app does it on its window's thread: <c>regen</c> (REGEN of the
        /// layout) or <c>render</c> (a picture of the layout at 1 024 pixels wide, made and thrown away). The request and the
        /// pipe are not in the times.
        /// </summary>
        /// <param name="what"><c>regen</c> or <c>render</c>.</param>
        /// <param name="layout">The layout, or <c>Model</c>; null for model space.</param>
        /// <param name="runs">How many times, from 1 to 20.</param>
        /// <returns>The time of each run.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="what"/> is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, <paramref name="what"/> is neither, the runs are not from 1 to 20, or the app does not do the request.</exception>
        public double[] Timings(string what, string layout, int runs) =>
            NumbersOf(
                Ask(RemoteOps.Timings, r =>
                        r.Set("what", what ?? throw new ArgumentNullException(nameof(what)))
                            .Set("layout", layout)
                            .Set("runs", (long)runs)
                    )
                    .GetArray("ms")
            );

        /// <summary>
        /// Writes the drawing as JSON (<see cref="ExportJson"/>) or as a graph (<see cref="ExportGraph(string, double)"/>) to a .json file
        /// the app writes, as UTF-8 with no byte order mark, so that the text of any size never crosses the pipe. Needs the feature
        /// <c>exportPath</c>.
        /// </summary>
        /// <param name="what"><c>json</c> or <c>graph</c>.</param>
        /// <param name="layout">The layout to take (<c>Model</c> for model space), or null for model space and every layout.</param>
        /// <param name="tolerance">For a graph, how near two ends must be to touch, in millimetres; above nought.</param>
        /// <param name="path">The full path of the file, with the extension <c>.json</c>.</param>
        /// <param name="overwrite">Whether a file that is there may be replaced.</param>
        /// <returns>The file written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when what or the path is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, has no layout of that name, the tolerance is not above nought, the file is there and not to be replaced, or is the drawing's own file, or the app is of a version that does not write the file.</exception>
        public CadRemoteFileResult ExportToFile(
            string what,
            string layout,
            double tolerance,
            string path,
            bool overwrite
        ) => ExportToFile(what, layout, tolerance, null, path, overwrite);

        /// <summary>
        /// Writes the drawing as JSON or as a graph (cut at <paramref name="maxEdges"/> edges) to a .json file the app writes,
        /// as UTF-8 with no byte order mark, so that the text of any size never crosses the pipe. Needs the feature <c>exportPath</c>.
        /// </summary>
        /// <param name="what"><c>json</c> or <c>graph</c>.</param>
        /// <param name="layout">The layout to take (<c>Model</c> for model space), or null for model space and every layout.</param>
        /// <param name="tolerance">For a graph, how near two ends must be to touch, in millimetres; above nought.</param>
        /// <param name="maxEdges">For a graph, the most edges to write; null for no cap.</param>
        /// <param name="path">The full path of the file, with the extension <c>.json</c>.</param>
        /// <param name="overwrite">Whether a file that is there may be replaced.</param>
        /// <returns>The file written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when what or the path is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, has no layout of that name, the tolerance is not above nought, the file is there and not to be replaced, or is the drawing's own file, or the app is of a version that does not write the file.</exception>
        public CadRemoteFileResult ExportToFile(
            string what,
            string layout,
            double tolerance,
            int? maxEdges,
            string path,
            bool overwrite
        )
        {
            if (what == null)
            {
                throw new ArgumentNullException(nameof(what));
            }

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            Finite(nameof(tolerance), tolerance);

            // An app that does not know the member would build the whole text and send it: it is not asked.
            if (!AppAnnounces("exportPath"))
            {
                throw new CadRemoteException(
                    "This app is of a version that does not write an export to a file: update OpenCAD2D, or read the text with ExportJson or ExportGraph."
                );
            }

            JsonObject answer = Ask(RemoteOps.Export, request =>
            {
                request
                    .Set("what", what)
                    .Set("layout", layout)
                    .Set("tolerance", tolerance)
                    .Set("path", path)
                    .Set("overwrite", overwrite);

                if (maxEdges.HasValue)
                {
                    request.Set("maxEdges", (long)maxEdges.Value);
                }
            });
            string written = answer.GetString("path");

            return written == null
                ? throw new CadRemoteException("The app did not write the file: its answer has no path.")
                : new CadRemoteFileResult(written, answer.GetLong("bytes"));
        }

        private static JsonObject SetRender(JsonObject request, CadRemoteRenderRequest render)
        {
            Finite(nameof(render), render.Dpi);

            if (render.Box != null)
            {
                Finite(nameof(render), render.Box);
            }

            return request
                .Set("layout", render.Layout)
                .Set("box", render.Box == null ? null : new JsonArray(render.Box.Cast<object>()))
                .Set("width", (long)render.Width)
                .Set("height", (long)render.Height)
                .Set("dpi", render.Dpi)
                .Set("background", render.Background)
                .Set("text", render.Text)
                .Set("plotPreview", render.PlotPreview)
                .Set("plotStyle", render.PlotStyle);
        }

        private static JsonObject SetPlot(JsonObject request, CadRemotePlotRequest plot)
        {
            if (plot.Box != null)
            {
                Finite(nameof(plot), plot.Box);
            }

            return request
                .Set("layout", plot.Layout)
                .Set("box", plot.Box == null ? null : new JsonArray(plot.Box.Cast<object>()))
                .Set("paper", plot.Paper)
                .Set("scale", plot.Scale)
                .Set("fit", plot.Fit)
                .Set("plotStyle", plot.PlotStyle);
        }

        private static CadRemotePlotResult PlotResultOf(JsonObject answer)
        {
            var pages = new List<CadRemotePlottedPage>();

            foreach (object item in answer.GetArray("pages"))
            {
                JsonObject page = RequireObject(item, "plotted page");
                JsonArray area = page.GetArray("area");
                pages.Add(
                    new CadRemotePlottedPage(
                        page.GetString("layout"),
                        NumbersOf(page.GetArray("sheet")),
                        page.GetString("scale"),
                        area.Count == 0 ? null : NumbersOf(area),
                        page.GetString("warning")
                    )
                );
            }

            return new CadRemotePlotResult(answer.GetString("path"), answer.GetLong("bytes"), pages);
        }
    }
}
