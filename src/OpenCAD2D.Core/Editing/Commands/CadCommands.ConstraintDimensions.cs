using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The DIMENSIONs that show dimensional constraints: made from the points a constraint measures, their words the name of
    /// the parameter and its value (<c>d1=10.0000</c>, <c>rad1=4.0000</c>, <c>ang1=42</c>), drawn again when the constraint's
    /// numbers change.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// The words of a dimensional constraint in the format its name format asks: its parameter's name (0), the value in the
        /// precision the dimension reads (1), or the name, an equals sign and either the expression (when non-trivial) or the
        /// formatted value (2), wrapped in parentheses for a reference constraint.
        /// </summary>
        internal static string ConstraintWords(
            DxfDimension dimension,
            CadDimKind kind,
            string name,
            double value,
            int format,
            string expression = null,
            bool isReference = false
        )
        {
            string words;

            if (format == 0)
            {
                words = name;
            }
            else
            {
                string number = ConstraintNumber(dimension.Item.File.Database, kind, value);

                if (format == 1)
                {
                    words = number;
                }
                else
                {
                    string trimmed = expression?.Trim();
                    bool hasFormula =
                        !string.IsNullOrEmpty(trimmed)
                        && !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
                    words = hasFormula ? name + "=" + trimmed : name + "=" + number;
                }
            }

            return isReference ? "(" + words + ")" : words;
        }

        /// <summary>
        /// The value of a dimensional constraint as its words show it, by the drawing's units and not the dimension style's: a
        /// length as rtos writes it at LUNITS, LUPREC and DIMZIN (56 at LUPREC 4 is 56.0000 at DIMZIN 0 and 56 at DIMZIN 8),
        /// an angle, in degrees, as angtos writes it at AUNITS, AUPREC and DIMZIN (30 at AUPREC 2 is 30.00 at DIMZIN 0 and 30
        /// at DIMZIN 8), as AutoCAD 2021 wrote them.
        /// </summary>
        private static string ConstraintNumber(DxfDatabase database, CadDimKind kind, double value) =>
            kind == CadDimKind.Angular
                ? CadCommandContext.FormatAngle(database, value * Math.PI / 180.0, database.Dimzin)
                : Lisp.LispUnits.Rtos(
                    value,
                    database.Lunits >= 1 && database.Lunits <= 5 ? database.Lunits : 2,
                    Math.Max(0, Math.Min(8, (int)database.Luprec)),
                    database.Dimzin,
                    database.Unitmode != 0
                );

        /// <summary>
        /// Makes the hidden layer AutoCAD 2021 draws dynamic dimensional constraints on (<c>*ADSK_CONSTRAINTS</c>) where the
        /// drawing has none. The layer table refuses the star of the name in a record made through it, so the record is
        /// written as AutoCAD writes it: colour 7, Continuous, lineweight -3.
        /// </summary>
        internal static void EnsureConstraintLayer(DxfDatabase database)
        {
            if (database.LayerTable.Has(CadConstraintStore.DynamicLayer))
            {
                return;
            }

            // AutoCAD reads no layer of AutoCAD 2000 and later without its plot style (390): the one layer 0 has.
            string plotStyle = null;

            foreach (DxfTypedValue group in database.LayerTable["0"].Item.Groups)
            {
                if (group.TypeCode == 390)
                {
                    plotStyle = group.Value;
                }
            }

            database.File.AddTableRecord("LAYER", "AcDbLayerTableRecord", b =>
            {
                b.Group(2, CadConstraintStore.DynamicLayer);
                b.Group(70, "0");
                b.Group(62, "7");
                b.Group(6, "Continuous");
                b.Group(370, "-3");

                if (plotStyle != null)
                {
                    b.Group(390, plotStyle);
                }
            });
        }

        /// <summary>
        /// Puts a dimension on the hidden layer of dynamic constraints by writing its layer group (8) as it stands in the file:
        /// the star of the name is one the layer property refuses.
        /// </summary>
        internal static void PutOnConstraintLayer(DxfEntity dimension)
        {
            bool SetGroup8()
            {
                IReadOnlyList<DxfTypedValue> groups = dimension.Item.Groups;

                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i].TypeCode == 8)
                    {
                        dimension.Item.File.SetValueAt(dimension.Item, i, CadConstraintStore.DynamicLayer);
                        return true;
                    }
                }

                return false;
            }

            if (!SetGroup8())
            {
                // Entities that omit group 8 default to layer "0", so setting "0" is a no-op; assigning a non-"0" valid
                // layer name materializes group 8 without creating a layer table record so SetGroup8 can overwrite it with
                // *ADSK_CONSTRAINTS (which the Layer property setter itself refuses because of the leading '*').
                dimension.Layer = "Temp";
                SetGroup8();
            }
        }

        private static GeoPoint2 P2Of(CadConstraints.Work work, CadRef r)
        {
            GeoPoint2? p = CadConstraintShapes.PointOf(work.Shapes[r.Handle], r);
            return p ?? default;
        }

        private static GeoPoint2 FootOnLine(GeoPoint2 point, GeoPoint2 a, GeoPoint2 b)
        {
            GeoVector2 ab = b - a;
            double len2 = ab.X * ab.X + ab.Y * ab.Y;

            if (len2 <= 1E-18)
            {
                return a;
            }

            double t = ((point.X - a.X) * ab.X + (point.Y - a.Y) * ab.Y) / len2;
            return new GeoPoint2(a.X + ab.X * t, a.Y + ab.Y * t);
        }

        private static void DistanceEndpoints(
            CadConstraints.Work work,
            CadDimConstraint constraint,
            out GeoPoint2 p1,
            out GeoPoint2 p2
        )
        {
            CadRef r0 = constraint.Refs[0];
            CadRef r1 = constraint.Refs[1];

            if (r0.IsPoint && r1.IsPoint)
            {
                p1 = P2Of(work, r0);
                p2 = P2Of(work, r1);
                return;
            }

            if (r0.IsPoint && !r1.IsPoint)
            {
                p1 = P2Of(work, r0);
                p2 = FootOnLine(p1, P2Of(work, r1.Of(CadPart.Start)), P2Of(work, r1.Of(CadPart.End)));
                return;
            }

            if (!r0.IsPoint && r1.IsPoint)
            {
                p2 = P2Of(work, r1);
                p1 = FootOnLine(p2, P2Of(work, r0.Of(CadPart.Start)), P2Of(work, r0.Of(CadPart.End)));
                return;
            }

            // Two parallel lines: midpoint of first line to its foot on the second line.
            p1 = P2Of(work, r0.Of(CadPart.Mid));
            p2 = FootOnLine(p1, P2Of(work, r1.Of(CadPart.Start)), P2Of(work, r1.Of(CadPart.End)));
        }

        /// <summary>
        /// Builds and appends the DIMENSION of a dimensional constraint inside an active <see cref="CadEditScope"/>.
        /// </summary>
        internal static string AddConstraintDimension(
            CadEditScope s,
            CadCommandContext c,
            CadConstraints.Work work,
            CadDimConstraint constraint,
            double value,
            GeoPoint2 location,
            DxfDimStyleTableRecord style
        ) =>
            AddConstraintDimension(
                s,
                c.Space,
                work,
                constraint,
                value,
                location,
                style != null && s.Database.DimStyleTable.Has(style.Name)
                    ? s.Database.DimStyleTable[style.Name]
                    : NamedDimStyle(c)
            );

        /// <summary>
        /// Builds and appends the DIMENSION of a dimensional constraint in <paramref name="space"/> inside an active
        /// <see cref="CadEditScope"/>.
        /// </summary>
        internal static string AddConstraintDimension(
            CadEditScope s,
            CadSpace space,
            CadConstraints.Work work,
            CadDimConstraint constraint,
            double value,
            GeoPoint2 location,
            DxfDimStyleTableRecord named
        )
        {
            DxfDimension made;

            switch (constraint.Kind)
            {
                case CadDimKind.Horizontal:
                case CadDimKind.Vertical:
                case CadDimKind.Aligned:
                {
                    DistanceEndpoints(work, constraint, out GeoPoint2 p1, out GeoPoint2 p2);
                    double angle =
                        constraint.Kind == CadDimKind.Aligned
                            ? Math.Atan2(p2.Y - p1.Y, p2.X - p1.X)
                            : (constraint.Kind == CadDimKind.Horizontal ? 0.0 : Math.PI / 2.0);
                    var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                    GeoPoint2 q2 = location + along * ((p2 - location).X * along.X + (p2 - location).Y * along.Y);
                    made =
                        constraint.Kind == CadDimKind.Aligned
                            ? (DxfDimension)new DxfAlignedDimension(P3(p1), P3(p2), P3(q2), string.Empty, null)
                            : new DxfRotatedDimension(angle, P3(p1), P3(p2), P3(q2), string.Empty, null);
                    break;
                }

                case CadDimKind.Radius:
                case CadDimKind.Diameter:
                {
                    double[] v = work.Shapes[constraint.Refs[0].Handle].RoundOf(constraint.Refs[0]).Values;
                    var center = new GeoPoint2(v[0], v[1]);
                    GeoVector2 toward = location - center;

                    if (toward.Length <= 1E-9)
                    {
                        toward = new GeoVector2(1.0, 0.0);
                    }

                    toward = toward / toward.Length;
                    GeoPoint2 chord = center + toward * v[2];
                    made =
                        constraint.Kind == CadDimKind.Diameter
                            ? (DxfDimension)
                                new DxfDiametricDimension(
                                    P3(chord),
                                    P3(center - toward * v[2]),
                                    0.0,
                                    string.Empty,
                                    null
                                )
                            : new DxfRadialDimension(P3(center), P3(chord), 0.0, string.Empty, null);
                    break;
                }

                default:
                {
                    if (constraint.Refs.Count == 3)
                    {
                        GeoPoint2 vtx = P2Of(work, constraint.Refs[0]);
                        GeoPoint2 p1 = P2Of(work, constraint.Refs[1]);
                        GeoPoint2 p2 = P2Of(work, constraint.Refs[2]);
                        made = new DxfPoint3AngularDimension(P3(vtx), P3(p1), P3(p2), P3(location), string.Empty, null);
                        break;
                    }

                    // AutoCAD 2021 draws the angle from the second line of the constraint to its first: its dimension lists them so.
                    GeoPoint2 a0 = P2Of(work, constraint.Refs[1].Of(CadPart.Start));
                    GeoPoint2 a1 = P2Of(work, constraint.Refs[1].Of(CadPart.End));
                    GeoPoint2 b0 = P2Of(work, constraint.Refs[0].Of(CadPart.Start));
                    GeoPoint2 b1 = P2Of(work, constraint.Refs[0].Of(CadPart.End));
                    made = new DxfLineAngularDimension2(
                        P3(a0),
                        P3(a1),
                        P3(b0),
                        P3(b1),
                        P3(location),
                        string.Empty,
                        null
                    );
                    break;
                }
            }

            string layer = constraint.Dynamic ? CadConstraintStore.DynamicLayer : null;

            if (layer != null)
            {
                EnsureConstraintLayer(s.Database);
            }

            var block = new DxfBlockTableRecord { Name = "*D" };
            s.Database.BlockTable.Add(block);
            made.DimensionStyle = named ?? s.Database.DimStyleTable[CadDimStyleEditor.Current(s.Database)];
            made.DimBlock = block;
            made.Layer = s.Database.Clayer;
            space.Block.AppendEntity(made);
            CurrentIn(s.Database, made);
            CadParameter parameter = work.Set.Parameter(constraint.Name);
            made.DimensionText = ConstraintWords(
                made,
                constraint.Kind,
                constraint.Name,
                value,
                constraint.NameFormat,
                parameter?.Expression,
                constraint.IsReference
            );

            if (layer != null)
            {
                PutOnConstraintLayer(made);
            }

            Redraw(made);
            s.Added(space, made);
            return made.Handle;
        }

        /// <summary>
        /// Draws the dimension of a dimensional constraint again from the numbers the work holds: its points moved to where the
        /// objects stand, its line kept the way it lay from them, its words the parameter's name and value. With
        /// <paramref name="onlyChanged"/> a dimension whose points and words come out as they are keeps the picture it has.
        /// </summary>
        internal static void RefreshConstraintDimension(
            CadConstraints.Work work,
            CadDimConstraint constraint,
            DxfDimension dimension,
            bool onlyChanged = false
        )
        {
            CadParameter parameter = work.Set.Parameter(constraint.Name);
            double value = parameter?.Value ?? 0.0;
            double[] points = onlyChanged ? DefinitionOf(dimension) : null;
            string words = onlyChanged ? dimension.DimensionText : null;

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                {
                    GeoPoint3 before = rotated.XLine1Point;
                    DistanceEndpoints(work, constraint, out GeoPoint2 p1, out GeoPoint2 p2);
                    GeoVector2 move = p1 - new GeoPoint2(before.X, before.Y);
                    rotated.XLine1Point = P3(p1);
                    rotated.XLine2Point = P3(p2);
                    rotated.DimLinePoint = new GeoPoint3(
                        rotated.DimLinePoint.X + move.X,
                        rotated.DimLinePoint.Y + move.Y,
                        0.0
                    );
                    break;
                }

                case DxfAlignedDimension aligned:
                {
                    GeoPoint3 before = aligned.XLine1Point;
                    DistanceEndpoints(work, constraint, out GeoPoint2 p1, out GeoPoint2 p2);
                    GeoVector2 move = p1 - new GeoPoint2(before.X, before.Y);
                    aligned.XLine1Point = P3(p1);
                    aligned.XLine2Point = P3(p2);
                    aligned.DimLinePoint = new GeoPoint3(
                        aligned.DimLinePoint.X + move.X,
                        aligned.DimLinePoint.Y + move.Y,
                        0.0
                    );
                    break;
                }

                case DxfRadialDimension radial:
                {
                    double[] v = work.Shapes[constraint.Refs[0].Handle].RoundOf(constraint.Refs[0]).Values;
                    var center = new GeoPoint2(v[0], v[1]);
                    GeoVector2 toward =
                        new GeoPoint2(radial.ChordPoint.X, radial.ChordPoint.Y)
                        - new GeoPoint2(radial.Center.X, radial.Center.Y);
                    toward = toward.Length <= 1E-12 ? new GeoVector2(1.0, 0.0) : toward / toward.Length;
                    radial.Center = P3(center);
                    radial.ChordPoint = P3(center + toward * v[2]);
                    break;
                }

                case DxfDiametricDimension diametric:
                {
                    double[] v = work.Shapes[constraint.Refs[0].Handle].RoundOf(constraint.Refs[0]).Values;
                    var center = new GeoPoint2(v[0], v[1]);
                    GeoVector2 toward =
                        new GeoPoint2(diametric.FarChordPoint.X, diametric.FarChordPoint.Y)
                        - new GeoPoint2(diametric.ChordPoint.X, diametric.ChordPoint.Y);
                    toward = toward.Length <= 1E-12 ? new GeoVector2(1.0, 0.0) : toward / toward.Length;
                    diametric.ChordPoint = P3(center - toward * v[2]);
                    diametric.FarChordPoint = P3(center + toward * v[2]);
                    break;
                }

                case DxfLineAngularDimension2 angular:
                    angular.XLine1Start = P3(P2Of(work, constraint.Refs[1].Of(CadPart.Start)));
                    angular.XLine1End = P3(P2Of(work, constraint.Refs[1].Of(CadPart.End)));
                    angular.XLine2Start = P3(P2Of(work, constraint.Refs[0].Of(CadPart.Start)));
                    angular.XLine2End = P3(P2Of(work, constraint.Refs[0].Of(CadPart.End)));
                    break;

                case DxfPoint3AngularDimension three when constraint.Refs.Count == 3:
                    three.CenterPoint = P3(P2Of(work, constraint.Refs[0]));
                    three.XLine1Point = P3(P2Of(work, constraint.Refs[1]));
                    three.XLine2Point = P3(P2Of(work, constraint.Refs[2]));
                    break;
            }

            dimension.DimensionText = ConstraintWords(
                dimension,
                constraint.Kind,
                constraint.Name,
                value,
                constraint.NameFormat,
                parameter?.Expression,
                constraint.IsReference
            );

            if (
                onlyChanged
                && points != null
                && dimension.DimensionText == words
                && !points.Zip(DefinitionOf(dimension), CadConstraintShapes.Differs).Any(apart => apart)
                && dimension.DimBlock != null
            )
            {
                return;
            }

            Redraw(dimension);
        }

        // The points a constraint's dimension is drawn from, as a list of x and y; null for a kind a constraint does not make.
        private static double[] DefinitionOf(DxfDimension dimension)
        {
            GeoPoint3[] points;

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    points = new[] { rotated.XLine1Point, rotated.XLine2Point, rotated.DimLinePoint };
                    break;
                case DxfAlignedDimension aligned:
                    points = new[] { aligned.XLine1Point, aligned.XLine2Point, aligned.DimLinePoint };
                    break;
                case DxfRadialDimension radial:
                    points = new[] { radial.Center, radial.ChordPoint };
                    break;
                case DxfDiametricDimension diametric:
                    points = new[] { diametric.ChordPoint, diametric.FarChordPoint };
                    break;
                case DxfLineAngularDimension2 angular:
                    points = new[] { angular.XLine1Start, angular.XLine1End, angular.XLine2Start, angular.XLine2End };
                    break;
                case DxfPoint3AngularDimension three:
                    points = new[] { three.CenterPoint, three.XLine1Point, three.XLine2Point };
                    break;
                default:
                    return null;
            }

            var values = new double[2 * points.Length];

            for (int i = 0; i < points.Length; i++)
            {
                values[2 * i] = points[i].X;
                values[2 * i + 1] = points[i].Y;
            }

            return values;
        }
    }
}
