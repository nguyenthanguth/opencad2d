using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// The curves round a region of a surface, held as copies, as AutoCAD's <c>CurveBoundary</c>. A boundary of one point
    /// is degenerate.
    /// </summary>
    public sealed class CurveBoundary : ICloneable, IDisposable
    {
        private Entity3d[] _curves;
        private bool _owns;
        private bool _disposed;

        /// <summary>Makes an empty one.</summary>
        public CurveBoundary() { }

        /// <summary>Makes one of curves.</summary>
        /// <param name="numberOfCurves">How many of them.</param>
        /// <param name="curve3d">The curves of space; copies are kept.</param>
        /// <param name="curve2d">Their curves on the surface; not kept, as AutoCAD 2021 gives none back.</param>
        /// <param name="orientation3d">Not kept.</param>
        /// <param name="orientation2d">Not kept.</param>
        /// <exception cref="IndexOutOfRangeException">Fewer curves than said.</exception>
        public CurveBoundary(
            int numberOfCurves,
            Curve3d[] curve3d,
            Curve2d[] curve2d,
            bool orientation3d,
            bool orientation2d
        ) => Set(numberOfCurves, curve3d, curve2d, orientation3d, orientation2d);

        /// <summary>Gets how many curves there are.</summary>
        public int NumElements
        {
            get
            {
                Live();
                return _curves?.Length ?? 0;
            }
        }

        /// <summary>Gets whether it holds its curves itself.</summary>
        public bool IsOwnerOfCurves
        {
            get
            {
                Live();
                return _owns;
            }
        }

        /// <summary>Gets whether it is one point.</summary>
        public bool IsDegenerate
        {
            get
            {
                Live();
                return _curves is { Length: 1 } && _curves[0] is Position3d;
            }
        }

        /// <summary>Gets the point of a degenerate one.</summary>
        /// <exception cref="InvalidOperationException">It is not degenerate.</exception>
        public Position3d DegeneratePosition =>
            IsDegenerate ? (Position3d)_curves[0].Clone() : throw new InvalidOperationException();

        /// <summary>Gets the curve on the surface of a degenerate one: none is kept.</summary>
        /// <exception cref="InvalidOperationException">Always, as AutoCAD 2021 for a boundary that is not degenerate.</exception>
        public Curve2d DegenerateCurve => throw new InvalidOperationException();

        /// <summary>Gets copies of the curves, or sets them.</summary>
        public CurveBoundaryData Contour
        {
            get
            {
                Live();
                return NumElements == 0
                    ? new CurveBoundaryData(null, false)
                    : new CurveBoundaryData(Copies(_curves, _curves.Length), true);
            }
            set
            {
                Live();
                Entity3d[] curves = value.GetCurve3ds();
                (_curves, _owns) = (curves == null ? null : Copies(curves, curves.Length), curves != null);
            }
        }

        /// <summary>Takes curves.</summary>
        /// <param name="numElements">How many of them.</param>
        /// <param name="curve3ds">The curves of space, or one point.</param>
        /// <param name="curve2ds">Not kept.</param>
        /// <param name="orientation3d">Not kept.</param>
        /// <param name="orientation2d">Not kept.</param>
        /// <exception cref="IndexOutOfRangeException">Fewer curves than said.</exception>
        public void Set(
            int numElements,
            Entity3d[] curve3ds,
            Curve2d[] curve2ds,
            bool orientation3d,
            bool orientation2d
        )
        {
            Live();
            (_curves, _owns) = (Copies(curve3ds, numElements), true);
        }

        /// <summary>Takes the curves for its own; they are copies already.</summary>
        public void SetToOwnCurves()
        {
            Live();
            _owns = true;
        }

        /// <summary>A copy with copies of the curves.</summary>
        /// <returns>The copy.</returns>
        public object Clone()
        {
            Live();
            return new CurveBoundary
            {
                _curves = _curves == null ? null : Copies(_curves, _curves.Length),
                _owns = _owns,
            };
        }

        /// <summary>Lets go of it.</summary>
        public void Dispose()
        {
            _disposed = true;
            GC.SuppressFinalize(this);
        }

        private static Entity3d[] Copies(Entity3d[] curves, int count)
        {
            var copies = new Entity3d[count];
            for (int i = 0; i < count; i++)
            {
                copies[i] = (Entity3d)curves[i].Clone();
            }

            return copies;
        }

        private void Live()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }
        }
    }

    /// <summary>The curves of a <see cref="CurveBoundary"/>, as AutoCAD's <c>CurveBoundaryData</c>.</summary>
    public struct CurveBoundaryData
    {
        private readonly Entity3d[] _curves;

        internal CurveBoundaryData(Entity3d[] curves, bool oriented)
        {
            _curves = curves;
            Orientation3d = oriented;
            Orientation2d = oriented;
        }

        /// <summary>Gets whether the curves of space run the way of the boundary.</summary>
        public bool Orientation3d { get; }

        /// <summary>Gets whether the curves on the surface do.</summary>
        public bool Orientation2d { get; }

        /// <summary>The curves of space.</summary>
        /// <returns>The curves, or null.</returns>
        public Entity3d[] GetCurve3ds() => _curves;

        /// <summary>The curves on the surface: none, as AutoCAD 2021 gives.</summary>
        /// <returns>Null.</returns>
        public Curve2d[] GetCurve2ds() => null;

        /// <summary>Whether two hold the same curves.</summary>
        /// <param name="a">The first.</param>
        /// <param name="b">The second.</param>
        /// <returns>True where they do.</returns>
        public static bool operator ==(CurveBoundaryData a, CurveBoundaryData b) => a.IsEqualTo(b);

        /// <summary>Whether two do not.</summary>
        /// <param name="a">The first.</param>
        /// <param name="b">The second.</param>
        /// <returns>True where they do not.</returns>
        public static bool operator !=(CurveBoundaryData a, CurveBoundaryData b) => !a.IsEqualTo(b);

        /// <summary>Whether it holds the same curves as another.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(CurveBoundaryData a) => ReferenceEquals(_curves, a._curves);

        /// <summary>Whether it equals another object.</summary>
        /// <param name="obj">The other.</param>
        /// <returns>True where it does.</returns>
        public override bool Equals(object obj) => obj is CurveBoundaryData other && IsEqualTo(other);

        /// <summary>A number for hashing.</summary>
        /// <returns>The number.</returns>
        public override int GetHashCode() => _curves?.GetHashCode() ?? 0;
    }
}
