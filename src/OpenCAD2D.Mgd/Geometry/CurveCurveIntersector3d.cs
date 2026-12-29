using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// Where two curves of space meet, with the parameters of each, as AutoCAD's <c>CurveCurveIntersector3d</c>. Only true
    /// meetings are found: curves that cross when seen along the normal at different heights do not meet.
    /// </summary>
    public sealed class CurveCurveIntersector3d : Entity3d
    {
        private Curve3d _one;
        private Curve3d _two;
        private Interval _range1;
        private Interval _range2;
        private Vector3d _normal;
        private Tolerance _tolerance = Geometry.Tolerance.Global;
        private Meet.Result _found;

        /// <summary>Makes one that has no curves yet.</summary>
        public CurveCurveIntersector3d() { }

        /// <summary>Asks where two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="planeNormal">The normal of the plane they lie in.</param>
        public CurveCurveIntersector3d(Curve3d curve1, Curve3d curve2, Vector3d planeNormal) =>
            Set(curve1, curve2, planeNormal);

        /// <summary>Asks where two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="planeNormal">The normal.</param>
        /// <param name="tolerance">How near is meeting.</param>
        public CurveCurveIntersector3d(Curve3d curve1, Curve3d curve2, Vector3d planeNormal, Tolerance tolerance) =>
            Set(curve1, curve2, planeNormal, tolerance);

        /// <summary>Asks where parts of two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first that count.</param>
        /// <param name="range2">Those of the second.</param>
        /// <param name="planeNormal">The normal.</param>
        public CurveCurveIntersector3d(
            Curve3d curve1,
            Curve3d curve2,
            Interval range1,
            Interval range2,
            Vector3d planeNormal
        ) => Set(curve1, curve2, range1, range2, planeNormal);

        /// <summary>Asks where parts of two curves meet.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first that count.</param>
        /// <param name="range2">Those of the second.</param>
        /// <param name="planeNormal">The normal.</param>
        /// <param name="tolerance">How near is meeting.</param>
        public CurveCurveIntersector3d(
            Curve3d curve1,
            Curve3d curve2,
            Interval range1,
            Interval range2,
            Vector3d planeNormal,
            Tolerance tolerance
        ) => Set(curve1, curve2, range1, range2, planeNormal, tolerance);

        /// <summary>Gets the first curve.</summary>
        public Curve3d Curve1
        {
            get
            {
                Live();
                return _one;
            }
        }

        /// <summary>Gets the second curve.</summary>
        public Curve3d Curve2
        {
            get
            {
                Live();
                return _two;
            }
        }

        /// <summary>Gets the normal given.</summary>
        public Vector3d PlaneNormal
        {
            get
            {
                Live();
                return _normal;
            }
        }

        /// <summary>Gets the tolerance.</summary>
        public Tolerance Tolerance
        {
            get
            {
                Live();
                return _tolerance;
            }
        }

        /// <summary>Gets how many points the curves meet in.</summary>
        public int NumberOfIntersectionPoints => Found.Hits.Count;

        private Meet.Result Found
        {
            get
            {
                Live();
                if (_found == null)
                {
                    _found =
                        _one == null
                            ? new Meet.Result()
                            : Meet.Of(Ranged(_one.Path, _range1), Ranged(_two.Path, _range2), _tolerance);
                    _found.Hits.RemoveAll(h => !Counts(_range1, h.A) || !Counts(_range2, h.B));
                }

                return _found;
            }
        }

        /// <summary>Takes two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="planeNormal">The normal.</param>
        public void Set(Curve3d curve1, Curve3d curve2, Vector3d planeNormal) =>
            Set(curve1, curve2, planeNormal, Geometry.Tolerance.Global);

        /// <summary>Takes two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="planeNormal">The normal.</param>
        /// <param name="tolerance">The tolerance.</param>
        public void Set(Curve3d curve1, Curve3d curve2, Vector3d planeNormal, Tolerance tolerance) =>
            Set(curve1, curve2, null, null, planeNormal, tolerance);

        /// <summary>
        /// Takes parts of two curves. A range stands for the curve's own bounds, so that an arc is asked about over the
        /// range on its circle; a polyline or composite curve keeps its bounds, and only its meetings are held to the range.
        /// </summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first.</param>
        /// <param name="range2">Those of the second.</param>
        /// <param name="planeNormal">The normal.</param>
        public void Set(Curve3d curve1, Curve3d curve2, Interval range1, Interval range2, Vector3d planeNormal) =>
            Set(curve1, curve2, range1, range2, planeNormal, Geometry.Tolerance.Global);

        /// <summary>Takes parts of two curves.</summary>
        /// <param name="curve1">The first.</param>
        /// <param name="curve2">The second.</param>
        /// <param name="range1">The parameters of the first.</param>
        /// <param name="range2">Those of the second.</param>
        /// <param name="planeNormal">The normal.</param>
        /// <param name="tolerance">The tolerance.</param>
        public void Set(
            Curve3d curve1,
            Curve3d curve2,
            Interval range1,
            Interval range2,
            Vector3d planeNormal,
            Tolerance tolerance
        )
        {
            Live();
            _one = curve1;
            _two = curve2;
            _range1 = range1;
            _range2 = range2;
            _normal = planeNormal;
            _tolerance = tolerance;
            _found = null;
        }

        /// <summary>A meeting point; the origin for a place there is none at, as AutoCAD gives.</summary>
        /// <param name="intersection">Its place, from 0.</param>
        /// <returns>The point.</returns>
        public Point3d GetIntersectionPoint(int intersection) =>
            intersection >= 0 && intersection < NumberOfIntersectionPoints
                ? Found.Hits[intersection].Point
                : Point3d.Origin;

        /// <summary>The parameters of a meeting.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>The first curve's and the second's.</returns>
        public double[] GetIntersectionParameters(int intersection) =>
            new[] { Hit(intersection).A, Hit(intersection).B };

        /// <summary>The tolerance a meeting was found with.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>Drawing units.</returns>
        public double GetIntersectionPointTolerance(int intersection)
        {
            Hit(intersection);
            return _tolerance.EqualPoint;
        }

        /// <summary>A meeting as a point of the first curve.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>The point.</returns>
        public PointOnCurve3d GetPointOnCurve1(int intersection) => new(_one, Hit(intersection).A);

        /// <summary>A meeting as a point of the second curve.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>The point.</returns>
        public PointOnCurve3d GetPointOnCurve2(int intersection) => new(_two, Hit(intersection).B);

        /// <summary>Whether the curves touch there without crossing.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>True where they do.</returns>
        public bool IsTangential(int intersection) => Hit(intersection).Tangent;

        /// <summary>Whether the curves cross there.</summary>
        /// <param name="intersection">Its place.</param>
        /// <returns>True where they do.</returns>
        public bool IsTransversal(int intersection) => !Hit(intersection).Tangent;

        /// <summary>How many parts the curves share.</summary>
        /// <returns>How many: more than one where a polyline runs along the other curve in more than one place.</returns>
        public int OverlapCount() => Found.Overlaps.Count;

        /// <summary>Whether the shared part runs one way on both.</summary>
        /// <returns>True where it does.</returns>
        public bool OverlapDirection() => Found.Overlaps.Count > 0 && Found.Overlaps[0].SameWay;

        /// <summary>The shared part.</summary>
        /// <param name="overlap">Its place, from 0.</param>
        /// <returns>The range of the first curve and of the second.</returns>
        public Interval[] GetOverlapRanges(int overlap) =>
            overlap >= 0 && overlap < Found.Overlaps.Count
                ? new[] { Found.Overlaps[overlap].A, Found.Overlaps[overlap].B }
                : throw new Runtime.Exception(Runtime.ErrorStatus.InvalidIndex);

        /// <summary>The bounds of the two curves as they were asked about.</summary>
        /// <returns>The first's and the second's.</returns>
        public Interval[] GetIntersectionRanges() =>
            new[] { _range1 ?? Curve1.GetInterval(), _range2 ?? Curve2.GetInterval() };

        /// <summary>Takes the second curve for the first and the first for the second.</summary>
        public void ChangeCurveOrder() => Set(_two, _one, _range2, _range1, _normal, _tolerance);

        /// <summary>
        /// Leaves the order as it is, as AutoCAD 2021 does: measured for lines, arcs, ellipses, splines, polylines and
        /// composite curves, the meetings stay where they were.
        /// </summary>
        public void OrderWithRegardsTo1() => Live();

        /// <summary>Leaves the order as it is, see <see cref="OrderWithRegardsTo1"/>.</summary>
        public void OrderWithRegardsTo2() => Live();

        private protected override void Apply(Matrix3d transform) =>
            throw new Runtime.Exception(Runtime.ErrorStatus.NotApplicable);

        private protected override bool Holds(Point3d point, Tolerance tolerance) =>
            Found.Hits.Exists(h => h.Point.IsEqualTo(point, tolerance));

        private protected override bool Same(Entity3d other, Tolerance tolerance) => ReferenceEquals(this, other);

        // A range given stands for the curve's own bounds, as AutoCAD 2021 takes it: an arc from 1.5 to 2.9 asked about from
        // 3 to 4 is that stretch of its circle. A polyline or composite curve stays as it is, and only its meetings are held
        // to the range.
        private static Path Ranged(Path path, Interval range)
        {
            if (range == null || path is ChainPath || path is SplinePath { Degree: 1 })
            {
                return path;
            }

            Path stretch = path.Clone();
            stretch.Start = range.IsBoundedBelow ? range.LowerBound : path.Start;
            stretch.End = range.IsBoundedAbove ? range.UpperBound : path.End;
            return stretch;
        }

        private static bool Counts(Interval range, double t) => range == null || range.Contains(t);

        private Meet.Hit Hit(int i) =>
            i >= 0 && i < NumberOfIntersectionPoints
                ? Found.Hits[i]
                : throw new Runtime.Exception(Runtime.ErrorStatus.InvalidIndex);
    }
}
