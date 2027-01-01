using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>The members the remote channel (<see cref="CadRemoteServer"/>) drives the window's drawings through.</summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Gets or sets the line Global settings shows under "Allow other programs to connect": who can connect, and by which
        /// pipe. The window's remote switch sets it; a view model with no window says the channel is not started.
        /// </summary>
        internal string RemoteStatus { get; set; } = CadTexts.Get("ui.main.the-remote-channel-is-not-started");

        /// <summary>
        /// Gets the drawings open, by path (a drawing with no file by its name), so that two runs list them alike. Each is
        /// shown in the file list; the one the user works in is <see cref="Document"/>.
        /// </summary>
        internal IReadOnlyList<CadDocument> RemoteDocuments() =>
            _files
                .Values.Where(f => f.Document != null)
                .Select(f => f.Document)
                .Distinct()
                .OrderBy(d => d.FileName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ThenBy(d => d.FileName ?? string.Empty, StringComparer.Ordinal)
                .ToList();

        /// <summary>The file of an open drawing; null for a drawing the window does not hold.</summary>
        private KnownFile OpenFileOf(CadDocument document) =>
            document == null ? null : _files.Values.FirstOrDefault(f => f.Document == document);

        /// <summary>Gets the command session of an open drawing; null for a drawing the window does not hold.</summary>
        internal CadCommandSession SessionOfDocument(CadDocument document) =>
            document == null ? null : _files.Values.FirstOrDefault(f => f.Document == document)?.Session;

        /// <summary>Shows an open drawing, as clicking its entry in the file list does; false for a drawing the window does not hold.</summary>
        internal bool ShowDocument(CadDocument document)
        {
            if (document == null)
            {
                return false;
            }

            KnownFile file = _files.Values.FirstOrDefault(f => f.Document == document);

            if (file == null)
            {
                return false;
            }

            if (_current != file)
            {
                Show(file);
            }

            return true;
        }

        /// <summary>Whether a program's request to open a file is in hand: no dialog may wait for a person then.</summary>
        private bool _openingForRemote;

        // Set while a program saves a drawing: no box is shown for it.
        private bool _savingForRemote;

        /// <summary>
        /// Opens a file and shows it, read at once on this thread, or shows it where it is open already. The Missing SHX files
        /// dialog is not shown for a file a program opens, as the Template Options dialog is not for a program's save: the
        /// fonts not found are drawn in the FONTALT replacement, and the command line says so as the text is drawn.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the file cannot be opened; the message is what the command line said.</exception>
        internal CadDocument OpenForRemote(string path, bool readOnly = false)
        {
            long said = HistoryAdded;
            bool opened;
            _openingForRemote = true;

            try
            {
                opened = Open(path, false, out _, readOnly);
            }
            finally
            {
                _openingForRemote = false;
            }

            if (!opened || _current == null)
            {
                throw new InvalidOperationException(SaidSince(said, CadTexts.Format("ui.main.cannot-open-2", path)));
            }

            return _current.Document;
        }

        // Set while a program that asked for recover opens a file, and what was found of it where it was damaged.
        private bool _recoveringForRemote;
        private DxfRepairReport _recoveredForRemote;

        /// <summary><see cref="OpenForRemote"/>, a damaged file recovered as RECOVER does; the report is null where it was not.</summary>
        internal CadDocument OpenRecoveringForRemote(string path, out DxfRepairReport report)
        {
            _recoveringForRemote = true;
            _recoveredForRemote = null;

            try
            {
                CadDocument document = OpenForRemote(path);
                report = _recoveredForRemote;
                return document;
            }
            finally
            {
                _recoveringForRemote = false;
                _recoveredForRemote = null;
            }
        }

        /// <summary>Starts a new drawing, from a template where one is given, and shows it.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the template cannot be read.</exception>
        internal CadDocument NewForRemote(string template)
        {
            long said = HistoryAdded;
            CadDocument made = string.IsNullOrEmpty(template) ? NewDrawing() : NewDrawingFrom(template);
            return made
                ?? throw new InvalidOperationException(
                    SaidSince(said, CadTexts.Format("ui.main.cannot-start-a-drawing-from", template))
                );
        }

        /// <summary>
        /// Saves an open drawing to its file. One that is not shown is written where it is, as AutoCAD saves a document that is
        /// not the active one: the view and the command the user is in are left alone.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the drawing is not open or cannot be written; the message is what the command line said.</exception>
        internal void SaveForRemote(CadDocument document)
        {
            long said = HistoryAdded;
            KnownFile file = OpenFileOf(document);
            _savingForRemote = true;

            try
            {
                if (file == null || !(file == _current ? Save() : SaveNotShown(file)))
                {
                    throw new InvalidOperationException(
                        SaidSince(said, CadTexts.Get("ui.main.the-drawing-could-not-be-saved"))
                    );
                }
            }
            finally
            {
                _savingForRemote = false;
            }
        }

        /// <summary>QSAVE of a drawing that is not shown and has a file, as a program asks it: what is said of a refusal is said on the command line shown.</summary>
        private bool SaveNotShown(KnownFile file)
        {
            CadDocument document = file.Document;

            if (document.BlockEditor != null)
            {
                Say(CadBlockEditor.NotAllowedSaid);
                return false;
            }

            document.CheckHold();

            if (document.IsReadOnly)
            {
                Say(CadDrawingLock.WriteProtected);
                return false;
            }

            if (document.NeedsSaveAs)
            {
                Say(CadTexts.Get("ui.main.the-drawing-was-opened-from-a"));
                return false;
            }

            return SaveAs(document.FileName, null, null, null, file);
        }

        /// <summary>Saves an open drawing to a file in a version of AutoCAD, as Save Drawing As does with the type of that version chosen.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the drawing cannot be shown or written, or the version is none a drawing is saved as.</exception>
        internal void SaveAsForRemote(CadDocument document, string path, string version)
        {
            long said = HistoryAdded;
            string type = null;
            bool isDwgOrTemplate = CadDrawingFile.IsDwgName(path) || CadDrawingFile.IsTemplateName(path);

            if (version != null)
            {
                IEnumerable<string> types = isDwgOrTemplate ? CadExportJob.DwgSaveTypes : CadExportJob.DxfSaveTypes;
                type = types.FirstOrDefault(t =>
                    string.Equals(
                        CadExportJob.DwgVersionOfType(t) ?? CadExportJob.DxfVersionOfType(t),
                        version,
                        StringComparison.OrdinalIgnoreCase
                    )
                );

                if (type == null)
                {
                    throw new InvalidOperationException(
                        CadTexts.Format("ui.main.a-is-not-saved-as-version", (isDwgOrTemplate ? "DWG" : "DXF"), version)
                    );
                }
            }

            KnownFile file = OpenFileOf(document);

            if (file == null)
            {
                throw new InvalidOperationException(
                    SaidSince(said, CadTexts.Get("ui.main.the-drawing-could-not-be-saved"))
                );
            }

            // Written where it is when it is not shown, as SaveForRemote does.
            KnownFile notShown = file == _current ? null : file;

            if (notShown != null && document.BlockEditor != null)
            {
                Say(CadBlockEditor.NotAllowedSaid);
                throw new InvalidOperationException(
                    SaidSince(said, CadTexts.Get("ui.main.the-drawing-could-not-be-saved"))
                );
            }

            // A remote save never opens the modal Template Options dialog: save a .dwt with default template options.
            bool saved =
                CadDrawingFile.IsTemplateName(path) && (type == null || CadExportJob.DwgVersionOfType(type) != null)
                    ? SaveAs(
                        path,
                        type,
                        new CadTemplateOptionsRequest(
                            System.IO.Path.GetFullPath(path),
                            document.Database.Measurement == DxfMeasurementValue.Metric
                        )
                        {
                            Description = string.Empty,
                            IsAccepted = true,
                        },
                        null,
                        notShown
                    )
                : notShown == null ? SaveAs(path, type)
                : SaveAs(path, type, null, null, notShown);

            if (!saved)
            {
                throw new InvalidOperationException(
                    SaidSince(said, CadTexts.Get("ui.main.the-drawing-could-not-be-saved"))
                );
            }
        }

        /// <summary>Types a line on the command line of the drawing shown.</summary>
        internal void TypeForRemote(string line) => Execute(line);

        /// <summary>The last line the command line said since a mark of <see cref="HistoryAdded"/>, else the fallback: why a call that returned false failed.</summary>
        private string SaidSince(long mark, string fallback) => HistoryAdded > mark ? History.Last() : fallback;
    }
}
