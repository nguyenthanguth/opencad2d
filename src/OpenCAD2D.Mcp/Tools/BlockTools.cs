using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using GeometryHelper.Dxf;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    internal sealed partial class DrawingTools
    {
        [McpServerTool(Name = "get_block", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "The definition of a block: its base point, units, whether it can be exploded, its attribute definitions (tag, prompt, default text, flags), for a dynamic block a dynamic section (its parameters with their kind, name, property labels, base and end points, value sets, number of grips, visibility states and lookup table: lookupColumns, lookedUpColumns, lookupRows, reverseLookup, unmatched; its actions with their kind, name, the parameter each follows, how many entities each works on and their indexes; cyclingOrder, the grips Ctrl goes through while INSERT drags it, and construction, the indexes of its construction geometry; constraints, constraintParameters and userParameters, as define_dynamic_block takes them; absent for a block that is not dynamic) and the entities it holds, as query_entities describes them (with no handle: the parts of a definition are not entities of the drawing). Take a name from list_blocks. The entities are paged."
        )]
        public BlockDetail GetBlock(
            [Description("The name of the block, either case.")] string name,
            [Description("The page of entities, numbered from 1.")] int page = 1,
            [Description("The entities of a page, 1 to 500.")] int page_size = DefaultPageSize
        ) => _session.Run("get_block", false, drawing => Detail(drawing, BlockName(name), page, page_size));

        /// <summary>A block's definition with a page of its entities, as <c>get_block</c> and <c>edit_block</c> give it.</summary>
        private static BlockDetail Detail(IDrawingBackend drawing, string wanted, int page, int page_size)
        {
            CheckPage(page, page_size);
            BlockSlice slice = drawing.BlockPage(
                wanted,
                (int)Math.Min((long)(page - 1) * page_size, int.MaxValue),
                page_size
            ) ?? throw NoBlock(wanted);
            DxfBlockTableRecord block = slice.Block;
            var result = new BlockDetail
            {
                Name = block.Name,
                BasePoint = new[] { EntityDescriber.R(block.Origin.X), EntityDescriber.R(block.Origin.Y) },
                Units = block.Units.ToString(),
                Explodable = block.Explodable,
                Description = string.IsNullOrEmpty(block.Comments) ? null : block.Comments,
                ScaleUniformly = block.BlockScaling == DxfBlockScaling.Uniform ? true : (bool?)null,
                Annotative = block.Annotative == DxfAnnotativeStates.True ? true : (bool?)null,
                AttributeDefinitions = slice.Definitions.Select(DefinitionRow).ToList(),
                Dynamic = DynamicRow(slice.Dynamic),
                Total = slice.Total,
                Page = page,
                PageSize = page_size,
                Pages = (slice.Total + page_size - 1) / page_size,
                Entities = slice.Entities.Select(e => EntityDescriber.Describe(new EntityRef(null, e))).ToList(),
            };
            return result;
        }

        /// <summary>The name of a block as given: trimmed, and not empty.</summary>
        private static string BlockName(string name)
        {
            string wanted = name?.Trim();

            if (string.IsNullOrEmpty(wanted))
            {
                throw new ArgumentException("Give the name of a block: list_blocks shows the ones the drawing has.");
            }

            return wanted;
        }

        private static ArgumentException NoBlock(string wanted) =>
            new ArgumentException("The drawing has no block " + wanted + ": list_blocks shows the ones it has.");

        private static AttributeRow DefinitionRow(DxfAttributeDefinition definition) =>
            new AttributeRow
            {
                Verify = definition.Verifiable ? true : (bool?)null,
                Preset = definition.Preset ? true : (bool?)null,
                LockPosition = definition.LockPositionInBlock ? true : (bool?)null,
                Rotation = definition.Rotation == 0.0 ? (double?)null : EntityDescriber.R(Degrees(definition.Rotation)),
                Oblique = definition.Oblique == 0.0 ? (double?)null : EntityDescriber.R(Degrees(definition.Oblique)),
                WidthFactor = definition.WidthFactor == 1.0 ? (double?)null : EntityDescriber.R(definition.WidthFactor),
                TextStyle = definition.TextStyleName,
                Justify = definition.Justify.ToString(),
                Layer = definition.Layer,
                Color =
                    definition.Color.IsByLayer ? (int?)null
                    : definition.Color.IsByBlock ? 0
                    : definition.Color.ColorIndex,
                Tag = definition.Tag,
                Value = definition.TextString,
                Prompt = definition.Prompt,
                Constant = definition.Constant,
                Invisible = definition.Invisible,
                At = new[] { EntityDescriber.R(definition.Position.X), EntityDescriber.R(definition.Position.Y) },
                Height = EntityDescriber.R(definition.Height),
            };

        [McpServerTool(
            Name = "get_attributes",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The attributes of a block reference: the tag and value of each, whether it is constant or hidden, where it stands and how high it is, and the tags the block defines that the reference has no attribute for. The handle is of an INSERT."
        )]
        public AttributesResult GetAttributes([Description("The handle of the block reference.")] string handle) =>
            _session.Run("get_attributes", false, drawing =>
            {
                EntityRef item = Found(drawing, handle);

                if (!(item.Entity is DxfBlockReference insert))
                {
                    throw new ArgumentException(
                        "The object " + item.Handle + " is a " + item.Entity.DxfName + ", not an INSERT."
                    );
                }

                List<AttributeRow> rows = EntityDetails
                    .Attributes(insert)
                    .Select(a => new AttributeRow
                    {
                        Tag = a.Tag,
                        Value = a.TextString,
                        Constant = a.IsConstant,
                        Invisible = a.Invisible,
                        At = new[] { EntityDescriber.R(a.Position.X), EntityDescriber.R(a.Position.Y) },
                        Height = EntityDescriber.R(a.Height),
                    })
                    .ToList();
                IReadOnlyList<DxfAttributeDefinition> definitions = drawing
                    .BlockPage(CadDynamicBlocks.NameOf(insert), 0, 0)
                    ?.Definitions;
                List<string> missing =
                    definitions == null
                        ? new List<string>()
                        : definitions
                            .Where(d =>
                                !d.Constant
                                && !rows.Any(r => string.Equals(r.Tag, d.Tag, StringComparison.OrdinalIgnoreCase))
                            )
                            .Select(d => d.Tag)
                            .ToList();

                foreach (AttributeRow row in rows)
                {
                    DxfAttributeDefinition definition = definitions?.FirstOrDefault(d =>
                        string.Equals(d.Tag, row.Tag, StringComparison.OrdinalIgnoreCase)
                    );
                    row.Prompt = definition?.Prompt;
                }

                return new AttributesResult
                {
                    Handle = item.Handle,
                    Block = CadDynamicBlocks.NameOf(insert),
                    Attributes = rows,
                    Missing = missing,
                };
            });
    }
}
