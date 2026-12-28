using System;
using System.Collections.Generic;
using System.Threading;

namespace OpenCAD2D
{
    /// <summary>
    /// The progress meter of the status bar, as AutoCAD's: OPEN, SAVE and SAVEAS start one, and a command, a plugin or the
    /// host starts its own with <see cref="Start(string)"/> for any long work. The meter last started and not yet stopped is the one
    /// shown: one started while another runs, as a plugin's inside SAVE, is shown in its place, and the one under it comes
    /// back when it stops.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Meters may be started, moved and stopped on any thread. <see cref="Changed"/> is raised on the thread that made the
    /// change, and only when what is shown changes: a meter started or stopped, or the meter shown moved by a whole percent,
    /// so that a drawing of 100 000 lines moves it at most 100 times however often it is told.
    /// </para>
    /// <code>
    /// using (CadProgressMeter meter = context.Progress.Start("Checking blocks"))
    /// {
    ///     meter.SetLimit(blocks.Count);
    ///     foreach (var block in blocks) { Check(block); meter.MeterProgress(); }
    /// }                                    // stopped, even where Check throws
    /// </code>
    /// </remarks>
    public sealed class CadProgress
    {
        private readonly object _gate = new object();
        private readonly List<CadProgressMeter> _running = new List<CadProgressMeter>();

        private int _cancels;

        /// <summary>
        /// How many works were asked to stop since it was made: what types for the user, a routine or a script, sees by it that
        /// Esc stopped a work it asked for, and ends there.
        /// </summary>
        internal int Cancels => Volatile.Read(ref _cancels);

        internal void Cancelled() => Interlocked.Increment(ref _cancels);

        /// <summary>Raised, on the thread that made the change, when what the status bar shows of the meters changes.</summary>
        public event EventHandler Changed;

        /// <summary>
        /// What a host asks while a work that can be stopped moves its meter: true where Esc went down since it was last asked.
        /// It is asked on the thread of the work, 20 times a second at most.
        /// </summary>
        internal Func<bool> CancelPoll { get; set; }

        /// <summary>
        /// What says, beside Esc, that the work being done for another program is to stop: a Remote client that went away, or
        /// a cancelled MCP request. Set by the thread that does the request, and taken by the meters it starts, which ask it
        /// as they ask <see cref="CancelPoll"/>, on whatever thread their work runs; null while it does no such request.
        /// </summary>
        [ThreadStatic]
        internal static Func<bool> StopAsked;

        /// <summary>
        /// What is told, beside the status bar, the percent of the meters of a work done for another program that asked how
        /// far it gets. Set and taken as <see cref="StopAsked"/> is.
        /// </summary>
        [ThreadStatic]
        internal static Action<int> Told;

        /// <summary>The milliseconds meters are timed by; a test gives its own.</summary>
        internal Func<int> Clock { get; set; } = () => Environment.TickCount;

        /// <summary>
        /// Raised, on the thread of the work, while a meter with a unit or one that can be stopped is moved, 20 times a second
        /// at most, so that a host whose thread does the work can draw the count: <see cref="Changed"/> tells whole percents only.
        /// </summary>
        internal event EventHandler Polled;

        internal void Poll() => Polled?.Invoke(this, EventArgs.Empty);

        /// <summary>Gets whether a meter is running.</summary>
        public bool IsBusy
        {
            get
            {
                lock (_gate)
                {
                    return _running.Count > 0;
                }
            }
        }

        /// <summary>Gets the meter shown: the one last started and not yet stopped; null with none running.</summary>
        public CadProgressMeter Shown
        {
            get
            {
                lock (_gate)
                {
                    return _running.Count > 0 ? _running[_running.Count - 1] : null;
                }
            }
        }

        /// <summary>Gets how many meters are running, the one shown and those under it.</summary>
        public int Depth
        {
            get
            {
                lock (_gate)
                {
                    return _running.Count;
                }
            }
        }

        /// <summary>
        /// Starts a meter, shown at once in the place of the one shown before: indeterminate until it is given a limit
        /// (<see cref="CadProgressMeter.SetLimit"/>) or a share (<see cref="CadProgressMeter.Report"/>). Stop it, or dispose of
        /// it, when the work ends; a <c>using</c> block stops it when the work throws.
        /// </summary>
        /// <param name="label">What the status bar says, as "Saving plan.dwg"; null is none.</param>
        /// <returns>The meter, running.</returns>
        public CadProgressMeter Start(string label) => Start(label, null, false);

        /// <summary>
        /// Starts a meter of a work that counts what it does and may be stopped, as
        /// <see cref="Start(string)"/> does: the panel over the canvas shows such a work, once it has run a second, with its
        /// count ("12 400 of 31 000 objects") and "Press Esc to cancel".
        /// </summary>
        /// <param name="label">What the meter says, as "Deleting duplicate objects"; null is none.</param>
        /// <param name="unit">What is counted, as "objects" or "sheets"; null or empty counts nothing.</param>
        /// <param name="canCancel">Whether the work can be stopped: it then asks <see cref="CadProgressMeter.ThrowIfCancelled"/> as it goes.</param>
        /// <returns>The meter, running.</returns>
        public CadProgressMeter Start(string label, string unit, bool canCancel)
        {
            var meter = new CadProgressMeter(this, label ?? string.Empty, unit ?? string.Empty, canCancel);

            lock (_gate)
            {
                _running.Add(meter);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return meter;
        }

        /// <summary>A meter moved by a whole percent: told on where it is the one shown.</summary>
        internal void Moved(CadProgressMeter meter)
        {
            lock (_gate)
            {
                if (_running.Count == 0 || _running[_running.Count - 1] != meter)
                {
                    return;
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>A meter stopped: taken off, told on where it was the one shown.</summary>
        internal void Stopped(CadProgressMeter meter)
        {
            lock (_gate)
            {
                int at = _running.LastIndexOf(meter);

                if (at < 0)
                {
                    return;
                }

                _running.RemoveAt(at);

                if (at != _running.Count)
                {
                    return;
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
