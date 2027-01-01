using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>A group of a tile's VPORT record that a step changed: what it was and what it became, null for absent.</summary>
    internal readonly struct CadTileChange
    {
        public CadTileChange(int tile, int code, DxfTypedValue? before, DxfTypedValue? after)
        {
            Tile = tile;
            Code = code;
            Before = before;
            After = after;
        }

        public int Tile { get; }

        public int Code { get; }

        public DxfTypedValue? Before { get; }

        public DxfTypedValue? After { get; }
    }

    /// <summary>What an edit does to one entity, or to the drawing's tables and settings.</summary>
    public enum CadEditRecordKind
    {
        /// <summary>An entity is made and added to a space.</summary>
        Added,

        /// <summary>An entity is erased.</summary>
        Erased,

        /// <summary>An entity is moved, turned, scaled or mirrored as a whole.</summary>
        Transformed,

        /// <summary>One property of an entity is set: its layer, colour, a point, a radius, its text.</summary>
        PropertyChanged,

        /// <summary>An entity's shape is changed some other way, as dragging one grip of it changes it.</summary>
        Reshaped,

        /// <summary>A table of the drawing is changed: a layer added, switched off, frozen, locked or given a colour.</summary>
        TableChanged,

        /// <summary>A setting of the drawing's header is changed, as the current layer; nothing drawn changes.</summary>
        SettingChanged,
    }

    /// <summary>
    /// One small record of an edit: which entity, what was done to it and, for a property, its value before and after, as
    /// text. An undo step is a list of these. They say what changed, so that the canvas draws again only the spaces touched
    /// and an owner of an entity can recognise an edit of its own; what the drawing was before is kept by the document whole
    /// (see <see cref="CadDocument.Undo"/>), so the records never need to be enough to undo an edit by themselves.
    /// </summary>
    public sealed class CadEditRecord
    {
        /// <summary>Makes a record.</summary>
        /// <param name="kind">What the edit does.</param>
        /// <param name="handle">The handle of the entity, or null for an edit of a table or a setting.</param>
        /// <param name="property">The name of the property set, as the Properties panel labels it ("Layer", "Radius"); null
        /// where the edit is not of one property.</param>
        /// <param name="oldValue">The value before, as text; null where there is none.</param>
        /// <param name="newValue">The value after, as text; null where there is none.</param>
        public CadEditRecord(
            CadEditRecordKind kind,
            string handle,
            string property = null,
            string oldValue = null,
            string newValue = null
        )
        {
            Kind = kind;
            Handle = handle;
            Property = property;
            OldValue = oldValue;
            NewValue = newValue;
        }

        /// <summary>Gets what the edit does.</summary>
        public CadEditRecordKind Kind { get; }

        /// <summary>Gets the handle of the entity, or null for an edit of a table or a setting.</summary>
        public string Handle { get; }

        /// <summary>Gets the name of the property set, or null.</summary>
        public string Property { get; }

        /// <summary>Gets the value before, as text, or null.</summary>
        public string OldValue { get; }

        /// <summary>Gets the value after, as text, or null.</summary>
        public string NewValue { get; }

        /// <summary>The layer whose viewport overrides the edit writes, for LAYERP; null for an edit that writes none.</summary>
        internal string OverrideLayer { get; set; }

        /// <summary>The handle of the viewport <see cref="OverrideLayer"/> is written in; null for every viewport.</summary>
        internal string OverrideViewport { get; set; }

        /// <summary>
        /// Gets the name of the space the entity is in ("Model", or a layout's name), filled in by the document when the edit is
        /// applied; null for an edit of a table or a setting, and for an entity inside a block.
        /// </summary>
        public string Space { get; internal set; }

        /// <summary>
        /// Gets or sets whether an <see cref="CadEditRecordKind.Added"/> or <see cref="CadEditRecordKind.Erased"/> record is of an
        /// object put in the place of one of the same handle (a LWPOLYLINE made a POLYLINE and back, an entity moved to another
        /// space): it says nothing of whether the entity is in the drawing, so that the object events leave it to the handle's other
        /// records, and an entity with such records alone is told as modified. The record keeps its kind for the index of handles.
        /// </summary>
        internal bool ReplacesObject { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.Transformed"/> record is of an entity STRETCH moved whole: an
        /// associative hatch moved so follows the boundaries the same STRETCH changed, as AutoCAD 2021 does, where one moved by
        /// MOVE without all of them lets them go.
        /// </summary>
        internal bool MovedByStretch { get; set; }

        /// <summary>
        /// Gets or sets whether an <see cref="CadEditRecordKind.Erased"/> record is of an entity that leaves its space under its
        /// own handle and takes nothing with it: its constraints and their dimensions stay where they are, as AutoCAD 2021 leaves
        /// them on <c>entmod</c> to another space.
        /// </summary>
        internal bool LeavesConstraints { get; set; }

        /// <summary>
        /// Gets or sets whether an <see cref="CadEditRecordKind.Added"/> record is of an entity brought back under its own handle
        /// (OOPS), which the object events tell as unerased, as AutoCAD's <c>objectUnErased</c>, not as appended.
        /// </summary>
        internal bool Unerases { get; set; }

        /// <summary>
        /// Gets or sets whether the record is of how a layer is drawn and nothing else: switched on or off, frozen or thawed,
        /// locked, or given a colour, linetype or lineweight, or of a layer state or a view's layer snapshot saved, renamed, given
        /// a new mask, edited or deleted, which draws nothing. Only the entities that read a layer drawn otherwise since are drawn
        /// again, so that such a layer state draws none.
        /// </summary>
        internal bool IsLayerLook { get; set; }

        /// <summary>
        /// Gets or sets whether the record is of a layer added, with the layer's name as its new value: no entity is on a layer
        /// that did not exist, so that nothing drawn changes and no display list is dropped, unless one of the lists was drawn
        /// from entities that named the layer before it was added (see <see cref="CadDocument.Changed"/>).
        /// </summary>
        internal bool AddsLayer { get; set; }

        /// <summary>
        /// Gets or sets whether an <see cref="IsLayerLook"/> record is of a named view or a layer state, no layer's own
        /// change: DBMOD reads 5 after one.
        /// </summary>
        internal bool IsViewOrState { get; set; }

        /// <summary>
        /// Gets whether the record is of a layer told to be as it is already, ON of one that is on, its own colour or linetype
        /// given again: AutoCAD 2021's DBMOD stays 0 after it, and the drawing is not modified by it. Plot of a plotted layer is
        /// not one: AutoCAD reads 1 after it.
        /// </summary>
        internal bool ChangesNothing =>
            Kind == CadEditRecordKind.TableChanged
            && IsLayerLook
            && !IsViewOrState
            && !AddsLayer
            && string.Equals(OldValue, NewValue, StringComparison.Ordinal)
            && !Property.StartsWith("Plot ", StringComparison.Ordinal);

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of a dictionary no drawn thing reads:
        /// a group made, changed or taken apart (GROUP, UNGROUP, GROUPEDIT, the Group Manager) or a data link made, edited,
        /// renamed, deleted or written back. Nothing drawn changes, so no display list, pick index or builder is dropped,
        /// as AutoCAD's <c>-GROUP</c> of 10 000 objects (31 ms) draws nothing again; the tables are still told changed.
        /// </summary>
        internal bool DrawsNothing { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of the draw order of the space named by
        /// <see cref="Space"/> and nothing else (DRAWORDER, TEXTTOFRONT): the same entities are drawn, in another order. Only
        /// that space's display list is put in the order the drawing now has, by one walk of its runs, with no entity drawn
        /// again, and no other space, builder or handle index is dropped; the tables are still told changed.
        /// </summary>
        internal bool ReordersSpace { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of a block added under a name no block
        /// had, with the name as its new value (BLOCK, -BLOCK): no entity can draw a block that was not there, so nothing drawn
        /// changes and no display list is dropped, unless an INSERT of the drawing already named it (see
        /// <see cref="CadDocument.Changed"/>).
        /// </summary>
        internal bool AddsBlock { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of the objects of the block named by its
        /// new value (its old value where it has none) drawn or left out where the references to the block draw them, and nothing else (REFEDIT opened or closed on
        /// a block of this drawing: the copies of the working set stand in the space, and the references draw the block without
        /// the objects they stand for). Only the INSERTs of that block, and of the blocks that place it, are drawn again, in
        /// every space they stand in, and the entities named by <see cref="RedrawnHandles"/>; no other entity is, and the
        /// builder and the handle index are kept, so that a block placed once in a drawing of 300 000 lines is drawn again as
        /// one INSERT, not as 300 000 entities.
        /// </summary>
        internal bool RedrawsUsersOfBlock { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of a block that was there and is given
        /// other objects or other text (BLOCK or INSERT redefining it, BSAVE, FIND replacing in it, BATTMAN), so that a picture
        /// of it, or of a block that places it, is drawn again. It says nothing of what the spaces draw again.
        /// </summary>
        internal bool RedefinesBlock { get; set; }

        /// <summary>
        /// Gets the handles of the entities of the space named by <see cref="Space"/> that the edit erased without a record of
        /// their own, which a <see cref="RedrawsUsersOfBlock"/> record names so that they are drawn again: the copies of a
        /// working set that REFCLOSE erases, saved or discarded. Empty where there are none.
        /// </summary>
        internal List<string> RedrawnHandles { get; } = new List<string>();

        /// <summary>
        /// Gets or sets, for a <see cref="CadEditRecordKind.TableChanged"/> record of a dimension style written (DIMSTYLE
        /// Modify), the entities that read the style and are drawn again because of it: the dimensions drawn in it, a leader or a
        /// tolerance that names it, and the INSERTs and dimensions that draw a block that holds such a dimension (for IMAGEFRAME
        /// and XCLIPFRAME, the images or the clipped references and the INSERTs that draw a block that holds one), each as a
        /// <see cref="CadEditRecordKind.PropertyChanged"/> record with its handle and space, a record with no handle where the
        /// entities cannot be named. Only the spaces of those entities are touched and only they are drawn again; they are
        /// kept here and not among the edit's own records so that nothing that follows the edited entities (an associative
        /// dimension, an array) takes them for edited ones. A table style or multileader style written (Modify) sets it to an
        /// empty list: the tables or multileaders drawn in the style follow as records of the edit's own, and no other entity is
        /// drawn again. Null for every other record.
        /// </summary>
        internal IReadOnlyList<CadEditRecord> Redrawn { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of IMAGEFRAME or XCLIPFRAME, which only
        /// the frames of images and of clipped references read: <see cref="Redrawn"/> names those entities, and they alone are
        /// drawn again, so that a change of IMAGEFRAME in a drawing of 150 000 objects with one picture draws one picture
        /// and not the drawing. The document's builder, which read IMAGEFRAME when it was made, is made again.
        /// </summary>
        internal bool RedrawsFrames { get; set; }

        /// <summary>
        /// Gets or sets whether the record is of a write that leaves as they were the name of every record of every table, and the
        /// block that every entity names (an INSERT, a dimension, a table or a leader): nothing made, erased or renamed, a layer
        /// given a colour, a line or a text of a block definition written. The record is still a change of a table where it is
        /// one; but the lists AutoLISP's <c>tblnext</c> and <c>tblsearch</c> keep of the records of a table are kept through it
        /// (see <see cref="CadDocument.TableNamesVersion"/>), so that a walk of 10 000 blocks that changes each does not list them
        /// again at every step, and so is the list of the entities that draw a block, which a <see cref="RedrawsUsersOfBlock"/>
        /// record asks for (a loop of 1 000 writes to a block of a plan of 300 000 lines does not look for them 1 000 times). A
        /// record that is not marked is taken to change a name.
        /// </summary>
        internal bool KeepsNames { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of a layer, text style or linetype made,
        /// renamed or taken out where nothing drawn is known to name it, and nothing else: no display list, pick index or handle is
        /// dropped and no space is drawn again, but the builder is made again, so that it forgets what it kept of the names (a font
        /// found for a style that is now another's, the dashes of a linetype, the state of a layer taken out). What is checked
        /// differs by record: a text style or linetype made, loaded or renamed to a name no builder has looked up
        /// (<see cref="CadDocument.TextStyleRead"/>, <see cref="CadDocument.LinetypeRead"/>), and a text style renamed that no
        /// linetype draws letters in and that is not Standard, check the new name only, the entities that name the old one following
        /// it through the library; a text style deleted is one no entity names; a layer deleted is one nothing is on; layers merged or
        /// deleted with their objects set it where every object on them has a record of its own and no Block Editor is open.
        /// A 300 000-line plan keeps its lists when a text style is renamed or a linetype loaded.
        /// </summary>
        internal bool ForgetsNames { get; set; }

        /// <summary>
        /// Gets or sets whether a <see cref="CadEditRecordKind.TableChanged"/> record is of a layout
        /// made, copied, renamed, reordered or deleted (LAYOUT, TABORDER, a layout tab renamed): no existing display list is
        /// drawn again and model space is not touched; the spaces of the layouts are made, replaced or taken out as before (see
        /// <see cref="CadDocument.Changed"/>), the builder keeps what it has read and learns the layers the layout brought, and
        /// the index of handles is dropped, a layout's own entities being new or gone.
        /// </summary>
        internal bool ChangesLayouts { get; set; }

        /// <summary>
        /// Gets or sets how a setting kept in the drawing is put back or forward without reading the drawing again (see
        /// <see cref="CadDocument.ApplySetting"/>): called with true to make the setting as it is after the edit, with false as
        /// it was before; null for every other record.
        /// </summary>
        internal Action<CadDocument, bool> Replay { get; set; }

        /// <summary>
        /// Gets or sets whether <see cref="Replay"/> puts back a value kept in memory (a session or app system variable, or a
        /// window-cached drawing variable such as LWDISPLAY) that no reload of the drawing restores, so undo and redo replay it
        /// even when the step also changed the drawing.
        /// </summary>
        internal bool InMemory { get; set; }

        /// <summary>
        /// Gets or sets whether an <see cref="InMemory"/> record also wrote into the drawing (such as LWDISPLAY writing
        /// <c>$LWDISPLAY</c> into the header) and therefore marks the drawing modified.
        /// </summary>
        internal bool MarksModified { get; set; }

        /// <summary>
        /// Gets or sets whether the setting gave the drawing something <see cref="Replay"/> does not take out again: a header
        /// variable a space switch writes (<c>$TILEMODE</c> and the paper limits of a first LAYOUT Set in a new drawing), or the
        /// page setup of a layout shown for the first time. An undo that leaves no step keeping a drawing reads the first one.
        /// </summary>
        internal bool AddsToDrawing { get; set; }

        /// <summary>Gets or sets whether a record of <see cref="AddsToDrawing"/> makes its step keep the drawing, being the first that changes it.</summary>
        internal bool KeepsDrawing { get; set; }

        /// <summary>
        /// Gets or sets what the step of a view did to a ZOOM Previous list, so that U and REDO move the list with the view; null
        /// for every other record.
        /// </summary>
        internal CadViewListChange ViewList { get; set; }

        /// <summary>Gets or sets the 3D transform applied by a <see cref="CadEditRecordKind.Transformed"/> record, when uniform across the record.</summary>
        internal GeoTransform3 Transform { get; set; }

        /// <inheritdoc/>
        public override string ToString() =>
            Kind
            + (Handle != null ? " " + Handle : string.Empty)
            + (Property != null ? " " + Property + ": " + OldValue + " -> " + NewValue : string.Empty);
    }

    /// <summary>One step of the undo list: the edits of one command, of one Properties change or of one grip dragged.</summary>
    public sealed class CadUndoStep
    {
        internal CadUndoStep(string name, IReadOnlyList<CadEditRecord> records, bool joinsPrevious = false)
        {
            Name = name;
            Records = records;
            JoinsPrevious = joinsPrevious;
            IsInMemoryOnly = AllInMemory(records);
        }

        /// <summary>Gets the name of what made the step: a command's name, as MOVE, or "Properties" or "Grip".</summary>
        public string Name { get; internal set; }

        /// <summary>Gets the edits of the step in the order they were made.</summary>
        public IReadOnlyList<CadEditRecord> Records { get; }

        /// <summary>
        /// The number of the tile of model space whose own settings the step changed (its snap, grid, UCS, UCSICON or
        /// elevation), which its undo and redo make current again; 0 for none.
        /// </summary>
        internal int Tile { get; set; }

        /// <summary>The groups of the tiles' records the step changed, which its undo and redo put back; null for none.</summary>
        internal IReadOnlyList<CadTileChange> TileChanges { get; set; }

        private CadUndoStep(string name)
        {
            Name = name;
            Records = Array.Empty<CadEditRecord>();
            IsEmpty = true;
            IsInMemoryOnly = true;
        }

        /// <summary>The step a command that ended having changed nothing makes (DIST, LIST, a command Esc ended), named for the command.</summary>
        internal static CadUndoStep OfNoEdits(string name) => new CadUndoStep(name);

        /// <summary>
        /// Gets whether the step is one of a command that changed nothing, as AutoCAD 2021 makes for every command that ends (U takes
        /// it back and writes its name): it holds no record, shares the drawing kept before it and leaves the drawing as modified as
        /// it was. A step made by an edit that wrote no record is not one: it changed the drawing and keeps its own.
        /// </summary>
        internal bool IsEmpty { get; }

        /// <summary>Gets whether every record of the step is an in-memory variable change or a layer told to be as it is, which leave the drawing unmodified, or the step is one of no edits (<see cref="IsEmpty"/>).</summary>
        internal bool IsInMemoryOnly { get; }

        private static bool AllInMemory(IReadOnlyList<CadEditRecord> records)
        {
            if (records == null || records.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < records.Count; i++)
            {
                if ((!records[i].InMemory || records[i].MarksModified) && !records[i].ChangesNothing)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Gets whether the step is taken back and put again together with the step before it, as AutoCAD's U takes F7 pressed
        /// after a LINE back with the line: one U for both, under the name of the line.
        /// </summary>
        internal bool JoinsPrevious { get; set; }

        /// <summary>
        /// Gets or sets whether the step is of a command that changed something right after the undo group a form left open: one
        /// U takes both, joined as <see cref="JoinsPrevious"/>, and writes "CIRCLE GROUP TE" (AutoCAD 2021: a routine of a DIST,
        /// then CIRCLE).
        /// </summary>
        internal bool ClosesGroup { get; set; }

        /// <summary>
        /// Gets or sets whether a step of a form's <c>(command)</c> with nothing to take back is worded as one that changed
        /// something, "(Lisp Expression) GROUP", as AutoCAD 2021 words a LIST or an AREA.
        /// </summary>
        internal bool CountsAsChange { get; set; }

        /// <summary>
        /// Gets or sets how a routine's command is called in the words U and REDO write for the step: the routine's name for its
        /// first command, "(Lisp Expression)" for each later one (AutoCAD 2021, L9 rows M1-b u3, u8 and r2: "GH9A GROUP" when
        /// taken back, "GROUP GH9A" when put again); null for a step the name of whose command is written.
        /// </summary>
        internal string Routine { get; set; }

        /// <summary>
        /// Gets or sets whether the step is what AutoLISP changed before the drawing had a step or a mark: AutoCAD 2021 counts
        /// it with the drawing as opened, so the U that takes it writes "Everything has been undone" alone and counts it as no
        /// operation. An <c>entmake</c> typed on a drawing just opened, then U and REDO: "REDO must immediately follow the U or
        /// UNDO command.". Nothing is lost: MREDO puts it again, together with the step after it, and so does the REDO of an
        /// UNDO 10 or UNDO Back that took other steps with it.
        /// </summary>
        internal bool IsBase { get; set; }

        /// <summary>Gets or sets whether the step is of what AutoLISP changed outside any command, which a group has no word for.</summary>
        internal bool OfLisp { get; set; }

        /// <summary>Gets or sets whether the step is one of a <c>(command)</c> of AutoLISP that changed nothing: what AutoLISP changes after it does not join it.</summary>
        internal bool KeepsApart { get; set; }

        /// <summary>Gets or sets whether a step of AutoLISP's changes followed this one and took its command's word, so that U writes "GROUP" alone for it (AutoCAD 2021: a routine's REGEN then entmake, U writes the routine's name, the next U "GROUP").</summary>
        internal bool WordedAsGroup { get; set; }

        /// <summary>
        /// Gets or sets whether the step is one of a <c>(command)</c> that changed nothing and closed the group a form left open:
        /// it is in no group, and U and REDO write its command's word alone (AutoCAD 2021: two typed <c>(command "_.REGEN")</c>,
        /// UNDO 3 writes "(Lisp Expression) GROUP (Lisp Expression) LINE"). Under UNDO Control One, which keeps no group, the
        /// form's own step is one.
        /// </summary>
        internal bool StandsAlone { get; set; }

        /// <summary>Gets or sets whether the step is what forms of AutoLISP changed right after an UNDO Mark: the U that takes it takes the mark with it.</summary>
        internal bool TakesMark { get; set; }

        /// <summary>
        /// Gets or sets the group UNDO BEgin opened that the step was made in; the steps of a group that is closed are taken
        /// back and put again together, as AutoCAD's U takes a GROUP. Nought for a step made outside any group.
        /// </summary>
        internal int GroupId { get; set; }

        /// <summary>Gets or sets the ordered layer-previous transitions (kept when true, taken by LAYERP when false) tied to this step; null for a step with none.</summary>
        internal List<KeyValuePair<CadLayerChange, bool>> LayerSets { get; set; }

        /// <inheritdoc/>
        public override string ToString() => Name + " (" + Records.Count + ")";
    }

    /// <summary>What came of an edit: whether it was made and, where it was not, why.</summary>
    public sealed class CadEditResult
    {
        private CadEditResult(
            bool succeeded,
            bool refused,
            string message,
            IReadOnlyList<CadEditRecord> records,
            IReadOnlyList<string> notices = null
        )
        {
            Succeeded = succeeded;
            Refused = refused;
            Message = message;
            Records = records;
            Notices = notices ?? Array.Empty<string>();
        }

        /// <summary>Gets whether the edit was made.</summary>
        public bool Succeeded { get; }

        /// <summary>Gets whether the edit was refused before anything was written, by the edit gate or by a check of the edit's own.</summary>
        public bool Refused { get; }

        /// <summary>Gets why the edit was not made, as the command line shows it; null when it was made.</summary>
        public string Message { get; }

        /// <summary>Gets the records of the edit made; empty when it was not.</summary>
        public IReadOnlyList<CadEditRecord> Records { get; }

        /// <summary>Gets command-line notices raised while following the edit (such as hatch disassociation); empty when none.</summary>
        internal IReadOnlyList<string> Notices { get; }

        internal static CadEditResult Done(
            IReadOnlyList<CadEditRecord> records,
            IReadOnlyList<string> notices = null
        ) => new CadEditResult(true, false, null, records, notices);

        // The message of an edit that Esc stopped.
        private const string Stopped = "*Cancel*";

        /// <summary>Whether the edit was not made because Esc stopped its work: the command that asked says so as it ends.</summary>
        internal bool IsStopped => !Succeeded && ReferenceEquals(Message, Stopped);

        /// <summary>Makes the result of an edit refused before anything was written, as a check of the window refuses one, so that it is reported as the document's own refusals are.</summary>
        /// <param name="message">Why, as the command line shows it.</param>
        /// <returns>The result: not made, refused, with the message.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the message is null.</exception>
        public static CadEditResult Refuse(string message) =>
            new CadEditResult(
                false,
                true,
                message ?? throw new ArgumentNullException(nameof(message)),
                Array.Empty<CadEditRecord>()
            );

        internal static CadEditResult Fail(string message) =>
            new CadEditResult(false, false, message, Array.Empty<CadEditRecord>());

        /// <summary>
        /// A failure in the words of the exception, without the tail .NET puts on the message of a bad argument ("Parameter name:
        /// value" on a line of its own, or " (Parameter 'value')"), so that a name refused by the drawing reads as a sentence.
        /// The tail stays where the sentence says nothing without it: an ArgumentNullException or ArgumentOutOfRangeException
        /// ("Value cannot be null. Parameter name: value") and the default words of an ArgumentException ("Value does not fall
        /// within the expected range.", "Exception of type ... was thrown.").
        /// </summary>
        internal static CadEditResult Fail(Exception exception)
        {
            // Esc stopped the work: what AutoCAD writes of it, not the words of the exception.
            if (exception is OperationCanceledException)
            {
                return Refuse(Stopped);
            }

            string message = exception.Message;

            if (
                exception.GetType() == typeof(ArgumentException)
                && exception is ArgumentException argument
                && !string.IsNullOrEmpty(argument.ParamName)
            )
            {
                int tail = message.IndexOf(Environment.NewLine + "Parameter name:", StringComparison.Ordinal);

                if (tail < 0)
                {
                    tail = message.IndexOf(" (Parameter '" + argument.ParamName + "')", StringComparison.Ordinal);
                }

                if (
                    tail > 0
                    && !message.StartsWith("Value does not fall within the expected range", StringComparison.Ordinal)
                    && !message.StartsWith("Exception of type", StringComparison.Ordinal)
                )
                {
                    message = message.Substring(0, tail);
                }
            }

            return Fail(message);
        }

        /// <inheritdoc/>
        public override string ToString() =>
            Succeeded ? "Done (" + Records.Count + ")" : (Refused ? "Refused: " : "Failed: ") + Message; // not translated: for a debugger
    }

    /// <summary>
    /// The one place an edit is asked about before it is written. <see cref="CadDocument.ApplyEdit"/> asks the gate of the
    /// document once for every existing entity an edit plans to change or erase, before anything is written; an answer of
    /// false refuses the whole edit and the drawing stays as it was. The owner contract (an entity whose owner says it may only
    /// be moved, or not edited at all) is plugged in here: the default lets every edit through.
    /// </summary>
    public interface ICadEditGate
    {
        /// <summary>Asks whether one planned change of an entity may be made.</summary>
        /// <param name="document">The document.</param>
        /// <param name="entity">The entity, as it stands before the edit.</param>
        /// <param name="record">What the edit plans to do to it.</param>
        /// <param name="reason">Why it may not, as the command line shows it ("This line belongs to the model"); null when it may.</param>
        /// <returns>True when the change may be made.</returns>
        bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason);
    }

    /// <summary>The edit gates the presenter brings.</summary>
    public static class CadEditGate
    {
        /// <summary>Gets the gate that lets every edit through, which a document has until another is given.</summary>
        public static ICadEditGate AllowAll { get; } = new OpenGate();

        private sealed class OpenGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = null;
                return true;
            }
        }
    }

    /// <summary>What made a document change.</summary>
    public enum CadChangeKind
    {
        /// <summary>An edit was applied.</summary>
        Edit,

        /// <summary>A step was undone.</summary>
        Undo,

        /// <summary>A step was redone.</summary>
        Redo,

        /// <summary>
        /// A failed edit, or edits of a command that did not end, were taken back, the drawing read as it was before them (the
        /// Undo option inside OFFSET, TRIM or FILLET, a command that failed, BCLOSE discarding what the Block Editor drew). The records taken back
        /// are in <see cref="CadDocumentChangedEventArgs.Records"/> where there were some; with no records it means the drawing
        /// was read again whole, and the program reads it again.
        /// </summary>
        Rollback,

        /// <summary>Every display list was made again, as REGEN does.</summary>
        Regen,

        /// <summary>The drawing was saved; nothing drawn changed.</summary>
        Saved,
    }

    /// <summary>What changed in a document: the entities touched, the spaces whose display lists were dropped, and why.</summary>
    public sealed class CadDocumentChangedEventArgs : EventArgs
    {
        internal CadDocumentChangedEventArgs(
            CadChangeKind kind,
            string stepName,
            IReadOnlyList<string> handles,
            IReadOnlyList<CadSpace> spaces,
            bool tablesChanged,
            IReadOnlyList<CadEditRecord> records = null
        )
        {
            Kind = kind;
            StepName = stepName;
            Handles = handles;
            Spaces = spaces;
            TablesChanged = tablesChanged;
            Records = records == null ? null : new ReadOnlyCollection<CadEditRecord>(AsList(records));
        }

        private static IList<CadEditRecord> AsList(IReadOnlyList<CadEditRecord> records) =>
            records as IList<CadEditRecord> ?? new List<CadEditRecord>(records);

        /// <summary>
        /// Gets what the edits, or the steps undone or redone, did, in the order they were made: for an edit the records it made,
        /// for an undo or a redo those of the steps moved, for a rollback those of the edits taken back (so that a handler
        /// can undo what it did for them); null for a change that has no record (a regen, a save, a drawing read again whole after a
        /// reset, a rollback that took back nothing announced). It holds the records of tables, settings and views too, whose
        /// <see cref="CadEditRecord.Handle"/> is null, an entity's several records (a duplicate handle among them), and the
        /// records of the entities that followed the edit (an associative dimension, a hatch). The events
        /// <see cref="CadDocument.ObjectAppended"/>, <see cref="CadDocument.ObjectModified"/> and <see cref="CadDocument.ObjectErased"/>
        /// and the reactors of AutoLISP are told from it; read it where a whole step is wanted at once, or the old and new
        /// value of a property (<see cref="CadEditRecord.Property"/>, <see cref="CadEditRecord.OldValue"/>). The list is not copied:
        /// read it while the handler runs and do not keep it.
        /// </summary>
        public ReadOnlyCollection<CadEditRecord> Records { get; }

        /// <summary>Gets what made the change.</summary>
        public CadChangeKind Kind { get; }

        /// <summary>Gets the name of the step applied, undone or redone; null for a regen or a save.</summary>
        public string StepName { get; }

        /// <summary>Gets the handles of the entities touched, in ordinal order, each once; empty for a rollback, whose <see cref="Records"/> say what was taken back.</summary>
        public IReadOnlyList<string> Handles { get; }

        /// <summary>Gets the spaces whose display list and pick index were dropped, in the order of their tabs; the canvas draws them again.</summary>
        public IReadOnlyList<CadSpace> Spaces { get; }

        /// <summary>Gets whether a table of the drawing changed, so that the layer box and the Layer manager read it again.</summary>
        public bool TablesChanged { get; }

        /// <summary>Gets what the change did to each object it touched, by handle in numeric order, as the object events and the reactors of AutoLISP are told it; null where nothing hears them or no object was touched.</summary>
        internal System.Collections.Generic.List<CadObjectItem> ObjectItems { get; set; }
    }
}
