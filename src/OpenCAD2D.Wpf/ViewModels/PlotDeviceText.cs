using System;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The words that tell what a plotter is, where it writes and what it does, shared by the Plot dialog's Printer/plotter box
    /// and the details of a page setup in the Page Setup Manager and Import Page Setups.
    /// </summary>
    internal static class PlotDeviceText
    {
        /// <summary>What a plotter is: "OpenCAD2D PDF · vector, built in", "Office printer · printer of Windows".</summary>
        internal static string Plotter(string device, bool isRaster, bool isPrinter) =>
            CadTexts.Join(
                device,
                " · ",
                isPrinter ? CadTexts.Get("ui.plot-device-text.printer-of-windows")
                    : isRaster ? CadTexts.Get("ui.plot-device-text.raster-built-in")
                    : CadTexts.Get("ui.plot-device-text.vector-built-in")
            );

        /// <summary>
        /// Where a plotter writes: File for the built-in ones; for a printer of Windows its port or share where it says
        /// (<c>USB001</c>, <c>\\office-srv\Office printer</c>), else Printer, or Network printer when it is on the network.
        /// </summary>
        internal static string Where(IPlotPrinter printer)
        {
            if (printer == null)
            {
                return CadTexts.Get("ui.plot-device-text.file");
            }

            string port = (printer as IPlotPrinterPort)?.Port;
            return string.IsNullOrWhiteSpace(port)
                ? (
                    printer.IsNetwork
                        ? CadTexts.Get("ui.plot-device-text.network-printer")
                        : CadTexts.Get("ui.plot-device-text.printer")
                )
                : port.Trim();
        }

        /// <summary>What a plotter does, in a sentence.</summary>
        internal static string Description(string device, bool isPrinter) =>
            isPrinter ? CadTexts.Get("ui.plot-device-text.prints-on-paper-through-windows-drawn")
            : string.Equals(device, CadPlotSettings.PngDevice, StringComparison.OrdinalIgnoreCase)
                ? CadTexts.Get("ui.plot-device-text.writes-a-png-image-lossless-one")
            : string.Equals(device, CadPlotSettings.JpgDevice, StringComparison.OrdinalIgnoreCase)
                ? CadTexts.Get("ui.plot-device-text.writes-a-jpeg-image-quality-90")
            : CadTexts.Get("ui.plot-device-text.writes-a-pdf-one-page-per");

        /// <summary>
        /// The hint after a printer's name in the Printer/plotter list: "Windows · network" for one on the network,
        /// "Windows · USB" for one on a USB port, else "Windows".
        /// </summary>
        internal static string Hint(IPlotPrinter printer)
        {
            if (printer.IsNetwork)
            {
                return CadTexts.Get("ui.plot-device-text.windows-network");
            }

            string port = (printer as IPlotPrinterPort)?.Port ?? string.Empty;
            return port.TrimStart().StartsWith("USB", StringComparison.OrdinalIgnoreCase)
                ? CadTexts.Get("ui.plot-device-text.windows-usb")
                : CadTexts.Get("ui.plot-device-text.windows");
        }
    }
}
