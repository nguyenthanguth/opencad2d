using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A range of numbers with a tolerance, bounded below, above, both or neither, as AutoCAD's <c>Interval</c>.
    /// </summary>
    /// <remarks>
    /// A range from 1 to 4 with a tolerance of 0.25 contains 0.8 and 4.2 and not 4.3. A bound that is not there still holds a
    /// number, which means nothing.
    /// </remarks>
    public sealed class Interval : IDisposable
    {
        private const double Usual = 1e-12;

        private readonly double _tolerance;
        private bool _below;
        private bool _above;
        private double _lower;
        private double _upper;
        private bool _disposed;

        /// <summary>Makes a copy.</summary>
        /// <param name="other">The range to copy.</param>
        public Interval(Interval other)
            : this(other._below, other._lower, other._above, other._upper, other._tolerance) { }

        /// <summary>Makes a range bounded on one side.</summary>
        /// <param name="boundedBelow">True for a lower bound, false for an upper one.</param>
        /// <param name="bound">The bound.</param>
        /// <param name="tolerance">The tolerance.</param>
        public Interval(bool boundedBelow, double bound, double tolerance)
            : this(boundedBelow, boundedBelow ? bound : 0.0, !boundedBelow, bound, tolerance) { }

        /// <summary>Makes a range between two numbers.</summary>
        /// <param name="lower">The lower bound.</param>
        /// <param name="upper">The upper bound.</param>
        /// <param name="tolerance">The tolerance.</param>
        public Interval(double lower, double upper, double tolerance)
            : this(true, lower, true, upper, tolerance) { }

        /// <summary>Makes the range of all numbers.</summary>
        /// <param name="tolerance">The tolerance.</param>
        public Interval(double tolerance)
            : this(false, 0.0, false, 0.0, tolerance) { }

        private Interval(bool below, double lower, bool above, double upper, double tolerance)
        {
            _below = below;
            _lower = lower;
            _above = above;
            _upper = upper;
            _tolerance = tolerance;
        }

        /// <summary>Gets a range of all numbers, with a tolerance of 1e-12.</summary>
        public static Interval Unbounded => new(Usual);

        /// <summary>Gets the lower bound.</summary>
        public double LowerBound => Live(_lower);

        /// <summary>Gets the upper bound.</summary>
        public double UpperBound => Live(_upper);

        /// <summary>Gets the tolerance.</summary>
        public double Tolerance => Live(_tolerance);

        /// <summary>Gets whether it has a lower bound.</summary>
        public bool IsBoundedBelow => Live(_below);

        /// <summary>Gets whether it has an upper bound.</summary>
        public bool IsBoundedAbove => Live(_above);

        /// <summary>Gets whether it has both.</summary>
        public bool IsBounded => IsBoundedBelow && IsBoundedAbove;

        /// <summary>Gets whether it has neither.</summary>
        public bool IsUnbounded => !IsBoundedBelow && !IsBoundedAbove;

        /// <summary>Gets whether it is one number: bounded, and the bounds nearer than the tolerance.</summary>
        public bool IsSingleton => IsBounded && Math.Abs(_upper - _lower) < _tolerance;

        /// <summary>Gets the upper bound less the lower one, nought for one number and -1 without two bounds.</summary>
        public double Length =>
            !IsBounded ? -1.0
            : IsSingleton ? 0.0
            : _upper - _lower;

        /// <summary>Gets the upper bound where there is one, else the lower one, else nought.</summary>
        public double Element =>
            IsBoundedAbove ? _upper
            : IsBoundedBelow ? _lower
            : 0.0;

        /// <summary>The two bounds, whether they are there or not.</summary>
        /// <returns>The lower and the upper number.</returns>
        public double[] GetBounds() => new[] { LowerBound, UpperBound };

        /// <summary>Whether a number is in the range.</summary>
        /// <param name="value">The number.</param>
        /// <returns>True where it is, within the tolerance.</returns>
        public bool Contains(double value) =>
            (!IsBoundedBelow || value >= _lower - _tolerance) && (!IsBoundedAbove || value <= _upper + _tolerance);

        /// <summary>
        /// Whether all of another range is in this one: each bound it has is in this one, and where it has none, neither has
        /// this. A range from 4 to 1, the wrong way round, holds nothing, itself neither.
        /// </summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>True where it is, within this range's tolerance.</returns>
        public bool Contains(Interval otherInterval) =>
            (otherInterval.IsBoundedBelow ? Contains(otherInterval._lower) : !IsBoundedBelow)
            && (otherInterval.IsBoundedAbove ? Contains(otherInterval._upper) : !IsBoundedAbove);

        /// <summary>
        /// Whether two ranges have nothing in common. The tolerance of the one that lies higher says how near is touching.
        /// </summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>True where they are apart.</returns>
        public bool IsDisjoint(Interval otherInterval)
        {
            bool before =
                IsBoundedAbove
                && otherInterval.IsBoundedBelow
                && otherInterval._lower - otherInterval._tolerance > _upper;
            bool after = IsBoundedBelow && otherInterval.IsBoundedAbove && otherInterval._upper < _lower - _tolerance;
            return before || after;
        }

        /// <summary>Whether another range starts where this one ends, nearer than the tolerance.</summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>True where it does.</returns>
        public bool IsContinuousAtUpper(Interval otherInterval) =>
            IsBoundedAbove && otherInterval.IsBoundedBelow && Math.Abs(_upper - otherInterval._lower) < _tolerance;

        /// <summary>Whether the lower bound is at a number.</summary>
        /// <param name="value">The number.</param>
        /// <returns>True where there is one and it is.</returns>
        public bool IsEqualAtLower(double value) => IsBoundedBelow && Math.Abs(value - _lower) <= _tolerance;

        /// <summary>Whether the upper bound is at a number.</summary>
        /// <param name="value">The number.</param>
        /// <returns>True where there is one and it is.</returns>
        public bool IsEqualAtUpper(double value) => IsBoundedAbove && Math.Abs(value - _upper) <= _tolerance;

        /// <summary>Whether two ranges start at one number, or both nowhere.</summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>True where they do.</returns>
        public bool IsEqualAtLower(Interval otherInterval) =>
            otherInterval.IsBoundedBelow ? IsEqualAtLower(otherInterval._lower) : !IsBoundedBelow;

        /// <summary>Whether two ranges end at one number, or both nowhere.</summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>True where they do.</returns>
        public bool IsEqualAtUpper(Interval otherInterval) =>
            otherInterval.IsBoundedAbove ? IsEqualAtUpper(otherInterval._upper) : !IsBoundedAbove;

        /// <summary>
        /// Whether another range starts inside this one and runs on past its end; where it does, <paramref name="overlap"/> is
        /// made the part both have.
        /// </summary>
        /// <param name="otherInterval">The other range.</param>
        /// <param name="overlap">A range to write into; it keeps its tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsOverlapAtUpper(Interval otherInterval, Interval overlap)
        {
            bool over =
                IsBoundedAbove
                && otherInterval.IsBoundedBelow
                && (!_below || otherInterval._lower > _lower + _tolerance)
                && otherInterval._lower <= _upper - _tolerance
                && (!otherInterval._above || otherInterval._upper > _upper + _tolerance);
            if (over)
            {
                overlap._below = true;
                overlap._above = true;
                overlap._lower = otherInterval._lower;
                overlap._upper = _upper;
            }

            return over;
        }

        /// <summary>The range from the lowest of two to the highest, whether they touch or not.</summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>The new range, with this one's tolerance.</returns>
        public Interval GetMerge(Interval otherInterval)
        {
            bool below = IsBoundedBelow && otherInterval.IsBoundedBelow;
            bool above = IsBoundedAbove && otherInterval.IsBoundedAbove;
            return new Interval(
                below,
                below ? Math.Min(_lower, otherInterval._lower) : _lower,
                above,
                above ? Math.Max(_upper, otherInterval._upper) : _upper,
                _tolerance
            );
        }

        /// <summary>The part two ranges have in common.</summary>
        /// <param name="otherInterval">The other range.</param>
        /// <returns>
        /// The new range, with a tolerance of 1e-12; null where it would start past its end by more than this range's
        /// tolerance. So two that <see cref="IsDisjoint"/> calls apart may still have one: it asks the other's tolerance.
        /// </returns>
        public Interval IntersectWith(Interval otherInterval)
        {
            double lower = !_below ? otherInterval._lower : _lower;
            double upper = !_above ? otherInterval._upper : _upper;
            if (_below && otherInterval._below)
            {
                lower = Math.Max(_lower, otherInterval._lower);
            }

            if (_above && otherInterval._above)
            {
                upper = Math.Min(_upper, otherInterval._upper);
            }

            bool below = _below || otherInterval._below;
            bool above = _above || otherInterval._above;
            return below && above && lower > upper + _tolerance
                ? null
                : new Interval(below, lower, above, upper, Usual);
        }

        /// <summary>
        /// Whether the range holds a whole number of periods, counted from nought: with a range from 1 to 4 and a period of
        /// 3.6 it does, at 3.6. A range without two bounds always does, and gives nought.
        /// </summary>
        /// <param name="period">The period.</param>
        /// <param name="value">The multiple that was tried last.</param>
        /// <returns>True where one is in the range. A period of nought or less gives false; AutoCAD 2021 loops on it.</returns>
        public bool IsPeriodicallyOn(double period, out double value)
        {
            value = 0.0;
            if (!IsBounded)
            {
                return true;
            }

            if (!(period > 0.0))
            {
                return false;
            }

            // Counted up and down a period at a time, as the multiples AutoCAD gives are.
            double previous = double.NaN;
            while (value < _lower - _tolerance && value != previous)
            {
                previous = value;
                value += period;
            }

            previous = double.NaN;
            while (value > _upper + _tolerance && value != previous)
            {
                previous = value;
                value -= period;
            }

            return Contains(value);
        }

        /// <summary>Gives the range up: what is asked of it afterwards throws.</summary>
        public void Dispose() => _disposed = true;

        private T Live<T>(T value) => _disposed ? throw new ObjectDisposedException(nameof(Interval)) : value;
    }
}
