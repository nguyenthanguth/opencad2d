using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>A curve made of control points and knots, as AutoCAD's <c>SplineEntity2d</c>.</summary>
    public abstract class SplineEntity2d : Curve2d
    {
        private protected SplineEntity2d(SplineEntity3d space)
            : base(space) { }

        private protected SplineEntity3d Spline3 => (SplineEntity3d)Space;

        /// <summary>Gets the degree.</summary>
        public int Degree => Spline3.Degree;

        /// <summary>Gets the order: one more than the degree.</summary>
        public int Order => Spline3.Order;

        /// <summary>Gets whether it has weights.</summary>
        public bool IsRational => Spline3.IsRational;

        /// <summary>Gets whether it keeps the points it was fitted through.</summary>
        public bool HasFitData => Spline3.HasFitData;

        /// <summary>Gets how many control points there are.</summary>
        public int NumControlPoints => Spline3.NumberOfControlPoints;

        /// <summary>Gets how many knots there are.</summary>
        public int NumKnots => Spline3.NumberOfKnots;

        /// <summary>Gets a copy of the knots.</summary>
        public KnotCollection Knots => Spline3.Knots;

        /// <summary>Gets the parameter of the start.</summary>
        public double StartParameter => Spline3.StartParameter;

        /// <summary>Gets the parameter of the end.</summary>
        public double EndParameter => Spline3.EndParameter;

        /// <summary>A control point.</summary>
        /// <param name="index">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point2d GetControlPointAt(int index) => Down(Spline3.ControlPointAt(index));

        /// <summary>A knot.</summary>
        /// <param name="index">Its place, from 0.</param>
        /// <returns>The knot.</returns>
        public double GetKnotAt(int index) => Spline3.KnotAt(index);

        /// <summary>Moves a control point.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="point">Where to.</param>
        public void SetControlPointAt(int index, Point2d point) => Spline3.SetControlPointAt(index, Up(point));

        /// <summary>Changes a knot.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="value">The knot.</param>
        public void SetKnotAt(int index, double value) => Spline3.SetKnotAt(index, value);

        /// <summary>How smooth the curve is at a knot.</summary>
        /// <param name="index">The knot's place.</param>
        /// <returns>The degree less the times the knot stands there.</returns>
        public int GetContinuityAtKnot(int index) => Spline3.GetContinuityAtKnot(index);

        /// <summary>How smooth the curve is at a knot.</summary>
        /// <param name="index">The knot's place.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The degree less the times the knot stands there.</returns>
        public int GetContinuityAtKnot(int index, Tolerance tolerance) => Spline3.GetContinuityAtKnot(index, tolerance);

        private protected static Point3dCollection Up(Point2dCollection points)
        {
            var up = new Point3dCollection();
            foreach (Point2d point in points)
            {
                up.Add(Up(point));
            }

            return up;
        }

        private protected static Point2dCollection Down(Point3dCollection points)
        {
            var down = new Point2dCollection();
            foreach (Point3d point in points)
            {
                down.Add(Down(point));
            }

            return down;
        }
    }

    /// <summary>A NURBS curve of the plane, as AutoCAD's <c>NurbCurve2d</c>.</summary>
    public sealed partial class NurbCurve2d : SplineEntity2d
    {
        /// <summary>Makes the straight spline from the origin to (1, 0).</summary>
        public NurbCurve2d()
            : base(new NurbCurve3d()) { }

        /// <summary>Makes the spline of a segment, its parameter the length from the start.</summary>
        /// <param name="linSegment">The segment.</param>
        public NurbCurve2d(LineSegment2d linSegment)
            : base(new NurbCurve3d((LineSegment3d)linSegment.Space)) { }

        /// <summary>Makes the rational spline that is an arc of an ellipse.</summary>
        /// <param name="ellipse">The ellipse.</param>
        public NurbCurve2d(EllipticalArc2d ellipse)
            : base(new NurbCurve3d((EllipticalArc3d)ellipse.Space)) { }

        /// <summary>Makes the spline through points.</summary>
        /// <param name="fitPoints">The points.</param>
        public NurbCurve2d(Point2dCollection fitPoints)
            : base(new NurbCurve3d(Up(fitPoints))) { }

        /// <summary>Makes the spline through points.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTolerance">Kept with them.</param>
        public NurbCurve2d(Point2dCollection fitPoints, Tolerance fitTolerance)
            : base(new NurbCurve3d(Up(fitPoints), fitTolerance)) { }

        /// <summary>Makes the spline through points with tangents at its ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The direction at the start.</param>
        /// <param name="endTangent">The direction at the end.</param>
        /// <param name="startTangentDefined">Whether the first is used.</param>
        /// <param name="endTangentDefined">Whether the second is used.</param>
        public NurbCurve2d(
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            bool startTangentDefined,
            bool endTangentDefined
        )
            : base(
                new NurbCurve3d(Up(fitPoints), Up(startTangent), Up(endTangent), startTangentDefined, endTangentDefined)
            ) { }

        /// <summary>Makes the spline through points with tangents at its ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The direction at the start.</param>
        /// <param name="endTangent">The direction at the end.</param>
        /// <param name="startTangentDefined">Whether the first is used.</param>
        /// <param name="endTangentDefined">Whether the second is used.</param>
        /// <param name="fitTolerance">Kept with them.</param>
        public NurbCurve2d(
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            bool startTangentDefined,
            bool endTangentDefined,
            Tolerance fitTolerance
        )
            : base(
                new NurbCurve3d(
                    Up(fitPoints),
                    Up(startTangent),
                    Up(endTangent),
                    startTangentDefined,
                    endTangentDefined,
                    fitTolerance
                )
            ) { }

        /// <summary>Makes a spline of control points and knots.</summary>
        /// <param name="degree">The degree.</param>
        /// <param name="knots">The knots.</param>
        /// <param name="controlPoints">The control points.</param>
        /// <param name="periodic">Whether it goes round without end.</param>
        public NurbCurve2d(int degree, KnotCollection knots, Point2dCollection controlPoints, bool periodic)
            : base(new NurbCurve3d(degree, knots, Up(controlPoints), periodic)) { }

        /// <summary>Makes a rational spline.</summary>
        /// <param name="degree">The degree.</param>
        /// <param name="knots">The knots.</param>
        /// <param name="controlPoints">The control points.</param>
        /// <param name="weights">One for each control point.</param>
        /// <param name="periodic">Whether it goes round without end.</param>
        public NurbCurve2d(
            int degree,
            KnotCollection knots,
            Point2dCollection controlPoints,
            DoubleCollection weights,
            bool periodic
        )
            : base(new NurbCurve3d(degree, knots, Up(controlPoints), weights, periodic)) { }

        internal NurbCurve2d(NurbCurve3d space)
            : base(space) { }

        private NurbCurve3d Solid => (NurbCurve3d)Space;

        /// <summary>Gets how many points it was fitted through.</summary>
        public int NumFitPoints => Solid.NumFitPoints;

        /// <summary>Gets how many weights there are.</summary>
        public int NumWeights => Solid.NumWeights;

        /// <summary>Gets or sets the tolerance kept with the fit points.</summary>
        public Tolerance FitTolerance
        {
            get => Solid.FitTolerance;
            set => Solid.FitTolerance = value;
        }

        /// <summary>Gets the degree, the knots, the control points and the weights.</summary>
        public NurbCurve2dData DefinitionData
        {
            get
            {
                NurbCurve3dData data = Solid.DefinitionData;
                return new NurbCurve2dData(
                    data.Degree,
                    data.Knots,
                    Down(data.ControlPoints),
                    data.Weights,
                    data.Rational,
                    data.Periodic
                );
            }
        }

        /// <summary>Gets the fit points and the tangents.</summary>
        public NurbCurve2dFitData FitData
        {
            get
            {
                NurbCurve3dFitData data = Solid.FitData;
                return new NurbCurve2dFitData(
                    Down(data.FitPoints),
                    data.FitTolerance,
                    data.TangentsExist,
                    Down(data.StartTangent),
                    Down(data.EndTangent),
                    data.KnotParam
                );
            }
        }

        /// <summary>A fit point.</summary>
        /// <param name="index">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point2d GetFitPointAt(int index) => Down(Solid.GetFitPointAt(index));

        /// <summary>Moves a fit point and fits the spline again.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="point">Where to.</param>
        /// <returns>True.</returns>
        public bool SetFitPointAt(int index, Point2d point) => Solid.SetFitPointAt(index, Up(point));

        /// <summary>Puts a fit point in and fits the spline again.</summary>
        /// <param name="index">The place.</param>
        /// <param name="point">The point.</param>
        /// <returns>True.</returns>
        public bool AddFitPointAt(int index, Point2d point) => Solid.AddFitPointAt(index, Up(point));

        /// <summary>Takes a fit point out and fits the spline again.</summary>
        /// <param name="index">Its place.</param>
        /// <returns>True.</returns>
        public bool DeleteFitPointAt(int index) => Solid.DeleteFitPointAt(index);

        /// <summary>Forgets the fit points.</summary>
        /// <returns>True where there were some.</returns>
        public bool PurgeFitData() => Solid.PurgeFitData();

        /// <summary>A weight.</summary>
        /// <param name="index">Its place.</param>
        /// <returns>The weight.</returns>
        public double GetWeightAt(int index) => Solid.GetWeightAt(index);

        /// <summary>Changes a weight.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="value">The weight.</param>
        public void SetWeightAt(int index, double value) => Solid.SetWeightAt(index, value);

        /// <summary>Gives every control point one weight where there is none.</summary>
        /// <param name="weight">The weight.</param>
        public void MakeRational(double weight) => Solid.MakeRational(weight);

        /// <summary>Puts a knot in.</summary>
        /// <param name="newKnot">The parameter.</param>
        public void InsertKnot(double newKnot) => Solid.InsertKnot(newKnot);

        /// <summary>Keeps the part between two parameters.</summary>
        /// <param name="newStartParameter">The new start.</param>
        /// <param name="newEndParameter">The new end.</param>
        public void HardTrimByParams(double newStartParameter, double newEndParameter) =>
            Solid.HardTrimByParams(newStartParameter, newEndParameter);

        /// <summary>Adds a spline that starts where this one ends.</summary>
        /// <param name="curve">The spline to add.</param>
        public void JoinWith(NurbCurve2d curve) => Solid.JoinWith(curve.Solid);
    }

    /// <summary>A chain of chords of the plane, as AutoCAD's <c>PolylineCurve2d</c>.</summary>
    public sealed class PolylineCurve2d : SplineEntity2d
    {
        /// <summary>Makes the chord from the origin to (1, 0).</summary>
        public PolylineCurve2d()
            : base(new PolylineCurve3d()) { }

        /// <summary>Makes the chain through points.</summary>
        /// <param name="points">The points.</param>
        public PolylineCurve2d(Point2dCollection points)
            : base(new PolylineCurve3d(Up(points))) { }

        /// <summary>Makes a chain with its own knots.</summary>
        /// <param name="knots">One for each point.</param>
        /// <param name="controlPoints">The points.</param>
        public PolylineCurve2d(KnotCollection knots, Point2dCollection controlPoints)
            : base(new PolylineCurve3d(knots, Up(controlPoints))) { }

        /// <summary>Makes a polyline along a curve, no chord further from it than a height.</summary>
        /// <param name="curve">A curve with a start and an end.</param>
        /// <param name="epsilon">The height.</param>
        public PolylineCurve2d(Curve2d curve, double epsilon)
            : base(new PolylineCurve3d(curve.Space, epsilon)) { }

        internal PolylineCurve2d(PolylineCurve3d space)
            : base(space) { }

        /// <summary>Gets how many points the chain goes through.</summary>
        public int NumberOfFitPoints => NumControlPoints;

        /// <summary>A point of the chain.</summary>
        /// <param name="i">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point2d FitPointAt(int i) => GetControlPointAt(i);

        /// <summary>Moves a point of the chain.</summary>
        /// <param name="i">Its place.</param>
        /// <param name="point">Where to.</param>
        public void SetFitPointAt(int i, Point2d point) => SetControlPointAt(i, point);
    }
}
