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
        private bool OpenRecovered(string full, Exception why)
        {
            string name = Path.GetFileName(full);

            if (why is IOException || why is UnauthorizedAccessException || IsDwgFile(full))
            {
                Say("Cannot open " + name + ": " + why.Message);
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
                Say("Cannot open " + name + ": " + why.Message);
                return false;
            }

            // A second drawing recovered from the same name is "room.dxf (recovered 2)" to the extensions and the list alike.
            NameFreely(document);

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.DocumentOpened(document);
            }

            OpenDocument(document);
            NoteRecentFile(full);
            Say("Cannot open " + name + " as it is: " + why.Message);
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
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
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
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                )
            {
                Say("Cannot recover \"" + name + "\": " + exception.Message);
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

            NameFreely(recovered);

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.DocumentOpened(recovered);
            }

            OpenDocument(recovered);
            NoteRecentFile(Path.GetFullPath(name));

            foreach (string line in CadRecovery.Lines(report))
            {
                Say(line);
            }
        }

        /// <summary>Shows the drawing RECOVER opened, as a document of its own in the list.</summary>
        private void ShowRecovered(CadUiRequestEventArgs e)
        {
            if (e.Document != null)
            {
                NameFreely(e.Document);
                OpenDocument(e.Document);
                e.Handled = true;
            }
        }
    }
}
