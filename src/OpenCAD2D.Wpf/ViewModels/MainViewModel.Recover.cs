using System;
using System.Globalization;
using System.IO;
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
        /// Opens what can be recovered of a file that could not be read as it is, as a document "plan.dxf (recovered)" of no file
        /// of its own, so that saving it asks where and never writes over the damaged file; the command line says why the file
        /// could not be read, how many repairs were made, and the report. A file that cannot be read at all, locked or gone, is
        /// only said, and so is a DWG, which is no DXF to repair: "Cannot open plan.dwg:" and the DWG reader's words, as that
        /// a DWG of AC1014 (R14) is not read.
        /// </summary>
        private bool OpenRecovered(string full, Exception why, bool noteRecent = true)
        {
            string name = CadSettingsFile.FileNameOf(full);
            string reason = FriendlyOpenReason(why);

            if (
                why is IOException
                || why is UnauthorizedAccessException
                || why is ArgumentException
                || why is NotSupportedException
                || IsDwgFile(full)
            )
            {
                Say("Cannot open " + name + ": " + reason);
                return false;
            }

            CadDocument document;
            DxfRepairReport report;

            try
            {
                document = CadRecovery.Open(full, out report);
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
                Say("Cannot open " + name + ": " + reason);
                return false;
            }

            // A second drawing recovered from the same name is "room.dxf (recovered 2)" to the extensions and the list alike.
            PresentRecovered(document, noteRecent ? full : null);
            Say("Cannot open " + name + " as it is: " + reason);
            Say(
                "The file could not be read as it is; opening what could be recovered: "
                    + report.Count.ToString(CultureInfo.InvariantCulture)
                    + (report.Count == 1 ? " repair." : " repairs.")
            );

            foreach (string line in CadRecovery.Lines(report))
            {
                Say(line);
            }

            return true;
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

            return "The file is damaged or cannot be read.";
        }

        /// <summary>
        /// RECOVER with no drawing open: asks the window's Select File dialog (<see cref="AskGetFile"/>), repairs and opens the
        /// chosen drawing as the first document, and writes the repair report on the command line.
        /// </summary>
        private void RecoverWithoutDocument()
        {
            if (AskGetFile == null)
            {
                Say("RECOVER is shown by the window.");
                return;
            }

            string chosen = AskGetFile(new CadGetFileRequest("Select File", string.Empty, "dwg;dxf", 4));

            if (string.IsNullOrWhiteSpace(chosen))
            {
                return;
            }

            string name = chosen.Trim().Trim('"');
            CadDocument recovered;
            DxfRepairReport report;

            try
            {
                recovered = CadRecovery.Open(name, out report);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                Say("Cannot recover \"" + name + "\": " + FriendlyOpenReason(exception));
                return;
            }

            if (CadRecovery.NothingRecovered(report))
            {
                foreach (string line in CadRecovery.Lines(report))
                {
                    Say(line);
                }

                Say("Nothing could be recovered of \"" + name + "\".");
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
