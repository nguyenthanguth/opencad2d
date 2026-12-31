using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // Switching layers patches the runs that read them without drawing them whole. Layers hidden: the items on them, and in
    // references on them, are left out. Layers shown: the entity is walked again, its references alone, and only the entities
    // of the layers shown are drawn, each where the run noted it stood. A block of 400 000 items with 40 000 on the layer shown
    // draws 40 000. Where that cannot be proven the same as drawing the entity, it is drawn whole.
    internal sealed partial class DisplayBuilder
    {
        /// <summary>Gets or sets whether the lists this builder makes of model space are patched so: a drawing's own builder.</summary>
        internal bool Splices { get; set; }

        // What the run being drawn will keep: the gaps, the layers its items do not tell of, and whether the gaps are all.
        private int _runStart;
        private List<int> _runGaps;
        private List<long> _runSensitive;
        private List<RunPoint> _runPoints;
        private bool _runInexact;

        // The layers of the entity being drawn and of what it stands in, by their numbers in the list, the outermost first:
        // hiding any of them hides it.
        private readonly List<int> _chain = new List<int>();

        // The names of the layers of the chain, beside their numbers.
        private readonly List<string> _chainNames = new List<string>();

        // The heights noted by the run, apart for each chain of layers, so that the run's heights without a layer can be told.
        // What the chain last noted under stands apart until another chain notes: a run of one entity, most runs, puts
        // nothing in the list and makes nothing.
        private readonly List<LayerHeights> _runHeights = new List<LayerHeights>();
        private readonly List<int> _noting = new List<int>();
        private double _notedMin;
        private double _notedMax;
        private bool _noted;
        private int _chainStamp;
        private int _notedStamp;

        // Set where a run holds what its items cannot be told apart in: a drawing referenced.
        private bool _runWhole;

        // Set while a run is walked to put the entities of layers shown into it.
        private SpliceWalk _walk;

        /// <summary>What a patch knows of the layers it changed, where its runs can be patched for them.</summary>
        private sealed class LayerSplice
        {
            public DisplayList2 Older;

            /// <summary>The numbers of the layers hidden since the older list, and their names.</summary>
            public readonly HashSet<int> Hidden = new HashSet<int>();

            public readonly HashSet<string> HiddenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>Those of them that were frozen, not switched off: they hide what stands in a reference on one too.</summary>
            public readonly HashSet<int> Frozen = new HashSet<int>();

            public readonly HashSet<string> FrozenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The numbers of the layers hidden in this list, since when does not matter.</summary>
            public readonly HashSet<int> Gone = new HashSet<int>();

            /// <summary>The numbers of the layers shown since.</summary>
            public readonly HashSet<int> Shown = new HashSet<int>();

            /// <summary>The numbers of the layers changed otherwise: their runs are drawn whole.</summary>
            public readonly HashSet<int> Other = new HashSet<int>();

            /// <summary>The layers hidden in the older list or in this one: those an entity a walk acts on can be on.</summary>
            public readonly HashSet<string> Acting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>
            /// For each block the places of the entities a walk goes to; an empty array for a block it passes over. Apart for a
            /// block under a reference whose layer acts, where the entities of layer 0 are gone to as well.
            /// </summary>
            public readonly Dictionary<(DxfBlockTableRecord Block, bool Zero), int[]> Places =
                new Dictionary<(DxfBlockTableRecord Block, bool Zero), int[]>();

            public readonly List<int> Layers = new List<int>();
        }

        private sealed class SpliceWalk
        {
            public LayerSplice Splice;
            public int[] Gaps;
            public int NextGap;

            /// <summary>The items of the older run, and how many of them are taken.</summary>
            public int OldStart;

            public int OldCount;
            public int Taken;

            /// <summary>Set while an entity of a layer shown is drawn, as any entity is.</summary>
            public bool Drawing;

            public bool Failed;

            /// <summary>The dimensions and tables walked into: what is drawn in one on another layer goes with its layer.</summary>
            public readonly List<(string Name, int Number)> Owners = new List<(string Name, int Number)>();

            /// <summary>The layers of the references walked into, outermost first.</summary>
            public readonly List<string> References = new List<string>();

            public void CopyUpTo(DisplayList2 list, int offset)
            {
                if (offset < Taken || offset > OldCount)
                {
                    Failed = true;
                    return;
                }

                list.AppendItems(Splice.Older, OldStart + Taken, offset - Taken);
                Taken = offset;
            }
        }

        // The layers changed, sorted by what a patch can do for them; null where the runs are drawn whole.
        private LayerSplice SpliceFor(
            DisplayList2 older,
            IReadOnlyCollection<string> changedLayers,
            ICollection<string> renamedFrom
        )
        {
            if (
                older?.Looks == null
                || changedLayers == null
                || changedLayers.Count == 0
                || (renamedFrom != null && renamedFrom.Count > 0)
            )
            {
                return null;
            }

            var splice = new LayerSplice { Older = older };
            CadLayerLooks now = Looks;

            foreach (string name in older.Looks.HiddenLayers)
            {
                splice.Acting.Add(name);
            }

            foreach (string name in now.HiddenLayers)
            {
                splice.Acting.Add(name);

                if (older.TryGetLayerNumber(name, out int gone))
                {
                    splice.Gone.Add(gone);
                }
            }

            foreach (string name in changedLayers)
            {
                if (!older.TryGetLayerNumber(name, out int number))
                {
                    continue;
                }

                if (
                    !older.Looks.TryGet(name, out CadLayerLooks.Look was)
                    || !now.TryGet(name, out CadLayerLooks.Look @is)
                )
                {
                    splice.Other.Add(number);
                    continue;
                }

                // What a reference on a layer off holds on others may take its colour, lineweight, linetype and plot (ByBlock):
                // one of these changed in the same step as the layer is switched off or on, its runs are drawn whole.
                bool alike = @is.DrawsAs(was);

                if (was.Visible && !@is.Visible && (@is.Frozen || alike))
                {
                    splice.Hidden.Add(number);
                    splice.HiddenNames.Add(name);

                    if (@is.Frozen)
                    {
                        splice.Frozen.Add(number);
                        splice.FrozenNames.Add(name);
                    }
                }
                else if (!was.Visible && @is.Visible && (was.Frozen || alike))
                {
                    splice.Shown.Add(number);
                }
                else
                {
                    // A layer of the same looks, or of others: drawn whole, as before.
                    splice.Other.Add(number);
                }
            }

            return splice;
        }

        /// <summary>
        /// Makes a run of the list from the older list's run of the same entity, the layers switched put right in it; false,
        /// with nothing done, where the entity has to be drawn.
        /// </summary>
        private bool TrySplice(
            LayerSplice splice,
            int run,
            DxfEntity entity,
            DxfItem item,
            Frame root,
            DisplayList2 list
        )
        {
            DisplayList2 older = splice.Older;
            List<int> layers = splice.Layers;
            layers.Clear();

            if (older.RunItems(run).Count == 0 || !older.TryGetRunLayers(run, layers))
            {
                return false;
            }

            bool hides = false,
                shows = false;

            foreach (int layer in layers)
            {
                if (splice.Other.Contains(layer))
                {
                    return false;
                }

                hides |= splice.Hidden.Contains(layer);
                shows |= splice.Shown.Contains(layer);
            }

            if (hides == shows)
            {
                return false;
            }

            // A run that read no layer left shown draws nothing, whatever its entity is: it is emptied, with no entity or block
            // read. On a drawing of 309 000 objects LAYISO leaves 12 000 references and 7 000 dimensions so, and asking each
            // whether it shows something took 150 ms. A drawing referenced is left to be drawn.
            if (hides && older.SpliceOf(run)?.Whole != true && layers.TrueForAll(splice.Gone.Contains))
            {
                list.EmptyRun(older, run);
                return true;
            }

            return hides ? TryHide(splice, run, entity, item, list) : TryShow(splice, run, entity, item, root, list);
        }

        private bool TryHide(LayerSplice splice, int run, DxfEntity entity, DxfItem item, DisplayList2 list)
        {
            RunSplice kept = splice.Older.SpliceOf(run);

            // An entity gone with its layer takes what it drew on others: the items alone tell that where those are gone too.
            if (
                kept != null
                && (
                    kept.Whole
                    || kept.Sensitive?.Any(p => splice.Hidden.Contains((int)(p >> 32)) && !splice.Gone.Contains((int)p))
                        == true
                )
            )
            {
                return false;
            }

            // An entity on a hidden layer itself goes whole, with its insertion points: drawn, it is passed over at once. A
            // reference on a layer switched off keeps what it holds on others.
            DxfEntity drawn = entity ?? _glance.At(item);
            string layer = drawn.Layer;

            if (layer == null)
            {
                return false;
            }

            string name = Prefixed(layer);

            if (
                splice.HiddenNames.Contains(name)
                && (splice.FrozenNames.Contains(name) || !(drawn is DxfBlockReference || drawn is DxfMLeader))
            )
            {
                return false;
            }

            // The points of values stand behind the reference's own, which a dimension puts last.
            if (kept?.Points != null && !(drawn is DxfBlockReference || drawn is DxfTable))
            {
                return false;
            }

            int before = list.Count;

            if (
                !list.TryCopyRunWithout(
                    splice.Older,
                    run,
                    splice.HiddenNames,
                    splice.Hidden,
                    splice.FrozenNames,
                    splice.Frozen
                )
            )
            {
                return false;
            }

            // A reference on a layer off that is left with nothing keeps no insertion point, as when it is drawn.
            if (list.Count == before && !IsDrawnLayer(name))
            {
                list.DropRunInsertions(splice.Older, run);
            }

            return true;
        }

        private bool TryShow(LayerSplice splice, int run, DxfEntity entity, DxfItem item, Frame root, DisplayList2 list)
        {
            DisplayList2 older = splice.Older;
            RunSplice kept = older.SpliceOf(run);

            if (kept?.Gaps == null || kept.Inexact)
            {
                return false;
            }

            (int start, int count) = older.RunItems(run);
            var walk = new SpliceWalk
            {
                Splice = splice,
                Gaps = kept.Gaps,
                OldStart = start,
                OldCount = count,
            };
            var mark = list.Mark();
            bool frames = older.HasFramesOrExtents(run);
            list.CopyFramesAndExtents(older, run);
            var copied = list.Mark();
            StartRun(list);
            _walk = walk;

            try
            {
                Draw(entity ?? _glance.At(item), root, list, null);

                if (!walk.Failed)
                {
                    walk.CopyUpTo(list, count);
                }
            }
            catch (Exception exception) when (!IsBuildCancellation(exception))
            {
                walk.Failed = true;
            }
            finally
            {
                _walk = null;
            }

            var made = list.Mark();

            // Every gap met, every old item taken, and nothing of what a run keeps apart from its items mixed or gained.
            bool heights = older.TryGetRunZ(run, out double minZ, out double maxZ);

            if (
                walk.Failed
                || walk.NextGap != walk.Gaps.Length
                || (frames && (made.Clips != copied.Clips || made.Extents != copied.Extents))
            )
            {
                // The values drawn in the try added insertion points, which the drawing of the whole adds again.
                list.Rewind(mark);
                list.DropRunInsertions(older, run);
                return false;
            }

            (ulong oldLayers, ulong noted) = (older.RunAt(run).Layers, _runLayers);
            List<int> overflow = null;

            if (_runOverflowSingle >= 0)
            {
                overflow =
                    _runOverflowMany != null && _runOverflowMany.Count > 0
                        ? new List<int>(_runOverflowMany)
                        : new List<int> { _runOverflowSingle };
            }

            // The heights by chain, where the older run kept them: without them a layer hidden later cannot be taken out.
            KeepNoted();
            LayerHeights[] chains = kept.Heights == null ? null : kept.Heights.Concat(_runHeights).ToArray();
            _runHeights.Clear();

            // The heights of the run as drawn whole: what the older run noted, its own or nought, and what was drawn now.
            bool noted0 = heights || kept.Flat;
            double low = heights ? minZ : 0.0;
            double high = heights ? maxZ : 0.0;

            if (_runHasZ)
            {
                low = noted0 ? Math.Min(low, _runMinZ) : _runMinZ;
                high = noted0 ? Math.Max(high, _runMaxZ) : _runMaxZ;
                noted0 = true;
            }

            _runHasZ = noted0;
            _runMinZ = low;
            _runMaxZ = high;

            if (noted0 && (low != 0.0 || high != 0.0))
            {
                list.AddRunZ(older.RunHandle(run), low, high);
            }

            list.AddRunOf(
                older,
                run,
                _runStart,
                oldLayers | noted,
                TakeRunSplice(kept.Sensitive, chains, true, kept.Points),
                _runReads?.ToArray(),
                overflow?.ToArray()
            );
            list.NoteSpliced();
            return true;
        }

        // What a run is told as it is drawn, emptied for the next.
        private void StartRun(DisplayList2 list)
        {
            _runStart = list.Count;
            _runLayers = 0;
            _runOverflowSingle = -1;
            _runOverflowMany?.Clear();
            _runReads = null;
            _runReadsIndex = null;
            _runOwnReads = 0;
            _runHasZ = false;
            _runMinZ = 0.0;
            _runMaxZ = 0.0;
            _runGaps = null;
            _runSensitive = null;
            _runPoints = null;
            _runInexact = false;
            _runWhole = false;
            _chain.Clear();
            _chainNames.Clear();
            _runHeights.Clear();
            _noted = false;
            _chainStamp++;
        }

        // The splice of the run just drawn, the sensitive layers of the run it was made from kept; null where there is none.
        private RunSplice TakeRunSplice(
            long[] older = null,
            LayerHeights[] chains = null,
            bool spliced = false,
            RunPoint[] points = null
        )
        {
            if (older != null)
            {
                foreach (long pair in older)
                {
                    NoteSensitive(pair);
                }
            }

            bool flat = _runHasZ && _runMinZ == 0.0 && _runMaxZ == 0.0;

            // The heights by chain are kept where the run keeps any of the rest, or heights other than nought and more layers
            // than one: a run of one layer is emptied whole where that is hidden.
            bool several =
                (_runLayers & (_runLayers - 1)) != 0 || (_runOverflowMany != null && _runOverflowMany.Count > 0);
            bool heights = _runHasZ && !flat && several;

            if (
                _runGaps == null
                && _runSensitive == null
                && _runPoints == null
                && points == null
                && !_runInexact
                && !_runWhole
                && !heights
            )
            {
                return null;
            }

            KeepNoted();
            return new RunSplice(
                _runGaps?.ToArray(),
                _runSensitive?.ToArray(),
                _runInexact,
                flat,
                _runWhole,
                spliced ? chains : _runHeights.ToArray(),
                    // Those of values shown now stand behind the older ones, as in the list's table.
                    points == null
                        ? _runPoints?.ToArray()
                    : _runPoints == null ? points
                    : points.Concat(_runPoints).ToArray()
            );
        }

        private void PushChain(int layer, string name)
        {
            _chain.Add(layer);
            _chainNames.Add(name);
            _chainStamp++;
        }

        private void PopChain(int depth)
        {
            if (_chain.Count > depth)
            {
                _chain.RemoveRange(depth, _chain.Count - depth);
                _chainNames.RemoveRange(depth, _chainNames.Count - depth);
                _chainStamp++;
            }
        }

        // A height noted, under the chain of layers of what notes it.
        private void NoteChainHeight(double z)
        {
            // A curve of the space, in no chain: its run is of one layer and keeps no heights by chain.
            if (_chain.Count == 0)
            {
                return;
            }

            if (_notedStamp != _chainStamp || !_noted)
            {
                _notedStamp = _chainStamp;

                if (!_noted || !SameLayers(_noting, _chain))
                {
                    KeepNoted();
                    _noting.Clear();
                    _noting.AddRange(_chain);
                    _noted = true;
                    _notedMin = z;
                    _notedMax = z;
                    return;
                }
            }

            _notedMin = Math.Min(_notedMin, z);
            _notedMax = Math.Max(_notedMax, z);
        }

        private static bool SameLayers(List<int> one, List<int> other)
        {
            if (one.Count != other.Count)
            {
                return false;
            }

            for (int i = 0; i < one.Count; i++)
            {
                if (one[i] != other[i])
                {
                    return false;
                }
            }

            return true;
        }

        // Puts what was noted last among the run's heights, with what its chain noted before.
        private void KeepNoted()
        {
            if (!_noted)
            {
                return;
            }

            _noted = false;

            for (int i = 0; i < _runHeights.Count; i++)
            {
                LayerHeights held = _runHeights[i];

                if (held.IsOf(_noting))
                {
                    _runHeights[i] = new LayerHeights(
                        held.Layers,
                        Math.Min(held.Min, _notedMin),
                        Math.Max(held.Max, _notedMax)
                    );
                    return;
                }
            }

            _runHeights.Add(new LayerHeights(_noting.ToArray(), _notedMin, _notedMax));
        }

        private void NoteSensitive(long pair)
        {
            _runSensitive = _runSensitive ?? new List<long>(2);

            if (!_runSensitive.Contains(pair))
            {
                _runSensitive.Add(pair);
            }
        }

        // An insertion point of a value, with the layers that take it away.
        private void NotePoint(double x, double y)
        {
            if (_building != null)
            {
                (_runPoints ?? (_runPoints = new List<RunPoint>(2))).Add(new RunPoint(_chain.ToArray(), x, y));
            }
        }

        // An entity of a hidden layer inside a reference: where it would stand among the items of the run.
        private void NoteGap(int layer, DisplayList2 list)
        {
            if (list.IsCapturing)
            {
                _runInexact = true;
                return;
            }

            _runGaps = _runGaps ?? new List<int>(8);
            _runGaps.Add(list.Count - _runStart);
            _runGaps.Add(layer);
        }

        // What an entity drew that the items alone would not tell a layer hidden takes away: a dimension or a leader goes whole
        // with its layer, whatever layers its pieces are on.
        private void NoteSensitivity(DxfEntity entity, DisplayList2 list, int from, int depth)
        {
            // An entity drawn by a tool left no layer in the chain: its run is drawn whole.
            if (entity is DxfBlockReference || entity is DxfAttributeReference || _chain.Count <= depth)
            {
                return;
            }

            NoteSensitivity(_chainNames[depth], _chain[depth], list, from);
        }

        // A layer is sensitive where what an entity on it drew is partly on others: noted with each of those.
        private void NoteSensitivity(string own, int number, DisplayList2 list, int from)
        {
            string last = own;

            for (int i = from; i < list.Count; i++)
            {
                string layer = list.Items[i].Layer;

                if (!ReferenceEquals(layer, last) && !string.Equals(layer, own, StringComparison.OrdinalIgnoreCase))
                {
                    last = layer;
                    NoteSensitive((long)number << 32 | (uint)_building.LayerIndex(layer ?? "0"));
                }
            }
        }

        // What Draw does while a run is walked: nothing is drawn but the entities of layers shown; references are gone into.
        private void Walk(DxfEntity entity, Frame frame, DisplayList2 list, string forcedHandle, bool shown)
        {
            SpliceWalk walk = _walk;

            if (walk.Failed || entity == null || frame.Depth > MaxDepth || CadTextBorders.IsBorder(entity))
            {
                return;
            }

            LayerSlot slot = LayerSlotOf(entity, frame);
            NoteLayer(slot);
            LayerState state = slot.State;
            bool hidden = state != null && !state.Visible;
            bool wasHidden = walk.Splice.Older.Looks.TryGet(slot.Shared, out CadLayerLooks.Look was) && !was.Visible;
            // A reference on a layer that was off and was gone into left no gap for itself: it is walked as one shown.
            bool wasThrough = wasHidden && !was.Frozen && (shown || entity.Visible) && ShowedThroughOff(entity);

            if (wasThrough && ((hidden && state.Frozen) || !(entity is DxfBlockReference)))
            {
                walk.Failed = true;
                return;
            }

            if ((hidden || wasHidden) && !wasThrough)
            {
                // The next gap has to be this entity's. One that was not noted, or a value of an INSERT shown, whose insertion
                // point would be out of its order, is left to a drawing of the whole.
                if (
                    frame.Depth == 0
                    || !wasHidden
                    || walk.NextGap + 1 >= walk.Gaps.Length
                    || walk.Gaps[walk.NextGap + 1] != slot.Index
                    || (!hidden && entity is DxfAttributeReference)
                )
                {
                    walk.Failed = true;
                    return;
                }

                walk.CopyUpTo(list, walk.Gaps[walk.NextGap]);
                walk.NextGap += 2;

                if (walk.Failed)
                {
                    return;
                }

                if (hidden && (state.Frozen || !ShowsThroughOff(entity)))
                {
                    NoteHiddenLayers(entity);
                    NoteGap(slot.Index, list);
                    return;
                }

                int from = list.Count;
                walk.Drawing = true;

                try
                {
                    Draw(entity, frame, list, forcedHandle, shown);
                }
                finally
                {
                    walk.Drawing = false;
                }

                for (int i = walk.References.Count - 1; i >= 0; i--)
                {
                    MarkReferenceItems(list, from, walk.References[i]);
                }

                foreach ((string name, int number) in walk.Owners)
                {
                    NoteSensitivity(name, number, list, from);
                }

                return;
            }

            // A dimension and a table are drawn by their blocks, which are walked as any other.
            if (entity is DxfDimension || entity is DxfTable)
            {
                if (PassesOver(entity, walk.Splice.Acting.Contains(slot.Shared)))
                {
                    return;
                }

                walk.Owners.Add((slot.Shared, slot.Index));
                int depth = _chain.Count;

                try
                {
                    DrawEntity(entity, frame, list, forcedHandle, shown);
                }
                finally
                {
                    walk.Owners.RemoveAt(walk.Owners.Count - 1);
                    PopChain(depth);
                }

                return;
            }

            if (
                entity is DxfBlockReference reference
                && !PassesOver(entity, walk.Splice.Acting.Contains(slot.Shared))
                && (shown || entity.Visible)
            )
            {
                string handle = forcedHandle ?? frame.RootHandle ?? entity.Handle ?? string.Empty;
                DisplayStyle style = StyleOf(entity, frame, state);
                bool read = reference.TryReadForDisplay(out DxfBlockReference.DisplayRead placing);
                walk.References.Add(slot.Shared);
                int depth = _chain.Count;
                PushChain(slot.Index, slot.Shared);

                try
                {
                    DrawInsert(reference, read, placing, frame, list, handle, slot.Shared, style);
                }
                finally
                {
                    walk.References.RemoveAt(walk.References.Count - 1);
                    PopChain(depth);
                }
            }
        }

        // The places in a block of the entities a walk goes to: those on a layer hidden before or now, and the references that
        // hold one. A block it goes to nothing in is passed over whole. Under a reference whose layer acts, layer 0 is that one.
        private int[] PlacesOf(DxfBlockTableRecord block, BlockContent content, bool zero)
        {
            if (content == null)
            {
                return null;
            }

            Dictionary<(DxfBlockTableRecord Block, bool Zero), int[]> places = _walk.Splice.Places;

            if (places.TryGetValue((block, zero), out int[] found))
            {
                return found;
            }

            // A block that holds itself through others finds nothing the second time round.
            places[(block, zero)] = Array.Empty<int>();
            var list = new List<int>();

            for (int i = 0; i < content.Entities.Count; i++)
            {
                DxfEntity entity = content.Entities[i];

                try
                {
                    if (
                        ActsOn(entity, zero)
                        || (
                            (entity is DxfBlockReference || entity is DxfDimension || entity is DxfTable)
                            && !PassesOver(entity, ActsOn(entity, zero))
                        )
                    )
                    {
                        list.Add(i);
                    }
                }
                catch (Exception exception) when (!IsBuildCancellation(exception))
                {
                    list.Add(i);
                }
            }

            found = list.ToArray();
            places[(block, zero)] = found;
            return found;
        }

        // Whether a reference, a dimension or a table holds nothing a walk acts on, in its block or among its values, so that the
        // walk need not place it. A dimension drawn by another picture than its own, at an annotation scale, and found to hold
        // nothing here, leaves a gap not met, and its run is drawn whole.
        private bool PassesOver(DxfEntity entity, bool zero)
        {
            DxfBlockTableRecord block;

            if (entity is DxfBlockReference reference)
            {
                foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                {
                    if (ActsOn(attribute, zero))
                    {
                        return false;
                    }
                }

                block = reference.BlockTableRecord;

                if (block != null && block.IsFromExternalReference)
                {
                    return false;
                }
            }
            else
            {
                block = entity is DxfDimension dimension ? dimension.DimBlock : ((DxfTable)entity).BlockTableRecord;
            }

            return block != null && PlacesOf(block, ContentOf(block), zero)?.Length == 0;
        }

        // An entity on layer 0 of a block stands on a reference's layer, which the walk looks at before it goes into it.
        private bool ActsOn(DxfEntity entity, bool zero)
        {
            string layer = entity?.Layer;
            return layer != null && (layer == "0" ? zero : _walk.Splice.Acting.Contains(Prefixed(layer)));
        }
    }
}
