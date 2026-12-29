using System;
using OpenCAD2D.Runtime;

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
    public abstract partial class PlanarEntity : Entity3d
    {
        private Point3d _origin;
        private Vector3d _u;
        private Vector3d _v;
        private Vector3d _normal;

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
            Vector3d y = _normal.CrossProduct(_u).GetNormal();

            // Of a mirrored plane the normal is not u times v, and the second axis stays towards v.
            return new CoordinateSystem3d(_origin, x, y.DotProduct(_v) < 0.0 ? -y : y, default);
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

        /// <summary>Where a straight curve goes through the plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="linearEntity">The straight curve.</param>
        /// <returns>One point; null where it does not, or lies in the plane.</returns>
        public Point3d[] IntersectWith(LinearEntity3d linearEntity) => IntersectWith(linearEntity, Tolerance.Global);

        /// <summary>Where a straight curve goes through the plane.</summary>
        /// <param name="linearEntity">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>One point; null where it does not, or lies in the plane.</returns>
        public Point3d[] IntersectWith(LinearEntity3d linearEntity, Tolerance tolerance)
        {
            var line = (LinePath)linearEntity.Path;
            double rise = Normal.DotProduct(line.Vector);
            if (Math.Abs(rise) <= tolerance.EqualVector * line.Vector.Length)
            {
                return null;
            }

            double t = -Height(line.Origin) / rise;
            Point3d point = line.Point(t);
            return
                line.Within(t, tolerance.EqualPoint)
                && (this is not BoundedPlane part || part.Holds2d(point, tolerance))
                ? new[] { point }
                : null;
        }

        /// <summary>Whether a straight curve runs beside or in the plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="linearEntity">The straight curve.</param>
        /// <returns>True where it does.</returns>
        public bool IsParallelTo(LinearEntity3d linearEntity) => IsParallelTo(linearEntity, Tolerance.Global);

        /// <summary>Whether a straight curve runs beside or in the plane.</summary>
        /// <param name="linearEntity">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsParallelTo(LinearEntity3d linearEntity, Tolerance tolerance) =>
            Normal.IsPerpendicularTo(linearEntity.Direction, tolerance);

        /// <summary>Whether a straight curve stands square to the plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="linearEntity">The straight curve.</param>
        /// <returns>True where it does.</returns>
        public bool IsPerpendicularTo(LinearEntity3d linearEntity) => IsPerpendicularTo(linearEntity, Tolerance.Global);

        /// <summary>Whether a straight curve stands square to the plane.</summary>
        /// <param name="linearEntity">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsPerpendicularTo(LinearEntity3d linearEntity, Tolerance tolerance) =>
            Normal.IsParallelTo(linearEntity.Direction, tolerance);

        /// <summary>The points of the plane and of a straight curve nearest each other.</summary>
        /// <param name="line">The straight curve.</param>
        /// <returns>The plane's point and the curve's.</returns>
        public Point3d[] ClosestPointToLinearEntity(LinearEntity3d line) =>
            ClosestPointToLinearEntity(line, Tolerance.Global);

        /// <summary>
        /// The points of the plane and of a straight curve nearest each other: where they meet, that point twice; else the
        /// end of the curve nearer the plane, or for a curve beside it the plane's point under the curve's first.
        /// </summary>
        /// <param name="line">The straight curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The plane's point and the curve's.</returns>
        public Point3d[] ClosestPointToLinearEntity(LinearEntity3d line, Tolerance tolerance)
        {
            Point3d[] meet = IntersectWith(line, tolerance);
            if (meet != null)
            {
                return new[] { meet[0], meet[0] };
            }

            var path = (LinePath)line.Path;
            Point3d near = path.Point(double.IsFinite(path.Start) ? path.Start : 0.0);
            if (
                double.IsFinite(path.End)
                && Math.Abs(Height(path.Point(path.End))) < Math.Abs(Height(near)) - tolerance.EqualPoint
            )
            {
                near = path.Point(path.End);
            }

            return new[] { near - (Normal * Height(near)), near };
        }

        private protected override Entity3d Copy() => (Entity3d)MemberwiseClone();

        private protected override void Apply(Matrix3d transform)
        {
            Vector3d u = _u.TransformBy(transform);
            Vector3d v = _v.TransformBy(transform);
            Vector3d normal = u.CrossProduct(v).GetNormal();

            // As AutoCAD 2021: a mirrored plane faces where its mirrored normal does.
            if (transform.GetDeterminant() < 0.0)
            {
                normal = -normal;
            }

            Put(_origin.TransformBy(transform), u, v, normal);
        }

        private protected override bool Same(Entity3d other, Tolerance tolerance)
        {
            var plane = (PlanarEntity)other;
            return PointOnPlane.IsEqualTo(plane.PointOnPlane, tolerance)
                && _u.IsEqualTo(plane._u, tolerance)
                && _v.IsEqualTo(plane._v, tolerance);
        }

        private protected override bool Holds(Point3d point, Tolerance tolerance) =>
            Math.Abs(Height(point)) <= tolerance.EqualPoint
            && (this is not BoundedPlane part || part.Holds2d(point, tolerance));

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
            Live();
            _origin = origin;
            _u = u;
            _v = v;
            _normal = normal;
        }

        private protected void Put(Point3d origin, Vector3d u, Vector3d v) =>
            Put(origin, u, v, u.CrossProduct(v).GetNormal());

        private protected void CopyFrom(PlanarEntity source) =>
            Put(source.PointOnPlane, source._u, source._v, source._normal);

        // The point of the line this plane and another meet in that is nearest this one's point.
        private protected Point3d Meeting(PlanarEntity other)
        {
            Vector3d toward = Normal.CrossProduct(Normal.CrossProduct(other.Normal));
            double way = other.Normal.DotProduct(other.PointOnPlane - PointOnPlane) / other.Normal.DotProduct(toward);
            return PointOnPlane + (toward * way);
        }

        // How far a point is from the plane, along the normal.
        private protected double Height(Point3d point) => Normal.DotProduct(point - PointOnPlane);

        // AutoCAD 2021 stops with a fatal error at a plane disposed of.
        private T Live<T>(T value)
        {
            Live();
            return value;
        }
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

        /// <summary>The line two planes meet in, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="otherPlane">The other plane.</param>
        /// <returns>See the other overload.</returns>
        public Line3d IntersectWith(Plane otherPlane) => IntersectWith(otherPlane, Tolerance.Global);

        /// <summary>
        /// The line two planes meet in: through the point of it nearest this plane's point, running along this normal
        /// cross the other.
        /// </summary>
        /// <param name="otherPlane">The other plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new line; null for parallel planes.</returns>
        public Line3d IntersectWith(Plane otherPlane, Tolerance tolerance)
        {
            Vector3d along = Normal.CrossProduct(otherPlane.Normal);
            if (!(along.Length > tolerance.EqualVector))
            {
                return null;
            }

            return new Line3d(Meeting(otherPlane), along.GetNormal());
        }

        /// <summary>The part of a bounded plane's parallelogram this plane cuts, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="boundPlane">The bounded plane.</param>
        /// <returns>A segment, or null.</returns>
        public LineSegment3d IntersectWith(BoundedPlane boundPlane) => IntersectWith(boundPlane, Tolerance.Global);

        /// <summary>The part of a bounded plane's parallelogram this plane cuts.</summary>
        /// <param name="boundPlane">The bounded plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A segment, or null.</returns>
        public LineSegment3d IntersectWith(BoundedPlane boundPlane, Tolerance tolerance) =>
            boundPlane.IntersectWith(this, tolerance);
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

        /// <summary>The segment in which a plane cuts the parallelogram, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>A segment, or null.</returns>
        public LineSegment3d IntersectWith(Plane plane) => IntersectWith(plane, Tolerance.Global);

        /// <summary>The segment in which a plane cuts the parallelogram, running along this normal cross the plane's.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A segment, or null.</returns>
        public LineSegment3d IntersectWith(Plane plane, Tolerance tolerance) =>
            Cut(plane, Normal.CrossProduct(plane.Normal), null, tolerance);

        /// <summary>The segment two parallelograms share, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="plane">The other.</param>
        /// <returns>A segment, or null.</returns>
        public LineSegment3d IntersectWith(BoundedPlane plane) => IntersectWith(plane, Tolerance.Global);

        /// <summary>The segment two parallelograms share, running along the other's normal cross this one's.</summary>
        /// <param name="plane">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A segment, or null.</returns>
        public LineSegment3d IntersectWith(BoundedPlane plane, Tolerance tolerance) =>
            Cut(plane, plane.Normal.CrossProduct(Normal), plane, tolerance);

        // Whether a point of the plane is in the parallelogram.
        internal bool Holds2d(Point3d point, Tolerance tolerance)
        {
            Vector2d at = Within(point - PointOnPlane);
            double x = tolerance.EqualPoint / Along(1.0, 0.0).Length;
            double y = tolerance.EqualPoint / Along(0.0, 1.0).Length;
            return at.X >= -x && at.X <= 1.0 + x && at.Y >= -y && at.Y <= 1.0 + y;
        }

        private LineSegment3d Cut(PlanarEntity plane, Vector3d along, BoundedPlane other, Tolerance tolerance)
        {
            if (!(along.Length > tolerance.EqualVector))
            {
                return null;
            }

            Point3d origin = Meeting(plane);
            Vector3d unit = along.GetNormal();
            double low = double.NegativeInfinity;
            double high = double.PositiveInfinity;
            Narrow(origin, unit, ref low, ref high, tolerance);
            other?.Narrow(origin, unit, ref low, ref high, tolerance);
            return high - low > tolerance.EqualPoint
                ? new LineSegment3d(origin + (unit * low), origin + (unit * high))
                : null;
        }

        // Cuts the range of a line of the plane to what the two pairs of sides hold.
        private void Narrow(Point3d origin, Vector3d unit, ref double low, ref double high, Tolerance tolerance)
        {
            Vector2d at = Within(origin - PointOnPlane);
            Vector2d way = Within(unit);
            for (int i = 0; i < 2; i++)
            {
                if (Math.Abs(way[i]) > 1e-12)
                {
                    double one = -at[i] / way[i];
                    double two = (1.0 - at[i]) / way[i];
                    low = Math.Max(low, Math.Min(one, two));
                    high = Math.Min(high, Math.Max(one, two));
                }
                else if (at[i] < -tolerance.EqualPoint || at[i] > 1.0 + tolerance.EqualPoint)
                {
                    high = double.NegativeInfinity;
                }
            }
        }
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
