using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Geometry
{
    public abstract partial class Curve3d
    {
        /// <summary>
        /// The curves a composite curve, a polyline or the offset of a composite curve is made of, or the stretches of them
        /// between two parameters. A first or last stretch goes on as its curve does where the range goes past the end.
        /// </summary>
        /// <param name="interval">
        /// The parameters; null, or one without both bounds, takes every part whole. Of a composite curve of two segments 10
        /// long, the range from 5 to 15 gives the second half of one and the first half of the other.
        /// </param>
        /// <returns>New curves, or null for a curve that is not made of parts.</returns>
        public Curve3d[] Explode(Interval interval)
        {
            Path path = Path;
            double low = double.NegativeInfinity;
            double high = double.PositiveInfinity;
            if (interval != null && interval.IsBounded)
            {
                low = Math.Min(interval.LowerBound, interval.UpperBound);
                high = Math.Max(interval.LowerBound, interval.UpperBound);
            }

            if (path is ChainPath chain)
            {
                var found = new List<Curve3d>();
                for (int i = 0; i < chain.Parts.Count; i++)
                {
                    Path part = chain.Parts[i];
                    bool first = i == 0;
                    bool last = i == chain.Parts.Count - 1;
                    double from = chain.Global(i, part.Start);
                    double to = chain.Global(i, part.End);
                    if ((!first && high <= from + 1e-9) || (!last && low >= to - 1e-9))
                    {
                        continue;
                    }

                    Path copy = part.Clone();
                    if (double.IsFinite(low) && (first || low > from))
                    {
                        copy.Start = chain.Local(i, low);
                    }

                    if (double.IsFinite(high) && (last || high < to))
                    {
                        copy.End = chain.Local(i, high);
                    }

                    found.Add(Wrap(copy));
                }

                return found.ToArray();
            }

            if (path is SplinePath { Degree: 1, Weights: null, IsPeriodic: false } polyline)
            {
                var found = new List<Curve3d>();
                int count = polyline.Control.Count - 1;
                for (int i = 0; i < count; i++)
                {
                    double start = polyline.Knots[i + 1];
                    double width = polyline.Knots[i + 2] - start;
                    bool first = i == 0;
                    bool last = i == count - 1;
                    if (!(width > 0.0) || (!first && high <= start + 1e-9) || (!last && low >= start + width - 1e-9))
                    {
                        continue;
                    }

                    double a = double.IsFinite(low) && (first || low > start) ? (low - start) / width : 0.0;
                    double b = double.IsFinite(high) && (last || high < start + width) ? (high - start) / width : 1.0;
                    Point3d from = polyline.Control[i];
                    found.Add(Wrap(new LinePath(from, polyline.Control[i + 1] - from, a, b)));
                }

                return found.ToArray();
            }

            if (path is OffsetPath { Base: ChainPath under } beside)
            {
                // Each part of the curve this one lies beside, offset by itself.
                var found = Array.ConvertAll(Wrap(under.Clone()).Explode(interval), curve =>
                    (Curve3d)
                        new OffsetCurve3d(
                            new OffsetPath(curve.Geometry, beside.Normal, beside.Distance)
                            {
                                Moved = beside.Moved,
                                Reversed = beside.Reversed,
                            }
                        )
                );
                if (beside.Reversed)
                {
                    Array.Reverse(found);
                }

                return found;
            }

            return null;
        }

        // The parameters of places a chord height apart along the whole curve.
        internal List<double> Places(double height)
        {
            Path path = Path;
            if (path is ChainPath chain)
            {
                var all = new List<double>();
                for (int i = 0; i < chain.Parts.Count; i++)
                {
                    List<double> part = Wrap(chain.Parts[i].Clone()).Places(height);
                    for (int k = i == 0 ? 0 : 1; k < part.Count; k++)
                    {
                        all.Add(chain.Global(i, part[k]));
                    }
                }

                return all;
            }

            return Array.ConvertAll(GetSamplePoints(path.Start, path.End, height), p => p.Parameter).ToList();
        }

        /// <summary>
        /// A box round the stretch of the curve between two parameters, which may lie outside its bounds: along the stretch
        /// for a straight curve, else along the axes. A bound that is not there counts as 1e12, as AutoCAD's.
        /// </summary>
        /// <param name="range">The parameters.</param>
        /// <returns>A new box.</returns>
        /// <exception cref="NullReferenceException">No range, as AutoCAD.</exception>
        public BoundBlock3d GetBoundBlockOf(Interval range)
        {
            (double from, double to) = Asked(range);
            return Path is LinePath line && line.Vector.LengthSqrd > 0.0 && from != to
                ? Along(line, from, to)
                : Stretched(from, to);
        }

        /// <summary>
        /// The box along the axes round the stretch of the curve between two parameters: of a segment from (1, 1) to (9, 7),
        /// from 0.2 to 0.7, the box from (2.6, 2.2) to (6.6, 5.2), 1e-8 larger on each side as AutoCAD's.
        /// </summary>
        /// <param name="range">The parameters; outside the bounds of a spline they count as the bounds.</param>
        /// <returns>A new box.</returns>
        /// <exception cref="NullReferenceException">No range, as AutoCAD.</exception>
        public BoundBlock3d GetOrthoBoundBlockOf(Interval range)
        {
            (double from, double to) = Asked(range);
            return Stretched(from, to);
        }

        private static (double, double) Asked(Interval range) =>
            (range.IsBoundedBelow ? range.LowerBound : -BoxEnd, range.IsBoundedAbove ? range.UpperBound : BoxEnd);

        private BoundBlock3d Stretched(double from, double to)
        {
            (from, to) = (Math.Min(from, to), Math.Max(from, to));
            Path path = Path;
            return path is SplinePath or ChainPath ? Box(path.Clamp(from), path.Clamp(to)) : Box(from, to);
        }

        /// <summary>
        /// The curve seen square onto a plane, by <see cref="Tolerance.Global"/>: see
        /// <see cref="GetProjectedEntity(Plane, Vector3d, Tolerance)"/>.
        /// </summary>
        /// <param name="projectionPlane">The plane.</param>
        /// <returns>A new curve, or the point the curve is seen as.</returns>
        public Entity3d GetOrthoProjectEntity(Plane projectionPlane) =>
            GetOrthoProjectEntity(projectionPlane, Tolerance.Global);

        /// <summary>The curve seen square onto a plane.</summary>
        /// <param name="projectionPlane">The plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new curve, or the point the curve is seen as.</returns>
        public Entity3d GetOrthoProjectEntity(Plane projectionPlane, Tolerance tolerance) =>
            GetProjectedEntity(projectionPlane, projectionPlane.Normal, tolerance);

        /// <summary>The curve carried along a direction onto a plane, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="projectionPlane">The plane.</param>
        /// <param name="projectDirection">The direction.</param>
        /// <returns>A new curve, or the point the curve is seen as.</returns>
        public Entity3d GetProjectedEntity(Plane projectionPlane, Vector3d projectDirection) =>
            GetProjectedEntity(projectionPlane, projectDirection, Tolerance.Global);

        /// <summary>
        /// The curve carried along a direction onto a plane. A straight curve stays one, an arc becomes an arc of an ellipse
        /// (or of a circle), a spline or a polyline keeps its points carried along, a composite curve each of its curves. A
        /// segment along the direction is a <see cref="Position3d"/>; an arc seen edge on is the segment it covers.
        /// </summary>
        /// <param name="projectionPlane">The plane.</param>
        /// <param name="projectDirection">The direction, not along the plane.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>A new curve or point, with the parameters of this one where the kind allows.</returns>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a direction of no length or along the plane, where AutoCAD 2021 gives numbers that are none;
        /// eNotImplementedYet for an offset curve, where it stops with a fatal error.
        /// </exception>
        public Entity3d GetProjectedEntity(Plane projectionPlane, Vector3d projectDirection, Tolerance tolerance)
        {
            if (
                !(projectDirection.Length > tolerance.EqualVector)
                || Math.Abs(projectDirection.GetNormal().DotProduct(projectionPlane.Normal)) <= tolerance.EqualVector
            )
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            return Projected(Matrix3d.Projection(projectionPlane, projectDirection.GetNormal()), tolerance);
        }

        private Entity3d Projected(Matrix3d map, Tolerance tolerance)
        {
            Path path = Path;
            if (path is LinePath line)
            {
                Point3d origin = line.Origin.TransformBy(map);
                Vector3d vector = (line.Origin + line.Vector).TransformBy(map) - origin;
                return vector.Length <= tolerance.EqualPoint
                    ? new Position3d(origin)
                    : Wrap(new LinePath(origin, vector, line.Start, line.End));
            }

            if (path is ConicPath conic)
            {
                return Conics.Seen(conic, map, tolerance);
            }

            if (path is ChainPath chain)
            {
                var curves = new List<Curve3d>();
                foreach (Path part in chain.Parts)
                {
                    if (Wrap(part.Clone()).Projected(map, tolerance) is Curve3d curve)
                    {
                        curves.Add(curve);
                    }
                }

                return curves.Count == 0
                    ? new Position3d(path.Point(path.Start).TransformBy(map))
                    : new CompositeCurve3d(curves.ToArray());
            }

            if (path is not SplinePath spline)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.NotImplementedYet);
            }

            // A polyline counts the lengths of its new chords; a spline keeps its knots and, fitted, its points.
            if (this is PolylineCurve3d)
            {
                return new PolylineCurve3d(Splines.Chords(spline.Control.ConvertAll(point => point.TransformBy(map))));
            }

            var copy = (Curve3d)Clone();
            copy.TransformBy(map);
            return copy;
        }

        /// <summary>
        /// The point of the curve nearest a point as seen along a direction, by <see cref="Tolerance.Global"/>.
        /// </summary>
        /// <param name="point">The point.</param>
        /// <param name="projectDirection">The direction.</param>
        /// <returns>The point on this curve.</returns>
        public PointOnCurve3d GetProjectedClosestPointTo(Point3d point, Vector3d projectDirection) =>
            GetProjectedClosestPointTo(point, projectDirection, Tolerance.Global);

        /// <summary>
        /// The point of the curve nearest a point as seen along a direction: seen from above, the point of a sloping segment
        /// under or over the point given.
        /// </summary>
        /// <param name="point">The point.</param>
        /// <param name="projectDirection">The direction.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The point on this curve, not the one seen.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a direction of no length.</exception>
        public PointOnCurve3d GetProjectedClosestPointTo(Point3d point, Vector3d projectDirection, Tolerance tolerance)
        {
            Matrix3d map = Onto(projectDirection, tolerance);
            return new PointOnCurve3d(this, Seen(Path, map).Closest(point.TransformBy(map)));
        }

        /// <summary>
        /// The points of two curves nearest each other as seen along a direction, by <see cref="Tolerance.Global"/>.
        /// </summary>
        /// <param name="curve3d">The other curve.</param>
        /// <param name="projectDirection">The direction.</param>
        /// <returns>Two points, this curve's first.</returns>
        public PointOnCurve3d[] GetProjectedClosestPointTo(Curve3d curve3d, Vector3d projectDirection) =>
            GetProjectedClosestPointTo(curve3d, projectDirection, Tolerance.Global);

        /// <summary>The points of two curves nearest each other as seen along a direction.</summary>
        /// <param name="curve3d">The other curve.</param>
        /// <param name="projectDirection">The direction.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>Two points, this curve's first, each on its own curve.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a direction of no length.</exception>
        public PointOnCurve3d[] GetProjectedClosestPointTo(
            Curve3d curve3d,
            Vector3d projectDirection,
            Tolerance tolerance
        )
        {
            Matrix3d map = Onto(projectDirection, tolerance);
            (double s, double t) = Nearest.Of(Seen(Path, map), Seen(curve3d.Path, map), tolerance);
            return new[] { new PointOnCurve3d(this, s), new PointOnCurve3d(curve3d, t) };
        }

        // Along a direction onto the plane square to it.
        private static Matrix3d Onto(Vector3d direction, Tolerance tolerance)
        {
            if (!(direction.Length > tolerance.EqualVector))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            Vector3d unit = direction.GetNormal();
            return Matrix3d.Projection(new Plane(Point3d.Origin, unit), unit);
        }

        // A path as seen through a projection, its parameters kept.
        private static Path Seen(Path path, Matrix3d map)
        {
            if (path is LinePath line)
            {
                Point3d origin = line.Origin.TransformBy(map);
                Vector3d vector = (line.Origin + line.Vector).TransformBy(map) - origin;
                if (vector.Length > 1e-12 * line.Vector.Length)
                {
                    return new LinePath(origin, vector, line.Start, line.End);
                }
            }

            return new SeenPath(path, map);
        }
    }
}
