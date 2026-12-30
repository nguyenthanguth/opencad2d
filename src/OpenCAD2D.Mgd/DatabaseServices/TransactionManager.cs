using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The transactions of one drawing, as AutoCAD's <c>TransactionManager</c>.</summary>
    public class TransactionManager
    {
        private readonly Database _database;
        private readonly List<Transaction> _stack = new List<Transaction>();

        // The wrappers the transactions hold open, one an object, and those ObjectId.Open opened.
        private readonly Dictionary<ulong, DBObject> _held = new Dictionary<ulong, DBObject>();

        // Those of other drawings in the background, by their ids: two drawings number their objects alike.
        private Dictionary<ObjectId, DBObject> _others;
        private readonly List<DBObject> _byThemselves = new List<DBObject>();

        internal TransactionManager(Database database) => _database = database;

        internal Database Database => _database;

        /// <summary>Gets the innermost transaction, an <see cref="OpenCloseTransaction"/> not counted; null with none.</summary>
        public virtual Transaction TopTransaction => _stack.LastOrDefault(t => !(t is OpenCloseTransaction));

        /// <summary>Gets how many transactions are open, the <see cref="OpenCloseTransaction"/>s not counted.</summary>
        public virtual int NumberOfActiveTransactions => _stack.Count(t => !(t is OpenCloseTransaction));

        /// <summary>Gets how many objects the transactions hold open.</summary>
        public virtual int NumberOfOpenedObjects => _held.Count + (_others?.Count ?? 0);

        /// <summary>Starts a transaction, inside the one open where there is one.</summary>
        /// <returns>The transaction, to <see cref="Transaction.Commit"/> and dispose.</returns>
        public virtual Transaction StartTransaction() => Start(new Transaction(this));

        /// <summary>Starts an <see cref="OpenCloseTransaction"/>.</summary>
        /// <returns>The transaction.</returns>
        public virtual OpenCloseTransaction StartOpenCloseTransaction()
        {
            var transaction = new OpenCloseTransaction(this);
            Start(transaction);
            return transaction;
        }

        /// <summary>Gets an object through the innermost transaction; eNoActiveTransactions with none.</summary>
        /// <param name="id">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        /// <returns>The object.</returns>
        public virtual DBObject GetObject(ObjectId id, OpenMode mode) => GetObject(id, mode, false, false);

        /// <summary>Gets an object through the innermost transaction.</summary>
        /// <param name="id">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <returns>The object.</returns>
        public virtual DBObject GetObject(ObjectId id, OpenMode mode, bool openErased) =>
            GetObject(id, mode, openErased, false);

        /// <summary>Gets an object through the innermost transaction.</summary>
        /// <param name="id">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <param name="forceOpenOnLockedLayer">Whether an entity of a locked layer is opened for write.</param>
        /// <returns>The object.</returns>
        public virtual DBObject GetObject(ObjectId id, OpenMode mode, bool openErased, bool forceOpenOnLockedLayer) =>
            (TopTransaction ?? throw new Exception(ErrorStatus.NoActiveTransactions)).GetObject(
                id,
                mode,
                openErased,
                forceOpenOnLockedLayer
            );

        /// <summary>Tells the innermost transaction of an object just appended to the drawing.</summary>
        /// <param name="obj">The object.</param>
        /// <param name="add">True to tell it; false does nothing.</param>
        public virtual void AddNewlyCreatedDBObject(DBObject obj, bool add) =>
            (TopTransaction ?? throw new Exception(ErrorStatus.NotInDatabase)).AddNewlyCreatedDBObject(obj, add);

        /// <summary>
        /// Asks for what the transaction changes to be drawn at the next flush, as AutoCAD's does. It does nothing:
        /// OpenCAD2D draws a change once it is made.
        /// </summary>
        public virtual void QueueForGraphicsFlush() { }

        internal DBObject Held(ulong handle) => _held.GetValueOrDefault(handle);

        // What the abort of the transaction open now takes back besides the drawing; nothing where none is open.
        internal void WhenAborted(Action undo)
        {
            if (_stack.Count > 0 && _database.RecordsUndo)
            {
                Innermost.OnAbort(undo);
            }
        }

        // Whether a Transaction, not an OpenCloseTransaction, holds the wrapper: what AutoCAD 2021 calls resident.
        internal bool Resides(DBObject wrapper) =>
            ReferenceEquals(Held(wrapper.Number), wrapper)
            && _stack.Any(t => !(t is OpenCloseTransaction) && t.Holds(wrapper));

        // An object another Open holds is not exchanged under it.
        internal void RequireFree(ulong handle)
        {
            DBObject other = _byThemselves.Find(w => w.Number == handle);

            if (other != null)
            {
                throw new Exception(other.IsWriteEnabled ? ErrorStatus.WasOpenForWrite : ErrorStatus.WasOpenForRead);
            }
        }

        // The ids of two objects were exchanged: their wrappers change places, and back where the transaction is aborted.
        internal void Swapped(DBObject one, ulong second)
        {
            ulong first = one.Number;
            DBObject other = Held(second);
            Swap(one, second);

            if (_stack.Count > 0 && _database.RecordsUndo)
            {
                Innermost.OnAbort(() =>
                {
                    _held.Remove(first);
                    _held.Remove(second);
                    Rebind(one, first);

                    if (other != null)
                    {
                        Rebind(other, second);
                    }
                });
            }
        }

        private void Rebind(DBObject wrapper, ulong handle)
        {
            wrapper.Bind(_database, handle);
            Hold(wrapper);
        }

        internal void Hold(DBObject wrapper)
        {
            if (wrapper.Home == null || ReferenceEquals(wrapper.Home, _database))
            {
                _held[wrapper.Number] = wrapper;
            }
            else
            {
                (_others ??= new Dictionary<ObjectId, DBObject>())[new ObjectId(wrapper.Home, wrapper.Number)] =
                    wrapper;
            }
        }

        // The wrapper a transaction of this drawing holds of an object, of this drawing or of another.
        internal DBObject Held(ObjectId id) =>
            ReferenceEquals(id.Database, _database) ? Held(id.Number)
            : id.Database != null && _others != null && _others.TryGetValue(id, out DBObject other) ? other
            : null;

        internal void Release(DBObject wrapper)
        {
            Closing(wrapper, true);
            wrapper.IsReadEnabled = false;
            wrapper.IsWriteEnabled = false;
            wrapper.OpenedErased = false;
            wrapper.IsNewObject = false;
            wrapper.Closed();

            if (_held.TryGetValue(wrapper.Number, out DBObject held) && ReferenceEquals(held, wrapper))
            {
                _held.Remove(wrapper.Number);
            }
            else if (wrapper.Home != null && !ReferenceEquals(wrapper.Home, _database))
            {
                _others?.Remove(new ObjectId(wrapper.Home, wrapper.Number));
            }
        }

        // Tells an ObjectOverrule that an object is closed, with what was done to it taken back or not. A throw here
        // cannot refuse any more.
        private static void Closing(DBObject wrapper, bool keep)
        {
            if (Overruled.First<ObjectOverrule>(wrapper) is not { } overrule)
            {
                return;
            }

            if (!keep)
            {
                Overruled.Change(overrule, "Cancel", () => overrule.Cancel(wrapper));
            }

            Overruled.Change(overrule, "Close", () => overrule.Close(wrapper));
        }

        // A transaction below the one given, outermost first.
        internal IEnumerable<Transaction> Below(Transaction transaction) =>
            _stack.TakeWhile(t => !ReferenceEquals(t, transaction));

        internal bool IsInnermost(Transaction transaction) =>
            _stack.Count > 0 && ReferenceEquals(_stack[_stack.Count - 1], transaction);

        // Whether no Transaction was started inside the one given: an OpenCloseTransaction left open there does not hold up
        // its commit or abort, as in AutoCAD 2021.
        internal bool MayEnd(Transaction transaction) =>
            ReferenceEquals(
                _stack.LastOrDefault(t => ReferenceEquals(t, transaction) || !(t is OpenCloseTransaction)),
                transaction
            );

        internal Transaction Innermost => _stack[_stack.Count - 1];

        internal void Remove(Transaction transaction) => _stack.Remove(transaction);

        // An object just appended: held by the innermost transaction, else open until it is closed.
        internal void Appended(DBObject wrapper)
        {
            wrapper.JustAppended = true;
            wrapper.IsReadEnabled = true;
            wrapper.IsWriteEnabled = true;
            wrapper.Appended();

            if (_stack.Count > 0)
            {
                Hold(wrapper);
                Innermost.Opened(wrapper, true);
            }
            else
            {
                wrapper.OpenedByItself = true;
                _database.OnOwner(() => wrapper.Level = _database.Document?.OpenForEdit("Open"));
                _byThemselves.Add(wrapper);
            }
        }

        // What an open asks of an object: whether it is there, and whether it may be written. Gives the object found.
        internal DxfDBObject Check(ObjectId id, OpenMode mode, bool openErased, bool force)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (!ReferenceEquals(id.Database, _database))
            {
                // As AutoCAD 2021: a drawing in the background opens the objects of another in the background, never
                // those of a drawing the app shows, and a document none of either.
                return Opens(id.Database)
                    ? id.Database.TransactionManager.Check(id, mode, openErased, force)
                    : throw new Exception(ErrorStatus.NotFromThisDocument);
            }

            DxfDBObject found = _database.Find(id.Number, out bool gone);

            if ((found == null || gone || found.IsErased) && !openErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            if (mode == OpenMode.ForWrite)
            {
                CheckWrite(id.Number, found, force);
            }

            return found;
        }

        internal bool Opens(Database other) =>
            !other.IsDisposed
            && (ReferenceEquals(other.ReferencedBy, _database) || (!_database.IsShown && !other.IsShown));

        // The number is asked beside the object: one that U has taken out of the drawing no longer says its handle.
        private void CheckWrite(ulong number, DxfDBObject found, bool force, bool given = false)
        {
            // An object whose events run is not opened for write, nor any while U or REDO is told.
            if (!given && _database.Refuses)
            {
                _database.RequireNotNotifying(number);
            }

            if (!(found is DxfEntity entity) || entity.IsErased)
            {
                return;
            }

            // The look-up that found the object asked the thread.
            DxfLayerTable layers = _database.Current.LayerTable;

            if (!force && layers.Has(entity.Layer) && layers[entity.Layer].IsLocked)
            {
                throw new Exception(ErrorStatus.OnLockedLayer);
            }

            if (_database.Document?.CheckChange(entity) is string refused)
            {
                throw new Exception(ErrorStatus.NotAllowedForThisProxy, refused);
            }
        }

        internal DBObject Open(ObjectId id, OpenMode mode, bool openErased, bool force)
        {
            DxfDBObject found = Check(id, mode, openErased, force);

            if (Held(id.Number) is DBObject held)
            {
                held.OpenedErased |= openErased;

                if (mode == OpenMode.ForWrite && !held.IsWriteEnabled)
                {
                    Upgrade(held, force);
                }

                return held;
            }

            foreach (DBObject other in _byThemselves)
            {
                if (other.Number == id.Number && (other.IsWriteEnabled || mode == OpenMode.ForWrite))
                {
                    throw new Exception(
                        other.IsWriteEnabled ? ErrorStatus.WasOpenForWrite : ErrorStatus.WasOpenForRead
                    );
                }
            }

            DBObject wrapper = _database.Wrap(id.Number, found);
            wrapper.OpenedByItself = true;
            wrapper.IsReadEnabled = true;
            wrapper.OpenedErased = openErased;

            // An ObjectOverrule that throws refuses the open.
            Overruled.First<ObjectOverrule>(wrapper)?.Open(wrapper, mode);

            if (mode == OpenMode.ForWrite)
            {
                wrapper.IsWriteEnabled = true;
                _database.OnOwner(() => wrapper.Level = _database.Document?.OpenForEdit("Open"));
            }

            _byThemselves.Add(wrapper);
            return wrapper;
        }

        // An object of no drawing takes the id of one ObjectId.Open opened, and its open with it.
        internal void HandOver(DBObject old, DBObject made, ulong handle)
        {
            made.Bind(_database, handle);
            made.IsReadEnabled = true;
            made.IsWriteEnabled = true;
            made.IsNewObject = false;
            made.OpenedByItself = true;
            made.Level = old.Level;
            old.OpenedByItself = false;
            old.Level = null;
            int at = _byThemselves.IndexOf(old);

            if (at >= 0)
            {
                _byThemselves[at] = made;
                return;
            }

            // Held by an OpenCloseTransaction: as AutoCAD 2021, the newcomer is open on its own, for the tool to close.
            _held.Remove(handle);

            foreach (Transaction transaction in _stack)
            {
                transaction.Forget(old);
            }

            _database.OnOwner(() => made.Level = _database.Document?.OpenForEdit("Open"));
            _byThemselves.Add(made);
        }

        // The wrappers of two ids that changed places take each other's.
        internal void Swap(DBObject one, ulong second)
        {
            ulong first = one.Number;
            DBObject held = Held(first);
            DBObject other = Held(second) ?? _byThemselves.Find(w => w.Number == second);
            _held.Remove(first);
            _held.Remove(second);
            one.Bind(_database, second);

            if (ReferenceEquals(held, one))
            {
                Hold(one);
            }

            if (other != null)
            {
                other.Bind(_database, first);

                if (!other.OpenedByItself)
                {
                    Hold(other);
                }
            }
        }

        // An object appended into this drawing that a transaction of another takes over.
        internal void Adopted(DBObject wrapper)
        {
            _byThemselves.Remove(wrapper);
            wrapper.OpenedByItself = false;
        }

        internal void Close(DBObject wrapper, bool keep)
        {
            if (keep)
            {
                wrapper.BeforeClose();
            }

            Closing(wrapper, keep);
            _byThemselves.Remove(wrapper);
            CadDocument.CadOpenLevel level = wrapper.Level;
            Database home = keep && wrapper.IsWriteEnabled ? wrapper.Home : null;
            OpenedObject opened = home == null ? default : wrapper.AsOpened;
            wrapper.Level = null;
            wrapper.IsReadEnabled = false;
            wrapper.IsWriteEnabled = false;
            wrapper.OpenedErased = false;
            wrapper.IsNewObject = false;
            wrapper.IsDisposed = true;
            wrapper.Closed();

            HashSet<ulong> outer = home?.BeginReport();
            End(level, keep);
            home?.EndReport(outer, new[] { opened });
        }

        // Ends a level of the open edit, which changes the drawing and tells of it.
        internal void End(CadDocument.CadOpenLevel level, bool keep)
        {
            if (level == null)
            {
                return;
            }

            _database.OnOwner(() =>
            {
                if (keep)
                {
                    level.Commit();
                }
                else
                {
                    level.Abort();
                }
            });
        }

        internal void Upgrade(DBObject wrapper, bool force)
        {
            // The object a handler of the drawing was given is opened for write by itself, and closed after the handlers.
            bool given = wrapper.IsGiven && !wrapper.OpenedByItself && _database.MayUpgradeGiven(wrapper.Number);
            CheckWrite(wrapper.Number, _database.Find(wrapper.Number), force, given);
            wrapper.IsWriteEnabled = true;

            if (given)
            {
                wrapper.OpenedByItself = true;
                _database.OnOwner(() => wrapper.Level = _database.Document?.OpenForEdit("Open"));
                _byThemselves.Add(wrapper);
                _database.Upgraded(wrapper);
                return;
            }

            if (wrapper.OpenedByItself)
            {
                _database.OnOwner(() => wrapper.Level ??= _database.Document?.OpenForEdit("Open"));
            }
            else if (_stack.Count > 0)
            {
                Innermost.Opened(wrapper, true);
            }
        }

        internal void Downgrade(DBObject wrapper)
        {
            // As AutoCAD 2021: an object a Transaction holds stays open for write.
            if (wrapper.OpenedByItself || TopTransaction == null)
            {
                wrapper.IsWriteEnabled = false;
            }
        }

        // The drawing is gone under what is open: every transaction is over, nothing kept and nothing taken back.
        internal void Abandon(string why)
        {
            while (_stack.Count > 0)
            {
                Innermost.Abandon(why);
            }

            foreach (DBObject wrapper in _byThemselves.ToArray())
            {
                wrapper.Level = null;
                Close(wrapper, false);
            }
        }

        // The drawing is disposed: what is open ends.
        internal void End()
        {
            while (_stack.Count > 0)
            {
                Innermost.Dispose();
            }

            foreach (DBObject wrapper in _byThemselves.ToArray())
            {
                Close(wrapper, false);
            }
        }

        private Transaction Start(Transaction transaction)
        {
            if (_database.Document is CadDocument document)
            {
                _database.OnOwner(() =>
                {
                    // Inside a command its step is opened now, so that an edit made before the transaction first writes is
                    // one of it.
                    HostApplicationServices.SessionFor(document)?.OpenUndoStep();
                    transaction.Level = document.OpenForEdit("Transaction");
                });
            }

            _stack.Add(transaction);
            transaction.Run = ToolRun.Current;
            transaction.Run?.Started(transaction);
            return transaction;
        }
    }

    // An object opened for write as its close finds it: what the events of one no step told of go by.
    internal readonly struct OpenedObject
    {
        internal OpenedObject(ulong handle, bool appended, bool toggled, bool erased, bool written, bool received)
        {
            Received = received;
            Handle = handle;
            Appended = appended;
            Toggled = toggled;
            Erased = erased;
            Written = written;
        }

        internal ulong Handle { get; }

        internal bool Appended { get; }

        internal bool Toggled { get; }

        internal bool Erased { get; }

        internal bool Written { get; }

        // A table or a dictionary that was added to, which AutoCAD 2021 does not tell modified for it.
        internal bool Received { get; }
    }

    /// <summary>
    /// A group of changes kept or taken back as one, as AutoCAD's <c>Transaction</c>: <see cref="Commit"/> keeps them;
    /// <see cref="Abort"/>, or a dispose with no commit, gives the drawing back as it was. Transactions nest, and the
    /// outermost commit makes one undo step, or part of the running command's.
    /// </summary>
    public class Transaction : IDisposable
    {
        private readonly TransactionManager _manager;

        // The objects the transaction holds, each with whether it opened it for write; walked in no order that shows.
        private readonly Dictionary<DBObject, bool> _opened = new Dictionary<DBObject, bool>(
            ReferenceEqualityComparer.Instance
        );
        private bool _done;
        private List<Action> _onAbort;

        // Why the transaction is over, where its command or its drawing ended it and not the tool; null otherwise.
        private string _over;

        internal Transaction(TransactionManager manager) => _manager = manager;

        internal ToolRun Run { get; set; }

        /// <summary>Gets the manager the transaction is of.</summary>
        public virtual TransactionManager TransactionManager => _manager;

        /// <summary>Gets how many objects the transaction holds open.</summary>
        public virtual int NumberOfOpenedObjects => _opened.Count;

        internal CadDocument.CadOpenLevel Level { get; set; }

        /// <summary>Gets an object, open until the transaction ends.</summary>
        /// <param name="id">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        /// <returns>The object.</returns>
        public virtual DBObject GetObject(ObjectId id, OpenMode mode) => GetObject(id, mode, false, false);

        /// <summary>Gets an object, open until the transaction ends.</summary>
        /// <param name="id">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <returns>The object.</returns>
        public virtual DBObject GetObject(ObjectId id, OpenMode mode, bool openErased) =>
            GetObject(id, mode, openErased, false);

        /// <summary>Gets an object, open until the transaction ends.</summary>
        /// <param name="id">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        /// <param name="openErased">Whether an erased object is opened.</param>
        /// <param name="forceOpenOnLockedLayer">Whether an entity of a locked layer is opened for write.</param>
        /// <returns>The object.</returns>
        public virtual DBObject GetObject(ObjectId id, OpenMode mode, bool openErased, bool forceOpenOnLockedLayer)
        {
            RequireActive();
            // As AutoCAD 2021, one a transaction holds already is given again though it was erased since. An object of
            // another drawing is held here, in a wrapper of this manager's own.
            DBObject wrapper = _manager.Held(id);
            DxfDBObject found = _manager.Check(id, mode, openErased || wrapper != null, forceOpenOnLockedLayer);

            bool held = wrapper != null;

            if (!held)
            {
                wrapper = id.Database.Wrap(id.Number, found);
                wrapper.IsReadEnabled = true;
            }

            // An ObjectOverrule that throws refuses the open.
            Overruled.First<ObjectOverrule>(wrapper)?.Open(wrapper, mode);

            if (!held)
            {
                _manager.Hold(wrapper);
            }

            bool write = mode == OpenMode.ForWrite;
            wrapper.IsWriteEnabled |= write;
            wrapper.OpenedErased |= openErased;
            Opened(wrapper, write);
            return wrapper;
        }

        /// <summary>Tells the transaction of an object just appended to the drawing.</summary>
        /// <param name="obj">The object.</param>
        /// <param name="add">True to tell it; false does nothing.</param>
        public virtual void AddNewlyCreatedDBObject(DBObject obj, bool add)
        {
            ArgumentNullException.ThrowIfNull(obj);
            RequireActive();

            if (!add)
            {
                return;
            }

            if (obj.Home == null)
            {
                throw new Exception(ErrorStatus.NotInDatabase);
            }

            if (!obj.IsNewObject)
            {
                throw new Exception(ErrorStatus.NotNewlyCreated);
            }

            // One appended into another drawing opened here, which has no transaction of its own, is this one's to close.
            if (obj.OpenedByItself && !ReferenceEquals(obj.Home, _manager.Database))
            {
                obj.Home.TransactionManager.Adopted(obj);
            }

            _manager.Hold(obj);
            Opened(obj, true);

            // As AutoCAD 2021, what an OpenCloseTransaction is told of stays new until it is closed.
            if (!(this is OpenCloseTransaction))
            {
                obj.IsNewObject = false;
            }
        }

        /// <summary>Keeps what was changed and closes the objects.</summary>
        public virtual void Commit()
        {
            RequireInnermost();
            Finish(true);
        }

        /// <summary>Takes back what was changed and closes the objects.</summary>
        public virtual void Abort()
        {
            RequireInnermost();
            Finish(false);
        }

        /// <summary>Aborts the transaction where it was not committed, those started inside it first.</summary>
        public void Dispose()
        {
            if (!_done)
            {
                while (!_manager.IsInnermost(this))
                {
                    // One started inside a transaction that is ended for the tool is told the same.
                    _manager.Innermost._over ??= _over;
                    _manager.Innermost.Dispose();
                }

                Finish(false);
            }

            GC.SuppressFinalize(this);
        }

        internal bool Holds(DBObject wrapper) => _opened.ContainsKey(wrapper);

        internal void Forget(DBObject wrapper) => _opened.Remove(wrapper);

        private bool Wrote(DBObject wrapper) => _opened.TryGetValue(wrapper, out bool written) && written;

        // What to do where this transaction, or the one it is committed into, is aborted; the latest first.
        internal void OnAbort(Action undo) => (_onAbort ??= new List<Action>()).Add(undo);

        internal void Opened(DBObject wrapper, bool written)
        {
            if (written)
            {
                _opened[wrapper] = true;
            }
            else
            {
                _opened.TryAdd(wrapper, false);
            }
        }

        // Aborted for the tool, which is told why where it goes on with the transaction.
        internal void Stop(string why)
        {
            if (!_done)
            {
                _over = why;
                Dispose();
            }
        }

        // Over with nothing written: the drawing is gone.
        internal void Abandon(string why)
        {
            _over = why;
            Level = null;
            Finish(false);
        }

        private void RequireActive()
        {
            if (_over != null)
            {
                throw new Exception(ErrorStatus.NotOpenForWrite, _over);
            }

            if (_done)
            {
                throw new InvalidOperationException("The transaction has ended.");
            }
        }

        private void RequireInnermost()
        {
            RequireActive();

            if (!_manager.MayEnd(this))
            {
                throw new InvalidOperationException("A transaction started inside this one is still open.");
            }
        }

        private static bool Outer(Transaction[] below, DBObject wrapper) => below.Any(t => t.Holds(wrapper));

        private static bool OuterWrote(Transaction[] below, DBObject wrapper) => below.Any(t => t.Wrote(wrapper));

        // Whether any drawing the transaction wrote in is listened to: nothing is gathered for one that is not.
        private bool AnyHeard()
        {
            if (_manager.Database.IsHeard)
            {
                return true;
            }

            // An object of another drawing opened here.
            foreach (DBObject wrapper in _opened.Keys)
            {
                if (wrapper.Database is Database other && !ReferenceEquals(other, _manager.Database) && other.IsHeard)
                {
                    return true;
                }
            }

            return false;
        }

        private void Finish(bool keep)
        {
            // The objects are closed by the outermost commit (and by that of an OpenCloseTransaction), before the edit ends;
            // in the order of their handles, so that what closing draws takes its handles the same way each time.
            if (keep && (this is OpenCloseTransaction || !_manager.Below(this).Any()))
            {
                foreach (
                    DBObject wrapper in _opened
                        .Where(o => o.Value)
                        .Select(o => o.Key)
                        .Where(w => w.Database != null)
                        .OrderBy(w => w.Number)
                        .ToArray()
                )
                {
                    wrapper.BeforeClose();
                }
            }

            if (!keep && Overrule.Added.Count > 0)
            {
                foreach (
                    DBObject wrapper in _opened
                        .Where(o => o.Value)
                        .Select(o => o.Key)
                        .Where(w => w.Database != null)
                        .OrderBy(w => w.Number)
                        .ToArray()
                )
                {
                    if (Overruled.First<ObjectOverrule>(wrapper) is { } overrule)
                    {
                        Overruled.Change(overrule, "Cancel", () => overrule.Cancel(wrapper));
                    }
                }
            }

            // What an abort takes back is told once the drawing is back.
            List<DBObject> taken = keep
                ? null
                : _opened
                    .Where(o => o.Value && o.Key.Database != null)
                    .Select(o => o.Key)
                    .OrderBy(w => w.Number)
                    .ToList();
            // What the outermost commit wrote is told where no step tells it, drawing by drawing.
            var reports =
                keep && (this is OpenCloseTransaction || !_manager.Below(this).Any()) && AnyHeard()
                    ? _opened
                        .Where(o => o.Value && o.Key.Database != null)
                        .Select(o => o.Key)
                        .OrderBy(w => w.Number)
                        .GroupBy(w => w.Database)
                        .Select(g => (Database: g.Key, Objects: g.Select(w => w.AsOpened).ToList()))
                        .ToList()
                    : null;
            _done = true;
            Run?.Finished(this);
            Transaction[] below = _manager.Below(this).ToArray();
            _manager.Remove(this);

            try
            {
                var outer = reports?.Select(r => r.Database.BeginReport()).ToList();
                _manager.End(Level, keep);

                for (int i = 0; i < (reports?.Count ?? 0); i++)
                {
                    reports[i].Database.EndReport(outer[i], reports[i].Objects);
                }

                foreach (DBObject wrapper in taken ?? Enumerable.Empty<DBObject>())
                {
                    wrapper.Database.Aborted(wrapper.ObjectId.Number);
                }
            }
            finally
            {
                // The objects of an OpenCloseTransaction are closed with it; those of a Transaction go to the one around it.
                Transaction parent = this is OpenCloseTransaction || below.Length == 0 ? null : below[below.Length - 1];

                if (!keep)
                {
                    for (int i = (_onAbort?.Count ?? 0) - 1; i >= 0; i--)
                    {
                        _onAbort[i]();
                    }
                }
                else if (parent != null && _onAbort != null)
                {
                    _onAbort.ForEach(parent.OnAbort);
                }

                foreach (KeyValuePair<DBObject, bool> held in _opened)
                {
                    if (parent != null && keep)
                    {
                        parent.Opened(held.Key, held.Value);
                    }
                    // The outermost transaction releases what it holds, with nothing below to ask.
                    else if (below.Length == 0 || !Outer(below, held.Key))
                    {
                        _manager.Release(held.Key);
                    }
                    else if (held.Value && !OuterWrote(below, held.Key))
                    {
                        held.Key.IsWriteEnabled = false;
                    }
                }
            }
        }
    }

    /// <summary>
    /// A transaction whose objects are its own to close, as AutoCAD's <c>OpenCloseTransaction</c>: not counted by the manager
    /// and not its <see cref="TransactionManager.TopTransaction"/>.
    /// </summary>
    public class OpenCloseTransaction : Transaction
    {
        internal OpenCloseTransaction(TransactionManager manager)
            : base(manager) { }
    }
}
