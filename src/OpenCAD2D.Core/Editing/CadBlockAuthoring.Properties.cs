using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The Properties of a parameter or an action picked in the Block Editor, as AutoCAD 2021's palette lists them: the name, the
    /// flags, the geometry read only, the labels and descriptions of the properties a parameter gives, their value sets; for an
    /// action its multiplier and angle offset or its spacings and the number of objects it works on. A row is set through
    /// <see cref="SetProperty"/>, one undo step, and the evaluation graph is written in place.
    /// </summary>
    internal static partial class CadBlockAuthoring
    {
        /// <summary>The rows of one group, each with how it is set where it is not read only.</summary>
        private sealed class RowSpec
        {
            public string Group;
            public string Label;
            public string Value;
            public bool IsReadOnly;
            public IReadOnlyList<string> Choices;
            public Action<DxfBlockElement, string> Apply;
        }

        private static readonly string[] SetTypes = { "None", "List", "Increment" };

        private static string Number(double value) =>
            (Math.Abs(value) < 5E-5 ? 0.0 : value).ToString("0.0000", CultureInfo.InvariantCulture);

        // An angle as the drawing writes angles (AUNITS, AUPREC), a full turn kept one, as AutoCAD 2021's "0" and "360".
        private static string Degrees(DxfDatabase database, double radians) =>
            CadUnits.Turned(radians, database.Aunits, database.Auprec);

        // An angle typed into a row, read in the drawing's angle units, in radians.
        private static double Radians(DxfDatabase database, string text) =>
            CadUnits.TryAngle(text, database.Aunits, out double radians)
                ? radians
                : throw new ArgumentException("Requires a number.");

        private static bool TryNumber(string text, out double value) =>
            double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && Math.Abs(value) <= double.MaxValue;

        private static string YesNo(bool value) => value ? "Yes" : "No";

        /// <summary>The word the rows of a property's value set start with: Dist, Angle, Horz, Vert.</summary>
        private static string SetWord(DxfBlockElementKind kind, int which)
        {
            switch (kind)
            {
                case DxfBlockElementKind.XY:
                    return which == 0 ? "Horz" : "Vert";
                case DxfBlockElementKind.Rotation:
                    return "Angle";
                case DxfBlockElementKind.Polar:
                    return which == 0 ? "Dist" : "Angle";
                default:
                    return "Dist";
            }
        }

        /// <summary>The word the label and description rows of a property start with: Distance, Angle, Horizontal, Vertical, Position.</summary>
        private static string LabelWord(DxfBlockElementKind kind, int which)
        {
            switch (kind)
            {
                case DxfBlockElementKind.XY:
                    return which == 0 ? "Horizontal" : "Vertical";
                case DxfBlockElementKind.Rotation:
                    return "Angle";
                case DxfBlockElementKind.Polar:
                    return which == 0 ? "Distance" : "Angle";
                case DxfBlockElementKind.Point:
                    return "Position";
                case DxfBlockElementKind.Flip:
                    return "Flip";
                case DxfBlockElementKind.Visibility:
                    return "Visibility";
                case DxfBlockElementKind.Lookup:
                    return "Lookup";
                default:
                    return "Distance";
            }
        }

        // The word a row of a property starts with, by a key of its own, so that it is translated in the row's sentence.
        internal static string WordSaid(string word)
        {
            switch (word)
            {
                case "Horizontal":
                    return CadTexts.Get("cmd.block-authoring.word-horizontal");
                case "Vertical":
                    return CadTexts.Get("cmd.block-authoring.word-vertical");
                case "Angle":
                    return CadTexts.Get("cmd.block-authoring.angle");
                case "Distance":
                    return CadTexts.Get("cmd.block-authoring.distance");
                case "Position":
                    return CadTexts.Get("cmd.block-authoring.word-position");
                case "Flip":
                    return CadTexts.Get("cmd.block-authoring.word-flip");
                case "Visibility":
                    return CadTexts.Get("cmd.block-authoring.word-visibility");
                case "Lookup":
                    return CadTexts.Get("cmd.block-authoring.word-lookup");
                case "Dist":
                    return CadTexts.Get("cmd.block-authoring.dist");
                case "Horz":
                    return CadTexts.Get("cmd.block-authoring.word-horz");
                case "Vert":
                    return CadTexts.Get("cmd.block-authoring.word-vert");
                default:
                    return word;
            }
        }

        private static bool IsAngle(DxfBlockElementKind kind, int which) =>
            kind == DxfBlockElementKind.Rotation || (kind == DxfBlockElementKind.Polar && which == 1);

        private static List<RowSpec> RowsOf(DxfBlockElement element)
        {
            if (element.Item.Type.EndsWith("CONSTRAINTPARAMETER", StringComparison.Ordinal))
            {
                DxfBlockConstraintParameter constraint = element.Block.ConstraintParameters.FirstOrDefault(p =>
                    string.Equals(p.Handle, element.Handle, StringComparison.OrdinalIgnoreCase)
                );

                if (constraint != null)
                {
                    return ConstraintRows(element, constraint);
                }
            }

            var rows = new List<RowSpec>();

            void Add(
                string group,
                string label,
                string value,
                Action<DxfBlockElement, string> apply = null,
                IReadOnlyList<string> choices = null
            ) =>
                rows.Add(
                    new RowSpec
                    {
                        Group = group,
                        Label = label,
                        Value = value,
                        IsReadOnly = apply == null,
                        Choices = choices,
                        Apply = apply,
                    }
                );

            if (element.IsParameter)
            {
                // AutoCAD 2021 shows no name of these four, only the names of their properties.
                if (
                    element.Kind != DxfBlockElementKind.Linear
                    && element.Kind != DxfBlockElementKind.Polar
                    && element.Kind != DxfBlockElementKind.XY
                    && element.Kind != DxfBlockElementKind.Rotation
                )
                {
                    Add("Misc", CadTexts.Get("cmd.block-authoring.name"), element.Name, (e, text) =>
                        DxfBlockAuthoring.Rename(e, text)
                    );
                }

                if (element.Kind != DxfBlockElementKind.Alignment && element.Kind != DxfBlockElementKind.BasePoint)
                {
                    Add(
                        "Misc",
                        CadTexts.Get("cmd.block-authoring.show-properties"),
                        YesNo(element.ShowProperties),
                        (e, text) =>
                            DxfBlockAuthoring.SetShowProperties(
                                e,
                                text.Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)
                            ),
                        CadProperties.YesNoChoices
                    );
                }

                Add(
                    "Misc",
                    CadTexts.Get("cmd.block-authoring.chain-actions"),
                    YesNo(element.ChainActions),
                    (e, text) =>
                        DxfBlockAuthoring.SetChainActions(
                            e,
                            text.Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)
                        ),
                    CadProperties.YesNoChoices
                );
                Add(
                    "Misc",
                    CadTexts.Get("cmd.block-authoring.number-of-grips"),
                    CadDynamicBlockInfo.GripsOf(element).ToString(CultureInfo.InvariantCulture)
                );
                Geometry(rows, element);

                // AutoCAD 2021 gives a polar parameter no Base location.
                if (element.Kind == DxfBlockElementKind.Linear)
                {
                    Add(
                        "Misc",
                        CadTexts.Get("cmd.block-authoring.base-location"),
                        DxfBlockAuthoring.BaseLocationIsMidpoint(element) ? "Midpoint" : "Startpoint",
                        (e, text) => DxfBlockAuthoring.SetBaseLocation(e, Choice(text, BaseLocations) == 1),
                        BaseLocations
                    );
                }

                if (element.Kind == DxfBlockElementKind.Rotation)
                {
                    DxfDatabase database = element.Block.Item.File.Database;
                    Add(
                        "Geometry",
                        CadTexts.Get("cmd.block-authoring.base-angle"),
                        Degrees(database, DxfBlockAuthoring.BaseAngle(element)),
                        (e, text) => DxfBlockAuthoring.SetBaseAngle(e, Radians(database, text))
                    );
                }

                for (int i = 0; i < element.Labels.Count; i++)
                {
                    int which = i;
                    string word = WordSaid(LabelWord(element.Kind, which));
                    Add(
                        CadTexts.Get("cmd.block-authoring.property-labels"),
                        CadTexts.Format("cmd.block-authoring.name-2", word),
                        element.Labels[which],
                        (e, text) => DxfBlockAuthoring.SetLabel(e, which, text)
                    );
                    Add(
                        CadTexts.Get("cmd.block-authoring.property-labels"),
                        CadTexts.Format("cmd.block-authoring.description-2", word),
                        element.Descriptions[which],
                        (e, text) => DxfBlockAuthoring.SetDescription(e, which, text)
                    );
                }

                for (int i = 0; i < element.ValueSets.Count; i++)
                {
                    int which = i;

                    if (
                        element.Kind != DxfBlockElementKind.Linear
                        && element.Kind != DxfBlockElementKind.Polar
                        && element.Kind != DxfBlockElementKind.XY
                        && element.Kind != DxfBlockElementKind.Rotation
                    )
                    {
                        continue;
                    }

                    ValueSetRows(
                        rows,
                        element.Block.Item.File.Database,
                        WordSaid(SetWord(element.Kind, which)),
                        IsAngle(element.Kind, which),
                        element.ValueSets[which],
                        Distance(element, which),
                        (e, set) => DxfBlockAuthoring.SetValueSet(e, which, set)
                    );
                }
            }
            else
            {
                // As AutoCAD 2021's palette: what the action does under Overrides, then its name, type and objects under Misc.
                ActionOptionRows(element, Add);

                if (
                    element.Kind == DxfBlockElementKind.Move
                    || element.Kind == DxfBlockElementKind.Stretch
                    || element.Kind == DxfBlockElementKind.PolarStretch
                )
                {
                    Add(
                        "Overrides",
                        CadTexts.Get("cmd.block-authoring.distance-multiplier"),
                        Number(element.Multiplier),
                        (e, text) =>
                        {
                            if (!TryNumber(text, out double value) || value == 0.0)
                            {
                                throw new ArgumentException("Requires numeric nonzero value.");
                            }

                            DxfBlockAuthoring.SetMultiplier(e, value);
                        }
                    );
                    DxfDatabase database = element.Block.Item.File.Database;
                    Add(
                        "Overrides",
                        CadTexts.Get("cmd.block-authoring.angle-offset"),
                        Degrees(database, element.AngleOffset),
                        (e, text) => DxfBlockAuthoring.SetAngleOffset(e, Radians(database, text))
                    );
                }

                if (element.Kind == DxfBlockElementKind.Array)
                {
                    Add(
                        "Overrides",
                        CadTexts.Get("cmd.block-authoring.column-spacing"),
                        Number(element.ColumnSpacing),
                        (e, text) =>
                            DxfBlockAuthoring.SetSpacing(e, false, TryNumber(text, out double value) ? value : -1.0)
                    );

                    if (element.RowSpacing != 0.0 || element.ParameterNode >= 0)
                    {
                        Add(
                            "Overrides",
                            CadTexts.Get("cmd.block-authoring.row-spacing"),
                            Number(element.RowSpacing),
                            (e, text) =>
                                DxfBlockAuthoring.SetSpacing(e, true, TryNumber(text, out double value) ? value : -1.0)
                        );
                    }
                }

                Add("Misc", CadTexts.Get("cmd.block-authoring.action-name"), element.Name, (e, text) =>
                    DxfBlockAuthoring.Rename(e, text)
                );
                Add("Misc", CadTexts.Get("cmd.block-authoring.action-type"), ActionType(element.Kind));
                Add(
                    "Misc",
                    CadTexts.Get("cmd.block-authoring.selection-set"),
                    CadTexts.Plural("cmd.block-authoring.objects", element.Entities.Count)
                );
            }

            return rows;
        }

        /// <summary>The word of the Action type row: Move, Scale, Stretch, Polar Stretch, Array, Rotate, Flip, Lookup.</summary>
        private static string ActionType(DxfBlockElementKind kind) =>
            kind == DxfBlockElementKind.PolarStretch ? CadTexts.Get("cmd.block-authoring.polar-stretch")
            : kind == DxfBlockElementKind.FlipAction ? "Flip"
            : kind == DxfBlockElementKind.LookupAction ? "Lookup"
            : kind.ToString();

        private static readonly string[] BaseLocations = { "Startpoint", "Midpoint" };
        private static readonly string[] BaseTypes = { "Dependent", "Independent" };

        // In the order of the library's numbers: XY, X, Y.
        private static readonly string[] DistanceTypes =
        {
            CadTexts.Get("cmd.block-authoring.xy-distance"),
            "X Distance",
            "Y Distance",
        };

        private static int Choice(string text, string[] choices)
        {
            int at = Array.FindIndex(choices, c => c.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
            return at >= 0 ? at : throw new ArgumentException("Requires " + string.Join(" or ", choices) + ".");
        }

        // The scale type of a scale action of an XY parameter, the base point type of a scale or rotate action with its offset,
        // and the distance type of a move of an XY parameter.
        private static void ActionOptionRows(
            DxfBlockElement element,
            Action<string, string, string, Action<DxfBlockElement, string>, IReadOnlyList<string>> add
        )
        {
            DxfBlockElement Parameter(DxfBlockElement action) =>
                DxfBlockAuthoring.Elements(action.Block).Find(p => p.Node == action.ParameterNode);

            // Read only: the library works a scale of both distances, and writes no other.
            if (element.Kind == DxfBlockElementKind.Scale && Parameter(element)?.Kind == DxfBlockElementKind.XY)
            {
                add(
                    "Overrides",
                    CadTexts.Get("cmd.block-authoring.scale-type"),
                    CadTexts.Get("cmd.block-authoring.xy-scale"),
                    null,
                    null
                );
            }

            if (element.Kind == DxfBlockElementKind.Scale || element.Kind == DxfBlockElementKind.Rotate)
            {
                GeoPoint3? own = DxfBlockAuthoring.IndependentBasePoint(element);
                add(
                    "Overrides",
                    CadTexts.Get("cmd.block-authoring.base-type"),
                    BaseTypes[own.HasValue ? 1 : 0],
                    (e, text) =>
                        DxfBlockAuthoring.SetIndependentBasePoint(
                            e,
                            Choice(text, BaseTypes) == 0
                                ? (GeoPoint3?)null
                                : DxfBlockAuthoring.IndependentBasePoint(e) ?? Parameter(e)?.Base ?? e.Block.Origin
                        ),
                    BaseTypes
                );

                // Listed while Dependent too, as AutoCAD does; a dependent action works about its parameter's base point, so
                // there is nothing to set then.
                foreach (char axis in "XY")
                {
                    Action<DxfBlockElement, string> move = (e, text) =>
                    {
                        if (!TryNumber(text, out double value))
                        {
                            throw new ArgumentException("Requires a number.");
                        }

                        GeoPoint3 at = DxfBlockAuthoring.IndependentBasePoint(e).Value;
                        DxfBlockAuthoring.SetIndependentBasePoint(
                            e,
                            new GeoPoint3(axis == 'X' ? value : at.X, axis == 'Y' ? value : at.Y, at.Z)
                        );
                    };
                    double offset =
                        !own.HasValue ? 0.0
                        : axis == 'X' ? own.Value.X
                        : own.Value.Y;
                    add(
                        "Overrides",
                        CadTexts.Format("cmd.block-authoring.base-offset", axis),
                        Number(offset),
                        own.HasValue ? move : null,
                        null
                    );
                }
            }

            if (element.Kind == DxfBlockElementKind.Move && Parameter(element)?.Kind == DxfBlockElementKind.XY)
            {
                add(
                    "Overrides",
                    CadTexts.Get("cmd.block-authoring.distance-type"),
                    DistanceTypes[(int)DxfBlockAuthoring.DistanceType(element)],
                    (e, text) => DxfBlockAuthoring.SetDistanceType(e, (DxfMoveDistanceType)Choice(text, DistanceTypes)),
                    DistanceTypes
                );
            }
        }

        private static void Geometry(List<RowSpec> rows, DxfBlockElement element)
        {
            void Read(string label, double value) =>
                rows.Add(
                    new RowSpec
                    {
                        Group = "Geometry",
                        Label = label,
                        Value = Number(value),
                        IsReadOnly = true,
                    }
                );

            // The angle of a rotation or a polar parameter, as the drawing writes angles.
            void ReadAngle(string label, GeoVector3 to) =>
                rows.Add(
                    new RowSpec
                    {
                        Group = "Geometry",
                        Label = label,
                        Value = Degrees(element.Block.Item.File.Database, Math.Atan2(to.Y, to.X)),
                        IsReadOnly = true,
                    }
                );

            GeoPoint3? b = element.Base;
            GeoPoint3? e = element.End;

            if (!b.HasValue)
            {
                return;
            }

            switch (element.Kind)
            {
                case DxfBlockElementKind.Point:
                case DxfBlockElementKind.Visibility:
                case DxfBlockElementKind.Lookup:
                case DxfBlockElementKind.BlockTable:
                    Read(CadTexts.Get("cmd.block-authoring.position-x"), b.Value.X);
                    Read(CadTexts.Get("cmd.block-authoring.position-y"), b.Value.Y);
                    return;
                case DxfBlockElementKind.BasePoint:
                    Read(CadTexts.Get("cmd.block-authoring.base-x"), b.Value.X);
                    Read(CadTexts.Get("cmd.block-authoring.base-y"), b.Value.Y);
                    return;
            }

            Read(CadTexts.Get("cmd.block-authoring.base-x"), b.Value.X);
            Read(CadTexts.Get("cmd.block-authoring.base-y"), b.Value.Y);

            if (!e.HasValue)
            {
                return;
            }

            GeoVector3 along = b.Value.GetVectorTo(e.Value);

            if (element.Kind == DxfBlockElementKind.Rotation)
            {
                Read(CadTexts.Get("cmd.block-authoring.radius"), along.Length);
                ReadAngle(CadTexts.Get("cmd.block-authoring.angle"), along);
                return;
            }

            Read(CadTexts.Get("cmd.block-authoring.end-x"), e.Value.X);
            Read(CadTexts.Get("cmd.block-authoring.end-y"), e.Value.Y);

            if (element.Kind == DxfBlockElementKind.Linear)
            {
                Read(CadTexts.Get("cmd.block-authoring.distance"), along.Length);
            }
            else if (element.Kind == DxfBlockElementKind.Polar)
            {
                Read(CadTexts.Get("cmd.block-authoring.distance"), along.Length);
                ReadAngle(CadTexts.Get("cmd.block-authoring.angle"), along);
            }
            else if (element.Kind == DxfBlockElementKind.XY)
            {
                Read(CadTexts.Get("cmd.block-authoring.horizontal-distance"), Math.Abs(along.X));
                Read(CadTexts.Get("cmd.block-authoring.vertical-distance"), Math.Abs(along.Y));
            }
        }

        /// <summary>The Value set rows of a property: its type, and for increments the minimum, maximum and increment, for a list the values.</summary>
        private static void ValueSetRows(
            List<RowSpec> rows,
            DxfDatabase database,
            string word,
            bool angle,
            DxfBlockParameterValueSet set,
            double own,
            Action<DxfBlockElement, DxfBlockParameterValueSet> write
        )
        {
            string type =
                set == null ? "None"
                : set.IsList ? "List"
                : "Increment";

            string Show(double value) => angle ? Degrees(database, value) : Number(value);

            double Read(string text, string what)
            {
                double value = 0.0;

                if (angle ? !CadUnits.TryAngle(text, database.Aunits, out value) : !TryNumber(text, out value))
                {
                    throw new ArgumentException("Requires numeric nonzero value.");
                }

                return value >= 0.0 ? value : throw new ArgumentException("Requires numeric nonzero value.");
            }

            void Spec(
                string label,
                string value,
                Action<DxfBlockElement, string> apply,
                IReadOnlyList<string> choices = null
            ) =>
                rows.Add(
                    new RowSpec
                    {
                        Group = CadTexts.Get("cmd.block-authoring.value-set"),
                        Label = label,
                        Value = value,
                        IsReadOnly = false,
                        Choices = choices,
                        Apply = apply,
                    }
                );

            Spec(
                CadTexts.Format("cmd.block-authoring.type", word),
                type,
                (e, text) =>
                {
                    string chosen = SetTypes.FirstOrDefault(t =>
                        string.Equals(t, text?.Trim(), StringComparison.OrdinalIgnoreCase)
                    );

                    if (chosen == null)
                    {
                        throw new ArgumentException("The type of a value set is None, List or Increment.");
                    }

                    if (chosen == "None")
                    {
                        write(e, null);
                    }
                    else if (chosen == "List")
                    {
                        write(e, DxfBlockParameterValueSet.List(new[] { Math.Max(own, 0.0) }));
                    }
                    else if (set == null || set.IsList)
                    {
                        // A first set of increments runs from nought to twice the parameter's own value, by a tenth of it; an angle's
                        // to a whole turn by 15 degrees.
                        double top =
                            angle ? 2.0 * Math.PI
                            : own > 0.0 ? 2.0 * own
                            : 1.0;
                        double step =
                            angle ? Math.PI / 12.0
                            : own > 0.0 ? own / 10.0
                            : 0.1;
                        write(e, DxfBlockParameterValueSet.Increments(0.0, top, step));
                    }
                },
                SetTypes
            );

            if (set != null && !set.IsList)
            {
                Spec(CadTexts.Format("cmd.block-authoring.minimum", word), Show(set.Minimum), (e, text) =>
                {
                    write(e, DxfBlockParameterValueSet.Increments(Read(text, "minimum"), set.Maximum, set.Increment));
                });
                Spec(CadTexts.Format("cmd.block-authoring.maximum", word), Show(set.Maximum), (e, text) =>
                {
                    write(e, DxfBlockParameterValueSet.Increments(set.Minimum, Read(text, "maximum"), set.Increment));
                });
                Spec(CadTexts.Format("cmd.block-authoring.increment", word), Show(set.Increment), (e, text) =>
                {
                    write(e, DxfBlockParameterValueSet.Increments(set.Minimum, set.Maximum, Read(text, "increment")));
                });
            }
            else if (set != null)
            {
                Spec(
                    CadTexts.Format("cmd.block-authoring.value-list", word),
                    string.Join(",", set.Values.Select(Show)),
                    (e, text) =>
                    {
                        var values = new List<double>();

                        foreach (
                            string part in (text ?? string.Empty).Split(
                                new[] { ',' },
                                StringSplitOptions.RemoveEmptyEntries
                            )
                        )
                        {
                            values.Add(Read(part, "value"));
                        }

                        write(e, DxfBlockParameterValueSet.List(values));
                    }
                );
            }
        }

        /// <summary>The distance or the angle a parameter's property has now, in the unit the value set is in: the block's own value.</summary>
        private static double Distance(DxfBlockElement element, int which)
        {
            if (!element.Base.HasValue || !element.End.HasValue)
            {
                return 0.0;
            }

            GeoVector3 along = element.Base.Value.GetVectorTo(element.End.Value);

            switch (element.Kind)
            {
                case DxfBlockElementKind.Rotation:
                    return Math.Atan2(along.Y, along.X) < 0.0
                        ? Math.Atan2(along.Y, along.X) + 2.0 * Math.PI
                        : Math.Atan2(along.Y, along.X);
                case DxfBlockElementKind.Polar when which == 1:
                    double turn = Math.Atan2(along.Y, along.X);
                    return turn < 0.0 ? turn + 2.0 * Math.PI : turn;
                case DxfBlockElementKind.XY:
                    return Math.Abs(which == 0 ? along.X : along.Y);
                default:
                    return along.Length;
            }
        }

        /// <summary>The Properties of an element, as the palette shows them: its type as the selection box, then its groups.</summary>
        internal static CadSelectionInfo Describe(CadAuthoringElement element)
        {
            var groups = new List<CadPropertyGroup>();
            var titles = new List<string>();

            foreach (RowSpec row in RowsOf(element.Element))
            {
                if (!titles.Contains(row.Group))
                {
                    titles.Add(row.Group);
                }
            }

            foreach (string title in titles)
            {
                groups.Add(
                    new CadPropertyGroup(
                        title,
                        RowsOf(element.Element)
                            .Where(r => r.Group == title)
                            .Select(r => new CadPropertyRow(r.Label, r.Value, r.IsReadOnly, r.Choices))
                            .ToList()
                    )
                );
            }

            return new CadSelectionInfo(element.TypeName + " (1)", groups);
        }

        /// <summary>
        /// Sets a row of the Properties of a parameter or an action of the block open, one undo step: the name, a flag, a label or
        /// description, a value set or an action's multiplier, offset or spacing.
        /// </summary>
        /// <returns>What came of it: refused where the editor is not open, the element is gone, the row is read only or the value
        /// is not one the row takes; nothing is changed then.</returns>
        internal static CadEditResult SetProperty(CadDocument document, string handle, string label, string text)
        {
            CadBlockEditor editor = document?.BlockEditor;
            CadAuthoringElement owner = editor?.ElementOf(handle);

            if (owner == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.block-authoring.the-block-has-no-parameter-or", handle)
                );
            }

            RowSpec row = RowsOf(owner.Element).FirstOrDefault(r => r.Label == label);

            if (row == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.block-authoring.the-has-no-row", owner.TypeName.ToLowerInvariant(), label)
                );
            }

            if (row.IsReadOnly || row.Apply == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.block-authoring.the-row-is-read-only", label));
            }

            string blockName = editor.Name;

            return document.ApplyEdit(
                "Properties",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, label, row.Value, text) },
                s =>
                {
                    DxfBlockElement element = Find(s.Database.BlockTable[blockName], handle);

                    if (element == null)
                    {
                        throw new InvalidOperationException(
                            CadTexts.Get("cmd.block-authoring.the-parameter-or-action-is-no")
                        );
                    }

                    RowsOf(element).First(r => r.Label == label).Apply(element, text ?? string.Empty);
                    CadConstraints.RedrawDimensions(document, editor.Space.Block);
                }
            );
        }
    }
}
