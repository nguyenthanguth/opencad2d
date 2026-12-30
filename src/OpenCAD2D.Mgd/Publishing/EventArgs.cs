using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.PlottingServices;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;

namespace OpenCAD2D.Publishing
{
    /// <summary>A publish about to begin, as AutoCAD's.</summary>
    public class AboutToBeginPublishingEventArgs : EventArgs
    {
        internal AboutToBeginPublishingEventArgs(DsdData data) => DsdData = data;

        /// <summary>Gets the sheets and where they go. A change of it changes nothing of the publish.</summary>
        public DsdData DsdData { get; }

        /// <summary>Gets false: OpenCAD2D publishes in the foreground.</summary>
        public bool JobWillPublishInBackground => false;
    }

    /// <summary>A sheet about to be published, as AutoCAD's.</summary>
    public class BeginPublishingSheetEventArgs : EventArgs
    {
        internal BeginPublishingSheetEventArgs(DsdEntry entry, string id)
        {
            DsdEntry = entry;
            UniqueId = id;
        }

        /// <summary>Gets the sheet: its drawing, layout, name and page setup.</summary>
        public DsdEntry DsdEntry { get; }

        /// <summary>Gets what tells the sheet's layout apart while the app runs, the <c>UniqueLayoutId</c> of the sheet drawn.</summary>
        public string UniqueId { get; }
    }

    /// <summary>A sheet as it is drawn or once it is, as AutoCAD's: what it is plotted with.</summary>
    public class PublishSheetEventArgs : EventArgs
    {
        private readonly PlotSettings _setup;

        internal PublishSheetEventArgs(PlotSettings setup) => _setup = setup;

        /// <summary>Gets the sheet's drawing.</summary>
        public Database Database { get; internal set; }

        /// <summary>Gets the sheet's layout.</summary>
        public ObjectId PlotLayoutId { get; internal set; }

        /// <summary>Gets what tells the sheet's layout apart while the app runs.</summary>
        public string UniqueLayoutId { get; internal set; }

        /// <summary>Gets whether the sheet is model space.</summary>
        public bool IsModelLayout => _setup.ModelType;

        /// <summary>Gets the device plotted on, as <c>DWG To PDF.pc3</c>.</summary>
        public string Configuration =>
            _setup.PlotConfigurationName == CadPlotSettings.PdfDevice ? PlotDevices.Pdf : _setup.PlotConfigurationName;

        /// <summary>Gets the paper's name.</summary>
        public string CanonicalMediaName => _setup.CanonicalMediaName;

        /// <summary>Gets the named view plotted; empty for none.</summary>
        public string ViewPlotted => _setup.PlotViewName;

        /// <summary>Gets what of the space is plotted.</summary>
        public PlotType PlotType => _setup.PlotType;

        /// <summary>Gets how the plot is turned.</summary>
        public PlotRotation PlotRotation => _setup.PlotRotation;

        /// <summary>Gets the units of the paper.</summary>
        public PlotPaperUnit PlotPaperUnit => _setup.PlotPaperUnits;

        /// <summary>Gets whether lineweights are plotted.</summary>
        public bool ArePlottingLineWeights => _setup.PrintLineweights;

        /// <summary>Gets whether lineweights are scaled with the plot.</summary>
        public bool AreScalingLineWeights => _setup.ScaleLineweights;

        /// <summary>Gets whether hidden lines are removed.</summary>
        public bool AreLinesHidden => _setup.PlotHidden;

        /// <summary>Gets how long a drawing unit is on the paper, in millimetres: 0.5 for a plot at 1:2.</summary>
        public double DrawingScale { get; internal set; }

        /// <summary>Gets the name of the file written, without its folder; empty for a printer.</summary>
        public string PlotToFileName { get; internal set; } = string.Empty;

        /// <summary>Gets the folder of the file written, with the backslash after it; empty for a printer.</summary>
        public string PlotToFilePath { get; internal set; } = string.Empty;

        /// <summary>Gets whether the publish was cancelled: false, as a cancel ends it before the next sheet.</summary>
        public bool IsPlotJobCancelled => false;

        /// <summary>Gets false: no 3D DWF is written.</summary>
        public bool PublishingTo3DDwf => false;
    }

    /// <summary>A publish through, or given up, as AutoCAD's.</summary>
    public class PublishEventArgs : EventArgs
    {
        internal PublishEventArgs(string file, string password, bool multiSheet)
        {
            DwfFileName = file;
            DwfPassword = password;
            IsMultiSheetDwf = multiSheet;
        }

        /// <summary>Gets the PDF written last, the file of all the sheets where there is one; empty where none was.</summary>
        public string DwfFileName { get; }

        /// <summary>Gets the password: empty, as no file is locked with one.</summary>
        public string DwfPassword { get; }

        /// <summary>Gets whether the sheets go to one file.</summary>
        public bool IsMultiSheetDwf { get; }

        /// <summary>Gets nothing: a file is written in one piece in its place.</summary>
        public string TemporaryDwfFileName => string.Empty;
    }

    /// <summary>Hears a publish about to begin.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">The sheets.</param>
    public delegate void AboutToBeginPublishingEventHandler(object sender, AboutToBeginPublishingEventArgs e);

    /// <summary>Hears a sheet about to be published.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">The sheet.</param>
    public delegate void BeginPublishingSheetEventHandler(object sender, BeginPublishingSheetEventArgs e);

    /// <summary>Hears a sheet begin to be drawn.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">The sheet.</param>
    public delegate void BeginSheetEventHandler(object sender, PublishSheetEventArgs e);

    /// <summary>Hears a sheet drawn.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">The sheet.</param>
    public delegate void EndSheetEventHandler(object sender, PublishSheetEventArgs e);

    /// <summary>Hears that every sheet is written.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">The files.</param>
    public delegate void AboutToEndPublishingEventHandler(object sender, PublishEventArgs e);

    /// <summary>Hears a publish end.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">The files.</param>
    public delegate void EndPublishEventHandler(object sender, PublishEventArgs e);

    /// <summary>Hears a publish cancelled or that published nothing.</summary>
    /// <param name="sender">The publisher.</param>
    /// <param name="e">What was written.</param>
    public delegate void CancelledOrFailedPublishingEventHandler(object sender, PublishEventArgs e);
}
