using System;
using System.Collections.Generic;
using GeometryHelper;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Runtime;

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

        /// <summary>Gets whether the command runs in the application, not in a drawing (<c>CommandFlags.Session</c>).</summary>
        internal bool IsSession => (_flags & CommandFlags.Session) != 0;

        private CommandFlags _flags;

        /// <summary>Gets how the flags of the command say the drawing is locked where the tool holds no lock; null for as usual.</summary>
        internal DocumentLockMode? Lock =>
            (_flags & CommandFlags.DocExclusiveLock) != 0 ? DocumentLockMode.ExclusiveWrite
            : (_flags & (CommandFlags.Session | CommandFlags.DocReadLock)) != 0 ? DocumentLockMode.NotLocked
            : null;

        /// <summary>Gets or sets the commands the code asked to be run and has not waited for.</summary>
        internal List<Action> Pending { get; } = new List<Action>();

        /// <summary>Runs the code of the command this thread runs.</summary>
        internal static void Run(Action code, CommandFlags flags = CommandFlags.Modal)
        {
            CadCodeRun command = CadCodeRun.Current;
            var run = new ToolRun { _flags = flags };
            command.Kept = run;
            command.Ended = run.End;
            CadDocument drawing = command.Session.Document;
            HostApplicationServices.CommandStarts(drawing);

            try
            {
                code();

                // A command run with CommandAsync and not awaited runs once the code has returned.
                for (int i = 0; i < run.Pending.Count && !run.IsOver; i++)
                {
                    run.Pending[i]();
                }
            }
            catch
            {
                run.AbortOpen();
                throw;
            }
            finally
            {
                HostApplicationServices.CommandEnds(drawing);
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
                catch (System.Exception exception)
                {
                    // What the tool threw is what is told; a transaction that cannot be aborted any more is left.
                    GeometryHelperLog.Warn("ToolRun: a transaction left open was not aborted.", exception);
                }
            }
        }
    }
}
