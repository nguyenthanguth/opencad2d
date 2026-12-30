using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>Why the commands of a session are ended (<see cref="CadCommandSession.EndCommands"/>). Esc is not one: it is
    /// <see cref="CadCommandSession.Escape"/>, one command at a time, and a tool's question is told Cancel.</summary>
    internal enum CadEndReason
    {
        /// <summary>Another command is to start: a command typed or clicked over one, <c>^C</c> of a macro. A tool's code is
        /// told Cancel and goes on, what it commits kept, and the next command waits for it, as in AutoCAD.</summary>
        NextCommand,

        /// <summary>A program or a part of the window cancels what runs, as <c>^C^C</c> does: Remote, MCP, a value refused, a
        /// ribbon button, a command of the menu of a layout tab. The session goes on as before.</summary>
        Cancel,

        /// <summary>A layout tab was clicked.</summary>
        LayoutTab,

        /// <summary>The window is about to work on the drawing itself: a save, New or Open with their dialogs, a sheet set.</summary>
        WindowAction,

        /// <summary>The drawing is closed, or read again from its file.</summary>
        DrawingClosed,

        /// <summary>The app is closed.</summary>
        AppClosed,
    }

    /// <summary>
    /// What a command written as plain code asks of the session (<see cref="CadCodeRun"/>): its question shown while the code
    /// stands inside the call, and whether the answers come from a program.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // How many callers have more of their text to feed, a script line's next word or a macro's: a command that waits in
        // the window's loop would not get it.
        private int _moreInput;

        // Why every command is being ended, so that a question of a tool's code does not take the Esc and ask again; null
        // while none is. After a layout tab, a window's action or a closing it stays until the next command starts.
        private CadEndReason? _ending;

        // What a program fed, or the command the user started, while code was at work on the window's thread: run in turn at
        // the next question or once the command has ended, as AutoCAD reads what was typed ahead.
        private readonly Queue<Action> _afterCode = new Queue<Action>();

        // The thread that last went on with a command of the session: a tool's editor is used there.
        private int _ownerThread = Environment.CurrentManagedThreadId;

        /// <summary>Gets whether this thread may use the command line for a tool's code.</summary>
        internal bool IsOwnerThread => Environment.CurrentManagedThreadId == _ownerThread;

        /// <summary>
        /// Gets whether the commands are being ended for another that is to start: a tool's code is then told Cancel and goes
        /// on, as in AutoCAD, and is not ended under its own feet.
        /// </summary>
        internal bool IsEndingForNext => _ending == CadEndReason.NextCommand;

        /// <summary>
        /// Ends the commands of the session, saying why: the one way they are ended from outside. Every command running is
        /// ended as Esc ends it, what it made kept, and a waiting routine of AutoLISP with it. A tool's code that goes on is
        /// ended under its feet, its open transactions aborted, but for <see cref="CadEndReason.NextCommand"/>.
        /// </summary>
        /// <param name="why">Why.</param>
        /// <returns>False only for <see cref="CadEndReason.NextCommand"/> where a tool's code waits in the window's loop: it
        /// is told Cancel, the command ends once the code has returned, and what follows is to wait for that
        /// (<see cref="RunAfterCode"/>).</returns>
        internal bool EndCommands(CadEndReason why)
        {
            switch (why)
            {
                case CadEndReason.NextCommand:
                    if (EndCodeForNext())
                    {
                        return false;
                    }

                    EscapeUntilIdle(why);
                    return true;
                case CadEndReason.Cancel:
                    EscapeUntilIdle(why);
                    return true;
                default:
                    AbortLisp(why);

                    // A few presses at most: each ends one command, and the commands suspended are few.
                    for (int press = 0; press < 32 && (IsRunning || IsLispWaiting); press++)
                    {
                        Escape();
                    }

                    return true;
            }
        }

        /// <summary>Keeps what is to run once the tool's code that was told Cancel has returned.</summary>
        /// <param name="next">What runs then.</param>
        internal void RunAfterCode(Action next) => _afterCode.Enqueue(next);

        /// <summary>
        /// Esc until no command runs, as AutoCAD's <c>^C^C</c> gets out of a nested state. One Esc ends only the form of
        /// AutoLISP that waits at another command's prompt and puts that command back; the command then gets its own Esc, its
        /// <c>*Cancel*</c> and the close of its undo step, rather than being overwritten by the next one. The loop is bounded:
        /// five commands of transparent nesting and a form waiting each take one Esc, and Esc at a nested prompt of -LAYER goes
        /// back to its option prompt, as in AutoCAD.
        /// </summary>
        private void EscapeUntilIdle(CadEndReason why)
        {
            CadEndReason? was = _ending;
            // Inside an end for the next command it stays one, whatever ends inside it.
            _ending = was == CadEndReason.NextCommand ? was : why;

            try
            {
                for (int guard = 0; guard < 16 && (IsRunning || _lispText != null); guard++)
                {
                    Escape();
                }
            }
            finally
            {
                _ending = was;
            }
        }

        // Keeps what a program feeds while the code is at work; false where the prompt takes it, or nobody keeps it.
        private bool KeptForCode(Action feed)
        {
            if (Prompt == null || !Prompt.IsCodeAtWork || !(IsAnsweredByProgram || _macroFeeding || _scriptFeeding))
            {
                return false;
            }

            _afterCode.Enqueue(feed);
            return true;
        }

        /// <summary>
        /// Where a tool's code waits for an answer on the window's thread and something else is to run, tells the code Esc and
        /// keeps the command: it ends once the code has returned, and what follows waits for that. AutoCAD 2021 hands the code
        /// Cancel before the next command starts.
        /// </summary>
        /// <returns>False where no code of the session waits there.</returns>
        private bool EndCodeForNext()
        {
            if (!CadCodeRun.WaitsInLoop(this))
            {
                return false;
            }

            // What runs inside the question goes first; then the code is answered.
            for (int guard = 0; guard < 16 && IsRunning && Prompt?.IsCodeAtWork != true; guard++)
            {
                if (Prompt?.IsAskedByCode == true && Prompt.CodeRun.IsInLoop)
                {
                    Prompt.CodeRun.End();
                    Escape();
                    break;
                }

                Escape();
            }

            return IsRunning;
        }

        // Runs what was kept while the code was at work, as far as the prompts take it.
        private void RunKeptForCode()
        {
            while (_afterCode.Count > 0 && _ending == null && Prompt?.IsWaiting != true)
            {
                Action next = _afterCode.Dequeue();

                using (_afterCode.Count > 0 ? FeedingMore() : null)
                {
                    next();
                }
            }
        }

        /// <summary>
        /// Gets whether what is fed now is one of several answers a program gives one after another: AutoLISP's <c>command</c>,
        /// a script, a Remote client or the MCP server, the text of <c>SendCommand</c>, a macro or a line with words left.
        /// </summary>
        internal bool IsAnsweredByProgram =>
            _lispFeeding || _script != null || _programFeeding || _typingSent || _moreInput > 0;

        // Whether the line of a sent text being typed is the last of all that was sent.
        private bool _typingLast;

        /// <summary>
        /// Gets whether a command that starts now has answers still to come from whoever starts it, so that it cannot wait in
        /// the window's loop: as <see cref="IsAnsweredByProgram"/>, but not the last line of a sent text. A ribbon button's
        /// <c>SendStringToExecute("PLATE ")</c> has nothing after it, and its command runs on the window's thread as a typed one.
        /// </summary>
        internal bool HasMoreToFeed =>
            _lispFeeding || _script != null || _programFeeding || (_typingSent && !_typingLast) || _moreInput > 0;

        /// <summary>Says that the caller has more to feed after what it feeds now, until the value returned is disposed of.</summary>
        /// <returns>What ends it.</returns>
        internal IDisposable FeedingMore()
        {
            _moreInput++;
            return new MoreInput(this);
        }

        /// <summary>
        /// Writes what a tool's code wrote, as AutoLISP's <c>princ</c> is written, but a new line at the end of the text only
        /// ends the line: AutoCAD 2021 shows no empty line between "E\n" and the "F" written after it.
        /// </summary>
        /// <param name="text">The text.</param>
        internal void WriteCode(string text)
        {
            if (_lispFeeding)
            {
                _codeSaid.Add(text);
            }

            // Code that goes on after its command was ended under it: the Command prompt the end left for AutoLISP's next
            // text is not the line this is written on.
            string held = null;

            if (CadCodeRun.Current is { IsInLoop: true, IsEnding: true })
            {
                (held, _lispPrefix) = (_lispPrefix, null);
            }

            WriteLines(text);
            _lispPrefix = held ?? _lispPrefix;
            TellCodeWrote();
        }

        // Raised on the window's thread once a tool's code has written, so that the window shows it when no prompt follows:
        // a button of the tool's own window, a timer, a click on its pane.
        internal event EventHandler CodeWrote;

        private bool _codeWroteTold;

        // Posted, and once for all that is written meanwhile: a loop of 10 000 lines in a command is shown once.
        private void TellCodeWrote()
        {
            ICadCodeLoop loop = CadCodeHost.Loop;

            if (CodeWrote == null || _codeWroteTold || loop == null || !loop.CanRun)
            {
                return;
            }

            _codeWroteTold = true;
            loop.Post(() =>
            {
                _codeWroteTold = false;
                CodeWrote?.Invoke(this, EventArgs.Empty);
            });
        }

        // What a tool wrote while AutoLISP fed its command, written again where CMDECHO 0 takes the echo back.
        private readonly List<string> _codeSaid = new List<string>();

        private void WriteLines(string text)
        {
            bool ends = text.EndsWith("\n", StringComparison.Ordinal);
            string lines = ends ? text.Substring(0, text.Length - 1) : text;

            if (lines.Length > 0)
            {
                WriteLisp(lines);
            }
            else if (ends && !HasOpenLine)
            {
                Write(string.Empty);
            }

            if (ends)
            {
                _openLine = -1;
            }
        }

        /// <summary>
        /// Goes on with the body of a command of plain code, which shows the question it was given or ends; false where the
        /// command is no longer the one running.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <returns>Whether it went on.</returns>
        internal bool ResumeCode(CadCommand command)
        {
            if (!ReferenceEquals(Current, command) || _body == null)
            {
                // Ended from outside: what was typed ahead for it goes with it.
                _afterCode.Clear();
                return false;
            }

            _context.Input = CadInput.Nothing;
            Advance();
            RunKeptForCode();
            return true;
        }

        /// <summary>
        /// Starts the command that asks a question for code that runs in no command: at the Command prompt as one of its own,
        /// at another command's prompt interrupting it, as a question of AutoLISP does.
        /// </summary>
        /// <param name="carrier">The command that asks.</param>
        internal void StartAsking(CadCommand carrier)
        {
            if (Current == null)
            {
                Run(carrier, Array.Empty<string>());
                return;
            }

            _suspended.Push(new Suspended(this, saveGathering: true) { ForLisp = true });
            Clear();
            Current = carrier;
            _context = new CadCommandContext(this, carrier, Array.Empty<string>());
            StartBody(carrier);
        }

        private sealed class MoreInput : IDisposable
        {
            private CadCommandSession _session;

            internal MoreInput(CadCommandSession session) => _session = session;

            public void Dispose()
            {
                if (_session != null)
                {
                    _session._moreInput--;
                    _session = null;
                }
            }
        }
    }
}
