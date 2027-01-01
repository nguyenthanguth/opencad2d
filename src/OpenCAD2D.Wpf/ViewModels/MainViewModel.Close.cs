using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>What to do with the changes of a document closed: save them, drop them, or not close it.</summary>
    public enum CadSaveChoice
    {
        /// <summary>Save, then close.</summary>
        Save,

        /// <summary>Close without saving.</summary>
        DontSave,

        /// <summary>Do not close.</summary>
        Cancel,
    }

    /// <summary>What to do when closing the app or a drawing while a sheet set publish is running.</summary>
    public enum CadPublishExitChoice
    {
        /// <summary>Keep the window or drawing open so the publish can finish undisturbed.</summary>
        KeepOpen,

        /// <summary>Cancel the publish (checked before each page) and go on closing.</summary>
        CancelPublish,

        /// <summary>Wait for the publish to finish writing its PDF and then go on closing.</summary>
        WaitForPublish,
    }

    /// <summary>Details of a sheet set publish running when the user tries to exit the app or close a drawing.</summary>
    public sealed class CadPublishInProgress
    {
        /// <summary>Makes a description of the active publish for the confirmation dialog.</summary>
        /// <param name="setName">The name of the sheet set being published.</param>
        /// <param name="target">The PDF file or output folder being written.</param>
        /// <param name="closingApp">True when closing the app or ending the Windows session; false when closing a drawing.</param>
        /// <param name="drawingTitle">The title of the drawing being closed, or null when closing the app.</param>
        public CadPublishInProgress(string setName, string target, bool closingApp, string drawingTitle = null)
        {
            SetName = setName ?? string.Empty;
            Target = target ?? string.Empty;
            ClosingApp = closingApp;
            DrawingTitle = drawingTitle;
        }

        /// <summary>Gets the name of the sheet set being published.</summary>
        public string SetName { get; }

        /// <summary>Gets the target PDF file or output folder.</summary>
        public string Target { get; }

        /// <summary>Gets whether the app itself is closing (rather than a single drawing).</summary>
        public bool ClosingApp { get; }

        /// <summary>Gets the title of the drawing being closed, or null when closing the app.</summary>
        public string DrawingTitle { get; }
    }

    /// <summary>Closing documents: CLOSE, the x of a row of the file list, and the window closed.</summary>
    public sealed partial class MainViewModel
    {
        private DelegateCommand _closeFileCommand;

        /// <summary>
        /// Raised by CLOSE typed on the command line: the window closes the document shown once the command has ended
        /// (<see cref="CloseDocument"/>), as a command cannot close its own document while it runs.
        /// </summary>
        public event EventHandler CloseRequested;

        /// <summary>
        /// Gets or sets what is asked before a document with changes not saved is closed: "Save changes to plan.dxf?", the
        /// window's dialog. Null, as it is until set, keeps such a document open.
        /// </summary>
        public Func<CadDocument, CadSaveChoice> AskSaveChanges { get; set; }

        /// <summary>
        /// Gets or sets what is asked once, for all of them, before the window closes with documents not saved. Null keeps the
        /// window open.
        /// </summary>
        public Func<IReadOnlyList<CadDocument>, CadSaveChoice> AskSaveAll { get; set; }

        /// <summary>
        /// Gets or sets what is asked before closing the app (or a drawing being published) while a sheet set publish is
        /// running: wait for the publish to finish, cancel it, or keep open. Null keeps the window or drawing open.
        /// </summary>
        public Func<CadPublishInProgress, CadPublishExitChoice> AskPublishInProgress { get; set; }

        /// <summary>Gets the command of the x of a row of the file list, given the row: its document closed.</summary>
        public ICommand CloseFileCommand =>
            _closeFileCommand ?? (_closeFileCommand = new DelegateCommand(p => CloseFile(p as FileRowViewModel)));

        /// <summary>Gets the documents open with changes not saved, in the order of their files.</summary>
        public IReadOnlyList<CadDocument> UnsavedDocuments =>
            _files
                .Values.Where(f => f.Document != null && f.Document.IsModified)
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .Select(f => f.Document)
                .ToList();

        /// <summary>
        /// Closes a document, as CLOSE does: with changes not saved, <see cref="AskSaveChanges"/> is asked first, and Save saves
        /// it (asking where for a drawing with no file). Its command line lets the plugins go, the extensions are told, and it
        /// leaves the open list; its file stays in the file list. The next document open is shown, or the start screen where
        /// none is left.
        /// </summary>
        /// <param name="document">The document; null for the one shown.</param>
        /// <returns>Whether it was closed; false where it was not open, or the question was cancelled, or saving failed.</returns>
        public bool CloseDocument(CadDocument document = null) => Closing(() => CloseDocumentCore(document, false));

        private bool CloseDocumentCore(CadDocument document, bool discard)
        {
            KnownFile file = document == null ? _current : _files.Values.FirstOrDefault(f => f.Document == document);

            if (file?.Document == null)
            {
                return false;
            }

            // A tool may refuse the close (BeginDocumentClose) before anything is asked; REVERT closes nothing.
            if (!discard && CadCodeHost.DocumentClosing?.Invoke(file.Document) == false)
            {
                return false;
            }

            // The tool closed it itself as it was asked.
            if (file.Document == null)
            {
                return true;
            }

            KnownFile shown = _current;

            if (file == _current)
            {
                KeepOpenTextEditor();
            }

            // The command waiting in the drawing is ended only once the close is certain: Cancel leaves it as it was.
            CadSaveChoice choice = CadSaveChoice.DontSave;
            // REVERT has asked already, and throws the changes away.
            bool asked = discard;

            while (true)
            {
                if (!asked && file.Document.IsModified)
                {
                    asked = true;
                    choice = Question(() => AskSaveChanges?.Invoke(file.Document)) ?? CadSaveChoice.Cancel;

                    if (choice == CadSaveChoice.Cancel)
                    {
                        return false;
                    }

                    // Closed meanwhile by the question's own message loop (work another program sent): nothing is left to save or let go.
                    if (file.Document == null)
                    {
                        return true;
                    }
                }

                if (IsDocumentBeingPublished(file.Document) && !ResolvePublishBeforeClose(false, file.Document.Title))
                {
                    return false;
                }

                // Saving shows the drawing, as Ctrl+S does; the drawing shown before comes back, whether or not it was saved. The
                // save ends the command itself once it is sure to write: one refused (read-only) leaves it waiting.
                if (choice == CadSaveChoice.Save && !SaveFile(file))
                {
                    ShowAgain(shown, file);
                    return false;
                }

                file.Session.EndCommands(CadEndReason.DrawingClosed);

                // A routine's *error* may change a drawing that had no change as it is ended: it is asked about then.
                if (asked || !file.Document.IsModified)
                {
                    break;
                }
            }

            ShowAgain(shown, file);
            Release(file);
            return true;
        }

        /// <summary>Shows the drawing that was shown before an action of another row brought that row's forward, where it is still open; the row's own drawing stays shown when it was the one.</summary>
        /// <param name="shown">The file shown before; may be null.</param>
        /// <param name="row">The file the action was on.</param>
        private void ShowAgain(KnownFile shown, KnownFile row)
        {
            if (shown == null)
            {
                // The action came from the Start tab, which comes back.
                ShowStart();
            }
            else if (shown != row && shown != _current && shown.Document != null)
            {
                Show(shown);
            }
        }

        /// <summary>
        /// Closes a document for the remote channel, which has checked that its changes are to be thrown away and that nothing
        /// runs in it: no question and no dialog, whatever <see cref="AskSaveChanges"/> is, and nothing saved. Its file is let go
        /// as <see cref="CloseDocument"/> lets it go once the question is answered Don't save.
        /// </summary>
        /// <param name="document">The document.</param>
        internal void CloseForRemote(CadDocument document)
        {
            KnownFile file = _files.Values.FirstOrDefault(f => f.Document == document);

            if (file?.Document == null)
            {
                return;
            }

            file.Session.EndCommands(CadEndReason.DrawingClosed);
            Release(file);
        }

        /// <summary>
        /// Gets or sets whether the question of a session end was answered (Windows logging off): the shutdown that follows closes
        /// the window, whose <see cref="ConfirmExit"/> then does not ask again, and only lets the drawings go. Another program can
        /// still veto the session, which WPF does not report; the window clears this when it is next activated or used.
        /// </summary>
        public bool SessionEndAnswered { get; set; }

        /// <summary>
        /// Says whether the window may close: with documents not saved, <see cref="AskSaveAll"/> is asked once for all of them,
        /// and Save saves each; Cancel, or a save that fails, keeps the window open. Where it may close, each drawing is let go
        /// as CLOSE lets it go (its routines' reactors and files, the extensions told, its autosave copy removed), the one
        /// shown last, the lock file of each open sheet set is deleted, and the commands used are written to the settings file. While a drawing is being saved it is false, and
        /// nothing is let go.
        /// </summary>
        /// <returns>Whether the window may close.</returns>
        public bool ConfirmExit()
        {
            // The drawings were asked about before the setup of an update was started: they are not asked a second time.
            bool exitAnswered = _exitForUpdate;
            _exitForUpdate = false;

            if (IsSaving || (!SessionEndAnswered && !exitAnswered && !AskSaveBeforeExit()))
            {
                return false;
            }

            if (HasActivePublish && !ResolvePublishBeforeClose(true, null))
            {
                return false;
            }

            CancelOpening();

            List<KnownFile> open = _files
                .Values.Where(f => f.Document != null)
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .ToList();

            foreach (KnownFile file in open.Where(f => f != _current).Concat(open.Where(f => f == _current)).ToList())
            {
                file.Session.EndCommands(CadEndReason.AppClosed);
                Release(file);
            }

            CadCodeHost.Quitting?.Invoke(true);
            _sheetSetManager?.ReleaseLocks();
            SaveCommandUse();
            CloseAutosaveSessionMarker();
            return true;
        }

        /// <summary>
        /// The question of <see cref="ConfirmExit"/> alone, for a session that may still be vetoed (Windows logging off, which
        /// another program can stop): with documents not saved, <see cref="AskSaveAll"/> is asked once for all of them, and Save
        /// saves each; Cancel, or a save that fails, is false. Nothing is let go, so the app stays whole where the session goes on.
        /// While a drawing is being saved it is false.
        /// </summary>
        /// <returns>Whether the app may end: nothing is left unsaved that the user wants.</returns>
        public bool AskSaveBeforeExit() =>
            Closing(() =>
            {
                bool may = AskSaveBeforeExitCore();

                if (!may)
                {
                    CadCodeHost.Quitting?.Invoke(false);
                }

                return may;
            });

        private bool AskSaveBeforeExitCore()
        {
            // A handler may refuse the quit before anything is asked or closed.
            if (PluginDocuments.RaiseBeginQuit())
            {
                return false;
            }

            // A save in progress is not cut short: the window stays open (work the window posts waits for the save, see
            // RunWhenNotSaving).
            if (IsSaving)
            {
                return false;
            }

            foreach (CadDocument document in RemoteDocuments())
            {
                if (CadCodeHost.DocumentClosing?.Invoke(document) == false)
                {
                    return false;
                }
            }

            // The words typed in the MTEXT editor are a change the question has to count.
            KeepOpenTextEditor();
            IReadOnlyList<CadDocument> unsaved = UnsavedDocuments;
            CadSaveChoice choice = CadSaveChoice.DontSave;

            if (unsaved.Count > 0)
            {
                choice = Question(() => AskSaveAll?.Invoke(unsaved)) ?? CadSaveChoice.Cancel;

                if (choice == CadSaveChoice.Cancel)
                {
                    return false;
                }
            }

            if (HasActivePublish && !ResolvePublishBeforeClose(true, null))
            {
                return false;
            }

            if (choice == CadSaveChoice.Save)
            {
                // Every one that can be saved is, before the quit is refused for one that cannot.
                List<CadDocument> failed = SaveEach(
                    unsaved.Select(d => _files.Values.FirstOrDefault(f => f.Document == d)).Where(f => f != null),
                    stopAtCancel: true
                );

                if (failed.Count > 0)
                {
                    SayNotSaved(failed);
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Closes the documents of several files at once, as Close All Drawings of the list: with one, as
        /// <see cref="CloseDocument"/>; with more, one with changes not saved is asked about with <see cref="AskSaveChanges"/>
        /// and several with <see cref="AskSaveAll"/>, once, listing them. Cancel, or a save that fails, closes none. The one
        /// shown is let go last, so that the next document shown is one left open.
        /// </summary>
        private bool CloseFiles(IEnumerable<KnownFile> files) => Closing(() => CloseFilesCore(files));

        private bool CloseFilesCore(IEnumerable<KnownFile> files)
        {
            List<KnownFile> open = files
                .Where(f => f?.Document != null)
                .Distinct()
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .ToList();

            if (open.Count <= 1)
            {
                return open.Count == 1 && CloseDocument(open[0].Document);
            }

            foreach (KnownFile file in open)
            {
                if (file.Document != null && CadCodeHost.DocumentClosing?.Invoke(file.Document) == false)
                {
                    return false;
                }
            }

            // Those a tool closed itself as it was asked have nothing left to save or let go.
            open.RemoveAll(f => f.Document == null);

            KnownFile shown = _current;

            if (open.Contains(_current))
            {
                KeepOpenTextEditor();
            }

            List<KnownFile> unsaved = open.Where(f => f.Document.IsModified).ToList();
            CadSaveChoice choice =
                unsaved.Count == 0 ? CadSaveChoice.DontSave
                : unsaved.Count == 1
                    ? Question(() => AskSaveChanges?.Invoke(unsaved[0].Document)) ?? CadSaveChoice.Cancel
                : Question(() => AskSaveAll?.Invoke(unsaved.Select(f => f.Document).ToList())) ?? CadSaveChoice.Cancel;

            if (choice == CadSaveChoice.Cancel)
            {
                return false;
            }

            // Drawings closed meanwhile by the question's own message loop have nothing left to save or let go.
            open.RemoveAll(f => f.Document == null);
            unsaved.RemoveAll(f => f.Document == null);

            KnownFile published = open.FirstOrDefault(f => IsDocumentBeingPublished(f.Document));

            if (published != null && !ResolvePublishBeforeClose(false, published.Document.Title))
            {
                return false;
            }

            // Each save shows its drawing, as Ctrl+S does; the drawing shown before comes back, whether or not they all saved. A
            // save ends the command of its own drawing only; the others are ended once every save went through.
            List<CadDocument> failed =
                choice == CadSaveChoice.Save ? SaveEach(unsaved, stopAtCancel: true) : new List<CadDocument>();

            if (failed.Count == 0)
            {
                foreach (KnownFile file in open)
                {
                    file.Session.EndCommands(CadEndReason.DrawingClosed);
                }

                // A routine's *error* may change a drawing that had no change as it is ended: it is asked about then.
                List<KnownFile> changed = open.Where(f => f.Document?.IsModified == true && !unsaved.Contains(f))
                    .ToList();

                if (changed.Count > 0)
                {
                    CadSaveChoice then =
                        changed.Count == 1
                            ? Question(() => AskSaveChanges?.Invoke(changed[0].Document)) ?? CadSaveChoice.Cancel
                            : Question(() => AskSaveAll?.Invoke(changed.Select(f => f.Document).ToList()))
                                ?? CadSaveChoice.Cancel;

                    if (then == CadSaveChoice.Cancel)
                    {
                        ShowAgain(shown, null);
                        return false;
                    }

                    if (then == CadSaveChoice.Save)
                    {
                        failed = SaveEach(changed, stopAtCancel: true);
                    }
                }
            }

            ShowAgain(shown, null);

            if (failed.Count > 0)
            {
                SayNotSaved(failed);
                return false;
            }

            foreach (KnownFile file in open.Where(f => f != _current).Concat(open.Where(f => f == _current)).ToList())
            {
                Release(file);
            }

            return true;
        }

        private void CloseFile(FileRowViewModel row)
        {
            if (
                row != null
                && !row.IsHeader
                && row.Path != null
                && _files.TryGetValue(row.Path, out KnownFile file)
                && file.Document != null
            )
            {
                CloseDocument(file.Document);
            }
        }

        /// <summary>Saves a file, shown first, as Ctrl+S does.</summary>
        private bool SaveFile(KnownFile file)
        {
            // Kept from here: a Save As lets the window's thread run what is queued on it, which may close this drawing.
            CadDocument document = file.Document;

            if (file != _current)
            {
                Show(file);
            }

            return Save() && !document.IsModified;
        }

        private void OnFontMissing(object sender, CadFontMissingEventArgs e) => Say(e.Message);

        /// <summary>The document of a file let go of: its plugins, the extensions told, its handlers taken off and its references released.</summary>
        private void LetGoOfDocument(KnownFile file)
        {
            CadDocument document = file.Document;

            // The routines' reactors hear of the close first (vlr-beginClose), then the files a routine left open are closed with
            // the drawing, so that they can be deleted and read by others.
            file.Session.RaiseClosing();
            PluginDocuments.RaiseToBeDestroyed(document);
            file.Session.CloseLispFiles();
            CadCodeHost.DocumentClosed?.Invoke(document);
            DetachPlugins(file.Session.Registry);

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.DocumentClosed(document);
            }

            file.Session.PromptChanged -= OnPromptChanged;
            file.Session.CodeWrote -= OnCodeWrote;
            file.Session.UiRequested -= OnUiRequested;
            file.Standards?.Dispose();
            file.Standards = null;
            file.Session.ViewChanged -= OnSessionViewChanged;
            document.FontMissing -= OnFontMissing;
            document.Changed -= OnDocumentChanged;
            document.ConstraintBars.Changed -= OnConstraintBarsChanged;
            document.ActiveViewportChanged -= OnActiveViewportChanged;
            document.LayerFilterChanged -= OnLayerFilterChanged;
            document.RefEditChanged -= OnRefEditChanged;
            document.TiledViewports.ReadView = null;

            if (file.TilesChangedHandler != null)
            {
                document.TiledViewports.Changed -= file.TilesChangedHandler;
                file.TilesChangedHandler = null;
            }

            ForgetHatchOrigin(document);
            StopWatchingReferences(document);
            document.Xrefs.Dispose();
            document.DisposeOleWatch();
            document.Overwritten -= OnOverwritten;
            document.UnlockFile();

            // A drawing let go of normally leaves no autosave copy, as AutoCAD's .sv$ is deleted when a drawing closes.
            if (document.HasFile)
            {
                DeleteAutosaveCopies(document.FileName);
            }

            // A titled drawing whose beside-the-file autosave fell back to the autosave folder may also have copies tracked here.
            DeleteUntitledAutosaveCopies(document);
        }

        /// <summary>The document of a file let go: plugins, extensions, handlers; the file kept in the list where it is on disk.</summary>
        private void Release(KnownFile file)
        {
            CadDocument document = file.Document;
            ReleaseFile(file);
            PluginDocuments.RaiseDestroyed(document);
        }

        /// <summary>Lets a file's document go and shows the next one, as <see cref="Release"/> does, before the drawing is told destroyed.</summary>
        private void ReleaseFile(KnownFile file)
        {
            CadDocument document = file.Document;
            Say(CadTexts.Format("ui.main.closed", document.Title));
            FlushSettings();
            LetGoOfDocument(file);
            if (file == _calcWaitingFile)
            {
                ClearCalcWaiting();
            }

            if (file == _hatchKeptFile)
            {
                _hatchKept = null;
                _hatchKeptFile = null;
            }

            bool wasCurrent = file == _current;

            if (wasCurrent)
            {
                document.Selection.Changed -= OnSelectionChanged;
            }

            file.Document = null;
            file.OpenOrder = 0;
            file.Session = null;
            file.Synced = 0;
            file.Earlier = Array.Empty<string>();
            file.Views.Clear();
            string key = _files.FirstOrDefault(p => p.Value == file).Key;

            // Where its server does not answer, nothing says the file is gone: it stays listed.
            if (
                key != null
                && !(
                    Path.IsPathRooted(file.Path) && (!CadShareProbe.Shared.Answers(file.Path) || File.Exists(file.Path))
                )
            )
            {
                _files.Remove(key);
            }

            if (!wasCurrent)
            {
                RebuildRows();
                RaiseOpenDocumentsChanged();
                return;
            }

            _current = null;
            DismissStandardsNotice();
            RaiseStandards();
            KnownFile next = _files
                .Values.Where(f => f.Document != null)
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .FirstOrDefault();

            if (next != null)
            {
                Show(next);
                RaiseOpenDocumentsChanged();
                return;
            }

            ShowNothing();
            RaiseOpenDocumentsChanged();
        }

        /// <summary>The start screen: no document shown.</summary>
        private void ShowNothing()
        {
            SyncInPlace();
            SyncTableCell();
            ResetSpaceTabTracking(null);
            SpaceTabs.Clear();
            Layers = Array.Empty<CadLayerInfo>();
            RebuildRows();
            UpdateProperties();
            Raise(nameof(HasDocument));
            RaiseSpaceTabsLayout();
            RaiseUndoRedoCommands();
            Raise(nameof(IsRefEditOpen));
            Raise(nameof(Document));
            Raise(nameof(Session));
            FollowParametersDocument();
            FollowLayerManagerDocument();
            Raise(nameof(Space));
            Raise(nameof(View));
            RaiseDrafting();
            RaiseSelectedGeneral();
            RaiseStyles();
            Raise(nameof(Prompt));
            Raise(nameof(IsCommandRunning));
            Raise(nameof(IsModelSpace));
            Raise(nameof(SpaceLabel));
            Raise(nameof(ViewportLabel));
            RaiseModified();
            RaiseDocumentCommands();
            Raise(nameof(IsGroupSelectionOn));
            Raise(nameof(IsPickAddOn));
            SyncBlockEditor();
            Revision++;
        }

        /// <summary>CLOSE: the window closes the document once the command has ended; with no window listening, it says so.</summary>
        private IEnumerable<CadPrompt> CloseCommandBody(CadCommandContext c)
        {
            if (CloseRequested == null)
            {
                c.Write(CadTexts.Get("ui.main.close-is-done-by-the-window"));
            }
            else if (c.Session.IsScriptRunning)
            {
                // The lines of the script that follow are read in the drawing shown after this one: closed as the command ends.
                _afterCommand = () => CloseDocument();
            }
            else
            {
                CloseRequested(this, EventArgs.Empty);
            }

            return Array.Empty<CadPrompt>();
        }

        /// <summary>
        /// Raised by REVERT once its question is answered: the window reverts the document shown once the command has ended
        /// (<see cref="RevertDocument"/>).
        /// </summary>
        public event EventHandler RevertRequested;

        /// <summary>
        /// Reads the file of the drawing shown again and drops the changes, as REVERT does (<see cref="Reload"/>): the file is
        /// read first, so that a drawing whose file is gone or damaged stays open with its changes. Read-only stays read-only.
        /// </summary>
        /// <returns>True when the file is shown again; false for a drawing with no file, or whose file is gone or cannot be
        /// read, the command line saying why.</returns>
        public bool RevertDocument()
        {
            CadDocument document = _current?.Document;

            if (document == null || !document.HasFile || !CadShareProbe.Shared.FileExists(document.FileName))
            {
                return false;
            }

            if (IsDocumentBeingPublished(document) && !ResolvePublishBeforeClose(false, document.Title))
            {
                return false;
            }

            KeepOpenTextEditor();
            return Reload(document.FileName, true);
        }

        // REVERT: "Abandon changes to plan.dwg? [Yes/No] <No>:" where there are changes, then the window reopens the file.
        private IEnumerable<CadPrompt> RevertCommandBody(CadCommandContext c)
        {
            if (!c.Document.HasFile)
            {
                c.Write(CadTexts.Get("ui.main.drawing-has-never-been-saved"));
                yield break;
            }

            // Nothing is dropped where there is nothing to open again.
            string silent = CadShareProbe.Shared.Silence(c.Document.FileName);

            if (silent != null)
            {
                c.Write(silent);
                yield break;
            }

            if (!System.IO.File.Exists(c.Document.FileName))
            {
                c.Write(CadTexts.Format("ui.main.the-drawings-file-is-not-there", c.Document.FileName));
                yield break;
            }

            if (c.Document.IsModified)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Format("ui.main.abandon-changes-to", c.Document.FileName),
                    new[] { "Yes", "No" },
                    "No"
                );

                if (!c.Input.Is("Yes"))
                {
                    yield break;
                }
            }

            if (RevertRequested == null)
            {
                c.Write(CadTexts.Get("ui.main.revert-is-done-by-the-window"));
            }
            else
            {
                RevertRequested(this, EventArgs.Empty);
            }
        }
    }
}
