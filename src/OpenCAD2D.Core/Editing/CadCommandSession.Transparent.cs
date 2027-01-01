using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// PAN, ZOOM, CAL, SETVAR, the settings ORTHO, ELEV, POLAR, OSNAP, -OSNAP, GRID and SNAP, DIST, ID, LAYER, COLOR, LINETYPE, LWEIGHT,
    /// UNITS, STYLE, DIMSTYLE, PTYPE, BASE, MATCHPROP, FILTER, QUICKCALC, TOOLPALETTES, ADCENTER, DSETTINGS, INPUTSEARCHOPTIONS,
    /// TEXTSCR, SCRIPT, HELP, FASTSEL, FSMODE and the name of any system variable run inside another command, as AutoCAD 2021
    /// runs 'PAN and 'ZOOM: typed with an apostrophe at any prompt
    /// but one for text, they ask their own prompts after "&gt;&gt;", and once they end the command they interrupted writes
    /// "Resuming LINE command." and asks its prompt again, the objects "Select objects:" gathered still gathered. One nests
    /// in the other, 'ZOOM in a transparent PAN, as AutoCAD's does; 'ZOOM at ZOOM's own prompt is refused with ZOOM's words.
    /// A transparent CAL ends by typing its value at the prompt the command interrupted waits at, a point as 11,21,0 or a
    /// distance as 7 (<see cref="CadCommandContext.TransparentResult"/>), and a transparent FILTER joins its filtered handles
    /// to an interrupted "Select objects:" prompt (<see cref="CadCommandContext.TransparentSelection"/>), as AutoCAD 2021 does;
    /// 'FASTSEL gives it what touches the object picked in the same way.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The commands that run inside another, as AutoCAD's transparent PAN, ZOOM, CAL, SETVAR and the settings ORTHO, POLAR,
        // OSNAP, GRID and SNAP, the inquiries DIST and ID, the settings LAYER, COLOR, LINETYPE, LWEIGHT, UNITS, STYLE, DIMSTYLE,
        // PTYPE, BASE, MATCHPROP, FILTER, QUICKCALC, DSETTINGS, INPUTSEARCHOPTIONS, TEXTSCR, SCRIPT and HELP, whose lines go to the prompt of the command
        // it ran inside; a system variable's name is transparent too (see TryTransparent).
        private static readonly string[] Transparents =
        {
            "PAN",
            "-PAN",
            "REDRAW",
            "REDRAWALL",
            "ZOOM",
            "CAL",
            "SETVAR",
            "OSNAP",
            "-OSNAP",
            "ORTHO",
            "ELEV",
            "POLAR",
            "GRID",
            "SNAP",
            "DIST",
            "ID",
            "LAYER",
            "-LAYER",
            "LAYERCLOSE",
            "COLOR",
            "-COLOR",
            "LINETYPE",
            "-LINETYPE",
            "LWEIGHT",
            "-LWEIGHT",
            "UNITS",
            "-UNITS",
            "STYLE",
            "-STYLE",
            "DIMSTYLE",
            "PTYPE",
            "BASE",
            "MATCHPROP",
            "FILTER",
            "QUICKCALC",
            "TOOLPALETTES",
            "TOOLPALETTESCLOSE",
            "ADCENTER",
            "ADCCLOSE",
            "BLOCKSPALETTE",
            "BLOCKSPALETTECLOSE",
            "DSETTINGS",
            "INPUTSEARCHOPTIONS",
            "-INPUTSEARCHOPTIONS",
            "TEXTSCR",
            "SPACETRANS",
            "SCRIPT",
            "RESUME",
            "HELP",
            "FASTSEL",
            "FSMODE",
        };

        // Dialog commands whose transparent form runs on the command line: COLOR, LINETYPE and LWEIGHT always map to
        // their "-" forms; LAYER and UNITS map to their "-" forms when no UI host is attached or when fed from a script,
        // AutoLISP or a program (Remote, tools, MCP), while interactive 'LAYER opens the modeless Layer Properties
        // Manager palette and interactive 'UNITS opens the Drawing Units dialog.
        private static readonly Dictionary<string, string> TransparentForms = new Dictionary<string, string>
        {
            ["LAYER"] = "-LAYER",
            ["COLOR"] = "-COLOR",
            ["LINETYPE"] = "-LINETYPE",
            ["LWEIGHT"] = "-LWEIGHT",
            ["UNITS"] = "-UNITS",
        };

        // How many commands may wait inside one another, the one running among them, as AutoCAD 2021 allows.
        private const int NestingLimit = 4;

        // AutoCAD 2021's refusal when a non-transparent command is invoked with an apostrophe inside another command.
        private static readonly string CannotInvokeTransparently = CadTexts.Get("cmd.common.transparent-refused");

        // Default command/variable lookup when no drawing session is open (for tool palette tooltips).
        private static readonly Lazy<CadCommandRegistry> DefaultRegistry = new Lazy<CadCommandRegistry>(
            CadCommandRegistry.CreateDefault
        );

        // The commands a transparent one interrupted, the one it returns to last.
        private readonly Stack<Suspended> _suspended = new Stack<Suspended>();

        /// <summary>Gets whether the command running was started inside another, as 'ZOOM typed at LINE's next point.</summary>
        public bool IsTransparent => _suspended.Count > 0;

        /// <summary>Gets the command a transparent one interrupted last, null when none is.</summary>
        internal CadCommand Interrupted => _suspended.Count > 0 ? _suspended.Peek().Command : null;

        /// <summary>Gets the prompt the transparent command running was typed at, null when none is interrupted.</summary>
        internal CadPrompt InterruptedPrompt => _suspended.Count > 0 ? _suspended.Peek().Prompt : null;

        /// <summary>
        /// Gets whether a transparent command typed now (<c>'PAN</c>) would run inside the command waiting: a command waits at a
        /// prompt that does not take text, and it is not nested as deep as AutoCAD 2021 allows. False at the Command prompt,
        /// at TEXT's "Enter text:" and any other prompt for text, and where a value is being set for a window. It is true at
        /// ZOOM's own prompt too, where <c>'ZOOM</c> is refused, in ZOOM's words.
        /// </summary>
        public bool CanRunTransparent =>
            _captured == null
            && Prompt != null
            && Prompt.Kind != CadPromptKind.String
            && _suspended.Count + 1 < NestingLimit;

        /// <summary>
        /// 'PAN or 'ZOOM typed at a prompt: the command waiting is put aside and the transparent one runs. Another command
        /// typed with an apostrophe is "** That command may not be invoked transparently **", the text then going to the
        /// prompt as typed, as AutoCAD's; a name no command has goes to the prompt alone, unless it is a system variable's,
        /// which asks its new value as SETVAR does ('PDMODE). A fifth command inside four is "Commands may not be nested more
        /// than 4 deep", the text again going to the prompt.
        /// </summary>
        /// <returns>Whether the text was taken here.</returns>
        private bool TryTransparent(string text) => TryTransparent(text, null, out _);

        private bool TryTransparent(string text, CadTool tool, out bool started)
        {
            started = false;
            string typed = text.Trim();

            // A value set for a window is the text of a value, never a command to run inside SETVAR.
            if (_captured != null)
            {
                return false;
            }

            if (Prompt == null || Prompt.Kind == CadPromptKind.String || typed.Length < 2 || typed[0] != '\'')
            {
                return false;
            }

            // The _ and . that menus and routines put in front of the name (<c>'_.ZOOM</c>) are taken off, as for any typed name.
            string named = StripPrefixes(typed.Substring(1), out bool forceBuiltIn);
            CadCommand command = CommandNamed(named, forceBuiltIn);

            if (command == null && Registry.FindByName(named) == null)
            {
                CadCommand byAlias = Demanded(Registry.Find(named));
                command = byAlias != null && (forceBuiltIn || !Hides(byAlias)) ? byAlias : null;
            }

            // A variable's name is a transparent command of its own: it asks its new value, in SETVAR's words.
            if (command == null && Registry.FindVariable(named) is CadSystemVariable variable)
            {
                if (forceBuiltIn || !IsUndefined(variable.Name))
                {
                    command = new CadCommand(variable.Name, c => CadCommands.TypedVariable(c, variable));
                }
            }
            else if (
                command != null
                && (
                    (Array.IndexOf(Transparents, command.Name) < 0 && !command.IsTransparent)
                    || (command.Name == "FILTER" && IsCommandActive("FILTER"))
                )
            )
            {
                // AutoCAD 2021: a transparent built-in ('ID) wins over c:id, whereas a non-transparent built-in
                // ('CIRCLE) yields to a user-defined (defun c:circle ...) when invoked transparently.
                if (CanRunTransparentLisp(named))
                {
                    return RunTransparentLispCommand(typed, named);
                }

                Write(CannotInvokeTransparently);
                return false;
            }

            if (command == null)
            {
                if (CanRunTransparentLisp(named))
                {
                    return RunTransparentLispCommand(typed, named);
                }

                return false;
            }

            if (_suspended.Count + 1 >= NestingLimit)
            {
                Write(CadTexts.Format("cmd.transparent.commands-may-not-be-nested-more", NestingLimit));
                return false;
            }

            if (
                TransparentForms.TryGetValue(command.Name, out string form)
                && (
                    (command.Name != "UNITS" && command.Name != "LAYER")
                    || UiRequested == null
                    || _scriptFeeding
                    || _lispFeeding
                    || _programFeeding
                )
            )
            {
                command = Registry.Find(form) ?? command;
            }

            string echo = Prompt.Echo(typed);

            // ZOOM's prompt takes no ZOOM of its own, as AutoCAD's refuses it with these words; its real-time mode takes one, the
            // Zoom Window and Zoom Extents of its shortcut menu.
            if (
                command.Name == "ZOOM"
                && Current != null
                && Current.Name == "ZOOM"
                && Prompt.Realtime == CadRealtimeMode.None
            )
            {
                Invalid(CadCommands.ZoomRefusal, echo);
                return true;
            }

            Write(echo);
            _suspended.Push(new Suspended(this, saveGathering: true));
            started = true;
            Clear();
            CadCommand running = tool == null ? command : CadToolRun.Wrap(command, tool);
            Current = running;
            _context = new CadCommandContext(this, running, Array.Empty<string>());
            RaiseCommandStarts(running);

            StartBody(running);
            return true;
        }

        /// <summary>
        /// Gets whether a command or system variable name (or alias, with optional <c>_</c>/<c>.</c> prefixes) can run
        /// transparently inside another command.
        /// </summary>
        internal static bool IsTransparentName(CadCommandRegistry registry, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            CadCommandRegistry lookup = registry ?? DefaultRegistry.Value;
            string named = WithoutPrefixes(name);
            CadCommand command = lookup.Find(named);

            if (command == null)
            {
                return lookup.FindVariable(named) != null;
            }

            return command.IsTransparent || Array.IndexOf(Transparents, command.Name) >= 0;
        }

        /// <summary>Gets whether the named command is currently running or suspended on the transparent stack.</summary>
        private bool IsCommandActive(string name)
        {
            if (Current != null && string.Equals(Current.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (Suspended frame in _suspended)
            {
                if (
                    frame.Command != null
                    && string.Equals(frame.Command.Name, name, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a user-defined <c>defun c:</c> command may run transparently right now (not reentering LISP).</summary>
        private bool CanRunTransparentLisp(string named) =>
            !_refeeding && !_lispFeeding && _lisp != null && !_lisp.IsEvaluating && _lisp.IsCommand(named);

        /// <summary>
        /// Runs a <c>defun c:name</c> transparently inside an active command (<c>'name</c>), matching AutoCAD 2021:
        /// runs with the outer command still active (no <c>Resuming</c> line, <c>CMDACTIVE=1</c>), supports interactive
        /// <c>get*</c> waits via <see cref="StartLispWait"/>, and feeds any returned point/number/string/selection back to
        /// the interrupted prompt.
        /// </summary>
        private bool RunTransparentLispCommand(string typed, string named)
        {
            Write(Prompt.Echo(typed));
            _lispStep = false;
            _lispStepName = named.ToUpperInvariant();
            _lispPrefix = null;

            CadCommand interrupted = Current;
            _lispAnswers = true;
            _lispTyped = true;
            RaiseLispStarts("(C:" + named.ToUpperInvariant() + ")");
            Document.EnsureReferenceStyles();
            LispResult result = Lisp.RunCommand(named);
            _lispTyped = false;

            LispContinue(result, RaiseLispEnds);

            if (result.IsWaiting)
            {
                return true;
            }

            Changed();

            if (!result.Failed && Prompt != null && ReferenceEquals(Current, interrupted))
            {
                FeedLispAnswer(result.Value);
            }

            return true;
        }

        /// <summary>The name of PAN or ZOOM (or a <c>defun c:</c> command) typed with an apostrophe at the Command prompt without it, ZOOM for 'ZOOM; null for any other text.</summary>
        private string WithoutApostrophe(string name)
        {
            if (name.Length < 2 || name[0] != '\'')
            {
                return null;
            }

            // The _ and . that menus and routines put in front of the name ('_.ZOOM) are taken off.
            string named = WithoutPrefixes(name.Substring(1));
            return
                IsTransparentName(Registry, named)
                || (_lisp != null && _lisp.IsCommand(named) && Registry.FindByName(named) == null)
                ? named
                : null;
        }

        /// <summary>
        /// The end of a transparent command: its own undo step closed where it opened one, the command it interrupted given
        /// back as it was, "Resuming LINE command." written. Esc ends the commands it interrupted too.
        /// </summary>
        private void EndTransparent(CadCommandOutcome outcome)
        {
            Suspended outer = _suspended.Pop();
            CadCommand ended = Current;
            bool resumes = _lispPause && _pauseCommand != null && ReferenceEquals(ended, _pauseCommand);

            // A form of AutoLISP typed at a prompt that waited for the user ends by answering the prompt with its value, as
            // L1's decision 9 says; the command it interrupted does not end with it, nor does it say it is resuming.
            object lispValue = outer.ForLisp ? _lispValue : null;
            string result = outer.Silent ? null : _context?.TransparentResult;
            IReadOnlyList<string> transparentSelection = outer.Silent ? null : _context?.TransparentSelection;
            _lispValue = null;

            if (outer.Nested)
            {
                NestedOutcome = outcome;
            }

            if (_grouped && !outer.Grouped)
            {
                CloseGroup();
            }

            try
            {
                _body?.Dispose();
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "CadCommandSession: the command " + Current?.Name + " failed to end.",
                    exception
                );
            }

            outer.Restore(this);

            if (outer.Nested)
            {
                ClearGathering();
            }

            RaiseCommandEnds(ended, outcome);

            // Esc ends the commands a transparent one interrupted; Esc at a command a host nested ends the host's command too, unless
            // the host itself ended the nested one (EndNested).
            if (outcome == CadCommandOutcome.Cancelled && (!outer.Silent || (outer.Nested && !outer.Abandoned)))
            {
                // A tool's question is told the Esc and its code goes on, as at its own prompt.
                if (Prompt?.IsAskedByCode == true && _ending == null)
                {
                    _context.Input = CadInput.Escaped;
                    Advance();
                    return;
                }

                Finish(CadCommandOutcome.Cancelled);
                return;
            }

            if (!outer.Silent)
            {
                Write(CadTexts.Format("cmd.transparent.resuming-command", Current.Name));
            }

            Changed();

            if (resumes)
            {
                ResumePause(outcome);
            }

            // The wait of a routine that this one carried ended with it: the routine is told once the command it interrupted is back.
            RunLispCancel();

            // The lines of a SCRIPT that ran here are read at the prompt that was waiting.
            RunQueuedScript(outcome);

            // 'CAL's value, or the value returned by an AutoLISP form typed at the prompt, answers the prompt that was waiting.
            if (outer.ForLisp)
            {
                if (lispValue != null)
                {
                    FeedLispAnswer(lispValue);
                }
                else if (
                    !IsLispWaiting
                    && !_scriptFeeding
                    && Prompt != null
                    && ReferenceEquals(Prompt, _shownPrompt)
                    && CommandEchoOn
                )
                {
                    // The routine ended with its command still at the prompt a get function wrote after: it is written
                    // again (AutoCAD 2021, c56).
                    _shownPrompt = null;
                    Write(Prompt.Text);
                }

                // The form that ran here may be the routine whose point of command still waits.
                OpenPendingWindow();
                FlushDeferredLispNoticesAfterPrompt();
            }
            else if (result != null)
            {
                Feed(result);
            }
            else if (
                transparentSelection != null
                && transparentSelection.Count > 0
                && Prompt != null
                && Prompt.Kind == CadPromptKind.Selection
                && _option == null
            )
            {
                GatherWhole(new List<string>(transparentSelection), expandGroups: false);
            }
        }

        /// <summary>Whether a failing transparent command shares the undo step of the command it interrupted, which it then leaves open.</summary>
        private bool SharesGroup => _suspended.Count > 0 && _suspended.Peek().Grouped;

        /// <summary>
        /// When a transparent command opens its first undo group lazily, opens the outermost interrupted non-silent
        /// command's group instead and marks every interrupted transparent frame <see cref="Suspended.Grouped"/> so all
        /// edits join that outer command's single undo step, matching AutoCAD 2021.
        /// </summary>
        private string JoinOuterTransparentGroup(string name)
        {
            string outer = null;

            foreach (Suspended frame in _suspended)
            {
                if (frame.Silent)
                {
                    break;
                }

                frame.Grouped = true;

                if (frame.Command != null)
                {
                    outer = frame.Command.Name;
                }
            }

            return outer ?? name;
        }

        /// <summary>The state of a prompt half answered, put aside for a transparent command that starts with none.</summary>
        private void Clear()
        {
            _band.Clear();
            _asked = null;
            _clarifyFor = null;
            _option = null;
            _removing = false;
            _single = false;
            _auto = false;
            _multiple = null;
            _windowFirst = null;
            _windowInSelection = false;
            _windowWritten = false;
            _secondFor = null;
            _secondFrom = null;
            _modifiers.Clear();
            _trackPoints.Clear();
            AngleOverride = null;
            SnapOverride = null;
            CustomSnapOverride = null;
        }

        /// <summary>A command a transparent one interrupted, with the state of its prompt.</summary>
        private sealed class Suspended
        {
            private readonly CadCommand _command;
            private readonly IEnumerator<CadPrompt> _body;
            private readonly CadCommandContext _context;
            private readonly CadPrompt _prompt;
            private readonly List<GeoPoint2> _band;
            private readonly CadPrompt _asked;
            private readonly CadPrompt _clarifyFor;
            private readonly string _option;
            private readonly bool _removing;
            private readonly bool _single;
            private readonly bool _auto;
            private readonly List<GeoPoint2> _multiple;
            private readonly CadPrompt _windowFirst;
            private readonly bool _windowInSelection;
            private readonly string _windowAfter;
            private readonly bool _windowWritten;
            private readonly CadPrompt _secondFor;
            private readonly GeoPoint2? _secondFrom;
            private readonly double _secondFromZ;
            private readonly GeoPoint3 _secondLast;
            private readonly List<PointModifier> _modifiers;
            private readonly List<GeoPoint2> _trackPoints;
            private readonly double? _angleOverride;
            private readonly CadSnapModes? _snapOverride;
            private readonly Plugins.CadCustomSnap _customSnapOverride;
            private readonly GeoPoint2 _lastPoint;
            private readonly double _lastPointZ;
            private readonly bool _saveGathering;
            private readonly List<string> _gathered;
            private readonly List<string> _pickOrder;
            private readonly List<KeyValuePair<string, GeoPoint2>> _clicks;
            private readonly Dictionary<string, CadSelectionHow> _how;
            private readonly List<string> _whole;
            private readonly List<KeyValuePair<string, SelectionBox>> _windows;
            private readonly List<string> _unwindowed;
            private readonly List<Tuple<string, IReadOnlyList<GeoPoint2>>> _crossingPolygons;
            private readonly List<string> _firstNotCrossing;
            private readonly int _gatherPicks;
            private readonly bool _pointPicked;
            private readonly List<KeyValuePair<List<string>, List<string>>> _steps;
            private readonly CadCommand _lispStarted;
            private bool _outerGatheringCleared;

            /// <summary>Gets the context of the command that was running.</summary>
            internal CadCommandContext Context => _context;

            /// <summary>Gets the command that was running.</summary>
            internal CadCommand Command => _command;

            /// <summary>Gets the prompt the command was waiting at.</summary>
            internal CadPrompt Prompt => _prompt;

            internal Suspended(CadCommandSession session, bool saveGathering = false)
            {
                _command = session.Current;
                _body = session._body;
                _context = session._context;
                _prompt = session.Prompt;
                _band = new List<GeoPoint2>(session._band);
                _asked = session._asked;
                _clarifyFor = session._clarifyFor;
                _option = session._option;
                _removing = session._removing;
                _single = session._single;
                _auto = session._auto;
                _multiple = session._multiple;
                _windowFirst = session._windowFirst;
                _windowInSelection = session._windowInSelection;
                _windowAfter = session._windowAfter;
                _windowWritten = session._windowWritten;
                _secondFor = session._secondFor;
                _secondFrom = session._secondFrom;
                _secondFromZ = session._secondFromZ;
                _secondLast = session._secondLast;
                _modifiers = new List<PointModifier>(session._modifiers);
                _trackPoints = new List<GeoPoint2>(session._trackPoints);
                _angleOverride = session.AngleOverride;
                _snapOverride = session.SnapOverride;
                _customSnapOverride = session.CustomSnapOverride;
                _lastPoint = session.LastPoint;
                _lastPointZ = session.LastPointZ;
                Grouped = session._grouped;
                _lispStarted = session._lispStarted;
                _saveGathering = saveGathering;

                if (saveGathering)
                {
                    _gathered = new List<string>(session._gathered);
                    _pickOrder = new List<string>(session._pickOrder);
                    _clicks = new List<KeyValuePair<string, GeoPoint2>>(session._clicks);
                    _how = new Dictionary<string, CadSelectionHow>(session._how, StringComparer.OrdinalIgnoreCase);
                    _whole = new List<string>(session._whole);
                    _windows = new List<KeyValuePair<string, SelectionBox>>(session._windows);
                    _unwindowed = new List<string>(session._unwindowed);
                    _crossingPolygons = new List<Tuple<string, IReadOnlyList<GeoPoint2>>>(session._crossingPolygons);
                    _firstNotCrossing = new List<string>(session._firstNotCrossing);
                    _gatherPicks = session._gatherPicks;
                    _pointPicked = session._pointPicked;
                    _steps = new List<KeyValuePair<List<string>, List<string>>>(session._steps);
                }
            }

            /// <summary>
            /// Returns true once when this frame saved the outer selection gathering and the inner command or AutoLISP wait is
            /// asking its first selection or entity prompt, so the outer gathering is cleared once and restored on resume.
            /// </summary>
            internal bool TakeOuterGatheringClear()
            {
                if (!_saveGathering || _outerGatheringCleared)
                {
                    return false;
                }

                _outerGatheringCleared = true;
                return true;
            }

            /// <summary>Gets or sets whether the command had opened its undo step, which the transparent one then shares.</summary>
            internal bool Grouped { get; set; }

            /// <summary>Gets or sets whether what interrupted the command is a form of AutoLISP that waits for the user, not a transparent command.</summary>
            internal bool ForLisp { get; set; }

            /// <summary>Gets or sets whether what interrupted the command is a command its host nested in it (<see cref="BeginNested"/>).</summary>
            internal bool Nested { get; set; }

            /// <summary>Gets or sets whether what interrupted the command is a <c>command-s</c> call running inside the same evaluation.</summary>
            internal bool ForStack { get; set; }

            /// <summary>Gets or sets whether the host ended the nested command itself, so that its Esc is not the user's.</summary>
            internal bool Abandoned { get; set; }

            /// <summary>Gets whether the command it interrupted gives its prompt back with no <c>&gt;&gt;</c> and no "Resuming" line.</summary>
            internal bool Silent => ForLisp || Nested || ForStack;

            /// <summary>Puts the command and its prompt back, the last point (LASTPOINT) as it was before the transparent command.</summary>
            /// <summary>Ends the command kept, which is not to be taken up again: its body's finally blocks run.</summary>
            internal void End() => _body?.Dispose();

            internal void Restore(CadCommandSession session)
            {
                session.Current = _command;
                session._body = _body;
                session._context = _context;
                session.Prompt = _prompt;
                session._band.Clear();
                session._band.AddRange(_band);
                session._asked = _asked;
                session._clarifyFor = _clarifyFor;
                session._option = _option;
                session._removing = _removing;
                session._single = _single;
                session._auto = _auto;
                session._multiple = _multiple;
                session._windowFirst = _windowFirst;
                session._windowInSelection = _windowInSelection;
                session._windowAfter = _windowAfter;
                session._windowWritten = _windowWritten;
                session._secondFor = _secondFor;
                session._secondFrom = _secondFrom;
                session._secondFromZ = _secondFromZ;
                session._secondLast = _secondLast;
                session._modifiers.Clear();
                session._modifiers.AddRange(_modifiers);
                session._trackPoints.Clear();
                session._trackPoints.AddRange(_trackPoints);
                session.AngleOverride = _angleOverride;
                session.SnapOverride = _snapOverride;
                session.CustomSnapOverride = _customSnapOverride;
                session.SetLastPoint(new GeoPoint3(_lastPoint.X, _lastPoint.Y, _lastPointZ));
                session._grouped = Grouped;

                if (ForStack)
                {
                    session._lispStarted = _lispStarted;
                }

                if (_saveGathering)
                {
                    session.ClearGathering();
                    session._gathered.UnionWith(_gathered);
                    session._pickOrder.AddRange(_pickOrder);
                    session._clicks.AddRange(_clicks);
                    session._how = _how;
                    session._whole.UnionWith(_whole);
                    session._windows.AddRange(_windows);
                    session._unwindowed.UnionWith(_unwindowed);
                    session._crossingPolygons.AddRange(_crossingPolygons);
                    session._firstNotCrossing.UnionWith(_firstNotCrossing);
                    session._gatherPicks = _gatherPicks;
                    session._pointPicked = _pointPicked;
                    session._steps.Clear();
                    session._steps.AddRange(_steps);
                }
            }
        }
    }
}
