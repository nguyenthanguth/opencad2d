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

        // Whether any object is refused a write now; asked before the handle is read, at every open for write.
        internal bool Refuses => _undoing > 0 || _notifying.Count > 0;

        internal bool IsNotifying(ulong handle) => _notifying.ContainsKey(handle);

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
        }

        // The handlers of one object, made at its first.
        internal ObjectListeners ListenersOf(ulong handle)
        {
            _listeners ??= new Dictionary<ulong, ObjectListeners>();

            if (!_listeners.TryGetValue(handle, out ObjectListeners listeners))
            {
                _listeners[handle] = listeners = new ObjectListeners();
            }

            HearDocument();
            return listeners;
        }

        internal ObjectListeners Listeners(ulong handle) =>
            _listeners != null && _listeners.TryGetValue(handle, out ObjectListeners found) ? found : null;

        private bool IsHeard =>
            !_openedForModify.IsEmpty
            || !_appended.IsEmpty
            || !_modified.IsEmpty
            || !_erased.IsEmpty
            || !_unappended.IsEmpty
            || !_reappended.IsEmpty
            || (_listeners != null && _listeners.Values.Any(l => !l.IsEmpty));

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
            _heard.BeginSave += (s, e) => Told(_beginSave, e.FileName);
            _heard.SaveComplete += (s, e) => Told(_saveComplete, e.FileName);
            _heard.AbortSave += (s, e) => Told(_abortSave);
            Application.DocumentManager.DocumentToBeDestroyed += (s, e) =>
            {
                if (ReferenceEquals(e.Document?.Database, this))
                {
                    Destroyed();
                }
            };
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
            ObjectListeners own = Listeners(handle);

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
            bool already = _notifying.ContainsKey(handle);
            _undoing += undoing ? 1 : 0;

            try
            {
                _notifying[handle] = ErrorStatus.WasNotifying;
                objects();
                _notifying[handle] = ErrorStatus.WasOpenForRead;
                database();
            }
            finally
            {
                _undoing -= undoing ? 1 : 0;

                if (!already)
                {
                    _notifying.Remove(handle);
                }
            }
        }

        private static ulong Number(string handle) =>
            ulong.Parse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        private void OnStepped(CadChangeKind kind, IReadOnlyList<CadObjectItem> items)
        {
            if (!IsHeard)
            {
                return;
            }

            Tell(() => Stepped(kind, items));
        }

        private void Stepped(CadChangeKind kind, IReadOnlyList<CadObjectItem> items)
        {
            bool undone = kind == CadChangeKind.Undo || kind == CadChangeKind.Rollback;
            bool undoing = kind == CadChangeKind.Undo || kind == CadChangeKind.Redo;
            CadDocument document = _heard;

            // What a handler writes for an edit that is in no group is made one step with it, so that one U takes both back.
            bool group = kind == CadChangeKind.Edit && !document.IsInGroup && document.CanUndo;

            if (group)
            {
                document.BeginGroup("Handler");
            }

            try
            {
                foreach (CadObjectItem item in items)
                {
                    Stepped(Number(item.Handle), item.Change, kind, undone, undoing);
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

        private void Stepped(ulong handle, CadObjectChange change, CadChangeKind kind, bool undone, bool undoing)
        {
            ObjectListeners own = Listeners(handle);
            bool appended = change == CadObjectChange.Appended;
            bool erasing = change == CadObjectChange.Erased;
            bool unappended = erasing && undone;
            bool reappended = change == CadObjectChange.Unerased && kind == CadChangeKind.Redo;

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
            own?.ObjectClosed.Invoke(h =>
                ((ObjectClosedEventHandler)h)(null, new ObjectClosedEventArgs(new ObjectId(this, handle)))
            );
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
                    Tell(() => own.Cancelled.Invoke(h => ((EventHandler)h)(kept, EventArgs.Empty)));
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
        internal readonly EventList OpenedForModify = new EventList();
        internal readonly EventList Modified = new EventList();
        internal readonly EventList Erased = new EventList();
        internal readonly EventList ModifyUndone = new EventList();
        internal readonly EventList Unappended = new EventList();
        internal readonly EventList Reappended = new EventList();
        internal readonly EventList Cancelled = new EventList();
        internal readonly EventList ObjectClosed = new EventList();
        internal readonly EventList Goodbye = new EventList();

        internal bool IsEmpty =>
            OpenedForModify.IsEmpty
            && Modified.IsEmpty
            && Erased.IsEmpty
            && ModifyUndone.IsEmpty
            && Unappended.IsEmpty
            && Reappended.IsEmpty
            && Cancelled.IsEmpty
            && ObjectClosed.IsEmpty
            && Goodbye.IsEmpty;
    }
}
