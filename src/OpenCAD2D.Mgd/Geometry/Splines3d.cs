using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>A curve made of control points and knots, as AutoCAD's <c>SplineEntity3d</c>.</summary>
    public abstract class SplineEntity3d : Curve3d
    {
        private protected SplineEntity3d(Path path)
            : base(path) { }

        internal SplinePath Spline => (SplinePath)Path;

        /// <summary>Gets the degree.</summary>
        public int Degree => Spline.Degree;

        /// <summary>Gets the order: one more than the degree.</summary>
        public int Order => Spline.Degree + 1;

        /// <summary>Gets whether it has weights.</summary>
        public bool IsRational => Spline.Weights != null;

        /// <summary>Gets whether it keeps the points it was fitted through.</summary>
        public bool HasFitData => KeepsFitPoints;

        /// <summary>Gets how many control points there are.</summary>
        public int NumberOfControlPoints => Spline.Control.Count;

        /// <summary>Gets how many knots there are.</summary>
        public int NumberOfKnots => Knots.Count;

        /// <summary>Gets a copy of the knots.</summary>
        public KnotCollection Knots => new(OwnKnots);

        /// <summary>Gets the parameter of the start.</summary>
        public double StartParameter => Path.Start;

        /// <summary>Gets the parameter of the end.</summary>
        public double EndParameter => Path.End;

        /// <summary>A control point.</summary>
        /// <param name="i">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point3d ControlPointAt(int i) => Spline.Control[At(i, Spline.Control.Count)];

        /// <summary>A knot.</summary>
        /// <param name="i">Its place, from 0.</param>
        /// <returns>The knot.</returns>
        public double KnotAt(int i) => Knots[At(i, NumberOfKnots)];

        /// <summary>Moves a control point.</summary>
        /// <param name="i">Its place.</param>
        /// <param name="point">Where to.</param>
        public void SetControlPointAt(int i, Point3d point)
        {
            Spline.Control[At(i, Spline.Control.Count)] = point;
            Changed();
        }

        /// <summary>Changes a knot.</summary>
        /// <param name="i">Its place.</param>
        /// <param name="value">The knot.</param>
        public void SetKnotAt(int i, double value)
        {
            SplinePath spline = Spline;
            spline.Knots[At(i, spline.Knots.Count)] = value;
            spline.Bounds();
            Changed();
        }

        /// <summary>How smooth the curve is at a knot: the degree less the times the knot stands there.</summary>
        /// <param name="i">The knot's place.</param>
        /// <returns>-1 at a clamped end.</returns>
        public int GetContinuityAtKnot(int i) => GetContinuityAtKnot(i, Tolerance.Global);

        /// <summary>How smooth the curve is at a knot.</summary>
        /// <param name="i">The knot's place.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The degree less the times the knot stands there.</returns>
        public int GetContinuityAtKnot(int i, Tolerance tolerance) => Degree - Spline.Multiplicity(KnotAt(i));

        private protected virtual bool KeepsFitPoints
        {
            get
            {
                Live();
                return false;
            }
        }

        // The knots as a tool counts them.
        private protected virtual List<double> OwnKnots => Spline.Knots;

        // Told after a tool has moved a control point or a knot.
        private protected virtual void Changed() { }

        private protected static int At(int i, int count) =>
            i >= 0 && i < count ? i : throw new Runtime.Exception(Runtime.ErrorStatus.InvalidIndex);
    }

    /// <summary>A NURBS curve, as AutoCAD's <c>NurbCurve3d</c>.</summary>
    public sealed partial class NurbCurve3d : SplineEntity3d
    {
        // The points it was fitted through, and the tangents at its ends where they were given.
        private List<Point3d> _fit;
        private Vector3d? _first;
        private Vector3d? _last;
        private Tolerance _fitTolerance = Tolerance.Global;

        /// <summary>Makes the straight spline from the origin to (1, 0, 0).</summary>
        public NurbCurve3d()
            : base(Straight(Point3d.Origin, new Point3d(1.0, 0.0, 0.0), 1.0)) { }

        /// <summary>Makes the spline of a segment, its parameter the length from the start.</summary>
        /// <param name="lineSegment">The segment.</param>
        public NurbCurve3d(LineSegment3d lineSegment)
            : base(Straight(lineSegment.StartPoint, lineSegment.EndPoint, lineSegment.Length)) { }

        /// <summary>Makes the rational spline of degree 2 that is an arc of an ellipse.</summary>
        /// <param name="ellipse">The ellipse.</param>
        public NurbCurve3d(EllipticalArc3d ellipse)
            : base(Splines.Of((ConicPath)ellipse.Path)) { }

        /// <summary>
        /// Makes the spline of degree 3 through points, its knots the lengths of the chords, its ends free of bending.
        /// </summary>
        /// <param name="fitPoints">The points.</param>
        public NurbCurve3d(Point3dCollection fitPoints)
            : this(Splines.Points(fitPoints), null, null) { }

        /// <summary>Makes the spline through points.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTolerance">Kept; the spline goes through the points.</param>
        public NurbCurve3d(Point3dCollection fitPoints, Tolerance fitTolerance)
            : this(fitPoints) => _fitTolerance = fitTolerance;

        /// <summary>Makes the spline through points with tangents at its ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The direction at the start.</param>
        /// <param name="endTangent">The direction at the end.</param>
        /// <param name="startTangentDefined">Whether the first is used.</param>
        /// <param name="endTangentDefined">Whether the second is used.</param>
        public NurbCurve3d(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            bool startTangentDefined,
            bool endTangentDefined
        )
            : this(
                Splines.Points(fitPoints),
                startTangentDefined ? startTangent : null,
                endTangentDefined ? endTangent : null
            ) { }

        /// <summary>Makes the spline through points with tangents at its ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The direction at the start.</param>
        /// <param name="endTangent">The direction at the end.</param>
        /// <param name="startTangentDefined">Whether the first is used.</param>
        /// <param name="endTangentDefined">Whether the second is used.</param>
        /// <param name="fitTolerance">Kept; the spline goes through the points.</param>
        public NurbCurve3d(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            bool startTangentDefined,
            bool endTangentDefined,
            Tolerance fitTolerance
        )
            : this(fitPoints, startTangent, endTangent, startTangentDefined, endTangentDefined) =>
            _fitTolerance = fitTolerance;

        /// <summary>Makes a spline of control points and knots.</summary>
        /// <param name="degree">The degree.</param>
        /// <param name="knots">As many as the control points, the degree and 1; for a periodic one, one period's and 1.</param>
        /// <param name="controlPoints">The control points.</param>
        /// <param name="periodic">Whether it goes round without end.</param>
        public NurbCurve3d(int degree, KnotCollection knots, Point3dCollection controlPoints, bool periodic)
            : base(Splines.Made(degree, knots, Splines.Points(controlPoints), null, periodic)) { }

        /// <summary>Makes a rational spline.</summary>
        /// <param name="degree">The degree.</param>
        /// <param name="knots">The knots.</param>
        /// <param name="controlPoints">The control points.</param>
        /// <param name="weights">One for each control point.</param>
        /// <param name="periodic">Whether it goes round without end.</param>
        public NurbCurve3d(
            int degree,
            KnotCollection knots,
            Point3dCollection controlPoints,
            DoubleCollection weights,
            bool periodic
        )
            : base(Splines.Made(degree, knots, Splines.Points(controlPoints), weights, periodic)) { }

        internal NurbCurve3d(SplinePath path)
            : base(path) { }

        private NurbCurve3d(List<Point3d> fit, Vector3d? first, Vector3d? last)
            : base(SplinePath.Fit(fit, first, last))
        {
            _fit = fit;
            _first = first;
            _last = last;
        }

        private protected override bool KeepsFitPoints
        {
            get
            {
                Live();
                return _fit != null;
            }
        }

        private protected override void Changed() => _fit = null;

        /// <summary>Gets how many points it was fitted through; nought for a spline not fitted.</summary>
        public int NumFitPoints => HasFitData ? _fit.Count : 0;

        /// <summary>Gets how many weights there are: nought for a spline that is not rational.</summary>
        public int NumWeights => Spline.Weights?.Count ?? 0;

        /// <summary>Gets or sets the tolerance kept with the fit points.</summary>
        public Tolerance FitTolerance
        {
            get => _fitTolerance;
            set => _fitTolerance = value;
        }

        /// <summary>Gets the degree, the knots, the control points and the weights.</summary>
        public NurbCurve3dData DefinitionData =>
            new(
                Degree,
                Knots,
                Splines.Collection(Spline.Control),
                Splines.Collection(Spline.Weights),
                IsRational,
                Spline.IsPeriodic
            );

        /// <summary>Gets the fit points and the tangents. The degree reads 0, as AutoCAD's does.</summary>
        /// <exception cref="Runtime.Exception">A spline not fitted.</exception>
        public NurbCurve3dFitData FitData =>
            new(
                Splines.Collection(Fitted()),
                _fitTolerance,
                _first.HasValue || _last.HasValue || HasFitData,
                _first ?? default,
                _last ?? default,
                _spacing
            );

        /// <summary>A fit point.</summary>
        /// <param name="index">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point3d GetFitPointAt(int index) => Fitted()[At(index, _fit.Count)];

        /// <summary>Moves a fit point and fits the spline again.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="point">Where to.</param>
        /// <returns>True.</returns>
        public bool SetFitPointAt(int index, Point3d point)
        {
            var fit = new List<Point3d>(Fitted());
            fit[At(index, fit.Count)] = point;
            return Refit(fit);
        }

        /// <summary>Puts a fit point before the one at a place and fits the spline again.</summary>
        /// <param name="index">The place.</param>
        /// <param name="point">The point.</param>
        /// <returns>True.</returns>
        public bool AddFitPointAt(int index, Point3d point)
        {
            var fit = new List<Point3d>(Fitted());
            fit.Insert(At(index, fit.Count + 1), point);
            return Refit(fit);
        }

        /// <summary>Takes a fit point out and fits the spline again.</summary>
        /// <param name="index">Its place.</param>
        /// <returns>True.</returns>
        public bool DeleteFitPointAt(int index)
        {
            var fit = new List<Point3d>(Fitted());
            fit.RemoveAt(At(index, fit.Count));
            return Refit(fit);
        }

        /// <summary>Forgets the fit points; the curve stays.</summary>
        /// <returns>True where there were some.</returns>
        public bool PurgeFitData()
        {
            bool had = HasFitData;
            _fit = null;
            return had;
        }

        /// <summary>A weight.</summary>
        /// <param name="index">Its place, from 0.</param>
        /// <returns>The weight.</returns>
        public double GetWeightAt(int index) => Spline.Weights is { } w ? w[At(index, w.Count)] : At(-1, 0);

        /// <summary>Changes a weight of a rational spline.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="value">The weight, more than nought.</param>
        public void SetWeightAt(int index, double value)
        {
            if (Spline.Weights is not { } w || !(value > 0.0))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            w[At(index, w.Count)] = value;
            _fit = null;
        }

        /// <summary>Gives every control point one weight where the spline has none.</summary>
        /// <param name="weight">The weight, more than nought.</param>
        public void MakeRational(double weight)
        {
            SplinePath spline = Spline;
            if (!(weight > 0.0))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            spline.Weights ??= new List<double>(spline.Control.ConvertAll(_ => weight));
        }

        /// <summary>Puts a knot in; the curve stays as it is.</summary>
        /// <param name="newKnot">A parameter inside the bounds of a spline that is not periodic.</param>
        public void InsertKnot(double newKnot)
        {
            SplinePath spline = Spline;
            if (!(newKnot > spline.Start && newKnot < spline.End))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            spline.Insert(newKnot);
            _fit = null;
        }

        /// <summary>Keeps the part between two parameters.</summary>
        /// <param name="newStartParameter">The new start.</param>
        /// <param name="newEndParameter">The new end.</param>
        public void HardTrimByParams(double newStartParameter, double newEndParameter)
        {
            SplinePath spline = Spline;
            double slack = 1e-10;
            if (
                !(newStartParameter < newEndParameter)
                || newStartParameter < spline.Start - slack
                || newEndParameter > spline.End + slack
            )
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            if (newStartParameter > spline.Start + slack)
            {
                spline = (SplinePath)spline.Split(newStartParameter)[1];
            }

            if (newEndParameter < spline.End - slack)
            {
                spline = (SplinePath)spline.Split(newEndParameter)[0];
            }

            Geometry = spline;
            _fit = null;
        }

        /// <summary>Adds a spline of no higher degree that starts where this one ends.</summary>
        /// <param name="curve">The spline to add.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput: it starts elsewhere, or cannot be brought to the degree.</exception>
        public void JoinWith(NurbCurve3d curve)
        {
            SplinePath mine = Spline;
            var other = (SplinePath)curve.Spline.Clone();
            if (mine.IsPeriodic || other.IsPeriodic)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            // As AutoCAD 2021: the curve of the lower degree is written with the higher.
            int degree = Math.Max(mine.Degree, other.Degree);
            mine = mine.Degree < degree ? mine.Raised(degree) : (SplinePath)mine.Clone();
            other = other.Degree < degree ? other.Raised(degree) : other;
            mine.Clamped();
            other.Clamped();

            // Ends that meet share a control point; ends apart are both kept, as AutoCAD 2021 keeps them.
            bool meet = mine.Point(mine.End).IsEqualTo(other.Point(other.Start));
            double shift = mine.End - other.Start;
            if (mine.Weights != null || other.Weights != null)
            {
                // This curve keeps its weights and the other's are scaled to meet them; where only the other has any,
                // all of this one's are its first.
                List<double> added = other.Weights ?? other.Control.ConvertAll(_ => 1.0);
                double first = added[0];
                var weights = mine.Weights ?? mine.Control.ConvertAll(_ => first);
                double scale = weights[^1] / first;
                weights.AddRange(added.GetRange(meet ? 1 : 0, added.Count - (meet ? 1 : 0)).ConvertAll(w => w * scale));
                mine.Weights = weights;
            }

            // Either way the other's knots after its first ones follow; where the ends meet, one of this one's goes.
            int from = degree + 1;
            if (meet)
            {
                mine.Knots.RemoveAt(mine.Knots.Count - 1);
            }

            mine.Knots.AddRange(other.Knots.GetRange(from, other.Knots.Count - from).ConvertAll(k => k + shift));
            mine.Control.AddRange(other.Control.GetRange(meet ? 1 : 0, other.Control.Count - (meet ? 1 : 0)));
            mine.Bounds();
            Geometry = mine;
            _fit = null;
        }

        // Turned round, the fit points and tangents go round too.
        internal override void TurnedRound()
        {
            _fit?.Reverse();
            (_first, _last) = (-_last, -_first);
        }

        private protected override Entity3d Copy()
        {
            var copy = (NurbCurve3d)base.Copy();
            copy._fit = _fit == null ? null : new List<Point3d>(_fit);
            return copy;
        }

        private protected override void Apply(Matrix3d transform)
        {
            base.Apply(transform);
            _fit = _fit?.ConvertAll(p => p.TransformBy(transform));
            _first = _first?.TransformBy(transform);
            _last = _last?.TransformBy(transform);
        }

        private static SplinePath Straight(Point3d from, Point3d to, double length) =>
            new(1, new List<double> { 0.0, 0.0, length, length }, new List<Point3d> { from, to }, null, false);

        private List<Point3d> Fitted() =>
            HasFitData ? _fit : throw new Runtime.Exception(Runtime.ErrorStatus.NotApplicable);

        private bool Refit(List<Point3d> fit)
        {
            Geometry = SplinePath.Fit(fit, _first, _last, Spacing(fit));
            _fit = fit;
            return true;
        }
    }

    /// <summary>
    /// A chain of chords, as AutoCAD's <c>PolylineCurve3d</c>: a spline of degree 1 whose parameter is the length along it.
    /// </summary>
    public class PolylineCurve3d : SplineEntity3d
    {
        /// <summary>Makes the chord from the origin to (1, 0, 0).</summary>
        public PolylineCurve3d()
            : base(Splines.Chords(new List<Point3d> { Point3d.Origin, new(1.0, 0.0, 0.0) })) { }

        /// <summary>Makes the chain through points.</summary>
        /// <param name="points">The points.</param>
        public PolylineCurve3d(Point3dCollection points)
            : base(Splines.Chords(Splines.Points(points))) { }

        /// <summary>Makes a chain with its own knots.</summary>
        /// <param name="knots">One knot for each point.</param>
        /// <param name="controlPoints">The points.</param>
        public PolylineCurve3d(KnotCollection knots, Point3dCollection controlPoints)
            : base(Splines.Chords(Splines.Points(controlPoints), knots)) { }

        /// <summary>
        /// Makes a polyline along a curve, its points so near that no chord leaves the curve further than a height, as the
        /// sample points by chord height are: an arc of radius 5 and 2 radians with 0.1 has 12. Its knots are the parameters of
        /// the curve.
        /// </summary>
        /// <param name="curve">A curve with a start and an end.</param>
        /// <param name="epsilon">The height; its sign does not count.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a curve without both ends, or a height of nought.</exception>
        public PolylineCurve3d(Curve3d curve, double epsilon)
            : base(Along(curve, epsilon)) { }

        internal PolylineCurve3d(SplinePath path)
            : base(path) { }

        /// <summary>Gets how many points the chain goes through.</summary>
        public int NumberOfFitPoints => Spline.Control.Count;

        private protected override bool KeepsFitPoints
        {
            get
            {
                Live();
                return true;
            }
        }

        // One knot for each point: the length along the chain to it.
        private protected override List<double> OwnKnots => Spline.Knots.GetRange(1, Spline.Control.Count);

        /// <summary>A point of the chain.</summary>
        /// <param name="i">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point3d FitPointAt(int i) => ControlPointAt(i);

        /// <summary>Moves a point of the chain.</summary>
        /// <param name="i">Its place.</param>
        /// <param name="point">Where to.</param>
        public void SetFitPointAt(int i, Point3d point) => SetControlPointAt(i, point);

        // The polyline through the places of a curve a chord height apart, the parameters of the curve for its knots; a
        // composite curve's curves each by their own rule.
        private static SplinePath Along(Curve3d curve, double epsilon)
        {
            Path path = curve.Path;
            double height = Math.Abs(epsilon);
            if (!double.IsFinite(path.Start) || !double.IsFinite(path.End) || !(height > 0.0))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            var points = new List<Point3d>();
            var knots = new KnotCollection();
            foreach (double t in curve.Places(height))
            {
                points.Add(path.Point(t));
                knots.Add(t);
            }

            return Splines.Chords(points, knots);
        }
    }
}
