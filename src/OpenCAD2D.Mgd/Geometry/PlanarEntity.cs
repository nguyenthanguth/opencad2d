using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A plane, bounded or not, as AutoCAD's <c>PlanarEntity</c>: a point of it, the two directions its own coordinates are
    /// counted in, and its normal.
    /// </summary>
    /// <remarks>
    /// The two directions are kept as they were given: of any length, and at any angle to each other. The normal is of length
    /// 1; where the two run one way, or one has no length, it is nought and what is measured from it is NaN, as AutoCAD's.
    /// </remarks>
    public abstract partial class PlanarEntity : ICloneable, IDisposable
    {
        private Point3d _origin;
        private Vector3d _u;
        private Vector3d _v;
        private Vector3d _normal;
        private bool _disposed;

        private protected PlanarEntity() => Put(default, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis);

        /// <summary>Gets the normal.</summary>
        public Vector3d Normal => Live(_normal);

        /// <summary>Gets the point the plane's own coordinates count from.</summary>
        public Point3d PointOnPlane => Live(_origin);

        /// <summary>Gets the plane as A x + B y + C z + D = 0, (A, B, C) its normal.</summary>
        public PlanarEquationCoefficients Coefficients =>
            new(Normal.X, Normal.Y, Normal.Z, -Normal.DotProduct(PointOnPlane.GetAsVector()));

        /// <summary>
        /// The plane's point, its first direction made of length 1, and the direction square to it in the plane. As
        /// AutoCAD 2021's, the Z axis of what it gives is the zero vector: take <see cref="Normal"/>.
        /// </summary>
        /// <returns>The coordinate system.</returns>
        public CoordinateSystem3d GetCoordinateSystem()
        {
            Vector3d x = Live(_u).GetNormal();
            return new CoordinateSystem3d(_origin, x, _normal.CrossProduct(_u).GetNormal(), default);
        }

        /// <summary>Whether two planes face one way or opposite ways, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="otherPlanarEntity">The other plane.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(PlanarEntity otherPlanarEntity) => IsParallelTo(otherPlanarEntity, Tolerance.Global);

        /// <summary>Whether two planes face one way or opposite ways.</summary>
        /// <param name="otherPlanarEntity">The other plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(PlanarEntity otherPlanarEntity, Tolerance tolerance) =>
            Normal.IsParallelTo(otherPlanarEntity.Normal, tolerance);

        /// <summary>Whether two planes stand square, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="linearEntity">The other plane.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(PlanarEntity linearEntity) => IsPerpendicularTo(linearEntity, Tolerance.Global);

        /// <summary>Whether two planes stand square.</summary>
        /// <param name="linearEntity">The other plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(PlanarEntity linearEntity, Tolerance tolerance) =>
            Normal.IsPerpendicularTo(linearEntity.Normal, tolerance);

        /// <summary>Whether two are one plane, facing either way, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="otherPlanarEntity">The other plane.</param>
        /// <returns>True where they are.</returns>
        public bool IsCoplanarTo(PlanarEntity otherPlanarEntity) => IsCoplanarTo(otherPlanarEntity, Tolerance.Global);

        /// <summary>
        /// Whether two are one plane: parallel, and the other's point within <see cref="Tolerance.EqualPoint"/> of this one.
        /// </summary>
        /// <param name="otherPlanarEntity">The other plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are; never for a plane of no normal.</returns>
        public bool IsCoplanarTo(PlanarEntity otherPlanarEntity, Tolerance tolerance) =>
            Normal.LengthSqrd > 0.0
            && IsParallelTo(otherPlanarEntity, tolerance)
            && Math.Abs(Height(otherPlanarEntity.PointOnPlane)) <= Math.Abs(tolerance.EqualPoint);

        /// <summary>The points of two planes nearest each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="otherPlane">The other plane.</param>
        /// <returns>Two points.</returns>
        public Point3d[] ClosestPointToPlanarEntity(PlanarEntity otherPlane) =>
            ClosestPointToPlanarEntity(otherPlane, Tolerance.Global);

        /// <summary>
        /// A point of this plane and one of another, as near each other as they can be: for parallel planes the other's
        /// <see cref="PointOnPlane"/> and the point of this one under it; for planes that meet, the point of the line they
        /// meet in that is nearest this one's <see cref="PointOnPlane"/>, twice.
        /// </summary>
        /// <param name="otherPlane">The other plane.</param>
        /// <param name="tolerance">The tolerance that says whether they are parallel.</param>
        /// <returns>Two points, this plane's first.</returns>
        public Point3d[] ClosestPointToPlanarEntity(PlanarEntity otherPlane, Tolerance tolerance)
        {
            // AutoCAD 2021 gives two points at the origin where either plane has no normal.
            if (!(Normal.LengthSqrd > 0.0 && otherPlane.Normal.LengthSqrd > 0.0))
            {
                return new Point3d[2];
            }

            Point3d theirs = otherPlane.PointOnPlane;
            if (IsParallelTo(otherPlane, tolerance))
            {
                return new[] { theirs - (Normal * Height(theirs)), theirs };
            }

            // AutoCAD 2021 gives the origin twice where the line the two meet in is too short to have a direction.
            if (Normal.CrossProduct(otherPlane.Normal).Length <= tolerance.EqualVector)
            {
                return new Point3d[2];
            }

            // Along this plane, square to the line of both, until the other plane is reached.
            Vector3d toward = Normal.CrossProduct(Normal.CrossProduct(otherPlane.Normal));
            double way = otherPlane.Normal.DotProduct(theirs - PointOnPlane) / otherPlane.Normal.DotProduct(toward);
            Point3d near = PointOnPlane + (toward * way);
            return new[] { near, near };
        }

        /// <summary>A copy of the plane.</summary>
        /// <returns>The copy.</returns>
        public object Clone()
        {
            Live(0);
            return MemberwiseClone();
        }

        /// <summary>Gives the plane up: what is asked of it afterwards throws.</summary>
        public void Dispose()
        {
            _disposed = true;
            GC.SuppressFinalize(this);
        }

        // The point so many times each of the two directions from nought.
        internal Vector3d Along(double x, double y) => (Live(_u) * x) + (_v * y);

        // How many times each of the two directions make what of a vector lies in the plane.
        internal Vector2d Within(Vector3d vector)
        {
            // Each number from the line square to the other direction, which gives AutoCAD's to the last bit.
            Vector3d across = Live(_u).CrossProduct(_v);
            Vector3d first = _v.CrossProduct(across);
            Vector3d second = across.CrossProduct(_u);
            return new Vector2d(
                vector.DotProduct(first) / _u.DotProduct(first),
                vector.DotProduct(second) / _v.DotProduct(second)
            );
        }

        private protected void Put(Point3d origin, Vector3d u, Vector3d v, Vector3d normal)
        {
            Live(0);
            _origin = origin;
            _u = u;
            _v = v;
            _normal = normal;
        }

        private protected void Put(Point3d origin, Vector3d u, Vector3d v) =>
            Put(origin, u, v, u.CrossProduct(v).GetNormal());

        private protected void CopyFrom(PlanarEntity source) =>
            Put(source.PointOnPlane, source._u, source._v, source._normal);

        // How far a point is from the plane, along the normal.
        private protected double Height(Point3d point) => Normal.DotProduct(point - PointOnPlane);

        // AutoCAD 2021 stops with a fatal error at a plane disposed of.
        private T Live<T>(T value) => _disposed ? throw new ObjectDisposedException(GetType().Name) : value;
    }

    /// <summary>A plane without end, as AutoCAD's <c>Plane</c>.</summary>
    public sealed partial class Plane : PlanarEntity
    {
        /// <summary>Makes the XY plane of the world.</summary>
        public Plane() { }

        /// <summary>Makes a copy of a plane.</summary>
        /// <param name="source">The plane.</param>
        public Plane(Plane source) => CopyFrom(source);

        /// <summary>
        /// Makes the plane of a point and a normal. Its first direction is the normal's
        /// <see cref="Vector3d.GetPerpendicularVector"/>.
        /// </summary>
        /// <param name="origin">A point of it.</param>
        /// <param name="normal">The normal, of any length.</param>
        public Plane(Point3d origin, Vector3d normal) => Set(origin, normal);

        /// <summary>Makes the plane of a point and two directions.</summary>
        /// <param name="origin">A point of it.</param>
        /// <param name="u">The first direction.</param>
        /// <param name="v">The second.</param>
        public Plane(Point3d origin, Vector3d u, Vector3d v) => Put(origin, u, v);

        /// <summary>Makes the plane of three points; its directions run from the middle one to the other two.</summary>
        /// <param name="u">The point the first direction runs to.</param>
        /// <param name="origin">The point both start at.</param>
        /// <param name="v">The point the second direction runs to.</param>
        public Plane(Point3d u, Point3d origin, Point3d v) => Set(u, origin, v);

        /// <summary>Makes the plane a x + b y + c z + d = 0.</summary>
        /// <param name="a">The normal's X.</param>
        /// <param name="b">The normal's Y.</param>
        /// <param name="c">The normal's Z.</param>
        /// <param name="d">The constant.</param>
        public Plane(double a, double b, double c, double d) => Set(a, b, c, d);

        /// <summary>Makes it the plane of a point and two directions.</summary>
        /// <param name="origin">A point of it.</param>
        /// <param name="u">The first direction.</param>
        /// <param name="v">The second.</param>
        public void Set(Point3d origin, Vector3d u, Vector3d v) => Put(origin, u, v);

        /// <summary>Makes it the plane of a point and a normal.</summary>
        /// <param name="pointValue">A point of it.</param>
        /// <param name="normal">The normal, of any length.</param>
        public void Set(Point3d pointValue, Vector3d normal)
        {
            // Normalised in AutoCAD's order, which gives its numbers to the last bit.
            Vector3d u = normal.GetPerpendicularVector().GetNormal();
            Put(pointValue, u, normal.CrossProduct(u).GetNormal());
        }

        /// <summary>Makes it the plane of three points.</summary>
        /// <param name="u">The point the first direction runs to.</param>
        /// <param name="origin">The point both start at.</param>
        /// <param name="v">The point the second direction runs to.</param>
        public void Set(Point3d u, Point3d origin, Point3d v) => Put(origin, u - origin, v - origin);

        /// <summary>Makes it the plane a x + b y + c z + d = 0.</summary>
        /// <param name="a">The normal's X.</param>
        /// <param name="b">The normal's Y.</param>
        /// <param name="c">The normal's Z.</param>
        /// <param name="d">The constant.</param>
        public void Set(double a, double b, double c, double d)
        {
            var normal = new Vector3d(a, b, c);
            double length = normal.Length;
            Vector3d unit = normal / length;
            Vector3d u = unit.GetPerpendicularVector();
            Put((unit * -d / length).AsPoint(), u, unit.CrossProduct(u));
        }

        /// <summary>How far a point is from the plane, positive on the side the normal points to.</summary>
        /// <param name="pointValue">The point.</param>
        /// <returns>The distance, in drawing units.</returns>
        public double GetSignedDistanceTo(Point3d pointValue) => Height(pointValue);
    }

    /// <summary>
    /// A parallelogram in space, as AutoCAD's <c>BoundedPlane</c>: a corner and the two sides that run from it.
    /// </summary>
    public sealed partial class BoundedPlane : PlanarEntity
    {
        /// <summary>Makes the square of side 1 at the origin of the world's XY plane.</summary>
        public BoundedPlane() { }

        /// <summary>Makes a corner and two sides.</summary>
        /// <param name="origin">The corner.</param>
        /// <param name="u">The first side.</param>
        /// <param name="v">The second.</param>
        public BoundedPlane(Point3d origin, Vector3d u, Vector3d v) => Put(origin, u, v);

        /// <summary>Makes it of three corners.</summary>
        /// <param name="p1">The end of the first side.</param>
        /// <param name="origin">The corner between them.</param>
        /// <param name="p2">The end of the second.</param>
        public BoundedPlane(Point3d p1, Point3d origin, Point3d p2) => Set(p1, origin, p2);

        /// <summary>Makes it a corner and two sides.</summary>
        /// <param name="origin">The corner.</param>
        /// <param name="u">The first side.</param>
        /// <param name="v">The second.</param>
        public void Set(Point3d origin, Vector3d u, Vector3d v) => Put(origin, u, v);

        /// <summary>Makes it of three corners.</summary>
        /// <param name="p1">The end of the first side.</param>
        /// <param name="origin">The corner between them.</param>
        /// <param name="p2">The end of the second.</param>
        public void Set(Point3d p1, Point3d origin, Point3d p2) => Put(origin, p1 - origin, p2 - origin);
    }

    /// <summary>The numbers of a plane A x + B y + C z + D = 0, as AutoCAD's <c>PlanarEquationCoefficients</c>.</summary>
    public struct PlanarEquationCoefficients
    {
        /// <summary>Keeps the four numbers.</summary>
        /// <param name="a">A.</param>
        /// <param name="b">B.</param>
        /// <param name="c">C.</param>
        /// <param name="d">D.</param>
        public PlanarEquationCoefficients(double a, double b, double c, double d)
        {
            A = a;
            B = b;
            C = c;
            D = d;
        }

        /// <summary>Gets A.</summary>
        public double A { get; }

        /// <summary>Gets B.</summary>
        public double B { get; }

        /// <summary>Gets C.</summary>
        public double C { get; }

        /// <summary>Gets D.</summary>
        public double D { get; }
    }
}
