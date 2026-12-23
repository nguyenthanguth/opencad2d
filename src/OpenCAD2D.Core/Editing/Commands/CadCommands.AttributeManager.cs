using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// BATTMAN, AutoCAD's Block Attribute Manager: the attribute definitions of a block listed, moved up and down, edited and
    /// removed in the window's dialog, then written into the block on Apply or OK; Sync writes them and brings every INSERT of
    /// the block in line as ATTSYNC does. All of it is one undo step, BATTMAN's, whatever buttons were pressed (the steps of
    /// Apply join the first, as in any dialog, <see cref="CadDocument"/>'s <c>InDialog</c>). AutoCAD has no command-line form of it, and neither has this.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// BATTMAN: the manager on the block of an INSERT selected first, else on the first block with attributes; Select
        /// block asks "Select a block:" and shows the manager again on the block picked. OK writes what is left to write.
        /// </summary>
        private static IEnumerable<CadPrompt> AttributeManager(CadCommandContext c)
        {
            List<string> blocks = AttributedBlocks(c.Database);

            if (blocks.Count == 0)
            {
                c.Write("This drawing contains no attributed blocks.");
                yield break;
            }

            string name = blocks[0];

            if (
                c.PreSelected.Count > 0
                && c.Document.FindEntity(c.PreSelected[0]) is DxfBlockReference first
                && first.BlockTableRecord != null
            )
            {
                string effective = CadDynamicBlocks.NameOf(first);
                string matched = blocks.FirstOrDefault(b =>
                    string.Equals(b, effective, StringComparison.OrdinalIgnoreCase)
                );

                if (matched != null)
                {
                    name = matched;
                }
            }

            // The tags the INSERTs still carry for definitions renamed by an Apply that left them alone, kept across Select block.
            var unsynced = new Dictionary<string, CadUnsyncedTags>(StringComparer.OrdinalIgnoreCase);
            c.ClearsSelection = c.PreSelected.Count > 0;

            while (true)
            {
                var request = new CadAttributeManagerRequest(c.Document, c.Session.AttributeManager, blocks);
                request.Unsynced = unsynced;
                Load(c, request, name);
                request.Applying = sync => ApplyDefinitions(c, request, sync);
                request.Showing = block =>
                {
                    ApplyDefinitions(c, request, request.Settings.ApplyToExistingReferences);

                    if (blocks.Contains(block))
                    {
                        Load(c, request, block);
                    }
                };
                request.Comparing = () => CompareDefinitions(c, request, out _, out _, out _, out _);
                request.Reverting = () => Load(c, request, request.Block);

                request.Action = CadDialogAction.Cancel;
                bool asked = false;

                // The manager is one undo step, each Apply a step joined to it; one that fails is taken back alone.
                c.Document.InDialog(() =>
                {
                    asked = c.Session.Request("BATTMAN", c.Document, request);
                    request.Applying = null;
                    request.Showing = null;
                    request.Comparing = null;
                    request.Reverting = null;

                    // OK writes what is left to write, and so does Select block before the block picked is shown.
                    if (asked && request.Action != CadDialogAction.Cancel)
                    {
                        ApplyDefinitions(c, request, request.Settings.ApplyToExistingReferences);
                    }
                });

                if (!asked)
                {
                    c.Write("BATTMAN is a dialog, and there is no window to show it in: use ATTSYNC and -ATTEDIT.");
                    yield break;
                }

                if (request.Action != CadDialogAction.SelectBlock)
                {
                    yield break;
                }

                // Select block: what was changed is applied (above), then the block picked is shown.
                name = request.Block;

                while (true)
                {
                    yield return CadPrompt.ForEntity("Select a block");

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        break;
                    }

                    if (
                        c.Document.FindEntity(c.Input.Handles[0]) is DxfBlockReference picked
                        && picked.BlockTableRecord != null
                    )
                    {
                        string effective = CadDynamicBlocks.NameOf(picked);
                        string matched = blocks.FirstOrDefault(b =>
                            string.Equals(b, effective, StringComparison.OrdinalIgnoreCase)
                        );

                        if (matched != null)
                        {
                            name = matched;
                            break;
                        }
                    }

                    c.Write("That object is not a block with attributes.");
                }
            }
        }

        /// <summary>The blocks a user names that hold attribute definitions, in ordinal order of their names.</summary>
        private static List<string> AttributedBlocks(DxfDatabase database) =>
            NamedBlocks(database).Where(b => b.OfType<DxfAttributeDefinition>().Any()).Select(b => b.Name).ToList();

        /// <summary>The rows of a block's attribute definitions read into a request, with the INSERTs of the block counted.</summary>
        private static void Load(CadCommandContext c, CadAttributeManagerRequest request, string name)
        {
            DxfBlockTableRecord record = c.Database.BlockTable[name];
            request.Block = record.Name;
            request.Rows.Clear();

            foreach (DxfAttributeDefinition definition in record.OfType<DxfAttributeDefinition>())
            {
                request.Rows.Add(RowOf(definition));
            }

            List<KeyValuePair<DxfBlockTableRecord, DxfBlockReference>> inserts = InsertsOf(c.Database, record.Name);
            request.FoundInDrawing = inserts.Count;
            string space = c.Document.CurrentSpace.Block.Name;
            request.FoundInCurrentSpace = inserts.Count(p =>
                string.Equals(p.Key.Name, space, StringComparison.OrdinalIgnoreCase)
            );
            request.FoundInModelSpace = inserts.Count(p =>
                string.Equals(p.Key.Name, DxfBlockTableRecord.ModelSpace, StringComparison.OrdinalIgnoreCase)
            );
        }

        /// <summary>A row of the manager of an attribute definition as the drawing has it.</summary>
        private static CadAttributeDefinitionRow RowOf(DxfAttributeDefinition definition) =>
            new CadAttributeDefinitionRow
            {
                Handle = definition.Handle,
                Tag = definition.Tag,
                Prompt = definition.Prompt ?? string.Empty,
                Default = definition.TextString ?? string.Empty,
                Invisible = definition.Invisible,
                Constant = definition.Constant,
                Verify = definition.Verifiable,
                Preset = definition.Preset,
                LockPosition = definition.LockPositionInBlock,
                MultipleLines = definition.IsMTextAttributeDefinition,
                TextStyle = definition.TextStyleName,
                Justification = definition.Justify,
                Height = definition.Height,
                Rotation = definition.Rotation,
                Backwards = definition.IsMirroredInX,
                UpsideDown = definition.IsMirroredInY,
                WidthFactor = definition.WidthFactor,
                Oblique = definition.Oblique,
                BoundaryWidth = definition.IsMTextAttributeDefinition
                    ? definition.MTextAttributeDefinition?.Width ?? 0.0
                    : 0.0,
                Layer = definition.Layer,
                Linetype = definition.Linetype,
                ColorIndex =
                    definition.Color.IsByLayer ? 256
                    : definition.Color.IsByBlock ? 0
                    : definition.Color.ColorIndex,
                LineWeight = (int)definition.LineWeight,
            };

        /// <summary>The text options and properties of a row as a row of the Enhanced Attribute Editor, which the editor's own writing writes.</summary>
        private static CadAttributeRow TextOf(CadAttributeDefinitionRow row) =>
            new CadAttributeRow
            {
                Value = row.Default,
                TextStyle = row.TextStyle,
                Justification = row.Justification,
                Height = row.Height,
                Rotation = row.Rotation,
                Backwards = row.Backwards,
                UpsideDown = row.UpsideDown,
                WidthFactor = row.WidthFactor,
                Oblique = row.Oblique,
                Layer = row.Layer,
                Linetype = row.Linetype,
                ColorIndex = row.ColorIndex,
                LineWeight = row.LineWeight,
            };

        private static bool SameDefinition(CadAttributeDefinitionRow a, CadAttributeDefinitionRow b) =>
            a.Tag == b.Tag
            && a.Prompt == b.Prompt
            && a.Invisible == b.Invisible
            && a.Verify == b.Verify
            && a.Preset == b.Preset
            && a.LockPosition == b.LockPosition
            && Same(TextOf(a), TextOf(b));

        /// <summary>
        /// Writes the rows of a request into its block, one undo step: each definition changed set as its row says, those of
        /// no row erased, and the definitions put in the order of the rows; then, where <paramref name="sync"/> says so, every
        /// INSERT of the block brought in line as ATTSYNC brings it. The rows are read again. Nothing is written where nothing
        /// changed and nothing is to be synchronized; a tag not of one word is refused, said why.
        /// </summary>
        private static void ApplyDefinitions(CadCommandContext c, CadAttributeManagerRequest request, bool sync)
        {
            string name = request.Block;
            bool written = CompareDefinitions(
                c,
                request,
                out List<KeyValuePair<CadAttributeDefinitionRow, CadAttributeDefinitionRow>> changed,
                out List<string> kept,
                out bool removed,
                out bool reordered
            );

            request.Refused = null;

            if (changed.Any(p => !IsTag(p.Value.Tag)))
            {
                request.Refused = "Invalid tag: a tag is one word, with no space.";
                c.Write(request.Refused);
                c.CloseUndoStep();
                return;
            }

            if (changed.Any(p => !(p.Value.Height > 0.0) || !(p.Value.WidthFactor > 0.0)))
            {
                c.Write(
                    changed.Any(p => !(p.Value.Height > 0.0))
                        ? "Text height must be set to a positive value."
                        : "Value must be positive and nonzero."
                );
                c.CloseUndoStep();
                return;
            }

            // The tag each definition kept has before the rows are written, so that the INSERTs find their attributes under it.
            List<string> formerTags = null;

            if (written)
            {
                CadEditResult result = c.Apply(
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Attribute definitions", null, name)
                        {
                            RedefinesBlock = true,
                        },
                    },
                    s =>
                    {
                        DxfBlockTableRecord block = s.Database.BlockTable[name];
                        List<DxfAttributeDefinition> now = block.OfType<DxfAttributeDefinition>().ToList();
                        DxfAttributeDefinition Find(string handle) =>
                            now.First(d => string.Equals(d.Handle, handle, StringComparison.OrdinalIgnoreCase));

                        List<DxfAttributeDefinition> live = now.Where(d => !d.Constant).ToList();
                        List<string> carried = InsertTags(request, name, live);
                        formerTags = kept.Select(Find)
                            .Where(d => !d.Constant)
                            .Select(d => carried[live.FindIndex(l => l.Handle == d.Handle)])
                            .ToList();

                        foreach (KeyValuePair<CadAttributeDefinitionRow, CadAttributeDefinitionRow> pair in changed)
                        {
                            DxfAttributeDefinition written = Find(pair.Value.Handle);
                            string before = StartKey(written);
                            WriteDefinition(
                                written,
                                pair.Key,
                                pair.Value,
                                s.Database,
                                FieldContext(c.Session, CadFieldContexts.Demand)
                            );
                            RealignIfDriven(s.Document, written, before);
                        }

                        foreach (
                            DxfAttributeDefinition definition in now.Where(d =>
                                !kept.Contains(d.Handle, StringComparer.OrdinalIgnoreCase)
                            )
                        )
                        {
                            definition.Erase();
                        }

                        if (reordered)
                        {
                            // The definitions written again at the end of the block in the order of the rows, as AutoCAD's Move Up
                            // and Move Down leave them; the INSERTs follow that order once synchronized.
                            List<DxfAttributeDefinition> order = kept.Select(Find).ToList();

                            if (block.IsDynamicBlock)
                            {
                                // A dynamic block's actions and visibility states name a definition by its handle. Each is moved to
                                // the end of the block it is in already, which keeps the handle, all that hangs on it and its
                                // place in the block's draw order.
                                foreach (DxfAttributeDefinition definition in order)
                                {
                                    definition.Bind(definition.Item.File.Move(definition.Item, definition.Item.Space));
                                }
                            }
                            else
                            {
                                foreach (DxfAttributeDefinition definition in order)
                                {
                                    block.AppendEntity(definition.Clone());
                                }

                                order.ForEach(d => d.Erase());
                            }
                        }
                    }
                );

                if (!result.Succeeded)
                {
                    request.Refused = result.Message;
                    c.CloseUndoStep();
                    return;
                }

                // The INSERTs are not brought in line yet: what they carry is remembered for the Sync that does it.
                List<DxfAttributeDefinition> after = Definitions(c.Database.BlockTable[name]);

                if (!sync)
                {
                    if (formerTags.SequenceEqual(after.Select(d => d.Tag), StringComparer.OrdinalIgnoreCase))
                    {
                        request.Unsynced.Remove(name);
                    }
                    else
                    {
                        request.Unsynced[name] = new CadUnsyncedTags(after.Select(d => d.Handle).ToList(), formerTags);
                    }
                }
            }

            if (sync && (written || InsertsOf(c.Database, name).Count > 0))
            {
                formerTags = written ? formerTags : InsertTags(request, name, Definitions(c.Database.BlockTable[name]));
                SyncAttributes(c, name, formerTags);
            }

            if (sync)
            {
                request.Unsynced.Remove(name);
            }

            // Each Apply is a step of its own, which the manager's dialog joins to its first.
            c.CloseUndoStep();

            if (c.Database.BlockTable.Has(name))
            {
                Load(c, request, name);
            }
        }

        /// <summary>
        /// The tag the INSERTs of a block carry for each of its definitions that is not constant, in their order: those an Apply
        /// left the INSERTs with when it renamed them, while the definitions are still those; else the definitions' own.
        /// </summary>
        private static List<string> InsertTags(
            CadAttributeManagerRequest request,
            string name,
            List<DxfAttributeDefinition> definitions
        ) =>
            request.Unsynced.TryGetValue(name, out CadUnsyncedTags known)
            && known.Handles.SequenceEqual(definitions.Select(d => d.Handle), StringComparer.OrdinalIgnoreCase)
                ? known.Tags
                : definitions.Select(d => d.Tag).ToList();

        /// <summary>
        /// Compares the rows of a request with its block's definitions: the rows whose definition they change, each with the
        /// row of the definition as it is; the handles of the definitions kept, in the order of the rows; whether a definition
        /// was removed and whether the rest were put in another order. Whether anything is to be written.
        /// </summary>
        private static bool CompareDefinitions(
            CadCommandContext c,
            CadAttributeManagerRequest request,
            out List<KeyValuePair<CadAttributeDefinitionRow, CadAttributeDefinitionRow>> changed,
            out List<string> kept,
            out bool removed,
            out bool reordered
        )
        {
            DxfBlockTableRecord record = c.Database.BlockTable[request.Block];
            List<DxfAttributeDefinition> definitions = record.OfType<DxfAttributeDefinition>().ToList();
            List<CadAttributeDefinitionRow> rows = request.Rows.ToList();
            changed = new List<KeyValuePair<CadAttributeDefinitionRow, CadAttributeDefinitionRow>>();

            foreach (CadAttributeDefinitionRow row in rows)
            {
                DxfAttributeDefinition definition = definitions.FirstOrDefault(d =>
                    string.Equals(d.Handle, row.Handle, StringComparison.OrdinalIgnoreCase)
                );

                if (definition == null)
                {
                    continue;
                }

                CadAttributeDefinitionRow old = RowOf(definition);

                if (!SameDefinition(old, row))
                {
                    changed.Add(new KeyValuePair<CadAttributeDefinitionRow, CadAttributeDefinitionRow>(old, row));
                }
            }

            List<string> held = rows.Select(r => r.Handle)
                .Where(h => definitions.Exists(d => string.Equals(d.Handle, h, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            removed = held.Count < definitions.Count;
            reordered = !held.SequenceEqual(
                definitions.Select(d => d.Handle).Where(h => held.Contains(h, StringComparer.OrdinalIgnoreCase)),
                StringComparer.OrdinalIgnoreCase
            );
            kept = held;
            return changed.Count > 0 || removed || reordered;
        }

        /// <summary>Sets on an attribute definition each value of a row that differs from what it was.</summary>
        private static void WriteDefinition(
            DxfAttributeDefinition definition,
            CadAttributeDefinitionRow old,
            CadAttributeDefinitionRow row,
            DxfDatabase database,
            CadFieldContext context
        )
        {
            if (row.Tag != old.Tag)
            {
                definition.Tag = row.Tag.ToUpperInvariant();
            }

            if (row.Prompt != old.Prompt)
            {
                definition.Prompt = (row.Prompt ?? string.Empty).Replace("\r", string.Empty).Replace("\n", " ");
            }

            if (row.Invisible != old.Invisible)
            {
                definition.Invisible = row.Invisible;
            }

            if (row.Verify != old.Verify)
            {
                definition.Verifiable = row.Verify;
            }

            if (row.Preset != old.Preset)
            {
                definition.Preset = row.Preset;
            }

            if (row.LockPosition != old.LockPosition)
            {
                definition.LockPositionInBlock = row.LockPosition;
            }

            Write(definition, TextOf(old), TextOf(row), database, context);
        }
    }
}
