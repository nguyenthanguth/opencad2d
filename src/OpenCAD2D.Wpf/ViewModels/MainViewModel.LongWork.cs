using System;
using System.Globalization;
using System.Threading;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The panel over the canvas of a long work that can be stopped: its name, the share done, a bar, the count, and "Press
    /// Esc to cancel", "Cancelling…" once asked. It shows once a work has run a second, in the place of the status bar's meter,
    /// and stays half a second at least. A work that cannot be stopped, as SAVE, keeps to the status bar.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private const int LongWorkAfter = 1000;
        private const int LongWorkAtLeast = 500;

        private DispatcherTimer _longWorkTimer;
        private CadProgressMeter _longWork;
        private int _longWorkShownAt;
        private bool _isLongWorkShown;
        private string _longWorkLabel = string.Empty;
        private string _longWorkCountText = string.Empty;
        private double _longWorkPercent;
        private bool _isLongWorkIndeterminate;
        private bool _isLongWorkCancelling;

        /// <summary>Gets whether the panel of a long work is shown over the canvas.</summary>
        public bool IsLongWorkShown
        {
            get => _isLongWorkShown;
            private set => Set(ref _isLongWorkShown, value);
        }

        /// <summary>Gets what the panel says is being done, as "Deleting duplicate objects".</summary>
        public string LongWorkLabel
        {
            get => _longWorkLabel;
            private set => Set(ref _longWorkLabel, value);
        }

        /// <summary>Gets the whole percent of the panel's bar, 0 to 100.</summary>
        public double LongWorkPercent
        {
            get => _longWorkPercent;
            private set => Set(ref _longWorkPercent, value);
        }

        /// <summary>Gets whether the amount of the work is not known: the bar sweeps.</summary>
        public bool IsLongWorkIndeterminate
        {
            get => _isLongWorkIndeterminate;
            private set => Set(ref _isLongWorkIndeterminate, value);
        }

        /// <summary>Gets the percent the panel writes, as "40 %"; empty while it is not known.</summary>
        public string LongWorkPercentText =>
            !IsLongWorkShown || IsLongWorkIndeterminate
                ? string.Empty
                : ((int)LongWorkPercent).ToString(CultureInfo.InvariantCulture) + " %";

        /// <summary>Gets the count the panel writes, as "12 400 of 31 000 objects" or "8 214 objects"; empty with nothing counted.</summary>
        public string LongWorkCountText
        {
            get => _longWorkCountText;
            private set => Set(ref _longWorkCountText, value);
        }

        /// <summary>Gets whether the work was asked to stop and has not ended yet.</summary>
        public bool IsLongWorkCancelling
        {
            get => _isLongWorkCancelling;
            private set => Set(ref _isLongWorkCancelling, value);
        }

        /// <summary>Gets the panel's last line: "Press Esc to cancel", or "Cancelling…" once asked.</summary>
        public string LongWorkHint =>
            IsLongWorkCancelling ? CadTexts.Get("ui.main.cancelling") : CadTexts.Get("ui.main.press-esc-to-cancel");

        // Esc asked of the keyboard by a work that keeps the window's thread busy, as a routine of AutoLISP asks it.
        private void HearEscape(CadProgress progress)
        {
            progress.CancelPoll = () => _escapePoll.Pressed();
            progress.Polled += OnProgressPolled;
        }

        // The work runs on the window's thread and counts: the panel is brought up to date and drawn from here.
        private void OnProgressPolled(object sender, EventArgs e)
        {
            if (!_progressDispatcher.CheckAccess())
            {
                return;
            }

            UpdateLongWork();

            if (IsLongWorkShown)
            {
                Repaint();
            }
        }

        /// <summary>Shows, moves or takes away the panel for the meter shown as the clock of the meters stands.</summary>
        internal void UpdateLongWork()
        {
            CadProgressMeter meter = _progress?.Shown;
            int now = _progress?.Clock() ?? 0;
            bool stoppable = meter != null && meter.CanCancel;

            if (stoppable && unchecked(now - meter.StartedAt) >= LongWorkAfter)
            {
                if (!IsLongWorkShown)
                {
                    _longWorkShownAt = now;
                }

                _longWork = meter;
                Fill(meter);
                IsLongWorkShown = true;
            }
            else if (IsLongWorkShown && unchecked(now - _longWorkShownAt) >= LongWorkAtLeast)
            {
                _longWork = null;
                IsLongWorkShown = false;
            }
            else if (IsLongWorkShown && _longWork != null)
            {
                Fill(_longWork);
            }

            Raise(nameof(LongWorkPercentText));
            IsProgressShown = meter != null && !(IsLongWorkShown && stoppable);
            Raise(nameof(ProgressPercentText));
            WatchLongWork(stoppable || IsLongWorkShown);
        }

        private void Fill(CadProgressMeter meter)
        {
            LongWorkLabel = meter.Label;
            IsLongWorkIndeterminate = meter.IsIndeterminate;
            LongWorkPercent = Math.Max(0, meter.Percent);
            IsLongWorkCancelling = meter.IsCancelRequested;
            LongWorkCountText = CountText(meter);
            Raise(nameof(LongWorkHint));
        }

        private static string CountText(CadProgressMeter meter)
        {
            if (meter.Unit.Length == 0)
            {
                return string.Empty;
            }

            if (meter.Limit > 0)
            {
                return CadTexts.Format(
                    "ui.main.of-2",
                    Math.Min(meter.Position, meter.Limit).ToString("#,0", Spaced),
                    meter.Limit.ToString("#,0", Spaced),
                    meter.Unit
                );
            }

            return meter.Position > 0 ? meter.Position.ToString("#,0", Spaced) + " " + meter.Unit : string.Empty;
        }

        // A work off the window's thread tells nothing while its count stands, so the second is timed here too.
        private void WatchLongWork(bool watch)
        {
            if (watch && _longWorkTimer == null)
            {
                _longWorkTimer = new DispatcherTimer(DispatcherPriority.Normal, _progressDispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(100),
                };
                _longWorkTimer.Tick += (s, e) => UpdateLongWork();
            }

            if (_longWorkTimer != null)
            {
                _longWorkTimer.IsEnabled = watch;
            }
        }

        // Work run off the window's thread: the window goes on taking messages, so the drawing is held meanwhile, and Esc,
        // heard there, stops the meter too.
        private void RunHeld(Action<IProgress<double>, CancellationToken> work, CadProgressMeter meter)
        {
            HoldDrawing(true);

            try
            {
                RunStoppable(
                    (share, stop) =>
                    {
                        using (stop.Register(meter.Cancel))
                        {
                            work(share, stop);
                        }
                    },
                    meter
                );
            }
            finally
            {
                HoldDrawing(false);
            }
        }

        /// <summary>A part of a long work that only reads, run off the window's thread so that the panel moves and Esc is heard.</summary>
        private void OnLongRunRequested(CadUiRequestEventArgs e)
        {
            if (RunStoppable == null || !(e.Payload is CadLongRunRequest request))
            {
                return;
            }

            e.Handled = true;

            // The drawing is read off the thread: autosave and the Remote channel wait, as they do for a publish.
            Interlocked.Increment(ref _publishing);

            try
            {
                RunHeld((share, stop) => request.Work(request.Meter.Token), request.Meter);
            }
            finally
            {
                Interlocked.Decrement(ref _publishing);
            }
        }
    }
}
