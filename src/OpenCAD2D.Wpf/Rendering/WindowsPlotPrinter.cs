using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Printing;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A printer of Windows, printed to through WPF's print queues: the sheets it lists come from its capabilities, each with
    /// the margins of its imageable area, and a page goes to it as a visual with a print ticket of the paper, the turn and the
    /// copies, validated by the driver. Nothing here is run by a test, which gives <see cref="IPlotPrinter"/> a queue that
    /// prints nothing.
    /// </summary>
    public sealed class WindowsPlotPrinter : IPlotPrinter, IPlotPrinterPort
    {
        private const double MillimetresPerUnit = 25.4 / 96.0;

        private readonly string _fullName;
        private readonly string _port;

        private WindowsPlotPrinter(string fullName, string port)
        {
            _fullName = fullName;
            _port = port ?? string.Empty;
        }

        /// <inheritdoc/>
        public string Name => _fullName;

        /// <inheritdoc/>
        public bool IsNetwork => _fullName.StartsWith(@"\\", StringComparison.Ordinal);

        /// <inheritdoc/>
        public string Port => IsNetwork ? _fullName : _port;

        /// <summary>
        /// Lists the printers of Windows, local ones and those connected over the network, by name in ordinal order, letters of
        /// either case the same, as the print spooler gives them.
        /// </summary>
        /// <returns>The printers; empty where the spooler is not there or lists none.</returns>
        public static IReadOnlyList<IPlotPrinter> Installed()
        {
            var printers = new List<IPlotPrinter>();

            try
            {
                using (var server = new LocalPrintServer())
                {
                    foreach (PrintQueue queue in server.GetPrintQueues(Kinds))
                    {
                        using (queue)
                        {
                            printers.Add(new WindowsPlotPrinter(queue.FullName, PortOf(queue)));
                        }
                    }
                }
            }
            catch (PrintSystemException exception)
            {
                GeometryHelperLog.Warn("WindowsPlotPrinter: the printers of Windows could not be listed.", exception);
            }

            printers.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Name, b.Name);
                }
            );
            return printers;
        }

        /// <summary>The port a queue prints to, as the spooler names it (<c>USB001</c>); empty where it will not say.</summary>
        private static string PortOf(PrintQueue queue)
        {
            try
            {
                return queue.QueuePort?.Name ?? string.Empty;
            }
            catch (PrintSystemException exception)
            {
                GeometryHelperLog.Debug("WindowsPlotPrinter: no port for " + queue.FullName + ": " + exception.Message);
                return string.Empty;
            }
        }

        private static readonly EnumeratedPrintQueueTypes[] Kinds =
        {
            EnumeratedPrintQueueTypes.Local,
            EnumeratedPrintQueueTypes.Connections,
        };

        /// <inheritdoc/>
        public IReadOnlyList<CadPaper> GetPapers()
        {
            var papers = new List<CadPaper>();

            try
            {
                using (PrintQueue queue = Open())
                {
                    var sizes = new List<PageMediaSize>();

                    foreach (PageMediaSize size in queue.GetPrintCapabilities().PageMediaSizeCapability)
                    {
                        if (size.Width.HasValue && size.Height.HasValue && size.Width > 0.0 && size.Height > 0.0)
                        {
                            sizes.Add(size);
                        }
                    }

                    foreach (PageMediaSize size in sizes)
                    {
                        double width = Mm(size.Width.Value);
                        double height = Mm(size.Height.Value);

                        // A sheet named on its side (ISOA4Rotated) is the upright one turned: the list keeps the upright one.
                        if (
                            width > height
                            && sizes.Exists(other =>
                                !ReferenceEquals(other, size)
                                && Math.Abs(Mm(other.Width.Value) - height) < 0.5
                                && Math.Abs(Mm(other.Height.Value) - width) < 0.5
                            )
                        )
                        {
                            continue;
                        }

                        string name = NameOf(size, width, height);
                        CadPaper paper = PaperOf(queue, size, name, width, height);

                        if (paper != null && !papers.Exists(p => p.IsSameAs(paper)))
                        {
                            papers.Add(paper);
                        }
                    }
                }
            }
            catch (Exception exception)
                when (exception is PrintSystemException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Warn(
                    "WindowsPlotPrinter: the sheets of " + _fullName + " could not be listed.",
                    exception
                );
            }

            return papers;
        }

        /// <inheritdoc/>
        public void Print(PlotPrintJob job)
        {
            if (job == null)
            {
                throw new ArgumentNullException(nameof(job));
            }

            try
            {
                using (PrintQueue queue = Open())
                {
                    var wanted = new PrintTicket
                    {
                        PageMediaSize = new PageMediaSize(
                            Math.Min(job.Paper.Width, job.Paper.Height) / MillimetresPerUnit,
                            Math.Max(job.Paper.Width, job.Paper.Height) / MillimetresPerUnit
                        ),
                        PageOrientation =
                            job.SheetWidth > job.SheetHeight ? PageOrientation.Landscape : PageOrientation.Portrait,
                        CopyCount = job.Copies,
                    };
                    PrintTicket ticket = queue
                        .MergeAndValidatePrintTicket(queue.UserPrintTicket, wanted)
                        .ValidatedPrintTicket;
                    var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = ticket };

                    // The dialog is not shown: it is WPF's way to send a visual to a queue under a job name.
                    dialog.PrintVisual(job.Page, job.Title);
                }
            }
            catch (PrintSystemException exception)
            {
                throw new InvalidOperationException(
                    "The printer " + _fullName + " did not take the plot: " + exception.Message,
                    exception
                );
            }
        }

        /// <summary>The queue of this printer, found among the local and connected ones by its name.</summary>
        private PrintQueue Open()
        {
            using (var server = new LocalPrintServer())
            {
                PrintQueue found = null;

                foreach (PrintQueue queue in server.GetPrintQueues(Kinds))
                {
                    if (found == null && string.Equals(queue.FullName, _fullName, StringComparison.OrdinalIgnoreCase))
                    {
                        found = queue;
                    }
                    else
                    {
                        queue.Dispose();
                    }
                }

                return found
                    ?? throw new InvalidOperationException("The printer " + _fullName + " is no longer there.");
            }
        }

        /// <summary>A sheet with the margins of the imageable area the driver gives for it; the margins of 5 where it gives none.</summary>
        private static CadPaper PaperOf(PrintQueue queue, PageMediaSize size, string name, double width, double height)
        {
            try
            {
                PrintTicket ticket = PaperTicket(size, width, height);
                PageImageableArea area = queue.GetPrintCapabilities(ticket).PageImageableArea;

                if (area != null && area.ExtentWidth > 0.0 && area.ExtentHeight > 0.0)
                {
                    return BuildPaper(
                        name,
                        width,
                        height,
                        ticket.PageOrientation == PageOrientation.Landscape,
                        area.OriginWidth,
                        area.OriginHeight,
                        area.ExtentWidth,
                        area.ExtentHeight
                    );
                }
            }
            catch (PrintSystemException exception)
            {
                GeometryHelperLog.Debug("WindowsPlotPrinter: no margins for " + name + ": " + exception.Message);
            }

            return FallbackPaper(name, width, height);
        }

        /// <summary>
        /// Computes a <see cref="CadPaper"/> from a driver's <see cref="PageImageableArea"/> in 1/96-inch units.
        /// When <paramref name="landscapeTicket"/> is true, the driver reports the imageable area in the 90-degree-rotated
        /// media frame (<paramref name="height"/> × <paramref name="width"/>), so margins are measured against that rotated
        /// frame and mapped back to the sheet's (<paramref name="width"/> × <paramref name="height"/>) axes.
        /// </summary>
        internal static CadPaper BuildPaper(
            string name,
            double width,
            double height,
            bool landscapeTicket,
            double originWidthUnits,
            double originHeightUnits,
            double extentWidthUnits,
            double extentHeightUnits
        )
        {
            double ox = Math.Max(0.0, originWidthUnits * MillimetresPerUnit);
            double oy = Math.Max(0.0, originHeightUnits * MillimetresPerUnit);
            double ex = extentWidthUnits * MillimetresPerUnit;
            double ey = extentHeightUnits * MillimetresPerUnit;

            double left;
            double top;
            double right;
            double bottom;

            if (landscapeTicket)
            {
                // Rotated frame has width = height and height = width; map its axes back to the wide sheet.
                double rotatedRight = Math.Max(0.0, height - ox - ex);
                double rotatedBottom = Math.Max(0.0, width - oy - ey);
                left = oy;
                right = rotatedBottom;
                top = ox;
                bottom = rotatedRight;
            }
            else
            {
                left = ox;
                top = oy;
                right = Math.Max(0.0, width - left - ex);
                bottom = Math.Max(0.0, height - top - ey);
            }

            try
            {
                return new CadPaper(name, width, height, left, bottom, right, top);
            }
            catch (ArgumentException)
            {
                return FallbackPaper(name, width, height);
            }
        }

        private static CadPaper FallbackPaper(string name, double width, double height) =>
            width > 10.0 && height > 10.0 ? new CadPaper(name, width, height, 5.0, 5.0, 5.0, 5.0) : null;

        /// <summary>Builds a print ticket with explicit orientation matching <paramref name="width"/> and <paramref name="height"/> so a printer whose default preference is Landscape still reports margins for the requested orientation.</summary>
        internal static PrintTicket PaperTicket(PageMediaSize size, double width, double height) =>
            new PrintTicket
            {
                PageMediaSize = size,
                PageOrientation = width > height ? PageOrientation.Landscape : PageOrientation.Portrait,
            };

        /// <summary>Whole units of 1/96 inch to millimetres, to a hundredth.</summary>
        private static double Mm(double units) => Math.Round(units * MillimetresPerUnit, 2);

        /// <summary>
        /// The sheet's name as the list shows it: the driver's own name spaced out and cleaned (<c>ISOA4</c> as "ISO A4",
        /// <c>NorthAmericaLetter</c> as "Letter"); "Custom 210 x 297" where it has none.
        /// </summary>
        private static string NameOf(PageMediaSize size, double width, double height)
        {
            string raw = size.PageMediaSizeName?.ToString() ?? string.Empty;

            if (raw.Length == 0 || raw == "Unknown")
            {
                return "Custom "
                    + width.ToString("0.##", CultureInfo.InvariantCulture)
                    + " x "
                    + height.ToString("0.##", CultureInfo.InvariantCulture);
            }

            if (raw.StartsWith("NorthAmerica", StringComparison.Ordinal))
            {
                raw = raw.Substring("NorthAmerica".Length);
            }

            // ISOA4 as ISO A4, JISB5 as JIS B5, PRC16K as PRC 16K, and a word run into the next as two.
            string name = Regex.Replace(raw, "(?<=[a-z])(?=[A-Z])", " ");
            name = Regex.Replace(name, "^(ISO|JIS|PRC)(?=[A-Z0-9])", "$1 ");

            return name.Replace("  ", " ").Trim();
        }
    }
}
