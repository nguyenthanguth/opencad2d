using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    // The events of the objects of a drawing, AutoCAD 2021's order and arguments (measured: M29). What a change did is told by
    // OpenCAD2D.Core for every writer (a command, a grip, LISP, a plugin, Remote, U and REDO, a tool's transaction), and
    // raised here through Tell. Nothing of the drawing is watched until a tool adds a handler.
    public sealed partial class Database
    {
        private readonly EventList _openedForModify = new EventList();
        private readonly EventList _appended = new EventList();
        private readonly EventList _modified = new EventList();
        private readonly EventList _erased = new EventList();
        private readonly EventList _unappended = new EventList();
        private readonly EventList _reappended = new EventList();
        private readonly EventList _beginSave = new EventList();
        private readonly EventList _saveComplete = new EventList();
        private readonly EventList _abortSave = new EventList();
        private readonly EventList _toBeDestroyed = new EventList();

        // The handlers hung on objects, by handle: they belong to the object, not to a wrapper of it.
        private Dictionary<ulong, ObjectListeners> _listeners;
        private CadDocument _heard;

        // The objects whose events are running, which a handler may not open for write: by the database's own handlers, or by
        // the object's.
        private readonly Dictionary<ulong, ErrorStatus> _notifying = new Dictionary<ulong, ErrorStatus>();

        // Above 0 while U or REDO is told.
        private int _undoing;

        internal bool IsUndoing => _undoing > 0;

        // Whether the handlers of an object's event run now.
        internal bool IsTellingObjects => _notifying.Count > 0;

        // Whether any object is refused a write now; asked before the handle is read, at every open for write.
        internal bool Refuses => _undoing > 0 || _notifying.Count > 0;

        // As AutoCAD 2021, true while the object's own handlers run, not while the drawing's do.
        internal bool IsNotifying(ulong handle) =>
            _notifying.TryGetValue(handle, out ErrorStatus phase) && phase == ErrorStatus.WasNotifying;

        // True while the drawing's handlers are told of a change of the object, as AutoCAD 2021's IsReallyClosing.
        internal bool IsReallyClosing(ulong handle) =>
            _undoing == 0
            && _notifying.TryGetValue(handle, out ErrorStatus phase)
            && phase == ErrorStatus.WasOpenForRead;

        // The object whose Cancelled handlers run, 0 where none is.
        private ulong _cancelling;

        internal bool IsCancelling(ulong handle) => _cancelling == handle && handle != 0;

        // Asked wherever an object is opened for write: AutoCAD 2021 refuses the object whose event runs (so no handler writes
        // what called it for ever), and any write of a handler during U and REDO.
        internal void RequireNotNotifying(ulong handle)
        {
            if (_undoing > 0)
            {
                throw new Exception(ErrorStatus.WasOpenForUndo);
            }

            if (_notifying.TryGetValue(handle, out ErrorStatus refusal))
            {
                throw new Exception(refusal);
            }
        }

        // The objects given to the drawing's handlers that one of them opened for write: closed after them.
        private List<DBObject> _upgraded;

        // Whether the object given to a handler of the drawing may be opened for write: AutoCAD 2021 lets the drawing's
        // handlers upgrade it and write, and refuses the object's own (eWasNotifying) and every handler during U and REDO.
        internal bool MayUpgradeGiven(ulong handle) =>
            _undoing == 0
            && _notifying.TryGetValue(handle, out ErrorStatus phase)
            && phase == ErrorStatus.WasOpenForRead;

        internal void Upgraded(DBObject given) => (_upgraded ??= new List<DBObject>()).Add(given);

        // Closes what the handlers of one event upgraded, those from the count held before them on, so that what they wrote
        // is made and told. What was upgraded before them stays: an event raised by a handler's own write, of the same
        // object, would else close the object under the handler that is writing it.
        private void CloseUpgraded(int held)
        {
            while (_upgraded?.Count > held)
            {
                DBObject given = _upgraded[held];
                _upgraded.RemoveAt(held);

                if (!given.IsDisposed)
                {
                    TransactionManager.Close(given, true);
                }
            }
        }

        /// <summary>Raised before an object of the drawing is first written.</summary>
        public event ObjectEventHandler ObjectOpenedForModify
        {
            add => Listen(_openedForModify, value);
            remove => _openedForModify.Remove(value);
        }

        /// <summary>Raised for an object added to the drawing, once the change is made.</summary>
        public event ObjectEventHandler ObjectAppended
        {
            add => Listen(_appended, value);
            remove => _appended.Remove(value);
        }

        /// <summary>Raised for an object changed, once the change is made; for one added, after <see cref="ObjectAppended"/>.</summary>
        public event ObjectEventHandler ObjectModified
        {
            add => Listen(_modified, value);
            remove => _modified.Remove(value);
        }

        /// <summary>Raised for an object erased, or brought back (U of ERASE).</summary>
        public event ObjectErasedEventHandler ObjectErased
        {
            add => Listen(_erased, value);
            remove => _erased.Remove(value);
        }

        /// <summary>Raised as U or an abort takes back the adding of an object.</summary>
        public event ObjectEventHandler ObjectUnappended
        {
            add => Listen(_unappended, value);
            remove => _unappended.Remove(value);
        }

        /// <summary>Raised as REDO adds an object again.</summary>
        public event ObjectEventHandler ObjectReappended
        {
            add => Listen(_reappended, value);
            remove => _reappended.Remove(value);
        }

        /// <summary>Raised before the drawing is saved.</summary>
        public event DatabaseIOEventHandler BeginSave
        {
            add => Listen(_beginSave, value);
            remove => _beginSave.Remove(value);
        }

        /// <summary>Raised once the drawing is saved.</summary>
        public event DatabaseIOEventHandler SaveComplete
        {
            add => Listen(_saveComplete, value);
            remove => _saveComplete.Remove(value);
        }

        /// <summary>Raised where a save that began fails.</summary>
        public event EventHandler AbortSave
        {
            add => Listen(_abortSave, value);
            remove => _abortSave.Remove(value);
        }

        /// <summary>Raised before the drawing is closed or disposed.</summary>
        public event EventHandler DatabaseToBeDestroyed
        {
            add => Listen(_toBeDestroyed, value);
            remove => _toBeDestroyed.Remove(value);
        }

        private void Listen(EventList list, Delegate handler)
        {
            list.Add(handler);
            HearDocument();
            HoldRecords();
        }

        // The handlers of one object, made at its first.
        internal ObjectListeners ListenersOf(ulong handle)
        {
            _listeners ??= new Dictionary<ulong, ObjectListeners>();

            if (!_listeners.TryGetValue(handle, out ObjectListeners listeners))
            {
                _listeners[handle] = listeners = new ObjectListeners(filled => _heardObjects += filled ? 1 : -1);
            }

            HearDocument();
            HoldRecords();
            return listeners;
        }

        internal ObjectListeners Listeners(ulong handle) =>
            _listeners != null && _listeners.TryGetValue(handle, out ObjectListeners found) ? found : null;

        internal bool IsHeard =>
            !_openedForModify.IsEmpty
            || !_appended.IsEmpty
            || !_modified.IsEmpty
            || !_erased.IsEmpty
            || !_unappended.IsEmpty
            || !_reappended.IsEmpty
            || _heardObjects > 0;

        // How many events of single objects have a handler: counted, as a tool may have hung on many and taken them off
        // again, and every write of the drawing asks.
        private int _heardObjects;

        // Watches a document's drawing from the first handler on. A drawing in the background records no steps and tells nothing.
        private void HearDocument()
        {
            if (_heard != null || _document == null)
            {
                return;
            }

            _heard = _document;
            _heard.ObjectsStepped += OnStepped;
            _heard.ObjectsOpening += OnOpening;
            _heard.TransferHeard += OnTransfer;
            _heard.CopyingOut += OnCopyingOut;
            _heard.BeginSave += (s, e) => Told(_beginSave, e.FileName);
            _heard.SaveComplete += (s, e) => Told(_saveComplete, e.FileName);
            _heard.AbortSave += (s, e) => Told(_abortSave);
            HearClosing();
        }

        // One handler for every drawing, which finds the drawing by its document: one of each drawing's own would keep
        // every drawing that was ever listened to after it is closed.
        private static readonly DocumentCollectionEventHandler Closing = (s, e) =>
        {
            if (
                e.Document != null
                && Shown.TryGetValue(e.Document.Session.Document, out Database closing)
                && closing._heard != null
            )
            {
                closing.Destroyed();
                closing.Told(closing._disposed);
            }
        };

        private static void HearClosing()
        {
            // Taken off first, so that it is there once; added each time, which hooks the window's drawings where they
            // are others than before.
            Application.DocumentManager.DocumentToBeDestroyed -= Closing;
            Application.DocumentManager.DocumentToBeDestroyed += Closing;
        }

        private void Told(EventList list, string fileName) =>
            Tell(() => list.Invoke(h => ((DatabaseIOEventHandler)h)(this, new DatabaseIOEventArgs(fileName))));

        private void Told(EventList list) => Tell(() => list.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty)));

        private void Destroyed()
        {
            Told(_toBeDestroyed);

            if (_listeners == null)
            {
                return;
            }

            foreach (KeyValuePair<ulong, ObjectListeners> pair in _listeners.OrderBy(p => p.Key).ToArray())
            {
                if (!pair.Value.Goodbye.IsEmpty && Given(pair.Key) is DBObject gone)
                {
                    pair.Value.Goodbye.Invoke(h => ((EventHandler)h)(gone, EventArgs.Empty));
                }
            }
        }

        // The object an event gives, open for read; null where the drawing has nothing of the handle left.
        private DBObject Given(ulong handle)
        {
            DxfDBObject found = Find(handle);

            if (found == null)
            {
                return null;
            }

            DBObject made = Wrap(handle, found);
            made.IsReadEnabled = true;
            made.IsGiven = true;
            return made;
        }

        private void OnOpening(CadChangeKind kind, IReadOnlyList<string> handles)
        {
            // Nobody left: a plugin that ended took its handlers away.
            if (!IsHeard)
            {
                return;
            }

            bool undoing = kind == CadChangeKind.Undo || kind == CadChangeKind.Redo;
            Tell(() =>
            {
                foreach (string handle in handles)
                {
                    Opening(Number(handle), undoing);
                }
            });
        }

        // Before the first write of an object. Its handlers read; a write from them would come in the middle of the one that
        // is beginning, so the object is refused them.
        internal void Opening(ulong handle, bool undoing)
        {
            // What U or REDO takes out of the drawing is no longer found afterwards: it is met now, so that its events
            // have an object to give, also where no handler was there as it was added.
            if (undoing)
            {
                Find(handle);
            }

            ObjectListeners own = Listeners(handle);
            Snapshot(handle, own);

            if (_openedForModify.IsEmpty && (own == null || own.OpenedForModify.IsEmpty))
            {
                return;
            }

            if (!(Given(handle) is DBObject given))
            {
                return;
            }

            Notify(
                handle,
                undoing,
                () =>
                {
                    own?.OpenedForModify.Invoke(h => ((EventHandler)h)(given, EventArgs.Empty));
                },
                () => Raise(_openedForModify, given)
            );
        }

        private void Raise(EventList list, DBObject given) =>
            list.Invoke(h => ((ObjectEventHandler)h)(this, new ObjectEventArgs(given)));

        private void Raise(DBObject given, bool erased) =>
            _erased.Invoke(h => ((ObjectErasedEventHandler)h)(this, new ObjectErasedEventArgs(given, erased)));

        // Runs the object's own handlers, then the drawing's, with the object refused to both.
        private void Notify(ulong handle, bool undoing, Action objects, Action database)
        {
            bool already = _notifying.TryGetValue(handle, out ErrorStatus outer);
            int held = _upgraded?.Count ?? 0;
            _undoing += undoing ? 1 : 0;

            try
            {
                _notifying[handle] = ErrorStatus.WasNotifying;
                objects();
                _notifying[handle] = ErrorStatus.WasOpenForRead;
                database();
                CloseUpgraded(held);
            }
            finally
            {
                _undoing -= undoing ? 1 : 0;

                if (already)
                {
                    _notifying[handle] = outer;
                }
                else
                {
                    _notifying.Remove(handle);
                }
            }
        }

        private static ulong Number(string handle) =>
            ulong.Parse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        private void OnStepped(CadChangeKind kind, IReadOnlyList<CadObjectItem> items, bool tables)
        {
            if (!IsHeard)
            {
                _records = null;
                _before = null;
                _subWritten = null;
                _directWritten = null;
                _copied = null;
                return;
            }

            Tell(() => Stepped(kind, items, tables));
        }

        // The text of each record of the tables, by handle, so that one changed in place is told: held from the first
        // handler on, and null where nothing listens. A drawing in the background tells by what was opened for write.
        private Dictionary<ulong, string> _records;

        private void HoldRecords()
        {
            if (_records == null && _heard != null)
            {
                _records = Records(_heard.Database);
            }
        }

        private static IEnumerable<DxfSymbolTableRecord> TableRecords(DxfDatabase drawing) =>
            new IEnumerable<DxfSymbolTableRecord>[]
            {
                drawing.LayerTable,
                drawing.LinetypeTable,
                drawing.TextStyleTable,
                drawing.DimStyleTable,
                drawing.UcsTable,
                drawing.ViewTable,
                drawing.ViewportTable,
                drawing.BlockTable,
            }
                .Where(t => t != null)
                .SelectMany(t => t);

        private static Dictionary<ulong, string> Records(DxfDatabase drawing)
        {
            var found = new Dictionary<ulong, string>();

            foreach (DxfSymbolTableRecord record in TableRecords(drawing))
            {
                if (!string.IsNullOrEmpty(record.Handle))
                {
                    found[Number(record.Handle)] = CadObjectRecords.TextOf(record);
                }
            }

            return found;
        }

        // What a step did, the records changed in place among it, in the order of the handles.
        private List<(ulong Handle, CadObjectChange Change)> Changes(IReadOnlyList<CadObjectItem> items, bool tables)
        {
            var changes = items.Select(i => (Handle: Number(i.Handle), i.Change)).ToList();

            if (!tables || _records == null)
            {
                return changes;
            }

            Dictionary<ulong, string> now = Records(_heard.Database);
            var named = new HashSet<ulong>(changes.Select(c => c.Handle));
            int added = changes.Count;

            foreach (KeyValuePair<ulong, string> pair in now)
            {
                if (
                    !named.Contains(pair.Key)
                    && _records.TryGetValue(pair.Key, out string was)
                    && !string.Equals(was, pair.Value, StringComparison.Ordinal)
                )
                {
                    changes.Add((pair.Key, CadObjectChange.Modified));
                }
            }

            _records = now;

            if (changes.Count > added)
            {
                changes.Sort((a, b) => a.Handle.CompareTo(b.Handle));
            }

            return changes;
        }

        // The blocks of spaces and definitions that a step added entities to, each once: AutoCAD 2021 tells the block's
        // record modified before the entities appended to it.
        private List<ulong> Appendees(List<(ulong Handle, CadObjectChange Change)> changes, HashSet<ulong> copied)
        {
            // What a deep clone of a command appends (COPY) is told without the block, as AutoCAD 2021 tells it.
            if (_cloning != null)
            {
                return new List<ulong>();
            }

            var found = new HashSet<ulong>();

            foreach ((ulong handle, CadObjectChange change) in changes)
            {
                if (
                    change == CadObjectChange.Appended
                    && copied?.Contains(handle) != true
                    && Find(handle) is DxfEntity entity
                    && entity.Owner is DxfBlockTableRecord block
                    && !string.IsNullOrEmpty(block.Handle)
                )
                {
                    found.Add(Number(block.Handle));
                }
            }

            // A block the step made is told as appended, and one it changed as changed.
            foreach ((ulong handle, _) in found.Count == 0 ? new List<(ulong, CadObjectChange)>() : changes)
            {
                found.Remove(handle);
            }

            var owners = found.ToList();
            owners.Sort();
            return owners;
        }

        private void Stepped(CadChangeKind kind, IReadOnlyList<CadObjectItem> items, bool tables)
        {
            bool undone = kind == CadChangeKind.Undo || kind == CadChangeKind.Rollback;
            bool undoing = kind == CadChangeKind.Undo || kind == CadChangeKind.Redo;
            CadDocument document = _heard;

            // What a handler writes for an edit that is in no group is made one step with it, so that one U takes both back.
            bool group = kind == CadChangeKind.Edit && !document.IsInGroup && document.CanUndo;

            // Taken now: a handler's own write is another step, with its own.
            Dictionary<ulong, Before> before = _before;
            Dictionary<ulong, SortedSet<ulong>> subWritten = _subWritten;
            HashSet<ulong> direct = _directWritten;
            _before = null;
            _subWritten = null;
            _directWritten = null;
            HashSet<ulong> copied = _copied;
            _copied = null;

            if (group)
            {
                document.BeginGroup("Handler");
            }

            try
            {
                List<(ulong Handle, CadObjectChange Change)> changes = Changes(items, tables);
                List<ulong> appendees = kind == CadChangeKind.Edit ? Appendees(changes, copied) : null;

                foreach (ulong owner in appendees ?? new List<ulong>())
                {
                    _reported?.Add(owner);
                    Stepped(owner, CadObjectChange.Modified, kind, false, false);
                }

                foreach ((ulong handle, CadObjectChange change) in changes)
                {
                    _reported?.Add(handle);
                    Before held = null;
                    before?.TryGetValue(handle, out held);
                    List<ulong> subs = null;
                    bool holderChanged = true;

                    if (change == CadObjectChange.Modified)
                    {
                        SortedSet<ulong> written = null;
                        subWritten?.TryGetValue(handle, out written);
                        subs = ChangedSubs(handle, held, written);

                        if (subs != null)
                        {
                            // The holder is told only where it was written beside what it holds.
                            holderChanged =
                                direct?.Contains(handle) == true
                                || (
                                    written == null
                                    && held != null
                                    && !string.Equals(
                                        held.Holder,
                                        CadObjectRecords.TextOf(Find(handle)),
                                        StringComparison.Ordinal
                                    )
                                );
                        }
                    }

                    foreach (ulong sub in subs ?? new List<ulong>())
                    {
                        _reported?.Add(sub);
                        Stepped(sub, CadObjectChange.Modified, kind, undone, undoing);
                        SubModified(handle, sub, undoing);
                    }

                    if (holderChanged)
                    {
                        Stepped(handle, change, kind, undone, undoing, held);
                    }
                }
            }
            finally
            {
                if (group && document.IsInGroup)
                {
                    document.EndGroup(true);
                }
            }
        }

        private void Stepped(
            ulong handle,
            CadObjectChange change,
            CadChangeKind kind,
            bool undone,
            bool undoing,
            Before held = null
        )
        {
            ObjectListeners own = Listeners(handle);
            bool appended = change == CadObjectChange.Appended;
            bool erasing = change == CadObjectChange.Erased;
            bool unappended = erasing && undone;
            bool reappended = change == CadObjectChange.Unerased && kind == CadChangeKind.Redo;

            // Met now, for a command that is taken back to have it to give.
            if (appended)
            {
                Find(handle);
            }

            // No wrapper is made for an object nobody asks for.
            if (
                (own == null || own.IsEmpty)
                && _modified.IsEmpty
                && (!appended || _appended.IsEmpty)
                && (!(erasing || change == CadObjectChange.Unerased) || _erased.IsEmpty)
                && (!unappended || _unappended.IsEmpty)
                && (!reappended || _reappended.IsEmpty)
            )
            {
                return;
            }

            if (!(Given(handle) is DBObject given))
            {
                return;
            }

            bool xdata =
                held?.XData != null && !string.Equals(held.XData, XDataOf(given.Dxf), StringComparison.Ordinal);
            Action<EventList> tell = list => list.Invoke(h => ((EventHandler)h)(given, EventArgs.Empty));
            Notify(
                handle,
                undoing,
                () =>
                {
                    if (own == null)
                    {
                        return;
                    }

                    if (unappended)
                    {
                        tell(own.Unappended);
                    }

                    if (reappended)
                    {
                        tell(own.Reappended);
                    }

                    if (erasing || change == CadObjectChange.Unerased)
                    {
                        own.Erased.Invoke(h =>
                            ((ObjectErasedEventHandler)h)(given, new ObjectErasedEventArgs(given, erasing))
                        );
                    }

                    if (kind == CadChangeKind.Undo && change == CadObjectChange.Modified)
                    {
                        tell(own.ModifyUndone);
                    }

                    if (xdata)
                    {
                        tell(own.ModifiedXData);
                    }

                    if (!appended)
                    {
                        tell(own.Modified);
                    }
                },
                () =>
                {
                    if (appended)
                    {
                        Raise(_appended, given);
                        Raise(_modified, given);
                    }
                    else if (unappended)
                    {
                        Raise(_unappended, given);
                        Raise(_modified, given);
                        Raise(given, true);
                    }
                    else if (reappended)
                    {
                        Raise(given, false);
                        Raise(_reappended, given);
                        Raise(_modified, given);
                    }
                    else if (erasing || change == CadObjectChange.Unerased)
                    {
                        Raise(given, erasing);
                    }
                    else
                    {
                        Raise(_modified, given);
                    }
                }
            );
            Closed(own, handle);
        }

        private void Closed(ObjectListeners own, ulong handle) =>
            own?.ObjectClosed.Invoke(h =>
                ((ObjectClosedEventHandler)h)(null, new ObjectClosedEventArgs(new ObjectId(this, handle)))
            );

        // ---- What is told by comparing: the extended data and what an object holds ----

        // What an object held before it was first written, taken only where a handler asks for what it tells.
        private sealed class Before
        {
            internal string XData;
            internal string Holder;
            internal List<(ulong Handle, string Text)> Subs;
        }

        private Dictionary<ulong, Before> _before;

        // What DeepCloneObjects appended since the last step: told without the block it went into.
        private HashSet<ulong> _copied;
        private bool _deepCopying;

        internal void DeepCopied(ulong handle)
        {
            if (IsHeard)
            {
                (_copied ??= new HashSet<ulong>()).Add(handle);
            }
        }

        // What a tool wrote of an object that another holds, and the objects it wrote itself.
        private Dictionary<ulong, SortedSet<ulong>> _subWritten;
        private HashSet<ulong> _directWritten;

        // Told by Changing of an entity a tool writes: an attribute or a vertex is written with what holds it.
        internal void Writing(DxfEntity entity, DxfEntity holder)
        {
            if (!IsHeard || string.IsNullOrEmpty(holder.Handle) || string.IsNullOrEmpty(entity.Handle))
            {
                return;
            }

            ulong held = Number(holder.Handle);

            if (ReferenceEquals(entity, holder))
            {
                (_directWritten ??= new HashSet<ulong>()).Add(held);
                return;
            }

            _subWritten ??= new Dictionary<ulong, SortedSet<ulong>>();

            if (!_subWritten.TryGetValue(held, out SortedSet<ulong> subs))
            {
                _subWritten[held] = subs = new SortedSet<ulong>();
            }

            subs.Add(Number(entity.Handle));
        }

        // The attributes of a block reference, the vertices of a polyline or a mesh; null for an object that holds none.
        private static List<DxfEntity> SubsOf(DxfDBObject found) =>
            found switch
            {
                DxfBlockReference insert => insert.AttributeCollection.Cast<DxfEntity>().ToList(),
                DxfBlockTableRecord => null,
                DxfEntity and IEnumerable<DxfEntity> holder => holder.ToList(),
                _ => null,
            };

        private static string XDataOf(DxfDBObject found) =>
            found?.XData == null
                ? string.Empty
                : string.Join("\n", found.XData.Select(g => g.TypeCode + ":" + g.Value));

        private void Snapshot(ulong handle, ObjectListeners own)
        {
            bool xdata = own != null && !own.ModifiedXData.IsEmpty;
            bool subs = !_modified.IsEmpty || (own != null && !own.SubObjectModified.IsEmpty);

            if ((!xdata && !subs) || _heard == null || _before?.ContainsKey(handle) == true)
            {
                return;
            }

            DxfDBObject found = Find(handle);
            List<DxfEntity> held = subs ? SubsOf(found) : null;

            if (found == null || (!xdata && (held == null || held.Count == 0)))
            {
                return;
            }

            var before = new Before();

            if (xdata)
            {
                before.XData = XDataOf(found);
            }

            if (held != null && held.Count > 0)
            {
                before.Holder = CadObjectRecords.TextOf(found);
                before.Subs = held.Where(s => !string.IsNullOrEmpty(s.Handle))
                    .Select(s => (Number(s.Handle), CadObjectRecords.TextOf(s)))
                    .ToList();
            }

            (_before ??= new Dictionary<ulong, Before>())[handle] = before;
        }

        // The objects held that a step changed: those a tool wrote, else those whose record reads otherwise; null for none.
        private List<ulong> ChangedSubs(ulong handle, Before held, SortedSet<ulong> written)
        {
            if (written != null)
            {
                return written.ToList();
            }

            if (held?.Subs == null || SubsOf(Find(handle)) is not List<DxfEntity> now)
            {
                return null;
            }

            var texts = held.Subs.ToDictionary(s => s.Handle, s => s.Text);
            List<ulong> changed = now.Where(s => !string.IsNullOrEmpty(s.Handle))
                .Where(s =>
                    texts.TryGetValue(Number(s.Handle), out string was)
                    && !string.Equals(was, CadObjectRecords.TextOf(s), StringComparison.Ordinal)
                )
                .Select(s => Number(s.Handle))
                .ToList();
            changed.Sort();
            return changed.Count == 0 ? null : changed;
        }

        private void SubModified(ulong holder, ulong sub, bool undoing)
        {
            ObjectListeners own = Listeners(holder);

            if (
                own == null
                || own.SubObjectModified.IsEmpty
                || !(Given(holder) is DBObject whole)
                || !(Given(sub) is DBObject part)
            )
            {
                return;
            }

            Notify(
                holder,
                undoing,
                () => own.SubObjectModified.Invoke(h => ((ObjectEventHandler)h)(whole, new ObjectEventArgs(part))),
                () => { }
            );
        }

        // Told of a copy made of an object: by DeepClone, COPY and Clone, as AutoCAD 2021's Copied.
        internal void Copied(ulong source, DBObject copy)
        {
            ObjectListeners own = Listeners(source);

            if (own == null || own.Copied.IsEmpty || !(Given(source) is DBObject given))
            {
                return;
            }

            Tell(() => own.Copied.Invoke(h => ((ObjectEventHandler)h)(given, new ObjectEventArgs(copy))));
        }

        // ---- What a tool opened for write ----

        // What the steps of the commit under way told of; null where none is under way.
        private HashSet<ulong> _reported;

        // Starts to note what the steps tell while a tool's write is closed; gives what was noted before.
        internal HashSet<ulong> BeginReport()
        {
            HashSet<ulong> outer = _reported;
            _reported = IsHeard ? new HashSet<ulong>() : null;
            return outer;
        }

        // Tells of what was opened for write and no step told of: all of it in a drawing in the background, and in a
        // document's what was left as it was, which AutoCAD 2021 tells modified too.
        internal void EndReport(HashSet<ulong> outer, IReadOnlyList<OpenedObject> opened)
        {
            HashSet<ulong> reported = _reported;
            _reported = outer;

            // A level another open holds: the step is made later, and tells then.
            if (reported == null || !IsHeard || _document?.OpenEdit != null)
            {
                return;
            }

            foreach (OpenedObject one in opened)
            {
                if (!reported.Contains(one.Handle))
                {
                    Untold(one);
                    outer?.Add(one.Handle);
                }
            }
        }

        private void Untold(OpenedObject one)
        {
            if (one.Received && !one.Appended)
            {
                return;
            }

            ObjectListeners own = Listeners(one.Handle);

            if (
                (own == null || own.IsEmpty)
                && _modified.IsEmpty
                && (!one.Appended || _appended.IsEmpty)
                && (!(one.Toggled || one.Erased) || _erased.IsEmpty)
            )
            {
                return;
            }

            if (!(Given(one.Handle) is DBObject given))
            {
                return;
            }

            bool erasedOnly = !one.Appended && one.Toggled;

            Tell(() =>
            {
                Notify(
                    one.Handle,
                    false,
                    () =>
                    {
                        if (own == null)
                        {
                            return;
                        }

                        if (one.Toggled)
                        {
                            own.Erased.Invoke(h =>
                                ((ObjectErasedEventHandler)h)(given, new ObjectErasedEventArgs(given, one.Erased))
                            );
                        }

                        if (one.Written && !one.Appended)
                        {
                            own.Modified.Invoke(h => ((EventHandler)h)(given, EventArgs.Empty));
                        }
                    },
                    () =>
                    {
                        if (one.Appended)
                        {
                            Raise(_appended, given);

                            if (one.Erased)
                            {
                                Raise(given, true);
                            }

                            Raise(_modified, given);
                        }
                        else if (erasedOnly)
                        {
                            Raise(given, one.Erased);
                        }
                        else
                        {
                            Raise(_modified, given);
                        }
                    }
                );
                Closed(own, one.Handle);
            });
        }

        // An abort gives the drawing back with no step made: what AutoCAD 2021 tells of an object it takes back, one the
        // transaction added among them.
        internal void Aborted(ulong handle)
        {
            if (_listeners == null && _unappended.IsEmpty && _erased.IsEmpty)
            {
                return;
            }

            if (!IsGone(handle))
            {
                if (
                    Listeners(handle) is ObjectListeners own
                    && !own.Cancelled.IsEmpty
                    && Given(handle) is DBObject kept
                )
                {
                    Tell(() =>
                    {
                        _cancelling = handle;

                        try
                        {
                            own.Cancelled.Invoke(h => ((EventHandler)h)(kept, EventArgs.Empty));
                        }
                        finally
                        {
                            _cancelling = 0;
                        }
                    });
                }
            }
            else if ((!_unappended.IsEmpty || !_erased.IsEmpty) && Given(handle) is DBObject gone)
            {
                Tell(() =>
                    Notify(
                        handle,
                        false,
                        () => { },
                        () =>
                        {
                            Raise(_unappended, gone);
                            Raise(gone, true);
                        }
                    )
                );
            }
        }
    }

    // The events a tool hung on one object.
    internal sealed class ObjectListeners
    {
        internal readonly EventList OpenedForModify;
        internal readonly EventList Modified;
        internal readonly EventList Erased;
        internal readonly EventList ModifyUndone;
        internal readonly EventList Unappended;
        internal readonly EventList Reappended;
        internal readonly EventList Cancelled;
        internal readonly EventList ObjectClosed;
        internal readonly EventList Goodbye;
        internal readonly EventList Copied;
        internal readonly EventList ModifiedXData;
        internal readonly EventList SubObjectModified;

        // Those of an object of a drawing are counted there; those of an object in no drawing yet are not.
        internal ObjectListeners(Action<bool> filled = null)
        {
            OpenedForModify = new EventList(filled);
            Modified = new EventList(filled);
            Erased = new EventList(filled);
            ModifyUndone = new EventList(filled);
            Unappended = new EventList(filled);
            Reappended = new EventList(filled);
            Cancelled = new EventList(filled);
            ObjectClosed = new EventList(filled);
            Goodbye = new EventList(filled);
            Copied = new EventList(filled);
            ModifiedXData = new EventList(filled);
            SubObjectModified = new EventList(filled);
        }

        internal bool IsEmpty =>
            OpenedForModify.IsEmpty
            && Modified.IsEmpty
            && Erased.IsEmpty
            && ModifyUndone.IsEmpty
            && Unappended.IsEmpty
            && Reappended.IsEmpty
            && Cancelled.IsEmpty
            && ObjectClosed.IsEmpty
            && Goodbye.IsEmpty
            && Copied.IsEmpty
            && ModifiedXData.IsEmpty
            && SubObjectModified.IsEmpty;
    }
}
