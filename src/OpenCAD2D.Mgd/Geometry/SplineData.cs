using System;
using System.Collections;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>The knots of a spline, as AutoCAD's <c>KnotCollection</c>. Nothing is asked of the numbers put in.</summary>
    public sealed class KnotCollection : IList, IDisposable
    {
        private readonly List<double> _knots;

        /// <summary>Makes an empty list.</summary>
        public KnotCollection() => _knots = new List<double>();

        internal KnotCollection(List<double> knots) => _knots = new List<double>(knots);

        /// <summary>Gets how many knots there are.</summary>
        public int Count => _knots.Count;

        /// <summary>Gets or sets how near two knots are one; 1e-9 at the start.</summary>
        public double Tolerance { get; set; } = 1e-9;

        /// <summary>Gets the first knot.</summary>
        public double StartParameter => _knots[0];

        /// <summary>Gets the last knot.</summary>
        public double EndParameter => _knots[^1];

        /// <summary>Gets how many spans with a length there are.</summary>
        public int NumberOfIntervals => Math.Max(0, GetDistinctKnots().Count - 1);

        bool IList.IsFixedSize => false;

        bool IList.IsReadOnly => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets a knot.</summary>
        /// <param name="index">Its place, from 0.</param>
        public double this[int index]
        {
            get => _knots[index];
            set => _knots[index] = value;
        }

        object IList.this[int index]
        {
            get => _knots[index];
            set => _knots[index] = (double)value;
        }

        /// <summary>Puts a knot at the end.</summary>
        /// <param name="value">The knot.</param>
        /// <returns>Its place.</returns>
        public int Add(double value)
        {
            _knots.Add(value);
            return _knots.Count - 1;
        }

        /// <summary>Puts a knot before the one at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The knot.</param>
        public void Insert(int index, double value) => _knots.Insert(index, value);

        /// <summary>Takes a knot out.</summary>
        /// <param name="index">Its place.</param>
        public void RemoveAt(int index) => _knots.RemoveAt(index);

        /// <summary>Takes every knot out.</summary>
        public void Clear() => _knots.Clear();

        /// <summary>Whether a knot is in the list, within <see cref="Tolerance"/>.</summary>
        /// <param name="value">The knot.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(double value) => _knots.Exists(k => Math.Abs(k - value) <= Tolerance);

        /// <summary>Whether a parameter is a knot.</summary>
        /// <param name="knot">The parameter.</param>
        /// <returns>True where it is.</returns>
        public bool IsOn(double knot) => Contains(knot);

        /// <summary>How often the knot at a place stands in the list.</summary>
        /// <param name="i">The place.</param>
        /// <returns>The count.</returns>
        public int GetMultiplicityAt(int i)
        {
            double at = _knots[i];
            return _knots.FindAll(k => Math.Abs(k - at) <= Tolerance).Count;
        }

        /// <summary>The knots, each once.</summary>
        /// <returns>A new list.</returns>
        public DoubleCollection GetDistinctKnots()
        {
            var distinct = new DoubleCollection();
            for (int i = 0; i < _knots.Count; i++)
            {
                if (i == 0 || Math.Abs(_knots[i] - _knots[i - 1]) > Tolerance)
                {
                    distinct.Add(_knots[i]);
                }
            }

            return distinct;
        }

        /// <summary>Turns the knots round between the same two ends.</summary>
        public void Reverse()
        {
            if (_knots.Count == 0)
            {
                return;
            }

            double sum = _knots[0] + _knots[^1];
            _knots.Reverse();
            for (int i = 0; i < _knots.Count; i++)
            {
                _knots[i] = sum - _knots[i];
            }
        }

        /// <summary>Stretches the knots to run between two numbers.</summary>
        /// <param name="lower">The first knot.</param>
        /// <param name="upper">The last knot.</param>
        public void SetRange(double lower, double upper)
        {
            double from = _knots[0];
            double scale = (upper - lower) / (_knots[^1] - from);
            for (int i = 0; i < _knots.Count; i++)
            {
                _knots[i] = lower + ((_knots[i] - from) * scale);
            }
        }

        /// <summary>Copies the knots into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">The place of the first in it.</param>
        public void CopyTo(double[] array, int index) => _knots.CopyTo(array, index);

        /// <summary>Walks the knots.</summary>
        /// <returns>An enumerator.</returns>
        public IEnumerator GetEnumerator() => _knots.GetEnumerator();

        /// <summary>There is nothing unmanaged to give up.</summary>
        public void Dispose() => GC.SuppressFinalize(this);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_knots).CopyTo(array, index);

        int IList.Add(object value) => Add((double)value);

        bool IList.Contains(object value) => value is double knot && Contains(knot);

        int IList.IndexOf(object value) => value is double knot ? _knots.IndexOf(knot) : -1;

        void IList.Insert(int index, object value) => Insert(index, (double)value);

        void IList.Remove(object value)
        {
            if (value is double knot)
            {
                _knots.Remove(knot);
            }
        }
    }

    /// <summary>What a NURBS curve of space is made of, as AutoCAD's <c>NurbCurve3dData</c>.</summary>
    public struct NurbCurve3dData
    {
        internal NurbCurve3dData(
            int degree,
            KnotCollection knots,
            Point3dCollection controlPoints,
            DoubleCollection weights,
            bool rational,
            bool periodic
        )
        {
            Degree = degree;
            Knots = knots;
            ControlPoints = controlPoints;
            Weights = weights;
            Rational = rational;
            Periodic = periodic;
        }

        /// <summary>Gets the degree.</summary>
        public int Degree { get; }

        /// <summary>Gets the knots.</summary>
        public KnotCollection Knots { get; }

        /// <summary>Gets the control points.</summary>
        public Point3dCollection ControlPoints { get; }

        /// <summary>Gets the weights; none where it is not rational.</summary>
        public DoubleCollection Weights { get; }

        /// <summary>Gets whether it has weights.</summary>
        public bool Rational { get; }

        /// <summary>Gets whether it goes round without end.</summary>
        public bool Periodic { get; }

        /// <summary>Whether two hold the same lists.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(NurbCurve3dData a, NurbCurve3dData b) => a.IsEqualTo(b);

        /// <summary>Whether two do not hold the same lists.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(NurbCurve3dData a, NurbCurve3dData b) => !a.IsEqualTo(b);

        /// <summary>Whether another holds the very same lists, not lists that are alike.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(NurbCurve3dData a) =>
            Degree == a.Degree
            && Periodic == a.Periodic
            && ReferenceEquals(Knots, a.Knots)
            && ReferenceEquals(ControlPoints, a.ControlPoints);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is NurbCurve3dData other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Degree, Periodic, Knots, ControlPoints);
    }

    /// <summary>What a fitted NURBS curve of space was fitted from, as AutoCAD's <c>NurbCurve3dFitData</c>.</summary>
    public struct NurbCurve3dFitData
    {
        internal NurbCurve3dFitData(
            Point3dCollection fitPoints,
            Tolerance fitTolerance,
            bool tangentsExist,
            Vector3d startTangent,
            Vector3d endTangent
        )
        {
            FitPoints = fitPoints;
            FitTolerance = fitTolerance;
            TangentsExist = tangentsExist;
            StartTangent = startTangent;
            EndTangent = endTangent;
        }

        /// <summary>Gets 0, as AutoCAD's reads.</summary>
        public int Degree => 0;

        /// <summary>Gets the fit points.</summary>
        public Point3dCollection FitPoints { get; }

        /// <summary>Gets the tolerance kept with them.</summary>
        public Tolerance FitTolerance { get; }

        /// <summary>Gets true, as AutoCAD's reads for a fitted spline.</summary>
        public bool TangentsExist { get; }

        /// <summary>Gets the tangent given at the start, or nought.</summary>
        public Vector3d StartTangent { get; }

        /// <summary>Gets the tangent given at the end, or nought.</summary>
        public Vector3d EndTangent { get; }

        /// <summary>Gets how the knots were chosen: by the lengths of the chords.</summary>
        public KnotParameterizationEnum KnotParam => KnotParameterizationEnum.Chord;

        /// <summary>Whether two hold the same list.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(NurbCurve3dFitData a, NurbCurve3dFitData b) => a.IsEqualTo(b);

        /// <summary>Whether two do not hold the same list.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(NurbCurve3dFitData a, NurbCurve3dFitData b) => !a.IsEqualTo(b);

        /// <summary>Whether another holds the very same list and tangents.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(NurbCurve3dFitData a) =>
            ReferenceEquals(FitPoints, a.FitPoints)
            && StartTangent.IsEqualTo(a.StartTangent)
            && EndTangent.IsEqualTo(a.EndTangent);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is NurbCurve3dFitData other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(FitPoints, StartTangent, EndTangent);
    }
}
