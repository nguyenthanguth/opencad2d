using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    public sealed partial class CadDocument
    {
        // A display list made before layers were switched off or frozen, kept beside the current one with the looks of the layers
        // it was drawn with and what the edits since touched: showing the layers again (LAYERP after LAYISO) patches it, which
        // copies its items, where patching the current list draws again every entity of the layers shown, 3 s for a drawing of
        // 38 000 entities and 1 100 000 items. It holds no item the space did not hold before the layers were hidden. In the
        // order the lists were kept in; the dictionary is looked up only.
        private readonly Dictionary<CadSpace, List<StaleDisplay>> _earlier =
            new Dictionary<CadSpace, List<StaleDisplay>>();

        // LAYISO, LAYISO again, then LAYERP twice comes back to two lists, and the one pushed out is the one that draws least.
        private const int MostEarlierLists = 3;

        // Under this much free memory none is kept.
        private const long LeastFreeMemory = 1536L << 20;

        // What an item of a list kept may hold where no other list shares it, taken high, so that nothing kept makes memory
        // short: the lists kept of drawings of 800 000 to 1 100 000 items were measured to hold 20 to 150 MB.
        private const long BytesAnItem = 1024L;

        // As many entities touched since a list was kept draw again as fast from the current list.
        private const int LeastTouchedToForget = 1000;

        /// <summary>Gets or sets how the bytes free now are asked for, for a test.</summary>
        internal Func<long> FreeMemory { get; set; } = CadFreeMemory.Bytes;

        /// <summary>How many kept lists have been weighed against the current one, each a walk of its runs, for a test.</summary>
        internal int EarlierListsWeighed { get; private set; }

        /// <summary>How many lists are kept from before layers were hidden, in every space.</summary>
        internal int EarlierDisplayCount => _earlier.Values.Sum(lists => lists.Count);

        /// <summary>
        /// Lets go of the lists kept from before layers were hidden, as a drawing that is no longer in front does: showing its
        /// layers again then draws their entities anew.
        /// </summary>
        internal void ForgetEarlierDisplays() => _earlier.Clear();

        private void ForgetEarlierDisplays(CadSpace space) => _earlier.Remove(space);

        // The drawing is read anew (an undo, a redo): what a list remembers of the objects it was drawn from would keep the
        // drawing left alive.
        private void ForgetEarlierSources()
        {
            foreach (List<StaleDisplay> lists in _earlier.Values)
            {
                foreach (StaleDisplay earlier in lists)
                {
                    earlier.List.SourceSpace = null;
                    earlier.List.BlockZCache = null;
                }
            }
        }

        private void KeepEarlier(CadSpace space, StaleDisplay entry)
        {
            if (space.IsBlockEditor || RefEdit != null)
            {
                return;
            }

            long free = FreeMemory();

            if (free < LeastFreeMemory)
            {
                ForgetEarlierDisplays();
                return;
            }

            // Nor a list that may hold more than what is free beyond that.
            if (free - LeastFreeMemory < entry.List.Count * BytesAnItem)
            {
                return;
            }

            if (!_earlier.TryGetValue(space, out List<StaleDisplay> lists))
            {
                lists = new List<StaleDisplay>();
                _earlier.Add(space, lists);
            }

            // One of the same looks takes the place of the one before, which has more behind it to draw again.
            lists.RemoveAll(other =>
                other == entry || (other.Looks.ChangedSince(entry.Looks).Count == 0 && other.Renamed.Count == 0)
            );
            lists.Add(entry);

            if (lists.Count > MostEarlierLists)
            {
                int least = 0;

                for (int i = 1; i < lists.Count; i++)
                {
                    if (lists[i].List.Items.Count < lists[least].List.Items.Count)
                    {
                        least = i;
                    }
                }

                lists.RemoveAt(least);
            }
        }

        // An edit: the lists kept are drawn again where it touched them. The current stale list, kept too, has been told already.
        private void FollowEarlier(
            CadSpace space,
            IEnumerable<string> handles,
            IReadOnlyList<string> renamed,
            StaleDisplay told
        )
        {
            if (!_earlier.TryGetValue(space, out List<StaleDisplay> lists))
            {
                return;
            }

            // Memory may have run short since they were kept.
            if (FreeMemory() < LeastFreeMemory)
            {
                ForgetEarlierDisplays();
                return;
            }

            List<string> touched = handles.ToList();

            for (int i = lists.Count - 1; i >= 0; i--)
            {
                StaleDisplay earlier = lists[i];

                if (earlier != told)
                {
                    earlier.Handles.UnionWith(touched);
                    earlier.Renamed.UnionWith(renamed);
                }

                if (earlier.Handles.Count > Math.Max(LeastTouchedToForget, earlier.List.RunCount / 4))
                {
                    lists.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// The list kept from before layers were hidden that draws fewer entities again than <paramref name="stale"/>, the
        /// current list an edit changed (null where there is none), with the layers it was drawn with otherwise; null where the
        /// current one is as good. A layout's is taken only where every layer is drawn as in it, in its viewports too.
        /// </summary>
        private StaleDisplay NearestEarlier(
            CadSpace space,
            DisplayBuilder builder,
            StaleDisplay stale,
            out HashSet<string> changed
        )
        {
            changed = null;

            // A current list with no layer to draw again is the nearest there is, and the one an edit has just kept is the
            // current one.
            if (
                (stale != null && stale.Layers.Count == 0)
                || (space.IsModel && stale == null)
                || !_earlier.TryGetValue(space, out List<StaleDisplay> lists)
                || (lists.Count == 1 && lists[0] == stale)
            )
            {
                return null;
            }

            if (FreeMemory() < LeastFreeMemory)
            {
                ForgetEarlierDisplays();
                return null;
            }

            int best = stale == null ? int.MaxValue : ToDrawAgain(stale.List, stale.Layers, stale.Handles);
            StaleDisplay nearest = null;
            CadLayerLooks now = builder.Looks;

            // The newest first, so that of two that draw as much the one with less behind it is taken.
            for (int i = lists.Count - 1; i >= 0; i--)
            {
                StaleDisplay earlier = lists[i];

                if (earlier == stale)
                {
                    continue;
                }

                HashSet<string> differs = now.ChangedSince(earlier.Looks);
                differs.UnionWith(earlier.Renamed);

                // A layout's viewports have looks of their own for the layers, which an edit changes by an edit that draws
                // everything again (VPLAYER) or writes the viewport (VPFREEZE): the layers the same, its list serves.
                if (!space.IsModel && differs.Count > 0)
                {
                    continue;
                }

                EarlierListsWeighed++;
                int again = ToDrawAgain(earlier.List, differs, earlier.Handles);

                if (again < best)
                {
                    best = again;
                    nearest = earlier;
                    changed = differs;
                }
            }

            if (nearest != null && changed.Count == 0)
            {
                // The list made of it draws every layer as it does, and stands for it from here on; one with layers drawn
                // otherwise (LAYON after LAYISO) stays, to be taken up again.
                lists.Remove(nearest);
            }

            return nearest;
        }

        // How many entities a patch of a list draws again, about: those that read one of the layers, and those named.
        private static int ToDrawAgain(DisplayList2 list, ICollection<string> layers, ICollection<string> handles)
        {
            int again = handles.Count;
            ulong mask = list.LayerMask(layers);

            if (mask == 0)
            {
                return again;
            }

            bool[] overflow = list.OverflowLayerSet(layers);

            for (int run = 0; run < list.RunCount; run++)
            {
                if (list.RunReadsLayer(run, mask, overflow))
                {
                    again++;
                }
            }

            return again;
        }
    }
}
