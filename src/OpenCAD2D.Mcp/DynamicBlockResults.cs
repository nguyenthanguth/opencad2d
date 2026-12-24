using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace OpenCAD2D.Mcp
{
    /// <summary>What <c>define_dynamic_block</c> answers: the block made dynamic and the properties its block references show.</summary>
    internal sealed class DynamicBlockMadeResult
    {
        /// <summary>Gets or sets the name of the block, as the drawing spells it.</summary>
        public string Block { get; set; }

        /// <summary>Gets or sets the names of the properties a block reference of the block shows, which <c>get_dynamic_properties</c> and <c>set_dynamic_property</c> go by, in the order of the parameters.</summary>
        public IReadOnlyList<string> Properties { get; set; }

        /// <summary>Gets or sets the parameters and actions of the block as <c>get_block</c> gives them; omitted attached to the app, which keeps the definition (<c>get_block</c> has none there either).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DynamicBlockRow Dynamic { get; set; }
    }

    /// <summary>What <c>get_dynamic_properties</c> answers: the properties of an INSERT of a dynamic block, as the Custom group of Properties lists them.</summary>
    internal sealed class DynamicPropertiesResult
    {
        public string Handle { get; set; }

        /// <summary>Gets or sets the name of the dynamic block the INSERT places, not the anonymous block its current values are kept in.</summary>
        public string Block { get; set; }

        public IReadOnlyList<DynamicPropertyRow> Properties { get; set; }
    }

    /// <summary>One property of an INSERT of a dynamic block.</summary>
    internal sealed class DynamicPropertyRow
    {
        public string Name { get; set; }

        /// <summary>Gets or sets the value: a number (millimetres, or degrees for an angle), or the text of a visibility state, a lookup's label or a flip's state.</summary>
        public object Value { get; set; }

        /// <summary>Gets or sets what the number is: <c>Distance</c>, <c>Angular</c>, <c>Area</c> or <c>NoUnits</c>.</summary>
        public string Units { get; set; }

        public bool ReadOnly { get; set; }

        /// <summary>Gets or sets the texts allowed, of a visibility state, a lookup's label or a flip's states; omitted for a value typed.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string> Allowed { get; set; }

        /// <summary>Gets or sets the values a number may take, which a value typed is taken to; omitted where the parameter takes any.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ValueSetRow ValueSet { get; set; }
    }

    /// <summary>The values a parameter allows: a list, or a range in steps.</summary>
    internal sealed class ValueSetRow
    {
        /// <summary>Gets or sets the values of a list; omitted for a range.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<double> Values { get; set; }

        /// <summary>Gets or sets the least value of a range; omitted for a list.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Minimum { get; set; }

        /// <summary>Gets or sets the greatest value of a range; omitted for a list.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Maximum { get; set; }

        /// <summary>Gets or sets the step of a range; omitted for a list.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Increment { get; set; }
    }

    /// <summary>The <c>dynamic</c> section of <c>get_block</c>: the parameters and actions of a dynamic block.</summary>
    internal sealed class DynamicBlockRow
    {
        public IReadOnlyList<DynamicParameterRow> Parameters { get; set; }

        public IReadOnlyList<DynamicActionRow> Actions { get; set; }

        /// <summary>Gets or sets the geometric constraints, each {type, on: [references]} as they are taken back; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<IReadOnlyDictionary<string, object>> Constraints { get; set; }

        /// <summary>Gets or sets the constraint parameters: type, name, expression, value, grips and the rest; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<IReadOnlyDictionary<string, object>> ConstraintParameters { get; set; }

        /// <summary>Gets or sets the user parameters: type, name, value and description; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<IReadOnlyDictionary<string, object>> UserParameters { get; set; }

        /// <summary>Gets or sets the names of the grips insertion cycles through (Ctrl while INSERT drags the block), in order, as BCYCLEORDER lists them.</summary>
        public IReadOnlyList<string> CyclingOrder { get; set; }

        /// <summary>Gets or sets the places of the construction geometry in the block, from 0, as <c>get_block</c> lists them; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<int> Construction { get; set; }

        /// <summary>Gets or sets the block properties table (BTABLE), as it is taken back; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DynamicTableRow Table { get; set; }
    }

    /// <summary>The block properties table of a dynamic block.</summary>
    internal sealed class DynamicTableRow
    {
        /// <summary>Gets or sets the name of the property a block reference shows the table by: <c>Block Table1</c>.</summary>
        public string Name { get; set; }

        /// <summary>Gets or sets where its grip stands, <c>[x, y]</c>.</summary>
        public double[] Location { get; set; }

        /// <summary>Gets or sets true where the block's properties must match a row; omitted where they need not.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? MustMatch { get; set; }

        /// <summary>Gets or sets the names of the properties the columns set.</summary>
        public IReadOnlyList<string> Columns { get; set; }

        /// <summary>Gets or sets the rows, a value for each column: a number, a text, or null for an empty cell.</summary>
        public IReadOnlyList<object[]> Rows { get; set; }

        /// <summary>Gets or sets what a column takes where no row matches, by its name; omitted where each keeps its last value.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyDictionary<string, object> Unmatched { get; set; }
    }

    /// <summary>One parameter of a dynamic block's definition.</summary>
    internal sealed class DynamicParameterRow
    {
        /// <summary>Gets or sets the kind in words: <c>Linear parameter</c>, <c>Visibility parameter</c>.</summary>
        public string Kind { get; set; }

        public string Name { get; set; }

        /// <summary>Gets or sets the labels of the properties the parameter gives, the names <c>get_dynamic_properties</c> and <c>set_dynamic_property</c> go by.</summary>
        public IReadOnlyList<string> Labels { get; set; }

        /// <summary>Gets or sets the base point, <c>[x, y]</c>; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double[] BasePoint { get; set; }

        /// <summary>Gets or sets the second point, <c>[x, y]</c>; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double[] EndPoint { get; set; }

        /// <summary>Gets or sets the number of grips a block reference shows of the parameter, 0 among them; omitted for a kind that has none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Grips { get; set; }

        /// <summary>Gets or sets the value sets of the properties, parallel to the labels; omitted where none has one.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ValueSetRow> ValueSets { get; set; }

        /// <summary>Gets or sets the states of a visibility parameter; omitted for another kind.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<VisibilityStateRow> VisibilityStates { get; set; }

        /// <summary>Gets or sets the names of the parameters a lookup table reads; omitted for another kind.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string> LookupColumns { get; set; }

        /// <summary>Gets or sets the rows of a lookup table; omitted for another kind.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<LookupRowRow> LookupRows { get; set; }

        /// <summary>Gets or sets those of <see cref="LookupColumns"/> that are lookup properties of the same table, their cells text; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string> LookedUpColumns { get; set; }

        /// <summary>Gets or sets false for a lookup property that is read only on a block reference; omitted where it can be chosen.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ReverseLookup { get; set; }

        /// <summary>Gets or sets what a lookup property shows where no row holds the inputs; omitted for <c>Custom</c>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Unmatched { get; set; }

        /// <summary>Gets or sets the descriptions of the properties, parallel to the labels; omitted where all are empty.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string> Descriptions { get; set; }

        /// <summary>Gets or sets false for a property the Properties palette does not show; omitted where it does.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ShowProperties { get; set; }

        /// <summary>Gets or sets true for a parameter whose actions work when another action edits it; omitted where they do not.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ChainActions { get; set; }

        /// <summary>Gets or sets where the label stands, <c>[x, y]</c>; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double[] LabelAt { get; set; }
    }

    /// <summary>One state of a visibility parameter.</summary>
    internal sealed class VisibilityStateRow
    {
        public string Name { get; set; }

        /// <summary>Gets or sets how many entities of the block the state shows.</summary>
        public int Entities { get; set; }

        /// <summary>Gets or sets the places of those entities in the block, from 0, as <c>get_block</c> lists them.</summary>
        public IReadOnlyList<int> Indexes { get; set; }
    }

    /// <summary>One row of a lookup parameter's table.</summary>
    internal sealed class LookupRowRow
    {
        /// <summary>Gets or sets the text the lookup takes in the row, the value of its property.</summary>
        public string Label { get; set; }

        /// <summary>Gets or sets the cells of the input columns, in the order of <c>lookupColumns</c>.</summary>
        public IReadOnlyList<string> Cells { get; set; }
    }

    /// <summary>One action of a dynamic block's definition.</summary>
    internal sealed class DynamicActionRow
    {
        /// <summary>Gets or sets the kind in words: <c>Stretch action</c>, <c>Rotate action</c>.</summary>
        public string Kind { get; set; }

        public string Name { get; set; }

        /// <summary>Gets or sets the name of the parameter the action follows; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Parameter { get; set; }

        /// <summary>Gets or sets how many entities of the block the action works on.</summary>
        public int Entities { get; set; }

        /// <summary>Gets or sets the places of those entities in the block, from 0, as <c>get_block</c> lists them.</summary>
        public IReadOnlyList<int> Indexes { get; set; }

        /// <summary>Gets or sets the places of the entities a polar stretch turns and does not stretch, counted in neither <see cref="Entities"/> nor <see cref="Indexes"/>; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<int> TurnOnly { get; set; }

        /// <summary>Gets or sets the frame of a stretch, <c>[x1, y1, x2, y2]</c>, or its crossing polygon <c>[[x, y], ...]</c>; omitted for another action.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public object Frame { get; set; }

        /// <summary>Gets or sets the point of the parameter a move or a stretch follows: <c>start</c>, <c>xCorner</c> or <c>yCorner</c>; omitted for the end point.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string ParameterPoint { get; set; }

        /// <summary>Gets or sets the distance multiplier of a move or a stretch; omitted for 1.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Multiplier { get; set; }

        /// <summary>Gets or sets the angle offset of a move or a stretch, in degrees; omitted for none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? AngleOffset { get; set; }
    }
}
