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

            var marks = new List<CadGroupMark>();
            var made = new List<string>();

            while (true)
            {
                foreach (
                    CadPrompt prompt in c.SelectObjectsOf(
                        "Select object(s) to offset",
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

                c.Write(sources.Count + " object(s) found.");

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
            List<CadGroupMark> marks,
            List<string> made
        )
        {
            bool multiple = false;
            bool shifted = false;
            var chain = new Stack<string>();

            while (true)
            {
                double distance = c.Remembered(ExOffsetDistanceKey, -1.0);
                string ask = distance < 0.0 ? "Specify through point" : "Side to offset";
                c.Write(
                    multiple
                        ? "Press <enter> to exit multiple mode; Ctrl+Pick to erase source object."
                        : "Shift+Pick for multiple; Ctrl+Pick to erase source object."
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
                CadGroupMark mark = c.Document.MarkGroup();
                bool current = c.Remembered(ExOffsetLayerKey, 0.0) != 0.0;
                bool again = c.Input.Shift;
                bool erase = c.Input.Control;
                string copy = OffsetOne(c, source, c.Input.Point, distance, false, current);
                shifted |= again;

                if (copy != null)
                {
                    marks.Add(mark);
                    chain.Push(source);

                    if (erase && c.Document.FindEntity(source) is DxfEntity old)
                    {
                        c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Erased, source) }, s => old.Erase());
                    }

                    source = copy;
                    made.Add(copy);
                    RemoveExOffsetDuplicates(c, made);
                }

                if (!multiple && !again)
                {
                    yield break;
                }
            }
        }

        // What EXOFFSET made that lies exactly where a newer one of its objects does, of the same properties, is deleted, as
        // AutoCAD's EXOFFSET does after every offset: OVERKILL's exact duplicates, nothing combined.
        private static void RemoveExOffsetDuplicates(CadCommandContext c, List<string> made)
        {
            made.RemoveAll(h => c.Document.FindEntity(h) == null);

            if (made.Count < 2)
            {
                return;
            }

            CadOverkillResult removed = CadOverkill.Run(
                c,
                made,
                new CadOverkillSettings
                {
                    // Half of it is how far apart two ends may be: AutoCAD's fuzz of 1E-8.
                    Tolerance = 2E-8,
                    OptimizePolylines = false,
                    CombinePartialOverlaps = false,
                    CombineEndToEnd = false,
                    MaintainAssociativity = false,
                }
            );
            int count = removed.Duplicates + removed.Overlaps;

            if (count > 0)
            {
                c.Write("Removed " + count.ToString(CultureInfo.InvariantCulture) + " duplicate object(s).");
                made.RemoveAll(h => c.Document.FindEntity(h) == null);
            }
        }

        private static void TakeBackExOffset(CadCommandContext c, List<CadGroupMark> marks)
        {
            if (marks.Count == 0)
            {
                c.Write("Command has been completely undone.");
                return;
            }

            TakeBackLast(c, marks);
        }

        private static void WriteExOffsetSettings(CadCommandContext c)
        {
            double distance = c.Remembered(ExOffsetDistanceKey, -1.0);
            c.Write(
                "Settings: Distance = "
                    + (distance < 0.0 ? "Through" : Length(c, distance))
                    + ",  Layer = "
                    + ExOffsetLayers[(int)c.Remembered(ExOffsetLayerKey, 0.0)].ToUpperInvariant()
                    + ", Gaptype = "
                    + GapTypes[(int)Kept(c.Session, OffsetGapTypeKey, 0.0)]
            );
        }

        // Asks the distance until it is Through, Enter or above nought; leaves the last answer in c.Input.
        private static IEnumerable<CadPrompt> ExOffsetDistance(CadCommandContext c)
        {
            while (true)
            {
                double distance = c.Remembered(ExOffsetDistanceKey, -1.0);
                yield return CadPrompt.ForDistance(
                    "Specify offset distance",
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

                c.Write("Value must be positive and nonzero.");
            }
        }

        private static IEnumerable<CadPrompt> ExOffsetOptions(CadCommandContext c)
        {
            WriteExOffsetSettings(c);

            while (true)
            {
                yield return CadPrompt.ForKeyword("Specify an option to set", new[] { "Distance", "Layer", "Gaptype" });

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
                        "Specify layer for new objects",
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
                    yield return CadPrompt.ForKeyword("Specify gap type", GapTypes, GapTypes[gap]);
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
