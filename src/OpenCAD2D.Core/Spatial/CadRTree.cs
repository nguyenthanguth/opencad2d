using System;
using System.Collections.Generic;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// Monotonic bounding-box predicate for <see cref="CadRTree.Search{TFilter}"/>: returns <c>true</c> for any box
    /// that may contain a matching leaf.
    /// </summary>
    internal interface ICadRTreeFilter
    {
        bool Matches(double minX, double minY, double maxX, double maxY);
    }

    /// <summary>
    /// A packed R-tree over boxes, built once and searched many times: the boxes are sorted by the Sort-Tile-Recursive rule of
    /// Leutenegger, Lopez and Edgington (1997), by the X of their centres into slices of about sqrt(n / 16) leaves and each
    /// slice by the Y, then every 16 in a row make a node, and the nodes are packed the same way up to one. Searching a box
    /// that meets 40 of 100 000 boxes looks at some 400 of them. A drawing is a title block and a few dense areas, where a
    /// grid of equal cells is too coarse for the one and too fine for the other. Every sort ends in the number of the box,
    /// so the tree and the order of its answers are the same on every run and every runtime.
    /// </summary>
    internal sealed class CadRTree
    {
        private const int Fanout = 16;

        // Level 0 holds the boxes themselves, sorted; level k + 1 holds the boxes of the nodes of level k, sorted. The
        // entries 16 j to 16 j + 15 of a level are the node j of it; an entry of level 0 names a box, of a higher level a node
        // of the level below.
        private readonly double[][] _box;
        private readonly int[][] _id;
        private readonly int[] _count;

        /// <summary>Makes the tree of boxes given as four numbers each: least X, least Y, greatest X, greatest Y.</summary>
        /// <param name="boxes">The boxes; none may be empty or hold a number that is not a number.</param>
        /// <param name="count">How many boxes.</param>
        public CadRTree(double[] boxes, int count)
        {
            var box = new List<double[]>();
            var id = new List<int[]>();
            var counts = new List<int>();
            int valid = 0;

            for (int i = 0; i < count; i++)
            {
                double x0 = boxes[4 * i];
                double y0 = boxes[4 * i + 1];
                double x1 = boxes[4 * i + 2];
                double y1 = boxes[4 * i + 3];

                if (
                    Guard.IsFinite(x0)
                    && Guard.IsFinite(y0)
                    && Guard.IsFinite(x1)
                    && Guard.IsFinite(y1)
                    && x0 <= x1
                    && y0 <= y1
                )
                {
                    valid++;
                }
            }

            double[] levelBox;
            int[] levelId;
            int levelCount = valid;

            if (valid == count)
            {
                levelBox = boxes;
                levelId = new int[count];

                for (int i = 0; i < count; i++)
                {
                    levelId[i] = i;
                }
            }
            else
            {
                levelBox = new double[valid * 4];
                levelId = new int[valid];
                int at = 0;

                for (int i = 0; i < count; i++)
                {
                    double x0 = boxes[4 * i];
                    double y0 = boxes[4 * i + 1];
                    double x1 = boxes[4 * i + 2];
                    double y1 = boxes[4 * i + 3];

                    if (
                        Guard.IsFinite(x0)
                        && Guard.IsFinite(y0)
                        && Guard.IsFinite(x1)
                        && Guard.IsFinite(y1)
                        && x0 <= x1
                        && y0 <= y1
                    )
                    {
                        levelBox[4 * at] = x0;
                        levelBox[4 * at + 1] = y0;
                        levelBox[4 * at + 2] = x1;
                        levelBox[4 * at + 3] = y1;
                        levelId[at] = i;
                        at++;
                    }
                }
            }

            while (true)
            {
                Sort(levelBox, levelId, levelCount, out double[] sortedBox, out int[] sortedId);
                box.Add(sortedBox);
                id.Add(sortedId);
                counts.Add(levelCount);

                if (levelCount <= Fanout)
                {
                    break;
                }

                // The nodes of this level become the entries of the next.
                int nodes = (levelCount + Fanout - 1) / Fanout;
                var nodeBox = new double[nodes * 4];
                var nodeId = new int[nodes];

                for (int n = 0; n < nodes; n++)
                {
                    int from = n * Fanout;
                    int to = Math.Min(levelCount, from + Fanout);
                    double minX = double.PositiveInfinity;
                    double minY = double.PositiveInfinity;
                    double maxX = double.NegativeInfinity;
                    double maxY = double.NegativeInfinity;

                    for (int e = from; e < to; e++)
                    {
                        minX = Math.Min(minX, sortedBox[4 * e]);
                        minY = Math.Min(minY, sortedBox[4 * e + 1]);
                        maxX = Math.Max(maxX, sortedBox[4 * e + 2]);
                        maxY = Math.Max(maxY, sortedBox[4 * e + 3]);
                    }

                    nodeBox[4 * n] = minX;
                    nodeBox[4 * n + 1] = minY;
                    nodeBox[4 * n + 2] = maxX;
                    nodeBox[4 * n + 3] = maxY;
                    nodeId[n] = n;
                }

                levelBox = nodeBox;
                levelId = nodeId;
                levelCount = nodes;
            }

            _box = box.ToArray();
            _id = id.ToArray();
            _count = counts.ToArray();
        }

        /// <summary>
        /// Puts the numbers of the boxes that touch a box into a list, in the order the tree meets them. A box that only touches
        /// at an edge or a corner is given; the caller tests the real shapes.
        /// </summary>
        /// <param name="minX">The least X of the box searched.</param>
        /// <param name="minY">The least Y.</param>
        /// <param name="maxX">The greatest X.</param>
        /// <param name="maxY">The greatest Y.</param>
        /// <param name="hits">The list the numbers are added to.</param>
        public void Search(double minX, double minY, double maxX, double maxY, List<int> hits)
        {
            int[] level = null;
            int[] node = null;
            Search(new BoxFilter(minX, minY, maxX, maxY), hits, ref level, ref node);
        }

        internal void Search(
            double minX,
            double minY,
            double maxX,
            double maxY,
            List<int> hits,
            ref int[] level,
            ref int[] node
        )
        {
            Search(new BoxFilter(minX, minY, maxX, maxY), hits, ref level, ref node);
        }

        /// <summary>
        /// Puts the numbers of the boxes accepted by <paramref name="filter"/> into a list, in the order the tree meets
        /// them. <paramref name="filter"/> is tested against each internal node's bounding box as well as each leaf box,
        /// so it must accept any box that encloses a matching leaf.
        /// </summary>
        /// <typeparam name="TFilter">A value-type box predicate so the walk inlines without heap allocation.</typeparam>
        /// <param name="filter">The monotonic bounding-box predicate.</param>
        /// <param name="hits">The list the numbers are added to.</param>
        /// <param name="level">Caller-owned reusable traversal stack (grown on demand).</param>
        /// <param name="node">Caller-owned reusable node-index stack (grown on demand).</param>
        internal void Search<TFilter>(TFilter filter, List<int> hits, ref int[] level, ref int[] node)
            where TFilter : struct, ICadRTreeFilter
        {
            if (_count.Length == 0 || _count[0] == 0)
            {
                return;
            }

            // The nodes still to look at: the level and the number of each, the root's level on top.
            int top = _count.Length - 1;
            int needed = Fanout * _count.Length + 1;

            if (level == null || level.Length < needed)
            {
                level = new int[needed];
                node = new int[needed];
            }

            level[0] = top;
            node[0] = 0;
            int depth = 1;

            while (depth > 0)
            {
                depth--;
                int l = level[depth];
                int from = node[depth] * Fanout;
                int to = Math.Min(_count[l], from + Fanout);
                double[] box = _box[l];
                int[] ids = _id[l];

                for (int e = from; e < to; e++)
                {
                    if (filter.Matches(box[4 * e], box[4 * e + 1], box[4 * e + 2], box[4 * e + 3]))
                    {
                        if (l == 0)
                        {
                            hits.Add(ids[e]);
                        }
                        else
                        {
                            level[depth] = l - 1;
                            node[depth] = ids[e];
                            depth++;
                        }
                    }
                }
            }
        }

        private readonly struct BoxFilter : ICadRTreeFilter
        {
            private readonly double _minX;
            private readonly double _minY;
            private readonly double _maxX;
            private readonly double _maxY;

            public BoxFilter(double minX, double minY, double maxX, double maxY)
            {
                _minX = minX;
                _minY = minY;
                _maxX = maxX;
                _maxY = maxY;
            }

            public bool Matches(double minX, double minY, double maxX, double maxY)
            {
                return minX <= _maxX && maxX >= _minX && minY <= _maxY && maxY >= _minY;
            }
        }

        /// <summary>
        /// Gets the indices <c>0 .. count - 1</c> ordered by the Sort-Tile-Recursive rule for groups of up to
        /// <paramref name="groupSize"/> boxes: by the X of their centres into slices of whole groups, each slice by the Y of
        /// their centres; a tie ends at the entry's own number so the order is deterministic on every run.
        /// </summary>
        /// <param name="boxes">The boxes as four numbers each: least X, least Y, greatest X, greatest Y.</param>
        /// <param name="count">How many boxes.</param>
        /// <param name="groupSize">How many boxes belong to one spatial group (defaults to <see cref="Fanout"/>).</param>
        internal static int[] PackOrder(double[] boxes, int count, int groupSize = Fanout)
        {
            if (count <= 0)
            {
                return Array.Empty<int>();
            }

            int size = groupSize > 0 ? groupSize : Fanout;
            var centreX = new double[count];
            var centreY = new double[count];
            var order = new int[count];

            for (int i = 0; i < count; i++)
            {
                centreX[i] = (boxes[4 * i] * 0.5) + (boxes[4 * i + 2] * 0.5);
                centreY[i] = (boxes[4 * i + 1] * 0.5) + (boxes[4 * i + 3] * 0.5);
                order[i] = i;
            }

            SortByKeyThenIndex(centreX, order, 0, count);

            int nodes = (count + size - 1) / size;
            int slices = (int)Math.Ceiling(Math.Sqrt(nodes));
            int perSlice = slices == 0 ? 0 : ((nodes + slices - 1) / slices) * size;
            var sliceY = new double[count];

            for (int i = 0; i < count; i++)
            {
                sliceY[i] = centreY[order[i]];
            }

            for (int from = 0; from < count; from += perSlice)
            {
                int length = Math.Min(perSlice, count - from);
                SortByKeyThenIndex(sliceY, order, from, length);
            }

            return order;
        }

        internal static void SortByKeyThenIndex(double[] keys, int[] order, int from, int length)
        {
            Array.Sort(keys, order, from, length);
            int end = from + length;
            int i = from;

            while (i < end)
            {
                int j = i + 1;
                double key = keys[i];

                while (j < end && keys[j].CompareTo(key) == 0)
                {
                    j++;
                }

                if (j - i > 1)
                {
                    Array.Sort(order, i, j - i);
                }

                i = j;
            }
        }

        /// <summary>
        /// The entries in the order of the Sort-Tile-Recursive rule: by the X of their centres, cut into slices of whole nodes,
        /// each slice by the Y of their centres; a tie ends at the entry's own number.
        /// </summary>
        private static void Sort(double[] box, int[] id, int count, out double[] sortedBox, out int[] sortedId)
        {
            int[] order = PackOrder(box, count, Fanout);
            sortedBox = new double[count * 4];
            sortedId = new int[count];

            for (int i = 0; i < count; i++)
            {
                int from = order[i];
                sortedBox[4 * i] = box[4 * from];
                sortedBox[4 * i + 1] = box[4 * from + 1];
                sortedBox[4 * i + 2] = box[4 * from + 2];
                sortedBox[4 * i + 3] = box[4 * from + 3];
                sortedId[i] = id[from];
            }
        }
    }
}
