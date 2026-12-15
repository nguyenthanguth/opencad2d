using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Mcp
{
    /// <summary>One entity as <c>query_entities</c> gives it: the handle, the kind, the layer and the key geometry.</summary>
    internal sealed class EntityInfo
    {
        /// <summary>Gets or sets the handle, as <c>2F</c>.</summary>
        public string Handle { get; set; }

        /// <summary>Gets or sets the DXF name of the kind: LINE, CIRCLE, ARC, LWPOLYLINE, TEXT, MTEXT, DIMENSION, INSERT, HATCH.</summary>
        public string Kind { get; set; }

        public string Layer { get; set; }

        /// <summary>Gets or sets the key numbers of the kind, in millimetres and degrees (the plain words of an MTEXT); for a kind with no key numbers of its own, the values <c>get_entity</c> gives it, and empty for a kind that has none.</summary>
        public Dictionary<string, object> Geometry { get; set; }

        /// <summary>Gets or sets the box the entity takes as it is drawn, <c>[minX, minY, maxX, maxY]</c>; null where it draws nothing.</summary>
        public double[] Box { get; set; }
    }

    /// <summary>Gives the key geometry of an entity, in plain numbers an agent reads, to 0.0001 of a millimetre.</summary>
    internal static class EntityDescriber
    {
        /// <summary>The most corners of a polyline, cells of a table and points of a leader given in full.</summary>
        public const int MostVertices = 24;

        public static EntityInfo Describe(EntityRef item)
        {
            DxfEntity entity = item.Entity;
            return new EntityInfo
            {
                Handle = item.Handle,
                Kind = entity.DxfName,
                Layer = entity.Layer,
                Geometry = Geometry(entity),
            };
        }

        private static Dictionary<string, object> Geometry(DxfEntity entity)
        {
            var g = new Dictionary<string, object>();

            switch (entity)
            {
                case DxfLine line:
                    g["start"] = Point(line.StartPoint.X, line.StartPoint.Y);
                    g["end"] = Point(line.EndPoint.X, line.EndPoint.Y);
                    break;
                case DxfCircle circle:
                    g["center"] = Point(circle.Center.X, circle.Center.Y);
                    g["radius"] = R(circle.Radius);
                    break;
                case DxfArc arc:
                    ArcAnglesWcs(arc, out double arcStart, out double arcEnd);
                    g["center"] = Point(arc.Center.X, arc.Center.Y);
                    g["radius"] = R(arc.Radius);
                    g["startAngle"] = arcStart;
                    g["endAngle"] = arcEnd;
                    break;
                case DxfPolyline polyline:
                    int count = polyline.NumberOfVertices;
                    var corners = new List<double[]>();

                    for (int i = 0; i < count && i < MostVertices; i++)
                    {
                        var p = polyline.GetPoint3dAt(i);
                        corners.Add(Point(p.X, p.Y));
                    }

                    g["closed"] = polyline.Closed;
                    g["vertexCount"] = count;
                    g["vertices"] = corners;
                    break;
                case DxfDBText text:
                    g["text"] = text.TextString;
                    g["at"] = Point(text.Position.X, text.Position.Y);
                    g["height"] = R(text.Height);
                    g["rotation"] = WrapDegrees(text.Rotation);
                    g["style"] = text.TextStyleName;
                    Justified(text, g);
                    break;
                case DxfMText mtext:
                    g["text"] = mtext.Text;
                    g["at"] = Point(mtext.Location.X, mtext.Location.Y);
                    g["height"] = R(mtext.TextHeight);
                    g["width"] = R(mtext.Width);
                    g["style"] = mtext.TextStyleName;
                    break;
                case DxfDimension dimension:
                    g["type"] = CadEntityQuery.DimensionType(dimension);
                    g["style"] = dimension.DimensionStyleName;
                    g["textOverride"] = dimension.DimensionText;
                    break;
                case DxfBlockReference insert:
                    g["block"] = CadDynamicBlocks.NameOf(insert);
                    g["at"] = Point(insert.Position.X, insert.Position.Y);
                    g["scale"] = R(insert.ScaleFactors.X);

                    if (
                        Math.Abs(insert.ScaleFactors.X - insert.ScaleFactors.Y) > 1e-9
                        || Math.Abs(insert.ScaleFactors.X - insert.ScaleFactors.Z) > 1e-9
                    )
                    {
                        g["scaleFactors"] = new[]
                        {
                            R(insert.ScaleFactors.X),
                            R(insert.ScaleFactors.Y),
                            R(insert.ScaleFactors.Z),
                        };
                    }

                    g["rotation"] = WrapDegrees(insert.Rotation);
                    break;
                case DxfHatch hatch:
                    g["pattern"] = hatch.PatternName;
                    break;
                default:
                    // A kind this does not describe is given the values get_entity gives it (an ellipse, a spline, a multileader,
                    // a table ...), from the same code; a kind that has none stays empty.
                    foreach (KeyValuePair<string, object> value in EntityDetails.Of(entity, MostVertices))
                    {
                        g[value.Key] = value.Value;
                    }

                    break;
            }

            return g;
        }

        /// <summary>
        /// Puts the justification of a text, and the point it stands about, into a description where the text is not left on its
        /// baseline; the text of <c>at</c> alone starts at its insertion point.
        /// </summary>
        public static void Justified(DxfDBText text, Dictionary<string, object> into)
        {
            if (text.Justify == DxfAttachmentPoint.BaseLeft)
            {
                return;
            }

            into["justify"] = text.Justify.ToString();
            into["alignment"] = Point(text.AlignmentPoint.X, text.AlignmentPoint.Y);
        }

        private static double[] Point(double x, double y) => new[] { R(x), R(y) };

        /// <summary>A number to 0.0001: a tenth of a micrometre, below any tolerance of a drawing in millimetres.</summary>
        public static double R(double value) => Math.Round(value, 4);

        /// <summary>An angle in radians turned into degrees in <c>[0, 360)</c>, rounded to 0.0001.</summary>
        public static double WrapDegrees(double radians)
        {
            double degrees = (radians * 180.0 / Math.PI) % 360.0;

            if (degrees < 0.0)
            {
                degrees += 360.0;
            }

            double rounded = R(degrees);
            return rounded >= 360.0 ? 0.0 : rounded;
        }

        /// <summary>
        /// The start and end angles of an arc in WCS degrees: an arc whose normal points down (<c>Normal.Z &lt; 0</c>) runs
        /// from <c>180 - end</c> to <c>180 - start</c> when viewed from above, matching AutoCAD's <c>LIST</c> and <c>CadDrawingJson</c>.
        /// </summary>
        public static void ArcAnglesWcs(DxfArc arc, out double startDegrees, out double endDegrees)
        {
            if (arc.Normal.Z < 0.0)
            {
                startDegrees = WrapDegrees(Math.PI - arc.EndAngle);
                endDegrees = WrapDegrees(Math.PI - arc.StartAngle);
                return;
            }

            startDegrees = WrapDegrees(arc.StartAngle);
            endDegrees = WrapDegrees(arc.EndAngle);
        }

        /// <summary>The colour as <c>get_entity</c> writes it: <c>BYLAYER</c>, <c>BYBLOCK</c>, an index or red, green and blue.</summary>
        public static string ColorAsSet(DxfEntity entity)
        {
            if (entity.TrueColor.HasValue)
            {
                int rgb = entity.TrueColor.Value;
                return string.Join(
                    ",",
                    ((rgb >> 16) & 255).ToString(CultureInfo.InvariantCulture),
                    ((rgb >> 8) & 255).ToString(CultureInfo.InvariantCulture),
                    (rgb & 255).ToString(CultureInfo.InvariantCulture)
                );
            }

            int index = entity.ColorIndex;
            return index == 256 ? "BYLAYER"
                : index == 0 ? "BYBLOCK"
                : index.ToString(CultureInfo.InvariantCulture);
        }
    }
}
