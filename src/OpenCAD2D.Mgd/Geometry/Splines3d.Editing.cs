using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    public sealed partial class NurbCurve3d
    {
        private KnotParameterizationEnum _spacing = KnotParameterizationEnum.Chord;

        // The knots a tool gave with its fit points.
        private List<double> _given;
        private bool _evaluate;

        /// <summary>
        /// Makes a spline through points. AutoCAD 2021 takes no notice of the spacing asked here, and so do we: the knots
        /// are the lengths of the chords.
        /// </summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The derivative at the start.</param>
        /// <param name="endTangent">The derivative at the end.</param>
        /// <param name="startTangentDefined">Whether the start has one.</param>
        /// <param name="endTangentDefined">Whether the end has one.</param>
        /// <param name="knotParam">Not used.</param>
        public NurbCurve3d(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            bool startTangentDefined,
            bool endTangentDefined,
            KnotParameterizationEnum knotParam
        )
            : this(fitPoints, startTangent, endTangent, startTangentDefined, endTangentDefined) { }

        /// <summary>Makes a spline through points; see the other overload.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The derivative at the start.</param>
        /// <param name="endTangent">The derivative at the end.</param>
        /// <param name="startTangentDefined">Whether the start has one.</param>
        /// <param name="endTangentDefined">Whether the end has one.</param>
        /// <param name="knotParam">Not used.</param>
        /// <param name="fitTolerance">Kept; the curve passes through the points.</param>
        public NurbCurve3d(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            bool startTangentDefined,
            bool endTangentDefined,
            KnotParameterizationEnum knotParam,
            Tolerance fitTolerance
        )
            : this(fitPoints, startTangent, endTangent, startTangentDefined, endTangentDefined) =>
            _fitTolerance = fitTolerance;

        /// <summary>
        /// Makes a spline through points with the derivative at each given: the cubic piece between two points follows from
        /// the two. With another number of derivatives than points, they are not used.
        /// </summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTangents">A derivative for each point, per unit of length along the chords.</param>
        /// <param name="periodic">Not used, as AutoCAD does not.</param>
        public NurbCurve3d(Point3dCollection fitPoints, Vector3dCollection fitTangents, bool periodic)
            : base(Tangents(Splines.Points(fitPoints), fitTangents)) => _fit = Splines.Points(fitPoints);

        /// <summary>Makes a spline through points with the derivative at each given.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTangents">A derivative for each point.</param>
        /// <param name="fitTolerance">Kept; the curve passes through the points.</param>
        /// <param name="periodic">Not used.</param>
        public NurbCurve3d(
            Point3dCollection fitPoints,
            Vector3dCollection fitTangents,
            Tolerance fitTolerance,
            bool periodic
        )
            : this(fitPoints, fitTangents, periodic) => _fitTolerance = fitTolerance;

        /// <summary>
        /// Makes the spline of a degree through the points of a polyline, the knots the means of the lengths along it, as
        /// AutoCAD's. It keeps no fit data.
        /// </summary>
        /// <param name="degree">The degree, less than the number of points.</param>
        /// <param name="fitPolyline">The points.</param>
        /// <param name="periodic">False.</param>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a periodic one.</exception>
        public NurbCurve3d(int degree, PolylineCurve3d fitPolyline, bool periodic)
            : base(
                periodic
                    ? throw new Runtime.Exception(Runtime.ErrorStatus.NotImplementedYet)
                    : SplinePath.Through(fitPolyline.Spline.Control, degree)
            ) { }

        /// <summary>Gets whether it was asked to keep what makes its evaluation fast.</summary>
        public bool EvalMode
        {
            get
            {
                Live();
                return _evaluate;
            }
        }

        /// <summary>Gets or sets how the knots of the fit points are spaced; setting it fits the curve again.</summary>
        /// <exception cref="InvalidOperationException">It keeps no fit data.</exception>
        public KnotParameterizationEnum FitKnotParameterization
        {
            get
            {
                Data();
                return _spacing;
            }
            set
            {
                List<Point3d> fit = Data();
                _spacing = value;
                Refit(fit);
            }
        }

        /// <summary>Sets <see cref="EvalMode"/>; the curve is the same either way.</summary>
        /// <param name="evaluateMode">The mode.</param>
        public void SetEvaluateMode(bool evaluateMode)
        {
            Live();
            _evaluate = evaluateMode;
        }

        /// <summary>The derivatives given at the two ends, noughts where none was.</summary>
        /// <returns>The start's and the end's.</returns>
        /// <exception cref="InvalidOperationException">It keeps no fit data.</exception>
        public Vector3d[] GetFitTangents()
        {
            Data();
            return new[] { _first ?? default, _last ?? default };
        }

        /// <summary>Takes other derivatives at the ends and fits the curve again; nought leaves an end free.</summary>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <returns>False where there is no fit data.</returns>
        public bool SetFitTangents(Vector3d startTangent, Vector3d endTangent)
        {
            if (!HasFitData)
            {
                return false;
            }

            (_first, _last) = (Given(startTangent), Given(endTangent));
            return Refit(_fit);
        }

        /// <summary>Takes points to pass through and the derivatives at the ends; nought leaves an end free.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        public void SetFitData(Point3dCollection fitPoints, Vector3d startTangent, Vector3d endTangent) =>
            SetFitData(fitPoints, startTangent, endTangent, KnotParameterizationEnum.Chord, _fitTolerance);

        /// <summary>Takes points to pass through.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="fitTolerance">Kept; the curve passes through the points, AutoCAD 2021's only near them.</param>
        public void SetFitData(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            Tolerance fitTolerance
        ) => SetFitData(fitPoints, startTangent, endTangent, KnotParameterizationEnum.Chord, fitTolerance);

        /// <summary>Takes points to pass through, their knots spaced as asked.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="knotParam">Chord, square root of chord, or uniform.</param>
        /// <param name="fitTolerance">Kept.</param>
        public void SetFitData(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            KnotParameterizationEnum knotParam,
            Tolerance fitTolerance
        ) => Take(Splines.Points(fitPoints), Given(startTangent), Given(endTangent), knotParam, null, fitTolerance);

        /// <summary>Takes points to pass through at the knots given.</summary>
        /// <param name="fitKnots">A knot for each point, going up.</param>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="periodic">
        /// Closed: the first point is passed through again at the end, the derivative there the unit vector from the last
        /// point to the second; one knot more than points.
        /// </param>
        public void SetFitData(
            KnotCollection fitKnots,
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            bool periodic
        ) => SetFitData(fitKnots, fitPoints, startTangent, endTangent, _fitTolerance, periodic);

        /// <summary>Takes points to pass through at the knots given.</summary>
        /// <param name="fitKnots">A knot for each point, going up.</param>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="fitTolerance">Kept.</param>
        /// <param name="periodic">Closed, see the other overload.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for another number of knots than points.</exception>
        public void SetFitData(
            KnotCollection fitKnots,
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            Tolerance fitTolerance,
            bool periodic
        )
        {
            List<Point3d> points = Splines.Points(fitPoints);
            Vector3d? first = Given(startTangent);
            Vector3d? last = Given(endTangent);
            if (periodic)
            {
                (points, first) = Round(points);
                last = first;
            }

            var knots = new List<double>(fitKnots.Count);
            for (int i = 0; i < fitKnots.Count; i++)
            {
                knots.Add(fitKnots[i]);
            }

            if (knots.Count != points.Count)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            Take(points, first, last, KnotParameterizationEnum.CustomParameterization, knots, fitTolerance);
        }

        /// <summary>Takes points to pass through, with no derivatives at the ends.</summary>
        /// <param name="degree">Not used: the spline is cubic, as AutoCAD 2021's.</param>
        /// <param name="fitPoints">The points.</param>
        public void SetFitData(int degree, Point3dCollection fitPoints) => SetFitData(degree, fitPoints, _fitTolerance);

        /// <summary>Takes points to pass through, with no derivatives at the ends.</summary>
        /// <param name="degree">Not used.</param>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTolerance">Kept.</param>
        public void SetFitData(int degree, Point3dCollection fitPoints, Tolerance fitTolerance) =>
            Take(Splines.Points(fitPoints), null, null, KnotParameterizationEnum.Chord, null, fitTolerance);

        /// <summary>
        /// Writes the same curve with a degree higher; a periodic spline is written clamped. Nought or less changes nothing.
        /// </summary>
        /// <param name="plusDegree">How much higher.</param>
        public void ElevateDegree(int plusDegree)
        {
            SplinePath spline = Spline;
            if (plusDegree > 0)
            {
                Geometry = spline.Unwrapped().Raised(spline.Degree + plusDegree);
            }
        }

        /// <summary>
        /// Closes a spline that keeps its fit points: it passes through the first again, the derivative there and at the
        /// start the unit vector from the last point to the second. A closed or periodic spline stays as it is.
        /// </summary>
        /// <exception cref="Runtime.Exception">
        /// eNotImplementedYet for an open spline of control points alone, whose closing piece AutoCAD 2021 shapes by a rule
        /// that was not found.
        /// </exception>
        public void MakeClosed()
        {
            SplinePath spline = Spline;
            if (spline.IsPeriodic || spline.Closed(Tolerance.Global.EqualPoint))
            {
                return;
            }

            if (!HasFitData)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.NotImplementedYet);
            }

            (List<Point3d> fit, Vector3d? tangent) = Round(_fit);
            (_first, _last, _spacing, _given) = (tangent, tangent, KnotParameterizationEnum.Chord, null);
            Refit(fit);
        }

        /// <summary>
        /// As <see cref="MakeClosed"/>: an open spline that keeps its fit points is closed, not made periodic, as AutoCAD 2021
        /// makes no periodic spline of an open one either.
        /// </summary>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for an open spline of control points alone.</exception>
        public void MakePeriodic() => MakeClosed();

        /// <summary>
        /// Opens a closed or periodic spline: its last span between two knots is taken off. An open one stays as it is.
        /// </summary>
        public void MakeOpen()
        {
            SplinePath spline = Spline;
            if (!spline.IsPeriodic && !spline.Closed(Tolerance.Global.EqualPoint))
            {
                Geometry = spline.Unwrapped();
                return;
            }

            SplinePath opened = spline.Opened();
            if (_fit != null)
            {
                _fit.RemoveAt(_fit.Count - 1);
                _last = null;
            }

            Geometry = opened;
        }

        /// <summary>Writes a periodic or unclamped spline as a clamped one of the same shape.</summary>
        public void MakeNonPeriodic()
        {
            SplinePath spline = Spline;
            Geometry = spline.Unwrapped();
            if (spline.IsPeriodic)
            {
                _fit = null;
            }
        }

        /// <summary>
        /// Puts a knot inside the bounds without changing the curve. At a knot already there, at a bound, or into a periodic
        /// spline nothing is done, as in AutoCAD.
        /// </summary>
        /// <param name="newKnot">The knot.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput outside the bounds, where AutoCAD 2021 spoils the curve.</exception>
        public void AddKnot(double newKnot)
        {
            SplinePath spline = Spline;
            if (!(newKnot >= spline.Start && newKnot <= spline.End))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            if (
                !spline.IsPeriodic
                && newKnot > spline.Start
                && newKnot < spline.End
                && spline.Multiplicity(newKnot) == 0
            )
            {
                spline.Insert(newKnot);
                _fit = null;
            }
        }

        /// <summary>Puts a knot and a control point in where the knot falls, which changes the curve.</summary>
        /// <param name="newKnot">The knot, after the start and before the end; a periodic spline takes its end too.</param>
        /// <param name="point">The control point.</param>
        /// <param name="weight">Its weight, for a rational spline.</param>
        /// <exception cref="InvalidOperationException">A knot not inside the bounds.</exception>
        public void AddControlPointAt(double newKnot, Point3d point, double weight)
        {
            SplinePath spline = Spline;
            bool inside = newKnot > spline.Start && (spline.IsPeriodic ? newKnot <= spline.End : newKnot < spline.End);
            if (!inside || (spline.Weights != null && !(weight > 0.0)))
            {
                throw new InvalidOperationException();
            }

            spline.Add(newKnot, point, weight);
            _fit = null;
        }

        /// <summary>
        /// Takes a control point and a knot out, which changes the curve; with no knot inside the bounds the degree goes down.
        /// </summary>
        /// <param name="index">The place of the control point.</param>
        /// <exception cref="InvalidOperationException">No such point.</exception>
        public void DeleteControlPointAt(int index)
        {
            SplinePath spline = Spline;
            if (index < 0 || index >= spline.Control.Count)
            {
                throw new InvalidOperationException();
            }

            spline.Remove(index);
            _fit = null;
        }

        /// <summary>The knots where the derivative jumps, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>The parameters.</returns>
        public DoubleCollection GetParametersOfC1Discontinuity() => GetParametersOfC1Discontinuity(Tolerance.Global);

        /// <summary>The knots where the derivative jumps.</summary>
        /// <param name="tolerance">How alike is the same.</param>
        /// <returns>The parameters.</returns>
        /// <exception cref="InvalidOperationException">There is none, as AutoCAD refuses a smooth spline.</exception>
        public DoubleCollection GetParametersOfC1Discontinuity(Tolerance tolerance) =>
            Breaks(false, tolerance.EqualVector);

        /// <summary>The knots where the direction jumps, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>The parameters.</returns>
        public DoubleCollection GetParametersOfG1Discontinuity() => GetParametersOfG1Discontinuity(Tolerance.Global);

        /// <summary>The knots where the direction jumps.</summary>
        /// <param name="tolerance">How alike is the same.</param>
        /// <returns>The parameters.</returns>
        /// <exception cref="InvalidOperationException">There is none.</exception>
        public DoubleCollection GetParametersOfG1Discontinuity(Tolerance tolerance) =>
            Breaks(true, tolerance.EqualVector);

        private DoubleCollection Breaks(bool direction, double tolerance)
        {
            List<double> found = Spline.Breaking(direction, tolerance);
            return found.Count > 0 ? Splines.Collection(found) : throw new InvalidOperationException();
        }

        private static SplinePath Tangents(List<Point3d> points, Vector3dCollection tangents)
        {
            if (tangents.Count != points.Count || points.Count < 2)
            {
                return SplinePath.Fit(points, null, null);
            }

            var u = new double[points.Count];
            var slope = new List<Vector3d>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                u[i] = i == 0 ? 0.0 : u[i - 1] + points[i - 1].DistanceTo(points[i]);
                slope.Add(tangents[i]);
            }

            return SplinePath.Hermite(points, slope, u);
        }

        // A tangent of no length is none.
        private static Vector3d? Given(Vector3d tangent) => tangent.Length > 0.0 ? tangent : null;

        // The points with the first again at the end, and the derivative both ends then have.
        private static (List<Point3d>, Vector3d?) Round(List<Point3d> points)
        {
            if (points.Count < 3)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            Vector3d tangent = (points[1] - points[^1]).GetNormal();
            return (new List<Point3d>(points) { points[0] }, tangent);
        }

        private List<Point3d> Data() => HasFitData ? _fit : throw new InvalidOperationException();

        private void Take(
            List<Point3d> fit,
            Vector3d? first,
            Vector3d? last,
            KnotParameterizationEnum spacing,
            List<double> given,
            Tolerance tolerance
        )
        {
            Live();
            (_first, _last, _spacing, _given, _fitTolerance) = (first, last, spacing, given, tolerance);
            Refit(fit);
        }

        // The parameters of the fit points, or null for the lengths of the chords.
        private IReadOnlyList<double> Spacing(List<Point3d> fit)
        {
            if (_spacing == KnotParameterizationEnum.CustomParameterization && _given?.Count == fit.Count)
            {
                return _given;
            }

            if (_spacing == KnotParameterizationEnum.SqrtChord || _spacing == KnotParameterizationEnum.Uniform)
            {
                var u = new double[fit.Count];
                for (int i = 1; i < u.Length; i++)
                {
                    u[i] =
                        u[i - 1]
                        + (
                            _spacing == KnotParameterizationEnum.Uniform
                                ? 1.0
                                : Math.Sqrt(fit[i - 1].DistanceTo(fit[i]))
                        );
                }

                return u;
            }

            return null;
        }
    }
}
