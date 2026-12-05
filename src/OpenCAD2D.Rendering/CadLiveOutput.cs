using System;
using System.Collections.Generic;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The pictures, plots and publishes of the drawing an app has open, for the host that answers a program attached to it
    /// (<see cref="ICadRemoteOutput"/>): the jobs of <see cref="CadOutputJobs"/> run on the live document. The document is the
    /// window's, set up already with the user's fonts and settings, so it is drawn as it is and never set up again as a file read for
    /// a picture is, and it is drawn from the display list it has. It must be called on the thread the document belongs to.
    /// </summary>
    public sealed class CadLiveOutput : ICadRemoteOutput
    {
        private readonly Func<CadDocument, CadCommandSession> _sessionOf;

        /// <summary>Makes a live output with no session lookup (Display plots use paper-space viewport 1's saved view or extents).</summary>
        public CadLiveOutput()
            : this(null) { }

        /// <summary>
        /// Makes a live output that asks <paramref name="sessionOf"/> for the document's command session so Display plots and
        /// publishes of an open drawing use the live view shown on screen, as PLOT and PUBLISH do.
        /// </summary>
        /// <param name="sessionOf">Returns the command session of an open document, or null for none.</param>
        public CadLiveOutput(Func<CadDocument, CadCommandSession> sessionOf)
        {
            _sessionOf = sessionOf;
        }

        /// <summary>Draws a layout of the live drawing to a PNG.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="request">The layout, the part, the size and the ground.</param>
        /// <returns>The picture.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, a size is negative or too large, or the ground or text is not one of its words.</exception>
        public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request)
        {
            CadRender.Adopt(document);
            byte[] png = CadOutputJobs.RenderPng(document, request);
            (int width, int height) = SizeOf(png);
            return new CadRemotePicture(png, width, height);
        }

        /// <summary>Draws a layout of the live drawing to an SVG file.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="path">The full path of the file.</param>
        /// <param name="request">The layout, the part, the size and the ground.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document, the path or the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown as <see cref="RenderPng"/> is.</exception>
        public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request)
        {
            CadRender.Adopt(document);
            CadOutputJobs.WriteSvg(path, document, request);
        }

        /// <summary>Plots a layout of the live drawing to a PDF file of one page.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="path">The full path of the file.</param>
        /// <param name="request">The layout, the window, the sheet, the scale and the fit.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the path or the request is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the layout is not in the drawing, the sheet or scale is not one the plotter knows, or a scale and fit are both given.</exception>
        /// <exception cref="InvalidOperationException">Thrown when there is nothing to plot.</exception>
        public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request)
        {
            CadRender.Adopt(document);
            return CadOutputJobs.PlotPdf(path, document, request, _sessionOf?.Invoke(document));
        }

        /// <summary>Plots several sheets of the live drawing to one PDF file.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="path">The full path of the file.</param>
        /// <param name="sheets">The sheets, in order.</param>
        /// <returns>Each page as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the path or the sheets are null.</exception>
        /// <exception cref="ArgumentException">Thrown for a sheet the plot refuses, in words that name it by its place.</exception>
        public IReadOnlyList<CadPlotPage> PublishPdf(
            CadDocument document,
            string path,
            IReadOnlyList<CadRemotePlotRequest> sheets
        )
        {
            CadRender.Adopt(document);
            return CadOutputJobs.PublishPdf(path, document, sheets, _sessionOf?.Invoke(document));
        }

        /// <summary>The width and height in pixels of a PNG, read from its header.</summary>
        private static (int Width, int Height) SizeOf(byte[] png) =>
            png.Length >= 24
                ? (
                    (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19],
                    (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23]
                )
                : (0, 0);
    }
}
