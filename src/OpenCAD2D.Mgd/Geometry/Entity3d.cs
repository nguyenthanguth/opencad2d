using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>What every point, curve, plane and box of space is, as AutoCAD's <c>Entity3d</c>.</summary>
    public abstract class Entity3d : ICloneable, IDisposable
    {
        private bool _disposed;

        private protected Entity3d() { }

        /// <summary>A copy that shares nothing with this one.</summary>
        /// <returns>The copy.</returns>
        public virtual object Clone()
        {
            Live();
            return Copy();
        }

        /// <summary>Gives it up: what is asked of it afterwards throws.</summary>
        public void Dispose()
        {
            _disposed = true;
            GC.SuppressFinalize(this);
        }

        /// <summary>Whether another is of the same kind and made of the same numbers, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="entity">The other.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Entity3d entity) => IsEqualTo(entity, Tolerance.Global);

        /// <summary>
        /// Whether another is of the same kind and made of the same numbers: a segment is not equal to the one from its end
        /// to its start.
        /// </summary>
        /// <param name="entity">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Entity3d entity, Tolerance tolerance)
        {
            Live();
            return entity != null && entity.GetType() == GetType() && Same(entity, tolerance);
        }

        /// <summary>Whether a point is on it, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="point">The point.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(Point3d point) => IsOn(point, Tolerance.Global);

        /// <summary>Whether a point is on it.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where the nearest of it is within <see cref="Tolerance.EqualPoint"/>.</returns>
        public bool IsOn(Point3d point, Tolerance tolerance)
        {
            Live();
            return Holds(point, tolerance);
        }

        /// <summary>Reflects it in a plane.</summary>
        /// <param name="plane">The plane.</param>
        public void Mirror(Plane plane) => TransformBy(Matrix3d.Mirroring(plane));

        /// <summary>Turns it about a line.</summary>
        /// <param name="angle">Radians.</param>
        /// <param name="vector">The direction of the line.</param>
        /// <param name="point">A point of the line.</param>
        public void RotateBy(double angle, Vector3d vector, Point3d point) =>
            TransformBy(Matrix3d.Rotation(angle, vector, point));

        /// <summary>Scales it about a point.</summary>
        /// <param name="scaleFactor">The factor.</param>
        /// <param name="point">The point that stays.</param>
        public void ScaleBy(double scaleFactor, Point3d point) => TransformBy(Matrix3d.Scaling(scaleFactor, point));

        /// <summary>Moves it through a transformation.</summary>
        /// <param name="transform">The transformation.</param>
        /// <exception cref="Runtime.Exception">
        /// eCannotScaleNonUniformly for an arc, a circle or an ellipse stretched one way more than another.
        /// </exception>
        public void TransformBy(Matrix3d transform)
        {
            Live();
            Apply(transform);
        }

        /// <summary>Moves it along a vector.</summary>
        /// <param name="translateVector">The vector.</param>
        public void TranslateBy(Vector3d translateVector) => TransformBy(Matrix3d.Displacement(translateVector));

        internal void Live()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }
        }

        private protected virtual Entity3d Copy() => (Entity3d)MemberwiseClone();

        private protected abstract void Apply(Matrix3d transform);

        private protected abstract bool Same(Entity3d other, Tolerance tolerance);

        private protected abstract bool Holds(Point3d point, Tolerance tolerance);
    }

    /// <summary>A point as an entity of space, as AutoCAD's <c>PointEntity3d</c>.</summary>
    public abstract class PointEntity3d : Entity3d
    {
        private protected PointEntity3d() { }

        /// <summary>The point.</summary>
        /// <returns>Its coordinates.</returns>
        public Point3d GetPoint()
        {
            Live();
            return Where();
        }

        private protected abstract Point3d Where();

        private protected override bool Holds(Point3d point, Tolerance tolerance) =>
            Where().IsEqualTo(point, tolerance);

        private protected override bool Same(Entity3d other, Tolerance tolerance) =>
            Where().IsEqualTo(((PointEntity3d)other).Where(), tolerance);
    }

    /// <summary>A point of space kept as it is, as AutoCAD's <c>Position3d</c>.</summary>
    public sealed class Position3d : PointEntity3d
    {
        private Point3d _point;

        /// <summary>Makes the origin.</summary>
        public Position3d() { }

        /// <summary>Makes a position.</summary>
        /// <param name="point">The point.</param>
        public Position3d(Point3d point) => _point = point;

        /// <summary>Makes a position.</summary>
        /// <param name="x">X.</param>
        /// <param name="y">Y.</param>
        /// <param name="z">Z.</param>
        public Position3d(double x, double y, double z) => _point = new Point3d(x, y, z);

        /// <summary>Moves it to a point.</summary>
        /// <param name="point">The point.</param>
        public void Set(Point3d point)
        {
            Live();
            _point = point;
        }

        /// <summary>Moves it to a point.</summary>
        /// <param name="x">X.</param>
        /// <param name="y">Y.</param>
        /// <param name="z">Z.</param>
        public void Set(double x, double y, double z) => Set(new Point3d(x, y, z));

        private protected override Point3d Where() => _point;

        private protected override void Apply(Matrix3d transform) => _point = _point.TransformBy(transform);
    }
}
