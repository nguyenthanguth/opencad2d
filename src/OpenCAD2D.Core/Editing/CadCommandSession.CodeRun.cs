using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// What a command written as plain code asks of the session (<see cref="CadCodeRun"/>): its question shown while the code
    /// stands inside the call, and whether the answers come from a program.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // How many callers have more of their text to feed, a script line's next word or a macro's: a command that waits in
        // the window's loop would not get it.
        private int _moreInput;

        // Set while every command is ended from outside, so that a question of a tool's code does not take the Esc and ask again;
        // set for good once the session's drawing closes.
        private bool _endingCode;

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
        internal bool IsEndingForNext { get; private set; }

        private void EndForNext()
        {
            bool was = IsEndingForNext;
            IsEndingForNext = true;

            try
            {
                EscapeAll();
            }
            finally
            {
                IsEndingForNext = was;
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
            while (_afterCode.Count > 0 && !_endingCode && Prompt?.IsWaiting != true)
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

            WriteLines(text);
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
