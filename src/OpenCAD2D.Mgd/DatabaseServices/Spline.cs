using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A smooth curve of control points and knots, or through fit points, as AutoCAD's <c>Spline</c>.</summary>
    public partial class Spline : Curve
    {
        /// <summary>Makes a spline of no points, in no drawing.</summary>
        public Spline()
            : base(new DxfSpline()) { }

        /// <summary>Makes the spline of an ellipse or a part of one, in no drawing.</summary>
        /// <param name="center">The centre.</param>
        /// <param name="unitNormal">The normal of its plane.</param>
        /// <param name="majorAxis">The half of the major axis.</param>
        /// <param name="radiusRatio">The minor axis over the major.</param>
        /// <param name="startAngle">Radians from the major axis.</param>
        /// <param name="endAngle">Radians from the major axis.</param>
        public Spline(
            Point3d center,
            Vector3d unitNormal,
            Vector3d majorAxis,
            double radiusRatio,
            double startAngle,
            double endAngle
        )
            : base(
                Or(() =>
                {
                    var whole = new DxfEllipse(
                        Wrapping.To(center),
                        Wrapping.To(unitNormal),
                        Wrapping.To(majorAxis),
                        radiusRatio,
                        0.0,
                        2.0 * Math.PI
                    );

                    // AutoCAD 2021 reads the two as parameters, not as angles.
                    if (endAngle - startAngle < (2.0 * Math.PI) - 1e-9)
                    {
                        whole.StartParam = startAngle;
                        whole.EndParam = endAngle;
                    }

                    return whole.Spline;
                })
            ) { }

        /// <summary>Makes a spline through points, in no drawing.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="knotParam">How its knots are spaced.</param>
        /// <param name="degree">The degree asked for; a spline through points is cubic.</param>
        /// <param name="fitTolerance">How far the curve may pass the points by.</param>
        public Spline(Point3dCollection fitPoints, KnotParameterizationEnum knotParam, int degree, double fitTolerance)
            : base(Fitted(fitPoints, null, null, knotParam, fitTolerance, false)) { }

        /// <summary>Makes a spline through points with the directions of its ends, in no drawing.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The direction at the start.</param>
        /// <param name="endTangent">The direction at the end.</param>
        /// <param name="knotParam">How its knots are spaced.</param>
        /// <param name="degree">The degree asked for.</param>
        /// <param name="fitTolerance">How far the curve may pass the points by.</param>
        public Spline(
            Point3dCollection fitPoints,
            Vector3d startTangent,
            Vector3d endTangent,
            KnotParameterizationEnum knotParam,
            int degree,
            double fitTolerance
        )
            : base(Fitted(fitPoints, startTangent, endTangent, knotParam, fitTolerance, false)) { }

        /// <summary>Makes a spline through points, open or closed on itself, in no drawing.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="isPeriodic">Whether it closes on itself smoothly.</param>
        /// <param name="knotParam">How its knots are spaced.</param>
        /// <param name="degree">The degree asked for.</param>
        /// <param name="fitTolerance">How far the curve may pass the points by.</param>
        public Spline(
            Point3dCollection fitPoints,
            bool isPeriodic,
            KnotParameterizationEnum knotParam,
            int degree,
            double fitTolerance
        )
            : base(Fitted(fitPoints, null, null, knotParam, fitTolerance, isPeriodic)) { }

        /// <summary>Makes a spline through points with the directions of its ends, in no drawing.</summary>
        /// <param name="point">The points.</param>
        /// <param name="startTangent">The direction at the start.</param>
        /// <param name="endTangent">The direction at the end.</param>
        /// <param name="order">The order asked for.</param>
        /// <param name="fitTolerance">How far the curve may pass the points by.</param>
        public Spline(
            Point3dCollection point,
            Vector3d startTangent,
            Vector3d endTangent,
            int order,
            double fitTolerance
        )
            : base(Fitted(point, startTangent, endTangent, KnotParameterizationEnum.Chord, fitTolerance, false)) { }

        /// <summary>Makes a spline through points, in no drawing.</summary>
        /// <param name="point">The points.</param>
        /// <param name="order">The order asked for.</param>
        /// <param name="fitTolerance">How far the curve may pass the points by.</param>
        public Spline(Point3dCollection point, int order, double fitTolerance)
            : base(Fitted(point, null, null, KnotParameterizationEnum.Chord, fitTolerance, false)) { }

        /// <summary>
        /// Makes a spline of control points, in no drawing. As AutoCAD, what does not make one (too few knots, weights of
        /// another number) makes a spline of no points.
        /// </summary>
        /// <param name="degree">The degree.</param>
        /// <param name="rational">Whether it has weights.</param>
        /// <param name="closed">Whether it is closed.</param>
        /// <param name="periodic">Whether it is periodic.</param>
        /// <param name="controlPoints">The control points.</param>
        /// <param name="knots">The knots, as many as the points and the degree and one.</param>
        /// <param name="weights">A weight to each point of a rational spline.</param>
        /// <param name="controlPointTolerance">The tolerance of the control points.</param>
        /// <param name="knotTolerance">The tolerance of the knots.</param>
        public Spline(
            int degree,
            bool rational,
            bool closed,
            bool periodic,
            Point3dCollection controlPoints,
            DoubleCollection knots,
            DoubleCollection weights,
            double controlPointTolerance,
            double knotTolerance
        )
            : base(
                Or(() =>
                    new DxfSpline(
                        degree,
                        rational,
                        closed,
                        periodic,
                        Points(controlPoints),
                        Numbers(knots),
                        rational ? Numbers(weights) : null,
                        controlPointTolerance,
                        knotTolerance
                    )
                )
            ) { }

        private protected Spline(DxfEntity own)
            : base(own) { }

        internal Spline(Database database, ulong handle)
            : base(database, handle) { }

        // The spline the members read: of a helix, the one of its shape.
        private protected virtual DxfSpline Own => (DxfSpline)Dxf;

        // Writes into the spline; a helix takes no write of a spline's.
        private void Write(Action<DxfSpline> write)
        {
            if (Dxf is not DxfSpline)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            Change<DxfSpline>(write);
        }

        // A write AutoCAD 2021 answers with a status and does not throw from.
        private ErrorStatus Try(Action<DxfSpline> write)
        {
            try
            {
                Write(write);
                return ErrorStatus.OK;
            }
            catch (Exception refused) when (refused.ErrorStatus == ErrorStatus.InvalidInput)
            {
                return ErrorStatus.GeneralModelingFailure;
            }
        }

        // A write AutoCAD 2021 refuses with eGeneralModelingFailure.
        private void Model(Action<DxfSpline> write)
        {
            if (Try(write) != ErrorStatus.OK)
            {
                throw new Exception(ErrorStatus.GeneralModelingFailure);
            }
        }

        // As AutoCAD 2021 gives the direction of an end: of length 1 where one was given, none where it was left to the fit.
        internal static Vector3d Tangent(bool given, GeoVector3 way)
        {
            Vector3d found = Wrapping.From(way);
            return given && found.Length > 0.0 ? found.GetNormal() : new Vector3d(0.0, 0.0, 0.0);
        }

        // What only a spline with fit points has.
        private DxfSpline Fit() => Own.HasFitData ? Own : throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Gets the degree.</summary>
        public int Degree => Own.Degree;

        /// <summary>Gets the number of control points.</summary>
        public int NumControlPoints => Own.NumControlPoints;

        /// <summary>Gets the number of fit points.</summary>
        public int NumFitPoints => Own.NumFitPoints;

        /// <summary>Gets whether the spline keeps the points it was fitted through.</summary>
        public bool HasFitData => Own.HasFitData;

        /// <summary>Gets whether the spline is of nothing.</summary>
        public bool IsNull => Own.IsNull;

        /// <summary>Gets whether the spline lies in one plane.</summary>
        public override bool IsPlanar => Own.IsPlanar;

        /// <summary>Gets whether the spline has weights.</summary>
        public bool IsRational => Own.IsRational;

        /// <summary>Gets or sets whether the spline is given by its fit points or its control points.</summary>
        public SplineType Type
        {
            get => (SplineType)Own.Type;
            set
            {
                if (value == SplineType.ControlPoints)
                {
                    Write(s => s.PurgeFitData());
                }
                else if (!Own.HasFitData)
                {
                    Model(s => s.FitData = s.FitData);
                }
            }
        }

        /// <summary>Gets or sets how far the curve may pass its fit points by.</summary>
        /// <exception cref="Runtime.Exception">eNotApplicable without fit points.</exception>
        public double FitTolerance
        {
            get => Fit().FitTolerance;
            set
            {
                Fit();
                Model(s => s.FitTolerance = value);
            }
        }

        /// <summary>Gets the direction at the start of a fit spline, none where it was left to the fit.</summary>
        public Vector3d StartFitTangent => Tangent(Fit().FitData.TangentsExist, Fit().StartFitTangent);

        /// <summary>Gets the direction at the end of a fit spline.</summary>
        public Vector3d EndFitTangent => Tangent(Fit().FitData.TangentsExist, Fit().EndFitTangent);

        /// <summary>Gets or sets the control points, knots and weights, all at once.</summary>
        public NurbsData NurbsData
        {
            get => new NurbsData(Own.NurbsData);
            set => Write(s => s.NurbsData = value.Own());
        }

        /// <summary>Gets or sets the fit points and what they are fitted with.</summary>
        /// <exception cref="Runtime.Exception">eNotApplicable for a get without fit points.</exception>
        public FitData FitData
        {
            get => new FitData(Fit().FitData);
            set => Write(s => s.FitData = value.Own());
        }

        /// <summary>Gets a control point.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>The point.</returns>
        public Point3d GetControlPointAt(int index) => Wrapping.From(Wrapping.Made(() => Own.GetControlPointAt(index)));

        /// <summary>Moves a control point.</summary>
        /// <param name="index">From 0.</param>
        /// <param name="point">Where it goes.</param>
        public void SetControlPointAt(int index, Point3d point) =>
            Model(s => s.SetControlPointAt(index, Wrapping.To(point)));

        /// <summary>Gets a fit point.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>The point.</returns>
        public Point3d GetFitPointAt(int index) => Wrapping.From(Wrapping.Made(() => Own.GetFitPointAt(index)));

        /// <summary>Moves a fit point; the curve follows.</summary>
        /// <param name="index">From 0.</param>
        /// <param name="point">Where it goes.</param>
        public void SetFitPointAt(int index, Point3d point)
        {
            Fit();
            Model(s => s.SetFitPointAt(index, Wrapping.To(point)));
        }

        /// <summary>Puts a fit point in.</summary>
        /// <param name="index">Before which, from 0.</param>
        /// <param name="point">The point.</param>
        public void InsertFitPointAt(int index, Point3d point) =>
            Model(s => s.InsertFitPointAt(index, Wrapping.To(point)));

        /// <summary>Takes a fit point out.</summary>
        /// <param name="index">From 0.</param>
        public void RemoveFitPointAt(int index) => Model(s => s.RemoveFitPointAt(index));

        /// <summary>Gets the weight of a control point; -1 where the spline has none, as AutoCAD.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>The weight.</returns>
        public double WeightAt(int index) => Own.IsRational ? Wrapping.Made(() => Own.WeightAt(index)) : -1.0;

        /// <summary>Sets the weight of a control point.</summary>
        /// <param name="index">From 0.</param>
        /// <param name="weight">Above 0.</param>
        public void SetWeightAt(int index, double weight) => Model(s => s.SetWeightAt(index, weight));

        /// <summary>Puts a control point in at a knot.</summary>
        /// <param name="knotParam">The knot.</param>
        /// <param name="controlPoint">The point.</param>
        /// <param name="weight">Its weight.</param>
        /// <returns>eOk, or eGeneralModelingFailure where it cannot be.</returns>
        public ErrorStatus InsertControlPointAt(double knotParam, Point3d controlPoint, double weight) =>
            Try(s => s.InsertControlPointAt(knotParam, Wrapping.To(controlPoint), weight));

        /// <summary>Takes a control point out.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>eOk, or eGeneralModelingFailure for no such point.</returns>
        public ErrorStatus RemoveControlPointAt(int index) => Try(s => s.RemoveControlPointAt(index));

        /// <summary>Adds a knot, the curve as it was.</summary>
        /// <param name="value">The parameter.</param>
        public void InsertKnot(double value) => Model(s => s.InsertKnot(value));

        /// <summary>Raises the degree, the curve as it was; the fit points are forgotten, as AutoCAD 2021 does.</summary>
        /// <param name="newDegree">The degree, from its own upwards.</param>
        public void ElevateDegree(int newDegree) =>
            Model(s =>
            {
                s.ElevateDegree(newDegree);
                s.PurgeFitData();
            });

        /// <summary>Moves the point at a parameter and sets the derivative there.</summary>
        /// <param name="param">The parameter.</param>
        /// <param name="point">Where the point goes.</param>
        /// <param name="deriv">The derivative.</param>
        /// <returns>eOk, or eGeneralModelingFailure where it cannot be.</returns>
        public ErrorStatus ModifyPositionAndTangent(double param, Point3d point, Vector3d deriv) =>
            Try(s => s.ModifyPositionAndTangent(param, Wrapping.To(point), Wrapping.To(deriv)));

        /// <summary>Forgets the fit points, the curve kept by its control points.</summary>
        public void PurgeFitData() => Write(s => s.PurgeFitData());

        /// <summary>Takes the curve's control points as they are and forgets the fit points.</summary>
        public void UpdateFitData() => Write(s => s.UpdateFitData());

        /// <summary>Makes the spline again with another degree and number of control points.</summary>
        /// <param name="degree">The degree.</param>
        /// <param name="numCtrlPts">The number of control points.</param>
        /// <returns>eOk, or eGeneralModelingFailure where it cannot be.</returns>
        public ErrorStatus Rebuild(int degree, int numCtrlPts) => Try(s => s.Rebuild(degree, numCtrlPts));

        /// <summary>
        /// Gets a lightweight polyline of lines near the spline, in no drawing, as AutoCAD 2021 does with PLINETYPE 2; a 3D
        /// polyline of a spline that is not flat.
        /// </summary>
        /// <returns>The polyline.</returns>
        public Curve ToPolyline() => Polyline(s => s.ToPolyline(false, true));

        /// <summary>Gets a polyline near the spline.</summary>
        /// <param name="bConvertAsArcs">Whether arcs are used.</param>
        /// <param name="bToLWPolyline">Whether a lightweight polyline is made.</param>
        /// <returns>The polyline.</returns>
        public Curve ToPolyline(bool bConvertAsArcs, bool bToLWPolyline) =>
            Polyline(s => s.ToPolyline(bConvertAsArcs, bToLWPolyline));

        /// <summary>Gets a polyline of so many vertices near the spline.</summary>
        /// <param name="numOfVertices">How many.</param>
        /// <returns>The polyline.</returns>
        public Curve ToPolyline(uint numOfVertices) => Polyline(s => s.ToPolyline((int)numOfVertices, false, true));

        /// <summary>Gets a polyline of so many vertices near the spline.</summary>
        /// <param name="numOfVertices">How many.</param>
        /// <param name="bConvertAsArcs">Whether arcs are used.</param>
        /// <param name="bToLWPolyline">Whether a lightweight polyline is made.</param>
        /// <returns>The polyline.</returns>
        public Curve ToPolyline(uint numOfVertices, bool bConvertAsArcs, bool bToLWPolyline) =>
            Polyline(s => s.ToPolyline((int)numOfVertices, bConvertAsArcs, bToLWPolyline));

        /// <summary>Gets a polyline within a precision of the spline.</summary>
        /// <param name="precision">0 to 99, the finer the higher.</param>
        /// <returns>The polyline.</returns>
        public Curve ToPolylineWithPrecision(int precision) =>
            Polyline(s => s.ToPolylineWithPrecision(precision, false, true));

        /// <summary>Gets a polyline within a precision of the spline.</summary>
        /// <param name="precision">0 to 99.</param>
        /// <param name="bConvertAsArcs">Whether arcs are used.</param>
        /// <param name="bToLWPolyline">Whether a lightweight polyline is made.</param>
        /// <returns>The polyline.</returns>
        public Curve ToPolylineWithPrecision(int precision, bool bConvertAsArcs, bool bToLWPolyline) =>
            Polyline(s => s.ToPolylineWithPrecision(precision, bConvertAsArcs, bToLWPolyline));

        private Curve Polyline(Func<DxfSpline, DxfCurve> make) => (Curve)Detached(Wrapping.Made(() => make(Own)));

        internal static List<GeoPoint3> Points(Point3dCollection points)
        {
            ArgumentNullException.ThrowIfNull(points);
            var found = new List<GeoPoint3>();

            foreach (Point3d point in points)
            {
                found.Add(Wrapping.To(point));
            }

            return found;
        }

        private static List<double> Numbers(DoubleCollection numbers)
        {
            var found = new List<double>();

            for (int i = 0; i < (numbers?.Count ?? 0); i++)
            {
                found.Add(numbers[i]);
            }

            return found;
        }

        // As AutoCAD 2021, what does not make a spline makes one of no points.
        private static DxfSpline Or(Func<DxfSpline> make)
        {
            try
            {
                return make();
            }
            catch (ArgumentException)
            {
                return new DxfSpline();
            }
            catch (InvalidOperationException)
            {
                return new DxfSpline();
            }
        }

        // AutoCAD 2021 spaces a custom parameterization by the chords; the library refuses it.
        internal static DxfKnotParameterizationEnum Knots(KnotParameterizationEnum knots) =>
            knots == KnotParameterizationEnum.CustomParameterization
                ? DxfKnotParameterizationEnum.Chord
                : (DxfKnotParameterizationEnum)(int)knots;

        private static DxfSpline Fitted(
            Point3dCollection points,
            Vector3d? start,
            Vector3d? end,
            KnotParameterizationEnum knots,
            double tolerance,
            bool periodic
        )
        {
            List<GeoPoint3> through = Points(points);
            return Or(() =>
            {
                var spline = new DxfSpline();
                var data = new DxfFitData(through, 3, tolerance) { KnotParam = Knots(knots), Periodic = periodic };

                if (start is Vector3d first && end is Vector3d last)
                {
                    data.StartTangent = Wrapping.To(first);
                    data.EndTangent = Wrapping.To(last);
                    data.TangentsExist = true;
                }

                spline.FitData = data;
                return spline;
            });
        }
    }

    /// <summary>The control points, knots and weights of a spline, as AutoCAD's <c>NurbsData</c>.</summary>
    public struct NurbsData
    {
        private readonly Point3d[] _points;
        private readonly double[] _knots;
        private readonly double[] _weights;

        internal NurbsData(DxfNurbsData data)
        {
            Degree = data.Degree;
            Rational = data.Rational;
            Closed = data.Closed;
            Periodic = data.Periodic;
            ControlPointTolerance = data.ControlPointTolerance;
            KnotTolerance = data.KnotTolerance;
            IReadOnlyList<GeoPoint3> points = data.GetControlPoints();
            _points = new Point3d[points.Count];

            for (int i = 0; i < _points.Length; i++)
            {
                _points[i] = Wrapping.From(points[i]);
            }

            _knots = new List<double>(data.GetKnots()).ToArray();
            _weights = new List<double>(data.GetWeights()).ToArray();
        }

        /// <summary>Gets the degree.</summary>
        public int Degree { get; }

        /// <summary>Gets whether there are weights.</summary>
        public bool Rational { get; }

        /// <summary>Gets whether the spline is closed.</summary>
        public bool Closed { get; }

        /// <summary>Gets whether the spline is periodic.</summary>
        public bool Periodic { get; }

        /// <summary>Gets the tolerance of the control points.</summary>
        public double ControlPointTolerance { get; }

        /// <summary>Gets the tolerance of the knots.</summary>
        public double KnotTolerance { get; }

        /// <summary>Gets the control points.</summary>
        /// <returns>A new list; null of a value made of nothing.</returns>
        public Point3dCollection GetControlPoints() => _points == null ? null : new Point3dCollection(_points);

        /// <summary>Gets the knots.</summary>
        /// <returns>A new list; null of a value made of nothing.</returns>
        public DoubleCollection GetKnots() => _knots == null ? null : new DoubleCollection(_knots);

        /// <summary>Gets the weights, none of a spline that is not rational.</summary>
        /// <returns>A new list; null of a value made of nothing.</returns>
        public DoubleCollection GetWeights() => _weights == null ? null : new DoubleCollection(_weights);

        /// <summary>Gets whether another has the same data.</summary>
        /// <param name="other">The other.</param>
        /// <returns>True where it has.</returns>
        public bool IsEqualTo(NurbsData other) => IsEqualTo(other, Tolerance.Global);

        /// <summary>Gets whether another has the same data within a tolerance.</summary>
        /// <param name="other">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it has.</returns>
        public bool IsEqualTo(NurbsData other, Tolerance tolerance) =>
            Own().IsEqualTo(other.Own(), new GeometryHelper.Tolerance(tolerance.EqualPoint, tolerance.EqualVector));

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is NurbsData other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Degree, _points?.Length, _knots?.Length);

        /// <summary>Gets whether two have the same data.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they have.</returns>
        public static bool operator ==(NurbsData a, NurbsData b) => a.IsEqualTo(b);

        /// <summary>Gets whether two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they do.</returns>
        public static bool operator !=(NurbsData a, NurbsData b) => !a.IsEqualTo(b);

        internal DxfNurbsData Own()
        {
            var points = new List<GeoPoint3>();

            foreach (Point3d point in _points ?? Array.Empty<Point3d>())
            {
                points.Add(Wrapping.To(point));
            }

            return new DxfNurbsData(
                Degree,
                Rational,
                Closed,
                Periodic,
                points,
                _knots ?? Array.Empty<double>(),
                _weights,
                ControlPointTolerance,
                KnotTolerance
            );
        }
    }

    /// <summary>The fit points of a spline and what they are fitted with, as AutoCAD's <c>FitData</c>.</summary>
    public struct FitData
    {
        private readonly Point3d[] _points;

        /// <summary>Makes data of no points.</summary>
        public FitData()
        {
            _points = null;
        }

        internal FitData(DxfFitData data)
        {
            IReadOnlyList<GeoPoint3> points = data.GetFitPoints();
            _points = new Point3d[points.Count];

            for (int i = 0; i < _points.Length; i++)
            {
                _points[i] = Wrapping.From(points[i]);
            }

            Degree = data.Degree;
            FitTolerance = data.FitTolerance;
            StartTangent = Spline.Tangent(data.TangentsExist, data.StartTangent);
            EndTangent = Spline.Tangent(data.TangentsExist, data.EndTangent);
            TangentsExist = true;
            KnotParam = (KnotParameterizationEnum)(int)data.KnotParam;
            Periodic = data.Periodic;
        }

        /// <summary>Gets or sets the degree.</summary>
        public int Degree { get; set; }

        /// <summary>Gets or sets how far the curve may pass the points by.</summary>
        public double FitTolerance { get; set; }

        /// <summary>Gets or sets the direction at the start.</summary>
        public Vector3d StartTangent { get; set; }

        /// <summary>Gets or sets the direction at the end.</summary>
        public Vector3d EndTangent { get; set; }

        /// <summary>Gets or sets whether the directions of the ends are given.</summary>
        public bool TangentsExist { get; set; }

        /// <summary>Gets or sets how the knots are spaced.</summary>
        public KnotParameterizationEnum KnotParam { get; set; }

        /// <summary>Gets or sets whether the spline closes on itself smoothly.</summary>
        public bool Periodic { get; set; }

        /// <summary>Gets the fit points.</summary>
        /// <returns>A new list.</returns>
        public Point3dCollection GetFitPoints() => new Point3dCollection(_points ?? Array.Empty<Point3d>());

        /// <summary>Gets whether another has the same data.</summary>
        /// <param name="other">The other.</param>
        /// <returns>True where it has.</returns>
        public bool IsEqualTo(FitData other) => IsEqualTo(other, Tolerance.Global);

        /// <summary>Gets whether another has the same data within a tolerance.</summary>
        /// <param name="other">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it has.</returns>
        public bool IsEqualTo(FitData other, Tolerance tolerance) =>
            Own().IsEqualTo(other.Own(), new GeometryHelper.Tolerance(tolerance.EqualPoint, tolerance.EqualVector));

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is FitData other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Degree, _points?.Length);

        /// <summary>Gets whether two have the same data.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they have.</returns>
        public static bool operator ==(FitData a, FitData b) => a.IsEqualTo(b);

        /// <summary>Gets whether two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they do.</returns>
        public static bool operator !=(FitData a, FitData b) => !a.IsEqualTo(b);

        internal DxfFitData Own()
        {
            var points = new List<GeoPoint3>();

            foreach (Point3d point in _points ?? Array.Empty<Point3d>())
            {
                points.Add(Wrapping.To(point));
            }

            return new DxfFitData(points, Degree, FitTolerance)
            {
                StartTangent = Wrapping.To(StartTangent),
                EndTangent = Wrapping.To(EndTangent),
                // AutoCAD's data always says the tangents are there: none of no length is one.
                TangentsExist = TangentsExist && (StartTangent.Length > 0.0 || EndTangent.Length > 0.0),
                KnotParam = Spline.Knots(KnotParam),
                Periodic = Periodic,
            };
        }
    }

    /// <summary>A helix, as AutoCAD's <c>Helix</c>: a spline given by its axis, radii and turns.</summary>
    public class Helix : Spline
    {
        /// <summary>Makes a helix of one turn of radius 1 about the Z axis, in no drawing.</summary>
        public Helix()
            : base(
                (DxfEntity)
                    new DxfHelix(
                        new GeoPoint3(0.0, 0.0, 0.0),
                        new GeoPoint3(1.0, 0.0, 0.0),
                        new GeoVector3(0.0, 0.0, 1.0),
                        1.0,
                        1.0,
                        1.0
                    )
            ) { }

        internal Helix(Database database, ulong handle)
            : base(database, handle) { }

        private DxfHelix Coil => (DxfHelix)Dxf;

        private protected override DxfSpline Own => Wrapping.Made(() => Coil.Spline);

        /// <summary>Gets or sets the direction of the axis.</summary>
        public Vector3d AxisVector
        {
            get => Wrapping.From(Coil.AxisVector);
            set => Change<DxfHelix>(h => h.AxisVector = Wrapping.To(value));
        }

        /// <summary>Gets or sets the radius at the start.</summary>
        public double BaseRadius
        {
            get => Coil.BaseRadius;
            set => Change<DxfHelix>(h => h.BaseRadius = value);
        }

        /// <summary>Gets or sets the radius at the end.</summary>
        public double TopRadius
        {
            get => Coil.TopRadius;
            set => Change<DxfHelix>(h => h.TopRadius = value);
        }

        /// <summary>Gets or sets the number of turns.</summary>
        public double Turns
        {
            get => Coil.Turns;
            set => Change<DxfHelix>(h => h.Turns = value);
        }

        /// <summary>Gets or sets the height of one turn.</summary>
        public double TurnHeight
        {
            get => Coil.TurnHeight;
            set => Change<DxfHelix>(h => h.TurnHeight = value);
        }

        /// <summary>Gets or sets the height of the helix.</summary>
        public double Height
        {
            get => Coil.Height;
            set => Change<DxfHelix>(h => h.Height = value);
        }

        /// <summary>Gets or sets whether it turns counter-clockwise seen from the end of the axis.</summary>
        public bool Twist
        {
            get => Coil.CounterClockwise;
            set => Change<DxfHelix>(h => h.CounterClockwise = value);
        }

        /// <summary>Gets or sets which of the values stays where another is changed.</summary>
        public ConstrainType Constrain
        {
            get => (ConstrainType)Coil.Constrain;
            set => Change<DxfHelix>(h => h.Constrain = (DxfHelixConstraint)value);
        }

        /// <summary>Gets the length.</summary>
        public double TotalLength => Wrapping.Made(() => Coil.GetDistanceAtParameter(Coil.EndParam));

        /// <summary>Gets the point of the axis level with the start.</summary>
        /// <returns>The point.</returns>
        public Point3d GetAxisPoint() => Wrapping.From(Coil.AxisBasePoint);

        /// <summary>Gets or sets the start.</summary>
        public override Point3d StartPoint
        {
            get => Wrapping.From(Coil.StartPoint);
            set => Change<DxfHelix>(h => h.StartPoint = Wrapping.To(value));
        }
    }
}
