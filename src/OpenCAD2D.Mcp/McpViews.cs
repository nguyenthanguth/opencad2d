using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The view a server keeps for a drawing it works on in its own process, a layout at a time, which <c>render_png</c> draws when it
    /// is given no box: what <c>zoom_window</c> and <c>zoom_object</c> set and <c>zoom_extents</c> clears. Nothing is written to the
    /// drawing; the view is the server's, as the app's canvas keeps its own.
    /// </summary>
    internal static class McpViews
    {
        private sealed class StepViews
        {
            public Dictionary<string, double[]> Undo;
            public Dictionary<string, double[]> Redo;
            public WeakReference<CadUndoStep> Previous;
            public WeakReference<CadUndoStep> Next;
        }

        private static readonly ConditionalWeakTable<CadDocument, Dictionary<string, double[]>> Views =
            new ConditionalWeakTable<CadDocument, Dictionary<string, double[]>>();

        private static readonly ConditionalWeakTable<CadSnapshot, Dictionary<string, double[]>> Snapshots =
            new ConditionalWeakTable<CadSnapshot, Dictionary<string, double[]>>();

        private static readonly ConditionalWeakTable<CadUndoStep, StepViews> Steps =
            new ConditionalWeakTable<CadUndoStep, StepViews>();

        private static string Key(string layout) => string.IsNullOrEmpty(layout) ? "MODEL" : layout.ToUpperInvariant();

        /// <summary>Gets the view kept for a layout as <c>[minX, minY, maxX, maxY]</c>; null where none is kept.</summary>
        public static double[] Get(CadDocument document, string layout) =>
            Views.TryGetValue(document, out Dictionary<string, double[]> kept)
            && kept.TryGetValue(Key(layout), out double[] box)
                ? box
                : null;

        /// <summary>Keeps a view for a layout; null clears it.</summary>
        public static void Set(CadDocument document, string layout, double[] box)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            Dictionary<string, double[]> kept = Views.GetOrCreateValue(document);

            if (box == null)
            {
                kept.Remove(Key(layout));
            }
            else
            {
                kept[Key(layout)] = box;
            }
        }

        /// <summary>Moves a kept view to the layout's new name after <c>rename_layout</c>.</summary>
        public static void Rename(CadDocument document, string from, string to)
        {
            if (document == null || !Views.TryGetValue(document, out Dictionary<string, double[]> kept))
            {
                return;
            }

            string oldKey = Key(from);
            string newKey = Key(to);

            if (string.Equals(oldKey, newKey, StringComparison.Ordinal))
            {
                return;
            }

            if (kept.TryGetValue(oldKey, out double[] box))
            {
                kept.Remove(oldKey);
                kept[newKey] = box;
            }
            else
            {
                kept.Remove(newKey);
            }
        }

        /// <summary>Drops views for layouts the document no longer holds.</summary>
        public static void Prune(CadDocument document)
        {
            if (document == null || !Views.TryGetValue(document, out Dictionary<string, double[]> kept))
            {
                return;
            }

            var live = new HashSet<string>(
                document.Spaces.Where(s => !s.IsBlockEditor).Select(s => Key(s.Name)),
                StringComparer.Ordinal
            );

            foreach (string key in kept.Keys.Where(k => !live.Contains(k)).ToList())
            {
                kept.Remove(key);
            }
        }

        /// <summary>Takes an independent copy of the views currently kept for a document.</summary>
        public static Dictionary<string, double[]> Capture(CadDocument document)
        {
            var copy = new Dictionary<string, double[]>(StringComparer.Ordinal);

            if (document != null && Views.TryGetValue(document, out Dictionary<string, double[]> kept))
            {
                foreach (KeyValuePair<string, double[]> entry in kept)
                {
                    copy[entry.Key] = (double[])entry.Value.Clone();
                }
            }

            return copy;
        }

        /// <summary>Replaces a document's kept views with a previously captured copy.</summary>
        public static void Restore(CadDocument document, Dictionary<string, double[]> saved)
        {
            if (document == null)
            {
                return;
            }

            if (saved == null || saved.Count == 0)
            {
                if (Views.TryGetValue(document, out Dictionary<string, double[]> existing))
                {
                    existing.Clear();
                }

                return;
            }

            Dictionary<string, double[]> kept = Views.GetOrCreateValue(document);
            kept.Clear();

            foreach (KeyValuePair<string, double[]> entry in saved)
            {
                kept[entry.Key] = (double[])entry.Value.Clone();
            }
        }

        /// <summary>Remembers a document's views alongside a snapshot.</summary>
        public static void Remember(CadDocument document, CadSnapshot snapshot)
        {
            if (snapshot != null)
            {
                Snapshots.Remove(snapshot);
                Snapshots.Add(snapshot, Capture(document));
            }
        }

        /// <summary>Restores the views remembered with a snapshot.</summary>
        public static void Restore(CadDocument document, CadSnapshot snapshot)
        {
            if (snapshot != null && Snapshots.TryGetValue(snapshot, out Dictionary<string, double[]> saved))
            {
                Restore(document, saved);
            }
            else
            {
                Prune(document);
            }
        }

        /// <summary>
        /// What a kept view follows: the space's layout, which stays through a rename, and not its block, which a sheet made in
        /// place of a deleted one takes over.
        /// </summary>
        public static object SheetOf(CadSpace space) => (object)space.Layout ?? space.Block;

        /// <summary>
        /// Remaps kept views after a free command may have renamed or deleted layouts (matched by each layout itself so swaps
        /// and multi-renames stay exact), drops those of the layouts deleted, a new one of the same name or not, then prunes
        /// layouts that no longer exist.
        /// </summary>
        public static void SyncLayouts(CadDocument document, Dictionary<object, string> beforeLayouts)
        {
            if (document == null)
            {
                return;
            }

            if (
                beforeLayouts != null
                && Views.TryGetValue(document, out Dictionary<string, double[]> kept)
                && kept.Count > 0
            )
            {
                var moved = new List<(string OldKey, string NewKey, double[] Box)>();
                var sheets = new HashSet<object>(document.Spaces.Where(s => !s.IsBlockEditor).Select(SheetOf));

                foreach (string gone in beforeLayouts.Where(l => !sheets.Contains(l.Key)).Select(l => l.Value))
                {
                    kept.Remove(Key(gone));
                }

                foreach (CadSpace space in document.Spaces.Where(s => !s.IsBlockEditor))
                {
                    if (
                        beforeLayouts.TryGetValue(SheetOf(space), out string oldName)
                        && !string.Equals(oldName, space.Name, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        string oldKey = Key(oldName);
                        string newKey = Key(space.Name);

                        if (kept.TryGetValue(oldKey, out double[] box))
                        {
                            moved.Add((oldKey, newKey, box));
                        }
                    }
                }

                if (moved.Count > 0)
                {
                    foreach ((string oldKey, _, _) in moved)
                    {
                        kept.Remove(oldKey);
                    }

                    foreach ((_, string newKey, double[] box) in moved)
                    {
                        kept[newKey] = box;
                    }
                }
            }

            Prune(document);
        }

        /// <summary>
        /// Records only the per-layout view changes of a step so undo and redo leave unrelated layouts untouched.
        /// When <paramref name="previous"/> is given, links the steps so a grouped undo or redo replays every step in the range.
        /// </summary>
        public static void RecordStep(
            CadUndoStep step,
            Dictionary<string, double[]> before,
            Dictionary<string, double[]> after,
            CadUndoStep previous = null
        )
        {
            if (step == null)
            {
                return;
            }

            var undo = new Dictionary<string, double[]>(StringComparer.Ordinal);
            var redo = new Dictionary<string, double[]>(StringComparer.Ordinal);
            var keys = new SortedSet<string>(StringComparer.Ordinal);

            if (before != null)
            {
                keys.UnionWith(before.Keys);
            }

            if (after != null)
            {
                keys.UnionWith(after.Keys);
            }

            foreach (string key in keys)
            {
                double[] oldBox = before != null && before.TryGetValue(key, out double[] b) ? b : null;
                double[] newBox = after != null && after.TryGetValue(key, out double[] a) ? a : null;

                if (!SameBox(oldBox, newBox))
                {
                    undo[key] = oldBox == null ? null : (double[])oldBox.Clone();
                    redo[key] = newBox == null ? null : (double[])newBox.Clone();
                }
            }

            bool hasLink = previous != null && !ReferenceEquals(previous, step);

            if (undo.Count == 0 && !hasLink)
            {
                Steps.Remove(step);
                return;
            }

            StepViews node = Steps.GetOrCreateValue(step);
            node.Undo = undo.Count > 0 ? undo : null;
            node.Redo = redo.Count > 0 ? redo : null;
            node.Previous = hasLink ? new WeakReference<CadUndoStep>(previous) : null;

            if (hasLink)
            {
                StepViews prevNode = Steps.GetOrCreateValue(previous);
                prevNode.Next = new WeakReference<CadUndoStep>(step);
            }
        }

        /// <summary>
        /// Applies recorded per-layout view deltas for every step undone from <paramref name="from"/> back to
        /// <paramref name="stopAt"/> (exclusive), then prunes removed layouts.
        /// </summary>
        public static void ApplyUndo(CadDocument document, CadUndoStep from, CadUndoStep stopAt)
        {
            if (document != null && from != null)
            {
                var seen = new HashSet<CadUndoStep>();
                CadUndoStep current = from;

                while (current != null && !ReferenceEquals(current, stopAt) && seen.Add(current))
                {
                    if (!Steps.TryGetValue(current, out StepViews recorded))
                    {
                        break;
                    }

                    ApplyDelta(document, recorded.Undo);
                    current =
                        recorded.Previous != null && recorded.Previous.TryGetTarget(out CadUndoStep prev) ? prev : null;
                }
            }

            Prune(document);
        }

        /// <summary>
        /// Applies recorded per-layout view deltas for every step redone from <paramref name="from"/> through
        /// <paramref name="last"/> (inclusive), then prunes removed layouts.
        /// </summary>
        public static void ApplyRedo(CadDocument document, CadUndoStep from, CadUndoStep last)
        {
            if (document != null && from != null)
            {
                var seen = new HashSet<CadUndoStep>();
                CadUndoStep current = from;

                while (current != null && seen.Add(current))
                {
                    if (!Steps.TryGetValue(current, out StepViews recorded))
                    {
                        break;
                    }

                    ApplyDelta(document, recorded.Redo);

                    if (ReferenceEquals(current, last))
                    {
                        break;
                    }

                    current = recorded.Next != null && recorded.Next.TryGetTarget(out CadUndoStep next) ? next : null;
                }
            }

            Prune(document);
        }

        private static void ApplyDelta(CadDocument document, Dictionary<string, double[]> delta)
        {
            if (delta == null || delta.Count == 0)
            {
                return;
            }

            Dictionary<string, double[]> kept = Views.GetOrCreateValue(document);

            foreach (KeyValuePair<string, double[]> entry in delta)
            {
                if (entry.Value == null)
                {
                    kept.Remove(entry.Key);
                }
                else
                {
                    kept[entry.Key] = (double[])entry.Value.Clone();
                }
            }
        }

        private static bool SameBox(double[] first, double[] second)
        {
            if (ReferenceEquals(first, second))
            {
                return true;
            }

            if (first == null || second == null || first.Length != second.Length)
            {
                return false;
            }

            double tol = Tolerance.Default.EqualPoint;

            for (int i = 0; i < first.Length; i++)
            {
                if (Math.Abs(first[i] - second[i]) > tol)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
