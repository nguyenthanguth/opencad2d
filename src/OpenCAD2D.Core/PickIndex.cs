using System;
using System.Collections.Generic;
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
                changed |= handle != null && _handles.Add(handle);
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
                changed |= handle != null && _handles.Remove(handle);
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

            if (!_handles.Remove(handle))
            {
                _handles.Add(handle);
            }

            Raise();
        }

        /// <summary>Makes the selection exactly these entities.</summary>
        /// <param name="handles">The handles.</param>
        public void Set(IEnumerable<string> handles)
        {
            var next = new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);

            if (next.SetEquals(_handles))
            {
                return;
            }

            _handles.Clear();

            foreach (string handle in next)
            {
                _handles.Add(handle);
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
            Raise();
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
        private readonly DisplayList2 _list;

        // The items of each cell, ascending, one run after another: those of cell c from _cellStart[c] to _cellStart[c + 1].
        private readonly int[] _cellStart;
        private readonly int[] _cellItems;
        private readonly List<int> _large = new List<int>();

        // The lines without end, XLINE and RAY: looked at only where they pass through or near the box asked about.
        private readonly List<int> _rays = new List<int>();
        private readonly List<DisplayRay2> _rayItems = new List<DisplayRay2>();

        // The base point and the way of each, four numbers a line, so that most are passed by without reaching the item.
        private readonly double[] _rayLines;

        // An empty list of places, never added to.
        private static readonly List<int> NoPlaces = new List<int>();
        private readonly int _n;
        private readonly double _x0;
        private readonly double _y0;
        private readonly double _cellW;
        private readonly double _cellH;

        // The places of the items of each handle, made the first time a window or a highlight asks; looked up only, never enumerated.
        private Dictionary<string, List<int>> _byHandle;
        private RunsByHandle _runs;

        /// <summary>Indexes a display list.</summary>
        /// <param name="list">The list.</param>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public PickIndex(DisplayList2 list)
        {
            _list = list ?? throw new ArgumentNullException(nameof(list));
            DisplayBox bounds = list.Bounds;
            _n = Math.Max(1, Math.Min(512, (int)Math.Sqrt(Math.Max(1, list.Count))));
            _x0 = bounds.IsEmpty ? 0.0 : bounds.MinX;
            _y0 = bounds.IsEmpty ? 0.0 : bounds.MinY;
            _cellW = Math.Max(bounds.Width / _n, 1E-9);
            _cellH = Math.Max(bounds.Height / _n, 1E-9);
            _cellStart = new int[_n * _n + 1];

            // Counted first and then filled, so that the cells take one array between them and none grows as it fills.
            IReadOnlyList<DisplayItem2> items = list.Items;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (!Cells(items[i].Bounds, out int ix0, out int iy0, out int ix1, out int iy1))
                    {
                        if (pass == 0 && ix0 < 0)
                        {
                            if (items[i] is DisplayRay2 ray)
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
                        for (int ix = ix0; ix <= ix1; ix++)
                        {
                            int c = iy * _n + ix;

                            if (pass == 0)
                            {
                                _cellStart[c + 1]++;
                            }
                            else
                            {
                                _cellItems[_cellStart[c]++] = i;
                            }
                        }
                    }
                }

                if (pass == 0)
                {
                    for (int c = 0; c < _n * _n; c++)
                    {
                        _cellStart[c + 1] += _cellStart[c];
                    }

                    _cellItems = new int[_cellStart[_n * _n]];
                }
                else
                {
                    // Each start was moved on to the next cell's while filling: put back.
                    for (int c = _n * _n; c > 0; c--)
                    {
                        _cellStart[c] = _cellStart[c - 1];
                    }

                    _cellStart[0] = 0;
                }
            }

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

            foreach (int i in Candidates(box))
            {
                DisplayItem2 item = _list.Items[i];

                if (string.IsNullOrEmpty(item.Handle) || !item.Bounds.Inflate(tolerance).Contains(x, y))
                {
                    continue;
                }

                // Of a block clipped (XCLIP) only what is shown is picked.
                if (item.BlockClip != null && !item.BlockClip.Reaches(x, y, tolerance))
                {
                    continue;
                }

                double distance = item.DistanceTo(x, y);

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
                        int byOrder = ByDrawOrder ? Top(b).CompareTo(Top(a)) : First(a).CompareTo(First(b));
                        return byOrder != 0 ? byOrder : string.CompareOrdinal(a, b);
                    }
                );
            }

            return handles;
        }

        /// <summary>The place in the list of the last item an entity is drawn as: the higher, the nearer the top.</summary>
        private int Top(string handle)
        {
            RunsByHandle runs = _runs ?? (_runs = new RunsByHandle(_list));

            if (runs.IsWhole)
            {
                return runs.TryLastRun(handle, out int run) ? run : HiddenFrameRun(handle, last: true);
            }

            return ByHandle().TryGetValue(handle, out List<int> group) ? group[group.Count - 1] : -1;
        }

        /// <summary>The place in the list of the first item an entity is drawn as: the lower, the earlier it is drawn.</summary>
        private int First(string handle)
        {
            RunsByHandle runs = _runs ?? (_runs = new RunsByHandle(_list));

            if (runs.IsWhole)
            {
                return runs.TryFirstRun(handle, out int run) ? run : HiddenFrameRun(handle, last: false);
            }

            return ByHandle().TryGetValue(handle, out List<int> group) ? group[0] : -1;
        }

        private int HiddenFrameRun(string handle, bool last)
        {
            int count = _list.HiddenClipFrameCount;
            int found = -1;

            for (int f = 0; f < count; f++)
            {
                if (string.Equals(_list.HiddenClipFrameAt(f).Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    found = _list.HiddenClipFrameRun(f);

                    if (!last)
                    {
                        return found;
                    }
                }
            }

            return found;
        }

        /// <summary>Gets the entities drawn wholly inside a box, as a window selection takes them.</summary>
        /// <param name="box">The box.</param>
        /// <returns>The handles in the order of the drawing.</returns>
        public IReadOnlyList<string> Window(DisplayBox box)
        {
            var inside = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var spoiled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var handles = new List<string>();

            foreach (int i in Candidates(box))
            {
                string handle = _list.Items[i].Handle;

                if (!string.IsNullOrEmpty(handle))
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

                foreach (int i in PlacesOf(handle))
                {
                    DisplayItem2 item = _list.Items[i];

                    // A block clipped (XCLIP) is as big as what is shown of it: its items outside the boundary count for nothing.
                    if (item.BlockClip != null)
                    {
                        DisplayBox shown = item.VisibleBounds;

                        if (!shown.IsEmpty && !box.Contains(shown))
                        {
                            all = false;
                            break;
                        }

                        continue;
                    }

                    if (!item.IsInside(box))
                    {
                        all = false;
                        break;
                    }
                }

                if (all && hiddenFrames > 0)
                {
                    for (int f = 0; f < hiddenFrames; f++)
                    {
                        DisplayPolyline2 frame = _list.HiddenClipFrameAt(f);

                        if (!string.Equals(frame.Handle, handle, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (frame.BlockClip != null)
                        {
                            DisplayBox shown = frame.VisibleBounds;

                            if (!shown.IsEmpty && !box.Contains(shown))
                            {
                                all = false;
                                break;
                            }
                        }
                        else if (!frame.IsInside(box))
                        {
                            all = false;
                            break;
                        }
                    }
                }

                if (all)
                {
                    handles.Add(handle);
                }
                else
                {
                    spoiled.Add(handle);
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

            foreach (int i in Candidates(box))
            {
                DisplayItem2 item = _list.Items[i];

                if (
                    !string.IsNullOrEmpty(item.Handle)
                    && !found.Contains(item.Handle)
                    && item.Touches(box)
                    && (item.BlockClip == null || item.BlockClip.Meets(box))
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
                    && (frame.BlockClip == null || frame.BlockClip.Meets(box))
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

            foreach (int i in Candidates(box))
            {
                DisplayItem2 item = _list.Items[i];

                if (
                    !string.IsNullOrEmpty(item.Handle)
                    && item.Bounds.Intersects(box)
                    && (item.BlockClip == null || item.BlockClip.Meets(box))
                )
                {
                    indices.Add(i);
                }
            }

            if (_rays.Count > 0 && !box.IsEmpty)
            {
                var reach = new RayReach(box);

                foreach (int i in _rays)
                {
                    var ray = (DisplayRay2)_list.Items[i];

                    if (
                        !string.IsNullOrEmpty(ray.Handle)
                        && _list.InsertionPointsOf(ray.Handle).Count > 0
                        && ray.Bounds.Intersects(box)
                        && !reach.Meets(ray)
                    )
                    {
                        indices.Add(i);
                    }
                }
            }

            indices.Sort();
            var items = new List<DisplayItem2>(indices.Count);

            foreach (int i in indices)
            {
                items.Add(_list.Items[i]);
            }

            return items;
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

            if (box.Contains(_list.Bounds))
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Bounds.Intersects(box))
                    {
                        found.Add(i);
                    }
                }

                return found;
            }

            CellRange(box, out int ix0, out int iy0, out int ix1, out int iy1);

            if ((ix1 - ix0 + 1) * (iy1 - iy0 + 1) * 16 <= _n * _n)
            {
                // A view of a sixteenth of the grid or less: the items met, sorted and each kept once, rather than a flag for
                // every item of the list, which on a drawing of a million entities would be megabytes a frame.
                foreach (List<int> wide in new[] { _large, _rays })
                {
                    foreach (int i in wide)
                    {
                        if (items[i].Bounds.Intersects(box))
                        {
                            found.Add(i);
                        }
                    }
                }

                for (int iy = iy0; iy <= iy1; iy++)
                {
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        int c = iy * _n + ix;

                        for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
                        {
                            if (items[_cellItems[k]].Bounds.Intersects(box))
                            {
                                found.Add(_cellItems[k]);
                            }
                        }
                    }
                }

                SortUnique(found);
                return found;
            }

            var seen = new bool[items.Count];

            foreach (List<int> wide in new[] { _large, _rays })
            {
                foreach (int i in wide)
                {
                    if (!seen[i] && items[i].Bounds.Intersects(box))
                    {
                        seen[i] = true;
                        found.Add(i);
                    }
                }
            }

            for (int iy = iy0; iy <= iy1; iy++)
            {
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = iy * _n + ix;

                    for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
                    {
                        int i = _cellItems[k];

                        if (!seen[i] && items[i].Bounds.Intersects(box))
                        {
                            seen[i] = true;
                            found.Add(i);
                        }
                    }
                }
            }

            found.Sort();
            return found;
        }

        /// <summary>
        /// The places of the items that may lie in or near a box, each once, in no order: the large ones, the lines without end
        /// that pass through the box grown by its own size (<see cref="RayReach"/>), and those of the cells the box covers. A line
        /// without end that passes by further off is left out: no pick, snap or selection in the box can take it.
        /// </summary>
        private IEnumerable<int> Candidates(DisplayBox box)
        {
            var seen = new HashSet<int>();

            foreach (int i in _large)
            {
                if (seen.Add(i))
                {
                    yield return i;
                }
            }

            if (box.IsEmpty)
            {
                yield break;
            }

            foreach (int i in RaysMeeting(box))
            {
                yield return i;
            }

            CellRange(box, out int ix0, out int iy0, out int ix1, out int iy1);

            for (int iy = iy0; iy <= iy1; iy++)
            {
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    int c = iy * _n + ix;

                    for (int k = _cellStart[c]; k < _cellStart[c + 1]; k++)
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

        /// <summary>The places of the lines without end that pass through or near a box (<see cref="RayReach"/>), ascending; worked out in a plain loop, not in the iterator of <see cref="Candidates"/>.</summary>
        private List<int> RaysMeeting(DisplayBox box)
        {
            List<int> found = null;

            if (_rays.Count > 0 && !box.IsEmpty)
            {
                var reach = new RayReach(box);
                double[] lines = _rayLines;

                for (int k = 0, at = 0; at < lines.Length; k++, at += 4)
                {
                    if (
                        reach.PassesNear(lines[at], lines[at + 1], lines[at + 2], lines[at + 3])
                        && _rayItems[k].TryClip(reach.Box, out _, out _, out _, out _)
                    )
                    {
                        (found ?? (found = new List<int>())).Add(_rays[k]);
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
            ix0 = Clamp((int)Math.Floor((box.MinX - _x0) / _cellW));
            iy0 = Clamp((int)Math.Floor((box.MinY - _y0) / _cellH));
            ix1 = Clamp((int)Math.Floor((box.MaxX - _x0) / _cellW));
            iy1 = Clamp((int)Math.Floor((box.MaxY - _y0) / _cellH));
        }

        private int Clamp(int cell) =>
            cell < 0 ? 0
            : cell >= _n ? _n - 1
            : cell;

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
            private readonly IReadOnlyList<DisplayRun> _runs;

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
