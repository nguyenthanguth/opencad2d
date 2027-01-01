using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>EXOFFSET, the Express Tools command: several curves offset, with Multiple, Options and Undo.</summary>
    internal static partial class CadCommands
    {
        private const string ExOffsetDistanceKey = "exoffset.distance";
        private const string ExOffsetLayerKey = "exoffset.layer";
        private static readonly string[] ExOffsetLayers = { "Source", "Current" };
        private static readonly string[] GapTypes = { "Normal", "Fillet", "Chamfer" };

        /// <summary>
        /// EXOFFSET: one distance or through points for every curve selected, one side asked for each; Multiple goes on from
        /// the curve made last, Options sets the distance, the layer of the new curves and OFFSETGAPTYPE. Two lines selected
        /// at a distance of 5 give one new line each; Undo takes back the last one. Shift held as the side is picked goes on
        /// from the curve just made, Ctrl erases the curve offset, and a copy made where one made before lies is deleted.
        /// </summary>
        private static IEnumerable<CadPrompt> ExOffset(CadCommandContext c)
        {
            WriteExOffsetSettings(c);

            foreach (CadPrompt prompt in ExOffsetDistance(c))
            {
                yield return prompt;
            }

            if (c.Input.Kind == CadInputKind.Keyword && !c.Input.Is("Through"))
            {
                yield break;
            }

            var marks = new List<ExOffsetMark>();
            var made = new ExOffsetMade();

            while (true)
            {
                foreach (
                    CadPrompt prompt in c.SelectObjectsOf(
                        CadTexts.Get("cmd.ex-offset.select-object-s-to-offset"),
                        CadEdits.CanOffset,
                        new[] { "Options", "Undo" }
                    )
                )
                {
                    yield return prompt;
                }

                if (c.Input.Is("Options"))
                {
                    foreach (CadPrompt prompt in ExOffsetOptions(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    TakeBackExOffset(c, marks);
                    continue;
                }

                List<string> sources = c.Selected.ToList();

                if (sources.Count == 0)
                {
                    yield break;
                }

                c.Write(CadTexts.Plural("cmd.ex-offset.object-s-found", sources.Count));

                foreach (string picked in sources)
                {
                    foreach (CadPrompt prompt in ExOffsetOne(c, picked, marks, made))
                    {
                        yield return prompt;
                    }
                }

                c.Document.Selection.Clear();
            }
        }

        // The sides of one curve: once, or with Multiple, or Shift at a pick, again from the curve made, until Enter.
        private static IEnumerable<CadPrompt> ExOffsetOne(
            CadCommandContext c,
            string source,
            List<ExOffsetMark> marks,
            ExOffsetMade made
        )
        {
            bool multiple = false;
            bool shifted = false;
            var chain = new Stack<string>();

            while (true)
            {
                double distance = c.Remembered(ExOffsetDistanceKey, -1.0);
                string ask =
                    distance < 0.0
                        ? CadTexts.Get("cmd.common.specify-through-point")
                        : CadTexts.Get("cmd.ex-offset.side-to-offset");
                c.Write(
                    multiple
                        ? CadTexts.Get("cmd.ex-offset.enter-ends-the-multiple-offsets-a")
                        : CadTexts.Get("cmd.ex-offset.hold-shift-at-the-side-to")
                );
                yield return CadPrompt.ForPoint(
                    ask,
                    null,
                    multiple ? new[] { "Options", "Undo" } : new[] { "Multiple", "Options", "Undo" }
                );

                if (c.Input.Is("Multiple"))
                {
                    multiple = true;
                    continue;
                }

                if (c.Input.Is("Options"))
                {
                    foreach (CadPrompt prompt in ExOffsetOptions(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    TakeBackExOffset(c, marks);

                    // With Multiple, or after Shift, the curve before the one taken back is offset on.
                    if (!multiple && !shifted)
                    {
                        yield break;
                    }

                    source = chain.Count > 0 ? chain.Pop() : source;
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                c.OpenUndoStep();
                bool current = c.Remembered(ExOffsetLayerKey, 0.0) != 0.0;
                bool again = c.Input.Shift;
                bool erase = c.Input.Control;
                // A savepoint is the whole drawing saved, so one for each pick made 4 000 offsets save it 4 000 times. A pick
                // that only adds its copy needs none: erasing the copy takes it back.
                CadGroupMark mark =
                    !erase && OnlyAdds(c, made, source, c.Input.Point, distance) ? null : c.Document.MarkGroup();
                string copy = OffsetOne(c, source, c.Input.Point, distance, false, current);
                shifted |= again;

                if (copy != null)
                {
                    marks.Add(new ExOffsetMark(mark, copy));
                    chain.Push(source);

                    if (erase && c.Document.FindEntity(source) is DxfEntity old)
                    {
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, source) }, s => old.Erase());
                    }

                    source = copy;
                    RemoveExOffsetDuplicates(c, made, copy);
                }

                if (!multiple && !again)
                {
                    yield break;
                }
            }
        }

        // What takes one pick back: the savepoint before it, or the copy it added where it did nothing else.
        private readonly struct ExOffsetMark
        {
            internal ExOffsetMark(CadGroupMark savepoint, string copy)
            {
                Savepoint = savepoint;
                Copy = copy;
            }

            internal CadGroupMark Savepoint { get; }

            internal string Copy { get; }
        }

        // Whether the offset to come adds one curve and no more: none lies where a copy made before does, which is deleted.
        private static bool OnlyAdds(
            CadCommandContext c,
            ExOffsetMade made,
            string source,
            GeoPoint2 side,
            double distance
        )
        {
            IReadOnlyList<DxfCurve> curves = OffsetCurves(c.Session, source, side, distance, quiet: true);
            return curves != null
                && curves.Count == 1
                && (curves[0] is DxfXline || curves[0] is DxfRay || !Alike(c, made, curves[0].GeometricExtents).Any());
        }

        // Half of it is how far apart two ends may be: AutoCAD's fuzz of 1E-8.
        private const double ExOffsetFuzz = 2E-8;

        private static IEnumerable<string> Alike(CadCommandContext c, ExOffsetMade made, GeoAabb3 box) =>
            made.At(box, ExOffsetFuzz).Where(handle => c.Document.FindEntity(handle) != null);

        // The boxes of the copies made, found by where their corner lies: each of 16 000 picks looked through all of them,
        // 2.9 s of the 7.4 s the picks took.
        private sealed class ExOffsetMade
        {
            // The side of a cell, far wider than the fuzz: a box within the fuzz of another lies in its cell or in the next.
            private const double Cell = 1E-3;

            private readonly Dictionary<(double, double), List<(int Order, string Handle, GeoAabb3 Box)>> _cells =
                new Dictionary<(double, double), List<(int Order, string Handle, GeoAabb3 Box)>>();

            private int _count;

            internal void Add(string handle, GeoAabb3 box)
            {
                (double, double) key = (Math.Floor(box.Min.X / Cell), Math.Floor(box.Min.Y / Cell));

                if (!_cells.TryGetValue(key, out List<(int, string, GeoAabb3)> held))
                {
                    _cells[key] = held = new List<(int, string, GeoAabb3)>();
                }

                held.Add((_count++, handle, box));
            }

            // The handles of the copies of this box, in the order they were made.
            internal List<string> At(GeoAabb3 box, double fuzz)
            {
                var found = new List<(int Order, string Handle)>();
                double x = Math.Floor((box.Min.X - fuzz) / Cell);
                double y = Math.Floor((box.Min.Y - fuzz) / Cell);
                double lastX = Math.Floor((box.Min.X + fuzz) / Cell);
                double lastY = Math.Floor((box.Min.Y + fuzz) / Cell);

                for (double i = x; ; i = lastX)
                {
                    for (double j = y; ; j = lastY)
                    {
                        if (_cells.TryGetValue((i, j), out List<(int Order, string Handle, GeoAabb3 Box)> held))
                        {
                            foreach ((int order, string handle, GeoAabb3 other) in held)
                            {
                                if (
                                    Math.Abs(other.Min.X - box.Min.X) <= fuzz
                                    && Math.Abs(other.Min.Y - box.Min.Y) <= fuzz
                                    && Math.Abs(other.Max.X - box.Max.X) <= fuzz
                                    && Math.Abs(other.Max.Y - box.Max.Y) <= fuzz
                                )
                                {
                                    found.Add((order, handle));
                                }
                            }
                        }

                        if (j == lastY)
                        {
                            break;
                        }
                    }

                    if (i == lastX)
                    {
                        break;
                    }
                }

                return found.OrderBy(f => f.Order).Select(f => f.Handle).ToList();
            }
        }

        // What EXOFFSET made that lies exactly where the copy just made does, of the same properties, is deleted, as AutoCAD's
        // EXOFFSET does after every offset: OVERKILL's exact duplicates, nothing combined. Only those of the copy's box can be
        // such, so that 10 000 offsets compare boxes rather than run OVERKILL over all of them 10 000 times. An XLINE or a ray
        // has no box and is left, as OVERKILL leaves it.
        private static void RemoveExOffsetDuplicates(CadCommandContext c, ExOffsetMade made, string copy)
        {
            DxfEntity newest = c.Document.FindEntity(copy);

            if (newest == null || newest is DxfXline || newest is DxfRay)
            {
                return;
            }

            GeoAabb3 box = newest.GeometricExtents;

            List<string> alike = Alike(c, made, box).ToList();
            made.Add(copy, box);

            if (alike.Count == 0)
            {
                return;
            }

            alike.Add(copy);
            CadOverkillResult removed = CadOverkill.Run(
                c,
                alike,
                new CadOverkillSettings
                {
                    Tolerance = ExOffsetFuzz,
                    OptimizePolylines = false,
                    CombinePartialOverlaps = false,
                    CombineEndToEnd = false,
                    MaintainAssociativity = false,
                }
            );
            int count = removed.Duplicates + removed.Overlaps;

            if (count > 0)
            {
                c.Write(CadTexts.Plural("cmd.ex-offset.duplicate-s-deleted", count));
            }
        }

        private static void TakeBackExOffset(CadCommandContext c, List<ExOffsetMark> marks)
        {
            if (marks.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.common.completely-undone"));
                return;
            }

            ExOffsetMark last = marks[marks.Count - 1];
            marks.RemoveAt(marks.Count - 1);

            if (last.Savepoint != null)
            {
                c.Document.BackTo(last.Savepoint);
            }
            else if (c.Document.FindEntity(last.Copy) is DxfEntity copy)
            {
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, last.Copy) }, s => copy.Erase());
            }
        }

        private static void WriteExOffsetSettings(CadCommandContext c)
        {
            double distance = c.Remembered(ExOffsetDistanceKey, -1.0);
            c.Write(
                CadTexts.Format(
                    "cmd.ex-offset.settings-distance-layer-gaptype",
                    distance < 0.0 ? "Through" : Length(c, distance),
                    ExOffsetLayers[(int)c.Remembered(ExOffsetLayerKey, 0.0)].ToUpperInvariant(),
                    GapTypes[(int)Kept(c.Session, OffsetGapTypeKey, 0.0)]
                )
            );
        }

        // Asks the distance until it is Through, Enter or above nought; leaves the last answer in c.Input.
        private static IEnumerable<CadPrompt> ExOffsetDistance(CadCommandContext c)
        {
            while (true)
            {
                double distance = c.Remembered(ExOffsetDistanceKey, -1.0);
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.common.specify-offset-distance"),
                    keywords: new[] { "Through" },
                    defaultValue: distance < 0.0 ? "Through" : Length(c, distance)
                );

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (c.Input.Is("Through"))
                {
                    c.Remember(ExOffsetDistanceKey, -1.0);
                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number > c.Session.Tolerance.EqualPoint)
                {
                    c.Remember(ExOffsetDistanceKey, c.Input.Number);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            }
        }

        private static IEnumerable<CadPrompt> ExOffsetOptions(CadCommandContext c)
        {
            WriteExOffsetSettings(c);

            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.ex-offset.specify-an-option-to-set"),
                    new[] { "Distance", "Layer", "Gaptype" }
                );

                if (c.Input.Is("Distance"))
                {
                    foreach (CadPrompt prompt in ExOffsetDistance(c))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Layer"))
                {
                    int layer = (int)c.Remembered(ExOffsetLayerKey, 0.0);
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.ex-offset.specify-layer-for-new-objects"),
                        ExOffsetLayers,
                        ExOffsetLayers[layer]
                    );
                    layer = Chosen(c, ExOffsetLayers, layer);

                    if (layer >= 0)
                    {
                        c.Remember(ExOffsetLayerKey, layer);
                    }
                }
                else if (c.Input.Is("Gaptype"))
                {
                    int gap = (int)Kept(c.Session, OffsetGapTypeKey, 0.0);
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.ex-offset.specify-gap-type"),
                        GapTypes,
                        GapTypes[gap]
                    );
                    gap = Chosen(c, GapTypes, gap);

                    if (gap >= 0)
                    {
                        c.Remember(OffsetGapTypeKey, gap);
                    }
                }
                else
                {
                    yield break;
                }
            }
        }
    }
}
