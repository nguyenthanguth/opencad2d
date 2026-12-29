namespace OpenCAD2D.Geometry
{
    public sealed partial class NurbCurve2d
    {
        /// <summary>Makes a spline through points; AutoCAD takes no notice of the spacing asked here.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The derivative at the start.</param>
        /// <param name="endTangent">The derivative at the end.</param>
        /// <param name="startTangentDefined">Whether the start has one.</param>
        /// <param name="endTangentDefined">Whether the end has one.</param>
        /// <param name="knotParam">Not used.</param>
        public NurbCurve2d(
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            bool startTangentDefined,
            bool endTangentDefined,
            KnotParameterizationEnum knotParam
        )
            : this(fitPoints, startTangent, endTangent, startTangentDefined, endTangentDefined) { }

        /// <summary>Makes a spline through points.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">The derivative at the start.</param>
        /// <param name="endTangent">The derivative at the end.</param>
        /// <param name="startTangentDefined">Whether the start has one.</param>
        /// <param name="endTangentDefined">Whether the end has one.</param>
        /// <param name="knotParam">Not used.</param>
        /// <param name="fitTolerance">Kept; the curve passes through the points.</param>
        public NurbCurve2d(
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            bool startTangentDefined,
            bool endTangentDefined,
            KnotParameterizationEnum knotParam,
            Tolerance fitTolerance
        )
            : this(fitPoints, startTangent, endTangent, startTangentDefined, endTangentDefined, fitTolerance) { }

        /// <summary>Makes a spline through points with the derivative at each given.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTangents">A derivative for each point.</param>
        /// <param name="periodic">Not used.</param>
        public NurbCurve2d(Point2dCollection fitPoints, Vector2dCollection fitTangents, bool periodic)
            : base(new NurbCurve3d(Up(fitPoints), Lifted(fitTangents), periodic)) { }

        /// <summary>Makes a spline through points with the derivative at each given.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTangents">A derivative for each point.</param>
        /// <param name="fitTolerance">Kept.</param>
        /// <param name="periodic">Not used.</param>
        public NurbCurve2d(
            Point2dCollection fitPoints,
            Vector2dCollection fitTangents,
            Tolerance fitTolerance,
            bool periodic
        )
            : base(new NurbCurve3d(Up(fitPoints), Lifted(fitTangents), fitTolerance, periodic)) { }

        /// <summary>Makes the spline of a degree through the points of a polyline.</summary>
        /// <param name="degree">The degree.</param>
        /// <param name="fitPolyline">The points.</param>
        /// <param name="periodic">False.</param>
        public NurbCurve2d(int degree, PolylineCurve2d fitPolyline, bool periodic)
            : base(new NurbCurve3d(degree, (PolylineCurve3d)fitPolyline.Space, periodic)) { }

        /// <summary>Gets whether it was asked to keep what makes its evaluation fast.</summary>
        public bool EvalMode => Solid.EvalMode;

        /// <summary>Gets or sets how the knots of the fit points are spaced.</summary>
        public KnotParameterizationEnum FitKnotParameterization
        {
            get => Solid.FitKnotParameterization;
            set => Solid.FitKnotParameterization = value;
        }

        /// <summary>Sets <see cref="EvalMode"/>.</summary>
        /// <param name="evaluateMode">The mode.</param>
        public void SetEvaluateMode(bool evaluateMode) => Solid.SetEvaluateMode(evaluateMode);

        /// <summary>The derivatives given at the two ends.</summary>
        /// <returns>The start's and the end's.</returns>
        public Vector2d[] GetFitTangents() => System.Array.ConvertAll(Solid.GetFitTangents(), v => Down(v));

        /// <summary>Takes other derivatives at the ends.</summary>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <returns>False where there is no fit data.</returns>
        public bool SetFitTangents(Vector2d startTangent, Vector2d endTangent) =>
            Solid.SetFitTangents(Up(startTangent), Up(endTangent));

        /// <summary>Takes points to pass through and the derivatives at the ends.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        public void SetFitData(Point2dCollection fitPoints, Vector2d startTangent, Vector2d endTangent) =>
            Solid.SetFitData(Up(fitPoints), Up(startTangent), Up(endTangent));

        /// <summary>Takes points to pass through.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="fitTolerance">Kept.</param>
        public void SetFitData(
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            Tolerance fitTolerance
        ) => Solid.SetFitData(Up(fitPoints), Up(startTangent), Up(endTangent), fitTolerance);

        /// <summary>Takes points to pass through, their knots spaced as asked.</summary>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="knotParam">Chord, square root of chord, or uniform.</param>
        /// <param name="fitTolerance">Kept.</param>
        public void SetFitData(
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            KnotParameterizationEnum knotParam,
            Tolerance fitTolerance
        ) => Solid.SetFitData(Up(fitPoints), Up(startTangent), Up(endTangent), knotParam, fitTolerance);

        /// <summary>Takes points to pass through at the knots given.</summary>
        /// <param name="fitKnots">A knot for each point.</param>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="periodic">Closed.</param>
        public void SetFitData(
            KnotCollection fitKnots,
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            bool periodic
        ) => Solid.SetFitData(fitKnots, Up(fitPoints), Up(startTangent), Up(endTangent), periodic);

        /// <summary>Takes points to pass through at the knots given.</summary>
        /// <param name="fitKnots">A knot for each point.</param>
        /// <param name="fitPoints">The points.</param>
        /// <param name="startTangent">At the start.</param>
        /// <param name="endTangent">At the end.</param>
        /// <param name="fitTolerance">Kept.</param>
        /// <param name="periodic">Closed.</param>
        public void SetFitData(
            KnotCollection fitKnots,
            Point2dCollection fitPoints,
            Vector2d startTangent,
            Vector2d endTangent,
            Tolerance fitTolerance,
            bool periodic
        ) => Solid.SetFitData(fitKnots, Up(fitPoints), Up(startTangent), Up(endTangent), fitTolerance, periodic);

        /// <summary>Takes points to pass through.</summary>
        /// <param name="degree">Not used.</param>
        /// <param name="fitPoints">The points.</param>
        public void SetFitData(int degree, Point2dCollection fitPoints) => Solid.SetFitData(degree, Up(fitPoints));

        /// <summary>Takes points to pass through.</summary>
        /// <param name="degree">Not used.</param>
        /// <param name="fitPoints">The points.</param>
        /// <param name="fitTolerance">Kept.</param>
        public void SetFitData(int degree, Point2dCollection fitPoints, Tolerance fitTolerance) =>
            Solid.SetFitData(degree, Up(fitPoints), fitTolerance);

        /// <summary>Writes the same curve with a degree higher.</summary>
        /// <param name="plusDegree">How much higher.</param>
        public void ElevateDegree(int plusDegree) => Solid.ElevateDegree(plusDegree);

        /// <summary>Closes a spline that keeps its fit points; a closed or periodic spline stays as it is.</summary>
        /// <exception cref="Runtime.Exception">
        /// eNotImplementedYet for an open spline of control points alone, see <see cref="NurbCurve3d.MakeClosed"/>.
        /// </exception>
        public void MakeClosed() => Solid.MakeClosed();

        /// <summary>As <see cref="MakeClosed"/>: the spline is closed, not periodic.</summary>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for an open spline of control points alone.</exception>
        public void MakePeriodic() => Solid.MakePeriodic();

        /// <summary>Opens a closed or periodic spline.</summary>
        public void MakeOpen() => Solid.MakeOpen();

        /// <summary>Writes a periodic spline as a clamped one.</summary>
        public void MakeNonPeriodic() => Solid.MakeNonPeriodic();

        /// <summary>Puts a knot in without changing the curve.</summary>
        /// <param name="newKnot">The knot.</param>
        public void AddKnot(double newKnot) => Solid.AddKnot(newKnot);

        /// <summary>Puts a knot and a control point in.</summary>
        /// <param name="newKnot">The knot.</param>
        /// <param name="point">The control point.</param>
        /// <param name="weight">Its weight.</param>
        public void AddControlPointAt(double newKnot, Point2d point, double weight) =>
            Solid.AddControlPointAt(newKnot, Up(point), weight);

        /// <summary>Takes a control point and a knot out.</summary>
        /// <param name="index">The place of the control point.</param>
        public void DeleteControlPointAt(int index) => Solid.DeleteControlPointAt(index);

        /// <summary>The knots where the derivative jumps.</summary>
        /// <returns>The parameters.</returns>
        public DoubleCollection GetParametersOfC1Discontinuity() => Solid.GetParametersOfC1Discontinuity();

        /// <summary>The knots where the derivative jumps.</summary>
        /// <param name="tolerance">How alike is the same.</param>
        /// <returns>The parameters.</returns>
        public DoubleCollection GetParametersOfC1Discontinuity(Tolerance tolerance) =>
            Solid.GetParametersOfC1Discontinuity(tolerance);

        /// <summary>The knots where the direction jumps.</summary>
        /// <returns>The parameters.</returns>
        public DoubleCollection GetParametersOfG1Discontinuity() => Solid.GetParametersOfG1Discontinuity();

        /// <summary>The knots where the direction jumps.</summary>
        /// <param name="tolerance">How alike is the same.</param>
        /// <returns>The parameters.</returns>
        public DoubleCollection GetParametersOfG1Discontinuity(Tolerance tolerance) =>
            Solid.GetParametersOfG1Discontinuity(tolerance);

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
