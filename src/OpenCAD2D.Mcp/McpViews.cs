using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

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
            public Dictionary<string, double[]> Before;
            public Dictionary<string, double[]> After;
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

        /// <summary>Records the before/after views of a layout-changing undo step so undo and redo keep views aligned.</summary>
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

            Steps.Remove(step);
            Steps.Add(step, new StepViews { Before = before, After = after });
        }

        /// <summary>Applies the recorded view state for an undone or redone step, and prunes removed layouts.</summary>
        public static void ApplyStep(CadDocument document, CadUndoStep step, bool undo)
        {
            if (step != null && Steps.TryGetValue(step, out StepViews recorded))
            {
                Restore(document, undo ? recorded.Before : recorded.After);
            }

            Prune(document);
        }
    }
}
