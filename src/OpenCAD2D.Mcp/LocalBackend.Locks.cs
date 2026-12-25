using System;
using System.Collections.Generic;

namespace OpenCAD2D.Mcp
{
    /// <summary>The file of the drawing held as the app and AutoCAD hold one (<see cref="CadDrawingLock"/>).</summary>
    internal sealed partial class LocalBackend
    {
        /// <summary>What of the drawing's file could not be read, a sentence each.</summary>
        public IReadOnlyList<string> ReadLosses => Document.ReadLosses;

        /// <summary>Why the drawing is open read-only; null where it is not.</summary>
        public string ReadOnlyReason =>
            Document.IsReadOnly ? Document.ReadOnlyReason ?? CadDrawingLock.WriteProtected : null;

        /// <summary>
        /// Holds the drawing's file until <see cref="Dispose"/>, and that of each save: others are told it is open.
        /// <paramref name="held"/> is the hold taken before the file was read, <paramref name="taken"/> why there is none: a
        /// file another holds or a read-only one is opened read-only instead, so that it is not saved over.
        /// </summary>
        internal void Lock(CadDrawingLock held, string taken)
        {
            if (taken != null)
            {
                Document.OpenedReadOnly(taken);
            }

            Document.LockFile(held);
        }

        /// <summary>Holds the drawing's file again, or a new drawing from its first save, as <see cref="Lock(CadDrawingLock, string)"/> does.</summary>
        internal void Lock()
        {
            string taken = null;
            CadDrawingLock held = Path == null ? null : CadDrawingLock.TryTake(Path, out taken);
            Lock(held, taken);
        }

        /// <summary>Lets the drawing's file go.</summary>
        internal void Unlock() => Document.UnlockFile();

        /// <summary>Refuses a save of a drawing opened read-only to its own file, saying why and what to do.</summary>
        private void ThrowIfReadOnly()
        {
            Document.CheckHold();

            if (Document.IsReadOnly)
            {
                string why = Document.ReadOnlyReason == null ? string.Empty : " " + Document.ReadOnlyReason;
                throw new InvalidOperationException(CadDrawingLock.WriteProtected + why + " Give save another path.");
            }
        }

        /// <summary>Lets the drawing's file go.</summary>
        public void Dispose() => Unlock();
    }
}
