using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// A routine of AutoLISP that waits for the user: a get function, <c>entsel</c> or <c>ssget</c> asks, the evaluation
    /// returns to the session, and the question is asked as a prompt of a small command of its own, so that object snaps,
    /// typed points, the rubber band, transparent ZOOM and PAN and the refusal messages work as at any prompt. The answer
    /// resumes the routine, Esc gives it <c>Function cancelled</c>, and the command ends when the routine does.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The wait now shown: what the routine asked and the prompt that asks it; null when no get function waits.
        private LispAsk _lispAsk;
        private CadPrompt _lispAskPrompt;

        // The command that carries the wait of the evaluation while a get function asks, so that a change made by the routine
        // is told from one made by a command it started; the carrier gives up its place when the routine starts a command
        // (RetireLispCarrier), and the body it gave up is told apart in Advance. The undo step the evaluation opened for itself.
        private CadCommand _lispCommand;
        private LispCarrier _lispCarrier;
        private IEnumerator<CadPrompt> _retiredBody;
        private bool _lispStep;
        private string _lispStepName;

        // The step that what AutoLISP changes outside a command next joins (CloseLispStep): the last command's, or the last one such
        // changes made, as AutoCAD 2021 takes them back with one U; null where the next changes are a step of their own.
        private CadUndoStep _lispJoinStep;

        // The step that was the last when the command running now started: the command made a step of its own where it is another now.
        private CadUndoStep _stepBeforeCommand;

        // The Previous selection when the command running now started.
        private IReadOnlyList<string> _previousBeforeCommand;

        // The name of the c: routine running, and how many commands it has started; and the words U writes for the step of the
        // command it started last, which the command's end gives that step (AutoCAD 2021, L9 rows M1-b u3 and u8: the routine's
        // first command is "GH9A GROUP", the ones after it "(Lisp Expression) GROUP").
        private string _routineName;
        private int _routineCommands;
        private string _commandStepRoutine;

        // The name of a routine that ran no command, which the next step takes (AutoCAD 2021: c:tn of (princ), then ID, U
        // writes "TN"); and whether the command running was typed with an apostrophe at the Command prompt.
        private string _namesNextStep;
        private bool _apostropheTyped;

        // The view commands U names with the apostrophe they were typed with.
        private static readonly string[] ViewCommands = { "PAN", "-PAN", "REDRAW", "REDRAWALL", "ZOOM" };

        // The value a form typed at a prompt ended with, which answers the prompt it interrupted; whether the evaluation began
        // at a command's prompt, so that its value is to answer it.
        private object _lispValue;
        private bool _lispAnswers;

        // The wait that Esc or an error ended while its command was being taken away: the routine is told Function cancelled once
        // that command is gone (RunLispCancel), so that what it does then, a command of its own, an edit, another question,
        // starts from a session with nothing left of the wait.
        private bool _lispCancelling;
        private Action<LispResult> _lispCancelFinished;

        /// <summary>Whether the carrier of a wait has given its place to a command of the routine.</summary>
        private sealed class LispCarrier
        {
            internal bool Retired { get; set; }
        }

        /// <summary>
        /// Ends the evaluation of AutoLISP for good, as closing a document must: from now on the first question the routine asks
        /// is a hard error that neither <c>*error*</c> nor <c>vl-catch-all-apply</c> sees, so a routine that catches Esc and asks
        /// again cannot hold the document open. Esc then ends the wait and the routine unwinds; nothing happens where no
        /// evaluation goes on.
        /// </summary>
        /// <param name="why">Why, as <see cref="EndCommands"/> takes it.</param>
        internal void AbortLisp(CadEndReason why = CadEndReason.DrawingClosed)
        {
            // The same for a tool's plain code that waits: its next Esc ends the command, and the session is let go.
            _ending = why;
            _afterCode.Clear();
            _lisp?.Abort();
        }

        /// <summary>
        /// Closes the files a routine of this document left open, as AutoCAD does when the drawing closes, so that they can be
        /// deleted and read by others. Does nothing where no AutoLISP has run: the interpreter is not made to close nothing.
        /// </summary>
        internal void CloseLispFiles() => _lisp?.CloseFiles();

        /// <summary>Gets whether an evaluation of AutoLISP waits for the user.</summary>
        internal bool IsLispWaiting => _lisp != null && _lisp.IsWaiting;

        /// <summary>
        /// The active user command, skipping the internal LISP wait carrier (<see cref="_lispCommand"/>): null when only an
        /// AutoLISP wait runs at the Command prompt, or the interrupted command when an AutoLISP wait runs inside one.
        /// </summary>
        internal CadCommand ActiveCommand
        {
            get
            {
                if (Current != null && !ReferenceEquals(Current, _lispCommand))
                {
                    return Current;
                }

                foreach (Suspended frame in _suspended)
                {
                    if (frame.Command != null && !ReferenceEquals(frame.Command, _lispCommand))
                    {
                        return frame.Command;
                    }
                }

                return null;
            }
        }

        /// <summary>Gets whether a transparent command (other than the internal LISP wait carrier) runs inside another command.</summary>
        internal bool HasTransparentCommand
        {
            get
            {
                int count = Current != null && !ReferenceEquals(Current, _lispCommand) ? 1 : 0;

                foreach (Suspended frame in _suspended)
                {
                    if (frame.Command != null && !ReferenceEquals(frame.Command, _lispCommand))
                    {
                        count++;

                        if (count > 1)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        private readonly List<string> _deferredLispNotices = new List<string>();

        /// <summary>
        /// Holds edit notices produced inside an AutoLISP call (such as <c>entmod</c>) so they are written to the command
        /// history after the idle <c>Command:</c> prompt once the LISP evaluation finishes (or after the active command's
        /// next prompt when evaluated at a command prompt), matching AutoCAD 2021.
        /// </summary>
        internal void DeferLispNotices(IReadOnlyList<string> notices)
        {
            if (notices == null || notices.Count == 0)
            {
                return;
            }

            _deferredLispNotices.AddRange(notices);
        }

        /// <summary>The number of notices <see cref="DeferLispNotices"/> holds now.</summary>
        internal int DeferredLispNoticeCount => _deferredLispNotices.Count;

        /// <summary>Drops the held notices after the first <paramref name="count"/> (those of a step taken back).</summary>
        internal void DropDeferredLispNoticesFrom(int count)
        {
            if (count >= 0 && count < _deferredLispNotices.Count)
            {
                _deferredLispNotices.RemoveRange(count, _deferredLispNotices.Count - count);
            }
        }

        /// <summary>
        /// Writes and clears any notices held by <see cref="DeferLispNotices"/> once no LISP command feed or wait is
        /// active; when <paramref name="promptLine"/> is non-null, writes that prompt line first (the idle <c>Command:</c>
        /// line, or an active command's next prompt), matching AutoCAD 2021.
        /// </summary>
        private bool FlushDeferredLispNotices(string promptLine)
        {
            if (_deferredLispNotices.Count == 0 || _lispFeeding || IsLispWaiting)
            {
                return false;
            }

            string[] held = _deferredLispNotices.ToArray();
            _deferredLispNotices.Clear();

            if (promptLine != null)
            {
                Write(promptLine);
            }

            foreach (string notice in held)
            {
                Write(notice);
            }

            return true;
        }

        /// <summary>Flushes deferred notices after the active command's next prompt, notifying listeners if any were written.</summary>
        private void FlushDeferredLispNoticesAfterPrompt()
        {
            if (Prompt != null && FlushDeferredLispNotices(Prompt.Text))
            {
                Changed();
            }
        }

        /// <summary>
        /// Opens the undo step of the evaluation before a change made outside any command (entmake, entmod, entdel, setvar of
        /// a drawing variable, an object function), once: named after the <c>c:</c> command, or <c>(Lisp Expression)</c> for a form
        /// typed. Inside a command the routine started, the change joins that command's step and this does nothing. The step ends
        /// with the evaluation, or where the routine starts a command.
        /// </summary>
        internal void OpenLispStep()
        {
            if (NeedsLispStep)
            {
                Document.BeginGroup(_lispStepName ?? "(Lisp Expression)"); // not translated: the name of AutoLISP's undo step
                Document.GroupIsOfRoutine();
                _grouped = true;
                _lispStep = true;
            }
        }

        // Whether OpenLispStep has a step to open: none where it is open, or inside a command the routine did not start.
        internal bool NeedsLispStep => !_grouped && (!IsRunning || ReferenceEquals(Current, _lispCommand));

        // The objects entdel brought back after a command erased them, since the step began.
        private readonly HashSet<string> _revived = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Notes an object <c>entdel</c> brought back after a command erased it. Where the evaluation brings back one of a
        /// hatch and its boundary and not the other, they are untied as it ends, as AutoCAD 2021 unties them.
        /// </summary>
        internal void NoteRevived(string handle) => _revived.Add(handle);

        private void UntieRevived()
        {
            if (_revived.Count == 0)
            {
                return;
            }

            var revived = new HashSet<string>(_revived, _revived.Comparer);
            _revived.Clear();
            CadHatchAssociation.UntieRevived(this, revived);
        }

        /// <summary>
        /// Closes the undo step <see cref="OpenLispStep"/> opened, joined to the step before it: AutoCAD 2021 takes what
        /// AutoLISP changes outside a command back with the command before it, whether a routine or a typed form changed it
        /// (a LINE, then a routine of two <c>entmake</c>: one U takes all three; a routine that draws a line with <c>(command)</c>
        /// and then makes another with <c>entmake</c>: one U takes both). The exception is a <c>(command)</c> that changed
        /// nothing, as DIST or REGEN: what follows it is a step of its own, under the word of that command, and the command's
        /// own step is then worded "GROUP". No undo group stays open, so autosave, the remote server and the block editor see a
        /// drawing at rest (D250).
        /// </summary>
        internal void CloseLispStep()
        {
            UntieRevived();

            if (_lispStep && _grouped)
            {
                bool marked = Document.NextStepTakesMark;

                // Joined only to the step that is still the last: an edit of the Properties palette or of a program in between
                // made another, which this step then follows as a step of its own. Never over an UNDO Mark or an UNDO BEgin.
                CadUndoStep before =
                    _lispJoinStep != null && ReferenceEquals(Document.LastStep, _lispJoinStep) ? _lispJoinStep : null;
                bool joins = before != null && !before.KeepsApart && !Document.IsUndoBoundary;
                bool first = Document.LastStep == null && !marked && !Document.IsUndoBoundary;

                if (Document.EndGroup(joins))
                {
                    CadUndoStep made = Document.LastStep;

                    // What forms change right after a mark is taken back with the mark (AutoCAD 2021: one U, "Mark encountered").
                    made.TakesMark = marked;
                    made.OfLisp = true;
                    made.IsBase = first;

                    if (before != null && before.KeepsApart && before.Routine != null)
                    {
                        made.Name = before.Routine;
                        before.WordedAsGroup = true;
                    }

                    _lispJoinStep = made;
                }

                _grouped = false;
                ClearSuspendedGrouped();
            }

            _lispStep = false;
            _lispStepName = null;
        }

        /// <summary>Makes what AutoLISP changes next a step of its own, as a command starting does until it ends.</summary>
        internal void ReleaseLispHold() => _lispJoinStep = null;

        /// <summary>
        /// Called as a command ends: what AutoLISP changes outside a command after it is part of its step, as AutoCAD 2021 does
        /// (feed undo G: REGEN, entmake, LINE, entmake, then U takes the LINE and the entmake after it, and the second U the
        /// REGEN and the entmake after it: measured again, with the step of no edits a REGEN makes). A command that AutoLISP ran
        /// with <c>(command)</c> and that changed nothing keeps its step to itself. A command that made no step (a command a
        /// program typed) leaves the changes a step of their own; U, UNDO and REDO leave the step that is last again, so the
        /// changes made after them join it (feed undo, sections B to G: the third U of G took five entities at once). The carrier
        /// of a routine's question is no command of the user's and leaves the chain as it was.
        /// </summary>
        private void JoinTypedFormsToCommand(CadCommandOutcome outcome)
        {
            if (Current == null || ReferenceEquals(Current, _lispCommand))
            {
                return;
            }

            bool undoes = IsUndoCommand(Current.Name);
            bool ranByLisp = _lispStarted != null && ReferenceEquals(Current, _lispStarted);
            CadUndoStep last = Document.LastStep;

            // The step a command of a c: routine made is worded as the routine's, whichever words U and UNDO write for it. One a
            // typed form's command made and that changed nothing is worded as the form's (AutoCAD 2021: (command "ID" "2,2") typed,
            // then U, writes "GROUP (Lisp Expression)").
            bool made = last != null && !ReferenceEquals(last, _stepBeforeCommand);
            bool empty = made && last.IsEmpty;
            // A command a typed form runs is worded as the form's, whether it changed anything or not (AutoCAD 2021: a form's
            // LINE, U writes "(Lisp Expression) GROUP").
            string routine = _commandStepRoutine ?? (ranByLisp ? "(Lisp Expression)" : null); // not translated: the name of AutoLISP's undo step

            if (routine != null && !undoes && made)
            {
                last.Routine = routine;
            }

            // What a routine that ran no command left to name is the next step's.
            if (undoes)
            {
                _namesNextStep = null;
            }
            else if (made && _namesNextStep != null)
            {
                if (last.Routine != null)
                {
                    last.Routine = _namesNextStep;
                }
                else
                {
                    last.Name = _namesNextStep;
                }

                _namesNextStep = null;
            }
            else if (made && _apostropheTyped && ViewCommands.Contains(Current.Name))
            {
                // Typed with an apostrophe at the Command prompt: AutoCAD 2021 writes "'.REDRAW", "'.ZOOM" and "'.-PAN".
                last.Name = "'." + Current.Name;
            }

            if (made && !empty && !undoes)
            {
                Document.JoinGroupLeftOpen(last);
            }

            if (empty && ranByLisp)
            {
                last.KeepsApart = true;
            }

            _commandStepRoutine = null;

            // A form whose (command) changed nothing leaves its undo group open, and the next command closes it, such a command
            // of the next form too, which opens none (AutoCAD 2021: UNDOCTL 13 after one (command "_.REGEN"), 5 after two, 13
            // after three). A command cancelled is one too; AUDIT is none, nor one that selected objects, which changed the
            // Previous set. In a group UNDO BEgin opened none is left. A selection made by a window at the Command prompt is no
            // command.
            if (!ReferenceEquals(Current, _windowCommand))
            {
                bool leaves =
                    empty
                    && !undoes
                    && ranByLisp
                    && outcome != CadCommandOutcome.Failed
                    && ReferenceEquals(_previous, _previousBeforeCommand)
                    && !string.Equals(Current.Name, "AUDIT", StringComparison.OrdinalIgnoreCase);
                bool alone = Document.GroupLeftOpen != null || Document.IsUndoGroupOpen;

                // A selection made, an AREA measured or a QSAVE closes the form's group and is worded as a change.
                if (
                    empty
                    && ranByLisp
                    && (
                        !ReferenceEquals(_previous, _previousBeforeCommand)
                        || string.Equals(Current.Name, "AREA", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(Current.Name, "QSAVE", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    last.CountsAsChange = true;
                    leaves = false;
                }

                if (leaves && (alone || Document.UndoControl == CadUndoControl.One))
                {
                    last.StandsAlone = true;
                }

                Document.GroupLeftOpen = leaves && !alone ? last : null;
            }

            _lispJoinStep = undoes || made || ranByLisp ? last : null;
        }

        /// <summary>
        /// Runs what a host asks of the interpreter (APPLOAD, a startup file) and writes what it wrote; where the routine waits
        /// for the user the wait goes on as a command, and <paramref name="finished"/> is called when the routine is done.
        /// </summary>
        /// <param name="run">The call of <c>Run</c> or <c>Load</c>.</param>
        /// <param name="finished">Called with the last result of the evaluation; null for none.</param>
        /// <returns>The first result: the evaluation may not be over where it <c>IsWaiting</c>; a failed one with <c>Can't reenter LISP.</c> where an evaluation was going on and nothing was run.</returns>
        internal LispResult RunHosted(Func<LispResult> run, Action<LispResult> finished = null)
        {
            // AutoCAD does not run LISP inside LISP: while an evaluation goes on or waits, the host is told so and nothing
            // of the evaluation's state is touched, so that the answer still goes to what asked.
            if (_lisp != null && _lisp.IsEvaluating)
            {
                string reentry = CadTexts.Get("cmd.lisp-wait.cant-reenter-lisp");
                Write(reentry);
                Changed();
                return new LispResult(null, reentry, true, reentry);
            }

            _lispAnswers = false;
            _lispPrefix = null;
            _openLine = -1;
            _hostedRuns++;
            LispResult result;

            try
            {
                result = run();
            }
            finally
            {
                _hostedRuns--;
            }

            LispContinue(result, finished);
            return result;
        }

        /// <summary>
        /// Goes on after the evaluation returned to the session: writes what it wrote, then, where it waits for the user, asks
        /// what it asks (a get function's prompt, as a command of its own; or the prompt of the command it started, for a
        /// <c>PAUSE</c>), and where it is over, ends its undo step and calls <paramref name="finished"/>.
        /// </summary>
        /// <param name="result">What the evaluation gave: the first, or one after an answer.</param>
        /// <param name="finished">Called with the last result of the evaluation; null for none.</param>
        /// <param name="inBody">Whether the body of a wait that gave its place calls: the lines of a script are read after it (<see cref="PumpScript"/>).</param>
        private void LispContinue(LispResult result, Action<LispResult> finished, bool inBody = false)
        {
            string held = _lispPrefix;

            // A get function asks after the prompt that is up, on its line, and after the Command prompt an ended command left
            // (AutoCAD 2021, c56 and c58: "Command: P: 2,3").
            if (
                held != null
                && result.IsWaiting
                && result.Output.Length == 0
                && Lisp.Waiting.Kind != LispAskKind.Pause
                && (_script != null || held == CommandLead || (HasLispCommand && held == Prompt.Text + " "))
            )
            {
                WriteHeldPrompt();
            }

            WriteLisp(result.Output);

            if (result.IsWaiting)
            {
                // ssget starts a line of its own.
                if (Lisp.Waiting.Kind == LispAskKind.Selection)
                {
                    _openLine = -1;
                }

                if (Lisp.Waiting.Kind == LispAskKind.Pause)
                {
                    BeginPause(finished);
                }
                else
                {
                    StartLispWait(finished);
                }

                if (!inBody)
                {
                    PumpScript();
                }

                return;
            }

            _lispTyped = false;

            // An (initdia) is for the next command of the routine that asked it: a routine that ends without one takes it back.
            _initDialogsPending = false;

            // The routine returns with a command it started still waiting and wrote nothing after the prompt it asked: AutoCAD writes
            // that prompt again (EE's UCS E, D1451), so the line is there for the answer or Esc to go on (the text of a routine
            // that follows the prompt is the line already).
            if (held != null && result.Output.Length == 0 && HasLispCommand && held == Prompt.Text + " ")
            {
                Write(held);
            }

            finished?.Invoke(result);
            CloseLispStep();
            RunQueuedScript(CadCommandOutcome.Completed);
            _reshapeTold.Clear();
            OpenPendingWindow();

            if (Current == null && Prompt == null)
            {
                FlushDeferredLispNotices(CadTexts.Get("cmd.common.command"));
            }

            TypeSentCommands();
        }

        /// <summary>
        /// Reads the lines of a SCRIPT a routine's command ran into the questions the routine then asks, as AutoCAD 2021 does
        /// (c56): <c>(command "_.SCRIPT" file) (setq p (getpoint))</c> takes its point from the file, and so do getstring,
        /// getint, getreal, getdist, getkword, entsel, ssget, read-line and a PAUSE; a line refused stops the script and the user
        /// answers. The lines left are read once the routine is done. Not measured, so left to the keyboard: grread.
        /// </summary>
        private void PumpScript()
        {
            if (_script != null && !_scriptFeeding && IsLispWaiting && Lisp.Waiting.Kind != LispAskKind.Input)
            {
                RunQueuedScript(CadCommandOutcome.Completed);
            }
        }

        // The text vla-SendCommand gave, typed once the routine that sent it has ended.
        private readonly Queue<(string Text, bool Echo)> _sentCommands = new Queue<(string Text, bool Echo)>();

        // Whether what is typed now was sent with no echo: the prompts are written without their answers.
        private bool _mutedSent;

        // What a reactor of an event sent: nothing is typed from inside an event, and after it only where the Command prompt is
        // free, never into a command of the user's.
        private readonly Queue<string> _heldCommands = new Queue<string>();

        // The rest of a sent text that started a script from inside a script: typed once that script has run.
        private readonly Queue<string> _afterScript = new Queue<string>();
        private bool _typingSent;
        private bool _closing;
        private int _sentWhileTyping;

        /// <summary>
        /// Gets or sets whether what runs now is a tool's command that a sent text started and that runs from the window's loop,
        /// after the text was typed: what its code or a reaction to its end sends is still one text sending the next.
        /// </summary>
        internal bool IsRunningSentCommand { get; set; }

        /// <summary>Gets whether a command that starts now comes of a sent text.</summary>
        internal bool StartsOfSentText => _typingSent || IsRunningSentCommand;

        /// <summary>
        /// Keeps the text of the object model's <c>SendCommand</c> to be typed once no routine runs: a space and the end of a
        /// line are each Enter, as in a script, and the end of the text is one too; the characters 27 (Esc) and 3 (Ctrl+C)
        /// cancel. An empty text is nothing typed.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="echo">Whether the answers are written on the command line; the prompts are either way.</param>
        internal void QueueSentCommand(string text, bool echo = true)
        {
            if (text.Length == 0)
            {
                return;
            }

            // A text sent by a click or a timer starts afresh; one sent by what a sent text started counts towards the limit.
            if (!StartsOfSentText)
            {
                _sentWhileTyping = _sentCommands.Count + _heldCommands.Count + _afterScript.Count + 1;
            }
            else if (++_sentWhileTyping > ScriptChainLimit)
            {
                if (_sentWhileTyping == ScriptChainLimit + 1)
                {
                    Write(
                        CadTexts.Format(
                            "cmd.lisp-wait.sendcommand-stopped-more-than-texts-one",
                            ScriptChainLimit.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                }

                return;
            }

            if (IsInEvent)
            {
                _heldCommands.Enqueue(text);
            }
            else
            {
                _sentCommands.Enqueue((text, echo));
            }
        }

        /// <summary>
        /// Types what was sent from outside a command, whatever the command line is at: it answers the prompt waiting, as
        /// AutoCAD 2021's <c>SendStringToExecute</c> does.
        /// </summary>
        internal void TypeSentNow()
        {
            if (_finishing == 0 && !_scriptFeeding)
            {
                TypeSentCommands();
            }
        }

        // A question of a tool's code takes what was sent and not yet typed, a word at a time, as AutoCAD 2021's does; what
        // is left is typed at the next question or once the command has ended.
        private void TypeSentAtQuestion()
        {
            if (_typingSent || _closing || _lispFeeding || _ending != null)
            {
                return;
            }

            while (_sentCommands.Count > 0 && Prompt != null && Prompt.IsAskedByCode && !Prompt.IsWaiting)
            {
                (string text, bool echo) = _sentCommands.Peek();
                text = text.Replace("\r\n", "\n").Replace('\r', '\n');
                bool cancels = text[0] == '\u001b' || text[0] == '\u0003';
                int stop = cancels ? 0 : text.IndexOfAny(new[] { '\n', '\u001b', '\u0003' });
                string line = stop < 0 ? text : text.Substring(0, stop);
                int length = cancels ? 0 : ScriptWordLength(line, false);
                int next = length;

                if (cancels || (next < text.Length && (text[next] == ' ' || text[next] == '\t' || text[next] == '\n')))
                {
                    next++;
                }

                // The rest goes back to the head of what was sent.
                (string Text, bool Echo)[] after = _sentCommands.Skip(1).ToArray();
                _sentCommands.Clear();

                if (next < text.Length)
                {
                    _sentCommands.Enqueue((text.Substring(next), echo));
                }

                foreach ((string Text, bool Echo) sent in after)
                {
                    _sentCommands.Enqueue(sent);
                }

                _typingSent = true;
                _mutedSent = !echo;

                try
                {
                    if (cancels)
                    {
                        Escape();
                    }
                    else
                    {
                        FeedScriptLine(line.Substring(0, length), false, true, out _);
                    }
                }
                finally
                {
                    _typingSent = false;
                    _mutedSent = false;
                }
            }

            // The answer ended the command: what is left is typed at the Command prompt.
            TypeSentIfIdle();
        }

        private bool IsInEvent => _eventDepth > 0 || Document.IsInSaveHandler || Document.IsInObjectHandler;

        // Types what was sent where no command waits to be asked first: after a change a window made, or a line that started
        // no command.
        private void TypeSentIfIdle()
        {
            if (_finishing == 0 && Current == null && Prompt == null && !_scriptFeeding)
            {
                TypeSentCommands();
            }
        }

        private void TypeSentCommands()
        {
            // Nothing sent: the interpreter is not so much as made.
            if (_sentCommands.Count + _heldCommands.Count + _afterScript.Count == 0)
            {
                return;
            }

            if (_typingSent || _closing || _lispFeeding || IsInEvent || Lisp.IsEvaluating || Lisp.IsWaiting)
            {
                return;
            }

            _typingSent = true;

            try
            {
                // A script waiting to replace the one that runs comes first: what follows it is typed after it.
                while (_scriptNext == null)
                {
                    if (_afterScript.Count > 0 && !_scriptFeeding)
                    {
                        TypeSent(_afterScript.Dequeue());
                    }
                    else if (_heldCommands.Count > 0 && Current == null && Prompt == null)
                    {
                        TypeSent(_heldCommands.Dequeue());
                    }
                    else if (_sentCommands.Count > 0)
                    {
                        (string text, bool echo) = _sentCommands.Dequeue();
                        _mutedSent = !echo;
                        TypeSent(text);
                        _mutedSent = false;
                    }
                    else
                    {
                        break;
                    }
                }

                while (_scriptNext != null && _sentCommands.Count > 0)
                {
                    _afterScript.Enqueue(_sentCommands.Dequeue().Text);
                }
            }
            finally
            {
                _sentCommands.Clear();
                _mutedSent = false;
                _typingSent = false;
            }
        }

        // Forgets what was sent and not yet typed, as the drawing closes.
        private void DropSentCommands()
        {
            _sentCommands.Clear();
            _heldCommands.Clear();
            _afterScript.Clear();
        }

        /// <summary>Types a sent text as a person would ahead of the prompts: a word refused says so and the next is read.</summary>
        private void TypeSent(string text)
        {
            string[] parts = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\u001b', '\u0003');

            for (int p = 0; p < parts.Length; p++)
            {
                if (p > 0)
                {
                    Escape();
                }

                string part = parts[p];

                // What no space or end of line entered is dropped by the Esc that follows it.
                if (p < parts.Length - 1)
                {
                    part = part.Substring(0, part.LastIndexOfAny(new[] { ' ', '\n' }) + 1);
                }

                if (part.Length == 0)
                {
                    continue;
                }

                // The last terminator is the Enter the end of its line is.
                if (part[part.Length - 1] == ' ' || part[part.Length - 1] == '\n')
                {
                    part = part.Substring(0, part.Length - 1);
                }

                string[] lines = part.Split('\n');

                for (int i = 0; i < lines.Length; i++)
                {
                    _typingLast =
                        p == parts.Length - 1
                        && i == lines.Length - 1
                        && _sentCommands.Count + _heldCommands.Count + _afterScript.Count == 0;
                    string remainder;

                    try
                    {
                        FeedScriptLine(lines[i], false, true, out remainder);
                    }
                    finally
                    {
                        _typingLast = false;
                    }

                    // A SCRIPT started inside a script runs once that one has: the rest of the text is held for after it.
                    if (_scriptNext != null)
                    {
                        var rest = new List<string>(lines.Skip(i + 1));

                        if (remainder != null)
                        {
                            rest.Insert(0, remainder);
                        }

                        string later = string.Join("\n", rest);

                        for (int q = p + 1; q < parts.Length; q++)
                        {
                            later += "\u001b" + parts[q];
                        }

                        if (later.Length > 0)
                        {
                            _afterScript.Enqueue(later + "\n");
                        }

                        return;
                    }
                }
            }
        }

        /// <summary>
        /// Starts the command that asks what the routine waits for: at the Command prompt one of its own; at the prompt of
        /// a command it suspends that command as a transparent one does, without the <c>&gt;&gt;</c> and the "Resuming" line,
        /// and answers it with the value of the form when the routine is done.
        /// </summary>
        private void StartLispWait(Action<LispResult> finished)
        {
            var carrier = new LispCarrier();
            var command = new CadCommand("LISP", c => LispWait(c, finished, carrier)) { AsksForCode = true };
            _lispCommand = command;
            _lispCarrier = carrier;

            if (Current == null)
            {
                // The question is no command of the user's: the changes before it and after it are still one run.
                CadUndoStep join = _lispJoinStep;
                Run(command, Array.Empty<string>());
                _lispJoinStep = join;
                return;
            }

            _suspended.Push(new Suspended(this, saveGathering: true) { ForLisp = true });
            Clear();
            Current = command;
            _context = new CadCommandContext(this, command, Array.Empty<string>());

            StartBody(command);
        }

        /// <summary>
        /// The prompts of an evaluation that waits: each question the routine asks is a prompt, its answer resumes the routine,
        /// and the body ends when the routine does. Ending early (Esc, an error) gives the routine <c>Function cancelled</c> until
        /// it ends.
        /// </summary>
        private IEnumerable<CadPrompt> LispWait(CadCommandContext c, Action<LispResult> finished, LispCarrier carrier)
        {
            LispResult result;

            // A get function leaves LASTPOINT as it was, base point and answer alike; the base point stands in for it only while
            // the prompt is up, so that @ measures from it (q3, q10).
            GeoPoint3 lastPoint = LastPoint3;
            bool ended = false;

            try
            {
                do
                {
                    LispAsk ask = Lisp.Waiting;
                    object answer = null;
                    bool first = true;
                    lastPoint = LastPoint3;

                    while (ask.Kind != LispAskKind.Pause)
                    {
                        CadPrompt prompt =
                            ask.Kind == LispAskKind.Code
                                ? ask.Prompt
                                : LispPrompt(ask, first)
                                    .Abbreviating(ask.Keywords, ask.Abbreviations)
                                    .WithInitgetKeywords();
                        first = false;
                        _lispAsk = ask;
                        _lispAskPrompt = prompt;
                        yield return prompt;
                        _lispAsk = null;
                        _lispAskPrompt = null;

                        if (TakeLispAnswer(ask, prompt, c.Input, out answer))
                        {
                            StopWatchingRefusal();
                            break;
                        }
                    }

                    SetLastPoint(lastPoint);
                    result = Lisp.Resume(answer);

                    // The routine ran a command meanwhile, which took this command's place: the rest of the evaluation goes on
                    // in the session, not in this body.
                    if (carrier.Retired)
                    {
                        LispContinue(result, finished, inBody: true);
                        yield break;
                    }

                    WriteLisp(result.Output);
                } while (result.IsWaiting);

                ended = true;
                _lispValue = !_lispAnswers || result.Failed ? null : result.Value;
                finished?.Invoke(result);
            }
            finally
            {
                // A body that gave its place leaves alone what the question that came after it asks.
                if (!carrier.Retired)
                {
                    _lispAsk = null;
                    _lispAskPrompt = null;

                    // Esc or an error ended the wait with a base point still the last point.
                    if (!ended)
                    {
                        SetLastPoint(lastPoint);
                    }

                    // The wait ended before the routine did: it is told Function cancelled by RunLispCancel, once this command is
                    // gone, and asks again as often as it likes, each question a wait of its own. The undo step ends here and
                    // is opened again, under the same name, by what the routine changes after that.
                    string stepName = _lispStepName;
                    CloseLispStep();

                    if (Lisp.IsWaiting)
                    {
                        _lispStepName = stepName;
                        _lispCancelling = true;
                        _lispCancelFinished = finished;
                    }
                }
            }
        }

        /// <summary>
        /// Tells the routine whose wait ended <c>Function cancelled</c>, now that the command that carried the wait is gone: the
        /// routine goes on from there, and what it asks next is a wait of its own, what it starts a command of its own. Does
        /// nothing where no wait was cancelled.
        /// </summary>
        private void RunLispCancel()
        {
            if (!_lispCancelling)
            {
                return;
            }

            Action<LispResult> finished = _lispCancelFinished;
            _lispCancelling = false;
            _lispCancelFinished = null;
            _lispCommand = null;
            _lispCarrier = null;
            LispResult result = Lisp.CancelWait();

            // A routine the cancel ended is not told so again: the command line keeps what Esc made of the command.
            if (!result.IsWaiting)
            {
                // AutoCAD 2021 closes the group of a routine cancelled, so the next command stands alone, U writing "LINE" then
                // "GROUP CM"; one that ran no command names the next step, as one that ends by itself does ("MYCMD").
                if (_routineName != null)
                {
                    if (_routineCommands == 0)
                    {
                        _namesNextStep = _routineName;
                    }
                    else
                    {
                        Document.GroupLeftOpen = null;
                    }
                }

                _routineName = null;
                RaiseLispEnds(result);
            }

            LispContinue(result, result.IsWaiting ? finished : null);

            if (!result.IsWaiting)
            {
                Changed();
            }
        }

        /// <summary>The prompt a question of a routine is asked with: its message as it wrote it, the keywords of <c>initget</c>, the base point.</summary>
        private CadPrompt LispPrompt(LispAsk ask, bool first)
        {
            // The message up to its last new line is written as lines, the rest is the prompt.
            string message = LispPrinter.Display(ask.Message ?? string.Empty);
            int lineEnd = message.LastIndexOf('\n');

            // The first of them goes on the line the routine left open, and a message that starts with a new line ends it.
            if (first && lineEnd >= 0)
            {
                string[] written = message.Substring(0, lineEnd).Split('\n');

                for (int i = 0; i < written.Length; i++)
                {
                    if (i == 0 && HasOpenLine)
                    {
                        WriteOnOpenLine(written[i]);
                    }
                    else if (lineEnd > 0)
                    {
                        Write(written[i]);
                    }
                }
            }

            string text = message.Substring(lineEnd + 1);

            // entsel and nentsel with no message ask AutoCAD's own.
            if (ask.Message == null && (ask.Kind == LispAskKind.Entity || ask.Kind == LispAskKind.NestedEntity))
            {
                text = "Select object: "; // not translated: AutoLISP, or what an entsel routine is asked
            }

            IReadOnlyList<string> keywords = ask.Keywords;
            var shown = new List<string>(keywords.Count);
            var global = new List<string>();

            foreach (string word in keywords)
            {
                if (word.Length > 1 && word[0] == '_')
                {
                    global.Add(word);
                }
                else
                {
                    shown.Add(word);
                }
            }

            string[] hiddenGlobal = global.Count > 0 ? global.ToArray() : null;
            bool anyText = (ask.Flags & 128) != 0;
            bool dashedBand = (ask.Flags & 32) != 0;
            GeoPoint2? basePoint = null;

            if (ask.BasePoint.HasValue)
            {
                GeoPoint2 world = Ucs.ToWorld(new GeoPoint2(ask.BasePoint.Value.X, ask.BasePoint.Value.Y));
                basePoint = world;

                // A point typed as @dx,dy is measured from the base point given.
                SetLastPoint(new GeoPoint3(world.X, world.Y, Ucs.Origin.Z + ask.BasePoint.Value.Z));
            }

            CadPrompt built;

            switch (ask.Kind)
            {
                case LispAskKind.Point:
                case LispAskKind.Corner:
                    built = CadPrompt
                        .ForPoint(text, basePoint, shown, null, anyText)
                        .FromZ(ask.BasePoint.HasValue ? Ucs.Origin.Z + ask.BasePoint.Value.Z : (double?)null)
                        .AsRaw();

                    if (ask.Kind == LispAskKind.Point)
                    {
                        built = built.MeasuringFromLastPoint();
                    }

                    if ((ask.Flags & 8) == 0)
                    {
                        built = built.CheckingLimits();
                    }

                    built = ask.Kind == LispAskKind.Corner ? built.AsCorner() : built.AsPoint();

                    if (dashedBand)
                    {
                        built = built.WithDashedBand();
                    }

                    break;
                case LispAskKind.Distance:
                    CadPrompt distance = CadPrompt
                        .ForDistance(text, basePoint, shown)
                        .AsRaw()
                        .RefusingNumbers(ask.Flags);
                    distance =
                        (ask.Flags & 64) != 0
                            ? distance.Planar()
                            : distance.In3D(
                                ask.BasePoint.HasValue ? Ucs.Origin.Z + ask.BasePoint.Value.Z : (double?)null
                            );

                    if (dashedBand)
                    {
                        distance = distance.WithDashedBand();
                    }
                    built = anyText ? distance.AcceptingText() : distance;
                    break;
                case LispAskKind.Angle:
                case LispAskKind.Orient:
                    CadPrompt angle = CadPrompt.ForAngle(text, basePoint, shown).AsRaw().RefusingNumbers(ask.Flags);
                    angle = ask.Kind == LispAskKind.Orient ? angle.FromEast() : angle;

                    if (dashedBand)
                    {
                        angle = angle.WithDashedBand();
                    }
                    built = anyText ? angle.AcceptingText() : angle;
                    break;
                case LispAskKind.Integer:
                case LispAskKind.Real:
                    built = CadPrompt
                        .ForKeywordOrText(text, shown, null)
                        .AsRaw(endsAtSpace: true)
                        .AskingNumber(ask.Kind == LispAskKind.Integer);
                    break;
                case LispAskKind.String:
                    return CadPrompt.ForString(text).AsRaw(endsAtSpace: !ask.Spaces);
                case LispAskKind.Line:
                    // read-line and read-char show no prompt: the line typed is echoed alone (AutoCAD 2021, r7), spaces and all.
                    return CadPrompt.ForString(string.Empty).AsRaw();
                case LispAskKind.Keyword:
                    CadPrompt keyword = CadPrompt.ForKeyword(text, shown).AsRaw();
                    built = anyText ? keyword.AcceptingText() : keyword;
                    break;
                case LispAskKind.Entity:
                case LispAskKind.NestedEntity:
                    built = CadPrompt.ForEntity(text, shown).Expecting("Last").AsRaw();
                    break;
                case LispAskKind.Input:
                    // grread shows no words and writes no line; what is pressed or clicked answers it (CadCommandSession.GrRead.cs).
                    return CadPrompt.ForGrRead(ask.Moves);
                default:
                    CadPrompt selection = CadPrompt.ForSelection();

                    if (keywords.Count > 0)
                    {
                        selection = selection.Hiding(new List<string>(keywords).ToArray());
                    }

                    return selection;
            }

            return hiddenGlobal != null ? built.Hiding(hiddenGlobal) : built;
        }

        /// <summary>
        /// Turns the answer a prompt got into the value the routine is resumed with, or writes the refusal and says the prompt
        /// is to be asked again: a point as a list of three reals in the UCS, a distance or an angle as a real, an integer or a
        /// real, the text, the keyword as <c>initget</c> wrote it, the object as <c>(ename (x y z))</c>, the handles of a set.
        /// </summary>
        private bool TakeLispAnswer(LispAsk ask, CadPrompt prompt, CadInput input, out object answer)
        {
            answer = null;
            int flags = ask.Flags;

            // A tool's function takes the answer as a tool's command does.
            if (ask.Kind == LispAskKind.Code)
            {
                answer = input;
                return true;
            }

            // grread: the list of the key, click or move that answered it.
            if (ask.Kind == LispAskKind.Input)
            {
                answer = TakeGrAnswer();
                return true;
            }

            // A keyword of initget is the answer whatever kind asked, except numeric/angle get functions prefer a valid value over a matching keyword.
            if (input.Kind == CadInputKind.Keyword)
            {
                string raw = input.Typed ?? input.Text;

                if (
                    (ask.Kind == LispAskKind.Integer || ask.Kind == LispAskKind.Real)
                    && TryLispNumber(ask, raw, out object number)
                )
                {
                    answer = number;
                    return !NumberRefused(ask.Flags, Convert.ToDouble(number, CultureInfo.InvariantCulture));
                }

                if (ask.Kind == LispAskKind.Distance && TryLength(raw, out double distance))
                {
                    answer = distance;
                    return !NumberRefused(ask.Flags, distance);
                }

                if (
                    (ask.Kind == LispAskKind.Angle || ask.Kind == LispAskKind.Orient)
                    && TryAngle(raw, prompt, out double radians)
                )
                {
                    double measured = MeasuredAngle(prompt, radians, raw);
                    answer = measured;
                    return !NumberRefused(ask.Flags, measured);
                }

                answer = input.Text;
                return true;
            }

            switch (ask.Kind)
            {
                case LispAskKind.Point:
                case LispAskKind.Corner:
                    if (input.IsPoint)
                    {
                        answer = LispPointOf(input);
                        return true;
                    }

                    if (input.IsNone && (flags & 1) != 0)
                    {
                        if ((flags & 128) != 0)
                        {
                            answer = string.Empty;
                            return true;
                        }

                        return Refuse(
                            ask.Keywords.Count > 0
                                ? CadTexts.Get("cmd.common.point-or-option")
                                : CadTexts.Get("cmd.common.invalid-point")
                        );
                    }

                    answer = input.Kind == CadInputKind.Text ? input.Text : null;
                    return true;
                case LispAskKind.Distance:
                case LispAskKind.Angle:
                case LispAskKind.Orient:
                    if (input.Kind == CadInputKind.Number)
                    {
                        double value =
                            ask.Kind == LispAskKind.Distance
                                ? input.Number
                                : MeasuredAngle(prompt, input.Number, input.Text);
                        answer = value;
                        return !NumberRefused(flags, value);
                    }

                    if (input.IsNone && (flags & 1) != 0)
                    {
                        if ((flags & 128) != 0)
                        {
                            answer = string.Empty;
                            return true;
                        }

                        return Refuse(Refused(prompt));
                    }

                    answer = input.Kind == CadInputKind.Text ? input.Text : null;
                    return true;
                case LispAskKind.Integer:
                case LispAskKind.Real:
                    return TakeLispNumber(ask, prompt, input, out answer);
                case LispAskKind.String:
                case LispAskKind.Line:
                    answer = input.Kind == CadInputKind.Text ? input.Text : string.Empty;
                    return true;
                case LispAskKind.Keyword:
                    if (input.IsNone && (flags & 1) != 0)
                    {
                        if ((flags & 128) != 0)
                        {
                            answer = string.Empty;
                            return true;
                        }

                        return Refuse(CadTexts.Get("cmd.common.invalid-option"));
                    }

                    answer = input.Kind == CadInputKind.Text ? input.Text : null;
                    return true;
                case LispAskKind.Entity:
                case LispAskKind.NestedEntity:
                    answer = input.Handles.Count == 0 ? null : LispEntityOf(input);
                    return true;
                default:
                    answer = new List<string>(
                        input.PickOrder.Count == input.Handles.Count ? input.PickOrder : input.Handles
                    );
                    return true;
            }
        }

        /// <summary>
        /// The handles in the order of their hex numbers, ties broken ordinally by text: newest (highest) first when
        /// <paramref name="newestFirst"/> is true, oldest (lowest) first otherwise.
        /// </summary>
        internal static List<string> SortHandlesByNumber(IEnumerable<string> handles, bool newestFirst)
        {
            var numbered = new List<KeyValuePair<ulong, string>>();

            foreach (string handle in handles)
            {
                ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value);
                numbered.Add(new KeyValuePair<ulong, string>(value, handle));
            }

            numbered.Sort(
                (a, b) =>
                {
                    int order = newestFirst ? b.Key.CompareTo(a.Key) : a.Key.CompareTo(b.Key);
                    return order != 0 ? order : string.CompareOrdinal(a.Value, b.Value);
                }
            );

            var sorted = new List<string>(numbered.Count);

            foreach (KeyValuePair<ulong, string> pair in numbered)
            {
                sorted.Add(pair.Value);
            }

            return sorted;
        }

        /// <summary>
        /// The handles in the order of their numbers, the newest first, ties by the text: the order AutoCAD counts the set of ALL in
        /// (runs/hhh and runs/nnn: a routine that walks the set meets the line made last before the text made first).
        /// </summary>
        private static List<string> NewestFirst(IEnumerable<string> handles) =>
            SortHandlesByNumber(handles, newestFirst: true);

        /// <summary>Parses a typed answer as an integer or real for getint/getreal without writing refusals.</summary>
        private static bool TryLispNumber(LispAsk ask, string text, out object value)
        {
            value = null;
            string typed = (text ?? string.Empty).Trim();

            if (ask.Kind == LispAskKind.Integer)
            {
                if (
                    int.TryParse(typed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole)
                    && whole >= -32768
                    && whole <= 32767
                )
                {
                    value = whole;
                    return true;
                }

                return false;
            }

            if (TryLispReal(typed, out double real))
            {
                value = real;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Parses a real for <c>getreal</c> as AutoCAD 2021 does: decimal, scientific (exponent in <c>[-99, 99]</c>), or
        /// integer/mixed fraction (<c>1/2</c>, <c>-1/2</c>, <c>1-1/2</c>), never feet/inches regardless of <c>LUNITS</c>.
        /// </summary>
        private static bool TryLispReal(string text, out double value)
        {
            value = 0.0;
            string typed = (text ?? string.Empty).Trim();

            if (typed.Length == 0 || typed.IndexOf(' ') >= 0)
            {
                return false;
            }

            return CadUnits.TryLength(typed, 2, out value);
        }

        /// <summary>getint and getreal: the text typed read as a number, with the refusals of AutoCAD 2021 for text, for an integer out of range and for the bits of <c>initget</c>.</summary>
        private bool TakeLispNumber(LispAsk ask, CadPrompt prompt, CadInput input, out object answer)
        {
            answer = null;
            string typed = (input.Text ?? string.Empty).Trim();
            bool integer = ask.Kind == LispAskKind.Integer;
            bool hasKeywords = ask.Keywords.Count > 0;

            if (input.IsNone || typed.Length == 0)
            {
                if ((ask.Flags & 1) == 0)
                {
                    return true;
                }

                if ((ask.Flags & 128) != 0)
                {
                    answer = string.Empty;
                    return true;
                }

                return Refuse(NumberValueRefusal(integer, hasKeywords));
            }

            string keyword = prompt.MatchKeyword(typed);

            if (keyword != null)
            {
                answer = keyword;
                return true;
            }

            if (integer)
            {
                if (!IsWholeToken(typed))
                {
                    return AnyTextOr(ask, typed, NumberValueRefusal(integer: true, hasKeywords), out answer);
                }

                if (
                    !int.TryParse(typed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole)
                    || whole < -32768
                    || whole > 32767
                )
                {
                    return AnyTextOr(
                        ask,
                        typed,
                        hasKeywords
                            ? CadTexts.Get("cmd.lisp-wait.requires-an-integer-between-32768-and")
                            : CadTexts.Get("cmd.lisp-wait.requires-an-integer-between-32768-and-2"),
                        out answer
                    );
                }

                answer = whole;
                return !NumberRefused(ask.Flags, whole);
            }

            if (!TryLispReal(typed, out double real))
            {
                return AnyTextOr(ask, typed, NumberValueRefusal(integer: false, hasKeywords), out answer);
            }

            answer = real;
            return !NumberRefused(ask.Flags, real);
        }

        private static string NumberValueRefusal(bool integer, bool hasKeywords) =>
            integer
                ? (
                    hasKeywords
                        ? CadTexts.Get("error.lisp-wait.requires-an-integer-value-or-option")
                        : CadTexts.Get("cmd.common.requires-integer")
                )
                : (
                    hasKeywords
                        ? CadTexts.Get("error.lisp-wait.requires-numeric-value-or-option-keyword")
                        : CadTexts.Get("cmd.common.requires-numeric-value")
                );

        /// <summary>Whether <paramref name="text"/> is an optional sign followed by one or more ASCII digits (even if it overflows 32-bit int).</summary>
        private static bool IsWholeToken(string text)
        {
            int start = text.Length > 0 && (text[0] == '+' || text[0] == '-') ? 1 : 0;

            if (start >= text.Length)
            {
                return false;
            }

            for (int i = start; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>With <c>(initget 128)</c> the text that is no number is the answer; else the refusal is written.</summary>
        private bool AnyTextOr(LispAsk ask, string typed, string refusal, out object answer)
        {
            answer = null;

            if ((ask.Flags & 128) != 0)
            {
                answer = typed;
                return true;
            }

            return Refuse(refusal);
        }

        /// <summary>Writes a refusal and tells the caller the prompt is asked again.</summary>
        private bool Refuse(string message)
        {
            Write(message);
            Changed();
            return false;
        }

        /// <summary>Whether the bits of <c>initget</c> refuse a number: 2 a zero, 4 a negative, both either; writes the words.</summary>
        private bool NumberRefused(int flags, double value)
        {
            string message = CadPrompt.NumberRefusal(flags, value);

            if (message == null)
            {
                return false;
            }

            Refuse(message);
            return true;
        }

        private double CurrentElevation =>
            Document.WorkingSpace.IsModel ? Document.Database.Elevation : Document.Database.Pelevation;

        /// <summary>The point a prompt was answered with, in the UCS, as a list of three reals.</summary>
        private LispCons LispPointOf(CadInput input)
        {
            GeoPoint3 inUcs = Ucs.ToUcs(
                new GeoPoint3(input.Point.X, input.Point.Y, CadCommands.PointElevation(this, input))
            );
            return (LispCons)LispInterpreter.ListOf(new object[] { inUcs.X, inUcs.Y, inUcs.Z });
        }

        /// <summary>What entsel gives for the object picked: <c>(ename (x y z))</c>, the point the object was picked at in the UCS.</summary>
        private object LispEntityOf(CadInput input)
        {
            string handle = input.Handles[0];

            if (Document.FindEntity(handle) == null)
            {
                return null;
            }

            GeoPoint2 at = input.IsPickedAt ? Ucs.ToUcs(input.Point) : GeoPoint2.Origin;
            double z = input.IsPickedAt ? CurrentElevation : 0.0;
            object point = LispInterpreter.ListOf(new object[] { at.X, at.Y, z });
            return LispInterpreter.ListOf(new[] { new LispEntityName(handle), point });
        }

        /// <summary>entsel's L: the object made last, or nil where there is none.</summary>
        private bool AnswerLispLast(string echo)
        {
            Echo(echo);
            string last = LastVisible();

            return Answer(
                last == null
                    ? CadInput.Nothing
                    : new CadInput(CadInputKind.Selection, default, 0.0, null, new[] { last }),
                null,
                null
            );
        }

        /// <summary>
        /// Takes text typed while a routine waits: what starts with <c>(</c> or <c>!</c> is not AutoLISP then, as AutoCAD's
        /// "Can't reenter LISP." says, and goes to the prompt as typed; at <c>getstring</c> without its first argument the
        /// space ends the text and the rest of the line is the next input.
        /// </summary>
        /// <param name="text">The text typed.</param>
        /// <param name="taken">Whether the text was taken here, and what taking it gave.</param>
        /// <returns>True when this dealt with the text.</returns>
        private bool FeedLispAsk(string text, out bool taken)
        {
            taken = false;

            // read-line and read-char take the line as typed: a parenthesis starts no refusal and a space ends nothing.
            if (_lispAsk == null || Prompt == null || _lispAsk.Kind == LispAskKind.Line)
            {
                return false;
            }

            string start = text.TrimStart();
            bool isStringPrompt = Prompt.Kind == CadPromptKind.String;

            if (
                (start.StartsWith("(", StringComparison.Ordinal) || start.StartsWith("!", StringComparison.Ordinal))
                && (!isStringPrompt || !Prompt.TakesSpaces || EvaluatesTypedText)
            )
            {
                Write(Prompt.Echo(isStringPrompt ? text : text.Trim()));
                Write(CadTexts.Get("cmd.lisp-wait.cant-reenter-lisp"));
                taken = Refeed(text);
                return true;
            }

            if (!ReferenceEquals(Prompt, _lispAskPrompt) || Prompt.TakesSpaces)
            {
                return false;
            }

            int searchFrom = 0;

            if (text.StartsWith("\"", StringComparison.Ordinal))
            {
                int close = text.IndexOf('"', 1);

                if (close > 0)
                {
                    searchFrom = close + 1;
                }
            }

            int space = text.IndexOf(' ', searchFrom);

            if (space < 0)
            {
                return false;
            }

            // The space typed is the end of the answer and leaves the line open: what the routine writes next (its value) goes on
            // the echo line, as AutoCAD writes "Str: hello "hello"".
            string rest = text.Substring(space + 1);
            string answered = text.Substring(0, space);
            string echo = Prompt.Echo(answered);
            int line = _history.Count;
            taken = Feed(answered);

            if (_history.Count > line + 1 && _history[line] == echo)
            {
                _history[line] = CadTexts.Keep(CadTexts.Join(_history[line], " ", _history[line + 1]));
                _extendedFrom = Math.Min(_extendedFrom, line);
                TakeBackHistory(line + 1, 1);
            }

            if (!string.IsNullOrWhiteSpace(rest))
            {
                taken = FeedLine(rest);
            }

            return true;
        }
    }
}
