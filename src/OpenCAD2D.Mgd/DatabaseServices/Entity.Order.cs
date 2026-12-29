using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    // The order AutoCAD 2021 gives the points two entities meet at, which a tool reads as points[0]; measured over three of
    // each of lines, rays, xlines, arcs, circles, ellipses, both polylines and splines. What no rule was found for, an
    // ellipse with a circle, an arc or an ellipse and two splines, keeps the order of the library.
    public abstract partial class Entity
    {
        // One of the pieces an entity meets by: itself, or a segment of a polyline.
        private static List<DxfEntity> Pieces(DxfEntity entity) =>
            entity is DxfPolyline || entity is DxfPolyline2d
                ? entity.Explode().ToList()
                : new List<DxfEntity> { entity };

        // A polyline's points go by its segments, those of this one first; what two pieces meet at goes by Arranged.
        private static IReadOnlyList<GeoPoint3> InOrder(
            DxfEntity mine,
            DxfEntity theirs,
            IReadOnlyList<GeoPoint3> met,
            Intersect how
        )
        {
            if (met.Count < 2)
            {
                return met;
            }

            // An argument that is not extended is met as if the two were given the other way round.
            bool turned = how == Intersect.OnBothOperands || how == Intersect.ExtendThis;
            List<DxfEntity> first = Pieces(mine);
            List<DxfEntity> second = Pieces(theirs);

            if (first.Count == 0 || second.Count == 0)
            {
                return met;
            }

            var found = new List<GeoPoint3>(met.Count);

            foreach (
                IGrouping<(int First, int Second), GeoPoint3> pair in met.GroupBy(p =>
                        (PieceAt(first, p), PieceAt(second, p))
                    )
                    .OrderBy(g => g.Key.Item1)
                    .ThenBy(g => g.Key.Item2)
            )
            {
                found.AddRange(Arranged(first[pair.Key.First], second[pair.Key.Second], pair.ToList(), turned));
            }

            return found;
        }

        // The segment a point is on; for one on an extension, the end segment it is the nearer to going on from.
        private static int PieceAt(List<DxfEntity> pieces, GeoPoint3 point)
        {
            if (pieces.Count == 1)
            {
                return 0;
            }

            for (int i = 0; i < pieces.Count; i++)
            {
                if (Away(pieces[i], point, false) <= Tolerance.Global.EqualPoint)
                {
                    return i;
                }
            }

            double start = Away(pieces[0], point, true);
            double end = Away(pieces[pieces.Count - 1], point, true);
            return start <= end ? 0 : pieces.Count - 1;
        }

        private static double Away(DxfEntity piece, GeoPoint3 point, bool extended) =>
            piece is DxfCurve curve
                ? (At(curve.GetClosestPointTo(point, extended)) - At(point)).Length
                : double.MaxValue;

        private static List<GeoPoint3> Arranged(DxfEntity a, DxfEntity b, List<GeoPoint3> points, bool turned)
        {
            if (points.Count < 2)
            {
                return points;
            }

            if (Straight(a, out Point3d origin, out Vector3d direction))
            {
                return AlongLine(origin, direction, b, points);
            }

            if (Straight(b, out origin, out direction))
            {
                return AlongLine(origin, direction, a, points);
            }

            if (a is DxfSpline || b is DxfSpline)
            {
                DxfEntity other = a is DxfSpline ? b : a;

                // By the parameter of the spline against a line, by the angle round the conic against a conic.
                return other is DxfSpline ? points
                    : Conic(other, out Point3d center, out Vector3d normal)
                        ? points.OrderBy(p => Round(other, center, normal, p)).ToList()
                    : points;
            }

            return
                points.Count == 2
                && Round(a, out Point3d one, out double r1, out Vector3d up)
                && Round(b, out Point3d two, out double r2, out Vector3d over)
                ? turned
                    ? BySide(two, r2, over, one, r1, up, points)
                    : BySide(one, r1, up, two, r2, over, points)
                : points;
        }

        // Along the line, or against it where the conic's centre is on the left of the line in the conic's own plane.
        private static List<GeoPoint3> AlongLine(
            Point3d origin,
            Vector3d direction,
            DxfEntity other,
            List<GeoPoint3> points
        )
        {
            double Along(GeoPoint3 p) => (At(p) - origin).DotProduct(direction);

            if (other is DxfSpline spline)
            {
                return points.OrderBy(p => spline.GetParameterAtPoint(spline.GetClosestPointTo(p, false))).ToList();
            }

            if (!Conic(other, out Point3d center, out Vector3d normal))
            {
                return points;
            }

            double side = direction.CrossProduct(center - origin).DotProduct(normal);

            // A line through the centre goes against it for a conic whose normal is up, along it for one turned over.
            bool against =
                Math.Abs(side) > Tolerance.Global.EqualPoint ? side > 0.0 : Upward(normal).DotProduct(normal) > 0.0;
            return against ? points.OrderByDescending(Along).ToList() : points.OrderBy(Along).ToList();
        }

        // Two circles or arcs: the first point left of the way from a's centre to b's where a's circle reaches beyond b's
        // centre (r1² > d² + r2²), the other way round again for a b turned over.
        private static List<GeoPoint3> BySide(
            Point3d one,
            double r1,
            Vector3d up,
            Point3d two,
            double r2,
            Vector3d over,
            List<GeoPoint3> points
        )
        {
            Vector3d normal = Upward(up);
            Vector3d axis = two - one;
            bool left = r1 * r1 > axis.DotProduct(axis) + (r2 * r2);
            left ^= over.DotProduct(normal) < 0.0;
            bool firstIsLeft = axis.CrossProduct(At(points[0]) - one).DotProduct(normal) > 0.0;

            return firstIsLeft == left ? points : new List<GeoPoint3> { points[1], points[0] };
        }

        // The normal or its opposite, whichever looks up: the sense a plane is read in.
        private static Vector3d Upward(Vector3d normal) =>
            normal.Z > 0.0 || (normal.Z == 0.0 && (normal.Y > 0.0 || (normal.Y == 0.0 && normal.X > 0.0)))
                ? normal
                : -normal;

        private static bool Straight(DxfEntity entity, out Point3d origin, out Vector3d direction)
        {
            switch (entity)
            {
                case DxfLine line:
                    origin = At(line.StartPoint);
                    direction = At(line.EndPoint) - origin;
                    direction = direction.Length > 0.0 ? direction.GetNormal() : direction;
                    return true;
                case DxfRay ray:
                    origin = At(ray.BasePoint);
                    direction = Wrapping.From(ray.UnitDir);
                    return true;
                case DxfXline xline:
                    origin = At(xline.BasePoint);
                    direction = Wrapping.From(xline.UnitDir);
                    return true;
                default:
                    origin = default;
                    direction = default;
                    return false;
            }
        }

        private static bool Conic(DxfEntity entity, out Point3d center, out Vector3d normal)
        {
            if (Round(entity, out center, out _, out normal))
            {
                return true;
            }

            if (entity is DxfEllipse ellipse)
            {
                center = At(ellipse.Center);
                normal = Wrapping.From(ellipse.Normal).GetNormal();
                return true;
            }

            return false;
        }

        private static bool Round(DxfEntity entity, out Point3d center, out double radius, out Vector3d normal)
        {
            switch (entity)
            {
                case DxfArc arc:
                    center = At(arc.Center);
                    radius = arc.Radius;
                    normal = Wrapping.From(arc.Normal).GetNormal();
                    return true;
                case DxfCircle circle:
                    center = At(circle.Center);
                    radius = circle.Radius;
                    normal = Wrapping.From(circle.Normal).GetNormal();
                    return true;
                default:
                    center = default;
                    radius = 0.0;
                    normal = default;
                    return false;
            }
        }

        // The angle of a point round a conic, from where it starts: a circle's X axis, an arc's start, an ellipse's major axis.
        private static double Round(DxfEntity conic, Point3d center, Vector3d normal, GeoPoint3 point)
        {
            Vector3d to = At(point) - center;
            double angle;

            if (conic is DxfEllipse ellipse)
            {
                Vector3d major = Wrapping.From(ellipse.MajorAxis);
                Vector3d minor = Wrapping.From(ellipse.MinorAxis);
                angle = Math.Atan2(
                    to.DotProduct(minor) / minor.DotProduct(minor),
                    to.DotProduct(major) / major.DotProduct(major)
                );
            }
            else
            {
                (Vector3d x, Vector3d y, _) = Axes(Wrapping.To(normal));
                angle = Math.Atan2(to.DotProduct(y), to.DotProduct(x)) - (conic is DxfArc arc ? arc.StartAngle : 0.0);
            }

            angle %= 2.0 * Math.PI;
            return angle < 0.0 ? angle + (2.0 * Math.PI) : angle;
        }
    }
}
