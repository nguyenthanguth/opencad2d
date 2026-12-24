using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;
using JsonArray = System.Text.Json.Nodes.JsonArray;
using JsonObject = System.Text.Json.Nodes.JsonObject;

namespace OpenCAD2D.Mcp
{
    /// <summary>The block itself: its settings and attribute definitions, a copy under another name, and a trial of its properties.</summary>
    internal sealed partial class DrawingTools
    {
        /// <summary>The most sets of values one picture of <c>test_block</c> holds.</summary>
        private const int TrialLimit = 12;

        [McpServerTool(Name = "edit_block", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "Changes a block itself without defining it again, one undo step, all or none: what is left out stays. attributes edits attribute definitions as BATTMAN does, each {tag, to? (a new tag), prompt?, default?, invisible?, verify?, preset?, lockPosition?, height?, rotation? and oblique? in degrees, widthFactor?, textStyle?, justify? (BaseLeft, MiddleCenter, ...), layer?, color? (0 to 256)}. Block references show new attribute settings only with sync true (ATTSYNC); a renamed tag keeps their values only where sync is true in the same call. Refused with the Block Editor open."
        )]
        public BlockDetail EditBlock(
            [Description("The name of a block of the drawing (list_blocks).")] string block,
            [Description("Its unit as get_block gives it: Millimeters, Inches, Meters, Undefined.")]
                string units = null,
            [Description("Its description.")] string description = null,
            [Description("Whether a block reference of it can be exploded.")] bool? explodable = null,
            [Description("Whether it is only scaled the same along x and y.")] bool? scale_uniformly = null,
            [Description("Whether it is annotative; true also scales it uniformly.")] bool? annotative = null,
            [Description(
                "A new base point [x, y] in the block's coordinates, of a block that is not dynamic: block references stay where they are and their drawing moves; their attribute values stand where they were until a sync."
            )]
                double[] base_point = null,
            [Description("Attribute definitions to change, a list of objects {tag, ...}.")]
                JsonObject[] attributes = null,
            [Description("Tags in the order wanted, as BATTORDER's; those left out follow.")]
                string[] attribute_order = null,
            [Description("True to bring every block reference in line with the definitions, as ATTSYNC.")]
                bool sync = false
        ) => _session.Run("edit_block", true, drawing =>
            {
                string label = RecordName(block, "block");
                var settings = new JsonObject();

                void Put(string key, JsonNode value)
                {
                    if (value != null)
                    {
                        settings[key] = value;
                    }
                }

                Put("units", units);
                Put("description", description);
                Put("explodable", explodable);
                Put("scaleUniformly", scale_uniformly);
                Put("annotative", annotative);

                if (base_point != null)
                {
                    GeoPoint3 point = Point("base_point", base_point);
                    settings["basePoint"] = new JsonArray(point.X, point.Y);
                }

                if (attributes != null)
                {
                    settings["attributes"] = new JsonArray(attributes.Select(a => a?.DeepClone()).ToArray());
                }

                if (attribute_order != null)
                {
                    settings["attributeOrder"] = new JsonArray(attribute_order.Select(t => (JsonNode)t).ToArray());
                }

                if (sync)
                {
                    settings["sync"] = true;
                }

                RequireEditorClosed(drawing);
                string name = MakeInEditor(
                    drawing,
                    "edit_block",
                    new CadMakeArgs().Set("block", label).Set("settings", settings.ToJsonString())
                )[0];
                return Detail(drawing, name, 1, DefaultPageSize);
            });

        [McpServerTool(
            Name = "save_block_as",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Saves a copy of a block under another name, as BSAVEAS: a dynamic block keeps its parameters, actions and visibility states. A name the drawing has is refused unless replace is true, which defines that block again (neither may be dynamic) so that its block references show the copy. One undo step."
        )]
        public BlockEditorResult SaveBlockAs(
            [Description("The name of a block of the drawing (list_blocks).")] string block,
            [Description("The copy's name.")] string new_name,
            [Description("True to define an existing block of that name again.")] bool replace = false
        ) => _session.Run("save_block_as", true, drawing =>
            {
                string label = RecordName(block, "block");
                string to = RecordName(new_name, "block");
                RequireEditorClosed(drawing);
                string name = MakeInEditor(
                    drawing,
                    "save_block_as",
                    new CadMakeArgs().Set("block", label).Set("new_name", to).Set("replace", replace)
                )[0];
                return new BlockEditorResult
                {
                    Block = name,
                    Entities = drawing.BlockPage(name, 0, 1)?.Total ?? 0,
                    Open = false,
                };
            });

