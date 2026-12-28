using System;
using System.Collections.Generic;
using GeometryHelper;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// One run of a tool's command: the transactions it started. Where the tool throws or is stopped, those still open are
    /// aborted, innermost first, and what it committed stays, one step U takes back. Where the command is ended while the
    /// tool's code goes on (a layout tab clicked, Remote's cancel, the drawing closed), the same is done and the code writes
    /// no more: <see cref="End"/>.
    /// </summary>
    internal sealed class ToolRun
    {
        private readonly List<Transaction> _open = new List<Transaction>();

        /// <summary>
        /// Gets the run whose code this thread runs; null where it runs none, or runs what is no part of the command: the
        /// button of a window while the command waits at a question.
        /// </summary>
        internal static ToolRun Current => CadCodeRun.Current?.Kept as ToolRun;

        /// <summary>Gets whether the command of the run was ended under the code that runs.</summary>
        internal bool IsOver { get; private set; }

        /// <summary>Runs the code of the command this thread runs.</summary>
        internal static void Run(Action code)
        {
            CadCodeRun command = CadCodeRun.Current;
            var run = new ToolRun();
            command.Kept = run;
            command.Ended = run.End;

            try
            {
                code();
            }
            catch
            {
                run.AbortOpen();
                throw;
            }
        }

        internal void Started(Transaction transaction) => _open.Add(transaction);

        // From the end: the transaction finished is nearly always the last one started.
        internal void Finished(Transaction transaction)
        {
            int at = _open.LastIndexOf(transaction);

            if (at >= 0)
            {
                _open.RemoveAt(at);
            }
        }

        /// <summary>The command is over while the code goes on: what is open is aborted, and nothing more is written.</summary>
        internal void End()
        {
            AbortOpen();
            IsOver = true;
        }

        private void AbortOpen()
        {
            Transaction[] open = _open.ToArray();

            for (int i = open.Length - 1; i >= 0; i--)
            {
                try
                {
                    open[i].Stop("The command has ended.");
                }
                catch (Exception exception)
                {
                    // What the tool threw is what is told; a transaction that cannot be aborted any more is left.
                    GeometryHelperLog.Warn("ToolRun: a transaction left open was not aborted.", exception);
                }
            }
        }
    }
}
