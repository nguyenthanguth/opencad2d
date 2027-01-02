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
    public sealed class WindowsPlotPrinter : IPlotPrinter, IPlotPrinterPort, IPlotPaperKeeper
    {
        private const double MillimetresPerUnit = 25.4 / 96.0;

        private static readonly PlotPaperCache PaperCache = new PlotPaperCache();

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
        /// <remarks>The sheets kept of a printer that is no longer in the list are forgotten here.</remarks>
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
            PaperCache.Keep(printers.Select(p => p.Name));
            return printers;
        }

        /// <summary>
        /// Forgets the sheets kept of every printer, so that each driver is asked again when its sheets are next wanted. A
        /// printer taken out of Windows, or moved to another port, is forgotten without this, and the one picked in the Plot
        /// dialog by <see cref="IPlotPaperKeeper.ForgetPapers"/>.
        /// </summary>
        internal static void RefreshPapers() => PaperCache.Clear();

        /// <summary>
        /// Forgets the sheets kept of this printer alone, so that its driver is asked again when they are next wanted: the Plot
        /// and Page Setup dialogs do it when the printer is picked.
        /// </summary>
        void IPlotPaperKeeper.ForgetPapers() => PaperCache.Forget(_fullName);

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
        /// <remarks>
        /// The driver is asked once for each printer while the program runs, a sheet at a time, which takes 0.51 seconds for
        /// "Microsoft Print to PDF"; later calls give the list kept until the printer is
        /// picked again in a dialog (see <see cref="IPlotPaperKeeper.ForgetPapers"/>).
        /// </remarks>
        public IReadOnlyList<CadPaper> GetPapers() => PaperCache.Get(_fullName, _port, ReadPapers);

        /// <summary>Asks the driver for the sheets; null where it cannot say.</summary>
        private IReadOnlyList<CadPaper> ReadPapers()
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
                return null;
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
                    PrintTicket ticket = TicketFor(queue, job.Paper, job.SheetWidth > job.SheetHeight, job.Copies);
                    var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = ticket };

                    // The dialog is not shown: it is WPF's way to send a visual to a queue under a job name.
                    dialog.PrintVisual(job.Page, job.Title);
                }
            }
            catch (PrintSystemException exception)
            {
                throw new InvalidOperationException(
                    CadTexts.Format(
                        "ui.windows-plot-printer.the-printer-did-not-take-the",
                        _fullName,
                        exception.Message
                    ),
                    exception
                );
            }
        }

        /// <summary>The print ticket a plot is sent with: the paper, the turn and the copies, validated by the driver of the queue.</summary>
        /// <param name="queue">The queue the plot goes to.</param>
        /// <param name="paper">The sheet of the printer's list the plot is printed on.</param>
        /// <param name="landscape">Whether the sheet lies wider than it is high.</param>
        /// <param name="copies">The number of copies.</param>
        internal static PrintTicket TicketFor(PrintQueue queue, CadPaper paper, bool landscape, int copies)
        {
            double width = Math.Min(paper.Width, paper.Height);
            double height = Math.Max(paper.Width, paper.Height);
            PageMediaSizeName? name = null;

            try
            {
                name = NamedSize(queue.GetPrintCapabilities().PageMediaSizeCapability, width, height);
            }
            catch (Exception exception)
                when (exception is PrintSystemException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug(
                    "WindowsPlotPrinter: no named sheets for " + queue.FullName + ": " + exception.Message
                );
            }

            var wanted = new PrintTicket
            {
                PageMediaSize = name.HasValue
                    ? new PageMediaSize(name.Value, width / MillimetresPerUnit, height / MillimetresPerUnit)
                    : new PageMediaSize(width / MillimetresPerUnit, height / MillimetresPerUnit),
                PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait,
                CopyCount = copies,
            };

            return queue.MergeAndValidatePrintTicket(queue.UserPrintTicket, wanted).ValidatedPrintTicket;
        }

        /// <summary>
        /// The driver's own name for the sheet of this size, when its list has one: a driver that is sent a size with no name
        /// (an A3 as 297 by 420 mm) may take it for the queue's default sheet and print on Letter, and one sent
        /// <c>ISOA3</c> keeps it. The sheets are looked at upright (a size the driver lists on its side, <c>ISOA4Rotated</c>,
        /// is not taken), the sizes agree to half a millimetre, and where several carry the size the name that comes first in
        /// ordinal order wins.
        /// </summary>
        /// <param name="sizes">The sheets the driver lists.</param>
        /// <param name="width">The short side of the sheet in millimetres.</param>
        /// <param name="height">The long side of the sheet in millimetres.</param>
        /// <returns>The name; <see langword="null"/> where no named sheet of the list has this size.</returns>
        internal static PageMediaSizeName? NamedSize(IEnumerable<PageMediaSize> sizes, double width, double height)
        {
            PageMediaSizeName? best = null;

            foreach (PageMediaSize size in sizes)
            {
                if (
                    !size.PageMediaSizeName.HasValue
                    || size.PageMediaSizeName.Value == PageMediaSizeName.Unknown
                    || !size.Width.HasValue
                    || !size.Height.HasValue
                    || size.Width.Value > size.Height.Value
                    || Math.Abs(Mm(size.Width.Value) - width) >= 0.5
                    || Math.Abs(Mm(size.Height.Value) - height) >= 0.5
                )
                {
                    continue;
                }

                if (
                    !best.HasValue
                    || string.CompareOrdinal(size.PageMediaSizeName.Value.ToString(), best.Value.ToString()) < 0
                )
                {
                    best = size.PageMediaSizeName;
                }
            }

            return best;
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
                    ?? throw new InvalidOperationException(
                        CadTexts.Format("ui.windows-plot-printer.the-printer-is-no-longer-there", _fullName)
                    );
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
        /// Windows print drivers report the imageable area in the ticket's orientation (matching <paramref name="width"/>
        /// and <paramref name="height"/>), so one formula applies to both portrait and landscape sheets.
        /// </summary>
        internal static CadPaper BuildPaper(
            string name,
            double width,
            double height,
            double originWidthUnits,
            double originHeightUnits,
            double extentWidthUnits,
            double extentHeightUnits
        )
        {
            double left = Math.Max(0.0, originWidthUnits * MillimetresPerUnit);
            double top = Math.Max(0.0, originHeightUnits * MillimetresPerUnit);
            double right = Math.Max(0.0, width - left - (extentWidthUnits * MillimetresPerUnit));
            double bottom = Math.Max(0.0, height - top - (extentHeightUnits * MillimetresPerUnit));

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
                return "Custom " // not translated: a paper size's name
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