        [McpServerTool(Name = "test_block", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Tries a block, as BTESTBLOCK: places it at scale 1 once for each set of property values (constraint and user parameters by their names among them), side by side in one picture, and gives for each the values it took, its box around the insertion point and how many entities show. A read-only lookup's label and what a block properties table holds are listed with the values. The drawing is not touched."
        )]
        public CallToolResult TestBlock(
            [Description("The name of a block of the drawing (list_blocks).")] string block,
            [Description(
                "Sets of values, each {property: value} as set_dynamic_property takes them, as [{\"Width\": 600}, {\"Width\": 900}]; the block as it is where left out. At most 12."
            )]
                JsonObject[] values = null,
            [Description("Width of the picture in pixels.")] int width = 0,
            [Description("Height of the picture in pixels.")] int height = 0,
            [Description(BackgroundText)] string background = null
        ) => _session.Run("test_block", false, drawing =>
            {
                string label = BlockName(block);
                JsonObject[] sets = values == null || values.Length == 0 ? new[] { new JsonObject() } : values;

                if (sets.Length > TrialLimit || sets.Any(s => s == null))
                {
                    throw new ArgumentException("values is a list of at most 12 objects {property: value}.");
                }

                LocalBackend trial = Trial(drawing);
                string name = trial.BlockPage(label, 0, 0)?.Block.Name ?? throw NoBlock(label);
                var placed = new List<string>();
                var boxes = new List<double[]>();
                var rows = new JsonArray();

                foreach (JsonObject set in sets)
                {
                    string handle = InsertBlock(
                        trial,
                        name,
                        new GeoPoint3(0, 0, 0),
                        1.0,
                        0.0,
                        new Dictionary<string, string>(),
                        "0"
                    ).Handle;

                    foreach (KeyValuePair<string, JsonNode> value in set)
                    {
                        string text =
                            value.Value is JsonValue v && v.TryGetValue(out string s) ? s : value.Value?.ToJsonString();
                        Editing(trial)
                            .Make(
                                "set_dynamic_property",
                                new CadMakeArgs()
                                    .Set("handles", new[] { handle })
                                    .Set("name", value.Key)
                                    .Set("value", text ?? string.Empty)
                            );
                    }

                    var insert = (DxfBlockReference)trial.Document.FindEntity(handle);
                    BoxRows bounds = trial.BoundsOf(new[] { handle });
                    double[] box = bounds.Boxes.Length >= 4 ? bounds.Boxes.Take(4).ToArray() : new double[4];
                    var took = new JsonObject();

                    if (insert.DynamicBlockTableRecord?.IsDynamicBlock == true)
                    {
                        foreach (var property in insert.DynamicBlockReferencePropertyCollection)
                        {
                            // A lookup that does not look back is read only, and its label is what a trial is for; a value a
                            // table to match holds is read only too where its column repeats one, and its row sets it.
                            bool listed =
                                !property.ReadOnly
                                || property.Value is string
                                || CadDynamicBlocks.HeldByTable(insert, property.PropertyName);

                            if (listed && property.PropertyName != "Origin")
                            {
                                took[property.PropertyName] = property.Value switch
                                {
                                    double d => EntityDescriber.R(
                                        property.UnitsType == DxfDynamicBlockReferencePropertyUnitsType.Angular
                                            ? Degrees(d)
                                            : d
                                    ),
                                    object other => Convert.ToString(other, CultureInfo.InvariantCulture),
                                    null => null,
                                };
                            }
                        }
                    }

                    DxfBlockTableRecord shown = insert.AnonymousBlockTableRecord ?? insert.BlockTableRecord;
                    rows.Add(
                        new JsonObject
                        {
                            ["values"] = took,
                            ["box"] = new JsonArray(box.Select(n => (JsonNode)EntityDescriber.R(n)).ToArray()),
                            ["entities"] = shown.Count(e => e.Visible && !(e is DxfAttributeDefinition)),
                        }
                    );
                    placed.Add(handle);
                    boxes.Add(box);
                }

                // Side by side, apart by a tenth of the largest and framed by a fiftieth of the whole, whatever the block's size.
                double size = boxes.Max(b => Math.Max(b[2] - b[0], b[3] - b[1]));
                double gap = (size > 0.0 ? size : 1.0) * 0.1;
                double right = 0.0;
                double[] all = null;

                for (int i = 0; i < placed.Count; i++)
                {
                    double[] b = boxes[i];
                    double move = right - b[0];
                    trial.Move(new[] { placed[i] }, move, 0.0);
                    right = b[2] + move + gap;
                    all =
                        all == null
                            ? new[] { b[0] + move, b[1], b[2] + move, b[3] }
                            : new[]
                            {
                                all[0],
                                Math.Min(all[1], b[1]),
                                Math.Max(all[2], b[2] + move),
                                Math.Max(all[3], b[3]),
                            };
                }

                double span = Math.Max(all[2] - all[0], all[3] - all[1]);
                double pad = (span > 0.0 ? span : 1.0) * 0.02;
                byte[] png = trial.RenderPng(
                    BuildRenderRequest(
                        trial,
                        new[] { all[0] - pad, all[1] - pad, all[2] + pad, all[3] + pad },
                        null,
                        width,
                        height,
                        0.0,
                        background,
                        null,
                        false,
                        null
                    )
                );
                return new CallToolResult
                {
                    Content = new List<ContentBlock>
                    {
                        ImageContentBlock.FromBytes(png, "image/png"),
                        new TextContentBlock
                        {
                            Text = new JsonObject { ["block"] = name, ["trials"] = rows }.ToJsonString(),
                        },
                    },
                };
            });

        /// <summary>
        /// A copy of the drawing with an empty model space, current, to place a block in and throw away. The copy has no unit
        /// and an annotation scale of 1:1, so that the block is placed at scale 1, as BTESTBLOCK shows it.
        /// </summary>
        private static LocalBackend Trial(IDrawingBackend drawing)
        {
            CadDocument shown = McpOutput.Current(drawing);

            // Read back from itself and not from a save of it, which puts in what a file needs to be opened.
            DxfDatabase copy = CadDrawingFile.StateOf(shown.Database);

            foreach (DxfEntity entity in copy.ModelSpace.ToList())
            {
                entity.Erase();
            }

            DxfLayerTableRecord zero = copy.LayerTable["0"];
            zero.IsOff = false;
            zero.IsFrozen = false;
            zero.IsLocked = false;
            copy.Insunits = DxfUnits.Undefined;
            copy.Cannoscale = "1:1";
            var trial = new LocalBackend(CadDocument.FromSnapshot(copy, drawing.Name, drawing.Path));
            trial.SetCurrentLayout("Model");
            return trial;
        }
    }
}
