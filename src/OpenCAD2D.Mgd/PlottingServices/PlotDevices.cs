using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.PlottingServices
{
    internal enum PlotDeviceKind
    {
        None,
        Pdf,
        Png,
        Jpg,
        Printer,
    }

    // One device as a tool names it: AutoCAD's names for the app's three writers, the names of Windows for its printers.
    internal sealed class PlotDevice
    {
        private readonly CadPlotPrinter _printer;

        internal PlotDevice(string name, PlotDeviceKind kind, CadPlotPrinter printer = null)
        {
            Name = name;
            Kind = kind;
            _printer = printer;
        }

        internal string Name { get; }

        internal PlotDeviceKind Kind { get; }

        internal bool IsRaster => Kind is PlotDeviceKind.Png or PlotDeviceKind.Jpg;

        internal string Extension =>
            Kind switch
            {
                PlotDeviceKind.Pdf => ".pdf",
                PlotDeviceKind.Png => ".png",
                PlotDeviceKind.Jpg => ".jpg",
                _ => string.Empty,
            };

        internal IReadOnlyList<CadPaper> Sheets =>
            Kind switch
            {
                PlotDeviceKind.None => Array.Empty<CadPaper>(),
                PlotDeviceKind.Pdf => CadPaper.Standard,
                PlotDeviceKind.Printer => _printer.Papers(),
                _ => CadPaper.PixelSizes,
            };

        internal CadPaper SheetNamed(string name) =>
            Sheets.FirstOrDefault(p => string.Equals(p.CanonicalName, name, StringComparison.OrdinalIgnoreCase));
    }

    // The devices there are, read at each call.
    internal static class PlotDevices
    {
        internal const string None = "None";
        internal const string Pdf = "DWG To PDF.pc3";
        internal const string Png = "PublishToWeb PNG.pc3";
        internal const string Jpg = "PublishToWeb JPG.pc3";

        // The printers of Windows the window has; none where there is no window.
        private static List<CadPlotPrinter> Printers()
        {
            var printers = new List<CadPlotPrinter>();
            CadCommandSession session = HostApplicationServices.Here();

            if (session != null)
            {
                Database.Of(session.Document).OnOwner(() => session.Ask("PLOTPRINTERS", session.Document, printers));
            }

            return printers;
        }

        // None, the printers of Windows, then the app's own writers: the order of AutoCAD's list, system devices first.
        internal static List<PlotDevice> All()
        {
            var all = new List<PlotDevice> { new PlotDevice(None, PlotDeviceKind.None) };
            all.AddRange(Printers().Select(p => new PlotDevice(p.Name, PlotDeviceKind.Printer, p)));
            all.Add(new PlotDevice(Pdf, PlotDeviceKind.Pdf));
            all.Add(new PlotDevice(Png, PlotDeviceKind.Png));
            all.Add(new PlotDevice(Jpg, PlotDeviceKind.Jpg));
            return all;
        }

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // A device by a name a tool or a drawing gives: a listed one, the app's own name of a writer, or one of AutoCAD's
        // PDF plotters, which are all the PDF one. Null for a name of none of these.
        internal static PlotDevice Named(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (Is(name, Pdf))
            {
                return new PlotDevice(Pdf, PlotDeviceKind.Pdf);
            }

            if (
                Is(name, CadPlotSettings.PdfDevice)
                || (
                    name.StartsWith("AutoCAD PDF (", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".pc3", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                return new PlotDevice(
                    Is(name, CadPlotSettings.PdfDevice) ? CadPlotSettings.PdfDevice : name,
                    PlotDeviceKind.Pdf
                );
            }

            if (Is(name, Png) || Is(name, CadPlotSettings.PngDevice))
            {
                return new PlotDevice(Is(name, Png) ? Png : CadPlotSettings.PngDevice, PlotDeviceKind.Png);
            }

            if (Is(name, Jpg) || Is(name, CadPlotSettings.JpgDevice))
            {
                return new PlotDevice(Is(name, Jpg) ? Jpg : CadPlotSettings.JpgDevice, PlotDeviceKind.Jpg);
            }

            return All().FirstOrDefault(d => Is(d.Name, name));
        }

        // The device a page setup is plotted on, as the app reads it: a name that is no printer of this computer and no
        // writer of the app's, as another program's PC3, is its PDF plotter. Null for none.
        internal static PlotDevice Of(string saved) =>
            string.IsNullOrEmpty(saved) || Is(saved, None) || Is(saved, CadPlotSettings.NoneDevice)
                ? null
                : Named(saved) ?? new PlotDevice(saved, PlotDeviceKind.Pdf);
    }
}
