using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // A spline: rational or not, past its bounds going on as the polynomial of its end span does, as AutoCAD 2021's.
    internal sealed class SplinePath : Path
    {
        internal int Degree;
        internal List<double> Knots;
        internal List<Point3d> Control;

        // One weight for each control point, or null for a spline that is not rational.
        internal List<double> Weights;

        // A periodic spline keeps the control points once round and the knots of one period.
        internal bool IsPeriodic;

        internal SplinePath(int degree, List<double> knots, List<Point3d> control, List<double> weights, bool periodic)
        {
            Degree = degree;
            Knots = knots;
            Control = control;
            Weights = weights;
            IsPeriodic = periodic;
            Bounds();
        }

        internal void Bounds()
        {
            Start = IsPeriodic ? Knots[0] : Knots[Degree];
            End = IsPeriodic ? Knots[^1] : Knots[^(Degree + 1)];
        }

        internal override Path Clone() =>
            new SplinePath(
                Degree,
                new List<double>(Knots),
                new List<Point3d>(Control),
                Weights == null ? null : new List<double>(Weights),
                IsPeriodic
            )
            {
                Start = Start,
                End = End,
            };

        internal override bool Periodic(out double period)
        {
            period = IsPeriodic ? End - Start : 0.0;
            return IsPeriodic;
        }

        internal override Point3d Point(double t)
        {
            Homogeneous(t, 0, out Span<double> ders);
            return new Point3d(ders[0] / ders[3], ders[1] / ders[3], ders[2] / ders[3]);
        }

        internal override Vector3d Derivative(double t, int order)
        {
            Homogeneous(t, order, out Span<double> ders);
            var result = new Vector3d[order + 1];
            for (int k = 0; k <= order; k++)
            {
                var v = new Vector3d(ders[4 * k], ders[(4 * k) + 1], ders[(4 * k) + 2]);
                double binomial = 1.0;
                for (int i = 1; i <= k; i++)
                {
                    binomial = binomial * (k - i + 1) / i;
                    v -= result[k - i] * (binomial * ders[(4 * i) + 3]);
                }

                result[k] = v / ders[3];
            }

            return result[order];
        }

        internal override void Reverse()
        {
            double sum = Knots[0] + Knots[^1];
            Knots.Reverse();
            for (int i = 0; i < Knots.Count; i++)
            {
                Knots[i] = sum - Knots[i];
            }

            Control.Reverse();
            Weights?.Reverse();
        }

        internal override void Transform(Matrix3d transform)
        {
            for (int i = 0; i < Control.Count; i++)
            {
                Control[i] = Control[i].TransformBy(transform);
            }
        }

        internal override List<double> Breaks()
        {
            int parts = Degree == 1 ? 1 : 4 * Degree;
            var at = new List<double> { Start };
            double last = Start;
            foreach (double knot in Knots)
            {
                double next = Math.Min(knot, End);
                if (next > last)
                {
                    for (int i = 1; i < parts; i++)
                    {
                        at.Add(last + ((next - last) * i / parts));
                    }

                    at.Add(next);
                    last = next;
                }
            }

            return at;
        }

        // Puts a knot in without changing the curve (Boehm); the spline is not periodic.
        internal void Insert(double t)
        {
            int p = Degree;
            int span = SpanOf(Knots, p, Control.Count, t);
            var control = new List<Point3d>(Control.Count + 1);
            List<double> weights = Weights == null ? null : new List<double>(Weights.Count + 1);
            for (int i = 0; i <= Control.Count; i++)
            {
                double a =
                    i <= span - p ? 1.0
                    : i > span ? 0.0
                    : (t - Knots[i]) / (Knots[i + p] - Knots[i]);
                int after = Math.Min(i, Control.Count - 1);
                int before = Math.Max(i - 1, 0);
                double wa = a * (Weights?[after] ?? 1.0);
                double wb = (1.0 - a) * (Weights?[before] ?? 1.0);
                double w = wa + wb;
                Point3d x = Control[after];
                Point3d y = Control[before];
                control.Add(
                    a == 1.0 ? x
                    : a == 0.0 ? y
                    : new Point3d(
                        ((x.X * wa) + (y.X * wb)) / w,
                        ((x.Y * wa) + (y.Y * wb)) / w,
                        ((x.Z * wa) + (y.Z * wb)) / w
                    )
                );
                weights?.Add(w);
            }

            Knots.Insert(span + 1, t);
            Control = control;
            Weights = weights;
        }

        internal override Path[] Split(double t)
        {
            var whole = (SplinePath)Clone();
            if (whole.IsPeriodic)
            {
                whole.Unwrap();
            }

            int p = Degree;
            while (whole.Multiplicity(t) < p)
            {
                whole.Insert(t);
            }

            // The first knot that is t: the control points before it, and one, are the first part's.
            int first = whole.Knots.FindIndex(k => k >= t);
            var head = new List<double>(whole.Knots.GetRange(0, first + p)) { t };
            var tail = new List<double> { t };
            tail.AddRange(whole.Knots.GetRange(first, whole.Knots.Count - first));
            var one = new SplinePath(
                p,
                head,
                whole.Control.GetRange(0, head.Count - p - 1),
                whole.Weights?.GetRange(0, head.Count - p - 1),
                false
            );
            int rest = tail.Count - p - 1;
            var two = new SplinePath(
                p,
                tail,
                whole.Control.GetRange(whole.Control.Count - rest, rest),
                whole.Weights?.GetRange(whole.Control.Count - rest, rest),
                false
            );
            return new Path[] { one, two };
        }

        internal int Multiplicity(double t)
        {
            int count = 0;
            foreach (double knot in Knots)
            {
                if (Math.Abs(knot - t) <= 1e-9)
                {
                    count++;
                }
            }

            return count;
        }

        // The same curve as a spline that is clamped at both bounds and not periodic.
        private void Unwrap()
        {
            Expand(out List<double> knots, out List<Point3d> control, out List<double> weights);
            var open = new SplinePath(Degree, knots, control, weights, false);
            double start = open.Start;
            double end = open.End;
            foreach (double t in new[] { start, end })
            {
                while (open.Multiplicity(t) < Degree + 1)
                {
                    open.Insert(t);
                }
            }

            int from = open.Knots.FindIndex(k => k >= start - 1e-9);
            int to = open.Knots.FindLastIndex(k => k <= end + 1e-9);
            Knots = open.Knots.GetRange(from, to - from + 1);
            Control = open.Control.GetRange(from, Knots.Count - Degree - 1);
            Weights = open.Weights?.GetRange(from, Knots.Count - Degree - 1);
            IsPeriodic = false;
            Bounds();
        }

        // A periodic spline written out: as AutoCAD 2021 numbers them, the span from knot k uses the control points from
        // k + 1 on, round the list.
        private void Expand(out List<double> knots, out List<Point3d> control, out List<double> weights)
        {
            int p = Degree;
            int n = Control.Count;
            double period = Knots[^1] - Knots[0];
            knots = new List<double>(n + (2 * p) + 1);
            for (int i = -p; i <= n + p; i++)
            {
                int turn = (int)Math.Floor(i / (double)n);
                knots.Add(Knots[i - (turn * n)] + (turn * period));
            }

            control = new List<Point3d>(n + p);
            weights = Weights == null ? null : new List<double>(n + p);
            for (int i = 0; i < n + p; i++)
            {
                int from = (((i + 4 - p) % n) + n) % n;
                control.Add(Control[from]);
                weights?.Add(Weights[from]);
            }
        }

        private static int SpanOf(List<double> knots, int degree, int count, double t)
        {
            int low = degree;
            int high = count;
            while (high - low > 1)
            {
                int middle = (low + high) / 2;
                if (knots[middle] <= t)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            // The end belongs to the last span that has a length.
            while (low > degree && knots[low] >= knots[low + 1])
            {
                low--;
            }

            return low;
        }

        // The derivatives 0 to an order of (wx, wy, wz, w), four numbers each, by the recurrence of de Boor on the
        // differences of the control points.
        private void Homogeneous(double t, int order, out Span<double> ders)
        {
            List<double> knots = Knots;
            List<Point3d> control = Control;
            List<double> weights = Weights;
            if (IsPeriodic)
            {
                double period = End - Start;
                t -= period * Math.Floor((t - Start) / period);
                Expand(out knots, out control, out weights);
            }

            int p = Degree;
            int span = SpanOf(knots, p, control.Count, t);
            ders = new double[4 * (order + 1)];
            var d = new double[4 * (p + 1)];
            for (int k = 0; k <= Math.Min(order, p); k++)
            {
                for (int j = 0; j <= p; j++)
                {
                    int i = span - p + j;
                    double w = weights?[i] ?? 1.0;
                    d[4 * j] = control[i].X * w;
                    d[(4 * j) + 1] = control[i].Y * w;
                    d[(4 * j) + 2] = control[i].Z * w;
                    d[(4 * j) + 3] = w;
                }

                // k differences make the control points of the derivative of order k.
                double factor = 1.0;
                for (int r = 1; r <= k; r++)
                {
                    factor *= p - r + 1;
                    for (int j = p; j >= r; j--)
                    {
                        double width = knots[span + j + 1 - r] - knots[span - p + j];
                        for (int c = 0; c < 4; c++)
                        {
                            d[(4 * j) + c] = width > 0.0 ? (d[(4 * j) + c] - d[(4 * (j - 1)) + c]) / width : 0.0;
                        }
                    }
                }

                // De Boor on those, one degree lower for each difference.
                for (int r = 1; r <= p - k; r++)
                {
                    for (int j = p; j >= k + r; j--)
                    {
                        double low = knots[span - p + j];
                        double width = knots[span + j + 1 - k - r] - low;
                        double a = width > 0.0 ? (t - low) / width : 0.0;
                        for (int c = 0; c < 4; c++)
                        {
                            d[(4 * j) + c] = ((1.0 - a) * d[(4 * (j - 1)) + c]) + (a * d[(4 * j) + c]);
                        }
                    }
                }

                for (int c = 0; c < 4; c++)
                {
                    ders[(4 * k) + c] = factor * d[(4 * p) + c];
                }
            }
        }

        // The spline of degree 3 through points, its knots the lengths of the chords: the second derivative nought at an end
        // with no tangent, else the tangent as given, its length too. This is what AutoCAD 2021 makes of fit points.
        internal static SplinePath Fit(IReadOnlyList<Point3d> points, Vector3d? first, Vector3d? last)
        {
            int n = points.Count;
            if (n < 2)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            var u = new double[n];
            for (int i = 1; i < n; i++)
            {
                double chord = points[i - 1].DistanceTo(points[i]);
                if (!(chord > 0.0))
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }

                u[i] = u[i - 1] + chord;
            }

            // The derivative at each point, from three in a row.
            var low = new double[n];
            var mid = new double[n];
            var high = new double[n];
            var right = new Vector3d[n];
            for (int i = 1; i < n - 1; i++)
            {
                double before = u[i] - u[i - 1];
                double after = u[i + 1] - u[i];
                low[i] = after;
                mid[i] = 2.0 * (before + after);
                high[i] = before;
                right[i] =
                    (
                        ((points[i] - points[i - 1]) * (after / before))
                        + ((points[i + 1] - points[i]) * (before / after))
                    ) * 3.0;
            }

            if (first.HasValue)
            {
                mid[0] = 1.0;
                right[0] = first.Value;
            }
            else
            {
                mid[0] = 2.0;
                high[0] = 1.0;
                right[0] = (points[1] - points[0]) * (3.0 / u[1]);
            }

            if (last.HasValue)
            {
                mid[n - 1] = 1.0;
                right[n - 1] = last.Value;
            }
            else
            {
                low[n - 1] = 1.0;
                mid[n - 1] = 2.0;
                right[n - 1] = (points[n - 1] - points[n - 2]) * (3.0 / (u[n - 1] - u[n - 2]));
            }

            for (int i = 1; i < n; i++)
            {
                double ratio = low[i] / mid[i - 1];
                mid[i] -= ratio * high[i - 1];
                right[i] -= right[i - 1] * ratio;
            }

            var slope = new Vector3d[n];
            slope[n - 1] = right[n - 1] / mid[n - 1];
            for (int i = n - 2; i >= 0; i--)
            {
                slope[i] = (right[i] - (slope[i + 1] * high[i])) / mid[i];
            }

            return Join(points, slope, u);
        }

        // The control points of the cubic spline with knots at the fit points: one at each end, the two beside them, and
        // for each knot inside one found from the span before it.
        private static SplinePath Join(IReadOnlyList<Point3d> points, Vector3d[] slope, double[] u)
        {
            int n = points.Count;
            var knots = new List<double> { 0.0, 0.0, 0.0, 0.0 };
            for (int i = 1; i < n - 1; i++)
            {
                knots.Add(u[i]);
            }

            knots.AddRange(new[] { u[n - 1], u[n - 1], u[n - 1], u[n - 1] });
            var control = new List<Point3d> { points[0], points[0] + (slope[0] * (u[1] / 3.0)) };
            for (int i = 1; i < n - 1; i++)
            {
                // The blossom of the span at the knot before, this one and the next, from the point and its two
                // derivatives.
                double before = u[i] - u[i - 1];
                double after = u[i + 1] - u[i];
                Vector3d second =
                    ((points[i + 1] - points[i]) * (6.0 / (after * after)))
                    - (((slope[i] * 4.0) + (slope[i + 1] * 2.0)) / after);
                control.Add(points[i] + (slope[i] * ((after - before) / 3.0)) - (second * (before * after / 6.0)));
            }

            control.Add(points[n - 1] - (slope[n - 1] * ((u[n - 1] - u[n - 2]) / 3.0)));
            control.Add(points[n - 1]);
            return new SplinePath(3, knots, control, null, false);
        }
    }
}
