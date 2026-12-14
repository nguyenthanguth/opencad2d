using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// The outline a group of items of a <see cref="CadVectorPicture"/> is cut to: what a layout viewport shows of model space is
    /// what lies inside its frame, or inside the outline VPCLIP gave it. The rings are closed polygons of straight edges in
    /// drawing units, filled by the even-odd rule so that a ring inside another is a hole. Items that share a clip share the
    /// object, so a writer opens a clip where the object changes.
    /// </summary>
    internal sealed class CadVectorClip
    {
        /// <summary>Makes a clip.</summary>
        /// <param name="rings">The rings as X and Y in turn, each closed implicitly; not null, not empty.</param>
        /// <param name="box">The box that holds the rings.</param>
        /// <param name="isRectangle">Whether the clip is the one axis-aligned rectangle of <paramref name="box"/>.</param>
        public CadVectorClip(IReadOnlyList<double[]> rings, DisplayBox box, bool isRectangle)
        {
            Rings = rings ?? throw new ArgumentNullException(nameof(rings));
            Box = box;
            IsRectangle = isRectangle;
        }

        /// <summary>The rings, each as X and Y in turn, closed implicitly, filled even-odd.</summary>
        public IReadOnlyList<double[]> Rings { get; }

        /// <summary>The box that holds the rings.</summary>
        public DisplayBox Box { get; }

        /// <summary>Whether the clip is the one axis-aligned rectangle <see cref="Box"/>: a frame of a viewport that is not clipped by an outline.</summary>
        public bool IsRectangle { get; }

        /// <summary>Whether a point is inside the clip: inside an odd number of its rings.</summary>
        public bool Contains(double x, double y)
        {
            bool inside = false;

            foreach (double[] ring in Rings)
            {
                if (DisplayItem2.PointInRing(ring, x, y))
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>
        /// The parts of a line of straight pieces that lie inside the clip, each cut where it crosses an edge of a ring: a line from
        /// (0, 0) to (100, 0) through a clip that is the square from (20, -5) to (60, 5) gives the one piece from (20, 0) to (60, 0). A
        /// line whose box misses the box of the clip gives none, one whose box is inside the box of a rectangle is given whole, and
        /// otherwise only the edges whose boxes meet the line's are looked at: a small shape well inside a round outline of hundreds of
        /// edges costs one point test.
        /// </summary>
        /// <param name="xy">The vertices as X and Y in turn.</param>
        /// <param name="closed">Whether the last vertex joins the first.</param>
        /// <returns>The pieces, each as X and Y in turn with two vertices at least; none where the line lies outside.</returns>
        public IReadOnlyList<double[]> Cut(double[] xy, bool closed)
        {
            var pieces = new List<double[]>();
            int count = xy.Length / 2;

            if (count < 2)
            {
                return pieces;
            }

            DisplayBox reach = DisplayBox.Empty;

            for (int i = 0; i < count; i++)
            {
                reach = reach.Add(xy[2 * i], xy[2 * i + 1]);
            }

            if (!Box.Intersects(reach))
            {
                return pieces;
            }

            List<double[]> near = IsRectangle && Box.Contains(reach) ? new List<double[]>() : EdgesNear(reach);

            if (near.Count == 0)
            {
                // No edge comes near the line, so it is all inside or all outside.
                if (IsRectangle ? Box.Contains(reach) : Contains(xy[0], xy[1]))
                {
                    pieces.Add(Whole(xy, closed));
                }

                return pieces;
            }

            var run = new List<double>();
            int segments = closed ? count : count - 1;
            var along = new List<double>();

            for (int s = 0; s < segments; s++)
            {
                double x0 = xy[2 * s];
                double y0 = xy[2 * s + 1];
                double x1 = xy[2 * ((s + 1) % count)];
                double y1 = xy[2 * ((s + 1) % count) + 1];
                var span = new DisplayBox(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
                along.Clear();
                along.Add(0.0);
                along.Add(1.0);

                foreach (double[] edge in near)
                {
                    if (
                        Math.Max(edge[0], edge[2]) < span.MinX
                        || Math.Min(edge[0], edge[2]) > span.MaxX
                        || Math.Max(edge[1], edge[3]) < span.MinY
                        || Math.Min(edge[1], edge[3]) > span.MaxY
                    )
                    {
                        continue;
                    }

                    double t = Crossing(x0, y0, x1, y1, edge[0], edge[1], edge[2], edge[3]);

                    if (t > 0.0 && t < 1.0)
                    {
                        along.Add(t);
                    }
                }

                along.Sort();

                for (int k = 0; k + 1 < along.Count; k++)
                {
                    double t0 = along[k];
                    double t1 = along[k + 1];

                    if (!(t1 - t0 > 1E-12))
                    {
                        continue;
                    }

                    double tm = (t0 + t1) / 2.0;

                    if (Contains(x0 + (x1 - x0) * tm, y0 + (y1 - y0) * tm))
                    {
                        if (run.Count == 0)
                        {
                            run.Add(x0 + (x1 - x0) * t0);
                            run.Add(y0 + (y1 - y0) * t0);
                        }

                        run.Add(x0 + (x1 - x0) * t1);
                        run.Add(y0 + (y1 - y0) * t1);
                    }
                    else if (run.Count > 0)
                    {
                        pieces.Add(run.ToArray());
                        run.Clear();
                    }
                }
            }

            if (run.Count >= 4)
            {
                pieces.Add(run.ToArray());
            }

            return pieces;
        }

        /// <summary>The line as one piece: its vertices, and the first again at the end where it is closed.</summary>
        private static double[] Whole(double[] xy, bool closed)
        {
            if (!closed)
            {
                return xy;
            }

            var all = new double[xy.Length + 2];
            Array.Copy(xy, all, xy.Length);
            all[xy.Length] = xy[0];
            all[xy.Length + 1] = xy[1];
            return all;
        }

        /// <summary>The edges of the rings, each as x0, y0, x1, y1, whose boxes meet a box.</summary>
        private List<double[]> EdgesNear(DisplayBox box)
        {
            var near = new List<double[]>();

            foreach (double[] ring in Rings)
            {
                int n = ring.Length / 2;

                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double ax = ring[2 * j];
                    double ay = ring[2 * j + 1];
                    double bx = ring[2 * i];
                    double by = ring[2 * i + 1];

                    if (
                        Math.Max(ax, bx) >= box.MinX
                        && Math.Min(ax, bx) <= box.MaxX
                        && Math.Max(ay, by) >= box.MinY
                        && Math.Min(ay, by) <= box.MaxY
                    )
                    {
                        near.Add(new[] { ax, ay, bx, by });
                    }
                }
            }

            return near;
        }

        /// <summary>How far along the first line (0 at its start, 1 at its end) it crosses the second line's span; NaN where they are parallel or do not meet.</summary>
        private static double Crossing(
            double x0,
            double y0,
            double x1,
            double y1,
            double ax,
            double ay,
            double bx,
            double by
        )
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double ex = bx - ax;
            double ey = by - ay;
            double denominator = dx * ey - dy * ex;

            if (!(Math.Abs(denominator) > 1E-300))
            {
                return double.NaN;
            }

            double t = ((ax - x0) * ey - (ay - y0) * ex) / denominator;
            double u = ((ax - x0) * dy - (ay - y0) * dx) / denominator;
            return u >= 0.0 && u <= 1.0 ? t : double.NaN;
        }
    }
}
