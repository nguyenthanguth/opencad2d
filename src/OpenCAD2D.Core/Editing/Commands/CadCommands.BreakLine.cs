using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>BREAKLINE, the Express Tools command: a line with a break symbol in it.</summary>
    internal static partial class CadCommands
    {
        private const string BreakLineSizeKey = "breakline.size";
        private const string BreakLineExtensionKey = "breakline.extension";

        // The symbol in units of its width, along the line from -0.5 to 0.5: a zigzag of our own drawing.
        private static readonly GeoPoint2[] BreakSymbol =
        {
            new GeoPoint2(-0.5, 0.0),
            new GeoPoint2(-0.2, 0.75),
            new GeoPoint2(0.2, -0.75),
            new GeoPoint2(0.5, 0.0),
        };

        /// <summary>
        /// BREAKLINE: one polyline from a first to a second point, run past both by the extension, with a zigzag as wide as
        /// the size in it, size and extension times DIMSCALE, on the current layer and continuous. From (0, 0) to (100, 0)
        /// at a size of 10 and an extension of 2 it runs from (-2, 0) to (102, 0) with the zigzag from (45, 0) to (55, 0).
        /// </summary>
        private static IEnumerable<CadPrompt> BreakLine(CadCommandContext c)
        {
            string places = "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec));
            double size = c.Remembered(BreakLineSizeKey, 0.5);
            double extension = c.Remembered(BreakLineExtensionKey, c.Database.Dimexe);
            c.Write(
                "Size= "
                    + size.ToString(places, CultureInfo.InvariantCulture)
                    + ", Extension= "
                    + extension.ToString(places, CultureInfo.InvariantCulture)
            );
            GeoPoint3 first;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    "Specify first point for breakline",
                    null,
                    new[] { "Size", "Extension" }
                );

                if (c.Input.IsPoint)
                {
                    first = InputPoint3(c);
                    break;
                }

                bool sizes = c.Input.Is("Size");

                if (!sizes && !c.Input.Is("Extension"))
                {
                    yield break;
                }

                double now = sizes ? size : extension;
                yield return CadPrompt.ForDistance(
                    sizes ? "Breakline symbol size" : "Breakline extension distance",
                    defaultValue: now.ToString(places, CultureInfo.InvariantCulture)
                );

                if (c.Input.Kind == CadInputKind.Number && (c.Input.Number > 0.0 || !sizes && c.Input.Number == 0.0))
                {
                    now = c.Input.Number;
                    c.Remember(sizes ? BreakLineSizeKey : BreakLineExtensionKey, now);
                    size = sizes ? now : size;
                    extension = sizes ? extension : now;
                }
                else if (c.Input.Kind == CadInputKind.Number)
                {
                    c.Write(sizes ? "Value must be positive and nonzero." : "Value must be positive or zero.");
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }
            }

            double scale = c.Database.Dimscale > 0.0 ? c.Database.Dimscale : 1.0;
            double width = size * scale;
            var start = new GeoPoint2(first.X, first.Y);
            GeoPoint2 end;

            while (true)
            {
                yield return CadPrompt.ForPoint("Specify second point for breakline", start);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                end = c.Input.Point;

                if (start.DistanceTo(end) > width + c.Session.Tolerance.EqualPoint)
                {
                    break;
                }

                c.Write("*Invalid* Points are too close together to insert break symbol.");
            }

            double length = start.DistanceTo(end);
            var along = new GeoVector2((end.X - start.X) / length, (end.Y - start.Y) / length);
            double at;

            while (true)
            {
                yield return CadPrompt.ForPoint("Specify location for break symbol <Midpoint>");

                if (c.Input.IsNone)
                {
                    at = length / 2.0;
                    break;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoVector2 off = c.Input.Point - start;
                at = off.X * along.X + off.Y * along.Y;

                if (at >= -c.Session.Tolerance.EqualPoint && at <= length + c.Session.Tolerance.EqualPoint)
                {
                    break;
                }

                c.Write("*Invalid* Point is not on the segment formed by points one and two.");
            }

            var line = new DxfPolyline { Elevation = first.Z };
            double past = extension * scale;
            Vertex(-past, 0.0);

            foreach (GeoPoint2 corner in BreakSymbol)
            {
                Vertex(at + corner.X * width, corner.Y * width);
            }

            Vertex(length + past, 0.0);
            c.Apply(null, s =>
            {
                Current(c, line);
                line.Linetype = "Continuous";
                s.Append(c.Space, line);
            });

            // A point so far along the line and so far to its left.
            void Vertex(double x, double y) =>
                line.AddVertexAt(
                    line.NumberOfVertices,
                    new GeoPoint2(start.X + along.X * x - along.Y * y, start.Y + along.Y * x + along.X * y),
                    0.0,
                    0.0,
                    0.0
                );
        }
    }
}
