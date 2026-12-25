using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Viewer
{
    /// <summary>
    /// The part of a drawing a scene of a deep zoom is made of. WPF draws in single precision, so a scene laid out from the
    /// corner of a drawing 1 000 000 wide is some pixels off at 100 pixels a unit; a scene of the window alone is laid out from
    /// the window's middle, its lines and areas cut to the window in double precision.
    /// </summary>
    internal sealed class ViewerWindow
    {
        // The most an arc's chords leave their curve, in pixels of the scale the scene is made at.
        private const double ArcPixels = 0.1;

        public ViewerWindow(DisplayBox box, double scale)
        {
            Box = box;
            Scale = scale;
        }

        public DisplayBox Box { get; }

        /// <summary>The pixels to a drawing unit the scene is made at.</summary>
        public double Scale { get; }

        /// <summary>
        /// Set where a pattern's length depends on the zoom (dots and dashes made as long as a pixel can show): the figures cut
        /// into such a line stand only at <see cref="Scale"/>.
        /// </summary>
        public bool ScaleBound { get; private set; }

        /// <summary>Sets <see cref="ScaleBound"/>, for a part of the scene that holds for one scale alone.</summary>
        public void Bind() => ScaleBound = true;

        /// <summary>The length in drawing units of a pattern as it is drawn; nought for a line drawn solid.</summary>
        public double PeriodOf(double[] dashes, double dashScale)
        {
            if (dashes == null || dashes.Length == 0)
            {
                return 0.0;
            }

            double zoom = Scale * dashScale;

            if (DisplayRules.DashIntervals(dashes, zoom, out double total) == null)
            {
                ScaleBound = true;
                return 0.0;
            }

            // An odd number of lengths is taken twice.
            double asGiven = DashPlacement.PeriodOf(dashes) * (dashes.Length % 2 == 0 ? 1.0 : 2.0) * zoom;
            ScaleBound |= Math.Abs(total - asGiven) > 1e-3 * total;
            return total / Scale;
        }

        /// <summary>Whether every point of a line through points is in the window.</summary>
        public bool Holds(IReadOnlyList<double> xy)
        {
            for (int i = 0; i + 1 < xy.Count; i += 2)
            {
                if (!Box.Contains(xy[i], xy[i + 1]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The parts of a line through points that are in the window, each as X and Y in turn. A dashed one starts a whole
        /// number of patterns along the line, so that its dashes lie where those of the whole line do.
        /// </summary>
        public IEnumerable<double[]> Pieces(IReadOnlyList<double> xy, bool closed, double period)
        {
            int count = xy.Count / 2;

            if (count < 2)
            {
                yield break;
            }

            int segments = closed ? count : count - 1;
            var along = new double[segments + 1];
            var runs = new List<(double From, double To)>();

            for (int i = 0; i < segments; i++)
            {
                int j = (i + 1) % count;
                double x = xy[2 * i];
                double y = xy[2 * i + 1];
                double dx = xy[2 * j] - x;
                double dy = xy[2 * j + 1] - y;
                double length = Math.Sqrt(dx * dx + dy * dy);
                along[i + 1] = along[i] + length;
                double t0 = 0.0;
                double t1 = 1.0;

                if (DisplayClipRegion.ClipLine(Box, x, y, dx, dy, ref t0, ref t1))
                {
                    Join(runs, along[i] + t0 * length, along[i] + t1 * length, period);
                }
            }

            // The runs follow one another along the line, so each is looked for on from the one before.
            int at = 0;

            foreach ((double from, double to) in runs)
            {
                var piece = new List<double>();

                while (at < segments - 1 && along[at + 1] <= from)
                {
                    at++;
                }

                Add(piece, xy, count, along, at, from);

                for (; at < segments - 1 && along[at + 1] < to; at++)
                {
                    Add(piece, xy, count, along, at, along[at + 1]);
                }

                Add(piece, xy, count, along, at, to);
                yield return piece.ToArray();
            }
        }

        /// <summary>The parts of an arc that are in the window, as chords, started as those of <see cref="Pieces"/> are.</summary>
        public IEnumerable<double[]> ArcPieces(DisplayArc2 arc, double period)
        {
            double radius = arc.Radius;
            double sweep = Math.Abs(arc.Sweep);
            double way = arc.Sweep < 0.0 ? -1.0 : 1.0;

            // The angle of a chord that leaves its arc by ArcPixels.
            double step = Math.Min(Math.PI / 8.0, 2.0 * Math.Sqrt(2.0 * ArcPixels / (Scale * radius)));
            var runs = new List<(double From, double To)>();
            var halves = new Stack<(double From, double To)>();
            halves.Push((0.0, sweep));

            while (halves.Count > 0)
            {
                (double from, double to) = halves.Pop();
                var part = new DisplayArc2(
                    arc.Cx,
                    arc.Cy,
                    radius,
                    arc.Start + way * from,
                    way * (to - from),
                    arc.Style,
                    arc.Handle,
                    arc.Layer
                );

                if (!part.Bounds.Intersects(Box))
                {
                    continue;
                }

                if (to - from > step)
                {
                    double middle = 0.5 * (from + to);

                    // The later half first, so that the earlier comes off the stack before it.
                    halves.Push((middle, to));
                    halves.Push((from, middle));
                    continue;
                }

                Join(runs, from * radius, to * radius, period);
            }

            foreach ((double from, double to) in runs)
            {
                int chords = Math.Max(1, (int)Math.Ceiling((to - from) / radius / step));
                var piece = new double[2 * (chords + 1)];

                for (int i = 0; i <= chords; i++)
                {
                    double angle = arc.Start + way * (from + (to - from) * i / chords) / radius;
                    arc.PointAt(angle, out piece[2 * i], out piece[2 * i + 1]);
                }

                // A chord of a huge arc ends millions of pixels past the window, further than WPF holds: cut as a line is.
                foreach (double[] cut in Pieces(piece, false, period))
                {
                    yield return cut;
                }
            }
        }

        /// <summary>A ring of an area cut to the window; empty where nothing of it is in it.</summary>
        public double[] Ring(double[] ring)
        {
            if (Holds(ring))
            {
                return ring;
            }

            var points = new List<GeoPoint2>(ring.Length / 2);

            for (int i = 0; i + 1 < ring.Length; i += 2)
            {
                points.Add(new GeoPoint2(ring[i], ring[i + 1]));
            }

            return CadCommands
                .ClipPolygonToRect(points, Box.MinX, Box.MinY, Box.MaxX, Box.MaxY, 0.0)
                .SelectMany(p => new[] { p.X, p.Y })
                .ToArray();
        }

        // Adds a run along a line, moved back to the start of its pattern, and joins it to the one before where they meet.
        private static void Join(List<(double From, double To)> runs, double from, double to, double period)
        {
            if (period > 0.0)
            {
                from = Math.Floor(from / period) * period;
            }

            // What a cut and the sums of the lengths leave between two parts that touch.
            if (runs.Count > 0 && from <= runs[runs.Count - 1].To + 1e-12 * Math.Max(1.0, Math.Abs(to)))
            {
                runs[runs.Count - 1] = (Math.Min(runs[runs.Count - 1].From, from), to);
            }
            else
            {
                runs.Add((from, to));
            }
        }

        // The point a distance along the line, on its segment i.
        private static void Add(
            List<double> piece,
            IReadOnlyList<double> xy,
            int count,
            double[] along,
            int i,
            double at
        )
        {
            int j = (i + 1) % count;
            double length = along[i + 1] - along[i];
            double t = length > 0.0 ? Math.Max(0.0, Math.Min(1.0, (at - along[i]) / length)) : 0.0;
            piece.Add(xy[2 * i] + (xy[2 * j] - xy[2 * i]) * t);
            piece.Add(xy[2 * i + 1] + (xy[2 * j + 1] - xy[2 * i + 1]) * t);
        }
    }
}
