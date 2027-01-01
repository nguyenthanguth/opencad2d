using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>BLOCKTOXREF and -BLOCKTOXREF, the Express Tools command: the references of a block made references of an xref.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// BLOCKTOXREF: every reference of a block of the drawing made a reference of an external reference of a drawing file
        /// that exists, attached under the file's name, the old block purged on request. A block DOOR replaced with door.dwg
        /// is renamed DOOR-OLD1 first, so that the xref takes its name; attributes of the references go, an xref having none.
        /// The drawing itself, a name an xref of another file has and a nested name a block of the drawing has are refused.
        /// Under VISRETAIN 1 a layer the xref brings takes the colour, linetype, lineweight, off, frozen, locked and plot
        /// settings of the drawing's layer the block drew on: x|WALL is red and off where WALL was. Yes to the purge also
        /// takes the layers, linetypes, styles and blocks only the block used.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockToXref(CadCommandContext c)
        {
            var old = new Ref<DxfBlockTableRecord>();

            foreach (
                CadPrompt prompt in AskBlock(c, CadTexts.Get("cmd.block-to-xref.select-a-block-to-be-replaced"), old)
            )
            {
                yield return prompt;
            }

            if (old.Value == null)
            {
                yield break;
            }

            string block = old.Value.Name;
            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.block-to-xref.select-an-xref-file"), block + ".dwg")
                .AllowingSpaces();
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            typed = typed.Length > 0 ? typed : block + ".dwg";

            if (typed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                yield break;
            }

            // Found, refused where it is the drawing itself and saved with the path as XATTACH does.
            string file = FileOf(c, typed, ".dwg");

            if (IsThisDrawing(c.Document, file))
            {
                c.Write(CadTexts.Get("cmd.block-to-xref.possible-circular-reference-to-current-drawing"));
                yield break;
            }

            DxfDatabase referenced = FileThere(c, file) ? c.Document.Xrefs.Read(file).Database : null;

            if (referenced == null)
            {
                c.Write(CadTexts.Get("cmd.block-to-xref.xref-operation-failed"));
                yield break;
            }

            DxfDatabase database = c.Database;
            string name = Path.GetFileNameWithoutExtension(file);

            if (!IsBlockName(name))
            {
                c.Write(CadTexts.Format("cmd.block-to-xref.invalid-xref-name", name));
                yield break;
            }

            if (
                database.BlockTable.Has(name)
                && database.BlockTable[name] is DxfBlockTableRecord existing
                && existing.IsFromExternalReference
                && !string.Equals(c.Document.Xrefs.Locate(existing.PathName), file, StringComparison.OrdinalIgnoreCase)
            )
            {
                c.Write(CadTexts.Format("cmd.block-to-xref.xref-names-another-file-give-this", name));
                yield break;
            }

            if (c.Document.Xrefs.FindNestedBlockConflict(referenced, Path.GetDirectoryName(file)) is string nested)
            {
                c.Write(CadTexts.Format("cmd.block-to-xref.error-name-conflict-between-nested-xref", nested));
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.block-to-xref.purge-unreferenced-items-when-finished"),
                new[] { "Yes", "No" },
                "Yes"
            );

            if (!c.Input.IsNone && !c.Input.Is("Yes") && !c.Input.Is("No"))
            {
                yield break;
            }

            bool purge = !c.Input.Is("No");
            string saved = new CadAttachRequest(c.Document, CadAttachKind.Xref, c.Session)
            {
                FileName = file,
            }.SavedPath;
            string from = block;

            // The xref takes the block's own name: the block is moved out of its way.
            if (string.Equals(block, name, StringComparison.OrdinalIgnoreCase))
            {
                int free = 1;

                while (database.BlockTable.Has(block + "-OLD" + free.ToString(CultureInfo.InvariantCulture)))
                {
                    free++;
                }

                from = block + "-OLD" + free.ToString(CultureInfo.InvariantCulture);
            }
            else if (database.BlockTable.Has(name) && !database.BlockTable[name].IsFromExternalReference)
            {
                int free = 1;

                while (database.BlockTable.Has(name + "-" + free.ToString(CultureInfo.InvariantCulture)))
                {
                    free++;
                }

                string other = name + "-" + free.ToString(CultureInfo.InvariantCulture);
                c.Write(CadTexts.Format("cmd.block-to-xref.there-is-already-a-standard-block", name));
                c.Write(CadTexts.Format("cmd.block-to-xref.using-instead", other));
                name = other;
            }

            int replaced = 0;
            bool kept = false;
            HashSet<string> used = NamesUsed(old.Value);
            var before = new HashSet<string>(database.LayerTable.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Block to xref", block, name) // not translated: the name of an edit, read by programs
                    {
                        RedefinesBlock = true,
                    },
                },
                s =>
                {
                    DxfBlockTableRecord source = s.Database.BlockTable[block];

                    if (from != block)
                    {
                        source.Name = from;
                    }

                    DxfBlockTableRecord xref = s.Database.BlockTable.Has(name)
                        ? s.Database.BlockTable[name]
                        : s.Database.AttachXref(saved, name);
                    CadXrefLayers.Bring(
                        s.Database,
                        name,
                        referenced,
                        true,
                        c.Document.Xrefs,
                        Path.GetDirectoryName(file)
                    );

                    if (s.Database.Visretain)
                    {
                        CarryLayers(s.Database, name, before, used);
                    }

                    List<DxfBlockReference> references = s
                        .Database.BlockTable.Where(b => !b.IsFromExternalReference && !b.IsDependent)
                        .SelectMany(b => b.OfType<DxfBlockReference>())
                        .Where(r => string.Equals(NamedBlock(r)?.Name, from, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    foreach (DxfBlockReference reference in references)
                    {
                        foreach (
                            DxfAttributeReference attribute in reference
                                .AttributeCollection.Cast<DxfAttributeReference>()
                                .ToList()
                        )
                        {
                            attribute.Erase();
                        }

                        reference.BlockTableRecord = xref;
                        replaced++;
                    }

                    if (purge)
                    {
                        try
                        {
                            source.Erase();
                        }
                        catch (InvalidOperationException)
                        {
                            kept = true;
                        }
                    }
                }
            );
            if (purge && !kept)
            {
                PurgeUsedBy(c, used);
            }

            c.Write(
                CadTexts.Format(
                    "cmd.block-to-xref.block-inserts-replaced-with-xref",
                    replaced.ToString(CultureInfo.InvariantCulture),
                    file
                )
            );

            if (kept)
            {
                c.Write(CadTexts.Format("cmd.block-to-xref.block-is-still-referenced-and-was", from));
            }
        }

        // What a block and the blocks in it name: "LAyers|WALL", "Blocks|KNOB", and so on, as PURGE calls the kinds.
        private static HashSet<string> NamesUsed(DxfBlockTableRecord block)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var open = new Stack<DxfBlockTableRecord>();
            open.Push(block);

            while (open.Count > 0)
            {
                foreach (DxfEntity entity in open.Pop())
                {
                    Add(entity);

                    if (entity is DxfBlockReference reference)
                    {
                        foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                        {
                            Add(attribute);
                        }

                        if (NamedBlock(reference) is DxfBlockTableRecord nested && seen.Add(nested.Name))
                        {
                            used.Add("Blocks|" + nested.Name);
                            open.Push(nested);
                        }
                    }
                }
            }

            return used;

            void Add(DxfEntity entity)
            {
                used.Add("LAyers|" + entity.Layer);
                used.Add("LTypes|" + entity.Linetype);

                if (entity is DxfDBText text)
                {
                    used.Add("textSTyles|" + text.TextStyleName);
                }
                else if (entity is DxfMText words)
                {
                    used.Add("textSTyles|" + words.TextStyleName);
                }
                else if (entity is DxfDimension dimension)
                {
                    used.Add("Dimstyles|" + dimension.DimensionStyleName);
                }
            }
        }

        // The layers the attach made, x|WALL, given the drawing's own settings of WALL, or of x$0$WALL where the block's came
        // bound, and marked as changed by the drawing, so that a reload keeps them.
        private static void CarryLayers(DxfDatabase database, string xref, HashSet<string> before, HashSet<string> used)
        {
            var own = used.Where(u => u.StartsWith("LAyers|", StringComparison.Ordinal))
                .Select(u => u.Substring("LAyers|".Length))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (DxfLayerTableRecord made in database.LayerTable.ToList())
            {
                string prefix = xref + "|";

                if (before.Contains(made.Name) || !made.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string layer = made.Name.Substring(prefix.Length);
                string bound = xref + "$";
                string name = own.FirstOrDefault(n =>
                    n.StartsWith(bound, StringComparison.OrdinalIgnoreCase)
                    && n.EndsWith("$" + layer, StringComparison.OrdinalIgnoreCase)
                ) ?? own.FirstOrDefault(n => string.Equals(n, layer, StringComparison.OrdinalIgnoreCase));

                if (name == null || !database.LayerTable.Has(name))
                {
                    continue;
                }

                DxfLayerTableRecord local = database.LayerTable[name];
                int changed = 0;
                Carry(CadXrefLayers.Off, made.IsOff != local.IsOff, () => made.IsOff = local.IsOff);
                Carry(CadXrefLayers.Frozen, made.IsFrozen != local.IsFrozen, () => made.IsFrozen = local.IsFrozen);
                Carry(CadXrefLayers.Locked, made.IsLocked != local.IsLocked, () => made.IsLocked = local.IsLocked);
                Carry(
                    CadXrefLayers.Color,
                    made.ColorIndex != local.ColorIndex || made.TrueColor != local.TrueColor,
                    () =>
                    {
                        made.ColorIndex = local.ColorIndex;
                        made.TrueColor = local.TrueColor;
                    }
                );
                Carry(
                    CadXrefLayers.Linetype,
                    !string.Equals(made.LinetypeName, local.LinetypeName, StringComparison.OrdinalIgnoreCase),
                    () => made.LinetypeName = local.LinetypeName
                );
                Carry(CadXrefLayers.LineWeight, made.LineWeight != local.LineWeight, () =>
                    made.LineWeight = local.LineWeight
                );
                Carry(CadXrefLayers.Plot, made.IsPlottable != local.IsPlottable, () =>
                    made.IsPlottable = local.IsPlottable
                );
                // A drawing that plots by colour keeps no plot style on a layer.

                if (!database.PlotStyleMode)
                {
                    made.PlotStyleName = local.PlotStyleName;
                }

                if (changed != 0)
                {
                    CadXrefLayers.Mark(made, changed);
                }

                void Carry(int bit, bool differs, Action write)
                {
                    if (differs)
                    {
                        write();
                        changed |= bit;
                    }
                }
            }
        }

        // PURGE of the names the replaced block used, pass after pass, so that what only nested blocks used goes too.
        private static void PurgeUsedBy(CadCommandContext c, HashSet<string> used)
        {
            var kinds = new List<string> { "Blocks", "LAyers", "LTypes", "textSTyles", "Dimstyles" };

            while (true)
            {
                List<List<KeyValuePair<string, DxfDBObject>>> unused = UnusedOfKinds(
                    c.Database,
                    kinds,
                    "*",
                    true,
                    EditedBlockName(c.Document)
                );
                var chosen = new List<KeyValuePair<string[], string>>();

                for (int k = 0; k < kinds.Count; k++)
                {
                    string[] kind = PurgeKinds.First(p => p[0] == kinds[k]);
                    chosen.AddRange(
                        unused[k]
                            .Where(item => used.Contains(kinds[k] + "|" + item.Key))
                            .Select(item => new KeyValuePair<string[], string>(kind, item.Key))
                    );
                }

                if (chosen.Count == 0 || !ErasePurged(c, chosen))
                {
                    return;
                }
            }
        }
    }
}
