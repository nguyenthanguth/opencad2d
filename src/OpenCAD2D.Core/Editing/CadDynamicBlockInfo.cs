using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the definition of a dynamic block holds, as the Block Editor lists it: its parameters and its actions, each in the
    /// order the block keeps them. Read with <see cref="CadDynamicBlocks.Describe(CadDocument, string)"/>. The lists are a copy,
    /// so changing the drawing afterwards does not change them; the entities of a visibility state are the block's own.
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
                // The constraint and user parameters are listed by themselves.
                if (IsVariable(element))
                {
                    continue;
                }

                if (!element.IsParameter)
                {
                    actions.Add(
                        new CadDynamicActionInfo(
                            CadBlockAuthoring.TypeName(element.Kind),
                            element.Name,
                            NameOfNode(elements, element.ParameterNode),
                            element.Entities.Count
                        )
                        {
                            Handles = element.Entities,
                            TurnedOnly = TurnedOnlyBy(element),
                            Frame = FrameOf(element),
                            ParameterPoint = PointFollowed(element),
                            Multiplier = element.Multiplier,
                            AngleOffset = element.AngleOffset,
                        }
                    );
                    continue;
                }

                IReadOnlyList<DxfBlockVisibilityState> states =
                    element.Kind == DxfBlockElementKind.Visibility
                        ? block.GetVisibilityStates()
                        : Array.Empty<DxfBlockVisibilityState>();
                var columns = new List<string>();
                var connections = new List<string>();
                DxfDynamicProperties.LookupColumn looked = null;
                IReadOnlyList<CadDynamicLookupRow> rows =
                    element.Kind == DxfBlockElementKind.Lookup
                        ? LookupRows(elements, element, columns, connections, out looked)
                        : Array.Empty<CadDynamicLookupRow>();
                parameters.Add(
                    new CadDynamicParameterInfo(
                        element.Kind,
                        element.Name,
                        element.Labels,
                        element.Base,
                        element.End,
                        element.ValueSets,
                        states,
                        columns,
                        rows
                    )
                    {
                        Grips = GripsOf(element),
                        Descriptions = element.Descriptions,
                        ShowProperties = element.ShowProperties,
                        ChainActions = element.ChainActions,
                        LabelAt = element.At,
                        LookupConnections = connections,
                        ReverseLookup = looked?.ReverseLookup ?? true,
                        Unmatched = looked?.Unmatched,
                    }
                );
            }

            return new CadDynamicBlockInfo(block.Name, parameters, actions);
        }

        private static bool IsVariable(DxfBlockElement element) =>
            element.Item.Type == "BLOCKUSERPARAMETER"
            || element.Item.Type.EndsWith("CONSTRAINTPARAMETER", StringComparison.Ordinal);

        /// <summary>The names of the grips of a block that Ctrl goes through while INSERT drags it, in order, as BCYCLEORDER lists them.</summary>
        internal static IReadOnlyList<string> CyclingOrderOf(DxfBlockTableRecord block) =>
            CadCycleOrderRequest
                .Of(block.Name, DxfBlockAuthoring.Elements(block))
                .Rows.Where(r => r.Cycling)
                .Select(r => r.Name)
                .ToList();

        /// <summary>The handles of the entities a polar stretch turns and does not stretch (its 331s); none for another action.</summary>
        private static IReadOnlyList<string> TurnedOnlyBy(DxfBlockElement action) =>
            action.Kind == DxfBlockElementKind.PolarStretch
                ? DxfDynamicProperties
                    .Section(action.Item.Groups, "AcDbBlockPolarStretchAction")
                    .Where(g => g.TypeCode == 331)
                    .Select(g => g.Value?.Trim())
                    .ToList()
                : new List<string>();

        /// <summary>The corners of the stretch frame or crossing polygon of a stretch or a polar stretch (1011 of its subclass); none for another action.</summary>
        internal static IReadOnlyList<GeoPoint2> FrameOf(DxfBlockElement action)
        {
            string marker =
                action.Kind == DxfBlockElementKind.Stretch ? "AcDbBlockStretchAction"
                : action.Kind == DxfBlockElementKind.PolarStretch ? "AcDbBlockPolarStretchAction"
                : null;
            var points = new List<GeoPoint2>();

            if (marker == null)
            {
                return points;
            }

            List<DxfTypedValue> section = DxfDynamicProperties.Section(action.Item.Groups, marker);

            for (int i = 0; i + 1 < section.Count; i++)
            {
                if (
                    section[i].TypeCode == 1011
                    && section[i + 1].TypeCode == 1021
                    && DxfDynamicProperties.Number(section[i].Value, out double x)
                    && DxfDynamicProperties.Number(section[i + 1].Value, out double y)
                )
                {
                    points.Add(new GeoPoint2(x, y));
                }
            }

            return points;
        }

        /// <summary>The number of grips of a parameter: the grip nodes its subclass of one or two points names (91 of two, 93 of one).</summary>
        internal static int GripsOf(DxfBlockElement parameter)
        {
            int code = 91;
            List<DxfTypedValue> section = DxfDynamicProperties.Section(parameter.Item.Groups, "AcDbBlock2PtParameter");

            if (section.Count == 0)
            {
                code = 93;
                section = DxfDynamicProperties.Section(parameter.Item.Groups, "AcDbBlock1PtParameter");
            }

            return section.FindAll(g => g.TypeCode == code && g.Value?.Trim() != "0").Count;
        }

        /// <summary>The point of its parameter a move or a stretch follows where it is not the end point: start, xCorner or yCorner; else null.</summary>
        private static string PointFollowed(DxfBlockElement action) =>
            action.FollowsBaseX
                ? (action.FollowsBaseY ? "start" : "yCorner")
                : (action.FollowsBaseY ? "xCorner" : null);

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
        /// order of the columns, and the text of the lookup column, the one of the parameter's own node; the table is read by
        /// <c>DxfDynamicProperties.LookupTable</c>, as the library reads it. The property label of each input column goes to
        /// <paramref name="inputs"/>.
        /// </summary>
        private static IReadOnlyList<CadDynamicLookupRow> LookupRows(
            List<DxfBlockElement> elements,
            DxfBlockElement parameter,
            List<string> inputs,
            List<string> connections,
            out DxfDynamicProperties.LookupColumn looked
        )
        {
            looked = null;
            var none = new List<CadDynamicLookupRow>();
            string action = DxfDynamicProperties
                .Text(DxfDynamicProperties.Section(parameter.Item.Groups, "AcDbBlockLookUpParameter"), 94)
                ?.Trim();
            DxfDynamicProperties.LookupTableRead table = null;

            foreach (DxfBlockElement element in elements)
            {
                if (
                    element.Kind == DxfBlockElementKind.LookupAction
                    && element.Node.ToString(CultureInfo.InvariantCulture) == action
                )
                {
                    table = DxfDynamicProperties.LookupTable(
                        DxfDynamicProperties.Section(element.Item.Groups, "AcDbBlockLookupAction")
                    );
                    break;
                }
            }

            string node = parameter.Node.ToString(CultureInfo.InvariantCulture);
            int own = table == null || !table.IsWhole ? -1 : table.Columns.FindIndex(c => c.Node == node);

            if (own < 0)
            {
                return none;
            }

            looked = table.Columns[own];

            for (int column = 0; column < table.Width; column++)
            {
                if (column != own)
                {
                    inputs.Add(LabelOfColumn(elements, table.Columns[column]));
                    connections.Add(table.Columns[column].Connection);
                }
            }

            var rows = new List<CadDynamicLookupRow>();

            for (int start = 0; start < table.Cells.Count; start += table.Width)
            {
                var values = new List<string>();

                for (int column = 0; column < table.Width; column++)
                {
                    if (column != own)
                    {
                        values.Add(table.Cells[start + column]);
                    }
                }

                rows.Add(new CadDynamicLookupRow(table.Cells[start + own], values));
            }

            return rows;
        }

        /// <summary>
        /// The label of the property an input column of a lookup table reads, by what it connects to: the distance of a linear or
        /// polar parameter, the x of a point or the distance along x of an XY parameter and a visibility state the first label of
        /// the parameter; the y and the distance along y the second; an angle the second of a polar parameter and the first of a
        /// rotation parameter. Empty where the parameter or its label is not known.
        /// </summary>
        private static string LabelOfColumn(List<DxfBlockElement> elements, DxfDynamicProperties.LookupColumn column)
        {
            DxfBlockElement element = null;

            if (int.TryParse(column.Node, NumberStyles.Integer, CultureInfo.InvariantCulture, out int node))
            {
                element = elements.Find(e => e.Node == node);
            }

            if (element == null)
            {
                return string.Empty;
            }

            // A point's two properties are its one label with X and Y after it.
            if (element.Kind == DxfBlockElementKind.Point && element.Labels.Count > 0)
            {
                return element.Labels[0] + (column.Connection == "UpdatedY" ? " Y" : " X");
            }

            int which;

            switch (column.Connection)
            {
                case "UpdatedDistanceY":
                case "UpdatedY":
                    which = 1;
                    break;
                case "UpdatedAngle":
                    which = element.Kind == DxfBlockElementKind.Polar ? 1 : 0;
                    break;
                default:
                    which = 0;
                    break;
            }

            return which < element.Labels.Count ? element.Labels[which] : string.Empty;
        }
    }

    /// <summary>One parameter of a dynamic block's definition: its kind, name, the labels of the properties it gives, where it stands and what it allows.</summary>
    public sealed class CadDynamicParameterInfo
    {
        internal CadDynamicParameterInfo(
            DxfBlockElementKind elementKind,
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
            ElementKind = elementKind;
            Kind = CadBlockAuthoring.TypeName(elementKind);
            Name = name;
            Labels = labels;
            BasePoint = basePoint;
            EndPoint = endPoint;
            ValueSets = valueSets;
            VisibilityStates = visibilityStates;
            LookupColumns = lookupColumns;
            LookupRows = lookupRows;
        }

        /// <summary>The kind as the library reads it, for what the words of <see cref="Kind"/> must not be parsed for.</summary>
        internal DxfBlockElementKind ElementKind { get; }

        /// <summary>Whether the property of a label (its index in <see cref="Labels"/>) is an angle, in radians: a rotation parameter's, and a polar parameter's second.</summary>
        internal bool IsAngle(int label) =>
            ElementKind == DxfBlockElementKind.Rotation || (ElementKind == DxfBlockElementKind.Polar && label == 1);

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

        /// <summary>Gets the labels of the properties a lookup table reads its row from, in the order of its columns, the lookup's own column left out: Width and Height for a panel's Size; none for another kind.</summary>
        public IReadOnlyList<string> LookupColumns { get; }

        /// <summary>Gets the rows of a lookup parameter's table; none for another kind.</summary>
        public IReadOnlyList<CadDynamicLookupRow> LookupRows { get; }

        /// <summary>The number of grips an INSERT shows of the parameter: 2 of a linear parameter as it is added, 4 of an XY one.</summary>
        internal int Grips { get; set; }

        /// <summary>The descriptions of the properties, parallel to <see cref="Labels"/>.</summary>
        internal IReadOnlyList<string> Descriptions { get; set; }

        /// <summary>Whether the Properties palette of an INSERT shows the property.</summary>
        internal bool ShowProperties { get; set; }

        /// <summary>Whether the parameter's actions work when another action edits it.</summary>
        internal bool ChainActions { get; set; }

        /// <summary>Where the label stands, in the block's coordinates; null for a parameter with none.</summary>
        internal GeoPoint3? LabelAt { get; set; }

        /// <summary>What each of <see cref="LookupColumns"/> reads on its parameter: UpdatedDistance, UpdatedAngle, VisibilityState.</summary>
        internal IReadOnlyList<string> LookupConnections { get; set; }

        /// <summary>
        /// A cell of a column of <see cref="LookupColumns"/> as BLOOKUPTABLE shows it with angles in degrees, which the spec of a
        /// lookup table takes back: 89.00000000000000 is 89, a list 150, 200, a flip's 1 Flipped.
        /// </summary>
        internal string CellShown(int column, string cell)
        {
            string connection = LookupConnections[column];

            // A state's name and a lookup's label are text, a number among them.
            return connection == "VisibilityState" || connection == "lookupString"
                ? cell
                : CadLookupTableRequest.Show(connection, cell, 0);
        }

        /// <summary>Whether BGRIPSET offers the parameter a number of grips.</summary>
        internal bool TakesGrips => DxfDynamicBlockWriter.GripCounts(ElementKind).Length > 0;

        /// <summary>Whether the lookup property can be chosen from on an INSERT.</summary>
        internal bool ReverseLookup { get; set; }

        /// <summary>What the lookup property shows where no row holds the inputs; null with no table.</summary>
        internal string Unmatched { get; set; }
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

        /// <summary>The handles of the entities of the block the action works on.</summary>
        internal IReadOnlyList<string> Handles { get; set; }

        internal IReadOnlyList<string> TurnedOnly { get; set; }

        /// <summary>The corners of the frame of a stretch or a polar stretch; none for another action.</summary>
        internal IReadOnlyList<GeoPoint2> Frame { get; set; }

        /// <summary>The point of its parameter a move or a stretch follows where it is not the end point: start, xCorner or yCorner.</summary>
        internal string ParameterPoint { get; set; }

        /// <summary>The distance multiplier of a move or a stretch; 1 for the others.</summary>
        internal double Multiplier { get; set; }

        /// <summary>The angle offset of a move or a stretch, in radians; nought for the others.</summary>
        internal double AngleOffset { get; set; }
    }
}
