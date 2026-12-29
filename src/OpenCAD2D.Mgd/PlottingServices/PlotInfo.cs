using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Tolerance = GeometryHelper.Tolerance;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>
    /// One page to plot: a layout, and what is to be plotted of it otherwise than its own page setup says, as AutoCAD's
    /// <c>PlotInfo</c>. <see cref="PlotInfoValidator.Validate"/> it before a <see cref="PlotEngine"/> is given it.
    /// </summary>
    public sealed class PlotInfo : RXObject, IDisposable
    {
        private ObjectId _layout;
        private PlotSettings _override;
        private PlotConfig _device;

        /// <summary>Makes the info of no layout.</summary>
        public PlotInfo()
            : base(true) { }

        /// <summary>Gets or sets the layout plotted.</summary>
        public ObjectId Layout
        {
            get => _layout;
            set
            {
                _layout = value;
                Changed();
            }
        }

        /// <summary>Gets or sets the page setup plotted with in place of the layout's own; null for the layout's.</summary>
        public PlotSettings OverrideSettings
        {
            get => _override;
            set
            {
                _override = value;
                Changed();
            }
        }

        /// <summary>Gets or sets the device plotted on in place of the page setup's; null for the page setup's.</summary>
        public PlotConfig DeviceOverride
        {
            get => _device;
            set
            {
                _device = value;
                Changed();
            }
        }

        /// <summary>Gets or sets the page setup that is plotted, as <see cref="PlotInfoValidator.Validate"/> made it; null before.</summary>
        public PlotSettings ValidatedSettings { get; set; }

        /// <summary>Gets or sets the device that is plotted on, as <see cref="PlotInfoValidator.Validate"/> found it; null before.</summary>
        public PlotConfig ValidatedConfig { get; set; }

        /// <summary>Gets the bits of <see cref="PlottingServices.MergeStatus"/>: what is plotted otherwise than the layout says.</summary>
        public int MergeStatus { get; internal set; }

        /// <summary>Gets whether the info was validated as it stands.</summary>
        public bool IsValidated { get; internal set; }

        private void Changed()
        {
            IsValidated = false;
            ValidatedSettings = null;
            ValidatedConfig = null;
            MergeStatus = 0;
        }

        /// <summary>Gets whether two pages may stand in one document: both validated, their sheets of one size.</summary>
        /// <param name="info">The other page.</param>
        /// <returns>Whether they may.</returns>
        public bool IsCompatibleDocument(PlotInfo info)
        {
            ArgumentNullException.ThrowIfNull(info);

            if (!IsValidated || !info.IsValidated)
            {
                return false;
            }

            var a = ValidatedSettings.PlotPaperSize;
            var b = info.ValidatedSettings.PlotPaperSize;
            return Math.Abs(a.X - b.X) <= Tolerance.Default.EqualPoint
                && Math.Abs(a.Y - b.Y) <= Tolerance.Default.EqualPoint;
        }

        /// <inheritdoc/>
        public override object Clone() =>
            new PlotInfo
            {
                _layout = _layout,
                _override = _override,
                _device = _device,
                ValidatedSettings = ValidatedSettings,
                ValidatedConfig = ValidatedConfig,
                MergeStatus = MergeStatus,
                IsValidated = IsValidated,
            };
    }

    /// <summary>Checks a <see cref="PlotInfo"/> and works out what is plotted, as AutoCAD's <c>PlotInfoValidator</c>.</summary>
    public sealed class PlotInfoValidator : RXObject, IDisposable
    {
        /// <summary>Makes a validator that matches sheets by their size.</summary>
        public PlotInfoValidator()
            : base(true) { }

        /// <summary>
        /// Gets or sets what is done with a sheet a printer has not: enabled, the printer's sheet of the size is taken;
        /// disabled, it is eNoMatchingMedia.
        /// </summary>
        public MatchingPolicy MediaMatchingPolicy { get; set; } = MatchingPolicy.MatchEnabled;

        /// <summary>Gets or sets AutoCAD's threshold of matching, kept: OpenCAD2D matches by size alone.</summary>
        public int MediaMatchingThreshold { get; set; } = 500;

        /// <summary>Gets or sets AutoCAD's weight of the media group, kept: OpenCAD2D matches by size alone.</summary>
        public int MediaGroupWeight { get; set; } = 50;

        /// <summary>Gets or sets AutoCAD's weight of the sheet's media group, kept.</summary>
        public int SheetMediaGroupWeight { get; set; } = 10;

        /// <summary>Gets or sets AutoCAD's weight of the sheet's bounds, kept.</summary>
        public int MediaBoundsWeight { get; set; } = 100;

        /// <summary>Gets or sets AutoCAD's weight of the printable bounds, kept.</summary>
        public int PrintableBoundsWeight { get; set; } = 10;

        /// <summary>Gets or sets AutoCAD's weight of the size, kept.</summary>
        public int DimensionalWeight { get; set; } = 50;

        /// <summary>Gets or sets AutoCAD's weight of the sheet's size, kept.</summary>
        public int SheetDimensionalWeight { get; set; } = 10;

        /// <summary>
        /// Validates a page: its layout must be the current one of the working database (eLayoutNotCurrent), and its page
        /// setup, or the override, must name a device (eNonePlotDevice).
        /// </summary>
        /// <param name="info">The page.</param>
        public void Validate(PlotInfo info)
        {
            ArgumentNullException.ThrowIfNull(info);
            info.IsValidated = false;

            if (info.Layout.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            Database database = info.Layout.Database;

            if (database.Find(info.Layout.Number) is not DxfLayout layout)
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            if (
                !ReferenceEquals(database, HostApplicationServices.WorkingDatabase)
                || !string.Equals(
                    new LayoutManager(database).CurrentLayout,
                    layout.LayoutName,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new Exception(ErrorStatus.LayoutNotCurrent);
            }

            DxfPlotSettings given = info.OverrideSettings?.Settings ?? layout;
            string name = info.DeviceOverride?.DeviceName ?? given.PlotConfigurationName;
            PlotDevice device = PlotDevices.Of(name?.Trim()) ?? throw new Exception(ErrorStatus.NonePlotDevice);

            var validated = new PlotSettings(given.ModelType);
            validated.Write(s => s.CopyFrom(given));

            if (!string.Equals(validated.PlotConfigurationName, device.Name, StringComparison.OrdinalIgnoreCase))
            {
                validated.Write(s => s.PlotConfigurationName = device.Name);
            }

            if (device.Kind == PlotDeviceKind.Printer)
            {
                Match(validated, device, database.Drawing);
            }

            info.MergeStatus = (int)Merged(layout, validated.Settings);
            info.ValidatedSettings = validated;
            info.ValidatedConfig = new PlotConfig(device);
            info.IsValidated = true;
        }

        // A printer prints on its own sheets alone: the one of the size the page setup has, as -PLOT moves a plot to it.
        private void Match(PlotSettings setup, PlotDevice device, DxfDatabase drawing)
        {
            if (device.SheetNamed(setup.CanonicalMediaName) != null)
            {
                return;
            }

            if (MediaMatchingPolicy == MatchingPolicy.MatchDisabled)
            {
                throw new Exception(ErrorStatus.NoMatchingMedia);
            }

            CadPaper wanted = CadPlotSettings.Of(drawing, setup.Settings, setup.ModelType).Paper;
            PlotSettingsValidator.Put(setup, CadPaper.ClosestIn(device.Sheets, wanted));
        }

        // Scale and units are always told of, as AutoCAD 2021 tells of them for a page setup equal to the layout's.
        private static MergeStatus Merged(DxfPlotSettings was, DxfPlotSettings now)
        {
            MergeStatus merged = PlottingServices.MergeStatus.Scale | PlottingServices.MergeStatus.PlotPaperUnits;

            void Tell(bool same, MergeStatus bit)
            {
                if (!same)
                {
                    merged |= bit;
                }
            }

            static bool Same(string a, string b) =>
                string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            static bool At(GeoPoint2 a, GeoPoint2 b) => a.DistanceTo(b) <= Tolerance.Default.EqualPoint;

            static bool Box(DxfExtents2d a, DxfExtents2d b) => At(a.MinPoint, b.MinPoint) && At(a.MaxPoint, b.MaxPoint);

            Tell(
                Same(was.PlotConfigurationName, now.PlotConfigurationName),
                PlottingServices.MergeStatus.PlotConfigurationName
            );
            Tell(Box(was.PlotPaperMargins, now.PlotPaperMargins), PlottingServices.MergeStatus.PlotPaperMargins);
            Tell(At(was.PlotPaperSize, now.PlotPaperSize), PlottingServices.MergeStatus.PlotPaperSize);
            Tell(Same(was.CanonicalMediaName, now.CanonicalMediaName), PlottingServices.MergeStatus.CanonicalMediaName);
            Tell(At(was.PlotOrigin, now.PlotOrigin), PlottingServices.MergeStatus.PlotOrigin);
            Tell(was.PlotViewportBorders == now.PlotViewportBorders, PlottingServices.MergeStatus.PlotViewportBorders);
            Tell(was.PlotPlotStyles == now.PlotPlotStyles, PlottingServices.MergeStatus.PlotPlotStyles);
            Tell(was.ShowPlotStyles == now.ShowPlotStyles, PlottingServices.MergeStatus.ShowPlotStyles);
            Tell(was.PlotRotation == now.PlotRotation, PlottingServices.MergeStatus.PlotRotation);
            Tell(was.PlotCentered == now.PlotCentered, PlottingServices.MergeStatus.PlotCentered);
            Tell(was.PlotHidden == now.PlotHidden, PlottingServices.MergeStatus.PlotHidden);
            Tell(was.ShadePlot == now.ShadePlot, PlottingServices.MergeStatus.ShadePlot);
            Tell(was.ShadePlotResLevel == now.ShadePlotResLevel, PlottingServices.MergeStatus.ShadePlotResLevel);
            Tell(was.ShadePlotCustomDpi == now.ShadePlotCustomDpi, PlottingServices.MergeStatus.ShadePlotCustomDpi);
            Tell(was.PlotType == now.PlotType, PlottingServices.MergeStatus.PlotType);
            Tell(Box(was.PlotWindowArea, now.PlotWindowArea), PlottingServices.MergeStatus.PlotWindowArea);
            Tell(Same(was.PlotViewName, now.PlotViewName), PlottingServices.MergeStatus.PlotViewName);
            Tell(Same(was.CurrentStyleSheet, now.CurrentStyleSheet), PlottingServices.MergeStatus.CurrentStyleSheet);
            Tell(was.ScaleLineweights == now.ScaleLineweights, PlottingServices.MergeStatus.ScaleLineWeights);
            Tell(was.PrintLineweights == now.PrintLineweights, PlottingServices.MergeStatus.PrintLineWeights);
            Tell(was.DrawViewportsFirst == now.DrawViewportsFirst, PlottingServices.MergeStatus.DrawViewportsFirst);
            Tell(was.PlotTransparency == now.PlotTransparency, PlottingServices.MergeStatus.PlotTransparency);
            return merged;
        }
    }

    /// <summary>What a page holds, as AutoCAD's <c>PlotPageInfo</c>: filled by <see cref="PlotEngine.BeginPage"/>.</summary>
    public sealed class PlotPageInfo : RXObject, IDisposable
    {
        /// <summary>Makes an empty one.</summary>
        public PlotPageInfo()
            : base(true) { }

        /// <summary>Gets how many objects the space plotted has, and one for the sheet, as AutoCAD 2021 counts them.</summary>
        public int EntityCount { get; internal set; }

        /// <summary>Gets how many raster images the space has.</summary>
        public int RasterCount { get; internal set; }

        /// <summary>Gets how many gradient fills the space has.</summary>
        public int GradientCount { get; internal set; }

        /// <summary>Gets how many OLE objects the space has.</summary>
        public int OleObjectCount { get; internal set; }

        /// <summary>Gets 0: OpenCAD2D shades no viewport.</summary>
        public int ShadedViewportType => 0;

        internal void Count(DxfBlockTableRecord space)
        {
            var entities = space.Where(e => !e.IsErased).ToList();
            EntityCount = entities.Count + 1;
            RasterCount = entities.Count(e => e is DxfRasterImage);
            GradientCount = entities.Count(e => e is DxfHatch hatch && hatch.IsGradient);
            OleObjectCount = entities.Count(e => e is DxfOle2Frame);
        }
    }
}
