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

        // As AutoCAD 2021: a NurbCurve's length stops at its bounds, a polyline's goes on past them.
        internal override double Length(double from, double to) =>
            Degree > 1 && !IsPeriodic ? base.Length(Clamp(from), Clamp(to)) : base.Length(from, to);

        // AutoCAD 2021 gives a NurbCurve's start where a length goes further than the curve, a polyline's datum.
        internal override double Beyond(double datum, bool forward) => Degree > 1 ? Start : datum;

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

            if (IsPeriodic)
            {
                // The basis from knot m on turns into the one from knot n - m - degree - 1 on.
                Control = Turned(Control);
                Weights = Weights == null ? null : Turned(Weights);
            }
            else
            {
                Control.Reverse();
                Weights?.Reverse();
            }
        }

        private List<T> Turned<T>(List<T> round)
        {
            var turned = new List<T>(round.Count);
            for (int j = 0; j < round.Count; j++)
            {
                turned.Add(round[Around(-Degree - 1 - j, round.Count)]);
            }

            return turned;
        }

        private static int Around(int i, int count) => ((i % count) + count) % count;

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

        // Puts a knot into a periodic spline (Boehm, the control points and knots taken round).
        private void InsertRound(double t)
        {
            int p = Degree;
            int n = Control.Count;
            double period = Knots[^1] - Knots[0];
            double Knot(int i) => Knots[Around(i, n)] + (Math.Floor(i / (double)n) * period);
            int span = 0;
            while (span < n - 1 && Knots[span + 1] <= t)
            {
                span++;
            }

            var control = new Point3d[n + 1];
            var weights = new double[n + 1];
            for (int i = span - p + 1; i <= span - p + n + 1; i++)
            {
                double a = i <= span ? (t - Knot(i)) / (Knot(i + p) - Knot(i)) : 0.0;
                int before = Around(i - 1, n);
                int after = Around(i, n);
                double wa = a * (Weights?[after] ?? 1.0);
                double wb = (1.0 - a) * (Weights?[before] ?? 1.0);
                int to = Around(i, n + 1);
                weights[to] = wa + wb;
                Point3d x = Control[after];
                Point3d y = Control[before];
                control[to] =
                    a == 0.0
                        ? y
                        : new Point3d(
                            ((x.X * wa) + (y.X * wb)) / (wa + wb),
                            ((x.Y * wa) + (y.Y * wb)) / (wa + wb),
                            ((x.Z * wa) + (y.Z * wb)) / (wa + wb)
                        );
            }

            Knots.Insert(span + 1, t);
            Control = new List<Point3d>(control);
            Weights = Weights == null ? null : new List<double>(weights);
        }

        // Puts a knot in without changing the curve (Boehm).
        internal void Insert(double t)
        {
            if (IsPeriodic)
            {
                InsertRound(t);
                return;
            }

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

        // The curve with its last span between knots taken off: how AutoCAD 2021 opens a closed spline.
        internal SplinePath Opened()
        {
            var whole = (SplinePath)Clone();
            if (whole.IsPeriodic)
            {
                whole.Unwrap();
            }

            double at = whole.Knots.FindLast(k => k < whole.End - 1e-9);
            return at > whole.Start + 1e-9 ? (SplinePath)whole.Split(at)[0] : whole;
        }

        // The same curve clamped at both bounds and not periodic.
        internal SplinePath Unwrapped()
        {
            var whole = (SplinePath)Clone();
            if (whole.IsPeriodic)
            {
                whole.Unwrap();
            }
            else
            {
                whole.Clamped();
            }

            return whole;
        }

        // A knot and a control point put in where the knot falls, the curve changed by them. AutoCAD 2021 puts the point
        // before the first whose Greville place, the mean of the degree's knots after it, is at or past the new knot: of a
        // periodic spline round the loop.
        internal void Add(double knot, Point3d point, double weight)
        {
            int at = Knots.FindIndex(k => k >= knot);
            int place = Control.Count;
            if (IsPeriodic)
            {
                double period = End - Start;
                double least = double.PositiveInfinity;
                for (int i = 0; i < Control.Count; i++)
                {
                    double after = Greville(i) - knot;
                    after -= period * Math.Floor(after / period);
                    if (after < least)
                    {
                        (least, place) = (after, i);
                    }
                }
            }
            else
            {
                for (int i = Control.Count - 1; i >= 0 && Greville(i) >= knot; i--)
                {
                    place = i;
                }
            }

            Knots.Insert(at, knot);
            Control.Insert(place, point);
            Weights?.Insert(place, weight);
        }

        private double Greville(int point)
        {
            double sum = 0.0;
            for (int k = 1; k <= Degree; k++)
            {
                int i = point + k;
                sum += IsPeriodic
                    ? Knots[Around(i, Control.Count)] + (Math.Floor(i / (double)Control.Count) * (End - Start))
                    : Knots[i];
            }

            return sum / Degree;
        }

        // A control point and a knot taken out: of a spline that is not periodic, clamped first, the first knot inside for
        // one of the first points, else the one by the point; with no knot inside, the degree goes down by one.
        internal void Remove(int i)
        {
            if (IsPeriodic)
            {
                if (Control.Count <= 2)
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }

                Control.RemoveAt(i);
                Weights?.RemoveAt(i);
                Knots.RemoveAt(Math.Max(i, 1));
            }
            else
            {
                Clamped();
                i = Math.Min(i, Control.Count - 1);
                int n = Control.Count;
                if (n > Degree + 1)
                {
                    Knots.RemoveAt(i < Degree ? Degree + 1 : Math.Min(i + Degree, n - 1));
                }
                else if (Degree > 1)
                {
                    Degree--;
                    Knots.RemoveAt(Knots.Count - 1);
                    Knots.RemoveAt(0);
                }
                else
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }

                Control.RemoveAt(i);
                Weights?.RemoveAt(i);
            }

            Bounds();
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
            Knots = knots;
            Control = control;
            Weights = weights;
            IsPeriodic = false;
            Bounds();
            Clamped();
        }

        // Writes a spline that is not periodic so that it has a knot of the degree and one more at each bound.
        internal void Clamped()
        {
            var open = (SplinePath)Clone();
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
            Bounds();
        }

        // A periodic spline written out: as AutoCAD 2021 numbers them, the basis that starts at knot m takes control point
        // m, round the list.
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
                int from = Around(i - p, n);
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

        // The same curve, clamped and not periodic, written with a higher degree: each knot comes once more for each degree,
        // and the control points are those that give the curve's own values at the Greville places of the new knots.
        internal SplinePath Raised(int degree)
        {
            var from = (SplinePath)Clone();
            from.Clamped();
            int more = degree - Degree;
            var knots = new List<double>();
            for (int i = 0; i < from.Knots.Count; i++)
            {
                knots.Add(from.Knots[i]);
                if (i + 1 == from.Knots.Count || from.Knots[i + 1] > from.Knots[i])
                {
                    for (int k = 0; k < more; k++)
                    {
                        knots.Add(from.Knots[i]);
                    }
                }
            }

            int count = knots.Count - degree - 1;
            var rows = new double[count, (2 * degree) + 1];
            var right = new double[count, 4];
            var basis = new double[degree + 1];
            for (int i = 0; i < count; i++)
            {
                double at = 0.0;
                for (int k = 1; k <= degree; k++)
                {
                    at += knots[i + k] / degree;
                }

                at = Math.Min(Math.Max(at, from.Start), from.End);

                // Where the curve breaks (two ends apart joined), the function that ends there takes the value before.
                if (knots[i] < at && knots[i + degree + 1] == at)
                {
                    at = Math.BitDecrement(at);
                }

                from.Homogeneous(at, 0, out Span<double> value);
                for (int c = 0; c < 4; c++)
                {
                    right[i, c] = value[c];
                }

                int span = SpanOf(knots, degree, count, at);
                Basis(knots, degree, span, at, basis);
                for (int j = 0; j <= degree; j++)
                {
                    // Column span - degree + j, kept from i - degree on; what lies further off is nought.
                    int column = span - (2 * degree) + j + degree - i + degree;
                    if (column >= 0 && column <= 2 * degree)
                    {
                        rows[i, column] = basis[j];
                    }
                }
            }

            // The matrix of a spline's values needs no pivoting.
            for (int i = 0; i < count; i++)
            {
                for (int below = i + 1; below < Math.Min(count, i + degree + 1); below++)
                {
                    double ratio = rows[below, i - below + degree] / rows[i, degree];
                    for (int j = i; j < Math.Min(count, i + degree + 1); j++)
                    {
                        rows[below, j - below + degree] -= ratio * rows[i, j - i + degree];
                    }

                    for (int c = 0; c < 4; c++)
                    {
                        right[below, c] -= ratio * right[i, c];
                    }
                }
            }

            for (int i = count - 1; i >= 0; i--)
            {
                for (int c = 0; c < 4; c++)
                {
                    for (int j = i + 1; j < Math.Min(count, i + degree + 1); j++)
                    {
                        right[i, c] -= rows[i, j - i + degree] * right[j, c];
                    }

                    right[i, c] /= rows[i, degree];
                }
            }

            var control = new List<Point3d>(count);
            List<double> weights = from.Weights == null ? null : new List<double>(count);
            for (int i = 0; i < count; i++)
            {
                double w = right[i, 3];
                control.Add(new Point3d(right[i, 0] / w, right[i, 1] / w, right[i, 2] / w));
                weights?.Add(w);
            }

            return new SplinePath(degree, knots, control, weights, false);
        }

        // The values at t of the basis functions of the span that are not nought (Cox and de Boor).
        private static void Basis(List<double> knots, int degree, int span, double t, double[] basis)
        {
            basis[0] = 1.0;
            for (int d = 1; d <= degree; d++)
            {
                double saved = 0.0;
                for (int r = 0; r < d; r++)
                {
                    double high = knots[span + r + 1] - t;
                    double low = t - knots[span + 1 - d + r];
                    double part = high + low > 0.0 ? basis[r] / (high + low) : 0.0;
                    basis[r] = saved + (high * part);
                    saved = low * part;
                }

                basis[d] = saved;
            }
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
        internal static SplinePath Fit(
            IReadOnlyList<Point3d> points,
            Vector3d? first,
            Vector3d? last,
            IReadOnlyList<double> parameters = null
        )
        {
            int n = points.Count;
            if (n < 2)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            var u = new double[n];
            for (int i = 1; i < n; i++)
            {
                double chord =
                    parameters == null ? points[i - 1].DistanceTo(points[i]) : parameters[i] - parameters[i - 1];
                if (!(chord > 0.0))
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }

                u[i] = parameters == null ? u[i - 1] + chord : parameters[i];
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
                right[0] = (points[1] - points[0]) * (3.0 / (u[1] - u[0]));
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

        // The spline of degree 3 through points with a derivative given at each, as AutoCAD 2021 makes of a list of
        // tangents: each knot inside stands twice.
        internal static SplinePath Hermite(IReadOnlyList<Point3d> points, IReadOnlyList<Vector3d> slope, double[] u)
        {
            int n = points.Count;
            var knots = new List<double> { u[0], u[0] };
            var control = new List<Point3d> { points[0] };
            for (int i = 0; i + 1 < n; i++)
            {
                double third = (u[i + 1] - u[i]) / 3.0;
                if (!(third > 0.0))
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }

                knots.Add(u[i]);
                knots.Add(u[i]);
                control.Add(points[i] + (slope[i] * third));
                control.Add(points[i + 1] - (slope[i + 1] * third));
            }

            knots.AddRange(new[] { u[n - 1], u[n - 1], u[n - 1], u[n - 1] });
            control.Add(points[n - 1]);
            return new SplinePath(3, knots, control, null, false);
        }

        // The spline of a degree through points, its knots the means of the parameters of the points, the parameters the
        // lengths of the chords: what AutoCAD 2021 makes of a polyline and a degree.
        internal static SplinePath Through(IReadOnlyList<Point3d> points, int degree)
        {
            int n = points.Count;
            if (degree < 1 || n <= degree)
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

            var knots = new List<double>(n + degree + 1);
            for (int i = 0; i <= degree; i++)
            {
                knots.Add(0.0);
            }

            for (int j = 1; j < n - degree; j++)
            {
                double sum = 0.0;
                for (int i = j; i < j + degree; i++)
                {
                    sum += u[i];
                }

                knots.Add(sum / degree);
            }

            for (int i = 0; i <= degree; i++)
            {
                knots.Add(u[n - 1]);
            }

            var rows = new double[n, n];
            var right = new double[n, 4];
            var basis = new double[degree + 1];
            for (int i = 0; i < n; i++)
            {
                int span = SpanOf(knots, degree, n, u[i]);
                Basis(knots, degree, span, u[i], basis);
                for (int j = 0; j <= degree; j++)
                {
                    rows[i, span - degree + j] = basis[j];
                }

                (right[i, 0], right[i, 1], right[i, 2]) = (points[i].X, points[i].Y, points[i].Z);
            }

            // The matrix of a spline's values needs no pivoting, and is nought further than the degree from the diagonal.
            for (int i = 0; i < n; i++)
            {
                for (int below = i + 1; below < Math.Min(n, i + degree + 1); below++)
                {
                    double ratio = rows[below, i] / rows[i, i];
                    for (int j = i; j < Math.Min(n, i + degree + 1); j++)
                    {
                        rows[below, j] -= ratio * rows[i, j];
                    }

                    for (int c = 0; c < 3; c++)
                    {
                        right[below, c] -= ratio * right[i, c];
                    }
                }
            }

            var control = new Point3d[n];
            for (int i = n - 1; i >= 0; i--)
            {
                for (int c = 0; c < 3; c++)
                {
                    for (int j = i + 1; j < Math.Min(n, i + degree + 1); j++)
                    {
                        right[i, c] -= rows[i, j] * right[j, c];
                    }

                    right[i, c] /= rows[i, i];
                }

                control[i] = new Point3d(right[i, 0], right[i, 1], right[i, 2]);
            }

            return new SplinePath(degree, knots, new List<Point3d>(control), null, false);
        }

        // The knots inside where the curve does not run on smoothly: its derivative before and after is another, or with
        // direction only another way.
        internal List<double> Breaking(bool direction, double tolerance)
        {
            var found = new List<double>();
            double last = Start;
            foreach (double knot in Knots)
            {
                if (knot > last && knot < End)
                {
                    last = knot;
                    Vector3d before = Derivative(Math.BitDecrement(knot), 1);
                    Vector3d after = Derivative(knot, 1);
                    if (direction)
                    {
                        (before, after) = (before.GetNormal(), after.GetNormal());
                    }

                    if ((after - before).Length > tolerance * Math.Max(1.0, after.Length))
                    {
                        found.Add(knot);
                    }
                }
            }

            return found;
        }

        // The control points of the cubic spline with knots at the fit points: one at each end, the two beside them, and
        // for each knot inside one found from the span before it.
        private static SplinePath Join(IReadOnlyList<Point3d> points, Vector3d[] slope, double[] u)
        {
            int n = points.Count;
            var knots = new List<double> { u[0], u[0], u[0], u[0] };
            for (int i = 1; i < n - 1; i++)
            {
                knots.Add(u[i]);
            }

            knots.AddRange(new[] { u[n - 1], u[n - 1], u[n - 1], u[n - 1] });
            var control = new List<Point3d> { points[0], points[0] + (slope[0] * ((u[1] - u[0]) / 3.0)) };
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
