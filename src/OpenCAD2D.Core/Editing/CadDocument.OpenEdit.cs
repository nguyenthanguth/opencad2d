using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    public sealed partial class CadDocument
    {
        /// <summary>The edit the transactions of the drawing keep open; null where none is.</summary>
        internal CadOpenEdit OpenEdit { get; private set; }

        /// <summary>
        /// Opens one level of an edit that stays open while the caller writes into the drawing itself, as a transaction of a
        /// tool does, and closes later with <see cref="CadOpenLevel.Commit"/> or <see cref="CadOpenLevel.Abort"/>; levels nest.
        /// Nothing happens to the drawing or its undo list until something is written.
        /// </summary>
        /// <param name="name">The name of the undo step, where no command names it.</param>
        internal CadOpenLevel OpenForEdit(string name)
        {
            // No refusal here: a handler of an event opens a transaction to read, and the first write refuses it (BeginGroup).
            OpenEdit ??= new CadOpenEdit(this, name);
            return OpenEdit.Push();
        }

        /// <summary>
        /// Makes a step of what a transaction left open outside any command has written, where a command starts: the group it
        /// opened would otherwise keep U refused and take in what the command and everything after it make. The transaction
        /// stays open, and an abort of it takes back only what it writes after that.
        /// </summary>
        internal void KeepLeftOpen()
        {
            if (OpenEdit != null && OpenEdit.GroupDepth == 1 && _groupDepth == 1)
            {
                OpenEdit.Flush(quietly: true);
            }
        }

        /// <summary>
        /// Gives a drawing that lacks it the multiline style STANDARD, which every drawing of AutoCAD 2021's holds: no undo
        /// step is made and the drawing is not marked as changed, as for the list of annotation scales given on opening.
        /// A drawing of R12 has no dictionary to hold one.
        /// </summary>
        internal void HoldStandardMlineStyle()
        {
            if (Database.NamedObjectsDictionary != null)
            {
                // Nothing may be reading the drawing on another thread while it is written.
                StopReading();
                CadCommands.EnsureStandardMlineStyle(Database);
            }
        }

        /// <summary>
        /// Why an entity may not be changed where it is: the edit gate, the working set of a reference edited in place, or an
        /// owner that takes the edits of its entities itself, which an open edit cannot hand over. Null where it may.
        /// </summary>
        internal string CheckChange(DxfEntity entity)
        {
            if (entity.Handle == null || FindEntity(entity.Handle) == null)
            {
                return null;
            }

            string refused = CheckEdit(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, entity.Handle) });

            if (refused != null)
            {
                return refused;
            }

            return _owners.GetEditRule(entity) == CadEditRule.Free
                ? null
                : CadTexts.Format("cmd.document.the-belongs-to-the-model-and", KindName(entity), entity.Handle);
        }

        /// <summary>One level of an open edit, as one transaction of a tool.</summary>
        internal sealed class CadOpenLevel
        {
            private readonly CadOpenEdit _edit;

            internal CadOpenLevel(CadOpenEdit edit) => _edit = edit;

            // The savepoint of the level, taken before its first write, and how far the records reached when it was opened.
            internal CadGroupMark Mark { get; set; }

            internal int Planned { get; set; }

            internal int Made { get; set; }

            /// <summary>Closes the level, what was written in it kept; the last one open makes the step.</summary>
            internal void Commit() => _edit.Commit(this);

            /// <summary>Closes the level, the drawing read back as it stood when the level first wrote.</summary>
            internal void Abort() => _edit.Abort(this);
        }

        /// <summary>
        /// An edit of the drawing that stays open (<see cref="OpenForEdit"/>). The caller says what it is about to change
        /// before it changes it (<see cref="Changing"/>, <see cref="Erasing"/>, <see cref="Table"/>) and what it added after
        /// (<see cref="Added"/>). At the first of them a group of edits is opened and each level takes a savepoint of the drawing;
        /// the outermost commit runs what follows any edit (associative dimensions, hatches, constraints), makes one undo step,
        /// or part of the running command's, and tells of the change once. An abort reads the savepoint of its level back.
        /// </summary>
        internal sealed class CadOpenEdit
        {
            private readonly CadDocument _document;
            private readonly string _name;
            private readonly List<CadOpenLevel> _levels = new List<CadOpenLevel>();

            // The changes of what was in the drawing before, as the planned records of ApplyEdit; what was added is in the scope.
            private readonly List<CadEditRecord> _planned = new List<CadEditRecord>();

            // What has a record already; only looked up.
            private readonly HashSet<string> _noted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private CadEditScope _scope;
            private Dictionary<string, CadHatchAssociation.BlockBefore> _inserts;
            private HashSet<string> _closedPolylines;
            private (int, int, int, int) _units;
            private IDisposable _together;

            // The hold on the constraint nodes of the drawing (KeepNodes), with the drawing and the thread it was taken on.
            private IDisposable _nodes;
            private DxfDatabase _nodesOf;
            private int _nodesThread;

            internal CadOpenEdit(CadDocument document, string name)
            {
                _document = document;
                _name = name;
            }

            /// <summary>The depth of the group the edit opened; 0 where nothing is written.</summary>
            internal int GroupDepth { get; private set; }

            /// <summary>Gets whether something was written, and its group is open.</summary>
            internal bool Started => GroupDepth > 0;

            /// <summary>Gets whether the drawing holds changes of the edit that no step has yet.</summary>
            internal bool Wrote => Started && _planned.Count + _scope.Records.Count > 0;

            /// <summary>Gets whether something drawn was written: a layout shown in place of another is not.</summary>
            internal bool WroteWhatDraws =>
                Started && (_scope.Records.Count > 0 || _planned.Exists(record => !record.DrawsNothing));

            internal CadOpenLevel Push()
            {
                var level = new CadOpenLevel(this) { Planned = _planned.Count, Made = _scope?.Records.Count ?? 0 };
                _levels.Add(level);
                return level;
            }

            /// <summary>Opens the group where it is not open, and takes the savepoint of every level that has none: before anything is written.</summary>
            internal void Start()
            {
                if (_levels.Count == 0)
                {
                    return;
                }

                // Nothing more is written where an edit failed and the group was taken back: it would be in no undo step.
                if (_document._groupFailed)
                {
                    throw new InvalidOperationException(GroupFailedWords);
                }

                if (!Started)
                {
                    _document.EnsureReferenceStyles();
                    _document.BeginGroup(_name);
                    GroupDepth = _document._groupDepth;
                    _scope = new CadEditScope(_document, null);
                    _units = CadConstraints.WordUnits(_document.Database);
                    // Read before anything is written: a text erased is no longer found to read.
                    CadTextBorders.HandlesOf(_document.Database);
                    _document._shownState = null;
                    _document.StopReading();
                    _document.PassGivenHandles();
                    _together = _document.Database.PlaceTogether();
                }

                CadGroupMark mark = null;

                foreach (CadOpenLevel level in _levels)
                {
                    level.Mark ??= mark ??= _document.MarkGroup(packLater: true);
                }

                KeepNodes();
            }

            // As ApplyEdit, until the edit is made or dropped: what is written here is solved at the commit, from where the nodes
            // of the constraints stand now. Taken anew for a drawing read back by an abort, and on another thread.
            private void KeepNodes()
            {
                DxfDatabase database = _document.Database;
                int thread = Environment.CurrentManagedThreadId;

                if (ReferenceEquals(_nodesOf, database) && _nodesThread == thread)
                {
                    return;
                }

                _nodes?.Dispose();
                _nodes = database.KeepConstraintNodes();
                _nodesOf = database;
                _nodesThread = thread;
            }

            /// <summary>Told that the drawing was read back from a savepoint: the entities the edit appended are taken again from it.</summary>
            internal void Reread() => _scope?.Reread(_document.FindKept);

            /// <summary>Notes an entity of the drawing that is about to be changed.</summary>
            internal void Changing(DxfEntity entity)
            {
                Start();
                entity = Holder(entity);

                // An erased entity is in no space and draws nothing: written (the library takes it, as AutoCAD 2021 does), it is
                // noted as an object, so that the write is a step U takes back.
                if (entity.IsErased)
                {
                    TableWritten();
                    return;
                }

                if (_noted.Add(entity.Handle))
                {
                    Note(CadEditRecordKind.Reshaped, entity);
                }
            }

            /// <summary>Notes an entity of the drawing that is about to be erased.</summary>
            internal void Erasing(DxfEntity entity)
            {
                Start();

                // A vertex erased is its polyline reshaped.
                if (Holder(entity) != entity)
                {
                    Changing(entity);
                    return;
                }

                _noted.Add(entity.Handle);
                Note(CadEditRecordKind.Erased, entity);
            }

            // A vertex is recorded with the polyline or mesh that holds it: it has no place of its own in a space.
            private static DxfEntity Holder(DxfEntity entity) =>
                entity is DxfVertex && entity.Owner is DxfEntity holder ? holder : entity;

            private void Note(CadEditRecordKind kind, DxfEntity entity)
            {
                // By the block it is in: FindSpace takes the lock and looks the handle up, 10 000 times for 10 000 changes.
                CadSpace space = entity.Owner is DxfBlockTableRecord owner
                    ? SpaceOf(owner)
                    : _document.FindSpace(entity.Handle);

                if (space == null)
                {
                    BlockChanging((entity.Owner as DxfBlockTableRecord)?.Name);
                    return;
                }

                var record = new CadEditRecord(kind, entity.Handle) { Space = space.Name };
                Capture(record);
                _planned.Add(record);
            }

            /// <summary>Notes an entity just appended to a block or a space; <see cref="Start"/> was called before.</summary>
            internal void Added(DxfBlockTableRecord block, DxfEntity entity)
            {
                _noted.Add(entity.Handle);
                CadSpace space = SpaceOf(block);

                if (space == null)
                {
                    BlockChanging(block.Name);
                    return;
                }

                int first = _scope.Records.Count;
                _scope.Added(space, entity);
                _document.KeepHandles(new[] { _scope.Records[first] }, _scope);
                _document._entityCount = null;
            }

            /// <summary>Notes an entity erased before that was just brought back.</summary>
            internal void Unerased(DxfBlockTableRecord block, DxfEntity entity)
            {
                CadSpace space = SpaceOf(block);

                if (space == null)
                {
                    BlockChanging(block.Name);
                    return;
                }

                int first = _scope.Records.Count;
                _scope.Unerased(space, entity);
                _document.KeepHandles(new[] { _scope.Records[first] }, _scope);
                _document._entityCount = null;
            }

            /// <summary>Notes a change of a table of the drawing that is about to be made.</summary>
            internal void Table(CadEditRecord record)
            {
                Start();
                _document.BeginLayerCapture(new[] { record });
                _planned.Add(record);
            }

            // The record TableWritten added last.
            private CadEditRecord[] _written;

            /// <summary>
            /// Notes that an object of the tables or the dictionaries is about to be written. The record names nothing, so one
            /// right after another of its kind would say no more: 5000 layers locked one by one in a transaction are one
            /// record, where they were 5000.
            /// </summary>
            internal void TableWritten()
            {
                Start();

                if (
                    _written != null
                    && _planned.Count > 0
                    && ReferenceEquals(_planned[_planned.Count - 1], _written[0])
                )
                {
                    // A layer set kept while the group is open is taken at the first of them.
                    _document.BeginLayerCapture(_written);
                    return;
                }

                _written = new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null) };
                _document.BeginLayerCapture(_written);
                _planned.Add(_written[0]);
            }

            private void BlockChanging(string block)
            {
                if (_noted.Add("block " + block)) // not translated: what plugins and Remote read, or the name of an edit
                {
                    Table(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, newValue: block)
                        {
                            RedrawsUsersOfBlock = true,
                        }
                    );
                }
            }

            // The space of the block asked about last, so that 10 000 appends do not list the spaces each.
            private CadSpace _space;

            private CadSpace SpaceOf(DxfBlockTableRecord block) =>
                ReferenceEquals(_space?.Block, block)
                    ? _space
                    : _space = _document.AllSpaces.Find(s => ReferenceEquals(s.Block, block));

            private void Capture(CadEditRecord record)
            {
                // Both readings are of what hatches are tied to.
                if (!_document.HasHatch)
                {
                    return;
                }

                CadEditRecord[] one = { record };
                Dictionary<string, CadHatchAssociation.BlockBefore> inserts = CadHatchAssociation.CaptureBlocks(
                    _document,
                    one
                );

                if (inserts != null)
                {
                    _inserts ??= new Dictionary<string, CadHatchAssociation.BlockBefore>(
                        StringComparer.OrdinalIgnoreCase
                    );

                    foreach (KeyValuePair<string, CadHatchAssociation.BlockBefore> pair in inserts)
                    {
                        if (!_inserts.ContainsKey(pair.Key))
                        {
                            _inserts.Add(pair.Key, pair.Value);
                        }
                    }
                }

                HashSet<string> closed = CadHatchAssociation.CaptureClosedPolylines(_document, one);

                if (closed != null)
                {
                    _closedPolylines ??= new HashSet<string>(closed.Comparer);
                    _closedPolylines.UnionWith(closed);
                }
            }

            internal void Commit(CadOpenLevel level)
            {
                if (_levels.Count > 1)
                {
                    _levels.Remove(level);
                    return;
                }

                if (!_levels.Contains(level))
                {
                    return;
                }

                try
                {
                    Flush();
                }
                finally
                {
                    Close();
                }
            }

            internal void Abort(CadOpenLevel level)
            {
                int at = _levels.IndexOf(level);

                if (at < 0)
                {
                    return;
                }

                _levels.RemoveAt(at);

                if (Started && level.Mark != null)
                {
                    _together.Dispose();
                    // The handles given are not given again, as after U.
                    _document.NoteGivenHandles();

                    if (!_document._groupFailed)
                    {
                        ForgetBeside(level);
                        _document.Restore(level.Mark.State, level.Mark.Kept);
                    }

                    _planned.RemoveRange(level.Planned, _planned.Count - level.Planned);
                    _scope.Forget(level.Made);
                    _noted.Clear();

                    // A level opened after this one and still open, as an object ObjectId.Open opened, has lost its writes too.
                    foreach (CadOpenLevel later in _levels.Skip(at))
                    {
                        later.Mark = null;
                        later.Planned = level.Planned;
                        later.Made = level.Made;
                    }

                    // A command still writing around a tool's overrule goes on appending: not under the handles taken back.
                    if (_levels.Count > 0 || CadObjectOverrules.Writing?.Document == _document)
                    {
                        _document.PassGivenHandles();
                    }

                    _together = _document.Database.PlaceTogether();
                }

                if (_levels.Count > 0)
                {
                    return;
                }

                if (Started)
                {
                    _together.Dispose();
                    End();
                    _document.EndGroup();
                }

                Close();
            }

            // What edits made beside this one (ApplyEdit) did to an entity this edit appended, and has not told of yet, is not
            // told when a level is taken back: the listeners learn of the entity at the commit or not at all, and "unerased" or
            // "modified" would name one they were never told is there.
            private void ForgetBeside(CadOpenLevel level)
            {
                var born = new HashSet<string>(
                    _scope.Records.Where(r => r.Kind == CadEditRecordKind.Added && !r.Unerases).Select(r => r.Handle),
                    StringComparer.OrdinalIgnoreCase
                );

                for (int i = _document._groupRecords.Count - 1; born.Count > 0 && i >= level.Mark.Kept; i--)
                {
                    string handle = _document._groupRecords[i].Handle;

                    if (handle != null && born.Contains(handle))
                    {
                        _document._groupRecords.RemoveAt(i);
                    }
                }
            }

            /// <summary>
            /// Makes what was written so far part of the group around the edit, or a step: at the outermost commit, and where a
            /// command ends around a transaction left open, whose levels stay.
            /// </summary>
            /// <param name="quietly">Whether a failure is only logged, for the end of a group that has to go on.</param>
            internal void Flush(bool quietly = false)
            {
                if (!Started)
                {
                    return;
                }

                _together.Dispose();

                if (_document._groupFailed)
                {
                    End();
                    _document.EndGroup();

                    if (quietly)
                    {
                        return;
                    }

                    throw new InvalidOperationException(GroupFailedWords);
                }

                var notices = new List<string>();
                List<CadEditRecord> records = null;
                bool clearSelection = false;
                Exception failed = null;

                lock (_document._handleLock)
                {
                    try
                    {
                        records = _document.Settle(
                            _planned,
                            _scope,
                            new EditBefore(null, _inserts, _closedPolylines, _units, null),
                            notices,
                            out clearSelection
                        );
                    }
                    catch (Exception exception)
                    {
                        _document._byHandle = null;
                        _document._blockByHandle = null;
                        failed = exception;
                    }
                }

                CadGroupMark mark = _levels.Count == 0 ? null : _levels[0].Mark;
                End();

                if (failed != null)
                {
                    GeometryHelper.GeometryHelperLog.Warn(
                        "CadDocument: an open edit failed and was taken back.",
                        failed
                    );

                    if (mark != null)
                    {
                        _document.Restore(mark.State, mark.Kept);
                    }

                    _document.EndGroup();

                    if (quietly)
                    {
                        return;
                    }

                    throw new InvalidOperationException(failed.Message, failed);
                }

                // What an edit made beside this one (ApplyEdit) erased has been told of already: the listeners are not told after
                // that of its having been appended or changed, or they would take it for one that is there.
                var erasedBeside = new HashSet<string>(
                    _document._groupRecords.Where(r => r.Kind == CadEditRecordKind.Erased).Select(r => r.Handle),
                    StringComparer.OrdinalIgnoreCase
                );
                _document._groupRecords.AddRange(records);
                _document.EndGroup();

                if (records.Count == 0)
                {
                    return;
                }

                if (clearSelection)
                {
                    _document.Selection.Clear();
                }
                else if (records.Exists(r => r.Kind == CadEditRecordKind.Erased))
                {
                    _document.Selection.Set(
                        _document.Selection.Handles.Where(h => _document.FindEntity(h) != null).ToList()
                    );
                }

                _document.Announce(
                    CadChangeKind.Edit,
                    _name,
                    erasedBeside.Count == 0
                        ? records
                        : records.FindAll(r => r.Handle == null || r.Unerases || !erasedBeside.Contains(r.Handle))
                );

                foreach (string notice in notices)
                {
                    _document.ReshapeTold?.Invoke(notice);
                }
            }

            /// <summary>Forgets what was written, as the group around it is taken back; true where something was.</summary>
            internal bool Drop()
            {
                if (!Started)
                {
                    return false;
                }

                bool written = Wrote;
                _together.Dispose();
                End();
                return written;
            }

            // Back to nothing written, the levels kept.
            private void End()
            {
                GroupDepth = 0;
                _planned.Clear();
                _noted.Clear();
                _scope = null;
                _inserts = null;
                _closedPolylines = null;
                _nodes?.Dispose();
                _nodes = null;
                _nodesOf = null;
                _space = null;

                foreach (CadOpenLevel level in _levels)
                {
                    level.Mark = null;
                    level.Planned = 0;
                    level.Made = 0;
                }
            }

            private void Close()
            {
                _levels.Clear();
                _document.OpenEdit = null;
            }
        }
    }
}
