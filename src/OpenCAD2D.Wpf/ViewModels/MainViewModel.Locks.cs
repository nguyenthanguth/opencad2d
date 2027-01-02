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

        /// <summary>Whether a file that is taken is to be opened read-only: asked of the user, or so for a program, which no dialog may wait for.</summary>
        private bool ReadOnlyWanted(string taken)
        {
            if (_openingForRemote)
            {
                Say(CadTexts.Format("ui.main.opened-read-only", taken));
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
        /// Holds a document about to be shown that does not hold its file yet, as an extension's is; why it may not be written
        /// where another has the file, and it is then read-only. Null where it is held, or is to hold nothing.
        /// </summary>
        private string HoldOrReadOnly(CadDocument document)
        {
            if (!LocksFiles || document.IsReadOnly || !document.HasFile || document.FileLock != null)
            {
                return null;
            }

            CadDrawingLock held = CadDrawingLock.TryTake(document.FileName, out string taken);

            if (taken != null)
            {
                document.OpenedReadOnly(taken);
                return taken;
            }

            document.LockFile(held);
            return null;
        }

        /// <summary>A save found the drawing's hold lost and its file written by another: said, and shown as read-only.</summary>
        private void OnOverwritten(string why)
        {
            Say(why);
            RebuildRows();
            RaiseModified();
        }

        /// <summary>Says on the command line of the drawing shown why it was opened read-only; nothing for null.</summary>
        private void SayOpenedReadOnly(string why)
        {
            if (why != null)
            {
                Say(CadTexts.Format("ui.main.opened-read-only", why));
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

        /// <summary>
        /// Saves each file, so that one that cannot be saved keeps none of the others from it; gives the drawings not saved, each
        /// taken as it is now, as one may be closed before they are named. With <paramref name="stopAtCancel"/>, as a closing
        /// has, a Save As answered with Cancel ends the saving there: no other is saved or asked about.
        /// </summary>
        private List<CadDocument> SaveEach(IEnumerable<KnownFile> files, bool stopAtCancel = false)
        {
            var failed = new List<CadDocument>();
            _savingMany = true;

            try
            {
                foreach (KnownFile file in files)
                {
                    CadDocument document = file.Document;
                    _saveAsCancelled = false;

                    if (document != null && !SaveFile(file))
                    {
                        failed.Add(document);

                        if (stopAtCancel && _saveAsCancelled)
                        {
                            break;
                        }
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
        private void SayNotSaved(IReadOnlyList<CadDocument> failed)
        {
            if (failed.Count == 0)
            {
                return;
            }

            string line = CadTexts.Format("ui.main.not-saved-2", string.Join(", ", failed.Select(d => d.Title)));
            Say(line);

            if (failed.Any(d => d.IsReadOnly))
            {
                Warn(line + Environment.NewLine + Environment.NewLine + CadDrawingLock.WriteProtectedNotice);
            }
        }

        // Set while several drawings are saved one after another: their refusals are said once, at the end.
        private bool _savingMany;

        // Whether the Save As a save asked for reached a save, and whether it was answered with Cancel instead.
        private bool _saveAsTried;
        private bool _saveAsCancelled;

        /// <summary>Opens a file read-only for a plugin, as <see cref="OpenForRemote"/> opens one.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the file cannot be opened; the message is what the command line said.</exception>
        internal CadDocument OpenReadOnlyForRemote(string path) => OpenForRemote(path, true);
    }
}
