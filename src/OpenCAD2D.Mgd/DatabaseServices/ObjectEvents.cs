using System;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What an event of one object of a drawing is told, as AutoCAD's <c>ObjectEventArgs</c>.</summary>
    public sealed class ObjectEventArgs : EventArgs
    {
        internal ObjectEventArgs(DBObject dbObject) => DBObject = dbObject;

        /// <summary>Gets the object, open for read.</summary>
        public DBObject DBObject { get; }
    }

    /// <summary>What the erasing or bringing back of an object is told, as AutoCAD's <c>ObjectErasedEventArgs</c>.</summary>
    public sealed class ObjectErasedEventArgs : EventArgs
    {
        internal ObjectErasedEventArgs(DBObject dbObject, bool erased)
        {
            DBObject = dbObject;
            Erased = erased;
        }

        /// <summary>Gets the object, open for read.</summary>
        public DBObject DBObject { get; }

        /// <summary>Gets whether the object was erased; false where it was brought back.</summary>
        public bool Erased { get; }
    }

    /// <summary>What the close of an object is told, as AutoCAD's <c>ObjectClosedEventArgs</c>.</summary>
    public sealed class ObjectClosedEventArgs : EventArgs
    {
        internal ObjectClosedEventArgs(ObjectId id) => Id = id;

        /// <summary>Gets the object closed.</summary>
        public ObjectId Id { get; }
    }

    /// <summary>What a save is told, as AutoCAD's <c>DatabaseIOEventArgs</c>.</summary>
    public sealed class DatabaseIOEventArgs : EventArgs
    {
        internal DatabaseIOEventArgs(string fileName) => FileName = fileName;

        /// <summary>Gets the file written.</summary>
        public string FileName { get; }
    }

    /// <summary>Handles an event of one object of a drawing.</summary>
    /// <param name="sender">The drawing, or the object the handler hangs on.</param>
    /// <param name="e">The object.</param>
    public delegate void ObjectEventHandler(object sender, ObjectEventArgs e);

    /// <summary>Handles the erasing or bringing back of an object.</summary>
    /// <param name="sender">The drawing, or the object the handler hangs on.</param>
    /// <param name="e">The object, and which of the two.</param>
    public delegate void ObjectErasedEventHandler(object sender, ObjectErasedEventArgs e);

    /// <summary>Handles the close of an object.</summary>
    /// <param name="sender">Null, as in AutoCAD 2021.</param>
    /// <param name="e">The object closed.</param>
    public delegate void ObjectClosedEventHandler(object sender, ObjectClosedEventArgs e);

    /// <summary>Handles an event of a save.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The file.</param>
    public delegate void DatabaseIOEventHandler(object sender, DatabaseIOEventArgs e);
}
