using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What <see cref="CadSpatial"/> asks of one display list, made once for it: the box of each entity as it is drawn, and its
    /// leaves, the pieces overlaps are tested on (a piece of text with its frame, a chain, some segments, an arc, a fill), with
    /// the R-tree over their boxes. A list is not changed after it is made (an edit makes another), so the index lasts as long
    /// as the list does and a program that asks again after each edit pays for the new list alone. The boxes of the entities
    /// are made at once; the leaves and the R-tree, which only the overlap and free-space queries read, are made when first
    /// asked for, so that the bounds of a drawing of 1 300 000 items asked for after each edit cost the one walk of the items
    /// and not that, the leaves and the sorting of the tree (the tree was 60 percent of 0.54 s).
    /// </summary>
    internal sealed class CadSpatialIndex
    {
        internal const byte TextLeaf = 0;
        internal const byte ChainLeaf = 1;
        internal const byte SegmentsLeaf = 2;
        internal const byte ArcLeaf = 3;
        internal const byte FillLeaf = 4;

        // The handle the one entity of a loose list is given: no drawing has a handle that is not a hex number.
        private const string LooseHandle = "~";

        private static readonly ConditionalWeakTable<DisplayList2, CadSpatialIndex> Kept =
            new ConditionalWeakTable<DisplayList2, CadSpatialIndex>();

        // The entities in the order the list first draws them, by handle: looked up only, never enumerated.
        private readonly Dictionary<string, int> _slots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _handles = new List<string>();
        private double[] _handleBox = new double[64];

        // What the list draws, kept until the leaves are made from it.
        private IReadOnlyList<DisplayItem2> _source;
        private readonly int _sourceCount;
        private readonly bool _loose;

        private readonly object _gate = new object();
        private volatile LeafSet _leaves;
        private volatile CadRTree _tree;

        // What the leaves are made into, while they are: see MakeLeaves.
        private List<DisplayItem2> _items;
        private List<int> _leafHandle;
        private List<byte> _leafKind;
        private List<int> _leafFrame;
        private List<double> _leafBox;
        private List<CadTextFrame> _frames;

        // The TrueType files the words are measured in, by font and cut, found once for the list.
        private static readonly Dictionary<string, CadFontFace> _faces = new Dictionary<string, CadFontFace>(
            StringComparer.OrdinalIgnoreCase
        );

        private volatile string[] _kinds;
        private volatile BlockOrderCache _blockOrder;

        internal readonly struct BlockOrderEntry
        {
            public BlockOrderEntry(int order, string handle)
            {
                Order = order;
                Handle = handle;
            }

            public int Order { get; }

            public string Handle { get; }
        }

        private sealed class BlockOrderCache
        {
            public BlockOrderCache(DxfBlockTableRecord block, int version, Dictionary<string, BlockOrderEntry> entries)
            {
                Block = block;
                Version = version;
                Entries = entries;
            }

            public DxfBlockTableRecord Block { get; }

            public int Version { get; }

            public Dictionary<string, BlockOrderEntry> Entries { get; }
        }

        /// <summary>
        /// Gets a handle-to-order map for <paramref name="block"/> (skipping erased entities and paper-space viewport #1),
        /// cached per immutable display list and validated against the block's current entity-space version.
        /// </summary>
        internal Dictionary<string, BlockOrderEntry> BlockOrderOf(DxfBlockTableRecord block)
        {
            int version = block.EntitySpace?.Version ?? -1;
            BlockOrderCache current = _blockOrder;

            if (current != null && ReferenceEquals(current.Block, block) && current.Version == version)
            {
                return current.Entries;
            }

            lock (_gate)
            {
                current = _blockOrder;

                if (current != null && ReferenceEquals(current.Block, block) && current.Version == version)
                {
                    return current.Entries;
                }

                var entries = new Dictionary<string, BlockOrderEntry>(_handles.Count, StringComparer.OrdinalIgnoreCase);
                int order = 0;

                foreach (DxfEntity entity in block)
                {
                    if (
                        !entity.IsErased
                        && !string.IsNullOrEmpty(entity.Handle)
                        && !(entity is DxfViewport viewport && viewport.Number == 1)
                    )
                    {
                        if (!entries.ContainsKey(entity.Handle))
                        {
                            entries[entity.Handle] = new BlockOrderEntry(order, entity.Handle);
                        }

                        order++;
                    }
                }

                _blockOrder = new BlockOrderCache(block, version, entries);
                return entries;
            }
        }

        /// <summary>Gets the index of a list, made on the first call.</summary>
        public static CadSpatialIndex Of(DisplayList2 list) => Kept.GetValue(list, made => new CadSpatialIndex(made));

        /// <summary>Makes the index of the items an entity not yet in a space is drawn as, which have no handle: all are the one entity, number 0.</summary>
        public static CadSpatialIndex OfLoose(IReadOnlyList<DisplayItem2> items) =>
            new CadSpatialIndex(items, items.Count, true, null);

        private CadSpatialIndex(DisplayList2 list)
            : this(list.Items, list.Count, false, list) { }

        private CadSpatialIndex(IReadOnlyList<DisplayItem2> items, int count, bool loose, DisplayList2 list)
        {
            _source = items;
            _sourceCount = count;
            _loose = loose;
            string last = null;
            int lastSlot = -1;

            // An entity that draws nothing (a hatch whose pattern puts no line inside its loops) has no item but keeps its
            // extents, as ZOOM Extents takes them: its box is folded in where the entity is drawn, so its row keeps its place.
            int hidden = list == null ? 0 : list.HiddenExtentCount;
            int nextHidden = 0;
            int nextStart = hidden > 0 ? list.HiddenExtentStart(0) : int.MaxValue;

            for (int i = 0; i < count; i++)
            {
                while (nextStart <= i)
                {
                    GrowHidden(list, nextHidden++);
                    nextStart = nextHidden < hidden ? list.HiddenExtentStart(nextHidden) : int.MaxValue;
                }

                DisplayItem2 item = items[i];
                string handle = item.Handle;

                if (string.IsNullOrEmpty(handle))
                {
                    if (!loose)
                    {
                        continue;
                    }

                    handle = LooseHandle;
                }

                // The items of one entity share the string its record gave them: looked up once for the run of them.
                if (!ReferenceEquals(handle, last))
                {
                    lastSlot = SlotOf(handle);
                    last = handle;
                }

                DisplayBox drawn = DrawnBox(item);

                if (!drawn.IsEmpty)
                {
                    Grow(lastSlot, drawn);
                }
            }

            while (nextHidden < hidden)
            {
                GrowHidden(list, nextHidden++);
            }

            HandleCount = _handles.Count;
            Handles = _handles.ToArray();
            HandleBox = _handleBox;
        }

        private void GrowHidden(DisplayList2 list, int index)
        {
            string handle = list.HiddenExtentHandle(index);

            if (!string.IsNullOrEmpty(handle))
            {
                Grow(SlotOf(handle), list.HiddenExtentBox(index));
            }
        }

        /// <summary>Gets the number of entities the list draws, by handle.</summary>
        public int HandleCount { get; }

        /// <summary>Gets the handles in the order the list first draws them.</summary>
        public string[] Handles { get; }

        /// <summary>Gets the box of each entity, four numbers each; an entity with no box has an empty box (its least above its greatest): one that draws nothing and records no extents, such as an entity on a frozen layer.</summary>
        public double[] HandleBox { get; }

        /// <summary>Gets the number of leaves.</summary>
        public int LeafCount => Leaves.Count;

        /// <summary>Gets the handle slot of each leaf.</summary>
        public int[] LeafHandle => Leaves.Handle;

        /// <summary>Gets what each leaf is: <see cref="TextLeaf"/>, <see cref="ChainLeaf"/> and the others.</summary>
        public byte[] LeafKind => Leaves.Kind;

        /// <summary>Gets the number of the frame of each leaf of text in <see cref="Frames"/>; -1 for the others.</summary>
        public int[] LeafFrame => Leaves.Frame;

        /// <summary>Gets the box of each leaf, four numbers each.</summary>
        public double[] LeafBox => Leaves.Box;

        /// <summary>Gets the display item each leaf is, or is a part of.</summary>
        public DisplayItem2[] LeafItem => Leaves.Item;

        /// <summary>Gets the frames of the words.</summary>
        public CadTextFrame[] Frames => Leaves.Frames;

        /// <summary>Gets the tree over the boxes of the leaves, made on the first call.</summary>
        public CadRTree Tree
        {
            get
            {
                CadRTree made = _tree;

                if (made == null)
                {
                    LeafSet leaves = Leaves;

                    lock (_gate)
                    {
                        made = _tree ?? (_tree = new CadRTree(leaves.Box, leaves.Count));
                    }
                }

                return made;
            }
        }

        /// <summary>What the leaves are, in arrays: made on the first call.</summary>
        private LeafSet Leaves
        {
            get
            {
                LeafSet made = _leaves;

                if (made == null)
                {
                    lock (_gate)
                    {
                        made = _leaves ?? (_leaves = MakeLeaves());
                    }
                }

                return made;
            }
        }

        /// <summary>The leaves of the items, in the order the list draws them, as arrays.</summary>
        private sealed class LeafSet
        {
            public int Count;
            public int[] Handle;
            public byte[] Kind;
            public int[] Frame;
            public double[] Box;
            public DisplayItem2[] Item;
            public CadTextFrame[] Frames;
        }

        /// <summary>Gets whether the entity of a slot has a finite non-empty box.</summary>
        public bool HasBox(int slot)
        {
            double minX = HandleBox[4 * slot];
            double minY = HandleBox[4 * slot + 1];
            double maxX = HandleBox[4 * slot + 2];
            double maxY = HandleBox[4 * slot + 3];
            return Guard.IsFinite(minX)
                && Guard.IsFinite(minY)
                && Guard.IsFinite(maxX)
                && Guard.IsFinite(maxY)
                && minX <= maxX
                && minY <= maxY;
        }

        /// <summary>Gets the number of the entity of a handle, or -1 where the list draws none of that handle.</summary>
        public int Find(string handle) => handle != null && _slots.TryGetValue(handle, out int slot) ? slot : -1;

        /// <summary>
        /// Gets the DXF name of the entity of each handle, found once by the document: null for a handle the document no longer
        /// has (an entity an edit erased after the list was made cannot be, for an edit makes another list).
        /// </summary>
        public string[] KindsOf(CadDocument document)
        {
            string[] made = _kinds;

            if (made == null)
            {
                lock (_gate)
                {
                    made = _kinds;

                    if (made == null)
                    {
                        made = new string[HandleCount];
                        int remaining = made.Length;

                        if (remaining > 0)
                        {
                            // Walk the spaces read-only rather than calling document.FindEntity, which lazily builds
                            // CadDocument._byHandle without locking and would race across spaces or with concurrent lookups.
                            foreach (CadSpace space in document.Spaces)
                            {
                                FillKinds(space.Block, made, ref remaining);

                                if (remaining == 0)
                                {
                                    break;
                                }
                            }

                            if (remaining > 0 && document.WorkingSpace != null && document.WorkingSpace.IsBlockEditor)
                            {
                                FillKinds(document.WorkingSpace.Block, made, ref remaining);
                            }
                        }

                        _kinds = made;
                    }
                }
            }

            return made;
        }

        private void FillKinds(DxfBlockTableRecord block, string[] made, ref int remaining)
        {
            foreach (DxfItem item in block.WalkedItems(out _, out _, out _))
            {
                if (item.IsRemoved)
                {
                    continue;
                }

                string handle = item.Handle;

                if (!string.IsNullOrEmpty(handle) && _slots.TryGetValue(handle, out int slot) && made[slot] == null)
                {
                    made[slot] = item.Type;

                    if (--remaining == 0)
                    {
                        return;
                    }
                }
            }
        }

        /// <summary>The box an item is drawn in: a text's as it is measured, a ray's its base point alone, any other's visible bounds.</summary>
        private DisplayBox DrawnBox(DisplayItem2 item)
        {
            if (item is DisplayText2 text)
            {
                return text.Parts != null ? text.VisibleBounds : Measured(text).VisibleBounds;
            }

            if (item is DisplayRay2 ray)
            {
                // A line without end counts by its base point, as the list's box takes it.
                return DisplayBox.Empty.Add(ray.X, ray.Y);
            }

            return item.VisibleBounds;
        }

        /// <summary>Makes the leaves of the items, in the order the list draws them.</summary>
        private LeafSet MakeLeaves()
        {
            _items = new List<DisplayItem2>();
            _leafHandle = new List<int>();
            _leafKind = new List<byte>();
            _leafFrame = new List<int>();
            _leafBox = new List<double>();
            _frames = new List<CadTextFrame>();
            string last = null;
            int lastSlot = -1;

            for (int i = 0; i < _sourceCount; i++)
            {
                DisplayItem2 item = _source[i];
                string handle = item.Handle;

                if (string.IsNullOrEmpty(handle))
                {
                    if (!_loose)
                    {
                        continue;
                    }

                    handle = LooseHandle;
                }

                if (!ReferenceEquals(handle, last))
                {
                    lastSlot = _slots[handle];
                    last = handle;
                }

                if (item is DisplayText2 text)
                {
                    AddText(text, lastSlot, true);
                }
                else if (!(item is DisplayRay2))
                {
                    AddCurve(item, lastSlot);
                }
            }

            var made = new LeafSet
            {
                Count = _leafHandle.Count,
                Handle = _leafHandle.ToArray(),
                Kind = _leafKind.ToArray(),
                Frame = _leafFrame.ToArray(),
                Box = _leafBox.ToArray(),
                Item = _items.ToArray(),
                Frames = _frames.ToArray(),
            };
            _items = null;
            _leafHandle = null;
            _leafKind = null;
            _leafFrame = null;
            _leafBox = null;
            _frames = null;
            _source = null;
            return made;
        }

        private int SlotOf(string handle)
        {
            if (!_slots.TryGetValue(handle, out int slot))
            {
                slot = _handles.Count;
                _slots[handle] = slot;
                _handles.Add(handle);

                if (4 * (slot + 1) > _handleBox.Length)
                {
                    Array.Resize(ref _handleBox, _handleBox.Length * 2);
                }

                _handleBox[4 * slot] = double.PositiveInfinity;
                _handleBox[4 * slot + 1] = double.PositiveInfinity;
                _handleBox[4 * slot + 2] = double.NegativeInfinity;
                _handleBox[4 * slot + 3] = double.NegativeInfinity;
            }

            return slot;
        }

        private void Grow(int slot, DisplayBox box)
        {
            if (!IsFiniteBox(box))
            {
                return;
            }

            _handleBox[4 * slot] = Math.Min(_handleBox[4 * slot], box.MinX);
            _handleBox[4 * slot + 1] = Math.Min(_handleBox[4 * slot + 1], box.MinY);
            _handleBox[4 * slot + 2] = Math.Max(_handleBox[4 * slot + 2], box.MaxX);
            _handleBox[4 * slot + 3] = Math.Max(_handleBox[4 * slot + 3], box.MaxY);
        }

        /// <summary>Gets whether a box has four finite coordinates and is not empty.</summary>
        internal static bool IsFiniteBox(DisplayBox box) =>
            Guard.IsFinite(box.MinX)
            && Guard.IsFinite(box.MinY)
            && Guard.IsFinite(box.MaxX)
            && Guard.IsFinite(box.MaxY)
            && box.MinX <= box.MaxX
            && box.MinY <= box.MaxY;

        /// <summary>
        /// Gets the visible box of an item under its own <see cref="DisplayItem2.BlockClip"/> or an enclosing parent
        /// clip (for parts of a clipped MTEXT), returning <see cref="DisplayBox.Empty"/> where the item misses the clip.
        /// </summary>
        internal static DisplayBox ClippedBounds(DisplayItem2 item, DisplayClipRegion clip)
        {
            DisplayClipRegion effective = item.BlockClip ?? clip;

            if (effective == null)
            {
                return item.Bounds;
            }

            DisplayBox clipped = item.VisibleBoundsIn(effective);
            return clipped.IsEmpty || !effective.Meets(clipped) ? DisplayBox.Empty : clipped;
        }

        /// <summary>
        /// Takes in a piece of text as leaves. A text made of parts (an MTEXT) gives its parts, one leaf each; a TrueType text
        /// outside an MTEXT is measured by its font's letters (<see cref="Measured"/>) where the display gave it a width of 0.6 of
        /// its height a letter.
        /// </summary>
        private void AddText(DisplayText2 text, int slot, bool top, DisplayClipRegion clip = null)
        {
            DisplayClipRegion effective = text.BlockClip ?? clip;
            IReadOnlyList<DisplayItem2> parts = text.Parts;

            if (parts != null)
            {
                if (ClippedBounds(text, effective).IsEmpty)
                {
                    return;
                }

                foreach (DisplayItem2 part in parts)
                {
                    if (part is DisplayText2 word)
                    {
                        AddText(word, slot, false, effective);
                    }
                    else
                    {
                        AddCurve(part, slot, effective);
                    }
                }

                return;
            }

            DisplayText2 shown = top ? Measured(text) : text;

            if (ClippedBounds(shown, effective).IsEmpty)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(text.Text))
            {
                CadTextFrame frame = CadTextFrame.Of(shown);

                if (frame.IsUsable)
                {
                    DisplayBox box = frame.Box();

                    if (IsFiniteBox(box))
                    {
                        _items.Add(text);
                        _leafHandle.Add(slot);
                        _leafKind.Add(TextLeaf);
                        _leafFrame.Add(_frames.Count);
                        _frames.Add(frame);
                        AddBox(box);
                    }
                }
            }
        }

        private void AddCurve(DisplayItem2 item, int slot, DisplayClipRegion clip = null)
        {
            byte kind;

            if (item is DisplayPolyline2)
            {
                kind = ChainLeaf;
            }
            else if (item is DisplaySegments2)
            {
                kind = SegmentsLeaf;
            }
            else if (item is DisplayArc2)
            {
                kind = ArcLeaf;
            }
            else if (item is DisplayFill2 fill && !fill.IsDisplayOnly)
            {
                kind = FillLeaf;
            }
            else
            {
                return;
            }

            DisplayBox box = ClippedBounds(item, clip);

            if (!IsFiniteBox(box))
            {
                return;
            }

            _items.Add(item);
            _leafHandle.Add(slot);
            _leafKind.Add(kind);
            _leafFrame.Add(-1);
            AddBox(box);
        }

        private void AddBox(DisplayBox box)
        {
            _leafBox.Add(box.MinX);
            _leafBox.Add(box.MinY);
            _leafBox.Add(box.MaxX);
            _leafBox.Add(box.MaxY);
        }

        /// <summary>The face a display text's font name stands for, made once for the name.</summary>
        internal static CadFontFace FaceNamed(string name)
        {
            lock (_faces)
            {
                if (!_faces.TryGetValue(name, out CadFontFace face))
                {
                    face = new CadFontFace(name, null, null, null);
                    _faces[name] = face;
                }

                return face;
            }
        }

        /// <summary>
        /// The text as the canvas will draw it where its font is a TrueType file the core reads: the width the letters' advances
        /// add up to (the longest line, at the text's height and width factor, as an MTEXT run is measured, <see cref="CadTextInk"/>)
        /// and the depth the font's descenders reach, in place of the display's guess of 0.6 of the height a letter and none.
        /// A text of an SHX font, whose strokes the display measured, one with parts and one whose font has no file is as it is.
        /// </summary>
        internal static DisplayText2 Measured(DisplayText2 text)
        {
            if (text.Strokes != null || string.IsNullOrEmpty(text.FontName) || !(text.Height > 0.0))
            {
                return text;
            }

            CadFontFace face = FaceNamed(text.FontName);
            CadTextInk ink = CadTextInk.Of(face, text.IsBold, text.IsItalic);
            GeometryHelper.Dxf.DxfTrueTypeFont file = ink.TrueType;

            if (file == null || !(file.Above > 0.0))
            {
                return text;
            }

            string words = text.Text ?? string.Empty;
            double widest = 0.0;
            double line = 0.0;
            int at = 0;

            while (at < words.Length)
            {
                if (words[at] == '\n')
                {
                    widest = Math.Max(widest, line);
                    line = 0.0;
                    at++;
                }
                else
                {
                    line += ink.Next(words, ref at).Advance;
                }
            }

            widest = Math.Max(widest, line);
            double below = double.IsNaN(file.Below) ? 0.0 : file.Below;
            var measured = new DisplayText2(
                text.Text,
                text.X,
                text.Y,
                text.Height,
                text.Rotation,
                text.WidthFactor,
                text.Horizontal,
                text.Vertical,
                text.Style,
                text.Handle,
                text.Layer,
                text.FontName,
                text.Oblique,
                text.IsBackward
            )
            {
                IsBold = text.IsBold,
                IsItalic = text.IsItalic,
                IsOfText = text.IsOfText,
                LinkedFamily = text.LinkedFamily,
                IsQuick = text.IsQuick,
                IsField = text.IsField,
            };
            measured.BlockClip = text.BlockClip;
            measured.SetMeasure(widest * text.Height * text.WidthFactor, text.Height * below / file.Above);
            return measured;
        }
    }
}
