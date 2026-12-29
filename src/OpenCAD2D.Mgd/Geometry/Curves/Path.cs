using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // What a curve is, apart from the class a tool sees: a point for each number between two bounds. The curves of the plane
    // are the same paths at z = 0, so that each behaviour is written once. Numbers as measured in AutoCAD 2021.
    internal abstract class Path
    {
        internal const double TwoPi = 2.0 * Math.PI;

        // The 1e-10 of Closed, Full and Periodic where no tolerance is given is AutoCAD's default distance: an arc that
        // lacks less of its circle counts as whole.

        // Five points of Gauss and Legendre on -1 to 1, and their weights.
        private static readonly double[] Nodes =
        {
            -0.906179845938664,
            -0.5384693101056831,
            0.0,
            0.5384693101056831,
            0.906179845938664,
        };

        private static readonly double[] Weights =
        {
            0.23692688505618908,
            0.47862867049936647,
            0.5688888888888889,
            0.47862867049936647,
            0.23692688505618908,
        };

        internal double Start;
        internal double End;

        internal abstract Point3d Point(double t);

        // The derivative of an order from 1 up.
        internal abstract Vector3d Derivative(double t, int order);

        internal abstract void Reverse();

        internal abstract void Transform(Matrix3d transform);

        // Where the path changes its form, and often enough between for a search to start: increasing, the bounds included.
        internal abstract List<double> Breaks();

        // A copy that shares nothing a change would reach.
        internal virtual Path Clone() => (Path)MemberwiseClone();

        internal virtual bool Closed(double tolerance) =>
            double.IsFinite(Start) && double.IsFinite(End) && Point(Start).DistanceTo(Point(End)) <= tolerance;

        internal virtual bool Periodic(out double period)
        {
            period = 0.0;
            return false;
        }

        // How far the parameter may be outside the bounds and still be on them, for a distance.
        internal bool Within(double t, double tolerance)
        {
            if (t >= Start && t <= End)
            {
                return true;
            }

            double slack = tolerance / Math.Max(Derivative(Clamp(t), 1).Length, 1e-300);
            return t >= Start - slack && t <= End + slack;
        }

        internal double Clamp(double t) => Math.Min(Math.Max(t, Start), End);

        // How far the path is from a point.
        internal virtual double DistanceFrom(Point3d point) => Point(Closest(point)).DistanceTo(point);

        // The parameter of the point of the path nearest a point, within the bounds.
        internal virtual double Closest(Point3d point)
        {
            // Four steps between breaks; every sample no further than the two beside it is followed to the bottom.
            List<double> breaks = Breaks();
            var at = new List<double> { breaks[0] };
            for (int i = 1; i < breaks.Count; i++)
            {
                for (int k = 1; k <= 4; k++)
                {
                    at.Add(breaks[i - 1] + ((breaks[i] - breaks[i - 1]) * k / 4.0));
                }
            }

            var far = new double[at.Count];
            for (int i = 0; i < far.Length; i++)
            {
                far[i] = (Point(at[i]) - point).LengthSqrd;
            }

            double best = at[0];
            double nearest = far[0];
            for (int i = 0; i < far.Length; i++)
            {
                int low = Math.Max(i - 1, 0);
                int high = Math.Min(i + 1, far.Length - 1);
                if (far[i] <= far[low] && far[i] <= far[high])
                {
                    Consider(at[i], point, ref best, ref nearest);
                    Consider(Root(at[low], at[i], point), point, ref best, ref nearest);
                    Consider(Root(at[i], at[high], point), point, ref best, ref nearest);
                }
            }

            return best;
        }

        // The parameter of a point beside the path, which the bounds do not hold back where the path goes on past them.
        internal virtual double ParameterOf(Point3d point) => Closest(point);

        // The length from one parameter to another, less than nought the wrong way round.
        internal virtual double Length(double from, double to)
        {
            if (from > to)
            {
                return -Length(to, from);
            }

            double length = 0.0;
            double last = from;
            foreach (double at in Breaks())
            {
                if (at > last && at < to)
                {
                    length += Quadrature(last, at, 0);
                    last = at;
                }
            }

            return length + Quadrature(last, to, 0);
        }

        // The parameter a length away from another: forwards for a length more than nought, else back.
        internal virtual double AtLength(double datum, double length)
        {
            bool forward = length >= 0.0;
            double want = Math.Abs(length);
            double low = forward ? datum : Start;
            double high = forward ? End : datum;
            double all = Math.Abs(Length(low, high));
            if (want >= all)
            {
                double end = forward ? End : Start;
                return want > all + (1e-12 * Math.Max(1.0, all)) ? Beyond(datum, forward) : end;
            }

            double t = 0.5 * (low + high);
            for (int i = 0; i < 100; i++)
            {
                double over = (forward ? Length(datum, t) : Length(t, datum)) - want;
                if (Math.Abs(over) < 1e-12 * Math.Max(1.0, want))
                {
                    break;
                }

                if ((over > 0.0) == forward)
                {
                    high = t;
                }
                else
                {
                    low = t;
                }

                double speed = Derivative(t, 1).Length;
                double next = t - (forward ? over : -over) / speed;
                t = speed > 0.0 && next > low && next < high ? next : 0.5 * (low + high);
            }

            return t;
        }

        // What is given for a length that goes further than the path.
        internal virtual double Beyond(double datum, bool forward) => forward ? End : Start;

        // The parts before and after a parameter strictly inside the bounds.
        internal virtual Path[] Split(double t)
        {
            Path first = Clone();
            Path second = Clone();
            first.End = t;
            second.Start = t;
            return new[] { first, second };
        }

        // Half the area between the part of the path and its chord, in the plane square to a normal; plus where it turns
        // left.
        internal double Area(double from, double to, Vector3d normal)
        {
            if (from > to)
            {
                return -Area(to, from, normal);
            }

            Point3d origin = Point(from);
            double area = 0.0;
            double last = from;
            var at = Breaks();
            at.Add(to);
            foreach (double next in at)
            {
                if (next > last && next <= to)
                {
                    double middle = 0.5 * (last + next);
                    double half = 0.5 * (next - last);
                    for (int i = 0; i < Nodes.Length; i++)
                    {
                        double t = middle + (half * Nodes[i]);
                        Vector3d radius = Point(t) - origin;
                        area += Weights[i] * half * normal.DotProduct(radius.CrossProduct(Derivative(t, 1)));
                    }

                    last = next;
                }
            }

            return 0.5 * area;
        }

        private double Quadrature(double a, double b, int depth)
        {
            double whole = Gauss(a, b);
            double middle = 0.5 * (a + b);
            double halves = Gauss(a, middle) + Gauss(middle, b);
            return depth >= 12 || Math.Abs(halves - whole) <= 1e-12 * Math.Max(1.0, halves)
                ? halves
                : Quadrature(a, middle, depth + 1) + Quadrature(middle, b, depth + 1);
        }

        private double Gauss(double a, double b)
        {
            double middle = 0.5 * (a + b);
            double half = 0.5 * (b - a);
            double sum = 0.0;
            for (int i = 0; i < Nodes.Length; i++)
            {
                sum += Weights[i] * Derivative(middle + (half * Nodes[i]), 1).Length;
            }

            return sum * half;
        }

        // Where between two parameters the path comes nearest a point, where it falls towards it and rises again.
        internal double Nearest(double low, double high, Point3d point) => Root(low, high, point);

        // Half the derivative of the square of the distance to a point.
        private double Slope(double t, Point3d point) => (Point(t) - point).DotProduct(Derivative(t, 1));

        // Where the slope changes sign, by Newton held between the two bounds.
        private double Root(double low, double high, Point3d point)
        {
            double t = 0.5 * (low + high);
            for (int i = 0; i < 80 && high - low > 1e-15 * Math.Max(1.0, Math.Abs(high)); i++)
            {
                Vector3d away = Point(t) - point;
                Vector3d speed = Derivative(t, 1);
                double slope = away.DotProduct(speed);
                if (slope < 0.0)
                {
                    low = t;
                }
                else
                {
                    high = t;
                }

                double next = t - (slope / (speed.LengthSqrd + away.DotProduct(Derivative(t, 2))));
                if (next == t)
                {
                    break;
                }

                t = next > low && next < high ? next : 0.5 * (low + high);
            }

            return t;
        }

        private void Consider(double t, Point3d point, ref double best, ref double nearest)
        {
            double distance = (Point(t) - point).LengthSqrd;
            if (distance < nearest)
            {
                best = t;
                nearest = distance;
            }
        }
    }

    // A line, a ray or a segment: a point and as many times a vector as the parameter says.
    internal sealed class LinePath : Path
    {
        internal Point3d Origin;
        internal Vector3d Vector;

        internal LinePath(Point3d origin, Vector3d vector, double start, double end)
        {
            Origin = origin;
            Vector = vector;
            Start = start;
            End = end;
        }

        internal override Point3d Point(double t) => Origin + (Vector * t);

        internal override Vector3d Derivative(double t, int order) => order == 1 ? Vector : default;

        // As AutoCAD 2021: the same numbers from the other end.
        internal override void Reverse()
        {
            Origin += Vector * (Start + End);
            Vector = -Vector;
        }

        internal override void Transform(Matrix3d transform)
        {
            Point3d end = (Origin + Vector).TransformBy(transform);
            Origin = Origin.TransformBy(transform);
            Vector = end - Origin;
        }

        internal override List<double> Breaks()
        {
            double start = double.IsFinite(Start) ? Start : -1000.0;
            double end = double.IsFinite(End) ? End : 1000.0;
            return new List<double> { start, end };
        }

        internal override double ParameterOf(Point3d point)
        {
            double square = Vector.LengthSqrd;
            return square > 0.0 ? (point - Origin).DotProduct(Vector) / square : 0.0;
        }

        internal override double Closest(Point3d point) => Clamp(ParameterOf(point));

        internal override double Length(double from, double to) => Math.Abs(to - from) * Vector.Length;

        internal override double AtLength(double datum, double length) => datum + (length / Vector.Length);
    }

    // An arc of a circle or of an ellipse: center + X a cos t + Y b sin t, X and Y of length 1 and square to each other.
    internal sealed class ConicPath : Path
    {
        internal Point3d Center;
        internal Vector3d X;
        internal Vector3d Y;
        internal double A;
        internal double B;

        // Whether it is a circular arc to a tool: its lengths and parameters follow the circle's rules.
        internal bool Circular;

        // The angle of parameter t is t + Phase: a curve turned round keeps its parameters and names its angles anew.
        internal double Phase;

        internal ConicPath(Point3d center, Vector3d x, Vector3d y, double a, double b, double start, double end)
        {
            Center = center;
            X = x;
            Y = y;
            A = a;
            B = b;
            SetAngles(start, end);
        }

        internal Vector3d Normal => X.CrossProduct(Y);

        internal bool Full(double tolerance) => End - Start >= TwoPi - (tolerance / Math.Max(A, B));

        // As AutoCAD 2021: an end before the start is taken round until it is after it, and an end after it is left.
        internal void SetAngles(double start, double end)
        {
            Start = start;
            End = end < start ? end + (TwoPi * Math.Ceiling((start - end) / TwoPi)) : end;
            Phase = 0.0;
        }

        internal override Point3d Point(double t) =>
            Center + (X * (A * Math.Cos(t + Phase))) + (Y * (B * Math.Sin(t + Phase)));

        internal override Vector3d Derivative(double t, int order)
        {
            double cos = Math.Cos(t + Phase);
            double sin = Math.Sin(t + Phase);
            return (order % 4) switch
            {
                1 => (X * (-A * sin)) + (Y * (B * cos)),
                2 => (X * (-A * cos)) + (Y * (-B * sin)),
                3 => (X * (A * sin)) + (Y * (-B * cos)),
                _ => (X * (A * cos)) + (Y * (B * sin)),
            };
        }

        internal override bool Closed(double tolerance) => Full(tolerance);

        // AutoCAD 2021 gives the period of an arc that is not whole too, and says it is not periodic.
        internal override bool Periodic(out double period)
        {
            period = TwoPi;
            return Full(1e-10);
        }

        internal override void Reverse()
        {
            X = -X;
            double start = Math.PI - End - Phase;
            double end = Math.PI - Start - Phase;

            // AutoCAD 2021 names angles that would both lie before nought a turn further on.
            Phase = (end <= 0.0 ? start + TwoPi : start) - Start;
        }

        internal override void Transform(Matrix3d transform)
        {
            Vector3d x = X.TransformBy(transform);
            Vector3d y = Y.TransformBy(transform);
            double scale = x.Length;
            if (Math.Abs(y.Length - scale) > 1e-9 * scale || Math.Abs(x.DotProduct(y)) > 1e-9 * scale * scale)
            {
                throw new Runtime.Exception(Runtime.ErrorStatus.CannotScaleNonUniformly);
            }

            Center = Center.TransformBy(transform);
            X = x / scale;
            Y = y / scale;
            A *= scale;
            B *= scale;
        }

        internal override List<double> Breaks()
        {
            int count = Math.Max(1, (int)Math.Ceiling((End - Start) / (Math.PI / 8.0)));
            var at = new List<double>(count + 1);
            for (int i = 0; i <= count; i++)
            {
                at.Add(i == count ? End : Start + ((End - Start) * i / count));
            }

            return at;
        }

        // A parameter off the arc brought into the turn that ends where the arc ends.
        internal double Turn(double t)
        {
            if (t >= Start && t <= End)
            {
                return t;
            }

            double turn = t - (TwoPi * Math.Floor((t - End) / TwoPi)) - TwoPi;
            return turn <= End - TwoPi ? turn + TwoPi : turn;
        }

        // As AutoCAD 2021: the angle of the point in the axes, each axis by its radius. For a circle that is the nearest
        // point; for an ellipse it is not.
        internal override double ParameterOf(Point3d point)
        {
            Vector3d away = point - Center;
            return Turn(Math.Atan2(away.DotProduct(Y) / B, away.DotProduct(X) / A) - Phase);
        }

        internal override double DistanceFrom(Point3d point)
        {
            if (A != B || End - Start < TwoPi)
            {
                return base.DistanceFrom(point);
            }

            // A whole circle needs no angle.
            Vector3d away = point - Center;
            double x = away.DotProduct(X);
            double y = away.DotProduct(Y);
            double off = Math.Sqrt((x * x) + (y * y)) - A;
            double z = away.DotProduct(Normal);
            return Math.Sqrt((off * off) + (z * z));
        }

        internal override double Closest(Point3d point)
        {
            if (A != B)
            {
                return base.Closest(point);
            }

            double t = ParameterOf(point);
            if (t >= Start && t <= End)
            {
                return t;
            }

            // Below the start: the nearer end.
            return (Point(Start) - point).LengthSqrd <= (Point(End) - point).LengthSqrd ? Start : End;
        }

        private double BaseAtLength(double datum, double length) => base.AtLength(datum, length);

        // An arc of an ellipse that ends before the length does: AutoCAD 2021 gives the datum.
        internal override double Beyond(double datum, bool forward) => datum;

        // As AutoCAD 2021: an arc of a circle walked from a larger angle to a smaller goes on round; an ellipse's does not.
        internal override double Length(double from, double to)
        {
            if (A != B)
            {
                return base.Length(from, to);
            }

            double sweep = to - from;
            if (sweep < 0.0)
            {
                sweep += TwoPi * Math.Ceiling(-sweep / TwoPi);
            }
            else if (sweep > TwoPi + 1e-12)
            {
                // Of more than a turn, what is past the whole ones.
                sweep -= TwoPi * (Math.Ceiling((sweep - 1e-12) / TwoPi) - 1.0);
            }

            return A * sweep;
        }

        internal override double AtLength(double datum, double length)
        {
            if (A == B)
            {
                return Turn(datum + (length / A));
            }

            if (!Full(1e-10))
            {
                return base.AtLength(datum, length);
            }

            // A whole ellipse is walked round, either way.
            var round = new ConicPath(Center, X, Y, A, B, 0.0, 0.0) { Phase = Phase };
            round.Start = datum - TwoPi;
            round.End = datum + TwoPi;
            double whole = Math.Abs(Length(Start, End));
            return round.BaseAtLength(datum, length % whole);
        }
    }
}
