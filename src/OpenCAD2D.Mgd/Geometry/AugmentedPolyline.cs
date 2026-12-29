using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A polyline that keeps a derivative of the curve it follows at each point, as AutoCAD's
    /// <c>AugmentedPolylineCurve3d</c>. As a curve it is the polyline; its parameters run over its knots.
    /// </summary>
    public sealed class AugmentedPolylineCurve3d : PolylineCurve3d
    {
        private List<Vector3d> _first = new();
        private List<Vector3d> _second = new();
        private double _tolerance;

        /// <summary>Makes the polyline from the origin to (1, 0, 0), with no derivatives.</summary>
        public AugmentedPolylineCurve3d() { }

        /// <summary>Makes a polyline through points, its knots the lengths of the chords.</summary>
        /// <param name="controlPoints">The points.</param>
        /// <param name="vectorBundle">The derivatives at them, as many as are given.</param>
        public AugmentedPolylineCurve3d(Point3dCollection controlPoints, Vector3dCollection vectorBundle)
            : base(controlPoints) => _first = List(vectorBundle);

        /// <summary>Makes a polyline through points at knots.</summary>
        /// <param name="knots">One knot for each point.</param>
        /// <param name="controlPoints">The points.</param>
        /// <param name="vectorBundle">The derivatives at them.</param>
        public AugmentedPolylineCurve3d(
            KnotCollection knots,
            Point3dCollection controlPoints,
            Vector3dCollection vectorBundle
        )
            : base(knots, controlPoints) => _first = List(vectorBundle);

        /// <summary>
        /// Makes a polyline along a stretch of a curve, no chord further from it than a height, with the first and second
        /// derivative of the curve at each point. Its knots are the curve's parameters; where the stretch runs backwards they
        /// still go up.
        /// </summary>
        /// <param name="curve">The curve.</param>
        /// <param name="fromParameter">Where the stretch starts.</param>
        /// <param name="toParameter">Where it ends.</param>
        /// <param name="eps">The height; its sign does not count.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a height of nought.</exception>
        public AugmentedPolylineCurve3d(Curve3d curve, double fromParameter, double toParameter, double eps)
            : base(Sampled(curve, fromParameter, toParameter, eps, out List<double> at))
        {
            _tolerance = Math.Abs(eps);
            _first = at.ConvertAll(t => curve.Path.Derivative(t, 1));
            _second = at.ConvertAll(t => curve.Path.Derivative(t, 2));
        }

        /// <summary>Gets or sets how near the curve it follows the polyline was made.</summary>
        public double ApproximateTolerance
        {
            get
            {
                Live();
                return _tolerance;
            }
            set
            {
                Live();
                _tolerance = value;
            }
        }

        /// <summary>Gets a copy of the points.</summary>
        public Point3dCollection Points => Splines.Collection(Spline.Control);

        /// <summary>Gets a copy of the first derivatives.</summary>
        public Vector3dCollection D1Vectors => Bundle(_first);

        /// <summary>Gets a copy of the second derivatives, none unless made of a curve.</summary>
        public Vector3dCollection D2Vectors => Bundle(_second);

        /// <summary>A point.</summary>
        /// <param name="index">Its place.</param>
        /// <returns>The point; the origin for a place there is none at, as AutoCAD gives.</returns>
        public Point3d GetPointAt(int index) =>
            index >= 0 && index < Spline.Control.Count ? Spline.Control[index] : Point3d.Origin;

        /// <summary>The first derivative kept at a point.</summary>
        /// <param name="index">The point's place.</param>
        /// <returns>The derivative; nought for a place there is none at.</returns>
        public Vector3d GetVectorAt(int index) => At(_first, index);

        /// <summary>The second derivative kept at a point.</summary>
        /// <param name="index">The point's place.</param>
        /// <returns>The derivative; nought for a place there is none at, where AutoCAD 2021 stops with a fatal error.</returns>
        public Vector3d GetD2VectorAt(int index) => At(_second, index);

        /// <summary>Moves a point.</summary>
        /// <param name="index">Its place.</param>
        /// <param name="point">The point.</param>
        public void SetPointAt(int index, Point3d point) => SetControlPointAt(index, point);

        /// <summary>Keeps another first derivative at a point.</summary>
        /// <param name="index">The point's place.</param>
        /// <param name="point">The derivative.</param>
        public void SetVectorAt(int index, Vector3d point) => Put(_first, index, point);

        /// <summary>Keeps another second derivative at a point.</summary>
        /// <param name="index">The point's place.</param>
        /// <param name="point">The derivative.</param>
        public void SetD2VectorAt(int index, Vector3d point) => Put(_second, index, point);

        internal override void TurnedRound()
        {
            _first.Reverse();
            _second.Reverse();
            _first = _first.ConvertAll(v => -v);
        }

        private protected override Entity3d Copy()
        {
            var copy = (AugmentedPolylineCurve3d)base.Copy();
            copy._first = new List<Vector3d>(_first);
            copy._second = new List<Vector3d>(_second);
            return copy;
        }

        private protected override void Apply(Matrix3d transform)
        {
            base.Apply(transform);
            _first = _first.ConvertAll(v => v.TransformBy(transform));
            _second = _second.ConvertAll(v => v.TransformBy(transform));
        }

        private static SplinePath Sampled(Curve3d curve, double from, double to, double eps, out List<double> at)
        {
            double height = Math.Abs(eps);
            if (!(height > 0.0) || from == to || !double.IsFinite(from) || !double.IsFinite(to))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            PointOnCurve3d[] places = curve.GetSamplePoints(Math.Min(from, to), Math.Max(from, to), height);
            var points = new List<Point3d>(places.Length);
            var knots = new KnotCollection();
            at = new List<double>(places.Length);
            foreach (PointOnCurve3d place in places)
            {
                at.Add(place.Parameter);
                points.Add(curve.Path.Point(place.Parameter));
                knots.Add(place.Parameter);
            }

            if (from > to)
            {
                at.Reverse();
                points.Reverse();
            }

            return Splines.Chords(points, knots);
        }

        private static List<Vector3d> List(Vector3dCollection vectors)
        {
            var list = new List<Vector3d>(vectors.Count);
            foreach (Vector3d vector in vectors)
            {
                list.Add(vector);
            }

            return list;
        }

        private Vector3dCollection Bundle(List<Vector3d> vectors)
        {
            Live();
            var bundle = new Vector3dCollection();
            vectors.ForEach(v => bundle.Add(v));
            return bundle;
        }

        private Vector3d At(List<Vector3d> vectors, int index)
        {
            Live();
            return index >= 0 && index < vectors.Count ? vectors[index] : default;
        }

        private void Put(List<Vector3d> vectors, int index, Vector3d value)
        {
            Live();
            vectors[
                index >= 0 && index < vectors.Count
                    ? index
                    : throw new Runtime.Exception(Runtime.ErrorStatus.InvalidIndex)
            ] = value;
        }
    }
}
