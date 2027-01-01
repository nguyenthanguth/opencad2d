using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The block itself: its settings and attribute definitions changed (the <c>edit_block</c> edit of <see cref="CadMake"/>),
    /// and a copy of it saved under another name (<c>save_block_as</c>), as the Block Editor's BSAVEAS saves one.
    /// </summary>
    internal static partial class CadDynamicBlockMaker
    {
        /// <summary>What is to be written in one attribute definition's row of the Block Attribute Manager.</summary>
        private sealed class AttributeChange
        {
            public string Handle;
            public string NewTag;
            public readonly List<Action<CadAttributeDefinitionRow>> Writes =
                new List<Action<CadAttributeDefinitionRow>>();
        }

        /// <summary>
        /// Changes a block's unit, description, flags, base point and attribute definitions as one undo step, all or none.
        /// The definitions are written as BATTMAN writes them, and the INSERTs brought in line as ATTSYNC does where
        /// <c>sync</c> is true.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="blockName">The block.</param>
        /// <param name="settingsText">A JSON object with what to change.</param>
        /// <returns>The block's name, as the drawing spells it.</returns>
        internal static IReadOnlyList<string> EditBlock(CadDocument document, string blockName, string settingsText)
        {
            const string Where = "edit_block";
            JsonObject o = ReadObject(settingsText);
            CheckKeys(
                o,
                Where,
                "units",
                "description",
                "explodable",
                "scaleUniformly",
                "annotative",
                "basePoint",
                "attributes",
                "attributeOrder",
                "sync"
            );
            DxfBlockTableRecord block = Definition(document, blockName);
            string name = block.Name;
            var writes = new List<Action<DxfBlockTableRecord>>();
            string units = Text(o, "units", Where);

            if (units != null)
            {
                if (!Named(units, out DxfUnits unit))
                {
                    throw new ArgumentException(
                        Where
                            + ": units is a unit's name as get_block gives it: Millimeters, Inches, Meters, Undefined."
                    );
                }

                writes.Add(b => Set(() => b.Units = unit, b.Units != unit));
            }

            if (o.Get("description") != null)
            {
                string description =
                    o.Get("description") as string ?? throw new ArgumentException(Where + ": description is text.");
                writes.Add(b => Set(() => b.Comments = description, (b.Comments ?? string.Empty) != description));
            }

            bool? explodable = YesNo(o, "explodable", Where);
            bool? annotative = YesNo(o, "annotative", Where);
            bool? uniform = YesNo(o, "scaleUniformly", Where);

            if (explodable.HasValue)
            {
                writes.Add(b => Set(() => b.Explodable = explodable.Value, b.Explodable != explodable.Value));
            }

            if (uniform == false && (annotative ?? block.Annotative == DxfAnnotativeStates.True))
            {
                throw new ArgumentException(Where + ": an annotative block is scaled uniformly, as BLOCK makes it.");
            }

            if (uniform.HasValue || annotative == true)
            {
                DxfBlockScaling scaling =
                    uniform == true || annotative == true ? DxfBlockScaling.Uniform : DxfBlockScaling.Any;
                writes.Add(b => Set(() => b.BlockScaling = scaling, b.BlockScaling != scaling));
            }

            if (annotative.HasValue)
            {
                writes.Add(b => CadCommands.KeepAnnotative(b, annotative.Value));
            }

            if (o.Get("basePoint") != null)
            {
                GeoPoint2 at = Point(o, "basePoint", Where, "the point that lands on an INSERT's insertion point"); // not translated: what the MCP server and Remote read

                // AutoCAD 2021 works a dynamic block's *U blocks out without regard to a changed base point (measured).
                if (block.IsDynamicBlock)
                {
                    throw new InvalidOperationException(
                        "The base point of a dynamic block is not moved: its parameters and actions would not follow." // not translated: what the MCP server and Remote read
                    );
                }

                writes.Add(b => b.Origin = new GeoPoint3(at.X, at.Y, b.Origin.Z));
            }

            List<AttributeChange> changes = ReadAttributes(o, document.Database, block);
            List<string> order = ReadOrder(o, block, changes);
            bool sync = YesNo(o, "sync", Where) == true;
            bool definitions = changes.Count > 0 || order.Count > 0 || sync;

            if (writes.Count == 0 && !definitions)
            {
                throw new ArgumentException(Where + ": give at least one thing to change.");
            }

            if (definitions && !block.OfType<DxfAttributeDefinition>().Any())
            {
                throw new ArgumentException("The block " + name + " has no attribute definitions.");
            }

            return CadMake.InOneStep(document, Step, () =>
            {
                if (writes.Count > 0)
                {
                    Check(
                        document.ApplyEdit(Step, Redefined(name), s =>
                            writes.ForEach(write => write(s.Database.BlockTable[name]))
                        )
                    );
                }

                if (definitions)
                {
                    ManageAttributes(document, name, changes, order, sync);
                }

                return new[] { name };
            });
        }

        /// <summary>
        /// Saves a copy of a block under another name, as BSAVEAS does, parameters and actions with it.
        /// A block of the new name is defined again only where <paramref name="replace"/> says so and neither is dynamic.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="blockName">The block copied.</param>
        /// <param name="newName">The copy's name.</param>
        /// <param name="replace">Whether a block of that name is defined again.</param>
        /// <returns>The copy's name.</returns>
        internal static IReadOnlyList<string> SaveCopy(
            CadDocument document,
            string blockName,
            string newName,
            bool replace
        )
        {
            DxfBlockTableRecord block = Definition(document, blockName);
            string to = newName.Trim();

            if (!CadCommands.IsBlockName(to) || to.StartsWith("*", StringComparison.Ordinal))
            {
                throw new ArgumentException("Invalid block name.");
            }

            if (string.Equals(to, block.Name, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The new name is the block's own.");
            }

            if (!document.Database.BlockTable.Has(to))
            {
                Check(document.CopyBlock(block.Name, to));
                return new[] { to };
            }

            if (!replace)
            {
                throw new ArgumentException("Block " + to + " already exists: replace true redefines it.");
            }

            DxfBlockTableRecord target = Definition(document, to);

            if (block.IsDynamicBlock || target.IsDynamicBlock)
            {
                throw new NotSupportedException(
                    "A block is not defined again from or over a dynamic block yet: give a name the drawing does not have." // not translated: what the MCP server and Remote read
                );
            }

            string source = block.Name;
            string name = target.Name;
            Check(document.ApplyEdit(Step, Redefined(name), s =>
                {
                    DxfBlockTableRecord from = s.Database.BlockTable[source];
                    DxfBlockTableRecord over = s.Database.BlockTable[name];
                    CadCommands.Redefine(over, s.Database, from);
                    s.Database.DropUnreadOf(over);
                    CadCommands.CopyBlockProperties(from, over);
                    CadCommands.KeepAnnotative(over, from.Annotative == DxfAnnotativeStates.True);
                }));
            return new[] { name };
        }

        private static CadEditRecord[] Redefined(string name) =>
            new[]
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, name) // not translated: the name of an edit, read by programs
                {
                    RedefinesBlock = true,
                },
            };

        private static void Check(CadEditResult result)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }
        }

        private static void Set(Action set, bool differs)
        {
            if (differs)
            {
                set();
            }
        }

        /// <summary>A value of an enumeration by its name, either case; a number is no name.</summary>
        private static bool Named<T>(string text, out T value)
            where T : struct =>
            Enum.TryParse(text, true, out value) && Enum.IsDefined(typeof(T), value) && !char.IsDigit(text[0]);

        private static JsonObject ReadObject(string text)
        {
            try
            {
                if (RemoteJson.Parse(text ?? string.Empty) is JsonObject o)
                {
                    return o;
                }
            }
            catch (FormatException exception)
            {
                throw new ArgumentException("The settings are a JSON object. " + exception.Message, exception);
            }

            throw new ArgumentException("The settings are a JSON object.");
        }

        /// <summary>A block a program may change outside the Block Editor: one of the drawing's own, the editor closed.</summary>
        private static DxfBlockTableRecord Definition(CadDocument document, string blockName)
        {
            if (document.BlockEditor != null || document.RefEdit != null)
            {
                throw new InvalidOperationException(CadBlockEditor.NotAllowed);
            }

            string wanted = blockName.Trim();

            if (!document.Database.BlockTable.Has(wanted))
            {
                throw new ArgumentException(
                    "The drawing has no block " + wanted + ": list_blocks shows the ones it has."
                );
            }

            DxfBlockTableRecord block = document.Database.BlockTable[wanted];

            if (block.IsLayout || block.IsAnonymous || block.IsFromExternalReference || block.IsDependent)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-block-maker.the-block-is-a-layout-an", block.Name)
                );
            }

            return block;
        }

        private static string DefinitionHandle(DxfBlockTableRecord block, string tag)
        {
            List<DxfAttributeDefinition> found = block
                .OfType<DxfAttributeDefinition>()
                .Where(d => string.Equals(d.Tag, tag, StringComparison.OrdinalIgnoreCase))
                .ToList();

            return found.Count == 1
                ? found[0].Handle
                : throw new ArgumentException(
                    found.Count == 0
                        ? "The block " + block.Name + " has no attribute " + tag + "."
                        : "The block " + block.Name + " has " + found.Count + " definitions of the tag " + tag + "."
                );
        }

        /// <summary>The definitions' handles in the order asked, each named by the tag it has once the changes are written.</summary>
        private static List<string> ReadOrder(JsonObject o, DxfBlockTableRecord block, List<AttributeChange> changes)
        {
            var order = new List<string>();
            List<KeyValuePair<string, string>> tags = block
                .OfType<DxfAttributeDefinition>()
                .Select(d => new KeyValuePair<string, string>(
                    d.Handle,
                    changes.LastOrDefault(c => c.Handle == d.Handle && c.NewTag != null)?.NewTag ?? d.Tag
                ))
                .ToList();

            foreach (object item in ListOf(o, "attributeOrder", "edit_block", "tags"))
            {
                string tag =
                    item as string ?? throw new ArgumentException("edit_block: attributeOrder is a list of tags.");
                List<string> found = tags.Where(t =>
                        string.Equals(t.Value, tag.Trim(), StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(t => t.Key)
                    .ToList();

                if (found.Count != 1 || order.Contains(found[0]))
                {
                    throw new ArgumentException(
                        found.Count == 0
                            ? "The block " + block.Name + " has no attribute " + tag + "."
                            : "edit_block: attributeOrder names one definition by the tag " + tag + " once."
                    );
                }

                order.Add(found[0]);
            }

            return order;
        }

        private static List<AttributeChange> ReadAttributes(
            JsonObject o,
            DxfDatabase database,
            DxfBlockTableRecord block
        )
        {
            const string Where = "The attribute"; // not translated: what the MCP server and Remote read
            var changes = new List<AttributeChange>();

            foreach (object item in ListOf(o, "attributes", "edit_block", "objects {tag, ...}")) // not translated: what the MCP server and Remote read
            {
                JsonObject a =
                    item as JsonObject
                    ?? throw new ArgumentException("edit_block: attributes is a list of objects {tag, ...}.");
                CheckKeys(
                    a,
                    Where,
                    "tag",
                    "to",
                    "prompt",
                    "default",
                    "invisible",
                    "verify",
                    "preset",
                    "lockPosition",
                    "height",
                    "rotation",
                    "widthFactor",
                    "oblique",
                    "textStyle",
                    "justify",
                    "layer",
                    "color"
                );
                var change = new AttributeChange
                {
                    Handle = DefinitionHandle(
                        block,
                        Text(a, "tag", Where) ?? throw new ArgumentException(Where + " needs its tag.")
                    ),
                };
                changes.Add(change);
                AddText(a, "prompt", change, (row, v) => row.Prompt = v);
                AddText(a, "default", change, (row, v) => row.Default = v);
                AddYesNo(a, "invisible", change, (row, v) => row.Invisible = v);
                AddYesNo(a, "verify", change, (row, v) => row.Verify = v);
                AddYesNo(a, "preset", change, (row, v) => row.Preset = v);
                AddYesNo(a, "lockPosition", change, (row, v) => row.LockPosition = v);
                AddNumber(a, "height", change, true, (row, v) => row.Height = v);
                AddNumber(a, "widthFactor", change, true, (row, v) => row.WidthFactor = v);
                AddNumber(a, "rotation", change, false, (row, v) => row.Rotation = v * Math.PI / 180.0);
                AddNumber(a, "oblique", change, false, (row, v) => row.Oblique = v * Math.PI / 180.0);
                CheckStyled(a);

                string to = Text(a, "to", Where);

                if (to != null)
                {
                    if (to.Length == 0 || to.Any(char.IsWhiteSpace))
                    {
                        throw new ArgumentException("Invalid tag: a tag is one word, with no space.");
                    }

                    change.NewTag = to;
                    change.Writes.Add(row => row.Tag = to);
                }

                string style = Text(a, "textStyle", Where);

                if (style != null)
                {
                    if (!database.TextStyleTable.Has(style))
                    {
                        throw new ArgumentException("The drawing has no text style " + style + ".");
                    }

                    change.Writes.Add(row => row.TextStyle = style);
                }

                string layer = Text(a, "layer", Where);

                if (layer != null)
                {
                    if (!database.LayerTable.Has(layer))
                    {
                        throw new ArgumentException("The drawing has no layer " + layer + ".");
                    }

                    change.Writes.Add(row => row.Layer = layer);
                }

                string justify = Text(a, "justify", Where);

                if (justify != null)
                {
                    if (!Named(justify, out DxfAttachmentPoint point))
                    {
                        throw new ArgumentException(
                            Where
                                + ": justify is one of "
                                + string.Join(", ", Enum.GetNames(typeof(DxfAttachmentPoint)))
                        );
                    }

                    change.Writes.Add(row => row.Justification = point);
                }

                if (a.ContainsKey("color"))
                {
                    double index = Number(a, "color", Where, "an index colour, 0 ByBlock to 256 ByLayer"); // not translated: what the MCP server and Remote read

                    if (index < 0 || index > 256 || index != Math.Floor(index))
                    {
                        throw new ArgumentException(Where + ": color is 0 (ByBlock) to 256 (ByLayer).");
                    }

                    change.Writes.Add(row => row.ColorIndex = (int)index);
                }
            }

            return changes;
        }

        /// <summary>A width factor and an obliquing angle within what a text style takes.</summary>
        private static void CheckStyled(JsonObject a)
        {
            if (a.ContainsKey("widthFactor"))
            {
                double width = Number(a, "widthFactor", "The attribute", "a number"); // not translated: what the MCP server and Remote read

                if (CadTextStyleEditor.Check(new CadTextStyleSettings { WidthFactor = width }, null) != null)
                {
                    throw new ArgumentException("The attribute: widthFactor is from 0.01 to 100.");
                }
            }

            if (a.ContainsKey("oblique"))
            {
                double angle = Number(a, "oblique", "The attribute", "a number") * Math.PI / 180.0; // not translated: what the MCP server and Remote read
                string refused = CadTextStyleEditor.Check(new CadTextStyleSettings { ObliqueAngle = angle }, null);

                if (refused != null)
                {
                    throw new ArgumentException("The attribute: " + refused);
                }
            }
        }

        private static void AddText(
            JsonObject a,
            string key,
            AttributeChange change,
            Action<CadAttributeDefinitionRow, string> write
        )
        {
            string value = Text(a, key, "The attribute"); // not translated: what the MCP server and Remote read

            if (value != null)
            {
                change.Writes.Add(row => write(row, value));
            }
        }

        private static void AddYesNo(
            JsonObject a,
            string key,
            AttributeChange change,
            Action<CadAttributeDefinitionRow, bool> write
        )
        {
            bool? value = YesNo(a, key, "The attribute"); // not translated: what the MCP server and Remote read

            if (value.HasValue)
            {
                change.Writes.Add(row => write(row, value.Value));
            }
        }

        private static void AddNumber(
            JsonObject a,
            string key,
            AttributeChange change,
            bool positive,
            Action<CadAttributeDefinitionRow, double> write
        )
        {
            if (!a.ContainsKey(key))
            {
                return;
            }

            double value = Number(a, key, "The attribute", "a number"); // not translated: what the MCP server and Remote read

            if (positive && !(value > 0.0))
            {
                throw new ArgumentException("The attribute: " + key + " is above nought.");
            }

            change.Writes.Add(row => write(row, value));
        }

        /// <summary>BATTMAN run with its dialog answered: the rows written, ordered and, where asked, synchronized.</summary>
        private static void ManageAttributes(
            CadDocument document,
            string name,
            List<AttributeChange> changes,
            List<string> order,
            bool sync
        )
        {
            var session = new CadCommandSession(document, null, attachFieldVariable: false);
            CadAttributeManagerRequest answered = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name != "BATTMAN" || !(e.Payload is CadAttributeManagerRequest request))
                {
                    return;
                }

                // Shows the block with the INSERTs left alone: they are synchronized, or not, when the rows are written.
                request.Settings.ApplyToExistingReferences = false;
                request.Showing(name);

                foreach (AttributeChange change in changes)
                {
                    CadAttributeDefinitionRow row = request.Rows.First(r => r.Handle == change.Handle);
                    change.Writes.ForEach(write => write(row));
                }

                if (order.Count > 0)
                {
                    List<CadAttributeDefinitionRow> rows = request
                        .Rows.OrderBy(r => order.Contains(r.Handle) ? order.IndexOf(r.Handle) : order.Count)
                        .ToList();
                    request.Rows.Clear();

                    foreach (CadAttributeDefinitionRow row in rows)
                    {
                        request.Rows.Add(row);
                    }
                }

                request.Settings.ApplyToExistingReferences = sync;
                request.Action = CadDialogAction.Ok;
                e.Handled = true;
                answered = request;
            };
            session.Feed("BATTMAN");

            if (session.IsRunning)
            {
                session.Escape();
            }

            // Thrown inside the one step, so that what the call wrote before is taken back with it.
            if (answered?.Refused != null)
            {
                throw new InvalidOperationException(answered.Refused);
            }

            if (answered == null)
            {
                throw new InvalidOperationException(
                    "The attributes of " + name + " were not changed: " + string.Join(" | ", session.History) // not translated: what the MCP server and Remote read
                );
            }
        }
    }
}
