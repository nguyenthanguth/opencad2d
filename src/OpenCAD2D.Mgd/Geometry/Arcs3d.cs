using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// An arc or a whole circle in space, as AutoCAD's <c>CircularArc3d</c>. The parameter is the angle in radians from
    /// <see cref="ReferenceVector"/>, turning left about <see cref="Normal"/>.
    /// </summary>
    public sealed class CircularArc3d : Curve3d
    {
        /// <summary>Makes the circle of radius 1 at the origin, flat.</summary>
        public CircularArc3d()
            : this(Point3d.Origin, Vector3d.ZAxis, 1.0) { }

        /// <summary>Makes a whole circle; its reference axis is the one of its normal, as AutoCAD chooses it.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal.</param>
        /// <param name="radius">The radius; its size is taken.</param>
        public CircularArc3d(Point3d center, Vector3d normal, double radius)
            : this(center, normal, Conics.AxisOf(normal), radius, 0.0, Path.TwoPi) { }

        /// <summary>Makes an arc.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal; its part square to the reference vector is taken.</param>
        /// <param name="referenceVector">Where the angles count from.</param>
        /// <param name="radius">The radius; its size is taken.</param>
        /// <param name="startAngle">Radians.</param>
        /// <param name="endAngle">Radians; less than the start it is taken round until it is more.</param>
        public CircularArc3d(
            Point3d center,
            Vector3d normal,
            Vector3d referenceVector,
            double radius,
            double startAngle,
            double endAngle
        )
            : base(Conics.Arc(center, normal, referenceVector, radius, startAngle, endAngle)) { }

        /// <summary>Makes the arc through three points, from the first to the last.</summary>
        /// <param name="startPoint">The start.</param>
        /// <param name="pointOnArc">A point between.</param>
        /// <param name="endPoint">The end.</param>
        public CircularArc3d(Point3d startPoint, Point3d pointOnArc, Point3d endPoint)
            : base(Conics.Through(startPoint, pointOnArc, endPoint)) { }

        internal CircularArc3d(ConicPath path)
            : base(path) { }

        private ConicPath Round => (ConicPath)Path;

        /// <summary>Gets or sets the centre.</summary>
        public Point3d Center
        {
            get => Round.Center;
            set => Round.Center = value;
        }

        /// <summary>Gets or sets the radius.</summary>
        public double Radius
        {
            get => Round.A;
            set => Round.A = Round.B = Math.Abs(value);
        }

        /// <summary>Gets the normal, of length 1.</summary>
        public Vector3d Normal => Round.Normal;

        /// <summary>Gets the direction of angle nought, of length 1.</summary>
        public Vector3d ReferenceVector => Round.X;

        /// <summary>Gets the angle of the start, in radians.</summary>
        public double StartAngle => Round.Start + Round.Phase;

        /// <summary>Gets the angle of the end, in radians: more than the start.</summary>
        public double EndAngle => Round.End + Round.Phase;

        /// <summary>Changes the two angles.</summary>
        /// <param name="startAngle">Radians.</param>
        /// <param name="endAngle">Radians.</param>
        public void SetAngles(double startAngle, double endAngle) => Round.SetAngles(startAngle, endAngle);

        /// <summary>Changes the normal and the reference vector.</summary>
        /// <param name="normal">The normal.</param>
        /// <param name="referenceVector">The reference vector.</param>
        public void SetAxes(Vector3d normal, Vector3d referenceVector)
        {
            ConicPath path = Round;
            ConicPath turned = Conics.Arc(path.Center, normal, referenceVector, path.A, 0.0, 0.0);
            path.X = turned.X;
            path.Y = turned.Y;
        }

        /// <summary>Changes it to a whole circle.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal.</param>
        /// <param name="radius">The radius.</param>
        public void Set(Point3d center, Vector3d normal, double radius) =>
            Put(Conics.Arc(center, normal, Conics.AxisOf(normal), radius, 0.0, Path.TwoPi));

        /// <summary>Changes it to an arc.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="normal">The normal.</param>
        /// <param name="referenceVector">Where the angles count from.</param>
        /// <param name="radius">The radius.</param>
        /// <param name="startAngle">Radians.</param>
        /// <param name="endAngle">Radians.</param>
        public void Set(
            Point3d center,
            Vector3d normal,
            Vector3d referenceVector,
            double radius,
            double startAngle,
            double endAngle
        ) => Put(Conics.Arc(center, normal, referenceVector, radius, startAngle, endAngle));

        /// <summary>Changes it to the arc through three points.</summary>
        /// <param name="startPoint">The start.</param>
        /// <param name="pointOnArc">A point between.</param>
        /// <param name="endPoint">The end.</param>
        public void Set(Point3d startPoint, Point3d pointOnArc, Point3d endPoint) =>
            Put(Conics.Through(startPoint, pointOnArc, endPoint));

        /// <summary>
        /// Makes it the arc of a radius that touches two curves, a fillet: it runs from the first to the second the short
        /// way. The segments from (0, 0) to (10, 0) and to (0, 10) with radius 2 give the arc about (2, 2) from (2, 0) to
        /// (0, 2).
        /// </summary>
        /// <param name="curve1">A curve with a start or an end; an endless line is refused, as AutoCAD refuses it.</param>
        /// <param name="curve2">Another, in one plane with it.</param>
        /// <param name="radius">The radius; its sign does not count.</param>
        /// <param name="param1">Near which parameter of the first it shall touch, where it can at several.</param>
        /// <param name="param2">Near which parameter of the second.</param>
        /// <exception cref="InvalidOperationException">No arc of that radius touches both on the curves.</exception>
        public void Set(Curve3d curve1, Curve3d curve2, double radius, double param1, double param2) =>
            Put(Touching.Fillet(curve1, curve2, radius, param1, param2));

        /// <summary>Makes it the whole circle that touches three curves.</summary>
        /// <param name="curve1">A curve with a start or an end.</param>
        /// <param name="curve2">A second, in one plane with it.</param>
        /// <param name="curve3">A third.</param>
        /// <param name="param1">Near which parameter of the first it shall touch.</param>
        /// <param name="param2">Near which parameter of the second.</param>
        /// <param name="param3">Near which parameter of the third.</param>
        /// <exception cref="InvalidOperationException">No circle touches all three on the curves.</exception>
        public void Set(Curve3d curve1, Curve3d curve2, Curve3d curve3, double param1, double param2, double param3) =>
            Put(Touching.Circle(curve1, curve2, curve3, param1, param2, param3));

        /// <summary>The plane of the arc.</summary>
        /// <returns>A new plane.</returns>
        public Plane GetPlane() => new(Center, Normal);

        /// <summary>The line through a point square to the radius to it, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="pointValue">A point of the circle.</param>
        /// <returns>A new line.</returns>
        public Line3d GetTangent(Point3d pointValue) => GetTangent(pointValue, Tolerance.Global);

        /// <summary>The line through a point square to the radius to it, running against the arc's turn.</summary>
        /// <param name="pointValue">A point of the circle.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new line.</returns>
        public Line3d GetTangent(Point3d pointValue, Tolerance tolerance) =>
            new(pointValue, (pointValue - Center).CrossProduct(Normal).GetNormal(tolerance));

        /// <summary>Whether a point of the arc's plane is inside the circle, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="pointValue">The point.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point3d pointValue) => IsInside(pointValue, Tolerance.Global);

        /// <summary>Whether a point of the arc's plane is inside the circle, and not on it.</summary>
        /// <param name="pointValue">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point3d pointValue, Tolerance tolerance) =>
            Math.Abs((pointValue - Center).DotProduct(Normal)) <= tolerance.EqualPoint
            && pointValue.DistanceTo(Center) < Radius - tolerance.EqualPoint;

        /// <summary>Where the arc meets a straight curve, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The straight curve.</param>
        /// <returns>See the other overload.</returns>
        public Point3d[] IntersectWith(LinearEntity3d line) => IntersectWith(line, Tolerance.Global);

        /// <summary>
        /// Where the arc meets a straight curve. Of two points the first lies to the left, seen from the centre towards the
        /// line; through the centre, the first is the one the line runs towards.
        /// </summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null.</returns>
        public Point3d[] IntersectWith(LinearEntity3d line, Tolerance tolerance) =>
            LinearEntity3d.Points(Meet.Of(line.Path, Path, tolerance));

        /// <summary>Where two arcs meet, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="arc">The other.</param>
        /// <returns>See the other overload.</returns>
        public Point3d[] IntersectWith(CircularArc3d arc) => IntersectWith(arc, Tolerance.Global);

        /// <summary>
        /// Where two arcs meet. Of two points of one plane the first lies to the left, seen from this centre to the other.
        /// </summary>
        /// <param name="arc">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null: also for two arcs of one circle.</returns>
        public Point3d[] IntersectWith(CircularArc3d arc, Tolerance tolerance) =>
            Meet.Points(Round, arc.Round, tolerance, out Point3d[] points)
                ? points
                : LinearEntity3d.Points(Meet.Of(Path, arc.Path, tolerance));

        /// <summary>Where the arc goes through a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>See the other overload.</returns>
        public Point3d[] IntersectWith(PlanarEntity plane) => IntersectWith(plane, Tolerance.Global);

        /// <summary>Where the arc goes through a plane.</summary>
        /// <param name="plane">The plane, bounded or not.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null: also for an arc that lies in the plane.</returns>
        public Point3d[] IntersectWith(PlanarEntity plane, Tolerance tolerance) =>
            Conics.ThroughPlane(Round, plane, tolerance);

        /// <summary>The points of the arc and of a plane nearest each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The arc's point and the plane's.</returns>
        public Point3d[] ClosestPointToPlane(PlanarEntity plane) => ClosestPointToPlane(plane, Tolerance.Global);

        /// <summary>The points of the arc and of a plane nearest each other.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The arc's point and the plane's.</returns>
        public Point3d[] ClosestPointToPlane(PlanarEntity plane, Tolerance tolerance) =>
            Conics.NearPlane(Round, plane, tolerance);

        /// <summary>Where a straight curve crosses the arc seen along a direction, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="projectionDirection">The direction of view.</param>
        /// <returns>Points of the arc, or null.</returns>
        public Point3d[] ProjectedIntersectWith(LinearEntity3d line, Vector3d projectionDirection) =>
            ProjectedIntersectWith(line, projectionDirection, Tolerance.Global);

        /// <summary>Where a straight curve crosses the arc seen along a direction.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="projectionDirection">The direction of view.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Points of the arc, or null.</returns>
        public Point3d[] ProjectedIntersectWith(
            LinearEntity3d line,
            Vector3d projectionDirection,
            Tolerance tolerance
        ) => Conics.Seen(Round, (LinePath)line.Path, projectionDirection, tolerance);

        private void Put(ConicPath path)
        {
            Live();
            Geometry = path;
        }
    }

    /// <summary>
    /// An arc of an ellipse or a whole one, as AutoCAD's <c>EllipticalArc3d</c>. The parameter is the angle t of
    /// center + major·a·cos t + minor·b·sin t, which is not the angle seen from the centre.
    /// </summary>
    public sealed class EllipticalArc3d : Curve3d
    {
        /// <summary>Makes the circle of radius 1 at the origin as an ellipse.</summary>
        public EllipticalArc3d()
            : this(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, 1.0, 1.0) { }

        /// <summary>Makes a whole ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The direction of the first axis.</param>
        /// <param name="minorAxis">The direction of the second, square to it.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second; it may be the larger.</param>
        public EllipticalArc3d(
            Point3d center,
            Vector3d majorAxis,
            Vector3d minorAxis,
            double majorRadius,
            double minorRadius
        )
            : this(center, majorAxis, minorAxis, majorRadius, minorRadius, 0.0, Path.TwoPi) { }

        /// <summary>Makes an arc of an ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The direction of the first axis.</param>
        /// <param name="minorAxis">The direction of the second.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        /// <param name="startAngle">The parameter of the start.</param>
        /// <param name="endAngle">The parameter of the end.</param>
        public EllipticalArc3d(
            Point3d center,
            Vector3d majorAxis,
            Vector3d minorAxis,
            double majorRadius,
            double minorRadius,
            double startAngle,
            double endAngle
        )
            : base(Conics.Ellipse(center, majorAxis, minorAxis, majorRadius, minorRadius, startAngle, endAngle)) { }

        internal EllipticalArc3d(ConicPath path)
            : base(path) { }

        private ConicPath Oval => (ConicPath)Path;

        /// <summary>Gets or sets the centre.</summary>
        public Point3d Center
        {
            get => Oval.Center;
            set => Oval.Center = value;
        }

        /// <summary>Gets or sets half the length along <see cref="MajorAxis"/>.</summary>
        public double MajorRadius
        {
            get => Oval.A;
            set => Oval.A = Math.Abs(value);
        }

        /// <summary>Gets or sets half the length along <see cref="MinorAxis"/>.</summary>
        public double MinorRadius
        {
            get => Oval.B;
            set => Oval.B = Math.Abs(value);
        }

        /// <summary>Gets the direction of the first axis, of length 1.</summary>
        public Vector3d MajorAxis => Oval.X;

        /// <summary>Gets the direction of the second axis, of length 1.</summary>
        public Vector3d MinorAxis => Oval.Y;

        /// <summary>Gets the normal: the first axis cross the second.</summary>
        public Vector3d Normal => Oval.Normal;

        /// <summary>Gets the parameter of the start.</summary>
        public double StartAngle => Oval.Start + Oval.Phase;

        /// <summary>Gets the parameter of the end.</summary>
        public double EndAngle => Oval.End + Oval.Phase;

        /// <summary>Changes the two bounds.</summary>
        /// <param name="startAngle">The start.</param>
        /// <param name="endAngle">The end.</param>
        public void SetAngles(double startAngle, double endAngle) => Oval.SetAngles(startAngle, endAngle);

        /// <summary>Changes the two axes.</summary>
        /// <param name="majorAxis">The first.</param>
        /// <param name="minorAxis">The second.</param>
        public void SetAxes(Vector3d majorAxis, Vector3d minorAxis)
        {
            ConicPath path = Oval;
            ConicPath turned = Conics.Ellipse(path.Center, majorAxis, minorAxis, path.A, path.B, path.Start, path.End);
            path.X = turned.X;
            path.Y = turned.Y;
        }

        /// <summary>Changes it to a whole ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The first axis.</param>
        /// <param name="minorAxis">The second.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        public void Set(
            Point3d center,
            Vector3d majorAxis,
            Vector3d minorAxis,
            double majorRadius,
            double minorRadius
        ) => Set(center, majorAxis, minorAxis, majorRadius, minorRadius, 0.0, Path.TwoPi);

        /// <summary>Changes it to an arc of an ellipse.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="majorAxis">The first axis.</param>
        /// <param name="minorAxis">The second.</param>
        /// <param name="majorRadius">Half the length along the first.</param>
        /// <param name="minorRadius">Half the length along the second.</param>
        /// <param name="startAngle">The start.</param>
        /// <param name="endAngle">The end.</param>
        public void Set(
            Point3d center,
            Vector3d majorAxis,
            Vector3d minorAxis,
            double majorRadius,
            double minorRadius,
            double startAngle,
            double endAngle
        )
        {
            Live();
            Geometry = Conics.Ellipse(center, majorAxis, minorAxis, majorRadius, minorRadius, startAngle, endAngle);
        }

        /// <summary>The plane of the ellipse.</summary>
        /// <returns>A new plane.</returns>
        public Plane GetPlane() => new(Center, Normal);

        /// <summary>Whether both radii are one, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they are.</returns>
        public bool IsCircular() => IsCircular(Tolerance.Global);

        /// <summary>Whether both radii are one.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsCircular(Tolerance tolerance) => Math.Abs(MajorRadius - MinorRadius) <= tolerance.EqualPoint;

        /// <summary>Whether a point of its plane is inside the whole ellipse, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="pointValue">The point.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point3d pointValue) => IsInside(pointValue, Tolerance.Global);

        /// <summary>Whether a point of its plane is inside the whole ellipse, and not on it.</summary>
        /// <param name="pointValue">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsInside(Point3d pointValue, Tolerance tolerance)
        {
            Vector3d away = pointValue - Center;
            double x = away.DotProduct(MajorAxis) / MajorRadius;
            double y = away.DotProduct(MinorAxis) / MinorRadius;
            return Math.Abs(away.DotProduct(Normal)) <= tolerance.EqualPoint
                && Math.Sqrt((x * x) + (y * y)) < 1.0 - (tolerance.EqualPoint / Math.Max(MajorRadius, MinorRadius));
        }

        /// <summary>Where the ellipse meets a straight curve, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The straight curve.</param>
        /// <returns>See the other overload.</returns>
        public Point3d[] IntersectWith(LinearEntity3d line) => IntersectWith(line, Tolerance.Global);

        /// <summary>Where the ellipse meets a straight curve, in the order an arc gives them.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null.</returns>
        public Point3d[] IntersectWith(LinearEntity3d line, Tolerance tolerance) =>
            LinearEntity3d.Points(Meet.Of(line.Path, Path, tolerance));

        /// <summary>Where the ellipse goes through a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>See the other overload.</returns>
        public Point3d[] IntersectWith(PlanarEntity plane) => IntersectWith(plane, Tolerance.Global);

        /// <summary>Where the ellipse goes through a plane.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One or two points, or null.</returns>
        public Point3d[] IntersectWith(PlanarEntity plane, Tolerance tolerance) =>
            Conics.ThroughPlane(Oval, plane, tolerance);

        /// <summary>The points of the ellipse and of a plane nearest each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The ellipse's point and the plane's.</returns>
        public Point3d[] ClosestPointToPlane(PlanarEntity plane) => ClosestPointToPlane(plane, Tolerance.Global);

        /// <summary>The points of the ellipse and of a plane nearest each other.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The ellipse's point and the plane's.</returns>
        public Point3d[] ClosestPointToPlane(PlanarEntity plane, Tolerance tolerance) =>
            Conics.NearPlane(Oval, plane, tolerance);

        /// <summary>Where a straight curve crosses the ellipse seen along a direction, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="projectionDirection">The direction of view.</param>
        /// <returns>Points of the ellipse, or null.</returns>
        public Point3d[] ProjectedIntersectWith(LinearEntity3d line, Vector3d projectionDirection) =>
            ProjectedIntersectWith(line, projectionDirection, Tolerance.Global);

        /// <summary>Where a straight curve crosses the ellipse seen along a direction.</summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="projectionDirection">The direction of view.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Points of the ellipse, or null.</returns>
        public Point3d[] ProjectedIntersectWith(
            LinearEntity3d line,
            Vector3d projectionDirection,
            Tolerance tolerance
        ) => Conics.Seen(Oval, (LinePath)line.Path, projectionDirection, tolerance);
    }
}
