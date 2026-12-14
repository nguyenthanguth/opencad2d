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
    /// The outlines of a hatch made from objects of the drawing, and the hatch they make: closed polylines, circles and whole
    /// ellipses are an outline each; lines, arcs, open polylines and elliptic arcs make one where they join end to end. The MCP
    /// server's <c>add_hatch</c> reads the objects from a file or from an app and the app's <c>hatchFromHandles</c> edit reads
    /// them in the app, and both come here, so a hatch made from the same handles is the same in either.
    /// </summary>
    internal static class CadHatchOutlines
    {
        /// <summary>The tolerance of the joining of pieces and of the facing of a plane, in millimetres: the library's own.</summary>
        private static readonly Tolerance Tol = new Tolerance(0.001, 1e-5);

        /// <summary>
        /// Refuses a handle given twice: an outline is hatched once, or the fill would cancel itself.
        /// </summary>
        /// <param name="handles">The handles as given.</param>
        /// <exception cref="ArgumentException">Thrown when a handle is given twice, without regard to case.</exception>
        public static void NotTwice(IEnumerable<string> handles)
        {
            string twice = handles
                .Where(h => !string.IsNullOrWhiteSpace(h))
                .GroupBy(h => h.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .OrderBy(h => h, StringComparer.Ordinal)
                .FirstOrDefault();

            if (twice != null)
            {
                throw new ArgumentException(
                    "The handle "
                        + twice
                        + " is given twice: an outline is hatched once, or the fill would cancel itself."
                );
            }
        }

        /// <summary>
        /// The outlines the objects of some handles give, each at the place of the first handle it comes from; lines, arcs, open
        /// polylines and elliptic arcs are pieces, joined into outlines once all the handles are read.
        /// </summary>
        /// <param name="handles">The handles, each once, in the order given.</param>
        /// <param name="layout">The name of the layout the hatch is made in, for the sentence that says an object is not in it.</param>
        /// <param name="read">Gives the object of a handle, or null where the drawing has none.</param>
        /// <param name="inLayout">Tells whether the object of a handle is in the layout.</param>
        /// <returns>The outlines, as vertices and bulges, or as edges where an ellipse takes part.</returns>
        /// <exception cref="ArgumentException">Thrown when a handle has no object, is of a kind a hatch cannot take, is not in the layout, or the pieces do not close.</exception>
        public static List<(GeoPoint2[] Points, double[] Bulges, object[] Edges)> FromHandles(
            IReadOnlyList<string> handles,
            string layout,
            Func<string, DxfEntity> read,
            Func<string, bool> inLayout
        )
        {
            var fromHandles = new List<(int Order, (GeoPoint2[] Points, double[] Bulges, object[] Edges) Loop)>();
            var pieces = new List<HatchPiece>();
            int order = -1;

            foreach (string handle in handles)
            {
                order++;
                DxfEntity entity = read(handle);

                if (entity != null && !inLayout(handle))
                {
                    throw new ArgumentException(
                        "The entity "
                            + handle
                            + " is not in the layout "
                            + layout
                            + " where the hatch is made: give layout, or the handle of an entity of that layout."
                    );
                }

                switch (entity)
                {
                    case null:
                        throw new ArgumentException("The drawing has no entity with the handle " + handle + ".");
                    case DxfCircle circle:
                        // The centre is in the world already; a circle facing -Z is the same circle seen from above.
                        Facing(circle.Normal, handle);
                        fromHandles.Add((order, Circular(circle.Center, circle.Radius)));
                        break;
                    case DxfEllipse whole when whole.Closed:
                        Facing(whole.Normal, handle);
                        fromHandles.Add((order, (null, null, new object[] { OnTheFloor(whole.ToGeoEllipse3()) })));
                        break;
                    case DxfLine line:
                        pieces.Add(HatchPiece.OfLine(handle, order, line));
                        break;
                    case DxfArc arc:
                        pieces.Add(HatchPiece.OfArc(handle, order, arc, Facing(arc.Normal, handle)));
                        break;
                    case DxfEllipse part:
                        Facing(part.Normal, handle);
                        pieces.Add(HatchPiece.OfEllipse(handle, order, part));
                        break;
                    case DxfPolyline open when !open.Closed && open.NumberOfVertices >= 2:
                        pieces.Add(HatchPiece.OfPolyline(handle, order, open, Facing(open.Normal, handle)));
                        break;
                    case DxfPolyline polyline when polyline.Closed && polyline.NumberOfVertices >= 2:
                        int count = polyline.NumberOfVertices;
                        int facing = Facing(polyline.Normal, handle);
                        fromHandles.Add(
                            (
                                order,
                                (
                                    Enumerable
                                        .Range(0, count)
                                        .Select(i =>
                                        {
                                            GeoPoint3 world = polyline.GetPoint3dAt(i);
                                            return new GeoPoint2(world.X, world.Y);
                                        })
                                        .ToArray(),
                                    // A polyline facing -Z turns the other way in the world than in its own system: its arcs bulge the other way.
                                    Enumerable.Range(0, count).Select(i => polyline.GetBulgeAt(i) * facing).ToArray(),
                                    null
                                )
                            )
                        );
                        break;
                    default:
                        throw new ArgumentException(
                            "The entity "
                                + handle
                                + " is "
                                + (entity is DxfPolyline ? "a polyline that is not closed" : "a " + entity.DxfName)
                                + ": a hatch takes the handle of a closed polyline or a circle, a whole ellipse, or lines, arcs, open polylines and elliptic arcs that join end to end into a closed outline."
                        );
                }
            }

            fromHandles.AddRange(HatchPiece.Join(pieces, Tol));
            return fromHandles.OrderBy(f => f.Order).Select(f => f.Loop).ToList();
        }

        /// <summary>A circle as the outline of a hatch: two vertices on its ends across, each a half circle (bulge 1) to the other.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="radius">The radius in millimetres, above 0.</param>
        /// <returns>The outline.</returns>
        /// <exception cref="ArgumentException">Thrown when the radius is not a number above nought.</exception>
        public static (GeoPoint2[] Points, double[] Bulges, object[] Edges) Circular(GeoPoint3 center, double radius)
        {
            if (!(radius > 0.0) || double.IsInfinity(radius))
            {
                throw new ArgumentException("The radius of a circular outline is a number above nought.");
            }

            return (
                new[] { new GeoPoint2(center.X + radius, center.Y), new GeoPoint2(center.X - radius, center.Y) },
                new[] { 1.0, 1.0 },
                null
            );
        }

        /// <summary>
        /// A hatch of the areas closed outlines enclose, each a list of vertices with a bulge for each (the tangent of a quarter of the
        /// angle the arc from that vertex to the next turns through, counter-clockwise where positive; 0 for a straight side): the
        /// first outline is the external one and the others, islands or other pieces, are found by the fill as the display fills them.
        /// An outline given as edges (lines, arcs, an ellipse or the spline of a part of one, in the order they join) is kept as them,
        /// and its corners and bulges are then null.
        /// </summary>
        /// <param name="loops">The outlines.</param>
        /// <param name="pattern">A pattern of the built-in set, or SOLID; ANSI31 where left out.</param>
        /// <param name="scale">The pattern scale, above 0.</param>
        /// <param name="angle">The pattern angle in radians.</param>
        /// <returns>The hatch, not in a drawing yet.</returns>
        /// <exception cref="ArgumentException">Thrown when there is no outline, the scale or the angle is not a number, or the pattern is not in the built-in set.</exception>
        public static DxfHatch Hatch(
            IReadOnlyList<(GeoPoint2[] Points, double[] Bulges, object[] Edges)> loops,
            string pattern,
            double scale,
            double angle
        ) => Hatch(loops, pattern, scale, angle, DxfMeasurementValue.Metric);

        /// <summary>
        /// As <see cref="Hatch(IReadOnlyList{ValueTuple{GeoPoint2[], double[], object[]}}, string, double, double)"/>, scaling
        /// non-ISO built-in patterns to inches when <paramref name="measurement"/> is <see cref="DxfMeasurementValue.English"/>.
        /// </summary>
        internal static DxfHatch Hatch(
            IReadOnlyList<(GeoPoint2[] Points, double[] Bulges, object[] Edges)> loops,
            string pattern,
            double scale,
            double angle,
            DxfMeasurementValue measurement
        )
        {
            if (loops.Count == 0)
            {
                throw new ArgumentException("A hatch needs a boundary.");
            }

            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0.0)
            {
                throw new ArgumentException(
                    "The scale of a hatch is a finite number above nought, not "
                        + scale.ToString(CultureInfo.InvariantCulture)
                        + "."
                );
            }

            if (double.IsNaN(angle) || double.IsInfinity(angle))
            {
                throw new ArgumentException(
                    "The angle of a hatch is a finite number, not " + angle.ToString(CultureInfo.InvariantCulture) + "."
                );
            }

            string name = string.IsNullOrWhiteSpace(pattern) ? "ANSI31" : pattern.Trim().ToUpperInvariant();
            CadHatchPattern found =
                name == "SOLID" ? null : CadPatternFile.InUnitsOf(CadPatternFile.FindBuiltIn(name), measurement);

            if (name != "SOLID" && found == null)
            {
                throw new ArgumentException(
                    "The pattern " + pattern + " is not in the built-in set " + CadPatternFile.BuiltInName + "."
                );
            }

            if (found != null)
            {
                name = found.Name.ToUpperInvariant();
            }

            var made = new DxfHatch();
            made.SetHatchPattern(DxfHatchPatternType.PreDefined, name);

            if (found != null)
            {
                made.PatternAngle = angle;
                made.PatternScale = scale;
                made.SetPatternDefinitions(found.Place(angle * 180.0 / Math.PI, scale, 0.0, 0.0));
            }

            for (int i = 0; i < loops.Count; i++)
            {
                DxfHatchLoopTypes type = i == 0 ? DxfHatchLoopTypes.External : DxfHatchLoopTypes.Default;

                if (loops[i].Edges != null)
                {
                    made.AppendLoop(new DxfHatchLoop(type, loops[i].Edges));
                }
                else
                {
                    made.AppendLoop(type, loops[i].Points, loops[i].Bulges);
                }
            }

            return made;
        }

        /// <summary>Whether the plane of an object faces +Z (1) or -Z (-1): a hatch is made in the plane of the drawing, so the plane of an outline that is tilted has no outline there.</summary>
        private static int Facing(GeoVector3 normal, string handle)
        {
            if (Math.Abs(normal.X) > Tol.EqualVector || Math.Abs(normal.Y) > Tol.EqualVector)
            {
                throw new ArgumentException(
                    "The entity "
                        + handle
                        + " lies in a plane that is not the plane of the drawing (its normal is "
                        + R(normal.X)
                        + ", "
                        + R(normal.Y)
                        + ", "
                        + R(normal.Z)
                        + "): a hatch takes an outline that faces up or down."
                );
            }

            return normal.Z < 0.0 ? -1 : 1;
        }

        /// <summary>An ellipse moved to the floor (z 0), where a hatch is made: a circle or a polyline at a height is flattened the same way.</summary>
        private static GeoEllipse3 OnTheFloor(GeoEllipse3 ellipse) =>
            ellipse.Translate(new GeoVector3(0.0, 0.0, -ellipse.Center.Z));

        private static string R(double value) => Math.Round(value, 4).ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// One open object of the drawing that may be part of the outline of a hatch: a line, an arc, an open polyline (its
        /// vertices and the bulges of its sides) or an elliptic arc (the exact spline of it), in the world on the floor.
        /// </summary>
        private sealed class HatchPiece
        {
            private HatchPiece(string handle, int order, GeoPoint2[] points, double[] bulges, GeoSpline3 spline)
            {
                Handle = handle;
                Order = order;
                Points = points;
                Bulges = bulges;
                Spline = spline;
            }

            /// <summary>The handle the piece comes from.</summary>
            public string Handle { get; }

            /// <summary>Where the handle stood in the list given, which is the piece's place.</summary>
            public int Order { get; }

            /// <summary>The vertices, at least two; the first is where the piece starts.</summary>
            public GeoPoint2[] Points { get; }

            /// <summary>The bulge of each side, one fewer than the vertices.</summary>
            public double[] Bulges { get; }

            /// <summary>The spline of an elliptic arc; null for the other pieces.</summary>
            public GeoSpline3 Spline { get; }

            public GeoPoint2 Start => Points[0];

            public GeoPoint2 End => Points[Points.Length - 1];

            public static HatchPiece OfLine(string handle, int order, DxfLine line)
            {
                // A line is flattened as a circle or a polyline at a height is, but not one that rises: its ends are not on the floor together.
                double rise = line.EndPoint.Z - line.StartPoint.Z;

                if (Math.Abs(rise) > Tol.EqualPoint)
                {
                    throw new ArgumentException(
                        "The entity "
                            + handle
                            + " is a line whose ends differ in height by "
                            + R(rise)
                            + ": a hatch takes an outline that lies in the plane of the drawing."
                    );
                }

                return new HatchPiece(
                    handle,
                    order,
                    new[] { Flat(line.StartPoint), Flat(line.EndPoint) },
                    new[] { 0.0 },
                    null
                );
            }

            public static HatchPiece OfArc(string handle, int order, DxfArc arc, int facing)
            {
                if (!(arc.TotalAngle < 2.0 * Math.PI - 1E-9))
                {
                    throw new ArgumentException(
                        "The entity "
                            + handle
                            + " is an arc of a whole turn: a hatch takes it as a circle, which has no gap to close."
                    );
                }

                // Split arcs wider than a half turn at their midpoint so a near-closed arc never collapses to one vertex
                // or produces an extreme bulge near tan(pi/2).
                if (arc.TotalAngle > Math.PI)
                {
                    GeoPoint3 mid = arc.GetPointAtParameter(arc.StartAngle + arc.TotalAngle / 2.0);
                    double halfBulge = Math.Tan(arc.TotalAngle / 8.0) * facing;
                    return new HatchPiece(
                        handle,
                        order,
                        new[] { Flat(arc.StartPoint), Flat(mid), Flat(arc.EndPoint) },
                        new[] { halfBulge, halfBulge },
                        null
                    );
                }

                // An arc facing -Z turns the other way in the world than in its own system: it bulges the other way.
                return new HatchPiece(
                    handle,
                    order,
                    new[] { Flat(arc.StartPoint), Flat(arc.EndPoint) },
                    new[] { Math.Tan(arc.TotalAngle / 4.0) * facing },
                    null
                );
            }

            public static HatchPiece OfEllipse(string handle, int order, DxfEllipse part)
            {
                GeoSpline3 spline = part.ToGeoSpline3().Translate(new GeoVector3(0.0, 0.0, -part.Center.Z));
                return new HatchPiece(
                    handle,
                    order,
                    new[] { Flat(spline.StartPoint), Flat(spline.EndPoint) },
                    new[] { 0.0 },
                    spline
                );
            }

            public static HatchPiece OfPolyline(string handle, int order, DxfPolyline polyline, int facing)
            {
                int count = polyline.NumberOfVertices;
                return new HatchPiece(
                    handle,
                    order,
                    Enumerable.Range(0, count).Select(i => Flat(polyline.GetPoint3dAt(i))).ToArray(),
                    Enumerable.Range(0, count - 1).Select(i => polyline.GetBulgeAt(i) * facing).ToArray(),
                    null
                );
            }

            /// <summary>
            /// Joins pieces end to end into closed outlines, the lowest piece not yet used first and the lowest that meets the end of
            /// the chain next, each piece turned about where it has to be. Each outline is at the order of its first piece. Throws
            /// where a chain finds nothing to carry on with before it is back at its start.
            /// </summary>
            public static List<(int Order, (GeoPoint2[] Points, double[] Bulges, object[] Edges) Loop)> Join(
                List<HatchPiece> pieces,
                Tolerance tolerance
            )
            {
                var outlines = new List<(int Order, (GeoPoint2[] Points, double[] Bulges, object[] Edges) Loop)>();
                // A piece shorter than the tolerance (a line of no length, an arc that comes back to its start) closes on itself and
                // would be an outline of its own: it is left out of the chains, and a hatch of nothing else is refused.
                bool[] used = pieces.Select(p => p.IsShort(tolerance)).ToArray();

                if (pieces.Count > 0 && used.All(u => u))
                {
                    throw new ArgumentException(
                        "The objects "
                            + string.Join(", ", pieces.Select(p => p.Handle))
                            + " are each shorter than "
                            + R(tolerance.EqualPoint)
                            + " mm: they enclose no area."
                    );
                }

                for (int first = 0; first < pieces.Count; first++)
                {
                    if (used[first])
                    {
                        continue;
                    }

                    used[first] = true;
                    var chain = new List<HatchPiece> { pieces[first] };

                    while (!chain[chain.Count - 1].End.IsEqualTo(chain[0].Start, tolerance))
                    {
                        GeoPoint2 tail = chain[chain.Count - 1].End;
                        int next = -1;
                        bool turn = false;

                        for (int j = 0; j < pieces.Count && next < 0; j++)
                        {
                            if (used[j])
                            {
                                continue;
                            }

                            if (pieces[j].Start.IsEqualTo(tail, tolerance))
                            {
                                next = j;
                            }
                            else if (pieces[j].End.IsEqualTo(tail, tolerance))
                            {
                                next = j;
                                turn = true;
                            }
                        }

                        if (next < 0)
                        {
                            throw new ArgumentException(
                                "The objects "
                                    + string.Join(", ", chain.Select(p => p.Handle))
                                    + " do not close into an outline: joined end to end they run from ("
                                    + R(chain[0].Start.X)
                                    + ", "
                                    + R(chain[0].Start.Y)
                                    + ") to ("
                                    + R(tail.X)
                                    + ", "
                                    + R(tail.Y)
                                    + "), and no other of the handles starts or ends within "
                                    + R(tolerance.EqualPoint)
                                    + " mm of that end: a hatch takes the handle of a closed polyline or a circle, a whole ellipse, or lines, arcs, open polylines and elliptic arcs that join end to end into a closed outline."
                            );
                        }

                        used[next] = true;
                        chain.Add(turn ? pieces[next].Reversed() : pieces[next]);
                    }

                    outlines.Add((chain[0].Order, Outline(chain)));
                }

                return outlines;
            }

            /// <summary>Whether the piece has no length within the tolerance: straight segments all collapsing to the start.</summary>
            private bool IsShort(Tolerance tolerance)
            {
                if (Spline != null)
                {
                    GeoPoint3 mid = Spline.GetPointAtParameter(0.5);
                    return Start.IsEqualTo(End, tolerance) && Flat(mid).IsEqualTo(Start, tolerance);
                }

                for (int i = 0; i < Bulges.Length; i++)
                {
                    double sagitta = 0.5 * (Points[i + 1] - Points[i]).Length * Math.Abs(Bulges[i]);

                    if (sagitta > tolerance.EqualPoint)
                    {
                        return false;
                    }
                }

                return Points.All(p => p.IsEqualTo(Start, tolerance))
                    || (Points.Length == 2 && Start.IsEqualTo(End, tolerance));
            }

            /// <summary>The chain turned about: its vertices the other way round and its bulges the other way round and of the other sign.</summary>
            private HatchPiece Reversed() =>
                new HatchPiece(
                    Handle,
                    Order,
                    Enumerable.Reverse(Points).ToArray(),
                    Enumerable.Reverse(Bulges).Select(b => -b).ToArray(),
                    Spline?.Reverse()
                );

            /// <summary>A closed chain as one outline: corners and bulges, or, where it has the part of an ellipse, its edges in order.</summary>
            private static (GeoPoint2[] Points, double[] Bulges, object[] Edges) Outline(List<HatchPiece> chain)
            {
                var points = new List<GeoPoint2>();
                var bulges = new List<double>();
                var edges = new List<object>();
                var up = new GeoVector3(0.0, 0.0, 1.0);

                foreach (HatchPiece piece in chain)
                {
                    if (piece.Spline != null)
                    {
                        edges.Add(piece.Spline);
                    }

                    for (int i = 0; i < piece.Bulges.Length && piece.Spline == null; i++)
                    {
                        points.Add(piece.Points[i]);
                        bulges.Add(piece.Bulges[i]);
                        var from = new GeoPoint3(piece.Points[i].X, piece.Points[i].Y, 0.0);
                        var to = new GeoPoint3(piece.Points[i + 1].X, piece.Points[i + 1].Y, 0.0);
                        edges.Add(
                            Math.Abs(piece.Bulges[i]) <= Tol.EqualVector
                                ? new GeoEdge3(from, to)
                                : new GeoEdge3(from, to, piece.Bulges[i], up)
                        );
                    }
                }

                string handles = string.Join(", ", chain.Select(p => p.Handle));

                // Two corners enclose something only where the two sides differ, and one corner or none enclose nothing.
                if (
                    chain.All(p => p.Spline == null)
                    && (points.Count < 2 || (points.Count == 2 && Math.Abs(bulges[0] + bulges[1]) <= Tol.EqualVector))
                )
                {
                    throw new ArgumentException("The objects " + handles + " enclose no area.");
                }

                // The same for a chain with the part of an ellipse, by the area the hatch it would make has.
                if (chain.Any(p => p.Spline != null))
                {
                    var probe = new DxfHatch();
                    probe.AppendLoop(new DxfHatchLoop(DxfHatchLoopTypes.External, edges));

                    if (!(probe.Area > Tol.EqualPoint * Tol.EqualPoint))
                    {
                        throw new ArgumentException("The objects " + handles + " enclose no area.");
                    }
                }

                return chain.Any(p => p.Spline != null)
                    ? (null, null, edges.ToArray())
                    : (points.ToArray(), bulges.ToArray(), null);
            }

            private static GeoPoint2 Flat(GeoPoint3 world) => new GeoPoint2(world.X, world.Y);
        }
    }
}
