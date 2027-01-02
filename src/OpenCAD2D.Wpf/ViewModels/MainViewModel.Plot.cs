using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// PLOT (Ctrl+P), PAGESETUP and PREVIEW shown through functions the workspace sets, so that a test drives them with none,
    /// -PLOT's file written by the PDF writer, and a plot printed on a printer of Windows through the queue it is given. With
    /// no dialog to show, PLOT asks -PLOT's prompts on the command line.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>The settings of the last plot or print made, which New Page Setup can start with as &lt;Previous plot&gt;.</summary>
        private CadPlotSettings _previousPlot;

        /// <summary>The plot stamp -PLOTSTAMP sets, shared by the sessions of every drawing, as AutoCAD stamps every plot of the session.</summary>
        private readonly CadPlotStamp _plotStamp = new CadPlotStamp();

        /// <summary>Gets or sets how the workspace shows the Plot dialog: true when OK (or the preview's Plot) was pressed.</summary>
        public Func<PlotDialogViewModel, bool> ShowPlot { get; set; }

        /// <summary>Gets or sets how the workspace shows the plot preview of PREVIEW: true when its Plot was pressed.</summary>
        public Func<PlotPreviewViewModel, bool> ShowPlotPreview { get; set; }

        /// <summary>
        /// Gets or sets how the workspace asks where a plot is written, as AutoCAD's Browse for Plot File: given the folder
        /// offered (null for none) and the file's name, the path chosen, or null where it was cancelled.
        /// </summary>
        public Func<string, string, string> AskPlotFile { get; set; }

        /// <summary>Gets or sets the printers of Windows the Plot dialog lists after the presenter's own plotters, and prints to; null for none.</summary>
        public Func<IEnumerable<IPlotPrinter>> WindowsPrinters { get; set; }

        /// <summary>Gets or sets how the workspace shows the Page Setup Manager, which PAGESETUP opens; null shows the Page Setup dialog on the layout's own page setup instead.</summary>
        public Action<PageSetupManagerViewModel> ShowPageSetupManager { get; set; }

        /// <summary>
        /// PLOT's and PAGESETUP's request: the dialog shown, then the plot written to the file asked for, or the page setup
        /// written to the layout as one undo step. A dialog closed by Window&lt; hands its settings back to the command, which
        /// asks the window's corners and shows it again.
        /// </summary>
        private void OnPlotRequested(object sender, CadUiRequestEventArgs e)
        {
            CadDocument document = e.Document ?? _current?.Document;

            bool isPageSetup = e.Name == "PAGESETUP";

            if (document != null && e.Plot != null && isPageSetup && ShowPageSetupManager != null)
            {
                OpenPageSetupManager(document, e.Plot.Space);
                e.Handled = true;
                return;
            }

            if (document == null || e.Plot == null || ShowPlot == null)
            {
                return;
            }

            var dialog = new PlotDialogViewModel(
                document,
                e.Plot,
                isPageSetup,
                DialogPrinters(e.Plot.Settings),
                _settings.CustomPixelSizes
            );
            UsePlotDefaults(dialog, e.Plot.Settings, sender as CadCommandSession);

            // A size of an image made with Custom… is kept in the settings file, as AutoCAD keeps it in the device's PC3.
            dialog.CustomSizeMade += (s, size) =>
            {
                _settings.NoteCustomPixelSize(size);
                SettingsChanged?.Invoke(this, EventArgs.Empty);
            };
            dialog.SessionStamp = (sender as CadCommandSession)?.PlotStamp ?? _plotStamp;
            dialog.EditPlotStamp = ShowPlotStamp;
            bool ok = ShowPlot(dialog);
            e.Handled = true;

            if (ok && !isPageSetup)
            {
                // "Plot stamp on" is the session's, as AutoCAD keeps it from one plot to the next.
                dialog.SessionStamp.On = dialog.PlotStampOn;
            }

            if (dialog.PicksWindow)
            {
                dialog.HandBack();
                return;
            }

            if (!ok)
            {
                return;
            }

            if (isPageSetup)
            {
                SayRefused(dialog.ApplyToLayout());
                return;
            }

            _previousPlot = dialog.Settings.Clone();

            if (dialog.IsPrinter)
            {
                Printed(sender, dialog);
                return;
            }

            if (!((CadCommandSession)sender).FileDialogs)
            {
                // FILEDIA 0: the command asks the file on the command line, then writes the plot as -PLOT does.
                if (dialog.SaveChangesToLayout)
                {
                    SayRefused(dialog.ApplyToLayout());
                }

                dialog.HandBack(true);
                return;
            }

            string path = AskPlotFile?.Invoke(PlotFolder(dialog), dialog.SuggestedFileName);

            if (path != null)
            {
                Plotted(sender, () => dialog.Plot(path), path);
            }
        }

        /// <summary>PREVIEW's request: the preview of the space's page setup, whose Plot writes it to the file asked for.</summary>
        private void OnPreviewRequested(object sender, CadUiRequestEventArgs e)
        {
            CadDocument document = e.Document ?? _current?.Document;

            if (document == null || e.Plot == null || ShowPlotPreview == null)
            {
                return;
            }

            CadPlotJob job = e.Plot;
            var dialog = new PlotDialogViewModel(document, job, false, DialogPrinters(job.Settings));
            var preview = new PlotPreviewViewModel(document, job.Space, dialog.Settings, job.Display)
            {
                GroundRgb = PlotPreviewGround(),
            };
            e.Handled = true;

            if (preview.Page.IsEmpty)
            {
                ((CadCommandSession)sender).Write(CadTexts.Get("ui.main.nothing-to-plot-the-plot-area"));
                return;
            }

            if (ShowPlotPreview(preview))
            {
                _previousPlot = dialog.Settings.Clone();
                if (dialog.IsPrinter)
                {
                    Printed(sender, dialog);
                    return;
                }

                string path = AskPlotFile?.Invoke(PlotFolder(dialog), dialog.SuggestedFileName);

                if (path != null)
                {
                    Plotted(
                        sender,
                        () => PlotDialogViewModel.Write(path, document, job.Space, dialog.Settings, job.Display),
                        path
                    );
                }
            }
        }

        /// <summary>
        /// -PLOT's request: the plot written to the file it named, by the PDF writer or, for OpenCAD2D PNG and JPG, the
        /// image writer; plots of several layouts (<see cref="CadPlotBook"/>, EXPORTPDF's All layouts) as one PDF of a page each.
        /// </summary>
        private void OnPlotFileRequested(object sender, CadUiRequestEventArgs e)
        {
            CadDocument document = e.Document ?? _current?.Document;
            CadPlotJob job = e.Plot;
            var book = e.Payload as CadPlotBook;
            string file = book?.FileName ?? job?.FileName;

            if (document != null && job != null && file == null && job.Settings.IsPrinter)
            {
                // -PLOT named a printer of Windows: no file, the page goes to the printer as the Plot dialog's OK sends it.
                var dialog = new PlotDialogViewModel(document, job, false, Printers());
                e.Handled = true;

                if (dialog.IsPrinter)
                {
                    Printed(sender, dialog);
                }
                else
                {
                    ((CadCommandSession)sender).Write(
                        CadTexts.Format("ui.main.the-printer-is-no-longer-there", job.Settings.DeviceName)
                    );
                }

                return;
            }

            if (document == null || file == null)
            {
                return;
            }

            e.Handled = true;

            try
            {
                using (StartPlotting((CadCommandSession)sender, file))
                {
                    if (book != null)
                    {
                        SayWarnings((CadCommandSession)sender, CadPdfWriter.WritePages(file, document, book.Pages));
                    }
                    else
                    {
                        CadPlotPage page = PlotDialogViewModel.Write(
                            file,
                            document,
                            job.Space,
                            job.Settings,
                            job.Display
                        );
                        SayWarnings((CadCommandSession)sender, new[] { page });
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (book != null)
                {
                    book.Failed = true;
                }
                else
                {
                    job.Failed = true;
                }

                ((CadCommandSession)sender).Write(CadTexts.Get("cmd.common.cancel"));
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is System.IO.IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                if (book != null)
                {
                    book.Failed = true;
                }
                else
                {
                    job.Failed = true;
                }

                GeometryHelperLog.Warn("MainViewModel: the plot to " + file + " was not written.", exception);
                ((CadCommandSession)sender).Write(
                    CadTexts.Format("ui.main.the-plot-was-not-written", exception.Message)
                );
            }
        }

        /// <summary>
        /// A tool's plot (OpenCAD2D.Mgd): PLOTOUTPUT is given the PDF writer it adds its pages to; PLOTPREVIEW is shown the
        /// preview of its page and answers whether its Plot button was pressed.
        /// </summary>
        private void OnPlotPagesRequested(CadUiRequestEventArgs e)
        {
            if (e.Payload is CadPlotOutputRequest output)
            {
                output.Pages = CadPdfWriter.Open();
                e.Handled = true;
            }
            else if (e.Payload is CadPlotPreviewRequest preview && e.Document != null && ShowPlotPreview != null)
            {
                var shown = new PlotPreviewViewModel(
                    e.Document,
                    preview.Page.Space,
                    preview.Page.Settings,
                    preview.Page.Display
                )
                {
                    GroundRgb = PlotPreviewGround(),
                };
                preview.Plot = !shown.Page.IsEmpty && ShowPlotPreview(shown);
                e.Handled = true;
            }
        }

        /// <summary>
        /// -PLOT's question of the printers of Windows: each is added, by name and with the sheets it lists, to the list the
        /// command gave. None are added where the window has no printers.
        /// </summary>
        private void OnPlotPrintersRequested(CadUiRequestEventArgs e)
        {
            if (!(e.Payload is List<CadPlotPrinter> list))
            {
                return;
            }

            foreach (IPlotPrinter printer in Printers() ?? Array.Empty<IPlotPrinter>())
            {
                IPlotPrinter each = printer;
                list.Add(new CadPlotPrinter(each.Name, () => SheetsOf(each)));
            }

            e.Handled = true;
        }

        /// <summary>The sheets a printer lists; none where it cannot say, which the Plot dialog and -PLOT read as the PDF plotter's.</summary>
        private static IReadOnlyList<CadPaper> SheetsOf(IPlotPrinter printer)
        {
            try
            {
                return printer.GetPapers() ?? Array.Empty<CadPaper>();
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "MainViewModel: the sheets of " + printer.Name + " could not be listed.",
                    exception
                );
                return Array.Empty<CadPaper>();
            }
        }

        // The meter of a plot to a file, which the panel of a long work shows and Esc stops: the plot stopped writes nothing.
        private static CadProgressMeter StartPlotting(CadCommandSession session, string file) =>
            session
                .Progress.Start(CadTexts.Format("ui.main.plotting", System.IO.Path.GetFileName(file)), null, true)
                .MakeCurrent();

        // What the pages of a plot have to say, each thing once: a plot style table whose server did not answer.
        private static void SayWarnings(CadCommandSession session, IEnumerable<CadPlotPage> pages)
        {
            foreach (string warning in pages.Select(p => p?.Warning).Where(w => w != null).Distinct())
            {
                session.Write(warning);
            }
        }

        /// <summary>A plot written, its file named on the command line, or why it was not.</summary>
        private void Plotted(object sender, Func<CadPlotPage> plot, string path)
        {
            var session = (CadCommandSession)sender;

            try
            {
                CadPlotPage page;

                using (StartPlotting(session, path))
                {
                    page = plot();
                }

                session.Write(CadTexts.Format("ui.main.plot-written-to", path));
                SayWarnings(session, new[] { page });
            }
            catch (OperationCanceledException)
            {
                session.Write(CadTexts.Get("cmd.common.cancel"));
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is System.IO.IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Warn("MainViewModel: the plot to " + path + " was not written.", exception);
                session.Write(CadTexts.Format("ui.main.the-plot-was-not-written", exception.Message));
            }
        }

        /// <summary>
        /// A plot printed on the printer the dialog has chosen, and where it went on the command line, or why it was not. A
        /// printer that fails, or a page with nothing on it, is said and not thrown.
        /// </summary>
        private void Printed(object sender, PlotDialogViewModel dialog)
        {
            var session = (CadCommandSession)sender;
            string printer = dialog.Settings.DeviceName;

            try
            {
                using CadPlotListening.Told told = dialog.Listened();
                told?.Page(0);
                dialog.Print();
                session.Write(CadTexts.Format("ui.main.plot-sent-to", printer));

                if (told != null)
                {
                    told.Written = true;
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is System.IO.IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                )
            {
                GeometryHelperLog.Warn("MainViewModel: the plot to " + printer + " was not printed.", exception);
                session.Write(CadTexts.Format("ui.main.the-plot-was-not-printed", exception.Message));
            }
        }

        /// <summary>PAGESETUP's manager, given the printers; a size of an image it made is kept in the settings file. The window gives it its dialogs.</summary>
        private void OpenPageSetupManager(CadDocument document, CadSpace space)
        {
            var manager = new PageSetupManagerViewModel(
                document,
                space,
                DialogPrinters(CadPlotSettings.Read(document, space)),
                _settings.CustomPixelSizes
            );
            manager.CustomSizeMade += (s, size) =>
            {
                _settings.NoteCustomPixelSize(size);
                SettingsChanged?.Invoke(this, EventArgs.Empty);
            };
            manager.Session = _current?.Session;
            manager.PreviousPlot = () => _previousPlot;
            ShowPageSetupManager(manager);
        }

        /// <summary>
        /// The folder a plot to a file is offered in: Options' "Default location for plot to file operations" where it names a
        /// folder that exists, else the drawing's own.
        /// </summary>
        private string PlotFolder(PlotDialogViewModel dialog) =>
            !string.IsNullOrWhiteSpace(_settings.PlotToFileFolder)
            && CadShareProbe.Shared.Answers(_settings.PlotToFileFolder)
            && System.IO.Directory.Exists(_settings.PlotToFileFolder)
                ? _settings.PlotToFileFolder
                : dialog.SuggestedFolder;

        /// <summary>
        /// The plot defaults of Options' Plot and Publish tab: a layout that was never given a plotter opens the dialog on the
        /// default output device where Use as default output device is on and this computer has it, and a printer chosen takes
        /// the device's own paper where PAPERUPDATE is 1.
        /// </summary>
        private void UsePlotDefaults(PlotDialogViewModel dialog, CadPlotSettings layout, CadCommandSession session)
        {
            dialog.PreviewGround = PlotPreviewGround();
            dialog.UsesDevicePaper =
                session != null
                && session.Remembered.TryGetValue(CadCommands.PaperUpdateKey, out double update)
                && update != 0.0;

            if (_settings.UseDefaultPlotDevice && layout != null && layout.HasNoneDevice)
            {
                PlotDeviceRow device = dialog.Devices.FirstOrDefault(d =>
                    d.IsEnabled
                    && string.Equals(d.Name, _settings.DefaultPlotDevice, StringComparison.OrdinalIgnoreCase)
                );

                if (device != null)
                {
                    dialog.Device = device;
                }
            }
        }

        /// <summary>
        /// Plot Stamp Settings... of Options: the Plot Stamp dialog over the stamp the drawing shown plots with, as the Plot dialog's
        /// button shows it; on OK the stamp takes what the dialog set.
        /// </summary>
        /// <param name="show">How the dialog is shown: true when OK was pressed.</param>
        /// <returns>True where OK was pressed.</returns>
        internal bool EditPlotStampSettings(Func<PlotStampViewModel, bool> show)
        {
            CadPlotStamp stamp = _current?.Session?.PlotStamp ?? _plotStamp;
            CadPlotStamp edited = stamp.Clone();

            if (show == null || !show(new PlotStampViewModel(edited)))
            {
                return false;
            }

            stamp.CopyFrom(edited);
            return true;
        }

        // The colour the drawer chose for behind the sheet of a plot preview; null for the preview's own grey.
        private int? PlotPreviewGround() =>
            _settings.TryGetWindowColor(GlobalSettings.PreviewUniform, out int rgb) ? rgb : (int?)null;

        /// <summary>Gets the names of the plotters Options' Default output device lists: the presenter's own writers, then the printers of Windows unless they are hidden.</summary>
        internal IReadOnlyList<string> PlotDeviceNames() =>
            new[] { CadPlotSettings.PdfDevice, CadPlotSettings.PngDevice, CadPlotSettings.JpgDevice }
                .Concat(
                    (DialogPrinters(null) ?? Array.Empty<IPlotPrinter>())
                        .Select(p => p.Name)
                        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(n => n, StringComparer.Ordinal)
                )
                .ToList();

        /// <summary>
        /// The printers a Plot or Page Setup dialog lists: those of Windows, or with Options' Hide system printers on only the one
        /// the layout plots with now, so that its own device is never lost. -PLOT, PUBLISH and the publishing of a sheet set reach
        /// every printer through <see cref="Printers"/>, as AutoCAD's hidden printers are hidden from its lists alone.
        /// </summary>
        /// <param name="current">The plot settings of the layout the dialog is opened on; null for none.</param>
        private IEnumerable<IPlotPrinter> DialogPrinters(CadPlotSettings current)
        {
            IEnumerable<IPlotPrinter> all = Printers();

            if (!_settings.HideSystemPrinters || all == null)
            {
                return all;
            }

            return all.Where(p =>
                current != null
                && (
                    string.Equals(p.Name, current.SavedPlotter, StringComparison.OrdinalIgnoreCase)
                    || (
                        current.IsPrinter
                        && string.Equals(p.Name, current.DeviceName, StringComparison.OrdinalIgnoreCase)
                    )
                )
            );
        }

        private IEnumerable<IPlotPrinter> Printers()
        {
            try
            {
                return WindowsPrinters?.Invoke();
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn("MainViewModel: the printers of Windows could not be listed.", exception);
                return null;
            }
        }
    }
}
