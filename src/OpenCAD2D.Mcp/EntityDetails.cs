using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The values of an entity in full, read from the entity itself, in millimetres and degrees: what <c>query_entities</c> gives a
    /// handful of, and the rows of <c>get_texts</c> and <c>get_dimensions</c> are made of.
    /// </summary>
    internal static class EntityDetails
    {
        /// <summary>The most vertices of a polyline, cells of a table or loops given in full.</summary>
        public const int MostItems = 500;

        /// <summary>The values of an entity in full; at most <paramref name="most"/> cells of a table and points of a leader (500 where not given).</summary>
        public static Dictionary<string, object> Of(DxfEntity entity, int most = MostItems)
        {
            var d = new Dictionary<string, object>();

            switch (entity)
            {
                case DxfLine line:
                    d["start"] = P(line.StartPoint);
                    d["end"] = P(line.EndPoint);
                    d["length"] = SafeMeasure(() => line.Length);
                    d["angle"] = EntityDescriber.WrapDegrees(
                        Math.Atan2(line.EndPoint.Y - line.StartPoint.Y, line.EndPoint.X - line.StartPoint.X)
                    );
                    break;
                case DxfCircle circle:
                    d["center"] = P(circle.Center);
                    d["radius"] = R(circle.Radius);
                    d["diameter"] = R(circle.Diameter);
                    d["circumference"] = SafeMeasure(() => circle.Circumference);
                    d["area"] = SafeMeasure(() => circle.Area);
                    break;
                case DxfArc arc:
                    EntityDescriber.ArcAnglesWcs(arc, out double arcStart, out double arcEnd);
                    d["center"] = P(arc.Center);
                    d["radius"] = R(arc.Radius);
                    d["startAngle"] = arcStart;
                    d["endAngle"] = arcEnd;
                    d["length"] = SafeMeasure(() => arc.Length);
                    break;
                case DxfEllipse ellipse:
                    d["center"] = P(ellipse.Center);
                    d["majorRadius"] = R(ellipse.MajorRadius);
                    d["minorRadius"] = R(ellipse.MinorRadius);
                    d["majorAxisAngle"] = EntityDescriber.WrapDegrees(
                        Math.Atan2(ellipse.MajorAxis.Y, ellipse.MajorAxis.X)
                    );
                    d["startAngle"] = Degrees(ellipse.StartAngle);
                    d["endAngle"] = Degrees(ellipse.EndAngle);
                    break;
                case DxfPolyline polyline:
                    Polyline(polyline, d);
                    break;
                case DxfDBPoint point:
                    d["at"] = P(point.Position);
                    break;
                case DxfAttributeReference attribute:
                    d["tag"] = attribute.Tag;
                    d["text"] = attribute.TextString;
                    d["at"] = P(attribute.Position);
                    d["height"] = R(attribute.Height);
                    d["style"] = attribute.TextStyleName;
                    d["rotation"] = EntityDescriber.WrapDegrees(attribute.Rotation);
                    EntityDescriber.Justified(attribute, d);
                    d["invisible"] = attribute.Invisible;
                    d["constant"] = attribute.IsConstant;
                    break;
                case DxfAttributeDefinition definition:
                    d["tag"] = definition.Tag;
                    d["prompt"] = definition.Prompt;
                    d["text"] = definition.TextString;
                    d["at"] = P(definition.Position);
                    d["height"] = R(definition.Height);
                    d["style"] = definition.TextStyleName;
                    d["rotation"] = EntityDescriber.WrapDegrees(definition.Rotation);
                    EntityDescriber.Justified(definition, d);
                    d["invisible"] = definition.Invisible;
                    d["constant"] = definition.Constant;
                    break;
                case DxfDBText text:
                    d["text"] = text.TextString;
                    d["at"] = P(text.Position);
                    d["height"] = R(text.Height);
                    d["rotation"] = EntityDescriber.WrapDegrees(text.Rotation);
                    d["style"] = text.TextStyleName;
                    d["widthFactor"] = R(text.WidthFactor);
                    d["oblique"] = Degrees(text.Oblique);
                    d["justify"] = text.Justify.ToString();
                    EntityDescriber.Justified(text, d);
                    break;
                case DxfMText mtext:
                    d["text"] = mtext.Text;
                    d["contents"] = mtext.Contents;
                    d["at"] = P(mtext.Location);
                    d["height"] = R(mtext.TextHeight);
                    d["width"] = R(mtext.Width);
                    d["rotation"] = EntityDescriber.WrapDegrees(mtext.Rotation);
                    d["style"] = mtext.TextStyleName;
                    d["attachment"] = mtext.Attachment.ToString();
                    d["columns"] = new Dictionary<string, object>
                    {
                        ["type"] = mtext.ColumnType.ToString(),
                        ["count"] = mtext.ColumnCount,
                        ["width"] = R(mtext.ColumnWidth),
                        ["gutter"] = R(mtext.ColumnGutterWidth),
                    };
                    break;
                case DxfDimension dimension:
                    Dimension(dimension, d);
                    break;
                case DxfBlockReference insert:
                    d["block"] = CadDynamicBlocks.NameOf(insert);
                    d["at"] = P(insert.Position);
                    d["scale"] = new[] { R(insert.ScaleFactors.X), R(insert.ScaleFactors.Y), R(insert.ScaleFactors.Z) };
                    d["rotation"] = EntityDescriber.WrapDegrees(insert.Rotation);
                    d["attributes"] = Attributes(insert)
                        .Select(a => new Dictionary<string, object> { ["tag"] = a.Tag, ["value"] = a.TextString })
                        .ToList();
                    break;
                case DxfHatch hatch:
                    d["pattern"] = hatch.PatternName;
                    d["solid"] = hatch.IsSolidFill;
                    d["gradient"] = hatch.IsGradient;
                    d["angle"] = EntityDescriber.WrapDegrees(hatch.PatternAngle);
                    d["scale"] = R(hatch.PatternScale);
                    d["associative"] = hatch.Associative;
                    d["area"] = CadEntityMeasure.Area(hatch) is double hatchArea ? R(hatchArea) : (double?)null;
                    break;
                case DxfMLeader mleader:
                    d["style"] = mleader.MLeaderStyle;
                    d["content"] =
                        mleader.ContentType == DxfContentType.MTextContent ? "text"
                        : mleader.ContentType == DxfContentType.BlockContent ? "block"
                        : "none";
                    d["text"] = mleader.ContentType == DxfContentType.MTextContent ? mleader.MText?.Text : null;
                    d["textHeight"] = R(mleader.TextHeight);
                    d["scale"] = R(mleader.Scale);
                    d["leaders"] = mleader.LeaderLineCount;
                    break;
                case DxfTable table:
                    Table(table, d, most);
                    break;
                case DxfSpline spline:
                    d["closed"] = spline.Closed;
                    d["length"] = CadEntityMeasure.Length(spline) is double length ? R(length) : (double?)null;
                    break;
                case DxfXline xline:
                    d["through"] = P(xline.BasePoint);
                    d["angle"] = EntityDescriber.WrapDegrees(Math.Atan2(xline.UnitDir.Y, xline.UnitDir.X));
                    break;
                case DxfRay ray:
                    d["start"] = P(ray.BasePoint);
                    d["angle"] = EntityDescriber.WrapDegrees(Math.Atan2(ray.UnitDir.Y, ray.UnitDir.X));
                    break;
                case DxfLeader leader:
                {
                    var points = new List<double[]>();
                    int n = Math.Min(leader.NumVertices, most);

                    for (int i = 0; i < n; i++)
                    {
                        points.Add(P(leader.VertexAt(i)));
                    }

                    d["pointCount"] = leader.NumVertices;
                    d["points"] = points;
                    d["style"] = leader.DimensionStyleName;
                    break;
                }
            }

            return d;
        }

        private static void Polyline(DxfPolyline polyline, Dictionary<string, object> d)
        {
            int count = polyline.NumberOfVertices;
            bool flip = polyline.Normal.Z < 0.0;
            var vertices = new List<Dictionary<string, object>>();

            for (int i = 0; i < count && i < MostItems; i++)
            {
                GeoPoint3 p = polyline.GetPoint3dAt(i);
                var vertex = new Dictionary<string, object> { ["at"] = new[] { R(p.X), R(p.Y) } };
                double bulge = flip ? -polyline.GetBulgeAt(i) : polyline.GetBulgeAt(i);

                if (Math.Abs(bulge) > 1e-12)
                {
                    vertex["bulge"] = R(bulge, 6);
                }

                double start = polyline.GetStartWidthAt(i);
                double end = polyline.GetEndWidthAt(i);

                if (Math.Abs(start) > 1e-12 || Math.Abs(end) > 1e-12)
                {
                    vertex["startWidth"] = R(start);
                    vertex["endWidth"] = R(end);
                }

                vertices.Add(vertex);
            }

            d["closed"] = polyline.Closed;
            d["vertexCount"] = count;
            d["vertices"] = vertices;
            d["constantWidth"] = R(polyline.ConstantWidth);
            d["elevation"] = R(polyline.Elevation);
            d["length"] = SafeMeasure(() => polyline.Length);

            if (polyline.Closed)
            {
                d["area"] = SafeMeasure(() => polyline.Area, abs: true);
            }
        }

        private static void Dimension(DxfDimension dimension, Dictionary<string, object> d)
        {
            bool angular = IsAngular(dimension);
            d["type"] = TypeOf(dimension);
            d["style"] = dimension.DimensionStyleName;
            d["measurement"] = SafeMeasure(() =>
                angular ? dimension.Measurement * 180.0 / Math.PI : dimension.Measurement
            );
            d["unit"] = angular ? "degrees" : "mm";
            d["textOverride"] = dimension.DimensionText ?? string.Empty;
            d["text"] = DrawnText(dimension);
            d["textPosition"] = P(CadCommands.ShownWords(dimension));
            d["textRotation"] = EntityDescriber.WrapDegrees(dimension.TextRotation);

            foreach (KeyValuePair<string, double[]> point in DimensionPoints(dimension))
            {
                d[point.Key] = point.Value;
            }

            if (dimension is DxfRotatedDimension rotated)
            {
                d["rotation"] = EntityDescriber.WrapDegrees(rotated.Rotation);
            }
        }

        /// <summary>The name of the kind of dimension, as <c>query_entities</c> gives it: <c>RotatedDimension</c>.</summary>
        public static string TypeOf(DxfDimension dimension) => CadEntityQuery.DimensionType(dimension);

        /// <summary>Whether the measurement of a dimension is an angle (in radians as the library keeps it).</summary>
        public static bool IsAngular(DxfDimension dimension) =>
            dimension is DxfLineAngularDimension2 || dimension is DxfPoint3AngularDimension;

        /// <summary>The words a dimension is drawn with, read from its picture; null where it has none.</summary>
        public static string DrawnText(DxfDimension dimension)
        {
            DxfBlockTableRecord picture = dimension.DimBlock;

            if (picture == null)
            {
                return null;
            }

            foreach (DxfEntity part in picture)
            {
                if (part.IsErased)
                {
                    continue;
                }

                if (part is DxfMText mtext)
                {
                    return mtext.Text;
                }

                if (part is DxfDBText text)
                {
                    return text.TextString;
                }
            }

            return null;
        }

        /// <summary>The points that define a dimension, by name, <c>[x, y]</c> each in order of name.</summary>
        public static SortedDictionary<string, double[]> DimensionPoints(DxfDimension dimension)
        {
            var points = new SortedDictionary<string, double[]>(StringComparer.Ordinal);

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    points["xLine1Point"] = P(rotated.XLine1Point);
                    points["xLine2Point"] = P(rotated.XLine2Point);
                    points["dimLinePoint"] = P(rotated.DimLinePoint);
                    break;
                case DxfAlignedDimension aligned:
                    points["xLine1Point"] = P(aligned.XLine1Point);
                    points["xLine2Point"] = P(aligned.XLine2Point);
                    points["dimLinePoint"] = P(aligned.DimLinePoint);
                    break;
                case DxfRadialDimension radial:
                    points["center"] = P(radial.Center);
                    points["chordPoint"] = P(radial.ChordPoint);
                    break;
                case DxfRadialDimensionLarge jogged:
                    points["center"] = P(jogged.Center);
                    points["chordPoint"] = P(jogged.ChordPoint);
                    points["overrideCenter"] = P(jogged.OverrideCenter);
                    points["jogPoint"] = P(jogged.JogPoint);
                    break;
                case DxfDiametricDimension diametric:
                    points["chordPoint"] = P(diametric.ChordPoint);
                    points["farChordPoint"] = P(diametric.FarChordPoint);
                    break;
                case DxfLineAngularDimension2 lines:
                    points["xLine1Start"] = P(lines.XLine1Start);
                    points["xLine1End"] = P(lines.XLine1End);
                    points["xLine2Start"] = P(lines.XLine2Start);
                    points["xLine2End"] = P(lines.XLine2End);
                    points["arcPoint"] = P(lines.ArcPoint);
                    break;
                case DxfPoint3AngularDimension three:
                    points["center"] = P(three.CenterPoint);
                    points["xLine1Point"] = P(three.XLine1Point);
                    points["xLine2Point"] = P(three.XLine2Point);
                    points["arcPoint"] = P(three.ArcPoint);
                    break;
                case DxfArcDimension arc:
                    points["center"] = P(arc.CenterPoint);
                    points["xLine1Point"] = P(arc.XLine1Point);
                    points["xLine2Point"] = P(arc.XLine2Point);
                    points["arcPoint"] = P(arc.ArcPoint);
                    break;
                case DxfOrdinateDimension ordinate:
                    points["origin"] = P(ordinate.Origin);
                    points["definingPoint"] = P(ordinate.DefiningPoint);
                    points["leaderEndPoint"] = P(ordinate.LeaderEndPoint);
                    break;
            }

            return points;
        }

        private static void Table(DxfTable table, Dictionary<string, object> d, int most)
        {
            int rows = table.NumRows;
            int columns = table.NumColumns;
            d["style"] = table.TableStyleName;
            d["at"] = P(table.Position);
            d["rows"] = rows;
            d["columns"] = columns;
            d["cellCount"] = rows * columns;
            var cells = new List<List<string>>();
            int added = 0;

            for (int r = 0; r < rows && added < most; r++)
            {
                var line = new List<string>();

                for (int c = 0; c < columns && added < most; c++)
                {
                    line.Add(table.TextString(r, c));
                    added++;
                }

                cells.Add(line);
            }

            d["cells"] = cells;
        }

        /// <summary>The attributes of a block reference as tag and value, in the order the reference holds them, none erased.</summary>
        public static List<DxfAttributeReference> Attributes(DxfBlockReference insert) =>
            insert.AttributeCollection.Where(a => !a.IsErased).ToList();

        private static double? SafeMeasure(Func<double> read, bool abs = false)
        {
            try
            {
                double value = read();

                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    return null;
                }

                return R(abs ? Math.Abs(value) : value);
            }
            catch (Exception ex)
                when (ex is InvalidOperationException
                    || ex is ArgumentException
                    || ex is ArithmeticException
                    || ex is NotSupportedException
                )
            {
                return null;
            }
        }

        private static double[] P(GeoPoint3 point) => new[] { R(point.X), R(point.Y) };

        private static double R(double value) => EntityDescriber.R(value);

        private static double R(double value, int places) => Math.Round(value, places);

        private static double Degrees(double radians) => EntityDescriber.R(radians * 180.0 / Math.PI);
    }
}
