using System;

namespace OpenCAD2D.Mcp
{
    /// <summary>The file of the drawing held as the app and AutoCAD hold one (<see cref="CadDrawingLock"/>).</summary>
    internal sealed partial class LocalBackend
    {
        /// <summary>Why the drawing is open read-only; null where it is not.</summary>
        public string ReadOnlyReason =>
            Document.IsReadOnly ? Document.ReadOnlyReason ?? CadDrawingLock.WriteProtected : null;

        /// <summary>
        /// Holds the drawing's file until <see cref="Dispose"/>, and that of each save: others are told it is open. A file
        /// another holds, a read-only one, or one written since <paramref name="read"/> was taken before it was read, is
        /// opened read-only instead, so that it is not saved over.
        /// </summary>
        internal void Lock((long Written, long Size)? read = null)
        {
            string taken = Path == null ? null : CadDrawingLock.TakenSince(Path, read);

            if (taken != null)
            {
                Document.OpenedReadOnly(taken);
            }

            Document.LockFile();
        }

        /// <summary>Lets the drawing's file go.</summary>
        internal void Unlock() => Document.UnlockFile();

        /// <summary>Refuses a save of a drawing opened read-only to its own file, saying why and what to do.</summary>
        private void ThrowIfReadOnly()
        {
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
