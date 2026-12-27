using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The places in the draw order new objects take from the objects they are made of, as DRAWORDERCTL's 2 has AutoCAD 2021
    /// do: a line broken under a hatch gives a second piece that lies under the hatch as well, just above the line it was part
    /// of. Objects made are noted with <see cref="Above"/> while the object they take the place of is still in the
    /// drawing, and <see cref="Finish"/> gives the block the order once, since the order is read and written whole: the
    /// pieces of a fence that trims 100 lines are noted edit by edit and written together.
    /// </summary>
    internal sealed class CadDrawPlaces
    {
        private const string Variable = "draworderctl";

        private readonly CadSpace _space;
        private readonly bool _takes;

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
        internal CadDrawPlaces(CadSpace space, bool takes)
        {
            _space = space;
            _takes = takes;
        }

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
            if (_drawn == null)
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

            var moved = new HashSet<string>(
                _after.Values.SelectMany(pieces => pieces).Select(piece => piece.Key),
                StringComparer.OrdinalIgnoreCase
            );
            var ordered = new List<DxfEntity>(_drawn.Count + moved.Count);
            bool below = false;
            bool past = false;

            // An object and after it what takes its place, and what takes the place of that in turn.
            void Put(KeyValuePair<string, DxfEntity> entity)
            {
                ordered.Add(entity.Value);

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

            // One object still there, its pieces too, is moved over at half the cost of giving the table the whole order.
            DxfEntity only = _originals.Count == 1 ? _originals[0].Value : null;
            List<DxfEntity> made = only == null ? null : _after[_originals[0].Key].ConvertAll(piece => piece.Value);
            _originals.Clear();
            _after.Clear();

            if (!below)
            {
                return;
            }

            DxfDrawOrderTable order = _space.Block.CreateDrawOrderTable();

            if (only != null && !only.IsErased && made.TrueForAll(piece => !piece.IsErased))
            {
                order.MoveAbove(made, only);
            }
            else
            {
                order.SetFullDrawOrder(ordered);
            }

            s.Record(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Draw order", null, "Above")
                {
                    Space = _space.Name,
                    ReordersSpace = true,
                }
            );
        }
    }
}
