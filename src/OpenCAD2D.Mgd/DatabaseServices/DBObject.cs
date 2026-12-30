using System;
using GeometryHelper.Dxf;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An object of a drawing, as AutoCAD's <c>DBObject</c>: a wrapper that is read and written while it is open. After its
    /// transaction ends it still reads what the drawing has of the object, and a write is refused with eNotOpenForWrite,
    /// where AutoCAD 2021 stops with a fatal error.
    /// </summary>
    public abstract partial class DBObject : Drawable
    {
        // The object while it is in no drawing; null once it is, when it is found by its handle.
        private DxfDBObject _own;

        // The drawing's cell of the handle, how often it had changed when this wrapper last looked, the class of the library
        // the object was first found as and the thread that asked. The cell's object is read again while it is the one seen,
        // the drawing is the one the cells are of (U, REDO, an abort and a read give another) and the object still stands for
        // its record there (CadDocument.Stands), so that nothing has to be told of a change: what is kept answers for
        // itself. A cell is kept and not an object, so that a wrapper a tool holds keeps no state of a drawing that the
        // drawing itself has let go.
        private Database.Met _kept;

        // Whether the handlers were told that the object is about to be written, since it was opened.
        private bool _toldOpening;
        private int _seen;
        private Type _kind;
        private int _keptOn;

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
        public override ObjectId Id => ObjectId;

        /// <summary>Gets whether the object is one a drawing keeps: true of every object of a drawing's classes.</summary>
        public override bool IsPersistent => true;

        /// <summary>Gets the handle of the object, 0 while it is in no drawing.</summary>
        public Handle Handle => new Handle((long)Number);

        /// <summary>Gets the drawing the object is in; null while it is in none.</summary>
        public Database Database => Home;

        /// <summary>Gets the id of what holds the object: the block of an entity, the table of a record.</summary>
        public virtual ObjectId OwnerId
        {
            get => Home == null ? ObjectId.Null : Home.IdOfHandle(Dxf.OwnerHandle);
            set
            {
                if (value != OwnerId)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "An object is not given another owner yet.");
                }
            }
        }

        /// <summary>Gets whether the object is erased, or no longer in the drawing.</summary>
        public bool IsErased => Home != null && Home.IsErased(Number);

        /// <summary>Gets whether the object is open to be read.</summary>
        public bool IsReadEnabled { get; internal set; }

        /// <summary>Gets whether the object is open to be changed.</summary>
        public bool IsWriteEnabled { get; internal set; }

        /// <summary>Gets whether the object was made and not yet closed.</summary>
        public bool IsNewObject { get; internal set; }

        internal Database Home { get; private set; }

        internal ulong Number { get; private set; }

        // Whether an event gave the object to a handler, which may then upgrade it; whether it was appended since it was
        // opened; whether SetObjectIdsInFlux was called.
        internal bool IsGiven { get; set; }

        internal bool JustAppended { get; set; }

        private bool _idsInFlux;

        // Whether a record or an entry was added to this table or dictionary since it was opened.
        internal bool ReceivedChild { get; set; }

        // What the close of a written object is told by, where no step tells it.
        internal OpenedObject AsOpened =>
            new OpenedObject(Number, JustAppended, _eraseToggled, IsErased, _modified, ReceivedChild);

        // The level of the open edit and whether ObjectId.Open opened the object, for Close and Cancel to end.
        internal bool OpenedByItself { get; set; }

        // Opened with openErased: an erased object is written through this wrapper, as AutoCAD 2021 writes one.
        internal bool OpenedErased { get; set; }

        internal CadDocument.CadOpenLevel Level { get; set; }

        // The wrapper is closed: what was changed while it was open is forgotten.
        internal void Closed()
        {
            _toldOpening = false;
            JustAppended = false;
            ReceivedChild = false;
            Settle();
        }

        internal DxfDBObject Dxf
        {
            get
            {
                // AutoCAD 2021 gives this for a read of an object after its Close.
                if (IsDisposed)
                {
                    throw new NullReferenceException("The object is closed.");
                }

                if (Home == null)
                {
                    return _own;
                }

                Database.Met kept = _kept;
                return kept != null && Home.Still(kept, _seen, _keptOn) ? kept.Object : LookUp();
            }
        }

        // Keeps what a look-up or an open just found.
        internal void Keep(DxfDBObject found)
        {
            _kept = Home.MetOf(Number, found);
            _kind ??= found.GetType();
            // Where the cell holds something else than what was found, it is looked up each time.
            _seen = ReferenceEquals(_kept.Object, found) ? _kept.Changes : -1;
            _keptOn = Environment.CurrentManagedThreadId;
        }

        private DxfDBObject LookUp()
        {
            DxfDBObject found = Home.Find(Number) ?? throw new Exception(ErrorStatus.NotInDatabase);
            RequireSameKind(found);
            Keep(found);
            return found;
        }

        // A command may put an object of another kind under the handle (a 2D polyline made a lightweight one): this wrapper
        // is of the kind before and reads nothing of it, until U brings the kind back.
        private void RequireSameKind(DxfDBObject found)
        {
            if (_kind != null && !_kind.IsInstanceOfType(found))
            {
                throw new Exception(
                    ErrorStatus.NotThatKindOfClass,
                    "The object under the handle is of another kind now: open it again."
                );
            }
        }

        /// <summary>Opens an object opened for read so that it can be changed.</summary>
        public void UpgradeOpen()
        {
            // AutoCAD 2021: an object of no drawing is open for write as it is.
            if (Home == null && !IsDisposed)
            {
                throw new Exception(ErrorStatus.WasOpenForWrite);
            }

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
            if (Home == null && !IsDisposed)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (!IsWriteEnabled)
            {
                throw new Exception(ErrorStatus.WasNotOpenForWrite);
            }

            Home.TransactionManager.Downgrade(this);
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
            TellOpening();

            // U or an abort took the object away: there is nothing of the drawing left to erase or bring back.
            if (Home.IsGone(Number))
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            // An ObjectOverrule is told, and a throw of its refuses; one that erases the object itself is not told again.
            if (OwnOf<Action<bool>>.For(this) == null && Overruled.First<ObjectOverrule>(this) is { } first)
            {
                OwnOf<Action<bool>>.With(this, _ => { }, () => first.Erase(this, erasing));
            }

            bool was = IsErased;
            Home.OnOwner(() => Home.Erase(Dxf, erasing));
            _eraseToggled ^= was != erasing;
            _modified = true;
        }

        /// <summary>
        /// Closes an object <see cref="ObjectId.Open(OpenMode)"/> opened, what was written kept; eNoDatabase for one in no
        /// drawing, which is disposed of instead.
        /// </summary>
        public void Close()
        {
            if (IsDisposed)
            {
                return;
            }

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (OpenedByItself)
            {
                Home.TransactionManager.Close(this, true);
            }
            else if (Home.TransactionManager.TopTransaction == null)
            {
                Closing();
            }
        }

        /// <summary>Closes an object <see cref="ObjectId.Open(OpenMode)"/> opened, what was written since taken back.</summary>
        public void Cancel()
        {
            if (Home == null && !IsDisposed)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (!OpenedByItself || IsDisposed)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "Only an object ObjectId.Open opened is cancelled yet."
                );
            }

            Home.TransactionManager.Close(this, false);
        }

        // What Dispose does: an object ObjectId.Open opened is closed; one of a transaction is the transaction's to close.
        /// <inheritdoc/>
        protected override void Dispose(bool A_0)
        {
            if (OpenedByItself)
            {
                Close();
            }
            else if (Home == null)
            {
                IsDisposed = true;
            }
        }

        private protected override RXClass Kind => Home?.ClassOf(Number) ?? RXClasses.Of(Dxf);

        // A wrapper of an object in no drawing that the library made: a copy, a piece of an explode.
        internal static DBObject Detached(DxfDBObject own)
        {
            DBObject made = ObjectClasses.Wrap(null, 0, own);
            made._own = own;
            made.IsReadEnabled = true;
            made.IsWriteEnabled = true;
            made.IsNewObject = true;
            (made as Entity)?.KeepsAll();
            return made;
        }

        // The data of an object in no drawing, made anew where the library cannot turn it into the drawing's own.
        private protected void Remake(DxfDBObject own) => _own = own;

        internal void Bind(Database database, ulong handle)
        {
            Home = database;
            Number = handle;
            // What was of no drawing is what the handle names now. A wrapper moved to another handle looks it up, and keeps
            // of the other only of what kind it is.
            _kept = null;

            if (_own != null)
            {
                Keep(_own);
                _own = null;
            }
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
                _modified = true;
                return;
            }

            DxfDBObject found = Home.Find(Number, out bool gone) ?? throw new Exception(ErrorStatus.NotInDatabase);

            if (gone || (found.IsErased && !OpenedErased))
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            RequireSameKind(found);
            T dxf = (T)found;
            TellOpening();
            Home.OnOwner(() =>
            {
                Home.Changing(dxf);
                Refusals.Run(() => write(dxf));
            });
            _modified = true;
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
            catch (NotSupportedException refused)
            {
                throw new Exception(ErrorStatus.NotApplicable, refused.Message);
            }
        }
    }
}
