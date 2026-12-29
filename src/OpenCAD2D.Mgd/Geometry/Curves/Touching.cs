using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // The segments and circles that touch curves of one plane: AutoCAD's Set of a tangent segment, a fillet and a circle
    // tangent to three curves. Each is found by Newton from places spread along the curves; of several the one whose
    // parameters lie nearest those given is taken. A tangent point lies on its curve, and an endless line is refused, as in
    // AutoCAD 2021.
    internal static class Touching
    {
        private const int Places = 6;

        // From a point to where a segment touches a curve.
        internal static (Point3d From, Point3d To) FromPoint(Curve3d curve, Point3d point, double guess)
        {
            Path path = Bent(curve);
            Vector3d normal = curve.IsPlanar(out Plane plane) ? plane.Normal : throw Refused();
            if (Math.Abs((point - path.Point(path.Start)).DotProduct(normal)) > 1e-8)
            {
                throw Refused();
            }

            double on = path.Closest(point);
            if (path.Point(on).DistanceTo(point) <= Tolerance.Global.EqualPoint)
            {
                return (point, point);
            }

            double[] found = Best(new[] { path }, new[] { guess }, x =>
            {
                Vector3d away = path.Point(x[0]) - point;
                Vector3d speed = path.Derivative(x[0], 1);
                return new[] { away.CrossProduct(speed).DotProduct(normal) / (away.Length * speed.Length) };
            });
            return (point, path.Point(found[0]));
        }

        // From where a segment touches one curve to where it touches another.
        internal static (Point3d From, Point3d To) Between(Curve3d one, Curve3d two, double first, double second)
        {
            Path a = Bent(one);
            Path b = Bent(two);
            Vector3d normal = one.IsCoplanarWith(two, out Plane plane) ? plane.Normal : throw Refused();
            double[] found = Best(
                new[] { a, b },
                new[] { first, second },
                x =>
                {
                    Vector3d across = b.Point(x[1]) - a.Point(x[0]);
                    Vector3d va = a.Derivative(x[0], 1);
                    Vector3d vb = b.Derivative(x[1], 1);
                    double length = Math.Max(across.Length, 1e-6);
                    return new[]
                    {
                        across.CrossProduct(va).DotProduct(normal) / (length * va.Length),
                        across.CrossProduct(vb).DotProduct(normal) / (length * vb.Length),
                    };
                },
                x => a.Point(x[0]).DistanceTo(b.Point(x[1])) > 1e-6
            );
            return (a.Point(found[0]), b.Point(found[1]));
        }

        // The arc of a radius that touches two curves, from the one to the other the short way round.
        internal static ConicPath Fillet(Curve3d one, Curve3d two, double radius, double first, double second)
        {
            Path a = Ended(one);
            Path b = Ended(two);
            double r = Math.Abs(radius);
            Vector3d normal = one.IsCoplanarWith(two, out Plane plane) ? plane.Normal : throw Refused();
            // Two parallel lines have a fillet at every place along them: AutoCAD 2021 refuses them.
            bool alongside =
                a is LinePath l1
                && b is LinePath l2
                && l1.Vector.CrossProduct(l2.Vector).Length <= 1e-10 * l1.Vector.Length * l2.Vector.Length;
            if (!(r > Tolerance.Global.EqualPoint) || alongside)
            {
                throw Refused();
            }

            Vector3d u = Conics.AxisOf(normal);
            Vector3d v = normal.CrossProduct(u);
            double[] best = null;
            double off = double.PositiveInfinity;
            (Point3d Centre, Point3d One, Point3d Two) made = default;
            for (int side = 0; side < 4; side++)
            {
                double sa = (side & 1) == 0 ? r : -r;
                double sb = (side & 2) == 0 ? r : -r;
                Point3d Centre(Path path, double t, double by) =>
                    path.Point(t) + (normal.CrossProduct(path.Derivative(t, 1).GetNormal()) * by);
                double[] found = Nearest(
                    new[] { a, b },
                    new[] { first, second },
                    x =>
                    {
                        Vector3d gap = Centre(a, x[0], sa) - Centre(b, x[1], sb);
                        return new[] { gap.DotProduct(u), gap.DotProduct(v) };
                    },
                    null,
                    out double distance
                );
                if (found != null && distance < off - 1e-9)
                {
                    off = distance;
                    best = found;
                    made = (Centre(a, found[0], sa), a.Point(found[0]), b.Point(found[1]));
                }
            }

            if (best == null)
            {
                throw Refused();
            }

            Vector3d x1 = (made.One - made.Centre).GetNormal();
            Vector3d x2 = (made.Two - made.Centre).GetNormal();
            Vector3d about = x1.CrossProduct(x2).DotProduct(normal) < 0.0 ? -normal : normal;
            double sweep = Math.Atan2(about.CrossProduct(x1).DotProduct(x2), x1.DotProduct(x2));
            return Conics.Arc(made.Centre, about, x1, r, 0.0, Math.Abs(sweep));
        }

        // The whole circle that touches three curves.
        internal static ConicPath Circle(
            Curve3d one,
            Curve3d two,
            Curve3d three,
            double first,
            double second,
            double third
        )
        {
            Path[] paths = { Ended(one), Ended(two), Ended(three) };
            if (!one.IsCoplanarWith(two, out Plane plane) || !one.IsCoplanarWith(three, out Plane other))
            {
                throw Refused();
            }

            Vector3d normal = plane.Normal;
            if (normal.CrossProduct(other.Normal).Length > 1e-8)
            {
                throw Refused();
            }

            Vector3d u = Conics.AxisOf(normal);
            Vector3d v = normal.CrossProduct(u);
            double[] guesses = { first, second, third };
            double off = double.PositiveInfinity;
            Point3d centre = default;
            double radius = 0.0;
            for (int side = 0; side < 8; side++)
            {
                Point3d Centre(int i, double t, double r) =>
                    paths[i].Point(t)
                    + (normal.CrossProduct(paths[i].Derivative(t, 1).GetNormal()) * ((side & (1 << i)) == 0 ? r : -r));
                double[] Gaps(double[] x)
                {
                    Vector3d ab = Centre(0, x[0], x[3]) - Centre(1, x[1], x[3]);
                    Vector3d ac = Centre(0, x[0], x[3]) - Centre(2, x[2], x[3]);
                    return new[] { ab.DotProduct(u), ab.DotProduct(v), ac.DotProduct(u), ac.DotProduct(v) };
                }

                // The radius starts at half the way between the first two curves' places.
                double[] found = Nearest(paths, guesses, Gaps, x => x[3] > 1e-8, out double distance, true);
                if (found != null && distance < off - 1e-9)
                {
                    off = distance;
                    centre = Centre(0, found[0], found[3]);
                    radius = found[3];
                }
            }

            return radius > 0.0
                ? Conics.Arc(centre, normal, Conics.AxisOf(normal), radius, 0.0, Path.TwoPi)
                : throw Refused();
        }

        private static InvalidOperationException Refused() => new();

        // A curve a tangent is taken to: not a straight one, nor one made of straight pieces.
        private static Path Bent(Curve3d curve)
        {
            Path path = Ended(curve);
            return path is LinePath || curve.IsLinear(out _) ? throw Refused() : path;
        }

        private static Path Ended(Curve3d curve)
        {
            Path path = curve.Path;
            return double.IsFinite(path.Start) || double.IsFinite(path.End) ? path : throw Refused();
        }

        private static double[] Best(
            Path[] paths,
            double[] guesses,
            Func<double[], double[]> gaps,
            Func<double[], bool> counts = null
        ) => Nearest(paths, guesses, gaps, counts, out _) ?? throw Refused();

        // Of the places where the gaps are nought, with every parameter on its curve, the one whose parameters are nearest
        // the guesses, each counted by the length of its curve's range; null where there is none. With a radius, the last
        // unknown is one.
        private static double[] Nearest(
            Path[] paths,
            double[] guesses,
            Func<double[], double[]> gaps,
            Func<double[], bool> counts,
            out double distance,
            bool radius = false
        )
        {
            int curves = paths.Length;
            var spans = new double[curves];
            for (int i = 0; i < curves; i++)
            {
                double width = paths[i].End - paths[i].Start;
                spans[i] = double.IsFinite(width) && width > 0.0 ? width : 1.0;
            }

            double[] best = null;
            double off = double.PositiveInfinity;
            var x = new double[radius ? curves + 1 : curves];
            var at = new int[curves];
            while (true)
            {
                for (int i = 0; i < curves; i++)
                {
                    double start = double.IsFinite(paths[i].Start) ? paths[i].Start : paths[i].End - 10.0;
                    x[i] = at[i] == 0 ? guesses[i] : start + (spans[i] * (at[i] - 0.5) / Places);
                }

                if (radius)
                {
                    x[curves] = Math.Max(0.5 * paths[0].Point(x[0]).DistanceTo(paths[1].Point(x[1])), 1.0);
                }

                if (Newton(gaps, x, out double[] found) && On(paths, found) && (counts == null || counts(found)))
                {
                    double sum = 0.0;
                    for (int i = 0; i < curves; i++)
                    {
                        double apart = Math.Abs(found[i] - guesses[i]);
                        if (paths[i].Periodic(out double period) && period > 0.0)
                        {
                            apart %= period;
                            apart = Math.Min(apart, period - apart);
                        }

                        sum += apart / spans[i];
                    }

                    if (sum < off - 1e-9)
                    {
                        off = sum;
                        best = found;
                    }
                }

                int digit = 0;
                while (digit < curves && ++at[digit] > Places)
                {
                    at[digit++] = 0;
                }

                if (digit == curves)
                {
                    distance = off;
                    return best;
                }
            }
        }

        // Whether each parameter is on its curve, a turn of a circle or an ellipse taken off where need be.
        private static bool On(Path[] paths, double[] found)
        {
            for (int i = 0; i < paths.Length; i++)
            {
                if (paths[i] is ConicPath conic)
                {
                    found[i] = conic.Turn(found[i]);
                }
                else if (paths[i].Periodic(out double period) && period > 0.0)
                {
                    found[i] -= period * Math.Floor((found[i] - paths[i].Start) / period);
                }

                if (!paths[i].Within(found[i], 1e-8))
                {
                    return false;
                }
            }

            return true;
        }

        // Newton with differences for the derivatives, each step halved until the gaps get smaller.
        private static bool Newton(Func<double[], double[]> gaps, double[] start, out double[] found)
        {
            int n = start.Length;
            found = (double[])start.Clone();
            double[] gap = gaps(found);
            double size = Norm(gap);
            var rows = new double[n, n + 1];
            for (int step = 0; step < 40; step++)
            {
                if (size <= 1e-11)
                {
                    return true;
                }

                for (int j = 0; j < n; j++)
                {
                    double h = 1e-7 * Math.Max(1.0, Math.Abs(found[j]));
                    var moved = (double[])found.Clone();
                    moved[j] += h;
                    double[] next = gaps(moved);
                    for (int i = 0; i < n; i++)
                    {
                        rows[i, j] = (next[i] - gap[i]) / h;
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    rows[i, n] = gap[i];
                }

                if (!Solve(rows, n, out double[] change))
                {
                    return false;
                }

                bool smaller = false;
                for (double part = 1.0; part > 1e-4 && !smaller; part *= 0.5)
                {
                    var moved = (double[])found.Clone();
                    for (int j = 0; j < n; j++)
                    {
                        moved[j] -= part * change[j];
                    }

                    double[] next = gaps(moved);
                    double length = Norm(next);
                    if (length < size)
                    {
                        (found, gap, size, smaller) = (moved, next, length, true);
                    }
                }

                if (!smaller)
                {
                    break;
                }
            }

            return size <= 1e-9;
        }

        private static double Norm(double[] values)
        {
            double sum = 0.0;
            foreach (double value in values)
            {
                sum += value * value;
            }

            return Math.Sqrt(sum);
        }

        private static bool Solve(double[,] rows, int n, out double[] result)
        {
            result = new double[n];
            for (int column = 0; column < n; column++)
            {
                int pivot = column;
                for (int i = column + 1; i < n; i++)
                {
                    pivot = Math.Abs(rows[i, column]) > Math.Abs(rows[pivot, column]) ? i : pivot;
                }

                if (!(Math.Abs(rows[pivot, column]) > 1e-12))
                {
                    return false;
                }

                for (int j = 0; j <= n; j++)
                {
                    (rows[column, j], rows[pivot, j]) = (rows[pivot, j], rows[column, j]);
                }

                for (int i = column + 1; i < n; i++)
                {
                    double ratio = rows[i, column] / rows[column, column];
                    for (int j = column; j <= n; j++)
                    {
                        rows[i, j] -= ratio * rows[column, j];
                    }
                }
            }

            for (int i = n - 1; i >= 0; i--)
            {
                double sum = rows[i, n];
                for (int j = i + 1; j < n; j++)
                {
                    sum -= rows[i, j] * result[j];
                }

                result[i] = sum / rows[i, i];
            }

            return true;
        }
    }
}
