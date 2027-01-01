using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>What a routine's <c>command</c> got of one of its arguments.</summary>
    internal enum LispFeed
    {
        /// <summary>The argument was taken: it started a command, answered a prompt, or had nothing to do.</summary>
        Done,

        /// <summary>The prompt refused the argument and wrote its words; the command is left at that prompt.</summary>
        Refused,

        /// <summary>The argument is no value <c>command</c> takes: a symbol, a function, a list that is no point.</summary>
        Bad,
    }

    /// <summary>
    /// What AutoLISP's <c>command</c> and <c>vl-cmdf</c> do in the session: each argument goes, in turn, to the command running
    /// or starts one, as typed (never as AutoLISP), the lines the command line would show are written when CMDECHO is 1, and
    /// a <c>PAUSE</c> lets the user answer the prompt the command asks while the routine waits.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The argument being fed is not the last of its call: a command it starts is answered by the arguments that follow, so it
        // takes no objects selected before it (AutoCAD 2021: its "Select objects:" is answered by the next argument).
        private bool _lispAnswersFollow;

        // An argument of command is being fed: it is text to the prompt, not AutoLISP.
        private bool _lispFeeding;

        // Set while an (entity point) pair of (command) is answered: CadInput.IsNamed.
        private bool _fedNamed;

        // A point of command that lies on nothing at "Select objects:" waits for what comes next (AutoCAD 2021, ss4): another
        // argument makes it "0 found", the routine giving control back makes it the first corner of a window. It belongs to the
        // command whose body asked, which a get function of the routine may put aside meanwhile.
        private GeoPoint2 _missPoint;
        private IEnumerator<CadPrompt> _missBody;

        // How the objects of the selection set an argument of command hands over were taken.
        private IReadOnlyDictionary<string, CadSelectionHow> _fedHow;

        // What the last line of the history holds that the routine's own text goes on from: the Command prompt after a command
        // of the routine ended ("Command: done7"), or the prompt of the command it left running ("Specify next point or
        // [Undo]: nil"); null for none.
        private string _lispPrefix;

        // A form was typed at the prompt of a command, and its text is the echo of that prompt, so that the first argument of
        // command that answers it does not write the prompt again.
        private bool _lispTyped;

        // The prompt of a routine's command that is written already, the routine's text or a get function's prompt after it on the
        // same line, so that what answers it is written without the prompt again (AutoCAD 2021, c56: "Specify first point: PA: 30,1").
        private CadPrompt _shownPrompt;

        // The command a routine started with command, whose end gives the Command prompt to the routine's next text.
        private CadCommand _lispStarted;

        // (initdia) was called and no command has started since: the next command the routine starts shows its dialogs. The routine
        // ending without one takes it back.
        private bool _initDialogsPending;

        // The command a routine started after (initdia) is running: it shows its dialogs as one typed at the prompt does.
        private bool _initDialogsRunning;

        // The PAUSE the routine waits at: the command whose prompt the user answers, and what to call when the routine is done.
        private bool _lispPause;
        private bool _pauseUntilEnd;
        private bool _pauseNoCancelError;
        private bool _pauseForCode;
        private CadCommand _pauseCommand;
        private Action<LispResult> _pauseFinished;

        // How many evaluations a host runs now and takes the value of at once (APPLOAD, a startup file, Application.Invoke):
        // none of them can wait for a tool's command, which then runs on a thread of its own.
        private int _hostedRuns;

        /// <summary>Gets whether the evaluation that runs now can wait, as at a <c>PAUSE</c>, for a tool's command it starts.</summary>
        internal bool CanLispWaitForCode => _hostedRuns == 0;

        /// <summary>
        /// Gets whether the command running is a tool's command whose code has still to run, or to go on after an answer, on
        /// the window's thread: <c>command</c> then waits until it asks or ends, so that what it did is there for the routine
        /// and the windows it shows are the app's.
        /// </summary>
        internal bool IsLispToWaitForCode => CanLispWaitForCode && HasLispCommand && Prompt.IsCodeAtWork;

        /// <summary>Whether CMDECHO is on, as it is until a routine or the user sets it to 0.</summary>
        private bool CommandEchoOn => !(Remembered.TryGetValue("cmdecho", out double echo) && echo == 0.0);

        /// <summary>
        /// Asks that the next command a routine starts shows its dialogs, as <c>(initdia)</c> does: FILEDIA alone then decides
        /// whether it asks for its file in a dialog, as for a command typed at the prompt. It lasts for that one command; false
        /// takes the request back, as <c>(initdia 0)</c>.
        /// </summary>
        /// <param name="on">Whether the next command shows its dialogs.</param>
        internal void InitDialogs(bool on) => _initDialogsPending = on;

        /// <summary>Whether the command running is the one a routine started after <c>(initdia)</c>, which is run as typed.</summary>
        internal bool InitDialogsRunning => _initDialogsRunning;

        /// <summary>
        /// Whether the command running is one a routine started with <c>command</c>: TEXT takes the one line it is given and
        /// COPY makes one copy, and each ends then (AutoCAD 2021, q2: <c>(command "TEXT" '(0 0) 2.5 0 "Hello")</c> ends the
        /// command; runs/hhh: COPY does not wait for a second copy), as the in-place editor that would take a second line is
        /// not there.
        /// </summary>
        internal bool RunsForLisp => _lispStarted != null && ReferenceEquals(Current, _lispStarted);

        /// <summary>
        /// Whether the prompts of a routine's <c>command</c> are muted: NOMUTT is 1 and CMDECHO is on. AutoCAD 2021 (probes g10 and
        /// g10b) then writes one line for the call, the name of the command and each argument typed with a space after it, no
        /// prompts, and the value of the routine's form follows on the same line (<c>_.CIRCLE 0,0 5 nil</c>).
        /// </summary>
        private bool PromptsMuted => CommandEchoOn && Remembered.TryGetValue("nomutt", out double mute) && mute == 1.0;

        /// <summary>Whether a command of a routine runs, as <c>command</c> feeds it: one with a prompt up that is not the wait of a get function.</summary>
        private bool HasLispCommand => Current != null && Prompt != null && !ReferenceEquals(Current, _lispCommand);

        /// <summary>Whether a value is an argument kind accepted by <c>command</c>/<c>vl-cmdf</c> and <see cref="FeedLispArgument"/>.</summary>
        internal static bool IsLispCommandArgument(object argument) =>
            argument == null
            || argument is string
            || argument is int
            || argument is double
            || argument is LispEntityName
            || argument is LispSelectionSet
            || (
                argument is LispCons
                && (LispDrawing.PointOf(argument) != null || LispDrawing.TryEntityPoint(argument, out _, out _))
            );

        /// <summary>
        /// Gives one argument of <c>command</c> to the command running, or starts the command it names; called on the owner
        /// thread. A string is typed text, a number its text, a list of two or three numbers a point in the UCS, an entity name
        /// or a selection set the objects at "Select objects:" (the first object at a prompt for one), nil cancels the command
        /// running with no <c>*Cancel*</c> line. With no command running a string starts one by name, alias, or system variable
        /// (a name <c>c:</c> made is not found), and <c>""</c> runs the last again; a name no command has writes
        /// <c>Unknown command</c> and the arguments go on. With CMDECHO 0 nothing is written but the words of a refusal.
        /// </summary>
        /// <param name="argument">The argument, as the interpreter holds it.</param>
        /// <param name="answersFollow">Whether arguments of the same call follow this one.</param>
        /// <returns>What came of it.</returns>
        internal LispFeed FeedLispArgument(object argument, bool answersFollow = false)
        {
            if (!IsLispCommandArgument(argument))
            {
                return LispFeed.Bad;
            }

            _lispAnswersFollow = answersFollow;

            // Muted, the text the routine left on its last line is where the line of the call goes on from.
            bool muted = PromptsMuted;
            string tail = null;

            if (muted)
            {
                tail = TakeLispTail();
            }
            else
            {
                WriteLispBefore();
            }

            RetireLispCarrier();
            int mark = _history.Count;
            int said = _codeSaid.Count;
            bool keepLast = false;
            LispFeed fed;

            if (muted)
            {
                _lispPrefix = tail;
            }
            else if (HasLispCommand)
            {
                // What waits to open the routine's next text is the prompt the argument now answers.
                _lispPrefix = null;
            }

            DropPendingMiss();

            if (HasLispCommand)
            {
                fed = FeedAtPrompt(argument);
                keepLast = fed == LispFeed.Refused;
            }
            else
            {
                fed = FeedAtCommandPrompt(argument, out keepLast);
            }

            if (!CommandEchoOn || muted)
            {
                // The words of a refusal and of an unknown name are the one line kept.
                if (_history.Count > mark)
                {
                    string last = _history[_history.Count - 1];
                    TakeBackHistory(mark, _history.Count - mark);

                    // A refused argument ends the line of the call, and its words come under it.
                    if (muted && fed == LispFeed.Refused)
                    {
                        _history.Add(CadTexts.Keep(CadTexts.Join(tail, MutedEcho(argument, false))));
                    }

                    if (keepLast)
                    {
                        _history.Add(last);
                    }

                    // What a tool's code wrote is its own message, not an echo: CMDECHO 0 leaves it (AutoCAD 2021).
                    for (int i = said; i < _codeSaid.Count; i++)
                    {
                        WriteLines(_codeSaid[i]);
                    }
                }
            }

            _codeSaid.RemoveRange(said, _codeSaid.Count - said);

            if (muted)
            {
                _lispPrefix =
                    fed == LispFeed.Refused || keepLast ? null : CadTexts.Join(tail, MutedEcho(argument, true));
            }
            else if (fed == LispFeed.Refused)
            {
                _lispPrefix = null;
            }
            else if (CommandEchoOn && HasLispCommand && !Prompt.IsCodeAtWork)
            {
                // AutoCAD writes the next prompt as soon as it is asked: what the routine writes while the next argument is
                // evaluated, and the prompt of a get function there, follow it.
                _lispPrefix = CadTexts.Join(Prompt.Text, " ");
            }

            // A snap word of the routine is the override of its next argument: the refresh the window makes here must not end it.
            CadSnapModes? snap = SnapOverride;
            Plugins.CadCustomSnap custom = CustomSnapOverride;
            CadPrompt at = Prompt;
            Changed();

            if (ReferenceEquals(Prompt, at) && (snap != null || custom != null))
            {
                SnapOverride = snap;
                CustomSnapOverride = custom;
            }

            return fed;
        }

        /// <summary>
        /// What the muted call of <c>command</c> writes for an argument: a string or a number as it is, then a space; nothing for
        /// an empty string, a point or nil; two spaces for an entity name or a selection set (AutoCAD 2021, probe g10b).
        /// </summary>
        private static string MutedEcho(object argument, bool space)
        {
            switch (argument)
            {
                case string text:
                    return text.Length == 0 ? string.Empty : text + (space ? " " : string.Empty);
                case int _:
                case double _:
                    return LispNumber(argument) + (space ? " " : string.Empty);
                case LispEntityName _:
                case LispSelectionSet _:
                case LispCons _ when LispDrawing.TryEntityPoint(argument, out _, out _):
                    return "  ";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Writes the lines the routine finished and gives the text it left on its last line, with what the session held for
        /// that line; the muted call of <c>command</c> goes on from it.
        /// </summary>
        private string TakeLispTail()
        {
            string text = CadTexts.Join(_lispPrefix, Lisp.TakeOutput());
            _lispPrefix = null;
            // A prompt held here may have a line break: each line keeps saying where it came from.
            string[] lines = CadTexts.SplitLines(text);

            for (int i = 0; i < lines.Length - 1; i++)
            {
                Write(lines[i]);
            }

            return lines[lines.Length - 1];
        }

        /// <summary>Writes what the routine wrote before this call of <c>command</c>, so that it comes before the lines the call makes; the text left on the last line stays where the routine wrote nothing.</summary>
        private void WriteLispBefore()
        {
            string written = Lisp.TakeOutput();

            if (written.Length > 0)
            {
                WriteLisp(written);
            }
        }

        /// <summary>
        /// Writes lines of AutoCAD's own wording, as the "1 found" of an <c>ssget</c> that takes the objects selected before it, on
        /// lines of their own after what the routine wrote so far, so that no blank line stands between them and the lines of a
        /// <c>command</c> that follows; the text a Command prompt waits to open stays for the routine's next text. Owner thread only.
        /// </summary>
        /// <param name="lines">The lines.</param>
        internal void WriteLispLines(IEnumerable<string> lines)
        {
            WriteLispBefore();
            string open = _lispPrefix;
            _lispPrefix = null;

            foreach (string line in lines)
            {
                Write(line);
            }

            _lispPrefix = open;
        }

        /// <summary>
        /// <c>(alert text)</c>: asks the window for the message box; where nobody shows it (a session with no window) the lines of
        /// the text are written on lines of their own, after what the routine wrote before, and the Command prompt that waits to
        /// open the routine's next text stays for it (AutoCAD 2021, runs/tca: <c>Xong</c>, then <c>Command: nil</c>).
        /// </summary>
        /// <param name="text">The text of the message.</param>
        internal void ShowAlert(string text)
        {
            if (Request("ALERT", null, text))
            {
                return;
            }

            WriteLispBefore();
            string open = _lispPrefix;
            _lispPrefix = null;

            foreach (string line in text.Split('\n'))
            {
                Write(line);
            }

            _lispPrefix = open;
        }

        /// <summary>An argument for the prompt of the command running.</summary>
        private LispFeed FeedAtPrompt(object argument)
        {
            CadPrompt asked = Prompt;
            string promptText = asked.Text;
            int mark = _history.Count;
            bool typed = _lispTyped;
            bool took;
            _lispTyped = false;
            bool shown = ReferenceEquals(_shownPrompt, asked);
            bool open = HasOpenLine;
            _shownPrompt = null;
            // The point typed that answered an entsel is its echo, not that of the argument the routine gives from inside it.
            string typedPick = _typedPick;
            _typedPick = null;

            _lispFeeding = true;
            _saidFound = false;

            try
            {
                switch (argument)
                {
                    case null:
                        // nil cancels the command, with no *Cancel* line.
                        Finish(CadCommandOutcome.Cancelled);
                        return LispFeed.Done;
                    case LispEntityName name:
                        took = FeedSelection(new[] { name.Handle });
                        break;
                    case LispSelectionSet set:
                        _fedHow = set.How;
                        took = FeedSelection(LiveHandles(set));
                        break;
                    case LispCons _
                        when LispDrawing.TryEntityPoint(argument, out LispEntityName picked, out GeoPoint3 at):
                        GeoPoint2 world = Ucs.ToWorld(new GeoPoint2(at.X, at.Y));
                        _fedNamed = true;
                        took = TakeSelection(new[] { picked.Handle }, world, false, null, false);
                        _fedNamed = false;
                        break;
                    case LispCons _:
                        // A point answers its prompt with no words after it; the point is typed, in the UCS, but not written.
                        Write(promptText);
                        took = Refeed(LispAnswer(argument));
                        break;
                    case string text:
                        took = FeedTyped(text);
                        break;
                    default:
                        took = Feed(LispNumber(argument));
                        break;
                }
            }
            finally
            {
                _lispFeeding = false;
                _fedHow = null;
                _typedPick = typedPick;
            }

            // The form typed at the prompt wrote that prompt already, as the first line of what the argument answers.
            if (typed && _history.Count > mark && _history[mark] == promptText)
            {
                TakeBackHistory(mark, 1);
            }
            else if (shown)
            {
                DropShownPrompt(mark, promptText, open);
            }

            // "0 found" is the answer of "Select objects:", not a refusal; the prompt is asked again with nothing wrong.
            bool nothingFound = asked.Kind == CadPromptKind.Selection && _saidFound;
            return !took && ReferenceEquals(Prompt, asked) && !nothingFound ? LispFeed.Refused : LispFeed.Done;
        }

        /// <summary>
        /// Takes the prompt off the line that answers it, which is written already: the answer goes on the line where it is
        /// still open (<c>Specify first point: abc1,1</c>), else on a line of its own, and a point writes nothing.
        /// </summary>
        /// <param name="mark">The index of the first line the argument wrote.</param>
        /// <param name="promptText">The prompt it answered.</param>
        /// <param name="open">Whether the line before was still open as the argument was given.</param>
        private void DropShownPrompt(int mark, string promptText, bool open)
        {
            if (_history.Count <= mark || !_history[mark].StartsWith(promptText, StringComparison.Ordinal))
            {
                return;
            }

            string rest = _history[mark].Substring(promptText.Length);

            if (rest.StartsWith(" ", StringComparison.Ordinal))
            {
                rest = rest.Substring(1);
            }

            TakeBackHistory(mark, 1);
            _openLine = -1;

            if (rest.Length == 0)
            {
                // The line stays open for what the routine writes next.
                _openLine = open ? mark - 1 : -1;
            }
            else if (open)
            {
                _history[mark - 1] = CadTexts.Keep(CadTexts.Join(_history[mark - 1], rest));
                _extendedFrom = Math.Min(_extendedFrom, mark - 1);
            }
            else
            {
                _history.Insert(mark, rest);
            }
        }

        /// <summary>An argument with no command running: a string starts one, <c>""</c> runs the last again, the rest does nothing.</summary>
        private LispFeed FeedAtCommandPrompt(object argument, out bool unknown)
        {
            unknown = false;
            string name;

            switch (argument)
            {
                case string text:
                    name = text;
                    break;
                case int _:
                case double _:
                    name = LispNumber(argument);
                    break;
                default:
                    return LispFeed.Done;
            }

            _lispTyped = false;

            if (name.Trim().Length > 0)
            {
                StartByLisp(name, false, out unknown);
            }
            else if (LastCommandName != null)
            {
                StartByLisp(LastCommandName, true, out unknown);
            }

            return Document.IsDryRun && Document.LastDryRunRefusal != null ? LispFeed.Refused : LispFeed.Done;
        }

        /// <summary>
        /// The command a name a routine gave stands for, as <see cref="StartByLisp"/> finds it: the <c>_</c> and <c>.</c> in front
        /// of a name, which AutoCAD takes off to find the command (<c>_.LINE</c> is LINE), and an apostrophe, then the commands,
        /// their aliases and the system variables, which a name alone sets.
        /// </summary>
        /// <param name="given">The name as the routine gave it, trimmed.</param>
        /// <returns>The command; null where there is none.</returns>
        private CadCommand LispCommandNamed(string given)
        {
            string name = StripPrefixes(given, out bool forceBuiltIn);
            string afterQuote = WithoutApostrophe(name);

            if (afterQuote != null)
            {
                StripPrefixes(name.Substring(1), out bool dotAfterQuote);
                forceBuiltIn |= dotAfterQuote;
                name = afterQuote;
            }

            CadCommand command = CommandNamed(name, forceBuiltIn);

            if (command == null && Registry.FindByName(name) == null)
            {
                CadCommand byAlias = Demanded(Registry.Find(name));
                command = byAlias != null && (forceBuiltIn || !Hides(byAlias)) ? byAlias : null;
            }

            if (command == null && Registry.FindVariable(name) is CadSystemVariable variable)
            {
                if (forceBuiltIn || !IsUndefined(variable.Name))
                {
                    command = new CadCommand(variable.Name, c => CadCommands.TypedVariable(c, variable));
                }
            }

            return command;
        }

        /// <summary>
        /// Starts the command a routine's <c>command</c> names, as typed at the Command prompt but that a <c>c:</c> command is
        /// not found and that a command with a command-line twin runs the twin (LAYER runs -LAYER's prompts). The name is
        /// written as given, after the Command prompt the routine's last command left. It is not the command Enter runs again.
        /// </summary>
        /// <param name="given">The name as the routine gave it: <c>layer</c>, <c>_.rectangle</c>, <c>.-dimstyle</c>.</param>
        /// <param name="repeated">Whether Enter, a <c>""</c>, repeated the last command: its name is then a line of its own.</param>
        /// <param name="unknown">Whether nothing was started: no command has the name, or the Block Editor or the edit of a reference refuses it; the last line written is its words.</param>
        private void StartByLisp(string given, bool repeated, out bool unknown)
        {
            unknown = false;
            string open = _lispPrefix ?? string.Empty;
            _lispPrefix = null;
            given = given.Trim();

            CadCommand command = LispCommandNamed(given);

            if (command == null)
            {
                string message = CadTexts.Format("cmd.common.unknown-command", given.ToUpperInvariant());

                if (repeated)
                {
                    WriteEcho(CadTexts.Join(open, given));
                    Write(message);
                }
                else
                {
                    WriteEcho(CadTexts.Join(CadTexts.Join(open, given), " ", message));
                }

                unknown = true;
                _lispPrefix = CommandEchoOn ? CommandLead : null;
                return;
            }

            // HATCH from AutoLISP (command "_.HATCH" ...) runs classic HATCH (pattern/scale/angle then Select objects),
            // not -HATCH (which asks Specify internal point first), matching AutoCAD 2021.
            // After (initdia) the command is the one typed, with its dialogs.
            if (!_initDialogsPending && !string.Equals(command.Name, "HATCH", StringComparison.OrdinalIgnoreCase))
            {
                command = Registry.FindTwin(command) ?? command;
            }
            WriteEcho(CadTexts.Join(open, given));

            if (Document.BlockEditor != null && CadCommands.LeavesBlockEditor(command.Name))
            {
                Write(CadBlockEditor.NotAllowedSaid);
                unknown = true;
                _lispPrefix = CommandEchoOn ? CommandLead : null;
                return;
            }

            if (Document.RefEdit != null && CadCommands.LeavesRefEdit(command.Name))
            {
                Write(Document.RefEdit.NotAllowedFor(command.Name));
                unknown = true;
                _lispPrefix = CommandEchoOn ? CommandLead : null;
                return;
            }

            if (CadCommands.RefusedInDryRun(command.Name) && Document.RefuseIfDryRun(out string dryRun))
            {
                Write(dryRun);
                unknown = true;
                _lispPrefix = CommandEchoOn ? CommandLead : null;
                return;
            }

            // A command of its own is a step of its own: the changes the routine made outside a command are closed first.
            CloseLispStep();
            _lispStarted = command;
            _initDialogsRunning = _initDialogsPending;
            _initDialogsPending = false;
            _commandStepRoutine =
                _routineName == null ? null
                : _routineCommands++ == 0 ? _routineName
                : "(Lisp Expression)"; // not translated: the name of AutoLISP's undo step

            // A command refused as it starts (MSPACE on the Model tab) is not run: no step, as AutoCAD 2021 makes none.
            bool wasWatchingStart = _watchingStartRefusal;
            bool wasStartRefused = _startRefused;
            _watchingStartRefusal = true;
            _startRefused = false;

            try
            {
                Run(command, _lispAnswersFollow ? Array.Empty<string>() : PreSelectedFor(command), named: true);
            }
            finally
            {
                _watchingStartRefusal = wasWatchingStart;
                _startRefused = wasStartRefused;
            }
        }

        /// <summary>Writes the echo of a command a routine starts: on the line a routine left open where the echo is written, else a line of its own; with CMDECHO 0 or the muted call the line the call writes is cut from the history after, so it never joins one.</summary>
        private void WriteEcho(string line)
        {
            if (CommandEchoOn && !PromptsMuted)
            {
                WriteOnOpenLine(line);
            }
            else
            {
                Write(line);
            }
        }

        /// <summary>The handles of a selection set whose objects are still in the drawing.</summary>
        private List<string> LiveHandles(LispSelectionSet set)
        {
            var live = new List<string>();

            foreach (string handle in set.Handles)
            {
                if (Document.FindEntity(handle) != null)
                {
                    live.Add(handle);
                }
            }

            return live;
        }

        /// <summary>
        /// Starts the command named by the first argument of <c>command-s</c>: validates the name up front (so an unknown name
        /// throws <c>Unknown (command-s) failure.</c> without disturbing an active command), and when another command is already
        /// open either invokes a transparent command inside it, cancels an interactive prompt-interrupted command, or suspends
        /// a same-evaluation <c>(command)</c> silently until the <c>command-s</c> command completes. Called on the owner thread.
        /// </summary>
        /// <param name="firstArgument">The first argument of <c>command-s</c>, naming the command.</param>
        /// <param name="answersFollow">Whether further arguments of the same <c>command-s</c> call follow.</param>
        /// <returns>
        /// What stands for the command still waiting at a prompt: the command itself, or the frame of the command it runs
        /// inside, which may be the very same command (LINE inside LINE); null if it ended immediately.
        /// </returns>
        /// <exception cref="LispException">Thrown with <c>Unknown (command-s) failure.</c> where the first argument is no command name.</exception>
        internal object StartLispStack(object firstArgument, bool answersFollow)
        {
            if (!(firstArgument is string raw) || raw.Trim().Length == 0 || LispCommandNamed(raw.Trim()) == null)
            {
                throw new LispException("Unknown (command-s) failure.");
            }

            string trimmed = raw.Trim();
            CadCommand outer = HasLispCommand ? Current : null;
            bool pushedStack = false;

            if (outer != null)
            {
                bool transparent =
                    trimmed.Length >= 2
                    && trimmed[0] == '\''
                    && IsTransparentName(Registry, WithoutPrefixes(trimmed.Substring(1)));

                if (!transparent)
                {
                    if (_lispAnswers)
                    {
                        _lispFeeding = true;

                        try
                        {
                            Finish(CadCommandOutcome.Cancelled);
                        }
                        finally
                        {
                            _lispFeeding = false;
                        }

                        outer = null;
                    }
                    else
                    {
                        _suspended.Push(new Suspended(this, saveGathering: true) { ForStack = true });
                        pushedStack = true;
                        Clear();
                        _body = null;
                        _context = null;
                        Current = null;
                        Prompt = null;
                    }
                }
            }

            FeedLispArgument(raw, answersFollow);

            // If a suspended command-s start was refused (e.g. Block Editor / dry run), restore the outer command.
            if (pushedStack && Current == null && _suspended.Count > 0 && _suspended.Peek().ForStack)
            {
                _suspended.Pop().Restore(this);
                Changed();
                return null;
            }

            if (pushedStack)
            {
                foreach (Suspended frame in _suspended)
                {
                    if (frame.ForStack)
                    {
                        return HasLispCommand ? frame : null;
                    }
                }

                return null;
            }

            return HasLispCommand && !ReferenceEquals(Current, outer) ? Current : null;
        }

        /// <summary>Whether the command started by <c>command-s</c> is still active (either current or suspended under a transparent command).</summary>
        internal bool IsStackCommandRunning(object started)
        {
            if (started == null || !HasLispCommand)
            {
                return false;
            }

            // A command run inside another waits as long as the other stays put aside.
            if (started is Suspended aside)
            {
                return _suspended.Contains(aside);
            }

            if (ReferenceEquals(Current, started))
            {
                return true;
            }

            foreach (Suspended frame in _suspended)
            {
                if (ReferenceEquals(frame.Command, started))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Prepares the trailing wait after all arguments of <c>command-s</c> have been fed: shows the current prompt when
        /// CMDECHO is 0 (AutoCAD 2021, probe g6) and reports whether <c>command-s</c> must keep waiting until its command ends.
        /// </summary>
        internal bool PrepareLispStackWait(object started)
        {
            if (!IsStackCommandRunning(started))
            {
                return false;
            }

            if (!CommandEchoOn)
            {
                Write(Prompt.Text);
            }

            return true;
        }

        /// <summary>
        /// The end of a call of <c>command-s</c>: the value the routine's form gives follows the last line of the command on that
        /// line (<c>Specify radius of circle or [Diameter]: 5 nil</c>), where <c>command</c> starts a Command prompt for it; after
        /// Esc it is a line of its own.
        /// </summary>
        internal void EndLispStack()
        {
            if (HasLispCommand || PromptsMuted || !CommandEchoOn)
            {
                return;
            }

            if (
                LastOutcome == CadCommandOutcome.Cancelled
                || _history.Count == 0
                || _history[_history.Count - 1].Length == 0
            )
            {
                _lispPrefix = null;
                return;
            }

            string last = _history[_history.Count - 1];
            TakeBackHistory(_history.Count - 1, 1);
            _lispPrefix = CadTexts.Join(last, " ");
            Changed();
        }

        /// <summary><c>(command)</c> / <c>(vl-cmdf)</c> with no argument: cancels the command running with no <c>*Cancel*</c> line, or writes <c>*Cancel*</c> when no command is running (AutoCAD 2021).</summary>
        internal void CancelLispCommand()
        {
            WriteLispBefore();
            RetireLispCarrier();
            DropPendingMiss();

            if (HasLispCommand)
            {
                _lispFeeding = true;

                try
                {
                    Finish(CadCommandOutcome.Cancelled);
                }
                finally
                {
                    _lispFeeding = false;
                }
            }
            else
            {
                Write(CadTexts.Get("cmd.common.cancel"));
                _lispPrefix = CommandEchoOn ? CommandLead : null;
            }

            Changed();
        }

        /// <summary>Whether a <c>PAUSE</c> has a command to wait at: one is running, and it is not the wait of a get function.</summary>
        internal bool CanLispPause()
        {
            RetireLispCarrier();

            // A muted call has written no line yet: the pause shows its prompt under what the call wrote so far.
            if (PromptsMuted)
            {
                string tail = TakeLispTail();

                if (tail.Length > 0)
                {
                    Write(tail);
                }
            }

            // A PAUSE is an argument of command as any other: a point still waiting took "0 found".
            DropPendingMiss();
            return HasLispCommand;
        }

        /// <summary>
        /// The end of a call of <c>command</c> that left a command running: the prompt it asks is the line the routine's next
        /// text goes on from, as <c>Specify next point or [Undo]: nil</c> shows; nothing with CMDECHO 0.
        /// </summary>
        internal void EndLispCommand()
        {
            if (HasLispCommand && !Prompt.IsCodeAtWork && CommandEchoOn && !PromptsMuted)
            {
                _lispPrefix = CadTexts.Join(Prompt.Text, " ");
            }
        }

        /// <summary>
        /// A routine's <c>command</c> starts a command while a get function of the routine waits: the wait gives up its place
        /// (the command that interrupted the routine's wait, where a form was typed at one, is back), and the body of the wait
        /// ends when the routine next asks the session, which goes on with what it asks.
        /// </summary>
        private void RetireLispCarrier()
        {
            if (_lispCommand == null || !ReferenceEquals(Current, _lispCommand))
            {
                return;
            }

            CloseLispStep();

            if (_grouped && !SharesGroup)
            {
                CloseGroup();
            }

            _lispCarrier.Retired = true;
            _retiredBody = _body;
            _lispAsk = null;
            _lispAskPrompt = null;
            _lispCommand = null;
            _lispCarrier = null;

            if (_suspended.Count > 0 && _suspended.Peek().ForLisp)
            {
                _suspended.Pop().Restore(this);
                return;
            }

            Clear();
            _body = null;
            _context = null;
            Current = null;
            Prompt = null;
        }

        /// <summary>
        /// The routine's <c>PAUSE</c>: the command it started now waits for the user at the prompt it shows; the routine goes on
        /// when the command asks its next prompt or ends, and is told <c>Function cancelled</c> if the user presses Esc. With
        /// CMDECHO 0 the prompt is not written, so the answer is echoed alone.
        /// </summary>
        private void BeginPause(Action<LispResult> finished)
        {
            _lispPrefix = null;
            _pauseForCode = Lisp.Waiting.ForCode;

            if (!HasLispCommand)
            {
                LispContinue(Lisp.Resume(null), finished);
                return;
            }

            _lispPause = true;
            _pauseUntilEnd = Lisp.Waiting.UntilEnd;
            _pauseNoCancelError = Lisp.Waiting.UntilEnd || Lisp.Waiting.FromStack;
            _pauseCommand = Current;
            _pauseFinished = finished;

            if (!CommandEchoOn)
            {
                Prompt.WithoutWords();
            }

            Changed();
        }

        /// <summary>The command a <c>PAUSE</c> waits at asked its next prompt or ended: the routine goes on, or is cancelled where Esc ended the command.</summary>
        private void ResumePause(CadCommandOutcome outcome)
        {
            Action<LispResult> finished = _pauseFinished;
            bool noCancelError = _pauseNoCancelError;
            _lispPause = false;
            _pauseUntilEnd = false;
            _pauseNoCancelError = false;
            _pauseCommand = null;
            _pauseFinished = null;

            // The tool's command asks: as after any argument, its prompt is where the routine's next text goes on from.
            if (_pauseForCode && HasLispCommand && CommandEchoOn && !PromptsMuted)
            {
                _lispPrefix = CadTexts.Join(Prompt.Text, " ");
            }

            _pauseForCode = false;

            // command-s (whether at PAUSE or waiting for the end of the command) ends cleanly with nil on Esc.
            LispResult result =
                outcome == CadCommandOutcome.Cancelled && !noCancelError ? Lisp.CancelWait() : Lisp.Resume(null);
            LispContinue(result, finished);

            if (!result.IsWaiting)
            {
                Changed();
            }
        }
    }
}
