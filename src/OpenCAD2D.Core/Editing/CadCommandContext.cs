using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What a command's body works with while it runs: the document, the answer to its last prompt, the objects selected, and
    /// the way to make its edit. One context lives for one run of a command.
    /// </summary>
    public sealed class CadCommandContext
    {
        private readonly IReadOnlyList<string> _preSelected;
        private bool _preSelectionTaken;

        // The scope of the edit the calls of Apply join while ApplyTogether runs; null otherwise.
        private CadEditScope _together;

        internal CadCommandContext(CadCommandSession session, CadCommand command, IReadOnlyList<string> preSelected)
        {
            Session = session;
            Command = command;
            _preSelected = preSelected;
            Input = CadInput.Nothing;
            Selected = Array.Empty<string>();
        }

        /// <summary>Gets or sets whether the command makes an undo step of no edits when it ends having changed nothing (see <see cref="CadCommandSession.StepsEmptyCommands"/>).</summary>
        internal bool StepsWhenEmpty { get; set; }

        /// <summary>Gets or sets the Block Editor that was open when the command began; null for none.</summary>
        internal CadBlockEditor BlockEditorAtStart { get; set; }

        /// <summary>Gets or sets the reference edit that was open when the command began; null for none.</summary>
        internal CadRefEdit RefEditAtStart { get; set; }

        /// <summary>Gets or sets what the values U undoes were as the command began (<see cref="CadCommands.TakeKeptValues"/>).</summary>
        internal CadCommands.KeptValues KeptAtStart { get; set; }

        /// <summary>Gets the session the command runs in.</summary>
        public CadCommandSession Session { get; }

        /// <summary>Gets the command.</summary>
        public CadCommand Command { get; }

        /// <summary>
        /// Gets the editor of the session: the view, the selection by area, the system variables and the named views. A view call
        /// made while the command runs is part of the command's undo step.
        /// </summary>
        public CadEditor Editor => Session.Editor;

        /// <summary>
        /// Gets the drawings open in the app: the list, the one shown, and the calls that open, make, show or close one. A
        /// command may read the list and close another drawing; opening, making and showing a drawing end the command
        /// running, so they are refused here (see <see cref="CadDocuments"/>).
        /// </summary>
        public CadDocuments Documents => Session.Documents;

        /// <summary>Gets the document.</summary>
        public CadDocument Document => Session.Document;

        /// <summary>Gets the drawing as it stands now; a new object after an undo, so it is read again each time rather than kept.</summary>
        public DxfDatabase Database => Session.Document.Database;

        /// <summary>Gets the space the command works in: the document's working space, model space while a viewport of the layout shown is worked through.</summary>
        public CadSpace Space => Session.Document.WorkingSpace;

        /// <summary>
        /// Gets the progress meter of the status bar, for long work: <c>using (var meter = c.Progress.Start("Checking"))</c>,
        /// then <see cref="CadProgressMeter.SetLimit"/> and <see cref="CadProgressMeter.MeterProgress"/>.
        /// </summary>
        public CadProgress Progress => Session.Progress;

        // The points answered to the command and those of the dimensions it goes on from, each with its height, by which a
        // dimension's points of definition stand where AutoCAD 2021 has them.
        internal List<GeoPoint3> PointHeights { get; } = new List<GeoPoint3>();

        /// <summary>
        /// Starts the meter of a long work of the command, one Esc can stop, and makes it the current one of the thread, so that
        /// loops deep inside the work ask it (<see cref="CadProgressMeter.Current"/>). Dispose of it when the work ends.
        /// </summary>
        internal CadProgressMeter LongWork(string label, string unit = "objects") =>
            Progress.Start(label, unit, true).MakeCurrent();

        /// <summary>Gets the answer to the last prompt.</summary>
        public CadInput Input { get; internal set; }

        /// <summary>Gets the objects <see cref="SelectObjects"/> gave, in ordinal order, those on locked layers left out.</summary>
        public IReadOnlyList<string> Selected { get; private set; }

        /// <summary>The handles <see cref="SelectObjects"/> was given, before those of no entity and those on a locked layer were left out: the Block Editor's parameters and actions are among them.</summary>
        internal IReadOnlyList<string> RawSelected { get; private set; } = Array.Empty<string>();

        // The objects of the last selection in the order they were picked, which RawSelected loses by being sorted.
        private IReadOnlyList<string> _pickedInOrder = Array.Empty<string>();

        /// <summary>
        /// The objects of <see cref="Selected"/> in the order they were selected, as AutoCAD's selection set holds them (a window
        /// takes the newest first; objects picked one by one stay in the order of the picks), where <see cref="Selected"/> is
        /// sorted by handle. -BLOCK builds its definition in this order.
        /// </summary>
        internal IReadOnlyList<string> SelectedInOrder()
        {
            var kept = new HashSet<string>(Selected, StringComparer.OrdinalIgnoreCase);
            return _pickedInOrder.Where(kept.Remove).ToList();
        }

        /// <summary>The objects selected before the command started, which BLOCK and WBLOCK put into their dialog's objects.</summary>
        internal IReadOnlyList<string> PreSelected => _preSelected;

        /// <summary>Whether objects selected before the command started have not yet been taken.</summary>
        internal bool HasPreSelection => _preSelected.Count > 0 && !_preSelectionTaken;

        /// <summary>Gets or sets whether the document's selection is cleared when the command ends, as AutoCAD clears it after MOVE.</summary>
        public bool ClearsSelection { get; set; }

        /// <summary>
        /// The text a command run transparently gives the prompt it interrupted as its answer when it ends, as AutoCAD's 'CAL types
        /// its value there; null for none.
        /// </summary>
        internal string TransparentResult { get; set; }

        /// <summary>
        /// The object handles a transparent command (such as 'FILTER) returns to join the interrupted command's
        /// "Select objects:" prompt when it ends; null for none.
        /// </summary>
        internal IReadOnlyList<string> TransparentSelection { get; set; }

        /// <summary>
        /// Asks "Select objects:" until Enter, unless objects were selected before the command started, which are taken
        /// instead; the result is <see cref="Selected"/>, those on a locked layer left out with "1 was on a locked layer." The
        /// body yields what this yields: <c>foreach (CadPrompt p in c.SelectObjects()) yield return p;</c>.
        /// </summary>
        /// <returns>The prompts to yield.</returns>
        public IEnumerable<CadPrompt> SelectObjects() => SelectObjectsWithEcho(true);

        /// <summary>
        /// <see cref="SelectObjects"/> that says "N found" for the objects taken from before the command, as AutoCAD's commands
        /// do, or does not, as ALIGN, DRAWORDER and MIRROR3D take them without a word.
        /// </summary>
        /// <param name="echo">Whether "N found" is written for the objects selected before the command.</param>
        /// <returns>The prompts to yield.</returns>
        internal IEnumerable<CadPrompt> SelectObjectsWithEcho(bool echo) => SelectObjectsCore(echo, false);

        /// <summary>
        /// <see cref="SelectObjectsWithEcho"/> that keeps objects on locked layers without rejecting them, as AutoCAD
        /// 2021's <c>ZOOM Object</c> and <c>DRAWORDER</c> do.
        /// </summary>
        /// <param name="echo">Whether "N found" is written for the objects selected before the command.</param>
        /// <returns>The prompts to yield.</returns>
        internal IEnumerable<CadPrompt> SelectObjectsIncludingLocked(bool echo = true) => SelectObjectsCore(echo, true);

        /// <summary>
        /// <see cref="SelectObjects"/> that also excludes objects rejected by <paramref name="filterFound"/> right after
        /// each <c>N found</c> line and writes any command-specific exclusion notice via <paramref name="reportExcluded"/>
        /// (for example <c>CHANGE</c> dropping non-planar 3D splines with <c>1 was not parallel to the UCS.</c>).
        /// </summary>
        internal IEnumerable<CadPrompt> SelectObjectsFiltering(
            Func<List<string>, List<string>> filterFound,
            Action<IReadOnlyList<string>> reportExcluded
        )
        {
            IReadOnlyList<string> handles;

            if (HasPreSelection)
            {
                _preSelectionTaken = true;
                IReadOnlyList<string> raw = _preSelected;
                Write(Found(raw.Count));
                reportExcluded?.Invoke(raw);
                handles = filterFound != null ? filterFound(new List<string>(raw)) : raw;
                _pickedInOrder = handles;
                Session.RememberSelection(handles);
            }
            else
            {
                CadPrompt prompt = AskingObjects();

                if (filterFound != null)
                {
                    prompt = prompt.FilteringFound(filterFound);
                }

                if (reportExcluded != null)
                {
                    prompt = prompt.WhenFound(found =>
                    {
                        ReportLocked(found);
                        reportExcluded(found);
                    });
                }

                yield return prompt;
                handles = Input.Handles;
                _pickedInOrder = Input.PickOrder.Count == handles.Count ? Input.PickOrder : handles;
            }

            RawSelected = handles;
            Selected = Unlocked(handles);
            ClearsSelection = true;
        }

        private IEnumerable<CadPrompt> SelectObjectsCore(bool echo, bool allowLocked)
        {
            IReadOnlyList<string> handles;

            if (HasPreSelection)
            {
                _preSelectionTaken = true;
                handles = _preSelected;
                _pickedInOrder = handles;
                Session.RememberSelection(handles);

                if (echo)
                {
                    Write(Found(handles.Count));
                }
            }
            else
            {
                yield return allowLocked ? CadPrompt.ForSelection() : AskingObjects();
                handles = Input.Handles;
                _pickedInOrder = Input.PickOrder.Count == handles.Count ? Input.PickOrder : handles;
            }

            RawSelected = handles;
            Selected = allowLocked ? handles : Unlocked(handles);
            ClearsSelection = true;
        }

        /// <summary>
        /// Asks for objects of one kind, as <see cref="SelectObjects"/> does with its own words: the objects selected before the
        /// command started that <paramref name="only"/> accepts, else "Select hatch objects:" (the message given) until Enter,
        /// whatever else is picked left out. The result is <see cref="Selected"/>, those on a locked layer left out with "1 was on a
        /// locked layer."
        /// </summary>
        /// <param name="message">The message of the prompt.</param>
        /// <param name="only">Whether an object is of the kind asked for.</param>
        /// <param name="keywords">
        /// Optional keywords accepted at the selection prompt (e.g. DIMREASSOCIATE's Disassociated); only offered and read when
        /// the prompt is shown (ignored when pre-selected objects are taken).
        /// </param>
        /// <param name="gather">Whether an object of another kind is not even counted: "0 found" at the pick.</param>
        /// <returns>The prompts to yield.</returns>
        internal IEnumerable<CadPrompt> SelectObjectsOf(
            string message,
            Func<DxfEntity, bool> only,
            IReadOnlyList<string> keywords = null,
            bool gather = false
        )
        {
            var handles = new List<string>();
            IReadOnlyList<string> picks = Array.Empty<string>();

            if (HasPreSelection)
            {
                _preSelectionTaken = true;
                picks = Document.Selection.InOrder.ToList();

                foreach (string handle in _preSelected)
                {
                    DxfEntity entity = Document.FindEntity(handle);

                    if (entity != null && only(entity))
                    {
                        handles.Add(handle);
                    }
                }
            }

            if (handles.Count > 0)
            {
                Session.RememberSelection(handles);
                Write(Found(handles.Count));
            }
            else
            {
                yield return AskingObjects(message, keywords).Filtering(only, gather);
                picks = Input.PickOrder;

                foreach (string handle in Input.Handles ?? Array.Empty<string>())
                {
                    DxfEntity entity = Document.FindEntity(handle);

                    if (entity != null && only(entity))
                    {
                        handles.Add(handle);
                    }
                }
            }

            // For SelectedInOrder: the picks of the selection before the command or of the prompt's answer, what they do not
            // name after them.
            var taken = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
            _pickedInOrder = picks
                .Where(taken.Contains)
                .Concat(handles)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            Selected = Unlocked(handles);
            ClearsSelection = true;
        }

        /// <summary>
        /// Asks a command's first selection, unless objects were selected before the command started, which are taken instead as
        /// AutoCAD takes them for the commands that start with "Select objects": the prompt is not asked, "N found" is written
        /// (N the objects <paramref name="only"/> accepts), and <see cref="Input"/> is the selection as if it had been picked there,
        /// so that the body reads <c>c.Input.Handles</c> after it as it does after the prompt. Where none of the objects selected
        /// before is accepted, "0 found" is written and the prompt is asked. The objects taken are used once: a second call asks.
        /// The body yields what this yields: <c>foreach (CadPrompt p in c.SelectFirst(prompt)) yield return p;</c>.
        /// </summary>
        /// <param name="prompt">The prompt asked where nothing was selected before.</param>
        /// <param name="only">Whether an object is of the kind the command works on; null accepts every object.</param>
        /// <param name="echo">Whether "N found" is written for the objects taken.</param>
        /// <returns>The prompts to yield.</returns>
        internal IEnumerable<CadPrompt> SelectFirst(
            CadPrompt prompt,
            Func<DxfEntity, bool> only = null,
            bool echo = true
        )
        {
            IReadOnlyList<string> handles = TakePreSelection(only, echo);

            if (handles.Count > 0)
            {
                Input = new CadInput(CadInputKind.Selection, default, 0.0, null, handles);
                yield break;
            }

            yield return only != null ? prompt.Filtering(only, prompt.FiltersSelection) : prompt;
        }

        /// <summary>
        /// Takes the objects selected before the command started that <paramref name="only"/> accepts, once, for a body that
        /// reads its objects its own way: they are remembered as the previous selection, the document's selection is cleared when
        /// the command ends (grips gone, as AutoCAD's), and "N found" is written.
        /// </summary>
        /// <param name="only">Whether an object is of the kind the command works on; null accepts every object.</param>
        /// <param name="echo">Whether "N found" is written.</param>
        /// <returns>The handles taken, in ordinal order; empty where nothing was selected before or none was accepted.</returns>
        internal IReadOnlyList<string> TakePreSelection(Func<DxfEntity, bool> only = null, bool echo = true)
        {
            if (_preSelected.Count == 0 || _preSelectionTaken)
            {
                return Array.Empty<string>();
            }

            _preSelectionTaken = true;
            var handles = new List<string>();

            foreach (string handle in _preSelected)
            {
                if (only == null || (Document.FindEntity(handle) is DxfEntity entity && only(entity)))
                {
                    handles.Add(handle);
                }
            }

            if (echo)
            {
                Write(Found(handles.Count));
            }

            if (handles.Count > 0)
            {
                Session.RememberSelection(handles);
            }

            ClearsSelection = true;
            return handles;
        }

        /// <summary>
        /// Asks a command's one object (PEDIT, SPLINEDIT, HATCHEDIT, TEXTEDIT), unless exactly one object was selected before the
        /// command started, which is taken instead without a word, as AutoCAD takes it: the prompt is not asked and
        /// <see cref="Input"/> is that object picked there. Where several were selected, or the one is not accepted, the prompt is
        /// asked and the selection is left as it is. The object is taken once: a second call asks.
        /// </summary>
        /// <param name="prompt">The prompt asked where no single object was selected before.</param>
        /// <param name="only">Whether an object is of the kind the command works on; null accepts every object.</param>
        /// <param name="filtering">
        /// Whether the objects <paramref name="only"/> accepts are counted (SPLINEDIT takes the one spline among a mixed selection)
        /// rather than every object selected (PEDIT takes one object, a line too, which it offers to turn into a polyline).
        /// </param>
        /// <returns>The prompts to yield.</returns>
        internal IEnumerable<CadPrompt> SelectOneFirst(
            CadPrompt prompt,
            Func<DxfEntity, bool> only = null,
            bool filtering = false
        )
        {
            var candidates = new List<string>();

            if (!_preSelectionTaken)
            {
                foreach (string handle in _preSelected)
                {
                    if (!filtering || only == null || (Document.FindEntity(handle) is DxfEntity entity && only(entity)))
                    {
                        candidates.Add(handle);
                    }
                }
            }

            if (
                candidates.Count == 1
                && Document.FindEntity(candidates[0]) is DxfEntity one
                && (filtering || only == null || only(one))
            )
            {
                _preSelectionTaken = true;
                Session.RememberSelection(candidates);
                ClearsSelection = true;
                Input = new CadInput(CadInputKind.Selection, default, 0.0, null, candidates);
                yield break;
            }

            yield return only != null && filtering ? prompt.Filtering(only) : prompt;
        }

        /// <summary>"3 found", as AutoCAD counts the objects a selection took.</summary>
        internal static string Found(int count) => CadTexts.Plural("cmd.common.found", count);

        /// <summary>Writes a line into the history of the command line.</summary>
        /// <param name="line">The line.</param>
        public void Write(string line)
        {
            if (Tool != null)
            {
                Tool.Refusal = line;
            }
            else
            {
                Session.Write(line);
            }
        }

        /// <summary>Gets or sets what a tool of OpenCAD2D.Mgd asks of a constraint command; null for a command of its own.</summary>
        internal CadCommands.ToolConstraint Tool { get; set; }

        /// <summary>
        /// Makes an edit of the command through <see cref="CadDocument.ApplyEdit"/>; all the edits of one run are one undo step.
        /// A refusal or failure is written into the history.
        /// </summary>
        /// <param name="planned">The changes planned to existing entities; null or empty where it only adds.</param>
        /// <param name="apply">Writes the change.</param>
        /// <returns>What came of it.</returns>
        public CadEditResult Apply(IReadOnlyList<CadEditRecord> planned, Action<CadEditScope> apply) =>
            // A tool's edit is no command's: it joins the step the tool's transaction has open.
            Tool != null
                ? Session.Document.ApplyEdit(Command.Name, planned, apply)
            : _together != null ? Session.Join(_together, planned, apply)
            : Session.Apply(Command.Name, planned, apply);

        /// <summary>
        /// Runs work whose calls of <see cref="Apply"/> are made as one edit of the document, one change announced and one set of
        /// follow-ups for them all: QDIM's 500 dimensions are one change, not 1,000. Each call writes at once and gives what it
        /// made, so that the next can use it. It is for work that adds entities and changes only what it added (a dimension made,
        /// then tied to its objects): a call that plans a change to an entity the drawing held before throws
        /// <see cref="InvalidOperationException"/>, since what <see cref="CadDocument.ApplyEdit"/> does around such a change (the
        /// owner, the hatch and layer bookkeeping) is done once for the whole and not for each call. Where the work makes nothing, nothing is announced and no step is
        /// made. Where the work throws, all it wrote is taken back. Calls may nest: each gives back the edit it found.
        /// </summary>
        /// <param name="work">What makes the edits.</param>
        /// <returns>What came of the one edit.</returns>
        internal CadEditResult ApplyTogether(Action work) =>
            Session.Apply(
                Command.Name,
                null,
                s =>
                {
                    CadEditScope outer = _together;
                    _together = s;

                    try
                    {
                        work();
                    }
                    finally
                    {
                        _together = outer;
                    }
                },
                quietIfEmpty: true
            );

        /// <summary>
        /// Opens the command's undo step now, so that edits made through the document's own methods (<see cref="CadLayerEditor"/>,
        /// <see cref="CadGrips"/>, <see cref="CadPropertyEditor"/>) join it rather than being steps of their own.
        /// </summary>
        public void OpenUndoStep() => Session.EnsureGroup(Command.Name);

        /// <summary>
        /// Closes the command's undo step opened so far, so that its edits up to now are one step and those it makes next
        /// another, as TEXTEDIT makes one step of each text it edits.
        /// </summary>
        public void CloseUndoStep() => Session.CloseGroup();

        /// <summary>Gets a number kept from a run of a command before, as the radius CIRCLE offers next.</summary>
        /// <param name="key">The name it is kept under.</param>
        /// <param name="fallback">The value where none is kept.</param>
        /// <returns>The number.</returns>
        public double Remembered(string key, double fallback) =>
            Session.Remembered.TryGetValue(key, out double value) ? value : fallback;

        /// <summary>The draw order places a fence or a crossing box gathers over its edits, to be written once after the last; null otherwise.</summary>
        internal CadDrawPlaces Places { get; set; }

        /// <summary>Keeps a number for the next run of a command.</summary>
        /// <param name="key">The name it is kept under.</param>
        /// <param name="value">The number.</param>
        public void Remember(string key, double value) => Session.Remembered[key] = value;

        /// <summary>Writes a length as the command line writes one: to 4 places.</summary>
        /// <param name="value">The length.</param>
        /// <returns>The text.</returns>
        public static string Length(double value) =>
            (Math.Abs(value) < 5E-5 ? 0.0 : value).ToString("0.0000", CultureInfo.InvariantCulture);

        /// <summary>How an area is written under Engineering or Architectural LUNITS (3 or 4).</summary>
        internal enum AreaStyle
        {
            /// <summary>AREA command and LIST of polylines: <c>100.00 square in. (0.6944 square ft.)</c>.</summary>
            Full,

            /// <summary>LIST of CIRCLE: right-aligned to 9 chars + <c> sq in (0.5454 sq ft)</c>.</summary>
            Circle,

            /// <summary>LIST of REGION: left-aligned to 9 chars + <c> sq in (0.6944 sq ft)</c>.</summary>
            Region,

            /// <summary>LIST of ELLIPSE: <c>78.54 sq in (0.55 sq ft)</c> (same places for sq ft as sq in).</summary>
            Ellipse,

            /// <summary>LIST of HATCH: <c>100.00sq in (0.6944 sq ft)</c>.</summary>
            Hatch,
        }

        /// <summary>
        /// Writes a length in the drawing's LUNITS, LUPREC and UNITMODE, ignoring DIMZIN (zero feet and zero inches kept,
        /// as AutoCAD 2021's inquiry commands DIST, ID, AREA, LIST, MEASUREGEOM and STATUS write lengths).
        /// </summary>
        internal static string FormatLength(DxfDatabase database, double value) =>
            CadUnits.Length(value, database.Lunits, database.Luprec, database.Unitmode != 0);

        /// <summary>Writes a length in the current drawing's LUNITS, LUPREC and UNITMODE.</summary>
        internal string FormatLength(double value) => FormatLength(Database, value);

        /// <summary>
        /// Writes a counted angle (already adjusted for ANGBASE/ANGDIR where applicable) in the drawing's AUNITS, AUPREC
        /// and UNITMODE, ignoring DIMZIN, as AutoCAD 2021's inquiry commands write angles; a value of DIMZIN given is followed,
        /// as the words of an angle constraint follow the drawing's.
        /// </summary>
        internal static string FormatAngle(DxfDatabase database, double countedRadians, int dimzin = 0)
        {
            int aunits = ClampAunits(database.Aunits);
            int auprec = ClampPrecision(database.Auprec, 8);
            return Lisp.LispUnits.Angtos(
                countedRadians,
                aunits,
                auprec,
                dimzin,
                angbase: 0.0,
                angdir: false,
                unitmode: database.Unitmode != 0
            );
        }

        /// <summary>Writes a counted angle in the current drawing's AUNITS, AUPREC and UNITMODE.</summary>
        internal string FormatAngle(double countedRadians) => FormatAngle(Database, countedRadians);

        /// <summary>Writes a measured angle as MEASUREGEOM writes it: appending <c>°</c> only when AUNITS is 0.</summary>
        internal string FormatMeasureAngle(double countedRadians) =>
            FormatAngle(countedRadians) + (ClampAunits(Database.Aunits) == 0 ? "°" : string.Empty);

        /// <summary>Writes a fixed decimal number to <paramref name="precision"/> places using AutoCAD's half-away-from-zero rounding.</summary>
        internal static string FormatFixed(double value, int precision) =>
            Lisp.LispUnits.Rtos(value, 2, ClampPrecision(precision, 15), dimzin: 1, unitmode: false);

        /// <summary>Writes an area in the drawing's LUNITS, LUPREC and UNITMODE.</summary>
        internal static string FormatArea(DxfDatabase database, double value, AreaStyle style = AreaStyle.Full)
        {
            int lunits = ClampLunits(database.Lunits);
            int luprec = ClampPrecision(database.Luprec, 8);

            if (lunits != 3 && lunits != 4)
            {
                string plain = FormatLength(database, value);
                return style == AreaStyle.Circle ? plain.PadLeft(9) : plain;
            }

            // Measured in AutoCAD 2021: Architectural uses 0/1/1/1/2/2/2/3/3 decimals for LUPREC 0..8; Engineering uses LUPREC.
            int sqInPlaces = lunits == 3 ? luprec : (luprec + 2) / 3;
            int sqFtPlaces = style == AreaStyle.Ellipse ? sqInPlaces : sqInPlaces + 2;
            string sqIn = FormatFixed(value, sqInPlaces);
            string sqFt = FormatFixed(value / 144.0, sqFtPlaces);

            switch (style)
            {
                case AreaStyle.Circle:
                    return CadTexts.Format("cmd.command-context.sq-in-sq-ft", sqIn.PadLeft(9), sqFt);
                case AreaStyle.Region:
                    return CadTexts.Format("cmd.command-context.sq-in-sq-ft", sqIn.PadRight(9), sqFt);
                case AreaStyle.Ellipse:
                    return CadTexts.Format("cmd.command-context.sq-in-sq-ft", sqIn, sqFt);
                case AreaStyle.Hatch:
                    return CadTexts.Format("cmd.command-context.sq-in-sq-ft-2", sqIn, sqFt);
                default:
                    return CadTexts.Format("cmd.command-context.square-in-square-ft", sqIn, sqFt);
            }
        }

        /// <summary>Writes an area in the current drawing's LUNITS, LUPREC and UNITMODE.</summary>
        internal string FormatArea(double value, AreaStyle style = AreaStyle.Full) =>
            FormatArea(Database, value, style);

        /// <summary>
        /// Writes a volume in the drawing's LUNITS and LUPREC: plain fixed decimals to LUPREC places for every LUNITS
        /// (1–5, ignoring DIMZIN), appending <c> cu in</c> in Engineering (3) and Architectural (4) units, as AutoCAD
        /// 2021's MEASUREGEOM Volume writes volumes.
        /// </summary>
        internal static string FormatVolume(DxfDatabase database, double value)
        {
            int lunits = ClampLunits(database.Lunits);
            int luprec = ClampPrecision(database.Luprec, 8);
            string number = FormatFixed(value, luprec);
            return lunits == 3 || lunits == 4 ? CadTexts.Format("cmd.command-context.cu-in", number) : number;
        }

        /// <summary>Writes a volume in the current drawing's LUNITS and LUPREC.</summary>
        internal string FormatVolume(double value) => FormatVolume(Database, value);

        private static int ClampLunits(int lunits) => lunits >= 1 && lunits <= 5 ? lunits : 2;

        private static int ClampAunits(int aunits) => aunits >= 0 && aunits <= 4 ? aunits : 0;

        private static int ClampPrecision(int precision, int max) => Math.Max(0, Math.Min(max, precision));

        /// <summary>
        /// "Select objects:" (or its words as given) that says the objects on a locked layer each pick or window took right after
        /// its "N found" line, as AutoCAD 2021 says them; <see cref="Unlocked(IReadOnlyList{string})"/> then leaves them out without saying them again.
        /// </summary>
        private CadPrompt AskingObjects(string message = null, IReadOnlyList<string> keywords = null)
        {
            _lockedSaid = false;
            CadPrompt prompt =
                keywords == null
                    ? CadPrompt.ForSelection(message)
                    : CadPrompt.ForSelection(message ?? CadTexts.Get("cmd.common.select-objects"), keywords);
            return prompt.WhenFound(ReportLocked).LeavingOutLocked();
        }

        /// <summary>
        /// Whether an entity in <paramref name="document"/> lies on a locked layer and is not held outside an active REFEDIT working set.
        /// </summary>
        internal static bool IsOnLockedLayer(
            CadDocument document,
            DxfEntity entity,
            string handle,
            Func<string, bool> refEditLocked
        ) =>
            entity != null
            && (refEditLocked == null || !refEditLocked(handle))
            && CadLayerEditor.IsLocked(document.Database, entity.Layer);

        /// <summary>
        /// Says how many of the objects just found lie on a locked layer right after their "N found" line, as AutoCAD 2021
        /// does, and remembers that it has been said so <see cref="Unlocked(IReadOnlyList{string})"/> does not say it again.
        /// </summary>
        internal void ReportLocked(IReadOnlyList<string> found)
        {
            int locked = Session.LockedAmongFound ?? CountOnLockedLayers(found);

            if (locked > 0)
            {
                Write(LockedLine(locked));
                _lockedSaid = true;
            }
        }

        private int CountOnLockedLayers(IReadOnlyList<string> found)
        {
            int locked = 0;

            // The objects outside the working set of a reference edited in place cannot be selected, as AutoCAD's REFEDIT locks them.
            Func<string, bool> held = Document.RefEditLockTest();

            foreach (string handle in found)
            {
                if (IsOnLockedLayer(Document, Document.FindEntity(handle), handle, held))
                {
                    locked++;
                }
            }

            return locked;
        }

        // Whether AskingObjects' prompt has said the objects on a locked layer already, so that Unlocked does not say them again.
        private bool _lockedSaid;

        /// <summary>"1 was on a locked layer.", or "3 were on a locked layer.".</summary>
        internal static string LockedLine(int locked) => CadTexts.Plural("cmd.common.locked", locked);

        /// <summary>The handles of entities not on a locked layer, saying how many were unless the selection said them as it took them.</summary>
        internal IReadOnlyList<string> Unlocked(IReadOnlyList<string> handles) => Unlocked(handles, out _);

        /// <summary>
        /// The handles of entities not on a locked layer, saying how many were unless the selection said them as it took them
        /// or <paramref name="quiet"/> is true, and reporting the count of skipped locked-layer entities.
        /// </summary>
        internal IReadOnlyList<string> Unlocked(IReadOnlyList<string> handles, out int locked, bool quiet = false)
        {
            bool said = _lockedSaid;
            _lockedSaid = false;
            List<string> kept = OnOpenLayers(Document, handles, out locked);

            if (locked > 0 && !said && !quiet)
            {
                Write(LockedLine(locked));
            }

            kept.Sort(StringComparer.OrdinalIgnoreCase);
            return kept;
        }

        /// <summary>Whether <see cref="OnOpenLayers"/> could leave an object out of a drawing: a layer is locked or a reference is edited in place.</summary>
        internal static bool CouldLeaveOut(CadDocument document)
        {
            if (document.RefEditLockTest() != null)
            {
                return true;
            }

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                if (layer.IsLocked)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The handles of entities that exist, are not held outside the working set of a reference edited in place and are not on a
        /// locked layer, in the order given, saying nothing: the objects a command that took <paramref name="handles"/> changes, which
        /// a ghost of it shows as well. <paramref name="locked"/> is how many were left out for a locked layer.
        /// </summary>
        internal static List<string> OnOpenLayers(CadDocument document, IEnumerable<string> handles, out int locked)
        {
            var kept = new List<string>();
            locked = 0;

            // The objects outside the working set of a reference edited in place cannot be selected, as AutoCAD's REFEDIT locks them.
            Func<string, bool> held = document.RefEditLockTest();

            foreach (string handle in handles)
            {
                DxfEntity entity = document.FindEntity(handle);

                if (entity == null || (held != null && held(handle)))
                {
                    continue;
                }

                if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
                {
                    locked++;
                    continue;
                }

                kept.Add(handle);
            }

            return kept;
        }
    }
}
