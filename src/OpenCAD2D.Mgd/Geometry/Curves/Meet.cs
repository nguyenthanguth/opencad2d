using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // Where two paths meet: the points with the parameter of each, in the order AutoCAD 2021 gives them, and for two straight
    // ones that run along each other the range they share.
    internal static class Meet
    {
        internal struct Hit
        {
            internal Point3d Point;
            internal double A;
            internal double B;
            internal bool Tangent;
        }

        internal sealed class Result
        {
            internal List<Hit> Hits = new();

            // The parts they share, in the first curve's order.
            internal List<Shared> Overlaps = new();
        }

        // The range of each curve of one shared part, and whether it runs one way on both.
        internal struct Shared
        {
            internal Interval A;
            internal Interval B;
            internal bool SameWay;
        }

        internal static Result Of(Path a, Path b, Tolerance tolerance)
        {
            var result = new Result();
            double near = tolerance.EqualPoint;
            if (Chain(a) || Chain(b))
            {
                Chains(a, b, tolerance, result);
            }
            else if (a is LinePath line && b is LinePath other)
            {
                Lines(line, other, near, result);
            }
            else if (a is LinePath first && b is ConicPath conic)
            {
                LineConic(first, conic, near, result, false);
            }
            else if (a is ConicPath round && b is LinePath second)
            {
                LineConic(second, round, near, result, true);
            }
            else if (a is ConicPath one && b is ConicPath two && Circles(one, two, near))
            {
                Arcs(one, two, near, result);
            }
            else
            {
                Numeric(a, b, near, result);
            }

            return result;
        }

        private static bool Circles(ConicPath a, ConicPath b, double near) =>
            a.A == a.B
            && b.A == b.B
            && a.Normal.CrossProduct(b.Normal).Length <= 1e-10
            && Math.Abs(a.Normal.DotProduct(b.Center - a.Center)) <= near;

        // A meeting counts where each parameter is within the bounds, the tolerance measured along the curve.
        private static void Add(
            Result result,
            Path a,
            Path b,
            double ta,
            double tb,
            Point3d point,
            bool tangent,
            double near
        )
        {
            if (a.Within(ta, near) && b.Within(tb, near))
            {
                result.Hits.Add(
                    new Hit
                    {
                        Point = point,
                        A = ta,
                        B = tb,
                        Tangent = tangent,
                    }
                );
            }
        }

        private static void Lines(LinePath a, LinePath b, double near, Result result)
        {
            double squareA = a.Vector.LengthSqrd;
            double squareB = b.Vector.LengthSqrd;
            if (!(squareA > 0.0 && squareB > 0.0))
            {
                return;
            }

            Vector3d across = a.Vector.CrossProduct(b.Vector);
            if (across.LengthSqrd <= 1e-24 * squareA * squareB)
            {
                if ((b.Origin - a.Origin).CrossProduct(a.Vector).Length / Math.Sqrt(squareA) <= near)
                {
                    Along(a, b, near, result);
                }

                return;
            }

            if (Crossing(a, b, across, near, out double ta, out double tb, out Point3d point))
            {
                Add(result, a, b, ta, tb, point, false, near);
            }
        }

        // Lines are parallel where the sine between them is under 1e-12, whatever the tolerance: AutoCAD 2021 gives a point
        // of two segments 1e6 long 1e-6 apart at one end, and an overlap at 1e-11. Coordinates of 1e6 are written to 1e-10,
        // so the slack of a point grows with its distance from the origin.
        //
        // Where two lines that are not parallel meet. An end within the tolerance of the other line counts, and the point
        // is that of the two lines carried on.
        private static bool Crossing(
            LinePath a,
            LinePath b,
            Vector3d across,
            double near,
            out double ta,
            out double tb,
            out Point3d point
        )
        {
            Vector3d between = b.Origin - a.Origin;
            double square = across.LengthSqrd;
            ta = between.CrossProduct(b.Vector).DotProduct(across) / square;
            tb = between.CrossProduct(a.Vector).DotProduct(across) / square;

            // Most pairs miss by far: those are told first, with no point made.
            if (!a.Within(ta, near) || !b.Within(tb, near))
            {
                point = default;
                return false;
            }

            bool insideA = ta >= a.Start && ta <= a.End;
            bool insideB = tb >= b.Start && tb <= b.End;
            point = a.Point(ta);
            Point3d one = insideA ? point : a.Point(a.Clamp(ta));
            Point3d two = b.Point(insideB ? tb : b.Clamp(tb));
            ta = a.Clamp(ta);
            tb = b.Clamp(tb);
            double gap = (one - two).LengthSqrd;
            return gap <= near * near || gap <= 1e-24 * point.GetAsVector().LengthSqrd;
        }

        // The points alone of two straight curves, or null: what IntersectWith asks, with nothing else to make.
        internal static Point3d[] Points(LinePath a, LinePath b, Tolerance tolerance)
        {
            Vector3d across = a.Vector.CrossProduct(b.Vector);
            if (across.LengthSqrd > 1e-24 * a.Vector.LengthSqrd * b.Vector.LengthSqrd)
            {
                return Crossing(a, b, across, tolerance.EqualPoint, out _, out _, out Point3d point)
                    ? new[] { point }
                    : null;
            }

            return LinearEntity3d.Points(Of(a, b, tolerance));
        }

        // The points alone of two whole circles of one plane, or null where they are not such a pair.
        internal static bool Points(ConicPath a, ConicPath b, Tolerance tolerance, out Point3d[] points)
        {
            points = null;
            double near = tolerance.EqualPoint;
            if (a.End - a.Start < Path.TwoPi || b.End - b.Start < Path.TwoPi || !Circles(a, b, near))
            {
                return false;
            }

            int count = Cross(a, b, near, out Point3d one, out Point3d two, out _);
            points =
                count == 2 ? new[] { one, two }
                : count == 1 ? new[] { one }
                : null;
            return true;
        }

        // How many points two circles of one plane and two centres have, the first to the left.
        private static int Cross(
            ConicPath a,
            ConicPath b,
            double near,
            out Point3d one,
            out Point3d two,
            out bool touching
        )
        {
            one = two = default;
            touching = false;
            Vector3d between = b.Center - a.Center;
            double distance = between.Length;
            double r = a.A;
            double s = b.A;
            if (distance <= near || distance > r + s + near || distance < Math.Abs(r - s) - near)
            {
                return 0;
            }

            Vector3d u = between / distance;
            Vector3d left = a.Normal.CrossProduct(u);
            double along = ((distance * distance) + (r * r) - (s * s)) / (2.0 * distance);
            touching = distance >= r + s - near || distance <= Math.Abs(r - s) + near;
            double height = touching ? 0.0 : Math.Sqrt(Math.Max(0.0, (r * r) - (along * along)));
            if (touching)
            {
                along = Math.CopySign(r, along);
            }

            one = a.Center + (u * along) + (left * height);
            two = a.Center + (u * along) - (left * height);
            return touching ? 1 : 2;
        }

        private static void Along(LinePath a, LinePath b, double near, Result result)
        {
            double scale = b.Vector.DotProduct(a.Vector) / a.Vector.LengthSqrd;
            double offset = a.ParameterOf(b.Origin);
            double from = offset + (scale * (scale > 0.0 ? b.Start : b.End));
            double to = offset + (scale * (scale > 0.0 ? b.End : b.Start));
            double low = Math.Max(a.Start, from);
            double high = Math.Min(a.End, to);
            double slack = near / a.Vector.Length;
            if (high < low - slack)
            {
                return;
            }

            if (high <= low + slack)
            {
                // End to end: one point.
                double at = double.IsFinite(low) ? low : high;
                Add(result, a, b, at, b.ParameterOf(a.Point(at)), a.Point(at), false, near);
                return;
            }

            double one = double.IsFinite(low) ? (low - offset) / scale : double.NegativeInfinity * Math.Sign(scale);
            double two = double.IsFinite(high) ? (high - offset) / scale : double.PositiveInfinity * Math.Sign(scale);
            result.Overlaps.Add(
                new Shared
                {
                    A = Range(low, high),
                    B = Range(Math.Min(one, two), Math.Max(one, two)),
                    SameWay = scale > 0.0,
                }
            );
        }

        private static Interval Range(double low, double high) =>
            double.IsFinite(low)
                ? double.IsFinite(high)
                    ? new Interval(low, high, 1e-12)
                    : new Interval(true, low, 1e-12)
                : double.IsFinite(high)
                    ? new Interval(false, high, 1e-12)
                    : Interval.Unbounded;

        // The line in the axes of the conic, where the conic is the circle of radius 1. Of two points the first lies to the
        // left, seen from the centre towards the line; through the centre, the first is the one the line's way.
        private static void LineConic(LinePath line, ConicPath conic, double near, Result result, bool swapped)
        {
            Vector3d normal = conic.Normal;
            Vector3d away = line.Origin - conic.Center;
            double rise = line.Vector.DotProduct(normal);
            if (Math.Abs(rise) > 1e-12 * line.Vector.Length || Math.Abs(away.DotProduct(normal)) > near)
            {
                // Out of the plane: it can only pierce it.
                if (Math.Abs(rise) > 1e-12 * line.Vector.Length)
                {
                    double t = -away.DotProduct(normal) / rise;
                    Point3d point = line.Point(t);
                    double angle = conic.ParameterOf(point);
                    if (conic.Point(angle).DistanceTo(point) <= near)
                    {
                        Add(result, line, conic, angle, t, point, swapped, false, near);
                    }
                }

                return;
            }

            double ox = away.DotProduct(conic.X) / conic.A;
            double oy = away.DotProduct(conic.Y) / conic.B;
            double dx = line.Vector.DotProduct(conic.X) / conic.A;
            double dy = line.Vector.DotProduct(conic.Y) / conic.B;
            double square = (dx * dx) + (dy * dy);
            if (!(square > 0.0))
            {
                return;
            }

            double middle = -((ox * dx) + (oy * dy)) / square;
            double fx = ox + (dx * middle);
            double fy = oy + (dy * middle);
            double foot = Math.Sqrt((fx * fx) + (fy * fy));
            double reach = near / Math.Min(conic.A, conic.B);
            if (foot > 1.0 + reach)
            {
                return;
            }

            if (foot >= 1.0 - reach)
            {
                // The point given is the arc's.
                double angle = conic.ParameterOf(line.Point(middle));
                Add(result, line, conic, angle, middle, conic.Point(angle), swapped, true, near);
                return;
            }

            double half = Math.Sqrt((1.0 - (foot * foot)) / square);
            double turn = (fx * dy) - (fy * dx);
            double side = foot > reach && turn < 0.0 ? -1.0 : 1.0;
            foreach (double t in new[] { middle + (side * half), middle - (side * half) })
            {
                Point3d point = line.Point(t);
                Add(result, line, conic, conic.ParameterOf(point), t, point, swapped, false, near);
            }
        }

        // The conic's parameter, the line's, and which of the two the caller gave first.
        private static void Add(
            Result result,
            LinePath line,
            ConicPath conic,
            double angle,
            double t,
            Point3d point,
            bool swapped,
            bool tangent,
            double near
        )
        {
            if (swapped)
            {
                Add(result, conic, line, angle, t, point, tangent, near);
            }
            else
            {
                Add(result, line, conic, t, angle, point, tangent, near);
            }
        }

        private static void Arcs(ConicPath a, ConicPath b, double near, Result result)
        {
            if (a.Center.DistanceTo(b.Center) <= near && Math.Abs(a.A - b.A) <= near)
            {
                Round(a, b, near, result);
                return;
            }

            int count = Cross(a, b, near, out Point3d one, out Point3d two, out bool touching);
            for (int i = 0; i < count; i++)
            {
                Point3d point = i == 0 ? one : two;
                Add(result, a, b, a.ParameterOf(point), b.ParameterOf(point), point, touching, near);
            }
        }

        // Two arcs of one circle: the angles both run over, given as each counts them.
        private static void Round(ConicPath a, ConicPath b, double near, Result result)
        {
            bool same = a.Normal.DotProduct(b.Normal) > 0.0;
            Point3d first = b.Point(same ? b.Start : b.End);
            Vector3d away = first - a.Center;
            double from = Math.Atan2(away.DotProduct(a.Y), away.DotProduct(a.X)) - a.Phase;
            from += Path.TwoPi * Math.Ceiling((a.Start - from - (near / a.A)) / Path.TwoPi);
            double sweep = b.End - b.Start;
            foreach (double turn in new[] { -Path.TwoPi, 0.0, Path.TwoPi })
            {
                double low = Math.Max(a.Start, from + turn);
                double high = Math.Min(a.End, from + turn + sweep);
                if (high - low > near / a.A)
                {
                    double at = same ? b.Start + (low - from - turn) : b.End - (high - from - turn);
                    result.Overlaps.Add(
                        new Shared
                        {
                            A = Range(low, high),
                            B = Range(at, at + high - low),
                            SameWay = same,
                        }
                    );
                }
            }

            // Arcs of more than half a turn can share two stretches: in the second arc's order, as AutoCAD 2021.
            result.Overlaps.Sort((x, y) => x.B.LowerBound.CompareTo(y.B.LowerBound));
        }

        // Whether a path is made of straight or round pieces end to end, which are met one by one.
        private static bool Chain(Path path) =>
            path is ChainPath || path is SplinePath { Degree: 1, Weights: null, IsPeriodic: false };

        // The pieces of a chain, each with the chain's parameter at its two ends.
        private static List<(Path Part, double From, double To)> Pieces(Path path)
        {
            var pieces = new List<(Path, double, double)>();
            if (path is ChainPath chain)
            {
                for (int i = 0; i < chain.Parts.Count; i++)
                {
                    Path part = chain.Parts[i];
                    pieces.Add((part, chain.Global(i, part.Start), chain.Global(i, part.End)));
                }
            }
            else if (Chain(path))
            {
                List<double> at = path.Breaks();
                for (int i = 0; i + 1 < at.Count; i++)
                {
                    Point3d from = path.Point(at[i]);
                    pieces.Add((new LinePath(from, path.Point(at[i + 1]) - from, 0.0, 1.0), at[i], at[i + 1]));
                }
            }
            else
            {
                pieces.Add((path, path.Start, path.End));
            }

            return pieces;
        }

        private static void Chains(Path a, Path b, Tolerance tolerance, Result result)
        {
            double near = tolerance.EqualPoint;
            bool roundA = a.Closed(near);
            bool roundB = b.Closed(near);
            var others = Pieces(b);
            foreach ((Path one, double fromA, double toA) in Pieces(a))
            {
                double Up(double t) => Chain(a) ? fromA + ((t - one.Start) / (one.End - one.Start) * (toA - fromA)) : t;
                foreach ((Path two, double fromB, double toB) in others)
                {
                    double Over(double t) =>
                        Chain(b) ? fromB + ((t - two.Start) / (two.End - two.Start) * (toB - fromB)) : t;
                    Result found = Of(one, two, tolerance);
                    foreach (Hit hit in found.Hits)
                    {
                        Hit moved = hit;
                        moved.A = Up(hit.A);
                        moved.B = Over(hit.B);

                        // A meeting at a corner is found by the two pieces that end and start there.
                        if (
                            !result.Hits.Exists(h =>
                                h.Point.DistanceTo(moved.Point) <= Math.Max(near, 1e-9)
                                && Again(h.A, moved.A, a, roundA)
                                && Again(h.B, moved.B, b, roundB)
                            )
                        )
                        {
                            result.Hits.Add(moved);
                        }
                    }

                    foreach (Shared part in found.Overlaps)
                    {
                        result.Overlaps.Add(
                            new Shared
                            {
                                A = Range(Up(part.A.LowerBound), Up(part.A.UpperBound)),
                                B = Range(Over(part.B.LowerBound), Over(part.B.UpperBound)),
                                SameWay = part.SameWay,
                            }
                        );
                    }
                }
            }

            // As AutoCAD 2021, the parts two pieces share stay the parts of those pieces, and where two pieces meet at a
            // corner of a shared stretch the point is given too.
            Sort(a, b, result);
        }

        // Whether two parameters of a curve are one place: equal, or the two ends of a closed one.
        private static bool Again(double s, double t, Path path, bool round) =>
            Math.Abs(s - t) <= 1e-7 * Math.Max(1.0, Math.Abs(t))
            || (round && Math.Abs(Math.Abs(s - t) - (path.End - path.Start)) <= 1e-7 * Math.Max(1.0, path.End));

        // Shared parts that go on into each other are one.
        private static void Join(List<Shared> parts)
        {
            parts.Sort((x, y) => x.A.LowerBound.CompareTo(y.A.LowerBound));
            for (int i = parts.Count - 1; i > 0; i--)
            {
                Shared one = parts[i - 1];
                Shared two = parts[i];
                double end = one.SameWay ? one.B.UpperBound : one.B.LowerBound;
                double start = two.SameWay ? two.B.LowerBound : two.B.UpperBound;
                if (
                    one.SameWay == two.SameWay
                    && Math.Abs(two.A.LowerBound - one.A.UpperBound) <= 1e-7
                    && Math.Abs(start - end) <= 1e-7
                )
                {
                    one.A = Range(one.A.LowerBound, two.A.UpperBound);
                    one.B = one.SameWay
                        ? Range(one.B.LowerBound, two.B.UpperBound)
                        : Range(two.B.LowerBound, one.B.UpperBound);
                    parts[i - 1] = one;
                    parts.RemoveAt(i);
                }
            }
        }

        // In the first curve's order; where only the first is straight, in the second's, as AutoCAD 2021.
        private static void Sort(Path a, Path b, Result result)
        {
            bool second = a is LinePath && b is not LinePath;
            result.Hits.Sort(
                (x, y) =>
                {
                    int order = second ? x.B.CompareTo(y.B) : x.A.CompareTo(y.A);
                    return order != 0 ? order
                        : second ? x.A.CompareTo(y.A)
                        : x.B.CompareTo(y.B);
                }
            );
        }

        // Where two curves run along each other: such a part ends at an end of one of the two, so the ends that lie on the
        // other curve are taken two by two, and the stretch between is shared where places along it lie on both.
        private static void Alike(Path a, Path b, double near, Result result)
        {
            if (!double.IsFinite(a.Start + a.End) || !double.IsFinite(b.Start + b.End))
            {
                return;
            }

            var ends = new List<double>();
            bool On(Path path, Point3d point, out double t)
            {
                t = path.Closest(point);
                double reach = Math.Max(Math.Max(near, 1e-9), 1e-12 * point.GetAsVector().Length);
                return path.Point(t).DistanceTo(point) <= reach;
            }

            foreach (double s in new[] { a.Start, a.End })
            {
                if (On(b, a.Point(s), out _))
                {
                    ends.Add(s);
                }
            }

            foreach (double t in new[] { b.Start, b.End })
            {
                if (On(a, b.Point(t), out double s))
                {
                    ends.Add(s);
                }
            }

            ends.Sort();
            for (int i = 0; i + 1 < ends.Count; i++)
            {
                double low = ends[i];
                double width = ends[i + 1] - low;
                if (!(width > 1e-7))
                {
                    continue;
                }

                bool shared = true;
                for (int k = 1; shared && k <= 7; k++)
                {
                    shared = On(b, a.Point(low + (width * k / 8.0)), out _);
                }

                if (!shared)
                {
                    continue;
                }

                // Just inside the ends, so that a closed curve's two names of one place are told apart.
                double first = b.Closest(a.Point(low + (width * 0.01)));
                double last = b.Closest(a.Point(low + (width * 0.99)));
                bool same = last > first;
                double from = b.Closest(a.Point(low));
                double to = b.Closest(a.Point(low + width));
                from = same ? (from > first ? b.Start : from) : (from < first ? b.End : from);
                to = same ? (to < last ? b.End : to) : (to > last ? b.Start : to);
                result.Overlaps.Add(
                    new Shared
                    {
                        A = Range(low, low + width),
                        B = Range(Math.Min(from, to), Math.Max(from, to)),
                        SameWay = same,
                    }
                );
            }

            Join(result.Overlaps);
        }

        // Any two paths: seeds where their chords come near, then Newton on the square of the distance.
        private static void Numeric(Path a, Path b, double near, Result result)
        {
            (double[] ta, Point3d[] pa, double[] slackA) = Chords(a);
            (double[] tb, Point3d[] pb, double[] slackB) = Chords(b);

            // Curves can run along each other only where two of their four ends are near the other curve, the two ends of
            // what they share: their chords tell that cheaply.
            int ends =
                (Near(pa[0], pb, slackB, near) ? 1 : 0)
                + (Near(pa[^1], pb, slackB, near) ? 1 : 0)
                + (Near(pb[0], pa, slackA, near) ? 1 : 0)
                + (Near(pb[^1], pa, slackA, near) ? 1 : 0);
            if (ends > 1)
            {
                Alike(a, b, near, result);
            }

            for (int i = 0; i + 1 < ta.Length; i++)
            {
                for (int j = 0; j + 1 < tb.Length; j++)
                {
                    double slack = slackA[i] + slackB[j] + near;
                    if (
                        Apart(pa[i].X, pa[i + 1].X, pb[j].X, pb[j + 1].X, slack)
                        || Apart(pa[i].Y, pa[i + 1].Y, pb[j].Y, pb[j + 1].Y, slack)
                        || Apart(pa[i].Z, pa[i + 1].Z, pb[j].Z, pb[j + 1].Z, slack)
                    )
                    {
                        continue;
                    }

                    double s = 0.5 * (ta[i] + ta[i + 1]);
                    if (result.Overlaps.Exists(o => o.A.Contains(ta[i]) && o.A.Contains(ta[i + 1])))
                    {
                        continue;
                    }

                    double t = 0.5 * (tb[j] + tb[j + 1]);
                    Descend(a, b, ref s, ref t);
                    Touch(a, b, ref s, ref t, near);
                    Point3d point = a.Point(s);

                    // Newton gets no nearer than the numbers are written: 1e-9, or more far from the origin.
                    double reach = Math.Max(Math.Max(near, 1e-9), 1e-12 * point.GetAsVector().Length);
                    if (point.DistanceTo(b.Point(t)) <= reach && !Known(result, a, s, point, near))
                    {
                        Vector3d va = a.Derivative(s, 1);
                        Vector3d vb = b.Derivative(t, 1);
                        bool tangent = va.CrossProduct(vb).Length <= 1e-5 * va.Length * vb.Length;
                        Add(result, a, b, s, t, point, tangent, near);
                    }
                }
            }

            result.Hits.RemoveAll(h => result.Overlaps.Exists(o => o.A.Contains(h.A)));
            Sort(a, b, result);
        }

        // Where two curves touch, the distance grows with the fourth power of the way off and Newton on it stops some 1e-5
        // short. There the point is that where the tangents run one way and the gap is square to them; it is taken where the
        // curves are within the tolerance of each other there, so that two crossings close together stay two.
        private static void Touch(Path a, Path b, ref double s, ref double t, double near)
        {
            Vector3d va = a.Derivative(s, 1);
            Vector3d vb = b.Derivative(t, 1);
            if (va.CrossProduct(vb).Length > 1e-3 * va.Length * vb.Length)
            {
                return;
            }

            Vector3d bend = vb.CrossProduct(b.Derivative(t, 2));
            if (!(bend.Length > 1e-9 * vb.LengthSqrd))
            {
                bend = va.CrossProduct(a.Derivative(s, 2));
            }

            if (!(bend.Length > 0.0))
            {
                return;
            }

            Vector3d normal = bend.GetNormal();
            double u = s;
            double v = t;
            for (int i = 0; i < 30; i++)
            {
                Vector3d gap = a.Point(u) - b.Point(v);
                va = a.Derivative(u, 1);
                vb = b.Derivative(v, 1);
                double f = gap.DotProduct(vb);
                double g = va.CrossProduct(vb).DotProduct(normal);
                double fu = va.DotProduct(vb);
                double fv = gap.DotProduct(b.Derivative(v, 2)) - vb.LengthSqrd;
                double gu = a.Derivative(u, 2).CrossProduct(vb).DotProduct(normal);
                double gv = va.CrossProduct(b.Derivative(v, 2)).DotProduct(normal);
                double det = (fu * gv) - (fv * gu);
                if (det == 0.0)
                {
                    break;
                }

                double du = ((f * gv) - (fv * g)) / det;
                double dv = ((fu * g) - (f * gu)) / det;
                u = a.Clamp(u - du);
                v = b.Clamp(v - dv);
                if (Math.Abs(du) + Math.Abs(dv) <= 1e-14 * (1.0 + Math.Abs(u) + Math.Abs(v)))
                {
                    break;
                }
            }

            double reach = Math.Max(near, 1e-12 * a.Point(u).GetAsVector().Length);
            if (a.Point(u).DistanceTo(b.Point(v)) <= reach && a.Point(u).DistanceTo(a.Point(s)) <= 1e-3)
            {
                s = u;
                t = v;
            }
        }

        // Whether a point is near a chord, by how far the path leaves it: only there can an end of one curve lie on the
        // other.
        private static bool Near(Point3d point, Point3d[] chords, double[] slack, double near)
        {
            for (int i = 0; i + 1 < chords.Length; i++)
            {
                double wide = slack[i] + Math.Max(Math.Max(near, 1e-9), 1e-12 * point.GetAsVector().Length);
                Vector3d chord = chords[i + 1] - chords[i];
                Vector3d to = point - chords[i];
                double square = chord.LengthSqrd;
                double along = square > 0.0 ? Math.Min(Math.Max(to.DotProduct(chord) / square, 0.0), 1.0) : 0.0;
                if ((to - (chord * along)).LengthSqrd <= wide * wide)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Apart(double a, double b, double c, double d, double slack) =>
            Math.Min(a, b) - slack > Math.Max(c, d) || Math.Min(c, d) - slack > Math.Max(a, b);

        // Two hits are one where their points are as near as a touching pair can be found.
        private static bool Known(Result result, Path a, double s, Point3d point, double near)
        {
            foreach (Hit hit in result.Hits)
            {
                double gap = hit.Point.DistanceTo(point);
                if (
                    gap <= Math.Max(near, 1e-7)
                    || (hit.Tangent && gap <= 1e-3 && a.Point(0.5 * (hit.A + s)).DistanceTo(point) <= gap)
                        && Math.Abs(a.Derivative(s, 1).CrossProduct(point - hit.Point).Length)
                            <= 1e-3 * a.Derivative(s, 1).Length * gap
                )
                {
                    return true;
                }
            }

            return false;
        }

        // The chords of a path between its breaks, and how far the path leaves each.
        private static (double[], Point3d[], double[]) Chords(Path path)
        {
            List<double> at = path.Breaks();
            var t = new List<double>();
            for (int i = 0; i + 1 < at.Count; i++)
            {
                for (int k = 0; k < 2; k++)
                {
                    t.Add(at[i] + ((at[i + 1] - at[i]) * k / 2.0));
                }
            }

            t.Add(at[^1]);
            var points = new Point3d[t.Count];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = path.Point(t[i]);
            }

            var slack = new double[t.Count];
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Point3d middle = path.Point(0.5 * (t[i] + t[i + 1]));
                Point3d chord = points[i] + ((points[i + 1] - points[i]) * 0.5);
                slack[i] = 2.0 * middle.DistanceTo(chord);
            }

            return (t.ToArray(), points, slack);
        }

        // Newton on half the square of the distance, damped until it goes down (Levenberg), held within the bounds.
        internal static void Descend(Path a, Path b, ref double s, ref double t)
        {
            Vector3d gap = a.Point(s) - b.Point(t);
            double value = gap.LengthSqrd;
            double damping = 1e-9;
            for (int i = 0; i < 100 && value > 0.0; i++)
            {
                Vector3d va = a.Derivative(s, 1);
                Vector3d vb = b.Derivative(t, 1);
                double g1 = gap.DotProduct(va);
                double g2 = -gap.DotProduct(vb);
                double h11 = va.LengthSqrd + gap.DotProduct(a.Derivative(s, 2));
                double h22 = vb.LengthSqrd - gap.DotProduct(b.Derivative(t, 2));
                double h12 = -va.DotProduct(vb);
                double scale = va.LengthSqrd + vb.LengthSqrd;
                bool stepped = false;
                for (; damping < 1e12; damping *= 10.0)
                {
                    double d1 = h11 + (damping * scale);
                    double d2 = h22 + (damping * scale);
                    double det = (d1 * d2) - (h12 * h12);
                    if (!(det > 0.0 && d1 > 0.0))
                    {
                        continue;
                    }

                    double u = a.Clamp(s - (((d2 * g1) - (h12 * g2)) / det));
                    double v = b.Clamp(t - (((d1 * g2) - (h12 * g1)) / det));
                    Vector3d next = a.Point(u) - b.Point(v);
                    if (next.LengthSqrd < value)
                    {
                        stepped = true;
                        s = u;
                        t = v;
                        gap = next;
                        value = next.LengthSqrd;
                        damping = Math.Max(1e-12, damping * 0.1);
                        break;
                    }
                }

                if (!stepped)
                {
                    break;
                }
            }
        }
    }
}
