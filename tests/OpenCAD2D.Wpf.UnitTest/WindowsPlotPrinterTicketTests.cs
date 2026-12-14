using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Marks a test that asks the local print drivers to validate a print ticket: nothing is printed and no dialog is shown.
    /// It is skipped, with the reason, on a computer with no print queue that lists an A3 sheet (a build server).
    /// </summary>
    internal sealed class LocalPrintDriverFactAttribute : FactAttribute
    {
        public LocalPrintDriverFactAttribute()
        {
            if (!WindowsPlotPrinterTicketTests.Queues(210.0, 297.0).Any())
            {
                Skip = "No print queue of this computer lists an A4 sheet, so there is no driver to validate a ticket.";
            }
        }
    }

    /// <summary>
    /// The paper of a plot reaches the driver by name: an unnamed size is turned into the queue's default sheet by drivers
    /// such as Microsoft Print to PDF. The tests validate the ticket through the print queues of the computer and print nothing.
    /// </summary>
    public sealed class WindowsPlotPrinterTicketTests
    {
        private const double MillimetresPerUnit = 25.4 / 96.0;

        /// <summary>The names of the local queues whose driver lists a sheet of this size (in either turn), by name.</summary>
        internal static IReadOnlyList<string> Queues(double width, double height)
        {
            var found = new List<string>();

            try
            {
                using (var server = new LocalPrintServer())
                {
                    foreach (
                        PrintQueue queue in server.GetPrintQueues(
                            new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }
                        )
                    )
                    {
                        using (queue)
                        {
                            try
                            {
                                if (Lists(queue, width, height))
                                {
                                    found.Add(queue.FullName);
                                }
                            }
                            catch (PrintSystemException)
                            {
                                // A queue that will not say what it lists is left out.
                            }
                        }
                    }
                }
            }
            catch (PrintSystemException)
            {
                // No spooler: nothing to validate against.
            }

            found.Sort(StringComparer.Ordinal);
            return found;
        }

        private static bool Lists(PrintQueue queue, double width, double height) =>
            queue
                .GetPrintCapabilities()
                .PageMediaSizeCapability.Any(size =>
                    size.PageMediaSizeName.HasValue
                    && size.Width.HasValue
                    && size.Height.HasValue
                    && Math.Abs(Math.Min(size.Width.Value, size.Height.Value) * MillimetresPerUnit - width) < 0.5
                    && Math.Abs(Math.Max(size.Width.Value, size.Height.Value) * MillimetresPerUnit - height) < 0.5
                );

        private static PageMediaSize Sheet(PageMediaSizeName name, double width, double height) =>
            new PageMediaSize(name, width / MillimetresPerUnit, height / MillimetresPerUnit);

        [Fact]
        public void The_name_of_a_listed_sheet_is_found_from_its_size_and_a_size_not_listed_has_none()
        {
            var listed = new[]
            {
                Sheet(PageMediaSizeName.NorthAmericaLetter, 215.9, 279.4),
                new PageMediaSize(297.0 / MillimetresPerUnit, 420.0 / MillimetresPerUnit),
                Sheet(PageMediaSizeName.ISOA3, 297.0, 420.0),
                Sheet(PageMediaSizeName.ISOA4Rotated, 297.0, 210.0),
            };

            Assert.Equal(PageMediaSizeName.ISOA3, WindowsPlotPrinter.NamedSize(listed, 297.0, 420.0));
            Assert.Equal(PageMediaSizeName.ISOA3, WindowsPlotPrinter.NamedSize(listed, 296.8, 420.3));
            Assert.Null(WindowsPlotPrinter.NamedSize(listed, 210.0, 297.0));
            Assert.Null(WindowsPlotPrinter.NamedSize(listed, 300.0, 420.0));
        }

        [Fact]
        public void Two_names_for_one_size_give_the_first_in_ordinal_order_whatever_the_order_of_the_list()
        {
            var a = Sheet(PageMediaSizeName.ISOA4, 210.0, 297.0);
            var b = Sheet(PageMediaSizeName.ISOA4Extra, 210.0, 297.0);

            Assert.Equal(PageMediaSizeName.ISOA4, WindowsPlotPrinter.NamedSize(new[] { a, b }, 210.0, 297.0));
            Assert.Equal(PageMediaSizeName.ISOA4, WindowsPlotPrinter.NamedSize(new[] { b, a }, 210.0, 297.0));
        }

        [LocalPrintDriverFact]
        public void A_plot_on_a_sheet_the_driver_lists_keeps_that_sheet_in_the_validated_ticket()
        {
            var asked = new[]
            {
                (Name: "ISO A4", Width: 210.0, Height: 297.0),
                (Name: "ISO A3", Width: 297.0, Height: 420.0),
                (Name: "ISO A1", Width: 594.0, Height: 841.0),
            };
            int checkedSheets = 0;

            foreach (var sheet in asked)
            {
                foreach (string queueName in Queues(sheet.Width, sheet.Height))
                {
                    using (var server = new LocalPrintServer())
                    using (
                        PrintQueue queue = server
                            .GetPrintQueues(
                                new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }
                            )
                            .First(q => q.FullName == queueName)
                    )
                    {
                        var paper = new CadPaper(sheet.Name, sheet.Width, sheet.Height, 5.0, 5.0, 5.0, 5.0);

                        foreach (bool landscape in new[] { true, false })
                        {
                            PrintTicket ticket = WindowsPlotPrinter.TicketFor(queue, paper, landscape, 1);
                            PageMediaSize size = ticket.PageMediaSize;
                            double low = Math.Min(size.Width.Value, size.Height.Value) * MillimetresPerUnit;
                            double high = Math.Max(size.Width.Value, size.Height.Value) * MillimetresPerUnit;

                            Assert.True(
                                Math.Abs(low - sheet.Width) < 1.0 && Math.Abs(high - sheet.Height) < 1.0,
                                queueName
                                    + " turned "
                                    + sheet.Name
                                    + " into "
                                    + size.PageMediaSizeName
                                    + " "
                                    + low.ToString("0.#")
                                    + " x "
                                    + high.ToString("0.#")
                            );
                            Assert.Equal(
                                landscape ? PageOrientation.Landscape : PageOrientation.Portrait,
                                ticket.PageOrientation
                            );
                            checkedSheets++;
                        }
                    }
                }
            }

            Assert.True(checkedSheets > 0);
        }
    }
}
