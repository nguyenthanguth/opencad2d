using System;
using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>A plot device and its sheets, as AutoCAD's <c>PlotConfig</c>. <see cref="PlotConfigManager"/> gives them.</summary>
    public sealed class PlotConfig : RXObject, IDisposable
    {
        internal PlotConfig(PlotDevice device)
            : base(true) => Device = device;

        internal PlotDevice Device { get; }

        private bool IsFile => Device.Kind is PlotDeviceKind.Pdf or PlotDeviceKind.Png or PlotDeviceKind.Jpg;

        /// <summary>Gets the device's name, as <c>DWG To PDF.pc3</c>.</summary>
        public string DeviceName => Device.Name;

        /// <summary>Gets the kind: 0 a printer of Windows or None, 1 one of the app's own writers.</summary>
        public int DeviceType =>
            (int)(IsFile ? PlottingServices.DeviceType.PC3File : PlottingServices.DeviceType.SystemPrinter);

        /// <summary>Gets the name of what writes the plot.</summary>
        public string DriverName => Device.Kind == PlotDeviceKind.Pdf ? "DWG To PDF" : Device.Name;

        /// <summary>Gets the device's name: no file describes a device of OpenCAD2D.</summary>
        public string FullPath => Device.Name;

        /// <summary>Gets <c>File</c> for a writer of files, else nothing.</summary>
        public string LocationName => IsFile ? "File" : string.Empty;

        /// <summary>Gets the port, which OpenCAD2D does not ask of Windows: empty.</summary>
        public string PortName => string.Empty;

        /// <summary>Gets the server, which OpenCAD2D does not ask of Windows: empty.</summary>
        public string ServerName => string.Empty;

        /// <summary>Gets the comment: empty.</summary>
        public string Comment => string.Empty;

        /// <summary>Gets a line about the device.</summary>
        public string TagLine => IsFile ? "OpenCAD2D" : string.Empty;

        /// <summary>Gets the most dots an inch: 600 of the PDF plotter, 96 of the images, 0 where it is not known.</summary>
        public int MaximumDeviceDotsPerInch =>
            Device.Kind == PlotDeviceKind.Pdf ? 600
            : Device.IsRaster ? 96
            : 0;

        /// <summary>Gets whether the device writes a file; true for a writer of files, which cannot be turned off.</summary>
        public bool IsPlotToFile
        {
            get => IsFile;
            set
            {
                if (value != IsFile)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }
            }
        }

        /// <summary>Gets whether the device writes files: always for the app's writers, never for a printer.</summary>
        public PlotToFileCapability PlotToFileCapability =>
            IsFile ? PlotToFileCapability.MustPlotToFile : PlotToFileCapability.NoPlotToFile;

        /// <summary>Gets the extension of the device's files, as <c>.pdf</c>; empty where it writes none.</summary>
        public string DefaultFileExtension => Device.Extension;

        /// <summary>Gets the names of the device's sheets.</summary>
        public StringCollection CanonicalMediaNames
        {
            get
            {
                var names = new StringCollection();
                names.AddRange(Device.Sheets.Select(s => s.CanonicalName).ToArray());
                return names;
            }
        }

        /// <summary>Gets a sheet's name in words; empty for a sheet the device has not.</summary>
        /// <param name="canonicalMediaName">The sheet's name.</param>
        /// <returns>The words.</returns>
        public string GetLocalMediaName(string canonicalMediaName) =>
            Device.SheetNamed(canonicalMediaName)?.CanonicalName.Replace('_', ' ') ?? string.Empty;

        /// <summary>Gets a sheet's size and printable area; all nought for a sheet the device has not.</summary>
        /// <param name="canonicalMediaName">The sheet's name.</param>
        /// <returns>The bounds.</returns>
        public MediaBounds GetMediaBounds(string canonicalMediaName) =>
            Device.SheetNamed(canonicalMediaName) is CadPaper sheet
                ? new MediaBounds(
                    new Point2d(sheet.Width, sheet.Height),
                    new Point2d(sheet.MarginLeft, sheet.MarginBottom),
                    new Point2d(sheet.Width - sheet.MarginRight, sheet.Height - sheet.MarginTop)
                )
                : default;

        /// <summary>Reads the sheets again. They are read at each call, so what it asks for is so already.</summary>
        public void RefreshMediaNameList() => _ = Device.Sheets;

        /// <inheritdoc/>
        public override object Clone() => new PlotConfig(Device);
    }

    /// <summary>A device of the list, as AutoCAD's <c>PlotConfigInfo</c>.</summary>
    public sealed class PlotConfigInfo : RXObject, IDisposable
    {
        /// <summary>Makes an empty one.</summary>
        public PlotConfigInfo()
            : base(true) { }

        /// <summary>Gets or sets the device's name.</summary>
        public string DeviceName { get; set; } = string.Empty;

        /// <summary>Gets or sets the kind of device.</summary>
        public DeviceType DeviceType { get; set; } = DeviceType.Uninitialized;

        /// <summary>Gets or sets where the device is described.</summary>
        public string FullPath { get; set; } = string.Empty;

        /// <inheritdoc/>
        public override object Clone() =>
            new PlotConfigInfo
            {
                DeviceName = DeviceName,
                DeviceType = DeviceType,
                FullPath = FullPath,
            };
    }

    /// <summary>The devices, as AutoCAD's <c>PlotConfigInfoCollection</c>.</summary>
    public sealed class PlotConfigInfoCollection : DisposableWrapper, ICollection
    {
        private readonly PlotConfigInfo[] _items;

        internal PlotConfigInfoCollection(PlotConfigInfo[] items) => _items = items;

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Length;

        /// <summary>Gets the device at a place.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The device.</returns>
        public PlotConfigInfo this[int index] => _items[index];

        /// <summary>Copies the devices into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where to begin.</param>
        public void CopyTo(PlotConfigInfo[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Gets what walks the devices.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        void ICollection.CopyTo(Array array, int index) => _items.CopyTo(array, index);

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => _items;
    }

    /// <summary>The plot devices and plot style tables, as AutoCAD's <c>PlotConfigManager</c>.</summary>
    public sealed class PlotConfigManager
    {
        private static PlotConfig _current;

        private PlotConfigManager() { }

        /// <summary>Gets the devices: None, the printers of Windows, then the PDF, PNG and JPG writers.</summary>
        public static PlotConfigInfoCollection Devices =>
            new PlotConfigInfoCollection(
                PlotDevices
                    .All()
                    .Select(d => new PlotConfigInfo
                    {
                        DeviceName = d.Name,
                        DeviceType = d.Kind is PlotDeviceKind.None or PlotDeviceKind.Printer
                            ? DeviceType.SystemPrinter
                            : DeviceType.PC3File,
                        FullPath = d.Name,
                    })
                    .ToArray()
            );

        /// <summary>Gets the device set last; eNullPtr where none was.</summary>
        public static PlotConfig CurrentConfig => _current ?? throw new Exception(ErrorStatus.NullPtr);

        /// <summary>Makes a device the current one.</summary>
        /// <param name="deviceName">The device; eDeviceNotFound where there is none of the name.</param>
        /// <returns>The device.</returns>
        public static PlotConfig SetCurrentConfig(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName))
            {
                throw new Exception(ErrorStatus.NullPtr);
            }

            return _current = new PlotConfig(
                PlotDevices.Named(deviceName) ?? throw new Exception(ErrorStatus.DeviceNotFound)
            );
        }

        /// <summary>Gets the colour-dependent plot style tables.</summary>
        public static StringCollection ColorDependentPlotStyles => Styles(false);

        /// <summary>Gets the named plot style tables.</summary>
        public static StringCollection NamedPlotStyles => Styles(true);

        private static StringCollection Styles(bool named)
        {
            var names = new StringCollection();
            names.AddRange(CadPlotStyleFolder.Names(null, named).ToArray());
            return names;
        }

        /// <summary>Reads the lists again. They are read at each call, so what it asks for is so already.</summary>
        /// <param name="refreshCode">What to read.</param>
        public static void RefreshList(RefreshCode refreshCode) => _ = refreshCode;

        /// <summary>Gets AutoCAD's name of a usual device.</summary>
        /// <param name="config">Which.</param>
        /// <returns>The name.</returns>
        public static string get_StdConfigNames(StdConfiguration config) =>
            config switch
            {
                StdConfiguration.NoneDevice => PlotDevices.None,
                StdConfiguration.DefaultWindowsSysPrinter => "Default Windows System Printer.pc3",
                StdConfiguration.Dwf6ePlot => "DWF6 ePlot.pc3",
                StdConfiguration.DwfEplotOptForPlotting => "DWF ePlot (optimized for plotting).pc3",
                StdConfiguration.DwfEplotOptForViewing => "DWF eView (optimized for viewing).pc3",
                StdConfiguration.PublishToWebDwf => "PublishToWeb DWF.pc3",
                StdConfiguration.PublishToWebJpg => PlotDevices.Jpg,
                StdConfiguration.PublishToWebPng => PlotDevices.Png,
                StdConfiguration.DWFxePlot => "DWFx ePlot (XPS Compatible).pc3",
                StdConfiguration.PublishToWebDWFx => "PublishToWeb DWFx.pc3",
                _ => throw new Exception(ErrorStatus.InvalidInput),
            };
    }
}
