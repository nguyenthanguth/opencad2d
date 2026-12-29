using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A boundary of straight edges that point lists are clipped to, as AutoCAD's <c>ClipBoundary2d</c>. The inside is what
    /// lies on the inner side of every edge, so a boundary must be convex; a list of points is not closed by itself, its
    /// last and first point must be alike for the closing edge to count.
    /// </summary>
    public sealed class ClipBoundary2d : Entity2d
    {
        private List<Point2d> _corners;

        // A boundary that was refused: nothing is clipped to it, not even to the one before.
        private bool _refused;

        /// <summary>Makes one with no boundary yet.</summary>
        public ClipBoundary2d() { }

        /// <summary>Makes the rectangle between two corners.</summary>
        /// <param name="firstCorner">A corner.</param>
        /// <param name="secondCorner">The corner opposite.</param>
        public ClipBoundary2d(Point2d firstCorner, Point2d secondCorner) => Set(firstCorner, secondCorner);

        /// <summary>Makes a boundary of the edges between points that follow one another.</summary>
        /// <param name="clipBoundary">The corners of a convex polygon.</param>
        public ClipBoundary2d(Point2dCollection clipBoundary) => Set(clipBoundary);

        /// <summary>Takes the rectangle between two corners.</summary>
        /// <param name="firstCorner">A corner.</param>
        /// <param name="secondCorner">The corner opposite.</param>
        /// <returns>
        /// <see cref="ClipError.InvalidClipBoundary"/> where it has no area; to clip after that throws
        /// <see cref="InvalidOperationException"/>, as in AutoCAD 2021.
        /// </returns>
        public ClipError Set(Point2d firstCorner, Point2d secondCorner)
        {
            Live();
            double left = Math.Min(firstCorner.X, secondCorner.X);
            double right = Math.Max(firstCorner.X, secondCorner.X);
            double low = Math.Min(firstCorner.Y, secondCorner.Y);
            double high = Math.Max(firstCorner.Y, secondCorner.Y);
            double near = Tolerance.Global.EqualPoint;
            if (!(right - left > near && high - low > near))
            {
                return Refuse();
            }

            _refused = false;
            _corners = new List<Point2d>
            {
                new(left, low),
                new(right, low),
                new(right, high),
                new(left, high),
                new(left, low),
            };
            return ClipError.OK;
        }

        /// <summary>Takes the edges between points that follow one another.</summary>
        /// <param name="clipBoundary">The corners.</param>
        /// <returns>
        /// <see cref="ClipError.InvalidClipBoundary"/> where there are not two places apart; to clip after that throws
        /// <see cref="InvalidOperationException"/>, as in AutoCAD 2021.
        /// </returns>
        public ClipError Set(Point2dCollection clipBoundary)
        {
            Live();
            List<Point2d> corners = List(clipBoundary);
            if (!corners.Exists(corner => !corner.IsEqualTo(corners[0])))
            {
                return Refuse();
            }

            _refused = false;
            _corners = corners;
            return ClipError.OK;
        }

        /// <summary>
        /// The part of a chain of segments inside the boundary. Where the chain leaves and comes back the two places follow
        /// each other in the list. A label says what each point of the result is: the place of the given point, or of the
        /// point outside that it stands for where the chain leaves; where it comes in, less than nought, minus the edge's
        /// number and one; nought for the first. A chain that starts inside and never comes in from outside is said to
        /// be <see cref="ClipCondition.AllSegmentsInside"/>, also where it leaves, as AutoCAD 2021 says.
        /// </summary>
        /// <param name="rawVertices">The points of the chain.</param>
        /// <returns>The result.</returns>
        /// <exception cref="InvalidOperationException">The boundary given last was refused.</exception>
        public ClipBoundary2dData ClipPolyline(Point2dCollection rawVertices) => Clipped(List(rawVertices), false);

        /// <summary>
        /// The part of a polygon inside the boundary, its first point again at the end. Where the polygon is not closed by a
        /// last point like the first, AutoCAD 2021 gives another polygon than the one inside; this gives the one inside.
        /// </summary>
        /// <param name="rawVertices">The corners of the polygon.</param>
        /// <returns>The result.</returns>
        /// <exception cref="InvalidOperationException">The boundary given last was refused.</exception>
        public ClipBoundary2dData ClipPolygon(Point2dCollection rawVertices) => Clipped(List(rawVertices), true);

        private protected override Entity2d Copy()
        {
            var copy = (ClipBoundary2d)MemberwiseClone();
            copy._corners = _corners == null ? null : new List<Point2d>(_corners);
            return copy;
        }

        private protected override void Apply(Matrix2d transform) =>
            _corners = _corners?.ConvertAll(p => p.TransformBy(transform));

        private protected override bool Same(Entity2d other, Tolerance tolerance)
        {
            List<Point2d> its = ((ClipBoundary2d)other)._corners;
            bool same = its?.Count == _corners?.Count;
            for (int i = 0; same && i < (_corners?.Count ?? 0); i++)
            {
                same = _corners[i].IsEqualTo(its[i], tolerance);
            }

            return same;
        }

        private protected override bool Holds(Point2d point, Tolerance tolerance)
        {
            for (int i = 0; _corners != null && i + 1 < _corners.Count; i++)
            {
                Vector2d edge = _corners[i + 1] - _corners[i];
                Vector2d to = point - _corners[i];
                double t =
                    edge.LengthSqrd > 0.0 ? Math.Min(Math.Max(to.DotProduct(edge) / edge.LengthSqrd, 0.0), 1.0) : 0.0;
                if ((to - (edge * t)).Length <= tolerance.EqualPoint)
                {
                    return true;
                }
            }

            return false;
        }

        private ClipError Refuse()
        {
            _corners = null;
            _refused = true;
            return ClipError.InvalidClipBoundary;
        }

        private static List<Point2d> List(Point2dCollection points)
        {
            var list = new List<Point2d>(points.Count);
            foreach (Point2d point in points)
            {
                list.Add(point);
            }

            return list;
        }

        // Which way round the corners go.
        private double Turn()
        {
            double area = 0.0;
            for (int i = 0; i < _corners.Count; i++)
            {
                Point2d a = _corners[i];
                Point2d b = _corners[(i + 1) % _corners.Count];
                area += (a.X * b.Y) - (b.X * a.Y);
            }

            return area < 0.0 ? -1.0 : 1.0;
        }

        // How far a point is to the inner side of an edge.
        private double Inner(int edge, Point2d point, double turn)
        {
            Vector2d way = _corners[edge + 1] - _corners[edge];
            double length = way.Length;
            Vector2d to = point - _corners[edge];
            return length > 0.0 ? turn * ((way.X * to.Y) - (way.Y * to.X)) / length : 0.0;
        }

        private ClipBoundary2dData Clipped(List<Point2d> given, bool polygon)
        {
            Live();
            if (_refused)
            {
                throw new InvalidOperationException();
            }

            double near = Tolerance.Global.EqualPoint;
            if (_corners == null)
            {
                return new ClipBoundary2dData(ClipCondition.AllSegmentsOutsideZeroWinds, new(), new());
            }

            // The point a polygon is closed with, and its place.
            int closing = 0;
            if (polygon && given.Count > 1 && given[0].IsEqualTo(given[^1]))
            {
                closing = given.Count - 1;
                given.RemoveAt(closing);
            }

            double turn = Turn();
            var list = new List<(Point2d Point, int Label)>(given.Count);
            for (int i = 0; i < given.Count; i++)
            {
                // The first corner of a closed polygon is the closing point too, which AutoCAD 2021 labels it by.
                list.Add((given[i], i == 0 ? closing : i));
            }

            for (int e = 0; e + 1 < _corners.Count && list.Count > 0; e++)
            {
                var next = new List<(Point2d Point, int Label)>();
                void Add(Point2d point, int label)
                {
                    if (next.Count == 0 || !next[^1].Point.IsEqualTo(point))
                    {
                        next.Add((point, label));
                    }
                }

                // A segment from one place to the next: where it crosses the edge, and its end where that is inside.
                void Segment((Point2d Point, int Label) a, (Point2d Point, int Label) b, bool keep)
                {
                    double from = Inner(e, a.Point, turn);
                    double to = Inner(e, b.Point, turn);
                    bool inside = to >= -near;
                    if (inside != from >= -near)
                    {
                        Point2d cross = a.Point + ((b.Point - a.Point) * (from / (from - to)));
                        Add(cross, inside ? -(e + 1) : b.Label);
                    }

                    if (inside && keep)
                    {
                        Add(b.Point, b.Label);
                    }
                }

                if (Inner(e, list[0].Point, turn) >= -near)
                {
                    Add(list[0].Point, list[0].Label);
                }

                for (int i = 1; i < list.Count; i++)
                {
                    Segment(list[i - 1], list[i], true);
                }

                if (polygon && list.Count > 1)
                {
                    Segment(list[^1], list[0], false);
                }

                list = next;
            }

            if (polygon && list.Count > 1)
            {
                if (list[^1].Point.IsEqualTo(list[0].Point))
                {
                    list.RemoveAt(list.Count - 1);
                }

                list.Add(list[0]);
            }

            var vertices = new Point2dCollection();
            var labels = new IntegerCollection();
            for (int i = 0; i < list.Count; i++)
            {
                vertices.Add(list[i].Point);
                labels.Add(i == 0 ? 0 : list[i].Label);
            }

            ClipCondition condition = Condition(given, polygon, turn, near);

            // A chain that starts inside and nowhere comes in from outside: AutoCAD 2021 calls it all inside.
            if (
                !polygon
                && condition == ClipCondition.SegmentsIntersect
                && Enumerable.Range(0, _corners.Count - 1).All(e => Inner(e, given[0], turn) >= -near)
                && list.TrueForAll(point => point.Label >= 0)
            )
            {
                condition = ClipCondition.AllSegmentsInside;
            }

            return new ClipBoundary2dData(condition, vertices, labels);
        }

        private ClipCondition Condition(List<Point2d> given, bool polygon, double turn, double near)
        {
            int edges = _corners.Count - 1;
            bool all = given.Count > 0;
            foreach (Point2d point in given)
            {
                for (int e = 0; all && e < edges; e++)
                {
                    all = Inner(e, point, turn) >= -near;
                }
            }

            if (all)
            {
                return ClipCondition.AllSegmentsInside;
            }

            int segments = polygon ? given.Count : given.Count - 1;
            for (int i = 0; i < segments; i++)
            {
                Point2d a = given[i];
                Point2d b = given[(i + 1) % given.Count];
                double low = 0.0;
                double high = 1.0;
                for (int e = 0; e < edges; e++)
                {
                    double from = Inner(e, a, turn) + near;
                    double to = Inner(e, b, turn) + near;
                    if (from < 0.0 && to < 0.0)
                    {
                        high = -1.0;
                    }
                    else if (from < 0.0)
                    {
                        low = Math.Max(low, from / (from - to));
                    }
                    else if (to < 0.0)
                    {
                        high = Math.Min(high, from / (from - to));
                    }
                }

                // A segment that only grazes a corner does not count.
                if ((high - low) * a.GetDistanceTo(b) > 1e3 * near)
                {
                    return ClipCondition.SegmentsIntersect;
                }
            }

            // How often the segments go round the boundary: the whole turns of the angle they are seen under from its middle.
            var seen = default(Vector2d);
            for (int e = 0; e < edges; e++)
            {
                seen += _corners[e].GetAsVector() / edges;
            }

            double angle = 0.0;
            for (int i = 0; i < segments; i++)
            {
                Vector2d a = given[i].GetAsVector() - seen;
                Vector2d b = given[(i + 1) % given.Count].GetAsVector() - seen;
                angle += Math.Atan2((a.X * b.Y) - (a.Y * b.X), a.DotProduct(b));
            }

            int winds = (int)(Math.Abs(angle) / (2.0 * Math.PI) + 1e-9);
            return winds == 0 ? ClipCondition.AllSegmentsOutsideZeroWinds
                : winds % 2 != 0 ? ClipCondition.AllSegmentsOutsideOddWinds
                : ClipCondition.AllSegmentsOutsideEvenWinds;
        }
    }

    /// <summary>What a <see cref="ClipBoundary2d"/> leaves of a list of points, as AutoCAD's <c>ClipBoundary2dData</c>.</summary>
    public struct ClipBoundary2dData
    {
        internal ClipBoundary2dData(ClipCondition condition, Point2dCollection vertices, IntegerCollection labels)
        {
            ClipCondition = condition;
            ClippedVertices = vertices;
            ClippedSegmentSourceLabel = labels;
        }

        /// <summary>Gets how the list lies to the boundary.</summary>
        public ClipCondition ClipCondition { get; }

        /// <summary>Gets the points left.</summary>
        public Point2dCollection ClippedVertices { get; }

        /// <summary>Gets what each point comes from.</summary>
        public IntegerCollection ClippedSegmentSourceLabel { get; }

        /// <summary>Whether two hold the same collections.</summary>
        /// <param name="a">The first.</param>
        /// <param name="b">The second.</param>
        /// <returns>True where they do.</returns>
        public static bool operator ==(ClipBoundary2dData a, ClipBoundary2dData b) => a.IsEqualTo(b);

        /// <summary>Whether two do not hold the same collections.</summary>
        /// <param name="a">The first.</param>
        /// <param name="b">The second.</param>
        /// <returns>True where they do not.</returns>
        public static bool operator !=(ClipBoundary2dData a, ClipBoundary2dData b) => !a.IsEqualTo(b);

        /// <summary>Whether it holds the same collections as another.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(ClipBoundary2dData a) =>
            ClipCondition == a.ClipCondition
            && ReferenceEquals(ClippedVertices, a.ClippedVertices)
            && ReferenceEquals(ClippedSegmentSourceLabel, a.ClippedSegmentSourceLabel);

        /// <summary>Whether it equals another object.</summary>
        /// <param name="obj">The other.</param>
        /// <returns>True where it does.</returns>
        public override bool Equals(object obj) => obj is ClipBoundary2dData other && IsEqualTo(other);

        /// <summary>A number for hashing.</summary>
        /// <returns>The number.</returns>
        public override int GetHashCode() => HashCode.Combine(ClipCondition, ClippedVertices);
    }
}
