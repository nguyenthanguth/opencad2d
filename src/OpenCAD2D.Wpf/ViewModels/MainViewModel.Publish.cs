using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// PUBLISH and -PUBLISH shown through a function the workspace sets, so that a test drives them with none: the Publish dialog
    /// over the sheet list of the drawing open, and the sheet list published by the presenter's writers (<see cref="CadPublisher"/>),
    /// the PDFs through <see cref="CadPdfWriter"/> and the sheets for a printer through the printers of Windows. With no function
    /// set, PUBLISH asks -PUBLISH's question on the command line.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>The options of the last Publish dialog closed with Publish, which the next one opens on, as AutoCAD keeps them.</summary>
        private CadPublishOptions _publishOptions;

        /// <summary>Gets or sets how the workspace shows the Publish dialog: true when Publish was pressed.</summary>
        public Func<PublishViewModel, bool> ShowPublish { get; set; }

        /// <summary>
        /// PUBLISH's and -PUBLISH's request: for PUBLISH the dialog over the list, then the sheets published; for -PUBLISH the
        /// list of the file published at once. What was done is told on the command line, a line each.
        /// </summary>
        private void OnPublishRequested(object sender, CadUiRequestEventArgs e)
        {
            var list = e.Payload as CadPublishList;
            var session = sender as CadCommandSession;

            if (list == null || session == null)
            {
                return;
            }

            if (e.Name == "PUBLISH")
            {
                if (ShowPublish == null)
                {
                    return;
                }

                if (_publishOptions != null)
                {
                    list.Options = _publishOptions.Clone();
                    list.RemoveAll();
                    CadCommands.AddPublishSheets(session, list);
                }

                e.Handled = true;
                RunPublishDialog(session, list);
                return;
            }

            e.Handled = true;
            PublishList(session, list);
        }

        // A tool's publish: nothing is asked but the name of a multi-sheet file, where its DsdData says to ask.
        private void OnToolPublishRequested(object sender, CadUiRequestEventArgs e)
        {
            if (e.Payload is not CadToolPublishRequest request || sender is not CadCommandSession session)
            {
                return;
            }

            e.Handled = true;

            if (request.AskName && AskSheetSetPublishFile != null)
            {
                string asked = AskSheetSetPublishFile(request.List.MultiSheetFile());

                if (asked == null)
                {
                    session.Write("The publishing operation was canceled.");
                    return;
                }

                request.List.Options.FileName = asked;
            }

            PublishList(session, request.List, false);
        }

        /// <summary>Shows the Publish dialog over <paramref name="list"/> and publishes the chosen sheets on Publish.</summary>
        private void RunPublishDialog(CadCommandSession session, CadPublishList list)
        {
            var dialog = new PublishViewModel(list);
            bool publish = ShowPublish(dialog);

            if (!publish)
            {
                session.Write("The publishing operation was canceled.");
                return;
            }

            _publishOptions = list.Options.Clone();
            PublishList(session, list);
        }

        /// <summary>
        /// A sheet of another open drawing is plotted from its file, so one with changes not saved is asked about first, as
        /// AutoCAD 2021 does ("You must save changes before continuing with publish. Save changes to plan.dxf?"): saved, its
        /// sheets are of the saved file; not saved, nothing is published. A script, or a window that cannot ask, publishes the
        /// file as last saved and says so, and so does one that no save can write (read-only, or a DXF of R12), naming it.
        /// </summary>
        /// <returns>Whether the publish goes on.</returns>
        private bool SavedBeforePublish(CadCommandSession session, CadPublishList list, bool ask = true)
        {
            List<KnownFile> changed = _files
                .Values.Where(f =>
                    f.Document != null
                    && f.Document != list.Current
                    && f.Document.IsModified
                    && f.Document.HasFile
                    && list.Sheets.Any(s => IsSheetOf(s, f.Document))
                )
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .ToList();

            foreach (KnownFile file in changed)
            {
                // A save cannot write the file of a drawing opened read-only, or brought up from R12: it is not asked about.
                file.Document.CheckHold();
                string cannot =
                    file.Document.IsReadOnly ? " is read-only and cannot be saved"
                    : file.Document.NeedsSaveAs ? " was opened from a DXF of R12, which a save does not write over"
                    : null;

                if (cannot != null)
                {
                    Say(file.Name + cannot + ": its sheets are published as last saved.");
                    continue;
                }

                if (!ask || AskSaveChanges == null || (session?.IsScriptRunning ?? false))
                {
                    // Sheets of the open drawing itself are plotted as it stands; those read from its file are not.
                    if (list.Sheets.Any(s => s.Document != file.Document && IsSheetOf(s, file.Document)))
                    {
                        Say(file.Name + " has changes that are not saved: its sheets are published as last saved.");
                    }

                    continue;
                }

                CadDocument document = file.Document;
                CadSaveChoice choice = Question(() => AskSaveChanges?.Invoke(document)) ?? CadSaveChoice.Cancel;

                if (choice != CadSaveChoice.Save || !(file == _current ? Save() : SaveNotShown(file)))
                {
                    Say("You must save changes before continuing with publish.");
                    return false;
                }

                list.Reread(document);
            }

            return true;
        }

        /// <summary>Whether a sheet of the list is of the file of a drawing.</summary>
        private static bool IsSheetOf(CadPublishSheet sheet, CadDocument document) =>
            sheet.DrawingFile.Length > 0
            && CadPaths.CompareFiles(sheet.DrawingFile, document.FileName) == CadFileComparison.Same;

        private void PublishList(CadCommandSession session, CadPublishList list, bool ask = true)
        {
            try
            {
                if (!SavedBeforePublish(session, list, ask))
                {
                    return;
                }

                CadPublishResult result = PublishHeard(list);

                foreach (string message in result.Messages)
                {
                    session.Write(message);
                }

                if (list.Options.OpenInViewer)
                {
                    foreach (string file in result.Files)
                    {
                        OpenInViewer?.Invoke(file);
                    }
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is System.IO.IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                )
            {
                GeometryHelperLog.Warn("MainViewModel: the publish was not carried out.", exception);
                session.Write("The publish failed: " + exception.Message);
            }
        }
    }
}
