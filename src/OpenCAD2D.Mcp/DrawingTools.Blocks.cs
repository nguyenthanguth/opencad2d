using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools of blocks: defining one from objects, attribute definitions, inserting a block with its attributes, setting an attribute.</summary>
    internal sealed partial class DrawingTools
    {
        private const string ScaleXText =
            "The scale along the block's x axis, not 0 and negative to mirror it (-1 flips it left to right); scale where left out.";
        private const string ScaleYText =
            "The scale along the block's y axis, not 0 and negative to mirror it (-1 flips it top to bottom); scale where left out.";
        private const string ScaleZText =
            "The scale along the block's z axis, not 0; the size of scale_x (without its sign) where left out, as AutoCAD's -INSERT takes it.";

        [McpServerTool(
            Name = "add_attribute_definition",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Adds an attribute definition (ATTDEF): a tag with a prompt and a default value that a block, defined with define_block, carries so that each insert of it holds its own words (a drawing number, a title). Add it where it should show inside the block, then pass its handle to define_block with the shapes. With justify, at is the point the words stand about, as for add_text, so a bubble's number is centred on the circle whatever its length (justify MC, at the circle's centre); rotation turns them. One undo step."
        )]
        public AddedResult AddAttributeDefinition(
            [Description(
                "The tag, one word with no space, as TITLE; it names the attribute in insert_block_with_attributes and set_attribute."
            )]
                string tag,
            [Description(
                "Insertion point [x, y]: the lower left corner of the first letter, or the point the words stand about where justify is given."
            )]
                double[] at,
            [Description("Letter height in millimetres, above 0.")] double height,
            [Description("What an insert asks for; the tag where left out.")] string prompt = null,
            [Description("The value an insert has when none is given.")] string default_value = "",
            [Description("A text style of the drawing; Standard where left out.")] string text_style = null,
            [Description("Rotation of the words in degrees, counter-clockwise.")] double rotation = 0.0,
            [Description(
                "left, center, right, middle (AutoCAD Middle, BaseMid, 72=4 73=0) or a code TL, TC, TR, ML, MC (MiddleCenter, 72=1 73=2), MR, BL, BC, BR (either case), as add_text takes it; the insertion point is the lower left corner of the first letter where left out."
            )]
                string justify = null,
            [Description("True to hide the attribute's words.")] bool invisible = false,
            [Description("True for a constant attribute: its value is fixed in the block and no insert asks for it.")]
                bool constant = false,
            [Description(LayerText)] string layer = null,
            [Description(ColorText)] int? color = null,
            [Description(LayoutText)] string layout = null
        ) => Add("add_attribute_definition", layout, layer, color, null, _ =>
            {
                string name = tag?.Trim();

                if (string.IsNullOrEmpty(name) || name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
                {
                    throw new ArgumentException("The tag is one word with no space or control character in it.");
                }

                CheckSingleLine(prompt, "The prompt of an attribute");
                CheckSingleLine(default_value, "The default value of an attribute");

                if (!(height > 0.0) || double.IsInfinity(height))
                {
                    throw new ArgumentException("The height of an attribute is above nought.");
                }

                Finite("The rotation", rotation);

                var definition = new DxfAttributeDefinition(
                    Point("at", at),
                    default_value ?? string.Empty,
                    name,
                    string.IsNullOrEmpty(prompt) ? name : prompt,
                    null
                )
                {
                    Height = height,
                    Rotation = Radians(rotation),
                    Invisible = invisible,
                    Constant = constant,
                };

                if (justify != null)
                {
                    definition.Justify = Justification(justify, true);
                    definition.AlignmentPoint = Point("at", at);
                }

                if (text_style != null)
                {
                    definition.TextStyleName = UsedName(text_style, "text style");
                }

                return definition;
            });

        /// <summary>The attribute definitions of a block that an INSERT gives its words, in the order of the block.</summary>
        private static List<DxfAttributeDefinition> AskedFor(IDrawingBackend drawing, string block)
        {
            BlockSlice record = drawing.BlockPage(block, 0, 0);

            if (record == null)
            {
                throw new ArgumentException(
                    "The drawing has no block " + block + ": list_blocks shows the ones it has."
                );
            }

            return record.Definitions.Where(d => !d.Constant).ToList();
        }

        /// <summary>
        /// Inserts a block as one edit of the core, with the words of its attributes set and nothing typed: no name reaches a command
        /// line, no prompt is answered, and the Edit Attributes dialog of ATTDIA is never asked for. Gives the handle of the INSERT.
        /// </summary>
        private static InsertedBlockResult InsertBlock(
            IDrawingBackend drawing,
            string block,
            GeoPoint3 at,
            double scale,
            double rotation,
            IReadOnlyDictionary<string, string> values,
            string layer = null,
            int? color = null,
            string layout = null,
            string linetype = null,
            double? scaleX = null,
            double? scaleY = null,
            double? scaleZ = null
        )
        {
            List<DxfAttributeDefinition> asked = AskedFor(drawing, block);
            var tags = new HashSet<string>(asked.Select(d => d.Tag), StringComparer.OrdinalIgnoreCase);

            foreach (
                string given in values
                    .Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(k => k, StringComparer.Ordinal)
            )
            {
                if (!tags.Contains(given))
                {
                    throw new ArgumentException(
                        "The block "
                            + block
                            + " has no attribute "
                            + given
                            + ": it asks for "
                            + (
                                tags.Count == 0
                                    ? "none"
                                    : string.Join(
                                        ", ",
                                        tags.OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                                            .ThenBy(t => t, StringComparer.Ordinal)
                                    )
                            )
                            + "."
                    );
                }
            }

            List<string> presetKept = asked
                .Where(d =>
                    d.Preset && values.Keys.Any(k => string.Equals(k, d.Tag, StringComparison.OrdinalIgnoreCase))
                )
                .Select(d => d.Tag)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t, StringComparer.Ordinal)
                .ToList();

            string[][] rows = values
                .OrderBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(v => v.Key, StringComparer.Ordinal)
                .Select(v => new[] { v.Key, v.Value ?? string.Empty })
                .ToArray();
            CadMakeArgs args = new CadMakeArgs()
                .Set("name", block)
                .Set("at", new[] { at.X, at.Y, at.Z })
                .Set("scale", scale)
                .Set("rotation", rotation)
                .Set("rows", rows)
                .Set("layout", layout);

            if (layer != null)
            {
                args.Set("layer", layer);
            }

            if (color.HasValue)
            {
                args.Set("color", (double)color.Value);
            }

            if (linetype != null)
            {
                args.Set("linetype", linetype);
            }

            if (scaleX.HasValue)
            {
                args.Set("scale_x", scaleX.Value);
            }

            if (scaleY.HasValue)
            {
                args.Set("scale_y", scaleY.Value);
            }

            if (scaleZ.HasValue)
            {
                args.Set("scale_z", scaleZ.Value);
            }

            string handle = Editing(drawing).Make("insert_block", args).FirstOrDefault()
                ?? throw new InvalidOperationException("The block " + block + " was not inserted.");
            return new InsertedBlockResult
            {
                Handle = handle,
                Kind = "INSERT",
                PresetKeptDefault = presetKept.Count > 0 ? presetKept : null,
            };
        }

        [McpServerTool(
            Name = "insert_block_with_attributes",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Places a block of the drawing at a point, as -INSERT, and fills its attributes: values gives the words by tag ({\"TITLE\": \"PLATE\", \"NUMBER\": \"A-101\"}); a tag left out keeps the block's default, and a non-preset tag given \"\" is left empty. Preset attributes keep their default even when given a value (as -INSERT does), and presetKeptDefault lists any such tags in the result. Constant attributes are not asked for. Unit conversion uses the block's and drawing's explicit INSUNITS only (INSUNITSDEFSOURCE and INSUNITSDEFTARGET are not applied, as with AutoCAD's API). scale_x, scale_y and scale_z give an axis a scale of its own, and a negative one mirrors the block across that axis (as add_insert). One undo step."
        )]
        public InsertedBlockResult InsertBlockWithAttributes(
            [Description("The name of a block of the drawing (list_blocks).")] string name,
            [Description("Insertion point [x, y].")] double[] at,
            [Description("The words of the attributes by tag.")] Dictionary<string, string> values = null,
            [Description(
                "Scale factor, above 0; the scale of x and y where they have none of their own (z left out takes the size of x)."
            )]
                double scale = 1.0,
            [Description("Rotation in degrees, counter-clockwise.")] double rotation = 0.0,
            [Description(LayerText)] string layer = null,
            [Description(ColorText)] int? color = null,
            [Description(LayoutText)] string layout = null,
            [Description(ScaleXText)] double? scale_x = null,
            [Description(ScaleYText)] double? scale_y = null,
            [Description(ScaleZText)] double? scale_z = null
        ) =>
            _session.Run("insert_block_with_attributes", true, drawing =>
                Place(drawing, name, at, values, scale, rotation, layer, color, null, layout, scale_x, scale_y, scale_z)
            );

        /// <summary>
        /// Checks what a tool that inserts a block was given and inserts it with the words of its attributes (the defaults
        /// where <paramref name="values"/> is empty): the one path of <c>insert_block_with_attributes</c> and <c>add_insert</c>.
        /// </summary>
        private static InsertedBlockResult Place(
            IDrawingBackend drawing,
            string name,
            double[] at,
            Dictionary<string, string> values,
            double scale,
            double rotation,
            string layer,
            int? color,
            string linetype,
            string layout,
            double? scaleX = null,
            double? scaleY = null,
            double? scaleZ = null
        )
        {
            GeoPoint3 p = Point("at", at);

            if (!(scale > 0.0) || double.IsInfinity(scale) || double.IsNaN(rotation) || double.IsInfinity(rotation))
            {
                throw new ArgumentException("The scale is above nought and the rotation a number.");
            }

            if (scaleX.HasValue)
            {
                EntityFactory.NotNought("scale_x", scaleX.Value);
            }

            if (scaleY.HasValue)
            {
                EntityFactory.NotNought("scale_y", scaleY.Value);
            }

            if (scaleZ.HasValue)
            {
                EntityFactory.NotNought("scale_z", scaleZ.Value);
            }

            string blockName = RecordName(name, "block");
            string targetLayer = string.IsNullOrWhiteSpace(layer) ? null : RecordName(layer, "layer");

            if (color.HasValue)
            {
                ColorRow(color.Value);
            }

            string space = WriteLayout(drawing, layout);
            return InsertBlock(
                drawing,
                blockName,
                p,
                scale,
                rotation,
                values ?? new Dictionary<string, string>(),
                targetLayer,
                color,
                space,
                linetype,
                scaleX,
                scaleY,
                scaleZ
            );
        }

        [McpServerTool(
            Name = "set_attribute",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Sets the words of one attribute of a block reference that insert_block_with_attributes or add_insert placed, by its tag. Refused on a locked layer. One undo step."
        )]
        public ChangedResult SetAttribute(
            [Description("The handle of the block reference.")] string handle,
            [Description("The tag of the attribute.")] string tag,
            [Description("The new words.")] string value
        ) => _session.Run("set_attribute", true, drawing =>
            {
                CheckSingleLine(value, "An attribute value");
                Editing(drawing)
                    .Make(
                        "set_attribute",
                        new CadMakeArgs().Set("handle", handle).Set("tag", tag).Set("value", value ?? string.Empty)
                    );
                return new ChangedResult { Changed = 1, Handles = new[] { handle.Trim() } };
            });

        [McpServerTool(
            Name = "define_block",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Defines a block from objects, as BLOCK: the objects (attribute definitions among them) become a block of the name, whose base point is the point that lands on the insertion point of each insert. source says what becomes of the objects: keep (they stay as they are), convert (they are replaced by one insert of the block at the base point, with the attributes at their defaults) or delete (they are erased). One undo step."
        )]
        public BlockResult DefineBlock(
            [Description("The block's name: none of < > / \\ \" : ; ? * | = ` , in it, not starting with *.")]
                string name,
            [Description("The base point [x, y].")] double[] base_point,
            [Description(TargetsText)] string[] handles,
            [Description("keep, convert or delete.")] string source = "convert"
        ) => _session.Run("define_block", true, drawing =>
            {
                string label = RecordName(name, "block");

                if (label.StartsWith("*", StringComparison.Ordinal))
                {
                    throw new ArgumentException("The name of a block cannot start with *.");
                }

                GeoPoint3 b = Point("base_point", base_point);
                List<string> list = Handles(handles);
                string how = (source ?? string.Empty).Trim().ToLowerInvariant();

                if (how != "keep" && how != "convert" && how != "delete")
                {
                    throw new ArgumentException("source is keep, convert or delete.");
                }

                if (drawing.BlockPage(label, 0, 0) != null)
                {
                    throw new ArgumentException("Block \"" + label + "\" already exists.");
                }

                IDrawingEditing editing = Editing(drawing);
                string space = drawing.CurrentLayout;
                var inCurrent = new HashSet<string>(HandlesOf(editing, space), StringComparer.OrdinalIgnoreCase);

                foreach (string handle in list)
                {
                    if (!inCurrent.Contains(handle))
                    {
                        throw new ArgumentException(
                            "The layout "
                                + space
                                + " has no object "
                                + handle
                                + ": define_block takes objects in the current layout."
                        );
                    }
                }

                IReadOnlyList<EntityRef> found = editing.Objects(list);
                var chosen = new List<EntityRef>();
                var lockedLayers = new HashSet<string>(
                    drawing.Layers().Where(l => l.IsLocked).Select(l => l.Name),
                    StringComparer.OrdinalIgnoreCase
                );

                foreach (string handle in list)
                {
                    EntityRef item = found.FirstOrDefault(e =>
                        string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase)
                    ) ?? throw new ArgumentException("The drawing has no object " + handle + ".");

                    if (item.Entity is DxfViewport)
                    {
                        throw new ArgumentException("A viewport cannot be placed in a block.");
                    }

                    if (how != "keep" && lockedLayers.Contains(item.Entity.Layer ?? string.Empty))
                    {
                        throw new ArgumentException(
                            "The object " + handle + " is on a locked layer and cannot be erased or converted."
                        );
                    }

                    chosen.Add(item);
                }

                var records = new DxfDatabase("AC1027");
                int unitCode = Convert.ToInt32(drawing.Variable("INSUNITS"), CultureInfo.InvariantCulture);
                DxfUnits units = Enum.IsDefined(typeof(DxfUnits), unitCode) ? (DxfUnits)unitCode : DxfUnits.Undefined;
                var block = new DxfBlockTableRecord
                {
                    Name = label,
                    Origin = b,
                    Units = units,
                };
                records.BlockTable.Add(block);

                foreach (EntityRef item in chosen)
                {
                    DxfEntity copy = item.Entity.Clone();
                    EnsureRecords(drawing, records, copy);
                    block.AppendEntity(copy);
                }

                string inserted = null;
                editing.Group(() =>
                {
                    editing.Apply(records, NoEntities, null, how == "keep" ? NoHandles : list);

                    if (how == "convert")
                    {
                        inserted = InsertBlock(drawing, label, b, 1.0, 0.0, new Dictionary<string, string>()).Handle;
                    }
                });
                return new BlockResult
                {
                    Name = label,
                    Entities = chosen.Count,
                    Insert = inserted,
                    Erased = how == "keep" ? NoHandles : list,
                };
            });

        /// <summary>Gives the small drawing a block is defined in the text styles, dimension styles, linetypes and nested blocks an object names, which the drawing has.</summary>
        private static void EnsureRecords(IDrawingBackend drawing, DxfDatabase records, DxfEntity entity)
        {
            string style =
                entity is DxfDBText text ? text.TextStyleName
                : entity is DxfMText mtext ? mtext.TextStyleName
                : null;

            if (!string.IsNullOrEmpty(style) && !records.TextStyleTable.Has(style))
            {
                CadRemoteDocument.AddNamed(records.TextStyleTable, new DxfTextStyleTableRecord(), style);
            }

            string dimStyle =
                entity is DxfDimension dimension ? dimension.DimensionStyleName
                : entity is DxfLeader leader ? leader.DimensionStyleName
                : null;

            if (
                !string.IsNullOrEmpty(dimStyle)
                && !records.DimStyleTable.Has(dimStyle)
                && drawing
                    .DimensionStyles()
                    .Any(s => string.Equals(s.Name, dimStyle, StringComparison.OrdinalIgnoreCase))
            )
            {
                CadRemoteDocument.AddNamed(records.DimStyleTable, new DxfDimStyleTableRecord(), dimStyle);
            }

            if (entity is DxfBlockReference nested && !string.IsNullOrEmpty(nested.Name))
            {
                if (!records.BlockTable.Has(nested.Name))
                {
                    records.BlockTable.Add(new DxfBlockTableRecord { Name = nested.Name });
                }

                foreach (DxfAttributeReference attr in nested.AttributeCollection)
                {
                    if (!attr.IsErased)
                    {
                        EnsureRecords(drawing, records, attr);
                    }
                }
            }

            string linetype = entity.Linetype;

            if (
                !string.IsNullOrEmpty(linetype)
                && !records.LinetypeTable.Has(linetype)
                && !string.Equals(linetype, "BYLAYER", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(linetype, "BYBLOCK", StringComparison.OrdinalIgnoreCase)
                && drawing.Linetypes().Any(l => string.Equals(l, linetype, StringComparison.OrdinalIgnoreCase))
            )
            {
                CadRemoteDocument.AddNamed(records.LinetypeTable, new DxfLinetypeTableRecord(), linetype);
            }
        }
    }
}
