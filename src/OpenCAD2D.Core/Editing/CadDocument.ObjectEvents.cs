using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The object events of a document, as AutoCAD 2021's <c>Database.ObjectAppended</c>, <c>ObjectModified</c> and
    /// <c>ObjectErased</c> are: raised once for each entity a step touched, after the step is in the drawing and before
    /// <see cref="Changed"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What they tell is worked out from the records of the step (<see cref="CadDocumentChangedEventArgs.Records"/>), by whether
    /// the entity was in the drawing before the step and after it: an entity only there after is appended (or, after U, REDO or a
    /// rollback, brought back: <see cref="CadObjectErasedEventArgs.Erased"/> false), one only there before is erased, one there
    /// both times is modified, and one the step both added and erased is not reported. The reactors of AutoLISP
    /// (<c>vlr-acdb-reactor</c>) read the same answer, and are called after the handlers of C#.
    /// </para>
    /// <para>
    /// They come from every change of the drawing that records a step: a command, the Properties palette, a grip, a dialog, a
    /// verb of Remote or the MCP server, <c>CadEditor.Apply</c> of a plugin, and U, REDO and the Undo option of a command;
    /// inside a command's events when a command makes the edit (<c>LINE</c>: <see cref="CadCommandSession.CommandWillStart"/>,
    /// <c>ObjectAppended</c> for each segment, <see cref="CadCommandSession.CommandEnded"/>), and with no command events around
    /// them otherwise. A step taken back before it ended (the Undo option inside OFFSET, TRIM or FILLET, a command that fails, the
    /// Block Editor closed without saving) raises the undo of what it had raised, with <see cref="CadChangeKind.Rollback"/> as the
    /// cause; the Undo option inside LINE erases the segment as an edit of its own (<see cref="CadChangeKind.Edit"/>). An object put in
    /// the place of one of its own handle (PEDIT making a POLYLINE lightweight, JOIN, PLINE at PLINETYPE 0, CHSPACE) is modified. A
    /// save, a regen, and the reading again of a whole drawing (<see cref="CadChangeKind.Rollback"/> with no records) raise none.
    /// </para>
    /// <para>
    /// Not told: the working-set copies of REFEDIT that REFCLOSE erases or writes back (REFEDIT tells each copy it makes as appended,
    /// REFCLOSE tells nothing), the entities inside a block definition outside the Block Editor (a redefinition, a block's attributes managed, an
    /// external reference reloaded or bound; an attribute or a vertex edited is told as its INSERT or its polyline), the tables and
    /// dictionaries of the drawing (<see cref="CadDocumentChangedEventArgs.TablesChanged"/> says a table changed: layers, styles,
    /// block records), the fields worked out again, and the entities inside a block just inserted or pasted. A second
    /// <c>entdel</c> or OOPS of an erased entity makes a copy under a new handle (AutoCAD gives the same one back): it is told as
    /// the old handle erased and the new one appended.
    /// </para>
    /// <para>
    /// A handler runs on the drawing's thread, in the order they were added, and may not edit the drawing: <see cref="ApplyEdit"/>,
    /// <see cref="Undo"/>, <see cref="Redo"/>, <see cref="BeginGroup"/>, <see cref="EndGroup()"/>, <see cref="CancelGroup"/>,
    /// <see cref="SavingInGroup"/>, <see cref="Reset"/>, <see cref="TakeSnapshot"/>, <see cref="SaveAs(string)"/>,
    /// <see cref="OpenBlockEditor"/>, <see cref="SetBlockEditorVisibilityState"/>, <see cref="SaveBlock"/>, <see cref="SaveBlockAs"/>,
    /// <see cref="CloseBlockEditor"/>, <see cref="OpenRefEdit"/>, <see cref="AddToRefEdit"/>, <see cref="RemoveFromRefEdit"/>,
    /// <see cref="CloseRefEdit"/>, <see cref="BeginLayerSet"/>, <see cref="EndLayerSet"/>, <see cref="CadDocuments.Close(CadDocument)"/>, a step
    /// of a view or of a recorded setting (<see cref="ShowSpace(CadSpace)"/>, <see cref="ApplySetting"/>), and a command's
    /// <c>Start</c> or <c>Feed</c> throw <see cref="InvalidOperationException"/> (AutoCAD forbids it too); <c>CadEditor.Check</c>,
    /// which writes nothing, is allowed. A handler that throws is written to the log, and to the command line as
    /// <c>; error in event handler: message</c> where a session runs, and the next is called. A change of many entities raises one
    /// event for each: <see cref="Changed"/> with its <c>Records</c> is the way to read a whole step at once.
    /// </para>
    /// </remarks>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// Raised for each entity a step added to the drawing (an edit), once the step is in the drawing, in the numeric order of
        /// the handles, as AutoCAD 2021's <c>Database.ObjectAppended</c> is; and for each table record (a layer, a block record) and
        /// each entity inside a block definition the step made (see <see cref="CadObjectEventArgs.Table"/> and
        /// <see cref="CadObjectEventArgs.Block"/>). The handler may read the drawing but not edit it. An object brought back by U or
        /// REDO is told by <see cref="ObjectErased"/> with <c>Erased</c> false.
        /// </summary>
        public event EventHandler<CadObjectEventArgs> ObjectAppended
        {
            add
            {
                lock (_objectEventLock)
                {
                    _objectAppended += value;
                    ObjectObserversChanged();
                }
            }
            remove
            {
                lock (_objectEventLock)
                {
                    _objectAppended -= value;
                    ObjectObserversChanged();
                }
            }
        }

        /// <summary>
        /// Raised for each entity a step changed and left in the drawing (moved, given a property, reshaped, or touched by a
        /// follower such as an associative dimension), as AutoCAD 2021's <c>Database.ObjectModified</c> is. The properties
        /// that changed, with their old and new values, are in the records of <see cref="Changed"/>. The handler may read the
        /// drawing but not edit it. A table record or an entity of a block definition that is changed and stays is not told.
        /// </summary>
        public event EventHandler<CadObjectEventArgs> ObjectModified
        {
            add
            {
                lock (_objectEventLock)
                {
                    _objectModified += value;
                    ObjectObserversChanged();
                }
            }
            remove
            {
                lock (_objectEventLock)
                {
                    _objectModified -= value;
                    ObjectObserversChanged();
                }
            }
        }

        /// <summary>
        /// Raised for each entity a step erased (<see cref="CadObjectErasedEventArgs.Erased"/> true) or brought back
        /// (<c>Erased</c> false, as U of an ERASE does), as AutoCAD 2021's <c>Database.ObjectErased</c> is; and for each table
        /// record or entity of a block definition a step took out or brought back. The handler may read the drawing but not edit it.
        /// </summary>
        public event EventHandler<CadObjectErasedEventArgs> ObjectErased
        {
            add
            {
                lock (_objectEventLock)
                {
                    _objectErased += value;
                    ObjectObserversChanged();
                }
            }
            remove
            {
                lock (_objectEventLock)
                {
                    _objectErased -= value;
                    ObjectObserversChanged();
                }
            }
        }

        // What OpenCAD2D.Mgd raises a tool's events from. Both are told outside the guard of the handlers above: its handlers may
        // write, as AutoCAD 2021's may.
        private Action<CadChangeKind, IReadOnlyList<CadObjectItem>, bool> _objectsStepped;

        /// <summary>
        /// Told what a change did to each object it touched, and whether it changed a table, after <see cref="Changed"/>.
        /// </summary>
        internal event Action<CadChangeKind, IReadOnlyList<CadObjectItem>, bool> ObjectsStepped
        {
            add
            {
                lock (_objectEventLock)
                {
                    _objectsStepped += value;
                    ObjectObserversChanged();
                }
            }
            remove
            {
                lock (_objectEventLock)
                {
                    _objectsStepped -= value;
                    ObjectObserversChanged();
                }
            }
        }

        /// <summary>
        /// Told the handles of the objects an edit (<see cref="ApplyEdit"/>), U or REDO is about to write, before it writes
        /// them. What an open edit of a tool writes is not told here: the tool's library tells it itself.
        /// </summary>
        internal event Action<CadChangeKind, IReadOnlyList<string>> ObjectsOpening;

        // The handles the records name, each once, in the order of the records.
        private void TellOpening(CadChangeKind kind, IEnumerable<CadEditRecord> records)
        {
            Action<CadChangeKind, IReadOnlyList<string>> opening = ObjectsOpening;

            if (opening == null || records == null || IsPreviewScratch)
            {
                return;
            }

            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var handles = new List<string>();

            foreach (CadEditRecord record in records)
            {
                if (record.Handle != null && named.Add(record.Handle))
                {
                    handles.Add(record.Handle);
                }
            }

            if (handles.Count > 0)
            {
                opening(kind, handles);
            }
        }

        // Handlers are added and taken off under a lock, as the accessors the compiler writes for an event are thread-safe.
        private readonly object _objectEventLock = new object();
        private EventHandler<CadObjectEventArgs> _objectAppended;
        private EventHandler<CadObjectEventArgs> _objectModified;
        private EventHandler<CadObjectErasedEventArgs> _objectErased;

        // How many handlers of the object events are running, 0 where none is.
        private int _objectHandlerDepth;

        // The table records and the entities of block definitions as they were after the last step that changed a table, kept while
        // something hears the object events; null where nothing does, or after the drawing was read again whole.
        private CadTableIndex _tableIndex;

        // How many command lines have a reactor of AutoLISP that hears objects (vlr-acdb-reactor, vlr-object-reactor).
        private int _objectReactorSessions;

        /// <summary>Gets or sets where a handler's error is written as a line of the command line (<c>; error in event handler: ...</c>); set by the session that runs the document's commands, null where there is none.</summary>
        internal Action<string> ObjectHandlerErrorWriter { get; set; }

        /// <summary>Gets whether a handler of <see cref="ObjectAppended"/>, <see cref="ObjectModified"/> or <see cref="ObjectErased"/> is running.</summary>
        internal bool IsInObjectHandler => _objectHandlerDepth > 0;

        /// <summary>Gets whether anything hears the objects a step touched: a handler of C# or a reactor of AutoLISP.</summary>
        private bool HasObjectObservers =>
            _objectAppended != null
            || _objectModified != null
            || _objectErased != null
            || _objectsStepped != null
            || _objectReactorSessions > 0;

        /// <summary>Notes that a command line has, or has no longer, a reactor of AutoLISP that hears objects.</summary>
        /// <param name="hears">True where it has one now.</param>
        internal void ObserveObjects(bool hears)
        {
            lock (_objectEventLock)
            {
                _objectReactorSessions = Math.Max(0, _objectReactorSessions + (hears ? 1 : -1));
                ObjectObserversChanged();
            }
        }

        /// <summary>
        /// Reads the table records and the entities of block definitions when something starts to hear the object events, and lets
        /// them go when nothing does, so that a drawing nobody listens to pays for nothing.
        /// </summary>
        private void ObjectObserversChanged()
        {
            if (!HasObjectObservers || IsPreviewScratch)
            {
                _tableIndex = null;
            }
            else if (_tableIndex == null)
            {
                _tableIndex = CadTableIndex.Capture(Database);
            }
        }

        /// <summary>Throws where a handler of an object event calls a member that changes the drawing, which would change it under the step that is raising the event.</summary>
        /// <param name="member">The member called.</param>
        /// <exception cref="InvalidOperationException">Thrown when a handler of an object event of this drawing is running.</exception>
        internal void ThrowIfInObjectHandler(string member)
        {
            if (_objectHandlerDepth > 0)
            {
                throw new InvalidOperationException(
                    member + " cannot be called from an event handler: keep the work for after the event." // not translated: what plugins and Remote read, or the name of an edit
                );
            }
        }

        /// <summary>
        /// Works out what a change did to each object it touched, for the events of C# and the reactors of AutoLISP, from its records
        /// and, where a table changed, from the table records and the entities of block definitions before and after; null where
        /// nothing hears the object events, the drawing is a scratch one of a preview, or the change touched no object.
        /// </summary>
        /// <param name="kind">What made the change.</param>
        /// <param name="records">The records of the change; null for none (a drawing read again whole).</param>
        /// <param name="tablesChanged">Whether a table of the drawing changed.</param>
        private List<CadObjectItem> ObjectItemsOf(
            CadChangeKind kind,
            IReadOnlyList<CadEditRecord> records,
            bool tablesChanged
        )
        {
            if (!HasObjectObservers || IsPreviewScratch)
            {
                _tableIndex = null;
                return null;
            }

            // A drawing read again whole tells nothing; what it holds now is the ground the next step is told against.
            if (records == null)
            {
                _tableIndex = CadTableIndex.Capture(Database);
                return null;
            }

            List<CadObjectItem> items = CadObjectChanges.Of(kind, records);
            _tableIndex = _tableIndex ?? CadTableIndex.Capture(Database);
            HashSet<string> told = null;

            // An entity put in or taken out of a block definition by the step (the Block Editor's edits) is told with its block, and noted
            // in what is kept, so that a later step that changes a table does not find it new or gone.
            for (int i = 0; i < items.Count; i++)
            {
                CadObjectItem item = items[i];

                if (item.Space == null || !item.Space.StartsWith(CadBlockEditor.SpacePrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string blockName = item.Space.Substring(CadBlockEditor.SpacePrefix.Length);
                DxfBlockTableRecord block = Database.BlockTable.Has(blockName)
                    ? Database.BlockTable[blockName] as DxfBlockTableRecord
                    : null;

                if (block == null || string.IsNullOrEmpty(block.Handle))
                {
                    continue;
                }

                bool there = item.Change != CadObjectChange.Erased;
                DxfEntity entity = there ? FindEntity(item.Handle) : null;
                items[i] = new CadObjectItem(
                    item.Handle,
                    item.Change,
                    new CadTableObject
                    {
                        Handle = item.Handle,
                        Block = block.Name,
                        Entity = entity,
                    },
                    item.Space
                );
                _tableIndex.Fold(block.Handle, item.Handle, there, entity, block.Name);
                (told ?? (told = new HashSet<string>(StringComparer.OrdinalIgnoreCase))).Add(item.Handle);
            }

            if (tablesChanged)
            {
                foreach (
                    KeyValuePair<CadObjectChange, CadTableObject> change in _tableIndex.Update(kind, Database, records)
                )
                {
                    if (told == null || !told.Contains(change.Value.Handle))
                    {
                        items.Add(new CadObjectItem(change.Value.Handle, change.Key, change.Value));
                    }
                }

                CadObjectChanges.SortByHandle(items);
            }

            return items.Count == 0 ? null : items;
        }

        /// <summary>
        /// Raises the object events for what a change did, in the numeric order of the handles; does nothing where no handler of C# is
        /// added.
        /// </summary>
        /// <param name="kind">What made the change.</param>
        /// <param name="items">What the change did to each object, from <see cref="ObjectItemsOf"/>; null for nothing.</param>
        private void RaiseObjectEvents(CadChangeKind kind, List<CadObjectItem> items)
        {
            EventHandler<CadObjectEventArgs> appended = _objectAppended;
            EventHandler<CadObjectEventArgs> modified = _objectModified;
            EventHandler<CadObjectErasedEventArgs> erased = _objectErased;

            if ((appended == null && modified == null && erased == null) || items == null)
            {
                return;
            }

            Delegate[] appendedList = appended?.GetInvocationList();
            Delegate[] modifiedList = modified?.GetInvocationList();
            Delegate[] erasedList = erased?.GetInvocationList();
            _objectHandlerDepth++;

            try
            {
                foreach (CadObjectItem item in items)
                {
                    switch (item.Change)
                    {
                        case CadObjectChange.Appended:
                            if (appendedList != null)
                            {
                                RunObjectHandlers(
                                    appendedList,
                                    nameof(ObjectAppended),
                                    new CadObjectEventArgs(this, item.Handle, kind, false, item.Table)
                                );
                            }

                            break;
                        case CadObjectChange.Modified:
                            if (modifiedList != null)
                            {
                                RunObjectHandlers(
                                    modifiedList,
                                    nameof(ObjectModified),
                                    new CadObjectEventArgs(this, item.Handle, kind, false, item.Table)
                                );
                            }

                            break;
                        default:
                            if (erasedList != null)
                            {
                                RunObjectHandlers(
                                    erasedList,
                                    nameof(ObjectErased),
                                    new CadObjectErasedEventArgs(
                                        this,
                                        item.Handle,
                                        kind,
                                        item.Change == CadObjectChange.Erased,
                                        item.Table
                                    )
                                );
                            }

                            break;
                    }
                }
            }
            finally
            {
                _objectHandlerDepth--;
            }
        }

        /// <summary>
        /// Raises <see cref="Changed"/> one handler at a time, in the order they were added: one that throws is written to the log and
        /// to the command line (<c>; error in event handler: message</c>) and the next is called, so a plugin's fault does not leave the
        /// edit, or the roll-back of a command that failed, half done. The handlers of the app itself (those declared in the assemblies the
        /// app has registered with <see cref="CadHandlerOwner"/>, never by name) are called as they were, their exception reaching the caller, and an out of
        /// memory is never caught, so that the crash log and its autosave see it.
        /// </summary>
        /// <param name="arguments">What changed.</param>
        private void RaiseChanged(CadDocumentChangedEventArgs arguments)
        {
            ChangeCount++;

            // Another layout shown changes nothing that is drawn.
            if (
                arguments.StepName != "LAYOUT"
                || arguments.Handles.Count > 0
                || arguments.Spaces.Count > 0
                || arguments.TablesChanged
            )
            {
                DrawnChangeCount++;
            }

            ForgetPreviewDisplay();
            EventHandler<CadDocumentChangedEventArgs> handlers = Changed;

            if (handlers == null)
            {
                return;
            }

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                if (CadHandlerOwner.IsOwn(handler))
                {
                    ((EventHandler<CadDocumentChangedEventArgs>)handler)(this, arguments);
                }
                else
                {
                    RunObjectHandlers(new[] { handler }, nameof(Changed), arguments);
                }
            }
        }

        /// <summary>How many times the drawing has been told as changed, by which a preview kept knows it is still of the drawing as it stands.</summary>
        internal long ChangeCount { get; private set; }

        /// <summary>As <see cref="ChangeCount"/>, but for a layout shown in place of another, which changes nothing drawn: the list of model space a PDF keeps from page to page is of the drawing until this goes on.</summary>
        internal long DrawnChangeCount { get; private set; }

        /// <summary>Calls each handler of an object event, or of <see cref="Changed"/>, in the order they were added; one that throws is written to the log and to the command line, and the next is called.</summary>
        private void RunObjectHandlers<T>(Delegate[] handlers, string name, T arguments)
            where T : EventArgs
        {
            foreach (Delegate handler in handlers)
            {
                try
                {
                    ((EventHandler<T>)handler)(this, arguments);
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn("CadDocument: a handler of " + name + " threw.", exception);
                    ObjectHandlerErrorWriter?.Invoke("; error in event handler: " + exception.Message); // not translated: what plugins and Remote read, or the name of an edit
                }
            }
        }

        /// <summary>
        /// Announces a drawing read back to an earlier state: the object events for the records taken back (what they added is
        /// erased, what they erased is back) as a rollback, then <see cref="Changed"/> with the same records, null where none was
        /// announced before.
        /// </summary>
        /// <param name="name">The name of the step or of the command taken back.</param>
        /// <param name="dropped">The records of the edits taken back, which were announced when made; null or empty for none.</param>
        private void AnnounceRollback(string name, IReadOnlyList<CadEditRecord> dropped)
        {
            if (dropped != null && dropped.Count == 0)
            {
                dropped = null;
            }

            List<CadObjectItem> items = ObjectItemsOf(
                CadChangeKind.Rollback,
                dropped,
                dropped != null && dropped.Any(r => r.Kind == CadEditRecordKind.TableChanged)
            );
            RaiseObjectEvents(CadChangeKind.Rollback, items);
            RaiseChanged(
                new CadDocumentChangedEventArgs(
                    CadChangeKind.Rollback,
                    name,
                    Array.Empty<string>(),
                    AllSpaces.ToArray(),
                    true,
                    dropped
                )
                {
                    ObjectItems = items,
                }
            );
            TellStepped(
                CadChangeKind.Rollback,
                items,
                dropped == null || dropped.Any(r => r.Kind == CadEditRecordKind.TableChanged)
            );
        }

        /// <summary>Told last of every change, after <see cref="ObjectsStepped"/>: what is raised once its objects are told.</summary>
        internal event Action<CadChangeKind> StepTold;

        private void TellStepped(CadChangeKind kind, List<CadObjectItem> items, bool tables)
        {
            if (items != null || tables)
            {
                _objectsStepped?.Invoke(kind, items ?? new List<CadObjectItem>(), tables);
            }

            StepTold?.Invoke(kind);
        }
    }
}
