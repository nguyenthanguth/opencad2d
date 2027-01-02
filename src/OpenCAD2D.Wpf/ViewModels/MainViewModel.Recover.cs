using System;
using System.Globalization;
using System.IO;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The window's part of repairing drawings: a file that cannot be read as it is opened as what could be recovered of it,
    /// and the drawing RECOVER opened shown.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Gets or sets how the user is asked whether to recover a damaged DWG, given the sentence "plan.dwg is damaged and
        /// cannot be opened as it is. Recover it?"; true recovers it. With none, as with FILEDIA 0, a script or LISP, nothing
        /// is asked: the command line says "Drawing file is not valid." and "Use RECOVER to open it.".
        /// </summary>
        public Func<string, bool> AskRecover { get; set; }

        // Set while OPEN, asked for its file on the command line, opens it: no question is put.
        private bool _openUnasked;

        /// <summary>What recovers the file of an opening on its worker in place of <see cref="Recover(string, IProgress{double}, CancellationToken)"/>; a test waits there for Esc.</summary>
        internal Func<
            string,
            CancellationToken,
            (CadDocument Document, DxfRepairReport Report)
        > RecoverOpening { get; set; }

        private static (CadDocument Document, DxfRepairReport Report) Recover(
            string path,
            IProgress<double> progress,
            CancellationToken stop
        )
        {
            CadDocument document = CadRecovery.Open(path, progress, stop, out DxfRepairReport report);
            return (document, report);
        }

        // A file recovered while the window waits, under a meter that shows how far it is and that Esc stops: off the
        // window's thread where the window can run it so. Throws where it was stopped, and nothing is opened.
        private CadDocument RecoverHeld(string path, out DxfRepairReport report)
        {
            string label = CadTexts.Format("ui.main.recovering", CadSettingsFile.FileNameOf(path));

            using (CadProgressMeter meter = Progress.Start(label, null, true))
            {
                (CadDocument Document, DxfRepairReport Report) found = default;
                void Work() => found = Recover(path, meter.Part(0.0, 1.0), meter.Token);

                if (RunStoppable == null)
                {
                    Work();
                }
                else
                {
                    RunHeld((share, stop) => Work(), meter);
                }

                meter.ThrowIfCancelled();
                report = found.Report;
                return found.Document;
            }
        }

        /// <summary>
        /// Opens what can be recovered of a file that could not be read as it is, as a document "plan.dxf (recovered)" of no file
        /// of its own, so that saving it asks where and never writes over the damaged file; the command line says why the file
        /// could not be read, how many repairs were made, and the report. A damaged DXF is recovered without asking; of a
        /// damaged DWG the user is asked first (<see cref="AskRecover"/>). A file that cannot be read at all, locked or gone,
        /// or a DWG of a version that is not read, is only said: "Cannot open plan.dwg:" and the reader's words.
        /// </summary>
        private bool OpenRecovered(string full, Exception why, bool noteRecent = true, bool unasked = false)
        {
            string name = CadSettingsFile.FileNameOf(full);
            string reason = FriendlyOpenReason(why);

            if (
                why is IOException
                || why is UnauthorizedAccessException
                || why is ArgumentException
                || why is NotSupportedException
            )
            {
                Say(CadTexts.Format("ui.main.cannot-open", name, reason));
                return false;
            }

            bool dwg = IsDwgFile(full);

            if (dwg && !MayRecover(full, reason, unasked))
            {
                return false;
            }

            CadDocument document;
            DxfRepairReport report;

            try
            {
                document = RecoverHeld(full, out report);
            }
            catch (OperationCanceledException)
            {
                Say(CadTexts.Format("ui.main.opening-stopped", name));
                return false;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                GeometryHelperLog.Debug("MainViewModel: " + name + " could not be recovered either: " + ex.Message);
                document = null;
                report = null;
            }

            // A file of which nothing could be recovered, not a DXF at all, is not opened as an empty drawing.
            if (document == null || CadRecovery.NothingRecovered(report))
            {
                Say(CadTexts.Format("ui.main.cannot-open", name, reason));
                return false;
            }

            ShowWhatWasRecovered(document, report, name, reason, noteRecent ? full : null);

            if (dwg)
            {
                SayReadLosses(document);
            }

            return true;
        }

        // Whether a damaged DWG is to be recovered: asked of the user; a program asks for it itself, and a script, LISP or
        // FILEDIA 0 are told of RECOVER. What is refused is said here.
        private bool MayRecover(string full, string reason, bool unasked)
        {
            string name = CadSettingsFile.FileNameOf(full);

            if (_openingForRemote)
            {
                if (!_recoveringForRemote)
                {
                    Say(CadRecovery.NotAsked(name));
                }

                return _recoveringForRemote;
            }

            if (unasked || AskRecover == null)
            {
                Say(CadTexts.Get("ui.main.drawing-file-is-not-valid"));
                Say(CadTexts.Get("ui.main.use-recover-to-open-it"));
                return false;
            }

            if (!Question(() => AskRecover(CadTexts.Format("ui.main.is-damaged-and-cannot-be-opened", name))))
            {
                Say(CadTexts.Format("ui.main.cannot-open", name, reason));
                return false;
            }

            return true;
        }

        private void ShowWhatWasRecovered(
            CadDocument document,
            DxfRepairReport report,
            string name,
            string reason,
            string sourcePath
        )
        {
            _recoveredForRemote = report;

            // A second drawing recovered from the same name is "room.dxf (recovered 2)" to the extensions and the list alike.
            PresentRecovered(document, sourcePath);
            Say(CadTexts.Format("ui.main.cannot-open-as-it-is", name, reason));
            Say(
                CadTexts.Plural(
                    "ui.main.the-file-could-not-be-read",
                    report.Count,
                    report.Count.ToString(CultureInfo.InvariantCulture)
                )
            );

            foreach (string line in CadRecovery.Lines(report))
            {
                Say(line);
            }
        }

        /// <summary>Whether a file is a DWG by its first bytes; false where it cannot be read.</summary>
        private static bool IsDwgFile(string full)
        {
            try
            {
                return CadDrawingFile.IsDwg(full);
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is PathTooLongException
                )
            {
                return false;
            }
        }

        /// <summary>Returns a user-facing reason for a failed open or recovery, hiding internal runtime messages.</summary>
        private static string FriendlyOpenReason(Exception exception)
        {
            if (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is FormatException
                || exception is NotSupportedException
                || exception is ArgumentException
            )
            {
                return exception.Message;
            }

            return CadTexts.Get("ui.main.the-file-is-damaged-or-cannot");
        }

        /// <summary>
        /// RECOVER with no drawing open: asks the window's Select File dialog (<see cref="AskGetFile"/>), repairs and opens the
        /// chosen drawing as the first document, and writes the repair report on the command line.
        /// </summary>
        private void RecoverWithoutDocument()
        {
            if (AskGetFile == null)
            {
                Say(CadTexts.Get("ui.main.recover-is-shown-by-the-window"));
                return;
            }

            string chosen = AskGetFile(
                new CadGetFileRequest(CadTexts.Get("ui.main.title.select-file"), string.Empty, "dwg;dxf", 4)
            );

            if (string.IsNullOrWhiteSpace(chosen))
            {
                return;
            }

            string name = chosen.Trim().Trim('"');
            CadDocument recovered;
            DxfRepairReport report;

            try
            {
                recovered = RecoverHeld(name, out report);
            }
            catch (OperationCanceledException)
            {
                Say("*Cancel*");
                return;
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                Say(CadTexts.Format("ui.main.cannot-recover", name, FriendlyOpenReason(exception)));
                return;
            }

            if (CadRecovery.NothingRecovered(report))
            {
                foreach (string line in CadRecovery.Lines(report))
                {
                    Say(line);
                }

                Say(CadTexts.Format("ui.main.nothing-could-be-recovered-of", name));
                return;
            }

            PresentRecovered(recovered, CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(name)));

            foreach (string line in CadRecovery.Lines(report))
            {
                Say(line);
            }

            SayReadLosses(recovered);
        }

        /// <summary>Shows the drawing RECOVER opened, as a document of its own in the list.</summary>
        private void ShowRecovered(CadUiRequestEventArgs e)
        {
            if (e.Document != null)
            {
                PresentRecovered(e.Document, e.Payload as string);
                e.Handled = true;
            }
        }

        /// <summary>
        /// Opens a recovered document under a free title, notifies extensions, shows it and records its source file in Recent
        /// Documents when known.
        /// </summary>
        private void PresentRecovered(CadDocument document, string sourcePath)
        {
            NameFreely(document);

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.DocumentOpened(document);
            }

            OpenDocument(document);

            if (!string.IsNullOrEmpty(sourcePath))
            {
                NoteRecentFile(sourcePath);
            }
        }
    }
}
