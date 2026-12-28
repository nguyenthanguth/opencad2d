using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // The parameters of the points of two paths nearest each other.
    internal static class Nearest
    {
        internal static (double, double) Of(Path a, Path b, Tolerance tolerance)
        {
            Meet.Result meet = Meet.Of(a, b, tolerance);
            if (meet.Hits.Count > 0)
            {
                return (meet.Hits[0].A, meet.Hits[0].B);
            }

            double s = 0.0;
            double t = 0.0;
            double best = double.PositiveInfinity;
            void Consider(double u, double v)
            {
                double gap = (a.Point(u) - b.Point(v)).LengthSqrd;
                // An equal gap found later does not take over: two parallel segments give the second one's start.
                if (gap < best * (1.0 - 1e-12))
                {
                    best = gap;
                    s = u;
                    t = v;
                }
            }

            // The ends of each against the other.
            List<double> onA = a.Breaks();
            List<double> onB = b.Breaks();
            foreach (double v in new[] { onB[0], onB[^1] })
            {
                Consider(a.Closest(b.Point(v)), v);
            }

            foreach (double u in new[] { onA[0], onA[^1] })
            {
                Consider(u, b.Closest(a.Point(u)));
            }

            // Between the ends, from the breaks of one; a straight pair has its nearest at an end unless they cross.
            if (a is not LinePath || b is not LinePath)
            {
                // Every place along one where the gap is no wider than beside it is followed down: the narrowest of the
                // samples need not stand by the nearest pair.
                var at = new List<double>();
                for (int i = 0; i + 1 < onA.Count; i++)
                {
                    at.Add(onA[i]);
                    at.Add(0.5 * (onA[i] + onA[i + 1]));
                }

                at.Add(onA[^1]);
                var across = new double[at.Count];
                var gap = new double[at.Count];
                for (int i = 0; i < at.Count; i++)
                {
                    across[i] = b.Closest(a.Point(at[i]));
                    gap[i] = (a.Point(at[i]) - b.Point(across[i])).LengthSqrd;
                }

                for (int i = 0; i < at.Count; i++)
                {
                    if (gap[i] <= gap[Math.Max(i - 1, 0)] && gap[i] <= gap[Math.Min(i + 1, at.Count - 1)])
                    {
                        double p = at[i];
                        double q = across[i];
                        Consider(p, q);
                        Meet.Descend(a, b, ref p, ref q);
                        Consider(p, q);
                    }
                }
            }
            else
            {
                double p = 0.5 * (onA[0] + onA[^1]);
                double q = 0.5 * (onB[0] + onB[^1]);
                Meet.Descend(a, b, ref p, ref q);
                Consider(p, q);
            }

            return (s, t);
        }
    }
}
