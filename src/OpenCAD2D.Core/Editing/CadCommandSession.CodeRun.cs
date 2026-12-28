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
                return false;
            }

            _context.Input = CadInput.Nothing;
            Advance();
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
