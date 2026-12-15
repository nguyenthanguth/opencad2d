using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// Makes the entities the drawing tools add, as the <c>add_*</c> methods of the Python <c>Drawing</c> make them: the
    /// same objects, the same refusals. Angles are in radians here; the tools turn the degrees an agent gives into radians
    /// before they call.
    /// </summary>
    internal static class EntityFactory
    {
        /// <summary>The distance below which two points of a dimension are taken as the same, in millimetres.</summary>
        private const double Tiny = 1e-9;

        /// <summary>A line from one point to another.</summary>
        public static DxfLine Line(GeoPoint3 start, GeoPoint3 end) => new DxfLine(start, end);

        /// <summary>A circle of a radius above nought.</summary>
        public static DxfCircle Circle(GeoPoint3 center, double radius)
        {
            Positive("The radius of a circle", radius);
            return new DxfCircle { Center = center, Radius = radius };
        }

        /// <summary>An arc, counter-clockwise from the start angle to the end angle (radians).</summary>
        public static DxfArc Arc(GeoPoint3 center, double radius, double startAngle, double endAngle)
        {
            Positive("The radius of an arc", radius);
            Finite("The angles of an arc", startAngle, endAngle);
            return new DxfArc(center, radius, startAngle, endAngle);
        }

        /// <summary>
        /// A polyline through the points, closed where asked, as LWPOLYLINE keeps it: the bulge of the side that starts at each
        /// corner (<c>tan</c> of a quarter of its included angle: 0 is straight, 1 a half circle, positive counter-clockwise) and
        /// the width it has at its start and at its end. Bulges and widths, where given, have one entry for each point. The z of
        /// the first point is its elevation.
        /// </summary>
        public static DxfPolyline Polyline(
            IReadOnlyList<GeoPoint3> points,
            bool closed,
            IReadOnlyList<double> bulges = null,
            IReadOnlyList<double[]> widths = null
        )
        {
            if (points.Count < 2)
            {
                throw new ArgumentException("A polyline needs at least two points.");
            }

            if (bulges != null)
            {
                if (bulges.Count != points.Count)
                {
                    throw new ArgumentException(
                        "The bulges are one for each corner: "
                            + points.Count
                            + " points and "
                            + bulges.Count
                            + " bulges."
                    );
                }

                Finite("A bulge of a polyline", bulges.ToArray());
            }

            if (widths != null)
            {
                if (widths.Count != points.Count)
                {
                    throw new ArgumentException(
                        "The widths are one [start, end] pair for each corner: "
                            + points.Count
                            + " points and "
                            + widths.Count
                            + " widths."
                    );
                }

                foreach (double[] pair in widths)
                {
                    if (
                        pair == null
                        || pair.Length != 2
                        || pair.Any(w => double.IsNaN(w) || double.IsInfinity(w) || w < 0.0)
                    )
                    {
                        throw new ArgumentException(
                            "Each of the widths is a [start, end] pair of lengths in millimetres, 0 or more."
                        );
                    }
                }
            }

            var polyline = new DxfPolyline();

            for (int i = 0; i < points.Count; i++)
            {
                polyline.AddVertexAt(
                    i,
                    new GeoPoint2(points[i].X, points[i].Y),
                    bulges == null ? 0.0 : bulges[i],
                    widths == null ? 0.0 : widths[i][0],
                    widths == null ? 0.0 : widths[i][1]
                );
            }

            polyline.Elevation = points[0].Z;
            polyline.Closed = closed;
            return polyline;
        }

        /// <summary>A single-line text; the style null or empty is the drawing's Standard.</summary>
        public static DxfDBText Text(string text, GeoPoint3 insert, double height, double rotation, string style)
        {
            Positive("The height of a text", height);
            Finite("The rotation of a text", rotation);
            var made = new DxfDBText
            {
                TextString = text,
                Position = insert,
                Height = height,
                Rotation = rotation,
            };

            if (style != null)
            {
                made.TextStyleName = DrawingTools.RecordName(style, "text style");
            }

            return made;
        }

        /// <summary>A multi-line text wrapped at a width (0 for no wrapping); the style null or empty is the drawing's Standard.</summary>
        public static DxfMText MText(string text, GeoPoint3 insert, double height, double width, string style)
        {
            Positive("The height of an MTEXT", height);
            NotNegative("The width of an MTEXT", width);
            var made = new DxfMText
            {
                Contents = text,
                Location = insert,
                TextHeight = height,
            };

            if (width > 0.0)
            {
                made.Width = width;
            }

            if (style != null)
            {
                made.TextStyleName = DrawingTools.RecordName(style, "text style");
            }

            return made;
        }

        /// <summary>
        /// A linear dimension of the distance between two points, as DIMLINEAR makes one: its line runs through the location
        /// along the angle (radians); with no angle it goes upright only where the two points are plumb (within 1e-6) or the
        /// location lies outside (or on the edge of) their X span and strictly inside their Y span, and otherwise stays level.
        /// </summary>
        public static DxfRotatedDimension LinearDimension(
            GeoPoint3 first,
            GeoPoint3 second,
            GeoPoint3 location,
            double? angle,
            string text,
            string style
        )
        {
            Finite("A point of a dimension", first.X, first.Y, second.X, second.Y, location.X, location.Y);
            double direction = angle
                ?? CadCommands.LinearAngle(
                    new GeoPoint2(first.X, first.Y),
                    new GeoPoint2(second.X, second.Y),
                    new GeoPoint2(location.X, location.Y)
                );

            Finite("The angle of a dimension", direction);
            double cos = Math.Cos(direction);
            double sin = Math.Sin(direction);

            double dx = second.X - first.X;
            double dy = second.Y - first.Y;
            double along = dx * cos + dy * sin;
            Finite("The linear dimension", dx, dy, along);

            if (Math.Abs(along) <= Tiny)
            {
                throw new ArgumentException(
                    "The two points of a linear dimension are no distance apart along its direction."
                );
            }

            double lx = second.X - location.X;
            double ly = second.Y - location.Y;
            double foot = lx * cos + ly * sin;
            double lineX = location.X + cos * foot;
            double lineY = location.Y + sin * foot;
            Finite("The linear dimension", lx, ly, foot, lineX, lineY);
            var line = new GeoPoint3(lineX, lineY, 0.0);
            return Styled(new DxfRotatedDimension(direction, first, second, line, text ?? string.Empty, null), style);
        }

        /// <summary>An aligned dimension of the distance between two points, as DIMALIGNED makes one.</summary>
        public static DxfAlignedDimension AlignedDimension(
            GeoPoint3 first,
            GeoPoint3 second,
            GeoPoint3 location,
            string text,
            string style
        )
        {
            Finite("A point of a dimension", first.X, first.Y, second.X, second.Y, location.X, location.Y);
            double dx = second.X - first.X;
            double dy = second.Y - first.Y;
            double length = Hypot(dx, dy);
            Finite("The aligned dimension", dx, dy, length);

            if (length <= Tiny)
            {
                throw new ArgumentException("The two points of an aligned dimension are the same point.");
            }

            double cos = dx / length;
            double sin = dy / length;
            double lx = second.X - location.X;
            double ly = second.Y - location.Y;
            double foot = lx * cos + ly * sin;
            double lineX = location.X + cos * foot;
            double lineY = location.Y + sin * foot;
            Finite("The aligned dimension", lx, ly, foot, lineX, lineY);
            var line = new GeoPoint3(lineX, lineY, 0.0);
            return Styled(new DxfAlignedDimension(first, second, line, text ?? string.Empty, null), style);
        }

        /// <summary>A radius dimension of the circle or arc about a centre, as DIMRADIUS makes one.</summary>
        public static DxfRadialDimension RadialDimension(
            GeoPoint3 center,
            double radius,
            GeoPoint3 location,
            string text,
            string style
        )
        {
            Rim(center, radius, location, "radius", out GeoPoint3 middle, out GeoPoint3 near, out _);
            var made = new DxfRadialDimension(middle, near, 0.0, text ?? string.Empty, null)
            {
                TextPosition = new GeoPoint3(location.X, location.Y, 0.0),
                UsingDefaultTextPosition = false,
            };
            return Styled(made, style);
        }

        /// <summary>A diameter dimension of the circle or arc about a centre, as DIMDIAMETER makes one.</summary>
        public static DxfDiametricDimension DiameterDimension(
            GeoPoint3 center,
            double radius,
            GeoPoint3 location,
            string text,
            string style
        )
        {
            Rim(center, radius, location, "diameter", out _, out GeoPoint3 near, out GeoPoint3 far);
            var made = new DxfDiametricDimension(near, far, 0.0, text ?? string.Empty, null)
            {
                TextPosition = new GeoPoint3(location.X, location.Y, 0.0),
                UsingDefaultTextPosition = false,
            };
            return Styled(made, style);
        }

        /// <summary>An angular dimension of the angle at a vertex between the rays through two points, as DIMANGULAR makes one from three points.</summary>
        public static DxfPoint3AngularDimension AngularDimension(
            GeoPoint3 vertex,
            GeoPoint3 first,
            GeoPoint3 second,
            GeoPoint3 location,
            string text,
            string style
        )
        {
            Finite(
                "A point of an angular dimension",
                vertex.X,
                vertex.Y,
                first.X,
                first.Y,
                second.X,
                second.Y,
                location.X,
                location.Y
            );

            foreach (GeoPoint3 ray in new[] { first, second })
            {
                double dx = ray.X - vertex.X;
                double dy = ray.Y - vertex.Y;
                double dist = Hypot(dx, dy);
                Finite("A ray of an angular dimension", dx, dy, dist);

                if (dist <= Tiny)
                {
                    throw new ArgumentException("A ray of an angular dimension starts and ends at its vertex.");
                }
            }

            double ldx = location.X - vertex.X;
            double ldy = location.Y - vertex.Y;
            double ldist = Hypot(ldx, ldy);
            Finite("The arc location of an angular dimension", ldx, ldy, ldist);

            if (ldist <= Tiny)
            {
                throw new ArgumentException("The arc location of an angular dimension cannot be at its vertex.");
            }

            return Styled(
                new DxfPoint3AngularDimension(vertex, first, second, location, text ?? string.Empty, null),
                style
            );
        }

        /// <summary>
        /// A hatch of the area a closed outline of straight sides encloses, with a pattern of the built-in set (or "SOLID" for a
        /// fill) at a scale and an angle (radians).
        /// </summary>
        public static DxfHatch Hatch(IReadOnlyList<GeoPoint3> corners, string pattern, double scale, double angle)
        {
            if (corners.Count < 3)
            {
                throw new ArgumentException("A hatch boundary needs at least three points.");
            }

            var points = new GeoPoint2[corners.Count];

            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new GeoPoint2(corners[i].X, corners[i].Y);
            }

            return Hatch(new[] { (points, new double[points.Length], (object[])null) }, pattern, scale, angle);
        }

        /// <summary>
        /// A hatch of the areas closed outlines enclose, each a list of vertices with a bulge for each (the tangent of a quarter of the
        /// angle the arc from that vertex to the next turns through, counter-clockwise where positive; 0 for a straight side): the
        /// first outline is the external one and the others, islands or other pieces, are found by the fill as the display fills them.
        /// An outline given as edges (lines, arcs, an ellipse or the spline of a part of one, in the order they join) is kept as them,
        /// and its corners and bulges are then null.
        /// </summary>
        public static DxfHatch Hatch(
            IReadOnlyList<(GeoPoint2[] Points, double[] Bulges, object[] Edges)> loops,
            string pattern,
            double scale,
            double angle
        ) => CadHatchOutlines.Hatch(loops, pattern, scale, angle);

        internal static DxfHatch Hatch(
            IReadOnlyList<(GeoPoint2[] Points, double[] Bulges, object[] Edges)> loops,
            string pattern,
            double scale,
            double angle,
            DxfMeasurementValue measurement
        ) => CadHatchOutlines.Hatch(loops, pattern, scale, angle, measurement);

        /// <summary>
        /// An INSERT of a block by name, turned (radians) and scaled along each axis. A scale along an axis may be negative, which
        /// mirrors the block across that axis (-1 along x with 1 along y is a block mirrored about its own y axis); none may be
        /// nought. The block is the drawing's; the backend refuses a name it has not.
        /// </summary>
        public static DxfBlockReference Insert(
            string name,
            GeoPoint3 insert,
            double scaleX,
            double scaleY,
            double scaleZ,
            double rotation
        )
        {
            string clean = DrawingTools.RecordName(name, "block");
            NotNought("scale_x", scaleX);
            NotNought("scale_y", scaleY);
            NotNought("scale_z", scaleZ);
            Finite("The rotation of an insert", rotation);
            var carrier = new DxfDatabase("AC1027");
            var record = new DxfBlockTableRecord { Name = clean };
            carrier.BlockTable.Add(record);
            return new DxfBlockReference(insert, record)
            {
                ScaleFactors = new GeoVector3(scaleX, scaleY, scaleZ),
                Rotation = rotation,
            };
        }

        /// <summary>
        /// Sets the layer, the colour index and the linetype an object is made with, where given: a layer left out falls back
        /// to <paramref name="currentLayer"/> (layer 0 where none is given), and a colour or linetype left out stays BYLAYER.
        /// </summary>
        public static T Looks<T>(T entity, string layer, int? color, string linetype, string currentLayer = null)
            where T : DxfEntity
        {
            if (color.HasValue && (color.Value < 0 || color.Value > 256))
            {
                throw new ArgumentException("A colour index is 0 to 256.");
            }

            string targetLayer = string.IsNullOrEmpty(layer) ? currentLayer : DrawingTools.RecordName(layer, "layer");

            if (!string.IsNullOrEmpty(targetLayer))
            {
                entity.Layer = targetLayer;
            }

            if (color.HasValue)
            {
                entity.ColorIndex = color.Value;
            }

            if (linetype != null)
            {
                string trimmedLinetype = linetype.Trim();

                if (trimmedLinetype.Length == 0)
                {
                    throw new ArgumentException("A linetype needs a name.");
                }

                entity.Linetype = trimmedLinetype;
            }

            return entity;
        }

        private static T Styled<T>(T dimension, string style)
            where T : DxfDimension
        {
            dimension.DimensionStyleName = style;
            return dimension;
        }

        /// <summary>Overflow-safe Euclidean length <c>sqrt(dx*dx + dy*dy)</c> for finite coordinates.</summary>
        internal static double Hypot(double dx, double dy)
        {
            double ax = Math.Abs(dx);
            double ay = Math.Abs(dy);
            double max = Math.Max(ax, ay);

            if (max == 0.0 || double.IsNaN(max) || double.IsInfinity(max))
            {
                return max;
            }

            double sx = ax / max;
            double sy = ay / max;
            return max * Math.Sqrt(sx * sx + sy * sy);
        }

        /// <summary>The centre, the point of the rim the line of a radius or diameter dimension meets and the point opposite it.</summary>
        private static void Rim(
            GeoPoint3 center,
            double radius,
            GeoPoint3 location,
            string what,
            out GeoPoint3 middle,
            out GeoPoint3 near,
            out GeoPoint3 far
        )
        {
            Finite("A point of a " + what + " dimension", center.X, center.Y, location.X, location.Y);
            Positive("The radius of a " + what + " dimension", radius);
            double dx = location.X - center.X;
            double dy = location.Y - center.Y;

            if (double.IsInfinity(dx) || double.IsInfinity(dy))
            {
                dx = location.X / 2.0 - center.X / 2.0;
                dy = location.Y / 2.0 - center.Y / 2.0;
            }

            double length = Hypot(dx, dy);
            double ux = length <= Tiny ? 1.0 : dx / length;
            double uy = length <= Tiny ? 0.0 : dy / length;
            middle = new GeoPoint3(center.X, center.Y, 0.0);
            double nearX = center.X + ux * radius;
            double nearY = center.Y + uy * radius;
            double farX = center.X - ux * radius;
            double farY = center.Y - uy * radius;
            Finite("The " + what + " dimension", nearX, nearY, farX, farY);
            near = new GeoPoint3(nearX, nearY, 0.0);
            far = new GeoPoint3(farX, farY, 0.0);
        }

        internal static void Finite(string what, params double[] numbers)
        {
            foreach (double number in numbers)
            {
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    throw new ArgumentException(
                        what + " is a finite number, not " + number.ToString(CultureInfo.InvariantCulture) + "."
                    );
                }
            }
        }

        internal static void Positive(string what, double number)
        {
            if (double.IsNaN(number) || double.IsInfinity(number) || number <= 0.0)
            {
                throw new ArgumentException(
                    what
                        + " is a finite number above nought, not "
                        + number.ToString(CultureInfo.InvariantCulture)
                        + "."
                );
            }
        }

        internal static void NotNought(string what, double number)
        {
            if (double.IsNaN(number) || double.IsInfinity(number) || number == 0.0)
            {
                throw new ArgumentException(
                    what
                        + " is a finite number other than nought, not "
                        + number.ToString(CultureInfo.InvariantCulture)
                        + "."
                );
            }
        }

        internal static void NotNegative(string what, double number)
        {
            if (double.IsNaN(number) || double.IsInfinity(number) || number < 0.0)
            {
                throw new ArgumentException(
                    what
                        + " is a finite number of nought or more, not "
                        + number.ToString(CultureInfo.InvariantCulture)
                        + "."
                );
            }
        }
    }
}
