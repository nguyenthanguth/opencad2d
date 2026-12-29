using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // The offset of an ellipse or a spline, its loops cut off as AutoCAD 2021 cuts them: what stays is where the offset is
    // no nearer to any part of the curve than the distance. An ellipse 6 by 3 offset 2 to the inside leaves two pieces that
    // meet at (-3.873, 0) and (3.873, 0).
    internal static class OffsetLoops
    {
        // The pieces left, in runs: the pieces of one run follow each other end to end. An offset with nothing to cut off is
        // given back as it is.
        internal static List<List<OffsetPath>> Of(OffsetPath raw)
        {
            // Nearer than its sharpest bend, the offset of an ellipse has no loop: 6 by 3 is nowhere sharper than a radius of
            // 1.5. A spline has no such bound, as two stretches of it may come near each other.
            if (
                raw.Base is ConicPath conic
                && Math.Abs(raw.Distance)
                    < Math.Min(conic.A, conic.B) * Math.Min(conic.A, conic.B) / Math.Max(conic.A, conic.B)
            )
            {
                return new List<List<OffsetPath>> { new() { raw } };
            }

            var near = new Distance(raw.Base);
            double far = Math.Abs(raw.Distance);
            bool Clear(double t)
            {
                Point3d point = raw.Raw(t);
                double slack = 1e-11 * Math.Max(Math.Max(1.0, far), point.GetAsVector().Length);
                return !near.Under(point, far - slack);
            }

            var at = new List<double>();
            List<double> breaks = raw.Base.Breaks();
            double last = raw.Start;

            // A spline's breaks are close already: twelve to a span of degree 3.
            int steps = raw.Base is SplinePath ? 2 : 8;
            foreach (double next in breaks)
            {
                double to = Math.Min(next, raw.End);
                if (to > last)
                {
                    for (int k = 0; k < steps; k++)
                    {
                        at.Add(last + ((to - last) * k / steps));
                    }

                    last = to;
                }
            }

            at.Add(last);

            var kept = new List<(double From, double To)>();
            bool before = Clear(at[0]);
            double from = at[0];
            bool whole = before;
            for (int i = 1; i < at.Count; i++)
            {
                bool clear = Clear(at[i]);
                whole &= clear;
                if (clear != before)
                {
                    double low = at[i - 1];
                    double high = at[i];
                    for (int k = 0; k < 60; k++)
                    {
                        double middle = 0.5 * (low + high);
                        if (Clear(middle) == before)
                        {
                            low = middle;
                        }
                        else
                        {
                            high = middle;
                        }
                    }

                    if (clear)
                    {
                        from = high;
                    }
                    else
                    {
                        kept.Add((from, low));
                    }

                    before = clear;
                }
            }

            if (whole)
            {
                return new List<List<OffsetPath>> { new() { raw } };
            }

            if (before)
            {
                kept.Add((from, at[^1]));
            }

            var pieces = new List<OffsetPath>();
            foreach ((double start, double end) in kept)
            {
                var piece = (OffsetPath)raw.Clone();
                piece.Start = start;
                piece.End = end;

                // Where the offset only touches the distance, as the middle of an ellipse offset by its smaller radius,
                // nothing is left.
                if (Math.Abs(piece.Length(start, end)) > Math.Max(1e-6, 1e-4 * far))
                {
                    pieces.Add(piece);
                }
            }

            // The bisection finds where the offset comes too near only as well as that can be told: in a shallow fold 1e-3
            // off. Where two pieces end almost together, the place where the offset crosses itself is solved for.
            for (int i = 0; i < pieces.Count && pieces.Count > 1; i++)
            {
                Meet(pieces[i], pieces[(i + 1) % pieces.Count], far);
            }

            // Where what is left runs round, AutoCAD 2021 gives the last piece first.
            if (pieces.Count > 1 && pieces[^1].Raw(pieces[^1].End).DistanceTo(pieces[0].Raw(pieces[0].Start)) <= 1e-6)
            {
                pieces.Insert(0, pieces[^1]);
                pieces.RemoveAt(pieces.Count - 1);
            }

            var runs = new List<List<OffsetPath>>();
            foreach (OffsetPath piece in pieces)
            {
                if (runs.Count > 0)
                {
                    OffsetPath end = runs[^1][^1];
                    if (end.Raw(end.End).DistanceTo(piece.Raw(piece.Start)) <= 1e-6)
                    {
                        runs[^1].Add(piece);
                        continue;
                    }
                }

                runs.Add(new List<OffsetPath> { piece });
            }

            return runs;
        }

        private static void Meet(OffsetPath before, OffsetPath after, double far)
        {
            Point3d end = before.Point(before.End);
            double gap = end.DistanceTo(after.Point(after.Start));
            if (!(gap <= 1e-2 * far))
            {
                return;
            }

            double s = before.End;
            double t = after.Start;
            if (
                ChainJoin.Cross(before, after, ref s, ref t)
                && Math.Abs(s - t) > 1e-9
                && before.Point(s).DistanceTo(end) <= (4.0 * gap) + 1e-6
                && s > before.Start
                && t < after.End
            )
            {
                before.End = s;
                after.Start = t;
            }
        }

        // Whether a point is nearer to a curve than a distance: the curve is walked once, and each point is then told from
        // the places of that walk, closing in only where one comes near.
        internal sealed class Distance
        {
            private readonly Path _path;
            private readonly List<double> _at = new();
            private readonly Point3d[] _points;

            internal Distance(Path path)
            {
                _path = path;
                List<double> breaks = path.Breaks();
                _at.Add(breaks[0]);
                int steps = path is SplinePath ? 2 : 4;
                for (int i = 1; i < breaks.Count; i++)
                {
                    for (int k = 1; k <= steps; k++)
                    {
                        _at.Add(breaks[i - 1] + ((breaks[i] - breaks[i - 1]) * k / steps));
                    }
                }

                _points = new Point3d[_at.Count];
                for (int i = 0; i < _points.Length; i++)
                {
                    _points[i] = path.Point(_at[i]);
                }
            }

            internal bool Under(Point3d point, double limit)
            {
                double square = limit * limit;
                var far = new double[_points.Length];
                for (int i = 0; i < far.Length; i++)
                {
                    far[i] = (_points[i] - point).LengthSqrd;
                    if (far[i] < square)
                    {
                        return true;
                    }
                }

                for (int i = 0; i < far.Length; i++)
                {
                    int low = Math.Max(i - 1, 0);
                    int high = Math.Min(i + 1, far.Length - 1);
                    if (far[i] > far[low] || far[i] > far[high])
                    {
                        continue;
                    }

                    // Between two places the curve comes no nearer than this place less the steps beside it.
                    double step = Math.Max(_points[i].DistanceTo(_points[low]), _points[i].DistanceTo(_points[high]));
                    if (Math.Sqrt(far[i]) - step >= limit)
                    {
                        continue;
                    }

                    // In short steps: beside a sharp bend the curve comes near twice within one of the walk's steps.
                    double from = _at[low];
                    double width = (_at[high] - from) / 8.0;
                    var close = new double[9];
                    for (int k = 0; k <= 8; k++)
                    {
                        close[k] = (_path.Point(from + (width * k)) - point).LengthSqrd;
                    }

                    for (int k = 0; k <= 8; k++)
                    {
                        int before = Math.Max(k - 1, 0);
                        int after = Math.Min(k + 1, 8);
                        if (close[k] <= close[before] && close[k] <= close[after])
                        {
                            double at = _path.Nearest(from + (width * before), from + (width * after), point);
                            if (_path.Point(at).DistanceTo(point) < limit)
                            {
                                return true;
                            }
                        }
                    }
                }

                return false;
            }
        }
    }
}
