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

            // The range of each curve they share, or null.
            internal Interval OverlapA;
            internal Interval OverlapB;
            internal bool SameWay;
        }

        internal static Result Of(Path a, Path b, Tolerance tolerance)
        {
            var result = new Result();
            double near = tolerance.EqualPoint;
            if (a is LinePath line && b is LinePath other)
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

        private static void Add(Result result, Path a, Path b, double ta, double tb, Point3d point, bool tangent)
        {
            if (a.Within(ta, 1e-10) && b.Within(tb, 1e-10))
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
                Add(result, a, b, ta, tb, point, false);
            }
        }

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
            bool insideA = ta >= a.Start && ta <= a.End;
            bool insideB = tb >= b.Start && tb <= b.End;
            point = a.Point(ta);
            Point3d one = insideA ? point : a.Point(a.Within(ta, near) ? a.Clamp(ta) : ta);
            Point3d two = b.Point(insideB || !b.Within(tb, near) ? tb : b.Clamp(tb));
            ta = a.Within(ta, near) ? a.Clamp(ta) : ta;
            tb = b.Within(tb, near) ? b.Clamp(tb) : tb;
            double slack = Math.Max(near, 1e-12 * point.GetAsVector().Length);
            return (one - two).LengthSqrd <= slack * slack && a.Within(ta, 1e-10) && b.Within(tb, 1e-10);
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
                Add(result, a, b, at, b.ParameterOf(a.Point(at)), a.Point(at), false);
                return;
            }

            result.OverlapA = Range(low, high);
            double one = double.IsFinite(low) ? (low - offset) / scale : double.NegativeInfinity * Math.Sign(scale);
            double two = double.IsFinite(high) ? (high - offset) / scale : double.PositiveInfinity * Math.Sign(scale);
            result.OverlapB = Range(Math.Min(one, two), Math.Max(one, two));
            result.SameWay = scale > 0.0;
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
                        Add(result, line, conic, angle, t, point, swapped, false);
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
                Add(result, line, conic, angle, middle, conic.Point(angle), swapped, true);
                return;
            }

            double half = Math.Sqrt((1.0 - (foot * foot)) / square);
            double turn = (fx * dy) - (fy * dx);
            double side = foot > reach && turn < 0.0 ? -1.0 : 1.0;
            foreach (double t in new[] { middle + (side * half), middle - (side * half) })
            {
                Point3d point = line.Point(t);
                Add(result, line, conic, conic.ParameterOf(point), t, point, swapped, false);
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
            bool tangent
        )
        {
            if (swapped)
            {
                Add(result, conic, line, angle, t, point, tangent);
            }
            else
            {
                Add(result, line, conic, t, angle, point, tangent);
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
                Add(result, a, b, a.ParameterOf(point), b.ParameterOf(point), point, touching);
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
            foreach (double turn in new[] { -Path.TwoPi, 0.0 })
            {
                double low = Math.Max(a.Start, from + turn);
                double high = Math.Min(a.End, from + turn + sweep);
                if (high - low > near / a.A)
                {
                    double at = same ? b.Start + (low - from - turn) : b.End - (high - from - turn);
                    result.OverlapA = Range(low, high);
                    result.OverlapB = Range(at, at + high - low);
                    result.SameWay = same;
                    return;
                }
            }
        }

        // Any two paths: seeds where their chords come near, then Newton on the square of the distance.
        private static void Numeric(Path a, Path b, double near, Result result)
        {
            (double[] ta, Point3d[] pa, double[] slackA) = Chords(a);
            (double[] tb, Point3d[] pb, double[] slackB) = Chords(b);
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
                    double t = 0.5 * (tb[j] + tb[j + 1]);
                    Descend(a, b, ref s, ref t);
                    Point3d point = a.Point(s);
                    if (point.DistanceTo(b.Point(t)) <= Math.Max(near, 1e-9) && !Known(result, a, s, point, near))
                    {
                        Vector3d va = a.Derivative(s, 1);
                        Vector3d vb = b.Derivative(t, 1);
                        bool tangent = va.CrossProduct(vb).Length <= 1e-5 * va.Length * vb.Length;
                        Add(result, a, b, s, t, point, tangent);
                    }
                }
            }

            result.Hits.Sort((x, y) => x.A != y.A ? x.A.CompareTo(y.A) : x.B.CompareTo(y.B));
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
