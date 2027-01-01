using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The answers given at the prompts, which the Recent Input menu of the canvas offers again, as AutoCAD 2021 keeps them
    /// (measured in its window): the points typed or picked, written as the absolute point they gave in the drawing's units, and
    /// the numbers typed at a prompt for a distance, an angle or a whole number, the newest first, 20 at most.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // How many entries a kind of prompt keeps, and how many a list shows.
        private const int RecentInputCount = 20;

        // One answer kept: a point (kind Point, with the point in the UCS) or a number typed at a prompt of its kind by a command.
        // Order counts the answers given; FirstOrder is the order of the first time a point was given, which the distance or
        // angle derived from it keeps when the point is given again.
        private sealed class RecentEntry
        {
            public RecentEntry(
                CadPromptKind kind,
                string text,
                string command,
                GeoPoint2? point,
                long order,
                long firstOrder
            )
            {
                Kind = kind;
                Text = text;
                Command = command;
                Point = point;
                Order = order;
                FirstOrder = firstOrder;
            }

            public CadPromptKind Kind { get; }

            public string Text { get; }

            public string Command { get; }

            public GeoPoint2? Point { get; }

            public long Order { get; }

            public long FirstOrder { get; }
        }

        // The answers kept, the newest first.
        private readonly List<RecentEntry> _recent = new List<RecentEntry>();

        private long _recentOrder;

        // Whether the answers now given come from a script (the SCRIPT command) or from a program (a Remote client, a tool of
        // Python or the MCP), which AutoCAD does not keep either.
        private bool _scriptFeeding;

        private bool _programFeeding;

        // The first corner of the window being asked at Select objects, for the corner opposite it that the box gives.
        private GeoPoint2? _windowCorner;

        // The corners a box was dragged between, pressed and released, which the canvas gives just before the box takes objects.
        private GeoPoint2? _dragFrom;

        private GeoPoint2? _dragTo;

        // An answer waiting for the command step to accept it before Recent Input keeps it; null between steps.
        private PendingRecent _pendingRecent;

        // Whether Write is watching the current command step for a refusal line so a refused answer is not kept.
        private bool _watchingRefusal;
        private bool _stepRefused;

        private sealed class PendingRecent
        {
            public PendingRecent(CadPromptKind kind, string text, string command, GeoPoint2? point)
            {
                Kind = kind;
                Text = text;
                Command = command;
                Point = point;
            }

            public CadPromptKind Kind { get; }

            public string Text { get; }

            public string Command { get; }

            public GeoPoint2? Point { get; }
        }

        // The prefixes a command or an AutoLISP get function writes when it refuses the answer it was given.
        private static readonly string[] RefusalPrefixes =
        {
            "Value must be ", // not translated: how a refusal starts, which the engine looks for
            "Requires ",
            "Invalid ",
            "Invalid.",
            "*Invalid",
            "**Outside limits", // not translated: how a refusal starts, which the engine looks for
            "Cannot set ", // not translated: how a refusal starts, which the engine looks for
            "Point or option keyword required.", // not translated: how a refusal starts, which the engine looks for
            "Tag cannot be null", // not translated: how a refusal starts, which the engine looks for
            "2D point or option keyword required.", // not translated: how a refusal starts, which the engine looks for
            "The two points coincide.", // not translated: how a refusal starts, which the engine looks for
            "The 1st and 2nd point coincide.", // not translated: how a refusal starts, which the engine looks for
            "The direction needs a second point apart from the first.", // not translated: how a refusal starts, which the engine looks for
            "The reference length must be above nought.", // not translated: how a refusal starts, which the engine looks for
            "The window has no size.", // not translated: how a refusal starts, which the engine looks for
            "The source and destination points of a pair cannot be one point.", // not translated: how a refusal starts, which the engine looks for
            "Boundaries with zero area are not acceptable.", // not translated: how a refusal starts, which the engine looks for
            "Radius is too large.", // not translated: how a refusal starts, which the engine looks for
            "Distance is too large.", // not translated: how a refusal starts, which the engine looks for
            "Circle does not exist.", // not translated: how a refusal starts, which the engine looks for
        };

        /// <summary>
        /// Converts and formats an answer in the UCS and drawing units current when it was given, and holds it until
        /// the command step finishes without writing a listed refusal.
        /// </summary>
        private void StageRecent(CadInput input, GeoPoint2? point) => _pendingRecent = PrepareRecent(input, point);

        /// <summary>Takes the staged answer for the step about to run and clears the slot.</summary>
        private PendingRecent TakePendingRecent()
        {
            PendingRecent pending = _pendingRecent;
            _pendingRecent = null;
            return pending;
        }

        /// <summary>Notes a line written while a command step runs so a prompt refusal stops the answer from being kept.</summary>
        private void NotePossibleRefusal(string line)
        {
            if (_watchingRefusal && IsRefusalLine(line))
            {
                _stepRefused = true;
            }
        }

        /// <summary>Stops watching for a refusal once an AutoLISP get function has accepted its answer and is about to resume the routine.</summary>
        private void StopWatchingRefusal() => _watchingRefusal = false;

        private static bool IsRefusalLine(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return false;
            }

            foreach (string prefix in RefusalPrefixes)
            {
                if (line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Tells the session the corners a box about to take objects was dragged between, so that Recent Input keeps them as they were pressed and released.</summary>
        /// <param name="pressed">The corner the button went down at, in the coordinates of the space.</param>
        /// <param name="released">The corner it was let go at.</param>
        internal void DragCorners(GeoPoint2 pressed, GeoPoint2 released)
        {
            _dragFrom = pressed;
            _dragTo = released;
        }

        // The host's INPUTHISTORYMODE, read each time the list is made; 15 where the host gives none.
        internal Func<int> InputHistoryModeSource { get; set; } = () => 15;

        // AutoCAD's INPUTHISTORYMODE as the host has it, 0 to 15, 15 as AutoCAD 2021 starts: bit 2 offers the entries of the
        // prompt's own kind (the numbers the command itself was given at a prompt of that kind), bit 4 those from other input
        // (numbers other commands were given and the distance or angle of each point from the origin); with neither, 0, 1 and
        // 8 among them, nothing is offered. The points are one list for every command, shown with 2 or 4. Bit 1 is said to be the
        // history of the command line and dynamic input, and bit 8 markers for the recent points: neither is built, and the
        // window's menu showed no difference for them.
        private int InputHistoryMode => InputHistoryModeSource();

        /// <summary>
        /// Gets the answers the prompt waiting is offered again, the newest first and each once, 20 at most: at a prompt for a
        /// point the points given, typed (as <c>100,0</c>, <c>@0,50</c> or a distance along the rubber band) or picked, each
        /// written as the absolute point in the drawing's units (<c>100.0000,50.0000</c> at LUNITS 2 and LUPREC 4, however it was
        /// given), the same for every command; at a prompt for a distance, an angle or a whole number the numbers typed at
        /// a prompt of that kind by the command running (<see cref="RecentInputOwnCount"/> of them), then those of other
        /// commands and, for a distance or an angle, the distance of each point given from the origin or its angle, newest
        /// first. Nothing is offered at Select objects, nor for what a script, a routine of AutoLISP or a menu macro answered,
        /// nor where INPUTHISTORYMODE offers none, nor for the points a prompt that follows the cursor
        /// (SKETCH, REVCLOUD's Freehand) is answered with; empty too where no command runs. OpenCAD2D also leaves out points
        /// refused by LIMITS with LIMCHECK 1 (<c>**Outside limits</c>) and answers whose command step writes one of the listed
        /// AutoCAD refusal messages (such as <c>Value must be ...</c>, <c>Requires ...</c>, <c>Invalid ...</c>,
        /// <c>Cannot set ...</c>, or coincident-point and zero-area refusals); whether AutoCAD 2021 drops refused answers from
        /// Recent Input has not been measured in its window. A point is kept in the coordinates of the UCS current when
        /// it was given; whether AutoCAD keeps it in the UCS or the world's is not known. After LINE's 0,0 then 100,0 the
        /// next point offers 100.0000,0.0000 and 0.0000,0.0000, and CIRCLE's radius prompt, after a centre 2,2, 2.8284.
        /// </summary>
        public IReadOnlyList<string> RecentInput => OfferedInput(out _);

        /// <summary>
        /// Gets how many entries at the head of <see cref="RecentInput"/> are the command's own, which AutoCAD 2021 sets apart from
        /// the others by a line; 0 where the list has no such line.
        /// </summary>
        internal int RecentInputOwnCount
        {
            get
            {
                OfferedInput(out int own);
                return own;
            }
        }

        /// <summary>
        /// Answers the prompt waiting with an entry of <see cref="RecentInput"/>, as the Recent Input menu does: the text typed
        /// again.
        /// </summary>
        /// <param name="index">The entry's place in <see cref="RecentInput"/>, from nought.</param>
        /// <returns>Whether the prompt took it; false where there is no such entry.</returns>
        public bool FeedRecentInput(int index)
        {
            IReadOnlyList<string> recent = RecentInput;

            return index >= 0 && index < recent.Count && Feed(recent[index]);
        }

        private List<string> OfferedInput(out int own)
        {
            own = 0;

            if (Prompt == null || (InputHistoryMode & 6) == 0)
            {
                return new List<string>();
            }

            CadPromptKind kind = Prompt.TakesDistance ? CadPromptKind.Distance : Prompt.Kind;

            if (kind == CadPromptKind.Point)
            {
                return _recent
                    .Where(e => e.Kind == CadPromptKind.Point)
                    .Take(RecentInputCount)
                    .Select(e => e.Text)
                    .ToList();
            }

            if (kind != CadPromptKind.Distance && kind != CadPromptKind.Angle && kind != CadPromptKind.Integer)
            {
                return new List<string>();
            }

            // The numbers the command was given, and the others: those of other commands and what the points give.
            string command = Current?.Name;
            List<RecentEntry> mine = _recent.Where(e => e.Kind == kind && e.Command == command).ToList();
            List<RecentEntry> others = _recent
                .Where(e => e.Kind == kind && e.Command != command)
                .Concat(Derived(kind))
                .ToList();
            bool wantsMine = (InputHistoryMode & 2) != 0;
            bool wantsOthers = (InputHistoryMode & 4) != 0;

            if (wantsMine && !wantsOthers)
            {
                return Texts(mine, new HashSet<string>(StringComparer.Ordinal));
            }

            if (!wantsMine)
            {
                mine.AddRange(others);
                return Texts(
                    mine.OrderByDescending(e => e.Order).ThenBy(e => e.Text, StringComparer.Ordinal),
                    new HashSet<string>(StringComparer.Ordinal)
                );
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> list = Texts(mine, seen);
            List<string> rest = Texts(
                others.OrderByDescending(e => e.Order).ThenBy(e => e.Text, StringComparer.Ordinal),
                seen
            );
            own = list.Count > 0 && rest.Count > 0 ? list.Count : 0;
            list.AddRange(rest);
            return list.Take(RecentInputCount).ToList();
        }

        // The texts of entries in the order given, each once (those already in seen left out), 20 at most.
        private static List<string> Texts(IEnumerable<RecentEntry> entries, HashSet<string> seen) =>
            entries.Where(e => seen.Add(e.Text)).Select(e => e.Text).Take(RecentInputCount).ToList();

        // The entries a point gives at a prompt for a distance (its distance from the origin of the UCS) or an angle (its angle
        // there), at the place of the first time it was given.
        private IEnumerable<RecentEntry> Derived(CadPromptKind kind)
        {
            if (kind == CadPromptKind.Integer)
            {
                yield break;
            }

            DxfDatabase database = Document.Database;

            foreach (RecentEntry entry in _recent.Where(e => e.Kind == CadPromptKind.Point))
            {
                GeoPoint2 point = entry.Point.Value;
                string text;

                if (kind == CadPromptKind.Distance)
                {
                    text = CadUnits.Length(
                        Math.Sqrt(point.X * point.X + point.Y * point.Y),
                        database.Lunits,
                        database.Luprec
                    );
                }
                else
                {
                    double turn = Math.Atan2(point.Y, point.X);
                    text = CadUnits.Angle(turn < 0.0 ? turn + 2.0 * Math.PI : turn, database.Aunits, database.Auprec);
                }

                yield return new RecentEntry(kind, text, null, null, entry.FirstOrder, entry.FirstOrder);
            }
        }

        /// <summary>Whether what is answered now is not kept: it comes from a point modifier, a routine of AutoLISP, a menu macro or a script.</summary>
        private bool InputIsUnrecorded =>
            _refeeding
            || _lispFeeding
            || _macroFeeding
            || _scriptFeeding
            || _programFeeding
            || (Prompt != null && Prompt.Tracks);

        /// <summary>Runs what a program feeds the session, a Remote client, a tool or the MCP, none of which Recent Input keeps.</summary>
        /// <param name="feed">What feeds the session.</param>
        /// <returns>What it returned.</returns>
        internal bool FeedForProgram(Func<bool> feed)
        {
            bool was = _programFeeding;
            _programFeeding = true;

            try
            {
                return feed();
            }
            finally
            {
                _programFeeding = was;
            }
        }

        /// <summary>Keeps an answer given at the prompt: a point, however it was given, or a number typed at a prompt for a distance, an angle or a whole number.</summary>
        private void RememberAnswer(CadInput input, GeoPoint2? point)
        {
            PendingRecent prepared = PrepareRecent(input, point);

            if (prepared != null)
            {
                CommitRecent(prepared);
            }
        }

        /// <summary>Commits an answer staged by <see cref="StageRecent"/> once its command step has finished without refusing it.</summary>
        private void RememberAnswer(PendingRecent pending) => CommitRecent(pending);

        private PendingRecent PrepareRecent(CadInput input, GeoPoint2? point)
        {
            if (Prompt == null || InputIsUnrecorded)
            {
                return null;
            }

            if (point.HasValue)
            {
                return PreparePoint(point.Value);
            }

            CadPromptKind kind = Prompt.TakesDistance ? CadPromptKind.Distance : Prompt.Kind;
            DxfDatabase database = Document.Database;

            // A prompt for a point that takes a distance (OFFSET's) is answered with it as text.
            bool number =
                input.Kind == CadInputKind.Number
                || (
                    Prompt.TakesDistance
                    && input.Kind == CadInputKind.Text
                    && CadUnits.TryLength((input.Text ?? string.Empty).Trim(), database.Lunits, out _)
                );

            if (
                !number
                || string.IsNullOrWhiteSpace(input.Text)
                || (kind != CadPromptKind.Distance && kind != CadPromptKind.Angle && kind != CadPromptKind.Integer)
            )
            {
                return null;
            }

            return new PendingRecent(
                kind,
                InDrawingUnits(input.Text.Trim(), kind, Prompt.AsksTurn),
                Current?.Name,
                null
            );
        }

        private PendingRecent PreparePoint(GeoPoint2 point)
        {
            DxfDatabase database = Document.Database;
            GeoPoint2 inUcs = Ucs.ToUcs(point);
            string text =
                CadUnits.Length(inUcs.X, database.Lunits, database.Luprec)
                + ","
                + CadUnits.Length(inUcs.Y, database.Lunits, database.Luprec);
            return new PendingRecent(CadPromptKind.Point, text, null, inUcs);
        }

        private void CommitRecent(PendingRecent pending)
        {
            if (pending.Kind == CadPromptKind.Point)
            {
                RecentEntry before = _recent.FirstOrDefault(e =>
                    e.Kind == CadPromptKind.Point && e.Text == pending.Text
                );
                _recent.Remove(before);
                long order = ++_recentOrder;
                Keep(
                    new RecentEntry(
                        CadPromptKind.Point,
                        pending.Text,
                        null,
                        pending.Point,
                        order,
                        before?.FirstOrder ?? order
                    )
                );
                return;
            }

            _recent.RemoveAll(e => e.Kind == pending.Kind && e.Command == pending.Command && e.Text == pending.Text);
            Keep(new RecentEntry(pending.Kind, pending.Text, pending.Command, null, ++_recentOrder, 0));
        }

        /// <summary>
        /// Keeps the corners of a box that took objects at Select objects: the corner opposite the first corner asked, where the
        /// window was asked at the prompt, else the lower left and the upper right of a box; the canvas gives the corners a box was
        /// dragged or clicked between (<see cref="DragCorners"/>), which are kept as they were.
        /// </summary>
        private void RememberWindow(DisplayBox box)
        {
            if (_dragFrom.HasValue && _dragTo.HasValue)
            {
                RememberPoint(_dragFrom.Value);
                RememberPoint(_dragTo.Value);
                _dragFrom = null;
                _dragTo = null;
                _windowCorner = null;
                return;
            }

            if (_windowCorner.HasValue)
            {
                GeoPoint2 first = _windowCorner.Value;
                _windowCorner = null;
                RememberPoint(
                    new GeoPoint2(
                        Math.Abs(first.X - box.MinX) <= Math.Abs(first.X - box.MaxX) ? box.MaxX : box.MinX,
                        Math.Abs(first.Y - box.MinY) <= Math.Abs(first.Y - box.MaxY) ? box.MaxY : box.MinY
                    )
                );
                return;
            }

            RememberPoint(new GeoPoint2(box.MinX, box.MinY));
            RememberPoint(new GeoPoint2(box.MaxX, box.MaxY));
        }

        /// <summary>Keeps a point given in the drawing, typed or picked, the newest first; a point given again moves to the top.</summary>
        /// <param name="point">The point, in the drawing's units.</param>
        private void RememberPoint(GeoPoint2 point)
        {
            if (InputIsUnrecorded)
            {
                return;
            }

            CommitRecent(PreparePoint(point));
        }

        // Puts an entry first, and drops the oldest of its kind beyond the 20 kept.
        private void Keep(RecentEntry entry)
        {
            _recent.Insert(0, entry);
            int kept = 0;

            for (int i = 0; i < _recent.Count; i++)
            {
                if (_recent[i].Kind == entry.Kind && ++kept > RecentInputCount)
                {
                    _recent.RemoveAt(i--);
                }
            }
        }

        /// <summary>
        /// An answer written in the drawing's units, as Recent Input shows it: a distance as the drawing writes a length (LUNITS
        /// and LUPREC), an angle as it writes an angle (AUNITS and AUPREC, keeping its sign and magnitude at a turning prompt
        /// so negative deltas and 360-degree fills are not wrapped); a whole number, and an answer that does not read as
        /// a number of the units, as it was typed.
        /// </summary>
        private string InDrawingUnits(string text, CadPromptKind kind, bool asksTurn)
        {
            if (kind == CadPromptKind.Integer)
            {
                return text;
            }

            DxfDatabase database = Document.Database;

            if (kind == CadPromptKind.Angle)
            {
                if (!CadUnits.TryAngle(text, database.Aunits, out double angle))
                {
                    return text;
                }

                return asksTurn
                    ? CadUnits.SignedAngle(angle, database.Aunits, database.Auprec)
                    : CadUnits.Angle(angle, database.Aunits, database.Auprec);
            }

            return CadUnits.TryLength(text, database.Lunits, out double length)
                ? CadUnits.Length(length, database.Lunits, database.Luprec)
                : text;
        }
    }
}
