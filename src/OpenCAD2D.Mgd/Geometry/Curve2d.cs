using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>A curve of the plane: a point for each parameter, as AutoCAD's <c>Curve2d</c>.</summary>
    /// <remarks>Its parameters are those of the same curve of space, see <see cref="Curve3d"/>.</remarks>
    public abstract partial class Curve2d : Entity2d
    {
        // The same curve at z = 0: what a curve does is written once, there.
        private protected Curve2d(Curve3d space) => Flat = space;

        private protected Curve3d Flat { get; private set; }

        internal Curve3d Space
        {
            get
            {
                Live();
                return Flat;
            }
        }

        internal Path Path => Space.Path;

        /// <summary>Gets whether it has a start.</summary>
        public bool HasStartPoint => Space.HasStartPoint;

        /// <summary>Gets whether it has an end.</summary>
        public bool HasEndPoint => Space.HasEndPoint;

        /// <summary>Gets the point at the lower bound.</summary>
        /// <exception cref="InvalidOperationException">It has none.</exception>
        public Point2d StartPoint => Down(Space.StartPoint);

        /// <summary>Gets the point at the upper bound.</summary>
        /// <exception cref="InvalidOperationException">It has none.</exception>
        public Point2d EndPoint => Down(Space.EndPoint);

        /// <summary>Gets the smallest box along the axes round the curve.</summary>
        public BoundBlock2d OrthoBoundBlock => BoundBlock2d.Of(Space.OrthoBoundBlock);

        /// <summary>Gets a box round the curve: for a straight one the box that lies along it.</summary>
        public BoundBlock2d BoundBlock => BoundBlock2d.Of(Space.BoundBlock);

        /// <summary>The curves a composite curve or a polyline is made of, or the stretches of them between two parameters.</summary>
        /// <param name="interval">The parameters; null takes every part whole.</param>
        /// <returns>New curves, or null for a curve that is not made of parts.</returns>
        public Curve2d[] Explode(Interval interval) =>
            Space.Explode(interval) is { } parts ? Array.ConvertAll(parts, Wrap) : null;

        /// <summary>A box round the stretch of the curve between two parameters, along it where it is straight.</summary>
        /// <param name="range">The parameters.</param>
        /// <returns>A new box.</returns>
        public BoundBlock2d GetBoundBlockOf(Interval range) => BoundBlock2d.Of(Space.GetBoundBlockOf(range));

        /// <summary>The box along the axes round the stretch of the curve between two parameters.</summary>
        /// <param name="range">The parameters.</param>
        /// <returns>A new box.</returns>
        public BoundBlock2d GetOrthoBoundBlockOf(Interval range) => BoundBlock2d.Of(Space.GetOrthoBoundBlockOf(range));

        /// <summary>The bounds of the parameter.</summary>
        /// <returns>A new interval.</returns>
        public Interval GetInterval() => Space.GetInterval();

        /// <summary>Takes other bounds.</summary>
        /// <param name="value">The bounds.</param>
        public void SetInterval(Interval value) => Space.SetInterval(value);

        /// <summary>The point at a parameter.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The point.</returns>
        public Point2d EvaluatePoint(double parameter) => Down(Space.EvaluatePoint(parameter));

        /// <summary>Whether it ends where it starts.</summary>
        /// <returns>True where it does.</returns>
        public bool IsClosed() => Space.IsClosed();

        /// <summary>Whether it ends where it starts.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsClosed(Tolerance tolerance) => Space.IsClosed(tolerance);

        /// <summary>Whether the curve repeats.</summary>
        /// <param name="period">The period.</param>
        /// <returns>True where it does.</returns>
        public bool IsPeriodic(out double period) => Space.IsPeriodic(out period);

        /// <summary>The parameter of a point, or of the nearest of the curve carried on.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The parameter.</returns>
        public double GetParameterOf(Point2d point) => Space.GetParameterOf(Up(point));

        /// <summary>The parameter of a point.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">Not used.</param>
        /// <returns>The parameter.</returns>
        public double GetParameterOf(Point2d point, Tolerance tolerance) => Space.GetParameterOf(Up(point), tolerance);

        /// <summary>Whether a point is on the curve, and where.</summary>
        /// <param name="point">The point.</param>
        /// <param name="value">The parameter of the nearest point.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(Point2d point, out double value) => Space.IsOn(Up(point), out value);

        /// <summary>Whether a point is on the curve, and where.</summary>
        /// <param name="point">The point.</param>
        /// <param name="value">The parameter of the nearest point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(Point2d point, out double value, Tolerance tolerance) =>
            Space.IsOn(Up(point), out value, tolerance);

        /// <summary>Whether a parameter is within the bounds.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(double parameter) => Space.IsOn(parameter);

        /// <summary>Whether a parameter is within the bounds.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(double parameter, Tolerance tolerance) => Space.IsOn(parameter, tolerance);

        /// <summary>The point of the curve nearest a point.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The point on this curve.</returns>
        public PointOnCurve2d GetClosestPointTo(Point2d point) => GetClosestPointTo(point, Tolerance.Global);

        /// <summary>The point of the curve nearest a point.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The point on this curve.</returns>
        public PointOnCurve2d GetClosestPointTo(Point2d point, Tolerance tolerance) =>
            new(this, Space.GetClosestPointTo(Up(point), tolerance).Parameter);

        /// <summary>The points of two curves nearest each other.</summary>
        /// <param name="curve">The other curve.</param>
        /// <returns>Two points, this curve's first.</returns>
        public PointOnCurve2d[] GetClosestPointTo(Curve2d curve) => GetClosestPointTo(curve, Tolerance.Global);

        /// <summary>The points of two curves nearest each other.</summary>
        /// <param name="curve">The other curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Two points, this curve's first.</returns>
        public PointOnCurve2d[] GetClosestPointTo(Curve2d curve, Tolerance tolerance)
        {
            PointOnCurve3d[] near = Space.GetClosestPointTo(curve.Space, tolerance);
            return new[] { new PointOnCurve2d(this, near[0].Parameter), new PointOnCurve2d(curve, near[1].Parameter) };
        }

        /// <summary>The nearest point of a straight curve.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The point on this curve.</returns>
        /// <exception cref="InvalidOperationException">A curve that is not straight.</exception>
        public PointOnCurve2d GetNormalPoint(Point2d point) => GetNormalPoint(point, Tolerance.Global);

        /// <summary>The nearest point of a straight curve.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The point on this curve.</returns>
        /// <exception cref="InvalidOperationException">A curve that is not straight.</exception>
        public PointOnCurve2d GetNormalPoint(Point2d point, Tolerance tolerance) =>
            new(this, Space.GetNormalPoint(Up(point), tolerance).Parameter);

        /// <summary>The distance from a point.</summary>
        /// <param name="point">The point.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Point2d point) => Path.DistanceFrom(Up(point));

        /// <summary>The distance from a point.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Point2d point, Tolerance tolerance) => Space.GetDistanceTo(Up(point), tolerance);

        /// <summary>The distance between two curves.</summary>
        /// <param name="curve">The other curve.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Curve2d curve) => Space.GetDistanceTo(curve.Space);

        /// <summary>The distance between two curves.</summary>
        /// <param name="curve">The other curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Drawing units.</returns>
        public double GetDistanceTo(Curve2d curve, Tolerance tolerance) => Space.GetDistanceTo(curve.Space, tolerance);

        /// <summary>The length between two parameters.</summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <returns>Drawing units.</returns>
        public double GetLength(double fromParameter, double toParameter) =>
            GetLength(fromParameter, toParameter, Tolerance.Global);

        /// <summary>The length between two parameters.</summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <param name="tolerance">Not used.</param>
        /// <returns>Drawing units.</returns>
        public double GetLength(double fromParameter, double toParameter, Tolerance tolerance) =>
            Space.GetLength(fromParameter, toParameter, tolerance.EqualPoint);

        /// <summary>The parameter a length along the curve from another.</summary>
        /// <param name="datumParameter">Where to start.</param>
        /// <param name="length">Drawing units.</param>
        /// <param name="parameterDirection">True towards larger parameters.</param>
        /// <returns>The parameter.</returns>
        public double GetParameterAtLength(double datumParameter, double length, bool parameterDirection) =>
            GetParameterAtLength(datumParameter, length, parameterDirection, Tolerance.Global);

        /// <summary>The parameter a length along the curve from another.</summary>
        /// <param name="datumParameter">Where to start.</param>
        /// <param name="length">Drawing units.</param>
        /// <param name="parameterDirection">True towards larger parameters.</param>
        /// <param name="tolerance">Not used.</param>
        /// <returns>The parameter.</returns>
        public double GetParameterAtLength(
            double datumParameter,
            double length,
            bool parameterDirection,
            Tolerance tolerance
        ) => Space.GetParameterAtLength(datumParameter, length, parameterDirection, tolerance.EqualPoint);

        /// <summary>The area between the part of the curve and its chord.</summary>
        /// <param name="startParameter">Where to start.</param>
        /// <param name="endParameter">Where to stop.</param>
        /// <returns>Plus in the curve's own turn.</returns>
        public double GetArea(double startParameter, double endParameter) =>
            GetArea(startParameter, endParameter, Tolerance.Global);

        /// <summary>The area between the part of the curve and its chord.</summary>
        /// <param name="startParameter">Where to start.</param>
        /// <param name="endParameter">Where to stop.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Plus in the curve's own turn.</returns>
        public double GetArea(double startParameter, double endParameter, Tolerance tolerance) =>
            Space.GetArea(startParameter, endParameter, tolerance);

        /// <summary>So many points spread evenly by parameter.</summary>
        /// <param name="numSample">How many.</param>
        /// <returns>The points.</returns>
        public Point2d[] GetSamplePoints(int numSample) =>
            Array.ConvertAll(Space.GetSamplePoints(numSample), p => Down(p.Point));

        /// <summary>Points near enough that no chord leaves the curve by more than a height.</summary>
        /// <param name="fromParameter">Where to start.</param>
        /// <param name="toParameter">Where to stop.</param>
        /// <param name="approxEps">The height.</param>
        /// <returns>The points.</returns>
        public PointOnCurve2d[] GetSamplePoints(double fromParameter, double toParameter, double approxEps) =>
            Array.ConvertAll(Space.GetSamplePoints(fromParameter, toParameter, approxEps), p => new PointOnCurve2d(
                this,
                p.Parameter
            ));

        /// <summary>The curve cut at a parameter.</summary>
        /// <param name="value">A parameter inside the bounds.</param>
        /// <returns>The two pieces.</returns>
        /// <exception cref="InvalidOperationException">A line, or a parameter outside the bounds.</exception>
        public Curve2d[] GetSplitCurves(double value) => Array.ConvertAll(Space.GetSplitCurves(value), Wrap);

        /// <summary>Turns the curve round, itself, and gives a copy of it, as AutoCAD's does.</summary>
        /// <returns>A copy of the curve turned round.</returns>
        public Curve2d GetReverseParameterCurve()
        {
            Space.GetReverseParameterCurve();
            return (Curve2d)Clone();
        }

        /// <summary>The curves a distance beside this one.</summary>
        /// <param name="distance">To the left; less than nought, to the right.</param>
        /// <param name="extensionType">How corners are joined.</param>
        /// <returns>New curves.</returns>
        public Curve2d[] GetTrimmedOffset(double distance, OffsetCurveExtensionType extensionType) =>
            GetTrimmedOffset(distance, extensionType, Tolerance.Global);

        /// <summary>The curves a distance beside this one.</summary>
        /// <param name="distance">To the left.</param>
        /// <param name="extensionType">How corners are joined.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>New curves.</returns>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a curve with corners.</exception>
        public Curve2d[] GetTrimmedOffset(
            double distance,
            OffsetCurveExtensionType extensionType,
            Tolerance tolerance
        ) => Array.ConvertAll(Space.GetTrimmedOffset(distance, Vector3d.ZAxis, extensionType, tolerance), Wrap);

        /// <summary>Whether the curve is straight.</summary>
        /// <param name="line">The line it lies on, or null.</param>
        /// <returns>True where it is.</returns>
        public bool IsLinear(out Line2d line) => IsLinear(out line, Tolerance.Global);

        /// <summary>Whether the curve is straight.</summary>
        /// <param name="line">The line it lies on, or null.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsLinear(out Line2d line, Tolerance tolerance)
        {
            bool linear = Space.IsLinear(out Line3d found, tolerance);
            line = linear ? new Line2d(Down(found.PointOnLine), Down(found.Direction)) : null;
            return linear;
        }

        /// <summary>Whether the curve has no length.</summary>
        /// <param name="result">The point it is, or null.</param>
        /// <returns>True where it has none.</returns>
        public bool IsDegenerate(out Entity2d result) => IsDegenerate(out result, Tolerance.Global);

        /// <summary>Whether the curve has no length.</summary>
        /// <param name="result">The point it is, or null.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it has none.</returns>
        public bool IsDegenerate(out Entity2d result, Tolerance tolerance)
        {
            bool none = Space.IsDegenerate(out Entity3d found, tolerance);
            result = none ? new Position2d(Down(((Position3d)found).GetPoint())) : null;
            return none;
        }

        internal static Point3d Up(Point2d point) => new(point.X, point.Y, 0.0);

        internal static Vector3d Up(Vector2d vector) => new(vector.X, vector.Y, 0.0);

        internal static Point2d Down(Point3d point) => new(point.X, point.Y);

        internal static Vector2d Down(Vector3d vector) => new(vector.X, vector.Y);

        internal static Matrix3d Up(Matrix2d m) =>
            new(
                new[]
                {
                    m[0, 0],
                    m[0, 1],
                    0.0,
                    m[0, 2],
                    m[1, 0],
                    m[1, 1],
                    0.0,
                    m[1, 2],
                    0.0,
                    0.0,
                    1.0,
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    1.0,
                }
            );

        internal static Curve2d Wrap(Curve3d curve) =>
            curve switch
            {
                LineSegment3d segment => new LineSegment2d(Down(segment.StartPoint), Down(segment.EndPoint)),
                Line3d line => new Line2d(Down(line.PointOnLine), Down(line.EvaluatePoint(1.0) - line.PointOnLine)),
                Ray3d ray => new Ray2d(Down(ray.PointOnLine), Down(ray.EvaluatePoint(1.0) - ray.PointOnLine)),
                CircularArc3d arc => new CircularArc2d(arc),
                EllipticalArc3d ellipse => new EllipticalArc2d(ellipse),
                NurbCurve3d spline => new NurbCurve2d(spline),
                PolylineCurve3d chain => new PolylineCurve2d(chain),
                CubicSplineCurve3d cubic => new CubicSplineCurve2d(cubic),
                CompositeCurve3d composite => new CompositeCurve2d(composite),
                OffsetCurve3d offset => new OffsetCurve2d(offset),
                _ => throw new InvalidOperationException(),
            };

        private protected override Entity2d Copy()
        {
            var copy = (Curve2d)MemberwiseClone();
            copy.Flat = (Curve3d)Flat.Clone();
            return copy;
        }

        private protected override void Apply(Matrix2d transform) => Flat.TransformBy(Up(transform));

        private protected override bool Same(Entity2d other, Tolerance tolerance) =>
            Flat.IsEqualTo(((Curve2d)other).Flat, tolerance);

        private protected override bool Holds(Point2d point, Tolerance tolerance) => Flat.IsOn(Up(point), tolerance);
    }
}
