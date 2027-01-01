using System;
using System.IO;

namespace OpenCAD2D
{
    public sealed partial class CadDocument
    {
        // The hold on the file of a drawing that is open for editing; null for none, as in a program that opens a drawing to read it.
        private CadDrawingLock _fileLock;

        // Set by the host that shows or edits drawings: the file a save gives the drawing is then held too.
        private bool _locksFile;

        /// <summary>The hold on the drawing's file; null for none.</summary>
        internal CadDrawingLock FileLock => _fileLock;

        /// <summary>
        /// Gets whether the drawing was opened read-only, as AutoCAD's WRITESTAT 0 and ActiveX <c>ReadOnly</c> say: it can be
        /// edited, but <see cref="Save()"/> and a save to its own file are refused with "Drawing file is write protected.".
        /// Saving it to another file makes it a drawing like any other. A drawing held open also becomes so at a save that finds
        /// the hold lost, as after the machine slept, and the file written by another since.
        /// </summary>
        public bool IsReadOnly { get; private set; }

        /// <summary>Why the drawing was opened read-only, as "D:\plan.dwg is currently in use by an.tran, OTHER-PC."; null where it was asked for, or it is not read-only.</summary>
        internal string ReadOnlyReason { get; private set; }

        /// <summary>Whether the drawing is read-only because a save found its hold lost; read again from its file it is not.</summary>
        internal bool HoldWasLost { get; private set; }

        /// <summary>Marks a drawing just opened as read-only, saying why where another program or the file's attribute made it so.</summary>
        internal void OpenedReadOnly(string why = null)
        {
            IsReadOnly = true;
            ReadOnlyReason = why;
        }

        /// <summary>
        /// Holds the drawing's file, and the file of each later save, so that others are told it is open
        /// (<see cref="CadDrawingLock"/>), until <see cref="UnlockFile"/>. A drawing with no file is held from its first save,
        /// one opened read-only from a save to another file.
        /// </summary>
        internal void LockFile()
        {
            _locksFile = true;

            if (_fileLock == null && _hasPath && !IsReadOnly)
            {
                // AutoCAD writes no .dwl beside a DXF it opens, only beside one it has saved.
                _fileLock = CadDrawingLock.Take(
                    FileName,
                    !FileName.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)
                );
            }
        }

        /// <summary>
        /// Holds the drawing's file as <see cref="LockFile()"/> does, with the hold taken before the file was read
        /// (<see cref="CadDrawingLock.TryTake"/>) or the one the document it is read again in place of had; null for none. A hold
        /// of another file, or one the drawing may not have, is let go.
        /// </summary>
        internal void LockFile(CadDrawingLock held)
        {
            if (
                held != null
                && _fileLock == null
                && _hasPath
                && !IsReadOnly
                && CadPaths.CompareFiles(held.Path, FileName) == CadFileComparison.Same
            )
            {
                _fileLock = held;
            }
            else
            {
                held?.Dispose();
            }

            LockFile();
        }

        /// <summary>Gives up the hold without letting the file go, for the document that reads it again; null for none.</summary>
        internal CadDrawingLock YieldLock()
        {
            CadDrawingLock held = _fileLock;
            _fileLock = null;
            return held;
        }

        /// <summary>Lets the file go, as closing the drawing does: the .dwl and .dwl2 written for it are removed.</summary>
        internal void UnlockFile()
        {
            _locksFile = false;
            _fileLock?.Dispose();
            _fileLock = null;
        }

        /// <summary>Raised when a save finds the drawing's hold lost and its file written by another, with the sentence that says so.</summary>
        internal event Action<string> Overwritten;

        /// <summary>
        /// Makes the drawing read-only from now where its hold was lost and its file written since
        /// (<see cref="CadDrawingLock.IsOverwritten"/>), so that a save does not take the other's work away: Save As keeps both.
        /// </summary>
        internal void CheckHold()
        {
            if (_fileLock == null || !_fileLock.IsOverwritten())
            {
                return;
            }

            string why = CadTexts.Format("cmd.document.was-changed-by-another-program-after", FileName);
            _fileLock.Dispose();
            _fileLock = null;
            HoldWasLost = true;
            OpenedReadOnly(why);
            Overwritten?.Invoke(why);
        }

        /// <summary>Refuses a save that AutoCAD would, before anything of it is done.</summary>
        /// <exception cref="UnauthorizedAccessException">Thrown when the drawing is read-only and the file is its own, or the app's drawing is saved over a file with the read-only attribute.</exception>
        private void ThrowIfWriteProtected(string full)
        {
            string file = CadSettingsFile.LongIfNeeded(full);

            if (_fileLock != null && CadPaths.CompareFiles(_fileLock.Path, full) == CadFileComparison.Same)
            {
                CheckHold();
            }

            if (
                (IsReadOnly && _hasPath && CadPaths.CompareFiles(FileName, full) == CadFileComparison.Same)
                || (_locksFile && File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReadOnly) != 0)
            )
            {
                throw new UnauthorizedAccessException(CadDrawingLock.WriteProtected);
            }
        }

        /// <summary>
        /// Keeps the drawing's own file held while a save writes its new one beside it, lets it go only as that takes its
        /// place, and holds it again on disposal; null where <paramref name="full"/> is another file.
        /// </summary>
        private Rehold ReleasedToWrite(string full)
        {
            if (_fileLock == null || CadPaths.CompareFiles(_fileLock.Path, full) != CadFileComparison.Same)
            {
                return null;
            }

            return new Rehold(_fileLock);
        }

        /// <summary>The drawing has been saved to a file, its own from now: it may be written again, and that file is held, the old one let go.</summary>
        private void SavedTo()
        {
            IsReadOnly = false;
            ReadOnlyReason = null;
            HoldWasLost = false;

            if (_locksFile)
            {
                // Taken anew, so that the notes say when it was saved, as AutoCAD writes them again at QSAVE.
                _fileLock?.Dispose();
                _fileLock = CadDrawingLock.Take(FileName, notes: true);
            }
        }

        /// <summary>The file let go while another takes its place, and held again with that.</summary>
        internal sealed class LetGoFor : IDisposable
        {
            private readonly CadDrawingLock _lock;

            internal LetGoFor(CadDrawingLock held)
            {
                _lock = held;
                held.Release();
            }

            /// <summary>Set once the new file is in place: the hold then goes by it. One that failed may have left another's file there.</summary>
            internal bool Placed { get; set; }

            public void Dispose()
            {
                if (Placed)
                {
                    // Before the hold, so that what another writes before it is taken is noticed.
                    _lock.Wrote();
                }

                _lock.Hold();
            }
        }

        private sealed class Rehold : IDisposable
        {
            private readonly CadDrawingLock _lock;

            // Another drawing saved during this save, from its progress say, puts back what this one set.
            private readonly Func<string, LetGoFor> _outer = CadDrawingFile.Replacing;

            public Rehold(CadDrawingLock held)
            {
                _lock = held;
                CadDrawingFile.Replacing = path =>
                    CadPaths.CompareFiles(held.Path, path) == CadFileComparison.Same ? new LetGoFor(held) : null;
            }

            public void Dispose()
            {
                CadDrawingFile.Replacing = _outer;
                _lock.Hold();
            }
        }
    }
}
