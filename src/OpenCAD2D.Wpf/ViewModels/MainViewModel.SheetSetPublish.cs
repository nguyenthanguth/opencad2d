using System;
using System.Collections.Generic;
using GeometryHelper;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Publishing a sheet set from the Sheet List (A12 5a): the Publish items of its menus and toolbar call
    /// <see cref="PublishSheetSet"/>, <see cref="PublishSheetSetDialog"/> and <see cref="EditSheetSetPublishOptions"/>. What is
    /// told goes on the command line, as the report of the board: the sheets to publish and those left out, then the files
    /// written. The windows are shown through functions the workspace sets, so that a test drives them with none.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>The PDF options of each sheet set's publishes (hyperlinks, bookmarks, file name), as the last Sheet Set PDF Publish Options left them, by the path of its .dst.</summary>
        private readonly Dictionary<string, CadPublishOptions> _sheetSetPdfOptions = new Dictionary<
            string,
            CadPublishOptions
        >(StringComparer.OrdinalIgnoreCase);

        private ActivePublish _activePublish;

        private sealed class ActivePublish
        {
            internal ActivePublish(CadPublishList list)
            {
                List = list;
                SetName = list?.SheetSetName ?? CadTexts.Get("ui.main.sheets");
                Target =
                    list == null ? string.Empty
                    : list.Options.MultiSheet ? list.MultiSheetFile()
                    : list.OutputFolder();
            }

            internal CadPublishList List { get; }
            internal string SetName { get; }
            internal string Target { get; }
            internal Action Cancel { get; set; }
            internal Action Wait { get; set; }
            internal Func<bool> IsFinished { get; set; }
            internal Func<bool> IsTelling { get; set; }
            internal bool Resolved { get; set; }
        }

        private sealed class PublishTracker : IDisposable
        {
            private readonly ActivePublish _active;

            internal PublishTracker(ActivePublish active) => _active = active;

            public void Dispose()
            {
                if (_active != null)
                {
                    _active.Cancel = null;
                    _active.Wait = null;
                    _active.IsFinished = null;
                    _active.IsTelling = null;
                }
            }
        }

        /// <summary>Gets whether a sheet set publish is currently running and has not yet been finished or cancelled.</summary>
        private bool HasActivePublish =>
            IsPublishing
            && _activePublish != null
            && !_activePublish.Resolved
            && !(_activePublish.IsFinished?.Invoke() ?? false);

        /// <summary>
        /// Registers how the active publish running inside <see cref="RunSheetSetPublish"/> can be cancelled or waited on when
        /// the user closes the window or the drawing being published.
        /// </summary>
        internal IDisposable TrackPublishJob(
            Action cancel,
            Action wait,
            Func<bool> isFinished = null,
            Func<bool> isTelling = null
        )
        {
            ActivePublish active = _activePublish;

            if (active != null)
            {
                active.Cancel = cancel;
                active.Wait = wait;
                active.IsFinished = isFinished;
                active.IsTelling = isTelling;
            }

            return new PublishTracker(active);
        }

        /// <summary>Whether <paramref name="document"/> is being read by the active sheet set publish.</summary>
        private bool IsDocumentBeingPublished(CadDocument document)
        {
            ActivePublish active = _activePublish;

            if (!HasActivePublish || document == null)
            {
                return false;
            }

            CadPublishList list = active.List;

            if (list == null)
            {
                return ReferenceEquals(document, Document);
            }

            if (ReferenceEquals(list.Current, document))
            {
                return true;
            }

            foreach (CadPublishSheet sheet in list.Sheets)
            {
                if (
                    ReferenceEquals(sheet.Held, document)
                    || (
                        document.HasFile
                        && !string.IsNullOrEmpty(sheet.DrawingFile)
                        && string.Equals(sheet.DrawingFile, document.FileName, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Asks the user what to do about an active publish before closing the app or a drawing being published: keep open, wait
        /// for the publish to finish, or cancel it.
        /// </summary>
        private bool ResolvePublishBeforeClose(bool closingApp, string drawingTitle)
        {
            ActivePublish active = _activePublish;

            if (!HasActivePublish)
            {
                return true;
            }

            // Asked by a handler of the publish itself, which the publish waits for: nothing here may wait for the publish,
            // so the app and the drawing stay open.
            if (active.IsTelling?.Invoke() == true)
            {
                return false;
            }

            var info = new CadPublishInProgress(active.SetName, active.Target, closingApp, drawingTitle);
            CadPublishExitChoice choice = Question(() => AskPublishInProgress?.Invoke(info))
                ?? CadPublishExitChoice.KeepOpen;

            if (choice == CadPublishExitChoice.KeepOpen)
            {
                return false;
            }

            if (choice == CadPublishExitChoice.CancelPublish)
            {
                active.Cancel?.Invoke();
                active.Wait?.Invoke();
                active.Resolved = true;
                return true;
            }

            active.Wait?.Invoke();
            active.Resolved = true;
            return true;
        }

        /// <summary>Gets or sets how the workspace shows Sheet Set PDF Publish Options: true when OK was pressed and the options were saved.</summary>
        public Func<SheetSetPublishOptionsViewModel, bool> ShowSheetSetPublishOptions { get; set; }

        /// <summary>
        /// Gets or sets how the workspace asks for the name of the multi-sheet PDF where the set has Prompt for name on: given the
        /// path it would be written to, gives the path chosen, or null for none, which cancels the publish.
        /// </summary>
        public Func<string, string> AskSheetSetPublishFile { get; set; }

        /// <summary>
        /// Gets or sets how the workspace carries a PDF publish out with its progress window: the sheet list and the printers in,
        /// what was done out. Where it is not set the publish runs at once, with no window.
        /// </summary>
        public Func<CadPublishList, IEnumerable<IPlotPrinter>, CadPublishResult> RunSheetSetPublish { get; set; }

        /// <summary>
        /// Publish to PDF and Publish to Plotter of the Sheet List: publishes the sheets under the selected nodes (all of the set
        /// where none is), in set order, as the set's publish options say: one PDF or a file each, the output folder, the file
        /// name asked for, the order reversed. Says the sheets to publish and those left out, then what was written.
        /// </summary>
        /// <param name="file">The sheet set's file; it is reloaded first where it has changed on disk.</param>
        /// <param name="selection">The selected sheets, subsets and the set; null or empty for the whole set.</param>
        /// <param name="to">PDF, or the plotter each sheet's page setup names.</param>
        /// <param name="pageSetupOverride">The name of a page setup of the set's overrides file to publish every sheet with (Publish Using Page Setup Override); null for each sheet's own.</param>
        /// <exception cref="ArgumentNullException">Thrown when the file is null.</exception>
        public void PublishSheetSet(
            CadSheetSetFile file,
            IReadOnlyList<CadSheetComponent> selection,
            CadPublishTo to,
            string pageSetupOverride
        )
        {
            CadSheetSetPublish publish = Prepared(file, selection, to, pageSetupOverride);

            if (publish == null)
            {
                return;
            }

            CadPublishList list = publish.List;

            try
            {
                CadSheetSetPublishOptions saved = file.SheetSet.PublishOptions;

                if (to == CadPublishTo.Pdf && saved.MultiSheet && saved.PromptForName && AskSheetSetPublishFile != null)
                {
                    string asked = AskSheetSetPublishFile(list.MultiSheetFile());

                    if (asked == null)
                    {
                        Say(CadTexts.Get("ui.main.the-publishing-operation-was-canceled"));
                        return;
                    }

                    list.Options.FileName = asked;
                }

                if (!SavedBeforePublish(_current?.Session, list))
                {
                    return;
                }

                CadPublishResult result;

                if (to == CadPublishTo.Pdf && RunSheetSetPublish != null)
                {
                    // The run reads the drawings on another thread while the window's goes on: the work sent from other threads
                    // and autosave wait for it (IsPublishing), and closing the app or a drawing being published asks first.
                    _activePublish = new ActivePublish(list);
                    System.Threading.Interlocked.Increment(ref _publishing);

                    try
                    {
                        result = RunSheetSetPublish(list, Printers());
                    }
                    finally
                    {
                        System.Threading.Interlocked.Decrement(ref _publishing);
                        _activePublish = null;
                    }
                }
                else
                {
                    result = PublishHeard(list);
                }

                SayPublished(result, list);
            }
            catch (Exception exception) when (IsSheetSetPublishFailure(exception))
            {
                GeometryHelperLog.Warn("MainViewModel: the sheet set publish was not carried out.", exception);
                Say(CadTexts.Format("ui.main.the-publish-failed", exception.Message));
            }
        }

        // A publish on the window's thread, told sheet by sheet on the meter; Esc stops it before the next sheet.
        private CadPublishResult PublishHeard(CadPublishList list)
        {
            // Current, so that the page being drawn stops too, not the sheets after it alone.
            using (
                CadProgressMeter meter = Progress
                    .Start(CadTexts.Get("ui.main.publishing"), CadTexts.Get("ui.main.sheets-2"), true)
                    .MakeCurrent()
            )
            {
                return CadPublisher.Publish(list, Printers(), new SheetsOnMeter(meter), meter.Token);
            }
        }

        private sealed class SheetsOnMeter : IProgress<CadPublishProgress>
        {
            private readonly CadProgressMeter _meter;

            internal SheetsOnMeter(CadProgressMeter meter) => _meter = meter;

            public void Report(CadPublishProgress value)
            {
                if (_meter.Limit != value.Count)
                {
                    _meter.SetLimit(value.Count);
                }

                _meter.Advance(value.Sheet - 1 - _meter.Position);

                // The publisher takes it for a cancel, before the sheet told of is drawn.
                _meter.ThrowIfCancelled();
            }
        }

        /// <summary>
        /// Publish Dialog Box… of the Sheet List: the Publish dialog over the sheets of the selection, in set order, each with its
        /// page setup, to be published, saved as a sheet list or changed there; its sheet list file is marked as a sheet set's
        /// (<c>IsSheetSet=TRUE</c>, <c>SheetSet Name=</c>).
        /// </summary>
        /// <param name="file">The sheet set's file.</param>
        /// <param name="selection">The selected sheets, subsets and the set; null or empty for the whole set.</param>
        /// <exception cref="ArgumentNullException">Thrown when the file is null.</exception>
        public void PublishSheetSetDialog(CadSheetSetFile file, IReadOnlyList<CadSheetComponent> selection)
        {
            CadSheetSetPublish publish = Prepared(file, selection, CadPublishTo.Pdf, null);

            if (publish == null || ShowPublish == null)
            {
                return;
            }

            try
            {
                // The Publish dialog runs synchronously on the UI thread and may add more sheets of the open drawing.
                publish.List.Session = _current?.Session;

                if (!ShowPublish(new PublishViewModel(publish.List)))
                {
                    Say(CadTexts.Get("ui.main.the-publishing-operation-was-canceled"));
                    return;
                }

                if (SavedBeforePublish(_current?.Session, publish.List))
                {
                    SayPublished(PublishHeard(publish.List), publish.List);
                }
            }
            catch (Exception exception) when (IsSheetSetPublishFailure(exception))
            {
                GeometryHelperLog.Warn("MainViewModel: the sheet set publish was not carried out.", exception);
                Say(CadTexts.Format("ui.main.the-publish-failed", exception.Message));
            }
        }

        /// <summary>
        /// Sheet Set PDF Publish Options… of the Sheet List: the dialog over the set's PDF options. OK saves Location, Prompt for
        /// name and Multi-sheet file in the set's data file, and Include hyperlinks, Create bookmarks and the file name for the
        /// publishes of this session.
        /// </summary>
        /// <param name="file">The sheet set's file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the file is null.</exception>
        public void EditSheetSetPublishOptions(CadSheetSetFile file)
        {
            if (file == null)
            {
                throw new ArgumentNullException(nameof(file));
            }

            if (ShowSheetSetPublishOptions == null)
            {
                return;
            }

            try
            {
                file.ReloadIfChanged();
            }
            catch (Exception ex)
                when (ex is System.IO.IOException
                    || ex is UnauthorizedAccessException
                    || ex is FormatException
                    || ex is System.Xml.XmlException
                )
            {
                Say(ex.Message);
                return;
            }
            _sheetSetPdfOptions.TryGetValue(file.Path, out CadPublishOptions kept);
            CadPublishOptions options = kept?.Clone();
            var dialog = new SheetSetPublishOptionsViewModel(file, options);

            if (ShowSheetSetPublishOptions(dialog))
            {
                _sheetSetPdfOptions[file.Path] = dialog.Options;
            }
        }

        /// <summary>Builds the publish of a selection and says what is to be published and what is left out; null, with it said, where no sheet is to be published or the page setup override cannot be had.</summary>
        private CadSheetSetPublish Prepared(
            CadSheetSetFile file,
            IReadOnlyList<CadSheetComponent> selection,
            CadPublishTo to,
            string pageSetupOverride
        )
        {
            if (file == null)
            {
                throw new ArgumentNullException(nameof(file));
            }

            try
            {
                file.ReloadIfChanged();
                _sheetSetPdfOptions.TryGetValue(file.Path, out CadPublishOptions kept);
                CadSheetSetPublish publish = CadSheetSetPublish.Create(
                    file.SheetSet,
                    selection,
                    pageSetupOverride,
                    kept,
                    Document
                );
                publish.List.Options.PublishTo = to;

                // The drawings the list opened plot with the plot style tables the window's own drawings do, with none open too.
                publish.List.PlotStyleFolder = PlotStyleFolder;
                publish.List.SnapshotDisplays(_current?.Session);
                Say(publish.Summary);

                foreach (string line in publish.Skipped)
                {
                    Say(line);
                }

                if (publish.List.Sheets.Count == 0)
                {
                    Say(CadTexts.Get("ui.main.there-are-no-sheets-to-publish"));
                    return null;
                }

                return publish;
            }
            catch (Exception exception) when (IsSheetSetPublishFailure(exception))
            {
                GeometryHelperLog.Warn("MainViewModel: the sheet set publish could not be prepared.", exception);
                Say(CadTexts.Format("ui.main.the-publish-failed", exception.Message));
                return null;
            }
        }

        private void SayPublished(CadPublishResult result, CadPublishList list)
        {
            foreach (string message in result.Messages)
            {
                Say(message);
            }

            if (list.Options.OpenInViewer)
            {
                foreach (string written in result.Files)
                {
                    OpenInViewer?.Invoke(written);
                }
            }
        }

        private static bool IsSheetSetPublishFailure(Exception exception) =>
            exception is InvalidOperationException
            || exception is System.IO.IOException
            || exception is UnauthorizedAccessException
            || exception is ArgumentException
            || exception is FormatException;
    }
}
