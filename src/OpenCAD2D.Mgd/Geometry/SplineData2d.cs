using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>What a NURBS curve of the plane is made of, as AutoCAD's <c>NurbCurve2dData</c>.</summary>
    public struct NurbCurve2dData
    {
        internal NurbCurve2dData(
            int degree,
            KnotCollection knots,
            Point2dCollection controlPoints,
            DoubleCollection weights,
            bool rational,
            bool periodic
        )
        {
            Degree = degree;
            Knots = knots;
            ControlPoints = controlPoints;
            Weights = weights;
            Rational = rational;
            Periodic = periodic;
        }

        /// <summary>Gets the degree.</summary>
        public int Degree { get; }

        /// <summary>Gets the knots.</summary>
        public KnotCollection Knots { get; }

        /// <summary>Gets the control points.</summary>
        public Point2dCollection ControlPoints { get; }

        /// <summary>Gets the weights; none where it is not rational.</summary>
        public DoubleCollection Weights { get; }

        /// <summary>Gets whether it has weights.</summary>
        public bool Rational { get; }

        /// <summary>Gets whether it goes round without end.</summary>
        public bool Periodic { get; }

        /// <summary>Whether two hold the same lists.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(NurbCurve2dData a, NurbCurve2dData b) => a.IsEqualTo(b);

        /// <summary>Whether two do not hold the same lists.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(NurbCurve2dData a, NurbCurve2dData b) => !a.IsEqualTo(b);

        /// <summary>Whether another holds the very same lists, not lists that are alike.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(NurbCurve2dData a) =>
            Degree == a.Degree
            && Periodic == a.Periodic
            && ReferenceEquals(Knots, a.Knots)
            && ReferenceEquals(ControlPoints, a.ControlPoints);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is NurbCurve2dData other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Degree, Periodic, Knots, ControlPoints);
    }

    /// <summary>What a fitted NURBS curve of the plane was fitted from, as AutoCAD's <c>NurbCurve2dFitData</c>.</summary>
    public struct NurbCurve2dFitData
    {
        internal NurbCurve2dFitData(
            Point2dCollection fitPoints,
            Tolerance fitTolerance,
            bool tangentsExist,
            Vector2d startTangent,
            Vector2d endTangent,
            KnotParameterizationEnum knotParam
        )
        {
            FitPoints = fitPoints;
            FitTolerance = fitTolerance;
            TangentsExist = tangentsExist;
            StartTangent = startTangent;
            EndTangent = endTangent;
            KnotParam = knotParam;
        }

        /// <summary>Gets 0, as AutoCAD's reads.</summary>
        public int Degree => 0;

        /// <summary>Gets the fit points.</summary>
        public Point2dCollection FitPoints { get; }

        /// <summary>Gets the tolerance kept with them.</summary>
        public Tolerance FitTolerance { get; }

        /// <summary>Gets true, as AutoCAD's reads for a fitted spline.</summary>
        public bool TangentsExist { get; }

        /// <summary>Gets the tangent given at the start, or nought.</summary>
        public Vector2d StartTangent { get; }

        /// <summary>Gets the tangent given at the end, or nought.</summary>
        public Vector2d EndTangent { get; }

        /// <summary>Gets how the knots were chosen: by the lengths of the chords.</summary>
        public KnotParameterizationEnum KnotParam { get; }

        /// <summary>Whether two hold the same list.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(NurbCurve2dFitData a, NurbCurve2dFitData b) => a.IsEqualTo(b);

        /// <summary>Whether two do not hold the same list.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(NurbCurve2dFitData a, NurbCurve2dFitData b) => !a.IsEqualTo(b);

        /// <summary>Whether another holds the very same list and tangents.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(NurbCurve2dFitData a) =>
            ReferenceEquals(FitPoints, a.FitPoints)
            && StartTangent.IsEqualTo(a.StartTangent)
            && EndTangent.IsEqualTo(a.EndTangent);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is NurbCurve2dFitData other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(FitPoints, StartTangent, EndTangent);
    }
}
