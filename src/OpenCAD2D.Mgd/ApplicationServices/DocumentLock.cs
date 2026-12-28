using System;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>A drawing locked by <see cref="Document.LockDocument"/>; disposing of it lets go.</summary>
    public sealed class DocumentLock : IDisposable
    {
        internal DocumentLock() { }

        /// <summary>Lets go of the drawing.</summary>
        public void Dispose() { }
    }
}
