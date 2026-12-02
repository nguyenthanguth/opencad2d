using System.Collections.Generic;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// What a host that can draw also gives a program outside the app: the picture of a layout, an SVG, a plot and a publish of the
    /// drawing as it stands, made from the live document. The engine cannot draw (the renderer is in <c>OpenCAD2D.Rendering</c>,
    /// which uses the engine), so the host brings it, as <see cref="ICadRemoteDiagnostics"/> brings the canvas's picture; a host
    /// that leaves it out has requests for a picture, an SVG and a plot refused in words. Every method is called on the thread of
    /// the <see cref="ICadRemoteDispatcher"/> the server was given, with the layouts a viewport maximized put as they were before
    /// it, and draws from the display list the drawing already has; it changes nothing in the drawing and adds no undo step.
    /// </summary>
    public interface ICadRemoteOutput
    {
        /// <summary>Draws a layout to a PNG.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="request">The layout, the part, the size and the ground, as <see cref="CadRemoteRenderRequest"/> says.</param>
        /// <returns>The picture.</returns>
        /// <exception cref="System.ArgumentException">Thrown when the layout is not in the drawing, a size is negative, too large, or the ground or text is not one of its words.</exception>
        CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request);

        /// <summary>Draws a layout to an SVG file, replacing a file of the name.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="path">The full path of the file.</param>
        /// <param name="request">The layout, the part, the size and the ground, as <see cref="CadRemoteRenderRequest"/> says.</param>
        /// <exception cref="System.ArgumentException">Thrown as <see cref="RenderPng"/> is.</exception>
        void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request);

        /// <summary>Plots a layout to a PDF file of one page, replacing a file of the name, as PLOT to the PDF plotter does.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="path">The full path of the file.</param>
        /// <param name="request">The layout, the window, the sheet, the scale and the fit.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="System.ArgumentException">Thrown when the layout is not in the drawing, the sheet or scale is not one the plotter knows, or a scale and fit are both given.</exception>
        /// <exception cref="System.InvalidOperationException">Thrown when there is nothing to plot.</exception>
        CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request);

        /// <summary>Plots several sheets to one PDF file, a page each, replacing a file of the name, as PUBLISH to a multi-sheet PDF does.</summary>
        /// <param name="document">The drawing, open in the app.</param>
        /// <param name="path">The full path of the file.</param>
        /// <param name="sheets">The sheets, in order.</param>
        /// <returns>Each page as it was laid on its sheet, in the order of the sheets.</returns>
        /// <exception cref="System.ArgumentException">Thrown for what <see cref="PlotPdf"/> refuses and for a sheet with nothing to plot, in words that name the sheet by its place.</exception>
        IReadOnlyList<CadPlotPage> PublishPdf(
            CadDocument document,
            string path,
            IReadOnlyList<CadRemotePlotRequest> sheets
        );
    }
}
