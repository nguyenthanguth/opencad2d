using System;
using System.Globalization;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// Which object of which drawing, as AutoCAD's <c>ObjectId</c>: a value that stays good through U, REDO and the drawing
    /// read back. An object erased, undone or appended in a transaction aborted stays valid and is erased
    /// (<see cref="IsErased"/>); the ids of a drawing disposed are not valid.
    /// </summary>
    public readonly partial struct ObjectId : IEquatable<ObjectId>, IComparable<ObjectId>
    {
        private readonly Database _database;
        private readonly ulong _handle;

        internal ObjectId(Database database, ulong handle)
        {
            _database = handle == 0 ? null : database;
            _handle = handle;
        }

        /// <summary>The id of no object.</summary>
        public static ObjectId Null => default;

        /// <summary>Gets whether it names no object.</summary>
        public bool IsNull => _handle == 0;

        /// <summary>Gets whether it names an object of a drawing that is there: false for <see cref="Null"/> and after the drawing is disposed.</summary>
        public bool IsValid => _database != null && !_database.IsDisposed;

        /// <summary>Gets whether the object is erased, or no longer in the drawing; true for <see cref="Null"/>, as AutoCAD says.</summary>
        public bool IsErased => _database == null || (!_database.IsDisposed && _database.IsErased(_handle));

        /// <summary>Gets the handle of the object, 0 for <see cref="Null"/>.</summary>
        public Handle Handle => new Handle((long)_handle);

        /// <summary>Gets the drawing, null for <see cref="Null"/>.</summary>
        public Database Database => _database;

        /// <summary>Gets the class of the object; <c>AcRxObject</c> for <see cref="Null"/>.</summary>
        public RXClass ObjectClass => _database == null ? RXClasses.Named("AcRxObject") : _database.ClassOf(_handle);

        internal ulong Number => _handle;

        /// <summary>Whether two ids name the same object of the same drawing.</summary>
        /// <param name="a">An id.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they do.</returns>
        public static bool operator ==(ObjectId a, ObjectId b) => a.Equals(b);

        /// <summary>Whether two ids differ.</summary>
        /// <param name="a">An id.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(ObjectId a, ObjectId b) => !a.Equals(b);

        /// <summary>Whether an id comes before another by handle.</summary>
        /// <param name="value1">An id.</param>
        /// <param name="value2">Another.</param>
        /// <returns>True where it does.</returns>
        public static bool operator <(ObjectId value1, ObjectId value2) => value1.CompareTo(value2) < 0;

        /// <summary>Whether an id comes after another by handle.</summary>
        /// <param name="value1">An id.</param>
        /// <param name="value2">Another.</param>
        /// <returns>True where it does.</returns>
        public static bool operator >(ObjectId value1, ObjectId value2) => value1.CompareTo(value2) > 0;

        /// <summary>
        /// Opens the object without a transaction, as AutoCAD's <c>Open</c>: <see cref="DBObject.Close"/> keeps what was
        /// written, <see cref="DBObject.Cancel"/> takes it back.
        /// </summary>
        /// <param name="mode">What it is opened for.</param>
        /// <returns>The object.</returns>
        public DBObject Open(OpenMode mode) => Open(mode, false, false);

        /// <summary>Opens the object without a transaction.</summary>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <returns>The object.</returns>
        public DBObject Open(OpenMode mode, bool openErased) => Open(mode, openErased, false);

        /// <summary>Opens the object without a transaction.</summary>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <param name="forceOpenOnLockedLayer">Whether an entity of a locked layer is opened for write.</param>
        /// <returns>The object.</returns>
        public DBObject Open(OpenMode mode, bool openErased, bool forceOpenOnLockedLayer)
        {
            Require();
            return _database.TransactionManager.Open(this, mode, openErased, forceOpenOnLockedLayer);
        }

        /// <summary>Gets the object through the transaction open now in its drawing; with none, AutoCAD's <c>NullReferenceException</c>.</summary>
        /// <param name="mode">What it is opened for.</param>
        /// <returns>The object.</returns>
        public DBObject GetObject(OpenMode mode) => GetObject(mode, false, false);

        /// <summary>Gets the object through the transaction open now in its drawing.</summary>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <returns>The object.</returns>
        public DBObject GetObject(OpenMode mode, bool openErased) => GetObject(mode, openErased, false);

        /// <summary>Gets the object through the transaction open now in its drawing.</summary>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <param name="forceOpenOnLockedLayer">Whether an entity of a locked layer is opened for write.</param>
        /// <returns>The object.</returns>
        public DBObject GetObject(OpenMode mode, bool openErased, bool forceOpenOnLockedLayer)
        {
            Require();
            Transaction top = _database.TransactionManager.TopTransaction
                ?? throw new NullReferenceException("No transaction is open in the drawing of the object.");
            return top.GetObject(this, mode, openErased, forceOpenOnLockedLayer);
        }

        /// <summary>Whether another id names the same object of the same drawing.</summary>
        /// <param name="other">The other id.</param>
        /// <returns>True where it does.</returns>
        public bool Equals(ObjectId other) => _handle == other._handle && ReferenceEquals(_database, other._database);

        /// <summary>Whether an object is an id of the same object.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is ObjectId id && Equals(id);

        /// <summary>The hash of the handle and the drawing.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => HashCode.Combine(_handle, _database);

        /// <summary>Orders ids by their handles.</summary>
        /// <param name="other">The other id.</param>
        /// <returns>Below, at or above zero.</returns>
        public int CompareTo(ObjectId other) => _handle.CompareTo(other._handle);

        /// <summary>The id in words, as <c>(337)</c>: AutoCAD writes an address there.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => "(" + _handle.ToString(CultureInfo.InvariantCulture) + ")";

        private void Require()
        {
            if (_database == null)
            {
                throw new OpenCAD2D.Runtime.Exception(ErrorStatus.NullObjectId);
            }
        }
    }
}
