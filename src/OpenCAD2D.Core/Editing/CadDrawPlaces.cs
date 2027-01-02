using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The places in the draw order new objects take from the objects they are made of, as DRAWORDERCTL's 2 has AutoCAD 2021
    /// do: a line broken under a hatch gives a second piece that lies under the hatch as well, just above the line it was part
    /// of. Objects made are noted with <see cref="Above"/> while the object they take the place of is still in the
    /// drawing, and <see cref="Finish"/> gives the block the order once: the pieces of a fence that trims 100 lines are
    /// noted edit by edit and put in place together, a few stretches of them by a move each, many by one writing of the
    /// whole order. An edit of one object is finished while that object is still there: its pieces are moved above it
    /// without the order being read, and the display list is told where they went (<see cref="CadDrawPlaced"/>).
    /// </summary>
    internal sealed class CadDrawPlaces
    {
        private const string Variable = "draworderctl";

        // The most moves made in place of writing the whole order: among 100,000 objects a move took 0.2 to 0.3 ms and the
        // whole order some 110, so that the two cost the same at about 400 moves.
        private const int MostMoves = 200;

        private readonly CadSpace _space;
        private readonly bool _takes;
        private readonly bool _once;

        // The handles are those read as an object is noted: an object a later edit erases has none to give.
        private readonly List<KeyValuePair<string, DxfEntity>> _originals = new List<KeyValuePair<string, DxfEntity>>();
        private readonly Dictionary<string, List<KeyValuePair<string, DxfEntity>>> _after = new Dictionary<
            string,
            List<KeyValuePair<string, DxfEntity>>
        >(StringComparer.OrdinalIgnoreCase);
        private List<KeyValuePair<string, DxfEntity>> _drawn;

        /// <summary>Starts the places of one edit.</summary>
        /// <param name="space">The space the objects are made in.</param>
        /// <param name="takes">Whether new objects take places; otherwise nothing is noted and they stay on top.</param>
        /// <param name="once">
        /// Whether the edit takes the place of one object alone and calls <see cref="Finish"/> before it erases it.
        /// </param>
        internal CadDrawPlaces(CadSpace space, bool takes, bool once = false)
        {
            _space = space;
            _takes = takes;
            _once = once;
        }

        /// <summary>
        /// Gets or sets whether new objects also keep the places of their originals among themselves, where those were not
        /// drawn in the order the new ones were made: the order is then written even with nothing else over them.
        /// </summary>
        internal bool AmongThemselves { get; set; }

        /// <summary>Whether DRAWORDERCTL has its 2, draw order inheritance, which it has as it comes.</summary>
        internal static bool Inherits(CadCommandSession session) =>
            !session.Remembered.TryGetValue(Variable, out double value) || ((int)value & 2) != 0;

        /// <summary>Notes objects just made that are drawn just above an object of the space, in the order given.</summary>
        /// <param name="original">The object, not erased yet.</param>
        /// <param name="made">The new objects, in the space already.</param>
        internal void Above(DxfEntity original, IEnumerable<DxfEntity> made)
        {
            // A block with no handle, of a drawing made in code or of R12, is given no draw order table: its objects stay on top.
            if (!_takes || original == null || original.IsErased || string.IsNullOrEmpty(_space.Block.Handle))
            {
                return;
            }

            string handle = original.Handle;
            List<KeyValuePair<string, DxfEntity>> pieces = made.Where(e => e?.Handle != null && e.Handle != handle)
                .Select(e => new KeyValuePair<string, DxfEntity>(e.Handle, e))
                .ToList();

            if (handle == null || pieces.Count == 0)
            {
                return;
            }

            // Read before the first object noted is erased, so that it has its place still.
            if (_drawn == null && !_once)
            {
                DxfDrawOrderTable table = _space.Block.DrawOrderTable;
                _drawn = (table != null ? table.GetFullDrawOrder() : (IEnumerable<DxfEntity>)_space.Block)
                    .Where(e => e.Handle != null)
                    .Select(e => new KeyValuePair<string, DxfEntity>(e.Handle, e))
                    .ToList();
            }

            if (!_after.TryGetValue(handle, out List<KeyValuePair<string, DxfEntity>> taken))
            {
                _after.Add(handle, taken = new List<KeyValuePair<string, DxfEntity>>());
                _originals.Add(new KeyValuePair<string, DxfEntity>(handle, original));
            }

            taken.AddRange(pieces);
        }

        /// <summary>Gives the block its order with every object noted in its place; nothing is written where they are there already.</summary>
        /// <param name="s">The edit that writes the order.</param>
        internal void Finish(CadEditScope s)
        {
            if (_originals.Count == 0)
            {
                return;
            }

            if (_once)
            {
                Place(s, _originals[0].Value, _after[_originals[0].Key].ConvertAll(piece => piece.Value));
                _originals.Clear();
                _after.Clear();
                return;
            }

            var moved = new HashSet<string>(
                _after.Values.SelectMany(pieces => pieces).Select(piece => piece.Key),
                StringComparer.OrdinalIgnoreCase
            );
            var ordered = new List<KeyValuePair<string, DxfEntity>>(_drawn.Count + moved.Count);
            bool below = false;
            bool past = false;

            // An object and after it what takes its place, and what takes the place of that in turn.
            void Put(KeyValuePair<string, DxfEntity> entity)
            {
                ordered.Add(entity);

                if (_after.TryGetValue(entity.Key, out List<KeyValuePair<string, DxfEntity>> pieces))
                {
                    past = true;

                    foreach (KeyValuePair<string, DxfEntity> piece in pieces)
                    {
                        Put(piece);
                    }
                }
            }

            foreach (KeyValuePair<string, DxfEntity> entity in _drawn)
            {
                if (moved.Contains(entity.Key))
                {
                    continue;
                }

                // Something else lies over an object whose place is taken: without the table the new objects would be drawn
                // over it, so the order is written.
                below |= past && !entity.Value.IsErased;
                Put(entity);
            }

            // A drawing order goes by the handles where no table gives another, as they are made.
            if (!below && AmongThemselves)
            {
                ulong last = 0;

                foreach (KeyValuePair<string, DxfEntity> entity in ordered)
                {
                    if (entity.Value.Handle != null && moved.Contains(entity.Key))
                    {
                        ulong number = ulong.Parse(entity.Key, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        below |= number < last;
                        last = number;
                    }
                }
            }

            // Few stretches of new objects are moved into place one by one, many written with the whole order.
            List<Move> moves = below ? MovesInto(s.Database, ordered, moved) : null;
            _originals.Clear();
            _after.Clear();

            if (!below)
            {
                return;
            }

            DxfDrawOrderTable order = _space.Block.CreateDrawOrderTable();

            if (moves == null || moves.Count > MostMoves)
            {
                order.SetFullDrawOrder(ordered.ConvertAll(entity => entity.Value));
            }
            else
            {
                foreach (Move move in moves)
                {
                    if (move.Over)
                    {
                        order.MoveAbove(move.Made, move.Anchor);
                    }
                    else
                    {
                        order.MoveBelow(move.Made, move.Anchor);
                    }
                }
            }

            Record(s);
        }

        // One move of new objects, over the object that comes before them, or at the very back under the one after them.
        private sealed class Move
        {
            public List<DxfEntity> Made { get; } = new List<DxfEntity>();

            public DxfEntity Anchor { get; set; }

            public bool Over { get; set; }
        }

        // The moves that give the order wanted, the objects not moved being in it already; null where nothing stays to move
        // them against. A move keeps the objects it takes in the order they are drawn in now, which for new ones is that of
        // their handles: a stretch of them is one move as long as their handles rise.
        private List<Move> MovesInto(
            DxfDatabase database,
            List<KeyValuePair<string, DxfEntity>> ordered,
            HashSet<string> moved
        )
        {
            var moves = new List<Move>();
            Move open = null;
            Move waiting = null;
            DxfEntity previous = null;
            ulong last = 0;

            foreach (KeyValuePair<string, DxfEntity> entity in ordered)
            {
                string handle = entity.Key;
                bool made = moved.Contains(handle);

                // An object whose place is taken, and a new one, may have been erased or handed over since: looked up anew.
                DxfEntity now = made || _after.ContainsKey(handle) ? database.EntityByHandle(handle) : entity.Value;

                if (now == null || now.IsErased)
                {
                    continue;
                }

                if (!made)
                {
                    open = null;

                    if (waiting != null)
                    {
                        waiting.Anchor = now;
                        waiting = null;
                    }
                }
                else
                {
                    ulong number = ulong.Parse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                    if (open == null || number < last)
                    {
                        open = new Move { Anchor = previous, Over = previous != null };
                        waiting = previous == null ? open : waiting;
                        moves.Add(open);
                    }

                    open.Made.Add(now);
                    last = number;
                }

                previous = now;
            }

            return waiting == null ? moves : null;
        }

        // One object, still there: moved over without the order being read, which costs as much again among 100,000 objects.
        private void Place(CadEditScope s, DxfEntity original, List<DxfEntity> made)
        {
            DxfDrawOrderTable table = _space.Block.DrawOrderTable;

            // With no table the order is the block's, the new objects at its end: the object just before them is on top already.
            if (table == null)
            {
                var entities = _space.Block.EntitySpace;
                int at = entities == null ? -1 : entities.Count - made.Count - 1;

                if (at >= 0 && ReferenceEquals(entities[at], original.Item))
                {
                    return;
                }
            }

            object before = DrawOrderStamp.LineageOf(table);
            table = table ?? _space.Block.CreateDrawOrderTable();
            table.MoveAbove(made, original);
            object after = DrawOrderStamp.LineageOf(table);
            s.Document.Placed =
                after == null
                    ? null
                    : new CadDrawPlaced(
                        _space.Block,
                        before,
                        after,
                        original.Handle,
                        made.ConvertAll(piece => piece.Handle)
                    );
            Record(s);
        }

        private void Record(CadEditScope s) =>
            s.Record(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Draw order", null, "Above") // not translated: the name of an edit, read by programs
                {
                    Space = _space.Name,
                    ReordersSpace = true,
                }
            );
    }

    /// <summary>
    /// The last write of a draw order that only put new objects just above one object: the order of the others is as it was,
    /// so a display list drawn in the order before it is patched, the new runs after that object's.
    /// </summary>
    internal sealed class CadDrawPlaced
    {
        /// <summary>Notes a write.</summary>
        /// <param name="block">The block of the space.</param>
        /// <param name="before">The token of the order before (<see cref="DrawOrderStamp.LineageOf"/>); null with no table.</param>
        /// <param name="after">The token of the order written.</param>
        /// <param name="original">The handle of the object the new ones were put above.</param>
        /// <param name="made">The handles of the new objects, the back first.</param>
        internal CadDrawPlaced(
            DxfBlockTableRecord block,
            object before,
            object after,
            string original,
            IReadOnlyList<string> made
        )
        {
            Block = block;
            Before = before;
            After = after;
            Original = original;
            Made = made;
        }

        /// <summary>The block of the space.</summary>
        internal DxfBlockTableRecord Block { get; }

        /// <summary>The token of the order before the write; null where the block had no table.</summary>
        internal object Before { get; }

        /// <summary>The token of the order written.</summary>
        internal object After { get; }

        /// <summary>The handle of the object the new ones were put above.</summary>
        internal string Original { get; }

        /// <summary>The handles of the new objects, the back first.</summary>
        internal IReadOnlyList<string> Made { get; }
    }
}
