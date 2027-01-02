using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What a prompt asks for.</summary>
    public enum CadPromptKind
    {
        /// <summary>A point, picked or typed as x,y, @dx,dy or @distance&lt;angle.</summary>
        Point,

        /// <summary>
        /// A distance, typed or as the distance from the prompt's base point to a point picked; with no base point, as the
        /// distance between two points, the second asked "Specify second point:".
        /// </summary>
        Distance,

        /// <summary>
        /// An angle in degrees, typed or as the direction from the prompt's base point to a point picked; with no base point,
        /// as the direction from one point to a second, asked "Specify second point:".
        /// </summary>
        Angle,

        /// <summary>Objects, picked one by one or by a window, until Enter ends the selection.</summary>
        Selection,

        /// <summary>One object, picked.</summary>
        Entity,

        /// <summary>One of the prompt's keywords.</summary>
        Keyword,

        /// <summary>A text.</summary>
        String,

        /// <summary>A whole number.</summary>
        Integer,
    }

    /// <summary>
    /// One question a command asks on the command line, as AutoCAD asks it: a message, the keywords offered in square brackets,
    /// each typed by its capital letters, and the default Enter takes in angle brackets, so that
    /// <c>Specify base point or [Displacement] &lt;Displacement&gt;:</c> is a point prompt with the keyword Displacement,
    /// which is also its default.
    /// </summary>
    public sealed class CadPrompt
    {
        private CadPrompt(
            CadPromptKind kind,
            string message,
            IReadOnlyList<string> keywords,
            string defaultValue,
            GeoPoint2? basePoint
        )
        {
            Kind = kind;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            _words = CadTexts.SourceOf(message);
            _keywords = keywords ?? Array.Empty<string>();
            Default = defaultValue;
            BasePoint = basePoint;
        }

        /// <summary>Gets what the prompt asks for.</summary>
        public CadPromptKind Kind { get; }

        /// <summary>A prompt like this one, which may be marked and asked apart from it.</summary>
        internal CadPrompt Copy() => (CadPrompt)MemberwiseClone();

        /// <summary>Gets the message before the keywords: "Specify base point".</summary>
        public string Message { get; }

        // What the words of the message, of the later message and of the text put together last came from. The prompt holds
        // them: its text is put together whenever it is asked for, however long after it was made.
        private readonly object _words;
        private object _laterWords;
        private object _lastWords;

        private readonly IReadOnlyList<string> _keywords;

        /// <summary>
        /// Gets the keywords offered, written as AutoCAD writes them, the capital letters being what is typed: "Displacement", "mOde".
        /// None while a prompt of <see cref="ThenAsking"/> is asked its following rounds, which AutoCAD does not offer them in.
        /// </summary>
        public IReadOnlyList<string> Keywords => Following ? Array.Empty<string>() : _keywords;

        private bool Following => _laterMessage != null && _gathering != null && _gathering();

        /// <summary>Gets the default Enter takes, as shown in angle brackets; null for none. A default that is one of the keywords is that keyword.</summary>
        public string Default { get; }

        /// <summary>Gets whether text that is neither a point nor a keyword is taken as an answer of text, as ZOOM takes 2X; false for most prompts.</summary>
        public bool AcceptsText { get; private set; }

        /// <summary>Gets the point a rubber band is drawn from and a typed relative point, distance or angle is measured from; null for none.</summary>
        public GeoPoint2? BasePoint { get; }

        /// <summary>
        /// Gets the point perpendicular and tangent snaps are drawn from where the prompt has no <see cref="BasePoint"/>, as
        /// AutoCAD 2021's dimension commands draw them from the last point given (LASTPOINT) at their first extension line
        /// origin, the vertex of an angle and the feature of an ordinate; null for every other prompt. No rubber band is drawn
        /// from it, and ortho and polar do not work from it.
        /// </summary>
        public GeoPoint2? SnapFrom { get; private set; }

        /// <summary>Whether a number typed at a prompt for a point with no base point is a distance from the last point given
        /// (LASTPOINT) towards the cursor, as SETVAR's points take it in AutoCAD 2021: GRIDUNIT 5 with the last point at
        /// (10, 20) is the point 5 from it. False for every other prompt, which refuses a number alone.
        /// </summary>
        internal bool FromLastPoint { get; private set; }

        /// <summary>
        /// Whether TAN and PER at this point prompt take the object, the point of it worked out once the next is given (deferred),
        /// whatever base point the prompt has: LINE's first point and the points of CIRCLE 2P and 3P.
        /// </summary>
        internal bool SupportsDeferredSnap { get; private set; }

        /// <summary>
        /// Whether PER and TAN here are not drawn from the last point: XLINE's first point, which AutoCAD 2021 works out once
        /// the through point is given, and REVCLOUD's first point.
        /// </summary>
        internal bool NoSnapFromLastPoint { get; private set; }

        /// <summary>Marks a point prompt whose PER and TAN are not drawn from the last point (<see cref="NoSnapFromLastPoint"/>).</summary>
        internal CadPrompt WithoutSnapFromLastPoint()
        {
            NoSnapFromLastPoint = true;
            return this;
        }

        /// <summary>
        /// Whether <see cref="SnapFrom"/> is the last point, which it follows while the prompt waits: AutoCAD 2021 draws PER
        /// from where LASTPOINT stands when the point is given.
        /// </summary>
        internal bool SnapsFromLastPoint { get; private set; }

        /// <summary>Has PER and TAN here drawn from the last point (<see cref="SnapsFromLastPoint"/>).</summary>
        internal void SnapFromLastPoint(GeoPoint2 last)
        {
            SnapsFromLastPoint = true;
            SnapFrom = last;
        }

        /// <summary>The deferred Perpendicular/Tangent target picked at the preceding point prompt, if any.</summary>
        internal CadDeferredSnap DeferredFrom { get; private set; }

        /// <summary>Whether a deferred TAN takes a line too, as a circle touches one (CIRCLE 2P and 3P, not LINE).</summary>
        internal bool DeferredTangentTakesLines { get; private set; }

        /// <summary>
        /// Whether the point asked only says which object is touched, after <c>_tan</c> or at Ttr's prompts, so that no running
        /// object snap moves it: AutoCAD 2021 takes none there.
        /// </summary>
        internal bool TouchesOnly { get; private set; }

        /// <summary>Marks this point prompt as taking an object to touch (<see cref="TouchesOnly"/>).</summary>
        internal CadPrompt Touching()
        {
            TouchesOnly = true;
            return this;
        }

        /// <summary>Marks this point prompt as supporting deferred Perpendicular/Tangent snap.</summary>
        internal CadPrompt WithDeferredSnap(bool tangentTakesLines = false)
        {
            SupportsDeferredSnap = true;
            DeferredTangentTakesLines = tangentTakesLines;
            return this;
        }

        /// <summary>Carries a deferred Perpendicular/Tangent constraint from the previous point to this prompt.</summary>
        internal CadPrompt WithDeferredFrom(CadDeferredSnap deferred)
        {
            DeferredFrom = deferred;
            return this;
        }

        /// <summary>
        /// The numeric refusal bits in force for a distance or angle prompt, matching AutoLISP <c>initget</c>: bit 2 refuses
        /// zero (<c>"Value must be nonzero."</c>), bit 4 refuses negative (<c>"Value must be positive."</c>), and both
        /// together (<c>6</c>) refuse zero or negative (<c>"Value must be positive and nonzero."</c>). At
        /// <c>" Specify second point:"</c> a refused pair clears the first point as AutoCAD 2021's <c>acedGetDist</c> and
        /// <c>acedGetAngle</c> do, so a following point starts a new pair while a valid number or Enter answers directly.
        /// </summary>
        internal int NumberFlags { get; private set; }

        /// <summary>Applies <c>initget</c> numeric refusal bits (2 = nonzero, 4 = non-negative) to this prompt (<see cref="NumberFlags"/>).</summary>
        internal CadPrompt RefusingNumbers(int flags)
        {
            NumberFlags = flags & 6;
            return this;
        }

        /// <summary>Refuses zero and negative values with "Value must be positive and nonzero." (<see cref="NumberFlags"/> = 6).</summary>
        internal CadPrompt PositiveOnly() => RefusingNumbers(6);

        /// <summary>
        /// AutoCAD 2021's refusal text when <paramref name="value"/> violates <paramref name="flags"/> (bit 2 = no zero,
        /// bit 4 = no negative), or null when accepted.
        /// </summary>
        internal static string NumberRefusal(int flags, double value)
        {
            bool zero = (flags & 2) != 0 && value == 0.0;
            bool negative = (flags & 4) != 0 && value < 0.0;

            if ((flags & 6) == 6)
            {
                return zero || negative ? CadTexts.Get("cmd.common.value-positive-nonzero") : null;
            }

            if (zero)
            {
                return CadTexts.Get("cmd.common.value-nonzero");
            }

            if (negative)
            {
                return CadTexts.Get("cmd.common.value-positive");
            }

            return null;
        }

        /// <summary>
        /// Builds the live preview shown while " Specify second point:" waits after a first point has been given at a
        /// two-point distance or angle prompt with no base point (such as SCALE or ROTATE Reference's Points option); null
        /// where the second point shows only its rubber band.
        /// </summary>
        internal Func<GeoPoint2, CadPreview> SecondPointPreview { get; private set; }

        /// <summary>Gives a two-point distance or angle prompt the preview its second point draws (<see cref="SecondPointPreview"/>).</summary>
        internal CadPrompt PreviewingSecondPoint(Func<GeoPoint2, CadPreview> make)
        {
            SecondPointPreview = make;
            return this;
        }

        /// <summary>Gets whether a point prompt accepts only 2D coordinates (x,y), refusing 3D x,y,z (as AutoCAD's LIMMIN, LIMMAX, SNAPBASE, SNAPUNIT, GRIDUNIT).</summary>
        internal bool IsPlanar { get; private set; }

        /// <summary>Restricts a point prompt to 2D coordinates (<see cref="IsPlanar"/>).</summary>
        internal CadPrompt Planar()
        {
            IsPlanar = true;
            return this;
        }

        /// <summary>Gets whether a point prompt enforces <c>LIMCHECK</c> (as AutoLISP <c>getpoint</c> and <c>getcorner</c> do without <c>initget</c> bit 8).</summary>
        internal bool ChecksLimits { get; private set; }

        /// <summary>Marks a point prompt as enforcing <c>LIMCHECK</c> (<see cref="ChecksLimits"/>).</summary>
        internal CadPrompt CheckingLimits()
        {
            ChecksLimits = true;
            return this;
        }

        /// <summary>Gets whether a distance prompt measures 3D Euclidean distance rather than 2D plan distance (as AutoLISP <c>getdist</c> does without <c>initget</c> bit 64).</summary>
        internal bool Measures3D { get; private set; }

        /// <summary>Gets the world Z coordinate of <see cref="BasePoint"/> for 3D point or distance prompts; null when unset.</summary>
        internal double? BasePointZ { get; private set; }

        /// <summary>Sets the world Z coordinate of <see cref="BasePoint"/> (<see cref="BasePointZ"/>).</summary>
        internal CadPrompt FromZ(double? basePointZ)
        {
            BasePointZ = basePointZ;
            return this;
        }

        /// <summary>Enables 3D distance measurement on a distance prompt (<see cref="Measures3D"/>), optionally from <paramref name="basePointZ"/>.</summary>
        internal CadPrompt In3D(double? basePointZ = null)
        {
            Measures3D = true;
            BasePointZ = basePointZ;
            return this;
        }

        /// <summary>
        /// Gets whether a distance prompt takes only a numeric value and refuses picked/typed points and entity selections
        /// with its refusal text (as AutoCAD 2021's <c>MLEADERALIGN</c> <c>Specify spacing</c> prompt refuses <c>0,0</c>
        /// and entity names with <c>Requires numeric value or option keyword.</c>).
        /// </summary>
        internal bool NumericOnly { get; private set; }

        /// <summary>Restricts a distance prompt to numeric values only (<see cref="NumericOnly"/>).</summary>
        internal CadPrompt WithoutPoints()
        {
            NumericOnly = true;
            return this;
        }

        /// <summary>Makes a number typed a distance from the last point (<see cref="FromLastPoint"/>).</summary>
        internal CadPrompt MeasuringFromLastPoint()
        {
            FromLastPoint = true;
            return this;
        }

        /// <summary>Gives the prompt the point its perpendicular and tangent snaps are drawn from (<see cref="SnapFrom"/>).</summary>
        internal CadPrompt SnappingFrom(GeoPoint2 point)
        {
            SnapFrom = point;
            return this;
        }

        /// <summary>
        /// Gets the text edited in place on the canvas where the prompt asks for one, as TEXTEDIT and MTEXT ask: the window shows
        /// its edit box or the MTEXT editor over the text and answers the prompt with the words when the edit ends, Enter with
        /// nothing where it is cancelled; a test answers it as any prompt for text. Null for every other prompt.
        /// </summary>
        public CadInPlaceEdit InPlace { get; private set; }

        /// <summary>
        /// Gets the block dragged with the cursor while the prompt waits, as INSERT drags it while it asks the insertion point,
        /// the scale and the rotation: the canvas draws the block's outlines where the cursor would place it. Null for every
        /// other prompt.
        /// </summary>
        public CadBlockDrag Drag { get; private set; }

        /// <summary>
        /// Gets the point the canvas marks with a cross while the prompt waits, as -ATTEDIT marks the attribute it is editing;
        /// null for none.
        /// </summary>
        public GeoPoint2? Mark { get; private set; }

        /// <summary>
        /// Gets the band an option of "Select objects:" draws while the prompt asks its next point: the box of Window, Crossing
        /// and BOX from its first corner, the line of Fence and the polygon of WPolygon and CPolygon through the points given,
        /// each to the cursor. Null for every other prompt.
        /// </summary>
        public CadSelectionBand Band { get; internal set; }

        // Whether the question is of a corner, where its kind says it (GetCorner, getcorner; GetPoint, getpoint); null where
        // only its words do.
        private bool? _corner;

        /// <summary>
        /// Gets whether the prompt asks the opposite corner of a box from its base point ("Specify opposite corner" or
        /// AutoLISP <c>getcorner</c>), drawing nothing of its own: the canvas then shows the rectangle the corners make, as
        /// AutoCAD does for ZOOM Window, <c>getcorner</c> and the windows of PLOT, and not a rubber band from the first corner.
        /// A prompt with a band, a preview or a dragged block draws its own. The kind of a question of code goes before its
        /// words: <c>getpoint</c> with "Corner of the wall" asks a point, not a corner.
        /// </summary>
        internal bool AsksCorner =>
            Kind == CadPromptKind.Point
            && BasePoint.HasValue
            && Band == null
            && Preview == null
            && Drag == null
            && (_corner ?? Message.IndexOf("corner", StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>Marks a point prompt with a base point as asking the opposite corner of a rectangle (<see cref="AsksCorner"/>).</summary>
        internal CadPrompt AsCorner()
        {
            _corner = true;
            return this;
        }

        /// <summary>Marks a point prompt as asking a point, whatever its words say (<see cref="AsksCorner"/>).</summary>
        internal CadPrompt AsPoint()
        {
            _corner = false;
            return this;
        }

        /// <summary>
        /// Gets the command that asks the prompt where another holds it: the command a tool runs, whose prompt the tool's
        /// command asks at PAUSE; null for the command running.
        /// </summary>
        internal CadCommand AskedFor { get; private set; }

        /// <summary>Marks the prompt as <paramref name="command"/>'s (<see cref="AskedFor"/>).</summary>
        internal CadPrompt For(CadCommand command)
        {
            AskedFor = command;
            return this;
        }

        /// <summary>
        /// Gets whether <c>initget</c> bit 32 requested a dashed rubber-band line or box for this prompt
        /// (<c>getpoint</c>, <c>getcorner</c>, <c>getdist</c>, <c>getangle</c>, <c>getorient</c>).
        /// </summary>
        internal bool DashedBand { get; private set; }

        /// <summary>Requests a dashed rubber-band line or box for this prompt (<see cref="DashedBand"/>).</summary>
        internal CadPrompt WithDashedBand()
        {
            DashedBand = true;
            return this;
        }

        /// <summary>Gives the prompt the band of a selection drawn through the points given so far (<see cref="Band"/>).</summary>
        internal CadPrompt Banding(CadSelectionBandKind kind, IEnumerable<GeoPoint2> points)
        {
            Band = new CadSelectionBand(kind, new List<GeoPoint2>(points));
            return this;
        }

        /// <summary>
        /// Gets whether the prompt follows the cursor, as REVCLOUD's Freehand follows the crosshairs: the canvas answers it with
        /// each point the cursor moves to, and the history keeps none of those answers. False for every other prompt.
        /// </summary>
        public bool Tracks { get; private set; }

        /// <summary>
        /// Gets what the canvas draws under the cursor while the prompt waits, as AutoCAD 2021 drags the object about to be
        /// made: the rectangle RECTANG would make with the cursor as its other corner, the circle CIRCLE would make with the
        /// cursor on it, the copies ROTATE would turn by a reference. Null where the prompt draws no more than its rubber band.
        /// </summary>
        public CadPreview Preview { get; private set; }

        /// <summary>Gives the prompt what it draws under the cursor (<see cref="Preview"/>).</summary>
        internal CadPrompt Previewing(CadPreview preview)
        {
            if (preview.IsOff)
            {
                return this;
            }

            Preview = preview;
            preview.Prompt = this;
            return this;
        }

        /// <summary>
        /// Gets whether the prompt, one for a point, takes a distance typed too, as OFFSET's "Specify offset distance" takes a
        /// distance or the first of two points: Recent Input then keeps the distances typed and offers the distances, as AutoCAD
        /// 2021 does there, and not the points.
        /// </summary>
        internal bool TakesDistance { get; private set; }

        /// <summary>Makes the prompt one that takes a distance typed beside a point (<see cref="TakesDistance"/>).</summary>
        internal CadPrompt TakingDistance()
        {
            TakesDistance = true;
            return this;
        }

        /// <summary>Makes the prompt one the cursor's moves answer (<see cref="Tracks"/>).</summary>
        internal CadPrompt Tracking()
        {
            Tracks = true;
            return this;
        }

        /// <summary>Gives the prompt a block dragged with the cursor (<see cref="Drag"/>).</summary>
        internal CadPrompt Dragging(CadBlockDrag drag)
        {
            Drag = drag;
            return this;
        }

        /// <summary>Gives the prompt a point marked on the canvas (<see cref="Mark"/>).</summary>
        internal CadPrompt Marking(GeoPoint2 point)
        {
            Mark = point;
            return this;
        }

        /// <summary>
        /// Gets whether the angle asked is an amount turned, as ROTATE's rotation angle, the included angle of an arc and the
        /// rotation of INSERT are, and not a direction: an angle typed is then turned the way ANGDIR counts and ANGBASE is left
        /// out of it, and a point picked gives its direction counted from ANGBASE, as AutoCAD's own prompts do. With ANGBASE at
        /// north and ANGDIR clockwise, 30 typed at ROTATE turns the objects 30 degrees clockwise, where 30 typed for the
        /// rotation of a text sets it along the direction 60 degrees counter-clockwise from east. False for a prompt that asks
        /// a direction, and for every prompt that asks no angle.
        /// </summary>
        public bool AsksTurn { get; private set; }

        /// <summary>
        /// Gets whether the angle asked is taken as typed, counter-clockwise, whatever ANGBASE and ANGDIR are, as the obliquing
        /// angle of a text style and the direction -UNITS asks for angle nought are. False for every other prompt.
        /// </summary>
        public bool AsksPlainAngle { get; private set; }

        /// <summary>Makes the angle asked an amount turned (<see cref="AsksTurn"/>).</summary>
        internal CadPrompt Turning()
        {
            AsksTurn = true;
            return this;
        }

        /// <summary>Makes the angle asked one taken as typed (<see cref="AsksPlainAngle"/>).</summary>
        internal CadPrompt Plain()
        {
            AsksPlainAngle = true;
            return this;
        }

        /// <summary>
        /// Gets whether an angle prompt still parses typed angles using ANGBASE and ANGDIR but reports its normalized result
        /// counter-clockwise from east (as AutoLISP <c>getorient</c> does).
        /// </summary>
        internal bool MeasuresFromEast { get; private set; }

        /// <summary>Reports the measured angle counter-clockwise from east while keeping ANGBASE/ANGDIR on typed input (<see cref="MeasuresFromEast"/>).</summary>
        internal CadPrompt FromEast()
        {
            MeasuresFromEast = true;
            return this;
        }

        /// <summary>
        /// The words written for a typed answer the prompt cannot take, where they are not those of its kind: SETVAR's
        /// "Requires an integer between 0 and 7." for GRIDSTYLE, "Invalid 2D point." for SNAPUNIT, or empty where the
        /// prompt re-asks with no message (as AutoCAD 2021's DIM location prompt); null for its kind's.
        /// </summary>
        internal string Refusal { get; private set; }

        /// <summary>
        /// Gets whether a refusal says ", or option keyword." though the prompt lists none: a tool's keywords written in its
        /// own words, hidden or disabled.
        /// </summary>
        internal bool SaysKeywords { get; private set; }

        /// <summary>Says that the question has keywords, whatever the prompt lists (<see cref="SaysKeywords"/>).</summary>
        internal CadPrompt SayingKeywords()
        {
            SaysKeywords = true;
            return this;
        }

        /// <summary>Whether a pick on nothing asks again without "Nothing selected.", as AutoCAD 2021's MLEDIT asks.</summary>
        internal bool QuietMiss { get; private set; }

        /// <summary>Makes a pick on nothing ask again without a word (<see cref="QuietMiss"/>).</summary>
        internal CadPrompt MissingQuietly()
        {
            QuietMiss = true;
            return this;
        }

        /// <summary>
        /// Whether an entity is eligible for this selection prompt, or null when the prompt accepts every entity. Used by
        /// canvas selection preview so objects filtered out by the command do not highlight, and when
        /// <see cref="FiltersSelection"/> is true also excludes non-matching unlocked entities during selection gathering.
        /// </summary>
        internal Func<DxfEntity, bool> EntityFilter { get; private set; }

        /// <summary>
        /// Whether <see cref="EntityFilter"/> also filters objects gathered by a selection prompt (counting only matching
        /// unlocked objects in "N found", as AutoCAD 2021's <c>DIMBREAK Multiple</c> does), rather than restricting canvas
        /// selection preview alone.
        /// </summary>
        internal bool FiltersSelection { get; private set; }

        /// <summary>
        /// Restricts selection preview to entities accepted by <paramref name="filter"/> (<see cref="EntityFilter"/>), and
        /// when <paramref name="gather"/> is true also excludes non-matching unlocked entities when gathering the selection.
        /// </summary>
        internal CadPrompt Filtering(Func<DxfEntity, bool> filter, bool gather = false)
        {
            EntityFilter = filter;
            FiltersSelection = gather && filter != null;
            return this;
        }

        /// <summary>
        /// What a "Select objects:" does right after it writes "2 found", given the handles it found: a command says the objects
        /// on a locked layer there, "1 was on a locked layer.", as AutoCAD 2021 says them, and not after the last prompt; null
        /// for none.
        /// </summary>
        internal Action<IReadOnlyList<string>> AfterFound { get; private set; }

        /// <summary>
        /// Gets whether the objects on a locked layer leave the set as they are picked, as AutoCAD 2021's ERASE takes a locked
        /// line out of it: the next pick says "1 found, 1 total". SELECT keeps them.
        /// </summary>
        internal bool LeavesOutLocked { get; private set; }

        /// <summary>Takes the objects on a locked layer out of the set as they are picked (<see cref="LeavesOutLocked"/>).</summary>
        internal CadPrompt LeavingOutLocked()
        {
            LeavesOutLocked = true;
            return this;
        }

        /// <summary>Gives a selection what it does right after it says how many objects it found (<see cref="AfterFound"/>).</summary>
        internal CadPrompt WhenFound(Action<IReadOnlyList<string>> after)
        {
            AfterFound = after;
            return this;
        }

        /// <summary>
        /// Filters objects found at "Select objects:" before they are added to the selection, returning the handles to keep
        /// while reporting any excluded objects right after "N found" (as EXPLODE rejects non-explodable objects immediately).
        /// </summary>
        internal Func<List<string>, List<string>> FilterFound { get; private set; }

        /// <summary>Gives a selection a filter that drops and reports unaccepted objects right after "N found" (<see cref="FilterFound"/>).</summary>
        internal CadPrompt FilteringFound(Func<List<string>, List<string>> filter)
        {
            FilterFound = filter;
            return this;
        }

        /// <summary>
        /// Whether this selection prompt is removing members from a group (-GROUP Remove / GROUPEDIT Remove), writing
        /// <c>"N found, M removed"</c> or <c>"N found, unable to remove"</c> (with remaining <c>", K total"</c> from the
        /// second pick onward) as AutoCAD 2021 does.
        /// </summary>
        internal bool RemovesFromGroup { get; private set; }

        /// <summary>
        /// Existing member handles of the target group for <c>-GROUP Add/Remove</c> and <c>GROUPEDIT Add/Remove</c>:
        /// used to report existing members as duplicates immediately when adding and to report remaining member totals
        /// on subsequent picks when adding or removing, matching AutoCAD 2021.
        /// </summary>
        internal ISet<string> GroupMembers { get; private set; }

        /// <summary>Marks a selection prompt as adding members to a group whose existing handles are <paramref name="members"/> (<see cref="GroupMembers"/>).</summary>
        internal CadPrompt AddingToGroup(ISet<string> members)
        {
            GroupMembers = members;
            return this;
        }

        /// <summary>Formats pick counts as AutoCAD 2021's group-member removal prompt (<see cref="RemovesFromGroup"/>).</summary>
        internal CadPrompt RemovingFromGroup(ISet<string> members = null)
        {
            RemovesFromGroup = true;
            GroupMembers = members;
            return this;
        }

        /// <summary>
        /// Whether a point fed on empty space at "Select objects:" starts an implied selection box (as STRETCH opens its
        /// crossing/window box from a missed pick even without canvas drag handling).
        /// </summary>
        internal bool OpensWindowOnMiss { get; private set; }

        /// <summary>Starts an implied selection box when a point fed on empty space hits no object (<see cref="OpensWindowOnMiss"/>).</summary>
        internal CadPrompt OpeningWindowOnMiss()
        {
            OpensWindowOnMiss = true;
            return this;
        }

        /// <summary>Whether the first object, pick or set taken ends the selection, as EXPLODE's from a routine.</summary>
        internal bool OneSelection { get; private set; }

        /// <summary>Ends the selection with what is taken first (<see cref="OneSelection"/>).</summary>
        internal CadPrompt TakingOne()
        {
            OneSelection = true;
            return this;
        }

        /// <summary>
        /// Whether "Select objects:" takes objects alone: in the Block Editor neither ALL nor a click takes a parameter or
        /// an action, as at BVHIDE's and BVSHOW's.
        /// </summary>
        internal bool ObjectsOnly { get; private set; }

        /// <summary>Leaves the Block Editor's parameters and actions out of "Select objects:" (<see cref="ObjectsOnly"/>).</summary>
        internal CadPrompt TakingObjectsOnly()
        {
            ObjectsOnly = true;
            return this;
        }

        /// <summary>
        /// Whether a point fed on empty space at a prompt for one object is the first point of a fence, as AutoCAD 2021's TRIM
        /// and EXTEND in Quick mode take it: "Select object to trim ...:" then a click on nothing asks "Specify next fence
        /// point or [Undo]:", and a path dragged on nothing (<see cref="CadCommandSession.FeedPath"/>) is a fence at once.
        /// </summary>
        internal bool StartsFenceOnMiss { get; private set; }

        /// <summary>Makes a point on empty space the first point of a fence (<see cref="StartsFenceOnMiss"/>).</summary>
        internal CadPrompt StartingFenceOnMiss()
        {
            StartsFenceOnMiss = true;
            return this;
        }

        /// <summary>
        /// Whether a point fed at this prompt for text is an answer of its own, as AutoCAD 2021's TEXT takes a click while a
        /// line is typed: the next line starts at the point clicked.
        /// </summary>
        internal bool TakesPointAtText { get; private set; }

        /// <summary>Makes a point fed at the prompt for text an answer (<see cref="TakesPointAtText"/>).</summary>
        internal CadPrompt TakingPointAtText()
        {
            TakesPointAtText = true;
            return this;
        }

        /// <summary>Whether "Select objects:" omits the Group option, as AutoCAD 2021's STRETCH does.</summary>
        internal bool NoGroup { get; private set; }

        /// <summary>Omits the Group option from "Select objects:" (<see cref="NoGroup"/>).</summary>
        internal CadPrompt WithoutGroup()
        {
            NoGroup = true;
            return this;
        }

        /// <summary>The words written for a pick on nothing where they are not "Nothing selected.": CAL's "No object picked."; null for the usual.</summary>
        internal string MissText { get; private set; }

        /// <summary>Gives a pick on nothing its own words (<see cref="MissText"/>).</summary>
        internal CadPrompt MissingWith(string words)
        {
            MissText = words;
            return this;
        }

        /// <summary>Gives the prompt its own words for a typed answer it cannot take (<see cref="Refusal"/>).</summary>
        internal CadPrompt Refusing(string words)
        {
            Refusal = words;
            return this;
        }

        /// <summary>
        /// Whether Enter, Space or a right-click with nothing typed is refused where the prompt has no default to take, keyword or value, and the
        /// prompt is asked again, with the words a text it cannot take gets ("Invalid point." at ROTATE's base point), as
        /// AutoCAD 2021 asks the required points and names of its commands: Esc alone ends the command there.
        /// </summary>
        internal bool RefusesEmpty { get; private set; }

        /// <summary>
        /// Gets whether Enter is refused though a default is written, as AutoCAD 2021 refuses it at a jig's prompt without
        /// <c>NullResponseAccepted</c>: "Point &lt;(3,4,0)&gt;:" says "Invalid 2D point." to Enter.
        /// </summary>
        internal bool RefusesEnter { get; private set; }

        /// <summary>Has Enter refused whatever default the prompt writes (<see cref="RefusesEnter"/>).</summary>
        internal CadPrompt RefusingEnter()
        {
            RefusesEnter = true;
            return RefusingEmpty();
        }

        /// <summary>Makes Enter at the prompt a refusal where it has no default to take (<see cref="RefusesEmpty"/>).</summary>
        internal CadPrompt RefusingEmpty()
        {
            RefusesEmpty = true;
            return this;
        }

        /// <summary>
        /// Gets whether text typed at the prompt is taken as typed whatever TEXTEVAL says, a "(" or "!" at its start included: the
        /// text edited in place and the lines of TEXT typed on the screen, as AutoCAD 2021 takes them. The text of -TEXT and -MTEXT, and
        /// that of TEXT run by a script, by AutoLISP or fed by a program's answers (Remote, FeedForProgram), is not taken literally by this flag.
        /// </summary>
        internal bool TakesTextLiterally { get; private set; }

        /// <summary>Makes the prompt take text as typed whatever TEXTEVAL says (<see cref="TakesTextLiterally"/>).</summary>
        internal CadPrompt TakingTextLiterally()
        {
            TakesTextLiterally = true;
            return this;
        }

        /// <summary>
        /// The words AutoCAD lists after "Expects a point or" when a prompt for one object is answered with text that is no
        /// point: "Last/Fence/DElta/Percent/Total" at LENGTHEN's; null for the prompts that say "Expects a single object." (DIVIDE,
        /// DIMRADIUS, DIMLINEAR's Select object and most of the rest).
        /// </summary>
        internal string Expected { get; private set; }

        /// <summary>Gives a prompt for one object the options AutoCAD lists when it refuses text (<see cref="Expected"/>).</summary>
        internal CadPrompt Expecting(string options)
        {
            Expected = options;
            return this;
        }

        /// <summary>
        /// Gets whether a number typed at this prompt for one object is taken as a text answer that the command refuses with
        /// "*Invalid*" and ends on, as AutoCAD 2021's MEASURE and DIVIDE do, rather than refused with "*Invalid selection*" and
        /// asked again.
        /// </summary>
        internal bool EndsOnNumber { get; private set; }

        /// <summary>Makes a number typed at a prompt for one object a text answer (<see cref="EndsOnNumber"/>).</summary>
        internal CadPrompt EndingOnNumber()
        {
            EndsOnNumber = true;
            return this;
        }

        // Keywords taken but not shown, as a grip edit takes MOVE or MO at its STRETCH prompt.
        private IReadOnlyList<string> _hidden = Array.Empty<string>();

        /// <summary>Gets whether the prompt has any shown or hidden keywords.</summary>
        internal bool HasAnyKeywords => Keywords.Count > 0 || _hidden.Count > 0;

        /// <summary>Gives the prompt keywords it takes without showing them in its brackets, as AutoCAD's grip modes take MOVE or MO.</summary>
        internal CadPrompt Hiding(params string[] keywords)
        {
            _hidden = keywords;
            return this;
        }

        // A message and the "or" after it, made once for each message: the text is asked for at every line written.
        private static readonly ConditionalWeakTable<string, string> OrSaid =
            new ConditionalWeakTable<string, string>();

        private static readonly ConditionalWeakTable<string, string>.CreateValueCallback Or = message =>
            CadTexts.Lasting(CadTexts.Join(CadTexts.Join(message, " "), CadTexts.Get("cmd.common.or")));

        /// <summary>
        /// Gets the whole text the command line shows: <c>Specify base point or [Displacement] &lt;Displacement&gt;:</c>; after
        /// "&gt;&gt;" for a command run inside another, as 'ZOOM's <c>&gt;&gt;Specify first corner:</c>.
        /// </summary>
        public string Text
        {
            get
            {
                CadTexts.Recall(_words);
                CadTexts.Recall(_laterWords);

                // Put together by CadTexts.Join, so that a message of the language files keeps saying where it came from.
                string lead = _transparent ? ">>" : string.Empty;

                // The message of AutoLISP's get functions is shown as the routine wrote it, with no keywords, default or colon added.
                if (_raw)
                {
                    return CadTexts.Join(lead, Message);
                }

                if (Following)
                {
                    return CadTexts.Join(lead, _laterMessage, ":");
                }

                // What follows the message: the keywords, the default and the colon, which no language changes.
                var text = new StringBuilder();

                // The message, and after it the "or" before the keywords, the one word here a language changes.
                string said = Message;

                if (Keywords.Count > 0)
                {
                    bool noOr = Kind == CadPromptKind.Keyword || _noOr;
                    bool saysOr = !noOr && (_breaksBeforeKeywords || !_keywordsTight);

                    if (saysOr)
                    {
                        said = OrSaid.GetValue(Message ?? string.Empty, Or);
                    }

                    string prefix = _breaksBeforeKeywords
                        ? (saysOr && _breakKeepsSpace ? "\n [" : "\n[")
                        : (_keywordsTight && !saysOr ? "[" : " [");
                    text.Append(prefix)
                        .Append(string.Join("/", Keywords))
                        .Append(_note)
                        .Append(']')
                        .Append(_afterKeywords);
                }

                if (string.IsNullOrEmpty(Default) && _showsEmptyDefault)
                {
                    text.Append(" <>");
                }
                else if (!string.IsNullOrEmpty(Default))
                {
                    if (_defaultAfterColon)
                    {
                        return CadTexts.Join(lead, said, text.Append(": <").Append(Default).Append('>').ToString());
                    }

                    text.Append(_defaultTight ? "<" : " <").Append(Default).Append('>');
                }

                if (!_noColon)
                {
                    text.Append(_spaceBeforeColon ? " :" : ":");
                }

                return Put(lead, said, text.ToString());
            }
        }

        // The last text put together, given again while its parts stay: it is asked for at every line written, and each
        // new string of the language files is one more to remember the source of.
        private string _lastSaid,
            _lastTail,
            _lastText,
            _lastLead;

        private string Put(string lead, string said, string tail)
        {
            if (
                !ReferenceEquals(said, _lastSaid)
                || !ReferenceEquals(lead, _lastLead)
                || !string.Equals(tail, _lastTail, StringComparison.Ordinal)
            )
            {
                _lastText = CadTexts.Join(lead, said, tail);
                _lastWords = CadTexts.SourceOf(_lastText);
                _lastSaid = said;
                _lastLead = lead;
                _lastTail = tail;
            }

            CadTexts.Recall(_lastWords);
            return _lastText;
        }

        // Whether the message is the whole text, as a get function of AutoLISP shows it, and whether a space is part of the answer.
        private bool _raw;
        private bool _takesSpaces;
        private bool _keepsSpacesWhenTyped;
        private bool _keepsWhitespaceOnly;

        /// <summary>
        /// Gets whether a space typed is part of the answer: true only for a prompt for text (<see cref="CadPromptKind.String"/>, or
        /// keywords or a text) that was made one that takes spaces (<see cref="AllowingSpaces"/>), as AutoCAD's TEXT and -MTEXT do, or as AutoLISP's
        /// <c>getstring</c> does with its first argument. False for every other prompt, a name or a file name among them:
        /// a space ends the answer as Enter does and the rest of the line is the next input. The window types a space only where
        /// this is true and takes Space as Enter elsewhere, and a script ends the word at a space there.
        /// </summary>
        public bool TakesSpaces =>
            (Kind == CadPromptKind.String || (Kind == CadPromptKind.Keyword && AcceptsText)) && _takesSpaces;

        /// <summary>
        /// Gets whether a space ends the answer even when typed on the command line (as opposed to in a script): true for raw
        /// prompts made with <see cref="AsRaw"/> and <c>endsAtSpace: true</c> (<c>getstring</c> without its first argument,
        /// <c>getint</c>/<c>getreal</c>), excluding <c>grread</c> which reads every key directly.
        /// </summary>
        internal bool EndsAtSpaceWhenTyped => (_raw && !_takesSpaces && !ReadsInput) || _endsAtSpace;

        private bool _endsAtSpace;

        /// <summary>Makes a space end a text typed on the command line, as a tool's <c>GetString</c> with no <c>AllowSpaces</c> does.</summary>
        internal CadPrompt EndingAtSpace()
        {
            _endsAtSpace = true;
            return this;
        }

        /// <summary>
        /// Gets whether typed input on the command line keeps the rest of the line whole (with spaces) at this prompt while
        /// scripts still split at spaces: true for non-raw <see cref="CadPromptKind.String"/> prompts and for keyword-or-text
        /// prompts marked with <see cref="KeepingSpacesWhenTyped"/> (such as the block-name prompts of <c>-INSERT</c>,
        /// <c>-BLOCK</c>, <c>-BEDIT</c>, <c>MINSERT</c> and <c>LEADER</c>'s Block option).
        /// </summary>
        internal bool KeepsSpacesWhenTyped =>
            (Kind == CadPromptKind.String && !EndsAtSpaceWhenTyped)
            || (Kind == CadPromptKind.Keyword && AcceptsText && _keepsSpacesWhenTyped);

        /// <summary>
        /// Makes a keyword-or-text prompt keep spaces when typed on the command line (<see cref="KeepsSpacesWhenTyped"/>),
        /// following AutoCAD 2021's typed name-prompt rule while scripts still split at spaces.
        /// </summary>
        internal CadPrompt KeepingSpacesWhenTyped()
        {
            _keepsSpacesWhenTyped = true;
            return this;
        }

        /// <summary>
        /// Gets whether a whitespace-only line (such as a single space <c>" "</c> at AutoCAD 2021's dimension text override
        /// prompt to suppress dimension text) is passed as literal text instead of acting as Enter.
        /// </summary>
        internal bool KeepsWhitespaceOnly => _keepsWhitespaceOnly;

        /// <summary>Preserves whitespace-only input instead of converting it to Enter (<see cref="KeepsWhitespaceOnly"/>).</summary>
        internal CadPrompt KeepingWhitespaceOnly()
        {
            _keepsWhitespaceOnly = true;
            return this;
        }

        /// <summary>
        /// Makes the prompt for text one where a space is part of the answer (<see cref="TakesSpaces"/>), as AutoCAD's own prompt
        /// for a line of text does; a prompt made with <see cref="ForString"/> ends at a space until this is called.
        /// </summary>
        /// <returns>The prompt.</returns>
        public CadPrompt AllowingSpaces()
        {
            _takesSpaces = true;
            return this;
        }

        /// <summary>
        /// Shows the message as it is, as AutoLISP's get functions do: <c>Pick: </c> is the whole text, and what is typed is
        /// echoed straight after it (<see cref="Echo"/>). Where <paramref name="endsAtSpace"/> is true a space ends the
        /// answer (<see cref="TakesSpaces"/>), else it is part of it.
        /// </summary>
        internal CadPrompt AsRaw(bool endsAtSpace = false)
        {
            _raw = true;
            _takesSpaces = !endsAtSpace;
            return this;
        }

        /// <summary>The line the history gets for an answer typed or a key pressed at this prompt: the text, a space, and the answer; a raw message has no space added.</summary>
        internal string Echo(string typed) =>
            Unwritten ? typed
            : _raw ? CadTexts.Join(Text, typed)
            : CadTexts.Join(Text, " ", typed);

        /// <summary>
        /// Whether the prompt is not written: a prompt a routine's <c>command</c> waits at with CMDECHO 0 shows no words, so the
        /// answer is echoed alone, as AutoCAD writes the <c>5,5</c> typed at a <c>PAUSE</c> with nothing before it.
        /// </summary>
        internal bool Unwritten { get; private set; }

        /// <summary>Makes the prompt one that is not written (<see cref="Unwritten"/>).</summary>
        internal CadPrompt WithoutWords()
        {
            Unwritten = true;
            return this;
        }

        /// <summary>Whether the answer to the prompt is left out of the history, as AutoCAD's pick-point button of Properties leaves it: the prompt shows on the command line and the point picked writes no line.</summary>
        internal bool WithoutHistoryLine { get; private set; }

        /// <summary>Makes the prompt one whose answer is not written (<see cref="WithoutHistoryLine"/>).</summary>
        internal CadPrompt WithoutHistory()
        {
            WithoutHistoryLine = true;
            return this;
        }

        /// <summary>Makes the prompt take any text where it is not a point or a number, as <c>(initget 128)</c> does.</summary>
        internal CadPrompt AcceptingText()
        {
            AcceptsText = true;
            return this;
        }

        // Words written after the last keyword inside the brackets, as AutoCAD writes REFCLOSE's "[Save/Discard reference changes]".
        private string _note = string.Empty;

        /// <summary>Writes words after the last keyword inside the brackets, as AutoCAD writes REFCLOSE's "[Save/Discard reference changes]".</summary>
        internal CadPrompt WithKeywordNote(string note)
        {
            _note = note ?? string.Empty;
            return this;
        }

        // Words written after the brackets of the keywords, as AutoCAD writes -PLOT's "Enter plot style table name or [?] (enter . for none) <>:".
        private string _afterKeywords = string.Empty;

        /// <summary>Writes words after the brackets of the keywords, as AutoCAD writes -PLOT's "or [?] (enter . for none)"; they carry their own leading space.</summary>
        internal CadPrompt WithWordsAfterKeywords(string words)
        {
            _afterKeywords = words ?? string.Empty;
            return this;
        }

        // Whether the keywords follow the message with no "or", as AutoCAD writes TEXTALIGN's "Select text objects to align [alIgnment/Options]:".
        private bool _noOr;

        /// <summary>Makes the prompt's keywords follow its message with no "or", as AutoCAD writes TEXTALIGN's.</summary>
        internal CadPrompt WithoutOr()
        {
            _noOr = true;
            return this;
        }

        // Whether the text ends without a colon, as AutoCAD's "of" of a point filter.
        private bool _noColon;

        /// <summary>Makes the prompt's text end without a colon, as AutoCAD writes "of" after ".X".</summary>
        internal CadPrompt WithoutColon()
        {
            _noColon = true;
            return this;
        }

        // Whether the keywords start a line of their own, as AutoCAD 2021 breaks the line before the brackets of a prompt too long
        // for one: "Specify dimension line location or" and then "[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:".
        private bool _breaksBeforeKeywords;

        /// <summary>
        /// Breaks the line before the keywords, as AutoCAD 2021 writes DIMLINEAR's "Specify dimension line location or" and
        /// "[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:" on two lines, in its history and its transcript alike; the command
        /// line shows the last line as the live prompt.
        /// </summary>
        internal CadPrompt BreakingBeforeKeywords()
        {
            _breaksBeforeKeywords = true;
            return this;
        }

        // Whether the broken line starts with the space the line was wrapped at, as AutoCAD writes TRIM's and EXTEND's second line.
        private bool _breakKeepsSpace;

        /// <summary>
        /// Breaks the line before the keywords and starts the next one with the space it was wrapped at, as AutoCAD 2021 writes
        /// TRIM's "Select object to trim or shift-select to extend or" and " [cuTting edges/Crossing/mOde/Project/eRase]:".
        /// </summary>
        internal CadPrompt WrappingBeforeKeywords()
        {
            _breaksBeforeKeywords = true;
            _breakKeepsSpace = true;
            return this;
        }

        // Whether a space stands before the colon, as AutoCAD writes -LAYER's "New color [Truecolor/COlorbook] :".
        private bool _spaceBeforeColon;

        /// <summary>Puts a space before the prompt's colon, as AutoCAD writes -LAYER's "New color [Truecolor/COlorbook] :".</summary>
        internal CadPrompt WithSpaceBeforeColon()
        {
            _spaceBeforeColon = true;
            return this;
        }

        // Whether an empty default is written as "<>", as AutoCAD writes "Enter a page setup name <>:" before one is chosen.
        private bool _showsEmptyDefault;

        /// <summary>
        /// Writes "&lt;&gt;" where the prompt has no default, as AutoCAD 2021 writes -PLOT's "Enter a page setup name &lt;&gt;:", "Enter view
        /// name &lt;&gt;:" and "Enter plot style table name or [?] (enter . for none) &lt;&gt;:" while nothing is chosen: Enter takes nothing.
        /// </summary>
        internal CadPrompt ShowingEmptyDefault()
        {
            _showsEmptyDefault = true;
            return this;
        }

        // Whether the brackets follow the message with no space, as AutoCAD writes "Save current UCS with named views?[Yes/No]<Yes>:".
        private bool _keywordsTight;

        /// <summary>Writes the brackets straight after the message with no space, as AutoCAD writes "Save current UCS with named views?[Yes/No]&lt;Yes&gt;:".</summary>
        internal CadPrompt WithKeywordsTight()
        {
            _keywordsTight = true;
            return this;
        }

        // Whether the default follows the brackets with no space, as AutoCAD writes ARRAYRECT's "[...Levels/eXit]<eXit>:".
        private bool _defaultTight;

        /// <summary>Writes the default straight after the brackets, as AutoCAD writes the "&lt;eXit&gt;" of an array's "Select grip to edit array".</summary>
        internal CadPrompt WithDefaultTight()
        {
            _defaultTight = true;
            return this;
        }

        // Whether the default follows the colon, ending the text with no colon of its own.
        private bool _defaultAfterColon;

        /// <summary>Puts the prompt's default after its colon, as AutoCAD writes MLEADERCOLLECT's "Specify wrap width or [Number]: &lt;0.000000&gt;".</summary>
        internal CadPrompt WithDefaultAfterColon()
        {
            _defaultAfterColon = true;
            return this;
        }

        // Whether the prompt is a transparent command's, written after ">>".
        private bool _transparent;

        /// <summary>Makes the prompt's text start with "&gt;&gt;", as AutoCAD writes the prompts of 'PAN and 'ZOOM.</summary>
        internal CadPrompt Transparently()
        {
            _transparent = true;
            return this;
        }

        /// <summary>Asks for a point.</summary>
        /// <param name="message">The message: "Specify base point".</param>
        /// <param name="basePoint">The point a rubber band is drawn from; null for none.</param>
        /// <param name="keywords">The keywords offered; null for none.</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <param name="acceptsText">Whether text that is neither a point nor a keyword is taken as an answer of text, as ZOOM takes 2X.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForPoint(
            string message,
            GeoPoint2? basePoint = null,
            IReadOnlyList<string> keywords = null,
            string defaultValue = null,
            bool acceptsText = false
        ) =>
            new CadPrompt(CadPromptKind.Point, message, keywords, defaultValue, basePoint)
            {
                AcceptsText = acceptsText,
            };

        /// <summary>Asks for a distance.</summary>
        /// <param name="message">The message: "Specify radius of circle".</param>
        /// <param name="basePoint">The point a picked point's distance is measured from; null for none.</param>
        /// <param name="keywords">The keywords offered; null for none.</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForDistance(
            string message,
            GeoPoint2? basePoint = null,
            IReadOnlyList<string> keywords = null,
            string defaultValue = null
        ) => new CadPrompt(CadPromptKind.Distance, message, keywords, defaultValue, basePoint);

        /// <summary>Asks for an angle.</summary>
        /// <param name="message">The message: "Specify rotation angle".</param>
        /// <param name="basePoint">The point a picked point's direction is measured from; null for none.</param>
        /// <param name="keywords">The keywords offered; null for none.</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForAngle(
            string message,
            GeoPoint2? basePoint = null,
            IReadOnlyList<string> keywords = null,
            string defaultValue = null
        ) => new CadPrompt(CadPromptKind.Angle, message, keywords, defaultValue, basePoint);

        /// <summary>Asks for objects until Enter: "Select objects:".</summary>
        /// <param name="message">The message; "Select objects" where null.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForSelection(string message = null) =>
            new CadPrompt(
                CadPromptKind.Selection,
                message ?? CadTexts.Get("cmd.common.select-objects"),
                null,
                null,
                null
            );

        /// <summary>Asks "Select objects or [Name/Description]:", as GROUP asks: objects until Enter, or a keyword; a default is only shown, as TRIM's "Select objects or [mOde] &lt;select all&gt;:" shows it, since Enter ends a selection.</summary>
        internal static CadPrompt ForSelection(
            string message,
            IReadOnlyList<string> keywords,
            string defaultValue = null
        ) => new CadPrompt(CadPromptKind.Selection, message, keywords, defaultValue, null);

        // The words a selection prompt is asked with once something is selected, and what tells the prompt that something is.
        private string _laterMessage;
        private Func<bool> _gathering;

        /// <summary>
        /// Gives a selection prompt the words AutoCAD asks it with after the first pick: JOIN's "Select source object or multiple
        /// objects to join at once:" becomes "Select objects to join:", and TRIM's and EXTEND's "Select objects or [mOde]
        /// &lt;select all&gt;:" becomes "Select objects:", with no keywords and no default. The prompt is shown so for as long as
        /// the objects picked so far are gathered, and as before when none is (Undo or Remove took them all back).
        /// </summary>
        /// <param name="message">The message of the following rounds, without a colon.</param>
        /// <returns>The prompt.</returns>
        internal CadPrompt ThenAsking(string message)
        {
            _laterMessage = message;
            _laterWords = CadTexts.SourceOf(message);
            return this;
        }

        /// <summary>Tells a prompt of <see cref="ThenAsking"/> whether objects are gathered, which the command line it is shown on knows.</summary>
        /// <param name="any">Whether any object is gathered.</param>
        internal void WatchGathering(Func<bool> any) => _gathering = any;

        /// <summary>
        /// Gets whether Esc at the prompt does not end the command but gives it an answer that <see cref="CadInput.IsEscape"/> says is
        /// one, as AutoCAD's -LAYER takes Esc at any prompt after its option: "*Cancel*" is written and the option prompt asked again.
        /// </summary>
        internal bool ReturnsOnEscape { get; private set; }

        /// <summary>Gets the run of the tool's plain code (<see cref="CadCodeRun"/>) the prompt is of; null for any other prompt.</summary>
        internal CadCodeRun CodeRun { get; private set; }

        /// <summary>Gets whether a tool's plain code asks the prompt, which an end from outside does not stop at.</summary>
        internal bool IsAskedByCode => CodeRun != null && !IsWaiting;

        /// <summary>Gets whether the prompt is that of code at work on the window's thread, which takes nothing until the code goes on.</summary>
        internal bool IsCodeAtWork => IsWaiting && CodeRun != null && CodeRun.IsInLoop;

        /// <summary>
        /// Gets the question of a program the prompt asks by itself, as a tool's GetSelection does; null for a command's own
        /// prompt, and for those of AutoLISP, which the command line keeps beside them.
        /// </summary>
        internal Lisp.LispAsk Choosing { get; private set; }

        /// <summary>Gives the prompt the question of a program (<see cref="Choosing"/>).</summary>
        /// <param name="ask">The question.</param>
        /// <returns>The prompt.</returns>
        internal CadPrompt ChoosingBy(Lisp.LispAsk ask)
        {
            Choosing = ask;
            return this;
        }

        /// <summary>Marks the prompt as one of a tool's code.</summary>
        /// <param name="run">The run.</param>
        /// <returns>The prompt.</returns>
        internal CadPrompt AskedByCode(CadCodeRun run)
        {
            CodeRun = run;
            return this;
        }

        /// <summary>Makes Esc at the prompt an answer the command goes on from (<see cref="ReturnsOnEscape"/>).</summary>
        /// <returns>The prompt.</returns>
        internal CadPrompt ReturningOnEscape()
        {
            ReturnsOnEscape = true;
            return this;
        }

        /// <summary>Gets whether an entity prompt on a paper-space layout also picks model-space entities seen through viewports (for trans-spatial dimensions).</summary>
        internal bool PicksThroughViewports { get; private set; }

        /// <summary>Allows an entity prompt on a paper-space layout to pick model-space entities through viewports.</summary>
        internal CadPrompt ThroughViewports()
        {
            PicksThroughViewports = true;
            return this;
        }

        /// <summary>The objects an entity prompt's pick passes over for another under the same point; null where none.</summary>
        internal Func<DxfEntity, bool> PicksPast { get; private set; }

        /// <summary>Makes a pick take an object under the point that is not one of <paramref name="passed"/>, where there is one.</summary>
        /// <param name="passed">Whether an object is passed over.</param>
        /// <returns>The prompt.</returns>
        internal CadPrompt PickingPast(Func<DxfEntity, bool> passed)
        {
            PicksPast = passed;
            return this;
        }

        /// <summary>Asks for one object: "Select arc or circle:".</summary>
        /// <param name="message">The message.</param>
        /// <param name="keywords">The keywords offered; null for none.</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForEntity(
            string message,
            IReadOnlyList<string> keywords = null,
            string defaultValue = null
        ) => new CadPrompt(CadPromptKind.Entity, message, keywords, defaultValue, null);

        /// <summary>Asks for one of a list of keywords: "Erase source objects? [Yes/No] &lt;No&gt;:".</summary>
        /// <param name="message">The message.</param>
        /// <param name="keywords">The keywords.</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForKeyword(
            string message,
            IReadOnlyList<string> keywords,
            string defaultValue = null
        ) =>
            new CadPrompt(
                CadPromptKind.Keyword,
                message,
                keywords ?? throw new ArgumentNullException(nameof(keywords)),
                defaultValue,
                null
            );

        /// <summary>Asks for one of a list of keywords or a text, as CECOLOR takes Truecolor or a colour: "Enter new object color [Truecolor/COlorbook] &lt;BYLAYER&gt;:".</summary>
        internal static CadPrompt ForKeywordOrText(
            string message,
            IReadOnlyList<string> keywords,
            string defaultValue
        ) => new CadPrompt(CadPromptKind.Keyword, message, keywords, defaultValue, null) { AcceptsText = true };

        /// <summary>
        /// Asks for a text. A space ends the answer as Enter does, as AutoCAD's prompts for a name, a file name or an option
        /// word do; <see cref="AllowingSpaces"/> makes it a prompt for a line of text, as TEXT's "Enter text:".
        /// </summary>
        /// <param name="message">The message: "Enter text".</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForString(string message, string defaultValue = null) =>
            new CadPrompt(CadPromptKind.String, message, null, defaultValue, null);

        /// <summary>Asks for the words of a text edited in place (<see cref="InPlace"/>): a prompt for text the window answers from its editor.</summary>
        /// <param name="message">The message: "Edit text".</param>
        /// <param name="edit">The text edited.</param>
        /// <returns>The prompt.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the edit is null.</exception>
        public static CadPrompt ForInPlaceEdit(string message, CadInPlaceEdit edit) =>
            new CadPrompt(CadPromptKind.String, message, null, null, null)
            {
                InPlace = edit ?? throw new ArgumentNullException(nameof(edit)),
                TakesTextLiterally = true,
            }.AllowingSpaces();

        /// <summary>
        /// Gets whether the prompt only waits: a command that works for a program outside the app (a run of a tool) shows it
        /// while the work goes on, and it takes no text, point, selection or Enter, only Esc, which ends the command.
        /// </summary>
        public bool IsWaiting { get; private set; }

        /// <summary>
        /// Shows a command at work: the message is the whole text, as <c>STAIRSPY is working... (Esc to stop)</c>, with no
        /// colon, and nothing but Esc answers it. The host that holds the command ends the wait from code.
        /// </summary>
        /// <param name="message">The words shown.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForWaiting(string message) =>
            new CadPrompt(CadPromptKind.String, message, null, null, null) { IsWaiting = true }.AsRaw();

        /// <summary>
        /// Gets the real-time mode the prompt asks the window for, as PAN and ZOOM ask it in AutoCAD 2021: the window moves the
        /// view with the mouse, and Esc, Enter and Space end the command. <see cref="CadRealtimeMode.None"/> for every other prompt.
        /// </summary>
        public CadRealtimeMode Realtime { get; private set; }

        /// <summary>
        /// Asks the window for real-time pan or zoom, "Press ESC or ENTER to exit, or right-click to display shortcut menu."
        /// (<see cref="Realtime"/>). The keywords Pan and Zoom switch the mode and Original puts the view back as the command
        /// found it; they are taken but not shown, and what chooses them leaves no line in the history.
        /// </summary>
        /// <param name="mode">The mode the window starts in.</param>
        /// <returns>The prompt.</returns>
        internal static CadPrompt ForRealtime(CadRealtimeMode mode) =>
            new CadPrompt(
                CadPromptKind.Keyword,
                CadTexts.Get("cmd.prompt.press-esc-or-enter-to-exit"),
                null,
                null,
                null
            )
            {
                Realtime = mode,
            }
                .AsRaw(endsAtSpace: true)
                .Hiding("Pan", "Zoom", "Original")
                .WithoutHistory();

        /// <summary>
        /// Whether the prompt is <c>grread</c>'s: it shows no words, the window answers it with every key and click as it comes
        /// (<see cref="CadCommandSession.FeedKey"/>, <see cref="CadCommandSession.FeedRightClick"/>), and it has no rubber band,
        /// no dynamic input and no snap. False for every other prompt.
        /// </summary>
        internal bool ReadsInput { get; private set; }

        /// <summary>
        /// Whether the prompt of <c>grread</c> is answered with each move of the cursor too (<see cref="CadCommandSession.FeedMove"/>),
        /// as <c>(grread T)</c> asks. False for every other prompt.
        /// </summary>
        internal bool ReadsMoves { get; private set; }

        /// <summary>Asks for one key, click or move of the cursor, as <c>grread</c> does (<see cref="ReadsInput"/>).</summary>
        /// <param name="moves">Whether the moves of the cursor are answered too.</param>
        /// <returns>The prompt.</returns>
        internal static CadPrompt ForGrRead(bool moves) =>
            new CadPrompt(CadPromptKind.String, string.Empty, null, null, null)
            {
                ReadsInput = true,
                ReadsMoves = moves,
            }.AsRaw(endsAtSpace: true);

        /// <summary>
        /// Whether a routine's <c>getint</c> (true) or <c>getreal</c> (false) asked it, where it is a prompt for text that takes a number; null for
        /// every other prompt. It decides which of <see cref="CadCommandSession.PromptingForInteger"/> and
        /// <see cref="CadCommandSession.PromptingForDouble"/> is raised for it.
        /// </summary>
        internal bool? AsksNumber { get; private set; }

        /// <summary>Marks the prompt as the one a routine's <c>getint</c> or <c>getreal</c> asks (<see cref="AsksNumber"/>).</summary>
        internal CadPrompt AskingNumber(bool integer)
        {
            AsksNumber = integer;
            return this;
        }

        /// <summary>Asks for a whole number.</summary>
        /// <param name="message">The message.</param>
        /// <param name="keywords">The keywords offered; null for none.</param>
        /// <param name="defaultValue">The default Enter takes; null for none.</param>
        /// <returns>The prompt.</returns>
        public static CadPrompt ForInteger(
            string message,
            IReadOnlyList<string> keywords = null,
            string defaultValue = null
        ) => new CadPrompt(CadPromptKind.Integer, message, keywords, defaultValue, null);

        /// <summary>
        /// Finds the keyword a typed answer names: the whole keyword or its capital letters, either case, or a longer start of
        /// it; "D", "disp" and "Displacement" all name Displacement, and "CL" names CLose where C names Close. An underscore in
        /// front is taken off, as AutoCAD takes "_A" for A.
        /// </summary>
        /// <param name="typed">The answer typed.</param>
        /// <returns>The keyword as the prompt writes it, or null.</returns>
        public string MatchKeyword(string typed) => MatchKeyword(typed, out _);

        /// <summary>
        /// Finds the keyword a typed answer names, or reports the ambiguous <c>initget</c> candidates when more than one
        /// keyword shares the typed prefix without an exact shortcut or full-word match.
        /// </summary>
        /// <param name="typed">The answer typed.</param>
        /// <param name="ambiguous">When null is returned due to an ambiguous <c>initget</c> prefix, the matching keywords in order; else null.</param>
        /// <returns>The keyword as the prompt writes it, or null.</returns>
        internal string MatchKeyword(string typed, out IReadOnlyList<string> ambiguous)
        {
            ambiguous = null;

            if (string.IsNullOrWhiteSpace(typed))
            {
                return null;
            }

            if (_initgetKeywords)
            {
                return MatchInitget(typed, out ambiguous);
            }

            // The underscore AutoCAD takes in front of an option whatever the language, as a routine types "_A" and "_O".
            // When localized and global keywords are both given (initget "local _ global", where global entries carry a leading
            // underscore), plain input matches only local keywords and "_..." input matches only global keywords.
            string raw = typed.Trim();
            bool explicitGlobal = raw.Length > 1 && raw[0] == '_';

            if (HasGlobalKeywords())
            {
                return MatchLocalized(explicitGlobal ? raw.Substring(1) : raw, explicitGlobal);
            }

            string answer = explicitGlobal ? raw.Substring(1) : raw;
            string found = Match(Keywords, answer);

            if (found == null && _hidden.Count > 0)
            {
                found = Match(_hidden, answer);
            }

            return found ?? MatchAbbreviated(answer);
        }

        private bool _initgetKeywords;

        /// <summary>Enables AutoCAD 2021 <c>initget</c> keyword matching rules (unambiguous short prefixes, ambiguity reporting and comma abbreviations).</summary>
        internal CadPrompt WithInitgetKeywords()
        {
            _initgetKeywords = true;
            return this;
        }

        // Whether the first keyword that fits is taken where several do, as AutoCAD 2021 matches a tool's keywords.
        private bool _firstFits;

        /// <summary>
        /// Makes an answer that fits several keywords the first of them, one whose capitals start the word before the others,
        /// as AutoCAD 2021 takes a tool's keywords: "cl" is Close of "Close CLose2", "al" Alpha of "aLso Alpha". AutoLISP's
        /// initget asks which is meant.
        /// </summary>
        internal CadPrompt TakingTheFirstThatFits()
        {
            _firstFits = true;
            return this;
        }

        private string MatchInitget(string typed, out IReadOnlyList<string> ambiguous)
        {
            ambiguous = null;

            if (_abbreviated.Count == 0)
            {
                return null;
            }

            string raw = typed.Trim();
            bool explicitGlobal = raw.Length > 1 && raw[0] == '_';
            bool hasGlobal = HasPrefixed(_abbreviated);
            string answer = explicitGlobal ? raw.Substring(1) : raw;

            var entries = new List<(string Raw, string Word, int CapStart, int CapEnd, string Shortcut)>(
                _abbreviated.Count
            );

            for (int i = 0; i < _abbreviated.Count; i++)
            {
                string rawWord = _abbreviated[i];
                bool isGlobal = rawWord.Length > 1 && rawWord[0] == '_';

                if (hasGlobal && isGlobal != explicitGlobal)
                {
                    continue;
                }

                string word = isGlobal ? rawWord.Substring(1) : rawWord;
                string rawAbbr = i < _abbreviations.Count ? _abbreviations[i] : null;
                string abbr =
                    isGlobal && rawAbbr != null && rawAbbr.Length > 1 && rawAbbr[0] == '_'
                        ? rawAbbr.Substring(1)
                        : rawAbbr;

                int capStart;
                int capEnd;
                string shortcut;

                if (!string.IsNullOrEmpty(abbr))
                {
                    capStart = 0;
                    capEnd = abbr.Length;
                    shortcut = abbr;
                }
                else
                {
                    FirstCapitalRun(word, out capStart, out capEnd);
                    shortcut =
                        capStart < 0 ? word
                        : capStart == 0 || AllLower(word, capStart) ? word.Substring(capStart, capEnd - capStart)
                        : word.Substring(0, capEnd);
                }

                entries.Add((rawWord, word, capStart, capEnd, shortcut));
            }

            if (_firstFits)
            {
                foreach ((string rawWord, string word, int capStart, _, string shortcut) in entries)
                {
                    if (string.Equals(word, answer, StringComparison.OrdinalIgnoreCase))
                    {
                        return rawWord;
                    }
                }

                foreach ((string rawWord, string word, int capStart, _, string shortcut) in entries)
                {
                    if (
                        capStart == 0
                        && answer.Length >= shortcut.Length
                        && word.StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return rawWord;
                    }
                }
            }

            // Pass 1: exact match on the keyword's required capital run / comma abbreviation (first wins, as "Line Layer" + "l" -> "Line").
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].Shortcut, answer, StringComparison.OrdinalIgnoreCase))
                {
                    return entries[i].Raw;
                }
            }

            // Pass 2: exact match on the full keyword (first wins, as "A AB" + "ab" -> "AB").
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].Word, answer, StringComparison.OrdinalIgnoreCase))
                {
                    return entries[i].Raw;
                }
            }

            // Pass 3: prefix matches (including unambiguous prefixes shorter than the capital run, and prefixes starting at
            // the first uppercase letter when preceded only by lowercase letters, as "aBCdE" taking "b" or "bcd").
            var matches = new List<string>();

            for (int i = 0; i < entries.Count; i++)
            {
                (string rawWord, string word, int capStart, int capEnd, _) = entries[i];

                if (capStart < 0)
                {
                    continue;
                }

                bool prefixMatch =
                    capStart == 0
                        ? word.StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                        : (
                            AllLower(word, capStart)
                            && word.Substring(capStart).StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                        ) || (answer.Length >= capEnd && word.StartsWith(answer, StringComparison.OrdinalIgnoreCase));

                if (prefixMatch)
                {
                    matches.Add(rawWord);
                }
            }

            if (matches.Count == 1)
            {
                return matches[0];
            }

            if (matches.Count > 1)
            {
                ambiguous = matches;
            }

            return null;
        }

        private static bool AllLower(string word, int length)
        {
            for (int i = 0; i < length; i++)
            {
                if (!char.IsLower(word[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static void FirstCapitalRun(string keyword, out int start, out int end)
        {
            start = -1;
            end = -1;

            for (int i = 0; i < keyword.Length; i++)
            {
                if (char.IsUpper(keyword[i]) || char.IsDigit(keyword[i]))
                {
                    start = i;
                    end = i + 1;

                    while (end < keyword.Length && (char.IsUpper(keyword[end]) || char.IsDigit(keyword[end])))
                    {
                        end++;
                    }

                    return;
                }
            }
        }

        private bool HasGlobalKeywords() => HasPrefixed(Keywords) || HasPrefixed(_hidden) || HasPrefixed(_abbreviated);

        private static bool HasPrefixed(IReadOnlyList<string> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Length > 1 && list[i][0] == '_')
                {
                    return true;
                }
            }

            return false;
        }

        private string MatchLocalized(string answer, bool global)
        {
            string found = MatchFiltered(Keywords, answer, global);

            if (found == null && _hidden.Count > 0)
            {
                found = MatchFiltered(_hidden, answer, global);
            }

            return found ?? MatchAbbreviatedFiltered(answer, global);
        }

        private static string MatchFiltered(IReadOnlyList<string> keywords, string answer, bool global)
        {
            var candidates = new List<string>();

            for (int i = 0; i < keywords.Count; i++)
            {
                string keyword = keywords[i];
                bool isGlobal = keyword.Length > 1 && keyword[0] == '_';

                if (isGlobal == global)
                {
                    candidates.Add(isGlobal ? keyword.Substring(1) : keyword);
                }
            }

            string matched = Match(candidates, answer);
            return matched == null ? null : (global ? "_" + matched : matched);
        }

        private string MatchAbbreviatedFiltered(string answer, bool global)
        {
            for (int i = 0; i < _abbreviated.Count && i < _abbreviations.Count; i++)
            {
                string rawKeyword = _abbreviated[i];
                bool isGlobal = rawKeyword.Length > 1 && rawKeyword[0] == '_';

                if (isGlobal != global)
                {
                    continue;
                }

                string rawAbbreviation = _abbreviations[i];

                if (string.IsNullOrEmpty(rawAbbreviation))
                {
                    continue;
                }

                string keyword = isGlobal ? rawKeyword.Substring(1) : rawKeyword;
                string abbreviation =
                    isGlobal && rawAbbreviation.Length > 1 && rawAbbreviation[0] == '_'
                        ? rawAbbreviation.Substring(1)
                        : rawAbbreviation;

                if (
                    abbreviation.Length > 0
                    && answer.Length >= abbreviation.Length
                    && keyword.StartsWith(abbreviation, StringComparison.OrdinalIgnoreCase)
                    && keyword.StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return rawKeyword;
                }
            }

            return null;
        }

        // For each keyword, the shortest start of it that is enough, as an initget keyword with a comma gives ("LTYPE,LT").
        private IReadOnlyList<string> _abbreviated = Array.Empty<string>();
        private IReadOnlyList<string> _abbreviations = Array.Empty<string>();

        /// <summary>
        /// Gives the prompt the abbreviations of keywords, one for each in the same order, null for a keyword with none. The
        /// keywords may be the ones the prompt shows or those it takes without showing (<see cref="Hiding"/>, as a selection does).
        /// </summary>
        internal CadPrompt Abbreviating(IReadOnlyList<string> keywords, IReadOnlyList<string> abbreviations)
        {
            _abbreviated = keywords ?? Array.Empty<string>();
            _abbreviations = abbreviations ?? Array.Empty<string>();
            return this;
        }

        /// <summary>
        /// The keyword whose abbreviation an answer reaches: an answer that is a start of the keyword and no shorter than the
        /// abbreviation, so that LT, LTY, LTYP and LTYPE all name <c>LTYPE,LT</c>. An abbreviation that is no start of its keyword
        /// is not taken, as AutoCAD does not take it.
        /// </summary>
        private string MatchAbbreviated(string answer)
        {
            for (int i = 0; i < _abbreviated.Count && i < _abbreviations.Count; i++)
            {
                string abbreviation = _abbreviations[i];

                if (
                    !string.IsNullOrEmpty(abbreviation)
                    && answer.Length >= abbreviation.Length
                    && _abbreviated[i].StartsWith(abbreviation, StringComparison.OrdinalIgnoreCase)
                    && _abbreviated[i].StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return _abbreviated[i];
                }
            }

            return null;
        }

        /// <summary>The keyword of a list an answer names: its capital letters first, as AutoCAD reads them, then the whole word, then a longer start of one.</summary>
        private static string Match(IReadOnlyList<string> keywords, string answer)
        {
            foreach (string keyword in keywords)
            {
                if (string.Equals(Shortcut(keyword), answer, StringComparison.OrdinalIgnoreCase))
                {
                    return keyword;
                }
            }

            foreach (string keyword in keywords)
            {
                if (string.Equals(keyword, answer, StringComparison.OrdinalIgnoreCase))
                {
                    return keyword;
                }
            }

            foreach (string keyword in keywords)
            {
                string shortcut = Shortcut(keyword);

                if (
                    answer.Length >= shortcut.Length
                    && keyword.StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                    && keyword.StartsWith(shortcut, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return keyword;
                }
            }

            // A keyword with lower-case letters before its capitals, as COPY's mOde, is taken by those letters and the capitals
            // together: "MO" and "MOD" name mOde.
            foreach (string keyword in keywords)
            {
                int capitals = LastCapital(keyword);

                if (
                    capitals > 0
                    && answer.Length > capitals
                    && keyword.StartsWith(answer, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return keyword;
                }
            }

            return null;
        }

        /// <summary>The index of the last capital letter or digit of a keyword, or -1 where it has none.</summary>
        private static int LastCapital(string keyword)
        {
            for (int i = keyword.Length - 1; i >= 0; i--)
            {
                if (char.IsUpper(keyword[i]) || char.IsDigit(keyword[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The capital letters of a keyword, what AutoCAD types it by: D for Displacement, O for mOde, CL for CLose.</summary>
        /// <param name="keyword">The keyword.</param>
        /// <returns>Its capital letters, or the whole keyword where it has none.</returns>
        public static string Shortcut(string keyword)
        {
            if (keyword == null)
            {
                throw new ArgumentNullException(nameof(keyword));
            }

            var letters = new StringBuilder();

            foreach (char c in keyword)
            {
                if (char.IsUpper(c) || char.IsDigit(c))
                {
                    letters.Append(c);
                }
            }

            return letters.Length == 0 ? keyword : letters.ToString();
        }

        /// <inheritdoc/>
        public override string ToString() => Text;
    }

    /// <summary>What kind of answer was given to a prompt.</summary>
    public enum CadInputKind
    {
        /// <summary>Enter or Space with nothing typed: the prompt's default, or the end of a list.</summary>
        None,

        /// <summary>A point.</summary>
        Point,

        /// <summary>A number: a distance, an angle in radians, a whole number.</summary>
        Number,

        /// <summary>One of the prompt's keywords.</summary>
        Keyword,

        /// <summary>A text.</summary>
        Text,

        /// <summary>Objects: the selection gathered, or the one object picked.</summary>
        Selection,
    }

    /// <summary>The answer a command got to its last prompt.</summary>
    public sealed class CadInput
    {
        internal static readonly CadInput Nothing = new CadInput(
            CadInputKind.None,
            default,
            0.0,
            null,
            Array.Empty<string>()
        );

        /// <summary>The answer to a prompt of <see cref="CadPrompt.ReturnsOnEscape"/> that Esc was pressed at (<see cref="IsEscape"/>).</summary>
        internal static readonly CadInput Escaped = new CadInput(
            CadInputKind.None,
            default,
            0.0,
            null,
            Array.Empty<string>()
        )
        {
            IsEscape = true,
        };

        internal CadInput(CadInputKind kind, GeoPoint2 point, double number, string text, IReadOnlyList<string> handles)
        {
            Kind = kind;
            Point = point;
            Number = number;
            Text = text;
            Handles = handles ?? Array.Empty<string>();
        }

        /// <summary>Gets what kind of answer it is.</summary>
        public CadInputKind Kind { get; }

        /// <summary>Gets the point of a point answer, the point picked for a distance or an angle, and the point one object was picked at on the canvas.</summary>
        public GeoPoint2 Point { get; internal set; }

        /// <summary>Gets the number of a distance, an angle (in radians) or a whole number.</summary>
        public double Number { get; }

        /// <summary>Gets the keyword of a keyword answer, as the prompt writes it, or the text of a text answer.</summary>
        public string Text { get; }

        /// <summary>The trimmed text the user typed before keyword matching expanded an abbreviation; null when not set.</summary>
        internal string Typed { get; set; }

        /// <summary>
        /// Gets whether a point answer comes of typed values alone though <see cref="Text"/> is null: both fields of the dynamic
        /// input's tooltip, or FROM, M2P and point filters fed typed points only. -PLOT takes such a corner as it takes a typed one.
        /// </summary>
        internal bool IsTypedPoint { get; set; }

        /// <summary>Whether a point of the tooltip's fields was typed relative to the point before it, as <c>@300,100</c> is.</summary>
        internal bool IsTypedRelative { get; set; }

        /// <summary>Gets the handles of a selection, in ordinal order, or of the one object picked.</summary>
        public IReadOnlyList<string> Handles { get; }

        /// <summary>
        /// Gets whether Shift was held as the one object was picked on the canvas, as TRIM takes a Shift-pick to extend, or
        /// as a point was, as EXOFFSET goes on from the copy at a side so picked; false for every other answer.
        /// </summary>
        public bool Shift { get; internal set; }

        /// <summary>
        /// Gets whether Ctrl was held as the point, distance or angle was picked on the canvas, as ARC and PLINE take a point picked
        /// with Ctrl held to draw the arc the other way round, and a grip edit takes its first point so picked as Copy; false for
        /// an answer typed and for every other answer.
        /// </summary>
        public bool Control { get; internal set; }

        /// <summary>
        /// The objects of a selection that clicks alone picked, each with the point it was clicked at, in the order clicked; an
        /// object a window, a crossing box or ALL took as well is not among them. Empty for every other answer.
        /// </summary>
        internal IReadOnlyList<KeyValuePair<string, GeoPoint2>> Clicks { get; set; } =
            Array.Empty<KeyValuePair<string, GeoPoint2>>();

        /// <summary>
        /// The objects of a selection that windows or crossing boxes alone took, each with the box and whether it crossed, in
        /// the order taken; an object another option took whole as well is not among them. Empty for every other answer.
        /// </summary>
        internal IReadOnlyList<Tuple<string, DisplayBox, bool>> Windows { get; set; } =
            Array.Empty<Tuple<string, DisplayBox, bool>>();

        /// <summary>The crossing boxes drawn during a selection that hit at least one kept object, for STRETCH.</summary>
        internal IReadOnlyList<DisplayBox> CrossingBoxes { get; set; } = Array.Empty<DisplayBox>();

        /// <summary>The crossing polygons drawn during a selection that hit at least one kept object, for STRETCH.</summary>
        internal IReadOnlyList<IReadOnlyList<GeoPoint2>> CrossingPolygons { get; set; } =
            Array.Empty<IReadOnlyList<GeoPoint2>>();

        /// <summary>The handles whose first selection in a selection prompt was not a crossing box or crossing polygon, so STRETCH moves them whole.</summary>
        internal IReadOnlyList<string> WholeByFirstPick { get; set; } = Array.Empty<string>();

        /// <summary>The handles of a selection in the order they were taken, which <see cref="Handles"/> (ordinal order) loses; empty for every other answer.</summary>
        internal IReadOnlyList<string> PickOrder { get; set; } = Array.Empty<string>();

        /// <summary>Whether the one object of a selection was picked on the canvas, its <see cref="Point"/> the point it was picked at; false where it was given by its handle.</summary>
        internal bool IsPickedAt { get; set; }

        /// <summary>Whether a routine gave the one object by its entity name, <c>(list e p)</c> too, whose point <see cref="IsPickedAt"/> tells of.</summary>
        internal bool IsNamed { get; set; }

        /// <summary>The handle of the paper-space viewport through which a model-space entity was picked at an entity prompt; null for a direct pick in the working space.</summary>
        internal string ViewportHandle { get; set; }

        /// <summary>The object snap a point answer was picked with (<see cref="CadCommandSession.Feed(CadSnapResult, bool)"/>), which an associative dimension ties its point to; null for a point typed or picked with none.</summary>
        internal CadSnapResult Snap { get; set; }

        /// <summary>The world Z coordinate explicitly parsed from a typed 3D, WCS or relative point; null when a 2D point should take its Z from an object snap or the current construction elevation.</summary>
        internal double? TypedZ { get; set; }

        /// <summary>
        /// The path a point answer stands for, in the order dragged: the freehand path of TRIM and EXTEND in Quick mode, whose
        /// first point is <see cref="Point"/>; null for a point clicked or typed and for every other answer.
        /// </summary>
        internal IReadOnlyList<GeoPoint2> Path { get; set; }

        /// <summary>Gets whether the answer is Enter with nothing typed.</summary>
        public bool IsNone => Kind == CadInputKind.None;

        /// <summary>
        /// Gets whether the answer is Esc at a prompt that goes on from it (<see cref="CadPrompt.ReturnsOnEscape"/>); its
        /// <see cref="Kind"/> is <see cref="CadInputKind.None"/>, so a body asks this first.
        /// </summary>
        internal bool IsEscape { get; private set; }

        /// <summary>Gets whether the answer is a point.</summary>
        public bool IsPoint => Kind == CadInputKind.Point;

        /// <summary>Gets whether the answer is a keyword, either case.</summary>
        /// <param name="keyword">The keyword as the prompt writes it.</param>
        /// <returns>True when it is that keyword.</returns>
        public bool Is(string keyword) =>
            Kind == CadInputKind.Keyword && string.Equals(Text, keyword, StringComparison.OrdinalIgnoreCase);

        /// <inheritdoc/>
        public override string ToString()
        {
            switch (Kind)
            {
                case CadInputKind.Point:
                    return Point.X.ToString("R", CultureInfo.InvariantCulture)
                        + ","
                        + Point.Y.ToString("R", CultureInfo.InvariantCulture);
                case CadInputKind.Number:
                    return Number.ToString("R", CultureInfo.InvariantCulture);
                case CadInputKind.Keyword:
                case CadInputKind.Text:
                    return Text;
                case CadInputKind.Selection:
                    return Handles.Count.ToString(CultureInfo.InvariantCulture) + " object(s)"; // not translated: an answer written out for programs
                default:
                    return "<Enter>";
            }
        }
    }
}
