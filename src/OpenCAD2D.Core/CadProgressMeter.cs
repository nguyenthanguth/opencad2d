using System;
using System.Threading;

namespace OpenCAD2D
{
    /// <summary>
    /// One meter of the status bar, started by <see cref="CadProgress.Start(string)"/>, as AutoCAD's ProgressMeter: given a limit
    /// (<see cref="SetLimit"/>) and moved a step at a time (<see cref="MeterProgress"/>), or told a share of 0 to 1 as an
    /// <see cref="IProgress{T}"/> (<see cref="Report"/>), as <see cref="CadDocument.SaveAs(string, IProgress{double})"/> tells
    /// it; indeterminate, a sweep with no percent, until either. Stopping it, or disposing of it, takes it off the status
    /// bar; a meter stopped is not moved again.
    /// </summary>
    /// <remarks>
    /// A meter may be moved on any thread. It counts in whole percent: a step or a share that leaves the percent as it was
    /// costs a few instructions and tells nothing, so a loop over a million objects can move it at each one.
    /// </remarks>
    public sealed class CadProgressMeter : IProgress<double>, IDisposable
    {
        private readonly CadProgress _owner;
        private int _limit;
        private int _position;
        private int _percent = -1;
        private int _stopped;
        private int _polled;
        private readonly Func<bool> _stopAsked;
        private readonly Action<int> _told;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private CadProgressMeter _outer;

        // The meter of the work this thread runs, moved by loops deep inside it that are not handed one.
        [ThreadStatic]
        private static CadProgressMeter _current;

        private const int PollEvery = 50;

        internal CadProgressMeter(CadProgress owner, string label, string unit, bool canCancel)
        {
            _owner = owner;
            Label = label;
            Unit = unit;
            CanCancel = canCancel;
            _stopAsked = CadProgress.StopAsked;
            _told = CadProgress.Told;
            StartedAt = owner.Clock();
            _polled = StartedAt;
        }

        /// <summary>Gets what is counted, as "objects"; empty where nothing is.</summary>
        public string Unit { get; }

        /// <summary>Gets whether the work can be stopped, as by Esc.</summary>
        public bool CanCancel { get; }

        /// <summary>Gets whether it was asked to stop (<see cref="Cancel"/>); the work ends at its next <see cref="ThrowIfCancelled"/>.</summary>
        public bool IsCancelRequested => _cancel.IsCancellationRequested;

        /// <summary>Gets a token cancelled by <see cref="Cancel"/>, for a part of the work that takes one.</summary>
        public CancellationToken Token => _cancel.Token;

        /// <summary>When it started, in the milliseconds of its owner's clock.</summary>
        internal int StartedAt { get; }

        /// <summary>The meter of the work the calling thread runs, or null.</summary>
        internal static CadProgressMeter Current => _current;

        /// <summary>Makes it the <see cref="Current"/> meter of the calling thread until it stops.</summary>
        internal CadProgressMeter MakeCurrent()
        {
            _outer = _current;
            _current = this;
            return this;
        }

        /// <summary>Asks the work to stop; nothing where it cannot be stopped or has ended.</summary>
        public void Cancel()
        {
            if (CanCancel && IsRunning && !IsCancelRequested)
            {
                _owner.Cancelled();
                _cancel.Cancel();
                _owner.Moved(this);
            }
        }

        /// <summary>
        /// Throws where the work was asked to stop, the host asked first whether Esc went down. A loop asks at each step: the
        /// question costs a few instructions, the host is asked 20 times a second at most.
        /// </summary>
        /// <exception cref="OperationCanceledException">Thrown when it was asked to stop.</exception>
        public void ThrowIfCancelled()
        {
            Poll();
            _cancel.Token.ThrowIfCancellationRequested();
        }

        private void Poll()
        {
            int now = _owner.Clock();

            if (unchecked(now - _polled) < PollEvery || !IsRunning)
            {
                return;
            }

            _polled = now;

            if (CanCancel && (_owner.CancelPoll?.Invoke() == true || _stopAsked?.Invoke() == true))
            {
                Cancel();
            }

            _owner.Poll();
        }

        /// <summary>Counts steps at once, as that many calls of <see cref="MeterProgress"/>.</summary>
        internal void Advance(int steps)
        {
            if (!IsRunning || steps <= 0)
            {
                return;
            }

            int limit = Volatile.Read(ref _limit);
            int at = Interlocked.Add(ref _position, steps);

            if (limit > 0)
            {
                Show((int)(Math.Min(at, limit) * 100L / limit));
            }

            Poll();
        }

