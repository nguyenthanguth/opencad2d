using System;
using System.Collections.Generic;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>A drawing locked by <see cref="Document.LockDocument()"/>; disposing of it lets go.</summary>
    public sealed class DocumentLock : IDisposable
    {
        private readonly List<DocumentLock> _held;

        internal DocumentLock(List<DocumentLock> held, DocumentLockMode mode)
        {
            _held = held;
            Mode = mode;
        }

        internal DocumentLockMode Mode { get; }

        /// <summary>Lets go of the drawing; a second call does nothing.</summary>
        public void Dispose()
        {
            if (_held.Remove(this) && _held.Count == 0)
            {
                // What a button of a tool's palette drew is followed by the drawing's keyboard.
                CadCodeHost.Palettes?.GiveKeyboardBack(false);
            }
        }
    }
}
