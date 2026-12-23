using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>A drawing somebody has open, and drawings opened read-only, as AutoCAD 2021 treats them.</summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Gets or sets whether the drawings open in this window are held as AutoCAD holds them, <c>plan.dwl</c> and
        /// <c>plan.dwl2</c> beside <c>plan.dwg</c> and the drawing not to be written by others, and whether a drawing
        /// another holds is asked about. False, the default, holds nothing, as a test or a screenshot needs; the app's window
        /// sets it.
        /// </summary>
        public bool LocksFiles { get; set; }

        /// <summary>
        /// Gets or sets what is asked before a drawing that another has open, or whose file is read-only, is opened: "Would you
        /// like to open the file read-only?", given the line under it, "D:\plan.dwg is currently in use by an.tran, OTHER-PC.".
        /// The window's dialog; true opens it read-only. Null, as it is until set, does not open it.
        /// </summary>
        public Func<string, bool> AskOpenReadOnly { get; set; }

        /// <summary>
        /// Opens a file and shows it as <see cref="Open(string)"/> does, read-only where <paramref name="readOnly"/> is set:
        /// Open Read-Only of Select File. A file open already is shown as it is.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="readOnly">Whether to open it read-only.</param>
        /// <returns>True when the file is shown, or, opened in the background, when its opening has started or waits its turn.</returns>
        public bool Open(string path, bool readOnly) => Open(path, OpensInBackground, out _, readOnly);

        /// <summary>Why a file cannot be opened to be written, in AutoCAD's words; null where it can, and where nothing is locked or it is to be read-only anyway.</summary>
        private string TakenBy(string full, bool readOnly) =>
            LocksFiles && !readOnly ? CadDrawingLock.TakenBy(full) : null;

        /// <summary>Whether a file that is taken is to be opened read-only: asked of the user, or so for a program, which no dialog may wait for.</summary>
        private bool ReadOnlyWanted(string taken)
        {
            if (_openingForRemote)
            {
                Say(taken + " Opened read-only.");
                return true;
            }

            if (AskOpenReadOnly == null)
            {
                Say(taken);
                return false;
            }

            return Question(() => AskOpenReadOnly(taken));
        }

        /// <summary>
        /// Why a drawing read from a file, about to be shown and held, must not be written over: another has taken the file
        /// since the question was asked, or, where <paramref name="read"/> is the stamp taken before it was read, has written
        /// it. Null where neither, and for a drawing that holds nothing or is read-only already.
        /// </summary>
        private string TakenMeanwhile(CadDocument document, (long Written, long Size)? read = null) =>
            LocksFiles && !document.IsReadOnly && document.HasFile
                ? CadDrawingLock.TakenSince(document.FileName, read)
                : null;

        /// <summary>Says on the command line of the drawing shown why it was opened read-only; nothing for null.</summary>
        private void SayOpenedReadOnly(string why)
        {
            if (why != null)
            {
                Say(why + " Opened read-only.");
            }
        }

        /// <summary>Shows a person a box, as AutoCAD does at a save it refuses; a program, which no box may wait for, is told on the command line only.</summary>
        private void Warn(string text)
        {
            if (ShowAlert != null && !_savingForRemote && !_openingForRemote)
            {
                Question(() =>
                {
                    ShowAlert(text);
                    return true;
                });
            }
        }

        /// <summary>Saves each file, so that one that cannot be saved keeps none of the others from it; gives those not saved.</summary>
        private List<KnownFile> SaveEach(IEnumerable<KnownFile> files)
        {
            var failed = new List<KnownFile>();
            _savingMany = true;

            try
            {
                foreach (KnownFile file in files)
                {
                    if (file.Document != null && !SaveFile(file))
                    {
                        failed.Add(file);
                    }
                }
            }
            finally
            {
                _savingMany = false;
            }

            return failed;
        }

        /// <summary>Names the drawings <see cref="SaveEach"/> could not save, with one box for all where a read-only one is among them.</summary>
        private void SayNotSaved(IReadOnlyList<KnownFile> failed)
        {
            if (failed.Count == 0)
            {
                return;
            }

            string line = "Not saved: " + string.Join(", ", failed.Select(f => f.Document.Title)) + ".";
            Say(line);

            if (failed.Any(f => f.Document.IsReadOnly))
            {
                Warn(line + Environment.NewLine + Environment.NewLine + CadDrawingLock.WriteProtectedNotice);
            }
        }

        // Set while several drawings are saved one after another: their refusals are said once, at the end.
        private bool _savingMany;

        /// <summary>Opens a file read-only for a plugin, as <see cref="OpenForRemote"/> opens one.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the file cannot be opened; the message is what the command line said.</exception>
        internal CadDocument OpenReadOnlyForRemote(string path) => OpenForRemote(path, true);
    }
}
