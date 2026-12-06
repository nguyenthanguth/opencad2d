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
        /// Remaps kept views after a free command may have renamed or deleted layouts (matched by each layout's underlying
        /// block record so swaps and multi-renames stay exact), then prunes layouts that no longer exist.
        /// </summary>
        public static void SyncLayouts(CadDocument document, Dictionary<DxfBlockTableRecord, string> beforeLayouts)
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

                foreach (CadSpace space in document.Spaces.Where(s => !s.IsBlockEditor))
                {
                    if (
                        beforeLayouts.TryGetValue(space.Block, out string oldName)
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

        /// <summary>Records only the per-layout view changes of a step so undo and redo leave unrelated layouts untouched.</summary>
        public static void RecordStep(
            CadUndoStep step,
            Dictionary<string, double[]> before,
            Dictionary<string, double[]> after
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

            Steps.Remove(step);

            if (undo.Count > 0)
            {
                Steps.Add(step, new StepViews { Undo = undo, Redo = redo });
            }
        }

        /// <summary>Applies only the recorded per-layout view delta for an undone or redone step, and prunes removed layouts.</summary>
        public static void ApplyStep(CadDocument document, CadUndoStep step, bool undo)
        {
            if (document != null && step != null && Steps.TryGetValue(step, out StepViews recorded))
            {
                Dictionary<string, double[]> delta = undo ? recorded.Undo : recorded.Redo;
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

            Prune(document);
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
