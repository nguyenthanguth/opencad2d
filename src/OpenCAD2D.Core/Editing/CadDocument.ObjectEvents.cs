using System;
using System.Collections.Generic;
using GeometryHelper;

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
        /// the handles, as AutoCAD 2021's <c>Database.ObjectAppended</c> is. The handler may read the drawing but not edit it.
        /// An entity brought back by U or REDO is told by <see cref="ObjectErased"/> with <c>Erased</c> false.
        /// </summary>
        public event EventHandler<CadObjectEventArgs> ObjectAppended;

        /// <summary>
        /// Raised for each entity a step changed and left in the drawing (moved, given a property, reshaped, or touched by a
        /// follower such as an associative dimension), as AutoCAD 2021's <c>Database.ObjectModified</c> is. The properties
        /// that changed, with their old and new values, are in the records of <see cref="Changed"/>. The handler may read the
        /// drawing but not edit it.
        /// </summary>
        public event EventHandler<CadObjectEventArgs> ObjectModified;

        /// <summary>
        /// Raised for each entity a step erased (<see cref="CadObjectErasedEventArgs.Erased"/> true) or brought back
        /// (<c>Erased</c> false, as U of an ERASE does), as AutoCAD 2021's <c>Database.ObjectErased</c> is. The handler may read
        /// the drawing but not edit it.
        /// </summary>
        public event EventHandler<CadObjectErasedEventArgs> ObjectErased;

        // How many handlers of the object events are running, 0 where none is.
        private int _objectHandlerDepth;

        /// <summary>Gets or sets where a handler's error is written as a line of the command line (<c>; error in event handler: ...</c>); set by the session that runs the document's commands, null where there is none.</summary>
        internal Action<string> ObjectHandlerErrorWriter { get; set; }

        /// <summary>Gets whether a handler of <see cref="ObjectAppended"/>, <see cref="ObjectModified"/> or <see cref="ObjectErased"/> is running.</summary>
        internal bool IsInObjectHandler => _objectHandlerDepth > 0;

        /// <summary>Throws where a handler of an object event calls a member that changes the drawing, which would change it under the step that is raising the event.</summary>
        /// <param name="member">The member called.</param>
        /// <exception cref="InvalidOperationException">Thrown when a handler of an object event of this drawing is running.</exception>
        internal void ThrowIfInObjectHandler(string member)
        {
            if (_objectHandlerDepth > 0)
            {
                throw new InvalidOperationException(
                    member + " cannot be called from an event handler: keep the work for after the event."
                );
            }
        }

        /// <summary>
        /// Raises the object events for what a change did, in the numeric order of the handles; does nothing, and works nothing
        /// out, where no handler is added or the drawing is a scratch one of a preview.
        /// </summary>
        /// <param name="kind">What made the change.</param>
        /// <param name="records">The records of the change; null for none.</param>
        private void RaiseObjectEvents(CadChangeKind kind, IReadOnlyList<CadEditRecord> records)
        {
            EventHandler<CadObjectEventArgs> appended = ObjectAppended;
            EventHandler<CadObjectEventArgs> modified = ObjectModified;
            EventHandler<CadObjectErasedEventArgs> erased = ObjectErased;

            if (
                (appended == null && modified == null && erased == null)
                || IsPreviewScratch
                || records == null
                || records.Count == 0
            )
            {
                return;
            }

            List<KeyValuePair<string, CadObjectChange>> changes = CadObjectChanges.Of(kind, records);

            if (changes.Count == 0)
            {
                return;
            }

            Delegate[] appendedList = appended?.GetInvocationList();
            Delegate[] modifiedList = modified?.GetInvocationList();
            Delegate[] erasedList = erased?.GetInvocationList();
            _objectHandlerDepth++;

            try
            {
                foreach (KeyValuePair<string, CadObjectChange> change in changes)
                {
                    switch (change.Value)
                    {
                        case CadObjectChange.Appended:
                            if (appendedList != null)
                            {
                                RunObjectHandlers(
                                    appendedList,
                                    nameof(ObjectAppended),
                                    new CadObjectEventArgs(this, change.Key, kind, false)
                                );
                            }

                            break;
                        case CadObjectChange.Modified:
                            if (modifiedList != null)
                            {
                                RunObjectHandlers(
                                    modifiedList,
                                    nameof(ObjectModified),
                                    new CadObjectEventArgs(this, change.Key, kind, false)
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
                                        change.Key,
                                        kind,
                                        change.Value == CadObjectChange.Erased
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

        /// <summary>Calls each handler of an object event in the order they were added; one that throws is written to the log and to the command line, and the next is called.</summary>
        private void RunObjectHandlers<T>(Delegate[] handlers, string name, T arguments)
            where T : CadObjectEventArgs
        {
            foreach (Delegate handler in handlers)
            {
                try
                {
                    ((EventHandler<T>)handler)(this, arguments);
                }
                catch (Exception exception)
                {
                    GeometryHelperLog.Warn("CadDocument: a handler of " + name + " threw.", exception);
                    ObjectHandlerErrorWriter?.Invoke("; error in event handler: " + exception.Message);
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

            RaiseObjectEvents(CadChangeKind.Rollback, dropped);
            Changed?.Invoke(
                this,
                new CadDocumentChangedEventArgs(
                    CadChangeKind.Rollback,
                    name,
                    Array.Empty<string>(),
                    AllSpaces.ToArray(),
                    true,
                    dropped
                )
            );
        }
    }
}
