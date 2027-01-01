using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The constraint parameters of the block open, BCPARAMETER's: what they are put on, their names and values, how the Block
    /// Editor draws them and the rows of their Properties. The records are the library's
    /// (<see cref="DxfBlockTableRecord.AddHorizontalConstraintParameter"/> and the rest).
    /// </summary>
    internal static partial class CadBlockAuthoring
    {
        /// <summary>The word a new parameter's name starts from: d1, rad1, dia1, ang1.</summary>
        internal static string PrefixOf(DxfConstraintParameterType type) =>
            type == DxfConstraintParameterType.Radial ? "rad"
            : type == DxfConstraintParameterType.Diametric ? "dia"
            : type == DxfConstraintParameterType.Angular ? "ang"
            : "d";

        /// <summary>The first name of the prefix and a number that no parameter, action or variable of the block has.</summary>
        internal static string FreeConstraintName(CadDocument document, DxfBlockTableRecord block, string prefix)
        {
            var taken = new HashSet<string>(
                DxfBlockAuthoring.Elements(block).Select(e => e.Name),
                StringComparer.OrdinalIgnoreCase
            );
            taken.UnionWith(block.ConstraintParameters.Select(p => p.Name));
            taken.UnionWith(block.UserParameters.Select(p => p.Name));

            if (document != null)
            {
                taken.UnionWith(CadParameters.Rows(document).Select(r => r.Name));
            }

            for (int i = 1; ; i++)
            {
                string name = prefix + i.ToString(CultureInfo.InvariantCulture);

                if (!taken.Contains(name))
                {
                    return name;
                }
            }
        }

        /// <summary>
        /// The library's reference to what a constraint pick names: an object whole, a segment or a vertex of a polyline, an end,
        /// the middle of a line, an arc or a polyline's segment, the centre of an arc, a circle or a polyline's arc segment.
        /// </summary>
        internal static DxfConstraintReference ReferenceOf(DxfEntity entity, CadRef reference)
        {
            if (entity is DxfPolyline polyline)
            {
                switch (reference.Part)
                {
                    case CadPart.Whole:
                        return DxfConstraintReference.Segment(polyline, reference.Segment);
                    case CadPart.Start:
                        return DxfConstraintReference.Vertex(polyline, reference.Segment);
                    case CadPart.End:
                        return DxfConstraintReference.Vertex(
                            polyline,
                            (reference.Segment + 1) % polyline.NumberOfVertices
                        );
                    case CadPart.Mid:
                        return DxfConstraintReference.MiddleOf(polyline, reference.Segment);
                    default:
                        return DxfConstraintReference.CentreOf(polyline, reference.Segment);
                }
            }

            switch (reference.Part)
            {
                case CadPart.Start:
                    return DxfConstraintReference.StartOf(entity);
                case CadPart.End:
                    return DxfConstraintReference.EndOf(entity);
                case CadPart.Center:
                    return DxfConstraintReference.CentreOf(entity);
                case CadPart.Mid:
                    return entity is DxfArc arc
                        ? DxfConstraintReference.MiddleOf(arc)
                        : DxfConstraintReference.MiddleOf(entity as DxfLine);
                default:
                    return DxfConstraintReference.Object(entity);
            }
        }

        /// <summary>
        /// Writes a constraint parameter: between two points (three of an angle: the vertex, from, to), or of an arc or a circle.
        /// Where the expression is not what the block measures there, it is given to the parameter, which moves the block's
        /// geometry. A refusal is thrown in words.
        /// </summary>
        internal static DxfBlockConstraintParameter AddConstraintParameter(
            DxfBlockTableRecord block,
            DxfConstraintParameterType type,
            string name,
            string description,
            IReadOnlyList<DxfConstraintReference> on,
            double labelOffset,
            DxfBlockParameterValueSet valueSet,
            int grips,
            string expression
        )
        {
            try
            {
                DxfBlockConstraintParameter made;

                switch (type)
                {
                    case DxfConstraintParameterType.Horizontal:
                        made = block.AddHorizontalConstraintParameter(
                            name,
                            description,
                            on[0],
                            on[1],
                            labelOffset,
                            valueSet,
                            grips
                        );
                        break;
                    case DxfConstraintParameterType.Vertical:
                        made = block.AddVerticalConstraintParameter(
                            name,
                            description,
                            on[0],
                            on[1],
                            labelOffset,
                            valueSet,
                            grips
                        );
                        break;
                    case DxfConstraintParameterType.Aligned:
                        made = block.AddAlignedConstraintParameter(
                            name,
                            description,
                            on[0],
                            on[1],
                            labelOffset,
                            valueSet,
                            grips
                        );
                        break;
                    case DxfConstraintParameterType.Radial:
                        made = block.AddRadialConstraintParameter(
                            name,
                            description,
                            on[0],
                            labelOffset,
                            valueSet,
                            grips
                        );
                        break;
                    case DxfConstraintParameterType.Diametric:
                        made = block.AddDiametricConstraintParameter(
                            name,
                            description,
                            on[0],
                            labelOffset,
                            valueSet,
                            grips
                        );
                        break;
                    default:
                        made = block.AddAngularConstraintParameter(
                            name,
                            description,
                            on[0],
                            on[1],
                            on[2],
                            labelOffset,
                            grips
                        );
                        break;
                }

                // The library adds an angle with no value set; it takes one where the parameter is changed.
                bool measured = !string.IsNullOrWhiteSpace(expression) && expression.Trim() != made.Expression;

                if (measured || (valueSet != null && type == DxfConstraintParameterType.Angular))
                {
                    made = block.SetConstraintParameter(
                        made,
                        name,
                        description,
                        measured ? expression : ExpressionOf(made),
                        valueSet,
                        grips
                    );
                }

                return made;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                throw new InvalidOperationException(Readable(exception), exception);
            }
        }

        /// <summary>A refusal of the library in the app's words: no tail of .NET's, no name of a type of the library.</summary>
        internal static string Readable(Exception exception)
        {
            string message = exception.Message;

            foreach (string tail in new[] { "\r\nParameter name:", "\nParameter name:", " (Parameter '" }) // not translated: a name, compared with or stored
            {
                int at = message.IndexOf(tail, StringComparison.Ordinal);

                if (at > 0)
                {
                    message = message.Substring(0, at);
                }
            }

            return message
                .Replace(", DxfConstraintReference.Object", string.Empty)
                .Replace("The library", "OpenCAD2D")
                .Replace("the library", "OpenCAD2D");
        }

        /// <summary>The expression of a parameter; its value where the drawing holds none, an angle's in degrees.</summary>
        internal static string ExpressionOf(DxfBlockConstraintParameter parameter) =>
            parameter.Expression.Length > 0 ? parameter.Expression : Plain(Shown(parameter));

        /// <summary>What a parameter measures as it is shown: a length, or an angle in degrees.</summary>
        internal static double Shown(DxfBlockConstraintParameter parameter) =>
            parameter.Type == DxfConstraintParameterType.Angular
                ? parameter.Distance * 180.0 / Math.PI
                : parameter.Distance;

        /// <summary>A number with up to ten places, as a new expression holds it.</summary>
        internal static string Plain(double value) =>
            Math.Round(value, 10).ToString("0.##########", CultureInfo.InvariantCulture);

        /// <summary>The words by the glyph: d1=100, or d2=d1*0.5 where the value is worked out.</summary>
        internal static string LabelOf(DxfBlockConstraintParameter parameter)
        {
            string expression = ExpressionOf(parameter);
            bool plain = double.TryParse(expression, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
            return parameter.Name
                + "="
                + (plain ? Shown(parameter).ToString("0.####", CultureInfo.InvariantCulture) : expression);
        }

        /// <summary>
        /// The offset the library takes for a dimension line through a point: to the left of the way from the base to the end;
        /// of a radius or a diameter the distance from the centre, of an angle that of its arc from the vertex.
        /// </summary>
        internal static double OffsetTo(
            DxfConstraintParameterType type,
            GeoPoint2 basePoint,
            GeoPoint2 end,
            GeoPoint2 location
        )
        {
            GeoVector2 way = end - basePoint;

            switch (type)
            {
                case DxfConstraintParameterType.Horizontal:
                    return (location.Y - basePoint.Y) * Math.Sign(way.X);
                case DxfConstraintParameterType.Vertical:
                    return (basePoint.X - location.X) * Math.Sign(way.Y);
                case DxfConstraintParameterType.Aligned:
                    return way.Length > 0.0
                        ? ((location.X - basePoint.X) * -way.Y + (location.Y - basePoint.Y) * way.X) / way.Length
                        : 0.0;
                default:
                    return (location - basePoint).Length;
            }
        }

        /// <summary>
        /// A constraint parameter as the Block Editor draws it, as a dimension: the dimension line off its points with an
        /// arrowhead at each end, a radius from its centre, an angle's arc about its vertex; its grips at the end and the base.
        /// </summary>
        private static void ConstraintGlyph(CadAuthoringGlyph glyph, DxfBlockConstraintParameter parameter)
        {
            GeoPoint2 b = Flat(parameter.BasePoint);
            GeoPoint2 e = Flat(parameter.EndPoint);
            double offset = parameter.LabelOffset;

            switch (parameter.Type)
            {
                case DxfConstraintParameterType.Horizontal:
                case DxfConstraintParameterType.Vertical:
                case DxfConstraintParameterType.Aligned:
                {
                    GeoPoint2 from,
                        to;

                    if (parameter.Type == DxfConstraintParameterType.Horizontal)
                    {
                        double y = b.Y + offset * Math.Sign(e.X - b.X);
                        from = new GeoPoint2(b.X, y);
                        to = new GeoPoint2(e.X, y);
                    }
                    else if (parameter.Type == DxfConstraintParameterType.Vertical)
                    {
                        double x = b.X - offset * Math.Sign(e.Y - b.Y);
                        from = new GeoPoint2(x, b.Y);
                        to = new GeoPoint2(x, e.Y);
                    }
                    else
                    {
                        GeoVector2 way = e - b;
                        var off = new GeoVector2(-way.Y / way.Length * offset, way.X / way.Length * offset);
                        from = b + off;
                        to = e + off;
                    }

                    glyph.Lines.Add(new[] { b, from });
                    glyph.Lines.Add(new[] { e, to });
                    Dimension(glyph, from, to);
                    glyph.LabelAt = new GeoPoint2((from.X + to.X) / 2.0, (from.Y + to.Y) / 2.0);
                    break;
                }

                case DxfConstraintParameterType.Angular:
                {
                    GeoPoint2 vertex = Flat(parameter.Vertex ?? parameter.BasePoint);
                    double sweep = parameter.Distance;
                    double first = Math.Atan2(b.Y - vertex.Y, b.X - vertex.X);
                    double turn = Math.Atan2(e.Y - vertex.Y, e.X - vertex.X) - first;
                    turn = turn < 0.0 ? turn + 2.0 * Math.PI : turn;

                    // An arc that runs the other way starts at the end point.
                    if (Math.Abs(turn - sweep) > 1E-6)
                    {
                        first = Math.Atan2(e.Y - vertex.Y, e.X - vertex.X);
                    }

                    var arc = new GeoPoint2[25];

                    for (int i = 0; i < arc.Length; i++)
                    {
                        double angle = first + sweep * i / (arc.Length - 1);
                        arc[i] = new GeoPoint2(
                            vertex.X + offset * Math.Cos(angle),
                            vertex.Y + offset * Math.Sin(angle)
                        );
                    }

                    glyph.Lines.Add(arc);
                    glyph.Arrows.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(arc[0], arc[1]));
                    glyph.Arrows.Add(new KeyValuePair<GeoPoint2, GeoPoint2>(arc[arc.Length - 1], arc[arc.Length - 2]));
                    glyph.LabelAt = arc[arc.Length / 2];
                    break;
                }

                default:
                {
                    Dimension(glyph, b, e);

                    if (parameter.Type == DxfConstraintParameterType.Radial)
                    {
                        glyph.Arrows.RemoveAt(glyph.Arrows.Count - 1);
                    }

                    GeoVector2 way = e - b;
                    glyph.LabelAt =
                        way.Length > 0.0
                            ? new GeoPoint2(b.X + way.X / way.Length * offset, b.Y + way.Y / way.Length * offset)
                            : b;
                    break;
                }
            }

            if (parameter.Grips > 0)
            {
                glyph.Grips.Add(e);
            }

            if (parameter.Grips > 1)
            {
                glyph.Grips.Add(b);
            }
        }

        /// <summary>The rows of a constraint parameter's Properties, each set through the library's SetConstraintParameter.</summary>
        private static List<RowSpec> ConstraintRows(DxfBlockElement element, DxfBlockConstraintParameter parameter)
        {
            var rows = new List<RowSpec>();
            bool angle = parameter.Type == DxfConstraintParameterType.Angular;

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

            // The parameter is read again where it is applied, in the drawing the edit works on.
            void Change(DxfBlockElement e, Func<DxfBlockConstraintParameter, DxfBlockConstraintParameter> change)
            {
                DxfBlockConstraintParameter now = e.Block.ConstraintParameters.First(p =>
                    string.Equals(p.Handle, e.Handle, StringComparison.OrdinalIgnoreCase)
                );

                try
                {
                    change(now);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    throw new InvalidOperationException(Readable(exception), exception);
                }
            }

            DxfBlockConstraintParameter Set(
                DxfBlockConstraintParameter p,
                string name = null,
                string description = null,
                string expression = null,
                int? grips = null
            ) =>
                p.Block.SetConstraintParameter(
                    p,
                    name ?? p.Name,
                    description ?? p.Description,
                    expression ?? ExpressionOf(p),
                    p.ValueSet,
                    grips ?? p.Grips
                );

            Add("Misc", CadTexts.Get("cmd.block-authoring.name"), parameter.Name, (e, text) =>
                Change(e, p => Set(p, name: text.Trim()))
            );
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
            Add(
                "Misc",
                CadTexts.Get("cmd.block-authoring.number-of-grips"),
                parameter.Grips.ToString(CultureInfo.InvariantCulture),
                (e, text) =>
                    Change(e, p =>
                        Set(
                            p,
                            grips: int.TryParse(text.Trim(), out int count) && count >= 0 && count <= 2
                                ? count
                                : throw new ArgumentException("A constraint parameter has 0, 1 or 2 grips.")
                        )
                    ),
                new[] { "0", "1", "2" }
            );
            Add("Constraint", CadTexts.Get("cmd.block-authoring.expression"), ExpressionOf(parameter), (e, text) =>
                Change(e, p => Set(p, expression: text.Trim()))
            );
            Add("Constraint", CadTexts.Get("cmd.block-authoring.value"), Number(Shown(parameter)));
            Add("Constraint", CadTexts.Get("cmd.block-authoring.description"), parameter.Description, (e, text) =>
                Change(e, p => Set(p, description: text))
            );
            Add("Geometry", CadTexts.Get("cmd.block-authoring.base-x"), Number(parameter.BasePoint.X));
            Add("Geometry", CadTexts.Get("cmd.block-authoring.base-y"), Number(parameter.BasePoint.Y));
            Add("Geometry", CadTexts.Get("cmd.block-authoring.end-x"), Number(parameter.EndPoint.X));
            Add("Geometry", CadTexts.Get("cmd.block-authoring.end-y"), Number(parameter.EndPoint.Y));

            ValueSetRows(
                rows,
                element.Block.Item.File.Database,
                angle ? CadTexts.Get("cmd.block-authoring.angle") : CadTexts.Get("cmd.block-authoring.dist"),
                angle,
                parameter.ValueSet,
                parameter.Distance,
                (e, set) =>
                    Change(e, p =>
                        p.Block.SetConstraintParameter(p, p.Name, p.Description, ExpressionOf(p), set, p.Grips)
                    )
            );

            return rows;
        }
    }
}
