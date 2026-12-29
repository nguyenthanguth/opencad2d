using System;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// What is disposed of, as AutoCAD's <c>DisposableWrapper</c>. There is no native object behind one of ours:
    /// <see cref="Dispose()"/> marks it disposed, and two of them are equal only when they are one, unless the class says
    /// otherwise (a <c>Color</c> compares its colour).
    /// </summary>
    public abstract class DisposableWrapper : MarshalByRefObject, IDisposable
    {
        // There is one of each for every tool, so a tool's using must not end it: AutoCAD gives a new wrapper each time.
        private readonly bool _shared;

        /// <summary>Makes an object of the tool's own, which <see cref="AutoDelete"/> says.</summary>
        protected DisposableWrapper() => AutoDelete = true;

        // The classes and dictionaries, which are the library's and not the tool's to delete.
        private protected DisposableWrapper(bool autoDelete)
        {
            AutoDelete = autoDelete;
            _shared = !autoDelete;
        }

        /// <summary>Gets whether disposing the object ends it: true for one the tool made, false once it is disposed.</summary>
        public bool AutoDelete { get; private set; }

        /// <summary>Gets whether <see cref="Dispose()"/> was called.</summary>
        public bool IsDisposed { get; internal set; }

        /// <summary>Gets whether two are both null, or one object.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they are.</returns>
        public static bool operator ==(DisposableWrapper a, DisposableWrapper b) => ReferenceEquals(a, b);

        /// <summary>Gets whether two are not one object.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they are not.</returns>
        public static bool operator !=(DisposableWrapper a, DisposableWrapper b) => !ReferenceEquals(a, b);

        /// <summary>
        /// Marks the object disposed; a second call does nothing, and so does a call on an object the library shares between
        /// all tools (a class, the class dictionary, the dynamic linker).
        /// </summary>
        public void Dispose()
        {
            if (!IsDisposed && !_shared)
            {
                Dispose(true);
            }

            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        public override bool Equals(object obj) => ReferenceEquals(this, obj);

        /// <inheritdoc/>
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

        /// <summary>Ends the object; a class of a tool's own lets go of what it holds here.</summary>
        /// <param name="A_0">True when <see cref="Dispose()"/> was called.</param>
        protected virtual void Dispose(bool A_0)
        {
            IsDisposed = true;
            AutoDelete = false;
        }
    }
}
