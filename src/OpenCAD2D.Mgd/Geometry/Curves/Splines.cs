using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // How splines are made from what a tool gives.
    internal static class Splines
    {
        internal static List<Point3d> Points(Point3dCollection points)
        {
            var list = new List<Point3d>(points.Count);
            foreach (Point3d point in points)
            {
                list.Add(point);
            }

            return list;
        }

        internal static Point3dCollection Collection(List<Point3d> points)
        {
            var collection = new Point3dCollection();
            foreach (Point3d point in points)
            {
                collection.Add(point);
            }

            return collection;
        }

        internal static DoubleCollection Collection(List<double> values)
        {
            var collection = new DoubleCollection();
            foreach (double value in values ?? new List<double>())
            {
                collection.Add(value);
            }

            return collection;
        }

        internal static SplinePath Made(
            int degree,
            KnotCollection knots,
            List<Point3d> control,
            DoubleCollection weights,
            bool periodic
        )
        {
            var k = new List<double>(knots.Count);
            for (int i = 0; i < knots.Count; i++)
            {
                k.Add(knots[i]);
            }

            List<double> w = null;
            if (weights != null && weights.Count > 0)
            {
                w = new List<double>(weights.Count);
                for (int i = 0; i < weights.Count; i++)
                {
                    w.Add(weights[i]);
                }
            }

            // AutoCAD 2021 stops with a fatal error where the numbers do not fit together.
            bool fits =
                degree >= 1
                && control.Count > (periodic ? 1 : degree)
                && k.Count == (periodic ? control.Count + 1 : control.Count + degree + 1)
                && (w == null || (w.Count == control.Count && w.TrueForAll(x => x > 0.0)))
                && k[^1] > k[0];
            for (int i = 1; fits && i < k.Count; i++)
            {
                fits = k[i] >= k[i - 1];
            }

            return fits
                ? new SplinePath(degree, k, control, w, periodic)
                : throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
        }

        // A spline of degree 1 through points, its knots the lengths of the chords unless given.
        internal static SplinePath Chords(List<Point3d> points, KnotCollection knots = null)
        {
            if (points.Count < 2 || (knots != null && knots.Count != points.Count))
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
            }

            var k = new List<double>(points.Count + 2) { knots?[0] ?? 0.0 };
            double length = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                length += i == 0 ? 0.0 : points[i - 1].DistanceTo(points[i]);
                k.Add(knots?[i] ?? length);
            }

            k.Add(k[^1]);
            return new SplinePath(1, k, points, null, false);
        }

        // An arc of an ellipse as rational arcs of degree 2, none over a quarter turn.
        internal static SplinePath Of(ConicPath conic)
        {
            double sweep = conic.End - conic.Start;
            int count = Math.Max(1, (int)Math.Ceiling((sweep / (Math.PI / 2.0)) - 1e-9));
            double step = sweep / count;
            double middle = Math.Cos(step / 2.0);
            var knots = new List<double>();
            var control = new List<Point3d> { conic.Point(conic.Start) };
            var weights = new List<double> { 1.0 };
            for (int i = 0; i < count; i++)
            {
                double from = conic.Start + (step * i);
                double to = i == count - 1 ? conic.End : from + step;
                var half = new ConicPath(
                    conic.Center,
                    conic.X,
                    conic.Y,
                    conic.A / middle,
                    conic.B / middle,
                    0.0,
                    Path.TwoPi
                );
                control.Add(half.Point(from + (step / 2.0)));
                weights.Add(middle);
                control.Add(conic.Point(to));
                weights.Add(1.0);
                knots.Add(from);
                knots.Add(from);
                if (i == 0)
                {
                    knots.Add(from);
                }
            }

            knots.AddRange(new[] { conic.End, conic.End, conic.End });
            return new SplinePath(2, knots, control, weights, false);
        }

        // A straight spline of two control points written with a higher degree.
        internal static SplinePath Raise(SplinePath line, int degree)
        {
            var knots = new List<double>();
            var control = new List<Point3d>();
            for (int i = 0; i <= degree; i++)
            {
                knots.Add(line.Start);
                control.Add(line.Control[0] + ((line.Control[1] - line.Control[0]) * (i / (double)degree)));
            }

            for (int i = 0; i <= degree; i++)
            {
                knots.Add(line.End);
            }

            return new SplinePath(degree, knots, control, null, false);
        }
    }
}
