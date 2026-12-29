using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;
using Point2d = OpenCAD2D.Geometry.Point2d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// Sets page setups, as AutoCAD's <c>PlotSettingsValidator</c>, from what OpenCAD2D plots with: no device, the printers
    /// of Windows, and its PDF, PNG and JPG writers under AutoCAD's names of them. The lists are read at each call.
    /// </summary>
    public sealed class PlotSettingsValidator : DisposableWrapper
    {
        // The sheet AutoCAD 2021 gives the PDF plotter where none is named.
        private const string Usual = "ANSI_A_(11.00_x_8.50_Inches)";

        private PlotSettingsValidator()
            : base(false) { }

        /// <summary>Gets the validator.</summary>
        public static PlotSettingsValidator Current { get; } = new PlotSettingsValidator();

        private static IEnumerable<CadPaper> Sheets(PlotSettings plotSet) =>
            PlotDevices.Of(Of(plotSet).PlotConfigurationName)?.Sheets ?? Enumerable.Empty<CadPaper>();

        private static PlotSettings Of(PlotSettings plotSet) => plotSet ?? throw new NullReferenceException();

        private static Exception Refused() => new Exception(ErrorStatus.InvalidInput);

        /// <summary>Gets the names of the plot devices: None, the printers of Windows, then the PDF, PNG and JPG writers.</summary>
        /// <returns>The names.</returns>
        public StringCollection GetPlotDeviceList()
        {
            var names = new StringCollection();
            names.AddRange(PlotDevices.All().Select(d => d.Name).ToArray());
            return names;
        }

        /// <summary>Reads the lists again. They are read at each call, so there is nothing kept to read again.</summary>
        /// <param name="plotSet">The page setup.</param>
        public void RefreshLists(PlotSettings plotSet) => _ = Of(plotSet).PlotConfigurationName;

        /// <summary>Gets the names of the sheets of the page setup's device.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <returns>The names.</returns>
        public StringCollection GetCanonicalMediaNameList(PlotSettings plotSet)
        {
            var names = new StringCollection();
            names.AddRange(Sheets(plotSet).Select(p => p.CanonicalName).ToArray());
            return names;
        }

        private static string Words(string name) => name.Replace('_', ' ');

        /// <summary>Gets a sheet's name in words.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="canonicalName">The sheet's name.</param>
        /// <returns>The words.</returns>
        public string GetLocaleMediaName(PlotSettings plotSet, string canonicalName) =>
            Words(Sheet(plotSet, canonicalName).CanonicalName);

        /// <summary>Gets the words of the sheet at a place of <see cref="GetCanonicalMediaNameList"/>.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="index">The place.</param>
        /// <returns>The words.</returns>
        public string GetLocaleMediaName(PlotSettings plotSet, int index)
        {
            CadPaper[] sheets = Sheets(plotSet).ToArray();
            return index >= 0 && index < sheets.Length ? Words(sheets[index].CanonicalName) : throw Refused();
        }

        private static CadPaper Sheet(PlotSettings plotSet, string name) =>
            Sheets(plotSet)
                .FirstOrDefault(p => string.Equals(p.CanonicalName, name, StringComparison.OrdinalIgnoreCase))
            ?? throw Refused();

        // The sheet and its margins together, so that the margins of the one before never stand on a smaller sheet.
        internal static void Put(PlotSettings plotSet, CadPaper sheet) =>
            plotSet.Write(s =>
            {
                // The library turns the units to those of the sheet's name; AutoCAD 2021 leaves them. An image's size is in pixels.
                DxfPlotPaperUnit units = sheet.IsPixels ? DxfPlotPaperUnit.Pixels : s.PlotPaperUnits;
                s.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(0.0, 0.0), new GeoPoint2(0.0, 0.0));
                s.CanonicalMediaName = sheet.MmCanonicalName;

                // The library takes a name in millimetres only: AutoCAD's own name of an inch sheet is written after it.
                if (sheet.CanonicalName != sheet.MmCanonicalName)
                {
                    CadViewRecordGroups.Set(s, new[] { new KeyValuePair<int, string>(4, sheet.CanonicalName) });
                }

                s.PlotPaperMargins = new DxfExtents2d(
                    new GeoPoint2(sheet.MarginLeft, sheet.MarginBottom),
                    new GeoPoint2(sheet.MarginRight, sheet.MarginTop)
                );
                s.PlotPaperUnits = units;
            });

        /// <summary>Sets the device and the sheet.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="plotDeviceName">A name of <see cref="GetPlotDeviceList"/>, or one of AutoCAD's other PDF plotters.</param>
        /// <param name="mediaName">A sheet of the device; null for the device's usual one.</param>
        public void SetPlotConfigurationName(PlotSettings plotSet, string plotDeviceName, string mediaName)
        {
            PlotDevice device = PlotDevices.Named(plotDeviceName) ?? throw Refused();

            if (device.Kind == PlotDeviceKind.None && mediaName != null)
            {
                throw Refused();
            }

            // The sheet is looked up before anything is written: a sheet the device has not changes nothing.
            CadPaper sheet =
                device.Kind == PlotDeviceKind.None ? null
                : mediaName != null ? device.SheetNamed(mediaName) ?? throw Refused()
                : device.Kind == PlotDeviceKind.Pdf ? device.SheetNamed(Usual)
                : device.IsRaster ? CadPaper.DefaultPixels
                : device.Sheets.FirstOrDefault();
            Of(plotSet).Write(s => s.PlotConfigurationName = device.Name);

            if (sheet != null)
            {
                Put(plotSet, sheet);
            }
        }

        /// <summary>Sets the sheet, one of the device's.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="mediaName">The sheet's name.</param>
        public void SetCanonicalMediaName(PlotSettings plotSet, string mediaName) =>
            Put(plotSet, Sheet(plotSet, mediaName));

        /// <summary>Sets the sheet of the device nearest a size.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="paperWidth">The width wanted.</param>
        /// <param name="paperHeight">The height wanted.</param>
        /// <param name="units">What the two are in.</param>
        /// <param name="matchPrintableArea">Whether the size is that of what can be printed on, and not of the sheet.</param>
        public void SetClosestMediaName(
            PlotSettings plotSet,
            double paperWidth,
            double paperHeight,
            PlotPaperUnit units,
            bool matchPrintableArea
        )
        {
            double unit = units == PlotPaperUnit.Inches ? 25.4 : 1.0;
            double width = paperWidth * unit;
            double height = paperHeight * unit;
            CadPaper best = Sheets(plotSet)
                .OrderBy(p =>
                    Math.Abs(p.Width - width - (matchPrintableArea ? p.MarginLeft + p.MarginRight : 0.0))
                    + Math.Abs(p.Height - height - (matchPrintableArea ? p.MarginBottom + p.MarginTop : 0.0))
                )
                .ThenBy(p => p.CanonicalName, StringComparer.Ordinal)
                .FirstOrDefault();
            Put(plotSet, best ?? throw Refused());
        }

        /// <summary>Sets the PDF plotter and its usual sheet.</summary>
        /// <param name="plotSet">The page setup.</param>
        public void SetDefaultPlotConfig(PlotSettings plotSet) =>
            SetPlotConfigurationName(plotSet, PlotDevices.Pdf, null);

        /// <summary>Gets the names of the plot style tables.</summary>
        /// <returns>The names.</returns>
        public StringCollection GetPlotStyleSheetList()
        {
            var names = new StringCollection();
            names.AddRange(
                CadPlotStyleFolder.Names(null, false).Concat(CadPlotStyleFolder.Names(null, true)).ToArray()
            );
            return names;
        }

        /// <summary>Sets the plot style table; empty for none.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="styleSheetName">A name of <see cref="GetPlotStyleSheetList"/>.</param>
        public void SetCurrentStyleSheet(PlotSettings plotSet, string styleSheetName)
        {
            string name =
                styleSheetName?.Length == 0
                    ? string.Empty
                    : GetPlotStyleSheetList()
                        .Cast<string>()
                        .FirstOrDefault(n => string.Equals(n, styleSheetName, StringComparison.OrdinalIgnoreCase))
                        ?? throw Refused();
            Of(plotSet).Write(s => s.CurrentStyleSheet = name);
        }

        /// <summary>
        /// Sets what is plotted; limits only in model space, a view only where one is named and a window only where one is
        /// set (eInvalidInput).
        /// </summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="plotAreaType">What is plotted.</param>
        public void SetPlotType(PlotSettings plotSet, PlotType plotAreaType)
        {
            Of(plotSet);

            if (
                !Enum.IsDefined(plotAreaType)
                || (plotAreaType == PlotType.Limits && !plotSet.ModelType)
                || (plotAreaType == PlotType.Layout && plotSet.ModelType)
                || (plotAreaType == PlotType.View && plotSet.PlotViewName.Length == 0)
                || (
                    plotAreaType == PlotType.Window
                    && plotSet.PlotWindowArea.MinPoint == plotSet.PlotWindowArea.MaxPoint
                )
            )
            {
                throw Refused();
            }

            plotSet.Write(s =>
            {
                s.PlotType = (DxfPlotType)plotAreaType;
                s.PlotCentered &= plotAreaType != PlotType.Layout;
            });
        }

        /// <summary>Sets the window plotted.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="windowArea">The window, kept as it is given.</param>
        public void SetPlotWindowArea(PlotSettings plotSet, Extents2d windowArea) =>
            Of(plotSet)
                .Write(s =>
                    s.PlotWindowArea = new DxfExtents2d(
                        new GeoPoint2(windowArea.MinPoint.X, windowArea.MinPoint.Y),
                        new GeoPoint2(windowArea.MaxPoint.X, windowArea.MaxPoint.Y)
                    )
                );

        /// <summary>Sets the named view plotted, one of the drawing's.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="viewName">The view.</param>
        public void SetPlotViewName(PlotSettings plotSet, string viewName)
        {
            // A page setup in no drawing names a view of the working one, as in AutoCAD 2021.
            Database home = Of(plotSet).Home ?? HostApplicationServices.WorkingDatabase;

            if (home?.Drawing.ViewTable.Has(viewName ?? string.Empty) != true)
            {
                throw Refused();
            }

            plotSet.Write(s => s.PlotViewName = viewName);
        }

        /// <summary>Sets whether the plot is centred on the sheet; a plot of the layout is not (eInvalidInput).</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="isCentered">Whether it is.</param>
        public void SetPlotCentered(PlotSettings plotSet, bool isCentered)
        {
            if (Of(plotSet).PlotType == PlotType.Layout)
            {
                throw Refused();
            }

            plotSet.Write(s => s.PlotCentered = isCentered);
        }

        /// <summary>Sets how far the plot is moved on the sheet, mm; it is then not centred.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="origin">The offset.</param>
        public void SetPlotOrigin(PlotSettings plotSet, Point2d origin) =>
            Of(plotSet)
                .Write(s =>
                {
                    s.PlotCentered = false;
                    s.PlotOrigin = new GeoPoint2(origin.X, origin.Y);
                });

        /// <summary>Sets the units of the sheet.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="units">The units.</param>
        public void SetPlotPaperUnits(PlotSettings plotSet, PlotPaperUnit units) =>
            Of(plotSet).Write(s => s.PlotPaperUnits = (DxfPlotPaperUnit)units);

        /// <summary>Sets how the drawing is turned on the sheet.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="rotationType">The turn.</param>
        public void SetPlotRotation(PlotSettings plotSet, PlotRotation rotationType) =>
            Of(plotSet).Write(s => s.PlotRotation = (DxfPlotRotation)rotationType);

        /// <summary>
        /// Sets a standard scale, used from now on; the scale of its own is 1 to what the standard one is. 1:5 and 1000:1
        /// are eInvalidInput, as in AutoCAD 2021.
        /// </summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="scaleType">The scale.</param>
        public void SetStdScaleType(PlotSettings plotSet, StdScaleType scaleType)
        {
            if (!Enum.IsDefined(scaleType) || scaleType is StdScaleType.StdScale1To5 or StdScaleType.StdScale1000To1)
            {
                throw Refused();
            }

            Of(plotSet)
                .Write(s =>
                {
                    s.StdScaleType = (DxfStdScaleType)scaleType;
                    s.UseStandardScale = true;

                    if (scaleType != StdScaleType.ScaleToFit)
                    {
                        s.CustomPrintScale = new DxfCustomScale(1.0, 1.0 / s.StdScale);
                    }
                });
        }

        /// <summary>Sets whether the standard scale is used.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="useStandard">Whether it is.</param>
        public void SetUseStandardScale(PlotSettings plotSet, bool useStandard) =>
            Of(plotSet).Write(s => s.UseStandardScale = useStandard);

        /// <summary>Sets the standard scale that is a number.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="standardScale">Paper over drawing, as 0.02 for 1:50; one no standard scale is, is eInvalidInput.</param>
        public void SetStdScale(PlotSettings plotSet, double standardScale)
        {
            // Read from a page setup of its own, so that the library's numbers of the scales are kept in one place.
            var probe = new PlotSettings(false);
            StdScaleType type = Enum.GetValues<StdScaleType>()
                .Where(t =>
                    t is not (StdScaleType.ScaleToFit or StdScaleType.StdScale1To5 or StdScaleType.StdScale1000To1)
                )
                .OrderBy(t => t)
                .Reverse()
                .FirstOrDefault(t =>
                {
                    probe.Settings.StdScaleType = (DxfStdScaleType)t;
                    return Math.Abs(probe.Settings.StdScale - standardScale) <= 1e-9 * Math.Abs(standardScale);
                });

            if (type == StdScaleType.ScaleToFit)
            {
                throw Refused();
            }

            SetStdScaleType(plotSet, type);
        }

        /// <summary>Sets a scale of its own, used from now on.</summary>
        /// <param name="plotSet">The page setup.</param>
        /// <param name="scale">The scale, both numbers above nought.</param>
        public void SetCustomPrintScale(PlotSettings plotSet, CustomScale scale)
        {
            if (!(scale.Numerator > 0.0) || !(scale.Denominator > 0.0))
            {
                throw Refused();
            }

            Of(plotSet)
                .Write(s =>
                {
                    s.UseStandardScale = false;
                    s.CustomPrintScale = new DxfCustomScale(scale.Numerator, scale.Denominator);
                });
        }
    }
}
