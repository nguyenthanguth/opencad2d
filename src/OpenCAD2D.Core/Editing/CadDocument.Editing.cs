using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The editing half of the document: every change goes through <see cref="ApplyEdit"/>, one undo step each (or one for a
    /// group of them, as a command makes), with undo, redo, saving and the <see cref="Changed"/> event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// How undo works. The library writes a change into the drawing at once and has no undo of its own; an erased entity's
    /// handle is never given again, and a record written anew is written in the library's style, not in the bytes the file had.
    /// So an edit is not undone by setting its old values back: the document keeps the drawing as it stood before the first
    /// edit and after every step, each saved to bytes at once and compressed on a worker thread (a drawing of 10 MB takes about
    /// a tenth of that), and undoing a step reads the drawing it stood at before. Undoing every step gives the drawing back byte
    /// for byte, its handles and its <c>$HANDSEED</c> among it, and redo is as exact. The records of a step say what it changed,
    /// so that only the entities it touched are drawn again (see <see cref="GetDisplay"/>) and an owner can recognise its own
    /// edits.
    /// </para>
    /// <para>
    /// After an undo or a redo <see cref="Database"/> is a <see cref="DxfDatabase"/> read from those bytes: a new one, or the
    /// one an undo or a redo left where it goes back to it and nothing has written into it since it was read, so an entity is
    /// held by its handle, not by the object, across them; the spaces are the same <see cref="CadSpace"/> objects, pointed at
    /// the new drawing.
    /// </para>
    /// <para>
    /// After every step, undo and redo, a worker thread reads ahead the drawings the next undo and the next redo go to, from
    /// those same bytes, and walks their entities once, so that an undo finds its drawing read and only the entities its step
    /// touched are drawn again. An undo asked before its drawing is read waits for it. An edit stops the readings still
    /// running, so that it does not share the processor with them, and the drawings wanted after it are read then. A drawing
    /// of more than 256 MB as text is too large to read twice: only the drawing the next undo goes to is read ahead, a redo
    /// reads its drawing when it is asked (1.2 to 4 s for the 801 MB text of a 58 MB DWG), and what is packed or read ahead is
    /// done at low priority, the packing one state at a time on a quarter of the processors.
    /// </para>
    /// <para>
    /// The undo list holds no more than 1 GB of drawings, each counted as an eighth of its text (what packing makes of the
    /// 801 MB text above: about 100 MB): past it the oldest steps are let go of, as UNDO Control One lets go of all but the
    /// last, and U says "Everything has been undone" where the list now begins.
    /// </para>
    /// <para>
    /// A step that moves the view of a space, or changes a setting kept in the drawing (the snap and grid of a viewport,
    /// <see cref="ApplySetting"/>), shares the drawing kept before it and keeps none of its own: undoing it moves the view or
    /// writes the setting back and reads nothing. The drawing read back for another step lacks the settings changed since the
    /// drawing it was kept at, so they are written on it again in order.
    /// </para>
    /// </remarks>
    public sealed partial class CadDocument
    {
        private readonly List<KeptState> _states = new List<KeptState>();
        private readonly List<CadUndoStep> _steps = new List<CadUndoStep>();
        private int _position;
        private int _savedPosition;
        private bool _modifiedSinceSave;
        private bool _hasPath;

        // The drawing was brought from a DXF of R12 and is not saved since: its file is of R12 still.
        private bool _fromR12;
        private int? _entityCount;
        private int _ownerDepth;
        private bool _quietIfEmpty;
        private int _groupDepth;
        private string _groupName;
        private List<CadEditRecord> _groupRecords;
        private bool _groupFailed;
        private bool _groupJoins;
        private int _dialogDepth;
        private CadUndoStep _dialogStep;
        private bool _realTime;
        private CadUndoStep _realTimeStep;
        private bool _realTimeView;
        private CadUndoStep _realTimeViewStep;
        private readonly CadOwnerRegistry _owners = new CadOwnerRegistry();
        private ReadAhead _readUndo;
        private ReadAhead _readRedo;
        private ReadAhead _readReset;
        private Task _reading = Task.FromResult(0);

        /// <summary>The readings ahead of the undo list, the task that ends when the last one has; for the tests to wait on.</summary>
        internal Task ReadingAhead => _reading;

        // The step of the undo list the drawing shown was read from by an undo or a redo, nothing written into it since; else null.
        private KeptState _shownState;

        // The header the drawing shown was read with where Rebind put it in step with the space shown, so that the drawing
        // still saves to the bytes of its state when it is read ahead again (see ReadAhead.SavesAs); else null.
        private HeaderAsRead _headerAsRead;

        /// <summary>The <c>$TILEMODE</c> and <c>$PSLTSCALE</c> a drawing read from kept bytes had, before they followed the space shown.</summary>
        private sealed class HeaderAsRead
        {
            private readonly DxfDatabase _database;
            private readonly bool _tileMode;
            private readonly bool _psltscale;

            public HeaderAsRead(DxfDatabase database)
            {
                _database = database;
                _tileMode = database.TileMode;
                _psltscale = database.Psltscale;
            }

            /// <summary>Whether the header was changed since it was taken.</summary>
            public bool Changed => _database.TileMode != _tileMode || _database.Psltscale != _psltscale;

            /// <summary>Whether this is the header of the drawing given.</summary>
            public bool Of(DxfDatabase database) => ReferenceEquals(_database, database);

            /// <summary>Puts the header back as it was read.</summary>
            public void PutBack()
            {
                _database.TileMode = _tileMode;
                _database.Psltscale = _psltscale;
            }
        }

        private ICadEditGate _gate;
        private ICadEditGate _ownerGate;
        private int _dryRunDepth;

        /// <summary>Tolerance of the active command session edit (defaults to <see cref="Tolerance.Default"/>).</summary>
        internal Tolerance EditTolerance { get; set; } = Tolerance.Default;

        /// <summary>View pixel size in drawing units for the active command session edit (0 when headless).</summary>
        internal double EditGapPixel { get; set; }

        /// <summary>
        /// What gives the rise a line is taken within by the view of the edit at work (<see cref="CadCommands.ClimbAllowed"/>),
        /// asked only where a hatch's boundary is looked for again; null outside a command, where there is no view.
        /// </summary>
        internal Func<double> EditClimb { get; set; }

        /// <summary>The last write of a draw order that put new objects above one object, by which its display list is patched.</summary>
        internal CadDrawPlaced Placed { get; set; }

        /// <summary>The message used when a save, export, or plot to a file is refused during a dry run.</summary>
        internal static readonly string DryRunRefusal = CadTexts.Get("cmd.document.saving-exporting-or-plotting-to-a");

        /// <summary>
        /// When true, <see cref="ApplyEdit"/> runs the edit directly on this scratch preview document, skipping failed-group
        /// refusal, <c>CheckPlanned</c> (the edit gate and the REFEDIT working set), owner hand-over, undo snapshots,
        /// association followers, and change events.
        /// </summary>
        internal bool IsPreviewScratch { get; set; }

        /// <summary>Gets whether the drawing is inside a dry run, during which every save, export, and plot to a file is refused.</summary>
        internal bool IsDryRun => _dryRunDepth > 0;

        /// <summary>Gets or sets the last dry-run refusal recorded while running commands on this drawing.</summary>
        internal string LastDryRunRefusal { get; set; }

        /// <summary>Enters a dry-run scope; pair with <see cref="EndDryRun"/> (or use <see cref="EnterDryRun"/>).</summary>
        internal void BeginDryRun() => _dryRunDepth++;

        /// <summary>Leaves a dry-run scope entered with <see cref="BeginDryRun"/>.</summary>
        internal void EndDryRun()
        {
            if (_dryRunDepth > 0)
            {
                _dryRunDepth--;
            }

            if (_dryRunDepth == 0)
            {
                LastDryRunRefusal = null;
            }
        }

        /// <summary>Enters a dry-run scope that ends when disposed.</summary>
        internal IDisposable EnterDryRun()
        {
            BeginDryRun();
            return new DryRunScope(this);
        }

        /// <summary>Records and throws the dry-run refusal when <see cref="IsDryRun"/> is true.</summary>
        internal void ThrowIfDryRun()
        {
            if (_dryRunDepth > 0)
            {
                LastDryRunRefusal = DryRunRefusal;
                throw new InvalidOperationException(DryRunRefusal);
            }
        }

        /// <summary>Records a dry-run refusal and returns true when <see cref="IsDryRun"/> is true; false otherwise.</summary>
        internal bool RefuseIfDryRun(out string message)
        {
            if (_dryRunDepth > 0)
            {
                LastDryRunRefusal = DryRunRefusal;
                message = DryRunRefusal;
                return true;
            }

            message = null;
            return false;
        }

        private sealed class DryRunScope : IDisposable
        {
            private CadDocument _document;

            public DryRunScope(CadDocument document) => _document = document;

            public void Dispose()
            {
                CadDocument doc = _document;
                _document = null;
                doc?.EndDryRun();
            }
        }

        /// <summary>Gets the owners registered with this document: the code that owns entities it wrote (a model drawing, for one) and says how each may be edited.</summary>
        public CadOwnerRegistry Owners => _owners;

        /// <summary>Raised after the drawing changed: an edit applied, a step undone or redone, a regen, a save; the object events of the step (<see cref="ObjectAppended"/> and the others) are raised just before it. A handler that throws is written to the log and the command line, and the next handler is called.</summary>
        public event EventHandler<CadDocumentChangedEventArgs> Changed;

        /// <summary>
        /// Raised just before the drawing is written to a file, with the file's full path, by <see cref="Save()"/>,
        /// <see cref="SaveAs(string)"/> and <see cref="SaveAsTemplate(string, string, bool, IProgress{double})"/>, as AutoCAD
        /// 2021's <c>Database.BeginSave</c> is; not for <see cref="SaveCopy(string, string)"/> (DXFOUT), which does not save this
        /// drawing. A handler that throws is written to the log and the save goes on. A handler of this event, of
        /// <see cref="SaveComplete"/> or of <see cref="AbortSave"/> may not save the drawing again: <see cref="Save()"/>,
        /// <c>SaveAs</c> and <c>SaveAsTemplate</c> throw <see cref="InvalidOperationException"/> from it, and
        /// <see cref="SaveCopy(string, string)"/> is the way to write a copy.
        /// </summary>
        public event EventHandler<CadSaveEventArgs> BeginSave;

        /// <summary>
        /// Raised after the drawing is written, just before <see cref="Changed"/> tells of the save, with the file's full path
        /// (<see cref="FileName"/> is that file already), as AutoCAD 2021's <c>Database.SaveComplete</c> is.
        /// </summary>
        public event EventHandler<CadSaveEventArgs> SaveComplete;

        /// <summary>
        /// Raised where a save that raised <see cref="BeginSave"/> fails: the file could not be written, or the fields or the
        /// headers could not be made ready for it. The exception still reaches the caller of the save.
        /// </summary>
        public event EventHandler AbortSave;

        /// <summary>Raised just after <see cref="BeginSave"/>'s handlers ran, with the file's full path: the session tells the <c>vlr-beginSave</c> reactors, so that they are called after the handlers of C#.</summary>
        internal event EventHandler<string> Saving;

        /// <summary>
        /// Gets or sets the gate every planned change of an existing entity is asked through before it is written (see
        /// <see cref="ICadEditGate"/>); the gate of the document's <see cref="Owners"/> (<see cref="CadOwnerEditGate"/>) until another
        /// is given, and again when set to null. With no owner registered it lets every edit through.
        /// </summary>
        public ICadEditGate EditGate
        {
            get => _gate ?? (_ownerGate ?? (_ownerGate = new CadOwnerEditGate(_owners)));
            set => _gate = value;
        }

        /// <summary>Gets whether the drawing has a file of its own to <see cref="Save()"/> to: it was opened from one or saved as one.</summary>
        public bool HasFile => _hasPath;

        /// <summary>
        /// Whether a save has to name a file: the drawing has none, or it is a DXF of R12 brought to AutoCAD 2018 on opening,
        /// whose file AutoCAD's QSAVE does not write over but asks a name.
        /// </summary>
        internal bool NeedsSaveAs => !_hasPath || _fromR12;

        /// <summary>
        /// Gets the number of entities in model space, as the file list shows it ("DXF · 412 entities"): counted when first asked
        /// and again after the drawing next changes (an edit, an undo, a redo, a regen).
        /// </summary>
        public int EntityCount
        {
            get
            {
                if (_entityCount == null)
                {
                    // The border polyline of a framed text is no object of its own.
                    _entityCount =
                        CadTextBorders.HandlesOf(Database).Count == 0
                            ? Database.ModelSpace.Count
                            : Database.ModelSpace.Count(entity => !CadTextBorders.IsBorder(entity));
                }

                return _entityCount.Value;
            }
        }

        /// <summary>Gets whether the drawing has been modified since it was opened or last saved, as AutoCAD's DBMOD and the title's * show: once a drawing step (entity, table, drawing variable, view or UCS) is made or undone it stays modified even when U steps back to the saved point, until saved again, while steps made only of in-memory session or app variables leave it false.</summary>
        public bool IsModified =>
            _modifiedSinceSave
            || HasModifiedSteps()
            || HasDrawingRecord(_groupRecords)
            || OpenEdit?.Wrote == true
            || (_ucs != null && _ucs.IsModified);

        /// <summary>
        /// Gets DBMOD as AutoCAD 2021 reads it: 0 while nothing is to be saved, 4 where only variables of the drawing have
        /// changed (LTSCALE), 3 where a layer's colour was changed or it was turned on or off, 1 where layers were added or
        /// changed otherwise, those put together where more than one was done, and 5 where anything else was. AutoCAD's bits of
        /// the window and the view (8, 16) are not kept.
        /// </summary>
        internal int Dbmod => IsModified ? ModifiedBits() : 0;

        /// <summary>The path of the last save of this drawing since it was opened, as SAVENAME reads it; null before one.</summary>
        internal string SavedName { get; private set; }

        /// <summary>The copy autosave last wrote of this drawing, as SAVEFILE reads it; null where none is written.</summary>
        internal string AutosaveFile { get; set; }

        // Every step made since the save tells, the ones undone too: AutoCAD keeps its bits through U.
        private int ModifiedBits()
        {
            if (OpenEdit?.Wrote == true || _savedPosition < 0 || _savedPosition > _steps.Count)
            {
                return 5;
            }

            int bits = 0;
            bool told = false;

            // A step of objects ends the walk: DBMOD is 5 whatever else was done.
            for (int i = Math.Min(_position, _savedPosition); i < _steps.Count && bits != 5; i++)
            {
                bits |= BitsOf(_steps[i].Records, ref told);
            }

            // Modified with no record to tell what of it: the UCS is a variable, anything else is taken for an object's.
            bits |= BitsOf(_groupRecords, ref told);

            if (_ucs != null && _ucs.IsModified)
            {
                bits |= 4;
            }

            return told ? bits
                : _modifiedSinceSave ? 5
                : 4;
        }

        private static int BitsOf(IReadOnlyList<CadEditRecord> records, ref bool told)
        {
            int bits = 0;

            for (int i = 0; i < (records?.Count ?? 0); i++)
            {
                CadEditRecord record = records[i];
                told = true;

                if (record.InMemory && !record.MarksModified)
                {
                    continue;
                }

                if (
                    record.Kind != CadEditRecordKind.SettingChanged
                    && !(
                        record.Kind == CadEditRecordKind.TableChanged
                        && (record.AddsLayer || (record.IsLayerLook && !record.IsViewOrState))
                    )
                )
                {
                    return 5;
                }

                bits |=
                    record.Kind == CadEditRecordKind.SettingChanged ? 4
                    : record.AddsLayer ? 1
                    // A layer told to be as it is already (ON of one that is on) is no change.
                    : record.ChangesNothing ? 0
                    : ChangesColorOrSight(record) ? 3
                    : 1;
            }

            return bits;
        }

        // AutoCAD 2021 reads 3 after a layer's colour or on and off, 1 after its freeze, lock, linetype, lineweight, plotting,
        // description, transparency or name, and 1 after an entmod of it.
        private static bool ChangesColorOrSight(CadEditRecord record) =>
            record.Property.StartsWith("Color of ", StringComparison.Ordinal)
            || record.Property.StartsWith("On ", StringComparison.Ordinal)
            || (
                record.Property.StartsWith("Show ", StringComparison.Ordinal)
                && record.OldValue.StartsWith("Off", StringComparison.Ordinal)
                    != record.NewValue.StartsWith("Off", StringComparison.Ordinal)
            );

        /// <summary>Whether any step between the saved position and the current position modified the drawing (skipping in-memory-only variable steps).</summary>
        private bool HasModifiedSteps()
        {
            if (_position == _savedPosition)
            {
                return false;
            }

            if (_savedPosition < 0 || _savedPosition > _steps.Count)
            {
                return true;
            }

            int from = Math.Min(_position, _savedPosition);
            int to = Math.Max(_position, _savedPosition);
            return !AllInMemoryBetween(from, to);
        }

        /// <summary>Whether every step in [<paramref name="from"/>, <paramref name="to"/>) holds only in-memory variable records.</summary>
        private bool AllInMemoryBetween(int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                if (!_steps[i].IsInMemoryOnly)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether a list of records holds any record that modifies the drawing (anything other than an in-memory-only variable change or a layer told to be as it is).</summary>
        private static bool HasDrawingRecord(IReadOnlyList<CadEditRecord> records)
        {
            if (records == null)
            {
                return false;
            }

            for (int i = 0; i < records.Count; i++)
            {
                if ((!records[i].InMemory || records[i].MarksModified) && !records[i].ChangesNothing)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gets whether there is a step to undo; false while a command's group of edits is open, and while UNDO Control None has
        /// the undo list turned off.
        /// </summary>
        public bool CanUndo => _position > UndoFloor && _groupDepth == 0 && _undoControl != CadUndoControl.None;

        /// <summary>
        /// Gets whether there is a step to redo; false while a command's group of edits is open, and while UNDO Control None is on,
        /// which keeps no steps to put again (AutoCAD 2021: "REDO command disabled. Use UNDO C to turn it on."). Under One the step
        /// just undone can be put again, as AutoCAD 2021 does; a redo list made before One was set is forgotten.
        /// </summary>
        public bool CanRedo => _position < _steps.Count && _groupDepth == 0 && _undoControl != CadUndoControl.None;

        /// <summary>
        /// Gets whether a step is there to undo once the command running has ended: as <see cref="CanUndo"/>, but true also
        /// while a command's group of edits is open when either a previous step is above the undo floor or the open group
        /// holds edits that will become a step when the command ends. A group taken back holds no edits of its own. The
        /// window greys Undo by it, so Undo stays on during a command that has drawn an edit or after an earlier step, and while
        /// UNDO BEgin has a group open, where U says why it takes nothing.
        /// </summary>
        internal bool HasStepsToUndo =>
            _undoControl != CadUndoControl.None
            && (
                _position > UndoFloor
                || _undoGroup != 0
                || (_groupDepth > 0 && !_groupFailed && _groupRecords.Count > 0)
            );

        /// <summary>
        /// Gets whether a step is still there to redo once the command running has ended: as <see cref="CanRedo"/>, but true also
        /// while a command's group of edits is open and holds no edit yet (ending it forgets nothing), and false while it holds
        /// one, since ending the group then makes a step that forgets the steps undone. A group taken back keeps them. The
        /// window greys Redo by it, so that Redo during a command ends the command only where something is redone after it.
        /// </summary>
        internal bool HasStepsToRedo =>
            _position < _steps.Count
            && _undoControl != CadUndoControl.None
            && (_groupDepth == 0 || _groupFailed || _groupRecords.Count == 0);

        /// <summary>Gets the step <see cref="Undo"/> would undo, or null.</summary>
        public CadUndoStep NextUndo => CanUndo ? _steps[_position - 1] : null;

        /// <summary>Gets the step <see cref="Redo"/> would redo, or null.</summary>
        public CadUndoStep NextRedo => CanRedo ? _steps[_position] : null;

        /// <summary>Gets whether a group of edits is open, as while a command runs.</summary>
        public bool IsInGroup => _groupDepth > 0;

        /// <summary>
        /// Gets whether the open group of edits was taken back because an edit of it failed (<see cref="ApplyEdit"/> reads the
        /// drawing back as it stood before the group): every edit after it is refused until the group ends.
        /// </summary>
        internal bool IsGroupTakenBack => _groupFailed;

        // The depth of the group a routine's step opened (1 where it is the outermost), 0 where no routine's step is open.
        private int _routineDepth;

        /// <summary>
        /// Notes that the group just opened is that of a routine's step (<c>OpenLispStep</c>): until it closes, a value the
        /// library refuses before it writes anything costs that edit alone. A group of a program around it keeps what
        /// <see cref="BeginGroup"/> says once the routine's step is closed.
        /// </summary>
        internal void GroupIsOfRoutine()
        {
            if (_routineDepth == 0)
            {
                _routineDepth = _groupDepth;
            }
        }

        /// <summary>
        /// Applies one edit: the one way the presenter changes the drawing. The gate (<see cref="EditGate"/>) is asked about
        /// every planned change of an existing entity first, and one refusal refuses the whole edit with nothing written. Then
        /// <paramref name="apply"/> writes the change; if it throws, the drawing is read back as it stood before and the edit
        /// fails with the exception's message. A made edit is one undo step, or part of the open group's
        /// (<see cref="BeginGroup"/>); the display lists and pick indexes of the spaces it touched are dropped, and
        /// <see cref="Changed"/> is raised.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A planned change of an entity whose owner takes its own edits (<see cref="CadEditRule.MoveOnly"/> or
        /// <see cref="CadEditRule.Edit"/> in <see cref="Owners"/>) is handed to the owner first, as a <see cref="CadEdit"/>
        /// through <see cref="CadOwnerRegistry.TryApply"/>, after the gate let it through: the owner changes the entity and
        /// records its hand edit in edits of its own, which join this one's undo step, so that one undo takes both back. The
        /// action then leaves that entity alone (<see cref="CadEditScope.IsHandled"/>), and is not run at all where the owners
        /// made every planned change. An owner that does not take its edit refuses the whole edit, "The model owner did not
        /// take this edit.", the drawing read back as it was. A mark of handle 2F moved 40 to the right by MOVE reaches its
        /// owner as <c>CadEdit("2F", Move, newValue: "40,0")</c>.
        /// </para>
        /// <para>
        /// The value an owner is given is the planned record's <see cref="CadEditRecord.NewValue"/> (and old value), written as
        /// <see cref="CadEditKind"/> says: the presenter's commands, grips and Properties plan them so. A move planned with no
        /// value is measured: the action is run once, the entity's box seen to move, and the drawing read back before the
        /// owner is asked; so such an action may run twice and is to find its entities through the scope each time. The edits
        /// an owner makes while it applies (inside <see cref="CadOwnerRegistry.TryApply"/>) are its own and are not handed back.
        /// </para>
        /// </remarks>
        /// <param name="name">The name of the step: a command's name, as MOVE, or "Properties", "Grip".</param>
        /// <param name="planned">The changes planned to existing entities, tables and settings, each asked through the gate
        /// where it names an entity; may be null or empty for an edit that only adds entities.</param>
        /// <param name="apply">Writes the change; an entity it makes is added through <see cref="CadEditScope.Append{T}"/>, so
        /// that it is recorded.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name or the action is null.</exception>
        public CadEditResult ApplyEdit(string name, IReadOnlyList<CadEditRecord> planned, Action<CadEditScope> apply)
        {
            ThrowIfInObjectHandler(nameof(ApplyEdit));

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }

            if (IsPreviewScratch)
            {
                try
                {
                    // Nothing is solved in a preview, and the constraints of what it moves are not looked at.
                    using IDisposable nodes = Database.KeepConstraintNodes();
                    apply(new CadEditScope(this, null));
                    return CadEditResult.Done(planned ?? Array.Empty<CadEditRecord>());
                }
                catch (Exception exception)
                {
                    return CadEditResult.Fail(exception);
                }
            }

            if (_groupFailed)
            {
                return CadEditResult.Refuse(GroupFailedWords);
            }

            planned = planned ?? Array.Empty<CadEditRecord>();
            EnsureReferenceStyles();
            EnsureStart();

            // An edit made inside a command, or inside a transaction that has written, is one of the transaction: its abort
            // takes it back. Outside both, a transaction left open and unwritten must not open a group nothing would close.
            if (_groupDepth > 0)
            {
                OpenEdit?.Start();
            }

            string refused = CheckPlanned(planned);

            if (refused != null)
            {
                return CadEditResult.Refuse(refused);
            }

            // A handler told that the objects are about to be written may write others: outside a command this edit's step
            // is then one U with the handler's. Nothing is opened around the edit for it, so that what listens to Changed
            // finds the drawing as it does with no handler.
            bool heard = ObjectsOpening != null && _groupDepth == 0;
            CadUndoStep last = heard ? LastStep : null;
            TellOpening(CadChangeKind.Edit, planned);
            _joinsHandler = heard && !ReferenceEquals(last, LastStep);

            try
            {
                return Planned(name, planned, apply);
            }
            finally
            {
                _joinsHandler = false;
            }
        }

        // Whether the next step made joins the one a handler made before it was written.
        private bool _joinsHandler;

        // What ApplyEdit writes once the edit is let through.
        private CadEditResult Planned(string name, IReadOnlyList<CadEditRecord> planned, Action<CadEditScope> apply)
        {
            _shownState = null;
            StopReading();
            PassGivenHandles();

            // The edits of entities whose owner records its own (a mark moved, a dimension's text overridden) go to the owner
            // first, joining this edit's undo step; the owner's own writes, made while it applies, are not handed over again.
            List<CadEditRecord> owned = _ownerDepth > 0 ? null : Owned(planned);

            if (owned == null || owned.Count == 0)
            {
                return Write(name, planned, apply, null);
            }

            BeginGroup(name);

            try
            {
                return HandOver(name, planned, apply, owned);
            }
            finally
            {
                if (_groupDepth > 0)
                {
                    EndGroup();
                }
            }
        }

        private static readonly string GroupFailedWords = CadTexts.Get("cmd.document.the-command-was-taken-back-after");

        /// <summary>
        /// Asks what <see cref="ApplyEdit"/> asks before it writes, and writes nothing: why an edit that plans these changes would
        /// be refused, as the command line shows it, or null where it would be let through. The command's group having been taken
        /// back, the working set of a reference edited in place and the edit gate are all asked.
        /// </summary>
        /// <param name="planned">The changes planned to existing entities; may be null.</param>
        /// <returns>The words, or null.</returns>
        internal string CheckEdit(IReadOnlyList<CadEditRecord> planned) =>
            _groupFailed ? GroupFailedWords : CheckPlanned(planned ?? Array.Empty<CadEditRecord>());

        /// <summary>Why a planned change of an existing entity is refused, by the working set of a reference edited in place or by the edit gate; null where none is.</summary>
        private string CheckPlanned(IReadOnlyList<CadEditRecord> planned)
        {
            // While a reference is edited in place the objects outside its working set are locked, as AutoCAD's REFEDIT locks them.
            Func<string, bool> locked = RefEditLockTest();

            foreach (CadEditRecord record in planned)
            {
                if (record == null)
                {
                    throw new ArgumentException("A planned change is null.", nameof(planned));
                }

                if (record.Handle == null || record.Kind == CadEditRecordKind.Added)
                {
                    continue;
                }

                DxfEntity entity = FindEntity(record.Handle);

                if (entity == null)
                {
                    return CadTexts.Format("cmd.document.the-drawing-has-no-entity", record.Handle);
                }

                record.Space = FindSpace(record.Handle)?.Name;

                if (locked != null && locked(record.Handle))
                {
                    return CadTexts.Format("cmd.document.the-is-not-in-the-working", KindName(entity), record.Handle);
                }

                if (!EditGate.Allows(this, entity, record, out string reason))
                {
                    return reason
                        ?? CadTexts.Format("cmd.document.the-may-not-be-changed", KindName(entity), record.Handle);
                }
            }

            return null;
        }

        /// <summary>
        /// Applies an edit as <see cref="ApplyEdit"/> does, but one that came to no change at all (no record, as a command whose
        /// work made nothing) is not announced: no <see cref="Changed"/>, no step, as if it had not been asked.
        /// </summary>
        internal CadEditResult ApplyEditUnlessEmpty(
            string name,
            IReadOnlyList<CadEditRecord> planned,
            Action<CadEditScope> apply
        )
        {
            bool before = _quietIfEmpty;
            _quietIfEmpty = true;

            try
            {
                return ApplyEdit(name, planned, apply);
            }
            finally
            {
                _quietIfEmpty = before;
            }
        }

        /// <summary>Marks the start of an owner applying an edit through <see cref="CadOwnerRegistry.TryApply"/>: the edits it makes are its own.</summary>
        internal void EnterOwner() => _ownerDepth++;

        /// <summary>Marks the end of an owner applying an edit.</summary>
        internal void LeaveOwner() => _ownerDepth--;

        /// <summary>Where a line about a dynamic block reshaped without entities goes: the command line of the drawing.</summary>
        internal Action<string> ReshapeTold { get; set; }

        /// <summary>The meters of the command line of the drawing, on which a long work of an edit is shown; null for a drawing with none.</summary>
        internal Func<CadProgress> ProgressOf { get; set; }

        /// <summary>Runs a change through the session of the drawing, which tells the variables it changes; null for a drawing with none.</summary>
        internal Action<Action> VariablesTeller { get; set; }

        /// <summary>
        /// Runs what a dialog does at OK or Apply, or what a row of Properties writes, and tells each system variable it changed,
        /// once, as <see cref="CadCommandSession.SystemVariableChanged"/> says.
        /// </summary>
        /// <param name="change">What is done.</param>
        internal void TellingVariables(Action change)
        {
            if (VariablesTeller == null)
            {
                change();
            }
            else
            {
                VariablesTeller(change);
            }
        }

        /// <summary>Runs a change as <see cref="TellingVariables(Action)"/> does and gives what it came to.</summary>
        /// <param name="change">What is done.</param>
        /// <returns>What <paramref name="change"/> gave.</returns>
        internal T TellingVariables<T>(Func<T> change)
        {
            T result = default;
            TellingVariables(() =>
            {
                result = change();
            });
            return result;
        }

        /// <summary>Whether Esc stopped the solve of the constraints in the edit last applied by the command line.</summary>
        internal bool SolveStopped { get; set; }

        /// <summary>Writes an edit: the action run, the records kept as a step or in the open group, the change announced.</summary>
        private CadEditResult Write(
            string name,
            IReadOnlyList<CadEditRecord> planned,
            Action<CadEditScope> apply,
            HashSet<string> handled
        )
        {
            var scope = new CadEditScope(this, handled);
            CadLayerSnapshot layersBefore = BeginLayerCapture(planned);
            List<CadEditRecord> records = null;
            List<string> notices = null;
            Exception failed = null;
            bool clearSelection = false;
            IReadOnlyList<string> reshaped = Array.Empty<string>();

            DxfFile file = Database.File;
            int edits = file.EditCount;

            lock (_handleLock)
            {
                // The try covers the handle, layer and space bookkeeping after the edit too: a failure there now takes
                // the edit back as well, where it used to reach the caller with the edit kept.
                try
                {
                    // The pictures the edit fills, of blocks made in code, are kept unplaced until something reads them: 100
                    // lines added one by one to a block are placed once. Ended with the try, before a failed edit is taken back.
                    using IDisposable together = Database.PlaceTogether();
                    // The presenter solves the constraints itself, from where their nodes stood before the edit: TransformBy of the
                    // library is not to take them along.
                    using IDisposable nodes = Database.KeepConstraintNodes();
                    Dictionary<string, CadHatchAssociation.BlockBefore> insertBefore =
                        CadHatchAssociation.CaptureBlocks(this, planned);
                    HashSet<string> closedPolylinesBefore = CadHatchAssociation.CaptureClosedPolylines(this, planned);
                    // Read before the edit: a text it erases is no longer found to read.
                    CadTextBorders.HandlesOf(Database);
                    (int, int, int, int) units = CadConstraints.WordUnits(Database);
                    // The constraints of a polyline are read before it is cut, to go with its segments.
                    List<(CadConstraints.Work, string)> cut = CadConstraints.BeforeCut(this, planned);
                    using (var heard = new CadReadLoss())
                    {
                        apply(scope);
                        reshaped = heard.Reshaped;
                    }

                    notices = new List<string>();
                    var before = new EditBefore(cut, insertBefore, closedPolylinesBefore, units, layersBefore);
                    records = Settle(planned, scope, before, notices, out clearSelection);
                }
                catch (Exception exception)
                {
                    _byHandle = null;
                    _blockByHandle = null;
                    failed = exception;
                }
            }

            if (failed != null)
            {
                // A value the library refused before it wrote anything costs that edit alone: the routine's other edits stay
                // and it may go on, as AutoCAD 2021 refuses a value and keeps what the routine did before it.
                if (
                    _routineDepth > 0
                    && failed is ArgumentException
                    && ReferenceEquals(Database.File, file)
                    && file.EditCount == edits
                    && scope.Records.Count == 0
                )
                {
                    // A fault of ours would come the same way, so each one is said.
                    GeometryHelperLog.Warn("CadDocument: the edit " + name + " was refused.", failed);
                    return CadEditResult.Fail(failed);
                }

                // A work stopped by Esc is no fault to be logged.
                if (!(failed is OperationCanceledException))
                {
                    GeometryHelperLog.Warn("CadDocument: the edit " + name + " failed and was taken back.", failed);
                }

                TakeBack();
                return CadEditResult.Fail(failed);
            }

            // Told as the edit is made, whoever made it: a command, a grip, Properties, LISP or a program.
            foreach (string line in reshaped)
            {
                ReshapeTold?.Invoke(line);
            }

            if (_quietIfEmpty && records.Count == 0)
            {
                return CadEditResult.Done(records, notices);
            }

            if (clearSelection)
            {
                Selection.Clear();
            }

            if (_groupDepth > 0)
            {
                _groupRecords.AddRange(records);
            }
            else
            {
                Commit(name, records);
            }

            Announce(CadChangeKind.Edit, name, records);
            return CadEditResult.Done(records, notices);
        }

        // What an edit is read for before it is written, which what follows it needs.
        private sealed class EditBefore
        {
            public EditBefore(
                List<(CadConstraints.Work, string)> cut,
                Dictionary<string, CadHatchAssociation.BlockBefore> inserts,
                HashSet<string> closedPolylines,
                (int, int, int, int) units,
                CadLayerSnapshot layers
            )
            {
                Cut = cut;
                Inserts = inserts;
                ClosedPolylines = closedPolylines;
                Units = units;
                Layers = layers;
            }

            public List<(CadConstraints.Work, string)> Cut { get; }

            public Dictionary<string, CadHatchAssociation.BlockBefore> Inserts { get; }

            public HashSet<string> ClosedPolylines { get; }

            public (int, int, int, int) Units { get; }

            public CadLayerSnapshot Layers { get; }
        }

        /// <summary>
        /// What follows an edit just written, in the same step: constraints, associations and the bookkeeping of handles, layers
        /// and spaces. Gives the records of the whole of it. Called under the lock of the handles.
        /// </summary>
        private List<CadEditRecord> Settle(
            IReadOnlyList<CadEditRecord> planned,
            CadEditScope scope,
            EditBefore before,
            List<string> notices,
            out bool clearSelection
        )
        {
            clearSelection = false;
            // A long command's Esc is heard between the passes that follow its edit too; the edit is taken back.
            CadProgressMeter meter = CadProgressMeter.Current;
            meter?.ThrowIfCancelled();
            int removed = 0;

            if (before.Cut != null)
            {
                var erasedWith = new List<CadEditRecord>();
                removed = CadConstraints.CarryPieces(before.Cut, scope.Records, erasedWith);
                erasedWith.ForEach(scope.Record);
            }

            // A framed text of a drawing older than R2018 changed takes its border polyline out with it.
            CadTextBorders.Follow(this, planned, scope);

            CadTableEditor.GiveOwnPictures(this, scope);
            meter?.ThrowIfCancelled();

            // The objects constraints tie to what the edit changed move to keep them (or the edit is taken back); what they
            // move is what the other associations then follow, as if the edit had moved it.
            List<CadEditRecord> solved = CadConstraints.Follow(this, planned, scope.Records, notices, ref removed);

            if (removed > 0)
            {
                notices.Add(CadTexts.Plural("cmd.document.constraints-removed", removed));
            }

            IReadOnlyList<CadEditRecord> seen = scope.Records;

            if (solved.Count > 0)
            {
                var both = new List<CadEditRecord>(scope.Records);
                both.AddRange(solved);
                seen = both;
            }

            meter?.ThrowIfCancelled();

            // The associative dimensions tied to what the edit changed follow it, in the same step.
            List<CadEditRecord> followed = CadDimAssociation.Follow(this, planned, seen, notices);
            followed.AddRange(solved);

            // The words of constraints are written in the drawing's units.
            if (!before.Units.Equals(CadConstraints.WordUnits(Database)))
            {
                followed.AddRange(CadConstraints.Restate(this));
            }

            meter?.ThrowIfCancelled();

            // A center mark or center line follows the circle or the lines it is drawn from.
            followed.AddRange(CadCenterMarks.Follow(this, planned, seen));

            // An associative array follows what the edit did to its INSERT or its path curve.
            followed.AddRange(CadArrays.Follow(this, planned, seen, scope.ArraysKept));

            // A viewport clipped by an entity follows the entity: its frame is the box of the entity again.
            followed.AddRange(CadViewportClips.Follow(this, planned, seen));

            // A dimension or multileader broken at objects follows them: the breaks are made again where they cross it now.
            followed.AddRange(CadBreakFollow.Follow(this, planned, seen));

            // A leader whose annotation the edit erased points to none.
            followed.AddRange(CadLeaderNotes.Follow(this, planned, seen));

            // An associative hatch follows edits to its boundary objects, or drops associativity when erased/opened or moved alone.
            followed.AddRange(
                CadHatchAssociation.Follow(this, planned, seen, notices, before.Inserts, before.ClosedPolylines)
            );

            meter?.ThrowIfCancelled();
            var records = new List<CadEditRecord>(planned.Count + scope.Records.Count + followed.Count);
            records.AddRange(planned);
            records.AddRange(scope.Records);
            records.AddRange(followed);
            KeepHandlesLocked(records, scope);
            CadTextBorders.Note(this, records, scope);
            meter?.ThrowIfCancelled();
            EndLayerCapture(before.Layers);
            _entityCount = null;

            if (records.Exists(r => r.Kind == CadEditRecordKind.TableChanged && !r.DrawsNothing))
            {
                clearSelection = AddNewSpaces(records);
            }

            return records;
        }

        /// <summary>
        /// Brings the index of handles up to date after an edit without walking every space again where it can: an entity the
        /// edit added through its scope is put in, one it erased stays and is found erased, and one it moved or changed is the
        /// same object; any other edit (a table, an entity added by a record alone) drops the index, to be made again when next
        /// asked. A drawing of a million entities is then not walked after every edit.
        /// </summary>
        private void KeepHandlesLocked(IReadOnlyList<CadEditRecord> records, CadEditScope scope)
        {
            if (_byHandle == null)
            {
                return;
            }

            foreach (CadEditRecord record in records)
            {
                switch (record.Kind)
                {
                    case CadEditRecordKind.Transformed:
                    case CadEditRecordKind.PropertyChanged:
                    case CadEditRecordKind.Reshaped:
                    case CadEditRecordKind.Erased:
                    case CadEditRecordKind.SettingChanged:
                        continue;
                    case CadEditRecordKind.TableChanged
                        when record.IsLayerLook
                            || record.AddsLayer
                            || record.DrawsNothing
                            || record.ForgetsNames
                            || record.ReordersSpace
                            || (record.RedrawsUsersOfBlock && !EditsBlock(record.NewValue ?? record.OldValue))
                            || record.Redrawn != null:
                        continue;
                    case CadEditRecordKind.Added:
                        DxfEntity entity = scope.AddedEntityOf(record);
                        CadSpace space = SpaceNamed(record.Space);

                        if (
                            entity != null
                            && space != null
                            && !string.IsNullOrEmpty(record.Handle)
                            && string.Equals(entity.Handle, record.Handle, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            _byHandle[record.Handle] = entity.Item;
                            _blockByHandle[record.Handle] = space.Block;

                            if (entity is DxfHatch)
                            {
                                _hasHatch = true;
                            }

                            continue;
                        }

                        break;
                }

                _byHandle = null;
                _blockByHandle = null;
                return;
            }
        }

        /// <summary>Brings the index of handles up to date with what an edit just wrote, as it is after the edit is made: for the next write of an edit that is still being made (<see cref="CadCommandContext.ApplyTogether"/>), which looks up what the last one added.</summary>
        internal void KeepHandles(IReadOnlyList<CadEditRecord> records, CadEditScope scope)
        {
            lock (_handleLock)
            {
                KeepHandlesLocked(records, scope);
            }
        }

        /// <summary>The planned changes of entities whose owner takes its edits itself: those of the rules MoveOnly and Edit.</summary>
        private List<CadEditRecord> Owned(IReadOnlyList<CadEditRecord> planned)
        {
            List<CadEditRecord> owned = null;

            foreach (CadEditRecord record in planned)
            {
                if (
                    record.Handle == null
                    || record.Kind == CadEditRecordKind.Added
                    || record.Kind == CadEditRecordKind.TableChanged
                    || record.Kind == CadEditRecordKind.SettingChanged
                )
                {
                    continue;
                }

                DxfEntity entity = FindEntity(record.Handle);
                CadEditRule rule = entity == null ? CadEditRule.Free : _owners.GetEditRule(entity);

                if (rule == CadEditRule.MoveOnly || rule == CadEditRule.Edit)
                {
                    (owned ?? (owned = new List<CadEditRecord>())).Add(record);
                }
            }

            return owned;
        }

        /// <summary>
        /// Hands the edits of owned entities to their owners, then writes the rest, all in the group just opened. A move
        /// planned with no displacement is measured first: the action is run, the entity's box seen to move, and the drawing
        /// read back as it was. An owner that does not take its edit refuses the whole edit, the drawing as it was.
        /// </summary>
        private CadEditResult HandOver(
            string name,
            IReadOnlyList<CadEditRecord> planned,
            Action<CadEditScope> apply,
            List<CadEditRecord> owned
        )
        {
            PackedDrawing savepoint = Snapshot();
            int kept = _groupRecords.Count;
            Dictionary<string, string> measured = null;

            if (owned.Exists(r => r.NewValue == null && CadOwnerEditGate.KindOf(r) == CadEditKind.Move))
            {
                var before = new Dictionary<string, GeoPoint3>(StringComparer.OrdinalIgnoreCase);

                foreach (CadEditRecord record in owned)
                {
                    if (record.NewValue == null && CadOwnerEditGate.KindOf(record) == CadEditKind.Move)
                    {
                        if (!TryCorner(FindEntity(record.Handle), out GeoPoint3 corner))
                        {
                            return CadEditResult.Refuse(
                                CadTexts.Format(
                                    "error.document.the-move-of-the-cannot-be",
                                    KindName(FindEntity(record.Handle)),
                                    record.Handle
                                )
                            );
                        }

                        before[record.Handle] = corner;
                    }
                }

                try
                {
                    apply(new CadEditScope(this, null));
                }
                catch (Exception exception)
                {
                    GeometryHelperLog.Warn(
                        "CadDocument: the edit " + name + " failed while its move was measured.",
                        exception
                    );
                    Restore(savepoint, kept);
                    return CadEditResult.Fail(exception);
                }

                measured = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<string, GeoPoint3> pair in before)
                {
                    if (TryCorner(FindEntity(pair.Key), out GeoPoint3 after))
                    {
                        measured[pair.Key] = Value(after.X - pair.Value.X) + "," + Value(after.Y - pair.Value.Y);
                    }
                }

                Restore(savepoint, kept);
            }

            var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadEditRecord record in owned)
            {
                CadEdit edit = ToOwnerEdit(record, measured);
                bool took = false;

                if (edit != null)
                {
                    took = _owners.TryApply(this, edit);
                }

                if (!took)
                {
                    if (!_groupFailed)
                    {
                        Restore(savepoint, kept);
                    }

                    return CadEditResult.Refuse(CadTexts.Get("error.document.the-model-owner-did-not-take"));
                }

                handled.Add(record.Handle);
            }

            // Where the owners made every planned change, the action is not run: it would write what they wrote.
            if (planned.All(r => r.Handle != null && handled.Contains(r.Handle)))
            {
                return CadEditResult.Done(planned.ToArray());
            }

            return Write(name, planned, apply, handled);
        }

        /// <summary>Reads the drawing back from a savepoint taken in the open group, the group's records made since dropped.</summary>
        private void Restore(PackedDrawing savepoint, int kept)
        {
            Reload(savepoint, null);

            // Back at the state before the group.
            if (ReferenceEquals(savepoint, _states[_position].Bytes))
            {
                NoteGroupStart();
            }

            RestoreRolledBackLayerUsed(kept);
            SyncLayerFilter();

            List<CadEditRecord> dropped = null;

            if (_groupRecords != null && _groupRecords.Count > kept)
            {
                dropped = _groupRecords.GetRange(kept, _groupRecords.Count - kept);
                MoveUcs(dropped, true);
                MoveSpaceAndViewport(dropped, true);
                MoveViews(dropped, true);
                CadHatchAssociation.NoteRedefined(this, dropped, -1);
                _groupRecords.RemoveRange(kept, _groupRecords.Count - kept);
            }

            // What an open edit appended before the savepoint is an object of the drawing just read, no longer the one it was.
            OpenEdit?.Reread();

            // And what a command appended, where the abort is that of a tool's overrule asked while the command writes.
            if (CadObjectOverrules.Writing is { } writing && writing.Document == this)
            {
                writing.Reread(FindKept);
            }

            AnnounceRollback(_groupName, dropped);
        }

        /// <summary>
        /// The edit of the owner contract a planned change is (<see cref="CadEditKind"/> says the formats): a transformation
        /// the move, turn, scale or mirror its property names with its value, a grip that only translates a move, a reshaping
        /// grip the grip's index with where it was and where it went, a property its label and texts, an erase.
        /// </summary>
        private static CadEdit ToOwnerEdit(CadEditRecord record, Dictionary<string, string> measured)
        {
            switch (record.Kind)
            {
                case CadEditRecordKind.Erased:
                    return new CadEdit(record.Handle, CadEditKind.Erase);
                case CadEditRecordKind.PropertyChanged:
                    return new CadEdit(
                        record.Handle,
                        CadEditKind.Property,
                        record.Property,
                        record.OldValue,
                        record.NewValue
                    );
                case CadEditRecordKind.Reshaped:
                    string grip =
                        record.Property != null && record.Property.StartsWith("Grip ", StringComparison.Ordinal)
                            ? record.Property.Substring(5)
                            : record.Property;
                    return new CadEdit(record.Handle, CadEditKind.Grip, grip, record.OldValue, record.NewValue);
                case CadEditRecordKind.Transformed:
                    string value = record.NewValue;

                    if (value == null && measured != null)
                    {
                        measured.TryGetValue(record.Handle, out value);
                    }

                    return new CadEdit(record.Handle, CadOwnerEditGate.KindOf(record), null, null, value);
                default:
                    return null;
            }
        }

        /// <summary>The least corner of an entity's box, which a move carries by its displacement; false for one with no box.</summary>
        private static bool TryCorner(DxfEntity entity, out GeoPoint3 corner)
        {
            corner = default;

            if (entity == null)
            {
                return false;
            }

            try
            {
                GeoAabb3 box = CadSolids.ExtentsOf(entity);

                if (box.IsEmpty)
                {
                    return false;
                }

                corner = box.Min;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>A measured coordinate of a move, to 15 figures, so that the last bit a subtraction leaves is not written: 40, not 40.000000000000007.</summary>
        private static string Value(double value) =>
            value.ToString("G15", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// Opens a group of edits that becomes one undo step when it is closed, as a command that draws line after line is one
        /// step. Groups nest; the outermost names the step. An edit of the group that fails takes the whole group back.
        /// </summary>
        /// <param name="name">The name of the step.</param>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        public void BeginGroup(string name)
        {
            ThrowIfInObjectHandler(nameof(BeginGroup));

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (_groupDepth++ == 0)
            {
                EnsureReferenceStyles();
                EnsureStart();
                _groupName = name;
                _groupRecords = new List<CadEditRecord>();
                _groupFailed = false;
                _routineDepth = 0;
                NoteGroupStart();
            }
        }

        // The file of the drawing and the count of its writes where the open group still stands as the state before it, so that
        // a savepoint tells an edit that wrote and left no record from a group that has done nothing.
        private readonly WeakReference<DxfFile> _groupFile = new WeakReference<DxfFile>(null);
        private int _groupEdits;

        private void NoteGroupStart()
        {
            _groupFile.SetTarget(Database.File);
            _groupEdits = Database.File.EditCount;
        }

        /// <summary>Gives the step of the group open now another name.</summary>
        internal void RenameGroup(string name)
        {
            if (_groupDepth > 0)
            {
                _groupName = name;
            }
        }

        /// <summary>Closes the group <see cref="BeginGroup"/> opened; the outermost makes its edits one undo step, if it made any.</summary>
        /// <exception cref="InvalidOperationException">Thrown when no group is open.</exception>
        public void EndGroup()
        {
            ThrowIfInObjectHandler(nameof(EndGroup));
            EndGroup(false);
        }

        /// <summary>Gets the step an undo takes back next, whatever the undo control allows; null where no step was made. Read to tell whether a step is still the last.</summary>
        internal CadUndoStep LastStep => _position > 0 ? _steps[_position - 1] : null;

        /// <summary>
        /// Closes the group as <see cref="EndGroup()"/> does; with <paramref name="joinsPrevious"/> the step it makes is taken
        /// back and put again together with the step before it (<see cref="CadUndoStep.JoinsPrevious"/>), where that step is
        /// above the undo floor, so that the forms typed one after the other at the command line are one U.
        /// </summary>
        /// <param name="joinsPrevious">Whether the step joins the one before it.</param>
        /// <returns>Whether a step was made: the outermost group closed with edits that held.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no group is open.</exception>
        internal bool EndGroup(bool joinsPrevious)
        {
            // A transaction left open goes into the group that ends around it, as AutoCAD 2021 keeps its changes.
            if (OpenEdit != null && _groupDepth <= OpenEdit.GroupDepth)
            {
                OpenEdit.Flush(quietly: true);
            }

            if (_groupDepth == 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.no-group-of-edits-is-open"));
            }

            if (--_groupDepth < _routineDepth)
            {
                _routineDepth = 0;
            }

            if (_groupDepth > 0)
            {
                return false;
            }

            if (_layerSetDepth == 0)
            {
                KeepLayerSet(true);
            }

            List<CadEditRecord> records = _groupRecords;
            string name = _groupName;
            bool failed = _groupFailed;
            bool joins = joinsPrevious || _groupJoins;
            _groupRecords = null;
            _groupName = null;
            _groupFailed = false;
            _groupJoins = false;

            if (!failed && records.Count > 0)
            {
                Commit(name, records, joins);
                return true;
            }

            _layerMade = null;
            ReadAround();
            return false;
        }

        /// <summary>
        /// Closes the group a command opened, as <see cref="EndGroup()"/> does, and where it made no step makes one of no edits
        /// named <paramref name="name"/> (<see cref="CommitEmptyStep"/>), as AutoCAD 2021 makes a step of every command that ends,
        /// DIST and LIST as well as LINE, and the one Esc ended: U takes it back and writes its name, and the edits of the command
        /// before it stay.
        /// </summary>
        /// <param name="name">The name of the command, for the step it makes where it made none.</param>
        internal void EndCommandGroup(string name)
        {
            ThrowIfInObjectHandler(nameof(EndGroup));

            // EndGroup takes in what a transaction begun inside the command left open. One open since before the command's step
            // stays as it is, so that an abort of it still takes back what the command did.
            if (!EndGroup(false))
            {
                CommitEmptyStep(name);
            }
        }

        /// <summary>
        /// Makes a step of no edits, as a command that changed nothing leaves in AutoCAD 2021: it shares the drawing kept before it
        /// (nothing is saved or packed, as a zoom's step does not), leaves the drawing as modified as it was, and forgets the steps
        /// undone, as a step made does. Nothing is made while a group of edits is open (its edits are one step, or none), nor on
        /// the scratch drawing of a preview.
        /// </summary>
        /// <param name="name">The name of the step: the command's.</param>
        internal void CommitEmptyStep(string name)
        {
            if (_groupDepth > 0 || IsPreviewScratch)
            {
                return;
            }

            EnsureStart();
            ForgetRedo();
            CadUndoStep step = CadUndoStep.OfNoEdits(name);
            step.GroupId = _undoGroup;
            _steps.Add(step);
            _states.Add(_states[_position]);
            _position++;
            LimitUndo();
            _realTimeStep = null;
            _realTimeViewStep = null;
            ReadAround();
        }

        /// <summary>
        /// Closes every open group and takes its edits back, putting the drawing, space views, ZOOM Previous lists and
        /// recorded settings (including session-only variables) back as they stood before the group began, as a command
        /// that fails part way changes nothing. A group that changed only views and recorded settings skips reloading
        /// the drawing.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when no group is open.</exception>
        public void CancelGroup()
        {
            ThrowIfInObjectHandler(nameof(CancelGroup));

            if (_groupDepth == 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.no-group-of-edits-is-open"));
            }

            // What a transaction open in the group wrote goes back with it.
            bool written = OpenEdit?.Drop() ?? false;
            bool made = !_groupFailed && (_groupRecords.Count > 0 || written);
            List<CadEditRecord> records = _groupRecords;
            string name = _groupName;
            _groupDepth = 0;
            _routineDepth = 0;
            _layerBefore = _layerSetDepth == 0 ? null : _layerBefore;
            _groupRecords = null;
            _groupName = null;
            _groupFailed = false;
            _groupJoins = false;

            if (made)
            {
                bool shared = !written && SharesState(records);

                if (shared)
                {
                    MoveSettings(records, true);
                    MoveViews(records, true);
                    ReadFirstDrawingAgain(records, true);
                }
                else
                {
                    Reload(_states[_position].Bytes, null);
                    ReplaySettings();
                    MoveUcs(records, true);
                    MoveSpaceAndViewport(records, true);
                    MoveViews(records, true);
                }

                AnnounceRollback(name, records);
            }

            ReadAround(afterEdit: false);
        }

        /// <summary>
        /// Takes a savepoint inside the open group, which <see cref="BackTo"/> reads the drawing back to: the Undo option inside
        /// TRIM, EXTEND, LENGTHEN, OFFSET, FILLET and CHAMFER takes back the last pick so, the rest of the command's edits kept
        /// in its one step. Where the group has made nothing yet the savepoint is the drawing before the group, so the first
        /// pick of a command costs no saving.
        /// </summary>
        /// <param name="packLater">Whether the savepoint is packed only when it is read back, for one that mostly is not, as a transaction's.</param>
        /// <exception cref="InvalidOperationException">Thrown when no group is open.</exception>
        internal CadGroupMark MarkGroup(bool packLater = false)
        {
            if (_groupDepth == 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.no-group-of-edits-is-open"));
            }

            EnsureStart();
            int kept = _groupRecords.Count;

            if (
                kept == 0
                && !HasSettingsRun()
                && _groupFile.TryGetTarget(out DxfFile started)
                && ReferenceEquals(Database.File, started)
                && started.EditCount == _groupEdits
            )
            {
                KeptState state = _states[_position];
                return new CadGroupMark(new Lazy<PackedDrawing>(() => state.Bytes), kept);
            }

            // Saved as the undo list saves a step, the runs of bytes the drawing was read as kept where they lie, then packed: the blocks
            // of the array it was read from are packed once for every state, and only the records edited since are deflated here. 100
            // savepoints of a drawing of 50 000 lines cost 934 to 971 ms as full snapshots, 16 to 17 ms so.
            var saved = new SavedSlices();
            Database.SaveState(saved);
            saved.Complete();
            _savedLength = (int)saved.Length;
            object unread = Database.UnreadState;
            var packed = new Lazy<PackedDrawing>(() =>
            {
                PackedDrawing made = PackedDrawing.Pack(saved);
                made.Unread = unread;
                return made;
            });

            if (!packLater)
            {
                _ = packed.Value;
            }

            return new CadGroupMark(packed, kept);
        }

        /// <summary>Reads the drawing back to a savepoint <see cref="MarkGroup"/> took in the group still open, the records made since dropped.</summary>
        internal void BackTo(CadGroupMark mark)
        {
            if (_groupDepth == 0 || _groupFailed)
            {
                return;
            }

            Restore(mark.State, mark.Kept);
        }

        /// <summary>Drags a grip of an entity to a point, one undo step, as <see cref="CadGrips.Drag"/> says.</summary>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <param name="newPoint">The point it is dragged to, in drawing units.</param>
        /// <returns>What came of it.</returns>
        public CadEditResult GripDrag(string handle, int gripIndex, GeoPoint2 newPoint) =>
            CadGrips.Drag(this, handle, gripIndex, newPoint);

        /// <summary>Gets how many times <see cref="Undo"/> took steps back: a window tells whether its Undo took one back by it, since the Esc that ends a command first can add a step of no edits that the undo then takes back.</summary>
        internal int UndoneCount { get; private set; }

        /// <summary>Gets whether the last <see cref="Undo"/> took what was changed before the drawing had a step (<see cref="CadUndoStep.IsBase"/>), which U does not name and does not count.</summary>
        internal bool UndoneWasBase { get; private set; }

        /// <summary>Gets how many times <see cref="Redo"/> put steps again; see <see cref="UndoneCount"/>.</summary>
        internal int RedoneCount { get; private set; }

        // The steps a walk of UNDO or REDO n has taken and not yet carried out on the drawing, in the order taken; null
        // outside one (see TakeTogether).
        private List<CadUndoStep> _taken;

        /// <summary>
        /// Runs <paramref name="walk"/>, a row of calls of <see cref="Undo"/> (or of <see cref="Redo"/>), as UNDO 10 makes it, and
        /// reads the drawing once, after the last: the position moves at each call, and the drawing, its views and settings are
        /// brought to where it stands when the walk ends, told in one change. UNDO 10 of a drawing of 100,000 lines reads one
        /// drawing, 0.19 s, where it read ten, 1.2 s.
        /// </summary>
        /// <param name="undo">Whether the walk undoes; false where it redoes. It does not mix the two.</param>
        /// <param name="walk">The calls.</param>
        internal void TakeTogether(bool undo, Action walk)
        {
            _taken = new List<CadUndoStep>();

            try
            {
                walk();
            }
            finally
            {
                List<CadUndoStep> taken = _taken;
                _taken = null;

                if (taken.Count > 0)
                {
                    Carry(taken, undo);
                }
            }
        }

        // Brings the drawing to where the steps just taken leave it, and tells of them.
        private void Carry(List<CadUndoStep> steps, bool undo)
        {
            IReadOnlyList<CadEditRecord> records = RecordsOf(steps);
            Move(steps, records, undo);
            CadHatchAssociation.NoteRedefined(this, records, undo ? -1 : 1);
            Announce(undo ? CadChangeKind.Undo : CadChangeKind.Redo, steps[0].Name, records);
        }

        /// <summary>Undoes the last step: the drawing is read back as it stood before it (see the remarks of the class).</summary>
        /// <returns>False when there was nothing to undo or a group is open.</returns>
        public bool Undo()
        {
            ThrowIfInObjectHandler(nameof(Undo));

            if (!CanUndo)
            {
                return false;
            }

            NoteGivenHandles();
            List<CadUndoStep> undone = StepsToUndo(out int position);
            // Latest first, as they are taken back.
            TellOpening(CadChangeKind.Undo, Enumerable.Reverse(undone).SelectMany(s => s.Records));
            _position = position;
            UndoneWasBase = undone.Exists(s => s.IsBase);
            // Back at the start of a group still open, what is made next is in the group and no step with what came before it.
            if (position < _groupBegunAt || (position == _groupBegunAt && _undoGroup == 0))
            {
                _groupBegunAt = -1;
            }
            UndoneCount++;

            if (undone.Any(s => !s.IsInMemoryOnly))
            {
                _modifiedSinceSave = true;
            }

            ForgetUndoMarks();
            _lastUndoBatch = 1;
            _realTimeStep = null;
            _realTimeViewStep = null;

            if (_taken != null)
            {
                _taken.AddRange(undone);
            }
            else
            {
                Carry(undone, true);
            }

            return true;
        }

        /// <summary>Redoes the step undone last.</summary>
        /// <returns>False when there was nothing to redo or a group is open.</returns>
        public bool Redo()
        {
            ThrowIfInObjectHandler(nameof(Redo));

            if (!CanRedo)
            {
                return false;
            }

            List<CadUndoStep> redone = StepsToRedo(out int position);
            TellOpening(CadChangeKind.Redo, redone.SelectMany(step => step.Records));
            _position = position;
            RedoneCount++;

            if (redone.Any(s => !s.IsInMemoryOnly))
            {
                _modifiedSinceSave = true;
            }

            UndoListEnded = false;
            _lastUndoBatch = 0;
            LimitUndo();
            _realTimeStep = null;
            _realTimeViewStep = null;

            if (_taken != null)
            {
                _taken.AddRange(redone);
            }
            else
            {
                Carry(redone, false);
            }

            return true;
        }

        /// <summary>The records of steps taken back or put again together, in the order given.</summary>
        private static IReadOnlyList<CadEditRecord> RecordsOf(List<CadUndoStep> steps)
        {
            if (steps.Count == 1)
            {
                return steps[0].Records;
            }

            var records = new List<CadEditRecord>();

            foreach (CadUndoStep step in steps)
            {
                records.AddRange(step.Records);
            }

            return records;
        }

        /// <summary>
        /// Brings the drawing, its settings and the views to where an undo or a redo of steps goes: the drawing read from the
        /// state the new position holds, with the settings changed since that state put on it again, unless the steps changed
        /// only the view of spaces and settings kept in the drawing, which leave the drawing as it is and put those back.
        /// </summary>
        private void Move(List<CadUndoStep> steps, IReadOnlyList<CadEditRecord> records, bool undo)
        {
            bool shared = steps.TrueForAll(s => SharesState(s));
            if (shared)
            {
                ReadAround(afterEdit: false);
            }
            else
            {
                ReadKeepingTiles(records);
            }

            foreach (CadUndoStep step in steps)
            {
                // A step that changed a viewport's own settings makes that viewport current again first, as AutoCAD 2021's U
                // does after a click in another: the change is taken back from the viewport that got it. Steps taken back
                // together, as UNDO 2, may be of different ones.
                if (step.Tile > 0)
                {
                    _tiles?.MakeCurrent(step.Tile);
                }

                if (step.TileChanges != null)
                {
                    _tiles?.Put(step.TileChanges, !undo);
                }

                // On U/REDO, MoveViews runs before CTAB space switches so landing in a layout clears paper-space
                // ZOOM Previous history, matching AutoCAD 2021 (view-restore-redo-l2.out).
                MoveViews(step.Records, undo);
                MoveLayerSets(step, undo);

                if (shared)
                {
                    MoveSettings(step.Records, undo);
                }
                else
                {
                    MoveUcs(step.Records, undo);
                    MoveSpaceAndViewport(step.Records, undo);
                }
            }

            if (!shared && _tiles != null)
            {
                ShowElevationBack(steps, undo);
            }

            ReadFirstDrawingAgain(records, undo);
        }

        // Where the drawing was read for steps that changed the elevation, it is the one they leave: a split taken back with
        // them shows its tile's, which may be the one they are taking back.
        private void ShowElevationBack(List<CadUndoStep> steps, bool undo)
        {
            static bool IsElevation(CadEditRecord r) => r.Property?.TrimStart('$') == "ELEVATION";
            // A step of a tile is of model space; a layout's elevation is not the header's here.
            CadUndoStep last = steps.FindLast(s => s.Tile > 0 && s.Records.Any(IsElevation));

            if (last == null || !WorkingSpace.IsModel)
            {
                return;
            }

            CadEditRecord record = undo ? last.Records.First(IsElevation) : last.Records.Last(IsElevation);

            if (Numbers.TryRead(undo ? record.OldValue : record.NewValue, out double elevation))
            {
                Database.Elevation = elevation;
            }
        }

        // Reads the drawing of the position for an undo or a redo, the tiles of model space keeping what each holds.
        private void ReadKeepingTiles(IReadOnlyList<CadEditRecord> records)
        {
            _tiles?.LeaveForRead();
            _keepTiles = true;

            try
            {
                Reload(_states[_position], records);
                ReplaySettings();
            }
            finally
            {
                _keepTiles = false;
            }
        }

        /// <summary>
        /// Where the steps taken back gave the first drawing what no replay takes out (<see cref="CadEditRecord.AddsToDrawing"/>)
        /// and the replays have put their settings back, reads the first drawing again, so that U to the start gives it to the
        /// byte.
        /// </summary>
        private void ReadFirstDrawingAgain(IReadOnlyList<CadEditRecord> records, bool undo)
        {
            if (undo && records.Any(record => record.AddsToDrawing) && SettingsRunStart() == 0)
            {
                ReadKeepingTiles(records);
            }
        }

        /// <summary>
        /// Replays <c>CTAB</c> space switches and <c>CVPORT</c> viewport-activation changes carried by a step that also
        /// edited the drawing in chronological order (forward on redo, reverse on undo) so viewport activation always runs
        /// against the layout that owned it.
        /// </summary>
        private void MoveSpaceAndViewport(IReadOnlyList<CadEditRecord> records, bool undo)
        {
            for (int k = 0; k < records.Count; k++)
            {
                CadEditRecord record = records[undo ? records.Count - 1 - k : k];

                if (record.Replay != null && (record.Property == "CTAB" || record.Property == "CVPORT"))
                {
                    _shownState = null;
                    record.Replay(this, !undo);
                }
            }
        }

        /// <summary>
        /// Gets the handles of the objects ISOLATEOBJECTS and HIDEOBJECTS hid, which UNISOLATEOBJECTS shows again: hidden for the
        /// session only, as AutoCAD's OBJECTISOLATIONMODE 0, so that a save writes them shown.
        /// </summary>
        internal SortedSet<string> IsolationHidden { get; } = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The objects isolation hid that are hidden still, shown for a save; the caller hides them again after it.</summary>
        private List<DxfEntity> ShowIsolated()
        {
            var hidden = new List<DxfEntity>();

            foreach (string handle in IsolationHidden)
            {
                DxfEntity entity = FindEntity(handle);

                if (entity != null && !entity.Visible)
                {
                    hidden.Add(entity);
                    entity.Visible = true;
                }
            }

            return hidden;
        }

        /// <summary>
        /// Sets when the drawing was last saved to now, as AutoCAD's save does: <c>$TDUPDATE</c> in the time of the computer and
        /// <c>$TDUUPDATE</c> in universal time, and who saved it (<c>$LASTSAVEDBY</c>, the login name), each where the header has it.
        /// These are what DWGPROPS' Statistics tab shows as Modified and Last saved by; a header that cannot take them is left as it is.
        /// </summary>
        private static void StampSaved(DxfDatabase database)
        {
            DateTime now = DateTime.Now;

            // Who saved it, as AutoCAD names the login in the header at each save, where the header has the variable.
            try
            {
                if (database.GetHeader("$LASTSAVEDBY") != null && !string.IsNullOrEmpty(Environment.UserName))
                {
                    database.SetHeader("$LASTSAVEDBY", new DxfTypedValue(1, Environment.UserName));
                }
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Debug("CadDocument: $LASTSAVEDBY was not set: " + exception.Message);
            }

            foreach (
                KeyValuePair<string, DateTime> stamp in new[]
                {
                    new KeyValuePair<string, DateTime>("$TDUPDATE", now),
                    new KeyValuePair<string, DateTime>("$TDUUPDATE", now.ToUniversalTime()),
                }
            )
            {
                try
                {
                    if (database.GetHeader(stamp.Key) != null)
                    {
                        database.SetHeader(
                            stamp.Key,
                            new DxfTypedValue(
                                40,
                                CadDocumentTimes.JulianDay(stamp.Value).ToString("R", CultureInfo.InvariantCulture)
                            )
                        );
                    }
                }
                catch (InvalidOperationException exception)
                {
                    GeometryHelperLog.Debug("CadDocument: " + stamp.Key + " was not set: " + exception.Message);
                }
            }
        }

        private static readonly string[] SaveHeaderVariables =
        {
            "$LASTSAVEDBY",
            "$TDUPDATE",
            "$TDUUPDATE",
            "$TDINDWG",
            "$TDUSRTIMER",
            "$USRTIMER",
        };

        private static List<(string Name, DxfTypedValue[] Values)> CaptureSaveHeaders(DxfDatabase database)
        {
            var captured = new List<(string Name, DxfTypedValue[] Values)>(SaveHeaderVariables.Length);

            foreach (string name in SaveHeaderVariables)
            {
                IReadOnlyList<DxfTypedValue> existing = database.GetHeader(name);

                if (existing != null && existing.Count > 0)
                {
                    captured.Add((name, existing.ToArray()));
                }
            }

            return captured;
        }

        private static void RestoreSaveHeaders(
            DxfDatabase database,
            List<(string Name, DxfTypedValue[] Values)> captured
        )
        {
            foreach ((string name, DxfTypedValue[] values) in captured)
            {
                try
                {
                    database.SetHeader(name, values);
                }
                catch (InvalidOperationException) { }
            }
        }

        /// <summary>Saves the drawing to the file it was opened from or last saved as.</summary>
        /// <exception cref="InvalidOperationException">Thrown when the drawing has no file yet (it was opened from a stream or
        /// given in memory), was opened from a DXF of R12 and not saved since, or a group of edits is open; use
        /// <see cref="SaveAs(string)"/>.</exception>
        public void Save() => Save(false);

        /// <summary>
        /// Saves the drawing to its file as <see cref="Save()"/> does, the file it replaces kept as the .bak beside it where
        /// <paramref name="keepBackup"/> is set: QSAVE with ISAVEBAK 1. <paramref name="fieldVariable"/> is what a system variable
        /// holds for the session that saves (see <see cref="FieldVariable"/>); null uses <see cref="FieldVariable"/>, or a fresh
        /// default-registry lookup when the document has no session.
        /// </summary>
        internal void Save(bool keepBackup, Func<string, string> fieldVariable = null)
        {
            ThrowIfDryRun();

            if (!_hasPath)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.the-drawing-has-no-file-yet"));
            }

            if (_fromR12)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.the-drawing-was-opened-from-a"));
            }

            SaveAs(
                FileName,
                SaveVersionFor(FileName, out bool fromOptions),
                null,
                keepBackup,
                fieldVariable,
                keepSaveVersion: fromOptions
            );
        }

        /// <summary>
        /// Runs a save from inside a group of edits, which <see cref="Save()"/> and <see cref="SaveAs(string)"/> refuse: the group
        /// is closed for the save, so that what it has made so far is a step the drawing is saved with, and opened again after
        /// it, under the same name and as deep. Its edits after the save are a step that joins the first, so that one undo takes
        /// back both, as it takes back a group nothing was saved in. A group left open with no edit made yet makes no step, and
        /// the edits after the save are the group's step alone. A group cancelled after the save takes back only what followed
        /// it: the file cannot be taken back, and the step it was saved with stays. With no group open the save is simply run.
        /// </summary>
        /// <param name="save">The save, a call of <see cref="Save()"/> or <see cref="SaveAs(string)"/> on this drawing; whatever
        /// it throws is thrown after the group is opened again.</param>
        /// <exception cref="ArgumentNullException">Thrown when the save is null.</exception>
        public void SavingInGroup(Action save)
        {
            ThrowIfInObjectHandler(nameof(SavingInGroup));

            if (save == null)
            {
                throw new ArgumentNullException(nameof(save));
            }

            ThrowIfDryRun();

            // What a transaction left open has written is saved with the rest, and its own group does not stay to be closed.
            OpenEdit?.Flush(quietly: true);

            if (_groupDepth == 0)
            {
                save();
                return;
            }

            int depth = _groupDepth;
            string name = _groupName;
            bool joins = _groupJoins;

            while (_groupDepth > 0)
            {
                joins |= EndGroup(false);
            }

            try
            {
                save();
            }
            finally
            {
                for (int i = 0; i < depth; i++)
                {
                    BeginGroup(name);
                }

                _groupJoins = joins;
            }
        }

        /// <summary>
        /// Saves the drawing to a file, which it is then known by: a DWG where its name ends in .dwg, of the version the drawing
        /// was last saved as (<see cref="SaveVersion"/>) where the DWG writer writes it, else of the DWG type of the window's Options, File Save "Save as" (AutoCAD 2018 with none), what the DWG writer
        /// does not write yet left out and said in <see cref="LeftOutOfDwg"/>; else a DXF, in the version the drawing was last
        /// saved as, its own where it was not.
        /// The file is written to a temporary file beside it and put in the place of the one there only when whole, so that a save
        /// that fails part way leaves the old file as it was. The old file is not kept as a .bak by this method; QSAVE, SAVEAS and SAVE
        /// keep it as <c>plan.bak</c> where ISAVEBAK is 1.
        /// The editing time and the user's timer are written into the file (<c>$TDINDWG</c>, <c>$TDUSRTIMER</c>, <c>$USRTIMER</c>).
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a group of edits is open, or a handler of a save event of this drawing is running.</exception>
        public void SaveAs(string path) => SaveAs(path, null);

        /// <summary>
        /// Saves the drawing to a file as <see cref="SaveAs(string)"/> does, telling how far the writing has got as a share
        /// from 0 to 1: in thousandths, never going back, 0 first and 1 at the end. A DWG tells it some 1 000 times; a DXF,
        /// written at once from its bytes, 0 and 1. A <see cref="CadProgressMeter"/> is such a progress.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="progress">What is told how far it has got, on this thread; null for nothing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a group of edits is open, or a handler of a save event of this drawing is running.</exception>
        public void SaveAs(string path, IProgress<double> progress) => SaveAs(path, progress, false);

        /// <summary>Saves the drawing as <see cref="SaveAs(string, IProgress{double})"/> does, the file it replaces kept as the .bak beside it where <paramref name="keepBackup"/> is set.</summary>
        internal void SaveAs(string path, IProgress<double> progress, bool keepBackup)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            SaveAs(
                path,
                SaveVersionFor(path, out bool fromOptions),
                progress,
                keepBackup,
                keepSaveVersion: fromOptions
            );
        }

        /// <summary>
        /// The version a save to a name is written as: the one the drawing was last saved as, where the name is no DWG's or the DWG
        /// writer writes it; else that of Options' "Save as" (<see cref="DwgVersionToSave"/>), null for AutoCAD 2018.
        /// <paramref name="fromOptions"/> tells that it came from Options, which a save does not keep in <see cref="SaveVersion"/>:
        /// only a version chosen for a save is kept, so that a later change of Options is followed.
        /// </summary>
        private string SaveVersionFor(string path, out bool fromOptions)
        {
            fromOptions = false;

            if (CadDrawingFile.IsDwgName(path) && !CadDrawingFile.IsDwgVersion(SaveVersion))
            {
                string version = DwgVersionToSave();
                fromOptions = version != null;
                return version;
            }

            return SaveVersion;
        }

        /// <summary>
        /// Saves the drawing to a file in a version of AutoCAD, as AutoCAD 2021's Save Drawing As does with the type chosen: a DWG
        /// of R2000 (AC1015), R2004 (AC1018), R2007 (AC1021), R2010 (AC1024), R2013 (AC1027) or R2018 (AC1032) where the name ends in .dwg, as
        /// <see cref="GeometryHelper.Dwg.DwgWriter"/> writes it; else a DXF of R12 (AC1009), R2000 (AC1015), R2004 (AC1018), R2007
        /// (AC1021), R2010 (AC1024), R2013 (AC1027) or R2018 (AC1032), as <see cref="DxfDatabase.Save(string, string)"/> writes it;
        /// the version is kept in <see cref="SaveVersion"/>, so that <see cref="Save()"/> writes it again, as AutoCAD's QSAVE keeps the
        /// format of the last Save As. What a DXF of the version could not hold is said in <see cref="LeftOutOfDxf"/>, and what a
        /// DWG of it does not write yet in <see cref="LeftOutOfDwg"/>.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="version">The version, as AC1024; null for the drawing's own, and for a DWG, which is then written as AutoCAD 2018.</param>
        /// <param name="progress">What is told how far it has got, on this thread; null for nothing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the version is none of those of a DXF.</exception>
        /// <exception cref="NotSupportedException">Thrown when the drawing is of R12 to R14 and the version is not its own, or a version
        /// is given for a DWG that the DWG writer does not write.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a group of edits is open, or a handler of a save event of this drawing is running.</exception>
        public void SaveAs(string path, string version, IProgress<double> progress) =>
            SaveAs(path, version, progress, false);

        /// <summary>Saves the drawing as <see cref="SaveAs(string, string, IProgress{double})"/> does, the file it replaces kept as the .bak beside it where <paramref name="keepBackup"/> is set, its fields worked out with <paramref name="fieldVariable"/> (null: <see cref="FieldVariable"/>, or a fresh default-registry lookup when the document has no session).</summary>
        internal void SaveAs(
            string path,
            string version,
            IProgress<double> progress,
            bool keepBackup,
            Func<string, string> fieldVariable = null,
            CadDxfSaveOptions dxfOptions = null,
            Action<string, IReadOnlyList<string>> copyResult = null,
            bool keepSaveVersion = false
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            ThrowIfInSaveHandler(nameof(SaveAs));
            ThrowIfInObjectHandler(nameof(SaveAs));
            ThrowIfDryRun();

            if (_groupDepth > 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.a-command-is-running-end-it"));
            }

            string full = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path));
            ThrowIfWriteProtected(full);
            RunSaveHandlers(BeginSave, nameof(BeginSave), handler =>
                ((EventHandler<CadSaveEventArgs>)handler)(this, new CadSaveEventArgs(full))
            );
            Saving?.Invoke(this, full);

            // Whatever goes wrong from here to the file written, the handlers of AbortSave are told, and the exception goes on.
            try
            {
                _shownState = null;
                PassGivenHandles();
                _ucs?.WriteTo(Database);
                _tiles?.WriteTo(Database);
                CadConstraints.RepairArms(this);
                CadDocumentTimes.SaveSnapshot timeSnapshot = Times.CaptureSnapshot();
                var headerSnapshot = CaptureSaveHeaders(Database);
                var fieldUndo = new List<Action>();
                (string Name, DateTime? Time) fieldsOfCopy = FieldsOfCopy;
                FieldsOfCopy = default;
                StampSaved(Database);
                Times.StampSaved();
                var said = new List<string>();
                string leftOut = null;
                List<DxfEntity> hidden = ShowIsolated();
                UpdateFieldsFor(full, fieldVariable ?? FieldVariable ?? CadCommands.VariableLookup(this), fieldUndo);

                try
                {
                    // A viewport VPMAX has maximized is written as it was before: the maximizing is a view and not saved.
                    using (MinimizedForOutput())
                    using (ReleasedToWrite(full))
                    {
                        leftOut = CadDrawingFile.Save(
                            Database,
                            full,
                            version,
                            said,
                            progress,
                            CadDrawingFile.IsTemplateName(full) ? TemplateDescription : null,
                            keepBackup,
                            dxfOptions
                        );
                    }
                }
                catch
                {
                    RestoreSaveHeaders(Database, headerSnapshot);
                    Times.RestoreSnapshot(timeSnapshot);
                    FieldsOfCopy = fieldsOfCopy;

                    for (int i = fieldUndo.Count - 1; i >= 0; i--)
                    {
                        fieldUndo[i]();
                    }

                    throw;
                }
                finally
                {
                    foreach (DxfEntity entity in hidden)
                    {
                        entity.Visible = false;
                    }
                }

                if (copyResult != null)
                {
                    // A copy is a save of the file and no more: the drawing goes on with its file, its version, its changes not
                    // saved and its save times. The fields worked out for the copy stay in the drawing too, as AutoCAD 2021's do.
                    FieldsOfCopy = (full, Database.Tdupdate);
                    RestoreSaveHeaders(Database, headerSnapshot);
                    Times.RestoreSnapshot(timeSnapshot);
                    copyResult(leftOut, said.AsReadOnly());
                    GeometryHelperLog.Info("CadDocument: saved a copy " + full + ".");
                }
                else
                {
                    LeftOutOfDwg = leftOut;
                    LeftOutOfDxf = said.AsReadOnly();

                    if (!keepSaveVersion)
                    {
                        SaveVersion = version;
                    }

                    _ucs?.Saved();
                    FileName = full;

                    // The drawing is written through a stream (to a temporary file swapped in when whole), which leaves the Filename
                    // of the database as it was: set it to the file saved, as a save to the path does, since it is where a relative
                    // path of an external reference is looked for from.
                    Database.Filename = full;
                    _hasPath = true;
                    SavedName = full;
                    _fromR12 = false;
                    _savedPosition = _position;
                    _modifiedSinceSave = false;
                    SavedTo();
                    GeometryHelperLog.Info("CadDocument: saved " + full + ".");
                }
            }
            catch
            {
                RunSaveHandlers(AbortSave, nameof(AbortSave), handler =>
                    ((EventHandler)handler)(this, EventArgs.Empty)
                );
                throw;
            }

            RunSaveHandlers(SaveComplete, nameof(SaveComplete), handler =>
                ((EventHandler<CadSaveEventArgs>)handler)(this, new CadSaveEventArgs(full))
            );

            // A copy leaves the drawing as it was: nothing was saved of it, so no Saved change is told (which the window takes for
            // the drawing's own file written, and clears its autosave copies).
            if (copyResult != null)
            {
                return;
            }

            RaiseChanged(
                new CadDocumentChangedEventArgs(
                    CadChangeKind.Saved,
                    null,
                    Array.Empty<string>(),
                    Array.Empty<CadSpace>(),
                    false
                )
            );
        }

        /// <summary>
        /// Writes a copy of the drawing as a save writes it, as AutoCAD 2021's SAVE does to another name: the handlers of
        /// <see cref="BeginSave"/> and <see cref="SaveComplete"/> (<see cref="AbortSave"/> where it fails) and the reactors of
        /// vlr-beginSave and vlr-saveComplete are told, the fields that update on a save are worked out in the copy, the copy is stamped with the save
        /// time and the file it replaces is kept as the .bak where <paramref name="keepBackup"/> is set. The drawing goes on as it
        /// was: its file, <see cref="SaveVersion"/>, changes not saved, save times and fields are not touched, and no change of kind
        /// <see cref="CadChangeKind.Saved"/> is told.
        /// </summary>
        /// <param name="path">The path of the copy: a DWG where the name ends in .dwg, else a DXF.</param>
        /// <param name="version">The version, as AC1024; null for the DWG writer's default (AutoCAD 2018), and for a DXF the drawing's own.</param>
        /// <param name="keepBackup">Whether the file replaced is kept as the .bak beside it.</param>
        /// <param name="fieldVariable">What a system variable holds for the session that saves; null as <see cref="SaveAs(string, string, IProgress{double})"/>.</param>
        /// <param name="dxfOptions">The settings of a DXF written; null for the drawing's own, precision 16, ASCII.</param>
        /// <returns>What the DWG left out, as <see cref="LeftOutOfDwg"/> says it, and what the DXF could not hold, a sentence each.</returns>
        internal (string LeftOutOfDwg, IReadOnlyList<string> LeftOutOfDxf) SaveCopyAsSave(
            string path,
            string version,
            bool keepBackup,
            Func<string, string> fieldVariable = null,
            CadDxfSaveOptions dxfOptions = null
        )
        {
            (string, IReadOnlyList<string>) result = (string.Empty, Array.Empty<string>());
            SaveAs(path, version, null, keepBackup, fieldVariable, dxfOptions, (leftOutOfDwg, leftOutOfDxf) =>
                result = (leftOutOfDwg, leftOutOfDxf)
            );
            return result;
        }

        /// <summary>
        /// Writes a copy that <see cref="SaveCopyAsSave"/> does not write (the one of MCP's save_as and of Remote, made from the
        /// drawing without stamping it) and tells of it as a save is told: the handlers of <see cref="BeginSave"/> and
        /// <see cref="SaveComplete"/> (<see cref="AbortSave"/> where it fails) and the reactors of vlr-beginSave and
        /// vlr-saveComplete, with the path of the copy.
        /// </summary>
        /// <param name="path">The full path of the copy.</param>
        /// <param name="write">Writes the copy and gives what it has to say.</param>
        internal T ToldAsCopy<T>(string path, Func<T> write)
        {
            ThrowIfInSaveHandler(nameof(SaveAs));
            RunSaveHandlers(BeginSave, nameof(BeginSave), handler =>
                ((EventHandler<CadSaveEventArgs>)handler)(this, new CadSaveEventArgs(path))
            );
            Saving?.Invoke(this, path);
            T result;

            try
            {
                result = write();
            }
            catch
            {
                RunSaveHandlers(AbortSave, nameof(AbortSave), handler =>
                    ((EventHandler)handler)(this, EventArgs.Empty)
                );
                throw;
            }

            RunSaveHandlers(SaveComplete, nameof(SaveComplete), handler =>
                ((EventHandler<CadSaveEventArgs>)handler)(this, new CadSaveEventArgs(path))
            );
            return result;
        }

        /// <summary>Calls the handlers of a save event in the order they were added, over a copy of the list; one that throws is written to the log and the next is called, and the save goes on.</summary>
        private void RunSaveHandlers(Delegate handlers, string name, Action<Delegate> call)
        {
            if (handlers == null)
            {
                return;
            }

            _saveHandlerDepth++;

            try
            {
                foreach (Delegate handler in handlers.GetInvocationList())
                {
                    try
                    {
                        call(handler);
                    }
                    catch (Exception exception)
                    {
                        GeometryHelperLog.Warn("CadDocument: a handler of " + name + " threw.", exception);
                    }
                }
            }
            finally
            {
                _saveHandlerDepth--;
            }
        }

        // How many handlers of the save events are running, 0 where none is.
        private int _saveHandlerDepth;

        /// <summary>Gets whether a handler of <see cref="BeginSave"/>, <see cref="SaveComplete"/> or <see cref="AbortSave"/> is running.</summary>
        internal bool IsInSaveHandler => _saveHandlerDepth > 0;

        /// <summary>Throws where a handler of a save event calls a member that saves the drawing again, which would write the file under the save that is raising the event.</summary>
        /// <param name="member">The member called.</param>
        /// <exception cref="InvalidOperationException">Thrown when a handler of a save event of this drawing is running.</exception>
        private void ThrowIfInSaveHandler(string member)
        {
            if (_saveHandlerDepth > 0)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.document.cannot-be-called-from-a-save", member)
                );
            }
        }

        /// <summary>
        /// Saves the drawing as a drawing template, as AutoCAD 2021's Save Drawing As does with the type AutoCAD Drawing Template
        /// (*.dwt) and its Template Options: a DWG of AutoCAD 2018 with the extension .dwt (given where the name ends otherwise),
        /// the description kept in the file's template section and MEASUREMENT set as chosen. The drawing is then known by the
        /// template's file, as AutoCAD's is, and <see cref="Save()"/> writes it again with the same description.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="description">The description of the template; null or empty for none.</param>
        /// <param name="metric">Whether the template is metric (MEASUREMENT 1) or English (MEASUREMENT 0).</param>
        /// <param name="progress">What is told how far it has got, on this thread; null for nothing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a group of edits is open, or a handler of a save event of this drawing is running.</exception>
        public void SaveAsTemplate(string path, string description, bool metric, IProgress<double> progress) =>
            SaveAsTemplate(path, description, metric, progress, false);

        /// <summary>Saves the drawing as a template as <see cref="SaveAsTemplate(string, string, bool, IProgress{double})"/> does, the file it replaces kept as the .bak beside it where <paramref name="keepBackup"/> is set.</summary>
        internal void SaveAsTemplate(
            string path,
            string description,
            bool metric,
            IProgress<double> progress,
            bool keepBackup
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            ThrowIfInSaveHandler(nameof(SaveAsTemplate));
            ThrowIfInObjectHandler(nameof(SaveAsTemplate));
            ThrowIfDryRun();

            if (_groupDepth > 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.a-command-is-running-end-it"));
            }

            string file = CadDrawingFile.IsTemplateName(path) ? path : Path.ChangeExtension(path, ".dwt");
            string was = TemplateDescription;
            DxfMeasurementValue measurement = Database.Measurement;
            TemplateDescription = (description ?? string.Empty).Trim();
            Database.Measurement = metric ? DxfMeasurementValue.Metric : DxfMeasurementValue.English;

            try
            {
                SaveAs(file, null, progress, keepBackup);
            }
            catch
            {
                TemplateDescription = was;
                Database.Measurement = measurement;
                throw;
            }
        }

        /// <summary>
        /// Gets the description of the template the drawing was last saved as by <see cref="SaveAsTemplate(string, string, bool, IProgress{double})"/>, written again when
        /// it is saved to a file ending in .dwt; empty where it was not.
        /// </summary>
        public string TemplateDescription { get; private set; } = string.Empty;

        /// <summary>
        /// Writes a copy of the drawing as a DXF of a version, as AutoCAD's <c>DXFOUT</c> does: the drawing keeps its file, its
        /// <see cref="SaveVersion"/> and whether it has changes not saved, and the copy is not the file it is known by.
        /// The objects ISOLATEOBJECTS and HIDEOBJECTS hid for the session are written shown, as a save writes them, and the file is
        /// written to a temporary file first and put in place when whole, with no .bak of the file it replaces.
        /// </summary>
        /// <param name="path">The path of the copy.</param>
        /// <param name="version">The version, as AC1024; null for the drawing's own.</param>
        /// <returns>What the version could not hold, a sentence each, as <see cref="DxfDatabase.Save(string, string)"/> says it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the version is none of those of a DXF.</exception>
        /// <exception cref="NotSupportedException">Thrown when the drawing is of R14 and the version is not its own.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a group of edits is open.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the drawing is read-only and the path is its own file.</exception>
        public IReadOnlyList<string> SaveCopy(string path, string version) => SaveCopy(path, version, null);

        // What OpenCAD2D.Mgd raises Database.BeginDxfOut and its sisters from: told the file and null as a DXF copy of the
        // drawing begins to be written, then whether it was.
        internal event Action<string, bool?> CopyingOut;

        /// <summary>Writes a DXF copy as <see cref="SaveCopy(string, string)"/> does, applying command-line DXF options.</summary>
        internal IReadOnlyList<string> SaveCopy(string path, string version, CadDxfSaveOptions dxfOptions)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            ThrowIfDryRun();

            if (_groupDepth > 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.a-command-is-running-end-it"));
            }

            // A copy over the drawing's own file is refused as a save of it is.
            ThrowIfWriteProtected(CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path)));
            PassGivenHandles();
            _ucs?.WriteTo(Database);
            _tiles?.WriteTo(Database);
            CadConstraints.RepairArms(this);

            // The objects ISOLATEOBJECTS hid are hidden for the session only: the copy has them shown, as a save has.
            List<DxfEntity> hidden = ShowIsolated();

            CopyingOut?.Invoke(path, null);
            bool written = false;

            try
            {
                using (MinimizedForOutput())
                using (ReleasedToWrite(path))
                {
                    IReadOnlyList<string> said = CadDrawingFile.WriteDxf(Database, path, version, false, dxfOptions);
                    written = true;
                    GeometryHelperLog.Info("CadDocument: wrote a DXF copy " + path + ".");
                    return said;
                }
            }
            finally
            {
                CopyingOut?.Invoke(path, written);

                foreach (DxfEntity entity in hidden)
                {
                    entity.Visible = false;
                }
            }
        }

        /// <summary>The drawing as a copy of it is written, to be saved without changing this one: see <see cref="CadCopyWriter"/>.</summary>
        internal DxfDatabase StateForCopy()
        {
            ThrowIfDryRun();

            if (_groupDepth > 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.a-command-is-running-end-it"));
            }

            _ucs?.WriteTo(Database);
            _tiles?.WriteTo(Database);
            List<DxfEntity> hidden = ShowIsolated();

            try
            {
                using (MinimizedForOutput())
                {
                    return CadDrawingFile.StateOf(Database);
                }
            }
            finally
            {
                foreach (DxfEntity entity in hidden)
                {
                    entity.Visible = false;
                }
            }
        }

        /// <summary>
        /// Gets the version the drawing was last saved as by <see cref="SaveAs(string, string, IProgress{double})"/> and is saved
        /// as again: AC1032 for AutoCAD 2018, and so on; null where it was not saved so, its own version then, which a DWG is
        /// written as AutoCAD 2018 whatever it holds. For a DWG it is the version the DWG writer wrote: AC1027 for AutoCAD 2013.
        /// Only a version chosen for a save sets it (a SAVEAS of a type, <see cref="SaveAs(string, string, IProgress{double})"/>);
        /// the version Options' "Save as" gave a QSAVE is not kept, so a later change of Options is followed, and a copy (SAVE to
        /// another name) leaves it as it was.
        /// </summary>
        public string SaveVersion { get; private set; }

        /// <summary>
        /// Gets or sets what the window's Options, File Save "Save as" holds for this drawing, one of the types of
        /// <see cref="CadExportJob.DwgSaveTypes"/> or <see cref="CadExportJob.DxfSaveTypes"/>; null for no window, which leaves a DWG
        /// that was not saved as another version to AutoCAD 2018.
        /// </summary>
        internal Func<string> DefaultSaveType { get; set; }

        /// <summary>
        /// The version of the type Options' "Save as" holds, a DWG's or a DXF's, which DXFOUT writes and WBLOCK writes a DWG in, as
        /// AutoCAD 2021 does (with "Save as" at AutoCAD 2004 DXF both write AC1018, WBLOCK as a DWG); null for no window.
        /// </summary>
        internal string OptionsSaveVersion()
        {
            string type = DefaultSaveType?.Invoke();
            return CadExportJob.DwgVersionOfType(type) ?? CadExportJob.DxfVersionOfType(type);
        }

        /// <summary>
        /// The version WBLOCK writes a file of a DXF name in, as AutoCAD 2021 does: that of a DXF type of Options' "Save as",
        /// and 2018 (AC1032) under a DWG type, whichever it is; null for no window.
        /// </summary>
        internal string OptionsDxfBlockVersion()
        {
            string type = DefaultSaveType?.Invoke();
            return type == null ? null : CadExportJob.DxfVersionOfType(type) ?? "AC1032";
        }

        // Set by the window where a type was chosen for a save of this run: AutoCAD 2018 DWG leaves SaveVersion null.
        internal bool FormatChosen { get; set; }

        /// <summary>
        /// The type of Options' "Save as" where a save by name is to offer it for a drawing of this name: a DXF not saved as a
        /// version in this run, as AutoCAD 2021 offers a DXF drawing "AutoCAD 2010" DWG with "Save as" at that, and a DWG not so
        /// saved where "Save as" holds a DXF type, which AutoCAD offers as src.dxf; null for any other. A drawing of R13 or R14,
        /// which is written as its own version only, is left with that.
        /// </summary>
        internal string SaveTypeOffered(string name)
        {
            if (
                SaveVersion != null
                || FormatChosen
                || name == null
                || string.CompareOrdinal(Database.Version, "AC1015") < 0
            )
            {
                return null;
            }

            string type = DefaultSaveType?.Invoke();
            bool dxfName = name.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase);
            bool dwgName = name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase);
            return dxfName || (dwgName && CadExportJob.DxfVersionOfType(type) != null) ? type : null;
        }

        /// <summary>
        /// Whether QSAVE asks the format rather than write the drawing's file, as AutoCAD 2021 does where the file is a DXF and
        /// "Save as" holds a DWG type, or a DWG and it holds a DXF type, and no version was chosen for a save in this run.
        /// </summary>
        internal bool AsksSaveFormat
        {
            get
            {
                string type = HasFile && !NeedsSaveAs ? SaveTypeOffered(FileName) : null;
                return type != null
                    && (CadExportJob.DwgVersionOfType(type) != null) != CadDrawingFile.IsDwgName(FileName);
            }
        }

        /// <summary>
        /// The version a save of the drawing as a DWG is written as where the name says none, as QSAVE and the version SAVEAS offers:
        /// the one it was last saved as (<see cref="SaveVersion"/>) where that is a DWG's, else the DWG type of Options' "Save as",
        /// as AutoCAD 2021 does (QSAVE of a 2018 drawing writes a 2010 file with "Save as" at AutoCAD
        /// 2010). Null for AutoCAD 2018, which is what the DWG writer writes where none is given, and what a DXF type of "Save as" leaves.
        /// </summary>
        internal string DwgVersionToSave()
        {
            if (CadDrawingFile.IsDwgVersion(SaveVersion))
            {
                return SaveVersion;
            }

            string version = CadExportJob.DwgVersionOfType(DefaultSaveType?.Invoke());
            return version == "AC1032" ? null : version;
        }

        /// <summary>
        /// Gets what the last save as a DXF of another version could not write, a sentence each: the kinds of record left out and
        /// those written another way, as <see cref="DxfDatabase.Save(string, string)"/> says them. A DXF saved in its own version says too which entities of a DWG the
        /// library does not read it does not hold. Empty where nothing was, or the drawing was last saved as a DWG.
        /// </summary>
        public IReadOnlyList<string> LeftOutOfDxf { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// Gets what the last save as a DWG left out of the file, the types of record its version cannot hold and those
        /// the DWG writer does not write yet, each with how many, in ordinal order: "RASTERVARIABLES 1". Empty where nothing was, or the
        /// drawing was last saved as a DXF or not at all.
        /// </summary>
        public string LeftOutOfDwg { get; private set; } = string.Empty;

        private bool _transparencyDisplay;

        /// <summary>
        /// Gets or sets whether the display lists of the screen carry the transparency of entities, layers, block references and
        /// viewports, as AutoCAD's TRANSPARENCYDISPLAY 1: a circle of transparency 50 is then drawn with an alpha of 127 of 255.
        /// False draws everything opaque. Changing it regenerates the drawing; plots are not touched. The app sets it from its
        /// settings, where it is 1 by default; a document on its own starts at false.
        /// </summary>
        public bool TransparencyDisplay
        {
            get => _transparencyDisplay;
            set
            {
                if (_transparencyDisplay != value)
                {
                    _transparencyDisplay = value;
                    Regen();
                }
            }
        }

        private DisplayBuilder NewScreenBuilder(DxfDatabase database) =>
            new DisplayBuilder(database, this, resolveAlpha: _transparencyDisplay) { Splices = true };

        /// <summary>Drops every display list and pick index, so that each space is drawn again from the drawing, as REGEN does.</summary>
        public void Regen()
        {
            _builder = NewScreenBuilder(Database);
            AgeKeptLayouts();
            Regenerated(null, null);
        }

        /// <summary>
        /// As <see cref="Regen()"/>, the list of the space shown made here and now, its share told to the meter, so that Esc
        /// stops it: a REGEN stopped leaves every list as it was.
        /// </summary>
        internal void RegenHeard(CadProgressMeter meter, CadSpace shown)
        {
            DisplayBuilder builder = NewScreenBuilder(Database);
            int total = 0;

            foreach (DxfEntity _ in shown.Block)
            {
                total++;
            }

            meter.SetLimit(total);
            builder.Cancellation = meter.Token;
            builder.Progress = new ScaledProgress(share =>
            {
                meter.Advance((int)(share * total) - meter.Position);
                meter.ThrowIfCancelled();
            });
            DisplayList2 model = null;

            if (!shown.IsModel)
            {
                model = builder.Build(ModelSpace.Block, true);
                builder.UseModel(model);
            }

            DisplayList2 list = builder.Build(shown.Block, shown.IsModel);
            builder.Progress = null;
            builder.Cancellation = System.Threading.CancellationToken.None;
            _builder = builder;
            AgeKeptLayouts();
            Regenerated(shown, list);

            if (model != null)
            {
                _displays[ModelSpace] = model;
            }
        }

        private void Regenerated(CadSpace shown, DisplayList2 list)
        {
            _displays.Clear();
            _indexes.Clear();
            _stale.Clear();
            ForgetEarlierDisplays();
            _shown = null;
            _textStylesRead.Clear();
            _linetypesRead.Clear();
            InvalidateHandles();
            ForgetBlockUsers();
            TableNamesVersion++;
            _entityCount = null;

            if (shown != null)
            {
                _displays[shown] = list;
            }

            RaiseChanged(
                new CadDocumentChangedEventArgs(
                    CadChangeKind.Regen,
                    null,
                    Array.Empty<string>(),
                    AllSpaces.ToArray(),
                    true
                )
            );
        }

        /// <summary>
        /// Marks a single entity stale in the display of its space, as <c>(entupd)</c> does, keeping the document's handle
        /// index and the rest of its display lists intact. Falls back to <see cref="Regen"/> when the entity lives in a
        /// block definition rather than a space, so references to that block redraw.
        /// </summary>
        /// <param name="handle">The handle of the top-level entity to refresh.</param>
        internal void RefreshEntity(string handle)
        {
            CadSpace space = FindSpace(handle);

            if (space == null)
            {
                Regen();
                return;
            }

            _indexes.Remove(space);
            ForgetOffTextExtents(new[] { handle });
            ForgetEarlierDisplays();

            if (_displays.TryGetValue(space, out DisplayList2 list))
            {
                _displays.Remove(space);
                _stale[space] = new StaleDisplay(list, _builder.Looks);
            }

            if (_stale.TryGetValue(space, out StaleDisplay stale))
            {
                stale.Handles.Add(handle);
            }

            StaleShown(space, new[] { handle }, Array.Empty<string>(), Array.Empty<string>());
            CadSpace[] touched;

            if (space.IsModel && _spaces.Count > 1)
            {
                var spaces = new List<CadSpace>(_spaces.Count) { space };

                for (int i = 0; i < _spaces.Count; i++)
                {
                    CadSpace other = _spaces[i];

                    if (!other.IsModel)
                    {
                        _indexes.Remove(other);
                        _displays.Remove(other);
                        _stale.Remove(other);
                        DropShown(other);
                        spaces.Add(other);
                    }
                }

                touched = spaces.ToArray();
            }
            else
            {
                touched = new[] { space };
            }

            RaiseChanged(new CadDocumentChangedEventArgs(CadChangeKind.Regen, null, new[] { handle }, touched, false));
        }

        /// <summary>The name of an entity's kind for a message: LINE, CIRCLE.</summary>
        internal static string KindName(DxfEntity entity)
        {
            // A multiline is kept as a record the library reads through a builder, not as a class of its own.
            if (entity is DxfUnknownEntity mline && mline.DxfName == "MLINE")
            {
                return CadOwnerEditGate.KindWord("multiline");
            }

            if (CadSolids.Is(entity))
            {
                return CadOwnerEditGate.KindWord(entity.Item.Type.ToLowerInvariant());
            }

            string name = entity.GetType().Name;
            return name.StartsWith("Dxf", StringComparison.Ordinal)
                ? CadOwnerEditGate.KindWord(name.Substring(3).ToLowerInvariant())
                : name;
        }

        /// <summary>Keeps the drawing as it stands before the first edit, once.</summary>
        internal void EnsureStart()
        {
            if (_states.Count == 0)
            {
                // The tiles of model space are read before the first step, which notes what it changes of a tile's settings.
                _ = TiledViewports;
                _states.Add(Keep());
                _savedPosition = 0;

                foreach (CadSpace space in _spaces)
                {
                    RememberSheetView(space);
                }
            }
        }

        // The variables and settings each viewport keeps its own of, as the records name them.
        private static readonly HashSet<string> TileSettings = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SNAPMODE",
            "GRIDMODE",
            "SNAPUNIT",
            "GRIDUNIT",
            "SNAPBASE",
            "SNAPANG",
            "SNAPSTYL",
            "SNAPISOPAIR",
            "GRIDMAJOR",
            "GRIDDISPLAY",
            "UCSICON",
            "UCS",
            "ELEVATION",
        };

        // Set while an undo or a redo reads the drawing again: the tiles keep what they hold.
        private bool _keepTiles;

        private static bool IsTileSetting(CadEditRecord record) =>
            record.Property != null && TileSettings.Contains(record.Property.TrimStart('$'));

        /// <summary>
        /// The tile of model space whose own settings the records changed; 0 for none. It is kept with one tile too: a split
        /// made later gives the new tiles numbers of their own, and a change made before it is not theirs to take again.
        /// </summary>
        private CadUndoStep NoteTile(CadUndoStep step)
        {
            if (WorkingSpace.IsModel)
            {
                step.TileChanges = _tiles?.Changes();

                if (step.Records.Any(IsTileSetting) || step.TileChanges?.Any(c => c.Tile == _tiles.Current.Id) == true)
                {
                    step.Tile = _tiles?.Current.Id ?? 2;
                }
            }

            return step;
        }

        /// <summary>Makes the edits one step: the drawing after them kept, the steps undone before forgotten.</summary>
        private void Commit(string name, List<CadEditRecord> records, bool joinsPrevious = false)
        {
            joinsPrevious |= _joinsHandler;
            _joinsHandler = false;

            // A zoom or a pan of a space's view changes nothing in the drawing, and a setting kept in the drawing, or the view
            // through a viewport, is put back by its own records: such a step shares the state before it, so that no drawing is
            // saved for it, and a real-time zoom or pan straight after another joins that step.
            // But one that joins a real-time step which kept the drawing (a dimension followed the viewport's view) keeps it
            // again, since an undo of that step reads the drawing kept.
            if (SharesState(records) && !(_realTime && _realTimeStep != null && !SharesState(_realTimeStep)))
            {
                CommitView(name, records, joinsPrevious);
                return;
            }

            // A real-time zoom or pan straight after another joins its step: the drawing after both kept in its place.
            if (
                _realTime
                && _position > UndoFloor
                && _position == _steps.Count
                && _savedPosition != _position
                && ReferenceEquals(_steps[_position - 1], _realTimeStep)
                && _realTimeStep.GroupId == _undoGroup
            )
            {
                CadUndoStep before = _steps[_position - 1];
                var joined = new List<CadEditRecord>(before.Records);
                joined.AddRange(records);
                _realTimeStep = _steps[_position - 1] = new CadUndoStep(before.Name, joined.ToArray())
                {
                    GroupId = before.GroupId,
                    Tile = before.Tile,
                    TileChanges = before.TileChanges,
                };

                if (!_realTimeStep.IsInMemoryOnly)
                {
                    _modifiedSinceSave = true;
                }

                _states[_position] = Keep();
                ReadAround();
                return;
            }

            ForgetRedo();

            // A step that joins the one before it (see EndGroup) carries its name, as CommitView's does.
            bool joins = (joinsPrevious || JoinsDialog()) && _position > UndoFloor;
            var step = new CadUndoStep(joins ? _steps[_position - 1].Name : name, records.ToArray(), joins)
            {
                GroupId = _undoGroup,
            };
            NoteTile(step);
            TieLayerSets(step);
            _steps.Add(step);
            _states.Add(Keep());
            _position++;

            if (!step.IsInMemoryOnly)
            {
                _modifiedSinceSave = true;
            }

            KeepDialogStep(step);
            LimitUndo();
            TrimUndoStates();
            _realTimeStep = _realTime ? step : null;
            _realTimeViewStep = null;
            ReadAround();
        }

        /// <summary>
        /// Runs a modal dialog whose changes are one undo step, as AutoCAD's dialog commands are: the first step the dialog
        /// makes stands, and each step it makes after joins it, so that one U takes back all of them, and Apply followed by
        /// Cancel leaves what was applied as one step still. It is not a group (<see cref="BeginGroup"/>): an edit that fails
        /// is taken back alone, not the dialog's earlier edits with it. A dialog shown inside a dialog shares its step.
        /// </summary>
        /// <param name="dialog">Shows the dialog and returns when it is closed.</param>
        internal void InDialog(Action dialog)
        {
            if (_dialogDepth++ == 0)
            {
                _dialogStep = null;
            }

            try
            {
                dialog();
            }
            finally
            {
                if (--_dialogDepth == 0)
                {
                    _dialogStep = null;
                }
            }
        }

        /// <summary>
        /// Runs edits as one undo step: a group that is taken back, with no step made and the drawing as it was, where the last
        /// result they give is not a success. Inside a group already open only the edits of this call are taken back.
        /// </summary>
        /// <param name="name">The name of the step.</param>
        /// <param name="edits">Makes the edits and gives what the last of them came to.</param>
        /// <returns>What <paramref name="edits"/> gave.</returns>
        internal CadEditResult InOneStep(string name, Func<CadEditResult> edits)
        {
            BeginGroup(name);

            try
            {
                CadGroupMark mark = MarkGroup();
                CadEditResult result = edits();

                if (!result.Succeeded && !_groupFailed)
                {
                    BackTo(mark);
                }

                return result;
            }
            finally
            {
                EndGroup();
            }
        }

        /// <summary>Gets whether a modal dialog of the drawing is open now (<see cref="InDialog"/>): work from outside the window must wait.</summary>
        internal bool IsInDialog => _dialogDepth > 0;

        /// <summary>Whether a step made now joins the dialog's step: one is open (<see cref="InDialog"/>) and is still the last of the list.</summary>
        private bool JoinsDialog() =>
            _dialogStep != null && _position > 0 && ReferenceEquals(_steps[_position - 1], _dialogStep);

        /// <summary>Remembers a step made while a dialog is open, which the next step of the dialog joins.</summary>
        private void KeepDialogStep(CadUndoStep step)
        {
            if (_dialogDepth > 0)
            {
                _dialogStep = step;
            }
        }

        /// <summary>Forgets the steps undone, which a new step or command cannot be redone after.</summary>
        internal void ForgetRedo()
        {
            _redoneMarks.Clear();
            _lastUndoBatch = 0;
            UndoTookNothingAt = -1;

            if (_steps.Count > _position)
            {
                if (_savedPosition > _position)
                {
                    _savedPosition = AllInMemoryBetween(_position, _savedPosition) ? _position : -1;
                }

                _steps.RemoveRange(_position, _steps.Count - _position);
                _states.RemoveRange(_position + 1, _states.Count - _position - 1);
            }
        }

        /// <summary>
        /// Makes the moves of the views of spaces and the settings changed one step, or joins the views to the step before where
        /// it is a real-time one; the drawing is as the state before kept it. A step that joins the one before it (see
        /// <see cref="ApplySetting"/>) carries its name, and is taken back and put again with it.
        /// </summary>
        private void CommitView(string name, List<CadEditRecord> records, bool joinsPrevious = false)
        {
            // A real-time zoom or pan through a viewport straight after another joins its step, its records after the others.
            if (
                _realTime
                && _position > UndoFloor
                && _position == _steps.Count
                && _savedPosition != _position
                && ReferenceEquals(_steps[_position - 1], _realTimeStep)
                && _realTimeStep.GroupId == _undoGroup
            )
            {
                CadUndoStep last = _steps[_position - 1];
                var both = new List<CadEditRecord>(last.Records);
                both.AddRange(records);
                _realTimeStep = _steps[_position - 1] = new CadUndoStep(last.Name, both.ToArray())
                {
                    GroupId = last.GroupId,
                    Tile = last.Tile,
                    TileChanges = last.TileChanges,
                };
                _modifiedSinceSave = true;
                return;
            }

            if (
                _realTimeView
                && _position > UndoFloor
                && _position == _steps.Count
                && _savedPosition != _position
                && ReferenceEquals(_steps[_position - 1], _realTimeViewStep)
                && _realTimeViewStep.GroupId == _undoGroup
            )
            {
                CadUndoStep before = _steps[_position - 1];
                _realTimeViewStep = _steps[_position - 1] = new CadUndoStep(
                    before.Name,
                    JoinViews(before.Records, records)
                )
                {
                    GroupId = before.GroupId,
                };

                if (!_realTimeViewStep.IsInMemoryOnly)
                {
                    _modifiedSinceSave = true;
                }

                return;
            }

            ForgetRedo();

            bool joins = (joinsPrevious || JoinsDialog()) && _position > UndoFloor;
            var step = new CadUndoStep(joins ? _steps[_position - 1].Name : name, records.ToArray(), joins)
            {
                GroupId = _undoGroup,
            };
            NoteTile(step);
            _steps.Add(step);
            _states.Add(_states[_position]);
            _position++;

            if (!step.IsInMemoryOnly)
            {
                _modifiedSinceSave = true;
            }

            KeepDialogStep(step);
            LimitUndo();
            _realTimeStep = _realTime ? step : null;
            _realTimeViewStep = _realTimeView ? step : null;
            ReadAround();
        }

        /// <summary>Reads the drawing back as it stood after the last step, an edit or a group that failed taken back.</summary>
        private void TakeBack()
        {
            Reload(_states[_position].Bytes, null);

            // The edits of an open group were announced as they were made; the edit that failed was not. The list is handed on as it
            // is (the group gets a new one), so that nothing is copied where no handler listens.
            List<CadEditRecord> dropped = _groupDepth > 0 ? _groupRecords : null;

            if (_groupDepth > 0)
            {
                MoveUcs(_groupRecords, true);
            }

            ReplaySettings();

            if (_groupDepth > 0)
            {
                MoveSpaceAndViewport(_groupRecords, true);
                MoveViews(_groupRecords, true);
                _groupFailed = true;
                _groupRecords = new List<CadEditRecord>();
            }
            else
            {
                ReadAround(afterEdit: false);
            }

            AnnounceRollback(_groupName, dropped);
        }

        private PackedDrawing Snapshot()
        {
            MemoryStream raw = SaveBuffer();
            Database.SaveState(raw);
            _savedLength = (int)raw.Length;
            PackedDrawing packed = PackedDrawing.Pack(raw.GetBuffer(), _savedLength);
            packed.Unread = Database.UnreadState;
            return packed;
        }

        /// <summary>
        /// The drawing as it stands, saved now and compressed on a worker thread, for a step of the undo list. The save is kept as
        /// the runs of bytes the drawing holds already and the records the edits wrote (<see cref="SavedSlices"/>), not copied:
        /// 185 MB written and allocated at every command of the maintainer's DWG was 90 to 190 ms, and the collections that
        /// allocation brought, 400 to 600 ms at one command in three.
        /// </summary>
        private KeptState Keep()
        {
            var saved = new SavedSlices();
            Database.SaveState(saved);
            saved.Complete();
            _savedLength = (int)saved.Length;
            return new KeptState(saved, _savedLength > LargeDrawingLimit, Database.UnreadState, Database.Handseed);
        }

        // The bytes of the drawing the last save for undo wrote: a savepoint or a snapshot is about as long.
        private int _savedLength;

        /// <summary>
        /// The stream a drawing is saved into for a savepoint or a snapshot, with room for what the last save wrote and a thirty-second more: a stream
        /// grown by doubling copies the drawing (800 MB as text for a DWG of 10 000 entities and 50 000 blocks) at each doubling,
        /// and the copies were 80 to 95 percent of the 0.46 s an edit took to keep it. A drawing that grew past the room is
        /// grown as before.
        /// </summary>
        private MemoryStream SaveBuffer()
        {
            return new MemoryStream(SaveBufferFor(_savedLength));
        }

        /// <summary>The capacity of the stream for a save after one of <paramref name="lastLength"/> bytes: that and a thirty-second and 64 KB, in a long so that a save of 2 GB does not wrap, no more than an array holds; nought where there was none.</summary>
        internal static int SaveBufferFor(int lastLength)
        {
            long room = lastLength <= 0 ? 0 : (long)lastLength + (lastLength >> 5) + 65536L;
            return (int)Math.Min(room, MaxSaveBuffer);
        }

        // The longest array a stream can hold.
        private const int MaxSaveBuffer = 0x7FFFFFC7;

        /// <summary>
        /// The bytes of a drawing saved as text above which an edit costs less of the machine: no redo is read ahead, what is
        /// packed or read ahead is done at low priority, the packing one state at a time on a few threads (see
        /// <see cref="PackedDrawing"/>). 256 MB is some three
        /// million plain entities (a drawing of 1 000 000 is 77 MB, and does as it always did); the maintainer's DWG of 10 699
        /// model entities and 50 951 blocks is 801 MB as text.
        /// </summary>
        internal const int LargeDrawingBytes = 256 << 20;

        /// <summary>The weight of drawings the undo list may hold, each counted as <see cref="TextPerWeight"/> to one (see <see cref="KeptState.Weight"/>): the oldest steps are let go of past it (see <see cref="TrimUndoStates"/>); 1 GB is some ten steps of the 801 MB drawing, an eighth of which is 100 MB.</summary>
        internal const long UndoBudgetBytes = 1L << 30;

        /// <summary>How many bytes of a drawing's text count as one of weight in the undo list: 8, what packing makes of the 801 MB text of the maintainer's DWG (about 100 MB), so that where the list is cut does not depend on which states are packed yet.</summary>
        internal const int TextPerWeight = 8;

        /// <summary>Gets or sets the size above which a drawing is large (see <see cref="LargeDrawingBytes"/>); a test lowers it.</summary>
        internal int LargeDrawingLimit { get; set; } = LargeDrawingBytes;

        /// <summary>Gets or sets the weight of drawings the undo list may hold (see <see cref="UndoBudgetBytes"/>); a test lowers it.</summary>
        internal long UndoBudget { get; set; } = UndoBudgetBytes;

        /// <summary>The state kept for the newest step of the undo list; null where there is none.</summary>
        internal KeptState NewestKept => _states.Count == 0 ? null : _states[_states.Count - 1];

        /// <summary>
        /// The drawing as it stands, as the undo list holds it, for OOPS to read again later (the objects an erase took, once the
        /// drawing was read anew): given at no cost where the open group has written nothing yet, else null, the drawing having
        /// moved on from the state the list holds. A fresh save would cost what a step's does, at every ERASE of a run in a group.
        /// </summary>
        internal KeptState KeptIfNothingWritten()
        {
            EnsureStart();
            return _groupRecords == null || _groupRecords.Count == 0 ? _states[_position] : null;
        }

        /// <summary>
        /// The drawing as it stood before the open group of edits, read anew from what the undo list holds, the drawing and its
        /// group left as they are: for the autosave of a drawing whose command waits. Null where no group has written anything,
        /// the drawing as it stands being that one. A header variable set by a step that kept no drawing of its own
        /// (<c>ORTHOMODE</c>) has its value, and a viewport VPMAX has maximized is as it was before, as a save writes it. What a
        /// save writes from beside the drawing is in it too: the UCS, the tiles of model space, the snap and grid of a viewport,
        /// and the objects ISOLATEOBJECTS hid, shown.
        /// </summary>
        internal DxfDatabase StateBeforeGroup()
        {
            if (_groupRecords == null || _groupRecords.Count == 0)
            {
                return null;
            }

            KeptState state = _states[_position];
            byte[] bytes = state.Bytes.Unpack();
            DxfDatabase before = DxfDatabase.OpenState(bytes, bytes.Length);
            before.UnreadState = state.Unread;
            CopySettingsRun(before);
            CopyDrafting(before);
            MinimizeCopy(before);
            _ucs?.WriteTo(before);
            _tiles?.WriteTo(before);

            foreach (DxfEntity entity in before.Layouts.SelectMany(l => l.BlockTableRecord))
            {
                if (IsolationHidden.Contains(entity.Handle))
                {
                    entity.Visible = true;
                }
            }

            return before;
        }

        /// <summary>
        /// Readies the drawing shown for a copy written from it while it may still be edited (an autosave): the UCS and the
        /// tiles of model space written into it, the objects ISOLATEOBJECTS hid shown and a viewport VPMAX has maximized as it
        /// was before, until the hold is disposed. Unlike <see cref="StateForCopy"/> it is not refused inside a group, as the copy
        /// written before the app ends on a fault takes the drawing as it stands.
        /// </summary>
        /// <returns>The hold, to dispose when the copy is written.</returns>
        internal IDisposable ReadiedForCopy()
        {
            _ucs?.WriteTo(Database);
            _tiles?.WriteTo(Database);
            return new CopyHold(ShowIsolated(), MinimizedForOutput());
        }

        /// <summary>What <see cref="ReadiedForCopy"/> puts back.</summary>
        private sealed class CopyHold : IDisposable
        {
            private readonly List<DxfEntity> _hidden;
            private readonly IDisposable _minimized;

            public CopyHold(List<DxfEntity> hidden, IDisposable minimized)
            {
                _hidden = hidden;
                _minimized = minimized;
            }

            public void Dispose()
            {
                _minimized.Dispose();

                foreach (DxfEntity entity in _hidden)
                {
                    entity.Visible = false;
                }
            }
        }

        /// <summary>
        /// Gives a copy the snap and grid of the drawing shown, model space's in the <c>*Active</c> records and a viewport's in
        /// the viewport: steps that keep no drawing of their own set them, so the state the undo list holds has the old ones.
        /// </summary>
        private void CopyDrafting(DxfDatabase copy)
        {
            List<DxfViewportTableRecord> from = Database.ViewportTable.Where(IsActive).ToList();
            List<DxfViewportTableRecord> to = copy.ViewportTable.Where(IsActive).ToList();

            for (int i = 0; i < Math.Min(from.Count, to.Count); i++)
            {
                to[i].SnapEnabled = from[i].SnapEnabled;
                to[i].GridEnabled = from[i].GridEnabled;
                to[i].SnapIncrements = from[i].SnapIncrements;
                to[i].GridIncrements = from[i].GridIncrements;
                to[i].SnapBase = from[i].SnapBase;
                to[i].SnapAngle = from[i].SnapAngle;
                to[i].GridMajor = from[i].GridMajor;
                to[i].IsometricSnapEnabled = from[i].IsometricSnapEnabled;
                to[i].SnapPair = from[i].SnapPair;
                to[i].GridDisplay = from[i].GridDisplay;
            }

            foreach (DxfViewport viewport in copy.Layouts.SelectMany(l => l.BlockTableRecord.OfType<DxfViewport>()))
            {
                if (FindEntity(viewport.Handle) is DxfViewport shown)
                {
                    viewport.SnapOn = shown.SnapOn;
                    viewport.GridOn = shown.GridOn;
                    viewport.SnapIncrement = shown.SnapIncrement;
                    viewport.GridIncrement = shown.GridIncrement;
                    viewport.SnapBasePoint = shown.SnapBasePoint;
                }
            }

            bool IsActive(DxfViewportTableRecord record) =>
                string.Equals(record.Name, "*Active", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// A drawing kept for undo: saved at once, as the step stands, and compressed on worker threads, so that an edit of a
        /// drawing of a million entities (73 MB as text) does not wait for its packing; an undo that needs it first waits.
        /// </summary>
        internal sealed class KeptState
        {
            private readonly Task<PackedDrawing> _packing;

            /// <param name="saved">The drawing saved.</param>
            /// <param name="background">Whether it is packed on a few threads of low priority, as a large drawing is.</param>
            /// <param name="unread">What the drawing keeps of its DWG without reading it (<see cref="DxfDatabase.UnreadState"/>).</param>
            /// <param name="handseed">The <c>$HANDSEED</c> the drawing was saved with; null where it has none.</param>
            public KeptState(SavedSlices saved, bool background, object unread, string handseed)
            {
                Length = (int)saved.Length;
                Unread = unread;
                Handseed = handseed;
                Func<PackedDrawing> pack = () =>
                {
                    PackedDrawing packed = PackedDrawing.Pack(saved, background);
                    packed.Unread = unread;
                    return packed;
                };
                _packing = background ? PackedDrawing.InTurn(pack) : Task.Run(pack);
            }

            /// <summary>Gets how many bytes the drawing saved was.</summary>
            public int Length { get; }

            public PackedDrawing Bytes => _packing.GetAwaiter().GetResult();

            /// <summary>Gets what the drawing of this state keeps of its DWG without reading it, beside its bytes.</summary>
            public object Unread { get; }

            /// <summary>Gets the <c>$HANDSEED</c> of the state; null where the drawing has none.</summary>
            public string Handseed { get; }

            /// <summary>Gets what the state counts in the budget of the undo list: an eighth of its text, packed or not yet.</summary>
            public long Weight => Length / TextPerWeight;
        }

        /// <summary>
        /// Reads the drawing back as it stood at a step of the undo list, for an undo or a redo: the drawing read ahead for
        /// it where there is one (see <see cref="ReadAround"/>), waited for where it is being read; else, its reading not begun,
        /// read now from its bytes. Then the neighbours of the new place in the list are read ahead, the drawing left among
        /// them taken as it is where nothing has written into it since it was read (see <see cref="ReadAround"/>).
        /// </summary>
        private void Reload(KeptState state, IReadOnlyList<CadEditRecord> records)
        {
            DxfDatabase left = Database;
            KeptState leftState = _shownState;
            HeaderAsRead leftHeader = _headerAsRead != null && _headerAsRead.Of(left) ? _headerAsRead : null;
            ReadAhead taken = null;

            if (_readUndo != null && _readUndo.State == state)
            {
                taken = _readUndo;
                _readUndo = null;
            }
            else if (_readRedo != null && _readRedo.State == state)
            {
                taken = _readRedo;
                _readRedo = null;
            }
            else if (_readReset != null && _readReset.State == state)
            {
                taken = _readReset;
                _readReset = null;
            }

            // A drawing read already is taken as it is. Else steps that changed layers alone write them back into the open one.
            if ((taken == null || !taken.IsReady) && records != null && TryPutLayersBack(state, records))
            {
                taken?.Drop();
                Rebind(Database, records, sameDrawing: true);
                Database.UnreadState = state.Unread;

                // It saves to the bytes of the state, as one read from them: the next U that reads leaves it to be taken again.
                _shownState = state;
                ReadAround(afterEdit: false, wroteBack: true);
                return;
            }

            if (taken != null && taken.Begun && taken.Wait())
            {
                Rebind(taken.Database, records, taken);
                Database.UnreadState = state.Unread;
            }
            else
            {
                taken?.Drop();
                Reload(state.Bytes, records);
            }

            _shownState = state;

            // The drawing left saves to the bytes of its state again, as it did when it was read, so that it is reused.
            leftHeader?.PutBack();
            ReadAround(left, leftState, false);
        }

        /// <summary>
        /// Reads ahead, on a worker thread, the drawings the next undo and the next redo go to, from the same bytes an undo
        /// reads, and makes their index of handles, so that an undo or a redo of a drawing of a million entities finds its
        /// drawing read, every entity of it met once, and only draws again what the step changed. The two are read one after
        /// the other, the undo's first; one no longer wanted when its turn comes is not read, and one read and no longer
        /// wanted is let go, so that at most three drawings are held besides the one shown. A reading that an edit asked for
        /// (<paramref name="afterEdit"/>; false for an undo, a redo, a group cancelled or an edit taken back, which asked for none)
        /// waits for a quiet spell first (<see cref="QuietBeforeReading"/>), so that edits one after the other read nothing between them.
        /// </summary>
        /// <remarks>
        /// The drawing an undo or a redo leaves (<paramref name="left"/>) is the one the next redo or undo goes back to. Where it
        /// was itself read from the bytes of that step (<paramref name="leftState"/>) and nothing has written into it since, it
        /// is not read again: the worker saves it and sets it against the bytes, and takes it as it is where the two are the
        /// same byte for byte, else reads the bytes. So an undo after an undo reads one drawing ahead, not two, and lets go
        /// one drawing fewer: at 1 000 000 entities a drawing read and indexed holds about 520 MB, and a run of undos and redos
        /// allocates about 35 GB where it allocated 47.
        /// </remarks>
        private void ReadAround(
            DxfDatabase left = null,
            KeptState leftState = null,
            bool afterEdit = true,
            bool wroteBack = false
        )
        {
            // A step of a view alone shares the state before it: the drawings wanted are those the nearest steps of the drawing go to.
            KeptState shown = _position < _states.Count ? _states[_position] : null;
            int back = _position - 1;

            while (back > UndoFloor && ReferenceEquals(_states[back], shown))
            {
                back--;
            }

            int forward = _position + 1;

            while (forward < _states.Count - 1 && ReferenceEquals(_states[forward], shown))
            {
                forward++;
            }

            KeptState undo = _position > UndoFloor && _position <= _states.Count ? _states[back] : null;
            KeptState redo = _position + 1 < _states.Count ? _states[forward] : null;

            if (ReferenceEquals(undo, shown))
            {
                undo = null;
            }

            if (ReferenceEquals(redo, shown))
            {
                redo = null;
            }

            // A drawing too large to read twice at every step: the undo side alone, which is asked for far more than a redo. The
            // size of the drawing shown decides, so a small drawing shown with a large one to undo to still reads both.
            if (shown != null && shown.Length > LargeDrawingLimit)
            {
                redo = null;
            }

            ReadAhead[] older = { _readUndo, _readRedo };

            // Layers were written back with no drawing left to take again: a neighbour that will be written back too is not
            // read, a whole drawing for nothing, unless it is read already.
            if (wroteBack)
            {
                if (undo != null && MayBePutBack(undo, _steps[_position - 1].Records) && !IsReadAlready(older, undo))
                {
                    undo = null;
                }

                if (redo != null && MayBePutBack(redo, _steps[_position].Records) && !IsReadAlready(older, redo))
                {
                    redo = null;
                }
            }

            _readUndo = Matching(older, undo)
                ?? (undo == null ? null : StartReading(undo, undo == leftState ? left : null, afterEdit));
            _readRedo = Matching(older, redo)
                ?? (redo == null ? null : StartReading(redo, redo == leftState ? left : null, afterEdit));

            foreach (ReadAhead read in older)
            {
                if (read != null && read != _readUndo && read != _readRedo)
                {
                    read.Drop();
                }
            }
        }

        /// <summary>
        /// Stops the readings ahead still running when an edit is to be written, so that the edit has the processor to itself:
        /// an ERASE of 10 000 objects in a drawing of 100 000 straight after an undo took about 220 ms beside them, 110 alone.
        /// A drawing read already is kept. Once the edit is made, or taken back, <see cref="ReadAround"/> reads again what is
        /// wanted then. A zoom or a pan that joins the step before it (<see cref="Commit"/>) leaves them running, as it keeps
        /// the drawing they read.
        /// </summary>
        private void StopReading()
        {
            if (_realTime)
            {
                return;
            }

            if (_readUndo != null && !_readUndo.IsDone)
            {
                _readUndo.Drop();
                _readUndo = null;
            }

            if (_readRedo != null && !_readRedo.IsDone)
            {
                _readRedo.Drop();
                _readRedo = null;
            }
        }

        private static bool IsReadAlready(ReadAhead[] reads, KeptState state) =>
            Matching(reads, state)?.IsReady == true;

        private static ReadAhead Matching(ReadAhead[] reads, KeptState state)
        {
            foreach (ReadAhead read in reads)
            {
                if (state != null && read != null && read.State == state)
                {
                    return read;
                }
            }

            return null;
        }

        private ReadAhead StartReading(KeptState state, DxfDatabase left, bool afterEdit)
        {
            int size;

            lock (_handleLock)
            {
                size = _byHandle?.Count ?? 0;
            }

            var read = new ReadAhead(state, size, left, state.Length > LargeDrawingLimit, afterEdit);
            _reading = _reading.ContinueWith(
                _ => read.Run(),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
            return read;
        }

        /// <summary>
        /// The milliseconds a reading ahead that an edit asked for waits before it begins, and does not begin at all if another edit
        /// comes or an undo takes it. Before, in the DWG of 46 MB (185 MB as text) with an edit 80 to 90 ms long, 200 lines added one
        /// after the other began 200 readings, each an array of 185 MB made and thrown away: 36.8 GB allocated and 49 collections
        /// of every generation through the MCP server's `add_line`, 14.7 GB and 20 with plain Append edits; now one reading begins,
        /// after the last. An undo asked within the wait reads the drawing itself at once, as it does where the reading has not
        /// begun; one asked after the wait finds the reading begun and waits for it. Either ends up to 75 ms later than the undo of
        /// a reading that began at once, which an undo asked soon after an edit waited for.
        /// </summary>
        private const int QuietBeforeReading = 75;

        /// <summary>A drawing of the undo list read ahead on a worker thread, with its index of handles; see <see cref="ReadAround"/>.</summary>
        private sealed class ReadAhead
        {
            private readonly TaskCompletionSource<bool> _done = new TaskCompletionSource<bool>();
            private volatile bool _dropped;
            private volatile bool _begun;
            private readonly CancellationTokenSource _stop = new CancellationTokenSource();

            // The index of the drawing shown when the reading was asked, its tables sized so.
            private readonly int _size;

            // The drawing an undo or a redo left, read from these bytes and written to by nothing since; null for none.
            private DxfDatabase _left;

            // Whether the drawing is large: read on a thread of low priority, its bytes unpacked on a few threads of low priority.
            private readonly bool _background;

            // Whether the reading was asked by an edit, and so waits for a quiet spell before it begins (see QuietBeforeReading).
            private readonly bool _afterEdit;

            public ReadAhead(KeptState state, int size, DxfDatabase left, bool background, bool afterEdit)
            {
                State = state;
                _size = size;
                _left = left;
                _background = background;
                _afterEdit = afterEdit;
            }

            public KeptState State { get; }

            public DxfDatabase Database { get; private set; }

            public Dictionary<string, DxfItem> ByHandle { get; private set; }

            public Dictionary<string, DxfBlockTableRecord> BlockByHandle { get; private set; }

            public bool HasHatch { get; private set; }

            /// <summary>Gets whether the reading has begun on the worker thread.</summary>
            public bool Begun => _begun;

            /// <summary>Gets whether the drawing is read and waits to be taken.</summary>
            public bool IsReady => IsDone && Database != null;

            /// <summary>Gets whether the reading has ended, the drawing read or not.</summary>
            public bool IsDone => _done.Task.IsCompleted;

            /// <summary>
            /// Reads the drawing and indexes its handles in the spaces' tab order, unless it was dropped first; one dropped
            /// while it is read stops at the next of its checks, so that the drawing wanted next is not kept waiting.
            /// </summary>
            public void Run()
            {
                Thread worker = Thread.CurrentThread;
                ThreadPriority priority = worker.Priority;

                try
                {
                    if (_background)
                    {
                        worker.Priority = ThreadPriority.BelowNormal;
                    }

                    if (_dropped || (_afterEdit && _stop.Token.WaitHandle.WaitOne(QuietBeforeReading)))
                    {
                        return;
                    }

                    _begun = true;
                    DxfDatabase left = _left;
                    _left = null;
                    byte[] bytes = State.Bytes.Unpack(_background, _stop.Token);

                    if (_dropped)
                    {
                        return;
                    }

                    DxfDatabase database = SavesAs(left, bytes)
                        ? left
                        : DxfDatabase.OpenState(bytes, bytes.Length, _stop.Token);
                    left = null;

                    if (_dropped)
                    {
                        return;
                    }

                    var blocks = new List<DxfBlockTableRecord> { database.ModelSpace };

                    foreach (DxfLayout layout in LayoutsOf(database))
                    {
                        blocks.Add(layout.BlockTableRecord);
                    }

                    if (
                        !IndexHandles(
                            blocks,
                            out Dictionary<string, DxfItem> byHandle,
                            out Dictionary<string, DxfBlockTableRecord> blockByHandle,
                            out bool hasHatch,
                            () => _dropped,
                            _size
                        )
                    )
                    {
                        return;
                    }

                    if (!_dropped)
                    {
                        Database = database;
                        ByHandle = byHandle;
                        BlockByHandle = blockByHandle;
                        HasHatch = hasHatch;
                    }
                }
                catch (OperationCanceledException) when (_dropped) { }
                catch (Exception exception)
                {
                    GeometryHelperLog.Debug(
                        "CadDocument: a drawing of the undo list was not read ahead: " + exception.Message
                    );
                }
                finally
                {
                    if (_background)
                    {
                        worker.Priority = priority;
                    }

                    _done.SetResult(true);
                    _stop.Dispose();
                }
            }

            /// <summary>Lets the drawing go: not read if its turn has not come.</summary>
            public void Drop()
            {
                _dropped = true;
                _left = null;

                try
                {
                    _stop.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // The reading is over, and with it the token: there is nothing left to stop.
                }
            }

            /// <summary>Whether a drawing saves to the very bytes given, length and every byte; false for none.</summary>
            private static bool SavesAs(DxfDatabase drawing, byte[] bytes)
            {
                if (drawing == null)
                {
                    return false;
                }

                var saved = new MemoryStream(bytes.Length);
                drawing.SaveState(saved);

                if (saved.Length != bytes.Length)
                {
                    return false;
                }

                byte[] buffer = saved.GetBuffer();

                for (int i = 0; i < bytes.Length; i++)
                {
                    if (buffer[i] != bytes[i])
                    {
                        return false;
                    }
                }

                return true;
            }

            /// <summary>Waits for the drawing where it is being read; false where it did not read, to be read again now.</summary>
            public bool Wait()
            {
                _done.Task.GetAwaiter().GetResult();
                return Database != null;
            }
        }

        /// <summary>
        /// Reads the drawing from kept bytes and points the spaces at it. The display lists of the spaces the records touched
        /// are dropped, those of the others kept, as the drawing there is the same; null records drop them all.
        /// </summary>
        private void Reload(PackedDrawing state, IReadOnlyList<CadEditRecord> records)
        {
            byte[] bytes = state.Unpack();
            Rebind(DxfDatabase.OpenState(bytes, bytes.Length), records);

            // Rebind handed on what the drawing replaced keeps unread; the state's own says what it kept then.
            Database.UnreadState = state.Unread;
        }

        /// <summary>
        /// Gives a drawing of R13 or later written without its OBJECTS section (as a program that writes only the tables, blocks
        /// and entities saves one) the named object dictionary AutoCAD makes on opening it, so that a group or a style has a
        /// dictionary to go in: an empty DICTIONARY, owned by none, in an OBJECTS section put before the end of the file, its
        /// handle the next above every handle of the file. The drawing is read back with it, before the edit that needs it, so
        /// that undoing that edit leaves the drawing as it was read; a drawing that has one, one of R12, or a binary one, is left.
        /// </summary>
        internal void EnsureNamedObjectsDictionary()
        {
            if (
                Database.NamedObjectsDictionary != null
                || Database.Version == null
                || string.CompareOrdinal(Database.Version, "AC1012") < 0
            )
            {
                return;
            }

            EnsureStart();
            var raw = new MemoryStream();
            Database.SaveState(raw);
            Encoding latin = Encoding.GetEncoding(28591);
            string text = latin.GetString(raw.GetBuffer(), 0, (int)raw.Length);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string[] lines = text.Split('\n');
            ulong top = 0;
            int end = -1;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (
                    (code == "5" || code == "105")
                    && ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong handle)
                    && handle > top
                )
                {
                    top = handle;
                }
                else if (code == "0" && value == "EOF")
                {
                    end = i;
                }
            }

            if (end < 0)
            {
                return;
            }

            string root = (top + 1).ToString("X", CultureInfo.InvariantCulture);
            string section =
                string.Join(
                    newline,
                    "  0",
                    "SECTION",
                    "  2",
                    "OBJECTS",
                    "  0",
                    "DICTIONARY",
                    "  5",
                    root,
                    "330",
                    "0",
                    "100",
                    "AcDbDictionary",
                    "281",
                    "     1",
                    "  0",
                    "ENDSEC"
                ) + newline;
            int at = 0;

            for (int i = 0; i < end; i++)
            {
                at += lines[i].Length + 1;
            }

            byte[] made = latin.GetBytes(text.Insert(at, section));
            Rebind(DxfDatabase.OpenState(new MemoryStream(made)), null);
        }

        /// <summary>
        /// Points the document and its spaces at a drawing read anew; see <see cref="Reload(PackedDrawing, IReadOnlyList{CadEditRecord})"/>. A drawing read ahead brings its
        /// index of handles, kept where the Block Editor is not open (its space is indexed too then).
        /// </summary>
        // The first handle the drawing had not given when U or UNDO last took a step: the drawing read back would give the
        // handles of what was undone once more. Reset to a snapshot lets go of it, as it puts $HANDSEED back.
        private ulong _handlesGiven;

        private void NoteGivenHandles()
        {
            if (Database != null && Database.File.WritesHandles)
            {
                _handlesGiven = Math.Max(_handlesGiven, Database.File.FirstFreeHandle());
            }
        }

        /// <summary>
        /// Raises <c>$HANDSEED</c> past every handle given before a U, before the drawing is written into or saved, as
        /// AutoCAD 2021 never gives a handle twice: a LINE 156 undone, the next LINE is 157, and an entity name kept of the
        /// first names nothing. Not done as the drawing is read back, so that undoing every step still gives it byte for byte.
        /// </summary>
        private void PassGivenHandles()
        {
            if (_handlesGiven > 0 && Database.File.WritesHandles && Database.File.FirstFreeHandle() < _handlesGiven)
            {
                Database.File.ApplyAuditRepairs(new List<DxfRecovery.RecordEdit>(), _handlesGiven, _handlesGiven - 1);
            }
        }

        private void Rebind(
            DxfDatabase database,
            IReadOnlyList<CadEditRecord> records,
            ReadAhead read = null,
            bool sameDrawing = false
        )
        {
            DisplayBuilder older;

            lock (_handleLock)
            {
                var drop = new HashSet<CadSpace>(records == null ? AllSpaces : new List<CadSpace>());
                older = _builder;
                _shownState = null;
                // The path the drawing came from or was saved to (Save As) is the document's, not the undo state's: it is set every time,
                // for a drawing read from bytes has none and one kept from an earlier undo carries the path it had then, so that a relative
                // path of an external reference is still checked against the folder of the file after an undo or a redo.
                database.Filename = Database?.Filename;

                // Nor are the objects of a DWG the library does not read part of the state: the drawing it replaces hands them on.
                if (Database != null && !ReferenceEquals(Database, database))
                {
                    database.CarryUnread(Database);
                }

                Database = database;
                ForgetPreviewDisplay();
                _builder = NewScreenBuilder(database);
                ForgetKeptLayouts();
                ShowDatabase(database);
                bool useRead =
                    read != null && _blockEditor == null && read.ByHandle != null && read.BlockByHandle != null;

                // The open drawing with layers written back holds the entities it held: its index stands.
                if (!sameDrawing)
                {
                    _byHandle = useRead ? read.ByHandle : null;
                    _blockByHandle = useRead ? read.BlockByHandle : null;
                    _hasHatch = useRead && read.HasHatch;
                }

                _entityCount = null;
                ForgetBlockUsers();
                ModelSpace.Rebind(database.ModelSpace, null);
                var spaces = new List<CadSpace> { ModelSpace };
                CadSpace renamedCurrent = null;

                foreach (DxfLayout layout in LayoutsOf(database))
                {
                    CadSpace kept = _spaces.Find(s =>
                        !s.IsModel && string.Equals(s.Name, layout.LayoutName, StringComparison.Ordinal)
                    );

                    if (kept == null)
                    {
                        CadSpace sameLayout =
                            layout.Handle == null
                                ? null
                                : _spaces.Find(s =>
                                    !s.IsModel
                                    && string.Equals(
                                        s.Layout?.Handle,
                                        layout.Handle,
                                        StringComparison.OrdinalIgnoreCase
                                    )
                                );
                        RememberedLayoutFlags? remembered = sameLayout == null ? RememberedSheetView(layout) : null;
                        kept = new CadSpace(
                            this,
                            layout.LayoutName,
                            false,
                            layout.BlockTableRecord,
                            layout,
                            sameLayout?.HadSavedSheetView ?? remembered?.HadSavedSheetView,
                            sameLayout?.HadConfiguredPageSetup ?? remembered?.HadConfiguredPageSetup,
                            sameLayout?.InitializedDefaultPageSetup ?? false
                        );

                        if (sameLayout != null)
                        {
                            kept.ShownView = sameLayout.ShownView;
                            kept.Through = sameLayout.Through;
                            kept.LastThrough = sameLayout.LastThrough;
                            ViewHistory.MoveSpace(sameLayout, kept);

                            if (ReferenceEquals(_lastPaperSpace, sameLayout))
                            {
                                _lastPaperSpace = kept;
                            }

                            if (ReferenceEquals(CurrentSpace, sameLayout))
                            {
                                renamedCurrent = kept;
                            }
                        }
                        else if (
                            _lastPaperSpace != null
                            && !string.IsNullOrEmpty(layout.Handle)
                            && string.Equals(
                                _lastPaperSpace.Layout?.Handle,
                                layout.Handle,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            _lastPaperSpace = kept;
                        }
                    }
                    else
                    {
                        bool wasInitialized = kept.InitializedDefaultPageSetup;
                        kept.Rebind(layout.BlockTableRecord, layout);

                        if (!wasInitialized)
                        {
                            kept.InitializedDefaultPageSetup = false;
                        }
                    }

                    RememberSheetView(kept);
                    spaces.Add(kept);
                }

                foreach (CadSpace gone in _spaces)
                {
                    if (!spaces.Contains(gone))
                    {
                        drop.Add(gone);
                    }
                }

                _spaces.Clear();
                _spaces.AddRange(spaces);
                RebindBlockEditor(database);

                if (!_spaces.Contains(CurrentSpace) && !(CurrentSpace != null && CurrentSpace.IsBlockEditor))
                {
                    AssignCurrentSpace(
                        renamedCurrent ?? ModelSpace,
                        true,
                        clearViewHistory: _blockEditor == null && renamedCurrent == null
                    );
                }

                // The state read carries the header it was kept with, and the space shown may be another (a space shown with
                // no step, or the space a step of the layout was made in): the header follows the space shown.
                // A header with no tile mode yet, a switch of space to be replayed on it, is left to that switch.
                var asRead = new HeaderAsRead(database);

                if (database.GetHeader("$TILEMODE") != null || !SwitchToReplay())
                {
                    SyncHeaderWithSpace(CurrentSpace);
                }

                _headerAsRead = asRead.Changed ? asRead : null;

                foreach (CadSpace space in drop)
                {
                    _displays.Remove(space);
                    _indexes.Remove(space);
                    _stale.Remove(space);
                    ForgetEarlierDisplays(space);
                }

                if (records == null)
                {
                    ForgetEarlierDisplays();
                    _textStylesRead.Clear();
                    _linetypesRead.Clear();
                }
            }

            if (records != null)
            {
                // The drawing read back differs from the one shown by the records' entities alone.
                HashSet<CadSpace> touched = Touched(records, out _, out bool everything, out var users);
                Invalidate(records, older, touched, everything, users);
                ForgetEarlierSources();
            }

            var alive = new List<string>();

            foreach (string handle in Selection.Handles)
            {
                if (FindEntity(handle) != null)
                {
                    alive.Add(handle);
                }
            }

            Selection.Set(alive);

            // The drawing read may hold the tiles of model space in another order than they stand in now.
            _tiles?.Rebound(_keepTiles);
        }

        /// <summary>
        /// Gives each layout an edit added (LAYOUT New) a space of its own, after the others, as its tab is the last; a layout an
        /// edit renamed (LAYOUT Rename) a space of its new name in the place of its old one; a layout that took the block
        /// *Paper_Space from the one deleted a space on the block; takes the space of a layout an edit
        /// erased (-LAYOUT Delete) out, the next tab shown where it was the one shown, else the one before it, the new layout that
        /// replaces a deleted only sheet among them.
        /// </summary>
        /// <summary>
        /// Lists the layouts made, renamed or deleted by an edit still open as spaces, for one of them to be shown before the
        /// edit ends. For OpenCAD2D.Mgd.
        /// </summary>
        internal void ListSpacesAgain() => AddNewSpaces(null);

        private bool AddNewSpaces(List<CadEditRecord> records)
        {
            int shownWas = -1;
            string shownName = null;

            for (int i = _spaces.Count - 1; i >= 0; i--)
            {
                CadSpace gone = _spaces[i];

                if (!gone.IsModel && gone.Layout != null && gone.Layout.IsErased)
                {
                    RememberSheetView(gone);
                    _spaces.RemoveAt(i);
                    _displays.Remove(gone);
                    _indexes.Remove(gone);
                    _stale.Remove(gone);
                    ForgetEarlierDisplays(gone);

                    if (CurrentSpace == gone)
                    {
                        shownWas = i;
                        shownName = gone.Name;
                    }
                }
            }

            for (int i = 0; i < _spaces.Count; i++)
            {
                CadSpace space = _spaces[i];

                if (
                    !space.IsModel
                    && space.Layout != null
                    && (
                        !string.Equals(space.Name, space.Layout.LayoutName, StringComparison.Ordinal)
                        || space.Block.IsErased
                    )
                )
                {
                    // A layout that took the block *Paper_Space from the one deleted (-LAYOUT Delete) has its old block gone.
                    DxfBlockTableRecord block = space.Block.IsErased ? space.Layout.BlockTableRecord : space.Block;
                    var replaced = new CadSpace(
                        this,
                        space.Layout.LayoutName,
                        false,
                        block,
                        space.Layout,
                        space.HadSavedSheetView,
                        space.HadConfiguredPageSetup,
                        space.InitializedDefaultPageSetup
                    )
                    {
                        ShownView = space.ShownView,
                        Through = space.Through,
                        LastThrough = space.LastThrough,
                    };
                    ViewHistory.MoveSpace(space, replaced);
                    _spaces[i] = replaced;
                    RememberSheetView(replaced);
                    _displays.Remove(space);
                    _indexes.Remove(space);
                    _stale.Remove(space);
                    ForgetEarlierDisplays(space);

                    if (ReferenceEquals(_lastPaperSpace, space))
                    {
                        _lastPaperSpace = replaced;
                    }

                    if (CurrentSpace == space)
                    {
                        AssignCurrentSpace(_spaces[i], false);
                    }
                }
            }

            foreach (DxfLayout layout in LayoutsOf(Database))
            {
                if (
                    !_spaces.Exists(s =>
                        !s.IsModel && string.Equals(s.Name, layout.LayoutName, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    // Layouts freshly created in this session (-LAYOUT N, CadLayouts.Add, or the replacement layout
                    // after deleting the last sheet) carry DxfLayout.Initialize's placeholder viewport 1 rather than a
                    // saved view from disk, so their first visit must route through FitLayoutInitialView.
                    bool isNewUnvisited =
                        records != null
                        && records.Exists(r =>
                            r.Kind == CadEditRecordKind.TableChanged
                            && (
                                (
                                    string.Equals(r.Property, "New layout", StringComparison.Ordinal)
                                    && string.Equals(r.NewValue, layout.LayoutName, StringComparison.OrdinalIgnoreCase)
                                ) || string.Equals(r.Property, "Delete layout", StringComparison.Ordinal)
                            )
                        );
                    var created = isNewUnvisited
                        ? new CadSpace(
                            this,
                            layout.LayoutName,
                            false,
                            layout.BlockTableRecord,
                            layout,
                            false,
                            false,
                            false
                        )
                        : new CadSpace(this, layout.LayoutName, false, layout.BlockTableRecord, layout);
                    _spaces.Add(created);
                    RememberSheetView(created);
                }
            }

            // Keep layout spaces in tab order (Model stays at index 0), so TABORDER and LAYOUT Copy place tabs immediately.
            if (_spaces.Count > 2)
            {
                _spaces.Sort(
                    1,
                    _spaces.Count - 1,
                    Comparer<CadSpace>.Create(
                        (a, b) =>
                        {
                            int byTab = (a.Layout?.TabOrder ?? 0).CompareTo(b.Layout?.TabOrder ?? 0);
                            return byTab != 0 ? byTab : string.CompareOrdinal(a.Name, b.Name);
                        }
                    )
                );
            }

            // The tab after the one deleted, else the one before it: chosen last, so that the layout a deleted only sheet leaves is among them.
            if (shownWas >= 0)
            {
                // A layout of the name still there was moved into the place of the one that held *Paper_Space (-LAYOUT Delete): the
                // same sheet, shown still.
                AssignCurrentSpace(
                    _spaces.Find(s => string.Equals(s.Name, shownName, StringComparison.OrdinalIgnoreCase))
                        ?? _spaces[Math.Min(shownWas, _spaces.Count - 1)],
                    false
                );
                return true;
            }

            return false;
        }

        /// <summary>
        /// The records of an edit, each followed by the records of the entities it names as drawn again (<see cref="CadEditRecord.Redrawn"/>),
        /// which decide which spaces and which entities are drawn again as the records of entities do.
        /// </summary>
        private static IEnumerable<CadEditRecord> WithRedrawn(IReadOnlyList<CadEditRecord> records)
        {
            foreach (CadEditRecord record in records)
            {
                yield return record;

                if (record.Redrawn != null)
                {
                    foreach (CadEditRecord drawn in record.Redrawn)
                    {
                        yield return drawn;
                    }
                }
            }
        }

        /// <summary>
        /// The spaces a list of edits touched: their own, every layout too where model space is among them (a viewport draws it),
        /// and all where a table or a setting that redraws changed, but not for a layer or a block added (unless a list holds
        /// an entity that names it: <see cref="InsertNaming"/>), a group or data link written, or the draw order of one space
        /// (<see cref="CadEditRecord.ReordersSpace"/>), which touches that space alone, a dimension style written, which
        /// touches the spaces of the entities that read it (<see cref="CadEditRecord.Redrawn"/>) and no other, or the objects of
        /// a block drawn or left out where its references draw them (<see cref="CadEditRecord.RedrawsUsersOfBlock"/>), which
        /// touches the spaces that hold an entity drawing the block, and the space of the entities the record names.
        /// </summary>
        /// <param name="records">The records of the edits.</param>
        /// <param name="tables">Whether a table changed, a drawing's tables, its dictionaries or one of its settings among them.</param>
        /// <param name="all">Whether every space is among the spaces given because of a record that touches them all.</param>
        /// <param name="users">The handles, by space, of the entities that draw a block a record says is drawn otherwise
        /// (<see cref="UsersOfBlock"/>); empty where no record does.</param>
        private HashSet<CadSpace> Touched(
            IReadOnlyList<CadEditRecord> records,
            out bool tables,
            out bool all,
            out Dictionary<CadSpace, List<string>> users
        )
        {
            var touched = new HashSet<CadSpace>();
            tables = false;
            all = false;
            users = new Dictionary<CadSpace, List<string>>();
            HashSet<string> found = null;

            foreach (CadEditRecord record in WithRedrawn(records))
            {
                // A group or a data link written is a change of a table, but nothing drawn reads it: no space is drawn again.
                if (record.Kind == CadEditRecordKind.TableChanged && record.DrawsNothing)
                {
                    tables = true;
                    continue;
                }

                // A dimension style written is a change of a table, and the entities that read it follow as records of their own
                // (see WithRedrawn): the spaces of those are touched, and no other.
                if (record.Kind == CadEditRecordKind.TableChanged && record.Redrawn != null)
                {
                    tables = true;
                    continue;
                }

                // A text style, linetype or layer that no list was drawn through is made, renamed or taken out, or a layout is made,
                // renamed, moved or deleted: nothing drawn changes, and no space is drawn again. A layout that has no list, made or
                // renamed just now, is told as touched, so that the canvas that shows it asks for its list.
                if (record.Kind == CadEditRecordKind.TableChanged && (record.ForgetsNames || record.ChangesLayouts))
                {
                    tables = true;

                    if (record.ChangesLayouts)
                    {
                        foreach (CadSpace layout in _spaces)
                        {
                            if (!layout.IsModel && !_displays.ContainsKey(layout) && !_stale.ContainsKey(layout))
                            {
                                touched.Add(layout);
                            }
                        }
                    }

                    continue;
                }

                // A layer added is a change of a table, but no space is drawn again for it, unless a list was drawn from an entity
                // that named it before there was a layer of the name (see Invalidate).
                if (record.Kind == CadEditRecordKind.TableChanged && record.AddsLayer)
                {
                    tables = true;
                    all |= LayerNamedInLists(record.NewValue);
                    continue;
                }

                // A block added changes nothing drawn, unless an INSERT of the drawing named it before it was there.
                if (record.Kind == CadEditRecordKind.TableChanged && record.AddsBlock)
                {
                    tables = true;
                    all |= InsertNaming(record.NewValue, records);
                    continue;
                }

                // The objects of a block drawn or left out change what the references to it draw, and what the record names: the spaces
                // that hold such an entity are touched, no other.
                if (record.Kind == CadEditRecordKind.TableChanged && record.RedrawsUsersOfBlock)
                {
                    tables = true;
                    string block = record.NewValue ?? record.OldValue;
                    found = found ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // The Block Editor shows the entities of its block itself, as the entities of a space: no INSERT names it.
                    if (EditsBlock(block))
                    {
                        touched.Add(_blockEditor.Space);
                    }

                    if (found.Add(block))
                    {
                        foreach (KeyValuePair<CadSpace, List<string>> pair in UsersOfBlock(block))
                        {
                            touched.Add(pair.Key);

                            if (users.TryGetValue(pair.Key, out List<string> kept))
                            {
                                kept.AddRange(pair.Value);
                            }
                            else
                            {
                                users.Add(pair.Key, pair.Value);
                            }
                        }
                    }

                    if (record.RedrawnHandles.Count > 0)
                    {
                        CadSpace named = SpaceNamed(record.Space);

                        if (named == null)
                        {
                            all = true;
                        }
                        else
                        {
                            touched.Add(named);
                        }
                    }

                    continue;
                }

                // The draw order of a space changes the order of its list, not what is drawn: the space is touched, no other.
                if (record.Kind == CadEditRecordKind.TableChanged && record.ReordersSpace)
                {
                    tables = true;
                    CadSpace reordered = SpaceNamed(record.Space);

                    if (reordered == null)
                    {
                        all = true;
                    }
                    else
                    {
                        touched.Add(reordered);
                    }

                    continue;
                }

                // The drawing's linetype scale changes every dash drawn, as AutoCAD regenerates after LTSCALE, and its point
                // style every point: a new builder reads them.
                if (
                    record.Kind == CadEditRecordKind.TableChanged
                    || (record.Kind == CadEditRecordKind.SettingChanged && Redraws(record.Property))
                )
                {
                    tables = true;
                    all = true;
                    continue;
                }

                if (record.Kind == CadEditRecordKind.SettingChanged)
                {
                    continue;
                }

                CadSpace space = SpaceNamed(record.Space);

                if (space == null)
                {
                    all = true;
                }
                else
                {
                    touched.Add(space);
                }
            }

            if (all || touched.Contains(ModelSpace))
            {
                touched.UnionWith(all ? AllSpaces : _spaces.FindAll(s => !s.IsModel));
            }

            return touched;
        }

        /// <summary>
        /// Drops or marks stale the display lists of the spaces edits touched. Where every record names an entity of a space or
        /// a layer's look alone (<see cref="CadEditRecord.IsLayerLook"/>), a space's list is kept with those handles and the
        /// layers drawn differently since <paramref name="older"/>, and the next <see cref="GetDisplay"/> draws only their
        /// entities again; when model space changes by entity edits alone, layouts keep their display lists and mark their
        /// floating viewports stale so only the viewports are patched (a layer-look edit drops the lists of the layouts); any other
        /// edit drops the lists of the spaces it touched, as before. A list made before an edit hid a layer is kept beside
        /// the current one (CadDocument.EarlierDisplays), told of what every later edit touches.
        /// </summary>
        private void Invalidate(
            IReadOnlyList<CadEditRecord> records,
            DisplayBuilder older,
            HashSet<CadSpace> touched,
            bool everything,
            Dictionary<CadSpace, List<string>> users
        )
        {
            var handles = new Dictionary<CadSpace, List<string>>(users);
            bool whole = false;
            bool layers = false;
            HashSet<CadSpace> editorDrawn = null;

            foreach (CadEditRecord record in WithRedrawn(records))
            {
                if (record.Kind == CadEditRecordKind.TableChanged && record.DrawsNothing)
                {
                    continue;
                }

                if (record.Kind == CadEditRecordKind.TableChanged && record.Redrawn != null)
                {
                    // The entities that read the style are the records that follow this one (see WithRedrawn).
                    continue;
                }

                if (record.Kind == CadEditRecordKind.TableChanged && (record.ForgetsNames || record.ChangesLayouts))
                {
                    // Nothing drawn reads what the record changes (see Touched).
                    continue;
                }

                if (record.Kind == CadEditRecordKind.TableChanged && record.AddsLayer)
                {
                    // A layer added draws nothing, where no list was drawn from an entity that named it before: such an entity was
                    // drawn as one on a layer with no record, and is drawn as the new layer says now.
                    whole |= LayerNamedInLists(record.NewValue);
                }
                else if (record.Kind == CadEditRecordKind.TableChanged && record.AddsBlock)
                {
                    // A block added draws nothing, where no INSERT named it before: such an INSERT drew nothing, and draws the block now
                    // (Touched has asked, and every space is touched then).
                    whole |= everything;
                }
                else if (record.Kind == CadEditRecordKind.TableChanged && record.ReordersSpace)
                {
                    // The space is touched (see Touched): its list is kept and put in the new order by the next GetDisplay.
                    continue;
                }
                else if (record.Kind == CadEditRecordKind.TableChanged && record.RedrawsUsersOfBlock)
                {
                    // The entities that draw the block (see Touched) and those the record names are drawn again, no other; the Block
                    // Editor open on the block is drawn whole, its entities having been written or made.
                    if (EditsBlock(record.NewValue ?? record.OldValue))
                    {
                        (editorDrawn ?? (editorDrawn = new HashSet<CadSpace>())).Add(_blockEditor.Space);
                    }

                    CadSpace named = record.RedrawnHandles.Count == 0 ? null : SpaceNamed(record.Space);

                    if (named != null)
                    {
                        if (!handles.TryGetValue(named, out List<string> own))
                        {
                            own = new List<string>();
                            handles[named] = own;
                        }

                        own.AddRange(record.RedrawnHandles);
                    }
                    else if (record.RedrawnHandles.Count > 0)
                    {
                        whole = true;
                    }
                }
                else if (record.Kind == CadEditRecordKind.TableChanged)
                {
                    layers |= record.IsLayerLook;
                    whole |= !record.IsLayerLook;
                }
                else if (record.Kind == CadEditRecordKind.SettingChanged)
                {
                    whole |= Redraws(record.Property);
                }
                else
                {
                    CadSpace space = record.Handle == null ? null : SpaceNamed(record.Space);

                    if (space == null)
                    {
                        whole = true;
                        continue;
                    }

                    if (!handles.TryGetValue(space, out List<string> named))
                    {
                        named = new List<string>();
                        handles[space] = named;
                    }

                    named.Add(record.Handle);
                }
            }

            // The names a rename took and gave: a list kept from before draws the entities that read one again, though another
            // layer may have the name since and look the same. Both, for an undo takes the record back: the name it gave is the
            // one freed then, and an undo of a LAYMRG before it fills it again.
            List<string> renamed = records
                .Where(r => r.Property == "Rename layer")
                .SelectMany(r => new[] { (string)r.OldValue, (string)r.NewValue })
                .ToList();

            if (RefEdit != null)
            {
                ForgetEarlierDisplays();
            }

            // A layer's look changes no letter; anything else that draws everything again may have.
            if (
                whole
                || records.Any(r =>
                    r.Kind == CadEditRecordKind.TableChanged && r.RedrawsUsersOfBlock && !r.DrawsNothing
                )
            )
            {
                ForgetOffTextExtents();
            }
            else
            {
                ForgetOffTextExtents(handles.Values.SelectMany(named => named));
            }

            // Before anything is told of the edit: a handler that asks for a preview sees it.
            ForgetPreviewDisplay();
            List<string> changedLayers = !whole && layers ? _builder.LayersChangedSince(older) : new List<string>();

            // What was drawn on a layer renamed is drawn again by its old name too: the builder knows no layer the drawing got
            // with no record of an edit, as Defpoints under its first dimension.
            if (!whole && layers)
            {
                changedLayers.AddRange(renamed);
            }

            bool modelChanged = touched.Contains(ModelSpace);

            // Whether an object of model space was written or put in another order: a layer's look alone leaves what a
            // viewport of a list kept shows as it is, where the layers come to look as they did.
            bool modelEdited =
                handles.ContainsKey(ModelSpace)
                || records.Any(r => r.Kind == CadEditRecordKind.TableChanged && r.ReordersSpace);
            bool hides = !whole && layers && _builder.Looks.HidesSince(older.Looks);

            foreach (CadSpace space in touched)
            {
                _indexes.Remove(space);

                if (whole || (editorDrawn != null && editorDrawn.Contains(space)))
                {
                    _displays.Remove(space);
                    _stale.Remove(space);
                    ForgetEarlierDisplays(space);
                    DropShown(space);
                    continue;
                }

                // Before the list looked at is marked: one that is as the list of the objects is kept with it.
                DisplayList2 shown = space.IsModel ? CleanShown(space) : null;

                if (!space.IsModel && layers)
                {
                    // A layout is drawn whole after a layer changed, or from a list kept in which every layer looks the same.
                    _stale.TryGetValue(space, out StaleDisplay was);

                    if (was == null && _displays.TryGetValue(space, out DisplayList2 drawn))
                    {
                        was = new StaleDisplay(drawn, older.Looks);
                    }

                    FollowEarlier(space, TouchedHandles(space, handles, modelEdited), renamed, was);

                    if (hides && was != null)
                    {
                        was.Handles.UnionWith(TouchedHandles(space, handles, modelEdited));
                        was.Renamed.UnionWith(renamed);
                        KeepEarlier(space, was);
                    }

                    _displays.Remove(space);
                    _stale.Remove(space);
                    DropShown(space);
                    continue;
                }

                if (_shown != null)
                {
                    StaleShown(space, TouchedHandles(space, handles, modelChanged), changedLayers, renamed);
                }

                if (_displays.TryGetValue(space, out DisplayList2 list))
                {
                    _displays.Remove(space);
                    _stale[space] = new StaleDisplay(list, older.Looks);
                }

                _stale.TryGetValue(space, out StaleDisplay stale);

                if (shown != null && stale != null)
                {
                    stale.Shown = shown;
                    stale.ShownRevision = _shownRevision;
                }

                if (stale != null)
                {
                    stale.Handles.UnionWith(TouchedHandles(space, handles, modelChanged));
                    stale.Layers.UnionWith(changedLayers);
                    stale.Renamed.UnionWith(renamed);
                }

                FollowEarlier(space, TouchedHandles(space, handles, modelChanged), renamed, stale);

                if (hides && stale != null)
                {
                    KeepEarlier(space, stale);
                }
            }
        }

        // The handles of the floating viewports of a layout, which are drawn again when model space changes.
        private static IEnumerable<string> FloatingViewports(CadSpace space)
        {
            foreach (DxfEntity entity in space.Block)
            {
                if (
                    !entity.IsErased
                    && entity is DxfViewport viewport
                    && viewport.Number != 1
                    && !string.IsNullOrEmpty(viewport.Handle)
                )
                {
                    yield return viewport.Handle;
                }
            }
        }

        // The entities of a space an edit touched: those it names, and a layout's viewports where model space changed.
        private static IEnumerable<string> TouchedHandles(
            CadSpace space,
            Dictionary<CadSpace, List<string>> handles,
            bool modelChanged
        )
        {
            IEnumerable<string> named = handles.TryGetValue(space, out List<string> own)
                ? own
                : Enumerable.Empty<string>();
            return !space.IsModel && modelChanged ? named.Concat(FloatingViewports(space)) : named;
        }

        /// <summary>
        /// Whether a display list is held that an INSERT, a DIMENSION or a table naming a block of this name, in a space or in a
        /// block, could have been drawn into: false where no list is held, or where none names the block but those the records
        /// added (an INSERT put in the same edit as its block is drawn as an entity added, whatever is said of the block). A block
        /// added draws nothing again unless one does.
        /// </summary>
        private bool InsertNaming(string block, IReadOnlyList<CadEditRecord> records)
        {
            if (_displays.Count == 0 && _stale.Count == 0 && _earlier.Count == 0)
            {
                return false;
            }

            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadEditRecord record in records)
            {
                if (record.Kind == CadEditRecordKind.Added && record.Handle != null)
                {
                    added.Add(record.Handle);
                }
            }

            // An INSERT, a DIMENSION and a table name the block they draw by group 2.
            foreach (CadBlockNaming naming in CadBlockNaming.In(Database))
            {
                if (naming.Names(block) && !added.Contains(DxfEntity.Of(naming.Item)?.Handle ?? string.Empty))
                {
                    return true;
                }
            }

            return false;
        }

        // The entities that draw a block, by block name, as the last look at the drawing found them: kept while every edit since
        // names no other block (see CadEditRecord.KeepsNames), so that a loop of writes to a block definition does not walk every
        // entity of the drawing at each. Null when none is kept.
        private Dictionary<string, Dictionary<CadSpace, List<string>>> _usersOfBlock;

        // The items of the drawing that may draw a block by name, as the last walk found them, kept as long as the users are.
        private List<CadBlockNaming> _namingsOfDrawing;

        /// <summary>Lets go of what is kept of the entities that draw a block: an edit may have named another block.</summary>
        private void ForgetBlockUsers()
        {
            _usersOfBlock = null;
            _namingsOfDrawing = null;
        }

        /// <summary>The items of every block and space that may draw a block by name (<see cref="CadBlockNaming.In"/>), one walk of the drawing kept for the blocks asked about in turn.</summary>
        private List<CadBlockNaming> NamingsOfDrawing() =>
            _namingsOfDrawing ?? (_namingsOfDrawing = CadBlockNaming.In(Database, true).ToList());

        /// <summary>
        /// The entities of the spaces that draw a block (see <see cref="FindUsersOfBlock"/>), found by a walk of the drawing the first time
        /// and kept until an edit that may name another block; the lists are the caller's own.
        /// </summary>
        private Dictionary<CadSpace, List<string>> UsersOfBlock(string block)
        {
            if (_usersOfBlock == null)
            {
                _usersOfBlock = new Dictionary<string, Dictionary<CadSpace, List<string>>>(
                    StringComparer.OrdinalIgnoreCase
                );
            }

            if (!_usersOfBlock.TryGetValue(block, out Dictionary<CadSpace, List<string>> kept))
            {
                kept = FindUsersOfBlock(block);
                _usersOfBlock.Add(block, kept);
            }

            var users = new Dictionary<CadSpace, List<string>>(kept.Count);

            foreach (KeyValuePair<CadSpace, List<string>> pair in kept)
            {
                users.Add(pair.Key, new List<string>(pair.Value));
            }

            return users;
        }

        /// <summary>
        /// The entities of the spaces that draw a block, by space, each space's handles in ordinal order: the INSERTs, DIMENSIONs,
        /// tables, LEADERs and MULTILEADERs of a space that draw the block, or a block that places it, directly or through
        /// others. A block <c>DOOR</c> placed by a block <c>ROOM</c>, with two INSERTs of <c>DOOR</c> and one of <c>ROOM</c> in
        /// model space and one of <c>ROOM</c> in a layout, gives three handles for model space and one for the layout. A space
        /// with none has no entry. A DIMENSION or a table names an anonymous block, which holds an INSERT of the block where the
        /// block is an arrowhead; a leader draws its arrowheads and content when it is drawn. An item whose record cannot be read
        /// counts as drawing the block.
        /// </summary>
        private Dictionary<CadSpace, List<string>> FindUsersOfBlock(string block)
        {
            var references = new List<BlockReference>();
            List<CadSpace> spaces = AllSpaces;
            DxfBlockTableRecord holder = null;
            CadSpace space = null;

            foreach (CadBlockNaming naming in NamingsOfDrawing())
            {
                if (!ReferenceEquals(naming.Holder, holder))
                {
                    holder = naming.Holder;
                    space = spaces.Find(s => ReferenceEquals(s.Block, holder));
                }

                if (naming.IsLeader)
                {
                    foreach (string named in BlocksDrawnByLeader(naming.Item, block))
                    {
                        references.Add(new BlockReference(holder, space, named, naming.Item));
                    }
                }
                else
                {
                    string named = naming.Name ?? BlockMadeIn(naming.Item, block);

                    if (!string.IsNullOrEmpty(named))
                    {
                        references.Add(new BlockReference(holder, space, named, naming.Item));
                    }
                }
            }

            // The blocks that place the block, then those that place them, until none is added.
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { block };
            PlacingBlocks(references, names);

            var users = new Dictionary<CadSpace, List<string>>();

            foreach (BlockReference reference in references)
            {
                if (reference.Space == null || !names.Contains(reference.Named))
                {
                    continue;
                }

                string handle = null;

                try
                {
                    handle = reference.Item.HandleForDisplay;
                }
                catch (Exception)
                {
                    // An entity whose record cannot be read has no handle to name; the list draws it anew at every patch.
                }

                if (string.IsNullOrEmpty(handle))
                {
                    continue;
                }

                if (!users.TryGetValue(reference.Space, out List<string> handles))
                {
                    handles = new List<string>();
                    users.Add(reference.Space, handles);
                }

                handles.Add(handle);
            }

            foreach (List<string> handles in users.Values)
            {
                handles.Sort(StringComparer.Ordinal);
            }

            return users;
        }

        /// <summary>Adds to the names the blocks that hold a reference to a block of the names, and those that hold them, until none is added.</summary>
        private static void PlacingBlocks(List<BlockReference> references, HashSet<string> names)
        {
            bool grew;

            do
            {
                grew = false;

                foreach (BlockReference reference in references)
                {
                    // A block shown in the Block Editor is still a block that other blocks place: its space is no sheet.
                    if ((reference.Space == null || reference.Space.IsBlockEditor) && names.Contains(reference.Named))
                    {
                        grew |= names.Add(reference.Holder.Name);
                    }
                }
            } while (grew);
        }

        /// <summary>
        /// The name of the block an INSERT, a DIMENSION or a table draws where its naming has none: from the entity of an item of
        /// no file (null where it names none); the edited block for an item of a file whose record cannot be read.
        /// </summary>
        private static string BlockMadeIn(DxfItem item, string edited)
        {
            if (item.File != null)
            {
                return edited;
            }

            DxfEntity made = DxfEntity.Of(item);
            return made is DxfBlockReference reference ? reference.Name
                : made is DxfDimension dimension ? dimension.DimBlock?.Name
                : (made as DxfTable)?.BlockTableRecord?.Name;
        }

        /// <summary>
        /// The names of the blocks a LEADER or a MULTILEADER draws: the arrowhead (its own, else its style's, else the
        /// drawing's) and the block of a multileader's block content. Where its record cannot be read, the edited block
        /// itself, so that the leader is redrawn.
        /// </summary>
        private IEnumerable<string> BlocksDrawnByLeader(DxfItem item, string edited)
        {
            var names = new List<string>();

            try
            {
                DxfEntity made = DxfEntity.Of(item);

                if (made is DxfMLeader mleader)
                {
                    // Lines with an arrowhead of their own (a 345 after a 94) draw blocks the entity does not give.
                    if (HasArrowOfItsOwn(item))
                    {
                        names.Add(edited);
                    }

                    names.Add(mleader.BlockContent?.Name);
                    names.Add(
                        (
                            mleader.ArrowSymbol
                            ?? CadMLeaderStyleEditor.Find(Database, mleader.MLeaderStyle)?.ArrowSymbol
                        )?.Name
                    );
                }
                else if (made is DxfLeader leader)
                {
                    names.Add(
                        (
                            leader.Dimldrblk
                            ?? (
                                Database.DimStyleTable.Has(leader.DimensionStyle)
                                    ? Database.DimStyleTable[leader.DimensionStyle].Dimldrblk
                                    : null
                            )
                            ?? Database.Dimldrblk
                        )?.Name
                    );
                }
            }
            catch (Exception)
            {
                names.Add(edited);
            }

            names.RemoveAll(string.IsNullOrEmpty);
            return names;
        }

        /// <summary>Whether a multileader has a leader line with an arrowhead block of its own (group 94, the line, then 345, the block); true for one of no file, whose groups cannot be read.</summary>
        private static bool HasArrowOfItsOwn(DxfItem item)
        {
            if (item.File == null)
            {
                return true;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);

            for (int i = 0; i + 1 < groups.Count; i++)
            {
                if (groups[i].TypeCode == 94 && groups[i + 1].TypeCode == 345)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>An INSERT, a DIMENSION, a table or a leader, the block that holds it (and its space where that is one) and the name of the block it draws.</summary>
        private sealed class BlockReference
        {
            public BlockReference(DxfBlockTableRecord holder, CadSpace space, string named, DxfItem item)
            {
                Holder = holder;
                Space = space;
                Named = named;
                Item = item;
            }

            public DxfBlockTableRecord Holder { get; }

            public CadSpace Space { get; }

            public string Named { get; }

            public DxfItem Item { get; }
        }

        // The names of the text styles and linetypes a builder has looked up since the lists held were drawn (an entity that names
        // one the drawing has not is drawn as one that has none), told by the builder as it finds them; looked up only, never listed.
        private readonly ConcurrentDictionary<string, byte> _textStylesRead = new ConcurrentDictionary<string, byte>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly ConcurrentDictionary<string, byte> _linetypesRead = new ConcurrentDictionary<string, byte>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>Notes that a display builder has looked up a text style by this name (the empty name is Standard's), for <see cref="TextStyleRead"/>.</summary>
        internal void NoteTextStyleRead(string name) => _textStylesRead.TryAdd(name ?? string.Empty, 0);

        /// <summary>Notes that a display builder has looked up a linetype by this name, for <see cref="LinetypeRead"/>.</summary>
        internal void NoteLinetypeRead(string name) => _linetypesRead.TryAdd(name ?? string.Empty, 0);

        /// <summary>
        /// Whether a display list may have been drawn through a text style of this name since the drawing was last drawn whole: an
        /// entity named it (and was drawn in its font, or in the default where the drawing had no such style). Standard is always
        /// read, the entities that name none being drawn in it. A text style made, renamed or taken out that none read changes
        /// nothing that is drawn (see <see cref="CadEditRecord.ForgetsNames"/>).
        /// </summary>
        /// <param name="name">The name of the style, letters of either case the same.</param>
        /// <returns>True where the lists may hold a text drawn through it.</returns>
        internal bool TextStyleRead(string name) =>
            string.IsNullOrEmpty(name)
            || string.Equals(name, "Standard", StringComparison.OrdinalIgnoreCase)
            || _textStylesRead.ContainsKey(name);

        /// <summary>
        /// Whether a display list may have been drawn through a linetype of this name since the drawing was last drawn whole: an
        /// entity, or the layer it is on, named it (and was drawn dashed, or continuous where the drawing had no such linetype).
        /// </summary>
        /// <param name="name">The name of the linetype, letters of either case the same.</param>
        /// <returns>True where the lists may hold an entity drawn through it.</returns>
        internal bool LinetypeRead(string name) => string.IsNullOrEmpty(name) || _linetypesRead.ContainsKey(name);

        /// <summary>Whether any display list held, or kept stale, was drawn from an entity on a layer of this name.</summary>
        private bool LayerNamedInLists(string layer)
        {
            var named = new[] { layer };

            foreach (DisplayList2 list in _displays.Values)
            {
                if (list.LayerMask(named) != 0)
                {
                    return true;
                }
            }

            foreach (StaleDisplay stale in _stale.Values.Concat(_earlier.Values.SelectMany(lists => lists)))
            {
                if (stale.List.LayerMask(named) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A display list an edit changed, with the handles of the entities and the layers it changed since the list was made.</summary>
        private sealed class StaleDisplay
        {
            public StaleDisplay(DisplayList2 list, CadLayerLooks looks)
            {
                List = list;
                Looks = looks;
            }

            public DisplayList2 List { get; }

            /// <summary>How the layers were drawn in the list.</summary>
            public CadLayerLooks Looks { get; }

            /// <summary>The names layers were renamed from since the list was made.</summary>
            public HashSet<string> Renamed { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> Handles { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> Layers { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>What was looked at beside the list where a tool overrules, and what overruled then; null for none.</summary>
            public DisplayList2 Shown { get; set; }

            public int ShownRevision { get; set; }
        }

        /// <summary>Whether a setting changes how every space is drawn: $LTSCALE, $PSLTSCALE, MSLTSCALE, CANNOSCALE, $PDMODE, $PDSIZE, $ATTMODE, $FILLMODE and $QTEXTMODE of the header, PDFFRAME and PDFOSNAP of the document.</summary>
        private static bool Redraws(string property) =>
            string.Equals(property, PdfFrameProperty, StringComparison.Ordinal)
            || string.Equals(property, PdfOsnapProperty, StringComparison.Ordinal)
            || string.Equals(property, "$LTSCALE", StringComparison.Ordinal)
            || string.Equals(property, "$PSLTSCALE", StringComparison.Ordinal)
            || string.Equals(property, "MSLTSCALE", StringComparison.Ordinal)
            || string.Equals(property, "CANNOSCALE", StringComparison.Ordinal)
            || string.Equals(property, "ANNOALLVISIBLE", StringComparison.Ordinal)
            || string.Equals(property, "$PDMODE", StringComparison.Ordinal)
            || string.Equals(property, "$PDSIZE", StringComparison.Ordinal)
            || string.Equals(property, "$ATTMODE", StringComparison.Ordinal)
            || string.Equals(property, "$FILLMODE", StringComparison.Ordinal)
            || string.Equals(property, "$QTEXTMODE", StringComparison.Ordinal)
            || string.Equals(property, "$VISRETAIN", StringComparison.Ordinal);

        /// <summary>
        /// Gets how many times a name in the tables may have changed: it grows with every undo, redo and regeneration, and with every edit
        /// that writes a table record not marked <see cref="CadEditRecord.KeepsNames"/>. AutoLISP keeps the list of a table's
        /// records it walks (<c>tblnext</c>) while this is the number it was made at, and the table has the same records.
        /// </summary>
        internal int TableNamesVersion { get; private set; }

        /// <summary>Drops or marks stale the display lists of the spaces edits touched and raises <see cref="Changed"/>.</summary>
        private void Announce(CadChangeKind kind, string name, IReadOnlyList<CadEditRecord> records)
        {
            if (kind != CadChangeKind.Edit || records.Any(r => !r.KeepsNames))
            {
                // Anything may have been named or made: the entities that draw a block are looked for again.
                ForgetBlockUsers();
            }

            if (
                kind != CadChangeKind.Edit
                || records.Any(r => r.Kind == CadEditRecordKind.TableChanged && !r.KeepsNames)
            )
            {
                TableNamesVersion++;
            }

            HashSet<CadSpace> touched = Touched(records, out bool tables, out bool everything, out var users);
            DisplayBuilder older = _builder;

            // A group or a data link written leaves the builder as it is: it has read nothing of them.
            if (
                tables
                && kind == CadChangeKind.Edit
                && records.Any(r => !(r.Kind == CadEditRecordKind.TableChanged && r.DrawsNothing))
            )
            {
                if (
                    records.Any(r =>
                        (
                            r.Kind == CadEditRecordKind.TableChanged
                            && !r.AddsLayer
                            && !r.DrawsNothing
                            && !r.AddsBlock
                            && !r.ReordersSpace
                            && !r.RedrawsUsersOfBlock
                            && !r.ChangesLayouts
                            && (r.Redrawn == null || r.RedrawsFrames)
                        ) || (r.Kind == CadEditRecordKind.SettingChanged && Redraws(r.Property))
                    )
                )
                {
                    // The builder reads the layers once; a layer switched off or given a colour needs a new one.
                    _builder = NewScreenBuilder(Database);
                }
                else
                {
                    // Layers added alone: the builder keeps what it has read and learns the new layers.
                    _builder.TakeNewLayers();
                }
            }
            else if (_builder.LayersWritten)
            {
                // Layers made with no record of an edit, which the library tells of by the token of its layers: what an edit
                // puts on one is drawn by it, not as on a layer the drawing has not.
                _builder.TakeNewLayers();
            }

            Invalidate(records, older, touched, everything, users);

            var handles = new SortedSet<string>(StringComparer.Ordinal);

            foreach (CadEditRecord record in WithRedrawn(records))
            {
                if (record.Handle != null)
                {
                    handles.Add(record.Handle);
                }
            }

            var spaces = AllSpaces.FindAll(touched.Contains);
            List<CadObjectItem> items = ObjectItemsOf(kind, records, tables);
            RaiseObjectEvents(kind, items);
            RaiseChanged(
                new CadDocumentChangedEventArgs(kind, name, new List<string>(handles), spaces, tables, records)
                {
                    ObjectItems = items,
                }
            );
            TellStepped(kind, items, tables);
        }
    }

    /// <summary>A savepoint inside a group of edits: the drawing as it stood, and how many of the group's records were made by then.</summary>
    internal sealed class CadGroupMark
    {
        private readonly Lazy<PackedDrawing> _state;

        internal CadGroupMark(Lazy<PackedDrawing> state, int kept)
        {
            _state = state;
            Kept = kept;
        }

        internal PackedDrawing State => _state.Value;

        internal int Kept { get; }

        /// <summary>
        /// How many deferred AutoLISP-style notices the session held when the mark was made, or -1 when not recorded; taking
        /// the step back drops the notices deferred after it (PEDIT Open then U writes none, as AutoCAD 2021).
        /// </summary>
        internal int DeferredNotices { get; set; } = -1;
    }

    /// <summary>
    /// A drawing saved and compressed for undo, in parts packed and unpacked side by side on worker threads, so that a drawing of
    /// a million entities is not packed and read back through one stream; a drawing smaller than a part is one part. The bytes
    /// unpacked are the bytes packed. A run of bytes the drawing holds in an array of its own (<see cref="SavedSlices"/>) is
    /// packed once, in blocks of 4 MB by the place in the array, and every state that has the run refers to the same blocks: the
    /// 185 MB of the maintainer's DWG are packed at the first step and not again at the steps after it while the drawing stays in
    /// the array it was read into (1.1 CPU-seconds at each, and 23 MB held by each, before). An undo or a redo reads the drawing
    /// into a new array, and the first step after it packs that array whole again; so does a drawing read from its file.
    /// Only the records an edit wrote are packed anew.
    /// </summary>
    internal sealed class PackedDrawing
    {
        private const int Piece = 4 << 20;

        /// <summary>A stretch of the drawing: bytes <see cref="From"/> to <see cref="From"/> + <see cref="Count"/> of a packed block of <see cref="RawLength"/> bytes, which are the bytes of the drawing from <see cref="At"/>.</summary>
        private struct Part
        {
            public byte[] Data;
            public int RawLength;
            public int From;
            public int Count;
            public int At;
        }

        private readonly Part[] _parts;
        private readonly int _length;

        // What the drawing packed keeps of its DWG without reading it: not part of its bytes, and never changed in place.
        internal object Unread { get; set; }

        private PackedDrawing(Part[] parts, int length)
        {
            _parts = parts;
            _length = length;

            foreach (Part part in parts)
            {
                PackedLength += part.Data.Length;
            }
        }

        /// <summary>Gets how many bytes of packed blocks the drawing refers to, a block that two of its parts refer to counted for each.</summary>
        internal long PackedLength { get; }

        /// <summary>Gets how many of the packed blocks the drawing refers to the other refers to as well, the very same bytes packed once.</summary>
        /// <param name="other">The other drawing.</param>
        /// <returns>How many parts of this drawing refer to a block a part of the other refers to.</returns>
        internal int BlocksSharedWith(PackedDrawing other) =>
            _parts.Count(p => other._parts.Any(q => ReferenceEquals(p.Data, q.Data)));

        /// <summary>
        /// The array of a drawing's bytes, packed in blocks of 4 MB each the first time a state asks for it, for as long as the array
        /// lives: the arrays a drawing holds are written once and never changed, so what is packed of one is what every later state
        /// of the drawing has of it.
        /// </summary>
        private sealed class PackedArray
        {
            private readonly byte[] _array;
            private readonly byte[][] _blocks;
            private readonly object[] _locks;

            public PackedArray(byte[] array)
            {
                _array = array;
                int count = (array.Length + Piece - 1) / Piece;
                _blocks = new byte[count][];
                _locks = new object[count];

                for (int i = 0; i < count; i++)
                {
                    _locks[i] = new object();
                }
            }

            public int RawLength(int block) => Math.Min(Piece, _array.Length - block * Piece);

            public byte[] Block(int block)
            {
                byte[] packed = Volatile.Read(ref _blocks[block]);

                if (packed != null)
                {
                    return packed;
                }

                lock (_locks[block])
                {
                    if (_blocks[block] == null)
                    {
                        var stream = new MemoryStream();

                        using (var deflate = new DeflateStream(stream, CompressionLevel.Fastest, true))
                        {
                            deflate.Write(_array, block * Piece, RawLength(block));
                        }

                        Volatile.Write(ref _blocks[block], stream.ToArray());
                    }

                    return _blocks[block];
                }
            }
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], PackedArray> Packed =
            new System.Runtime.CompilerServices.ConditionalWeakTable<byte[], PackedArray>();

        private static readonly object TurnLock = new object();
        private static Task _turn = Task.FromResult(0);

        /// <summary>
        /// Runs the packing of a large drawing after the packings of large drawings asked before it, one at a time in the whole
        /// process, so that ten edits in a row on the maintainer's DWG queue ten packings of 801 MB where they ran at once on
        /// 66 more threads and 14 GB. A drawing queued holds its array until its turn, as it held it while it was packed.
        /// </summary>
        internal static Task<PackedDrawing> InTurn(Func<PackedDrawing> pack)
        {
            lock (TurnLock)
            {
                Task<PackedDrawing> task = _turn.ContinueWith(
                    _ => pack(),
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                );

                // The tail holds no result: a packed drawing of a document closed is not kept alive by the queue.
                _turn = task.ContinueWith(
                    _ => { },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                );
                return task;
            }
        }

        /// <summary>Runs <paramref name="body"/> for each piece of 0 to <paramref name="count"/> - 1.</summary>
        /// <remarks>
        /// In the background it is done by a quarter of the processors (one at least) on threads of below normal priority, so that
        /// the 4 to 7 CPU-seconds the packing of the maintainer's 801 MB drawing took on 24 cores at every edit leave the window its
        /// cores; the exception of a piece is thrown to the caller as it is.
        /// </remarks>
        internal static void ForEachPiece(int count, bool background, Action<int> body)
        {
            if (!background)
            {
                Parallel.For(0, count, body);
                return;
            }

            int next = -1;
            Exception failure = null;
            var workers = new Thread[Math.Max(1, Math.Min(count, Environment.ProcessorCount / 4))];

            for (int w = 0; w < workers.Length; w++)
            {
                workers[w] = new Thread(() =>
                {
                    try
                    {
                        int i;

                        while (Volatile.Read(ref failure) == null && (i = Interlocked.Increment(ref next)) < count)
                        {
                            body(i);
                        }
                    }
                    catch (Exception exception)
                    {
                        Interlocked.CompareExchange(ref failure, exception, null);
                    }
                })
                {
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal,
                    Name = "OpenCAD2D undo",
                };
                workers[w].Start();
            }

            foreach (Thread worker in workers)
            {
                worker.Join();
            }

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        /// <summary>Packs the first <paramref name="length"/> bytes of a buffer, on a few threads of low priority where <paramref name="background"/>.</summary>
        internal static PackedDrawing Pack(byte[] raw, int length, bool background = false) =>
            Pack(new SavedSlices(raw, length), background);

        /// <summary>
        /// Packs a drawing saved in slices on a few threads of low priority where <paramref name="background"/>: a slice kept where
        /// it was written is packed by blocks of its array, the blocks another state packed taken as they are; the bytes copied
        /// are packed in parts of up to 4 MB.
        /// </summary>
        internal static PackedDrawing Pack(SavedSlices saved, bool background = false)
        {
            var wanted = new List<Want>();
            long at = 0;
            long literalFrom = -1;

            for (int i = 0; i < saved.SliceCount; i++)
            {
                bool shared = saved.Get(i, out byte[] array, out int start, out int count);

                if (!shared)
                {
                    literalFrom = literalFrom < 0 ? at : literalFrom;
                    at += count;
                    continue;
                }

                AddLiteral(wanted, literalFrom, at);
                literalFrom = -1;
                PackedArray packedArray = Packed.GetValue(array, a => new PackedArray(a));

                for (int pos = start; pos < start + count; )
                {
                    int block = pos / Piece;
                    int from = pos - block * Piece;
                    int take = Math.Min(start + count - pos, packedArray.RawLength(block) - from);
                    wanted.Add(
                        new Want
                        {
                            Array = packedArray,
                            Block = block,
                            From = from,
                            Count = take,
                            At = (int)at,
                        }
                    );
                    pos += take;
                    at += take;
                }
            }

            AddLiteral(wanted, literalFrom, at);
            var parts = new Part[wanted.Count];

            ForEachPiece(parts.Length, background, i =>
            {
                Want want = wanted[i];

                if (want.Array != null)
                {
                    parts[i] = new Part
                    {
                        Data = want.Array.Block(want.Block),
                        RawLength = want.Array.RawLength(want.Block),
                        From = want.From,
                        Count = want.Count,
                        At = want.At,
                    };
                    return;
                }

                var packed = new MemoryStream();

                using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest, true))
                {
                    saved.WriteTo(deflate, want.At, want.Count);
                }

                parts[i] = new Part
                {
                    Data = packed.ToArray(),
                    RawLength = want.Count,
                    From = 0,
                    Count = want.Count,
                    At = want.At,
                };
            });

            return new PackedDrawing(parts, (int)saved.Length);
        }

        /// <summary>A stretch of a drawing to pack: bytes of a block of an array, or, where <see cref="Array"/> is null, the bytes copied from <see cref="At"/> to <see cref="At"/> + <see cref="Count"/>.</summary>
        private struct Want
        {
            public PackedArray Array;
            public int Block;
            public int From;
            public int Count;
            public int At;
        }

        /// <summary>Adds the bytes copied from one place to another, if there are any, as stretches of up to 4 MB.</summary>
        private static void AddLiteral(List<Want> wanted, long from, long to)
        {
            for (long at = from; from >= 0 && at < to; at += Piece)
            {
                wanted.Add(new Want { At = (int)at, Count = (int)Math.Min(Piece, to - at) });
            }
        }

        /// <summary>The same packed block, told by the array it is in, not by what is in it.</summary>
        private sealed class SameBlock : IEqualityComparer<byte[]>
        {
            public bool Equals(byte[] x, byte[] y) => ReferenceEquals(x, y);

            public int GetHashCode(byte[] block) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(block);
        }

        private int _inflated;

        /// <summary>Gets how many blocks <see cref="Unpack"/> has inflated for this drawing, so that a test can see a block is inflated once however many parts refer to it.</summary>
        internal int BlocksInflated => Volatile.Read(ref _inflated);

        /// <summary>
        /// The bytes packed, in an array of their length, which the drawing read from them holds as its own; on a few threads of low
        /// priority where <paramref name="background"/>. A block that several parts refer to (a save writes a run of an array between
        /// each pair of records edited since it was read) is inflated once, and each part copied from it. Where <paramref name="stop"/>
        /// is cancelled, an <see cref="OperationCanceledException"/> is thrown: before the array of the drawing is made where it was
        /// cancelled already (185 MB less made for nothing), else once the pieces being inflated are done, the rest left.
        /// </summary>
        internal byte[] Unpack(bool background = false, CancellationToken stop = default)
        {
            stop.ThrowIfCancellationRequested();
            var raw = new byte[_length];

            // The parts of each block, the blocks in the order their first part comes.
            var groups = new List<List<int>>();
            var byBlock = new Dictionary<byte[], List<int>>(new SameBlock());

            for (int i = 0; i < _parts.Length; i++)
            {
                if (!byBlock.TryGetValue(_parts[i].Data, out List<int> group))
                {
                    byBlock[_parts[i].Data] = group = new List<int>();
                    groups.Add(group);
                }

                group.Add(i);
            }

            ForEachPiece(groups.Count, background, g =>
            {
                if (stop.IsCancellationRequested)
                {
                    return;
                }

                List<int> group = groups[g];
                Part first = _parts[group[0]];
                bool whole = group.Count == 1 && first.From == 0 && first.Count == first.RawLength;
                byte[] into = whole ? raw : new byte[first.RawLength];
                int at = whole ? first.At : 0;
                int end = at + first.RawLength;
                Interlocked.Increment(ref _inflated);

                using (var inflate = new DeflateStream(new MemoryStream(first.Data), CompressionMode.Decompress))
                {
                    while (at < end)
                    {
                        int read = inflate.Read(into, at, end - at);

                        if (read <= 0)
                        {
                            throw new InvalidDataException(CadTexts.Get("cmd.document.a-piece-of-a-drawing-kept"));
                        }

                        at += read;
                    }
                }

                if (!whole)
                {
                    foreach (int i in group)
                    {
                        Part part = _parts[i];
                        Buffer.BlockCopy(into, part.From, raw, part.At, part.Count);
                    }
                }
            });

            stop.ThrowIfCancellationRequested();
            return raw;
        }
    }

    /// <summary>
    /// What an edit's action is given to write with: the document and the drawing, and the way to add an entity so that it is
    /// recorded. An entity of the drawing is changed through its own members (<c>TransformBy</c>, its setters, <c>Erase</c>);
    /// the edit's planned records say which.
    /// </summary>
    public sealed class CadEditScope
    {
        private readonly List<CadEditRecord> _records = new List<CadEditRecord>();
        private readonly HashSet<string> _handled;

        // The entity of each record Added made, by the record itself; looked up only, never enumerated.
        private readonly Dictionary<CadEditRecord, DxfEntity> _added = new Dictionary<CadEditRecord, DxfEntity>();

        internal CadEditScope(CadDocument document, HashSet<string> handled)
        {
            Document = document;
            _handled = handled;
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the drawing.</summary>
        public DxfDatabase Database => Document.Database;

        internal IReadOnlyList<CadEditRecord> Records => _records;

        /// <summary>The handles of the INSERTs of the arrays the library transformed with their records: nothing of them is left to follow.</summary>
        internal HashSet<string> ArraysKept { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gets whether the owner of an entity took its planned edit and made the change itself (a mark moved by the drawing
        /// that owns it), so that the action leaves that entity alone; false for an entity the presenter edits itself.
        /// </summary>
        /// <param name="handle">The handle of the entity.</param>
        /// <returns>True when the owner made the change.</returns>
        public bool IsHandled(string handle) => handle != null && _handled != null && _handled.Contains(handle);

        /// <summary>Adds an entity made in code to a space and records it as added.</summary>
        /// <typeparam name="T">The kind of entity.</typeparam>
        /// <param name="space">The space.</param>
        /// <param name="entity">The entity, in no drawing yet.</param>
        /// <returns>The entity, now in the space with a handle.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the space or the entity is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the space is one of another drawing: an edit of one drawing writes into no other.</exception>
        public T Append<T>(CadSpace space, T entity)
            where T : DxfEntity
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            if (space.OwnerDocument != Document)
            {
                throw new ArgumentException("The space is one of another drawing.", nameof(space));
            }

            using (CadDefinitionWords.Measuring(Document, Database, new DxfEntity[] { entity }))
            {
                space.Block.AppendEntity(entity);
            }

            Added(space, entity);
            return entity;
        }

        /// <summary>Records an entity a call of the library added to a space by itself, as <c>WblockCloneObjects</c> adds its copies.</summary>
        /// <param name="space">The space.</param>
        /// <param name="entity">The entity added.</param>
        /// <exception cref="ArgumentNullException">Thrown when the space or the entity is null.</exception>
        public void Added(CadSpace space, DxfEntity entity)
        {
            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            var record = new CadEditRecord(CadEditRecordKind.Added, entity.Handle) { Space = space.Name };
            _records.Add(record);
            _added[record] = entity;
        }

        /// <summary>Records an entity brought back by OOPS under its own handle: told as unerased, not as appended.</summary>
        internal void Unerased(CadSpace space, DxfEntity entity)
        {
            var record = new CadEditRecord(CadEditRecordKind.Added, entity.Handle)
            {
                Space = space.Name,
                Unerases = true,
            };
            _records.Add(record);
            _added[record] = entity;
        }

        /// <summary>Records an entity that was in the drawing already as put in a space, under its own handle (CHSPACE moves it from one space to the other): it is told as modified, not as appended.</summary>
        internal void AddedAgain(CadSpace space, DxfEntity entity)
        {
            var record = new CadEditRecord(CadEditRecordKind.Added, entity.Handle)
            {
                Space = space.Name,
                ReplacesObject = true,
            };
            _records.Add(record);
            _added[record] = entity;
        }

        /// <summary>
        /// Takes the entities of the records that added one again from the drawing, after it was read back: what follows the
        /// edit and the index of handles would otherwise be given an entity of the drawing thrown away.
        /// </summary>
        internal void Reread(Func<string, DxfEntity> now)
        {
            foreach (CadEditRecord record in _records)
            {
                if (_added.ContainsKey(record) && now(record.Handle) is DxfEntity read)
                {
                    _added[record] = read;
                }
            }
        }

        /// <summary>Forgets the records after the first <paramref name="kept"/>, what they added taken back.</summary>
        internal void Forget(int kept)
        {
            for (int i = _records.Count - 1; i >= kept; i--)
            {
                _added.Remove(_records[i]);
                _records.RemoveAt(i);
            }
        }

        /// <summary>The entity <see cref="Added"/> recorded with a record of this scope; null for a record made otherwise.</summary>
        internal DxfEntity AddedEntityOf(CadEditRecord record) =>
            _added.TryGetValue(record, out DxfEntity entity) ? entity : null;

        /// <summary>
        /// Records a change the planned records did not name, found while writing. A record of an entity that names no space takes
        /// the space the entity is in (<see cref="CadEditRecord.Space"/>), as a planned record does, so that the next drawing of
        /// that space draws the entity again and no other; an entity erased since is in none, so a record of an erase is made
        /// before the erase.
        /// </summary>
        /// <param name="record">The record.</param>
        /// <exception cref="ArgumentNullException">Thrown when the record is null.</exception>
        public void Record(CadEditRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            if (record.Space == null && record.Handle != null)
            {
                record.Space = Document.FindSpace(record.Handle)?.Name;
            }

            _records.Add(record);
        }
    }
}
