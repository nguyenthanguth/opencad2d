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
    }
}
