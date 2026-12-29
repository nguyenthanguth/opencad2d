using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>A line, a ray or a segment of space, as AutoCAD's <c>LinearEntity3d</c>.</summary>
    public abstract class LinearEntity3d : Curve3d
    {
        private protected LinearEntity3d(Point3d origin, Vector3d vector, double start, double end)
            : base(new LinePath(origin, vector, start, end)) { }

        private LinePath Straight => (LinePath)Path;

        /// <summary>Gets the direction, of length 1; nought where the curve has none.</summary>
        public Vector3d Direction => Straight.Vector.GetNormal();

        /// <summary>Gets the point at parameter nought.</summary>
        public Point3d PointOnLine => Straight.Origin;

        /// <summary>The line this lies on.</summary>
        /// <returns>A new line.</returns>
        public Line3d GetLine() => new(Straight.Origin, Straight.Vector);

        /// <summary>The plane square to this one through a point.</summary>
        /// <param name="intersectionPoint">The point.</param>
        /// <returns>A new plane.</returns>
        public Plane GetPerpendicularPlane(Point3d intersectionPoint) => new(intersectionPoint, Direction);

        /// <summary>Where two straight curves cross or touch, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The other.</param>
        /// <returns>One point; null where they do not meet or run along each other for a length.</returns>
        public Point3d[] IntersectWith(LinearEntity3d line) => IntersectWith(line, Tolerance.Global);

        /// <summary>Where two straight curves cross or touch.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One point; null where they do not meet or run along each other for a length.</returns>
        public Point3d[] IntersectWith(LinearEntity3d line, Tolerance tolerance) =>
            Meet.Points((LinePath)Path, (LinePath)line.Path, tolerance);

        /// <summary>Where it goes through a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane, bounded or not.</param>
        /// <returns>One point; null where it does not, or lies in the plane.</returns>
        public Point3d[] IntersectWith(PlanarEntity plane) => IntersectWith(plane, Tolerance.Global);

        /// <summary>Where it goes through a plane.</summary>
        /// <param name="plane">The plane, bounded or not.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One point; null where it does not, or lies in the plane.</returns>
        public Point3d[] IntersectWith(PlanarEntity plane, Tolerance tolerance) => plane.IntersectWith(this, tolerance);

        /// <summary>Where this crosses another seen along a direction, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The other.</param>
        /// <param name="projectionDirection">The direction of view.</param>
        /// <returns>The point of this one and the point of the other; null where they do not cross.</returns>
        public Point3d[] ProjectedIntersectWith(LinearEntity3d line, Vector3d projectionDirection) =>
            ProjectedIntersectWith(line, projectionDirection, Tolerance.Global);

        /// <summary>Where this crosses another seen along a direction.</summary>
        /// <param name="line">The other.</param>
        /// <param name="projectionDirection">The direction of view.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The point of this one and the point of the other; null where they do not cross.</returns>
        public Point3d[] ProjectedIntersectWith(LinearEntity3d line, Vector3d projectionDirection, Tolerance tolerance)
        {
            var square = new Plane(Point3d.Origin, projectionDirection);
            var one = (LinePath)Path.Clone();
            var two = (LinePath)line.Path.Clone();
            one.Transform(Matrix3d.Projection(square, projectionDirection));
            two.Transform(Matrix3d.Projection(square, projectionDirection));
            Meet.Result meet = Meet.Of(one, two, tolerance);
            return meet.Hits.Count == 0 ? null : new[] { Path.Point(meet.Hits[0].A), line.Path.Point(meet.Hits[0].B) };
        }

        /// <summary>Whether the two run one way or opposite ways, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The other.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(LinearEntity3d line) => IsParallelTo(line, Tolerance.Global);

        /// <summary>Whether the two run one way or opposite ways.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(LinearEntity3d line, Tolerance tolerance) =>
            Direction.IsParallelTo(line.Direction, tolerance);

        /// <summary>Whether the two stand square, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The other.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(LinearEntity3d line) => IsPerpendicularTo(line, Tolerance.Global);

        /// <summary>Whether the two stand square.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(LinearEntity3d line, Tolerance tolerance) =>
            Direction.IsPerpendicularTo(line.Direction, tolerance);

        /// <summary>Whether the two lie on one line, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The other.</param>
        /// <returns>True where they do, whether they share a point or not.</returns>
        public bool IsColinearTo(LinearEntity3d line) => IsColinearTo(line, Tolerance.Global);

        /// <summary>Whether the two lie on one line.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsColinearTo(LinearEntity3d line, Tolerance tolerance) =>
            IsParallelTo(line, tolerance)
            && (line.PointOnLine - PointOnLine).CrossProduct(Direction).Length <= tolerance.EqualPoint;

        /// <summary>Whether it runs beside or in a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>True where it does.</returns>
        public bool IsParallelTo(PlanarEntity plane) => IsParallelTo(plane, Tolerance.Global);

        /// <summary>Whether it runs beside or in a plane.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsParallelTo(PlanarEntity plane, Tolerance tolerance) => plane.IsParallelTo(this, tolerance);

        /// <summary>Whether it stands square to a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>True where it does.</returns>
        public bool IsPerpendicularTo(PlanarEntity plane) => IsPerpendicularTo(plane, Tolerance.Global);

        /// <summary>Whether it stands square to a plane.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsPerpendicularTo(PlanarEntity plane, Tolerance tolerance) =>
            plane.IsPerpendicularTo(this, tolerance);

        /// <summary>Whether the whole of it lies in a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>True where it does.</returns>
        public bool IsOn(Plane plane) => IsOn(plane, Tolerance.Global);

        /// <summary>Whether the whole of it lies in a plane.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsOn(Plane plane, Tolerance tolerance) =>
            IsParallelTo(plane, tolerance) && Math.Abs(plane.GetSignedDistanceTo(PointOnLine)) <= tolerance.EqualPoint;

        /// <summary>The part two straight curves share, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The other.</param>
        /// <returns>See the other overload.</returns>
        public LinearEntity3d Overlap(LinearEntity3d line) => Overlap(line, Tolerance.Global);

        /// <summary>
        /// The part two straight curves share, running this one's way; null where they share no length. As AutoCAD 2021:
        /// a line gives itself, a ray gives itself against a line and against a ray that runs the other way.
        /// </summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new curve, or null.</returns>
        public LinearEntity3d Overlap(LinearEntity3d line, Tolerance tolerance)
        {
            LinePath mine = Straight;
            Meet.Result meet = Meet.Of(mine, line.Path, tolerance);
            if (meet.Overlaps.Count == 0)
            {
                return null;
            }

            bool endless = !double.IsFinite(mine.End);
            if (
                endless
                && (!double.IsFinite(mine.Start) || line is Line3d || (line is Ray3d && !meet.Overlaps[0].SameWay))
            )
            {
                return (LinearEntity3d)Clone();
            }

            Interval shared = meet.Overlaps[0].A;
            return shared.IsBounded
                ? new LineSegment3d(mine.Point(shared.LowerBound), mine.Point(shared.UpperBound))
                : new Ray3d(mine.Point(shared.LowerBound), mine.Vector.GetNormal());
        }

        internal static Point3d[] Points(Meet.Result meet) =>
            meet.Hits.Count == 0 ? null : meet.Hits.ConvertAll(h => h.Point).ToArray();

        private protected void Put(Point3d origin, Vector3d vector)
        {
            LinePath path = Straight;
            path.Origin = origin;
            path.Vector = vector;
        }
    }

    /// <summary>A line without ends, as AutoCAD's <c>Line3d</c>.</summary>
    public sealed class Line3d : LinearEntity3d
    {
        /// <summary>Makes the X axis.</summary>
        public Line3d()
            : this(Point3d.Origin, Vector3d.XAxis) { }

        /// <summary>Makes the line through a point along a vector, which the parameter counts.</summary>
        /// <param name="point">The point.</param>
        /// <param name="vector">The vector.</param>
        public Line3d(Point3d point, Vector3d vector)
            : base(point, vector, double.NegativeInfinity, double.PositiveInfinity) { }

        /// <summary>Makes the line through two points: parameter 0 at the first, 1 at the second.</summary>
        /// <param name="point1">The first.</param>
        /// <param name="point2">The second.</param>
        public Line3d(Point3d point1, Point3d point2)
            : this(point1, point2 - point1) { }

        /// <summary>Changes it to the line through a point along a vector.</summary>
        /// <param name="point">The point.</param>
        /// <param name="vector">The vector.</param>
        public void Set(Point3d point, Vector3d vector) => Put(point, vector);

        /// <summary>Changes it to the line through two points.</summary>
        /// <param name="point1">The first.</param>
        /// <param name="point2">The second.</param>
        public void Set(Point3d point1, Point3d point2) => Put(point1, point2 - point1);
    }

    /// <summary>A ray: a start and a direction, as AutoCAD's <c>Ray3d</c>.</summary>
    public sealed class Ray3d : LinearEntity3d
    {
        /// <summary>Makes the ray from the origin along X.</summary>
        public Ray3d()
            : this(Point3d.Origin, Vector3d.XAxis) { }

        /// <summary>Makes the ray from a point along a vector, which the parameter counts.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">The vector.</param>
        public Ray3d(Point3d point, Vector3d vector)
            : base(point, vector, 0.0, double.PositiveInfinity) { }

        /// <summary>Makes the ray from a point through another.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The point at parameter 1.</param>
        public Ray3d(Point3d point1, Point3d point2)
            : this(point1, point2 - point1) { }

        /// <summary>Changes it to the ray from a point along a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">The vector.</param>
        public void Set(Point3d point, Vector3d vector) => Put(point, vector);

        /// <summary>Changes it to the ray from a point through another.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The other point.</param>
        public void Set(Point3d point1, Point3d point2) => Put(point1, point2 - point1);
    }

    /// <summary>A segment, as AutoCAD's <c>LineSegment3d</c>: parameter 0 at its start, 1 at its end.</summary>
    public sealed class LineSegment3d : LinearEntity3d
    {
        /// <summary>Makes the segment from the origin to (1, 0, 0).</summary>
        public LineSegment3d()
            : this(Point3d.Origin, Vector3d.XAxis) { }

        /// <summary>Makes a segment from a point, as long as a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">From the start to the end.</param>
        public LineSegment3d(Point3d point, Vector3d vector)
            : base(point, vector, 0.0, 1.0) { }

        /// <summary>Makes a segment between two points.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The end.</param>
        public LineSegment3d(Point3d point1, Point3d point2)
            : this(point1, point2 - point1) { }

        // A segment of a line, with the parameters it has there: a piece of a trimmed offset runs from 0 to 0.9.
        internal LineSegment3d(LinePath line)
            : base(line.Origin, line.Vector, line.Start, line.End) { }

        /// <summary>Gets the length.</summary>
        public double Length => Path.Length(Path.Start, Path.End);

        /// <summary>Gets the point halfway.</summary>
        public Point3d MidPoint => Path.Point(0.5 * (Path.Start + Path.End));

        /// <summary>The point a part of the way from the start to the end.</summary>
        /// <param name="blendCoefficient">0 gives the start, 1 the end.</param>
        /// <returns>The point.</returns>
        public Point3d BaryComb(double blendCoefficient) =>
            Path.Point(Path.Start + ((Path.End - Path.Start) * blendCoefficient));

        /// <summary>The plane square to the segment through its middle.</summary>
        /// <returns>A new plane.</returns>
        public Plane GetBisector() => new(MidPoint, Direction);

        /// <summary>Changes it to the segment from a point as long as a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">The vector.</param>
        public void Set(Point3d point, Vector3d vector)
        {
            Put(point, vector);
            Path.Start = 0.0;
            Path.End = 1.0;
        }

        /// <summary>Changes it to the segment between two points.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The end.</param>
        public void Set(Point3d point1, Point3d point2) => Set(point1, point2 - point1);

        /// <summary>
        /// Makes it the segment from a point to where it touches a curve: from (10, 0) to the circle of radius 5 about the
        /// origin, to (2.5, 4.330) for a parameter of 1.
        /// </summary>
        /// <param name="curve">A curve that bends, in one plane with the point.</param>
        /// <param name="point">Where it starts; on the curve, the segment has no length.</param>
        /// <param name="parameter">Near which parameter of the curve it shall touch, where it can at several.</param>
        /// <exception cref="InvalidOperationException">No segment touches it: a straight curve, or a point inside.</exception>
        public void Set(Curve3d curve, Point3d point, double parameter)
        {
            (Point3d from, Point3d to) = Touching.FromPoint(curve, point, parameter);
            Set(from, to);
        }

        /// <summary>Makes it the segment that touches two curves, from the first to the second.</summary>
        /// <param name="curve1">A curve that bends.</param>
        /// <param name="curve2">Another, in one plane with it.</param>
        /// <param name="parameter1">Near which parameter of the first it shall touch.</param>
        /// <param name="parameter2">Near which parameter of the second.</param>
        /// <exception cref="InvalidOperationException">No segment touches both: a straight curve, or one inside the other.</exception>
        public void Set(Curve3d curve1, Curve3d curve2, double parameter1, double parameter2)
        {
            (Point3d from, Point3d to) = Touching.Between(curve1, curve2, parameter1, parameter2);
            Set(from, to);
        }
    }
}
