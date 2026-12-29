using System;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>A plot that begins.</summary>
    public class BeginPlotEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="progress">The progress of the plot; null where it has none.</param>
        /// <param name="plotType">The kind of plot.</param>
        public BeginPlotEventArgs(PlotProgress progress, PlotType plotType)
        {
            PlotProgress = progress;
            PlotType = plotType;
        }

        /// <summary>Gets the progress of the plot; null where it has none.</summary>
        public PlotProgress PlotProgress { get; }

        /// <summary>Gets the kind of plot.</summary>
        public PlotType PlotType { get; }
    }

    /// <summary>A document of a plot that begins.</summary>
    public class BeginDocumentEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="plotInfo">The first page.</param>
        /// <param name="documentName">The document's name.</param>
        /// <param name="copies">How many copies.</param>
        /// <param name="plotToFile">Whether a file is written.</param>
        /// <param name="fileName">The file.</param>
        public BeginDocumentEventArgs(
            PlotInfo plotInfo,
            string documentName,
            int copies,
            bool plotToFile,
            string fileName
        )
        {
            PlotInfo = plotInfo;
            DocumentName = documentName;
            Copies = copies;
            PlotToFile = plotToFile;
            FileName = fileName;
        }

        /// <summary>Gets the first page.</summary>
        public PlotInfo PlotInfo { get; }

        /// <summary>Gets the document's name.</summary>
        public string DocumentName { get; }

        /// <summary>Gets how many copies.</summary>
        public int Copies { get; }

        /// <summary>Gets whether a file is written.</summary>
        public bool PlotToFile { get; }

        /// <summary>Gets the file.</summary>
        public string FileName { get; }
    }

    /// <summary>A page that begins.</summary>
    public class BeginPageEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="plotPageInfo">What the page holds.</param>
        /// <param name="plotInfo">The page.</param>
        /// <param name="lastPage">Whether it is the last.</param>
        public BeginPageEventArgs(PlotPageInfo plotPageInfo, PlotInfo plotInfo, bool lastPage)
        {
            PlotPageInfo = plotPageInfo;
            PlotInfo = plotInfo;
            LastPage = lastPage;
        }

        /// <summary>Gets what the page holds.</summary>
        public PlotPageInfo PlotPageInfo { get; }

        /// <summary>Gets the page.</summary>
        public PlotInfo PlotInfo { get; }

        /// <summary>Gets whether it is the last page.</summary>
        public bool LastPage { get; }
    }

    /// <summary>A page that ends.</summary>
    public class EndPageEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="status">Whether it was cancelled.</param>
        public EndPageEventArgs(SheetCancelStatus status) => Status = status;

        /// <summary>Gets whether the page was cancelled.</summary>
        public SheetCancelStatus Status { get; }
    }

    /// <summary>A document that ends.</summary>
    public class EndDocumentEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="status">Whether it was cancelled.</param>
        public EndDocumentEventArgs(PlotCancelStatus status) => Status = status;

        /// <summary>Gets whether the document was cancelled.</summary>
        public PlotCancelStatus Status { get; }
    }

    /// <summary>A plot that ends.</summary>
    public class EndPlotEventArgs : EventArgs
    {
        /// <summary>Makes the arguments.</summary>
        /// <param name="status">Whether it was cancelled.</param>
        public EndPlotEventArgs(PlotCancelStatus status) => Status = status;

        /// <summary>Gets whether the plot was cancelled.</summary>
        public PlotCancelStatus Status { get; }
    }

    /// <summary>Hears a plot begin.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">The plot.</param>
    public delegate void BeginPlotEventHandler(object sender, BeginPlotEventArgs e);

    /// <summary>Hears a document begin.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">The document.</param>
    public delegate void BeginDocumentEventHandler(object sender, BeginDocumentEventArgs e);

    /// <summary>Hears a page begin.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">The page.</param>
    public delegate void BeginPageEventHandler(object sender, BeginPageEventArgs e);

    /// <summary>Hears a page end.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">How it ended.</param>
    public delegate void EndPageEventHandler(object sender, EndPageEventArgs e);

    /// <summary>Hears a document end.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">How it ended.</param>
    public delegate void EndDocumentEventHandler(object sender, EndDocumentEventArgs e);

    /// <summary>Hears a plot end.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">How it ended.</param>
    public delegate void EndPlotEventHandler(object sender, EndPlotEventArgs e);

    /// <summary>Hears a page cancelled.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">Nothing.</param>
    public delegate void PageCancelledEventHandler(object sender, EventArgs e);

    /// <summary>Hears a plot cancelled.</summary>
    /// <param name="sender">The manager.</param>
    /// <param name="e">Nothing.</param>
    public delegate void PlotCancelledEventHandler(object sender, EventArgs e);
}
