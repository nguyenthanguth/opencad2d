using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>One row of the Properties panel: a label and a value, which may be read-only.</summary>
    public sealed class CadPropertyRow
    {
        /// <summary>Makes a row.</summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The value as text; "*VARIES*" where the selected entities differ.</param>
        /// <param name="isReadOnly">Whether the value cannot be edited.</param>
        public CadPropertyRow(string label, string value, bool isReadOnly)
            : this(label, value, isReadOnly, null) { }

        /// <summary>Makes a row whose value is one of a list, as the Justify row of an MTEXT offers Top left to Bottom right.</summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The value as text; "*VARIES*" where the selected entities differ.</param>
        /// <param name="isReadOnly">Whether the value cannot be edited.</param>
        /// <param name="choices">The values the row offers, in the order of AutoCAD's drop-down; null for a row typed into.</param>
        public CadPropertyRow(string label, string value, bool isReadOnly, IReadOnlyList<string> choices)
        {
            Label = label ?? throw new ArgumentNullException(nameof(label));
            Value = value ?? string.Empty;
            IsReadOnly = isReadOnly;
            Choices = choices;
            Kind = choices != null ? CadPropertyKind.Choice : CadPropertyKind.Text;
        }

        /// <summary>
        /// Makes a row that an extension gives the Properties panel and that can be changed: typed into, or one of a list where
        /// <paramref name="choices"/> are given. The panel calls <paramref name="setter"/> with the text typed or chosen, as it
        /// does for its own rows, when Enter is pressed, the box is left or a choice is made.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The value as text.</param>
        /// <param name="setter">What changes the value: it is given the text, and returns null where the change was made, else the words that say why it was refused, which the panel writes on the command line while the row goes back to its value.</param>
        /// <param name="choices">The values the row offers, in order; null for a row typed into.</param>
        /// <exception cref="ArgumentNullException">Thrown when the label or the setter is null.</exception>
        public CadPropertyRow(
            string label,
            string value,
            Func<string, string> setter,
            IReadOnlyList<string> choices = null
        )
            : this(label, value, false, choices)
        {
            Setter = setter ?? throw new ArgumentNullException(nameof(setter));
        }

        /// <summary>Gets the label.</summary>
        public string Label { get; }

        /// <summary>Gets the value as text.</summary>
        public string Value { get; }

        /// <summary>Gets whether the value cannot be edited.</summary>
        public bool IsReadOnly { get; }

        /// <summary>Gets the values the row offers, as the Text pos vert row of a dimension offers Centered, Above, Outside, JIS and Below; null for a row typed into.</summary>
        public IReadOnlyList<string> Choices { get; }

        /// <summary>
        /// Gets what changes the value of a row an extension gave, given the text typed or chosen (<see cref="YesText"/> or
        /// <see cref="NoText"/> for a check box): it returns null where the change was made, else the words of the refusal. Null
        /// for the rows the presenter makes, which it commits itself.
        /// </summary>
        public Func<string, string> Setter { get; }

        /// <summary>The point a row of <see cref="Point"/> belongs to, read by the window to start a pick from it; the zero point for any other row.</summary>
        internal GeoPoint3 PointValue { get; private set; }

        /// <summary>What changes the whole point a row of <see cref="Point"/> belongs to, given the point; null for any other row and for a point whose setter is null.</summary>
        internal Func<GeoPoint3, string> PointSetter { get; private set; }

        /// <summary>Gets whether the value is a check box, which <see cref="Value"/> says is <see cref="YesText"/> or <see cref="NoText"/>.</summary>
        public bool IsCheck { get; private set; }

        /// <summary>
        /// Gets what kind of value the row holds, which tells the window what to offer: <see cref="CadPropertyKind.Text"/> for a
        /// row typed into, <see cref="CadPropertyKind.Choice"/> where choices are given, <see cref="CadPropertyKind.Check"/> for
        /// a check box made with <see cref="Check"/>, and the others for the rows <see cref="Number"/>,
        /// <see cref="Length"/>, <see cref="Angle"/>, <see cref="Point"/>, <see cref="Color"/>, <see cref="Layer"/>,
        /// <see cref="Linetype"/> and <see cref="Lineweight"/> make. A read-only row from <see cref="Check"/> is Text.
        /// </summary>
        public CadPropertyKind Kind { get; private set; }

        /// <summary>Gets whether the selected entities differ in this property.</summary>
        public bool Varies => Value == VariesText;

        /// <summary>The text of a value that differs among the selected entities.</summary>
        public const string VariesText = "*VARIES*";

        /// <summary>The value of a check box that is ticked.</summary>
        public const string YesText = "Yes";

        /// <summary>The value of a check box that is not ticked.</summary>
        public const string NoText = "No";

        /// <summary>
        /// Makes a row that is a check box, ticked or not, that an extension gives the Properties panel: ticking it calls
        /// <paramref name="setter"/> with <see cref="YesText"/>, and clearing it with <see cref="NoText"/>. Where the setter is null the
        /// row only shows the answer, as text.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="isOn">Whether the box is ticked.</param>
        /// <param name="setter">What changes the value, as of <see cref="CadPropertyRow(string, string, Func{string, string}, IReadOnlyList{string})"/>; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        public static CadPropertyRow Check(string label, bool isOn, Func<string, string> setter)
        {
            string value = isOn ? YesText : NoText;
            return setter == null
                ? new CadPropertyRow(label, value, true)
                : new CadPropertyRow(label, value, setter) { IsCheck = true, Kind = CadPropertyKind.Check };
        }

        /// <summary>
        /// Makes a row for a number typed as it is, in the invariant culture: 12.5, whatever the machine's separator. Typing
        /// "abc" is refused with "&lt;label&gt; is a number." and the setter is not called.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The value.</param>
        /// <param name="setter">What changes the value, given the number, as of <see cref="CadPropertyRow(string, string, Func{string, string}, IReadOnlyList{string})"/>: null where it was changed, else the words of the refusal; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        public static CadPropertyRow Number(string label, double value, Func<double, string> setter) =>
            Typed(label, value.ToString("R", CultureInfo.InvariantCulture), setter, CadPropertyKind.Number, text =>
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && IsFinite(v)
                    ? (double?)v
                    : null
            );

        /// <summary>
        /// Makes a row for a length, written and read in the drawing's units, LUNITS and LUPREC: 12.5 is "12.5000" in decimal
        /// units to four places, and 14 inches typed as 1'2" is read in architectural units. Text that does not read is refused
        /// with "&lt;label&gt; is a number." and the setter is not called.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="value">The length, in drawing units.</param>
        /// <param name="document">The drawing whose units the row follows; read when the row is made.</param>
        /// <param name="setter">What changes the value, given the length; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadPropertyRow Length(
            string label,
            double value,
            CadDocument document,
            Func<double, string> setter
        )
        {
            UnitsOf(document, out int lunits, out int luprec, out _, out _);
            return Typed(label, CadUnits.Length(value, lunits, luprec), setter, CadPropertyKind.Length, text =>
                CadUnits.TryLength(text, lunits, out double v) && IsFinite(v) ? (double?)v : null
            );
        }

        /// <summary>
        /// Makes a row for an angle, written and read in the drawing's angle units, AUNITS and AUPREC: 90 degrees is "90" in
        /// decimal degrees to no places, and "90d0'0\"" in degrees, minutes and seconds. The value is in radians from the X
        /// axis. Text that does not read is refused with "&lt;label&gt; is a number." and the setter is not called.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="radians">The angle, in radians.</param>
        /// <param name="document">The drawing whose units the row follows; read when the row is made.</param>
        /// <param name="setter">What changes the value, given the angle in radians; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadPropertyRow Angle(
            string label,
            double radians,
            CadDocument document,
            Func<double, string> setter
        )
        {
            UnitsOf(document, out _, out _, out int aunits, out int auprec);
            return Typed(label, CadUnits.Angle(radians, aunits, auprec), setter, CadPropertyKind.Angle, text =>
                CadUnits.TryAngle(text, aunits, out double v) && IsFinite(v) ? (double?)v : null
            );
        }

        /// <summary>
        /// Makes the three rows of a point, "&lt;label&gt; X", "&lt;label&gt; Y" and "&lt;label&gt; Z", each a
        /// <see cref="Length"/>; typing one gives the setter the point with that coordinate changed and the others as they were.
        /// With a setter, the row being edited shows a pick-point button: it asks "Pick a point in the drawing:" on the command
        /// line, with a rubber band from the point, and a point picked gives the setter the whole point, its X and Y the picked
        /// ones and its Z as it was, as one change.
        /// </summary>
        /// <param name="label">The label: "Center" gives Center X, Center Y and Center Z.</param>
        /// <param name="value">The point.</param>
        /// <param name="document">The drawing whose units the rows follow.</param>
        /// <param name="setter">What changes the point; null for rows that are only read.</param>
        /// <returns>The three rows, X first.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the label or the document is null.</exception>
        public static IReadOnlyList<CadPropertyRow> Point(
            string label,
            GeoPoint3 value,
            CadDocument document,
            Func<GeoPoint3, string> setter
        )
        {
            if (label == null)
            {
                throw new ArgumentNullException(nameof(label));
            }

            var rows = new[]
            {
                Length(
                    CadTexts.Join(label, " X"),
                    value.X,
                    document,
                    setter == null ? (Func<double, string>)null : x => setter(new GeoPoint3(x, value.Y, value.Z))
                ),
                Length(
                    CadTexts.Join(label, " Y"),
                    value.Y,
                    document,
                    setter == null ? (Func<double, string>)null : y => setter(new GeoPoint3(value.X, y, value.Z))
                ),
                Length(
                    CadTexts.Join(label, " Z"),
                    value.Z,
                    document,
                    setter == null ? (Func<double, string>)null : z => setter(new GeoPoint3(value.X, value.Y, z))
                ),
            };

            if (setter != null)
            {
                foreach (CadPropertyRow row in rows)
                {
                    row.PointValue = value;
                    row.PointSetter = setter;
                }
            }

            return rows;
        }

        /// <summary>
        /// Makes a row for a colour, written as the palette writes one (ByLayer, ByBlock, Red to White, an index 1 to 255, or
        /// 255,128,0) and read the same way; the window offers its list of colours with Select Color. Text that does not read is
        /// refused with the palette's own words and the setter is not called.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="color">The colour.</param>
        /// <param name="setter">What changes the colour; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        public static CadPropertyRow Color(string label, DxfColor color, Func<DxfColor, string> setter)
        {
            if (color == null)
            {
                throw new ArgumentNullException(nameof(color));
            }

            return Made(
                label,
                CadProperties.ColorText(color),
                setter == null
                    ? (Func<string, string>)null
                    : text =>
                    {
                        string error = CadPropertyEditor.ParseColor((text ?? string.Empty).Trim(), out DxfColor read);
                        return error ?? setter(read);
                    },
                CadPropertyKind.Color
            );
        }

        /// <summary>
        /// Makes a row for a layer's name; the window offers the layers of the drawing. The name typed or chosen goes to the
        /// setter as it is, which refuses one the drawing has not.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="layer">The layer's name.</param>
        /// <param name="setter">What changes the layer, given its name; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        public static CadPropertyRow Layer(string label, string layer, Func<string, string> setter) =>
            Made(label, layer, setter, CadPropertyKind.Layer);

        /// <summary>
        /// Makes a row for a linetype's name; the window offers the linetypes of the drawing. The name typed or chosen goes to
        /// the setter as it is, which refuses one the drawing has not.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="linetype">The linetype's name.</param>
        /// <param name="setter">What changes the linetype, given its name; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        public static CadPropertyRow Linetype(string label, string linetype, Func<string, string> setter) =>
            Made(label, linetype, setter, CadPropertyKind.Linetype);

        /// <summary>
        /// Makes a row for a lineweight, written as the palette writes one (ByLayer, ByBlock, Default, or 0.25 mm) and read the
        /// same way; the window offers AutoCAD's widths. Text that does not read is refused with the palette's own words and the
        /// setter is not called.
        /// </summary>
        /// <param name="label">The label.</param>
        /// <param name="lineweight">The lineweight.</param>
        /// <param name="setter">What changes the lineweight; null for a row that is only read.</param>
        /// <returns>The row.</returns>
        public static CadPropertyRow Lineweight(
            string label,
            DxfLineWeight lineweight,
            Func<DxfLineWeight, string> setter
        ) =>
            Made(
                label,
                CadProperties.LineWeightText(lineweight),
                setter == null
                    ? (Func<string, string>)null
                    : text =>
                    {
                        string error = CadPropertyEditor.ParseLineWeight(
                            (text ?? string.Empty).Trim(),
                            out DxfLineWeight read
                        );
                        return error ?? setter(read);
                    },
                CadPropertyKind.Lineweight
            );

        /// <summary>A row of a kind whose text the setter takes as it is; read-only where there is no setter.</summary>
        private static CadPropertyRow Made(
            string label,
            string value,
            Func<string, string> setter,
            CadPropertyKind kind
        ) =>
            setter == null
                ? new CadPropertyRow(label, value, true) { Kind = kind }
                : new CadPropertyRow(label, value, setter) { Kind = kind };

        /// <summary>A row of a kind whose text is read to a number first: text that does not read is refused, "label is a number.", and the setter is not called.</summary>
        private static CadPropertyRow Typed(
            string label,
            string value,
            Func<double, string> setter,
            CadPropertyKind kind,
            Func<string, double?> read
        )
        {
            if (label == null)
            {
                throw new ArgumentNullException(nameof(label));
            }

            return Made(
                label,
                value,
                setter == null
                    ? (Func<string, string>)null
                    : text =>
                    {
                        double? number = read((text ?? string.Empty).Trim());
                        return number.HasValue
                            ? setter(number.Value)
                            : CadTexts.Format("cmd.properties.is-a-number", label);
                    },
                kind
            );
        }

        private static bool IsFinite(double value) => Guard.IsFinite(value);

        /// <summary>The units of a drawing, each as the drawing says it, or the defaults (decimal, four places; decimal degrees, none) where it does not.</summary>
        private static void UnitsOf(
            CadDocument document,
            out int lunits,
            out int luprec,
            out int aunits,
            out int auprec
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            lunits = 2;
            luprec = 4;
            aunits = 0;
            auprec = 0;

            try
            {
                DxfDatabase database = document.Database;
                lunits = database.Lunits;
                luprec = database.Luprec;
                aunits = database.Aunits;
                auprec = database.Auprec;
            }
            catch (Exception)
            {
                // A drawing whose header cannot be read is shown in the defaults.
            }
        }
    }

    /// <summary>
    /// What kind of value a row of the Properties panel holds, which tells the window what to offer for it: a box typed into, a
    /// drop-down of the choices, a check box, or the list of the drawing's colours, layers, linetypes or lineweights.
    /// </summary>
    public enum CadPropertyKind
    {
        /// <summary>A text typed into.</summary>
        Text,

        /// <summary>One of the row's own choices.</summary>
        Choice,

        /// <summary>A check box.</summary>
        Check,

        /// <summary>A number, typed as it is in the invariant culture.</summary>
        Number,

        /// <summary>A length, in the drawing's units.</summary>
        Length,

        /// <summary>An angle, in the drawing's angle units.</summary>
        Angle,

        /// <summary>A colour: the window offers its list, and Select Color.</summary>
        Color,

        /// <summary>A layer: the window offers the drawing's layers.</summary>
        Layer,

        /// <summary>A linetype: the window offers the drawing's linetypes.</summary>
        Linetype,

        /// <summary>A lineweight: the window offers AutoCAD's widths.</summary>
        Lineweight,
    }

    /// <summary>A titled group of rows of the Properties panel, such as General or Geometry.</summary>
    public sealed class CadPropertyGroup
    {
        /// <summary>Makes a group.</summary>
        /// <param name="title">The title.</param>
        /// <param name="rows">The rows.</param>
        public CadPropertyGroup(string title, IReadOnlyList<CadPropertyRow> rows)
        {
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        }

        /// <summary>Gets the title.</summary>
        public string Title { get; }

        /// <summary>Gets the rows.</summary>
        public IReadOnlyList<CadPropertyRow> Rows { get; }
    }

    /// <summary>What the Properties panel shows for a selection: the text of its selection box and its groups.</summary>
    public sealed class CadSelectionInfo
    {
        /// <summary>Makes the description of a selection.</summary>
        /// <param name="label">The text of the selection box: "No selection", "Line (1)", "Dimension (3)".</param>
        /// <param name="groups">The groups.</param>
        public CadSelectionInfo(string label, IReadOnlyList<CadPropertyGroup> groups)
        {
            Label = label ?? throw new ArgumentNullException(nameof(label));
            Groups = groups ?? throw new ArgumentNullException(nameof(groups));
        }

        /// <summary>Gets the text of the selection box.</summary>
        public string Label { get; }

        /// <summary>Gets the groups of rows.</summary>
        public IReadOnlyList<CadPropertyGroup> Groups { get; }
    }

    /// <summary>
    /// One row of the list the selection box of the Properties panel drops down: all the objects selected, or those of one kind
    /// among them. Seven objects, five MTEXTs and two OLE frames, give "All (7)", "MText (5)" and "OLE Object (2)".
    /// </summary>
    public sealed class CadSelectionKind
    {
        /// <summary>Makes a row.</summary>
        /// <param name="name">The kind's name as <see cref="CadProperties.Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/> writes it; null for the row of the whole selection.</param>
        /// <param name="label">The text of the row: the name and the count in brackets, "All (7)" for the whole selection of several kinds.</param>
        /// <param name="handles">The handles of the objects of the row, in order.</param>
        public CadSelectionKind(string name, string label, IReadOnlyList<string> handles)
        {
            Name = name;
            Label = label ?? throw new ArgumentNullException(nameof(label));
            Handles = handles ?? throw new ArgumentNullException(nameof(handles));
        }

        /// <summary>Gets the kind's name, "MText" or "Line"; null for the row of the whole selection.</summary>
        public string Name { get; }

        /// <summary>Gets the text of the row, as the selection box reads where the row is chosen.</summary>
        public string Label { get; }

        /// <summary>Gets the handles of the objects of the row, in order, those the Properties panel then shows and edits.</summary>
        public IReadOnlyList<string> Handles { get; }

        /// <summary>Gets how many objects the row holds.</summary>
        public int Count => Handles.Count;

        /// <inheritdoc/>
        public override string ToString() => Label;
    }

    /// <summary>
    /// What the entities selected share of Layer, Color, Linetype, Lineweight, Transparency and the four annotation styles
    /// (text, dimension, multileader and table), each as the Properties palette writes it, or
    /// <see cref="CadPropertyRow.VariesText"/> where they differ: what the ribbon's combos of Home and Annotate show for a
    /// selection. A style property is null when no entity of its kind is selected, and its handle list holds the selected
    /// entities of that kind in handle order.
    /// </summary>
    internal sealed class CadSharedGeneral
    {
        internal CadSharedGeneral(
            string layer,
            string color,
            string linetype,
            string lineweight,
            string transparency,
            string plotStyle,
            string textStyle,
            IReadOnlyList<string> textStyleHandles,
            string dimStyle,
            IReadOnlyList<string> dimStyleHandles,
            string mLeaderStyle,
            IReadOnlyList<string> mLeaderStyleHandles,
            string tableStyle,
            IReadOnlyList<string> tableStyleHandles
        )
        {
            Layer = layer;
            Color = color;
            Linetype = linetype;
            Lineweight = lineweight;
            Transparency = transparency;
            PlotStyle = plotStyle;
            TextStyle = textStyle;
            TextStyleHandles = textStyleHandles;
            DimStyle = dimStyle;
            DimStyleHandles = dimStyleHandles;
            MLeaderStyle = mLeaderStyle;
            MLeaderStyleHandles = mLeaderStyleHandles;
            TableStyle = tableStyle;
            TableStyleHandles = tableStyleHandles;
        }

        /// <summary>Gets the layer's name, or *VARIES*.</summary>
        internal string Layer { get; }

        /// <summary>Gets the colour as ByLayer, ByBlock, Red to White, an index or 255,128,0, or *VARIES*.</summary>
        internal string Color { get; }

        /// <summary>Gets the linetype's name, or *VARIES*.</summary>
        internal string Linetype { get; }

        /// <summary>Gets the lineweight as ByLayer, ByBlock, Default or 0.25 mm, or *VARIES*.</summary>
        internal string Lineweight { get; }

        /// <summary>Gets the transparency as ByLayer, ByBlock or a per cent 0 to 90, or *VARIES*.</summary>
        internal string Transparency { get; }

        /// <summary>Gets the plot style as ByColor in a drawing plotted by colour, else ByLayer, ByBlock or a style's name, or *VARIES*.</summary>
        internal string PlotStyle { get; }

        /// <summary>Gets the text style shared by selected TEXT, MTEXT and ATTDEF objects, *VARIES* where they differ, or null when none are selected.</summary>
        internal string TextStyle { get; }

        /// <summary>Gets the handles of the selected TEXT, MTEXT and ATTDEF objects, in handle order.</summary>
        internal IReadOnlyList<string> TextStyleHandles { get; }

        /// <summary>Gets the dimension style shared by selected dimensions, leaders and tolerances, *VARIES* where they differ, or null when none are selected.</summary>
        internal string DimStyle { get; }

        /// <summary>Gets the handles of the selected dimensions, leaders and tolerances, in handle order.</summary>
        internal IReadOnlyList<string> DimStyleHandles { get; }

        /// <summary>Gets the multileader style shared by selected multileaders, *VARIES* where they differ, or null when none are selected.</summary>
        internal string MLeaderStyle { get; }

        /// <summary>Gets the handles of the selected multileaders, in handle order.</summary>
        internal IReadOnlyList<string> MLeaderStyleHandles { get; }

        /// <summary>Gets the table style shared by selected tables, *VARIES* where they differ, or null when none are selected.</summary>
        internal string TableStyle { get; }

        /// <summary>Gets the handles of the selected tables, in handle order.</summary>
        internal IReadOnlyList<string> TableStyleHandles { get; }
    }

    /// <summary>Describes a selection for the Properties panel, as AutoCAD's Properties palette does.</summary>
    public static partial class CadProperties
    {
        private static readonly string[] ColorNames =
        {
            null,
            Word.Red,
            Word.Yellow,
            Word.Green,
            Word.Cyan,
            Word.Blue,
            Word.Magenta,
            Word.White,
        };

        /// <summary>
        /// The title of the group of a dynamic block's properties, as AutoCAD's palette names it: its rows are set through
        /// <see cref="CadDynamicBlocks.SetProperty"/>, by the name of the property, not through <see cref="CadPropertyEditor"/>.
        /// </summary>
        public const string CustomGroup = "Custom";

        // CadPropertyRow.VariesText as a text of the language files, for the rows that are shown.
        private static readonly string Varies = CadTexts.Get("prop.properties.varies");

        internal static readonly string[] YesNoChoices = { Word.Yes, Word.No };
        internal static readonly string[] EnabledChoices = { Word.Enabled2, Word.Disabled };
        internal static readonly string[] TextJustifyChoices =
        {
            Word.Left,
            Word.Center,
            Word.Right,
            Word.Aligned,
            Word.Middle,
            Word.FitJustify,
            Word.TopLeft,
            Word.TopCenter,
            Word.TopRight,
            Word.MiddleLeft,
            Word.MiddleCenter,
            Word.MiddleRight,
            Word.BottomLeft,
            Word.BottomCenter,
            Word.BottomRight,
        };
        internal static readonly string[] JustifyChoices =
        {
            Word.TopLeft,
            Word.TopCenter,
            Word.TopRight,
            Word.MiddleLeft,
            Word.MiddleCenter,
            Word.MiddleRight,
            Word.BottomLeft,
            Word.BottomCenter,
            Word.BottomRight,
        };
        internal static readonly string[] DirectionChoices = { Word.LeftToRight2, Word.TopToBottom, Word.ByStyle };
        internal static readonly string[] LineSpaceChoices = { Word.AtLeast, Word.Exactly };
        internal static readonly string[] ColumnChoices = { Word.None, Word.Static, Word.Dynamic };
        internal static readonly string[] HatchTypeChoices = { Word.UserDefined, Word.Predefined, Word.Custom };
        internal static readonly string[] IslandChoices = { Word.Normal, Word.Outer, Word.Ignore };
        internal static readonly string[] LeaderTypeChoices = { Word.None, Word.Straight, Word.Spline };
        internal static readonly string[] ShadePlotChoices =
        {
            Word.AsDisplayed,
            Word.LegacyWireframe,
            Word.LegacyHidden,
            Word.Rendered,
        };
        internal static readonly string[] MLeaderContentTypeChoices = { Word.Mtext, Word.Block, Word.None };
        internal static readonly string[] MLeaderAlignmentChoices = { Word.Left, Word.Center, Word.Right };
        internal static readonly string[] MLeaderAttachDirectionChoices = { Word.Horizontal, Word.Vertical };
        internal static readonly string[] MLeaderBlockAttachmentChoices = { Word.CenterExtents, Word.InsertionPoint2 };

        private static readonly KeyValuePair<string, DxfTextAttachmentType>[] MLeaderSideAttachments =
        {
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.TopOfTopLine,
                DxfTextAttachmentType.AttachmentTopOfTop
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.MiddleOfTopLine,
                DxfTextAttachmentType.AttachmentMiddleOfTop
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.BottomOfTopLine,
                DxfTextAttachmentType.AttachmentBottomOfTop
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.UnderlineTopLine,
                DxfTextAttachmentType.AttachmentBottomOfTopLine
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(Word.MiddleOfText, DxfTextAttachmentType.AttachmentMiddle),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.MiddleOfBottomLine,
                DxfTextAttachmentType.AttachmentMiddleOfBottom
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.BottomOfBottomLine,
                DxfTextAttachmentType.AttachmentBottomOfBottom
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.UnderlineBottomLine,
                DxfTextAttachmentType.AttachmentBottomLine
            ),
            new KeyValuePair<string, DxfTextAttachmentType>(
                Word.UnderlineAllText,
                DxfTextAttachmentType.AttachmentAllLine
            ),
        };

        internal static readonly string[] MLeaderSideAttachmentChoices = MLeaderSideAttachments
            .Select(entry => entry.Key)
            .ToArray();
        internal static readonly string[] MLeaderTopAttachmentChoices = { Word.Center, Word.OverlineAndCenter };
        internal static readonly string[] MLeaderBottomAttachmentChoices = { Word.Center, Word.UnderlineAndCenter };
        internal static readonly string[] Poly2dFitChoices = { Word.None, Word.CurveFit, Word.Quadratic, Word.Cubic };
        internal static readonly string[] Poly3dFitChoices = { Word.None, Word.Quadratic, Word.Cubic };
        internal static readonly string[] EdgeVisibilityChoices = { Word.Visible, Word.Hidden };

        /// <summary>The standard scales of a viewport in the order of AutoCAD's list, those but Scale to fit and Custom.</summary>
        internal static readonly string[] ScaleChoices = StandardScales();

        /// <summary>
        /// Describes the selected entities as AutoCAD's Properties palette does. With none selected, the current settings
        /// the drawing's header holds (General: colour, layer, linetype, its scale, lineweight, transparency), the plot style,
        /// the view of the space (its centre, height and width, those of what the space draws, read-only) and Misc (the
        /// annotation scale, the UCS icon, the visual style "2D Wireframe"). With one, the box reads "Line (1)" and the rows
        /// are its General ones (its colour as ByLayer, ByBlock, Red to White, an index such as 8, or red, green and blue such
        /// as 255,128,0) and those of its kind: a line from (0, 0) to (300, 400) has Length 500.0000 and, at an <c>$AUPREC</c> of 0, Angle 53. With
        /// several, the box reads "Line (3)" where they are all of one kind and "All (3)" where not, and the rows are those they
        /// share, a value that differs shown as <see cref="CadPropertyRow.VariesText"/>. Numbers are written in the invariant
        /// culture, lengths and coordinates in the drawing's <c>$LUNITS</c> and <c>$LUPREC</c>, factors and areas in decimals
        /// to <c>$LUPREC</c>, angles in its <c>$AUNITS</c> and <c>$AUPREC</c>: at <c>$LUPREC</c> 2 that line's Length is
        /// 500.00, and in architectural units 41'-8".
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space shown; null for the document's current space.</param>
        /// <param name="handles">The handles of the selected entities, as <see cref="CadSelection.Handles"/> gives them; null
        /// or empty for none. A handle the document has no entity of is passed over.</param>
        /// <returns>The description.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadSelectionInfo Describe(
            CadDocument document,
            CadSpace space,
            IReadOnlyCollection<string> handles
        ) => Describe(document, space, handles, null);

        /// <summary>
        /// Describes the selected entities as <see cref="Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/> does, the
        /// View group of no selection showing what the canvas shows: the centre, height and width of the view's visible box, in
        /// model space the model's view and in a layout the paper's, as AutoCAD's palette shows them. A canvas 1 000 by 500
        /// pixels at 2 pixels to the unit about (100, 50) shows Center X 100.0000, Height 250.0000 and Width 500.0000.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space shown; null for the document's current space.</param>
        /// <param name="handles">The handles of the selected entities; null or empty for none.</param>
        /// <param name="view">The view of the canvas showing the space; null for the box of what the space draws, as the overload without it.</param>
        /// <returns>The description.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadSelectionInfo Describe(
            CadDocument document,
            CadSpace space,
            IReadOnlyCollection<string> handles,
            CadView view
        ) => Describe(document, space, handles, view, null);

        /// <summary>Describes the selected entities, expressing geometry coordinates, directions and planar angles in <paramref name="ucs"/> when non-null (as LIST does in the current UCS).</summary>
        internal static CadSelectionInfo Describe(
            CadDocument document,
            CadSpace space,
            IReadOnlyCollection<string> handles,
            CadView view,
            CadUcs ucs
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            return InUnitsOf(document.Database, () => Described(document, space, handles, view, ucs));
        }

        /// <summary>
        /// The rows as <see cref="Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/> gives them, but in decimals
        /// to 4 places and degrees whatever the drawing's units: what Remote and MCP answer, which programs read as numbers.
        /// </summary>
        internal static CadSelectionInfo DescribePlain(CadDocument document, IReadOnlyCollection<string> handles) =>
            Described(document, null, handles, null, null);

        private static CadSelectionInfo Described(
            CadDocument document,
            CadSpace space,
            IReadOnlyCollection<string> handles,
            CadView view,
            CadUcs ucs
        )
        {
            space = space ?? document.CurrentSpace;
            List<DxfEntity> entities = Selected(document, handles);

            if (entities.Count == 0)
            {
                return new CadSelectionInfo(Word.NoSelection, Nothing(document, space, view));
            }

            var format = new Formats(document.Database)
            {
                Document = document,
                Vertex = document.Selection.CurrentVertex,
                Ucs = ucs,
            };
            string kind = KindOf(entities[0]);
            bool oneKind = true;

            for (int i = 1; i < entities.Count && oneKind; i++)
            {
                oneKind = KindOf(entities[i]) == kind;
            }

            string label = CadTexts.Join(
                oneKind ? kind : Word.All,
                " (" + entities.Count.ToString(CultureInfo.InvariantCulture) + ")"
            );
            IReadOnlyList<string> plotStyles = document.Database.PlotStyleMode
                ? null
                : CadCurrentPlotStyle.Names(document);
            List<CadPropertyGroup> merged = null;

            foreach (DxfEntity entity in entities)
            {
                var groups = new List<CadPropertyGroup> { General(entity, document.Database, plotStyles) };

                if (oneKind)
                {
                    groups.AddRange(Own(entity, format));
                }

                merged = merged == null ? groups : Merge(merged, groups);
            }

            return new CadSelectionInfo(label, merged);
        }

        /// <summary>The entities of the handles the document has, in the order of their handles, each handle once.</summary>
        private static List<DxfEntity> Selected(CadDocument document, IReadOnlyCollection<string> handles)
        {
            var entities = new List<DxfEntity>();

            if (handles != null)
            {
                var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var sorted = new List<string>(handles.Count);

                foreach (string handle in handles)
                {
                    if (!string.IsNullOrEmpty(handle) && unique.Add(handle))
                    {
                        sorted.Add(handle);
                    }
                }

                sorted.Sort(
                    (a, b) =>
                    {
                        int byCase = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                        return byCase != 0 ? byCase : string.CompareOrdinal(a, b);
                    }
                );

                foreach (string handle in sorted)
                {
                    DxfEntity entity = document.FindSelectable(handle);

                    if (entity != null)
                    {
                        entities.Add(entity);
                    }
                }
            }

            return entities;
        }

        /// <summary>
        /// The list the selection box of the Properties palette drops down, as AutoCAD's does: the whole selection first, then, where
        /// there are objects of several kinds, one row for each kind with its count, in the order of the kinds' names. Of seven
        /// objects, five MTEXTs and two OLE frames, the rows read "All (7)", "MText (5)" and "OLE Object (2)"; of three lines the one
        /// row reads "Line (3)", which is the whole selection. <see cref="Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/>
        /// of a row's handles shows its properties as though only those objects were selected.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the selected entities; null or empty for none. A handle the document has no entity of is passed over.</param>
        /// <returns>The rows; none with no object selected.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static IReadOnlyList<CadSelectionKind> Kinds(CadDocument document, IReadOnlyCollection<string> handles)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            List<DxfEntity> entities = Selected(document, handles);
            var rows = new List<CadSelectionKind>();

            if (entities.Count == 0)
            {
                return rows;
            }

            var byKind = new SortedDictionary<string, List<string>>(KindOrder.Instance);

            foreach (DxfEntity entity in entities)
            {
                string kind = KindOf(entity);

                if (!byKind.TryGetValue(kind, out List<string> own))
                {
                    own = new List<string>();
                    byKind.Add(kind, own);
                }

                own.Add(entity.Handle);
            }

            var all = entities.Select(e => e.Handle).ToList();
            string total = all.Count.ToString(CultureInfo.InvariantCulture);

            if (byKind.Count == 1)
            {
                rows.Add(new CadSelectionKind(null, CadTexts.Join(byKind.Keys.First(), " (" + total + ")"), all));
                return rows;
            }

            // A list holds the row until it is dropped down.
            string whole = CadTexts.Lasting(CadTexts.Format("cmd.properties.all", total));
            rows.Add(new CadSelectionKind(null, whole, all));

            foreach (KeyValuePair<string, List<string>> kind in byKind)
            {
                string count = kind.Value.Count.ToString(CultureInfo.InvariantCulture);
                rows.Add(new CadSelectionKind(kind.Key, CadTexts.Join(kind.Key, " (" + count + ")"), kind.Value));
            }

            return rows;
        }

        /// <summary>The order of the kinds' names in the list: by name without regard to case, then by the letters themselves.</summary>
        private sealed class KindOrder : IComparer<string>
        {
            public static readonly KindOrder Instance = new KindOrder();

            public int Compare(string x, string y)
            {
                int order = StringComparer.OrdinalIgnoreCase.Compare(x, y);
                return order != 0 ? order : StringComparer.Ordinal.Compare(x, y);
            }
        }

        /// <summary>
        /// The rows of the View group with nothing selected, the only ones a pan or a zoom changes: the centre, the height and the
        /// width of the view shown, else of what the space draws.
        /// </summary>
        internal static IReadOnlyList<CadPropertyRow> ViewRows(CadDocument document, CadSpace space, CadView shown)
        {
            DisplayBox box =
                shown != null ? shown.VisibleBox
                : space == null ? DisplayBox.Empty
                : document.GetDisplay(space).Bounds;
            double cx = box.IsEmpty ? 0.0 : (box.MinX + box.MaxX) / 2.0;
            double cy = box.IsEmpty ? 0.0 : (box.MinY + box.MaxY) / 2.0;
            return new List<CadPropertyRow>
            {
                new CadPropertyRow(Word.CenterX, Length(cx), true),
                new CadPropertyRow(Word.CenterY, Length(cy), true),
                new CadPropertyRow(Word.CenterZ, Length(0.0), true),
                new CadPropertyRow(Word.Height2, Length(box.Height), true),
                new CadPropertyRow(Word.Width, Length(box.Width), true),
            };
        }

        /// <summary>The groups of no selection: the current settings, the plot style, the view and Misc.</summary>
        private static IReadOnlyList<CadPropertyGroup> Nothing(CadDocument document, CadSpace space, CadView shown)
        {
            DxfDatabase db = document.Database;
            var general = new List<CadPropertyRow>
            {
                new CadPropertyRow(Word.Color2, Read(() => ColorText(db.Cecolor), "ByLayer"), false),
                new CadPropertyRow(Word.Layer, Read(() => db.Clayer, "0"), false),
                new CadPropertyRow(Word.Linetype, Read(() => LinetypeText(db.Celtype), "ByLayer"), false),
                new CadPropertyRow(Word.LinetypeScale, Read(() => Factor(db.Celtscale), Factor(1.0)), false),
                new CadPropertyRow(Word.Lineweight, Read(() => LineWeightText(db.Celweight), "ByLayer"), false),
                new CadPropertyRow(
                    Word.Transparency,
                    Read(() => TransparencyText(db.Cetransparency), "ByLayer"),
                    false
                ),
            };

            bool colorDependent = Read(() => db.PlotStyleMode, true);
            string table = space?.Layout == null ? null : Read(() => space.Layout.CurrentStyleSheet, null);
            var plot = new List<CadPropertyRow>
            {
                colorDependent
                    ? new CadPropertyRow(Word.PlotStyle, CadCurrentPlotStyle.ByColor, true)
                    : new CadPropertyRow(
                        Word.PlotStyle,
                        Read(() => CadCurrentPlotStyle.Text(db), CadCurrentPlotStyle.ByLayer),
                        false,
                        CadCurrentPlotStyle.Names(document)
                    ),
                new CadPropertyRow(Word.PlotStyleTable, string.IsNullOrEmpty(table) ? Word.None : table, true),
                new CadPropertyRow(
                    Word.PlotTableAttachedTo,
                    space == null || space.IsModel ? Word.Model : Word.Layout,
                    true
                ),
                new CadPropertyRow(
                    Word.PlotTableType,
                    string.IsNullOrEmpty(table) ? Word.NotAvailable
                        : colorDependent ? Word.ColorDependent
                        : Word.Named,
                    true
                ),
            };

            IReadOnlyList<CadPropertyRow> view = ViewRows(document, space, shown);

            // The icon the canvas draws is the space's or active layout viewport's (UCSICON).
            DxfViewport iconViewport =
                space != null && ReferenceEquals(space, document.CurrentSpace) ? document.ActiveViewport : null;
            var misc = new List<CadPropertyRow>
            {
                new CadPropertyRow(
                    Word.AnnotationScale,
                    Read(() => db.Cannoscale, "1:1") ?? "1:1",
                    false,
                    CadCommands.ScaleNames(db)
                ),
                new CadPropertyRow(
                    Word.UcsIconOn,
                    YesNo(document.Ucs.IconOnOf(space, iconViewport)),
                    false,
                    YesNoChoices
                ),
                new CadPropertyRow(
                    Word.UcsIconAtOrigin,
                    YesNo(document.Ucs.IconAtOriginOf(space, iconViewport)),
                    false,
                    YesNoChoices
                ),
                new CadPropertyRow(Word.VisualStyle, CadTexts.Get("ui.new-view.2d-wireframe"), true),
            };

            var groups = new List<CadPropertyGroup>
            {
                new CadPropertyGroup(Word.General, general),
                new CadPropertyGroup(Word.PlotStyle, plot),
                new CadPropertyGroup(Word.View, view),
                new CadPropertyGroup(Word.Misc2, misc),
            };

            // In the Block Editor the definition opened comes first, as AutoCAD's Block group: its name to be read, the rest set here.
            CadBlockEditor editor = document.BlockEditor;

            if (editor != null && !editor.IsCurrentDrawing && ReferenceEquals(space, editor.Space))
            {
                DxfBlockTableRecord block = editor.Space.Block;
                groups.Insert(
                    0,
                    new CadPropertyGroup(
                        Word.Block2,
                        new List<CadPropertyRow>
                        {
                            new CadPropertyRow(Word.Name, block.Name, true),
                            new CadPropertyRow(
                                Word.Description,
                                Read(() => block.Comments, string.Empty) ?? string.Empty,
                                false
                            ),
                            new CadPropertyRow(
                                Word.Units,
                                CadCommands.UnitName(Read(() => block.Units, DxfUnits.Undefined)),
                                false,
                                CadBlockUnits.Names
                            ),
                            new CadPropertyRow(
                                Word.AllowExploding,
                                YesNo(Read(() => block.Explodable, true)),
                                false,
                                YesNoChoices
                            ),
                            new CadPropertyRow(
                                Word.ScaleUniformly,
                                YesNo(Read(() => block.BlockScaling == DxfBlockScaling.Uniform, false)),
                                false,
                                YesNoChoices
                            ),
                            new CadPropertyRow(Word.Annotative, Word.No, true),
                        }
                    )
                );
            }

            return groups;
        }

        /// <summary>
        /// The reader of the rows of one entity as the palette shows them, for Quick Select: its General rows alone, or those and
        /// the rows of its kind; the drawing's formats read once. With the drawing's document, an annotative multileader's words
        /// are read as its current annotation scale shows them.
        /// </summary>
        internal static Func<DxfEntity, bool, List<CadPropertyRow>> RowReader(
            DxfDatabase database,
            CadDocument document = null
        )
        {
            var format = new Formats(database) { Document = document };
            return (entity, own) =>
            {
                var rows = new List<CadPropertyRow>(General(entity, database).Rows);

                if (own)
                {
                    foreach (CadPropertyGroup group in Own(entity, format))
                    {
                        rows.AddRange(group.Rows);
                    }
                }

                return rows;
            };
        }

        /// <summary>
        /// The reader of one row of an entity as the palette shows it, for Quick Select: the value of the first row of the label
        /// among its General rows, or with <c>own</c> among those and the rows of its kind, null for a row it has not; only that
        /// row written out, where <see cref="RowReader"/> writes them all. The drawing's formats read once.
        /// </summary>
        internal static Func<DxfEntity, string, bool, string> ValueReader(
            DxfDatabase database,
            CadDocument document = null
        )
        {
            var format = new Formats(database) { Document = document };
            return (entity, label, own) => ReadRow(entity, database, () => format, label, own);
        }

        /// <summary>
        /// The value a row shows for one entity, as <see cref="Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/> of the
        /// entity alone writes it, null for a row it has not; only that row written out, as <see cref="ValueReader"/> does.
        /// </summary>
        internal static string RowValue(CadDocument document, DxfEntity entity, string label) =>
            ReadRow(
                entity,
                document.Database,
                () => new Formats(document.Database) { Document = document, Vertex = document.Selection.CurrentVertex },
                label,
                true
            );

        /// <summary>The General group of one entity, in AutoCAD 2021's order (Thickness only for kinds with group 39); the names its Plot style row offers are those given (<see cref="CadCurrentPlotStyle.Names(CadDocument)"/>, as the ribbon lists them), the drawing's own where none are.</summary>
        private static CadPropertyGroup General(
            DxfEntity entity,
            DxfDatabase database,
            IReadOnlyList<string> plotStyles = null
        )
        {
            bool colorDependent = Read(() => database.PlotStyleMode, true);
            var rows = new List<CadPropertyRow>
            {
                new CadPropertyRow(Word.Color2, RowText("Color", () => ColorText(entity.Color), "ByLayer"), false),
                new CadPropertyRow(Word.Layer, entity.Layer ?? "0", false),
                new CadPropertyRow(
                    Word.Linetype,
                    RowText("Linetype", () => LinetypeText(entity.Linetype), "ByLayer"),
                    false
                ),
                new CadPropertyRow(
                    Word.LinetypeScale,
                    RowText(Word.LinetypeScale2, () => Factor(entity.LinetypeScale), Factor(1.0)),
                    false
                ),
                colorDependent
                    ? new CadPropertyRow(Word.PlotStyle, "ByColor", true)
                    : new CadPropertyRow(
                        Word.PlotStyle,
                        RowText(Word.PlotStyle2, () => EntityPlotStyleText(database, entity), "ByLayer"),
                        false,
                        plotStyles ?? PlotStyleChoices(database)
                    ),
                new CadPropertyRow(
                    Word.Lineweight,
                    RowText("Lineweight", () => LineWeightText(entity.LineWeight), "ByLayer"),
                    false
                ),
                new CadPropertyRow(
                    Word.Transparency,
                    RowText("Transparency", () => TransparencyText(entity.Transparency), "ByLayer"),
                    false
                ),
                new CadPropertyRow(
                    Word.Hyperlink,
                    RowText("Hyperlink", () => CadHyperlinks.First(entity)?.DisplayString ?? string.Empty),
                    false
                ),
            };

            if (CadPropertyEditor.TryGetThickness(entity, out double thickness))
            {
                rows.Add(new CadPropertyRow(Word.Thickness, Length(thickness), false));
            }

            return new CadPropertyGroup(Word.General, rows);
        }

        /// <summary>The plot style of an entity (groups 380 and 390) in a named-plot-style drawing: ByLayer, ByBlock or the named entry.</summary>
        internal static string EntityPlotStyleText(DxfDatabase database, DxfEntity entity)
        {
            DxfFile file = entity.Item?.File;

            if (file == null)
            {
                return "ByLayer";
            }

            string type = file.CommonValueOf(entity.Item, 380)?.Trim();

            if (type == "1")
            {
                return "ByBlock";
            }

            if (type == "0")
            {
                return "ByLayer";
            }

            string handle = file.CommonValueOf(entity.Item, 390)?.Trim();

            if (!string.IsNullOrEmpty(handle) && database?.PlotStyleNameDictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in database.PlotStyleNameDictionary)
                {
                    if (string.Equals(entry.Value?.Handle, handle, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry.Key;
                    }
                }
            }

            if (type == "2")
            {
                return CadPlotStyleSheet.NormalName;
            }

            return "ByLayer";
        }

        /// <summary>The plot styles offered for an entity in a named-plot-style drawing: ByLayer, ByBlock, then the dictionary's names.</summary>
        internal static IReadOnlyList<string> PlotStyleChoices(DxfDatabase database)
        {
            var names = new List<string> { "ByLayer", "ByBlock" };

            if (database.PlotStyleNameDictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in database.PlotStyleNameDictionary)
                {
                    if (!names.Contains(entry.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        names.Add(entry.Key);
                    }
                }
            }

            return names;
        }

        /// <summary>
        /// The layer, colour, linetype, lineweight, transparency and annotation styles the entities share, as the palette
        /// writes them: for a column on COLUMNS in red and a wall on WALLS in red, the layer is
        /// <see cref="CadPropertyRow.VariesText"/> and the colour is Red. Layers and style names are compared without regard
        /// to case, as their tables are.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the entities; a handle the document has no entity of is passed over.</param>
        /// <returns>The shared values; null where there is no entity, which is what the drawing's current settings stand for.</returns>
        internal static CadSharedGeneral SharedGeneral(CadDocument document, IReadOnlyCollection<string> handles)
        {
            List<DxfEntity> entities = Selected(document, handles);

            if (entities.Count == 0)
            {
                return null;
            }

            DxfDatabase db = document.Database;
            DxfEntity first = entities[0];
            string layer = first.Layer ?? "0";
            string color = Read(() => ColorText(first.Color), "ByLayer");
            string linetype = Read(() => LinetypeText(first.Linetype), "ByLayer");
            string lineweight = Read(() => LineWeightText(first.LineWeight), "ByLayer");
            string transparency = Read(() => TransparencyText(first.Transparency), "ByLayer");
            bool colorDependent = Read(() => db.PlotStyleMode, true);
            string plotStyle = colorDependent
                ? CadCurrentPlotStyle.ByColor
                : Read(() => EntityPlotStyleText(db, first), "ByLayer");

            string textStyle = null;
            string dimStyle = null;
            string mLeaderStyle = null;
            string tableStyle = null;
            var textHandles = new List<string>();
            var dimHandles = new List<string>();
            var mLeaderHandles = new List<string>();
            var tableHandles = new List<string>();
            IReadOnlyList<string> mLeaderNames = null;
            IReadOnlyList<string> tableNames = null;

            for (int i = 0; i < entities.Count; i++)
            {
                DxfEntity entity = entities[i];

                if (i > 0)
                {
                    if (
                        layer != CadPropertyRow.VariesText
                        && !string.Equals(layer, entity.Layer ?? "0", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        layer = Varies;
                    }

                    if (color != CadPropertyRow.VariesText && color != Read(() => ColorText(entity.Color), "ByLayer"))
                    {
                        color = Varies;
                    }

                    if (
                        linetype != CadPropertyRow.VariesText
                        && !string.Equals(
                            linetype,
                            Read(() => LinetypeText(entity.Linetype), "ByLayer"),
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        linetype = Varies;
                    }

                    if (
                        lineweight != CadPropertyRow.VariesText
                        && lineweight != Read(() => LineWeightText(entity.LineWeight), "ByLayer")
                    )
                    {
                        lineweight = Varies;
                    }

                    if (
                        transparency != CadPropertyRow.VariesText
                        && transparency != Read(() => TransparencyText(entity.Transparency), "ByLayer")
                    )
                    {
                        transparency = Varies;
                    }

                    if (
                        plotStyle != CadPropertyRow.VariesText
                        && !string.Equals(
                            plotStyle,
                            colorDependent
                                ? CadCurrentPlotStyle.ByColor
                                : Read(() => EntityPlotStyleText(db, entity), "ByLayer"),
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        plotStyle = Varies;
                    }
                }

                switch (entity)
                {
                    case DxfDBText text:
                        AccumulateStyle(
                            ref textStyle,
                            textHandles,
                            entity.Handle,
                            CanonicalTextStyle(db, Read(() => text.TextStyleName, null))
                        );
                        break;
                    case DxfMText mtext:
                        AccumulateStyle(
                            ref textStyle,
                            textHandles,
                            entity.Handle,
                            CanonicalTextStyle(db, Read(() => mtext.TextStyleName, null))
                        );
                        break;
                    case DxfDimension dimension:
                        AccumulateStyle(
                            ref dimStyle,
                            dimHandles,
                            entity.Handle,
                            CanonicalDimStyle(db, Read(() => dimension.DimensionStyleName, null))
                        );
                        break;
                    case DxfLeader leader:
                        AccumulateStyle(
                            ref dimStyle,
                            dimHandles,
                            entity.Handle,
                            CanonicalDimStyle(db, Read(() => leader.DimensionStyleName, null))
                        );
                        break;
                    case DxfTolerance tolerance:
                        AccumulateStyle(
                            ref dimStyle,
                            dimHandles,
                            entity.Handle,
                            CanonicalDimStyle(db, Read(() => tolerance.DimensionStyleName, null))
                        );
                        break;
                    case DxfMLeader mleader:
                        mLeaderNames = mLeaderNames ?? MLeaderStyles(db);
                        AccumulateStyle(
                            ref mLeaderStyle,
                            mLeaderHandles,
                            entity.Handle,
                            CanonicalListed(mLeaderNames, Read(() => mleader.MLeaderStyle, null))
                        );
                        break;
                    case DxfTable table:
                        tableNames = tableNames ?? Read(() => CadTableStyleEditor.Styles(db), Array.Empty<string>());
                        AccumulateStyle(
                            ref tableStyle,
                            tableHandles,
                            entity.Handle,
                            CanonicalListed(tableNames, Read(() => table.TableStyleName, null))
                        );
                        break;
                }
            }

            return new CadSharedGeneral(
                layer,
                color,
                linetype,
                lineweight,
                transparency,
                plotStyle,
                textStyle,
                textHandles,
                dimStyle,
                dimHandles,
                mLeaderStyle,
                mLeaderHandles,
                tableStyle,
                tableHandles
            );
        }

        private static void AccumulateStyle(ref string shared, List<string> bucket, string handle, string name)
        {
            bucket.Add(handle);

            if (shared == null)
            {
                shared = name;
            }
            else if (
                shared != CadPropertyRow.VariesText
                && !string.Equals(shared, name, StringComparison.OrdinalIgnoreCase)
            )
            {
                shared = Varies;
            }
        }

        private static string CanonicalTextStyle(DxfDatabase db, string raw)
        {
            string name = string.IsNullOrEmpty(raw) ? "Standard" : raw;
            return Read(() => db.TextStyleTable.Has(name) ? db.TextStyleTable[name].Name : name, name);
        }

        private static string CanonicalDimStyle(DxfDatabase db, string raw)
        {
            string name = string.IsNullOrEmpty(raw) ? "Standard" : raw;
            return Read(() => db.DimStyleTable.Has(name) ? db.DimStyleTable[name].Name : name, name);
        }

        private static string CanonicalListed(IReadOnlyList<string> names, string raw)
        {
            string name = string.IsNullOrEmpty(raw) ? "Standard" : raw;

            foreach (string listed in names)
            {
                if (string.Equals(listed, name, StringComparison.OrdinalIgnoreCase))
                {
                    return listed;
                }
            }

            return name;
        }

        /// <summary>The groups of one entity's kind, as AutoCAD's palette heads them.</summary>
        private static IEnumerable<CadPropertyGroup> Own(DxfEntity entity, Formats f)
        {
            var groups = new List<CadPropertyGroup>();

            void Group(string title, params CadPropertyRow[] rows) => groups.Add(new CadPropertyGroup(title, rows));

            CadPropertyRow Row(string label, Func<string> value, bool isReadOnly = false) =>
                new CadPropertyRow(label, RowText(label, value), isReadOnly);

            CadPropertyRow Pick(
                string label,
                Func<string> value,
                IReadOnlyList<string> choices,
                bool isReadOnly = false
            ) => new CadPropertyRow(label, RowText(label, value), isReadOnly, choices);

            switch (entity)
            {
                case DxfLine line:
                    Group(
                        Word.Geometry2,
                        Row(Word.StartX, () => Length(line.StartPoint.X)),
                        Row(Word.StartY, () => Length(line.StartPoint.Y)),
                        Row(Word.StartZ, () => Length(line.StartPoint.Z)),
                        Row(Word.EndX, () => Length(line.EndPoint.X)),
                        Row(Word.EndY, () => Length(line.EndPoint.Y)),
                        Row(Word.EndZ, () => Length(line.EndPoint.Z)),
                        Row(Word.DeltaX, () => Length(f.OfUcs(line.EndPoint - line.StartPoint).X), true),
                        Row(Word.DeltaY, () => Length(f.OfUcs(line.EndPoint - line.StartPoint).Y), true),
                        Row(Word.DeltaZ, () => Length(f.OfUcs(line.EndPoint - line.StartPoint).Z), true),
                        Row(Word.Length, () => Length(line.Length), true),
                        Row(
                            Word.Angle,
                            () =>
                                f.Angle(
                                    Math.Atan2(line.EndPoint.Y - line.StartPoint.Y, line.EndPoint.X - line.StartPoint.X)
                                ),
                            true
                        )
                    );
                    break;
                case DxfCircle circle:
                    Group(
                        Word.Geometry2,
                        Row(Word.CenterX, () => Length(circle.Center.X)),
                        Row(Word.CenterY, () => Length(circle.Center.Y)),
                        Row(Word.CenterZ, () => Length(circle.Center.Z)),
                        Row(Word.Radius, () => Length(circle.Radius)),
                        Row(Word.Diameter, () => Length(circle.Diameter)),
                        Row(Word.Circumference, () => Length(circle.Circumference)),
                        Row(Word.Area, () => Factor(circle.Area), true),
                        Row(Word.NormalX, () => Factor(circle.Normal.X), true),
                        Row(Word.NormalY, () => Factor(circle.Normal.Y), true),
                        Row(Word.NormalZ, () => Factor(circle.Normal.Z), true)
                    );
                    break;
                case DxfArc arc:
                    // In the order of AutoCAD 2021's palette: the two ends, read-only, about the centre.
                    Group(
                        Word.Geometry2,
                        Row(Word.StartX, () => Length(arc.StartPoint.X), true),
                        Row(Word.StartY, () => Length(arc.StartPoint.Y), true),
                        Row(Word.StartZ, () => Length(arc.StartPoint.Z), true),
                        Row(Word.CenterX, () => Length(arc.Center.X)),
                        Row(Word.CenterY, () => Length(arc.Center.Y)),
                        Row(Word.CenterZ, () => Length(arc.Center.Z)),
                        Row(Word.EndX, () => Length(arc.EndPoint.X), true),
                        Row(Word.EndY, () => Length(arc.EndPoint.Y), true),
                        Row(Word.EndZ, () => Length(arc.EndPoint.Z), true),
                        Row(Word.Radius, () => Length(arc.Radius)),
                        Row(Word.StartAngle, () => f.Angle(arc.StartAngle)),
                        Row(Word.EndAngle, () => f.Angle(arc.EndAngle)),
                        Row(Word.TotalAngle, () => f.Degrees(arc.TotalAngle), true),
                        Row(Word.ArcLength, () => Length(arc.Length), true),
                        // The area between the arc and its chord, as AutoCAD closes an open curve.
                        Row(Word.Area, () => Factor(arc.Area), true),
                        Row(Word.NormalX, () => Factor(arc.Normal.X), true),
                        Row(Word.NormalY, () => Factor(arc.Normal.Y), true),
                        Row(Word.NormalZ, () => Factor(arc.Normal.Z), true)
                    );
                    break;
                case DxfEllipse ellipse:
                    Group(
                        Word.Geometry2,
                        Row(Word.CenterX, () => Length(ellipse.Center.X)),
                        Row(Word.CenterY, () => Length(ellipse.Center.Y)),
                        Row(Word.CenterZ, () => Length(ellipse.Center.Z)),
                        Row(Word.MajorRadius, () => Length(ellipse.MajorRadius)),
                        Row(Word.MinorRadius, () => Length(ellipse.MinorRadius)),
                        Row(Word.RadiusRatio, () => Factor(ellipse.RadiusRatio)),
                        // From the major axis, written as AutoCAD 2021's LIST writes them: as directions counted by
                        // ANGBASE and ANGDIR, 30 and 120 as 60 and 330 with angles counted from north, clockwise.
                        Row(Word.StartAngle, () => f.Angle(ellipse.StartAngle)),
                        Row(Word.EndAngle, () => EllipseEnd(ellipse, f)),
                        Row(Word.MajorAxisVectorX, () => Length(ellipse.MajorAxis.X), true),
                        Row(Word.MajorAxisVectorY, () => Length(ellipse.MajorAxis.Y), true),
                        Row(Word.MajorAxisVectorZ, () => Length(ellipse.MajorAxis.Z), true),
                        Row(Word.MinorAxisVectorX, () => Length(ellipse.MinorAxis.X), true),
                        Row(Word.MinorAxisVectorY, () => Length(ellipse.MinorAxis.Y), true),
                        Row(Word.MinorAxisVectorZ, () => Length(ellipse.MinorAxis.Z), true),
                        Row(Word.Area, () => Factor(ellipse.Area), true)
                    );
                    break;
                case DxfUnknownEntity region
                    when region.DxfName == "REGION" && region.GetRegionShape() is DxfRegionShape shape:
                    Group(
                        Word.Geometry2,
                        Row(Word.Area, () => Factor(shape.Area), true),
                        Row(Word.Perimeter, () => Length(shape.Perimeter), true)
                    );
                    break;
                case DxfUnknownEntity body when CadSolids.Is(body):
                {
                    // Read once: each reading goes through the solid's history.
                    DxfSolidPrimitive made = body.DxfName == "3DSOLID" ? CadSolids.PrimitiveOf(body) : null;
                    var shape = new List<CadPropertyRow>();

                    if (made != null)
                    {
                        shape.Add(Row(Word.SolidType, () => made.SolidType.ToString(), true));
                        shape.Add(Row(Word.PositionX, () => Length(made.SolidPosition.X)));
                        shape.Add(Row(Word.PositionY, () => Length(made.SolidPosition.Y)));
                        shape.Add(Row(Word.PositionZ, () => Length(made.SolidPosition.Z)));

                        foreach (CadSolids.Size size in CadSolids.Sizes)
                        {
                            if (!double.IsNaN(size.Get(made)))
                            {
                                shape.Add(Row(size.Label, () => Length(size.Get(made))));
                            }
                        }

                        if (made.Sides > 0)
                        {
                            shape.Add(Row(Word.Sides, () => made.Sides.ToString(CultureInfo.InvariantCulture)));
                        }
                    }

                    if (CadSolids.BoxOf(body) is GeoAabb3 box)
                    {
                        shape.Add(Row(Word.MinimumX, () => Length(box.Min.X), true));
                        shape.Add(Row(Word.MinimumY, () => Length(box.Min.Y), true));
                        shape.Add(Row(Word.MinimumZ, () => Length(box.Min.Z), true));
                        shape.Add(Row(Word.MaximumX, () => Length(box.Max.X), true));
                        shape.Add(Row(Word.MaximumY, () => Length(box.Max.Y), true));
                        shape.Add(Row(Word.MaximumZ, () => Length(box.Max.Z), true));
                    }

                    if (shape.Count > 0)
                    {
                        Group(Word.Geometry, shape.ToArray());
                    }

                    if (made != null)
                    {
                        Group(
                            Word.SolidHistory,
                            Pick(Word.ShowHistory, () => YesNo(made.ShowHistory), YesNoChoices),
                            Pick(Word.RecordHistory, () => YesNo(made.RecordHistory), YesNoChoices)
                        );
                    }
                    else if (body.DxfName == "3DSOLID")
                    {
                        Group(
                            Word.SolidHistory2,
                            Row(Word.History, () => CadSolids.HasHistory(body) ? Word.Record : Word.None, true)
                        );
                    }

                    break;
                }

                case DxfPolyline polyline:
                {
                    int at = VertexIndex(f.Vertex, Read(() => polyline.NumberOfVertices, 0));
                    Group(
                        Word.Geometry2,
                        Row(Word.CurrentVertex, () => (at + 1).ToString(CultureInfo.InvariantCulture)),
                        Row(Word.VertexX, () => Length(polyline.GetPoint2dAt(at).X)),
                        Row(Word.VertexY, () => Length(polyline.GetPoint2dAt(at).Y)),
                        Row(Word.StartSegmentWidth, () => Length(polyline.GetStartWidthAt(at))),
                        Row(Word.EndSegmentWidth, () => Length(polyline.GetEndWidthAt(at))),
                        Row(Word.GlobalWidth, () => Length(polyline.ConstantWidth)),
                        Row(Word.Elevation, () => Length(polyline.Elevation)),
                        Row(
                            Word.Vertices,
                            () => polyline.NumberOfVertices.ToString(CultureInfo.InvariantCulture),
                            true
                        ),
                        Row(Word.Length, () => Length(polyline.Length), true),
                        Row(Word.Area, () => Factor(polyline.Area), true)
                    );
                    Group(
                        Word.Misc,
                        Pick(Word.Closed, () => YesNo(polyline.Closed), YesNoChoices),
                        Pick(
                            Word.LinetypeGeneration,
                            () => polyline.Plinegen ? Word.Enabled2 : Word.Disabled,
                            EnabledChoices
                        )
                    );
                    break;
                }
                case DxfDBText text:
                {
                    var words = new List<CadPropertyRow>();
                    DxfDBText stands = f.Stands(text);

                    if (text is DxfAttributeDefinition definition)
                    {
                        words.Add(Row(Word.Tag, () => definition.Tag));
                        words.Add(Row(Word.Prompt, () => definition.Prompt));
                    }

                    // An attribute of a block reference: AutoCAD 2021 names its words Value, its Tag read only.
                    var attribute = text as DxfAttributeReference;

                    if (attribute != null)
                    {
                        words.Add(Row(Word.Tag, () => attribute.Tag, true));
                    }

                    words.Add(Row(attribute != null ? Word.Value : Word.Contents, () => text.TextString));
                    words.Add(Pick(Word.Style, () => text.TextStyleName, TextStyles(f.Database)));
                    words.AddRange(AnnotativeRows(text));
                    words.Add(Pick(Word.Justify, () => TextJustifyText(stands.Justify), TextJustifyChoices));

                    if (
                        TryAnnotativeTextHeights(
                            f.Database,
                            text,
                            out double paperHeight,
                            out double modelHeight,
                            out _,
                            out _
                        )
                    )
                    {
                        words.Add(Row(Word.PaperTextHeight, () => Length(paperHeight)));
                        words.Add(Row(Word.ModelTextHeight, () => Length(modelHeight)));
                    }
                    else
                    {
                        words.Add(Row(Word.Height2, () => Length(text.Height)));
                    }

                    // The two points of an aligned or fitted text turn it: AutoCAD's Properties shows its angle to be read only.
                    words.Add(Row(Word.Rotation, () => f.Angle(stands.Rotation), CadCommands.IsSpanned(stands)));
                    words.Add(Row(Word.WidthFactor, () => Factor(text.WidthFactor)));
                    words.Add(Row(Word.Obliquing, () => f.Degrees(text.Oblique)));
                    words.AddRange(TextAlignmentRows(stands, f));
                    groups.Add(new CadPropertyGroup(Word.Text2, words));
                    bool held = !stands.IsDefaultAlignment && !CadCommands.IsSpanned(stands);
                    Group(
                        Word.Geometry2,
                        Row(Word.PositionX, () => Length(f.Point(stands.Position).X), held),
                        Row(Word.PositionY, () => Length(f.Point(stands.Position).Y), held),
                        Row(Word.PositionZ, () => Length(f.Point(text.Position).Z), held)
                    );
                    var misc = new List<CadPropertyRow>();

                    if (text is DxfAttributeDefinition mode)
                    {
                        misc.Add(Pick(Word.Invisible, () => YesNo(mode.Invisible), YesNoChoices));
                        misc.Add(Pick(Word.Constant, () => YesNo(mode.Constant), YesNoChoices));
                        misc.Add(Pick(Word.Verify, () => YesNo(mode.Verifiable), YesNoChoices));
                        misc.Add(Pick(Word.Preset, () => YesNo(mode.Preset), YesNoChoices));
                        misc.Add(Pick(Word.LockPosition, () => YesNo(mode.LockPositionInBlock), YesNoChoices));
                        misc.Add(Row(Word.MultipleLines, () => YesNo(mode.IsMTextAttributeDefinition), true));
                    }

                    if (attribute != null)
                    {
                        // Read only, as AutoCAD 2021 gives them: they are the block definition's.
                        misc.Add(Row(Word.Invisible, () => YesNo(attribute.Invisible), true));
                        misc.Add(Row(Word.LockPosition, () => YesNo(attribute.LockPositionInBlock), true));
                        misc.Add(Row(Word.MultipleLines, () => YesNo(attribute.IsMTextAttribute), true));
                    }

                    misc.Add(Pick(Word.UpsideDown, () => YesNo(text.IsMirroredInY), YesNoChoices));
                    misc.Add(Pick(Word.Backward, () => YesNo(text.IsMirroredInX), YesNoChoices));
                    groups.Add(new CadPropertyGroup(Word.Misc2, misc));
                    break;
                }
                case DxfMText mtext:
                {
                    var words = new List<CadPropertyRow>
                    {
                        Row(Word.Contents, () => mtext.Text),
                        Pick(Word.Style, () => mtext.TextStyleName, TextStyles(f.Database)),
                    };
                    words.AddRange(AnnotativeRows(mtext));
                    words.Add(Pick(Word.Justify, () => JustifyText(mtext.Attachment), JustifyChoices));
                    words.Add(Pick(Word.Direction, () => DirectionText(mtext.FlowDirection), DirectionChoices));

                    if (
                        TryAnnotativeTextHeights(
                            f.Database,
                            mtext,
                            out double paperHeight,
                            out double modelHeight,
                            out _,
                            out _
                        )
                    )
                    {
                        words.Add(Row(Word.PaperTextHeight, () => Length(paperHeight)));
                        words.Add(Row(Word.ModelTextHeight, () => Length(modelHeight), true));
                    }
                    else
                    {
                        words.Add(Row(Word.TextHeight2, () => Length(mtext.TextHeight)));
                    }

                    words.Add(Row(Word.Rotation, () => f.Angle(f.TurnedToUcs(mtext.Rotation))));
                    words.Add(Row(Word.LineSpaceFactor, () => Factor(mtext.LineSpacingFactor)));
                    words.Add(Row(Word.LineSpaceDistance, () => Length(mtext.LineSpaceDistance)));
                    words.Add(
                        Pick(
                            Word.LineSpaceStyle,
                            () => mtext.LineSpacingStyle == DxfLineSpacingStyle.Exactly ? Word.Exactly : Word.AtLeast,
                            LineSpaceChoices
                        )
                    );
                    words.Add(Pick(Word.BackgroundMask, () => YesNo(mtext.BackgroundFill), YesNoChoices));
                    words.Add(Row(Word.DefinedWidth, () => Length(mtext.Width)));
                    words.AddRange(DefinedHeightRows(f.Database, mtext));
                    words.Add(Pick(Word.ColumnsOfText, () => ColumnsText(mtext.ColumnType), ColumnChoices));
                    words.Add(Pick(Word.TextFrame, () => YesNo(mtext.ShowBorders), YesNoChoices));
                    groups.Add(new CadPropertyGroup(Word.Text2, words));
                    Group(
                        Word.Geometry2,
                        Row(Word.PositionX, () => Length(f.Point(mtext.Location).X)),
                        Row(Word.PositionY, () => Length(f.Point(mtext.Location).Y)),
                        Row(Word.PositionZ, () => Length(f.Point(mtext.Location).Z))
                    );
                    break;
                }
                case DxfBlockReference insert:
                    Group(
                        Word.Geometry2,
                        Row(Word.PositionX, () => Length(f.Point(insert.Position).X)),
                        Row(Word.PositionY, () => Length(f.Point(insert.Position).Y)),
                        Row(Word.PositionZ, () => Length(f.Point(insert.Position).Z)),
                        Row(Word.ScaleX, () => Factor(insert.ScaleFactors.X)),
                        Row(Word.ScaleY, () => Factor(insert.ScaleFactors.Y)),
                        Row(Word.ScaleZ, () => Factor(insert.ScaleFactors.Z))
                    );

                    // A dynamic block's properties, as AutoCAD's Custom group lists them; its anonymous copy named by the block.
                    List<CadPropertyRow> custom = Read(
                        () => CadDynamicBlocks.CustomRows(insert, f.Turned),
                        new List<CadPropertyRow>()
                    );

                    if (custom.Count > 0)
                    {
                        groups.Add(new CadPropertyGroup(Word.CustomGroup, custom));
                    }

                    var about = new List<CadPropertyRow>
                    {
                        Row(Word.Name, () => CadDynamicBlocks.NameOf(insert), true),
                        Row(Word.Rotation, () => f.Angle(insert.Rotation)),
                        Row(Word.BlockUnit, () => CadCommands.UnitName(insert.BlockUnit), true),
                        Row(Word.UnitFactor, () => Factor(insert.UnitFactor), true),
                    };

                    // An external reference alone has a path saved with it.
                    if (Read(() => insert.BlockTableRecord.IsFromExternalReference, false))
                    {
                        about.Add(Row(Word.SavedPath, () => insert.BlockTableRecord.PathName, true));
                    }

                    groups.Add(new CadPropertyGroup(Word.Misc2, about));
                    AttributesOf(insert, groups);
                    break;
                case DxfMLeader mleader:
                    // One copy of the multileader as the current scale shows it, made only where a row asks.
                    var scaled = new Lazy<DxfMLeader>(() => f.Shown(mleader));
                    var shown = new Lazy<DxfMText>(() => scaled.Value.MText);
                    Group(
                        Word.Misc,
                        Pick(Word.MultileaderStyle, () => mleader.MLeaderStyle, MLeaderStyles(f.Database)),
                        Row(
                            Word.OverallScale,
                            () => Factor(mleader.Scale),
                            Read(() => mleader.Annotative == DxfAnnotativeStates.True, false)
                        ),
                        Pick(
                            Word.ContentType,
                            () => MLeaderContentTypeText(mleader.ContentType),
                            MLeaderContentTypeChoices
                        )
                    );
                    Group(
                        Word.Leaders,
                        Pick(Word.LeaderType, () => LeaderTypeText(mleader.LeaderLineType), LeaderTypeChoices),
                        Row(Word.LeaderColor, () => ColorText(mleader.LeaderLineColor)),
                        Row(Word.LeaderLinetype, () => MLeaderLinetypeText(mleader), true),
                        Row(Word.LeaderLineweight, () => LineWeightText(mleader.LeaderLineWeight)),
                        Pick(Word.Arrowhead, () => CadArrowheads.NameOf(mleader.ArrowSymbol), CadArrowheads.Names),
                        Row(Word.ArrowheadSize, () => Length(mleader.ArrowSize)),
                        Pick(Word.HorizontalLanding, () => YesNo(mleader.EnableDogleg), YesNoChoices),
                        Row(Word.LandingDistance, () => Length(mleader.DoglegLength)),
                        Pick(Word.ExtendLeaderToText, () => YesNo(mleader.ExtendLeaderToText), YesNoChoices)
                    );

                    if (Read(() => mleader.ContentType == DxfContentType.MTextContent && mleader.MText != null, false))
                    {
                        // Which attachment rows there are is asked only where one of them may be read.
                        bool vertical =
                            (_only == null || _only.Contains("Attachment"))
                            && Read(() => CadCommands.AttachedVertically(mleader, f.Document), false);
                        var textRows = new List<CadPropertyRow>
                        {
                            Row(Word.Contents, () => mleader.MText.Text),
                            Pick(Word.TextStyle2, () => mleader.MText.TextStyleName, TextStyles(f.Database)),
                            Pick(
                                Word.Justify,
                                () => MLeaderAlignmentText(scaled.Value.TextAlignmentType),
                                MLeaderAlignmentChoices
                            ),
                            Row(Word.TextHeight2, () => Length(scaled.Value.TextHeight)),
                            Row(Word.Rotation, () => f.Angle(shown.Value.Rotation)),
                            Row(Word.DefinedWidth, () => Length(shown.Value.Width)),
                            Row(Word.TextColor2, () => ColorText(mleader.TextColor)),
                            Pick(Word.TextFrame, () => YesNo(mleader.EnableFrameText), YesNoChoices),
                            Row(Word.LandingGap, () => Length(mleader.LandingGap)),
                            Pick(
                                Word.AttachmentType,
                                () => vertical ? Word.Vertical : Word.Horizontal,
                                MLeaderAttachDirectionChoices
                            ),
                        };

                        if (vertical)
                        {
                            textRows.Add(
                                Pick(
                                    Word.TopAttachment,
                                    () =>
                                        MLeaderVerticalAttachmentText(
                                            CadCommands.ContextAttachment(
                                                scaled.Value,
                                                DxfLeaderDirectionType.TopLeader
                                            ),
                                            true
                                        ),
                                    MLeaderTopAttachmentChoices
                                )
                            );
                            textRows.Add(
                                Pick(
                                    Word.BottomAttachment,
                                    () =>
                                        MLeaderVerticalAttachmentText(
                                            CadCommands.ContextAttachment(
                                                scaled.Value,
                                                DxfLeaderDirectionType.BottomLeader
                                            ),
                                            false
                                        ),
                                    MLeaderBottomAttachmentChoices
                                )
                            );
                        }
                        else
                        {
                            textRows.Add(
                                Pick(
                                    Word.LeftAttachment,
                                    () =>
                                        MLeaderSideAttachmentText(
                                            CadCommands.ContextAttachment(
                                                scaled.Value,
                                                DxfLeaderDirectionType.LeftLeader
                                            )
                                        ),
                                    MLeaderSideAttachmentChoices
                                )
                            );
                            textRows.Add(
                                Pick(
                                    Word.RightAttachment,
                                    () =>
                                        MLeaderSideAttachmentText(
                                            CadCommands.ContextAttachment(
                                                scaled.Value,
                                                DxfLeaderDirectionType.RightLeader
                                            )
                                        ),
                                    MLeaderSideAttachmentChoices
                                )
                            );
                        }

                        groups.Add(new CadPropertyGroup(Word.Text2, textRows));
                    }
                    else if (Read(() => mleader.ContentType == DxfContentType.BlockContent, false))
                    {
                        Group(
                            Word.Block,
                            Pick(
                                Word.SourceBlock,
                                () => mleader.BlockContent?.Name ?? string.Empty,
                                BlockNames(f.Database)
                            ),
                            Pick(
                                Word.Attachment,
                                () =>
                                    mleader.BlockConnectionType == DxfBlockConnectionType.ConnectBase
                                        ? Word.InsertionPoint2
                                        : Word.CenterExtents,
                                MLeaderBlockAttachmentChoices
                            ),
                            Row(Word.BlockColor, () => ColorText(mleader.BlockColor)),
                            Row(Word.BlockScale, () => Factor(mleader.BlockScale.X)),
                            Row(Word.BlockRotation, () => f.Angle(mleader.BlockRotation))
                        );
                    }

                    break;
                case DxfDimension dimension:
                    groups.AddRange(DimensionGroups(dimension, f));
                    break;
                case DxfTolerance tolerance:
                {
                    // As AutoCAD's palette heads a TOLERANCE's rows, each variable read from its override, else its style's.
                    DxfDimStyleTableRecord data = Read(() => tolerance.GetDimstyleData(), null);
                    Group(
                        Word.Misc2,
                        Pick(
                            Word.DimStyle2,
                            () => tolerance.DimensionStyleName,
                            f.DimStyles(tolerance.DimensionStyleName)
                        )
                    );
                    Group(Word.LinesArrows2, Row(Word.DimLineColor2, () => ColorText(data.Dimclrd)));
                    Group(Word.Fit2, Row(Word.DimScaleOverall2, () => Factor(data.Dimscale)));
                    Group(
                        Word.Text,
                        Row(Word.TextColor2, () => ColorText(data.Dimclrt)),
                        Row(Word.TextHeight2, () => Length(data.Dimtxt)),
                        Row(Word.TextOverride, () => tolerance.Text)
                    );
                    Group(
                        Word.Geometry,
                        Coordinates(Word.Position, () => f.Point(ToleranceAt(f.Database, tolerance)), false).ToArray()
                    );
                    break;
                }
                case DxfHatch hatch:
                {
                    bool gradient = Read(() => hatch.IsGradient, false);
                    bool solid = gradient || Read(() => hatch.IsSolidFill, false);
                    bool user = !solid && Read(() => hatch.PatternType == DxfHatchPatternType.UserDefined, false);
                    var pattern = new List<CadPropertyRow>
                    {
                        Pick(Word.Type, () => HatchTypeText(hatch.PatternType), HatchTypeChoices, gradient),
                        Row(Word.PatternName, () => gradient ? hatch.GradientName : hatch.PatternName, gradient),
                        Row(
                            Word.Angle,
                            () => f.Angle(gradient ? hatch.GradientAngle : hatch.PatternAngle),
                            solid && !gradient
                        ),
                        Row(Word.Scale, () => Factor(hatch.PatternScale), solid || user),
                        Row(Word.Spacing, () => Length(hatch.PatternSpace), !user),
                        Pick(Word.Double, () => YesNo(hatch.PatternDouble), YesNoChoices, !user),
                        Row(
                            Word.OriginX,
                            () =>
                                solid || hatch.NumberOfPatternDefinitions == 0
                                    ? Length(0.0)
                                    : Length(CadHatchOrigin.Shown(hatch, f.Document).X),
                            solid || user
                        ),
                        Row(
                            Word.OriginY,
                            () =>
                                solid || hatch.NumberOfPatternDefinitions == 0
                                    ? Length(0.0)
                                    : Length(CadHatchOrigin.Shown(hatch, f.Document).Y),
                            solid || user
                        ),
                    };

                    if (gradient)
                    {
                        pattern.AddRange(GradientRows(hatch));
                    }
                    else if (!solid && !user)
                    {
                        // After Scale, which the pen's width is another word for.
                        pattern.Insert(
                            pattern.FindIndex(r => r.Label == "Scale") + 1,
                            Pick(
                                Word.IsoPenWidth,
                                () => IsoPenWidthText(hatch.PatternScale),
                                IsoPenWidthChoices,
                                !IsIsoPattern(hatch)
                            )
                        );
                    }

                    Group(Word.Pattern, pattern.ToArray());
                    Group(
                        Word.Geometry2,
                        Row(Word.Elevation, () => Length(hatch.Elevation)),
                        Row(Word.Area, () => Factor(CadHatchBoundaries.MeasureArea(hatch)), true)
                    );
                    Group(
                        Word.Misc,
                        Pick(
                            Word.Associative2,
                            () => YesNo(hatch.Associative),
                            YesNoChoices,
                            Read(() => hatch.Annotative == DxfAnnotativeStates.True, true)
                        ),
                        Pick(Word.IslandDetection, () => IslandText(hatch.HatchStyle), IslandChoices),
                        Row(Word.BackgroundColor, () => BackgroundText(hatch.BackgroundColor))
                    );
                    break;
                }

                case DxfOle2Frame ole:
                    // As AutoCAD 2021's palette gives an OLE object: where and how large it stands, its scale in percent of the
                    // size it has at 100 percent, whether the two scale together, what kind of object it is and what application
                    // draws it, and the quality it plots in.
                    Group(
                        "OLE",
                        Row(Word.PositionX, () => Length(f.Point(ole.Location).X)),
                        Row(Word.PositionY, () => Length(f.Point(ole.Location).Y)),
                        Row(Word.Width, () => Length(ole.WcsWidth)),
                        Row(Word.Height2, () => Length(ole.WcsHeight)),
                        Row(Word.ScaleWidth, () => Percent(ole.ScaleWidth)),
                        Row(Word.ScaleHeight, () => Percent(ole.ScaleHeight)),
                        Pick(Word.LockAspect, () => YesNo(ole.LockAspect), YesNoChoices),
                        Row(Word.Type, () => OleTypeText(ole.Type), true),
                        Pick(Word.PlotQuality, () => OleQualityText(ole.OutputQuality), OleQualityChoices),
                        Row(Word.SourceApplication, () => ole.UserType, true)
                    );
                    break;
                case DxfViewport viewport:
                    Group(
                        Word.Geometry2,
                        Row(Word.CenterX, () => Length(f.Point(viewport.CenterPoint).X)),
                        Row(Word.CenterY, () => Length(f.Point(viewport.CenterPoint).Y)),
                        Row(Word.CenterZ, () => Length(f.Point(viewport.CenterPoint).Z)),
                        Row(Word.Height2, () => Length(viewport.Height)),
                        Row(Word.Width, () => Length(viewport.Width))
                    );
                    Group(
                        Word.Misc,
                        Pick(Word.On2, () => YesNo(viewport.On), YesNoChoices),
                        Row(Word.Clipped, () => YesNo(viewport.NonRectClipOn), true),
                        Pick(Word.DisplayLocked, () => YesNo(viewport.Locked), YesNoChoices),
                        Pick(
                            Word.AnnotationScale,
                            () => ViewportAnnotationScaleText(f.Database, viewport),
                            ViewportAnnotationScaleChoices(f.Database)
                        ),
                        Pick(Word.StandardScale, () => ScaleText(viewport.StandardScale), ScaleChoices),
                        Row(Word.CustomScale, () => Scale(viewport.CustomScale)),
                        Pick(Word.UcsPerViewport, () => YesNo(viewport.UcsPerViewport), YesNoChoices),
                        Row(
                            Word.LayerPropertyOverrides,
                            () => YesNo(f.Database.LayerTable.Any(l => l.HasViewportOverrides(viewport))),
                            true
                        ),
                        Row(Word.VisualStyle, () => CadTexts.Get("ui.new-view.2d-wireframe"), true),
                        Pick(Word.ShadePlot, () => ShadePlotText(viewport.ShadePlot), ShadePlotChoices)
                    );
                    break;
            }

            groups.AddRange(KindGroups(entity, f));
            AddAnnotative(entity, groups);
            return groups;
        }

        /// <summary>
        /// The Annotative and (when annotative) Annotative scale rows of an entity, empty when the kind is never annotative.
        /// </summary>
        private static List<CadPropertyRow> AnnotativeRows(DxfEntity entity)
        {
            var rows = new List<CadPropertyRow>();
            DxfAnnotativeStates state = Read(() => entity.Annotative, DxfAnnotativeStates.NotApplicable);

            if (state == DxfAnnotativeStates.NotApplicable)
            {
                return rows;
            }

            bool yes = state == DxfAnnotativeStates.True;
            rows.Add(
                new CadPropertyRow(Word.Annotative, YesNo(yes), !CadCommands.CanMakeAnnotative(entity), YesNoChoices)
            );

            if (yes)
            {
                rows.Add(
                    new CadPropertyRow(
                        Word.AnnotativeScale,
                        Read(() => string.Join(", ", entity.GetContexts().Select(s => s.Name)), string.Empty),
                        true
                    )
                );
            }

            return rows;
        }

        /// <summary>
        /// The annotation scale an entity is currently read at: the space's current annotation scale when supported by
        /// the entity, else the entity's default context scale (matching AutoCAD 2021). Null when the entity has no contexts.
        /// </summary>
        internal static DxfAnnotationScale ActiveAnnotationScale(DxfDatabase database, DxfEntity entity) =>
            ActiveAnnotationScale(database, entity, out _);

        private static DxfAnnotationScale ActiveAnnotationScale(
            DxfDatabase database,
            DxfEntity entity,
            out DxfAnnotationScale current
        )
        {
            current = null;

            if (database == null || entity == null)
            {
                return null;
            }

            DxfEntity host =
                entity is DxfAttributeReference attribute && attribute.Owner is DxfBlockReference owner
                    ? owner
                    : entity;
            bool isModel = !Read(() => host.BlockName, string.Empty)
                .StartsWith("*Paper_Space", StringComparison.OrdinalIgnoreCase);
            DxfAnnotationScale spaceCurrent = Read(
                () => CadCommands.ScaleNamed(database, isModel ? database.Cannoscale : "1:1"),
                null
            );
            current = spaceCurrent;

            if (spaceCurrent != null && Read(() => entity.HasContext(spaceCurrent), false))
            {
                return spaceCurrent;
            }

            return DefaultContextScale(entity) ?? (ReferenceEquals(host, entity) ? null : DefaultContextScale(host));
        }

        /// <summary>
        /// Computes the Paper text height, Model text height, read-to-model scale factor and shown-context ratio of an
        /// annotative TEXT, ATTDEF, ATTRIB or MTEXT at the active scale (the space's current annotation scale when supported by
        /// the entity, else the entity's default context scale, matching AutoCAD 2021). Returns false when not annotative.
        /// </summary>
        internal static bool TryAnnotativeTextHeights(
            DxfDatabase database,
            DxfEntity entity,
            out double paperHeight,
            out double modelHeight,
            out double factor,
            out double shownRatio
        )
        {
            paperHeight = 0.0;
            modelHeight = 0.0;
            factor = 1.0;
            shownRatio = 1.0;

            if (
                database == null
                || entity == null
                || Read(() => entity.Annotative, DxfAnnotativeStates.NotApplicable) != DxfAnnotativeStates.True
            )
            {
                return false;
            }

            double rawHeight;

            if (entity is DxfMText mtext)
            {
                rawHeight = Read(() => mtext.TextHeight, 2.5);
            }
            else if (entity is DxfDBText text)
            {
                rawHeight = Read(() => text.Height, 2.5);
            }
            else
            {
                return false;
            }

            DxfAnnotationScale active = ActiveAnnotationScale(database, entity, out DxfAnnotationScale current);

            if (active != null && active.Scale > 0.0 && Read(() => entity.HasContext(active), false))
            {
                entity.TryFactorAt(active, true, out double scaleFactor);
                factor = scaleFactor > 0.0 && !double.IsInfinity(scaleFactor) ? scaleFactor : 1.0;
                modelHeight = rawHeight * factor;
                shownRatio = factor * active.Scale;
                paperHeight = modelHeight * active.Scale;
                return true;
            }

            double fallbackScale = current != null && current.Scale > 0.0 ? current.Scale : 1.0;
            factor = 1.0;
            shownRatio = fallbackScale;
            modelHeight = rawHeight;
            paperHeight = rawHeight * fallbackScale;
            return true;
        }

        internal static DxfAnnotationScale DefaultContextScale(DxfEntity entity)
        {
            IReadOnlyList<DxfObjectContext> contexts = Read(
                () => entity.GetContexts(),
                Array.Empty<DxfObjectContext>()
            );
            DxfAnnotationScale first = null;
            string defaultHandle = DefaultScaleHandle(entity);

            foreach (DxfObjectContext context in contexts)
            {
                if (context is DxfAnnotationScale scale && scale.Scale > 0.0)
                {
                    first = first ?? scale;

                    if (
                        defaultHandle != null
                        && string.Equals(scale.Handle, defaultHandle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return scale;
                    }
                }
            }

            return first;
        }

        private static string DefaultScaleHandle(DxfEntity entity)
        {
            List<CadCommands.AnnotationScaleContextInfo> contexts = Read(
                () => CadCommands.ReadAnnotationScaleContexts(entity),
                null
            );

            if (contexts == null)
            {
                return null;
            }

            foreach (CadCommands.AnnotationScaleContextInfo info in contexts)
            {
                if (info.IsDefault && info.ScaleHandle != null)
                {
                    return info.ScaleHandle;
                }
            }

            return null;
        }

        /// <summary>
        /// The rows of an annotative object, as AutoCAD's palette gives them in Misc: Annotative, Yes or No (read only for a kind the
        /// presenter does not make annotative), and Annotative scale, the scales the object is shown at, comma apart. TEXT, ATTDEF
        /// and MTEXT emit their annotative rows inline in the Text group; an object that can never be annotative gives none.
        /// </summary>
        private static void AddAnnotative(DxfEntity entity, List<CadPropertyGroup> groups)
        {
            if (entity is DxfDBText || entity is DxfMText)
            {
                return;
            }

            List<CadPropertyRow> rows = AnnotativeRows(entity);

            if (rows.Count == 0)
            {
                return;
            }

            int at = groups.FindIndex(g => g.Title == "Misc");

            if (at < 0)
            {
                groups.Add(new CadPropertyGroup(Word.Misc2, rows));
                return;
            }

            groups[at] = new CadPropertyGroup(Word.Misc2, groups[at].Rows.Concat(rows).ToList());
        }

        /// <summary>The groups two sets share, by title and label, in the order of the first; a value that differs varies.</summary>
        private static List<CadPropertyGroup> Merge(List<CadPropertyGroup> first, List<CadPropertyGroup> second)
        {
            var result = new List<CadPropertyGroup>();

            foreach (CadPropertyGroup group in first)
            {
                CadPropertyGroup other = second.Find(g => g.Title == group.Title);

                if (other == null)
                {
                    continue;
                }

                var rows = new List<CadPropertyRow>();

                foreach (CadPropertyRow row in group.Rows)
                {
                    CadPropertyRow match = null;

                    foreach (CadPropertyRow candidate in other.Rows)
                    {
                        if (candidate.Label == row.Label)
                        {
                            match = candidate;
                            break;
                        }
                    }

                    if (match != null)
                    {
                        StringComparison comparison = CaseInsensitiveLabels.Contains(row.Label)
                            ? StringComparison.OrdinalIgnoreCase
                            : StringComparison.Ordinal;
                        bool sameValue = string.Equals(match.Value, row.Value, comparison);
                        rows.Add(
                            sameValue && match.IsReadOnly == row.IsReadOnly
                                ? row
                                : new CadPropertyRow(
                                    row.Label,
                                    sameValue ? row.Value : Varies,
                                    row.IsReadOnly || match.IsReadOnly,
                                    row.Choices
                                )
                        );
                    }
                }

                if (rows.Count > 0)
                {
                    result.Add(new CadPropertyGroup(group.Title, rows));
                }
            }

            return result;
        }

        private static readonly HashSet<string> CaseInsensitiveLabels = new HashSet<string>(StringComparer.Ordinal)
        {
            "Layer",
            "Linetype",
            "Style",
            "Text style", // not translated: a name a row is found by
            "Dim style", // not translated: a name a row is found by
            "Multileader style", // not translated: a name a row is found by
            "Table style", // not translated: a name a row is found by
            "Pattern name", // not translated: a name a row is found by
            "Name",
            "Arrow 1",
            "Arrow 2",
            "Arrow",
            "Arrowhead",
            "Leader linetype", // not translated: a name a row is found by
            "Source block", // not translated: a name a row is found by
            "Plot style", // not translated: a name a row is found by
            "Dim line linetype", // not translated: a name a row is found by
            "Ext line 1 linetype", // not translated: a name a row is found by
            "Ext line 2 linetype", // not translated: a name a row is found by
        };

        /// <summary>The name AutoCAD's palette gives an entity's kind: Line, Circle, Polyline, Block Reference, Rotated Dimension.</summary>
        internal static string KindOf(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine _:
                    return Word.Line;
                case DxfCircle _:
                    return Word.Circle;
                case DxfArc _:
                    return Word.Arc;
                case DxfEllipse _:
                    return Word.Ellipse;
                case DxfPolyline _:
                    return Word.Polyline;
                case DxfPolyline2d _:
                    return Word.Of2dPolyline;
                case DxfPolyline3d _:
                    return Word.Of3dPolyline;
                case DxfSpline _:
                    return Word.Spline;
                case DxfHelix _:
                    return Word.Helix;
                case DxfLeader _:
                    return Word.Leader;
                case DxfXline _:
                    return Word.Xline;
                case DxfRay _:
                    return Word.Ray;
                case DxfAttributeDefinition _:
                    return Word.AttributeDefinition;
                case DxfAttributeReference _:
                    return Word.Attribute;
                case DxfDBText _:
                    return Word.Text;
                case DxfMText _:
                    return Word.Mtext2;
                case DxfMInsertBlock _:
                    return Word.MinsertBlock;
                case DxfBlockReference _:
                    return Word.BlockReference;
                case DxfRotatedDimension _:
                    return Word.RotatedDimension;
                case DxfAlignedDimension _:
                    return Word.AlignedDimension;
                case DxfRadialDimension _:
                    return Word.RadialDimension;
                case DxfRadialDimensionLarge _:
                    return Word.RadialDimensionLarge;
                case DxfDiametricDimension _:
                    return Word.DiametricDimension;
                case DxfArcDimension _:
                    return Word.ArcDimension;
                case DxfOrdinateDimension _:
                    return Word.OrdinateDimension;
                case DxfLineAngularDimension2 _:
                case DxfPoint3AngularDimension _:
                    return Word.AngularDimension;
                case DxfDimension _:
                    return "Dimension";
                case DxfHatch _:
                    return Word.Hatch;
                case DxfViewport _:
                    return Word.Viewport;
                case DxfMLeader _:
                    return Word.Multileader;
                case DxfTable _:
                    return Word.Table2;
                case DxfWipeout _:
                    return Word.Wipeout;
                case DxfRasterImage _:
                    return Word.RasterImage;
                case DxfPdfUnderlay _:
                    return Word.PdfUnderlay;
                case DxfSolid _:
                    return Word.Solid;
                case DxfFace _:
                    return Word.Of3dFace;
                case DxfDBPoint _:
                    return Word.Point;
                case DxfUnknownEntity mline when mline.DxfName == "MLINE":
                    return Word.Mline;
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    return Word.Region;
                case DxfUnknownEntity body when CadSolids.Is(body):
                    return SolidKind(body.DxfName);
                case DxfOle2Frame _:
                    return Word.OleObject;
                default:
                    string name = entity.GetType().Name;
                    return name.StartsWith("Dxf", StringComparison.Ordinal) ? name.Substring(3) : name;
            }
        }

        // The names AutoCAD 2021 gives the kinds of ACIS data in PROPERTIES.
        private static string SolidKind(string dxfName)
        {
            switch (dxfName)
            {
                case "3DSOLID":
                    return Word.Of3dSolid;
                case "BODY":
                    return Word.Body;
                case "PLANESURFACE":
                    return Word.PlaneSurface;
                case "NURBSURFACE":
                    return Word.NurbsSurface;
                case "EXTRUDEDSURFACE":
                    return Word.ExtrudedSurface;
                case "REVOLVEDSURFACE":
                    return Word.RevolvedSurface;
                case "LOFTEDSURFACE":
                    return Word.LoftedSurface;
                case "SWEPTSURFACE":
                    return Word.SweptSurface;
                default:
                    return Word.Surface;
            }
        }

        /// <summary>The End angle of an ellipse or an elliptical arc; 360 for a whole ellipse, as AutoCAD 2021 gives it.</summary>
        private static string EllipseEnd(DxfEllipse ellipse, Formats f)
        {
            string end = f.Angle(ellipse.EndAngle);
            return ellipse.Closed && end == f.Plain(0.0) ? f.Degrees(2.0 * Math.PI) : end;
        }

        /// <summary>The End angle row of an ellipse of a drawing, as the palette writes it.</summary>
        internal static string EllipseEnd(DxfDatabase database, DxfEllipse ellipse) =>
            EllipseEnd(ellipse, new Formats(database));

        private static bool IsAngular(DxfDimension dimension) =>
            dimension is DxfLineAngularDimension2 || dimension is DxfPoint3AngularDimension;

        /// <summary>A colour as the palette writes it: ByLayer, ByBlock, Red to White, an index, or red, green and blue.</summary>
        internal static string ColorText(DxfColor color)
        {
            if (color == null || color.IsByLayer)
            {
                return "ByLayer";
            }

            if (color.IsByBlock)
            {
                return "ByBlock";
            }

            if (color.IsByColor)
            {
                return !string.IsNullOrEmpty(color.ColorName)
                    ? color.ColorName
                    : color.Red.ToString(CultureInfo.InvariantCulture)
                        + ","
                        + color.Green.ToString(CultureInfo.InvariantCulture)
                        + ","
                        + color.Blue.ToString(CultureInfo.InvariantCulture);
            }

            if (color.IsNone)
            {
                return Word.None;
            }

            int index = color.ColorIndex;
            return index >= 1 && index <= 7 ? ColorNames[index] : index.ToString(CultureInfo.InvariantCulture);
        }

        private static string LinetypeText(string name)
        {
            if (string.IsNullOrEmpty(name) || string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return "ByLayer";
            }

            if (string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                return "ByBlock";
            }

            return string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase) ? "Continuous" : name;
        }

        internal static string LineWeightText(DxfLineWeight weight)
        {
            switch (weight)
            {
                case DxfLineWeight.ByLayer:
                    return "ByLayer";
                case DxfLineWeight.ByBlock:
                    return "ByBlock";
                case DxfLineWeight.ByLineWeightDefault:
                    return Word.Default;
                default:
                    int raw = (int)weight;
                    return raw >= 0
                        ? (raw / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm"
                        : Word.Default;
            }
        }

        /// <summary>A transparency as AutoCAD's CETRANSPARENCY integer: -1 ByLayer, -2 ByBlock, or 0 to 90 per cent.</summary>
        internal static int TransparencyCode(DxfTransparency transparency) =>
            transparency.IsByBlock ? -2
            : !transparency.IsByAlpha ? -1
            : (int)Math.Round((255 - transparency.Alpha) * 100.0 / 255.0, MidpointRounding.AwayFromZero);

        /// <summary>A transparency as the palette writes it: ByLayer, ByBlock, or a per cent from 0, solid, to 90.</summary>
        internal static string TransparencyText(DxfTransparency transparency) =>
            TransparencyTextFromCode(TransparencyCode(transparency));

        /// <summary>Formats a CETRANSPARENCY integer code (-1 ByLayer, -2 ByBlock, 0 to 90) for display.</summary>
        internal static string TransparencyTextFromCode(int code) =>
            code == -2 ? "ByBlock"
            : code == -1 ? "ByLayer"
            : code.ToString(CultureInfo.InvariantCulture);

        internal static string ScaleText(DxfStandardScaleType scale)
        {
            string name = scale.ToString();

            if (scale == DxfStandardScaleType.ScaleToFit)
            {
                return Word.ScaleToFit;
            }

            if (scale == DxfStandardScaleType.CustomScale)
            {
                return Word.Custom;
            }

            int to = name.IndexOf("To", StringComparison.Ordinal);

            if (
                name.StartsWith("Scale", StringComparison.Ordinal)
                && to > 5
                && int.TryParse(name.Substring(5, to - 5), NumberStyles.None, CultureInfo.InvariantCulture, out int a)
                && int.TryParse(name.Substring(to + 2), NumberStyles.None, CultureInfo.InvariantCulture, out int b)
            )
            {
                return a.ToString(CultureInfo.InvariantCulture) + ":" + b.ToString(CultureInfo.InvariantCulture);
            }

            return name;
        }

        private static string[] StandardScales()
        {
            var names = new List<string>();

            foreach (DxfStandardScaleType scale in (DxfStandardScaleType[])Enum.GetValues(typeof(DxfStandardScaleType)))
            {
                if (scale != DxfStandardScaleType.ScaleToFit && scale != DxfStandardScaleType.CustomScale)
                {
                    names.Add(ScaleText(scale));
                }
            }

            return names.ToArray();
        }

        /// <summary>The standard scale a name of <see cref="ScaleChoices"/> stands for, as 1:50; false for none.</summary>
        internal static bool TryParseScale(string text, out DxfStandardScaleType scale)
        {
            foreach (DxfStandardScaleType each in (DxfStandardScaleType[])Enum.GetValues(typeof(DxfStandardScaleType)))
            {
                if (
                    each != DxfStandardScaleType.ScaleToFit
                    && each != DxfStandardScaleType.CustomScale
                    && string.Equals(ScaleText(each), text, StringComparison.OrdinalIgnoreCase)
                )
                {
                    scale = each;
                    return true;
                }
            }

            scale = DxfStandardScaleType.CustomScale;
            return false;
        }

        /// <summary>The Attributes group of a block reference, a row of each attribute by its tag.</summary>
        private static void AttributesOf(DxfBlockReference insert, List<CadPropertyGroup> groups)
        {
            var attributes = new List<CadPropertyRow>();

            foreach (
                DxfAttributeReference attribute in Read(
                    () => (IEnumerable<DxfAttributeReference>)insert.AttributeCollection,
                    Array.Empty<DxfAttributeReference>()
                )
            )
            {
                if (
                    !attribute.IsErased
                    && !string.IsNullOrEmpty(attribute.Tag)
                    && attributes.TrueForAll(r => r.Label != attribute.Tag)
                )
                {
                    attributes.Add(
                        new CadPropertyRow(
                            attribute.Tag,
                            Read(() => attribute.TextString, string.Empty),
                            Read(() => attribute.IsConstant, false)
                        )
                    );
                }
            }

            if (attributes.Count > 0)
            {
                groups.Add(new CadPropertyGroup(Word.Attributes, attributes));
            }
        }

        /// <summary>The names of the drawing's text styles a text can be given from a list, those of no external reference, in the order of the table.</summary>
        private static IReadOnlyList<string> TextStyles(DxfDatabase database)
        {
            var names = new List<string>();

            foreach (
                DxfTextStyleTableRecord style in Read(
                    () => (IEnumerable<DxfTextStyleTableRecord>)database.TextStyleTable,
                    Array.Empty<DxfTextStyleTableRecord>()
                )
            )
            {
                if (!string.IsNullOrEmpty(style.Name) && !style.IsShapeFile && !style.IsDependent)
                {
                    names.Add(style.Name);
                }
            }

            return names;
        }

        /// <summary>The names of the drawing's multileader styles, in the order of its dictionary.</summary>
        private static IReadOnlyList<string> MLeaderStyles(DxfDatabase database)
        {
            var names = new List<string>();

            foreach (
                DxfDBDictionaryEntry entry in Read(
                    () => (IEnumerable<DxfDBDictionaryEntry>)database.MLeaderStyleDictionary,
                    null
                ) ?? Array.Empty<DxfDBDictionaryEntry>()
            )
            {
                names.Add(entry.Key);
            }

            return names;
        }

        internal static string TextJustifyText(DxfAttachmentPoint justify)
        {
            switch (justify)
            {
                case DxfAttachmentPoint.BaseLeft:
                    return Word.Left;
                case DxfAttachmentPoint.BaseCenter:
                    return Word.Center;
                case DxfAttachmentPoint.BaseRight:
                    return Word.Right;
                case DxfAttachmentPoint.BaseAlign:
                case DxfAttachmentPoint.BottomAlign:
                case DxfAttachmentPoint.MiddleAlign:
                case DxfAttachmentPoint.TopAlign:
                    return Word.Aligned;
                case DxfAttachmentPoint.BaseMid:
                case DxfAttachmentPoint.BottomMid:
                case DxfAttachmentPoint.MiddleMid:
                case DxfAttachmentPoint.TopMid:
                    return Word.Middle;
                case DxfAttachmentPoint.BaseFit:
                case DxfAttachmentPoint.BottomFit:
                case DxfAttachmentPoint.MiddleFit:
                case DxfAttachmentPoint.TopFit:
                    return Word.FitJustify;
                default:
                    return JustifyText(justify);
            }
        }

        internal static string JustifyText(DxfAttachmentPoint attachment)
        {
            int index = (int)attachment - 1;
            return index >= 0 && index < JustifyChoices.Length ? JustifyChoices[index] : attachment.ToString();
        }

        internal static string DirectionText(DxfFlowDirection direction)
        {
            switch (direction)
            {
                case DxfFlowDirection.TopToBottom:
                    return Word.TopToBottom;
                case DxfFlowDirection.ByStyle:
                    return Word.ByStyle;
                case DxfFlowDirection.RightToLeft:
                    return Word.RightToLeft2;
                case DxfFlowDirection.BottomToTop:
                    return Word.BottomToTop;
                default:
                    return Word.LeftToRight2;
            }
        }

        internal static string ColumnsText(DxfColumnType type) =>
            type == DxfColumnType.StaticColumns ? Word.Static
            : type == DxfColumnType.DynamicColumns ? Word.Dynamic
            : Word.None;

        internal static string HatchTypeText(DxfHatchPatternType type) =>
            type == DxfHatchPatternType.UserDefined ? Word.UserDefined
            : type == DxfHatchPatternType.CustomDefined ? Word.Custom
            : Word.Predefined;

        internal static string IslandText(DxfHatchStyle style) =>
            style == DxfHatchStyle.Outer ? Word.Outer
            : style == DxfHatchStyle.Ignore ? Word.Ignore
            : Word.Normal;

        internal static string LeaderTypeText(DxfLeaderType type) =>
            type == DxfLeaderType.InVisibleLeader ? Word.None
            : type == DxfLeaderType.SplineLeader ? Word.Spline
            : Word.Straight;

        internal static string ShadePlotText(DxfShadePlotType shadePlot)
        {
            switch (shadePlot)
            {
                case DxfShadePlotType.Wireframe:
                    return Word.LegacyWireframe;
                case DxfShadePlotType.Hidden:
                    return Word.LegacyHidden;
                case DxfShadePlotType.Rendered:
                    return Word.Rendered;
                case DxfShadePlotType.VisualStyle:
                    return Word.VisualStyle2;
                case DxfShadePlotType.RenderPreset:
                    return Word.RenderPreset;
                default:
                    return Word.AsDisplayed;
            }
        }

        internal static bool TryParseShadePlot(string text, out DxfShadePlotType shadePlot)
        {
            if (string.Equals(text, "As Displayed", StringComparison.OrdinalIgnoreCase))
            {
                shadePlot = DxfShadePlotType.AsDisplayed;
                return true;
            }

            if (
                string.Equals(text, "Legacy wireframe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Wireframe", StringComparison.OrdinalIgnoreCase)
            )
            {
                shadePlot = DxfShadePlotType.Wireframe;
                return true;
            }

            if (
                string.Equals(text, "Legacy hidden", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Hidden", StringComparison.OrdinalIgnoreCase)
            )
            {
                shadePlot = DxfShadePlotType.Hidden;
                return true;
            }

            if (string.Equals(text, "Rendered", StringComparison.OrdinalIgnoreCase))
            {
                shadePlot = DxfShadePlotType.Rendered;
                return true;
            }

            shadePlot = DxfShadePlotType.AsDisplayed;
            return false;
        }

        private static string ViewportAnnotationScaleText(DxfDatabase database, DxfViewport viewport)
        {
            string matched = CadAnnotationScale.ViewportScaleName(database, viewport);

            if (matched != null)
            {
                return matched;
            }

            DxfStandardScaleType standard = Read(() => viewport.StandardScale, DxfStandardScaleType.CustomScale);

            if (standard != DxfStandardScaleType.CustomScale && standard != DxfStandardScaleType.ScaleToFit)
            {
                return ScaleText(standard);
            }

            return CadViewports.ScaleName(Read(() => viewport.CustomScale, 0.0));
        }

        private static IReadOnlyList<string> ViewportAnnotationScaleChoices(DxfDatabase database) =>
            CadAnnotationScale.HasScales(database) ? CadCommands.ScaleNames(database) : ScaleChoices;

        internal static string MLeaderContentTypeText(DxfContentType type) =>
            type == DxfContentType.NoneContent ? Word.None
            : type == DxfContentType.BlockContent ? Word.Block
            : Word.Mtext;

        internal static string MLeaderAlignmentText(DxfTextAlignmentType alignment) =>
            alignment == DxfTextAlignmentType.CenterAlignment ? Word.Center
            : alignment == DxfTextAlignmentType.RightAlignment ? Word.Right
            : Word.Left;

        /// <summary>The label of a multileader text attachment as the Multileader Style dialog names it.</summary>
        internal static string MLeaderAttachmentText(DxfTextAttachmentType type)
        {
            switch (type)
            {
                case DxfTextAttachmentType.AttachmentTopOfTop:
                    return Word.TopOfTopLine;
                case DxfTextAttachmentType.AttachmentMiddleOfTop:
                    return Word.MiddleOfTopLine;
                case DxfTextAttachmentType.AttachmentMiddle:
                    return Word.MiddleOfMultiLineText;
                case DxfTextAttachmentType.AttachmentMiddleOfBottom:
                    return Word.MiddleOfBottomLine;
                case DxfTextAttachmentType.AttachmentBottomOfBottom:
                    return Word.BottomOfBottomLine;
                case DxfTextAttachmentType.AttachmentBottomLine:
                    return Word.UnderlineBottomLine;
                case DxfTextAttachmentType.AttachmentBottomOfTopLine:
                    return Word.UnderlineTopLine;
                case DxfTextAttachmentType.AttachmentBottomOfTop:
                    return Word.BottomOfTopLine;
                case DxfTextAttachmentType.AttachmentAllLine:
                    return Word.UnderlineAllText;
                case DxfTextAttachmentType.AttachmentCenter:
                    return Word.Center;
                default:
                    return Word.OverlineAndCenter;
            }
        }

        /// <summary>The label of a multileader horizontal text attachment as AutoCAD 2021's Properties palette names it.</summary>
        internal static string MLeaderSideAttachmentText(DxfTextAttachmentType type)
        {
            foreach (KeyValuePair<string, DxfTextAttachmentType> entry in MLeaderSideAttachments)
            {
                if (entry.Value == type)
                {
                    return entry.Key;
                }
            }

            return MLeaderAttachmentText(type);
        }

        /// <summary>Maps a Properties palette Left/Right Attachment label to its <see cref="DxfTextAttachmentType"/> by name.</summary>
        internal static bool TryParseMLeaderSideAttachment(string text, out DxfTextAttachmentType attachment)
        {
            foreach (KeyValuePair<string, DxfTextAttachmentType> entry in MLeaderSideAttachments)
            {
                if (string.Equals(entry.Key, text, StringComparison.OrdinalIgnoreCase))
                {
                    attachment = entry.Value;
                    return true;
                }
            }

            attachment = DxfTextAttachmentType.AttachmentMiddleOfTop;
            return false;
        }

        private static string MLeaderVerticalAttachmentText(DxfTextAttachmentType type, bool top) =>
            type == DxfTextAttachmentType.AttachmentLinedCenter
                ? (top ? Word.OverlineAndCenter : Word.UnderlineAndCenter)
                : Word.Center;

        private static string MLeaderLinetypeText(DxfMLeader mleader)
        {
            var effective = new DxfMLeaderStyle();
            mleader.GetOverridedMLeaderStyle(effective);
            return LinetypeText(effective.LeaderLineLinetype?.Name ?? "ByBlock");
        }

        private static IReadOnlyList<string> BlockNames(DxfDatabase database)
        {
            var names = new List<string>();

            foreach (
                DxfBlockTableRecord block in Read(
                    () => (IEnumerable<DxfBlockTableRecord>)database.BlockTable,
                    Array.Empty<DxfBlockTableRecord>()
                )
            )
            {
                if (!string.IsNullOrEmpty(block.Name) && !block.Name.StartsWith("*", StringComparison.Ordinal))
                {
                    names.Add(block.Name);
                }
            }

            return names;
        }

        /// <summary>The background colour of a hatch as the palette writes it: None, or a colour as <see cref="ColorText"/> writes one.</summary>
        private static string BackgroundText(DxfColor color) =>
            color == null || color.IsNone ? Word.None : ColorText(color);

        /// <summary>A scale to as many places as tell it from its neighbours, 0.0200 for 1:50 and 0.003333333333333 for 1:300.</summary>
        private static string Scale(double value) => value.ToString("0.0000###########", CultureInfo.InvariantCulture);

        private static string YesNo(bool value) => value ? Word.Yes : Word.No;

        /// <summary>The words of the Plot quality row of an OLE object, by group 73: 0, 1 and 2 as AutoCAD 2021 names them, 3 (automatic) as high graphics, which is what a picture is plotted at.</summary>
        internal static readonly string[] OleQualityChoices =
        {
            Word.MonochromeEGSpreadsheet,
            Word.LowGraphicsEGColorText,
            Word.HighGraphicsEGPhotograph,
        };

        private static string OleQualityText(byte quality) => OleQualityChoices[Math.Min((int)quality, 2)];

        private static string OleTypeText(DxfOle2FrameItemType type) =>
            type == DxfOle2FrameItemType.Link ? Word.Linked
            : type == DxfOle2FrameItemType.Embedded ? Word.Embedded
            : Word.Static;

        /// <summary>A scale in percent as the palette writes it: 100%, 88.0349%.</summary>
        private static string Percent(double value) =>
            (Math.Abs(value) < 5E-5 ? 0.0 : value).ToString("0.####", CultureInfo.InvariantCulture) + "%";

        /// <summary>
        /// The units the rows are written in while the palette is described, on this thread: LUNITS, LUPREC, AUNITS and
        /// AUPREC of the drawing; null otherwise, as for Quick Select, which reads numbers to 4 places in degrees.
        /// </summary>
        [ThreadStatic]
        private static Units _units;

        private sealed class Units
        {
            public Units(DxfDatabase database)
            {
                Linear = Read(() => database.Lunits, (short)2);
                Places = Math.Max(0, Math.Min(8, Read(() => database.Luprec, (short)4)));
                Angular = Read(() => database.Aunits, (short)0);
                AnglePlaces = Read(() => database.Auprec, (short)0);
            }

            public int Linear { get; }

            public int Places { get; }

            public int Angular { get; }

            public int AnglePlaces { get; }
        }

        /// <summary>Runs <paramref name="read"/> with rows written in the drawing's units, as the palette writes them.</summary>
        internal static T InUnitsOf<T>(DxfDatabase database, Func<T> read)
        {
            Units outer = _units;
            _units = new Units(database);

            try
            {
                return read();
            }
            finally
            {
                _units = outer;
            }
        }

        /// <summary>
        /// A length or coordinate as the palette writes it, in the drawing's LUNITS and LUPREC: 14 is "14.0000" in decimal
        /// units to 4 places and 1'-2" in architectural ones.
        /// </summary>
        private static string Length(double value) =>
            _units != null && _units.Linear != 2 ? CadUnits.Length(value, _units.Linear, _units.Places) : Factor(value);

        // By the number of places, 0 to 8: the format, and the half of the last place below which a number is written as 0.
        private static readonly string[] PlaceFormats =
        {
            "0",
            "0.0",
            "0.00",
            "0.000",
            "0.0000",
            "0.00000",
            "0.000000",
            "0.0000000",
            "0.00000000",
        };

        private static readonly double[] HalfPlaces = { 0.5, 0.05, 5E-3, 5E-4, 5E-5, 5E-6, 5E-7, 5E-8, 5E-9 };

        /// <summary>A number with no unit of length (a scale, a factor, an area), in decimals to LUPREC places.</summary>
        private static string Factor(double value)
        {
            int places = _units?.Places ?? 4;
            return (Math.Abs(value) < HalfPlaces[places] ? 0.0 : value).ToString(
                PlaceFormats[places],
                CultureInfo.InvariantCulture
            );
        }

        private static T Read<T>(Func<T> read, T fallback)
        {
            try
            {
                return read();
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        /// <summary>
        /// The one row whose value is being asked for while <see cref="ReadRow"/> runs, on this thread; null otherwise, when every
        /// row is read in full.
        /// </summary>
        [ThreadStatic]
        private static string _only;

        /// <summary>
        /// The text of a row: read in full for the row <see cref="ReadRow"/> asks for, or for any row when it asks for none, and
        /// left empty for the others, whose formatting (a coordinate, an area, a style's name) nobody reads.
        /// </summary>
        private static string RowText(string label, Func<string> value, string fallback = "") =>
            _only == null || _only == label ? Read(value, fallback) : string.Empty;

        /// <summary>
        /// The value of one row of an entity, as the row of that label reads in <see cref="Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/>
        /// of the entity alone: the first row of the label among the General rows and then, with <paramref name="own"/>, those of its
        /// kind. Only that row is written out, so a line's Length costs one number and not the eleven of its group.
        /// </summary>
        private static string ReadRow(
            DxfEntity entity,
            DxfDatabase database,
            Func<Formats> formats,
            string label,
            bool own
        )
        {
            string outer = _only;
            _only = label;

            try
            {
                foreach (CadPropertyRow row in General(entity, database).Rows)
                {
                    if (row.Label == label)
                    {
                        return row.Value;
                    }
                }

                if (own)
                {
                    foreach (CadPropertyGroup group in Own(entity, formats()))
                    {
                        foreach (CadPropertyRow row in group.Rows)
                        {
                            if (row.Label == label)
                            {
                                return row.Value;
                            }
                        }
                    }
                }

                return null;
            }
            finally
            {
                _only = outer;
            }
        }

        /// <summary>How the drawing writes angles: in degrees to the places of its <c>$AUPREC</c>.</summary>
        private sealed class Formats
        {
            private readonly string _angle;

            public Formats(DxfDatabase database)
            {
                int places = Read(() => database.Auprec, 0);
                places = Math.Max(0, Math.Min(8, places));
                _angle = places == 0 ? "0" : "0." + new string('0', places);
                Database = database;
            }

            /// <summary>The drawing, whose styles the rows of a dimension, a hatch or an MTEXT offer.</summary>
            public DxfDatabase Database { get; }

            /// <summary>The document, whose current annotation scale an annotative multileader's words are shown at; null where a drawing alone is described.</summary>
            public CadDocument Document { get; set; }

            /// <summary>A multileader as the current annotation scale shows it; itself where there is no document.</summary>
            public DxfMLeader Shown(DxfMLeader mleader) =>
                Document == null ? mleader : CadCommands.ShownAtScale(Document, mleader);

            /// <summary>A TEXT as the current annotation scale shows it (<see cref="CadCommands.ShownText"/>); itself where there is no document.</summary>
            public DxfDBText Stands(DxfDBText text) => Document == null ? text : CadCommands.ShownText(Document, text);

            private IReadOnlyList<string> _dimStyles;
            private Dictionary<string, string> _dimStyleNames;

            /// <summary>The dimension styles offered to an object that names <paramref name="shown"/>, the table read once for every object described.</summary>
            public IReadOnlyList<string> DimStyles(string shown)
            {
                if (_dimStyles == null)
                {
                    _dimStyles = CadDimStyleEditor.Styles(Database, out _dimStyleNames).Select(s => s.Name).ToList();
                }

                return CadDimStyleEditor.Choices(_dimStyles, _dimStyleNames, shown);
            }

            /// <summary>The vertex of a polyline shown, from 1, as <see cref="CadSelection.CurrentVertex"/>.</summary>
            public int Vertex { get; set; } = 1;

            /// <summary>The coordinate system geometry is shown in; null for WCS (Properties palette).</summary>
            public CadUcs Ucs { get; set; }

            /// <summary>Transforms a world point into <see cref="Ucs"/> when set, else returns it unchanged.</summary>
            public GeoPoint3 Point(GeoPoint3 world) => Ucs == null ? world : Ucs.ToUcs(world);

            /// <summary>Transforms a world vector into <see cref="Ucs"/> when set, else returns it unchanged.</summary>
            public GeoVector3 Vector(GeoVector3 world) =>
                Ucs == null
                    ? world
                    : new GeoVector3(
                        world.DotProduct(Ucs.XAxis),
                        world.DotProduct(Ucs.YAxis),
                        world.DotProduct(Ucs.ZAxis)
                    );

            /// <summary>
            /// A vector in the current UCS, where AutoCAD 2021 holds a property so whatever the points are shown in: the
            /// Delta of the line from (1, 1) to (11, 4) reads 10.1603, -2.4019 in a UCS turned 30 degrees.
            /// </summary>
            public GeoVector3 OfUcs(GeoVector3 world)
            {
                CadUcs ucs = Ucs ?? Document?.Ucs.Current;
                return ucs == null
                    ? world
                    : new GeoVector3(
                        world.DotProduct(ucs.XAxis),
                        world.DotProduct(ucs.YAxis),
                        world.DotProduct(ucs.ZAxis)
                    );
            }

            /// <summary>
            /// The angle of an MTEXT as AutoCAD 2021 holds it, from the X axis of the current UCS: what <see cref="Angle"/>
            /// is then given. Where <see cref="Ucs"/> is set, <see cref="Angle"/> turns it itself.
            /// </summary>
            public double TurnedToUcs(double world) =>
                Ucs == null && Document != null ? Document.Ucs.Current.AngleToUcs(world) : world;

            /// <summary>
            /// A direction in radians from the X axis written in degrees from 0 up to 360, counted as the drawing counts
            /// angles: from ANGBASE, and clockwise with ANGDIR 1.
            /// </summary>
            public string Angle(double radians) =>
                Plain(
                    CadUnits.FromDirection(
                        Ucs == null ? radians : Ucs.AngleToUcs(radians),
                        Read(() => Database.Angbase, 0.0),
                        Read(() => Database.Angdir, false)
                    )
                );

            /// <summary>
            /// The angle of a dynamic block's property: as <see cref="Angle"/> in decimal degrees, else in the drawing's units
            /// (AUNITS), a full turn as a full turn.
            /// </summary>
            public string Turned(double radians)
            {
                int aunits = Read(() => Database.Aunits, (short)0);

                if (aunits == 0)
                {
                    return Angle(radians);
                }

                double counted =
                    Math.Abs(radians) >= 2.0 * Math.PI - 1E-9
                        ? radians
                        : CadUnits.FromDirection(
                            Ucs == null ? radians : Ucs.AngleToUcs(radians),
                            Read(() => Database.Angbase, 0.0),
                            Read(() => Database.Angdir, false)
                        );
                return CadUnits.Turned(counted, aunits, Read(() => Database.Auprec, (short)0));
            }

            /// <summary>An angle that is no direction, in radians, written in degrees to the places of AUPREC with its sign: -15 for a text leaning 15 degrees the other way.</summary>
            public string Degrees(double radians)
            {
                if (_units != null && _units.Angular != 0)
                {
                    return CadUnits.SignedAngle(radians, _units.Angular, _units.AnglePlaces);
                }

                double degrees = Math.Abs(radians) < 5E-12 ? 0.0 : radians * 180.0 / Math.PI;
                string text = degrees.ToString(_angle, CultureInfo.InvariantCulture);
                string zero = 0.0.ToString(_angle, CultureInfo.InvariantCulture);
                return text == "-" + zero ? zero : text;
            }

            /// <summary>An angle in radians from 0 up to a full turn: in degrees, or for the palette in the drawing's AUNITS.</summary>
            public string Plain(double radians)
            {
                if (_units != null && _units.Angular != 0)
                {
                    return CadUnits.Angle(radians, _units.Angular, _units.AnglePlaces);
                }

                double degrees = radians * 180.0 / Math.PI;
                degrees -= Math.Floor(degrees / 360.0) * 360.0;
                string text = degrees.ToString(_angle, CultureInfo.InvariantCulture);
                return text == 360.0.ToString(_angle, CultureInfo.InvariantCulture)
                    ? 0.0.ToString(_angle, CultureInfo.InvariantCulture)
                    : text;
            }
        }
    }
}
