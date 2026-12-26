using System;
using System.ComponentModel;
using System.Linq;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>A block that exists edited where it is: the Block Editor opened and closed, and small changes to a dynamic block.</summary>
    internal sealed partial class DrawingTools
    {
        /// <summary>The word an app announces when it takes the <c>open_block_editor</c>, <c>close_block_editor</c> and <c>edit_dynamic_block</c> edits.</summary>
        private const string EditBlocksFeature = "editBlocks";

        [McpServerTool(
            Name = "open_block_editor",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Opens the Block Editor (BEDIT) on a block of the drawing. Until close_block_editor, every drawing, reading and modifying tool with no layout works in the block, in its own coordinates (get_block, query_entities, bounds and render_png see it); save, save_as, plot_pdf, layouts and another layout to draw in are refused. Edits are kept only by close_block_editor with save. A file's server that ends before leaves the file as it was last saved."
        )]
        public BlockEditorResult OpenBlockEditor(
            [Description("The name of a block of the drawing (list_blocks).")] string block
        ) => _session.Run("open_block_editor", true, drawing =>
            {
                string name = MakeInEditor(
                    drawing,
                    "open_block_editor",
                    new CadMakeArgs().Set("block", RecordName(block, "block"))
                )[0];
                BlockSlice slice = drawing.BlockPage(name, 0, 1);
                return new BlockEditorResult
                {
                    Block = name,
                    Entities = slice?.Total ?? 0,
                    Open = true,
                };
            });

        [McpServerTool(
            Name = "close_block_editor",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Closes the Block Editor (BCLOSE). With save (the default) the block is saved first (BSAVE): every block reference of it shows it, those of a dynamic block keeping their values, and the whole session is one undo step. save false leaves the drawing as it was when the editor opened."
        )]
        public BlockEditorResult CloseBlockEditor(
            [Description("True (the default) to save the block, false to discard the changes.")] bool save = true
        ) => _session.Run("close_block_editor", true, drawing =>
            {
                string name = MakeInEditor(drawing, "close_block_editor", new CadMakeArgs().Set("save", save))[0];
                BlockSlice slice = drawing.BlockPage(name, 0, 1);
                return new BlockEditorResult
                {
                    Block = name,
                    Entities = slice?.Total ?? 0,
                    Open = false,
                };
            });

        [McpServerTool(
            Name = "edit_dynamic_block",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Changes a block's parameters, actions and visibility states without making them again; a plain block becomes dynamic. changes is a list made as one undo step, all or none; block references keep the values of what is still there. Each change is {op, ...}: add {parameter: {...}, action: {...}, constraint: {...}, constraintParameter: {...} or userParameter: {...}} with the keys of define_dynamic_block; change {name: a constraint parameter, then any of: expression, description, rename, grips, valueSet, showProperties}; change {name: a user parameter, then any of: value, description, rename, showProperties}; remove {name of either, or constraint: its number from 0 in get_block's constraints}; change {name: a parameter's label or an element's name, or action: its number from 0 in get_block, then any of: label, description, valueSet (null for any value), yLabel, yDescription, yValueSet, angleLabel, angleDescription, angleValueSet, showProperties, chainActions, labelAt [x, y], rename, grips (the number of grips, as BGRIPSET), resetGrips (true puts them back at the parameter's points, BGRIPSET's Reposition); of a lookup parameter: inputs, rows, reverseLookup, unmatched (its table, as BLOOKUPTABLE: rows [{label, values}] replaces every row, inputs goes with rows and takes get_block's lookupColumns as given, those in lookedUpColumns among them, their cells text; an input may also be a flip, its values \"Flipped\" or \"Not flipped\", or a visibility parameter, its values state names; get_block's lookupRows cells are taken as values); of an action: entities, frame, multiplier, angleOffset, parameterPoint, spacing, rowSpacing}, points are not changed in place; remove {name or action} (a parameter's actions go with it); add {table} and change {table} put a block properties table (BTABLE) as get_block gives it, remove {name: \"Block Table1\"} takes it out; addState {state, show: none, all or same, from?}; renameState {state, to}; deleteState {state} (a block reference that showed a renamed or deleted state shows the first state, as after AutoCAD's BEDIT); moveState {state, to: its place from 0}; show and hide {entities, state?: every state where left out}; convert and revert {entities} (BCONSTRUCTION: construction geometry, drawn in the Block Editor only, and back); cycleOrder {grips: [names]} (BCYCLEORDER: the grips Ctrl goes through while INSERT drags the block, named as in get_block's cyclingOrder). entities are indexes into get_block's entities, or \"all\". Refused with the Block Editor open: close it first."
        )]
        public DynamicBlockMadeResult EditDynamicBlock(
            [Description("The name of a block of the drawing (list_blocks).")] string block,
            [Description("The changes, a list of objects {op, ...}, made in order.")]
                System.Text.Json.Nodes.JsonObject[] changes
        ) => _session.Run("edit_dynamic_block", true, drawing =>
            {
                string label = RecordName(block, "block");

                if (changes == null || changes.Length == 0 || changes.Any(c => c == null))
                {
                    throw new ArgumentException("Give the changes as a list of objects {op, ...}, at least one.");
                }

                RequireEditorClosed(drawing);
                string list = "[" + string.Join(", ", changes.Select(c => c.ToJsonString())) + "]";
                var properties = MakeDynamic(
                    drawing,
                    "edit_dynamic_block",
                    new CadMakeArgs().Set("block", label).Set("changes", list),
                    EditBlocksFeature
                );
                BlockSlice made = drawing.BlockPage(label, 0, 1);
                return new DynamicBlockMadeResult
                {
                    Block = made?.Block.Name ?? label,
                    Properties = properties,
                    Dynamic = made == null ? null : DynamicRow(made.Dynamic),
                };
            });

        private static System.Collections.Generic.IReadOnlyList<string> MakeInEditor(
            IDrawingBackend drawing,
            string what,
            CadMakeArgs args
        ) => MakeDynamic(drawing, what, args, EditBlocksFeature);

        /// <summary>The name of the Block Editor's space where it is open, which the tools with no layout then work in; else null. An app of a version that does not open it is not asked.</summary>
        private static string EditorSpace(IDrawingBackend drawing)
        {
            if (drawing is RemoteBackend && !Editing(drawing).MakesInApp(EditBlocksFeature))
            {
                return null;
            }

            string current = drawing.CurrentLayout;
            return current != null && current.StartsWith(CadBlockEditor.SpacePrefix, StringComparison.Ordinal)
                ? current
                : null;
        }

        /// <summary>The name of the block open in the Block Editor; null where none is.</summary>
        private static string EditedBlock(IDrawingBackend drawing) =>
            EditorSpace(drawing)?.Substring(CadBlockEditor.SpacePrefix.Length);

        /// <summary>Refuses, while the Block Editor is open, what would write the drawing or its plot with the block half edited.</summary>
        internal static void RequireEditorClosed(IDrawingBackend drawing)
        {
            if (EditedBlock(drawing) is string block)
            {
                throw new InvalidOperationException(
                    "The Block Editor is open on " + block + ": call close_block_editor first."
                );
            }
        }

        /// <summary>Refuses, while the Block Editor is open, what AutoCAD refuses inside it: its layouts and viewports.</summary>
        private static void RequireNotInEditor(IDrawingBackend drawing)
        {
            if (EditedBlock(drawing) is string block)
            {
                throw new InvalidOperationException(
                    "Not allowed in the Block Editor, open on " + block + ": call close_block_editor first."
                );
            }
        }

        /// <summary>The arguments of a tool that hold the handles of objects it changes or copies.</summary>
        private static readonly string[] HandleArguments =
        {
            "handle",
            "handles",
            "first",
            "second",
            "reference",
            "boundaries",
            "edges",
            "targets",
            "source",
        };

        /// <summary>
        /// Runs the work of a tool. One that writes, with the Block Editor open, is refused an object of another space, as
        /// AutoCAD lets none be picked there, and its answer is given the name of the open block.
        /// </summary>
        internal static T RunInEditor<T>(IDrawingBackend drawing, bool writes, Func<IDrawingBackend, T> work)
        {
            CheckedTool.Call call = CheckedTool.Current;

            if (!writes || call == null)
            {
                return work(drawing);
            }

            string space = EditorSpace(drawing);

            if (space != null)
            {
                RequireInEditor(drawing, space, call.Arguments);
            }

            T result = work(drawing);

            // The tools that open or close the editor, or type on the command line, may change what is open.
            if (call.Tool == "open_block_editor" || call.Tool == "run_command" || call.Tool == "run_script")
            {
                space = EditorSpace(drawing);
            }
            else if (call.Tool == "close_block_editor")
            {
                space = null;
            }

            call.BlockEditor = space?.Substring(CadBlockEditor.SpacePrefix.Length);
            return result;
        }

        private static void RequireInEditor(
            IDrawingBackend drawing,
            string space,
            System.Text.Json.Nodes.JsonObject arguments
        )
        {
            var given = new System.Collections.Generic.List<string>();

            foreach (string name in HandleArguments)
            {
                System.Text.Json.Nodes.JsonNode value = arguments[name];
                var each = value is System.Text.Json.Nodes.JsonArray array ? array.ToArray() : new[] { value };

                foreach (System.Text.Json.Nodes.JsonNode one in each)
                {
                    if (
                        one is System.Text.Json.Nodes.JsonValue text
                        && text.TryGetValue(out string handle)
                        && handle.Trim().Length > 0
                    )
                    {
                        // As the drawing finds it: 0110 is 110.
                        given.Add(handle.Trim().TrimStart('0'));
                    }
                }
            }

            if (given.Count == 0)
            {
                return;
            }

            var inside = new System.Collections.Generic.HashSet<string>(
                Editing(drawing).Make("handles", new CadMakeArgs().Set("layout", space)),
                StringComparer.OrdinalIgnoreCase
            );
            string[] outside = given.Where(h => !inside.Contains(h)).ToArray();

            // A handle the drawing has not is left to the tool, which says so.
            if (outside.Length > 0 && Editing(drawing).Objects(outside).FirstOrDefault() is EntityRef other)
            {
                throw new InvalidOperationException(
                    "The object "
                        + other.Handle
                        + " is not in the block open in the Block Editor, "
                        + space.Substring(CadBlockEditor.SpacePrefix.Length)
                        + ": only its objects are changed or copied there. Call close_block_editor first."
                );
            }
        }

        /// <summary><see cref="Layout"/> for a tool that draws: while the Block Editor is open it draws in the block and no other space.</summary>
        private static string WriteLayout(IDrawingBackend drawing, string layout)
        {
            if (layout != null && !string.IsNullOrWhiteSpace(layout))
            {
                RequireNotInEditor(drawing);
            }

            return Layout(drawing, layout);
        }
    }
}
