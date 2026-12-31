using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What one space of a drawing, model space or a layout, is drawn as: its items in drawing order, the box that holds
    /// them, and the layers they sit on. It is made once from the entities and kept until one changes.
    /// </summary>
    public sealed partial class DisplayList2
    {
        private static readonly IReadOnlyList<GeoPoint2> NoPoints = Array.Empty<GeoPoint2>();

        // The items in an array of its own, so that a stretch of them is taken from an older list by one copy (see CopyRuns).
        private DisplayItem2[] _items;
        private int _count;
        private ItemView _view;

        // The insertion points by handle, for the snap Insertion: looked up only, never enumerated.
        private Dictionary<string, Insertions> _insertions;

        // Lazy per-INSERT block Z summary cache used by 3D object snaps. A list made whole starts with none; a patch of model
        // space takes on the summaries of the references the edit did not name (see DisplayBuilder.CarryBlockZ).
        internal Dictionary<string, object> BlockZCache;

        // Whether the table above is the older list's, which a patch leaves as it is until it has to change it.
        private bool _insertionsShared;

        // Whether an insertion point was kept since the last run closed: set by the entity drawn, read as its run is closed.
        private bool _runInserted;
        private DisplayBox _bounds = DisplayBox.Empty;

        // The entities of the space in the order they were drawn, each with its items and the layers it read, so that an edit
        // draws again only the entities it changed (see DisplayBuilder.Patch).
        private RunRecord[] _runs;
        private int _runCount;

        // What the runs read, by the number of the run, in the order of the runs: few runs read anything, and a run with
        // nothing to read keeps no room for it.
        private List<ReadEntry> _reads;

        // Clip frames of clipped references when XCLIPFRAME is 0: not drawn (outside Items), kept for PickIndex so
        // selection matches AutoCAD 2021 even when a clip hides all of a reference's geometry.
        private List<HiddenClipFrame> _hiddenClipFrames;

        // Extents-only boxes of entities that draw nothing (such as a hatch whose pattern places no line inside its loops):
        // kept off Items so PickIndex ignores them while Bounds (ZOOM Extents) and ZOOM Object still include them.
        private List<HiddenExtent> _hiddenExtents;
        private Dictionary<string, DisplayBox> _hiddenBoundsByHandle;

        // Sparse per-run Z bounds for finite entities whose Z is not identically 0; null on purely 2D drawings so
        // ZOOM Extents/All preserves 3D EXTMIN/EXTMAX Z in O(1) without per-ZOOM entity walks.
        private List<RunZ> _runZ;

        // Exact layer indices (>= 63) for runs that set OverflowLayerBit, sorted by Run. Null when the drawing has <= 63 layers.
        private List<OverflowLayerEntry> _overflowLayers;
        private RunList _runList;

        // How many runs belong to an entity with no handle, which a patch draws anew each time.
        private int _unnamedRuns;

        // Cached 3D bounds of visible finite entities on Off (non-frozen) layers for this display list, keyed by the
        // exact sorted Off and Frozen layer names so ZOOM Extents/All never re-walks the space while the list is unchanged.
        private OffLayerBoundsCache _offLayerBounds;

        private sealed class OffLayerBoundsCache
        {
            public readonly string Key;
            public readonly DisplayBox Bounds;
            public readonly bool HasZ;
            public readonly double MinZ;
            public readonly double MaxZ;

            public OffLayerBoundsCache(string key, DisplayBox bounds, bool hasZ, double minZ, double maxZ)
            {
                Key = key;
                Bounds = bounds;
                HasZ = hasZ;
                MinZ = minZ;
                MaxZ = maxZ;
            }
        }

        // The box of the items added, the older list's, and whether what a patch took from it and what it dropped leave the
        // older list's box as it was: see EndPatch.
        private DisplayBox _olderBounds;
        private bool _tracking;
        private bool _newApart = true;
        private bool _droppedInside = true;
        private bool _copiedWhole;

        // The items the runs close are in order and leave no gap between them: where they do not, a patch is made entity by entity.
        private int _tiledEnd;
        private bool _tiled = true;

        // Entities and nested blocks skipped before drawing because their local bounds missed the active XCLIP region.
        private int _preDrawCulled;

        // The bit of each layer the runs read, numbered as the layers were first met; looked up only, never enumerated.
        private readonly Dictionary<string, int> _layerBits;

        /// <summary>Makes an empty list.</summary>
        public DisplayList2()
            : this(null) { }

        /// <summary>Makes an empty list that numbers its layers as an older list of the same space did, so that it can be patched as that one could.</summary>
        internal DisplayList2(DisplayList2 older)
        {
            _layerBits =
                older == null
                    ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, int>(older._layerBits, StringComparer.OrdinalIgnoreCase);

            // Sized as the older list, which a patch mostly copies: grown by doubling, a list of 178 000 items and 100 000 runs
            // makes some 12 MB of arrays on the large object heap, and the collections they bring land in the patch.
            _items =
                older == null ? Array.Empty<DisplayItem2>() : new DisplayItem2[older._count + (older._count >> 4) + 16];
            // The insertion points of every entity of the older list, taken whole and not copied until a patch changes one (a
            // lookup and an insert for each of the 220 000 entities of a drawing of 1 000 000 that have a point took 55 ms of a
            // patch): those of an entity drawn again are taken out as the patch comes to it (DropInsertions), and put back as it
            // is drawn, in a copy of the table made then.
            _insertions =
                older == null
                    ? new Dictionary<string, Insertions>(StringComparer.OrdinalIgnoreCase)
                    : older._insertions;
            _insertionsShared = older != null;
            _runs =
                older == null ? Array.Empty<RunRecord>() : new RunRecord[older._runCount + (older._runCount >> 4) + 16];

            if (older != null)
            {
                _olderBounds = older._bounds;
                _tracking = true;
            }
        }

        /// <summary>Gets the items in the order they are drawn, the first at the back.</summary>
        public IReadOnlyList<DisplayItem2> Items => _view ?? (_view = new ItemView(this));

        /// <summary>
        /// Gets the box that holds every finite item, leaving out <see cref="DisplayRay2"/> (XLINE and RAY), as AutoCAD
        /// 2021's ZOOM Extents ignores infinite construction lines and rays.
        /// </summary>
        public DisplayBox Bounds => _bounds;

        /// <summary>
        /// Gets the box of the drawing's extents, as AutoCAD 2021 has EXTMIN and EXTMAX and plots Extents: <see cref="Bounds"/>,
        /// but with each text taken as <see cref="CadTextExtents"/> takes it, an SHX text by its strokes and a TrueType text
        /// by its letters and its font's cell in place of the display's guess of 0.6 of its height a letter. "AgWMWq jyf_|" of arial.ttf 10 high alone at (100, 100) is
        /// (99.98, 97.04) to (192.11, 112.65) here, and (100, 100) to (172, 110) in <see cref="Bounds"/>. Found once for
        /// the items the list holds.
        /// </summary>
        internal DisplayBox ExtentsBounds
        {
            get
            {
                // Nothing but a text is taken otherwise than in Bounds.
                if (!_hasText)
                {
                    return _bounds;
                }

                ExtentsCache cached = Volatile.Read(ref _extents);
                int hidden = HiddenExtentCount;

                if (cached != null && cached.Items == _count && cached.Hidden == hidden)
                {
                    return cached.Box;
                }

                DisplayBox box = DisplayBox.Empty;

                for (int i = 0; i < _count; i++)
                {
                    box = box.Union(CadTextExtents.Of(_items[i]));
                }

                for (int i = 0; i < hidden; i++)
                {
                    box = box.Union(_hiddenExtents[i].Bounds);
                }

                Volatile.Write(ref _extents, new ExtentsCache(_count, hidden, box));
                return box;
            }
        }

        private ExtentsCache _extents;

        // Whether a text may be among the items: set as one is added, and taken over with the runs a patch copies whole.
        private bool _hasText;

        private sealed class ExtentsCache
        {
            public readonly int Items;
            public readonly int Hidden;
            public readonly DisplayBox Box;

            public ExtentsCache(int items, int hidden, DisplayBox box)
            {
                Items = items;
                Hidden = hidden;
                Box = box;
            }
        }

        /// <summary>Gets the number of items.</summary>
        public int Count => _count;

        /// <summary>Whether any run in this list belongs to an entity with no handle.</summary>
        internal bool HasUnnamedRuns => _unnamedRuns > 0;

        /// <summary>Gets the cached Off-layer bounds and Z range if computed for exact layer-state <paramref name="key"/>.</summary>
        internal bool TryGetOffLayerBounds(
            string key,
            out DisplayBox bounds,
            out bool hasZ,
            out double minZ,
            out double maxZ
        )
        {
            OffLayerBoundsCache cached = Volatile.Read(ref _offLayerBounds);

            if (cached != null && string.Equals(cached.Key, key, StringComparison.Ordinal))
            {
                bounds = cached.Bounds;
                hasZ = cached.HasZ;
                minZ = cached.MinZ;
                maxZ = cached.MaxZ;
                return true;
            }

            bounds = DisplayBox.Empty;
            hasZ = false;
            minZ = 0.0;
            maxZ = 0.0;
            return false;
        }

        /// <summary>Caches the Off-layer bounds and Z range for exact layer-state <paramref name="key"/> on this display list.</summary>
        internal void SetOffLayerBounds(string key, DisplayBox bounds, bool hasZ, double minZ, double maxZ) =>
            Volatile.Write(ref _offLayerBounds, new OffLayerBoundsCache(key, bounds, hasZ, minZ, maxZ));

        /// <summary>Records the non-zero Z range for the entity run currently being closed.</summary>
        internal void AddRunZ(string handle, double minZ, double maxZ) =>
            EnsureRunZ().Add(new RunZ(_runCount, handle ?? string.Empty, minZ, maxZ));

        /// <summary>Gets the Z range of all finite items in this display list; false when the list holds no finite bounds.</summary>
        internal bool TryGetZRange(out double minZ, out double maxZ)
        {
            if (_bounds.IsEmpty)
            {
                minZ = 0.0;
                maxZ = 0.0;
                return false;
            }

            if (_runZ == null || _runZ.Count == 0)
            {
                minZ = 0.0;
                maxZ = 0.0;
                return true;
            }

            minZ = double.PositiveInfinity;
            maxZ = double.NegativeInfinity;

            for (int i = 0; i < _runZ.Count; i++)
            {
                RunZ entry = _runZ[i];

                if (entry.MinZ < minZ)
                {
                    minZ = entry.MinZ;
                }

                if (entry.MaxZ > maxZ)
                {
                    maxZ = entry.MaxZ;
                }
            }

            if (HasFiniteZeroZRun())
            {
                if (0.0 < minZ)
                {
                    minZ = 0.0;
                }

                if (0.0 > maxZ)
                {
                    maxZ = 0.0;
                }
            }

            return true;
        }

        private bool HasFiniteZeroZRun()
        {
            int zIdx = 0;
            int zCount = _runZ.Count;

            for (int r = 0; r < _runCount; r++)
            {
                while (zIdx < zCount && _runZ[zIdx].Run < r)
                {
                    zIdx++;
                }

                if (zIdx < zCount && _runZ[zIdx].Run == r)
                {
                    continue;
                }

                RunRecord rec = _runs[r];

                if (rec.Count > 0)
                {
                    int end = rec.Start + rec.Count;

                    for (int k = rec.Start; k < end; k++)
                    {
                        if (!(_items[k] is DisplayRay2))
                        {
                            return true;
                        }
                    }
                }
            }

            if (_hiddenExtents != null)
            {
                for (int e = 0; e < _hiddenExtents.Count; e++)
                {
                    int run = _hiddenExtents[e].Run;
                    int pos = FirstRunZ(run);

                    if (pos >= _runZ.Count || _runZ[pos].Run != run)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Gets the number of entities and nested blocks skipped before drawing by XCLIP pre-draw culling, counted by
        /// one build of this list (a list patched from an older one counts only what the patch drew again).</summary>
        internal int PreDrawCulledCount => _preDrawCulled;

        /// <summary>Records an entity or nested block skipped before drawing by XCLIP pre-draw culling.</summary>
        internal void NotePreDrawCulled() => _preDrawCulled++;

        /// <summary>Adds an item at the front.</summary>
        /// <param name="item">The item.</param>
        public void Add(DisplayItem2 item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (_capture != null)
            {
                _capture.Add(item);
                return;
            }

            DisplayClipRegion clip = item.BlockClip ?? _clip;

            if (clip != null)
            {
                if (!clip.Meets(item.Bounds))
                {
                    return;
                }

                if (item.BlockClip == null)
                {
                    item.BlockClip = clip;
                }
            }

            if (_count == _items.Length)
            {
                GrowItems(_count + 1);
            }

            _items[_count++] = item;
            _hasText |= item is DisplayText2;
            DisplayBox box = BoxOf(item);
            _bounds = _bounds.Union(box);

            if (_tracking)
            {
                _newApart = _newApart && ApartFrom(box, _olderBounds);
            }
        }

        // Where the items added are put instead of the list while an entity's items are being collected, to be given their dashes
        // before they are added: null at any other time.
        private List<DisplayItem2> _capture;

        /// <summary>Starts keeping the items added from now on in <paramref name="into"/> instead of the list (no clip, no box), until <see cref="EndCapture"/>.</summary>
        /// <param name="into">The list the items are kept in.</param>
        internal void BeginCapture(List<DisplayItem2> into) => _capture = into;

        /// <summary>Puts the list back to taking the items added.</summary>
        internal void EndCapture() => _capture = null;

        /// <summary>The box an item adds to the list's: its visible bounds, or empty for an infinite ray or xline.</summary>
        private static DisplayBox BoxOf(DisplayItem2 item) =>
            item is DisplayRay2 ? DisplayBox.Empty : item.VisibleBounds;

        private void GrowItems(int least)
        {
            int size = Math.Max(Math.Max(4, _items.Length * 2), least);
            Array.Resize(ref _items, size);
        }

        // The region every item added is given while a clipped block reference is being drawn; null at any other time.
        private DisplayClipRegion _clip;

        /// <summary>
        /// Starts clipping the items added from now on to a ring, within the clip already in force, until <see cref="PopClip"/>:
        /// the items of a clipped block reference are drawn between the two.
        /// </summary>
        internal DisplayClipRegion PushClip(DisplayClip2 outline)
        {
            DisplayClipRegion before = _clip;
            _clip = new DisplayClipRegion(outline, before);
            return before;
        }

        /// <summary>Pushes a pre-built clip region directly onto the list until <see cref="PopClip"/>.</summary>
        internal DisplayClipRegion PushClipRegion(DisplayClipRegion region)
        {
            DisplayClipRegion before = _clip;
            _clip = region;
            return before;
        }

        /// <summary>Gets the clip region currently pushed onto the list, or null when unclipped.</summary>
        internal DisplayClipRegion CurrentClip => _clip;

        /// <summary>Ends the clip <see cref="PushClip"/> started, back to the one it returned.</summary>
        internal void PopClip(DisplayClipRegion before) => _clip = before;

        /// <summary>
        /// Keeps the clip boundary frame of a clipped reference when XCLIPFRAME is 0 so <see cref="PickIndex"/> can still
        /// select the reference by its boundary as AutoCAD 2021 does without drawing the frame.
        /// </summary>
        internal void AddHiddenClipFrame(DisplayPolyline2 frame)
        {
            if (frame == null)
            {
                return;
            }

            DisplayClipRegion clip = frame.BlockClip ?? _clip;

            if (clip != null)
            {
                if (!clip.Meets(frame.Bounds))
                {
                    return;
                }

                if (frame.BlockClip == null)
                {
                    frame.BlockClip = clip;
                }
            }

            EnsureHiddenClipFrames().Add(new HiddenClipFrame(_runCount, frame));
        }

        /// <summary>How many hidden clip frames (XCLIPFRAME 0) the list holds for picking.</summary>
        internal int HiddenClipFrameCount => _hiddenClipFrames == null ? 0 : _hiddenClipFrames.Count;

        /// <summary>The hidden clip frame at <paramref name="index"/>.</summary>
        internal DisplayPolyline2 HiddenClipFrameAt(int index) => _hiddenClipFrames[index].Frame;

        /// <summary>The run index of the hidden clip frame at <paramref name="index"/>.</summary>
        internal int HiddenClipFrameRun(int index) => _hiddenClipFrames[index].Run;

        /// <summary>
        /// Keeps the bounds of an entity that draws nothing (such as a hatch whose pattern puts no line inside its loops)
        /// so <see cref="Bounds"/> (ZOOM Extents) and ZOOM Object include it without adding a pickable item.
        /// </summary>
        internal void AddHiddenBounds(string handle, DisplayBox box)
        {
            if (box.IsEmpty)
            {
                return;
            }

            DisplayClipRegion clip = _clip;

            if (clip != null)
            {
                if (!clip.Meets(box))
                {
                    return;
                }

                DisplayBox c = clip.Bounds;
                box = new DisplayBox(
                    Math.Max(box.MinX, c.MinX),
                    Math.Max(box.MinY, c.MinY),
                    Math.Min(box.MaxX, c.MaxX),
                    Math.Min(box.MaxY, c.MaxY)
                );
            }

            EnsureHiddenExtents().Add(new HiddenExtent(_runCount, handle, box));
            _hiddenBoundsByHandle = null;
            _bounds = _bounds.Union(box);

            if (_tracking)
            {
                _newApart = _newApart && ApartFrom(box, _olderBounds);
            }
        }

        /// <summary>How many extents-only boxes (entities that draw nothing) the list holds.</summary>
        internal int HiddenExtentCount => _hiddenExtents == null ? 0 : _hiddenExtents.Count;

        /// <summary>The first item of the run the extents-only box at <paramref name="index"/> was recorded in, or the item count where the run was not closed.</summary>
        internal int HiddenExtentStart(int index)
        {
            int run = _hiddenExtents[index].Run;
            return run < _runCount ? _runs[run].Start : _count;
        }

        /// <summary>The handle of the extents-only box at <paramref name="index"/>.</summary>
        internal string HiddenExtentHandle(int index) => _hiddenExtents[index].Handle;

        /// <summary>The extents-only box at <paramref name="index"/>.</summary>
        internal DisplayBox HiddenExtentBox(int index) => _hiddenExtents[index].Bounds;

        /// <summary>The union of any hidden-extents boxes recorded for <paramref name="handle"/>, or <see cref="DisplayBox.Empty"/>.</summary>
        internal DisplayBox HiddenBoundsOf(string handle)
        {
            if (_hiddenExtents == null || string.IsNullOrEmpty(handle))
            {
                return DisplayBox.Empty;
            }

            if (_hiddenExtents.Count > 16)
            {
                Dictionary<string, DisplayBox> map = Volatile.Read(ref _hiddenBoundsByHandle);

                if (map == null)
                {
                    map = new Dictionary<string, DisplayBox>(_hiddenExtents.Count, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < _hiddenExtents.Count; i++)
                    {
                        HiddenExtent entry = _hiddenExtents[i];

                        if (string.IsNullOrEmpty(entry.Handle))
                        {
                            continue;
                        }

                        map[entry.Handle] = map.TryGetValue(entry.Handle, out DisplayBox existing)
                            ? existing.Union(entry.Bounds)
                            : entry.Bounds;
                    }

                    Volatile.Write(ref _hiddenBoundsByHandle, map);
                }

                return map.TryGetValue(handle, out DisplayBox found) ? found : DisplayBox.Empty;
            }

            DisplayBox box = DisplayBox.Empty;

            for (int i = 0; i < _hiddenExtents.Count; i++)
            {
                if (string.Equals(_hiddenExtents[i].Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    box = box.Union(_hiddenExtents[i].Bounds);
                }
            }

            return box;
        }

        /// <summary>
        /// The insertion points of an entity, as the snap Insertion takes them: of an INSERT its insertion point and those of
        /// its attributes shown, of a TEXT or an MTEXT the point it is placed by; empty for any other entity. In drawing units,
        /// in the order they were drawn.
        /// </summary>
        internal IReadOnlyList<GeoPoint2> InsertionPointsOf(string handle) =>
            handle != null && _insertions.TryGetValue(handle, out Insertions found) ? found.ToList() : NoPoints;

        /// <summary>Keeps an insertion point of an entity.</summary>
        internal void AddInsertionPoint(string handle, double x, double y)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return;
            }

            _runInserted = true;
            var point = new GeoPoint2(x, y);
            OwnInsertions();

            if (!_insertions.TryGetValue(handle, out Insertions found))
            {
                _insertions[handle] = new Insertions { First = point };
                return;
            }

            if (found.More == null)
            {
                found.More = new List<GeoPoint2>(1);
                _insertions[handle] = found;
            }

            found.More.Add(point);
        }

        /// <summary>
        /// The insertion points of one entity: nearly every entity that has any has one, kept in the entry itself, and the rest,
        /// of an INSERT with attributes, in a list made then. A list of one in an array of one took 72 bytes more than the
        /// 16 the point takes.
        /// </summary>
        private struct Insertions
        {
            public GeoPoint2 First;
            public List<GeoPoint2> More;

            public IReadOnlyList<GeoPoint2> ToList()
            {
                var points = new GeoPoint2[More == null ? 1 : 1 + More.Count];
                points[0] = First;
                More?.CopyTo(points, 1);
                return points;
            }
        }

        private const int MaxReserveRuns = 0x7FFFFFC7;
        private const int MaxReserveItems = 16 * 1024 * 1024;
        private const int MaxReservePoints = 4 * 1024 * 1024;

        /// <summary>
        /// Makes room ahead, in a list made whole of <paramref name="entities"/> entities, for what the entities drawn so far
        /// show it will hold: a run for each entity, the items and the insertion points in the proportion of those drawn. Grown by
        /// doubling, the arrays of runs and items and the table of points of a drawing of 1 000 000 entities were made over
        /// twenty times, some 70 MB of arrays that the collector took in its collections, which land in the build. A list that
        /// holds more than the room made is grown as before; one that holds less is cut to size by <see cref="TrimExcess"/>.
        /// </summary>
        internal void Reserve(int entities)
        {
            int done = _runCount;

            if (done == 0 || entities <= done)
            {
                return;
            }

            int runTarget = Math.Min(entities, MaxReserveRuns);

            if (_runs.Length < runTarget)
            {
                Array.Resize(ref _runs, runTarget);
            }

            long items = (long)_count * entities / done;
            items += items / 10 + 16;

            if (items > MaxReserveItems)
            {
                items = MaxReserveItems;
            }

            if (items > _items.Length)
            {
                Array.Resize(ref _items, (int)items);
            }

            long points = (long)_insertions.Count * entities / done;
            points += points / 10 + 16;

            if (points > MaxReservePoints)
            {
                points = MaxReservePoints;
            }

            if (!_insertionsShared && points > _insertionsRoom)
            {
                var table = new Dictionary<string, Insertions>((int)points, StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<string, Insertions> pair in _insertions)
                {
                    table.Add(pair.Key, pair.Value);
                }

                _insertions = table;
                _insertionsRoom = (int)points;
            }
        }

        // The room Reserve made in the table of insertion points; nought where it made none.
        private int _insertionsRoom;

        /// <summary>Gives back the room the lists of items and runs made by doubling left empty; a list that is full to 9 tenths is left as it is.</summary>
        internal void TrimExcess()
        {
            // A list full to 9 tenths is left as it is, as List.TrimExcess leaves one.
            if (_count < _items.Length * 0.9)
            {
                Array.Resize(ref _items, _count);
            }

            if (_runCount < _runs.Length * 0.9)
            {
                Array.Resize(ref _runs, _runCount);
            }

            _reads?.TrimExcess();
            _splices?.TrimExcess();
            _hiddenClipFrames?.TrimExcess();
            _hiddenExtents?.TrimExcess();
            _runZ?.TrimExcess();

            // The entries of a dictionary grown by doubling: up to 4 tenths of them empty, at 48 bytes. One made with room for
            // what it holds, to within a tenth, is left as it is.
            if (_insertionsRoom == 0 || _insertions.Count < _insertionsRoom * 0.9)
            {
                _insertions = new Dictionary<string, Insertions>(_insertions, StringComparer.OrdinalIgnoreCase);
                _insertionsRoom = 0;
            }
        }

        /// <summary>Gets the entities of the space in the order they were drawn, each with its place in <see cref="Items"/> and the layers it read.</summary>
        internal IReadOnlyList<DisplayRun> Runs => _runList ?? (_runList = new RunList(this));

        /// <summary>Gets or sets the height of the view the points of a relative size were sized by when the list was made.</summary>
        internal double PointViewHeight { get; set; }

        private WeakReference<object> _sourceSpace;

        /// <summary>
        /// Gets or sets the list of entities of the space the runs were drawn from, one run for each, in their order, and its
        /// version then (<see cref="DxfSpace.Version"/>): where the space is the same and its version is, the runs and the
        /// entities still stand in the same places, whatever the entities say. Null where the runs were not drawn so.
        /// Held weakly so a retained display list never pins a closed database in memory.
        /// </summary>
        internal object SourceSpace
        {
            get => _sourceSpace != null && _sourceSpace.TryGetTarget(out object target) ? target : null;
            set => _sourceSpace = value == null ? null : new WeakReference<object>(value);
        }

        /// <summary>Gets or sets the version of <see cref="SourceSpace"/> when the runs were drawn.</summary>
        internal int SourceVersion { get; set; }

        /// <summary>
        /// Gets or sets the draw order table the runs stand in the order of, as it was when they were drawn; null where they stand
        /// in the order of the space's records. Where it is not null the runs are no longer at the places of the entities in the
        /// space (see <see cref="SourceSpace"/>), but each entity is found by its handle.
        /// </summary>
        internal DrawOrderStamp DrawOrder { get; set; }

        /// <summary>Gets or sets whether the list was patched from an older one by finding the entities drawn again by their places, without a walk of the entities.</summary>
        internal bool PatchedInPlace { get; set; }

        /// <summary>Gets or sets the folder the fonts were first looked for in when the list was made; null for none.</summary>
        internal string FontFolder { get; set; }

        /// <summary>Gets or sets the annotation scale annotative objects were drawn at when the list was made, with ANNOALLVISIBLE; null for none.</summary>
        internal string AnnotationKey { get; set; }

        /// <summary>The layers frozen in the sheet viewport when the paper's list was built; null for none.</summary>
        internal HashSet<string> SheetFrozen { get; set; }

        /// <summary>Gets or sets how the layers the sheet's own viewport overrides looked when the list was made; null for none.</summary>
        internal string SheetLooksKey { get; set; }

        /// <summary>Gets or sets the model-space linetype scale factor (1 / CANNOSCALEVALUE when MSLTSCALE is on, else 1) baked into this list's dashes.</summary>
        internal double ModelSpaceLinetypeScale { get; set; } = 1.0;

        /// <summary>
        /// Gets or sets, for a list of words set again for a viewport (<see cref="LinetypeTextsAt"/>), the place in the list they
        /// were set from of the item each word belongs to, in ascending order: a word is drawn right after that item, so that what
        /// is drawn later, a wipeout among it, covers it. Null for any other list.
        /// </summary>
        internal List<int> WordsAfter { get; set; }

        /// <summary>The most factors whose words of the complex linetypes <see cref="LinetypeTextsAt"/> keeps for a list.</summary>
        internal const int MostLinetypeTextFactors = 4;

        // The words of the complex linetypes set for a viewport that makes the patterns so many times as long (the bits of the factor),
        // made when the first viewport of the factor is drawn: a list does not change once it is made. A factor with no words has null.
        // The last factors asked for are kept (the least recent goes first): a viewport zoomed with the mouse wheel asks for one
        // each time its scale changes.
        private List<KeyValuePair<long, DisplayList2>> _linetypeTexts;

        /// <summary>
        /// The words of the complex linetypes of the list set for a viewport that makes the patterns <paramref name="factor"/> times
        /// as long (<see cref="DisplayBuilder"/> sets them), made once for each of the last <see cref="MostLinetypeTextFactors"/>
        /// factors. Null where the list has no such words.
        /// </summary>
        /// <param name="factor">What the patterns are multiplied by in the viewport.</param>
        /// <param name="make">Sets the words, called when the factor has none kept.</param>
        internal DisplayList2 LinetypeTextsAt(double factor, Func<DisplayList2> make)
        {
            long key = BitConverter.DoubleToInt64Bits(factor);

            lock (this)
            {
                _linetypeTexts = _linetypeTexts ?? new List<KeyValuePair<long, DisplayList2>>();

                for (int i = 0; i < _linetypeTexts.Count; i++)
                {
                    if (_linetypeTexts[i].Key == key)
                    {
                        KeyValuePair<long, DisplayList2> found = _linetypeTexts[i];
                        _linetypeTexts.RemoveAt(i);
                        _linetypeTexts.Add(found);
                        return found.Value;
                    }
                }

                DisplayList2 texts = make();

                if (_linetypeTexts.Count >= MostLinetypeTextFactors)
                {
                    _linetypeTexts.RemoveAt(0);
                }

                _linetypeTexts.Add(new KeyValuePair<long, DisplayList2>(key, texts));
                return texts;
            }
        }

        /// <summary>Gets or sets whether an annotative object was met when the list was made, which a viewport of another scale draws model space again for.</summary>
        internal bool AnnotativeSeen { get; set; }

        /// <summary>Gets or sets whether an annotative object with Match orientation to layout (<c>AcadAnnoPO</c>) was met when the list was made, which a twisted viewport draws model space again for.</summary>
        internal bool PaperOrientationSeen { get; set; }

        /// <summary>The bit shared in <see cref="RunRecord.Layers"/> by every layer at index 63 or above.</summary>
        internal const ulong OverflowLayerBit = 1UL << 63;

        /// <summary>The sequential index assigned to a layer in this list (0..62 map to their own bits, >= 63 share <see cref="OverflowLayerBit"/> with exact indices kept in <see cref="_overflowLayers"/>).</summary>
        internal int LayerIndex(string layer)
        {
            string key = layer ?? string.Empty;

            if (!_layerBits.TryGetValue(key, out int bit))
            {
                bit = _layerBits.Count;
                _layerBits[key] = bit;
            }

            return bit;
        }

        /// <summary>The mask of the bits of some layers; nought where no run read any of them.</summary>
        internal ulong LayerMask(IEnumerable<string> layers)
        {
            ulong mask = 0;

            foreach (string layer in layers)
            {
                if (_layerBits.TryGetValue(layer ?? string.Empty, out int bit))
                {
                    mask |= 1UL << Math.Min(bit, 63);
                }
            }

            return mask;
        }

        /// <summary>Exact membership flags for layers at index 63 or above (indexed by <c>layerIndex - 63</c>), or null if none of <paramref name="layers"/> overflows bit 63.</summary>
        internal bool[] OverflowLayerSet(IEnumerable<string> layers)
        {
            if (layers == null || _layerBits.Count <= 63)
            {
                return null;
            }

            bool[] set = null;

            foreach (string layer in layers)
            {
                if (_layerBits.TryGetValue(layer ?? string.Empty, out int bit) && bit >= 63)
                {
                    set = set ?? new bool[_layerBits.Count - 63];
                    set[bit - 63] = true;
                }
            }

            return set;
        }

        /// <summary>Exact membership flags among <paramref name="among"/> for overflow layers (&gt;= 63) that satisfy <paramref name="holds"/>, or null if none do.</summary>
        internal bool[] OverflowLayerSetWhere(Func<string, bool> holds, bool[] among)
        {
            if (among == null || _layerBits.Count <= 63)
            {
                return null;
            }

            bool[] result = null;

            foreach (KeyValuePair<string, int> pair in _layerBits)
            {
                int idx = pair.Value - 63;

                if (idx < 0 || idx >= among.Length || !among[idx])
                {
                    continue;
                }

                if (holds(pair.Key))
                {
                    result = result ?? new bool[among.Length];
                    result[idx] = true;
                }
            }

            return result;
        }

        /// <summary>
        /// The bits among <paramref name="among"/> whose layers all satisfy a test: a bit that stands for one layer where the
        /// layer does, and the last, which the layers beyond the 63rd share, only where every one of them does.
        /// </summary>
        internal ulong LayerMaskWhere(Func<string, bool> holds, ulong among)
        {
            ulong yes = 0,
                no = 0;

            foreach (KeyValuePair<string, int> pair in _layerBits)
            {
                ulong bit = 1UL << Math.Min(pair.Value, 63);

                if ((bit & among) == 0)
                {
                    continue;
                }

                if (holds(pair.Key))
                {
                    yes |= bit;
                }
                else
                {
                    no |= bit;
                }
            }

            return yes & ~no;
        }

        /// <summary>Closes the run of an entity drawn: the items added since <paramref name="start"/>, the layers it read, and the other entities and anonymous blocks it read (null for none), the first <paramref name="ownReads"/> drawn directly at depth 0.</summary>
        internal void AddRun(
            string handle,
            int start,
            ulong layers,
            string[] reads,
            int ownReads = 0,
            int overflowSingle = -1,
            int[] overflowMany = null
        ) =>
            AddRecord(
                handle,
                start,
                _count - start,
                layers,
                reads,
                ownReads,
                _runInserted,
                overflowSingle,
                overflowMany
            );

        /// <summary>
        /// Takes the run of an entity from an older list of the same space as it was drawn there: its items and its layers; its
        /// insertion points came with the list's own (see <see cref="DisplayList2(DisplayList2)"/>).
        /// </summary>
        internal void CopyRun(DisplayList2 from, DisplayRun run)
        {
            int start = _count;
            int end = run.Start + run.Count;

            for (int i = run.Start; i < end; i++)
            {
                Add(from._items[i]);
            }

            if (from._hiddenClipFrames != null && !string.IsNullOrEmpty(run.Handle))
            {
                for (int e = 0; e < from._hiddenClipFrames.Count; e++)
                {
                    DisplayPolyline2 frame = from._hiddenClipFrames[e].Frame;

                    if (string.Equals(frame.Handle, run.Handle, StringComparison.OrdinalIgnoreCase))
                    {
                        EnsureHiddenClipFrames()
                            .Add(new HiddenClipFrame(_runCount, frame, from._hiddenClipFrames[e].Chain));
                    }
                }
            }

            if (from._hiddenExtents != null && !string.IsNullOrEmpty(run.Handle))
            {
                for (int e = 0; e < from._hiddenExtents.Count; e++)
                {
                    HiddenExtent entry = from._hiddenExtents[e];

                    if (string.Equals(entry.Handle, run.Handle, StringComparison.OrdinalIgnoreCase))
                    {
                        EnsureHiddenExtents().Add(new HiddenExtent(_runCount, entry.Handle, entry.Bounds, entry.Chain));
                        _bounds = _bounds.Union(entry.Bounds);

                        if (_tracking)
                        {
                            _newApart = _newApart && ApartFrom(entry.Bounds, _olderBounds);
                        }
                    }
                }
            }

            if (from._runZ != null && !string.IsNullOrEmpty(run.Handle))
            {
                for (int e = 0; e < from._runZ.Count; e++)
                {
                    RunZ entry = from._runZ[e];

                    if (string.Equals(entry.Handle, run.Handle, StringComparison.OrdinalIgnoreCase))
                    {
                        EnsureRunZ().Add(new RunZ(_runCount, entry.Handle, entry.MinZ, entry.MaxZ));
                    }
                }
            }

            AddRecord(run.Handle, start, run.Count, run.Layers, run.Reads, run.OwnReads, run.Inserted);
        }

        /// <summary>
        /// Takes a stretch of runs, the first <paramref name="count"/> from <paramref name="first"/>, from an older list of the
        /// same space as they were drawn there: their items by one copy and their records moved to where the items now stand, with
        /// what they read. The box of the list is not grown by them: <see cref="EndPatch"/> finds it once the patch is made.
        /// </summary>
        internal void CopyRuns(DisplayList2 from, int first, int count)
        {
            if (count <= 0)
            {
                return;
            }

            int last = first + count - 1;
            int start = from._runs[first].Start;
            int items = from._runs[last].Start + from._runs[last].Count - start;

            if (_count + items > _items.Length)
            {
                GrowItems(_count + items);
            }

            if (_runCount + count > _runs.Length)
            {
                Array.Resize(ref _runs, Math.Max(Math.Max(4, _runs.Length * 2), _runCount + count));
            }

            Array.Copy(from._items, start, _items, _count, items);
            _hasText |= from._hasText;
            int shift = _count - start;

            if (shift == 0)
            {
                Array.Copy(from._runs, first, _runs, _runCount, count);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    _runs[_runCount + i] = new RunRecord(from._runs[first + i], shift);
                }
            }

            if (from._reads != null)
            {
                for (int e = from.FirstRead(first); e < from._reads.Count && from._reads[e].Run <= last; e++)
                {
                    ReadEntry entry = from._reads[e];
                    EnsureReads().Add(new ReadEntry(_runCount + entry.Run - first, entry.Reads, entry.OwnCount));
                }
            }

            if (from._hiddenClipFrames != null)
            {
                for (
                    int e = from.FirstHiddenClipFrame(first);
                    e < from._hiddenClipFrames.Count && from._hiddenClipFrames[e].Run <= last;
                    e++
                )
                {
                    HiddenClipFrame entry = from._hiddenClipFrames[e];
                    EnsureHiddenClipFrames()
                        .Add(new HiddenClipFrame(_runCount + entry.Run - first, entry.Frame, entry.Chain));
                }
            }

            if (from._hiddenExtents != null)
            {
                for (
                    int e = from.FirstHiddenExtent(first);
                    e < from._hiddenExtents.Count && from._hiddenExtents[e].Run <= last;
                    e++
                )
                {
                    HiddenExtent entry = from._hiddenExtents[e];
                    EnsureHiddenExtents()
                        .Add(new HiddenExtent(_runCount + entry.Run - first, entry.Handle, entry.Bounds, entry.Chain));
                }

                _hiddenBoundsByHandle = null;
            }

            if (from._runZ != null)
            {
                for (int e = from.FirstRunZ(first); e < from._runZ.Count && from._runZ[e].Run <= last; e++)
                {
                    RunZ entry = from._runZ[e];
                    EnsureRunZ().Add(new RunZ(_runCount + entry.Run - first, entry.Handle, entry.MinZ, entry.MaxZ));
                }
            }

            if (from._overflowLayers != null)
            {
                for (
                    int e = from.FirstOverflowLayer(first);
                    e < from._overflowLayers.Count && from._overflowLayers[e].Run <= last;
                    e++
                )
                {
                    OverflowLayerEntry entry = from._overflowLayers[e];
                    EnsureOverflowLayers()
                        .Add(
                            new OverflowLayerEntry(_runCount + entry.Run - first, entry.SingleLayer, entry.ManyLayers)
                        );
                }
            }

            // Where the older list has no run without a handle, none of these has one: its handles are not read.
            if (from._unnamedRuns != 0)
            {
                for (int i = 0; i < count; i++)
                {
                    if (string.IsNullOrEmpty(_runs[_runCount + i].Handle))
                    {
                        _unnamedRuns++;
                    }
                }
            }

            CopySplices(from, first, last, 0, null);
            Track(_count, items);
            _count += items;
            _runCount += count;
            _copiedWhole = true;
        }

        /// <summary>
        /// Takes a stretch of runs as <see cref="CopyRuns"/> does, but for each that read one layer of <paramref name="hiding"/>
        /// and no other: the layer is off, so the entity draws nothing now, and its run is taken as an empty run of the same
        /// layer that reads nothing else, its insertion points dropped, as drawing the entity again would leave it. One pass
        /// over the records, the items of each run kept moved by a copy of their own; of more than 131 072 runs, in pieces on up
        /// to eight threads (each finds where its items go from the count of those kept before it), the insertion points of the
        /// runs dropped taken out one thread after them, in the order of the runs.
        /// </summary>
        internal void CopyRunsHiding(
            DisplayList2 from,
            int first,
            int count,
            ulong hiding,
            bool[] overflowHidden = null
        )
        {
            if (hiding == 0 && overflowHidden == null)
            {
                CopyRuns(from, first, count);
                return;
            }

            if (count <= 0)
            {
                return;
            }

            int end = first + count;
            int last = end - 1;
            int start = from._runs[first].Start;
            int items = from._runs[last].Start + from._runs[last].Count - start;

            if (_count + items > _items.Length)
            {
                GrowItems(_count + items);
            }

            if (_runCount + count > _runs.Length)
            {
                Array.Resize(ref _runs, Math.Max(Math.Max(4, _runs.Length * 2), _runCount + count));
            }

            int at = _count;
            int run = _runCount;
            RunRecord[] fromRuns = from._runs;
            _hasText |= from._hasText;
            bool unnamed = from._unnamedRuns != 0;

            if (count <= MostRunsOnOneThread)
            {
                at = CopyHiding(from, first, end, hiding, overflowHidden, at, run, true);
            }
            else
            {
                int parts = Math.Min(Environment.ProcessorCount, 8);
                int piece = (count + parts - 1) / parts;
                var kept = new int[parts];
                var inserted = new List<int>[parts];
                var firstDropped = new List<int>[parts];

                // The items each piece keeps, so that the next knows where its own go; and the runs it drops that kept an insertion
                // point, and the first of those it drops, which are all the box of the list is told of.
                System.Threading.Tasks.Parallel.For(0, parts, part =>
                {
                    int from0 = first + Math.Min(part * piece, count);
                    int to0 = first + Math.Min((part + 1) * piece, count);
                    int n = 0;
                    var points = new List<int>();
                    var firsts = new List<int>();
                    List<OverflowLayerEntry> ovList = overflowHidden != null ? from._overflowLayers : null;
                    int ovIdx = ovList != null ? FirstForRun(ovList, from0) : 0;

                    for (int i = from0; i < to0; i++)
                    {
                        RunRecord record = fromRuns[i];
                        ulong read = record.Layers;

                        if (IsHiddenSingleRun(read, hiding, i, ovList, ref ovIdx, overflowHidden))
                        {
                            if (record.Inserted)
                            {
                                points.Add(i);
                            }

                            if (firsts.Count <= MostDropped)
                            {
                                firsts.Add(i);
                            }
                        }
                        else
                        {
                            n += record.Count;
                        }
                    }

                    kept[part] = n;
                    inserted[part] = points;
                    firstDropped[part] = firsts;
                });

                var places = new int[parts];

                for (int part = 0; part < parts; part++)
                {
                    places[part] = at;
                    at += kept[part];
                }

                // The points of the runs dropped are taken out of the table, which is copied for it, while the records and items are
                // moved: the two touch nothing of each other's. (A copy of 267 000 points and 67 000 removals, one thread after
                // the rest, took 12 of the 33 ms of a layer switched off at 1 000 000 entities.)
                System.Threading.Tasks.Task dropping = System.Threading.Tasks.Task.Run(() =>
                {
                    foreach (List<int> runs in inserted)
                    {
                        foreach (int dropped in runs)
                        {
                            DropInsertions(fromRuns[dropped].Handle, true);
                        }
                    }
                });

                try
                {
                    System.Threading.Tasks.Parallel.For(0, parts, part =>
                    {
                        int from0 = first + Math.Min(part * piece, count);
                        int to0 = first + Math.Min((part + 1) * piece, count);
                        CopyHiding(
                            from,
                            from0,
                            to0,
                            hiding,
                            overflowHidden,
                            places[part],
                            run + (from0 - first),
                            false
                        );
                    });
                }
                finally
                {
                    dropping.Wait();
                }

                // What reads the box of the older list is told of the runs dropped in their order, a call for each of the first.
                foreach (List<int> runs in firstDropped)
                {
                    foreach (int dropped in runs)
                    {
                        NoteDropped(from, dropped);
                    }
                }
            }

            run += count;

            if (from._reads != null)
            {
                for (int e = from.FirstRead(first); e < from._reads.Count && from._reads[e].Run <= last; e++)
                {
                    ReadEntry entry = from._reads[e];

                    if (!from.IsRunHiddenSingle(entry.Run, hiding, overflowHidden))
                    {
                        EnsureReads().Add(new ReadEntry(_runCount + entry.Run - first, entry.Reads, entry.OwnCount));
                    }
                }
            }

            if (from._hiddenClipFrames != null)
            {
                for (
                    int e = from.FirstHiddenClipFrame(first);
                    e < from._hiddenClipFrames.Count && from._hiddenClipFrames[e].Run <= last;
                    e++
                )
                {
                    HiddenClipFrame entry = from._hiddenClipFrames[e];

                    if (!from.IsRunHiddenSingle(entry.Run, hiding, overflowHidden))
                    {
                        EnsureHiddenClipFrames()
                            .Add(new HiddenClipFrame(_runCount + entry.Run - first, entry.Frame, entry.Chain));
                    }
                }
            }

            if (from._hiddenExtents != null)
            {
                for (
                    int e = from.FirstHiddenExtent(first);
                    e < from._hiddenExtents.Count && from._hiddenExtents[e].Run <= last;
                    e++
                )
                {
                    HiddenExtent entry = from._hiddenExtents[e];

                    if (!from.IsRunHiddenSingle(entry.Run, hiding, overflowHidden))
                    {
                        EnsureHiddenExtents()
                            .Add(
                                new HiddenExtent(_runCount + entry.Run - first, entry.Handle, entry.Bounds, entry.Chain)
                            );
                    }
                }

                _hiddenBoundsByHandle = null;
            }

            if (from._runZ != null)
            {
                for (int e = from.FirstRunZ(first); e < from._runZ.Count && from._runZ[e].Run <= last; e++)
                {
                    RunZ entry = from._runZ[e];

                    if (!from.IsRunHiddenSingle(entry.Run, hiding, overflowHidden))
                    {
                        EnsureRunZ().Add(new RunZ(_runCount + entry.Run - first, entry.Handle, entry.MinZ, entry.MaxZ));
                    }
                }
            }

            if (from._overflowLayers != null)
            {
                for (
                    int e = from.FirstOverflowLayer(first);
                    e < from._overflowLayers.Count && from._overflowLayers[e].Run <= last;
                    e++
                )
                {
                    OverflowLayerEntry entry = from._overflowLayers[e];
                    EnsureOverflowLayers()
                        .Add(
                            new OverflowLayerEntry(_runCount + entry.Run - first, entry.SingleLayer, entry.ManyLayers)
                        );
                }
            }

            if (unnamed)
            {
                for (int i = _runCount; i < run; i++)
                {
                    if (string.IsNullOrEmpty(_runs[i].Handle))
                    {
                        _unnamedRuns++;
                    }
                }
            }

            CopySplices(from, first, last, hiding, overflowHidden);
            Track(_count, at - _count);
            _count = at;
            _runCount = run;
            _copiedWhole = true;
        }

        /// <summary>The most runs <see cref="CopyRunsHiding"/> takes on one thread: more are taken in pieces on several, the threads costing more than a shorter stretch.</summary>
        private const int MostRunsOnOneThread = 1 << 17;

        /// <summary>
        /// The runs <paramref name="lo"/> up to <paramref name="hi"/> of an older list, put in this list from the run
        /// <paramref name="run"/> on, as <see cref="CopyRunsHiding"/> takes them: a run that read one layer of
        /// <paramref name="hiding"/> and no other as an empty run, the others moved to the place <paramref name="at"/> on, their
        /// items by one copy for each stretch that stood together. The points of the runs dropped are taken out here where
        /// <paramref name="dropHere"/> is set, else left to the caller. Where the items end.
        /// </summary>
        private int CopyHiding(
            DisplayList2 from,
            int lo,
            int hi,
            ulong hiding,
            bool[] overflowHidden,
            int at,
            int run,
            bool dropHere
        )
        {
            DisplayItem2[] fromItems = from._items;
            DisplayItem2[] toItems = _items;
            RunRecord[] toRuns = _runs;
            RunRecord[] fromRuns = from._runs;
            List<OverflowLayerEntry> ovList = overflowHidden != null ? from._overflowLayers : null;
            int ovIdx = ovList != null ? FirstForRun(ovList, lo) : 0;

            // The items of the runs kept that follow one another in the older list are moved by one copy, the stretch flushed where a
            // run dropped, or one with items apart from them, comes: a call for each of 667 000 runs took more than the copying.
            int stretchFrom = 0,
                stretchAt = 0,
                stretchLength = 0;

            for (int i = lo; i < hi; i++)
            {
                RunRecord record = fromRuns[i];
                ulong read = record.Layers;

                if (IsHiddenSingleRun(read, hiding, i, ovList, ref ovIdx, overflowHidden))
                {
                    if (dropHere)
                    {
                        DropInsertions(record.Handle, record.Inserted);
                        NoteDropped(from, i);
                    }
                    toRuns[run++] = new RunRecord(record.Handle, at, 0, read, false);
                    continue;
                }

                int length = record.Count;
                toRuns[run++] = new RunRecord(record, at - record.Start);

                if (stretchLength > 0 && stretchFrom + stretchLength == record.Start)
                {
                    stretchLength += length;
                }
                else
                {
                    if (stretchLength > 0)
                    {
                        Array.Copy(fromItems, stretchFrom, toItems, stretchAt, stretchLength);
                    }

                    stretchFrom = record.Start;
                    stretchAt = at;
                    stretchLength = length;
                }

                at += length;
            }

            if (stretchLength > 0)
            {
                Array.Copy(fromItems, stretchFrom, toItems, stretchAt, stretchLength);
            }

            return at;
        }

        /// <summary>Notes the stretch of items from <paramref name="start"/> as a run closing after it would: they stand in order, with no gap.</summary>
        private void Track(int start, int length)
        {
            if (start != _tiledEnd)
            {
                _tiled = false;
            }

            _tiledEnd = start + length;
        }

        private List<ReadEntry> EnsureReads() => _reads ?? (_reads = new List<ReadEntry>());

        private List<HiddenClipFrame> EnsureHiddenClipFrames() =>
            _hiddenClipFrames ?? (_hiddenClipFrames = new List<HiddenClipFrame>());

        private List<HiddenExtent> EnsureHiddenExtents() =>
            _hiddenExtents ?? (_hiddenExtents = new List<HiddenExtent>());

        private List<RunZ> EnsureRunZ() => _runZ ?? (_runZ = new List<RunZ>());

        private List<OverflowLayerEntry> EnsureOverflowLayers() =>
            _overflowLayers ?? (_overflowLayers = new List<OverflowLayerEntry>());

        /// <summary>The place in <see cref="_overflowLayers"/> of the first entry for a run, or after the last if none.</summary>
        private int FirstOverflowLayer(int run) => FirstForRun(_overflowLayers, run);

        /// <summary>The place in <see cref="_hiddenExtents"/> of the first entry for a run, or after the last if none.</summary>
        private int FirstHiddenExtent(int run) => FirstForRun(_hiddenExtents, run);

        /// <summary>The place in <see cref="_runZ"/> of the first entry for a run, or after the last if none.</summary>
        private int FirstRunZ(int run) => FirstForRun(_runZ, run);

        /// <summary>The place in <see cref="_hiddenClipFrames"/> of the first entry for a run, or after the last if none.</summary>
        private int FirstHiddenClipFrame(int run) => FirstForRun(_hiddenClipFrames, run);

        /// <summary>The place in the list of what the runs read of the first entry for a run, or after the last run if none.</summary>
        private int FirstRead(int run) => FirstForRun(_reads, run);

        private static int FirstForRun<T>(List<T> entries, int run)
            where T : struct, IRunEntry
        {
            int low = 0;
            int high = entries.Count;

            while (low < high)
            {
                int middle = (low + high) >> 1;

                if (entries[middle].Run < run)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }

        /// <summary>How many runs the list holds.</summary>
        internal int RunCount => _runCount;

        /// <summary>How many runs are of an entity with no handle, which a patch draws anew each time.</summary>
        internal int UnnamedRuns => _unnamedRuns;

        /// <summary>Whether the runs close the items in order with none left between them: a patch can then take stretches of runs whole.</summary>
        internal bool IsTiled => _tiled && _tiledEnd == _count;

        /// <summary>The handle of a run.</summary>
        internal string RunHandle(int run) => _runs[run].Handle;

        /// <summary>Whether run <paramref name="run"/> read any layer in <paramref name="mask"/>, resolving overflow layers (&gt;= 63) exactly when <paramref name="overflowChanged"/> is provided.</summary>
        internal bool RunReadsLayer(int run, ulong mask, bool[] overflowChanged)
        {
            ulong read = _runs[run].Layers;

            if (overflowChanged == null)
            {
                return (read & mask) != 0;
            }

            if ((read & (mask & ~OverflowLayerBit)) != 0)
            {
                return true;
            }

            if ((read & OverflowLayerBit) == 0 || _overflowLayers == null)
            {
                return false;
            }

            int idx = FirstOverflowLayer(run);

            if (idx >= _overflowLayers.Count || _overflowLayers[idx].Run != run)
            {
                return true;
            }

            return OverflowMatches(_overflowLayers[idx], overflowChanged);
        }

        private static bool OverflowMatches(OverflowLayerEntry entry, bool[] set)
        {
            if (entry.ManyLayers == null)
            {
                int idx = entry.SingleLayer - 63;
                return idx >= 0 && idx < set.Length && set[idx];
            }

            int[] many = entry.ManyLayers;

            for (int k = 0; k < many.Length; k++)
            {
                int idx = many[k] - 63;

                if (idx >= 0 && idx < set.Length && set[idx])
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsHiddenSingleRun(
            ulong read,
            ulong lowHiding,
            int run,
            List<OverflowLayerEntry> ovList,
            ref int ovIdx,
            bool[] overflowHidden
        )
        {
            if ((read & OverflowLayerBit) == 0)
            {
                return (read & lowHiding) != 0 && (read & (read - 1)) == 0;
            }

            if (overflowHidden == null)
            {
                return (read & lowHiding) != 0 && (read & (read - 1)) == 0;
            }

            if (read != OverflowLayerBit || ovList == null)
            {
                return false;
            }

            while (ovIdx < ovList.Count && ovList[ovIdx].Run < run)
            {
                ovIdx++;
            }

            if (ovIdx >= ovList.Count || ovList[ovIdx].Run != run)
            {
                return false;
            }

            OverflowLayerEntry entry = ovList[ovIdx];

            if (entry.ManyLayers != null)
            {
                return false;
            }

            int idx = entry.SingleLayer - 63;
            return idx >= 0 && idx < overflowHidden.Length && overflowHidden[idx];
        }

        private bool IsRunHiddenSingle(int run, ulong lowHiding, bool[] overflowHidden)
        {
            ulong read = _runs[run].Layers;

            if ((read & OverflowLayerBit) == 0 || overflowHidden == null)
            {
                return (read & lowHiding) != 0 && (read & (read - 1)) == 0;
            }

            if (read != OverflowLayerBit || _overflowLayers == null)
            {
                return false;
            }

            int idx = FirstOverflowLayer(run);

            if (idx >= _overflowLayers.Count || _overflowLayers[idx].Run != run)
            {
                return false;
            }

            OverflowLayerEntry entry = _overflowLayers[idx];

            if (entry.ManyLayers != null)
            {
                return false;
            }

            int layerIdx = entry.SingleLayer - 63;
            return layerIdx >= 0 && layerIdx < overflowHidden.Length && overflowHidden[layerIdx];
        }

        /// <summary>
        /// Puts the numbers of the runs that read a layer of a mask into a list, in order, but for those that read one layer of
        /// <paramref name="hiding"/> and no other (see <see cref="CopyRunsHiding"/>).
        /// </summary>
        internal void AddRunsReading(
            ulong mask,
            List<int> into,
            ulong hiding,
            bool[] overflowChanged = null,
            bool[] overflowHidden = null
        )
        {
            if (overflowChanged == null && overflowHidden == null)
            {
                for (int i = 0; i < _runCount; i++)
                {
                    ulong read = _runs[i].Layers;

                    if ((read & mask) != 0 && !((read & hiding) != 0 && (read & (read - 1)) == 0))
                    {
                        into.Add(i);
                    }
                }

                return;
            }

            ulong lowMask = mask & ~OverflowLayerBit;
            ulong lowHiding = hiding & ~OverflowLayerBit;
            List<OverflowLayerEntry> ovList = _overflowLayers;
            int ovIdx = 0;

            for (int i = 0; i < _runCount; i++)
            {
                ulong read = _runs[i].Layers;
                bool touched = (read & lowMask) != 0;
                bool isHiddenSingle = false;

                if ((read & OverflowLayerBit) == 0)
                {
                    if (touched)
                    {
                        isHiddenSingle = (read & lowHiding) != 0 && (read & (read - 1)) == 0;
                    }
                }
                else
                {
                    if (ovList != null)
                    {
                        while (ovIdx < ovList.Count && ovList[ovIdx].Run < i)
                        {
                            ovIdx++;
                        }

                        if (ovIdx < ovList.Count && ovList[ovIdx].Run == i)
                        {
                            OverflowLayerEntry entry = ovList[ovIdx];

                            if (!touched && overflowChanged != null)
                            {
                                touched = OverflowMatches(entry, overflowChanged);
                            }

                            if (
                                touched
                                && read == OverflowLayerBit
                                && overflowHidden != null
                                && entry.ManyLayers == null
                            )
                            {
                                int idx = entry.SingleLayer - 63;
                                isHiddenSingle = idx >= 0 && idx < overflowHidden.Length && overflowHidden[idx];
                            }
                        }
                        else if (overflowChanged != null)
                        {
                            // Fallback for a run carrying OverflowLayerBit without an exact overflow record.
                            touched = true;
                        }
                    }
                    else if (overflowChanged != null)
                    {
                        touched = true;
                    }
                }

                if (touched && !isHiddenSingle)
                {
                    into.Add(i);
                }
            }
        }

        /// <summary>The runs that read something, each with the handles it read: the numbers of the runs, in order.</summary>
        internal int ReadingRuns => _reads == null ? 0 : _reads.Count;

        /// <summary>The number of the run of the entry at a place of what the runs read.</summary>
        internal int ReadRun(int entry) => _reads[entry].Run;

        /// <summary>What the run of the entry at a place read.</summary>
        internal string[] ReadOf(int entry) => _reads[entry].Reads;

        /// <summary>How many of the leading handles in <see cref="ReadOf"/> were drawn directly at depth 0.</summary>
        internal int OwnReadCount(int entry) => _reads[entry].OwnCount;

        /// <summary>The run of a number as <see cref="Runs"/> gives it.</summary>
        internal DisplayRun RunAt(int run)
        {
            RunRecord record = _runs[run];
            string[] reads = null;
            int ownReads = 0;

            if (_reads != null)
            {
                int entry = FirstRead(run);

                if (entry < _reads.Count && _reads[entry].Run == run)
                {
                    reads = _reads[entry].Reads;
                    ownReads = _reads[entry].OwnCount;
                }
            }

            return new DisplayRun(
                record.Handle,
                record.Start,
                record.Count,
                record.Layers,
                reads,
                record.Inserted,
                ownReads
            );
        }

        /// <summary>
        /// Notes that a run of the older list is not taken by this patch, because it is drawn again or its entity is gone: if
        /// one of its items touches the older list's box, the box of the patch is found again from every item.
        /// </summary>
        internal void NoteDropped(DisplayList2 older, int run)
        {
            if (!_droppedInside)
            {
                return;
            }

            // An edit that drops many runs, a layer switched, is likely to drop one that touches the box: the box is found again
            // from every item, as it is found when one does, and the boxes of the runs dropped are not looked at.
            if (++_dropped > MostDropped)
            {
                _droppedInside = false;
                return;
            }

            RunRecord record = older._runs[run];
            int end = record.Start + record.Count;

            for (int i = record.Start; _droppedInside && i < end; i++)
            {
                _droppedInside = InsideOf(BoxOf(older._items[i]), _olderBounds);
            }

            if (_droppedInside && older._hiddenExtents != null)
            {
                for (
                    int e = older.FirstHiddenExtent(run);
                    _droppedInside && e < older._hiddenExtents.Count && older._hiddenExtents[e].Run == run;
                    e++
                )
                {
                    _droppedInside = InsideOf(older._hiddenExtents[e].Bounds, _olderBounds);
                }
            }
        }

        /// <summary>The most runs a patch drops that the box of the older list is kept for: a move of a few entities, not a layer switched.</summary>
        private const int MostDropped = 64;

        private int _dropped;

        /// <summary>
        /// Gives the list its box once a patch that took stretches of runs whole is made. The older list's box is the union of
        /// its items'; where no item dropped, and no item added, has a side on a side of it, the items kept still reach every
        /// side, so the box is the older list's grown by the items added, to the bit; otherwise it is found again from every item.
        /// </summary>
        internal void EndPatch(DisplayList2 older)
        {
            if (!_copiedWhole)
            {
                return;
            }

            if (_droppedInside && _newApart && !_olderBounds.IsEmpty)
            {
                _bounds = _olderBounds.Union(_bounds);
                return;
            }

            _bounds = BoundsOfItems();
        }

        /// <summary>The most items whose box is found by one thread: a longer list is folded in pieces on several, a shorter one is walked, the threads costing more.</summary>
        private const int MostItemsOnOneThread = 1 << 17;

        /// <summary>
        /// The box that holds every item: a fold of their boxes, which gives the same box to the bit in any order (the least of
        /// some numbers is the same wherever it is found), so that a long list is folded in pieces on several threads, each item
        /// a read of memory that is mostly not in the cache.
        /// </summary>
        private DisplayBox BoundsOfItems()
        {
            DisplayBox[] parts = new DisplayBox[
                _count <= MostItemsOnOneThread ? 1 : Math.Min(Environment.ProcessorCount, 8)
            ];

            if (parts.Length == 1)
            {
                parts[0] = BoundsOfItems(_items, 0, _count);
            }
            else
            {
                int piece = (_count + parts.Length - 1) / parts.Length;
                DisplayItem2[] items = _items;
                int count = _count;
                System.Threading.Tasks.Parallel.For(0, parts.Length, part =>
                    parts[part] = BoundsOfItems(
                        items,
                        Math.Min(part * piece, count),
                        Math.Min((part + 1) * piece, count)
                    )
                );
            }

            DisplayBox box = DisplayBox.Empty;

            foreach (DisplayBox part in parts)
            {
                box = box.Union(part);
            }

            if (_hiddenExtents != null)
            {
                for (int i = 0; i < _hiddenExtents.Count; i++)
                {
                    box = box.Union(_hiddenExtents[i].Bounds);
                }
            }

            return box;
        }

        private static DisplayBox BoundsOfItems(DisplayItem2[] items, int from, int to)
        {
            DisplayBox box = DisplayBox.Empty;

            for (int i = from; i < to; i++)
            {
                box = box.Union(BoxOf(items[i]));
            }

            return box;
        }

        /// <summary>Whether a box lies wholly inside another, on every side and not touching it; an empty box holds nothing and lies inside.</summary>
        private static bool InsideOf(DisplayBox box, DisplayBox whole) =>
            box.IsEmpty
            || (box.MinX > whole.MinX && box.MinY > whole.MinY && box.MaxX < whole.MaxX && box.MaxY < whole.MaxY);

        /// <summary>Whether a box is on no side level with the same side of another; an empty box adds nothing and is apart.</summary>
        private static bool ApartFrom(DisplayBox box, DisplayBox whole) =>
            box.IsEmpty
            || (
                (box.MinX < whole.MinX || box.MinX > whole.MinX)
                && (box.MinY < whole.MinY || box.MinY > whole.MinY)
                && (box.MaxX < whole.MaxX || box.MaxX > whole.MaxX)
                && (box.MaxY < whole.MaxY || box.MaxY > whole.MaxY)
            );

        /// <summary>
        /// Takes out the insertion points an older list's run of an entity kept, which a patch that draws the entity again, or
        /// does not draw it at all, no longer has: the points were taken whole with the older list.
        /// </summary>
        internal void DropInsertions(DisplayRun run) => DropInsertions(run.Handle, run.Inserted);

        /// <summary>Takes out the insertion points added under a handle.</summary>
        internal void DropInsertions(string handle) => DropInsertions(handle, true);

        /// <summary>As <see cref="DropInsertions(DisplayRun)"/>, for a run of an older list given by its number, which makes no <see cref="DisplayRun"/> of it.</summary>
        internal void DropInsertions(DisplayList2 older, int run)
        {
            RunRecord record = older._runs[run];
            DropInsertions(record.Handle, record.Inserted);
        }

        private void DropInsertions(string handle, bool inserted)
        {
            if (!inserted || string.IsNullOrEmpty(handle))
            {
                return;
            }

            // The table is copied once, where a point is to go; once it is the list's own a point is taken out by the one lookup
            // of Remove, which of 67 000 points of a layer switched off took two each, ContainsKey before it.
            if (_insertionsShared)
            {
                if (!_insertions.ContainsKey(handle))
                {
                    return;
                }

                OwnInsertions();
            }

            _insertions.Remove(handle);
        }

        /// <summary>Makes the table of insertion points the list's own, a copy of the older list's it shared, before it is changed.</summary>
        private void OwnInsertions()
        {
            if (_insertionsShared)
            {
                var owned = new Dictionary<string, Insertions>(_insertions.Count, StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<string, Insertions> pair in _insertions)
                {
                    Insertions value = pair.Value;

                    if (value.More != null)
                    {
                        value.More = new List<GeoPoint2>(value.More);
                    }

                    owned.Add(pair.Key, value);
                }

                _insertions = owned;
                _insertionsShared = false;
            }
        }

        private void AddRecord(
            string handle,
            int start,
            int count,
            ulong layers,
            string[] reads,
            int ownReads,
            bool inserted,
            int overflowSingle = -1,
            int[] overflowMany = null
        )
        {
            _runInserted = false;

            if (reads != null)
            {
                EnsureReads().Add(new ReadEntry(_runCount, reads, ownReads));
            }

            if ((layers & OverflowLayerBit) != 0 && (overflowSingle >= 63 || overflowMany != null))
            {
                EnsureOverflowLayers().Add(new OverflowLayerEntry(_runCount, overflowSingle, overflowMany));
            }

            if (string.IsNullOrEmpty(handle))
            {
                _unnamedRuns++;
            }

            if (_runCount == _runs.Length)
            {
                Array.Resize(ref _runs, Math.Max(4, _runs.Length * 2));
            }

            Track(start, count);
            _runs[_runCount++] = new RunRecord(handle, start, count, layers, inserted);
        }

        private readonly struct OverflowLayerEntry : IRunEntry
        {
            public OverflowLayerEntry(int run, int singleLayer, int[] manyLayers)
            {
                Run = run;
                SingleLayer = singleLayer;
                ManyLayers = manyLayers;
            }

            public int Run { get; }

            public int SingleLayer { get; }

            public int[] ManyLayers { get; }
        }

        private interface IRunEntry
        {
            int Run { get; }
        }

        /// <summary>What a run read, with the number of the run and how many leading handles are the entity's own depth-0 pictures.</summary>
        private readonly struct ReadEntry : IRunEntry
        {
            public ReadEntry(int run, string[] reads, int ownCount)
            {
                Run = run;
                Reads = reads;
                OwnCount = ownCount;
            }

            public int Run { get; }

            public string[] Reads { get; }

            public int OwnCount { get; }
        }

        /// <summary>A clip boundary frame kept for picking while XCLIPFRAME is 0, paired with its run index.</summary>
        private readonly struct HiddenClipFrame : IRunEntry
        {
            public HiddenClipFrame(int run, DisplayPolyline2 frame, int[] chain = null)
            {
                Run = run;
                Frame = frame;
                Chain = chain;
            }

            /// <summary>The layers it was drawn under, by their numbers in the list; null where they are not noted.</summary>
            public int[] Chain { get; }

            public int Run { get; }

            public DisplayPolyline2 Frame { get; }
        }

        /// <summary>An extents-only box kept for an entity that draws nothing, paired with its run index and handle.</summary>
        private readonly struct HiddenExtent : IRunEntry
        {
            public HiddenExtent(int run, string handle, DisplayBox bounds, int[] chain = null)
            {
                Chain = chain;
                Run = run;
                Handle = handle;
                Bounds = bounds;
            }

            public int Run { get; }

            public string Handle { get; }

            public DisplayBox Bounds { get; }

            /// <summary>The layers it was drawn under, by their numbers in the list; null where they are not noted.</summary>
            public int[] Chain { get; }
        }

        /// <summary>Non-zero Z range of a finite entity run, paired with its run index and handle.</summary>
        private readonly struct RunZ : IRunEntry
        {
            public RunZ(int run, string handle, double minZ, double maxZ)
            {
                Run = run;
                Handle = handle;
                MinZ = minZ;
                MaxZ = maxZ;
            }

            public int Run { get; }

            public string Handle { get; }

            public double MinZ { get; }

            public double MaxZ { get; }
        }

        /// <summary>The items as the read-only list <see cref="Items"/> gives: those of the list at the moment they are read.</summary>
        private sealed class ItemView : IReadOnlyList<DisplayItem2>
        {
            private readonly DisplayList2 _list;

            public ItemView(DisplayList2 list) => _list = list;

            public int Count => _list._count;

            public DisplayItem2 this[int index]
            {
                get
                {
                    if ((uint)index >= (uint)_list._count)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    return _list._items[index];
                }
            }

            public IEnumerator<DisplayItem2> GetEnumerator()
            {
                for (int i = 0; i < _list._count; i++)
                {
                    yield return _list._items[i];
                }
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <summary>A run as the list keeps it: 24 bytes where a run with its reads took 32, a million of them in a drawing of 1 000 000 entities.</summary>
        private readonly struct RunRecord
        {
            // The count of items, and in the top bit whether the entity kept an insertion point: the record stays 24 bytes.
            private readonly int _countAndInserted;

            public RunRecord(string handle, int start, int count, ulong layers, bool inserted)
            {
                Handle = handle;
                Start = start;
                _countAndInserted = inserted ? count | int.MinValue : count;
                Layers = layers;
            }

            /// <summary>The record of another run moved to a place of items <paramref name="shift"/> further on.</summary>
            public RunRecord(RunRecord run, int shift)
            {
                Handle = run.Handle;
                Start = run.Start + shift;
                _countAndInserted = run._countAndInserted;
                Layers = run.Layers;
            }

            public string Handle { get; }

            public int Start { get; }

            public int Count => _countAndInserted & int.MaxValue;

            public bool Inserted => _countAndInserted < 0;

            public ulong Layers { get; }
        }

        /// <summary>The runs as <see cref="DisplayRun"/>, each made when asked for from its record and what it read.</summary>
        private sealed class RunList : IReadOnlyList<DisplayRun>
        {
            private readonly DisplayList2 _list;

            public RunList(DisplayList2 list) => _list = list;

            public int Count => _list._runCount;

            public DisplayRun this[int index]
            {
                get
                {
                    if ((uint)index >= (uint)_list._runCount)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    return _list.RunAt(index);
                }
            }

            public IEnumerator<DisplayRun> GetEnumerator()
            {
                for (int i = 0; i < Count; i++)
                {
                    yield return this[i];
                }
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    /// <summary>
    /// One entity of a space as its display list holds it: its handle, its items from <see cref="Start"/>, the bits of the
    /// layers it read, and the handles of what else it read that an edit of another entity can change: the anonymous blocks
    /// it drew (a dimension's picture, which a copy of it shares) and the words a leader runs its hook on to.
    /// </summary>
    internal readonly struct DisplayRun
    {
        public DisplayRun(
            string handle,
            int start,
            int count,
            ulong layers,
            string[] reads,
            bool inserted,
            int ownReads
        )
        {
            Handle = handle;
            Start = start;
            Count = count;
            Layers = layers;
            Reads = reads;
            Inserted = inserted;
            OwnReads = ownReads;
        }

        public string Handle { get; }

        public int Start { get; }

        public int Count { get; }

        public ulong Layers { get; }

        public string[] Reads { get; }

        /// <summary>How many leading handles in <see cref="Reads"/> are the entity's own depth-0 anonymous pictures.</summary>
        public int OwnReads { get; }

        /// <summary>Whether the entity kept an insertion point of its own when it was drawn.</summary>
        public bool Inserted { get; }
    }

    /// <summary>
    /// A viewport of a layout: a window onto model space at a scale, which the canvas draws by clipping to its frame and
    /// drawing the model-space items under the viewport's transformation.
    /// </summary>
    public sealed class DisplayViewport2 : DisplayItem2
    {
        private readonly DisplayBox _bounds;

        /// <summary>Makes a viewport.</summary>
        /// <param name="centerX">The X of the centre of the frame, in paper units.</param>
        /// <param name="centerY">The Y of the centre of the frame, in paper units.</param>
        /// <param name="width">The width of the frame in paper units.</param>
        /// <param name="height">The height of the frame in paper units.</param>
        /// <param name="viewCenterX">The X of the point of model space at the centre of the frame.</param>
        /// <param name="viewCenterY">The Y of the point of model space at the centre of the frame.</param>
        /// <param name="scale">The paper length of one unit of model space: a viewport at 1:20 has 0.05.</param>
        /// <param name="twist">The angle the view is turned by, in radians.</param>
        /// <param name="model">The model-space items it shows.</param>
        /// <param name="frozenLayers">The layers frozen in this viewport, which it leaves out; may be null.</param>
        /// <param name="style">How its frame is drawn.</param>
        /// <param name="handle">The handle of the viewport entity.</param>
        /// <param name="layer">The layer of the viewport entity.</param>
        public DisplayViewport2(
            double centerX,
            double centerY,
            double width,
            double height,
            double viewCenterX,
            double viewCenterY,
            double scale,
            double twist,
            DisplayList2 model,
            ISet<string> frozenLayers,
            DisplayStyle style,
            string handle,
            string layer
        )
            : base(style, handle, layer)
        {
            CenterX = centerX;
            CenterY = centerY;
            Width = width;
            Height = height;
            ViewCenterX = viewCenterX;
            ViewCenterY = viewCenterY;
            Scale = scale;
            Twist = twist;
            Model = model ?? throw new ArgumentNullException(nameof(model));
            FrozenLayers = frozenLayers ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _bounds = new DisplayBox(
                centerX - width / 2.0,
                centerY - height / 2.0,
                centerX + width / 2.0,
                centerY + height / 2.0
            );
        }

        /// <summary>
        /// Gets whether the frame is left out of a plot, because the viewport is on a layer whose Plot is off (or Defpoints); the
        /// viewport still shows its model space in a plot, only its frame is not drawn.
        /// </summary>
        public bool IsFrameNotPlotted { get; internal set; }

        /// <summary>
        /// Gets whether there is no frame to see or pick, because the viewport is on a layer that is off or frozen, or frozen on
        /// the sheet (VPLAYER in paper space); the viewport still shows its model space, as AutoCAD 2021's does.
        /// </summary>
        public bool IsFrameHidden { get; internal set; }

        /// <summary>
        /// Gets whether the owning layout's <c>PSLTSCALE</c> (bit 1 of <c>AcDbLayout</c> group 70) is on, scaling
        /// model-space linetype patterns inside this viewport to paper space units (<c>1 / Scale</c>).
        /// </summary>
        internal bool PaperSpaceLinetypeScale { get; set; }

        /// <summary>Gets the X of the centre of the frame, in paper units.</summary>
        public double CenterX { get; }

        /// <summary>Gets the Y of the centre of the frame, in paper units.</summary>
        public double CenterY { get; }

        /// <summary>Gets the width of the frame in paper units.</summary>
        public double Width { get; }

        /// <summary>Gets the height of the frame in paper units.</summary>
        public double Height { get; }

        /// <summary>Gets the X of the point of model space at the centre of the frame.</summary>
        public double ViewCenterX { get; }

        /// <summary>Gets the Y of the point of model space at the centre of the frame.</summary>
        public double ViewCenterY { get; }

        /// <summary>Gets the paper length of one unit of model space.</summary>
        public double Scale { get; }

        /// <summary>Gets the angle the view is turned by, in radians.</summary>
        public double Twist { get; }

        /// <summary>Gets the model-space items the viewport shows.</summary>
        public DisplayList2 Model { get; }

        // The words of the complex linetypes set for this viewport's factor. Kept here too, as a layout of more factors than
        // the model list keeps (DisplayList2.MostLinetypeTextFactors) would set them anew at every frame.
        private Tuple<long, DisplayList2> _words;

        /// <summary>The words of the model list for this viewport's <paramref name="factor"/> (<see cref="DisplayList2.LinetypeTextsAt"/>), made once while it stays the factor.</summary>
        /// <param name="factor">What the patterns are multiplied by in the viewport.</param>
        /// <param name="make">Sets the words.</param>
        internal DisplayList2 LinetypeTextsAt(double factor, Func<DisplayList2> make)
        {
            long key = BitConverter.DoubleToInt64Bits(factor);
            Tuple<long, DisplayList2> kept = _words;

            if (kept == null || kept.Item1 != key)
            {
                kept = Tuple.Create(key, Model.LinetypeTextsAt(factor, make));
                _words = kept;
            }

            return kept.Item2;
        }

        /// <summary>Gets whether the viewport has a scale and a frame to show model space through: all of them finite and above nought.</summary>
        internal bool ShowsModel =>
            !double.IsNaN(Scale)
            && !double.IsInfinity(Scale)
            && Scale > 0.0
            && !double.IsNaN(Width)
            && !double.IsInfinity(Width)
            && Width > 0.0
            && !double.IsNaN(Height)
            && !double.IsInfinity(Height)
            && Height > 0.0;

        /// <summary>
        /// Gets the box of model space that can show through the frame, whatever the twist: a square about the view's centre as far
        /// each way as the frame's half-diagonal is in model units (a frame 200 by 100 at 1:50 reaches 5 590 to each side).
        /// </summary>
        internal DisplayBox ModelReach
        {
            get
            {
                double halfW = Width / 2.0 / Scale;
                double halfH = Height / 2.0 / Scale;
                double reach = Math.Sqrt(halfW * halfW + halfH * halfH);
                return new DisplayBox(
                    ViewCenterX - reach,
                    ViewCenterY - reach,
                    ViewCenterX + reach,
                    ViewCenterY + reach
                );
            }
        }

        /// <summary>Gets the layers frozen in this viewport.</summary>
        public ISet<string> FrozenLayers { get; }

        /// <summary>Gets the transformation from model space to the paper, as the viewport shows it.</summary>
        public Affine2 ModelToPaper
        {
            get
            {
                Affine2 toView = Affine2.Translation(-ViewCenterX, -ViewCenterY);
                Affine2 turn = Affine2.ScaleRotate(Scale, Scale, Twist);
                return toView.Then(turn).Then(Affine2.Translation(CenterX, CenterY));
            }
        }

        /// <summary>
        /// Gets the outline the viewport is clipped to (VPCLIP), in paper units: model space shows through it in place of the
        /// frame, and it is the border of the viewport; null for a viewport that is its frame.
        /// </summary>
        public DisplayClip2 Clip { get; internal set; }

        /// <inheritdoc/>
        public override DisplayBox Bounds => _bounds;

        /// <inheritdoc/>
        public override bool IsInside(DisplayBox box) => !IsFrameHidden && base.IsInside(box);

        /// <inheritdoc/>
        public override double DistanceTo(double x, double y)
        {
            if (IsFrameHidden)
            {
                return double.MaxValue;
            }

            if (Clip != null)
            {
                return Clip.DistanceToEdge(x, y);
            }

            double dx = Math.Min(Math.Abs(x - _bounds.MinX), Math.Abs(x - _bounds.MaxX));
            double dy = Math.Min(Math.Abs(y - _bounds.MinY), Math.Abs(y - _bounds.MaxY));
            bool insideX = x >= _bounds.MinX && x <= _bounds.MaxX;
            bool insideY = y >= _bounds.MinY && y <= _bounds.MaxY;

            if (insideX && insideY)
            {
                return Math.Min(dx, dy);
            }

            if (insideX)
            {
                return dy;
            }

            return insideY ? dx : Math.Sqrt(dx * dx + dy * dy);
        }

        /// <inheritdoc/>
        public override bool Touches(DisplayBox box)
        {
            if (box.IsEmpty || IsFrameHidden)
            {
                return false;
            }

            if (Clip != null)
            {
                return Clip.EdgeTouches(box);
            }

            if (!box.Intersects(_bounds))
            {
                return false;
            }

            // A crossing box lying strictly inside the viewport rectangle does not touch its border.
            if (
                box.MinX > _bounds.MinX
                && box.MaxX < _bounds.MaxX
                && box.MinY > _bounds.MinY
                && box.MaxY < _bounds.MaxY
            )
            {
                return false;
            }

            return true;
        }
    }
}
