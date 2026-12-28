using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>What every point, curve and box of the plane is, as AutoCAD's <c>Entity2d</c>.</summary>
    public abstract class Entity2d : ICloneable, IDisposable
    {
        private bool _disposed;

        private protected Entity2d() { }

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
        public bool IsEqualTo(Entity2d entity) => IsEqualTo(entity, Tolerance.Global);

        /// <summary>Whether another is of the same kind and made of the same numbers.</summary>
        /// <param name="entity">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Entity2d entity, Tolerance tolerance)
        {
            Live();
            return entity != null && entity.GetType() == GetType() && Same(entity, tolerance);
        }

        /// <summary>Whether a point is on it, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="point">The point.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(Point2d point) => IsOn(point, Tolerance.Global);

        /// <summary>Whether a point is on it.</summary>
        /// <param name="point">The point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where the nearest of it is within <see cref="Tolerance.EqualPoint"/>.</returns>
        public bool IsOn(Point2d point, Tolerance tolerance)
        {
            Live();
            return Holds(point, tolerance);
        }

        /// <summary>Reflects it in a line.</summary>
        /// <param name="line">The line.</param>
        public void Mirror(Line2d line) => TransformBy(Matrix2d.Mirroring(line));

        /// <summary>Turns it about a point.</summary>
        /// <param name="angle">Radians, to the left.</param>
        /// <param name="point">The point.</param>
        public void RotateBy(double angle, Point2d point) => TransformBy(Matrix2d.Rotation(angle, point));

        /// <summary>Scales it about a point.</summary>
        /// <param name="scaleFactor">The factor.</param>
        /// <param name="point">The point that stays.</param>
        public void ScaleBy(double scaleFactor, Point2d point) => TransformBy(Matrix2d.Scaling(scaleFactor, point));

        /// <summary>Moves it through a transformation.</summary>
        /// <param name="transform">The transformation.</param>
        public void TransformBy(Matrix2d transform)
        {
            Live();
            Apply(transform);
        }

        /// <summary>Moves it along a vector.</summary>
        /// <param name="translateVector">The vector.</param>
        public void TranslateBy(Vector2d translateVector) => TransformBy(Matrix2d.Displacement(translateVector));

        internal void Live()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }
        }

        private protected virtual Entity2d Copy() => (Entity2d)MemberwiseClone();

        private protected abstract void Apply(Matrix2d transform);

        private protected abstract bool Same(Entity2d other, Tolerance tolerance);

        private protected abstract bool Holds(Point2d point, Tolerance tolerance);
    }

    /// <summary>A point as an entity of the plane, as AutoCAD's <c>PointEntity2d</c>.</summary>
    public abstract class PointEntity2d : Entity2d
    {
        private protected PointEntity2d() { }

        /// <summary>Gets the point.</summary>
        public Point2d Point
        {
            get
            {
                Live();
                return Where();
            }
        }

        private protected abstract Point2d Where();

        private protected override bool Holds(Point2d point, Tolerance tolerance) =>
            Where().IsEqualTo(point, tolerance);

        private protected override bool Same(Entity2d other, Tolerance tolerance) =>
            Where().IsEqualTo(((PointEntity2d)other).Where(), tolerance);
    }

    /// <summary>A point of the plane kept as it is, as AutoCAD's <c>Position2d</c>.</summary>
    public sealed class Position2d : PointEntity2d
    {
        private Point2d _point;

        /// <summary>Makes the origin.</summary>
        public Position2d() { }

        /// <summary>Makes a position.</summary>
        /// <param name="point">The point.</param>
        public Position2d(Point2d point) => _point = point;

        /// <summary>Makes a position.</summary>
        /// <param name="x">X.</param>
        /// <param name="y">Y.</param>
        public Position2d(double x, double y) => _point = new Point2d(x, y);

        /// <summary>Moves it to a point.</summary>
        /// <param name="point">The point.</param>
        public void Set(Point2d point)
        {
            Live();
            _point = point;
        }

        /// <summary>Moves it to a point.</summary>
        /// <param name="x">X.</param>
        /// <param name="y">Y.</param>
        public void Set(double x, double y) => Set(new Point2d(x, y));

        private protected override Point2d Where() => _point;

        private protected override void Apply(Matrix2d transform) => _point = _point.TransformBy(transform);
    }
}
