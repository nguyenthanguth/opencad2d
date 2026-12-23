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

        /// <summary>
        /// Gets whether the drawing was opened read-only, as AutoCAD's WRITESTAT 0 and ActiveX <c>ReadOnly</c> say: it can be
        /// edited, but <see cref="Save()"/> and a save to its own file are refused with "Drawing file is write protected.".
        /// Saving it to another file makes it a drawing like any other.
        /// </summary>
        public bool IsReadOnly { get; private set; }

        /// <summary>Why the drawing was opened read-only, as "D:\plan.dwg is currently in use by an.tran, OTHER-PC."; null where it was asked for, or it is not read-only.</summary>
        internal string ReadOnlyReason { get; private set; }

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

        /// <summary>Lets the file go, as closing the drawing does: the .dwl and .dwl2 written for it are removed.</summary>
        internal void UnlockFile()
        {
            _locksFile = false;
            _fileLock?.Dispose();
            _fileLock = null;
        }

        /// <summary>Refuses a save that AutoCAD would, before anything of it is done.</summary>
        /// <exception cref="UnauthorizedAccessException">Thrown when the drawing is read-only and the file is its own, or the app's drawing is saved over a file with the read-only attribute.</exception>
        private void ThrowIfWriteProtected(string full)
        {
            string file = CadSettingsFile.LongIfNeeded(full);

            if (
                (IsReadOnly && _hasPath && CadPaths.CompareFiles(FileName, full) == CadFileComparison.Same)
                || (_locksFile && File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReadOnly) != 0)
            )
            {
                throw new UnauthorizedAccessException(CadDrawingLock.WriteProtected);
            }
        }

        /// <summary>Lets go of the drawing's own file while it is written over, and holds it again on disposal; null where <paramref name="full"/> is another file.</summary>
        private IDisposable ReleasedToWrite(string full)
        {
            if (_fileLock == null || CadPaths.CompareFiles(_fileLock.Path, full) != CadFileComparison.Same)
            {
                return null;
            }

            _fileLock.Release();
            return new Rehold(_fileLock);
        }

        /// <summary>The drawing has been saved to a file, its own from now: it may be written again, and that file is held, the old one let go.</summary>
        private void SavedTo()
        {
            IsReadOnly = false;
            ReadOnlyReason = null;

            if (_locksFile)
            {
                // Taken anew, so that the notes say when it was saved, as AutoCAD writes them again at QSAVE.
                _fileLock?.Dispose();
                _fileLock = CadDrawingLock.Take(FileName, notes: true);
            }
        }

        private sealed class Rehold : IDisposable
        {
            private readonly CadDrawingLock _lock;

            public Rehold(CadDrawingLock held) => _lock = held;

            public void Dispose() => _lock.Hold();
        }
    }
}
