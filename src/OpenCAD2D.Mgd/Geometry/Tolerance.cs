namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// How near counts as equal: <see cref="EqualPoint"/> for the distance between two points, in drawing units, and
    /// <see cref="EqualVector"/> for directions and factors, as AutoCAD's <c>Tolerance</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="Global"/> is 1e-10 for points and 1e-12 for vectors, and belongs to the tools: what a tool sets there
    /// changes how the points, vectors and matrices of this library compare, and nothing of OpenCAD2D itself.
    /// </remarks>
    public struct Tolerance
    {
        /// <summary>Makes a tolerance. The vectors' comes first: <c>new Tolerance(1e-12, 1e-10)</c> is the default.</summary>
        /// <param name="equalVector">For directions and factors.</param>
        /// <param name="equalPoint">For the distance between points, in drawing units.</param>
        public Tolerance(double equalVector, double equalPoint)
        {
            EqualVector = equalVector;
            EqualPoint = equalPoint;
        }

        /// <summary>Gets or sets the tolerance every comparison without one of its own takes.</summary>
        public static Tolerance Global { get; set; } = new(1e-12, 1e-10);

        /// <summary>Gets how far apart two points may be and still be one, in drawing units.</summary>
        public double EqualPoint { get; }

        /// <summary>Gets how far apart two vectors may be and still be one.</summary>
        public double EqualVector { get; }
    }
}
