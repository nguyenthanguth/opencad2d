using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// The order of the file tabs: the open drawings in the order they were opened, moved as they are dragged. A drawing closed
    /// leaves the list and, opened again, stands at its end.
    /// </summary>
    /// <typeparam name="T">What stands for a drawing; told apart by reference.</typeparam>
    internal sealed class CadTabOrder<T>
        where T : class
    {
        private readonly List<T> _items = new List<T>();

        /// <summary>Gets the drawings in the order of their tabs.</summary>
        public IReadOnlyList<T> Items => _items;

        /// <summary>Takes out what is no longer open and adds what is new at the end, in the order given.</summary>
        /// <param name="open">The drawings open now, in the order they were opened.</param>
        /// <returns>The drawings in the order of their tabs.</returns>
        public IReadOnlyList<T> Sync(IReadOnlyList<T> open)
        {
            _items.RemoveAll(item => !open.Any(o => ReferenceEquals(o, item)));
            _items.AddRange(open.Where(o => !_items.Any(item => ReferenceEquals(o, item))).ToList());
            return _items;
        }

        /// <summary>Moves a drawing to stand at a place, counted among the others: 0 before the first.</summary>
        /// <param name="item">The drawing.</param>
        /// <param name="index">The place; past the end means the end.</param>
        /// <returns>Whether the order changed.</returns>
        public bool Move(T item, int index)
        {
            int from = IndexOf(item);

            if (from < 0)
            {
                return false;
            }

            int to = Math.Max(0, Math.Min(index, _items.Count - 1));

            if (to == from)
            {
                return false;
            }

            _items.RemoveAt(from);
            _items.Insert(to, item);
            return true;
        }

        /// <summary>
        /// The drawing a step from another, round the ends, as Ctrl+Tab takes it; with none of them current, the first for a
        /// step forward and the last for a step back.
        /// </summary>
        /// <param name="current">The drawing shown, or null.</param>
        /// <param name="step">1 for the next, -1 for the one before.</param>
        /// <returns>The drawing, or null with none open.</returns>
        public T Step(T current, int step)
        {
            if (_items.Count == 0)
            {
                return null;
            }

            int at = IndexOf(current);

            if (at < 0)
            {
                return step >= 0 ? _items[0] : _items[_items.Count - 1];
            }

            return _items[((at + step) % _items.Count + _items.Count) % _items.Count];
        }

        private int IndexOf(T item) => _items.FindIndex(i => ReferenceEquals(i, item));
    }
}
