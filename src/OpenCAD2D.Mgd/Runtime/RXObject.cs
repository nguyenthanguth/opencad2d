using System;

namespace OpenCAD2D.Runtime
{
    /// <summary>An object that has a class, as AutoCAD's <c>RXObject</c>.</summary>
    public abstract class RXObject : DisposableWrapper, ICloneable
    {
        private protected RXObject()
            : base(false) { }

        // An object of a tool's own to dispose of, which the shared classes and dictionaries are not.
        private protected RXObject(bool autoDelete)
            : base(autoDelete) { }

        /// <summary>Gives the class of a .NET type: <c>RXObject.GetClass(typeof(Line))</c> is AcDbLine; null for no such.</summary>
        /// <param name="type">The type.</param>
        /// <returns>The class.</returns>
        public static RXClass GetClass(Type type) =>
            type == null ? throw new NullReferenceException() : RXClasses.Of(type);

        // What stands for the parts of an object, the one protocol extension there is.
        private static readonly IntPtr PartsOfAnObject = 1;

        /// <summary>
        /// Gives what answers for a protocol of the object: the parts of an entity (<c>AssocPersSubentityIdPE</c>), which
        /// <see cref="Create"/> makes an object of; zero for any other protocol.
        /// </summary>
        /// <param name="protocolClass">The class of the protocol.</param>
        /// <returns>What <see cref="Create"/> takes, or zero.</returns>
        public IntPtr QueryX(RXClass protocolClass) =>
            this is DatabaseServices.Entity
            && protocolClass == GetClass(typeof(DatabaseServices.AssocPersSubentityIdPE))
                ? PartsOfAnObject
                : IntPtr.Zero;

        /// <summary>Makes the object <see cref="QueryX"/> answered with.</summary>
        /// <param name="unmanagedPointer">What it answered.</param>
        /// <param name="autoDelete">Ignored: there is nothing to delete.</param>
        /// <returns>The object.</returns>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for anything else: no other pointer stands for an object.</exception>
        public static RXObject Create(IntPtr unmanagedPointer, bool autoDelete) =>
            unmanagedPointer == PartsOfAnObject
                ? new DatabaseServices.AssocPersSubentityIdPE()
                : throw new Exception(ErrorStatus.NotImplementedYet, "A wrapper has no native object behind it.");

        /// <summary>Gives the class of the object.</summary>
        /// <returns>The class.</returns>
        public RXClass GetRXClass() => Kind;

        // The class of the object itself, which for one of a drawing is the drawing's object's.
        private protected virtual RXClass Kind => RXClasses.Of(GetType());

        /// <summary>Gives a copy; null, as AutoCAD 2021 gives for a class that has no copy.</summary>
        /// <returns>Null.</returns>
        public virtual object Clone() => null;

        /// <summary>Compares with another object; 0, as AutoCAD 2021 answers for classes.</summary>
        /// <param name="obj">The other.</param>
        /// <returns>0.</returns>
        public int CompareTo(object obj) => 0;

        /// <summary>Refuses with eNotApplicable: an object of a class has nothing to take from another.</summary>
        /// <param name="source">The other.</param>
        public virtual void CopyFrom(RXObject source) => throw new Exception(ErrorStatus.NotApplicable);
    }
}
