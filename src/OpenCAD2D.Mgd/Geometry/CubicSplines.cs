using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A cubic spline given by points and the derivative at each, or the smooth one through points, as AutoCAD's
    /// <c>CubicSplineCurve3d</c>. Its parameters are the knots: the lengths of the chords unless given.
    /// </summary>
    public sealed class CubicSplineCurve3d : SplineEntity3d
    {
        // The points and the knot at each; null for a spline made of a curve, which keeps none. The derivatives are those
        // given, or null for the smooth spline through the points with the ones given at its ends.
        private List<Point3d> _points;
        private List<double> _at;
        private List<Vector3d> _slopes;
        private Vector3d? _first;
        private Vector3d? _last;

        /// <summary>Makes the straight spline from the origin to (1, 0, 0).</summary>
        public CubicSplineCurve3d()
            : this(new List<Point3d> { Point3d.Origin, new(1.0, 0.0, 0.0) }, null, null) { }

        /// <summary>Makes the smooth spline through points.</summary>
        /// <param name="points">Two points at least; one equal to that before it is passed over.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput with fewer.</exception>
        public CubicSplineCurve3d(Point3dCollection points)
            : this(Splines.Points(points), null, null) { }

        /// <summary>Makes the smooth spline through points.</summary>
        /// <param name="points">The points.</param>
        /// <param name="tolerance">Not used: the spline passes through the points, AutoCAD 2021's only near them.</param>
        public CubicSplineCurve3d(Point3dCollection points, Tolerance tolerance)
            : this(points) { }

        /// <summary>Makes the smooth spline through points with the derivatives at its ends.</summary>
        /// <param name="points">The points.</param>
        /// <param name="startDerivative">The derivative at the start, per unit of length along the chords.</param>
        /// <param name="endDerivative">The derivative at the end.</param>
        public CubicSplineCurve3d(Point3dCollection points, Vector3d startDerivative, Vector3d endDerivative)
            : this(Splines.Points(points), startDerivative, endDerivative) { }

        /// <summary>Makes the smooth spline through points with the derivatives at its ends.</summary>
        /// <param name="points">The points.</param>
        /// <param name="startDerivative">The derivative at the start.</param>
        /// <param name="endDerivative">The derivative at the end.</param>
        /// <param name="tolerance">Not used.</param>
        public CubicSplineCurve3d(
            Point3dCollection points,
            Vector3d startDerivative,
            Vector3d endDerivative,
            Tolerance tolerance
        )
            : this(points, startDerivative, endDerivative) { }

        /// <summary>Makes the spline with a knot, a point and a derivative at each place.</summary>
        /// <param name="knots">The knots, going up.</param>
        /// <param name="fitPoints">As many points.</param>
        /// <param name="firstDerivatives">As many derivatives.</param>
        /// <param name="periodic">Not used, as AutoCAD 2021 does not.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput where the numbers differ, where AutoCAD 2021 gives no numbers.</exception>
        public CubicSplineCurve3d(
            KnotCollection knots,
            Point3dCollection fitPoints,
            Vector3dCollection firstDerivatives,
            bool periodic
        )
            : base(Given(knots, fitPoints, firstDerivatives))
        {
            _points = Splines.Points(fitPoints);
            _at = new List<double>(knots.Count);
            _slopes = new List<Vector3d>(knots.Count);
            for (int i = 0; i < knots.Count; i++)
            {
                _at.Add(knots[i]);
                _slopes.Add(firstDerivatives[i]);
            }
        }

        /// <summary>
        /// Makes a spline along a curve, no further from it than a height, with the parameters of the curve. It keeps no
        /// points to pass through. Its pieces are not AutoCAD 2021's.
        /// </summary>
        /// <param name="curve">A curve with a start and an end.</param>
        /// <param name="epsilon">The height; its sign does not count.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a curve without both ends, or a height of nought.</exception>
        public CubicSplineCurve3d(Curve3d curve, double epsilon)
            : base(Following(curve.Path, Math.Abs(epsilon))) { }

        private CubicSplineCurve3d(List<Point3d> points, Vector3d? first, Vector3d? last)
            : base(SplinePath.Fit(Apart(points), first, last))
        {
            _points = Apart(points);
            _first = first;
            _last = last;
            _at = Lengths(_points);
        }

        /// <summary>Gets how many points it passes through, nought for one made of a curve.</summary>
        public int NumberOfFitPoints
        {
            get
            {
                Live();
                return _points?.Count ?? 0;
            }
        }

        private protected override bool KeepsFitPoints => NumberOfFitPoints > 0;

        /// <summary>A point it passes through.</summary>
        /// <param name="i">Its place, from 0.</param>
        /// <returns>The point; the origin for a place there is none at, as AutoCAD gives.</returns>
        public Point3d FitPointAt(int i) => i >= 0 && i < NumberOfFitPoints ? _points[i] : Point3d.Origin;

        /// <summary>The derivative at a point it passes through.</summary>
        /// <param name="i">The point's place.</param>
        /// <returns>The derivative; nought for a place there is none at.</returns>
        public Vector3d FirstDerivativeAt(int i) =>
            i >= 0 && i < NumberOfFitPoints ? _slopes?[i] ?? Spline.Derivative(_at[i], 1) : default;

        /// <summary>Moves a point it passes through; a place there is none at changes nothing.</summary>
        /// <param name="i">Its place.</param>
        /// <param name="point">The point.</param>
        public void SetFitPointAt(int i, Point3d point)
        {
            if (i >= 0 && i < NumberOfFitPoints)
            {
                var points = new List<Point3d>(_points) { [i] = point };
                List<double> at = _slopes == null ? Lengths(points) : _at;
                Geometry = Made(points, at);
                (_points, _at) = (points, at);
            }
        }

        /// <summary>
        /// Gives a point another derivative: from then on each point keeps the one it has, and a piece follows from its two
        /// ends alone.
        /// </summary>
        /// <param name="i">The point's place; one there is none at changes nothing.</param>
        /// <param name="derivative">The derivative.</param>
        public void SetFirstDerivativeAt(int i, Vector3d derivative)
        {
            if (i >= 0 && i < NumberOfFitPoints)
            {
                var slopes = _slopes == null ? new List<Vector3d>() : new List<Vector3d>(_slopes);
                for (int k = slopes.Count; k < _points.Count; k++)
                {
                    slopes.Add(FirstDerivativeAt(k));
                }

                slopes[i] = derivative;
                _slopes = slopes;
                Geometry = Made(_points, _at);
            }
        }

        // A tool that moves a control point or a knot leaves a spline that passes through none it was given.
        private protected override void Changed() => (_points, _slopes, _at) = (null, null, null);

        internal override void TurnedRound()
        {
            if (_points == null)
            {
                return;
            }

            double sum = _at[0] + _at[^1];
            _points.Reverse();
            _at.Reverse();
            _at = _at.ConvertAll(t => sum - t);
            _slopes?.Reverse();
            _slopes = _slopes?.ConvertAll(v => -v);
            (_first, _last) = (-_last, -_first);
        }

        private protected override Entity3d Copy()
        {
            var copy = (CubicSplineCurve3d)base.Copy();
            copy._points = _points == null ? null : new List<Point3d>(_points);
            copy._at = _at == null ? null : new List<double>(_at);
            copy._slopes = _slopes == null ? null : new List<Vector3d>(_slopes);
            return copy;
        }

        private protected override void Apply(Matrix3d transform)
        {
            base.Apply(transform);
            _points = _points?.ConvertAll(p => p.TransformBy(transform));
            _slopes = _slopes?.ConvertAll(v => v.TransformBy(transform));
            _first = _first?.TransformBy(transform);
            _last = _last?.TransformBy(transform);
        }

        private SplinePath Made(List<Point3d> points, List<double> at) =>
            _slopes == null
                ? SplinePath.Fit(points, _first, _last, at)
                : SplinePath.Hermite(points, _slopes, at.ToArray());

        private static List<Point3d> Apart(List<Point3d> points)
        {
            var apart = new List<Point3d>(points.Count);
            foreach (Point3d point in points)
            {
                if (apart.Count == 0 || apart[^1].DistanceTo(point) > Tolerance.Global.EqualPoint)
                {
                    apart.Add(point);
                }
            }

            return apart;
        }

        private static List<double> Lengths(List<Point3d> points)
        {
            var at = new List<double>(points.Count) { 0.0 };
            for (int i = 1; i < points.Count; i++)
            {
                at.Add(at[i - 1] + points[i - 1].DistanceTo(points[i]));
            }

            return at;
        }

        private static SplinePath Given(KnotCollection knots, Point3dCollection points, Vector3dCollection slopes)
        {
            if (points.Count < 2 || knots.Count != points.Count || slopes.Count != points.Count)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            var at = new double[knots.Count];
            var list = new List<Vector3d>(knots.Count);
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = knots[i];
                list.Add(slopes[i]);
            }

            return SplinePath.Hermite(Splines.Points(points), list, at);
        }

        // Cubic pieces with the points and derivatives of a curve at their ends, halved until none leaves it by more than the
        // height.
        private static SplinePath Following(Path path, double height)
        {
            if (!double.IsFinite(path.Start) || !double.IsFinite(path.End) || !(height > 0.0))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            var at = new List<double> { path.Start };
            void Halve(double a, double b, int depth)
            {
                double third = (b - a) / 3.0;
                Point3d p = path.Point(a);
                Point3d q = path.Point(b);
                Point3d one = p + (path.Derivative(a, 1) * third);
                Point3d two = q - (path.Derivative(b, 1) * third);
                bool near = true;
                for (int k = 1; near && k < 8; k++)
                {
                    double t = k / 8.0;
                    double s = 1.0 - t;
                    Point3d piece = (
                        (p.GetAsVector() * (s * s * s))
                        + (one.GetAsVector() * (3.0 * s * s * t))
                        + (two.GetAsVector() * (3.0 * s * t * t))
                        + (q.GetAsVector() * (t * t * t))
                    ).AsPoint();
                    near = piece.DistanceTo(path.Point(a + ((b - a) * t))) <= height;
                }

                if (!near && depth < 14)
                {
                    Halve(a, 0.5 * (a + b), depth + 1);
                    Halve(0.5 * (a + b), b, depth + 1);
                }
                else
                {
                    at.Add(b);
                }
            }

            double half = 0.5 * (path.Start + path.End);
            Halve(path.Start, half, 0);
            Halve(half, path.End, 0);

            // A straight curve is counted by its length, as AutoCAD 2021 counts it.
            double pace = path is LinePath line ? line.Vector.Length : 1.0;
            return SplinePath.Hermite(
                at.ConvertAll(path.Point),
                at.ConvertAll(t => path.Derivative(t, 1) / pace),
                at.ConvertAll(t => t * pace).ToArray()
            );
        }
    }

    /// <summary>A cubic spline of the plane given by points, as AutoCAD's <c>CubicSplineCurve2d</c>.</summary>
    public sealed class CubicSplineCurve2d : SplineEntity2d
    {
        /// <summary>Makes the straight spline from the origin to (1, 0).</summary>
        public CubicSplineCurve2d()
            : base(new CubicSplineCurve3d()) { }

        /// <summary>Makes the smooth spline through points.</summary>
        /// <param name="fitPoints">The points.</param>
        public CubicSplineCurve2d(Point2dCollection fitPoints)
            : base(new CubicSplineCurve3d(Up(fitPoints))) { }

        /// <summary>Makes the smooth spline through points.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="tolerance">Not used.</param>
        public CubicSplineCurve2d(Point2dCollection fitPoints, Tolerance tolerance)
            : this(fitPoints) { }

        /// <summary>Makes the smooth spline through points with the derivatives at its ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startDerivative">At the start.</param>
        /// <param name="endDerivative">At the end.</param>
        public CubicSplineCurve2d(Point2dCollection fitPoints, Vector2d startDerivative, Vector2d endDerivative)
            : base(new CubicSplineCurve3d(Up(fitPoints), Up(startDerivative), Up(endDerivative))) { }

        /// <summary>Makes the smooth spline through points with the derivatives at its ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startDerivative">At the start.</param>
        /// <param name="endDerivative">At the end.</param>
        /// <param name="tolerance">Not used.</param>
        public CubicSplineCurve2d(
            Point2dCollection fitPoints,
            Vector2d startDerivative,
            Vector2d endDerivative,
            Tolerance tolerance
        )
            : this(fitPoints, startDerivative, endDerivative) { }

        /// <summary>Makes the spline with a knot, a point and a derivative at each place.</summary>
        /// <param name="knots">The knots.</param>
        /// <param name="fitPoints">As many points.</param>
        /// <param name="firstDerivatives">As many derivatives.</param>
        /// <param name="periodic">Not used.</param>
        public CubicSplineCurve2d(
            KnotCollection knots,
            Point2dCollection fitPoints,
            Vector2dCollection firstDerivatives,
            bool periodic
        )
            : base(new CubicSplineCurve3d(knots, Up(fitPoints), Lifted(firstDerivatives), periodic)) { }

        /// <summary>Makes a spline along a curve, no further from it than a height.</summary>
        /// <param name="curve">A curve with a start and an end.</param>
        /// <param name="epsilon">The height.</param>
        public CubicSplineCurve2d(Curve2d curve, double epsilon)
            : base(new CubicSplineCurve3d(curve.Space, epsilon)) { }

        internal CubicSplineCurve2d(CubicSplineCurve3d space)
            : base(space) { }

        private CubicSplineCurve3d Solid => (CubicSplineCurve3d)Space;

        /// <summary>Gets how many points it passes through.</summary>
        public int NumFitPoints => Solid.NumberOfFitPoints;

        /// <summary>A point it passes through.</summary>
        /// <param name="index">Its place.</param>
        /// <returns>The point.</returns>
        public Point2d GetFitPointAt(int index) => Down(Solid.FitPointAt(index));

        /// <summary>The derivative at a point it passes through.</summary>
        /// <param name="index">The point's place.</param>
        /// <returns>The derivative.</returns>
        public Vector2d GetFirstDerivativeAt(int index) => Down(Solid.FirstDerivativeAt(index));

        /// <summary>Moves a point it passes through.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="point">The point.</param>
        public void SetFitPointAt(int index, Point2d point) => Solid.SetFitPointAt(index, Up(point));

        /// <summary>Gives a point another derivative.</summary>
        /// <param name="index">The point's place.</param>
        /// <param name="derivative">The derivative.</param>
        public void SetFirstDerivativeAt(int index, Vector2d derivative) =>
            Solid.SetFirstDerivativeAt(index, Up(derivative));

        private static Vector3dCollection Lifted(Vector2dCollection vectors)
        {
            var lifted = new Vector3dCollection();
            foreach (Vector2d vector in vectors)
            {
                lifted.Add(Up(vector));
            }

            return lifted;
        }
    }
}
