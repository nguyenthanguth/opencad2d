using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>Curves of the plane taken end to end as one, as AutoCAD's <c>CompositeCurve2d</c>.</summary>
    public sealed class CompositeCurve2d : Curve2d
    {
        /// <summary>Joins curves in the order given.</summary>
        /// <param name="curves">The curves, copied.</param>
        public CompositeCurve2d(Curve2d[] curves)
            : base(new CompositeCurve3d(Array.ConvertAll(curves, c => c.Space))) { }

        internal CompositeCurve2d(CompositeCurve3d space)
            : base(space) { }

        private CompositeCurve3d Solid => (CompositeCurve3d)Space;

        /// <summary>The curves it is made of.</summary>
        /// <returns>Copies.</returns>
        public Curve2d[] GetCurves() => Array.ConvertAll(Solid.GetCurves(), Wrap);

        /// <summary>Takes other curves.</summary>
        /// <param name="curves">The curves, copied.</param>
        public void SetCurves(Curve2d[] curves)
        {
            var parts = new List<Path>(curves.Length);
            foreach (Curve2d curve in curves)
            {
                parts.Add(curve.Path.Clone());
            }

            Solid.Geometry = new ChainPath(parts);
        }

        /// <summary>Which curve a parameter falls on, and where on it.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>The curve's place and its own parameter.</returns>
        public CompositeParameter GlobalToLocalParameter(double value) => Solid.GlobalToLocalParameter(value);

        /// <summary>The parameter of a place on one of the curves.</summary>
        /// <param name="value">The curve's place and its own parameter.</param>
        /// <returns>The parameter.</returns>
        public double LocalToGlobalParameter(CompositeParameter value) => Solid.LocalToGlobalParameter(value);
    }

    /// <summary>A curve a distance beside another, as AutoCAD's <c>OffsetCurve2d</c>.</summary>
    public sealed class OffsetCurve2d : Curve2d
    {
        /// <summary>Makes the curve beside another.</summary>
        /// <param name="baseCurve">The curve, copied.</param>
        /// <param name="offsetDistance">To the left.</param>
        public OffsetCurve2d(Curve2d baseCurve, double offsetDistance)
            : base(new OffsetCurve3d(baseCurve.Space, Vector3d.ZAxis, offsetDistance)) { }

        internal OffsetCurve2d(OffsetCurve3d space)
            : base(space) { }

        private OffsetCurve3d Solid => (OffsetCurve3d)Space;

        /// <summary>Gets or sets the curve it runs beside; what is given and got is a copy.</summary>
        public Curve2d Curve
        {
            get => Wrap(Solid.Curve);
            set => Solid.Curve = value.Space;
        }

        /// <summary>Gets or sets the distance.</summary>
        public double OffsetDistance
        {
            get => Solid.OffsetDistance;
            set => Solid.OffsetDistance = value;
        }

        /// <summary>
        /// Gets whether the parameter runs as the other curve's: true until
        /// <see cref="Curve2d.GetReverseParameterCurve"/> turns it round.
        /// </summary>
        public bool ParameterDirection => Solid.ParameterDirection;

        /// <summary>
        /// Gets the transformations made on this curve, all as one: <see cref="Curve"/> and <see cref="OffsetDistance"/>
        /// stay as they were made, as AutoCAD's.
        /// </summary>
        public Matrix2d Transformation
        {
            get
            {
                Matrix3d m = Solid.Transformation;
                return new Matrix2d(new[] { m[0, 0], m[0, 1], m[0, 3], m[1, 0], m[1, 1], m[1, 3], 0.0, 0.0, 1.0 });
            }
        }
    }

    /// <summary>A point of a curve of the plane, as AutoCAD's <c>PointOnCurve2d</c>.</summary>
    public sealed class PointOnCurve2d : PointEntity2d
    {
        private Curve2d _curve;
        private double _parameter;

        // What has been done to the point; the curve stays as it is, as AutoCAD's.
        private Matrix2d _moved = Matrix2d.Displacement(default);

        /// <summary>Makes the point at nought of the X axis.</summary>
        public PointOnCurve2d()
            : this(new Line2d(), 0.0) { }

        /// <summary>Makes the point of a curve at parameter nought.</summary>
        /// <param name="curve">The curve, kept and not copied.</param>
        public PointOnCurve2d(Curve2d curve)
            : this(curve, 0.0) { }

        /// <summary>Makes a point of a curve.</summary>
        /// <param name="curve">The curve.</param>
        /// <param name="parameter">The parameter.</param>
        public PointOnCurve2d(Curve2d curve, double parameter)
        {
            _curve = curve;
            _parameter = parameter;
        }

        /// <summary>Gets or sets the curve.</summary>
        public Curve2d Curve
        {
            get
            {
                Live();
                return _curve;
            }
            set
            {
                Live();
                _curve = value;
                _moved = Matrix2d.Displacement(default);
            }
        }

        /// <summary>Gets or sets the parameter.</summary>
        public double Parameter
        {
            get
            {
                Live();
                return _parameter;
            }
            set
            {
                Live();
                _parameter = value;
            }
        }

        /// <summary>The point of the curve at a parameter, which becomes this one's.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The point.</returns>
        public Point2d GetPointAtParameter(double parameter)
        {
            Parameter = parameter;
            return Point;
        }

        /// <summary>The point of a curve, which becomes this one's with the parameter.</summary>
        /// <param name="curve">The curve.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The point.</returns>
        public Point2d GetPointOnCurve(Curve2d curve, double parameter)
        {
            Curve = curve;
            return GetPointAtParameter(parameter);
        }

        /// <summary>The derivative here.</summary>
        /// <param name="order">1, 2, 3 and so on; 0 gives nought.</param>
        /// <returns>The vector.</returns>
        public Vector2d GetDerivative(int order) => GetDerivative(order, Parameter);

        /// <summary>The derivative at a parameter, which becomes this one's.</summary>
        /// <param name="order">The order.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The vector.</returns>
        public Vector2d GetDerivative(int order, double parameter)
        {
            Parameter = parameter;
            return Curve2d.Down(PointOnCurve3d.GetDerivative(order, _curve.Space, parameter)).TransformBy(_moved);
        }

        /// <summary>The derivative of a curve, which becomes this one's with the parameter.</summary>
        /// <param name="order">The order.</param>
        /// <param name="curve">The curve.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The vector.</returns>
        public Vector2d GetDerivative(int order, Curve2d curve, double parameter)
        {
            Curve = curve;
            return GetDerivative(order, parameter);
        }

        private protected override Point2d Where() => Curve.EvaluatePoint(_parameter).TransformBy(_moved);

        private protected override void Apply(Matrix2d transform) => _moved = transform * _moved;
    }

    /// <summary>A box of the plane, as AutoCAD's <c>BoundBlock2d</c>: a corner and two edges.</summary>
    public sealed class BoundBlock2d : Entity2d
    {
        private BoundBlock3d _solid = new();

        /// <summary>Makes a box of no size at the origin.</summary>
        public BoundBlock2d() { }

        /// <summary>Makes a corner and two edges.</summary>
        /// <param name="basePoint">The corner.</param>
        /// <param name="direction1">The first edge.</param>
        /// <param name="direction2">The second.</param>
        public BoundBlock2d(Point2d basePoint, Vector2d direction1, Vector2d direction2) =>
            Set(basePoint, direction1, direction2);

        /// <summary>Makes the box along the axes between two points.</summary>
        /// <param name="point1">The smallest corner.</param>
        /// <param name="point2">The largest.</param>
        public BoundBlock2d(Point2d point1, Point2d point2) => Set(point1, point2);

        private BoundBlock3d Solid
        {
            get
            {
                Live();
                return _solid;
            }
        }

        /// <summary>Gets the corner.</summary>
        public Point2d BasePoint => Curve2d.Down(Solid.BasePoint);

        /// <summary>Gets the first edge.</summary>
        public Vector2d Direction1 => Curve2d.Down(Solid.Direction1);

        /// <summary>Gets the second edge.</summary>
        public Vector2d Direction2 => Curve2d.Down(Solid.Direction2);

        /// <summary>Gets or sets whether the box is one along the axes.</summary>
        public bool IsBox
        {
            get => Solid.IsBox;
            set => Solid.IsBox = value;
        }

        /// <summary>The corner of the smallest coordinates.</summary>
        /// <returns>The point.</returns>
        public Point2d GetMinimumPoint() => Curve2d.Down(Solid.GetMinimumPoint());

        /// <summary>The corner of the largest coordinates.</summary>
        /// <returns>The point.</returns>
        public Point2d GetMaximumPoint() => Curve2d.Down(Solid.GetMaximumPoint());

        /// <summary>Makes it the box along the axes between two points.</summary>
        /// <param name="firstPoint">The smallest corner.</param>
        /// <param name="secondPoint">The largest.</param>
        public void Set(Point2d firstPoint, Point2d secondPoint) =>
            Solid.Set(Curve2d.Up(firstPoint), Curve2d.Up(secondPoint));

        /// <summary>Makes it a corner and two edges.</summary>
        /// <param name="basePoint">The corner.</param>
        /// <param name="direction1">The first edge.</param>
        /// <param name="direction2">The second.</param>
        public void Set(Point2d basePoint, Vector2d direction1, Vector2d direction2) =>
            Solid.Set(Curve2d.Up(basePoint), Curve2d.Up(direction1), Curve2d.Up(direction2), default);

        /// <summary>Grows it to hold a point.</summary>
        /// <param name="point">The point.</param>
        public void Extend(Point2d point) => Solid.Extend(Curve2d.Up(point));

        /// <summary>Grows a box along the axes by a distance on every side.</summary>
        /// <param name="distance">Drawing units.</param>
        public void Swell(double distance)
        {
            var by = new Vector2d(distance, distance);
            Set(GetMinimumPoint() - by, GetMaximumPoint() + by);
        }

        /// <summary>Whether a point is in the box or on it.</summary>
        /// <param name="point">The point.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(Point2d point)
        {
            if (IsBox)
            {
                return Solid.Contains(Curve2d.Up(point));
            }

            Vector2d away = point - BasePoint;
            Vector2d one = Direction1;
            Vector2d two = Direction2;
            double area = (one.X * two.Y) - (one.Y * two.X);
            double a = ((away.X * two.Y) - (away.Y * two.X)) / area;
            double b = ((one.X * away.Y) - (one.Y * away.X)) / area;
            double slack = Tolerance.Global.EqualPoint;
            return a >= -slack && a <= 1.0 + slack && b >= -slack && b <= 1.0 + slack;
        }

        /// <summary>Whether the boxes along the axes round two boxes are apart.</summary>
        /// <param name="block">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsDisjoint(BoundBlock2d block) => Solid.IsDisjoint(block.Solid);

        internal static BoundBlock2d Of(BoundBlock3d solid)
        {
            var box = new BoundBlock2d();
            if (solid.IsBox)
            {
                box.Set(Curve2d.Down(solid.GetMinimumPoint()), Curve2d.Down(solid.GetMaximumPoint()));
            }
            else
            {
                box.Set(Curve2d.Down(solid.BasePoint), Curve2d.Down(solid.Direction1), Curve2d.Down(solid.Direction2));
            }

            return box;
        }

        private protected override Entity2d Copy()
        {
            var copy = (BoundBlock2d)MemberwiseClone();
            copy._solid = (BoundBlock3d)_solid.Clone();
            return copy;
        }

        private protected override void Apply(Matrix2d transform) => _solid.TransformBy(Curve2d.Up(transform));

        private protected override bool Holds(Point2d point, Tolerance tolerance) => Contains(point);

        private protected override bool Same(Entity2d other, Tolerance tolerance) =>
            _solid.IsEqualTo(((BoundBlock2d)other)._solid, tolerance);
    }

    /// <summary>Where two curves of the plane meet, as AutoCAD's <c>CurveCurveIntersector2d</c>.</summary>
    public sealed class CurveCurveIntersector2d : Entity2d
    {
        private readonly CurveCurveIntersector3d _solid = new();
        private Curve2d _one;
        private Curve2d _two;

        /// <summary>Makes one that has no curves yet.</summary>
        public CurveCurveIntersector2d() { }

        /// <summary>Asks where two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        public CurveCurveIntersector2d(Curve2d curve1, Curve2d curve2) => Set(curve1, curve2);

        /// <summary>Asks where two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="tolerance">How near is meeting.</param>
        public CurveCurveIntersector2d(Curve2d curve1, Curve2d curve2, Tolerance tolerance) =>
            Set(curve1, curve2, tolerance);

        /// <summary>Asks where parts of two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first.</param>
        /// <param name="range2">Those of the second.</param>
        public CurveCurveIntersector2d(Curve2d curve1, Curve2d curve2, Interval range1, Interval range2) =>
            Set(curve1, curve2, range1, range2);

        /// <summary>Asks where parts of two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first.</param>
        /// <param name="range2">Those of the second.</param>
        /// <param name="tolerance">How near is meeting.</param>
        public CurveCurveIntersector2d(
            Curve2d curve1,
            Curve2d curve2,
            Interval range1,
            Interval range2,
            Tolerance tolerance
        ) => Set(curve1, curve2, range1, range2, tolerance);

        private CurveCurveIntersector3d Solid
        {
            get
            {
                Live();
                return _solid;
            }
        }

        /// <summary>Gets the first curve.</summary>
        public Curve2d Curve1
        {
            get
            {
                Live();
                return _one;
            }
        }

        /// <summary>Gets the second curve.</summary>
        public Curve2d Curve2
        {
            get
            {
                Live();
                return _two;
            }
        }

        /// <summary>Gets the tolerance.</summary>
        public Tolerance Tolerance => Solid.Tolerance;

        /// <summary>Gets how many points the curves meet in.</summary>
        public int NumberOfIntersectionPoints => Solid.NumberOfIntersectionPoints;

        /// <summary>Gets how many parts the curves share.</summary>
        public int OverlapCount => Solid.OverlapCount();

        /// <summary>Gets whether the shared part runs one way on both.</summary>
        public bool OverlapDirection => Solid.OverlapDirection();

        /// <summary>Takes two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        public void Set(Curve2d curve1, Curve2d curve2) => Set(curve1, curve2, null, null, Geometry.Tolerance.Global);

        /// <summary>Takes two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="tolerance">The tolerance.</param>
        public void Set(Curve2d curve1, Curve2d curve2, Tolerance tolerance) =>
            Set(curve1, curve2, null, null, tolerance);

        /// <summary>Takes parts of two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first.</param>
        /// <param name="range2">Those of the second.</param>
        public void Set(Curve2d curve1, Curve2d curve2, Interval range1, Interval range2) =>
            Set(curve1, curve2, range1, range2, Geometry.Tolerance.Global);

        /// <summary>Takes parts of two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first.</param>
        /// <param name="range2">Those of the second.</param>
        /// <param name="tolerance">The tolerance.</param>
        public void Set(Curve2d curve1, Curve2d curve2, Interval range1, Interval range2, Tolerance tolerance)
        {
            Solid.Set(curve1.Space, curve2.Space, range1, range2, Vector3d.ZAxis, tolerance);
            _one = curve1;
            _two = curve2;
        }

        /// <summary>A meeting point; the origin for a place there is none at.</summary>
        /// <param name="number">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point2d GetIntersectionPoint(int number) => Curve2d.Down(Solid.GetIntersectionPoint(number));

        /// <summary>The parameters of a meeting.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>The first curve's and the second's.</returns>
        public double[] GetIntersectionParameters(int intersection) => Solid.GetIntersectionParameters(intersection);

        /// <summary>The tolerance a meeting was found with.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>Drawing units.</returns>
        public double GetIntersectionPointTolerance(int intersection) =>
            Solid.GetIntersectionPointTolerance(intersection);

        /// <summary>A meeting as a point of the first curve.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>The point.</returns>
        public PointOnCurve2d GetPointOnCurve1(int intersection) =>
            new(_one, Solid.GetIntersectionParameters(intersection)[0]);

        /// <summary>A meeting as a point of the second curve.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>The point.</returns>
        public PointOnCurve2d GetPointOnCurve2(int intersection) =>
            new(_two, Solid.GetIntersectionParameters(intersection)[1]);

        /// <summary>Whether the curves touch there without crossing.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>True where they do.</returns>
        public bool IsTangential(int intersection) => Solid.IsTangential(intersection);

        /// <summary>Whether the curves cross there.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>True where they do.</returns>
        public bool IsTransversal(int intersection) => Solid.IsTransversal(intersection);

        /// <summary>The shared part.</summary>
        /// <param name="overlapNumber">0.</param>
        /// <returns>The range of each curve.</returns>
        public Interval[] GetOverlapRanges(int overlapNumber) => Solid.GetOverlapRanges(overlapNumber);

        /// <summary>The bounds of the two curves as they were asked about.</summary>
        /// <returns>The first's and the second's.</returns>
        public Interval[] GetIntersectionRanges() => Solid.GetIntersectionRanges();

        /// <summary>Takes the second curve for the first and the first for the second.</summary>
        public void ChangeCurveOrder()
        {
            Solid.ChangeCurveOrder();
            (_one, _two) = (_two, _one);
        }

        /// <summary>Leaves the order as it is, see <see cref="CurveCurveIntersector3d.OrderWithRegardsTo1"/>.</summary>
        public void OrderWithRegardsTo1() => Live();

        /// <summary>Leaves the order as it is.</summary>
        public void OrderWithRegardsTo2() => Live();

        private protected override void Apply(Matrix2d transform) =>
            throw new Runtime.Exception(Runtime.ErrorStatus.NotApplicable);

        private protected override bool Holds(Point2d point, Tolerance tolerance) =>
            Solid.IsOn(Curve2d.Up(point), tolerance);

        private protected override bool Same(Entity2d other, Tolerance tolerance) => ReferenceEquals(this, other);
    }
}
