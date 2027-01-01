using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a publish did: the PDF files written, the sheets printed, the sheets passed over, and one line for each thing that happened, as the command line says them.</summary>
    public sealed class CadPublishResult
    {
        private readonly List<string> _files = new List<string>();
        private readonly List<string> _messages = new List<string>();

        /// <summary>Gets the PDF files written, in the order they were written.</summary>
        public IReadOnlyList<string> Files => _files;

        /// <summary>Gets the lines to tell on the command line, in order: a file written, a sheet printed, a sheet passed over, a file that could not be written.</summary>
        public IReadOnlyList<string> Messages => _messages;

        /// <summary>Gets the number of sheets written to PDF files.</summary>
        public int Written { get; internal set; }

        /// <summary>Gets the number of sheets sent to a printer.</summary>
        public int Printed { get; internal set; }

        /// <summary>Gets the number of sheets passed over or lost to a failure.</summary>
        public int Failed { get; internal set; }

        internal void Say(string message) => _messages.Add(message);

        internal void Wrote(string file) => _files.Add(file);
    }

    /// <summary>Where a publish is: the sheet it is drawing, which of how many, for a progress window.</summary>
    public sealed class CadPublishProgress
    {
        internal CadPublishProgress(int sheet, int count, string name)
        {
            Sheet = sheet;
            Count = count;
            Name = name;
        }

        /// <summary>Gets the place of the sheet being drawn among those to publish, counted from 1.</summary>
        public int Sheet { get; }

        /// <summary>Gets the number of sheets to publish: those the plan does not pass over.</summary>
        public int Count { get; }

        /// <summary>Gets the sheet's name in the list.</summary>
        public string Name { get; }
    }

    /// <summary>
    /// Carries out a publish: the steps of a sheet list (<see cref="CadPublishList.Plan"/>) through the presenter's own
    /// writers. The sheets of a PDF go to <see cref="CadPdfWriter.WritePages(string, IReadOnlyList{CadDocument}, IReadOnlyList{CadPlotJob})"/>,
    /// one file for all of them or a file each, a page the size of its own sheet; a sheet for a printer is drawn as a visual
    /// (<see cref="CadPrintWriter"/>) and handed to the printer, on the sheet of its list nearest the size the page setup asks.
    /// A file or a sheet that fails is told in <see cref="CadPublishResult.Messages"/> and does not stop the sheets after it.
    /// </summary>
    public static class CadPublisher
    {
        /// <summary>
        /// Publishes a sheet list. A list of a drawing open and two layouts, ISO A3 and ISO A1, and a file added with one more
        /// layout is a PDF of three pages of 420 by 297, 841 by 594 and the third's size, when the options say multi-sheet.
        /// </summary>
        /// <param name="list">The sheet list and its options.</param>
        /// <param name="printers">The printers of Windows this computer has, for the sheets whose page setup names one; null for none.</param>
        /// <returns>What was done.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public static CadPublishResult Publish(CadPublishList list, IEnumerable<IPlotPrinter> printers) =>
            Publish(list, printers, null, CancellationToken.None);

        /// <summary>
        /// Publishes a sheet list as <see cref="Publish(CadPublishList, IEnumerable{IPlotPrinter})"/> does, telling the progress
        /// before each sheet is drawn and stopping where cancelled. A cancel stops at the next sheet: the sheets already written
        /// stay, a PDF of several sheets that is not finished is not written, and the report says the publish was canceled. Where
        /// <see cref="CadPublishOptions.CreateBookmarks"/> is on, each PDF carries the outline of AutoCAD's published sheets: a
        /// bookmark <c>Sheets and Views</c> and under it one for each page, named as the sheet is in the list.
        /// </summary>
        /// <param name="list">The sheet list and its options.</param>
        /// <param name="printers">The printers of Windows this computer has, for the sheets whose page setup names one; null for none.</param>
        /// <param name="progress">Told of each sheet before it is drawn; null for none. It is called on the thread that publishes.</param>
        /// <param name="cancel">Asked before each sheet.</param>
        /// <returns>What was done.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public static CadPublishResult Publish(
            CadPublishList list,
            IEnumerable<IPlotPrinter> printers,
            IProgress<CadPublishProgress> progress,
            CancellationToken cancel
        ) => PublishWithDisplays(list, printers, progress, cancel, null);

        /// <summary>
        /// Publishes a sheet list using plain display boxes already captured on the UI thread so a worker thread never
        /// touches session or view state while planning.
        /// </summary>
        internal static CadPublishResult PublishWithDisplays(
            CadPublishList list,
            IEnumerable<IPlotPrinter> printers,
            IProgress<CadPublishProgress> progress,
            CancellationToken cancel,
            IReadOnlyDictionary<CadPublishSheet, DisplayBox> displays
        )
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            List<IPlotPrinter> known = (printers ?? Array.Empty<IPlotPrinter>()).Where(p => p != null).ToList();
            IReadOnlyList<CadPublishStep> steps = list.PlanWithDisplays(known.Select(p => p.Name), displays);
            var result = new CadPublishResult();
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int total = steps.Count(s => s.Skipped == null);
            int done = 0;

            foreach (CadPublishStep step in steps)
            {
                SayMissingStyleTable(step, result);
            }

            using CadPlotListening.Publishing told = CadPlotListening.Publish(list, steps);
            using IDisposable order = list.Ahead(AsPlotted(steps));

            try
            {
                foreach (CadPublishStep step in steps)
                {
                    // A sheet of a file already written is done: a cancel that came with its last page is too late for it.
                    if (step.Skipped == null && step.Printer == null && written.Contains(step.File))
                    {
                        continue;
                    }

                    cancel.ThrowIfCancellationRequested();

                    if (step.Skipped != null)
                    {
                        result.Failed++;
                        // A reason that is a sentence keeps its full stop, and with it its source.
                        result.Say(
                            step.Skipped.EndsWith(".", StringComparison.Ordinal)
                                ? CadTexts.Format("ui.publisher.not-published-2", step.Sheet.Name, step.Skipped)
                                : CadTexts.Format("ui.publisher.not-published", step.Sheet.Name, step.Skipped)
                        );
                    }
                    else if (step.Printer != null)
                    {
                        progress?.Report(new CadPublishProgress(done + 1, total, step.Sheet.Name));
                        list.Reached(step.Sheet);
                        Print(list, step, known, result);
                        done++;
                    }
                    else
                    {
                        written.Add(step.File);
                        List<CadPublishStep> pages = steps
                            .Where(s => s.File != null && SameFile(s.File, step.File))
                            .ToList();
                        int before = done;
                        list.Reached(pages[0].Sheet);
                        WritePdf(list, step.File, pages, result, i =>
                        {
                            list.Reached(pages[i].Sheet);
                            cancel.ThrowIfCancellationRequested();
                            progress?.Report(new CadPublishProgress(before + i + 1, total, pages[i].Sheet.Name));
                        });
                        done += pages.Count;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                result.Say(CadTexts.Get("ui.publisher.the-publishing-operation-was-canceled"));
                return result;
            }

            string published = CadTexts.Plural("ui.publisher.sheets", result.Written + result.Printed);
            result.Say(
                result.Failed == 0
                    ? CadTexts.Format("ui.publisher.publish-complete", published)
                    : CadTexts.Format(
                        "ui.publisher.publish-complete-not-published",
                        published,
                        CadTexts.Plural("ui.publisher.sheets", result.Failed)
                    )
            );

            if (told != null)
            {
                told.Files = result.Files;
                told.Failed = result.Written + result.Printed == 0;
            }

            return result;
        }

        /// <summary>The sheets in the order they are drawn: all the pages of a PDF where its first one stands.</summary>
        private static IEnumerable<CadPublishSheet> AsPlotted(IReadOnlyList<CadPublishStep> steps)
        {
            ILookup<string, CadPublishStep> files = steps
                .Where(s => s.Skipped == null && s.Printer == null)
                .ToLookup(s => s.File, StringComparer.OrdinalIgnoreCase);
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadPublishStep step in steps.Where(s => s.Skipped == null))
            {
                if (step.Printer != null)
                {
                    yield return step.Sheet;
                }
                else if (written.Add(step.File))
                {
                    foreach (CadPublishStep page in files[step.File])
                    {
                        yield return page.Sheet;
                    }
                }
            }
        }

        /// <summary>
        /// Says on the command line that the plot style table a sheet's page setup names is not in the plot style folder of its
        /// drawing nor one the presenter makes, as AutoCAD reports a table it cannot find; the sheet is plotted all the same.
        /// </summary>
        private static void SayMissingStyleTable(CadPublishStep step, CadPublishResult result)
        {
            if (step.Skipped != null || !step.Sheet.HasDrawing || step.Settings == null)
            {
                return;
            }

            string name = step.Settings.EffectiveStyleSheet.Trim();

            if (name.Length == 0)
            {
                return;
            }

            // Where the table is looked for is all that is asked of the drawing: one let go is not read again for it.
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(
                step.Sheet.Held ?? step.Sheet.Source.StandIn(),
                name
            );

            if (resolver.Warning != null)
            {
                result.Say(CadTexts.Join(step.Sheet.Name, ": ", resolver.Warning));
            }
            else if (resolver.Sheet == null)
            {
                result.Say(CadTexts.Format("ui.publisher.incompatible-or-missing-plot-style", step.Sheet.Name, name));
            }
        }

        private static bool SameFile(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static void WritePdf(
            CadPublishList list,
            string file,
            List<CadPublishStep> pages,
            CadPublishResult result,
            Action<int> beforePage
        )
        {
            try
            {
                string folder = Path.GetDirectoryName(file);

                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                CadPdfWriter.WritePublished(
                    file,
                    pages,
                    list.Options.CreateBookmarks ? Bookmarks(pages) : null,
                    beforePage
                );
                result.Written += pages.Count;
                result.Wrote(file);
                result.Say(
                    CadTexts.Format(
                        "ui.publisher.published-to",
                        CadTexts.Plural("ui.publisher.sheets", pages.Count),
                        file
                    )
                );
            }
            catch (Exception exception) when (IsPublishFailure(exception))
            {
                GeometryHelperLog.Warn("CadPublisher: " + file + " was not written.", exception);
                result.Failed += pages.Count;
                result.Say(CadTexts.Format("ui.publisher.was-not-written", file, exception.Message));
            }
        }

        /// <summary>
        /// The outline AutoCAD writes for published sheets: one bookmark, <c>Sheets and Views</c>, going nowhere, and under it a
        /// bookmark for each page, named as its sheet is in the list.
        /// </summary>
        private static List<CadPdfBookmark> Bookmarks(List<CadPublishStep> pages)
        {
            var root = new CadPdfBookmark("Sheets and Views", -1); // not translated: written into the PDF

            for (int i = 0; i < pages.Count; i++)
            {
                root.Children.Add(new CadPdfBookmark(pages[i].Sheet.Name, i));
            }

            return new List<CadPdfBookmark> { root };
        }

        private static void Print(
            CadPublishList list,
            CadPublishStep step,
            List<IPlotPrinter> printers,
            CadPublishResult result
        )
        {
            CadPublishSheet sheet = step.Sheet;

            try
            {
                IPlotPrinter printer = printers.First(p =>
                    string.Equals(p.Name, step.Printer, StringComparison.OrdinalIgnoreCase)
                );
                CadDocument document = sheet.Document;
                CadSpace space = sheet.Space;

                if (document == null || space == null)
                {
                    throw new IOException(CadTexts.Format("ui.publisher.could-not-be-read-again", sheet.DrawingFile));
                }

                IReadOnlyList<CadPaper> papers = printer.GetPapers();
                step.Settings.Paper = PlotDialogViewModel.ClosestPaper(
                    papers == null || papers.Count == 0 ? CadPaper.Standard : papers,
                    step.Settings.Paper.IsPixels ? CadPaper.Default : step.Settings.Paper
                );
                DrawingVisual visual = CadPrintWriter.CreatePage(
                    document,
                    space,
                    step.Settings,
                    step.Display,
                    out CadPlotPage page
                );
                int copies = list.Options.Copies;

                // A sheet printed is a plot of its own, as the sheets written to files are: the tools hear of it.
                using (
                    CadPlotListening.Told told = CadPlotListening.File(
                        new[] { document },
                        new[] { new CadPlotJob(space, step.Settings, step.Display, null) { Step = step } },
                        string.Empty
                    )
                )
                {
                    told?.Page(0);
                    printer.Print(
                        new PlotPrintJob(
                            sheet.Name,
                            step.Settings.Paper,
                            page.SheetWidth,
                            page.SheetHeight,
                            copies,
                            visual
                        )
                    );

                    if (told != null)
                    {
                        told.Written = true;
                    }
                }

                result.Printed++;
                result.Say(
                    copies == 1
                        ? CadTexts.Format("ui.publisher.printed-on", sheet.Name, printer.Name)
                        : CadTexts.Format(
                            "ui.publisher.printed-on-copies",
                            sheet.Name,
                            printer.Name,
                            CadTexts.Plural("ui.publisher.copies", copies)
                        )
                );
            }
            catch (Exception exception) when (IsPublishFailure(exception))
            {
                GeometryHelperLog.Warn("CadPublisher: " + sheet.Name + " was not printed.", exception);
                result.Failed++;
                result.Say(CadTexts.Format("ui.publisher.was-not-printed", sheet.Name, exception.Message));
            }
        }

        private static bool IsPublishFailure(Exception exception) =>
            exception is InvalidOperationException
            || exception is IOException
            || exception is UnauthorizedAccessException
            || exception is ArgumentException
            || exception is NotSupportedException;
    }
}
