using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The entities that have been selected, by handle. An entity is picked and selected as a whole: all the display items
    /// it was drawn as are selected with it.
    /// </summary>
    public sealed class CadSelection
    {
        private readonly HashSet<string> _handles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The same handles in the order they were selected, as AutoCAD's selection set holds them.
        private readonly LinkedList<string> _order = new LinkedList<string>();

        // The place of each in that order, so that taking one out does not walk the others.
        private readonly Dictionary<string, LinkedListNode<string>> _places = new Dictionary<
            string,
            LinkedListNode<string>
        >(StringComparer.OrdinalIgnoreCase);
        private int _vertex = 1;

        /// <summary>Raised when the set of selected handles changes, or the vertex Properties shows (<see cref="CurrentVertex"/>).</summary>
        public event EventHandler Changed;

        /// <summary>
        /// Gets or sets the vertex of a selected polyline the Properties panel shows, counted from 1, as the Current vertex row of
        /// AutoCAD's palette steps through them; back to 1 whenever the set of selected handles changes. A polyline of 4 vertices
        /// at 9 shows its fourth.
        /// </summary>
        /// <value>Set, a number from 1; one less is taken as 1.</value>
        public int CurrentVertex
        {
            get => _vertex;
            set
            {
                int vertex = Math.Max(1, value);

                if (vertex != _vertex)
                {
                    _vertex = vertex;
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>Gets the handles of the selected entities.</summary>
        public IReadOnlyCollection<string> Handles => _handles;

        /// <summary>Gets the selected handles in the order they were selected.</summary>
        internal IEnumerable<string> InOrder => _order;

        /// <summary>Monotonically incremented whenever the set of selected handles changes.</summary>
        internal int Version { get; private set; }

        /// <summary>Gets the number of selected entities.</summary>
        public int Count => _handles.Count;

        /// <summary>Gets whether an entity is selected.</summary>
        /// <param name="handle">Its handle.</param>
        /// <returns>True when selected.</returns>
        public bool Contains(string handle) => handle != null && _handles.Contains(handle);

        /// <summary>Selects entities, those already selected staying so.</summary>
        /// <param name="handles">The handles.</param>
        public void Add(IEnumerable<string> handles)
        {
            bool changed = false;

            foreach (string handle in handles)
            {
                changed |= handle != null && Put(handle);
            }

            if (changed)
            {
                Raise();
            }
        }

        /// <summary>Takes entities out of the selection.</summary>
        /// <param name="handles">The handles.</param>
        public void Remove(IEnumerable<string> handles)
        {
            bool changed = false;

            foreach (string handle in handles)
            {
                changed |= handle != null && Take(handle);
            }

            if (changed)
            {
                Raise();
            }
        }

        /// <summary>Selects an entity that is not selected and deselects one that is.</summary>
        /// <param name="handle">The handle.</param>
        public void Toggle(string handle)
        {
            if (handle == null)
            {
                return;
            }

            if (!Take(handle))
            {
                Put(handle);
            }

            Raise();
        }

        /// <summary>Makes the selection exactly these entities.</summary>
        /// <param name="handles">The handles.</param>
        public void Set(IEnumerable<string> handles)
        {
            var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();

            if (handles != null)
            {
                foreach (string handle in handles)
                {
                    if (handle != null && next.Add(handle))
                    {
                        order.Add(handle);
                    }
                }
            }

            if (next.Count == _handles.Count && order.TrueForAll(_handles.Contains))
            {
                return;
            }

            _handles.Clear();
            _order.Clear();
            _places.Clear();

            foreach (string handle in order)
            {
                Put(handle);
            }

            Raise();
        }

        /// <summary>Selects nothing.</summary>
        public void Clear()
        {
            if (_handles.Count == 0)
            {
                return;
            }

            _handles.Clear();
            _order.Clear();
            _places.Clear();
            Raise();
        }

        // Selects a handle not selected yet, last in the order; false where it is selected.
        private bool Put(string handle)
        {
            if (!_handles.Add(handle))
            {
                return false;
            }

            _places.Add(handle, _order.AddLast(handle));
            return true;
        }

        // Deselects a handle; false where it is not selected.
        private bool Take(string handle)
        {
            if (!_places.TryGetValue(handle, out LinkedListNode<string> place))
            {
                return false;
            }

            _order.Remove(place);
            _places.Remove(handle);
            _handles.Remove(handle);
            return true;
        }

        /// <summary>Raises <see cref="Changed"/> for a new set of handles, the vertex shown back to the first.</summary>
        private void Raise()
        {
            Version++;
            _vertex = 1;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// A grid over the items of one display list that answers, without looking at every item, which of them lie near a
    /// point or in a box. Picking and window selection never use the pixels: they ask this index in drawing coordinates.
    /// </summary>
    public sealed partial class PickIndex
    {
        private DisplayList2 _list;

        // The items of each cell, ascending, one run after another: those of cell c from _cellStart[c] to _cellStart[c + 1].
        // Entries store slot IDs; while _slotToIndex is null, slot ID equals the item index in _list.Items.
        private readonly int[] _cellStart;
        private readonly int[] _cellItems;

        // Mutable cell overrides populated lazily only for cells touched by in-place updates; looked up only by cell index, never enumerated.
        private Dictionary<int, List<int>> _editedCells;
        private readonly List<int> _large = new List<int>();

        // The lines without end, XLINE and RAY: looked at only where they pass through or near the box asked about.
        private readonly List<int> _rays = new List<int>();
        private readonly List<DisplayRay2> _rayItems = new List<DisplayRay2>();

        // The base point and the way of each, four numbers a line, so that most are passed by without reaching the item.
        private double[] _rayLines;

        // Slot <-> list index maps, allocated lazily only when an in-place edit shifts item indices.
        private int[] _slotToIndex;
        private int[] _indexToSlot;
        private int _slotCount;

        // Cumulative removed/added item operations since the last full build, and the grid's initial bounds.
        private int _totalEdits;
        private readonly DisplayBox _initialBounds;

        // True once any item with a BlockClip has been indexed; while false, BinBox equals Bounds with no clip check.
        private bool _hasClipped;

        // Small cache of recently edited handle -> run index for O(1) single-patch updates; looked up only, never enumerated.
        private Dictionary<string, int> _knownRuns;

        // Share limits for in-place updates: remove-plus-add operations up to 20% of the old item count in one edit
        // (for example 10% of items moved, or 20% erased or added) and up to 50% of the new item count cumulatively
        // before rebuilding a compact CSR grid.
        private const int MaxEditShareDivisor = 5;
        private const int MaxCumulativeShareDivisor = 2;
        private const int DiffLookahead = 32;
        private const int SameLengthLookahead = 256;
        private const int UnequalReplaceLookahead = 12;

        // Cap on the unmatched middle scanned by the dictionary fallback: hashing costs about 1.4x a fresh build per item,
        // so capping the scan at min(N / 16, 8192) items keeps it well under a rebuild.
        private const int MaxMapRegionDivisor = 16;
        private const int MaxMapRegionItems = 8192;

        private struct KeptSpan
        {
            public int OldStart;
            public int NewStart;
            public int Count;

            public KeptSpan(int oldStart, int newStart, int count)
            {
                OldStart = oldStart;
                NewStart = newStart;
                Count = count;
            }
        }

        // An empty list of places, never added to.
        private static readonly List<int> NoPlaces = new List<int>();
        private readonly int _n;
        private readonly double _x0;
        private readonly double _y0;
        private readonly double _cellW;
        private readonly double _cellH;

        // The places of the items of each handle, made the first time a window or a highlight asks; looked up only, never enumerated.
        private Dictionary<string, List<int>> _byHandle;

        // The places of the hidden clip frames of each handle, made the first time they are asked; looked up only, never enumerated.
        private Dictionary<string, List<int>> _hiddenFramesByHandle;
        private RunsByHandle _runs;

        /// <summary>Indexes a display list.</summary>
        /// <param name="list">The list.</param>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public PickIndex(DisplayList2 list)
        {
            _list = list ?? throw new ArgumentNullException(nameof(list));
            DisplayBox bounds = list.Bounds;
            _initialBounds = bounds;
            _slotCount = list.Count;
            _n = Math.Max(1, Math.Min(512, (int)Math.Sqrt(Math.Max(1, list.Count))));
            DisplayBox grid = GridExtent(list, bounds);
            _x0 = grid.IsEmpty ? 0.0 : grid.MinX;
            _y0 = grid.IsEmpty ? 0.0 : grid.MinY;
            _cellW = Math.Max(grid.Width / _n, 1E-9);
            _cellH = Math.Max(grid.Height / _n, 1E-9);
            _cellStart = new int[_n * _n + 1];

            // Counted first and then filled, so that the cells take one array between them and none grows as it fills.
            IReadOnlyList<DisplayItem2> items = list.Items;
            int itemCount = items.Count;
            int cellCount = _n * _n;
            bool anyClipped = false;

            for (int i = 0; i < itemCount; i++)
            {
                DisplayItem2 item = items[i];
                DisplayBox itemBox;

                if (item.BlockClip == null)
                {
                    itemBox = item.Bounds;
                }
                else
                {
                    anyClipped = true;
                    itemBox = item.VisibleBounds;
                }

                if (!Cells(itemBox, out int ix0, out int iy0, out int ix1, out int iy1))
                {
                    if (ix0 < 0)
                    {
                        if (item is DisplayRay2 ray)
                        {
                            _rays.Add(i);
                            _rayItems.Add(ray);
                        }
                        else
                        {
                            _large.Add(i);
                        }
                    }

                    continue;
                }

                for (int iy = iy0; iy <= iy1; iy++)
                {
                    int row = iy * _n;

                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        _cellStart[row + ix + 1]++;
                    }
                }
            }

            _hasClipped = anyClipped;

            for (int c = 0; c < cellCount; c++)
            {
                _cellStart[c + 1] += _cellStart[c];
            }

            _cellItems = new int[_cellStart[cellCount]];

            if (anyClipped)
            {
                for (int i = 0; i < itemCount; i++)
                {
                    if (!Cells(BinBox(items[i]), out int ix0, out int iy0, out int ix1, out int iy1))
                    {
                        continue;
                    }

                    for (int iy = iy0; iy <= iy1; iy++)
                    {
                        int row = iy * _n;

                        for (int ix = ix0; ix <= ix1; ix++)
                        {
                            _cellItems[_cellStart[row + ix]++] = i;
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < itemCount; i++)
                {
                    if (!Cells(items[i].Bounds, out int ix0, out int iy0, out int ix1, out int iy1))
                    {
                        continue;
                    }

                    for (int iy = iy0; iy <= iy1; iy++)
                    {
                        int row = iy * _n;

                        for (int ix = ix0; ix <= ix1; ix++)
                        {
                            _cellItems[_cellStart[row + ix]++] = i;
                        }
                    }
                }
            }

            // Each start was moved on to the next cell's while filling: put back.
            for (int c = cellCount; c > 0; c--)
            {
                _cellStart[c] = _cellStart[c - 1];
            }

            _cellStart[0] = 0;

            _rayLines = new double[4 * _rayItems.Count];

            for (int k = 0; k < _rayItems.Count; k++)
            {
                DisplayRay2 ray = _rayItems[k];
                _rayLines[4 * k] = ray.X;
                _rayLines[4 * k + 1] = ray.Y;
                _rayLines[4 * k + 2] = ray.Dx;
                _rayLines[4 * k + 3] = ray.Dy;
            }
        }

        /// <summary>
        /// The box the cells part: the bounds of the list, but where they reach far past nearly all of its items, those
        /// items' own box. One point at 1e9 beside 100,000 lines in a square 6,320 wide would else put every line in one
        /// cell. An item or a box asked about outside the grid goes to its border cells (<see cref="ClampCell"/>), so the
        /// extent changes what is looked at, never what is found. About a thousand items, evenly spaced in the list, say
        /// where the items are; the hundredth of them furthest out on each side is left out.
        /// </summary>
        private static DisplayBox GridExtent(DisplayList2 list, DisplayBox bounds)
        {
            const int Sample = 1024;
            IReadOnlyList<DisplayItem2> items = list.Items;

            if (bounds.IsEmpty || items.Count < Sample)
            {
                return bounds;
            }

            int step = items.Count / Sample;
            var minX = new List<double>(2 * Sample);
            var minY = new List<double>(2 * Sample);
            var maxX = new List<double>(2 * Sample);
            var maxY = new List<double>(2 * Sample);

            for (int i = 0; i < items.Count; i += step)
            {
                DisplayBox box = BinBox(items[i]);

                if (box.IsEmpty || double.IsInfinity(box.Width) || double.IsInfinity(box.Height))
                {
                    continue;
                }

                minX.Add(box.MinX);
                minY.Add(box.MinY);
                maxX.Add(box.MaxX);
                maxY.Add(box.MaxY);
            }

            int count = minX.Count;

            if (count < 100)
            {
                return bounds;
            }

            minX.Sort();
            minY.Sort();
            maxX.Sort();
            maxY.Sort();

            int cut = count / 100;
            double lowX = minX[cut];
            double lowY = minY[cut];
            double highX = maxX[count - 1 - cut];
            double highY = maxY[count - 1 - cut];

            // Items all in one row or column have no spread across it: the other spread stands in.
            double spread = Math.Max(highX - lowX, highY - lowY);
            double spanX = highX > lowX ? highX - lowX : spread;
            double spanY = highY > lowY ? highY - lowY : spread;

            double x0 = bounds.MinX;
            double y0 = bounds.MinY;
            double x1 = bounds.MaxX;
            double y1 = bounds.MaxY;

            if (spanX > 0.0 && bounds.Width > 8.0 * spanX)
            {
                x0 = Math.Max(x0, lowX - spanX / 20.0);
                x1 = Math.Min(x1, highX + spanX / 20.0);
            }

            if (spanY > 0.0 && bounds.Height > 8.0 * spanY)
            {
                y0 = Math.Max(y0, lowY - spanY / 20.0);
                y1 = Math.Min(y1, highY + spanY / 20.0);
            }

            return new DisplayBox(x0, y0, x1, y1);
        }

        /// <summary>The box used to bin and cull an item: its <see cref="DisplayItem2.VisibleBounds"/> when clipped, else <see cref="DisplayItem2.Bounds"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static DisplayBox BinBox(DisplayItem2 item) =>
            item.BlockClip == null ? item.Bounds : item.VisibleBounds;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int IndexOfSlot(int slot) => _slotToIndex == null ? slot : _slotToIndex[slot];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int SlotOfIndex(int index) => _indexToSlot == null ? index : _indexToSlot[index];

        /// <summary>
        /// Updates this index in place from its current <see cref="List"/> to <paramref name="next"/> when the edit
        /// touched fewer than the rebuild share of items; returns false without modifying this index when a fresh build is
        /// cheaper or needed (large edit, grid resolution change, empty initial bounds, or accumulated drift).
        /// </summary>
        internal bool TryUpdate(DisplayList2 next, ISet<string> changedHandles, bool layersChanged, bool singlePatch)
        {
            if (next == null)
            {
                return false;
            }

            if (ReferenceEquals(_list, next))
            {
                return true;
            }

            int oldCount = _list.Count;
            int newCount = next.Count;

            if (oldCount == 0 || newCount == 0 || (_initialBounds.IsEmpty && !next.Bounds.IsEmpty))
            {
                return false;
            }

            int idealN = Math.Max(1, Math.Min(512, (int)Math.Sqrt(Math.Max(1, newCount))));

            if (idealN > _n * 2 || idealN * 2 < _n)
            {
                return false;
            }

            if (_editedCells != null && _editedCells.Count > Math.Max(16, _n * _n / 4))
            {
                return false;
            }

            int maxStepOps = Math.Max(2, oldCount / MaxEditShareDivisor);
            int maxCumulativeOps = Math.Max(4, newCount / MaxCumulativeShareDivisor);

            if (_totalEdits >= maxCumulativeOps)
            {
                return false;
            }

            if (TryUpdateByHandles(next, changedHandles, layersChanged, singlePatch, maxStepOps, maxCumulativeOps))
            {
                return true;
            }

            return TryUpdateByDiff(next, changedHandles, maxStepOps, maxCumulativeOps);
        }

        /// <summary>
        /// O(changed) fast path for a single in-place patch that neither added, erased, nor changed the item count of any
        /// entity, when every edited handle's run index is already known and proven redrawn.
        /// </summary>
        private bool TryUpdateByHandles(
            DisplayList2 next,
            ISet<string> changedHandles,
            bool layersChanged,
            bool singlePatch,
            int maxStepOps,
            int maxCumulativeOps
        )
        {
            if (
                !singlePatch
                || layersChanged
                || !next.PatchedInPlace
                || !_list.IsTiled
                || !next.IsTiled
                || _list.UnnamedRuns != 0
                || next.UnnamedRuns != 0
                || _list.ReadingRuns != 0
                || _list.PointViewHeight != next.PointViewHeight
                || !string.Equals(_list.FontFolder, next.FontFolder, StringComparison.Ordinal)
                || !string.Equals(_list.AnnotationKey, next.AnnotationKey, StringComparison.Ordinal)
                || _list.SourceSpace == null
                || !ReferenceEquals(_list.SourceSpace, next.SourceSpace)
                || _list.SourceVersion != next.SourceVersion
                || _list.RunCount != next.RunCount
                || _list.Count != next.Count
                || changedHandles == null
                || changedHandles.Count == 0
                || changedHandles.Count > 32
            )
            {
                return false;
            }

            bool hasWholeRuns = _runs != null && _runs.IsWhole;

            if (!hasWholeRuns && _knownRuns == null)
            {
                return false;
            }

            IReadOnlyList<DisplayItem2> oldItems = _list.Items;
            IReadOnlyList<DisplayItem2> newItems = next.Items;
            var dirtyRuns = new List<int>(changedHandles.Count);
            int ops = 0;

            foreach (string handle in changedHandles)
            {
                if (string.IsNullOrEmpty(handle))
                {
                    return false;
                }

                int runIndex;

                if (hasWholeRuns)
                {
                    if (!_runs.TrySingleRun(handle, out runIndex))
                    {
                        return false;
                    }
                }
                else if (!_knownRuns.TryGetValue(handle, out runIndex))
                {
                    return false;
                }

                if (
                    runIndex < 0
                    || runIndex >= _list.RunCount
                    || dirtyRuns.Contains(runIndex)
                    || !SameHandle(_list.RunHandle(runIndex), handle)
                    || !SameHandle(next.RunHandle(runIndex), handle)
                )
                {
                    return false;
                }

                DisplayRun oldRun = _list.RunAt(runIndex);
                DisplayRun newRun = next.RunAt(runIndex);

                if (
                    oldRun.Start != newRun.Start
                    || oldRun.Count != newRun.Count
                    || oldRun.Count == 0
                    || ReferenceEquals(oldItems[oldRun.Start], newItems[newRun.Start])
                )
                {
                    return false;
                }

                ops += oldRun.Count + newRun.Count;

                if (ops > maxStepOps || _totalEdits + ops > maxCumulativeOps)
                {
                    return false;
                }

                dirtyRuns.Add(runIndex);
            }

            dirtyRuns.Sort();
            bool keepRuns = hasWholeRuns;

            for (int d = 0; d < dirtyRuns.Count; d++)
            {
                DisplayRun run = next.RunAt(dirtyRuns[d]);
                int end = run.Start + run.Count;

                for (int i = run.Start; i < end; i++)
                {
                    int slot = SlotOfIndex(i);
                    RemoveSlotFromGrid(slot, oldItems[i]);
                    AddSlotToGrid(slot, newItems[i]);

                    if (keepRuns && !SameHandle(newItems[i].Handle, run.Handle))
                    {
                        keepRuns = false;
                    }
                }
            }

            if (keepRuns)
            {
                _runs.SwapRuns(next.Runs);
            }
            else
            {
                _runs = null;
            }

            _byHandle = null;
            _hiddenFramesByHandle = null;
            _list = next;
            _totalEdits += ops;
            return true;
        }

        /// <summary>
        /// General in-place update using reference identity between <see cref="_list"/> and <paramref name="next"/>:
        /// handles moves, erases, additions, item-count changes, layer toggles, and draw-order changes identically to a
        /// fresh build while updating only changed items in the grid.
        /// </summary>
        private bool TryUpdateByDiff(
            DisplayList2 next,
            ISet<string> changedHandles,
            int maxStepOps,
            int maxCumulativeOps
        )
        {
            IReadOnlyList<DisplayItem2> oldItems = _list.Items;
            IReadOnlyList<DisplayItem2> newItems = next.Items;
            int oldCount = oldItems.Count;
            int newCount = newItems.Count;

            int lo = 0;
            int minCount = Math.Min(oldCount, newCount);

            while (lo < minCount && ReferenceEquals(oldItems[lo], newItems[lo]))
            {
                lo++;
            }

            int hiOld = oldCount;
            int hiNew = newCount;

            while (hiOld > lo && hiNew > lo && ReferenceEquals(oldItems[hiOld - 1], newItems[hiNew - 1]))
            {
                hiOld--;
                hiNew--;
            }

            var removed = new List<int>();
            var added = new List<int>();
            var keptSpans = new List<KeptSpan>();
            bool anyShift = hiOld < oldCount && hiOld != hiNew;

            int oi = lo;
            int ni = lo;
            bool useMap = false;

            while (oi < hiOld && ni < hiNew)
            {
                if (ReferenceEquals(oldItems[oi], newItems[ni]))
                {
                    int startO = oi;
                    int startN = ni;

                    do
                    {
                        oi++;
                        ni++;
                    } while (oi < hiOld && ni < hiNew && ReferenceEquals(oldItems[oi], newItems[ni]));

                    if (startO != startN)
                    {
                        anyShift = true;
                    }

                    keptSpans.Add(new KeptSpan(startO, startN, oi - startO));
                    continue;
                }

                int matchNew = -1;
                int limitNew = Math.Min(hiNew, ni + DiffLookahead);

                for (int k = ni + 1; k < limitNew; k++)
                {
                    if (ReferenceEquals(oldItems[oi], newItems[k]))
                    {
                        matchNew = k;
                        break;
                    }
                }

                int matchOld = -1;
                int limitOld = Math.Min(hiOld, oi + DiffLookahead);

                for (int k = oi + 1; k < limitOld; k++)
                {
                    if (ReferenceEquals(oldItems[k], newItems[ni]))
                    {
                        matchOld = k;
                        break;
                    }
                }

                if (matchNew >= 0 && (matchOld < 0 || matchNew - ni <= matchOld - oi))
                {
                    while (ni < matchNew)
                    {
                        added.Add(ni++);
                    }

                    anyShift = true;
                }
                else if (matchOld >= 0)
                {
                    while (oi < matchOld)
                    {
                        removed.Add(oi++);
                    }

                    anyShift = true;
                }
                else if (oi + 1 == hiOld && ni + 1 == hiNew)
                {
                    removed.Add(oi++);
                    added.Add(ni++);
                }
                else
                {
                    int remBudget = (maxStepOps - removed.Count - added.Count) / 2;
                    int maxSame = Math.Min(SameLengthLookahead, Math.Min(hiOld - oi, hiNew - ni) - 1);

                    if (maxSame > remBudget)
                    {
                        maxSame = remBudget;
                    }

                    int sameLen = -1;

                    for (int k = 1; k <= maxSame; k++)
                    {
                        if (ReferenceEquals(oldItems[oi + k], newItems[ni + k]))
                        {
                            sameLen = k;
                            break;
                        }
                    }

                    if (sameLen > 0)
                    {
                        for (int k = 0; k < sameLen; k++)
                        {
                            removed.Add(oi++);
                            added.Add(ni++);
                        }
                    }
                    else
                    {
                        int foundOld = -1;
                        int foundNew = -1;
                        int maxDOld = Math.Min(UnequalReplaceLookahead, hiOld - oi - 1);
                        int maxDNew = Math.Min(UnequalReplaceLookahead, hiNew - ni - 1);

                        for (int sum = 3; sum <= maxDOld + maxDNew && foundOld < 0; sum++)
                        {
                            int minDOld = Math.Max(1, sum - maxDNew);
                            int topDOld = Math.Min(maxDOld, sum - 1);

                            for (int dOld = minDOld; dOld <= topDOld; dOld++)
                            {
                                int dNew = sum - dOld;

                                if (dOld != dNew && ReferenceEquals(oldItems[oi + dOld], newItems[ni + dNew]))
                                {
                                    foundOld = dOld;
                                    foundNew = dNew;
                                    break;
                                }
                            }
                        }

                        if (foundOld > 0)
                        {
                            for (int k = 0; k < foundOld; k++)
                            {
                                removed.Add(oi++);
                            }

                            for (int k = 0; k < foundNew; k++)
                            {
                                added.Add(ni++);
                            }

                            anyShift = true;
                        }
                        else
                        {
                            useMap = true;
                            break;
                        }
                    }
                }

                if (removed.Count + added.Count > maxStepOps)
                {
                    return false;
                }
            }

            if (useMap)
            {
                int remOld = hiOld - oi;
                int remNew = hiNew - ni;
                int maxMapRegion = Math.Min(
                    MaxMapRegionItems,
                    Math.Max(64, Math.Min(oldCount, newCount) / MaxMapRegionDivisor)
                );

                if (remOld > maxMapRegion || remNew > maxMapRegion)
                {
                    return false;
                }

                var head = new Dictionary<DisplayItem2, int>(remOld, ReferenceItemComparer.Instance);
                var tail = new Dictionary<DisplayItem2, int>(remOld, ReferenceItemComparer.Instance);
                var nextDup = new int[remOld];
                var used = new bool[remOld];

                for (int k = 0; k < remOld; k++)
                {
                    nextDup[k] = -1;
                    DisplayItem2 item = oldItems[oi + k];

                    if (tail.TryGetValue(item, out int prev))
                    {
                        nextDup[prev] = k;
                        tail[item] = k;
                    }
                    else
                    {
                        head[item] = k;
                        tail[item] = k;
                    }
                }

                for (int j = ni; j < hiNew; j++)
                {
                    DisplayItem2 item = newItems[j];

                    if (head.TryGetValue(item, out int rel))
                    {
                        int oldIdx = oi + rel;
                        used[rel] = true;

                        if (nextDup[rel] >= 0)
                        {
                            head[item] = nextDup[rel];
                        }
                        else
                        {
                            head.Remove(item);
                        }

                        if (oldIdx != j)
                        {
                            anyShift = true;
                        }

                        if (keptSpans.Count > 0)
                        {
                            KeptSpan last = keptSpans[keptSpans.Count - 1];

                            if (last.OldStart + last.Count == oldIdx && last.NewStart + last.Count == j)
                            {
                                last.Count++;
                                keptSpans[keptSpans.Count - 1] = last;
                                continue;
                            }
                        }

                        keptSpans.Add(new KeptSpan(oldIdx, j, 1));
                    }
                    else
                    {
                        added.Add(j);

                        if (removed.Count + added.Count > maxStepOps)
                        {
                            return false;
                        }
                    }
                }

                for (int k = 0; k < remOld; k++)
                {
                    if (!used[k])
                    {
                        removed.Add(oi + k);

                        if (removed.Count + added.Count > maxStepOps)
                        {
                            return false;
                        }
                    }
                }
            }
            else
            {
                while (oi < hiOld)
                {
                    removed.Add(oi++);
                }

                while (ni < hiNew)
                {
                    added.Add(ni++);
                }
            }

            int ops = removed.Count + added.Count;

            if (ops > maxStepOps || _totalEdits + ops > maxCumulativeOps)
            {
                return false;
            }

            bool appliedInPlaceNoShift = false;

            if (!anyShift)
            {
                if (removed.Count == added.Count && SameIndices(removed, added))
                {
                    for (int k = 0; k < removed.Count; k++)
                    {
                        int idx = removed[k];
                        int slot = SlotOfIndex(idx);
                        RemoveSlotFromGrid(slot, oldItems[idx]);
                        AddSlotToGrid(slot, newItems[idx]);
                    }

                    appliedInPlaceNoShift = true;
                }
                else if (removed.Count == 0 && lo == oldCount)
                {
                    if (_slotToIndex == null)
                    {
                        for (int i = oldCount; i < newCount; i++)
                        {
                            AddSlotToGrid(i, newItems[i]);
                        }

                        _slotCount = newCount;
                    }
                    else
                    {
                        if (_indexToSlot.Length < newCount)
                        {
                            Array.Resize(ref _indexToSlot, Math.Max(newCount, _indexToSlot.Length * 2));
                        }

                        for (int i = oldCount; i < newCount; i++)
                        {
                            int s = AllocateSlot(i);
                            _indexToSlot[i] = s;
                            AddSlotToGrid(s, newItems[i]);
                        }
                    }

                    appliedInPlaceNoShift = true;
                }
                else if (added.Count == 0 && lo == newCount)
                {
                    if (_slotToIndex == null)
                    {
                        for (int i = newCount; i < oldCount; i++)
                        {
                            RemoveSlotFromGrid(i, oldItems[i]);
                        }

                        _slotCount = newCount;
                    }
                    else
                    {
                        for (int i = newCount; i < oldCount; i++)
                        {
                            int s = _indexToSlot[i];
                            RemoveSlotFromGrid(s, oldItems[i]);
                            _slotToIndex[s] = -1;
                        }
                    }

                    appliedInPlaceNoShift = true;
                }
            }

            if (!appliedInPlaceNoShift)
            {
                EnsureSlotMaps(oldCount);
                var nextIndexToSlot = new int[newCount];

                for (int k = 0; k < removed.Count; k++)
                {
                    int oldIdx = removed[k];
                    int s = _indexToSlot[oldIdx];
                    RemoveSlotFromGrid(s, oldItems[oldIdx]);
                    _slotToIndex[s] = -1;
                }

                for (int i = 0; i < lo; i++)
                {
                    int s = _indexToSlot[i];
                    _slotToIndex[s] = i;
                    nextIndexToSlot[i] = s;
                }

                for (int k = 0; k < keptSpans.Count; k++)
                {
                    KeptSpan span = keptSpans[k];

                    for (int j = 0; j < span.Count; j++)
                    {
                        int s = _indexToSlot[span.OldStart + j];
                        int target = span.NewStart + j;
                        _slotToIndex[s] = target;
                        nextIndexToSlot[target] = s;
                    }
                }

                int suffixShift = hiNew - hiOld;

                for (int i = hiOld; i < oldCount; i++)
                {
                    int s = _indexToSlot[i];
                    int target = i + suffixShift;
                    _slotToIndex[s] = target;
                    nextIndexToSlot[target] = s;
                }

                for (int k = 0; k < added.Count; k++)
                {
                    int target = added[k];
                    int s = AllocateSlot(target);
                    nextIndexToSlot[target] = s;
                    AddSlotToGrid(s, newItems[target]);
                }

                _indexToSlot = nextIndexToSlot;
            }

            if (anyShift || next.RunCount != _list.RunCount)
            {
                _knownRuns = null;
            }
            else if (
                appliedInPlaceNoShift
                && next.PatchedInPlace
                && next.IsTiled
                && next.UnnamedRuns == 0
                && changedHandles != null
                && changedHandles.Count >= 1
                && changedHandles.Count <= 32
                && removed.Count > 0
                && added.Count == removed.Count
            )
            {
                var foundRuns = new List<KeyValuePair<string, int>>(changedHandles.Count);
                int k = 0;

                while (k < removed.Count)
                {
                    int runIdx = FindRunAtItem(next, removed[k]);

                    if (runIdx < 0)
                    {
                        k++;
                        continue;
                    }

                    DisplayRun run = next.RunAt(runIdx);
                    string handle = next.RunHandle(runIdx);

                    if (!string.IsNullOrEmpty(handle) && changedHandles.Contains(handle))
                    {
                        int existing = -1;

                        for (int f = 0; f < foundRuns.Count; f++)
                        {
                            if (SameHandle(foundRuns[f].Key, handle))
                            {
                                existing = f;
                                break;
                            }
                        }

                        if (existing < 0)
                        {
                            foundRuns.Add(new KeyValuePair<string, int>(handle, runIdx));
                        }
                        else if (foundRuns[existing].Value != runIdx)
                        {
                            foundRuns[existing] = new KeyValuePair<string, int>(handle, -1);
                        }
                    }

                    int runEnd = run.Start + run.Count;

                    do
                    {
                        k++;
                    } while (k < removed.Count && removed[k] < runEnd);
                }

                for (int f = 0; f < foundRuns.Count; f++)
                {
                    if (foundRuns[f].Value < 0)
                    {
                        _knownRuns?.Remove(foundRuns[f].Key);
                        continue;
                    }

                    if (_knownRuns == null)
                    {
                        _knownRuns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    }

                    if (_knownRuns.Count >= 64)
                    {
                        _knownRuns.Clear();
                    }

                    _knownRuns[foundRuns[f].Key] = foundRuns[f].Value;
                }
            }

            _runs = null;
            _byHandle = null;
            _hiddenFramesByHandle = null;
            _list = next;
            _totalEdits += ops;
            return true;
        }

        private static bool SameIndices(List<int> a, List<int> b)
        {
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameHandle(string a, string b) =>
            ReferenceEquals(a, b) || string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static int FindRunAtItem(DisplayList2 list, int itemIndex)
        {
            IReadOnlyList<DisplayRun> runs = list.Runs;
            int low = 0;
            int high = runs.Count - 1;

            while (low <= high)
            {
                int mid = (low + high) >> 1;
                DisplayRun run = runs[mid];

                if (itemIndex < run.Start)
                {
                    high = mid - 1;
                }
                else if (itemIndex >= run.Start + run.Count)
                {
                    low = mid + 1;
                }
                else
                {
                    return mid;
                }
            }

            return -1;
        }

        private void EnsureSlotMaps(int currentCount)
        {
            if (_slotToIndex != null)
            {
                return;
            }

            int cap = Math.Max(currentCount + 16, currentCount + (currentCount >> 4));
            _slotToIndex = new int[cap];
            _indexToSlot = new int[currentCount];

            for (int i = 0; i < currentCount; i++)
            {
                _slotToIndex[i] = i;
                _indexToSlot[i] = i;
            }

            _slotCount = currentCount;
        }

        private int AllocateSlot(int listIndex)
        {
            int slot = _slotCount++;

            if (slot >= _slotToIndex.Length)
            {
                Array.Resize(ref _slotToIndex, Math.Max(slot + 1, _slotToIndex.Length * 2));
            }

            _slotToIndex[slot] = listIndex;
            return slot;
        }

        private void AddSlotToGrid(int slot, DisplayItem2 item)
        {
            if (item.BlockClip != null)
            {
                _hasClipped = true;
            }

            if (!Cells(BinBox(item), out int ix0, out int iy0, out int ix1, out int iy1))
            {
                if (ix0 < 0)
                {
                    if (item is DisplayRay2 ray)
                    {
                        AddRay(slot, ray);
                    }
                    else
                    {
                        _large.Add(slot);
                    }
                }

                return;
            }

            for (int iy = iy0; iy <= iy1; iy++)
            {
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    MutableCell(iy * _n + ix).Add(slot);
                }
            }
        }

        private void RemoveSlotFromGrid(int slot, DisplayItem2 item)
        {
            if (!Cells(BinBox(item), out int ix0, out int iy0, out int ix1, out int iy1))
            {
                if (ix0 < 0)
                {
                    if (item is DisplayRay2)
                    {
                        RemoveRay(slot);
                    }
                    else
                    {
                        RemoveUnordered(_large, slot);
                    }
                }

                return;
            }

            for (int iy = iy0; iy <= iy1; iy++)
            {
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    RemoveUnordered(MutableCell(iy * _n + ix), slot);
                }
            }
        }

        private List<int> MutableCell(int c)
        {
            if (_editedCells == null)
            {
                _editedCells = new Dictionary<int, List<int>>();
            }

            if (!_editedCells.TryGetValue(c, out List<int> cell))
            {
                int start = _cellStart[c];
                int count = _cellStart[c + 1] - start;
                cell = new List<int>(count + 1);

                for (int k = start; k < start + count; k++)
                {
                    cell.Add(_cellItems[k]);
                }

                _editedCells[c] = cell;
            }

            return cell;
        }

        private static void RemoveUnordered(List<int> list, int value)
        {
            int index = list.IndexOf(value);

            if (index < 0)
            {
                return;
            }

            int last = list.Count - 1;

            if (index != last)
            {
                list[index] = list[last];
            }

            list.RemoveAt(last);
        }

        private void AddRay(int slot, DisplayRay2 ray)
        {
            int k = _rayItems.Count;
            _rays.Add(slot);
            _rayItems.Add(ray);
            int needed = (k + 1) * 4;

            if (_rayLines.Length < needed)
            {
                Array.Resize(ref _rayLines, Math.Max(16, Math.Max(needed, _rayLines.Length * 2)));
            }

            int at = 4 * k;
            _rayLines[at] = ray.X;
            _rayLines[at + 1] = ray.Y;
            _rayLines[at + 2] = ray.Dx;
            _rayLines[at + 3] = ray.Dy;
        }

        private void RemoveRay(int slot)
        {
            int k = _rays.IndexOf(slot);

            if (k < 0)
            {
                return;
            }

            int last = _rays.Count - 1;

            if (k != last)
            {
                _rays[k] = _rays[last];
                _rayItems[k] = _rayItems[last];
                int dst = 4 * k;
                int src = 4 * last;
                _rayLines[dst] = _rayLines[src];
                _rayLines[dst + 1] = _rayLines[src + 1];
                _rayLines[dst + 2] = _rayLines[src + 2];
                _rayLines[dst + 3] = _rayLines[src + 3];
            }

            _rays.RemoveAt(last);
            _rayItems.RemoveAt(last);
        }

        /// <summary>Reference equality comparer for matching unchanged <see cref="DisplayItem2"/> instances during diffing.</summary>
        private sealed class ReferenceItemComparer : IEqualityComparer<DisplayItem2>
        {
            public static readonly ReferenceItemComparer Instance = new ReferenceItemComparer();

            public bool Equals(DisplayItem2 x, DisplayItem2 y) => ReferenceEquals(x, y);

            public int GetHashCode(DisplayItem2 obj) => RuntimeHelpers.GetHashCode(obj);
        }

        /// <summary>
        /// The cells an item's box takes; false for one in no cell, with <paramref name="ix0"/> below nought for one looked at
        /// for every point and box: a line without end, which reaches past the grid, and an item over more than a quarter of it.
        /// </summary>
        private bool Cells(DisplayBox box, out int ix0, out int iy0, out int ix1, out int iy1)
        {
            ix0 = iy0 = ix1 = iy1 = 0;

            if (box.IsEmpty)
            {
                return false;
            }

            if (
                double.IsInfinity(box.MinX)
                || double.IsInfinity(box.MinY)
                || double.IsInfinity(box.MaxX)
                || double.IsInfinity(box.MaxY)
            )
            {
                ix0 = -1;
                return false;
            }

            CellRange(box, out ix0, out iy0, out ix1, out iy1);

            if ((ix1 - ix0 + 1) * (iy1 - iy0 + 1) > _n * _n / 4 + 4)
            {
                ix0 = -1;
                return false;
            }

            return true;
        }

        /// <summary>
        /// The places of the items of an entity, ascending: from the runs of the list where it was made by a document, each
        /// entity's items standing together; else from the items one by one, the places of each handle made once.
        /// </summary>
        private IReadOnlyList<int> PlacesOf(string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return Array.Empty<int>();
            }

            RunsByHandle runs = _runs ?? (_runs = new RunsByHandle(_list));

            if (runs.IsWhole)
            {
                return runs.PlacesOf(handle);
            }

            return ByHandle().TryGetValue(handle, out List<int> group) ? group : (IReadOnlyList<int>)Array.Empty<int>();
        }

        /// <summary>The places of the items of each handle, made once.</summary>
        private Dictionary<string, List<int>> ByHandle()
        {
            Dictionary<string, List<int>> byHandle = _byHandle;

            if (byHandle != null)
            {
                return byHandle;
            }

            byHandle = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<DisplayItem2> items = _list.Items;

            for (int i = 0; i < items.Count; i++)
            {
                string handle = items[i].Handle;

                if (handle != null && handle.Length > 0)
                {
                    if (!byHandle.TryGetValue(handle, out List<int> group))
                    {
                        group = new List<int>();
                        byHandle[handle] = group;
                    }

                    group.Add(i);
                }
            }

            _byHandle = byHandle;
            return byHandle;
        }

        /// <summary>Gets the display list this index was made from.</summary>
        public DisplayList2 List => _list;

        /// <summary>
        /// Gets or sets how the arcs of a polyline of model space in a tilted plane are had by its handle and the number of
        /// pieces its chain has, for the object snaps; null where the index is of no drawing.
        /// </summary>
        internal Func<string, int, DisplaySnapArc[]> TiltedArcs { get; set; }

        /// <summary>
        /// Gets whether a pick puts the entity drawn on top first, as AutoCAD does while bit 1 of SORTENTS (object selection)
        /// is set, else the one drawn first; true until set. <see cref="CadDocument.GetPickIndex"/> sets it from the drawing's
        /// <see cref="DxfDatabase.SortEnts"/> each time it gives the index.
        /// </summary>
        internal bool ByDrawOrder { get; set; } = true;

        /// <summary>
        /// Gets the entities whose drawing lies within a distance of a point, in the order AutoCAD picks them. The distance is
        /// in drawing units, so a caller working in pixels divides by the zoom first. While the drawing's SORTENTS holds its bit
        /// 1 for object selection, as AutoCAD's default 127 does, the one drawn on top (last in the draw order) comes first,
        /// however much nearer the others lie; else the one drawn first. AutoCAD 2021's <c>(ssget pt)</c> on two level lines,
        /// the one drawn later 0.9 of the pickbox off the point and the other through it, picks the later one, and under
        /// SORTENTS 0 the one drawn first. A line through the point and one drawn on top of it 2.7 off, with a tolerance of 3,
        /// come back the one on top first.
        /// </summary>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        /// <param name="tolerance">The greatest distance.</param>
        /// <returns>The handles, the one AutoCAD picks first.</returns>
        public IReadOnlyList<string> Pick(double x, double y, double tolerance)
        {
            var best = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var box = new DisplayBox(x - tolerance, y - tolerance, x + tolerance, y + tolerance);
            IReadOnlyList<DisplayItem2> items = _list.Items;
            bool hasClipped = _hasClipped;

            foreach (int i in Candidates(box))
            {
                DisplayItem2 item = items[i];

                if (
                    string.IsNullOrEmpty(item.Handle)
                    || IsDisplayOnlyFill(item)
                    || !(hasClipped ? BinBox(item) : item.Bounds).Inflate(tolerance).Contains(x, y)
                )
                {
                    continue;
                }

                // Of a block clipped (XCLIP) only what is shown is picked.
                if (hasClipped && item.BlockClip != null && !item.BlockClip.Reaches(x, y, tolerance))
                {
                    continue;
                }

                // A large hatch works out only the lines near the point.
                double distance = item is DisplaySegments2 lines
                    ? lines.DistanceWithin(x, y, tolerance)
                    : item.DistanceTo(x, y);

                if (distance <= tolerance && hasClipped && item.BlockClip != null)
                {
                    distance = ClippedDistanceTo(item, x, y);
                }

                if (distance <= tolerance && (!best.TryGetValue(item.Handle, out double known) || distance < known))
                {
                    best[item.Handle] = distance;
                }
            }

            int hiddenFrames = _list.HiddenClipFrameCount;

            for (int f = 0; f < hiddenFrames; f++)
            {
                DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                if (
                    string.IsNullOrEmpty(frame.Handle)
                    || !frame.Bounds.Inflate(tolerance).Contains(x, y)
                    || (frame.BlockClip != null && !frame.BlockClip.Reaches(x, y, tolerance))
                )
                {
                    continue;
                }

                double distance = frame.DistanceTo(x, y);

                if (distance <= tolerance && frame.BlockClip != null)
                {
                    distance = ClippedDistanceTo(frame, x, y);
                }

                if (distance <= tolerance && (!best.TryGetValue(frame.Handle, out double known) || distance < known))
                {
                    best[frame.Handle] = distance;
                }
            }

            var handles = new List<string>(best.Keys);

            if (handles.Count > 1)
            {
                // On top is last in the list, an entity's items lying together; drawn first is first in it.
                handles.Sort(
                    (a, b) =>
                    {
                        int byOrder = ByDrawOrder
                            ? CompareDrawOrder(b, a, last: true)
                            : CompareDrawOrder(a, b, last: false);
                        return byOrder != 0 ? byOrder : string.CompareOrdinal(a, b);
                    }
                );
            }

            return handles;
        }

        private int CompareDrawOrder(string a, string b, bool last)
        {
            DrawOrderKey(a, last, out int aPrimary, out int aSecondary);
            DrawOrderKey(b, last, out int bPrimary, out int bSecondary);
            int primary = aPrimary.CompareTo(bPrimary);
            return primary != 0 ? primary : aSecondary.CompareTo(bSecondary);
        }

        /// <summary>
        /// Gets a comparable draw-order key for <paramref name="handle"/>. When runs are whole, every entity is ranked by
        /// run index; otherwise real items occupy odd slots <c>2 * itemIndex + 1</c> and hidden-only frames occupy even
        /// boundary slots <c>2 * runStart</c> (broken by run index) so item and run scales are never compared directly.
        /// </summary>
        private void DrawOrderKey(string handle, bool last, out int primary, out int secondary)
        {
            RunsByHandle runs = _runs ?? (_runs = new RunsByHandle(_list));

            if (runs.IsWhole)
            {
                bool hasRun = last ? runs.TryLastRun(handle, out int run) : runs.TryFirstRun(handle, out run);
                primary = hasRun ? run : HiddenFrameRun(handle, last);
                secondary = 0;
                return;
            }

            if (ByHandle().TryGetValue(handle, out List<int> group))
            {
                primary = (last ? group[group.Count - 1] : group[0]) * 2 + 1;
                secondary = 0;
                return;
            }

            int frameRun = HiddenFrameRun(handle, last);
            int itemBoundary =
                frameRun >= 0 && frameRun < _list.Runs.Count ? _list.Runs[frameRun].Start : _list.Items.Count;
            primary = itemBoundary * 2;
            secondary = frameRun;
        }

        private int HiddenFrameRun(string handle, bool last)
        {
            List<int> frames = HiddenFramesOf(handle);
            return frames.Count == 0 ? -1 : _list.HiddenClipFrameRun(frames[last ? frames.Count - 1 : 0]);
        }

        /// <summary>The places of the hidden clip frames (XCLIPFRAME 0) of an entity, ascending.</summary>
        private List<int> HiddenFramesOf(string handle)
        {
            int count = _list.HiddenClipFrameCount;

            if (count == 0)
            {
                return NoPlaces;
            }

            if (_hiddenFramesByHandle == null)
            {
                var byHandle = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

                for (int f = 0; f < count; f++)
                {
                    string owner = _list.HiddenClipFrameAt(f).Handle;

                    if (string.IsNullOrEmpty(owner))
                    {
                        continue;
                    }

                    if (!byHandle.TryGetValue(owner, out List<int> places))
                    {
                        places = new List<int>();
                        byHandle.Add(owner, places);
                    }

                    places.Add(f);
                }

                _hiddenFramesByHandle = byHandle;
            }

            return _hiddenFramesByHandle.TryGetValue(handle, out List<int> frames) ? frames : NoPlaces;
        }

        /// <summary>Gets the entities drawn wholly inside a box, as a window selection takes them.</summary>
        /// <param name="box">The box.</param>
        /// <returns>The handles in the order of the drawing.</returns>
        public IReadOnlyList<string> Window(DisplayBox box)
        {
            var inside = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var handles = new List<string>();

            foreach (int i in Candidates(box))
            {
                DisplayItem2 candidate = _list.Items[i];
                string handle = candidate.Handle;

                if (!string.IsNullOrEmpty(handle) && !IsDisplayOnlyFill(candidate))
                {
                    inside.Add(handle);
                }
            }

            int hiddenFrames = _list.HiddenClipFrameCount;

            for (int f = 0; f < hiddenFrames; f++)
            {
                DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                if (!string.IsNullOrEmpty(frame.Handle) && frame.Bounds.Intersects(box))
                {
                    inside.Add(frame.Handle);
                }
            }

            foreach (string handle in inside)
            {
                bool all = true;
                bool anyVisible = false;

                foreach (int i in PlacesOf(handle))
                {
                    DisplayItem2 item = _list.Items[i];

                    if (IsDisplayOnlyFill(item))
                    {
                        continue;
                    }

                    // A block clipped (XCLIP) is as big as what is shown of it: its items outside the boundary count for nothing.
                    if (item.BlockClip != null)
                    {
                        if (anyVisible && box.Contains(item.Bounds))
                        {
                            continue;
                        }

                        DisplayBox shown = item.VisibleBounds;

                        if (shown.IsEmpty)
                        {
                            continue;
                        }

                        if (box.Contains(shown))
                        {
                            if (!anyVisible)
                            {
                                anyVisible = HasVisibleGeometry(item, item.BlockClip);
                            }

                            continue;
                        }

                        if (!ClippedIsInside(item, box, out bool visible))
                        {
                            all = false;
                            break;
                        }

                        anyVisible |= visible;
                        continue;
                    }

                    if (!item.IsInside(box))
                    {
                        all = false;
                        break;
                    }

                    anyVisible = true;
                }

                if (all && hiddenFrames > 0)
                {
                    foreach (int f in HiddenFramesOf(handle))
                    {
                        DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                        if (frame.BlockClip != null)
                        {
                            if (anyVisible && box.Contains(frame.Bounds))
                            {
                                continue;
                            }

                            DisplayBox shown = frame.VisibleBounds;

                            if (shown.IsEmpty)
                            {
                                continue;
                            }

                            if (box.Contains(shown))
                            {
                                if (!anyVisible)
                                {
                                    anyVisible = HasVisibleGeometry(frame, frame.BlockClip);
                                }

                                continue;
                            }

                            if (!ClippedIsInside(frame, box, out bool visible))
                            {
                                all = false;
                                break;
                            }

                            anyVisible |= visible;
                        }
                        else
                        {
                            if (!frame.IsInside(box))
                            {
                                all = false;
                                break;
                            }

                            anyVisible = true;
                        }
                    }
                }

                if (all && anyVisible)
                {
                    handles.Add(handle);
                }
            }

            handles.Sort(StringComparer.Ordinal);
            return handles;
        }

        /// <summary>Gets the entities that cross or lie in a box, as a crossing selection takes them.</summary>
        /// <param name="box">The box.</param>
        /// <returns>The handles, in order.</returns>
        public IReadOnlyList<string> Crossing(DisplayBox box)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<DisplayItem2> items = _list.Items;
            bool hasClipped = _hasClipped;

            foreach (int i in Candidates(box))
            {
                DisplayItem2 item = items[i];

                if (
                    !string.IsNullOrEmpty(item.Handle)
                    && !IsDisplayOnlyFill(item)
                    && !found.Contains(item.Handle)
                    && item.Touches(box)
                    && (
                        !hasClipped
                        || item.BlockClip == null
                        || (item.BlockClip.Meets(box) && ClippedTouches(item, box))
                    )
                )
                {
                    found.Add(item.Handle);
                }
            }

            int hiddenFrames = _list.HiddenClipFrameCount;

            for (int f = 0; f < hiddenFrames; f++)
            {
                DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                if (
                    !string.IsNullOrEmpty(frame.Handle)
                    && !found.Contains(frame.Handle)
                    && frame.Touches(box)
                    && (frame.BlockClip == null || (frame.BlockClip.Meets(box) && ClippedTouches(frame, box)))
                )
                {
                    found.Add(frame.Handle);
                }
            }

            var handles = new List<string>(found);
            handles.Sort(StringComparer.Ordinal);
            return handles;
        }

        /// <summary>
        /// Gets the items whose box meets a box, in the order they are drawn, as object snaps ask for what lies under the
        /// cursor's aperture. Items with no handle are left out, and so is a line without end (XLINE, RAY) that passes the box
        /// by further than the box's own size, unless it is drawn for a block reference, whose insertion point a snap takes
        /// from any of its items: an XLINE level through (0, 300) comes for the box from (5000, 299) to (5002, 301), not for
        /// the one from (5000, 310) to (5002, 312).
        /// </summary>
        /// <param name="box">The box, in drawing units.</param>
        /// <returns>The items.</returns>
        public IReadOnlyList<DisplayItem2> ItemsNear(DisplayBox box)
        {
            var indices = new List<int>();
            IReadOnlyList<DisplayItem2> items = _list.Items;
            bool hasClipped = _hasClipped;

            foreach (int i in Candidates(box))
            {
                DisplayItem2 item = items[i];

                if (
                    !string.IsNullOrEmpty(item.Handle)
                    && !IsDisplayOnlyFill(item)
                    && (hasClipped ? BinBox(item) : item.Bounds).Intersects(box)
                    && (!hasClipped || item.BlockClip == null || item.BlockClip.Meets(box))
                )
                {
                    indices.Add(i);
                }
            }

            if (_rays.Count > 0 && !box.IsEmpty)
            {
                var reach = new RayReach(box);

                foreach (int slot in _rays)
                {
                    int i = IndexOfSlot(slot);
                    var ray = (DisplayRay2)items[i];

                    if (
                        !string.IsNullOrEmpty(ray.Handle)
                        && _list.InsertionPointsOf(ray.Handle).Count > 0
                        && (hasClipped ? BinBox(ray) : ray.Bounds).Intersects(box)
                        && (!hasClipped || ray.BlockClip == null || ray.BlockClip.Meets(box))
                        && !reach.Meets(ray)
                    )
                    {
                        indices.Add(i);
                    }
                }
            }

            indices.Sort();
            var result = new List<DisplayItem2>(indices.Count);

            foreach (int i in indices)
            {
                result.Add(items[i]);
            }

            return result;
        }

        /// <summary>
        /// Gets the items an entity is drawn as, by their place in <see cref="List"/>, in the order they are drawn: a block
        /// of 40 lines inserted once gives 40 places. The canvas draws a hovered or selected entity again over the drawing
        /// from them, without looking at the other items.
        /// </summary>
        /// <param name="handle">The handle of the entity.</param>
        /// <returns>The places, ascending; empty where the entity draws nothing.</returns>
        public IReadOnlyList<int> IndicesOf(string handle)
        {
            return PlacesOf(handle);
        }

        /// <summary>
        /// Gets whether the places of the items of each handle are made, so that <see cref="IndicesOf"/> and
        /// <see cref="IndicesOfHandles"/> look one up without first going over every item: the first call of either, or of <see cref="Window"/>,
        /// makes them (186 ms for the 2 450 000 items of a drawing of ten clipped XREFs,
        /// against 55 ms for one walk of the list).
        /// </summary>
        internal bool HasHandlePlaces => _runs != null && (_runs.IsWhole || _byHandle != null);

        /// <summary>
        /// Gets whether some handles are few enough, in a list of so many items, to look each up with <see cref="IndicesOfHandles"/>
        /// rather than walk the list once: fewer than a sixteenth of the items. Over that the walk is the cheaper.
        /// </summary>
        /// <param name="handles">How many entities are looked for.</param>
        /// <param name="items">How many items the list holds.</param>
        /// <returns>Whether to look them up.</returns>
        internal static bool LookUpByHandle(int handles, int items) => (long)handles * 16 < items;

        /// <summary>
        /// Gets the items of several entities, by their place in <see cref="List"/>, strictly ascending and each once,
        /// without allocating a separate array per handle.
        /// </summary>
        /// <param name="handles">The handles of the entities; null, empty, unknown and duplicate entries are ignored.</param>
        /// <returns>The places, ascending and unique.</returns>
        internal List<int> IndicesOfHandles(IEnumerable<string> handles)
        {
            var places = new List<int>();

            if (handles == null)
            {
                return places;
            }

            RunsByHandle runs = _runs ?? (_runs = new RunsByHandle(_list));
            Dictionary<string, List<int>> byHandle = runs.IsWhole ? null : ByHandle();
            int seenHandles = 0;

            foreach (string handle in handles)
            {
                if (string.IsNullOrEmpty(handle))
                {
                    continue;
                }

                seenHandles++;

                if (byHandle == null)
                {
                    runs.AddPlacesOf(handle, places);
                }
                else if (byHandle.TryGetValue(handle, out List<int> group))
                {
                    places.AddRange(group);
                }
            }

            if (seenHandles > 1 && places.Count > 1)
            {
                SortUnique(places);
            }

            return places;
        }

        private static void SortUnique(List<int> places)
        {
            places.Sort();
            int kept = 0;

            for (int k = 0; k < places.Count; k++)
            {
                if (kept == 0 || places[k] != places[kept - 1])
                {
                    places[kept++] = places[k];
                }
            }

            places.RemoveRange(kept, places.Count - kept);
        }

        /// <summary>
        /// Gets the items whose box meets a box, by their place in <see cref="List"/>, in the order they are drawn, items with
        /// no handle among them: what the canvas draws of a view. A view of a tenth of a drawing of 100 000 items looks at
        /// about a tenth of them.
        /// </summary>
        /// <param name="box">The box, in drawing units.</param>
        /// <returns>The places, ascending.</returns>
        public IReadOnlyList<int> IndicesIn(DisplayBox box)
        {
            var found = new List<int>();

            if (box.IsEmpty)
            {
                return found;
            }

            IReadOnlyList<DisplayItem2> items = _list.Items;
            bool hasClipped = _hasClipped;

            if (box.Contains(_list.Bounds))
            {
                int count = items.Count;

                if (hasClipped)
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (BinBox(items[i]).Intersects(box))
                        {
                            found.Add(i);
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (items[i].Bounds.Intersects(box))
                        {
                            found.Add(i);
                        }
                    }
                }

                return found;
            }

            CellRange(box, out int ix0, out int iy0, out int ix1, out int iy1);
            bool unedited = _slotToIndex == null && _editedCells == null;

            if ((ix1 - ix0 + 1) * (iy1 - iy0 + 1) * 16 <= _n * _n)
            {
                // A view of a sixteenth of the grid or less: the items met, sorted and each kept once, rather than a flag for
                // every item of the list, which on a drawing of a million entities would be megabytes a frame.
                if (unedited)
                {
                    CollectSmallUnedited(items, box, ix0, iy0, ix1, iy1, hasClipped, found);
                }
                else
                {
                    CollectSmallEdited(items, box, ix0, iy0, ix1, iy1, found);
                }

                SortUnique(found);
                return found;
            }

            var seen = new bool[items.Count];

            if (unedited)
            {
                CollectLargeUnedited(items, box, ix0, iy0, ix1, iy1, hasClipped, seen, found);
            }
            else
            {
                CollectLargeEdited(items, box, ix0, iy0, ix1, iy1, seen, found);
            }

            found.Sort();
            return found;
        }

        /// <summary>
        /// Counts how many items of <see cref="List"/> have a binning box intersecting <paramref name="box"/>, stopping once
        /// <paramref name="limit"/> is reached. Returns the same count as <see cref="IndicesIn"/> capped at
        /// <paramref name="limit"/>, with no heap allocation.
        /// </summary>
        internal int CountIn(DisplayBox box, int limit)
        {
            if (box.IsEmpty || limit <= 0)
            {
                return 0;
            }

            IReadOnlyList<DisplayItem2> items = _list.Items;
            int itemCount = items.Count;

            if (itemCount == 0)
            {
                return 0;
            }

            DisplayBox all = _list.Bounds;

            if (_rays.Count == 0 && !all.IsEmpty && !all.Intersects(box))
            {
                return 0;
            }

            bool hasClipped = _hasClipped;
            int count = 0;

            if (box.Contains(all))
            {
                for (int i = 0; i < itemCount; i++)
                {
                    if ((hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box) && ++count >= limit)
                    {
                        return limit;
                    }
                }

                return count;
            }

            bool unedited = _slotToIndex == null && _editedCells == null;

            for (int k = 0; k < _large.Count; k++)
            {
                int i = unedited ? _large[k] : IndexOfSlot(_large[k]);

                if ((hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box) && ++count >= limit)
                {
                    return limit;
                }
            }

            for (int k = 0; k < _rays.Count; k++)
            {
                int i = unedited ? _rays[k] : IndexOfSlot(_rays[k]);

                if ((hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box) && ++count >= limit)
                {
                    return limit;
                }
            }

            CellRange(box, out int ix0, out int iy0, out int ix1, out int iy1);
            bool singleCell = ix0 == ix1 && iy0 == iy1;
            int[] cellStart = _cellStart;
            int[] cellItems = _cellItems;
            int n = _n;

            for (int iy = iy0; iy <= iy1; iy++)
            {
                int row = iy * n;

                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = row + ix;

                    if (!unedited && _editedCells != null && _editedCells.TryGetValue(c, out List<int> edited))
                    {
                        for (int k = 0; k < edited.Count; k++)
                        {
                            int i = IndexOfSlot(edited[k]);
                            DisplayBox b = hasClipped ? BinBox(items[i]) : items[i].Bounds;

                            if (
                                b.Intersects(box)
                                && (singleCell || IsFirstHitCell(b, ix0, iy0, ix, iy))
                                && ++count >= limit
                            )
                            {
                                return limit;
                            }
                        }
                    }
                    else
                    {
                        int end = cellStart[c + 1];

                        for (int k = cellStart[c]; k < end; k++)
                        {
                            int i = unedited ? cellItems[k] : IndexOfSlot(cellItems[k]);
                            DisplayBox b = hasClipped ? BinBox(items[i]) : items[i].Bounds;

                            if (
                                b.Intersects(box)
                                && (singleCell || IsFirstHitCell(b, ix0, iy0, ix, iy))
                                && ++count >= limit
                            )
                            {
                                return limit;
                            }
                        }
                    }
                }
            }

            return count;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsFirstHitCell(DisplayBox box, int ix0, int iy0, int ix, int iy)
        {
            int firstX = ClampCell((box.MinX - _x0) / _cellW);
            int firstY = ClampCell((box.MinY - _y0) / _cellH);
            return (firstX <= ix0 ? ix0 : firstX) == ix && (firstY <= iy0 ? iy0 : firstY) == iy;
        }

        private void CollectSmallUnedited(
            IReadOnlyList<DisplayItem2> items,
            DisplayBox box,
            int ix0,
            int iy0,
            int ix1,
            int iy1,
            bool hasClipped,
            List<int> found
        )
        {
            for (int k = 0; k < _large.Count; k++)
            {
                int i = _large[k];

                if ((hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box))
                {
                    found.Add(i);
                }
            }

            for (int k = 0; k < _rays.Count; k++)
            {
                int i = _rays[k];

                if ((hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box))
                {
                    found.Add(i);
                }
            }

            int[] cellStart = _cellStart;
            int[] cellItems = _cellItems;
            int n = _n;

            if (hasClipped)
            {
                for (int iy = iy0; iy <= iy1; iy++)
                {
                    int row = iy * n;

                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        int c = row + ix;
                        int end = cellStart[c + 1];

                        for (int k = cellStart[c]; k < end; k++)
                        {
                            int i = cellItems[k];

                            if (BinBox(items[i]).Intersects(box))
                            {
                                found.Add(i);
                            }
                        }
                    }
                }
            }
            else
            {
                for (int iy = iy0; iy <= iy1; iy++)
                {
                    int row = iy * n;

                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        int c = row + ix;
                        int end = cellStart[c + 1];

                        for (int k = cellStart[c]; k < end; k++)
                        {
                            int i = cellItems[k];

                            if (items[i].Bounds.Intersects(box))
                            {
                                found.Add(i);
                            }
                        }
                    }
                }
            }
        }

        private void CollectSmallEdited(
            IReadOnlyList<DisplayItem2> items,
            DisplayBox box,
            int ix0,
            int iy0,
            int ix1,
            int iy1,
            List<int> found
        )
        {
            for (int k = 0; k < _large.Count; k++)
            {
                int i = IndexOfSlot(_large[k]);

                if (BinBox(items[i]).Intersects(box))
                {
                    found.Add(i);
                }
            }

            for (int k = 0; k < _rays.Count; k++)
            {
                int i = IndexOfSlot(_rays[k]);

                if (BinBox(items[i]).Intersects(box))
                {
                    found.Add(i);
                }
            }

            for (int iy = iy0; iy <= iy1; iy++)
            {
                int row = iy * _n;

                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = row + ix;

                    if (_editedCells != null && _editedCells.TryGetValue(c, out List<int> edited))
                    {
                        for (int k = 0; k < edited.Count; k++)
                        {
                            int i = IndexOfSlot(edited[k]);

                            if (BinBox(items[i]).Intersects(box))
                            {
                                found.Add(i);
                            }
                        }
                    }
                    else
                    {
                        int end = _cellStart[c + 1];

                        for (int k = _cellStart[c]; k < end; k++)
                        {
                            int i = IndexOfSlot(_cellItems[k]);

                            if (BinBox(items[i]).Intersects(box))
                            {
                                found.Add(i);
                            }
                        }
                    }
                }
            }
        }

        private void CollectLargeUnedited(
            IReadOnlyList<DisplayItem2> items,
            DisplayBox box,
            int ix0,
            int iy0,
            int ix1,
            int iy1,
            bool hasClipped,
            bool[] seen,
            List<int> found
        )
        {
            for (int k = 0; k < _large.Count; k++)
            {
                int i = _large[k];

                if (!seen[i] && (hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box))
                {
                    seen[i] = true;
                    found.Add(i);
                }
            }

            for (int k = 0; k < _rays.Count; k++)
            {
                int i = _rays[k];

                if (!seen[i] && (hasClipped ? BinBox(items[i]) : items[i].Bounds).Intersects(box))
                {
                    seen[i] = true;
                    found.Add(i);
                }
            }

            int[] cellStart = _cellStart;
            int[] cellItems = _cellItems;
            int n = _n;

            if (hasClipped)
            {
                for (int iy = iy0; iy <= iy1; iy++)
                {
                    int row = iy * n;

                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        int c = row + ix;
                        int end = cellStart[c + 1];

                        for (int k = cellStart[c]; k < end; k++)
                        {
                            int i = cellItems[k];

                            if (!seen[i] && BinBox(items[i]).Intersects(box))
                            {
                                seen[i] = true;
                                found.Add(i);
                            }
                        }
                    }
                }
            }
            else
            {
                for (int iy = iy0; iy <= iy1; iy++)
                {
                    int row = iy * n;

                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        int c = row + ix;
                        int end = cellStart[c + 1];

                        for (int k = cellStart[c]; k < end; k++)
                        {
                            int i = cellItems[k];

                            if (!seen[i] && items[i].Bounds.Intersects(box))
                            {
                                seen[i] = true;
                                found.Add(i);
                            }
                        }
                    }
                }
            }
        }

        private void CollectLargeEdited(
            IReadOnlyList<DisplayItem2> items,
            DisplayBox box,
            int ix0,
            int iy0,
            int ix1,
            int iy1,
            bool[] seen,
            List<int> found
        )
        {
            for (int k = 0; k < _large.Count; k++)
            {
                int i = IndexOfSlot(_large[k]);

                if (!seen[i] && BinBox(items[i]).Intersects(box))
                {
                    seen[i] = true;
                    found.Add(i);
                }
            }

            for (int k = 0; k < _rays.Count; k++)
            {
                int i = IndexOfSlot(_rays[k]);

                if (!seen[i] && BinBox(items[i]).Intersects(box))
                {
                    seen[i] = true;
                    found.Add(i);
                }
            }

            for (int iy = iy0; iy <= iy1; iy++)
            {
                int row = iy * _n;

                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = row + ix;

                    if (_editedCells != null && _editedCells.TryGetValue(c, out List<int> edited))
                    {
                        for (int k = 0; k < edited.Count; k++)
                        {
                            int i = IndexOfSlot(edited[k]);

                            if (!seen[i] && BinBox(items[i]).Intersects(box))
                            {
                                seen[i] = true;
                                found.Add(i);
                            }
                        }
                    }
                    else
                    {
                        int end = _cellStart[c + 1];

                        for (int k = _cellStart[c]; k < end; k++)
                        {
                            int i = IndexOfSlot(_cellItems[k]);

                            if (!seen[i] && BinBox(items[i]).Intersects(box))
                            {
                                seen[i] = true;
                                found.Add(i);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// The places of the items that may lie in or near a box, each once, in no order: the large ones, the lines without end
        /// that pass through the box grown by its own size (<see cref="RayReach"/>), and those of the cells the box covers. A line
        /// without end that passes by further off is left out: no pick, snap or selection in the box can take it.
        /// </summary>
        private IEnumerable<int> Candidates(DisplayBox box) =>
            _slotToIndex == null && _editedCells == null ? CandidatesUnedited(box) : CandidatesEdited(box);

        private IEnumerable<int> CandidatesUnedited(DisplayBox box)
        {
            var seen = new HashSet<int>();

            for (int k = 0; k < _large.Count; k++)
            {
                int i = _large[k];

                if (seen.Add(i))
                {
                    yield return i;
                }
            }

            if (box.IsEmpty)
            {
                yield break;
            }

            if (_rays.Count > 0)
            {
                foreach (int i in RaysMeeting(box))
                {
                    yield return i;
                }
            }

            CellRange(box, out int ix0, out int iy0, out int ix1, out int iy1);

            for (int iy = iy0; iy <= iy1; iy++)
            {
                int row = iy * _n;

                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = row + ix;
                    int end = _cellStart[c + 1];

                    for (int k = _cellStart[c]; k < end; k++)
                    {
                        int i = _cellItems[k];

                        if (seen.Add(i))
                        {
                            yield return i;
                        }
                    }
                }
            }
        }

        private IEnumerable<int> CandidatesEdited(DisplayBox box)
        {
            var seen = new HashSet<int>();

            foreach (int slot in _large)
            {
                int i = IndexOfSlot(slot);

                if (seen.Add(i))
                {
                    yield return i;
                }
            }

            if (box.IsEmpty)
            {
                yield break;
            }

            if (_rays.Count > 0)
            {
                foreach (int i in RaysMeeting(box))
                {
                    if (seen.Add(i))
                    {
                        yield return i;
                    }
                }
            }

            CellRange(box, out int ix0, out int iy0, out int ix1, out int iy1);

            for (int iy = iy0; iy <= iy1; iy++)
            {
                int row = iy * _n;

                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = row + ix;

                    if (_editedCells != null && _editedCells.TryGetValue(c, out List<int> edited))
                    {
                        for (int k = 0; k < edited.Count; k++)
                        {
                            int i = IndexOfSlot(edited[k]);

                            if (seen.Add(i))
                            {
                                yield return i;
                            }
                        }
                    }
                    else
                    {
                        int end = _cellStart[c + 1];

                        for (int k = _cellStart[c]; k < end; k++)
                        {
                            int i = IndexOfSlot(_cellItems[k]);

                            if (seen.Add(i))
                            {
                                yield return i;
                            }
                        }
                    }
                }
            }
        }

        /// <summary>The places of the lines without end that pass through or near a box (<see cref="RayReach"/>); worked out in a plain loop, not in the iterator of <see cref="Candidates"/>.</summary>
        private List<int> RaysMeeting(DisplayBox box)
        {
            List<int> found = null;

            if (_rays.Count > 0 && !box.IsEmpty)
            {
                var reach = new RayReach(box);
                double[] lines = _rayLines;
                int limit = 4 * _rayItems.Count;

                for (int k = 0, at = 0; at < limit; k++, at += 4)
                {
                    if (
                        reach.PassesNear(lines[at], lines[at + 1], lines[at + 2], lines[at + 3])
                        && _rayItems[k].TryClip(reach.Box, out _, out _, out _, out _)
                    )
                    {
                        (found ?? (found = new List<int>())).Add(IndexOfSlot(_rays[k]));
                    }
                }
            }

            return found ?? NoPlaces;
        }

        /// <summary>
        /// The box a line without end is tried against for a box asked about: grown on every side by its larger side and by a
        /// billionth of its coordinates, so that a line whose distance from the box rounds a hair either way is kept, and a box
        /// of nought round a point still takes a line through it. A pick of 0.5 at (40, 10) tries the box from (38.5, 8.5) to
        /// (41.5, 11.5). The distance of the box's centre from the line is looked at first, a product and a sum, so that the
        /// clip is worked out only for the few lines that pass near.
        /// </summary>
        private readonly struct RayReach
        {
            private readonly DisplayBox _box;
            private readonly double _cx;
            private readonly double _cy;
            private readonly double _radius;

            public RayReach(DisplayBox box)
            {
                _box = box.Inflate(
                    Math.Max(box.Width, box.Height)
                        + 1E-9
                            * (1.0 + Math.Abs(box.MinX) + Math.Abs(box.MinY) + Math.Abs(box.MaxX) + Math.Abs(box.MaxY))
                );
                _cx = (_box.MinX + _box.MaxX) / 2.0;
                _cy = (_box.MinY + _box.MaxY) / 2.0;

                // Half the diagonal, a hundredth more: a line that meets the box passes its centre at no more.
                _radius = 0.505 * Math.Sqrt(_box.Width * _box.Width + _box.Height * _box.Height);
            }

            /// <summary>The box grown.</summary>
            public DisplayBox Box => _box;

            /// <summary>Whether a line whose base point and way are given passes near enough the centre to be clipped.</summary>
            public bool PassesNear(double x, double y, double dx, double dy)
            {
                double across = (_cx - x) * dy - (_cy - y) * dx;
                return across <= _radius && across >= -_radius;
            }

            /// <summary>Whether a line without end meets the grown box.</summary>
            public bool Meets(DisplayRay2 ray) =>
                PassesNear(ray.X, ray.Y, ray.Dx, ray.Dy) && ray.TryClip(_box, out _, out _, out _, out _);
        }

        private void CellRange(DisplayBox box, out int ix0, out int iy0, out int ix1, out int iy1)
        {
            ix0 = ClampCell((box.MinX - _x0) / _cellW);
            iy0 = ClampCell((box.MinY - _y0) / _cellH);
            ix1 = ClampCell((box.MaxX - _x0) / _cellW);
            iy1 = ClampCell((box.MaxY - _y0) / _cellH);
        }

        private int ClampCell(double cell)
        {
            if (double.IsNaN(cell) || cell <= 0.0)
            {
                return 0;
            }

            if (cell >= _n - 1)
            {
                return _n - 1;
            }

            return (int)Math.Floor(cell);
        }

        /// <summary>
        /// The runs of a display list a document made by handle: each entity's items stand together, so an entity is found by
        /// its run, not item by item. Whole only where the runs hold every item and each item carries its run's handle.
        /// </summary>
        private sealed class RunsByHandle
        {
            // The first run of each handle, and the next run of the same handle after each (-1 for none); looked up only, never enumerated.
            private readonly Dictionary<string, int> _first = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly int[] _next;
            private IReadOnlyList<DisplayRun> _runs;

            public RunsByHandle(DisplayList2 list)
            {
                _runs = list.Runs;
                _next = new int[_runs.Count];
                IReadOnlyList<DisplayItem2> items = list.Items;
                int covered = 0;

                for (int r = 0; r < _runs.Count; r++)
                {
                    DisplayRun run = _runs[r];
                    _next[r] = -1;

                    if (run.Start != covered)
                    {
                        return;
                    }

                    covered += run.Count;

                    for (int i = run.Start; i < run.Start + run.Count; i++)
                    {
                        string handle = items[i].Handle;

                        if (
                            !ReferenceEquals(handle, run.Handle)
                            && !(string.IsNullOrEmpty(handle) && string.IsNullOrEmpty(run.Handle))
                            && !string.Equals(handle, run.Handle, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            return;
                        }
                    }

                    if (string.IsNullOrEmpty(run.Handle) || run.Count == 0)
                    {
                        continue;
                    }

                    if (_first.TryGetValue(run.Handle, out int before))
                    {
                        // Two entities of one handle, as a damaged file may hold: the later run chained after the earlier.
                        while (_next[before] >= 0)
                        {
                            before = _next[before];
                        }

                        _next[before] = r;
                    }
                    else
                    {
                        _first[run.Handle] = r;
                    }
                }

                IsWhole = covered == items.Count;
            }

            public bool IsWhole { get; }

            public bool TryFirstRun(string handle, out int run) => _first.TryGetValue(handle, out run);

            public bool TrySingleRun(string handle, out int run) =>
                _first.TryGetValue(handle, out run) && _next[run] < 0;

            public void SwapRuns(IReadOnlyList<DisplayRun> runs) => _runs = runs;

            public bool TryLastRun(string handle, out int run)
            {
                if (!_first.TryGetValue(handle, out int r))
                {
                    run = -1;
                    return false;
                }

                while (_next[r] >= 0)
                {
                    r = _next[r];
                }

                run = r;
                return true;
            }

            public IReadOnlyList<int> PlacesOf(string handle)
            {
                var places = new List<int>();
                AddPlacesOf(handle, places);
                return places;
            }

            public void AddPlacesOf(string handle, List<int> destination)
            {
                if (!_first.TryGetValue(handle, out int r))
                {
                    return;
                }

                for (int k = r; k >= 0; k = _next[k])
                {
                    int start = _runs[k].Start;
                    int end = start + _runs[k].Count;

                    for (int i = start; i < end; i++)
                    {
                        destination.Add(i);
                    }
                }
            }
        }
    }
}
