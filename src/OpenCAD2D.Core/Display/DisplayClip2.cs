using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// The outline of a clipped viewport (VPCLIP): a closed ring of vertices in paper units, an edge going from a vertex to the
    /// next, an arc where the bulge of the first is not nought, as a polyline's bulge says. A circle of radius 30 is two
    /// vertices 60 apart, each with the bulge 1; an L-shape six vertices, every bulge nought. A region with a hole or of several
    /// faces adds its other rings (<see cref="Others"/>), and a point is inside where it is inside an odd number of rings, so that a
    /// ring inside the first is a hole.
    /// </summary>
    public sealed class DisplayClip2
    {
        private readonly double[] _xy;
        private readonly double[] _bulges;
        private readonly double[] _fine;
        private readonly DisplayClip2[] _others;

        /// <summary>Makes an outline.</summary>
        /// <param name="xy">The vertices as x, y pairs, the last joined to the first.</param>
        /// <param name="bulges">The bulge of the edge leaving each vertex: the tangent of a quarter of its sweep, positive for an
        /// arc turning left; nought for a straight edge.</param>
        /// <exception cref="ArgumentNullException">Thrown when an array is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the vertices are fewer than two, or the bulges are not one to a
        /// vertex.</exception>
        public DisplayClip2(double[] xy, double[] bulges)
            : this(xy, bulges, null) { }

        /// <summary>Makes an outline of several rings, as a region with a hole or of several faces has.</summary>
        /// <param name="xy">The vertices of the first ring as x, y pairs, the last joined to the first.</param>
        /// <param name="bulges">The bulge of the edge leaving each vertex of the first ring.</param>
        /// <param name="others">The other rings, each a <see cref="DisplayClip2"/> of its own; null or empty for none. A point is
        /// inside the outline where it is inside an odd number of the rings.</param>
        /// <exception cref="ArgumentNullException">Thrown when an array is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the vertices are fewer than two, or the bulges are not one to a
        /// vertex.</exception>
        public DisplayClip2(double[] xy, double[] bulges, IReadOnlyList<DisplayClip2> others)
        {
            _others = others == null ? new DisplayClip2[0] : others.ToArray();

            for (int i = 0; i < _others.Length; i++)
            {
                if (_others[i] == null)
                {
                    throw new ArgumentException("An outline cannot contain a null ring.", nameof(others));
                }
            }

            _xy = xy ?? throw new ArgumentNullException(nameof(xy));
            _bulges = bulges ?? throw new ArgumentNullException(nameof(bulges));

            if (xy.Length < 4 || xy.Length % 2 != 0 || bulges.Length != xy.Length / 2)
            {
                throw new ArgumentException("An outline has two or more vertices, each with a bulge.", nameof(xy));
            }

            _fine = Flatten(Math.Max(Span() * 1E-5, 1E-9));
        }

        private double Span()
        {
            double minX = double.MaxValue,
                minY = double.MaxValue,
                maxX = double.MinValue,
                maxY = double.MinValue;

            for (int i = 0; i + 1 < _xy.Length; i += 2)
            {
                minX = Math.Min(minX, _xy[i]);
                maxX = Math.Max(maxX, _xy[i]);
                minY = Math.Min(minY, _xy[i + 1]);
                maxY = Math.Max(maxY, _xy[i + 1]);
            }

            return Math.Max(maxX - minX, maxY - minY);
        }

        /// <summary>Gets this ring flattened for region clipping: exact vertices when straight, or scale-relative chords when curved.</summary>
        internal double[] RegionRing()
        {
            for (int i = 0; i < _bulges.Length; i++)
            {
                if (Math.Abs(_bulges[i]) >= 1E-12 && !double.IsInfinity(_bulges[i]))
                {
                    return Flatten(Math.Max(Span() * 1E-4, 1E-9));
                }
            }

            return _fine;
        }

        /// <summary>
        /// Gets the outline carried by a transformation that turns, mirrors and scales alike: each vertex placed, and the bulges
        /// turned about where it mirrors, since a mirror reverses the way an arc turns.
        /// </summary>
        internal DisplayClip2 Transformed(Affine2 m)
        {
            var xy = new double[_xy.Length];
            var bulges = new double[_bulges.Length];
            bool mirrors = m.Determinant < 0.0;

            for (int i = 0; i < _bulges.Length; i++)
            {
                xy[2 * i] = m.X(_xy[2 * i], _xy[2 * i + 1]);
                xy[2 * i + 1] = m.Y(_xy[2 * i], _xy[2 * i + 1]);
                bulges[i] = mirrors ? -_bulges[i] : _bulges[i];
            }

            var others = new DisplayClip2[_others.Length];

            for (int i = 0; i < others.Length; i++)
            {
                others[i] = _others[i].Transformed(m);
            }

            return new DisplayClip2(xy, bulges, others);
        }

        /// <summary>Gets the rings after the first, a hole or another face of the region the outline is of; none for an outline of one ring.</summary>
        public IReadOnlyList<DisplayClip2> Others => _others;

        /// <summary>
        /// Gets every ring as a ring of straight edges, as <see cref="Flatten"/> gives the first, the first ring first and then the
        /// others in order: the rings to fill even-odd, so that a ring inside another is a hole.
        /// </summary>
        /// <param name="tolerance">The farthest a chord may lie from its arc, in paper units; above nought.</param>
        /// <returns>The rings, each as x, y pairs, the last not repeating the first.</returns>
        public IReadOnlyList<double[]> FlattenAll(double tolerance)
        {
            var rings = new List<double[]>(1 + _others.Length);
            AppendFlattened(tolerance, rings);
            return rings;
        }

        private void AppendFlattened(double tolerance, List<double[]> rings)
        {
            rings.Add(Flatten(tolerance));

            foreach (DisplayClip2 other in _others)
            {
                other.AppendFlattened(tolerance, rings);
            }
        }

        /// <summary>Gets the number of vertices of the first ring.</summary>
        public int Count => _bulges.Length;

        /// <summary>Gets the x of a vertex.</summary>
        /// <param name="index">The vertex, from 0.</param>
        /// <returns>The x, in paper units.</returns>
        public double X(int index) => _xy[2 * index];

        /// <summary>Gets the y of a vertex.</summary>
        /// <param name="index">The vertex, from 0.</param>
        /// <returns>The y, in paper units.</returns>
        public double Y(int index) => _xy[2 * index + 1];

        /// <summary>Gets the bulge of the edge leaving a vertex.</summary>
        /// <param name="index">The vertex, from 0.</param>
        /// <returns>The bulge.</returns>
        public double Bulge(int index) => _bulges[index];

        /// <summary>
        /// Gets the outline as a ring of straight edges, an arc cut into pieces whose chords lie no farther from it than a
        /// tolerance, so that a circle of radius 100 cut to 0.01 is a ring of about 220 points. The vertices of the outline are among the
        /// points.
        /// </summary>
        /// <param name="tolerance">The farthest a chord may lie from its arc, in paper units; above nought.</param>
        /// <returns>The ring as x, y pairs, the last not repeating the first.</returns>
        public double[] Flatten(double tolerance)
        {
            var points = new System.Collections.Generic.List<double>(_xy.Length + 16);
            int n = Count;

            for (int i = 0; i < n; i++)
            {
                double x0 = _xy[2 * i];
                double y0 = _xy[2 * i + 1];
                int next = (i + 1) % n;
                double x1 = _xy[2 * next];
                double y1 = _xy[2 * next + 1];
                points.Add(x0);
                points.Add(y0);
                double bulge = _bulges[i];

                if (!(Math.Abs(bulge) >= 1E-12) || double.IsInfinity(bulge))
                {
                    continue;
                }

                if (
                    !DisplayItem2.TryBulgeArc(
                        x0,
                        y0,
                        x1,
                        y1,
                        bulge,
                        out double cx,
                        out double cy,
                        out double radius,
                        out double start,
                        out double sweep
                    )
                )
                {
                    continue;
                }

                double step;

                if (!(tolerance > 0.0) || !(radius > 0.0))
                {
                    step = 2.0 * Math.PI / 4096.0;
                }
                else
                {
                    double ratio = Math.Max(-1.0, Math.Min(1.0, 1.0 - tolerance / radius));
                    step = Math.Max(2.0 * Math.Acos(ratio), 2.0 * Math.PI / 4096.0);
                }

                int pieces = Math.Max(1, Math.Min(4096, (int)Math.Ceiling(Math.Abs(sweep) / step)));

                for (int k = 1; k < pieces; k++)
                {
                    double angle = start + sweep * k / pieces;
                    points.Add(cx + radius * Math.Cos(angle));
                    points.Add(cy + radius * Math.Sin(angle));
                }
            }

            return points.ToArray();
        }

        /// <summary>Gets whether a point lies inside the outline, inside an odd number of its rings; a point on an edge may fall either side.</summary>
        /// <param name="x">The x, in paper units.</param>
        /// <param name="y">The y, in paper units.</param>
        /// <returns>Whether it does.</returns>
        public bool Contains(double x, double y)
        {
            bool inside = Within(x, y);

            foreach (DisplayClip2 other in _others)
            {
                inside ^= other.Contains(x, y);
            }

            return inside;
        }

        private bool Within(double x, double y) => DisplayItem2.PointInRing(_fine, x, y);

        /// <summary>Gets the distance from a point to the nearest edge of the outline, inside it or out.</summary>
        /// <param name="x">The x, in paper units.</param>
        /// <param name="y">The y, in paper units.</param>
        /// <returns>The distance, in paper units.</returns>
        public double DistanceToEdge(double x, double y)
        {
            double best = EdgeDistance(x, y);

            foreach (DisplayClip2 other in _others)
            {
                best = Math.Min(best, other.DistanceToEdge(x, y));
            }

            return best;
        }

        /// <summary>Gets whether any edge of this outline (or its other rings) meets <paramref name="box"/>.</summary>
        internal bool EdgeTouches(DisplayBox box)
        {
            if (box.IsEmpty)
            {
                return false;
            }

            int n = Count;

            for (int i = 0; i < n; i++)
            {
                double x0 = _xy[2 * i];
                double y0 = _xy[2 * i + 1];
                int next = (i + 1) % n;
                double x1 = _xy[2 * next];
                double y1 = _xy[2 * next + 1];
                double bulge = _bulges[i];

                if (
                    Math.Abs(bulge) >= 1E-12
                    && DisplayItem2.TryBulgeArc(
                        x0,
                        y0,
                        x1,
                        y1,
                        bulge,
                        out double cx,
                        out double cy,
                        out double radius,
                        out double start,
                        out double sweep
                    )
                )
                {
                    if (DisplayArc2.ArcTouchesBox(cx, cy, radius, start, sweep, box))
                    {
                        return true;
                    }
                }
                else if (DisplayItem2.SegmentTouchesBox(x0, y0, x1, y1, box))
                {
                    return true;
                }
            }

            foreach (DisplayClip2 other in _others)
            {
                if (other.EdgeTouches(box))
                {
                    return true;
                }
            }

            return false;
        }

        private double EdgeDistance(double x, double y)
        {
            int m = _fine.Length / 2;
            double best = double.MaxValue;

            for (int i = 0, j = m - 1; i < m; j = i++)
            {
                best = Math.Min(
                    best,
                    DisplayItem2.SegmentDistance(x, y, _fine[2 * j], _fine[2 * j + 1], _fine[2 * i], _fine[2 * i + 1])
                );
            }

            return best;
        }
    }
}
