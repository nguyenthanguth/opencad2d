using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>A line, a ray or a segment of the plane, as AutoCAD's <c>LinearEntity2d</c>.</summary>
    public abstract class LinearEntity2d : Curve2d
    {
        private protected LinearEntity2d(LinearEntity3d space)
            : base(space) { }

        private LinearEntity3d Straight => (LinearEntity3d)Space;

        /// <summary>Gets the direction, of length 1.</summary>
        public Vector2d Direction => Down(Straight.Direction);

        /// <summary>Gets the point at parameter nought.</summary>
        public Point2d PointOnLine => Down(Straight.PointOnLine);

        /// <summary>The line this lies on.</summary>
        /// <returns>A new line.</returns>
        public Line2d GetLine()
        {
            var path = (LinePath)Path;
            return new Line2d(Down(path.Origin), Down(path.Vector));
        }

        /// <summary>The line square to this one through a point.</summary>
        /// <param name="point">The point.</param>
        /// <returns>A new line, running to the left of this one.</returns>
        public Line2d GetPerpendicularLine(Point2d point)
        {
            Vector2d way = Direction;
            return new Line2d(point, new Vector2d(-way.Y, way.X));
        }

        /// <summary>Where two straight curves cross or touch.</summary>
        /// <param name="line">The other.</param>
        /// <returns>One point; null where they do not meet or run along each other for a length.</returns>
        public Point2d[] IntersectWith(LinearEntity2d line) => IntersectWith(line, Tolerance.Global);

        /// <summary>Where two straight curves cross or touch.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One point, or null.</returns>
        public Point2d[] IntersectWith(LinearEntity2d line, Tolerance tolerance) =>
            Down(Straight.IntersectWith(line.Straight, tolerance));

        /// <summary>Whether the two run one way or opposite ways.</summary>
        /// <param name="line">The other.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(LinearEntity2d line) => IsParallelTo(line, Tolerance.Global);

        /// <summary>Whether the two run one way or opposite ways.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(LinearEntity2d line, Tolerance tolerance) =>
            Straight.IsParallelTo(line.Straight, tolerance);

        /// <summary>Whether the two stand square.</summary>
        /// <param name="line">The other.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(LinearEntity2d line) => IsPerpendicularTo(line, Tolerance.Global);

        /// <summary>Whether the two stand square.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(LinearEntity2d line, Tolerance tolerance) =>
            Straight.IsPerpendicularTo(line.Straight, tolerance);

        /// <summary>Whether the two lie on one line.</summary>
        /// <param name="line">The other.</param>
        /// <returns>True where they do.</returns>
        public bool IsColinearTo(LinearEntity2d line) => IsColinearTo(line, Tolerance.Global);

        /// <summary>Whether the two lie on one line.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsColinearTo(LinearEntity2d line, Tolerance tolerance) =>
            Straight.IsColinearTo(line.Straight, tolerance);

        /// <summary>The part two straight curves share.</summary>
        /// <param name="line">The other.</param>
        /// <returns>A new curve, or null; see <see cref="LinearEntity3d.Overlap(LinearEntity3d, Tolerance)"/>.</returns>
        public LinearEntity2d Overlap(LinearEntity2d line) => Overlap(line, Tolerance.Global);

        /// <summary>The part two straight curves share.</summary>
        /// <param name="line">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new curve, or null.</returns>
        public LinearEntity2d Overlap(LinearEntity2d line, Tolerance tolerance)
        {
            LinearEntity3d shared = Straight.Overlap(line.Straight, tolerance);
            return shared == null ? null : (LinearEntity2d)Wrap(shared);
        }

        internal static Point2d[] Down(Point3d[] points)
        {
            if (points == null)
            {
                return null;
            }

            var flat = new Point2d[points.Length];
            for (int i = 0; i < flat.Length; i++)
            {
                flat[i] = new Point2d(points[i].X, points[i].Y);
            }

            return flat;
        }

        private protected void Put(Point2d origin, Vector2d vector)
        {
            var path = (LinePath)Path;
            path.Origin = Up(origin);
            path.Vector = Up(vector);
        }
    }

    /// <summary>A line without ends, as AutoCAD's <c>Line2d</c>.</summary>
    public sealed class Line2d : LinearEntity2d
    {
        /// <summary>Makes the X axis.</summary>
        public Line2d()
            : this(Point2d.Origin, Vector2d.XAxis) { }

        /// <summary>Makes the line through a point along a vector.</summary>
        /// <param name="point">The point.</param>
        /// <param name="vector">The vector.</param>
        public Line2d(Point2d point, Vector2d vector)
            : base(new Line3d(Up(point), Up(vector))) { }

        /// <summary>Makes the line through two points.</summary>
        /// <param name="point1">The first.</param>
        /// <param name="point2">The second.</param>
        public Line2d(Point2d point1, Point2d point2)
            : this(point1, point2 - point1) { }

        /// <summary>Changes it to the line through a point along a vector.</summary>
        /// <param name="point">The point.</param>
        /// <param name="vector">The vector.</param>
        public void Set(Point2d point, Vector2d vector) => Put(point, vector);

        /// <summary>Changes it to the line through two points.</summary>
        /// <param name="point1">The first.</param>
        /// <param name="point2">The second.</param>
        public void Set(Point2d point1, Point2d point2) => Put(point1, point2 - point1);
    }

    /// <summary>A ray of the plane, as AutoCAD's <c>Ray2d</c>.</summary>
    public sealed class Ray2d : LinearEntity2d
    {
        /// <summary>Makes the ray from the origin along X.</summary>
        public Ray2d()
            : this(Point2d.Origin, Vector2d.XAxis) { }

        /// <summary>Makes the ray from a point along a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">The vector.</param>
        public Ray2d(Point2d point, Vector2d vector)
            : base(new Ray3d(Up(point), Up(vector))) { }

        /// <summary>Makes the ray from a point through another.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The point at parameter 1.</param>
        public Ray2d(Point2d point1, Point2d point2)
            : this(point1, point2 - point1) { }

        /// <summary>Changes it to the ray from a point along a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">The vector.</param>
        public void Set(Point2d point, Vector2d vector) => Put(point, vector);

        /// <summary>Changes it to the ray from a point through another.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The other point.</param>
        public void Set(Point2d point1, Point2d point2) => Put(point1, point2 - point1);
    }

    /// <summary>A segment of the plane, as AutoCAD's <c>LineSegment2d</c>.</summary>
    public sealed class LineSegment2d : LinearEntity2d
    {
        /// <summary>Makes the segment from the origin to (1, 0).</summary>
        public LineSegment2d()
            : this(Point2d.Origin, Vector2d.XAxis) { }

        /// <summary>Makes a segment from a point, as long as a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">From the start to the end.</param>
        public LineSegment2d(Point2d point, Vector2d vector)
            : base(new LineSegment3d(Up(point), Up(vector))) { }

        /// <summary>Makes a segment between two points.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The end.</param>
        public LineSegment2d(Point2d point1, Point2d point2)
            : this(point1, point2 - point1) { }

        private LineSegment3d Segment => (LineSegment3d)Space;

        /// <summary>Gets the length.</summary>
        public double Length => Segment.Length;

        /// <summary>Gets the point halfway.</summary>
        public Point2d MidPoint => Down(Segment.MidPoint);

        /// <summary>The point a part of the way from the start to the end.</summary>
        /// <param name="blendCoefficient">0 gives the start, 1 the end.</param>
        /// <returns>The point.</returns>
        public Point2d BaryComb(double blendCoefficient) => Down(Segment.BaryComb(blendCoefficient));

        /// <summary>The line square to the segment through its middle.</summary>
        /// <returns>A new line.</returns>
        public Line2d GetBisector() => GetPerpendicularLine(MidPoint);

        /// <summary>The length between two parameters.</summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <returns>Drawing units.</returns>
        public double GetSegmentLength(double fromParameter, double toParameter) =>
            GetLength(fromParameter, toParameter);

        /// <summary>The length between two parameters.</summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <param name="tolerance">Not used.</param>
        /// <returns>Drawing units.</returns>
        public double GetSegmentLength(double fromParameter, double toParameter, Tolerance tolerance) =>
            GetLength(fromParameter, toParameter, tolerance);

        /// <summary>Changes it to the segment from a point as long as a vector.</summary>
        /// <param name="point">The start.</param>
        /// <param name="vector">The vector.</param>
        public void Set(Point2d point, Vector2d vector) => Segment.Set(Up(point), Up(vector));

        /// <summary>Changes it to the segment between two points.</summary>
        /// <param name="point1">The start.</param>
        /// <param name="point2">The end.</param>
        public void Set(Point2d point1, Point2d point2) => Set(point1, point2 - point1);

        /// <summary>Makes it the segment from a point to where it touches a curve.</summary>
        /// <param name="curve">A curve that bends.</param>
        /// <param name="point">Where it starts.</param>
        /// <param name="parameter">Near which parameter of the curve it shall touch.</param>
        /// <exception cref="InvalidOperationException">No segment touches it.</exception>
        public void Set(Curve2d curve, Point2d point, double parameter)
        {
            (Point3d from, Point3d to) = Touching.FromPoint(curve.Space, Up(point), parameter);
            Set(Down(from), Down(to));
        }

        /// <summary>Makes it the segment that touches two curves, from the first to the second.</summary>
        /// <param name="curve1">A curve that bends.</param>
        /// <param name="curve2">Another.</param>
        /// <param name="parameter1">Near which parameter of the first it shall touch.</param>
        /// <param name="parameter2">Near which parameter of the second.</param>
        /// <exception cref="InvalidOperationException">No segment touches both.</exception>
        public void Set(Curve2d curve1, Curve2d curve2, double parameter1, double parameter2)
        {
            (Point3d from, Point3d to) = Touching.Between(curve1.Space, curve2.Space, parameter1, parameter2);
            Set(Down(from), Down(to));
        }
    }
}
