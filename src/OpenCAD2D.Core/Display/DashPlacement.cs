using System;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>Where the dash pattern of a linetype falls on one line or curve, as <see cref="DashPlacement"/> works it out.</summary>
    internal readonly struct DashLayout
    {
        /// <summary>The layout of a line whose pattern starts at its start, the pattern as it is.</summary>
        public static readonly DashLayout AtStart = new DashLayout(false, 1.0, 0.0, 0.0, 0.0);

        public DashLayout(bool continuous, double scale, double phase, double extend, double extendEnd)
        {
            Continuous = continuous;
            Scale = scale;
            Phase = phase;
            Extend = extend;
            ExtendEnd = extendEnd;
        }

        /// <summary>Whether the line is drawn with no dashes at all: it is shorter than one pattern.</summary>
        public bool Continuous { get; }

        /// <summary>What the pattern is multiplied by: 1, but for a closed curve, whose pattern is stretched or squeezed to go round a whole number of times.</summary>
        public double Scale { get; }

        /// <summary>How far into the pattern, scaled, the start of the line falls; nought where the pattern starts at the start.</summary>
        public double Phase { get; }

        /// <summary>How much of each end of the line is drawn on (a dash made longer) where the pattern would leave a gap there; nought for none.</summary>
        public double Extend { get; }

        /// <summary>How much of the end of the line is drawn on: as much as <see cref="Extend"/> and a little over, for the last dash of a phase kept to 1/4096 of a pattern may end that much short of the end drawn on.</summary>
        public double ExtendEnd { get; }
    }

    /// <summary>
    /// Where a dashed linetype starts on a line or a curve, as AutoCAD 2021 draws it (measured on the PDF plots of accoreconsole
    /// of DASHED, CENTER, HIDDEN, DASHDOT, DIVIDE, PHANTOM, BORDER and GAS_LINE on lines, arcs, circles, ellipses, splines and
    /// polylines, at LTSCALE 1 and 2): the pattern is not started at the start of the line but laid out so that the first dash
    /// and the last are alike.
    /// <list type="bullet">
    /// <item>
    /// A line, an arc, an open ellipse, a spline (a closed one too), a polyline with PLINEGEN on (as one) or each segment of one with PLINEGEN off:
    /// a pattern of length P whose first dash is D, on a stretch of length L of P or more, is shifted so that its first dash starts
    /// at (r - D) / 2 from the start, r being what is left of L after the whole patterns (L mod P): the dash at the start and the
    /// one at the end are cut alike or, where r is more than D, both a dash made longer by (r - D) / 2 (the stretch of gap that
    /// would be left at the end of the line is drawn on). A stretch shorter than P is drawn continuous. A DASHED line (12.7 and
    /// 6.35) 100 long starts 3.975 before its start, so its dashes run 0 to 8.725, 15.075 to 27.775 and so on; 150 long it starts
    /// 1.975 after it, so the first runs 0 to 14.675.
    /// </item>
    /// <item>
    /// A circle, a closed ellipse, a closed polyline with PLINEGEN on: the pattern is stretched or squeezed to go round
    /// a whole number of times, the number of patterns L / P rounded and at least 2, and starts at the start of the curve (a circle
    /// at its angle 0; a polyline at its second vertex). A circle of radius 20 and DASHED goes round 7 times, each 17.95 long.
    /// One shorter than P is drawn continuous.
    /// </item>
    /// </list>
    /// A pattern whose first dash is a dot (D is 0) is shifted the same way but has no ends drawn on: AutoCAD moves its first and
    /// last dots to the ends of the line, which is not done.
    /// </summary>
    internal static class DashPlacement
    {
        /// <summary>The layout of a line or curve that has two ends.</summary>
        /// <param name="dashes">The dashes in drawing units, on and off in turn, from a first dash.</param>
        /// <param name="length">The length of the stretch the pattern runs along as one.</param>
        /// <param name="tolerance">The tolerance lengths are compared by.</param>
        public static DashLayout Open(double[] dashes, double length, Tolerance tolerance)
        {
            if (!TryMeasure(dashes, length, out double period, out bool drawn))
            {
                return DashLayout.AtStart;
            }

            double eps = tolerance.EqualPoint;
            double first = dashes[0];
            double rest;

            if (length < period - eps)
            {
                if (drawn)
                {
                    return new DashLayout(true, 1.0, 0.0, 0.0, 0.0);
                }

                rest = length;
            }
            else
            {
                rest = Math.Max(0.0, length - Math.Floor((length + eps) / period) * period);
            }

            double start = (rest - first) / 2.0;

            // The phase is kept to 1/4096 of a pattern, and the stretch drawn on is worked out from it, so that lines of nearly the
            // same length have the very same layout and share a style.
            if (start > eps)
            {
                double phase = Quantised(period - start, period);
                return phase >= period
                    ? new DashLayout(false, 1.0, 0.0, 0.0, 0.0)
                    : new DashLayout(
                        false,
                        1.0,
                        phase,
                        first > eps ? period - phase : 0.0,
                        first > eps ? period - phase + period / 4096.0 : 0.0
                    );
            }

            return new DashLayout(false, 1.0, Math.Min(Quantised(Math.Max(0.0, -start), period), period), 0.0, 0.0);
        }

        /// <summary>A distance along a pattern kept to 1/4096 of the pattern's length: the same number for every distance that rounds to it.</summary>
        /// <param name="distance">The distance.</param>
        /// <param name="period">The length of the pattern.</param>
        public static double Quantised(double distance, double period) =>
            Math.Round(distance / period * 4096.0) * period / 4096.0;

        /// <summary>The layout of a closed curve.</summary>
        /// <param name="dashes">The dashes in drawing units, on and off in turn.</param>
        /// <param name="length">The length all the way round.</param>
        /// <param name="tolerance">The tolerance lengths are compared by.</param>
        public static DashLayout Closed(double[] dashes, double length, Tolerance tolerance)
        {
            if (!TryMeasure(dashes, length, out double period, out bool drawn))
            {
                return DashLayout.AtStart;
            }

            if (length < period - tolerance.EqualPoint && drawn)
            {
                return new DashLayout(true, 1.0, 0.0, 0.0, 0.0);
            }

            double times = Math.Max(2.0, Math.Floor(length / period + 0.5));
            return new DashLayout(false, length / (times * period), 0.0, 0.0, 0.0);
        }

        private static bool TryMeasure(double[] dashes, double length, out double period, out bool drawn)
        {
            period = 0.0;
            drawn = false;

            if (dashes == null || dashes.Length < 2 || !(length > 0.0) || double.IsInfinity(length))
            {
                return false;
            }

            for (int i = 0; i < dashes.Length; i++)
            {
                if (double.IsNaN(dashes[i]) || double.IsInfinity(dashes[i]) || dashes[i] < 0.0)
                {
                    return false;
                }

                period += dashes[i];
                drawn |= i % 2 == 0 && dashes[i] > 0.0;
            }

            return period > 0.0 && !double.IsInfinity(period);
        }
    }

    /// <summary>The stretches at the two ends of a line that a laid-out pattern leaves drawn on.</summary>
    internal static class DashEnds
    {
        /// <summary>The first <paramref name="length"/> of a line through points, as X and Y in turn; null for no length or a line of no length.</summary>
        /// <param name="xy">The vertices as X and Y in turn.</param>
        /// <param name="length">How much of the start of the line to take, in drawing units.</param>
        public static double[] Head(double[] xy, double length)
        {
            if (!(length > 0.0) || xy.Length < 4)
            {
                return null;
            }

            var taken = new System.Collections.Generic.List<double> { xy[0], xy[1] };
            double left = length;

            for (int i = 2; i + 1 < xy.Length && left > 0.0; i += 2)
            {
                double dx = xy[i] - xy[i - 2];
                double dy = xy[i + 1] - xy[i - 1];
                double step = Math.Sqrt(dx * dx + dy * dy);

                if (step > left)
                {
                    double t = left / step;
                    taken.Add(xy[i - 2] + dx * t);
                    taken.Add(xy[i - 1] + dy * t);
                    break;
                }

                taken.Add(xy[i]);
                taken.Add(xy[i + 1]);
                left -= step;
            }

            return taken.Count >= 4 ? taken.ToArray() : null;
        }

        /// <summary>The last <paramref name="length"/> of a line through points, as X and Y in turn, in the direction the line runs; null for no length or a line of no length.</summary>
        /// <param name="xy">The vertices as X and Y in turn.</param>
        /// <param name="length">How much of the end of the line to take, in drawing units.</param>
        public static double[] Tail(double[] xy, double length)
        {
            var turned = new double[xy.Length];

            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                turned[i] = xy[xy.Length - 2 - i];
                turned[i + 1] = xy[xy.Length - 1 - i];
            }

            double[] head = Head(turned, length);

            if (head == null)
            {
                return null;
            }

            Array.Reverse(head);

            for (int i = 0; i + 1 < head.Length; i += 2)
            {
                double x = head[i];
                head[i] = head[i + 1];
                head[i + 1] = x;
            }

            return head;
        }
    }
}
