using System;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The clocks of one drawing that TIME shows and TDINDWG and TDUSRTIMER read: when it was opened, the time the user's timer
    /// has run, and since when it has had changes not saved. The drawing's own times (<c>$TDCREATE</c>, <c>$TDUPDATE</c>,
    /// <c>$TDINDWG</c>) are kept in its header; what the header holds is the editing time before this session, and the session
    /// adds the time since the drawing was opened. A test sets <see cref="Clock"/> and <see cref="OpenedAt"/> to fixed times.
    /// </summary>
    internal sealed class CadDocumentTimes
    {
        private readonly CadDocument _document;
        private DateTime? _dirtySince;
        private bool _running;
        private TimeSpan _editedBefore;
        private TimeSpan _timerBase;
        private DateTime _timerSince;
        private DateTime _openedAt;

        internal CadDocumentTimes(CadDocument document)
        {
            _document = document;
            OpenedAt = Clock();
            _running = document.Database.Usrtimer;
            _editedBefore = document.Database.Tdindwg;
            _timerBase = document.Database.Tdusrtimer;
            _timerSince = OpenedAt;
            document.Changed += (s, e) => NoteChange();
        }

        /// <summary>Gets or sets the clock: the computer's time until a test sets another.</summary>
        internal Func<DateTime> Clock { get; set; } = () => DateTime.Now;

        /// <summary>Gets or sets when the drawing was opened, which the editing time of this session counts from.</summary>
        internal DateTime OpenedAt
        {
            get => _openedAt;
            set
            {
                // The user's timer, not yet run, counts from the same moment.
                _timerSince = value;
                _openedAt = value;
            }
        }

        /// <summary>Gets whether the user's timer runs.</summary>
        internal bool TimerRunning => _running;

        /// <summary>Gets when the drawing was made: the header's <c>$TDCREATE</c>, or when it was opened where the header gives none.</summary>
        internal DateTime Created
        {
            get
            {
                DateTime made = _document.Database.Tdcreate;
                return made == default(DateTime) ? OpenedAt : made;
            }
        }

        /// <summary>Gets when the drawing was last saved: the header's <c>$TDUPDATE</c>, or when it was opened where the header gives none.</summary>
        internal DateTime Updated
        {
            get
            {
                DateTime saved = _document.Database.Tdupdate;
                return saved == default(DateTime) ? OpenedAt : saved;
            }
        }

        /// <summary>Gets how long the drawing has been edited in all: the header's <c>$TDINDWG</c> as the drawing was opened or last saved, and the time since then.</summary>
        internal TimeSpan Editing => _editedBefore + (Clock() - OpenedAt);

        /// <summary>Gets the time the user's timer has run: what it had, and the time since it was last started while it runs.</summary>
        internal TimeSpan Timer => _running ? _timerBase + (Clock() - _timerSince) : _timerBase;

        /// <summary>
        /// Writes the editing time and the user's timer into the header as a save does, as AutoCAD keeps them in the file
        /// (<c>$TDINDWG</c> and <c>$TDUSRTIMER</c> in days, <c>$USRTIMER</c>), each where the header has it, and counts on from
        /// there: the time of this session is then in the header, and the clocks start again from this moment, so that a
        /// second save does not count it twice. A drawing with 2 hours of editing in its file, worked on for 1 hour and saved, has
        /// 3 hours in it, and TIME shows 3 hours at the moment of the save.
        /// </summary>
        internal readonly struct SaveSnapshot
        {
            internal readonly TimeSpan EditedBefore;
            internal readonly TimeSpan TimerBase;
            internal readonly DateTime TimerSince;
            internal readonly DateTime OpenedAt;

            internal SaveSnapshot(TimeSpan editedBefore, TimeSpan timerBase, DateTime timerSince, DateTime openedAt)
            {
                EditedBefore = editedBefore;
                TimerBase = timerBase;
                TimerSince = timerSince;
                OpenedAt = openedAt;
            }
        }

        internal SaveSnapshot CaptureSnapshot() => new SaveSnapshot(_editedBefore, _timerBase, _timerSince, _openedAt);

        internal void RestoreSnapshot(SaveSnapshot snapshot)
        {
            _editedBefore = snapshot.EditedBefore;
            _timerBase = snapshot.TimerBase;
            _timerSince = snapshot.TimerSince;
            _openedAt = snapshot.OpenedAt;
        }

        internal void StampSaved()
        {
            DateTime now = Clock();
            TimeSpan editing = Editing;
            _editedBefore = editing;
            TimeSpan timer = Timer;
            Put("$TDINDWG", 40, editing.TotalDays.ToString("R", CultureInfo.InvariantCulture));
            Put("$TDUSRTIMER", 40, timer.TotalDays.ToString("R", CultureInfo.InvariantCulture));
            Put("$USRTIMER", 70, _running ? "1" : "0");
            _timerBase = timer;
            _timerSince = now;
            _openedAt = now;
        }

        /// <summary>Sets a header variable where the header has it; one that cannot take it is left as it is.</summary>
        private void Put(string name, int code, string value)
        {
            try
            {
                if (_document.Database.GetHeader(name) != null)
                {
                    _document.Database.SetHeader(name, new DxfTypedValue(code, value));
                }
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Debug("CadDocumentTimes: " + name + " was not set: " + exception.Message);
            }
        }

        /// <summary>Starts or stops the user's timer, keeping the time it has run.</summary>
        /// <param name="on">Whether it runs from now.</param>
        internal void SetTimer(bool on)
        {
            if (on == _running)
            {
                return;
            }

            DateTime now = Clock();

            if (_running)
            {
                _timerBase += now - _timerSince;
            }

            _running = on;
            _timerSince = now;
        }

        /// <summary>Sets the user's timer back to nought; it goes on running where it ran.</summary>
        internal void ResetTimer()
        {
            _timerBase = TimeSpan.Zero;
            _timerSince = Clock();
        }

        /// <summary>
        /// Gets how long the autosave has to wait, <paramref name="minutes"/> after the first change not saved; null where the
        /// drawing has no change, as AutoCAD's "&lt;no modifications yet&gt;". Never below nought.
        /// </summary>
        /// <param name="minutes">The interval of SAVETIME in minutes.</param>
        /// <returns>The time left, or null.</returns>
        internal TimeSpan? NextAutosave(int minutes)
        {
            if (!_document.IsModified)
            {
                _dirtySince = null;
                return null;
            }

            DateTime since = _dirtySince ?? OpenedAt;
            TimeSpan left = TimeSpan.FromMinutes(minutes) - (Clock() - since);
            return left < TimeSpan.Zero ? TimeSpan.Zero : left;
        }

        /// <summary>A time as AutoCAD's TIME writes it: Tuesday, November 17, 2026  8:34:00:000 AM.</summary>
        /// <param name="time">The time.</param>
        /// <returns>The words.</returns>
        internal static string Show(DateTime time) =>
            CadTexts.Date(
                time.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture)
                    + "  "
                    + time.ToString("h:mm:ss", CultureInfo.InvariantCulture)
                    + ":"
                    + time.Millisecond.ToString("000", CultureInfo.InvariantCulture)
                    + (time.Hour < 12 ? " AM" : " PM"),
                time
            );

        /// <summary>A time spent as AutoCAD's TIME writes it: 0 days 00:09:59:999.</summary>
        /// <param name="span">The time.</param>
        /// <returns>The words.</returns>
        internal static string Show(TimeSpan span)
        {
            TimeSpan time = span < TimeSpan.Zero ? TimeSpan.Zero : span;
            return CadTexts.Plural(
                "cmd.document-times.days",
                (long)time.TotalDays,
                time.Hours.ToString("00", CultureInfo.InvariantCulture),
                time.Minutes.ToString("00", CultureInfo.InvariantCulture),
                time.Seconds.ToString("00", CultureInfo.InvariantCulture),
                time.Milliseconds.ToString("000", CultureInfo.InvariantCulture)
            );
        }

        /// <summary>
        /// A time as AutoCAD's Julian date: the Julian day number and the fraction of the day since midnight (1 January of year 1
        /// is 1721426.0; 1 January 2000 00:00 is 2451545.0; 1 January 2026 00:00 is 2461042.0).
        /// </summary>
        /// <param name="time">The time.</param>
        /// <returns>The Julian date as a day count with fractional day since midnight.</returns>
        internal static double JulianDay(DateTime time) =>
            1721426.0 + (time.Date - DateTime.MinValue).Days + time.TimeOfDay.Ticks / (double)TimeSpan.TicksPerDay;

        /// <summary>A time as a Julian date to eight places, as DATE and the TD variables show it: 2461362.36004630.</summary>
        /// <param name="time">The time.</param>
        /// <returns>The number.</returns>
        internal static string Julian(DateTime time) =>
            JulianDay(time).ToString("0.00000000", CultureInfo.InvariantCulture);

        private void NoteChange()
        {
            if (!_document.IsModified)
            {
                _dirtySince = null;
            }
            else if (_dirtySince == null)
            {
                _dirtySince = Clock();
            }
        }
    }
}