        /// <summary>
        /// What work that runs inside one call is told its share to, as the library's AUDIT and RECOVER tell theirs: the
        /// meter moves from <paramref name="from"/> to <paramref name="to"/> as that call goes from 0 to 1, and the host is
        /// asked whether Esc went down, as <see cref="ThrowIfCancelled"/> asks it. Nothing is thrown: the call looks at
        /// <see cref="Token"/> itself.
        /// </summary>
        internal IProgress<double> Part(double from, double to) => new Share(this, from, to);

        private sealed class Share : IProgress<double>
        {
            private readonly CadProgressMeter _meter;
            private readonly double _from;
            private readonly double _to;

            public Share(CadProgressMeter meter, double from, double to)
            {
                _meter = meter;
                _from = from;
                _to = to;
            }

            public void Report(double value)
            {
                _meter.Report(_from + value * (_to - _from));
                _meter.Poll();
            }
        }

        /// <summary>Gets what the status bar says of it, as "Saving plan.dwg".</summary>
        public string Label { get; }

        /// <summary>Gets the number of steps it was given by <see cref="SetLimit"/>; 0 for none.</summary>
        public int Limit => Volatile.Read(ref _limit);

        /// <summary>Gets the steps made since the limit was set.</summary>
        public int Position => Volatile.Read(ref _position);

        /// <summary>Gets the whole percent it shows, 0 to 100; -1 while it is indeterminate.</summary>
        public int Percent => Volatile.Read(ref _percent);

        /// <summary>Gets whether it is indeterminate: given neither a limit nor a share yet.</summary>
        public bool IsIndeterminate => Percent < 0;

        /// <summary>Gets whether it runs: started and not yet stopped.</summary>
        public bool IsRunning => Volatile.Read(ref _stopped) == 0;

        /// <summary>
        /// Sets the number of steps the work takes, the meter going back to 0 %, as AutoCAD's SetLimit; 0 makes it
        /// indeterminate again.
        /// </summary>
        /// <param name="limit">The number of steps, 0 or more.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the limit is below 0.</exception>
        public void SetLimit(int limit)
        {
            if (limit < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(limit), "The limit of a progress meter is 0 or more.");
            }

            if (!IsRunning)
            {
                return;
            }

            // Clear limit before resetting position so a concurrent MeterProgress cannot flash 100 % against the new limit.
            Volatile.Write(ref _limit, 0);
            Volatile.Write(ref _position, 0);
            Volatile.Write(ref _limit, limit);
            Show(limit > 0 ? 0 : -1);
        }

        /// <summary>
        /// Moves it one step of its limit, as AutoCAD's MeterProgress; a step past the limit leaves it at 100 %. With no limit
        /// set it counts the step where the meter has a <see cref="Unit"/> and else does nothing.
        /// </summary>
        public void MeterProgress()
        {
            if (!IsRunning)
            {
                return;
            }

            int limit = Volatile.Read(ref _limit);

            if (limit <= 0)
            {
                if (Unit.Length > 0)
                {
                    Interlocked.Increment(ref _position);
                    Poll();
                }

                return;
            }

            int at = Interlocked.Increment(ref _position);
            Show((int)(Math.Min(at, limit) * 100L / limit));

            if (Unit.Length > 0 || CanCancel)
            {
                Poll();
            }
        }

        /// <summary>
        /// Shows a share of the work done, 0 to 1, as a whole percent rounded down: 0.405 shows 40 %. A share below 0 is 0,
        /// one above 1 is 1, and one that is not a number is not shown.
        /// </summary>
        /// <param name="value">The share done.</param>
        public void Report(double value)
        {
            if (double.IsNaN(value))
            {
                return;
            }

            double share =
                value > 1.0 ? 1.0
                : value > 0.0 ? value
                : 0.0;
            Show(Math.Min(100, (int)Math.Floor(share * 100.0 + 1E-12)));
        }

        /// <summary>Stops it, taking it off the status bar and showing the meter under it, if any; stopping it again does nothing.</summary>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _stopped, 1) == 0)
            {
                if (_current == this)
                {
                    _current = _outer;
                }

                _owner.Stopped(this);
            }
        }

        /// <summary>Stops it, as <see cref="Stop"/>.</summary>
        public void Dispose() => Stop();

        private void Show(int percent)
        {
            if (!IsRunning)
            {
                return;
            }

            if (Interlocked.Exchange(ref _percent, percent) != percent)
            {
                _told?.Invoke(percent);
                _owner.Moved(this);
            }
        }
    }
}
