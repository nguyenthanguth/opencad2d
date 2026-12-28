using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An object of a drawing, as AutoCAD's <c>DBObject</c>: a wrapper that is read and written while it is open. After its
    /// transaction ends it still reads what the drawing has of the object, and a write is refused with eNotOpenForWrite,
    /// where AutoCAD 2021 stops with a fatal error.
    /// </summary>
    public abstract class DBObject : IDisposable
    {
        // The object while it is in no drawing; null once it is, when it is found by its handle each time.
        private DxfDBObject _own;

        private protected DBObject(DxfDBObject own)
        {
            _own = own;
            IsReadEnabled = true;
            IsWriteEnabled = true;
            IsNewObject = true;
        }

        private protected DBObject(Database database, ulong handle)
        {
            Home = database;
            Number = handle;
        }

        /// <summary>Gets the id of the object; <see cref="ObjectId.Null"/> while it is in no drawing.</summary>
        public ObjectId ObjectId => Home == null ? ObjectId.Null : new ObjectId(Home, Number);

        /// <summary>Gets <see cref="ObjectId"/>.</summary>
        public virtual ObjectId Id => ObjectId;

        /// <summary>Gets the handle of the object, 0 while it is in no drawing.</summary>
        public Handle Handle => new Handle((long)Number);

        /// <summary>Gets the drawing the object is in; null while it is in none.</summary>
        public Database Database => Home;

        /// <summary>Gets the id of what holds the object: the block of an entity, the table of a record.</summary>
        public virtual ObjectId OwnerId => Home == null ? ObjectId.Null : Home.IdOfHandle(Dxf.OwnerHandle);

        /// <summary>Gets whether the object is erased, or no longer in the drawing.</summary>
        public bool IsErased => Home != null && Home.IsErased(Number);

        /// <summary>Gets whether the object is open to be read.</summary>
        public bool IsReadEnabled { get; internal set; }

        /// <summary>Gets whether the object is open to be changed.</summary>
        public bool IsWriteEnabled { get; internal set; }

        /// <summary>Gets whether the object was made and not yet closed.</summary>
        public bool IsNewObject { get; internal set; }

        /// <summary>Gets whether the wrapper was closed (<see cref="Close"/>) or disposed while in no drawing.</summary>
        public bool IsDisposed { get; internal set; }

        internal Database Home { get; private set; }

        internal ulong Number { get; private set; }

        // The level of the open edit and whether ObjectId.Open opened the object, for Close and Cancel to end.
        internal bool OpenedByItself { get; set; }

        internal CadDocument.CadOpenLevel Level { get; set; }

        internal DxfDBObject Dxf
        {
            get
            {
                // AutoCAD 2021 gives this for a read of an object after its Close.
                if (IsDisposed)
                {
                    throw new NullReferenceException("The object is closed.");
                }

                return Home == null ? _own : Home.Find(Number) ?? throw new Exception(ErrorStatus.NotInDatabase);
            }
        }

        /// <summary>Opens an object opened for read so that it can be changed.</summary>
        public void UpgradeOpen()
        {
            if (!IsReadEnabled)
            {
                throw new Exception(ErrorStatus.NotOpenForRead);
            }

            if (!IsWriteEnabled)
            {
                Home.TransactionManager.Upgrade(this, false);
            }
        }

        /// <summary>
        /// Takes an object opened for write back to read. As in AutoCAD 2021 an object a <see cref="Transaction"/> opened stays
        /// open for write until the transaction ends.
        /// </summary>
        public void DowngradeOpen()
        {
            if (!IsWriteEnabled)
            {
                throw new Exception(ErrorStatus.WasNotOpenForWrite);
            }

            if (Home != null)
            {
                Home.TransactionManager.Downgrade(this);
            }
        }

        /// <summary>Erases the object; an abort of its transaction brings it back.</summary>
        public void Erase() => Erase(true);

        /// <summary>Erases the object, or brings an erased one back.</summary>
        /// <param name="erasing">True to erase, false to bring back.</param>
        public void Erase(bool erasing)
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            RequireWrite();

            // U or an abort took the object away: there is nothing of the drawing left to erase or bring back.
            if (Home.IsGone(Number))
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            Home.OnOwner(() => Home.Erase(Dxf, erasing));
        }

        /// <summary>Closes an object <see cref="ObjectId.Open(OpenMode)"/> opened, what was written kept.</summary>
        public void Close()
        {
            if (IsDisposed)
            {
                return;
            }

            if (Home == null)
            {
                IsDisposed = true;
            }
            else if (OpenedByItself)
            {
                Home.TransactionManager.Close(this, true);
            }
        }

        /// <summary>Closes an object <see cref="ObjectId.Open(OpenMode)"/> opened, what was written since taken back.</summary>
        public void Cancel()
        {
            if (!OpenedByItself || IsDisposed)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "Only an object ObjectId.Open opened is cancelled yet."
                );
            }

            Home.TransactionManager.Close(this, false);
        }

        /// <summary>Closes an object <see cref="ObjectId.Open(OpenMode)"/> opened; an object of a transaction is the transaction's to close.</summary>
        public void Dispose()
        {
            if (OpenedByItself)
            {
                Close();
            }
        }

        internal void Bind(Database database, ulong handle)
        {
            Home = database;
            Number = handle;
            _own = null;
        }

        private protected void RequireWrite()
        {
            if (IsDisposed)
            {
                throw new NullReferenceException("The object is closed.");
            }

            Home?.RefuseIfOver();

            if (!IsWriteEnabled)
            {
                throw new Exception(ErrorStatus.NotOpenForWrite);
            }
        }

        // Writes into the object: refused where it is not open for write; told to the open edit before, so that an abort and
        // U have what was there.
        private protected void Change<T>(Action<T> write)
            where T : DxfDBObject
        {
            RequireWrite();

            if (Home == null)
            {
                T made = (T)Dxf;
                Refusals.Run(() => write(made));
                return;
            }

            DxfDBObject found = Home.Find(Number, out bool gone) ?? throw new Exception(ErrorStatus.NotInDatabase);

            if (gone || found.IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            T dxf = (T)found;
            Home.OnOwner(() =>
            {
                Home.Changing(dxf);
                Refusals.Run(() => write(dxf));
            });
        }
    }

    /// <summary>An object of a class that has no wrapper of its own yet.</summary>
    internal sealed class OtherObject : DBObject
    {
        internal OtherObject(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>What the library refuses, told as AutoCAD's exception.</summary>
    internal static class Refusals
    {
        internal static void Run(Action call)
        {
            try
            {
                call();
            }
            catch (ArgumentException refused)
            {
                throw new Exception(ErrorStatus.InvalidInput, refused.Message);
            }
            catch (InvalidOperationException refused)
            {
                throw new Exception(ErrorStatus.InvalidInput, refused.Message);
            }
        }
    }
}
