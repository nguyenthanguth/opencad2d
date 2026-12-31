using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    public sealed partial class DisplayList2
    {
        // What a run needs to be patched in place where layers are switched: where the entities of hidden layers inside its
        // references stand, and the layers its items do not tell of. In the order of the runs; most runs have none.
        private List<SpliceEntry> _splices;

        /// <summary>
        /// How the layers were drawn when the list was made, where its runs can be patched for layers switched alone: set on
        /// a drawing's own list of model space; null on any other.
        /// </summary>
        internal CadLayerLooks Looks;

        /// <summary>How many runs the patch that made the list took from the older list and filtered, for layers hidden.</summary>
        internal int FilteredRuns { get; private set; }

        /// <summary>How many runs the patch that made the list took from the older list and put the entities of layers shown into.</summary>
        internal int SplicedRuns { get; private set; }

        /// <summary>Whether items are being collected apart from the list, to be given their dashes.</summary>
        internal bool IsCapturing => _capture != null;

        /// <summary>Keeps what the run last closed holds for a patch of layers switched.</summary>
        internal void AddSplice(RunSplice splice) => AddSplice(_runCount - 1, splice);

        /// <summary>What a run holds for a patch of layers switched; null where it needs nothing.</summary>
        internal RunSplice SpliceOf(int run)
        {
            if (_splices == null)
            {
                return null;
            }

            int entry = FirstForRun(_splices, run);
            return entry < _splices.Count && _splices[entry].Run == run ? _splices[entry].Splice : null;
        }

        private void AddSplice(int run, RunSplice splice)
        {
            if (splice != null)
            {
                (_splices ?? (_splices = new List<SpliceEntry>())).Add(new SpliceEntry(run, splice));
            }
        }

        // The entries of a stretch of runs copied, but for those of runs left empty by a layer hidden.
        private void CopySplices(DisplayList2 from, int first, int last, ulong hiding, bool[] overflowHidden)
        {
            if (from._splices == null)
            {
                return;
            }

            for (
                int e = FirstForRun(from._splices, first);
                e < from._splices.Count && from._splices[e].Run <= last;
                e++
            )
            {
                SpliceEntry entry = from._splices[e];

                if (
                    (hiding == 0 && overflowHidden == null)
                    || !from.IsRunHiddenSingle(entry.Run, hiding, overflowHidden)
                )
                {
                    AddSplice(_runCount + entry.Run - first, entry.Splice);
                }
            }
        }

        /// <summary>The layers a run read, by their numbers, added to <paramref name="into"/>; false where they cannot all be told.</summary>
        internal bool TryGetRunLayers(int run, List<int> into)
        {
            ulong read = _runs[run].Layers;

            for (int bit = 0; bit < 63 && (read >> bit) != 0; bit++)
            {
                if ((read & (1UL << bit)) != 0)
                {
                    into.Add(bit);
                }
            }

            if ((read & OverflowLayerBit) == 0)
            {
                return true;
            }

            if (_overflowLayers == null)
            {
                return false;
            }

            int entry = FirstOverflowLayer(run);

            if (entry >= _overflowLayers.Count || _overflowLayers[entry].Run != run)
            {
                return false;
            }

            if (_overflowLayers[entry].ManyLayers == null)
            {
                into.Add(_overflowLayers[entry].SingleLayer);
            }
            else
            {
                into.AddRange(_overflowLayers[entry].ManyLayers);
            }

            return true;
        }

        /// <summary>The number of a layer in this list; false where no run read it.</summary>
        internal bool TryGetLayerNumber(string layer, out int number) => _layerBits.TryGetValue(layer, out number);

        /// <summary>How many clip frames and extents the list keeps apart from its items.</summary>
        internal int ApartCount => (_hiddenClipFrames?.Count ?? 0) + (_hiddenExtents?.Count ?? 0);

        /// <summary>
        /// Takes a run of an older list without the items of the layers given, those on them and, for the frozen among them,
        /// those in a reference on one, as drawing the entity with the layers hidden leaves it. The clip frames and extents the run keeps apart from its
        /// items are taken as they are: the layers they were drawn under are among its sensitive ones. False, with nothing
        /// done, where that cannot be told: the run keeps heights of no known layers.
        /// </summary>
        internal bool TryCopyRunWithout(
            DisplayList2 from,
            int run,
            ISet<string> hidden,
            ICollection<int> numbers,
            ISet<string> frozen,
            ICollection<int> frozenNumbers
        )
        {
            RunSplice old = from.SpliceOf(run);
            bool heights = from.TryGetRunZ(run, out _, out _);

            if ((old == null && from.HasFramesOrExtents(run)) || (heights && old?.Heights == null))
            {
                return false;
            }

            RunRecord record = from._runs[run];
            int start = _count;
            int end = record.Start + record.Count;

            for (int i = record.Start; i < end; i++)
            {
                DisplayItem2 item = from._items[i];

                if (!hidden.Contains(item.Layer ?? string.Empty) && !item.IsHiddenBy(frozen))
                {
                    AppendItems(from, i, 1);
                }
            }

            // The heights without the chains a hidden layer is in, as the entity drawn with the layers hidden would note them,
            // what a clip leaves out among them.
            LayerHeights[] chains = null;
            bool flat = false;

            if (old?.Heights != null)
            {
                // A chain goes where its last layer is hidden, or any of them frozen.
                chains = old
                    .Heights.Where(h => !numbers.Contains(h.Layers[h.Layers.Length - 1]) && !h.Layers.Any(frozenNumbers.Contains))
                    .ToArray();

                if (chains.Length > 0)
                {
                    double low = chains.Min(h => h.Min);
                    double high = chains.Max(h => h.Max);
                    flat = low == 0.0 && high == 0.0;

                    if (!flat)
                    {
                        AddRunZ(from.RunHandle(run), low, high);
                    }
                }
            }

            CopyFramesAndExtents(from, run);

            // What was taken out is not told apart entity by entity: showing the layers again in this run draws it whole.
            AddRunOf(from, run, start, record.Layers, new RunSplice(null, old?.Sensitive, true, flat, false, chains));
            NoteDropped(from, run);
            FilteredRuns++;
            return true;
        }

        private static bool Has<T>(List<T> entries, int run)
            where T : struct, IRunEntry
        {
            if (entries == null)
            {
                return false;
            }

            int entry = FirstForRun(entries, run);
            return entry < entries.Count && entries[entry].Run == run;
        }

        /// <summary>Takes out the insertion points under the handle of a run of an older list, for a run that is drawn again.</summary>
        internal void DropRunInsertions(DisplayList2 older, int run) => DropInsertions(older._runs[run].Handle, true);

        /// <summary>Takes items of an older list as they stand; the box is left to <see cref="EndPatch"/>.</summary>
        internal void AppendItems(DisplayList2 from, int start, int count)
        {
            if (count <= 0)
            {
                return;
            }

            if (_count + count > _items.Length)
            {
                GrowItems(_count + count);
            }

            Array.Copy(from._items, start, _items, _count, count);
            _hasText |= from._hasText;
            _count += count;
            _copiedWhole = true;
        }

        /// <summary>The first item of a run and how many it has.</summary>
        internal (int Start, int Count) RunItems(int run) => (_runs[run].Start, _runs[run].Count);

        /// <summary>Where a list stands before a run is made, to be put back where the run cannot be made so.</summary>
        internal (int Items, int Clips, int Extents, int Heights) Mark() =>
            (_count, _hiddenClipFrames?.Count ?? 0, _hiddenExtents?.Count ?? 0, _runZ?.Count ?? 0);

        /// <summary>Takes away what was added since <see cref="Mark"/>; no run has been closed since.</summary>
        internal void Rewind((int Items, int Clips, int Extents, int Heights) mark)
        {
            Array.Clear(_items, mark.Items, _count - mark.Items);
            _count = mark.Items;
            _hiddenClipFrames?.RemoveRange(mark.Clips, _hiddenClipFrames.Count - mark.Clips);
            _hiddenExtents?.RemoveRange(mark.Extents, _hiddenExtents.Count - mark.Extents);
            _hiddenBoundsByHandle = null;
            _runZ?.RemoveRange(mark.Heights, _runZ.Count - mark.Heights);
            _runInserted = false;
        }

        /// <summary>The heights kept for a run; false where it keeps none.</summary>
        internal bool TryGetRunZ(int run, out double minZ, out double maxZ)
        {
            minZ = 0.0;
            maxZ = 0.0;

            if (_runZ == null)
            {
                return false;
            }

            int entry = FirstRunZ(run);

            if (entry >= _runZ.Count || _runZ[entry].Run != run)
            {
                return false;
            }

            minZ = _runZ[entry].MinZ;
            maxZ = _runZ[entry].MaxZ;
            return true;
        }

        /// <summary>Whether a run keeps clip frames or extents apart from its items.</summary>
        internal bool HasFramesOrExtents(int run) => Has(_hiddenClipFrames, run) || Has(_hiddenExtents, run);

        /// <summary>Takes along the clip frames and the extents an older list keeps apart for a run, for the run being made.</summary>
        internal void CopyFramesAndExtents(DisplayList2 from, int run)
        {
            if (from._hiddenClipFrames != null)
            {
                for (
                    int e = from.FirstHiddenClipFrame(run);
                    e < from._hiddenClipFrames.Count && from._hiddenClipFrames[e].Run == run;
                    e++
                )
                {
                    EnsureHiddenClipFrames().Add(new HiddenClipFrame(_runCount, from._hiddenClipFrames[e].Frame));
                }
            }

            if (from._hiddenExtents != null)
            {
                for (
                    int e = from.FirstHiddenExtent(run);
                    e < from._hiddenExtents.Count && from._hiddenExtents[e].Run == run;
                    e++
                )
                {
                    HiddenExtent entry = from._hiddenExtents[e];
                    EnsureHiddenExtents().Add(new HiddenExtent(_runCount, entry.Handle, entry.Bounds));
                    _hiddenBoundsByHandle = null;
                }
            }
        }

        /// <summary>Closes a run made of an older list's: its handle, insertion points and reads, with the layers and splice given.</summary>
        internal void AddRunOf(
            DisplayList2 from,
            int run,
            int start,
            ulong layers,
            RunSplice splice,
            string[] moreReads = null,
            int[] overflow = null
        )
        {
            DisplayRun old = from.RunAt(run);
            string[] reads =
                moreReads == null ? old.Reads
                : old.Reads == null ? moreReads
                : old.Reads.Concat(moreReads).Distinct(System.StringComparer.OrdinalIgnoreCase).ToArray();
            int overflowSingle = -1;
            int[] overflowMany = null;

            if ((layers & OverflowLayerBit) != 0)
            {
                var numbers = new List<int>();

                if (from._overflowLayers != null && from.TryGetRunLayers(run, numbers))
                {
                    numbers.RemoveAll(n => n < 63);
                }

                if (overflow != null)
                {
                    numbers.AddRange(overflow);
                }

                int[] all = numbers.Distinct().ToArray();

                if (all.Length == 1)
                {
                    overflowSingle = all[0];
                }
                else if (all.Length > 1)
                {
                    overflowMany = all;
                }
            }

            _runInserted = false;
            AddRecord(
                old.Handle,
                start,
                _count - start,
                layers,
                reads,
                old.OwnReads,
                old.Inserted,
                overflowSingle,
                overflowMany
            );
            AddSplice(_runCount - 1, splice);
        }

        /// <summary>Notes that the run last closed was made by putting items into an older one.</summary>
        internal void NoteSpliced() => SplicedRuns++;

        private readonly struct SpliceEntry : IRunEntry
        {
            public SpliceEntry(int run, RunSplice splice)
            {
                Run = run;
                Splice = splice;
            }

            public int Run { get; }

            public RunSplice Splice { get; }
        }
    }

    /// <summary>
    /// What a run of a display list holds so that switching layers patches it: never changed once made, as runs copied from
    /// list to list share it.
    /// </summary>
    internal sealed class RunSplice
    {
        public RunSplice(int[] gaps, int[] sensitive, bool inexact, bool flat, bool whole, LayerHeights[] heights)
        {
            Flat = flat;
            Whole = whole;
            Heights = heights;
            Gaps = gaps;
            Sensitive = sensitive;
            Inexact = inexact;
        }

        /// <summary>
        /// For each entity of a hidden layer inside the run's references, in the order they are drawn, how many items of the
        /// run stand before it and the number of its layer; null for none.
        /// </summary>
        public int[] Gaps { get; }

        /// <summary>Whether the run noted heights, all of them nought, which it keeps no entry for.</summary>
        public bool Flat { get; }

        /// <summary>Whether the run is drawn whole whatever layer is switched: it draws a drawing referenced.</summary>
        public bool Whole { get; }

        /// <summary>The heights the run noted, apart for each chain of layers; null where they are not known so.</summary>
        public LayerHeights[] Heights { get; }

        /// <summary>The layers whose hiding cannot be told from the items alone: of attributes, and of entities that draw on other layers.</summary>
        public int[] Sensitive { get; }

        /// <summary>Whether the gaps do not tell of every hidden entity, so that showing a layer draws the run whole.</summary>
        public bool Inexact { get; }
    }

    /// <summary>The heights noted under one chain of layers, by their numbers in the list.</summary>
    internal readonly struct LayerHeights
    {
        public LayerHeights(int[] layers, double min, double max)
        {
            Layers = layers;
            Min = min;
            Max = max;
        }

        public int[] Layers { get; }

        public double Min { get; }

        public double Max { get; }

        public bool IsOf(List<int> chain)
        {
            if (chain.Count != Layers.Length)
            {
                return false;
            }

            for (int i = 0; i < Layers.Length; i++)
            {
                if (Layers[i] != chain[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
