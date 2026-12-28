using System;
using System.Collections.Generic;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// What a picture of a layout is asked for, as <see cref="CadRemoteDocument.RenderPng"/> and
    /// <see cref="CadRemoteDocument.ExportSvg"/> take it: the layout, the part, the size and the ground. The app draws it from the
    /// drawing it has on screen, so the picture shows the changes not saved.
    /// </summary>
    public sealed class CadRemoteRenderRequest
    {
        /// <summary>Gets or sets the layout, as its tab shows it, or <c>Model</c>; null for model space.</summary>
        public string Layout { get; set; }

        /// <summary>Gets or sets the part drawn as <c>[minX, minY, maxX, maxY]</c> in millimetres (the units of the space); null for all of it.</summary>
        public double[] Box { get; set; }

        /// <summary>Gets or sets the width of the picture in pixels; 0 where it follows from the other size, the dpi or the part.</summary>
        public int Width { get; set; }

        /// <summary>Gets or sets the height of the picture in pixels; 0 where it follows from the other size, the dpi or the part.</summary>
        public int Height { get; set; }

        /// <summary>Gets or sets the pixels to an inch of paper on a layout, where no size is given; 0 for 96.</summary>
        public double Dpi { get; set; }

        /// <summary>Gets or sets the ground: <c>white</c> (colour 7 drawn black, as on paper) or <c>dark</c> (the canvas's own black); null for white.</summary>
        public string Background { get; set; }

        /// <summary>Gets or sets the level of detail of small text: <c>canvas</c> (a text under 5 pixels high is a bar), <c>full</c> (0, every text in its letters), or a non-negative finite number of pixels (such as <c>2.5</c>); null for canvas.</summary>
        public string Text { get; set; }

        /// <summary>
        /// Gets or sets whether the picture is of what a plot draws: no layer whose plot is off and no viewport frame on one, the colours through
        /// the plot style table, on white paper; the size, the part and the lineweights stay the canvas's. Needs the feature <c>plotStyle</c>.
        /// </summary>
        public bool PlotPreview { get; set; }

        /// <summary>
        /// Gets or sets the plot style table of a <see cref="PlotPreview"/>, as <c>monochrome.ctb</c> or a table of the drawing's plot style
        /// folder, or <c>none</c> for the colours of the objects; null for the table the page setup has. The app finds the name in its own
        /// folder and refuses one it has not. Needs the feature <c>plotStyle</c>.
        /// </summary>
        public string PlotStyle { get; set; }
    }

    /// <summary>One sheet of a plot, as <see cref="CadRemoteDocument.PlotPdf"/> and <see cref="CadRemoteDocument.PublishPdf"/> take it.</summary>
    public sealed class CadRemotePlotRequest
    {
        /// <summary>Gets or sets the layout, or <c>Model</c>; null for model space.</summary>
        public string Layout { get; set; }

        /// <summary>Gets or sets the window to plot as <c>[minX, minY, maxX, maxY]</c> in the units of the layout; null for the plot area the layout's setup has.</summary>
        public double[] Box { get; set; }

        /// <summary>Gets or sets a sheet of the plotter's list for this plot only, as <c>A3</c> or <c>ISO A3</c>; null for the layout's own.</summary>
        public string Paper { get; set; }

        /// <summary>Gets or sets a scale for this plot only, as <c>1:10</c> or <c>2:1</c>; null for the layout's own. Not with <see cref="Fit"/>.</summary>
        public string Scale { get; set; }

        /// <summary>Gets or sets whether the plot is fitted to the sheet. Not with <see cref="Scale"/>.</summary>
        public bool Fit { get; set; }

        /// <summary>
        /// Gets or sets the plot style table for this plot alone, as <c>monochrome.ctb</c>, <c>grayscale.ctb</c> or a table of the drawing's
        /// plot style folder, or <c>none</c> for the colours of the objects; null for the layout's own. The app finds the name in its own
        /// folder and refuses one it has not. Needs the feature <c>plotStyle</c>.
        /// </summary>
        public string PlotStyle { get; set; }
    }

    /// <summary>One page of a PDF the app plotted: the layout, the sheet, the scale and the part of the drawing on it.</summary>
    public sealed class CadRemotePlottedPage
    {
        internal CadRemotePlottedPage(string layout, double[] sheet, string scale, double[] area, string warning = null)
        {
            Warning = warning;
            Layout = layout;
            Sheet = sheet;
            Scale = scale;
            Area = area;
        }

        /// <summary>Gets the layout that was plotted.</summary>
        public string Layout { get; }

        /// <summary>Gets the sheet as it lies, <c>[width, height]</c> in millimetres: 420 by 297 for ISO A3 on its side.</summary>
        public double[] Sheet { get; }

        /// <summary>Gets the scale as the plot dialog writes it, <c>1:50</c>.</summary>
        public string Scale { get; }

        /// <summary>Gets the part of the space plotted as <c>[minX, minY, maxX, maxY]</c>; null where nothing was plotted.</summary>
        public double[] Area { get; }

        /// <summary>
        /// Gets what the plot had to say of this page, as that its plot style table is on a server that did not answer; null
        /// where there is nothing to say.
        /// </summary>
        public string Warning { get; }
    }

    /// <summary>A PDF the app wrote: where, how many bytes, and what is on each page.</summary>
    public sealed class CadRemotePlotResult
    {
        internal CadRemotePlotResult(string path, long bytes, IReadOnlyList<CadRemotePlottedPage> pages)
        {
            Path = path;
            Bytes = bytes;
            Pages = pages;
        }

        /// <summary>Gets the full path of the file.</summary>
        public string Path { get; }

        /// <summary>Gets the size of the file in bytes.</summary>
        public long Bytes { get; }

        /// <summary>Gets the pages, in order: one for a plot, one a sheet for a publish.</summary>
        public IReadOnlyList<CadRemotePlottedPage> Pages { get; }
    }

    /// <summary>A file the app wrote: where, and how many bytes.</summary>
    public sealed class CadRemoteFileResult
    {
        internal CadRemoteFileResult(string path, long bytes)
        {
            Path = path;
            Bytes = bytes;
        }

        /// <summary>Gets the full path of the file.</summary>
        public string Path { get; }

        /// <summary>Gets the size of the file in bytes.</summary>
        public long Bytes { get; }
    }

    /// <summary>A copy of a drawing the app wrote: where, how many bytes, and what the file could not hold.</summary>
    public sealed class CadRemoteSavedCopy
    {
        internal CadRemoteSavedCopy(string path, long bytes, IReadOnlyList<string> leftOut)
        {
            Path = path;
            Bytes = bytes;
            LeftOut = leftOut;
        }

        /// <summary>Gets the full path of the file.</summary>
        public string Path { get; }

        /// <summary>Gets the size of the file in bytes.</summary>
        public long Bytes { get; }

        /// <summary>Gets the sentences that say what the file's format could not hold (a DWG leaves out what the writer does not know); empty when nothing was left out.</summary>
        public IReadOnlyList<string> LeftOut { get; }
    }

    /// <summary>What the app found checking a drawing, as AUDIT counts it.</summary>
    public sealed class CadRemoteAuditReport
    {
        internal CadRemoteAuditReport(int found, IReadOnlyDictionary<string, int> kinds, IReadOnlyList<string> messages)
        {
            Found = found;
            Kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));
            Messages = messages ?? throw new ArgumentNullException(nameof(messages));
        }

        /// <summary>Gets how many errors there are.</summary>
        public int Found { get; }

        /// <summary>Gets how many there are of each kind, by the name of the kind in ordinal order.</summary>
        public IReadOnlyDictionary<string, int> Kinds { get; }

        /// <summary>Gets the sentences of the first 20 errors.</summary>
        public IReadOnlyList<string> Messages { get; }
    }
}
