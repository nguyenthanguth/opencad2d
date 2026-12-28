using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// Curves taken end to end as one, as AutoCAD's <c>CompositeCurve3d</c>: its parameter is the length from the start.
    /// </summary>
    public sealed class CompositeCurve3d : Curve3d
    {
        /// <summary>Joins curves in the order given.</summary>
        /// <param name="curves">The curves, copied; each with a start, an end and a length.</param>
        public CompositeCurve3d(Curve3d[] curves)
            : base(new ChainPath(new List<Curve3d>(curves).ConvertAll(c => c.Path.Clone()))) { }

        internal CompositeCurve3d(ChainPath path)
            : base(path) { }

        private ChainPath Chain => (ChainPath)Path;

        /// <summary>The curves it is made of.</summary>
        /// <returns>Copies.</returns>
        public Curve3d[] GetCurves() => Chain.Parts.ConvertAll(p => Wrap(p.Clone())).ToArray();

        /// <summary>Which curve a parameter falls on, and where on it.</summary>
        /// <param name="value">The parameter.</param>
        /// <returns>The curve's place and its own parameter.</returns>
        public CompositeParameter GlobalToLocalParameter(double value)
        {
            ChainPath chain = Chain;
            int i = chain.Find(value);
            return new CompositeParameter(i, chain.Local(i, value));
        }

        /// <summary>The parameter of a place on one of the curves.</summary>
        /// <param name="value">The curve's place and its own parameter.</param>
        /// <returns>The parameter; a local one outside the curve's bounds is carried on.</returns>
        public double LocalToGlobalParameter(CompositeParameter value) =>
            Chain.Global(value.SegmentIndex, value.LocalParameter);
    }

    /// <summary>A curve and a place on one of the curves of a composite one, as AutoCAD's <c>CompositeParameter</c>.</summary>
    public struct CompositeParameter
    {
        /// <summary>Makes a place.</summary>
        /// <param name="segmentIndex">The curve's place, from 0.</param>
        /// <param name="localParameter">Its own parameter.</param>
        public CompositeParameter(int segmentIndex, double localParameter)
        {
            SegmentIndex = segmentIndex;
            LocalParameter = localParameter;
        }

        /// <summary>Gets the curve's place.</summary>
        public int SegmentIndex { get; }

        /// <summary>Gets the parameter on that curve.</summary>
        public double LocalParameter { get; }

        /// <summary>Whether two are equal by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(CompositeParameter a, CompositeParameter b) => a.IsEqualTo(b);

        /// <summary>Whether two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(CompositeParameter a, CompositeParameter b) => !a.IsEqualTo(b);

        /// <summary>Whether two are one place, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CompositeParameter a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether two are one place.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CompositeParameter a, Tolerance tolerance) =>
            SegmentIndex == a.SegmentIndex && Math.Abs(LocalParameter - a.LocalParameter) <= tolerance.EqualPoint;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CompositeParameter other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(SegmentIndex, LocalParameter);
    }

    /// <summary>A curve a distance beside another, as AutoCAD's <c>OffsetCurve3d</c>.</summary>
    public sealed class OffsetCurve3d : Curve3d
    {
        /// <summary>Makes the curve beside another.</summary>
        /// <param name="baseCurve">The curve, copied.</param>
        /// <param name="planeNormal">The normal of the plane.</param>
        /// <param name="offsetDistance">To the left of the curve seen from the end of the normal.</param>
        public OffsetCurve3d(Curve3d baseCurve, Vector3d planeNormal, double offsetDistance)
            : base(new OffsetPath(baseCurve.Path.Clone(), planeNormal, offsetDistance)) { }

        internal OffsetCurve3d(OffsetPath path)
            : base(path) { }

        private OffsetPath Beside => (OffsetPath)Path;

        /// <summary>Gets or sets the curve it runs beside; what is given and got is a copy.</summary>
        public Curve3d Curve
        {
            get => Wrap(Beside.Base.Clone());
            set
            {
                OffsetPath path = Beside;
                path.Base = value.Path.Clone();
                path.Start = path.Base.Start;
                path.End = path.Base.End;
            }
        }

        /// <summary>Gets or sets the normal.</summary>
        public Vector3d Normal
        {
            get => Beside.Normal;
            set => Beside.Normal = value.GetNormal();
        }

        /// <summary>Gets or sets the distance.</summary>
        public double OffsetDistance
        {
            get => Beside.Distance;
            set => Beside.Distance = value;
        }

        /// <summary>
        /// Gets whether the parameter runs as the other curve's: true until
        /// <see cref="Curve3d.GetReverseParameterCurve"/> turns it round.
        /// </summary>
        public bool ParameterDirection => !Beside.Reversed;

        /// <summary>
        /// Gets the transformations made on this curve, all as one: <see cref="Curve"/>, <see cref="Normal"/> and
        /// <see cref="OffsetDistance"/> stay as they were made, and a point of this curve is this matrix times a point of
        /// the curve beside them, as AutoCAD's.
        /// </summary>
        public Matrix3d Transformation => Beside.Moved;
    }

    /// <summary>A point of a curve, as AutoCAD's <c>PointOnCurve3d</c>.</summary>
    public sealed class PointOnCurve3d : PointEntity3d
    {
        private Curve3d _curve;
        private double _parameter;

        // What has been done to the point; the curve stays as it is, as AutoCAD's.
        private Matrix3d _moved = Matrix3d.Identity;

        /// <summary>Makes the point at nought of the X axis.</summary>
        public PointOnCurve3d()
            : this(new Line3d(), 0.0) { }

        /// <summary>Makes a point of a curve.</summary>
        /// <param name="curve">The curve, kept and not copied.</param>
        /// <param name="parameter">The parameter.</param>
        public PointOnCurve3d(Curve3d curve, double parameter)
        {
            _curve = curve;
            _parameter = parameter;
        }

        /// <summary>Gets or sets the curve.</summary>
        public Curve3d Curve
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
                _moved = Matrix3d.Identity;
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

        /// <summary>Gets the point.</summary>
        public Point3d Point => Curve.EvaluatePoint(_parameter).TransformBy(_moved);

        /// <summary>The point of the curve at a parameter, which becomes this one's.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The point.</returns>
        public Point3d GetPointAtParameter(double parameter)
        {
            Parameter = parameter;
            return Point;
        }

        /// <summary>The point of a curve.</summary>
        /// <param name="curve">The curve.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The point.</returns>
        public static Point3d GetPointOnCurve(Curve3d curve, double parameter) => curve.EvaluatePoint(parameter);

        /// <summary>The derivative here.</summary>
        /// <param name="order">1, 2, 3 and so on; 0 gives nought.</param>
        /// <returns>The vector.</returns>
        public Vector3d GetDerivative(int order) => GetDerivative(order, Parameter);

        /// <summary>The derivative at a parameter, which becomes this one's.</summary>
        /// <param name="order">The order.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The vector.</returns>
        public Vector3d GetDerivative(int order, double parameter)
        {
            Parameter = parameter;
            return GetDerivative(order, _curve, parameter).TransformBy(_moved);
        }

        /// <summary>The derivative of a curve.</summary>
        /// <param name="order">The order.</param>
        /// <param name="curve">The curve.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The vector.</returns>
        public static Vector3d GetDerivative(int order, Curve3d curve, double parameter) =>
            order > 0 ? curve.Path.Derivative(parameter, order) : default;

        /// <summary>One over the radius of the circle that fits the curve here.</summary>
        /// <returns>The curvature.</returns>
        public double GetCurvature() => GetCurvature(Parameter);

        /// <summary>The curvature at a parameter, which becomes this one's.</summary>
        /// <param name="parameter">The parameter.</param>
        /// <returns>The curvature.</returns>
        public double GetCurvature(double parameter)
        {
            Vector3d speed = GetDerivative(1, parameter);
            Vector3d bend = GetDerivative(2);
            double length = speed.Length;
            return length > 0.0 ? speed.CrossProduct(bend).Length / (length * length * length) : 0.0;
        }

        /// <summary>Whether the curve stands still here, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where it does.</returns>
        public bool IsSingular() => IsSingular(Tolerance.Global);

        /// <summary>Whether the curve stands still here.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsSingular(Tolerance tolerance) => GetDerivative(1).Length <= tolerance.EqualPoint;

        private protected override Point3d Where() => Point;

        private protected override void Apply(Matrix3d transform) => _moved = transform * _moved;
    }
}
