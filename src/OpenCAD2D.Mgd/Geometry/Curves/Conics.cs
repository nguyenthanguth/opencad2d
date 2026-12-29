using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // How arcs and ellipses are made from what a tool gives, and what they share with planes.
    internal static class Conics
    {
        // The first axis AutoCAD gives a normal (the arbitrary axis algorithm).
        internal static Vector3d AxisOf(Vector3d normal)
        {
            Vector3d n = normal.GetNormal();
            Vector3d from = Math.Abs(n.X) < 1.0 / 64.0 && Math.Abs(n.Y) < 1.0 / 64.0 ? Vector3d.YAxis : Vector3d.ZAxis;
            return from.CrossProduct(n).GetNormal();
        }

        // As AutoCAD 2021: the reference vector is kept, and the normal made square to it.
        internal static ConicPath Arc(
            Point3d center,
            Vector3d normal,
            Vector3d reference,
            double radius,
            double start,
            double end
        )
        {
            Vector3d x = reference.GetNormal();
            Vector3d n = normal.GetNormal();
            n = (n - (x * n.DotProduct(x))).GetNormal();
            double r = Math.Abs(radius);
            return new ConicPath(center, x, n.CrossProduct(x), r, r, start, end) { Circular = true };
        }

        internal static ConicPath Ellipse(
            Point3d center,
            Vector3d major,
            Vector3d minor,
            double a,
            double b,
            double start,
            double end
        ) => new(center, major.GetNormal(), minor.GetNormal(), Math.Abs(a), Math.Abs(b), start, end);

        // The arc from the first point over the second to the third; its reference axis points at the first.
        internal static ConicPath Through(Point3d first, Point3d between, Point3d last)
        {
            Vector3d a = between - first;
            Vector3d b = last - first;
            Vector3d normal = a.CrossProduct(b);
            double square = normal.LengthSqrd;
            if (!(square > 1e-24 * a.LengthSqrd * b.LengthSqrd))
            {
                // Three points on a line: AutoCAD 2021 gives the half circle on (0, 0) to (1, 0), turning right.
                return Arc(new Point3d(0.5, 0.0, 0.0), -Vector3d.ZAxis, Vector3d.XAxis, 0.5, 0.0, Math.PI);
            }

            Vector3d toCenter =
                ((b.CrossProduct(normal) * a.LengthSqrd) - (a.CrossProduct(normal) * b.LengthSqrd)) / (2.0 * square);
            Point3d center = first + toCenter;
            Vector3d x = (first - center).GetNormal();
            Vector3d y = normal.GetNormal().CrossProduct(x);
            Vector3d to = last - center;
            double sweep = Math.Atan2(to.DotProduct(y), to.DotProduct(x));
            if (sweep <= 0.0)
            {
                sweep += Path.TwoPi;
            }

            double radius = first.DistanceTo(center);
            return new ConicPath(center, x, y, radius, radius, 0.0, sweep) { Circular = true };
        }

        // The points of an arc on a plane it does not lie in.
        internal static Point3d[] ThroughPlane(ConicPath arc, PlanarEntity plane, Tolerance tolerance)
        {
            Vector3d normal = arc.Normal;
            Vector3d other = plane.Normal;
            Vector3d along = normal.CrossProduct(other);
            if (!(along.Length > tolerance.EqualVector))
            {
                return null;
            }

            // The line the two planes meet in, from the point of it nearest the centre.
            Vector3d toward = normal.CrossProduct(along);
            double way = other.DotProduct(plane.PointOnPlane - arc.Center) / other.DotProduct(toward);
            var line = new LinePath(
                arc.Center + (toward * way),
                along.GetNormal(),
                double.NegativeInfinity,
                double.PositiveInfinity
            );
            Meet.Result meet = Meet.Of(line, arc, tolerance);
            var points = new List<Point3d>();
            foreach (Meet.Hit hit in meet.Hits)
            {
                if (plane is not BoundedPlane bounded || bounded.Holds2d(hit.Point, tolerance))
                {
                    points.Add(hit.Point);
                }
            }

            return points.Count == 0 ? null : points.ToArray();
        }

        // The point of an arc nearest a plane, and the plane's point under it.
        internal static Point3d[] NearPlane(ConicPath arc, PlanarEntity plane, Tolerance tolerance)
        {
            Point3d[] meet = ThroughPlane(arc, plane, tolerance);
            if (meet != null)
            {
                return new[] { meet[0], meet[0] };
            }

            Vector3d normal = plane.Normal;
            double turn = Math.Atan2(arc.B * arc.Y.DotProduct(normal), arc.A * arc.X.DotProduct(normal)) - arc.Phase;
            var at = new[] { arc.Start, arc.End, arc.Turn(turn), arc.Turn(turn + Math.PI) };
            Point3d best = arc.Point(arc.Start);
            double nearest = double.PositiveInfinity;
            foreach (double t in at)
            {
                Point3d point = arc.Point(t);
                double height = Math.Abs(normal.DotProduct(point - plane.PointOnPlane));
                if (t >= arc.Start && t <= arc.End && height < nearest)
                {
                    best = point;
                    nearest = height;
                }
            }

            return new[] { best, best - (normal * normal.DotProduct(best - plane.PointOnPlane)) };
        }

        // Where a line crosses an arc seen along a direction: the points of the arc.
        internal static Point3d[] Seen(ConicPath arc, LinePath line, Vector3d direction, Tolerance tolerance)
        {
            var onto = Matrix3d.Projection(new Plane(arc.Center, arc.Normal), direction);
            var flat = (LinePath)line.Clone();
            flat.Transform(onto);
            return LinearEntity3d.Points(Meet.Of(flat, arc, tolerance));
        }

        // An arc of a circle or an ellipse carried along onto a plane, at the parameters it had: an arc of an ellipse, of a
        // circle where the two radii come out alike, a segment where the arc is seen edge on. The axes are named as
        // AutoCAD 2021 names them.
        internal static Entity3d Seen(ConicPath arc, Matrix3d map, Tolerance tolerance)
        {
            Point3d center = arc.Center.TransformBy(map);
            Vector3d u = (arc.Center + (arc.X * arc.A)).TransformBy(map) - center;
            Vector3d v = (arc.Center + (arc.Y * arc.B)).TransformBy(map) - center;
            double size = Math.Max(u.Length, v.Length);
            if (size <= tolerance.EqualPoint)
            {
                return new Position3d(center);
            }

            if (u.CrossProduct(v).Length <= tolerance.EqualPoint * size)
            {
                // Edge on: from the furthest the arc reaches one way to the furthest the other.
                Vector3d way = (u.Length >= v.Length ? u : v).GetNormal();
                double a = u.DotProduct(way);
                double b = v.DotProduct(way);
                double far = Math.Sqrt((a * a) + (b * b));
                double peak = Math.Atan2(b, a) - arc.Phase;
                double At(double t) => (a * Math.Cos(t + arc.Phase)) + (b * Math.Sin(t + arc.Phase));
                bool Holds(double t) => t + (Path.TwoPi * Math.Ceiling((arc.Start - t) / Path.TwoPi)) <= arc.End;
                double high = Holds(peak) ? far : Math.Max(At(arc.Start), At(arc.End));
                double low = Holds(peak + Math.PI) ? -far : Math.Min(At(arc.Start), At(arc.End));
                return new LineSegment3d(center + (way * high), center + (way * low));
            }

            // The turn that makes the two radii square to each other; the first is the longer, and of two alike the second
            // tried.
            double twice = 2.0 * u.DotProduct(v);
            double apart = u.LengthSqrd - v.LengthSqrd;
            double turn =
                Math.Abs(twice) <= 1e-12 * size * size ? 0.0
                : Math.Abs(apart) <= 1e-12 * size * size ? Math.PI / 4.0
                : 0.5 * Math.Atan(twice / apart);
            Vector3d major = (u * Math.Cos(turn)) + (v * Math.Sin(turn));
            Vector3d minor = (v * Math.Cos(turn)) - (u * Math.Sin(turn));
            if (major.Length <= minor.Length * (1.0 + 1e-10))
            {
                turn += 0.5 * Math.PI;
                (major, minor) = (minor, -major);
            }

            double one = major.Length;
            double two = minor.Length;
            bool circle = Math.Abs(one - two) <= 1e-10 * one;
            return Curve3d.Wrap(
                new ConicPath(center, major / one, minor / two, one, circle ? one : two, arc.Start, arc.End)
                {
                    Circular = circle,
                    Phase = arc.Phase - turn,
                }
            );
        }
    }
}
