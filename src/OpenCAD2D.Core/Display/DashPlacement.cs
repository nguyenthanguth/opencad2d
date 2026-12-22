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

        /// <summary>
        /// How much of each end of the line is drawn on (a dash made longer) where the pattern would leave a gap there; nought for
        /// none. For a pattern that starts with a dot (<see cref="DashEnds.HasDotEnds"/>) it is what is left of the dashes at the
        /// start, and a dot is drawn there.
        /// </summary>
        public double Extend { get; }

        /// <summary>How much of the end of the line is drawn on: as much as <see cref="Extend"/> and a little over, for the last dash of a phase kept to 1/4096 of a pattern may end that much short of the end drawn on.</summary>
        public double ExtendEnd { get; }
    }

    /// <summary>
    /// What a viewport needs to lay the pattern of an item out again at the length its pattern has there: the stretch the item
    /// belongs to (the whole of the line or curve the pattern was laid out along, of which an item may be a part), and whether
    /// that is a closed curve. Held by the style of the item.
    /// </summary>
    internal sealed class DashSpan
    {
        /// <summary>An item that is a stretch of its own, open: a line, an arc, an open curve, a segment of a polyline with PLINEGEN off.</summary>
        public static readonly DashSpan Open = new DashSpan(false, double.NaN, 0.0, 0.0, true);

        /// <summary>An item that is a closed curve of its own whose pattern starts at its start: a circle, a closed ellipse.</summary>
        public static readonly DashSpan Curve = new DashSpan(true, double.NaN, 0.0, 0.0, true);

        /// <summary>An item that is a closed polyline of its own, its pattern starting at its second vertex.</summary>
        public static readonly DashSpan Polygon = new DashSpan(true, double.NaN, 0.0, double.NaN, true);

        /// <summary>Makes the span of an item that is part of a stretch, or of a closed polyline whose second vertex is not the one of its chain.</summary>
        /// <param name="closed">Whether the stretch is a closed curve.</param>
        /// <param name="total">The length of the whole stretch, in drawing units.</param>
        /// <param name="along">How far along the stretch the item starts, in drawing units.</param>
        /// <param name="origin">How far along the stretch a closed curve's pattern starts, in drawing units.</param>
        public DashSpan(bool closed, double total, double along, double origin)
            : this(closed, total, along, origin, false) { }

        private DashSpan(bool closed, double total, double along, double origin, bool shared)
        {
            Closed = closed;
            Total = total;
            Along = along;
            Origin = origin;
            IsShared = shared;
        }

        /// <summary>
        /// Gets whether the span is one of the three that every item of its kind has (<see cref="Open"/>, <see cref="Curve"/> and
        /// <see cref="Polygon"/>): the styles of those are shared by all the items of a layout, where the style of any other span
        /// is the item's own and is not kept to share.
        /// </summary>
        public bool IsShared { get; }

        /// <summary>Gets whether the stretch is a closed curve, its pattern squeezed to go round a whole number of times.</summary>
        public bool Closed { get; }

        /// <summary>Gets the length of the whole stretch; NaN where the item is all of it.</summary>
        public double Total { get; }

        /// <summary>Gets how far along the stretch the item starts.</summary>
        public double Along { get; }

        /// <summary>Gets how far along a closed stretch its pattern starts; NaN where it starts at the end of the first side of the item.</summary>
        public double Origin { get; }
    }

    /// <summary>How the pattern falls on one item of a stretch, as <see cref="DashPlacement.Item"/> works it out, in drawing units.</summary>
    internal readonly struct DashItemLayout
    {
        public DashItemLayout(bool continuous, double scale, double phase, double extendStart, double extendEnd)
        {
            Continuous = continuous;
            Scale = scale;
            Phase = phase;
            ExtendStart = extendStart;
            ExtendEnd = extendEnd;
        }

        /// <summary>Whether the item is drawn with no dashes at all.</summary>
        public bool Continuous { get; }

        /// <summary>What the pattern is multiplied by to go round a closed curve a whole number of times; 1 for an open one.</summary>
        public double Scale { get; }

        /// <summary>How far along the pattern (scaled, and by the factor of the viewport) the item starts, not yet kept to a pattern's length.</summary>
        public double Phase { get; }

        /// <summary>How much of the start of the item is drawn on; for a pattern that starts with a dot, how much has no dashes, below nought where the start of the item is not that of the stretch and so has no dot.</summary>
        public double ExtendStart { get; }

        /// <summary>How much of the end of the item is drawn on; as <see cref="ExtendStart"/> for a pattern that starts with a dot.</summary>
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
    /// <para>
    /// A pattern whose first dash is a dot (D is 0: DOT, ACAD_ISO07W100) is shifted the same way, to r / 2, and then the first
    /// dot and the last are moved to the ends of the stretch: DOT (a dot every 6.35) on a line 50 long has dots at 0, 9.125,
    /// 15.475, ... 40.875 and 50, on one 10 long at 0 and 10, and one shorter than the pattern a dot at each end (a polyline: at
    /// each vertex). Nothing of the pattern is drawn before the first dot's place, r / 2, nor from the last one's on. AutoCAD 2021's
    /// plot leaves out the last dot of a stretch with an arc in it (its chords fall short of the arc); here it is drawn.
    /// </para>
    /// <para>
    /// A layout viewport that makes the patterns so many times as long (PSLTSCALE 1 at 2:1: half as long on the model) has the same
    /// rules at that length (<see cref="Item"/>): a DASHED line 100 long has there a pattern of 9.525 and its dashes run 0 to 5.54,
    /// 8.72 to 15.07 and so on, as AutoCAD 2021 plots them.
    /// </para>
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
            bool dot = !(first > 0.0); // a dot is a length of nothing, and stays so whatever the scale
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

            if (dot)
            {
                return Dotted(dashes, period, rest);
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

        // A pattern that starts with a dot, on an open stretch: its dots at rest / 2, and on each pattern after it. The first and
        // the last of those are the ends' dots instead, so the dashes run only from the middle of the gap after the first to the
        // middle of the gap before the last: that much is given as what the ends take.
        private static DashLayout Dotted(double[] dashes, double period, double rest)
        {
            double least = period / 4096.0;
            double phase = Quantised(period - rest / 2.0, period);

            if (phase >= period)
            {
                phase = 0.0;
            }

            double half = phase > 0.0 ? period - phase : 0.0;
            return new DashLayout(
                false,
                1.0,
                phase,
                half + Math.Max(dashes[1] / 2.0, least),
                half + Math.Max(dashes[dashes.Length - 1] / 2.0, least)
            );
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

        /// <summary>
        /// How the pattern falls on one item of a stretch it was laid out along: the layout of the whole stretch
        /// (<see cref="Open"/> or <see cref="Closed"/>) and what part of it the item takes. Everything is in drawing units, the
        /// pattern as the item is drawn with it, which is its <paramref name="dashes"/> multiplied by <paramref name="factor"/>:
        /// 1 for the display list's own, the factor of the viewport for model space seen through one that scales its linetypes.
        /// </summary>
        /// <param name="dashes">The dashes of the linetype, not multiplied by the factor.</param>
        /// <param name="closed">Whether the stretch is a closed curve.</param>
        /// <param name="total">The length of the whole stretch.</param>
        /// <param name="along">How far along the stretch the item starts.</param>
        /// <param name="origin">How far along a closed stretch its pattern starts.</param>
        /// <param name="length">The length of the item.</param>
        /// <param name="factor">What the dashes are multiplied by: more than nought.</param>
        /// <param name="tolerance">The tolerance lengths are compared by.</param>
        public static DashItemLayout Item(
            double[] dashes,
            bool closed,
            double total,
            double along,
            double origin,
            double length,
            double factor,
            Tolerance tolerance
        )
        {
            // The layout is the same whatever the unit: worked in the pattern's own, where it is the one of the display list.
            double unit = 1.0 / factor;
            total *= unit;
            along *= unit;
            origin *= unit;
            length *= unit;
            DashLayout layout = closed ? Closed(dashes, total, tolerance) : Open(dashes, total, tolerance);

            if (layout.Continuous)
            {
                return new DashItemLayout(true, 1.0, 0.0, 0.0, 0.0);
            }

            double phase = closed ? Mod(along - origin, total) : layout.Phase + along;
            double head = Math.Max(0.0, Math.Min(length, layout.Extend - along));
            double tail = Math.Max(0.0, Math.Min(length, layout.ExtendEnd - (total - along - length)));

            // A pattern that starts with a dot has one at the ends of the stretch and not at those of a part of it.
            if (!closed && !(dashes[0] > 0.0))
            {
                head = along > tolerance.EqualPoint && head > 0.0 ? -head : head;
                tail = total - along - length > tolerance.EqualPoint && tail > 0.0 ? -tail : tail;
            }

            return new DashItemLayout(false, layout.Scale, phase * factor, head * factor, tail * factor);
        }

        /// <summary>How far along a pattern of the length <paramref name="period"/> a distance falls: kept to the pattern and to 1/4096 of it, as the styles of laid-out dashes are.</summary>
        /// <param name="phase">The distance.</param>
        /// <param name="period">The length of the pattern.</param>
        public static double Settle(double phase, double period) =>
            period > 0.0 ? Mod(Quantised(Mod(phase, period), period), period) : 0.0;

        /// <summary>The length of an item along its way, in drawing units: a chain through its vertices (back to the first where closed), an arc along its curve.</summary>
        /// <param name="item">A <see cref="DisplayPolyline2"/> or a <see cref="DisplayArc2"/>.</param>
        public static double LengthOf(DisplayItem2 item)
        {
            if (item is DisplayArc2 arc)
            {
                return Math.Abs(arc.Sweep) * arc.Radius;
            }

            var chain = (DisplayPolyline2)item;
            int count = chain.Count;
            double sum = 0.0;

            for (int i = 0; i + 1 < count; i++)
            {
                double dx = chain.VertexX(i + 1) - chain.VertexX(i);
                double dy = chain.VertexY(i + 1) - chain.VertexY(i);
                sum += Math.Sqrt(dx * dx + dy * dy);
            }

            if (chain.Closed && count > 2)
            {
                double dx = chain.VertexX(0) - chain.VertexX(count - 1);
                double dy = chain.VertexY(0) - chain.VertexY(count - 1);
                sum += Math.Sqrt(dx * dx + dy * dy);
            }

            return sum;
        }

        /// <summary>
        /// The length of the first segment of the item a polyline starts with: an arc's length, a chain's first side; for a chain of
        /// samples, the length of the samples that make its first edge (<paramref name="firstEdgeEnd"/> is where the first edge ends
        /// among them, as the builder noted it; the first side where it is not known).
        /// </summary>
        /// <param name="item">A <see cref="DisplayPolyline2"/> or a <see cref="DisplayArc2"/>.</param>
        /// <param name="firstEdgeEnd">Where the first edge ends among the samples of a chain; -1 where it is not known.</param>
        public static double FirstSegmentOf(DisplayItem2 item, int firstEdgeEnd)
        {
            if (item is DisplayArc2)
            {
                return LengthOf(item);
            }

            var chain = (DisplayPolyline2)item;

            if (chain.Count < 2)
            {
                return 0.0;
            }

            int end = chain.IsSampled && firstEdgeEnd >= 1 && firstEdgeEnd < chain.Count ? firstEdgeEnd : 1;
            double sum = 0.0;

            for (int i = 0; i < end; i++)
            {
                double dx = chain.VertexX(i + 1) - chain.VertexX(i);
                double dy = chain.VertexY(i + 1) - chain.VertexY(i);
                sum += Math.Sqrt(dx * dx + dy * dy);
            }

            return sum;
        }

        /// <summary>The length of a pattern: its dashes and gaps together.</summary>
        /// <param name="dashes">The dashes.</param>
        public static double PeriodOf(double[] dashes)
        {
            double sum = 0.0;

            foreach (double dash in dashes)
            {
                sum += dash;
            }

            return sum;
        }

        /// <summary>What is left of a number after the whole moduli are taken from it, rounding down (-1 modulo 19.05 is 18.05); nought for a modulus that is not more than nought.</summary>
        /// <param name="value">The number divided.</param>
        /// <param name="modulus">What it is divided by.</param>
        public static double Mod(double value, double modulus) =>
            modulus > 0.0 ? value - Math.Floor(value / modulus) * modulus : 0.0;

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
        /// <summary>
        /// Whether what an item's layout takes of its ends is that of a pattern starting with a dot: then the dashes run only
        /// between, from the size of <paramref name="extendStart"/> after the start to the size of <paramref name="extendEnd"/>
        /// before the end, and a dot is drawn at the start where <paramref name="extendStart"/> is above nought and at the end where
        /// <paramref name="extendEnd"/> is.
        /// </summary>
        /// <param name="dashes">The dashes the item is drawn in; null for none.</param>
        /// <param name="extendStart">What the layout takes of the start.</param>
        /// <param name="extendEnd">What the layout takes of the end.</param>
        public static bool HasDotEnds(double[] dashes, double extendStart, double extendEnd) =>
            dashes != null && dashes.Length > 1 && !(dashes[0] > 0.0) && (extendStart != 0.0 || extendEnd != 0.0);

        /// <summary>The part of a line through points from <paramref name="from"/> to <paramref name="to"/> along it; null where there is none.</summary>
        /// <param name="xy">The vertices as X and Y in turn.</param>
        /// <param name="from">How far along the line the part starts, in drawing units.</param>
        /// <param name="to">How far along the line it ends.</param>
        public static double[] Between(double[] xy, double from, double to)
        {
            double[] head = to > from ? Head(xy, to) : null;
            return head == null ? null : Tail(head, to - from);
        }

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
