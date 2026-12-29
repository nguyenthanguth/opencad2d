using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Core;
using GeometryHelper.Enums;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Geometry
{
    // The trimmed offset of a polyline or a composite curve, as AutoCAD 2021 gives it: each piece moved, corners that open
    // filled as asked, corners that close trimmed. For segments and circular arcs GeometryHelper's offset of chains does the
    // work, in the plane of the curve; where an ellipse, a spline or an offset curve is among the pieces, each is offset by
    // itself and the pieces are joined corner by corner (ChainJoin). A positive distance is to the left seen from the end of
    // the normal.
    internal static class ChainOffset
    {
        internal static Curve3d[] Of(
            Path path,
            Vector3d normal,
            double distance,
            OffsetCurveExtensionType extensionType,
            Tolerance tolerance
        )
        {
            var parts = new List<Path>();
            Flatten(path, parts);
            double near = tolerance.EqualPoint;
            if (!parts.TrueForAll(p => p is LinePath || (p is ConicPath c && c.A == c.B)))
            {
                return ChainJoin.Of(parts, normal, distance, extensionType, tolerance);
            }

            Vector3d u = Conics.AxisOf(normal);
            Vector3d v = normal.CrossProduct(u);
            double level = parts[0].Point(parts[0].Start).GetAsVector().DotProduct(normal);
            GeoPoint2 Flat(Point3d p) => new(p.GetAsVector().DotProduct(u), p.GetAsVector().DotProduct(v));
            Point3d Up(GeoPoint2 p) => ((u * p.X) + (v * p.Y) + (normal * level)).AsPoint();

            // A closed curve of two pieces makes no loop for GeometryHelper: its arcs go in as halves.
            bool closed = parts[0].Point(parts[0].Start).DistanceTo(parts[^1].Point(parts[^1].End)) <= near;
            bool halved = closed && parts.Count < 3;
            var edges = new List<GeoEdge2>();
            var arcs = new List<ConicPath>();
            Point3d last = parts[0].Point(parts[0].Start);
            foreach (Path part in parts)
            {
                // AutoCAD 2021 gives nothing for a curve with a gap, or one that does not lie square to the normal.
                if (last.DistanceTo(part.Point(part.Start)) > near)
                {
                    return Array.Empty<Curve3d>();
                }

                last = part.Point(part.End);
                double sweep = 0.0;
                var arc = part as ConicPath;
                if (arc != null)
                {
                    if (arc.Normal.CrossProduct(normal).Length > tolerance.EqualVector)
                    {
                        return Array.Empty<Curve3d>();
                    }

                    sweep = (arc.End - arc.Start) * Math.Sign(arc.Normal.DotProduct(normal));
                    arcs.Add(arc);
                }
                // An arc of more than half a turn goes in as two halves: a whole one has no bulge.
                int pieces = arc != null && (halved || Math.Abs(sweep) > Math.PI) ? 2 : 1;
                for (int i = 0; i < pieces; i++)
                {
                    Point3d from = part.Point(part.Start + ((part.End - part.Start) * i / pieces));
                    Point3d to = part.Point(part.Start + ((part.End - part.Start) * (i + 1) / pieces));
                    if (
                        Math.Abs(from.GetAsVector().DotProduct(normal) - level) > near
                        || Math.Abs(to.GetAsVector().DotProduct(normal) - level) > near
                    )
                    {
                        return Array.Empty<Curve3d>();
                    }

                    if (arc != null || from.DistanceTo(to) > near)
                    {
                        edges.Add(new GeoEdge2(Flat(from), Flat(to), Math.Tan(sweep / pieces / 4.0)));
                    }
                }
            }

            if (edges.Count == 0)
            {
                return Array.Empty<Curve3d>();
            }

            OffsetJoin join = extensionType switch
            {
                OffsetCurveExtensionType.Fillet => OffsetJoin.Round,
                OffsetCurveExtensionType.Chamfer => OffsetJoin.Chamfer,
                _ => OffsetJoin.Miter,
            };

            // AutoCAD 2021's extension has no limit to how far a corner runs.
            var options = new OffsetOptions(join, 1e9);
            var within = new GeometryHelper.Tolerance(near, tolerance.EqualVector);
            var results = new List<Curve3d>();
            if (closed && edges.Count > 2)
            {
                var vertices = new List<GeoPoint2>();
                var bulges = new List<double>();
                foreach (GeoEdge2 edge in edges)
                {
                    vertices.Add(edge.StartPoint);
                    bulges.Add(edge.Bulge);
                }

                var loop = new GeoPolygonArc2(vertices, bulges);

                // A loop's offset grows it where positive, whichever way it runs.
                double outward = loop.IsClockwise ? distance : -distance;
                foreach (GeoPolygonArc2 found in Offset2.Offset(loop, outward, options, within))
                {
                    var run = new List<GeoEdge2>(found.GetEdges());
                    if (found.IsClockwise != loop.IsClockwise)
                    {
                        run.Reverse();
                        run = run.ConvertAll(e => e.Reverse());
                    }

                    Join(run, near);
                    Begin(run, edges, distance, near);
                    results.Add(Curve(run));
                }
            }
            else
            {
                var runs = new List<List<GeoEdge2>>();
                foreach (GeoPolylineArc2 found in Offset2.Offset(new GeoPolylineArc2(edges), distance, options, within))
                {
                    var run = new List<GeoEdge2>(found.GetEdges());
                    Join(run, near);
                    runs.Add(run);
                }

                Meeting(runs, near);
                foreach (List<GeoEdge2> run in runs)
                {
                    if (Closes(run, near))
                    {
                        BeginCut(run, edges, distance, near);
                    }

                    results.Add(Curve(run));
                }
            }

            return results.ToArray();

            Curve3d Curve(List<GeoEdge2> run)
            {
                var curves = run.ConvertAll(edge =>
                    edge.IsArc ? (Path)Arc(edge) : Line(Up(edge.StartPoint), Up(edge.EndPoint))
                );
                return Curve3d.Wrap(curves.Count == 1 ? curves[0] : new ChainPath(curves));
            }

            // A piece of a given segment moved keeps that segment's parameters, as AutoCAD 2021's: the first of a polyline
            // (0, 0), (10, 0), (10, 10) offset by 1 to the left runs from 0 to 0.9. A line that fills a chamfer has its
            // nought in the middle and counts lengths.
            LinePath Line(Point3d from, Point3d to)
            {
                LinePath best = null;
                double off = double.PositiveInfinity;
                foreach (Path part in parts)
                {
                    if (part is not LinePath line || line.Vector.DotProduct(to - from) <= 0.0)
                    {
                        continue;
                    }

                    Vector3d shift = normal.CrossProduct(line.Vector.GetNormal()) * distance;
                    var moved = new LinePath(line.Origin + shift, line.Vector, 0.0, 1.0);
                    double a = moved.ParameterOf(from);
                    double b = moved.ParameterOf(to);
                    if (moved.Point(a).DistanceTo(from) > near || moved.Point(b).DistanceTo(to) > near)
                    {
                        continue;
                    }

                    // Of two segments on one line, the one whose own stretch the piece lies on.
                    double outside = Math.Abs((0.5 * (a + b)) - (0.5 * (line.Start + line.End)));
                    if (outside < off)
                    {
                        off = outside;
                        moved.Start = a;
                        moved.End = b;
                        best = moved;
                    }
                }

                if (best != null)
                {
                    return best;
                }

                double half = 0.5 * from.DistanceTo(to);
                return new LinePath(from + ((to - from) * 0.5), (to - from).GetNormal(), -half, half);
            }

            // An arc about the centre of one given, the same way round, is counted from that one's axis, as AutoCAD 2021's.
            ConicPath Arc(GeoEdge2 edge)
            {
                GeoArc2 flat = edge.ToArc();
                Point3d center = Up(flat.Center);
                double sweep = 4.0 * Math.Atan(Math.Abs(edge.Bulge));
                Vector3d about = edge.Bulge > 0.0 ? normal : -normal;
                Vector3d start = (Up(edge.StartPoint) - center).GetNormal();
                foreach (ConicPath arc in arcs)
                {
                    if (arc.Center.DistanceTo(center) <= near && arc.Normal.DotProduct(about) > 0.0)
                    {
                        double at = Math.Atan2(start.DotProduct(arc.Y), start.DotProduct(arc.X));
                        double from =
                            at + (Path.TwoPi * Math.Ceiling((arc.Start + arc.Phase - at - 1e-9) / Path.TwoPi));
                        return Conics.Arc(center, arc.Normal, arc.X, flat.Radius, from, from + sweep);
                    }
                }

                // A corner filled keeps the parameters of the whole arc about it, as AutoCAD 2021's: nought where it leaves
                // the piece before, also where the piece after has trimmed that away.
                foreach (Path part in parts)
                {
                    if (part is LinePath line && line.Point(line.End).DistanceTo(center) <= near)
                    {
                        Vector3d side = normal.CrossProduct(line.Vector.GetNormal()) * Math.Sign(distance);
                        double from = Math.Atan2(about.CrossProduct(side).DotProduct(start), side.DotProduct(start));
                        from += from < -1e-9 ? Path.TwoPi : 0.0;
                        from = Math.Max(from, 0.0);
                        return Conics.Arc(center, about, side, flat.Radius, from, from + sweep);
                    }
                }

                return Conics.Arc(center, about, start, flat.Radius, 0.0, sweep);
            }
        }

        private static bool Closes(List<GeoEdge2> run, double near) =>
            run.Count > 1 && run[^1].EndPoint.DistanceTo(run[0].StartPoint) <= near;

        // Pieces of which one ends where another starts are one curve, as AutoCAD 2021 gives the two halves of a chain that
        // crosses itself. A loop is whole already, also where another starts on it.
        private static void Meeting(List<List<GeoEdge2>> runs, double near)
        {
            for (int i = 0; i < runs.Count; i++)
            {
                for (int j = 0; j < runs.Count; j++)
                {
                    if (
                        j == i
                        || Closes(runs[i], near)
                        || Closes(runs[j], near)
                        || runs[i][^1].EndPoint.DistanceTo(runs[j][0].StartPoint) > near
                    )
                    {
                        continue;
                    }

                    runs[i].AddRange(runs[j]);
                    runs.RemoveAt(j);
                    i -= j < i ? 1 : 0;
                    j = -1;
                }
            }
        }

        // The pieces of a path: a composite curve's curves, a polyline's segments, else the path itself.
        private static void Flatten(Path path, List<Path> parts)
        {
            if (path is ChainPath chain)
            {
                foreach (Path part in chain.Parts)
                {
                    Flatten(part, parts);
                }
            }
            else if (path is SplinePath { Degree: 1, Weights: null, IsPeriodic: false } polyline)
            {
                List<double> at = polyline.Breaks();
                for (int i = 0; i + 1 < at.Count; i++)
                {
                    Point3d from = polyline.Point(at[i]);
                    parts.Add(new LinePath(from, polyline.Point(at[i + 1]) - from, 0.0, 1.0));
                }
            }
            else
            {
                parts.Add(path);
            }
        }

        // Two halves of one arc, or two runs of one line, are one piece again.
        private static void Join(List<GeoEdge2> run, double near)
        {
            for (int i = run.Count - 1; i > 0; i--)
            {
                GeoEdge2 a = run[i - 1];
                GeoEdge2 b = run[i];
                if (a.IsArc && b.IsArc && a.Bulge * b.Bulge > 0.0)
                {
                    GeoArc2 one = a.ToArc();
                    GeoArc2 two = b.ToArc();
                    double sweep = 4.0 * (Math.Atan(a.Bulge) + Math.Atan(b.Bulge));
                    if (one.Center.DistanceTo(two.Center) <= near && Math.Abs(sweep) < Path.TwoPi - 1e-9)
                    {
                        run[i - 1] = new GeoEdge2(a.StartPoint, b.EndPoint, Math.Tan(sweep / 4.0));
                        run.RemoveAt(i);
                    }
                }
            }
        }

        // Where a closed offset starts, as AutoCAD 2021's: with the first curve's piece, or with the last's where the corner
        // between the two was trimmed away.
        private static void Begin(List<GeoEdge2> run, List<GeoEdge2> given, double distance, double near)
        {
            int first = run.FindIndex(e => Beside(e, given[0], distance, near));
            if (first < 0)
            {
                return;
            }

            int before = (first + run.Count - 1) % run.Count;
            // The corner was trimmed where it turns to the side the offset goes to.
            bool inside = Cross(Way(given[^1], true), Way(given[0], false)) * distance > 0.0;
            int start = inside && Beside(run[before], given[^1], distance, near) ? before : first;
            List<GeoEdge2> head = run.GetRange(0, start);
            run.RemoveRange(0, start);
            run.AddRange(head);
        }

        // A loop cut out of a chain that is open begins, as AutoCAD 2021's, with the piece of the last segment it has; where
        // it comes to that piece over a filled corner from the segment before, with the piece of that one. Of a chain with
        // arcs, which was not measured, the loop begins with its last piece.
        private static void BeginCut(List<GeoEdge2> run, List<GeoEdge2> given, double distance, double near)
        {
            int count = run.Count;
            int start = count - 1;
            if (!given.Exists(edge => edge.IsArc))
            {
                List<int> on = run.ConvertAll(piece =>
                    given.FindLastIndex(edge => Beside(piece, edge, distance, near))
                );
                int last = -1;
                for (int i = 0; i < count; i++)
                {
                    if (on[i] >= 0 && (last < 0 || on[i] >= on[last]))
                    {
                        last = i;
                    }
                }

                if (last >= 0)
                {
                    int before = (last + count - 1) % count;
                    int further = (last + count - 2) % count;
                    start =
                        on[before] >= 0 ? last
                        : on[further] == on[last] - 1 ? further
                        : before;
                }
            }

            List<GeoEdge2> head = run.GetRange(0, start);
            run.RemoveRange(0, start);
            run.AddRange(head);
        }

        private static double Cross((double X, double Y) a, (double X, double Y) b) => (a.X * b.Y) - (a.Y * b.X);

        // The way an edge runs at its start or its end: its chord, turned by half the angle of its arc.
        private static (double X, double Y) Way(GeoEdge2 edge, bool end)
        {
            double x = edge.EndPoint.X - edge.StartPoint.X;
            double y = edge.EndPoint.Y - edge.StartPoint.Y;
            double turn = 2.0 * Math.Atan(edge.Bulge) * (end ? 1.0 : -1.0);
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);
            return ((x * cos) - (y * sin), (x * sin) + (y * cos));
        }

        // Whether a piece of an offset is that of a given edge: a segment as far to the left of its line, or an arc about its
        // centre.
        private static bool Beside(GeoEdge2 piece, GeoEdge2 edge, double distance, double near)
        {
            if (piece.IsArc != edge.IsArc)
            {
                return false;
            }

            if (edge.IsArc)
            {
                return piece.ToArc().Center.DistanceTo(edge.ToArc().Center) <= near;
            }

            double dx = edge.EndPoint.X - edge.StartPoint.X;
            double dy = edge.EndPoint.Y - edge.StartPoint.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            double Left(GeoPoint2 p) => ((dx * (p.Y - edge.StartPoint.Y)) - (dy * (p.X - edge.StartPoint.X))) / length;
            return Math.Abs(Left(piece.StartPoint) - distance) <= near
                && Math.Abs(Left(piece.EndPoint) - distance) <= near;
        }
    }
}
