using System;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    // Curves end to end, each counted by its length from the end of the one before, as AutoCAD 2021's composite curve.
    internal sealed class ChainPath : Path
    {
        internal List<Path> Parts;
        private double[] _from;

        internal ChainPath(List<Path> parts)
        {
            Parts = parts;
            Measure();
        }

        internal override Path Clone() => new ChainPath(Parts.ConvertAll(p => p.Clone())) { Start = Start, End = End };

        internal override Point3d Point(double t)
        {
            int i = Find(t);
            return Parts[i].Point(Local(i, t));
        }

        // As AutoCAD 2021, the length of a composite curve walked backwards is not less than nought.
        internal override double Length(double from, double to) => Math.Abs(base.Length(from, to));

        internal override Vector3d Derivative(double t, int order)
        {
            int i = Find(t);
            double rate = (Parts[i].End - Parts[i].Start) / (_from[i + 1] - _from[i]);
            return Parts[i].Derivative(Local(i, t), order) * Math.Pow(rate, order);
        }

        internal override void Reverse()
        {
            Parts.Reverse();
            foreach (Path part in Parts)
            {
                part.Reverse();
            }

            Measure();
        }

        internal override void Transform(Matrix3d transform)
        {
            foreach (Path part in Parts)
            {
                part.Transform(transform);
            }

            Measure();
        }

        internal override List<double> Breaks()
        {
            var at = new List<double> { Start };
            for (int i = 0; i < Parts.Count; i++)
            {
                double width = Parts[i].End - Parts[i].Start;
                foreach (double local in Parts[i].Breaks())
                {
                    double t = _from[i] + ((local - Parts[i].Start) / width * (_from[i + 1] - _from[i]));
                    if (t > at[^1] && t <= End)
                    {
                        at.Add(t);
                    }
                }
            }

            return at;
        }

        // The part a parameter is in, and the part's own parameter.
        internal int Find(double t)
        {
            int i = 0;
            while (i < Parts.Count - 1 && t >= _from[i + 1])
            {
                i++;
            }

            return i;
        }

        internal double Local(int i, double t) =>
            Parts[i].Start + ((t - _from[i]) / (_from[i + 1] - _from[i]) * (Parts[i].End - Parts[i].Start));

        internal double Global(int i, double local) =>
            _from[i] + ((local - Parts[i].Start) / (Parts[i].End - Parts[i].Start) * (_from[i + 1] - _from[i]));

        private void Measure()
        {
            _from = new double[Parts.Count + 1];
            for (int i = 0; i < Parts.Count; i++)
            {
                double length = Math.Abs(Parts[i].Length(Parts[i].Start, Parts[i].End));
                if (!double.IsFinite(length) || !(length > 0.0))
                {
                    throw new Runtime.Exception(Runtime.ErrorStatus.InvalidInput);
                }

                _from[i + 1] = _from[i] + length;
            }

            Start = 0.0;
            End = _from[Parts.Count];
        }
    }

    // A curve a distance to the left of another, seen from the end of a normal. As AutoCAD 2021 the curve, the normal and
    // the distance stay as they were made: a transformation and a turning round are kept beside them.
    internal sealed class OffsetPath : Path
    {
        internal Path Base;
        internal Vector3d Normal;
        internal double Distance;
        internal Matrix3d Moved = Matrix3d.Identity;
        internal bool Reversed;

        internal OffsetPath(Path basePath, Vector3d normal, double distance)
        {
            Base = basePath;
            Normal = normal.GetNormal();
            Distance = distance;
            Start = basePath.Start;
            End = basePath.End;
        }

        internal override Path Clone() =>
            new OffsetPath(Base.Clone(), Normal, Distance)
            {
                Start = Start,
                End = End,
                Moved = Moved,
                Reversed = Reversed,
            };

        // The other curve's parameter of one of this: turned round, from its other end.
        private double Under(double t)
        {
            if (!Reversed)
            {
                return t;
            }

            return double.IsFinite(Start) && double.IsFinite(End) ? Start + End - t : -t;
        }

        internal override Point3d Point(double t) => Raw(Under(t)).TransformBy(Moved);

        private Point3d Raw(double t) =>
            Base.Point(t) + (Normal.CrossProduct(Base.Derivative(t, 1).GetNormal()) * Distance);

        internal override Vector3d Derivative(double t, int order)
        {
            Vector3d raw = Raw(Under(t), order).TransformBy(Moved);
            return Reversed && order % 2 != 0 ? -raw : raw;
        }

        private Vector3d Raw(double t, int order)
        {
            if (order > 1)
            {
                const double step = 1e-5;
                return (Raw(t + step, order - 1) - Raw(t - step, order - 1)) / (2.0 * step);
            }

            Vector3d speed = Base.Derivative(t, 1);
            Vector3d bend = Base.Derivative(t, 2);
            double length = speed.Length;
            Vector3d turn = (bend - (speed * (speed.DotProduct(bend) / (length * length)))) / length;
            return speed + (Normal.CrossProduct(turn) * Distance);
        }

        internal override double Beyond(double datum, bool forward) => datum;

        // Whether somewhere the distance is more than the curve bends to the inside, where the offset runs backwards: there
        // AutoCAD 2021 cuts the loops off.
        internal bool Folds()
        {
            List<double> at = Base.Breaks();
            for (int i = 0; i + 1 < at.Count; i++)
            {
                for (int k = 0; k <= 4; k++)
                {
                    double t = at[i] + ((at[i + 1] - at[i]) * k / 4.0);
                    if (Raw(t, 1).DotProduct(Base.Derivative(t, 1)) <= 0.0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal override void Reverse() => Reversed = !Reversed;

        internal override void Transform(Matrix3d transform) => Moved = transform * Moved;

        internal override List<double> Breaks()
        {
            var at = new List<double> { Start };
            List<double> under = Base.Breaks();
            if (Reversed)
            {
                under.Reverse();
            }

            foreach (double one in under)
            {
                double t = Under(one);
                if (t > at[^1] && t <= End)
                {
                    at.Add(t);
                }
            }

            if (at[^1] < End)
            {
                at.Add(End);
            }

            return at;
        }
    }
}
