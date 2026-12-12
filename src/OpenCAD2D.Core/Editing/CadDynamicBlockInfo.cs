using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the definition of a dynamic block holds, as the Block Editor lists it: its parameters and its actions, each in the
    /// order the block keeps them. Read with <see cref="CadDynamicBlocks.Describe(CadDocument, string)"/>; a copy, so changing the drawing afterwards
    /// does not change it.
    /// </summary>
    public sealed class CadDynamicBlockInfo
    {
        internal CadDynamicBlockInfo(
            string name,
            IReadOnlyList<CadDynamicParameterInfo> parameters,
            IReadOnlyList<CadDynamicActionInfo> actions
        )
        {
            Name = name;
            Parameters = parameters;
            Actions = actions;
        }

        /// <summary>Gets the name of the block, as the drawing spells it: DOOR.</summary>
        public string Name { get; }

        /// <summary>Gets the parameters, a block properties table among them, in the order the block keeps them.</summary>
        public IReadOnlyList<CadDynamicParameterInfo> Parameters { get; }

        /// <summary>Gets the actions in the order the block keeps them.</summary>
        public IReadOnlyList<CadDynamicActionInfo> Actions { get; }

        /// <summary>The parameters and actions of a block, read by the library's reader of the evaluation graph; null for a block that has none.</summary>
        internal static CadDynamicBlockInfo Read(DxfBlockTableRecord block)
        {
            List<DxfBlockElement> elements = DxfBlockAuthoring.Elements(block);

            if (elements.Count == 0)
            {
                return null;
            }

            var parameters = new List<CadDynamicParameterInfo>();
            var actions = new List<CadDynamicActionInfo>();

            foreach (DxfBlockElement element in elements)
            {
                if (!element.IsParameter)
                {
                    actions.Add(
                        new CadDynamicActionInfo(
                            CadBlockAuthoring.TypeName(element.Kind),
                            element.Name,
                            NameOfNode(elements, element.ParameterNode),
                            element.Entities.Count
                        )
                    );
                    continue;
                }

                IReadOnlyList<DxfBlockVisibilityState> states =
                    element.Kind == DxfBlockElementKind.Visibility
                        ? block.GetVisibilityStates()
                        : Array.Empty<DxfBlockVisibilityState>();
                var columns = new List<string>();
                IReadOnlyList<CadDynamicLookupRow> rows =
                    element.Kind == DxfBlockElementKind.Lookup
                        ? LookupRows(elements, element, columns)
                        : Array.Empty<CadDynamicLookupRow>();
                parameters.Add(
                    new CadDynamicParameterInfo(
                        CadBlockAuthoring.TypeName(element.Kind),
                        element.Name,
                        element.Labels,
                        element.Base,
                        element.End,
                        element.ValueSets,
                        states,
                        columns,
                        rows
                    )
                );
            }

            return new CadDynamicBlockInfo(block.Name, parameters, actions);
        }

        /// <summary>The name of the element whose node is a number; null where none, as for an action that follows no parameter.</summary>
        private static string NameOfNode(List<DxfBlockElement> elements, int node)
        {
            foreach (DxfBlockElement element in elements)
            {
                if (element.Node == node)
                {
                    return element.Name;
                }
            }

            return null;
        }

        /// <summary>
        /// The rows of the table of the lookup action a lookup parameter names (its 94), each the cells of its input columns, in the
        /// order of the columns, and the text of the lookup column, the one of the parameter's own node, as
        /// <c>DxfDynamicProperties.Lookup</c> reads the table; the names of the input columns go to <paramref name="inputs"/>.
        /// </summary>
        private static IReadOnlyList<CadDynamicLookupRow> LookupRows(
            List<DxfBlockElement> elements,
            DxfBlockElement parameter,
            List<string> inputs
        )
        {
            var none = new List<CadDynamicLookupRow>();
            string action = DxfDynamicProperties
                .Text(DxfDynamicProperties.Section(parameter.Item.Groups, "AcDbBlockLookUpParameter"), 94)
                ?.Trim();
            List<DxfTypedValue> table = null;

            foreach (DxfBlockElement element in elements)
            {
                if (
                    element.Kind == DxfBlockElementKind.LookupAction
                    && element.Node.ToString(CultureInfo.InvariantCulture) == action
                )
                {
                    table = DxfDynamicProperties.Section(element.Item.Groups, "AcDbBlockLookupAction");
                    break;
                }
            }

            if (
                table == null
                || !int.TryParse(
                    DxfDynamicProperties.Text(table, 93)?.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int width
                )
                || width <= 0
            )
            {
                return none;
            }

            var cells = new List<string>();
            var nodes = new List<int>();
            bool inColumns = false;

            foreach (DxfTypedValue group in table)
            {
                if (group.TypeCode == 303)
                {
                    inColumns = true;
                }
                else if (group.TypeCode == 302 && !inColumns)
                {
                    cells.Add(DxfReader.Decode(group.Value ?? string.Empty));
                }
                else if (
                    group.TypeCode == 94
                    && inColumns
                    && int.TryParse(group.Value?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
                )
                {
                    nodes.Add(n);
                }
            }

            int own = nodes.IndexOf(parameter.Node);

            if (own < 0 || nodes.Count != width)
            {
                return none;
            }

            for (int column = 0; column < width; column++)
            {
                if (column != own)
                {
                    inputs.Add(NameOfNode(elements, nodes[column]) ?? string.Empty);
                }
            }

            var rows = new List<CadDynamicLookupRow>();

            for (int start = 0; start + width <= cells.Count; start += width)
            {
                var values = new List<string>();

                for (int column = 0; column < width; column++)
                {
                    if (column != own)
                    {
                        values.Add(cells[start + column]);
                    }
                }

                rows.Add(new CadDynamicLookupRow(cells[start + own], values));
            }

            return rows;
        }
    }

    /// <summary>One parameter of a dynamic block's definition: its kind, name, the labels of the properties it gives, where it stands and what it allows.</summary>
    public sealed class CadDynamicParameterInfo
    {
        internal CadDynamicParameterInfo(
            string kind,
            string name,
            IReadOnlyList<string> labels,
            GeoPoint3? basePoint,
            GeoPoint3? endPoint,
            IReadOnlyList<DxfBlockParameterValueSet> valueSets,
            IReadOnlyList<DxfBlockVisibilityState> visibilityStates,
            IReadOnlyList<string> lookupColumns,
            IReadOnlyList<CadDynamicLookupRow> lookupRows
        )
        {
            Kind = kind;
            Name = name;
            Labels = labels;
            BasePoint = basePoint;
            EndPoint = endPoint;
            ValueSets = valueSets;
            VisibilityStates = visibilityStates;
            LookupColumns = lookupColumns;
            LookupRows = lookupRows;
        }

        /// <summary>Gets the kind in words, as the Block Editor shows it: Linear parameter, Visibility parameter, Lookup parameter.</summary>
        public string Kind { get; }

        /// <summary>Gets the name of the parameter, as the Name row of its properties shows it: Linear, Linear1, Visibility1.</summary>
        public string Name { get; }

        /// <summary>Gets the labels of the properties the parameter gives, the names an INSERT's properties go by: one, but two for an XY parameter (x then y) and a polar one (distance then angle).</summary>
        public IReadOnlyList<string> Labels { get; }

        /// <summary>Gets the point a parameter of two points is measured from, or its one point, in the block's coordinates; null for none.</summary>
        public GeoPoint3? BasePoint { get; }

        /// <summary>Gets the second point of a parameter of two points; null for none.</summary>
        public GeoPoint3? EndPoint { get; }

        /// <summary>Gets the value sets of the properties, parallel to <see cref="Labels"/>; a null item is a property that takes any value. A block 900 wide whose Width is a set of 600 to 1 200 in steps of 100 gives one set, <see cref="DxfBlockParameterValueSet.Minimum"/> 600, <see cref="DxfBlockParameterValueSet.Maximum"/> 1 200 and <see cref="DxfBlockParameterValueSet.Increment"/> 100.</summary>
        public IReadOnlyList<DxfBlockParameterValueSet> ValueSets { get; }

        /// <summary>Gets the visibility states of a visibility parameter, each its name and the entities it shows; none for another kind.</summary>
        public IReadOnlyList<DxfBlockVisibilityState> VisibilityStates { get; }

        /// <summary>Gets the names of the parameters a lookup table reads its row from, in the order of its columns; none for another kind.</summary>
        public IReadOnlyList<string> LookupColumns { get; }

        /// <summary>Gets the rows of a lookup parameter's table; none for another kind.</summary>
        public IReadOnlyList<CadDynamicLookupRow> LookupRows { get; }
    }

    /// <summary>One row of a lookup parameter's table: the cells it reads and the text it gives.</summary>
    public sealed class CadDynamicLookupRow
    {
        internal CadDynamicLookupRow(string label, IReadOnlyList<string> cells)
        {
            Label = label;
            Cells = cells;
        }

        /// <summary>Gets the text the lookup takes in this row, the value of its property: Large.</summary>
        public string Label { get; }

        /// <summary>Gets the cells of the input columns, as the file holds them and in the order of <see cref="CadDynamicParameterInfo.LookupColumns"/>: the row Large of a table of the columns Width and Height holds 200 and 80.</summary>
        public IReadOnlyList<string> Cells { get; }
    }

    /// <summary>One action of a dynamic block's definition: its kind, name, the parameter it follows and how many entities it works on.</summary>
    public sealed class CadDynamicActionInfo
    {
        internal CadDynamicActionInfo(string kind, string name, string parameter, int entities)
        {
            Kind = kind;
            Name = name;
            Parameter = parameter;
            Entities = entities;
        }

        /// <summary>Gets the kind in words, as the Block Editor shows it: Stretch action, Rotate action.</summary>
        public string Kind { get; }

        /// <summary>Gets the name of the action: Stretch, Rotate1.</summary>
        public string Name { get; }

        /// <summary>Gets the name of the parameter the action follows; null where it follows none.</summary>
        public string Parameter { get; }

        /// <summary>Gets how many entities of the block the action works on: the stretch of a door's right edge holds 3.</summary>
        public int Entities { get; }
    }
}
