using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>A <see cref="Matrix2d"/> whose numbers are set one by one, as AutoCAD's <c>Matrix2dBuilder</c>.</summary>
    public class Matrix2dBuilder
    {
        private readonly double[] _data;

        /// <summary>Starts with all noughts.</summary>
        public Matrix2dBuilder() => _data = new double[9];

        /// <summary>Starts with the numbers of a matrix.</summary>
        /// <param name="value">The matrix.</param>
        public Matrix2dBuilder(Matrix2d value) => _data = value.ToArray();

        /// <summary>Gets or sets one number.</summary>
        /// <param name="row">The row, 0 to 2.</param>
        /// <param name="column">The column, 0 to 2.</param>
        /// <exception cref="ArgumentOutOfRangeException">Outside the three rows or columns.</exception>
        [IndexerName("ElementAt")]
        public double this[int row, int column]
        {
            get => _data[At(row, column)];
            set => _data[At(row, column)] = value;
        }

        /// <summary>The matrix of the numbers as they are.</summary>
        /// <returns>The matrix.</returns>
        public Matrix2d ToMatrix2d() => new(_data);

        private static int At(int row, int column) =>
            (uint)row > 2 ? throw new ArgumentOutOfRangeException(nameof(row))
            : (uint)column > 2 ? throw new ArgumentOutOfRangeException(nameof(column))
            : (row * 3) + column;
    }

    /// <summary>A <see cref="Matrix3d"/> whose numbers are set one by one, as AutoCAD's <c>Matrix3dBuilder</c>.</summary>
    public class Matrix3dBuilder
    {
        private readonly double[] _data;

        /// <summary>Starts with all noughts.</summary>
        public Matrix3dBuilder() => _data = new double[16];

        /// <summary>Starts with the numbers of a matrix.</summary>
        /// <param name="value">The matrix.</param>
        public Matrix3dBuilder(Matrix3d value) => _data = value.ToArray();

        /// <summary>Gets or sets one number.</summary>
        /// <param name="row">The row, 0 to 3.</param>
        /// <param name="column">The column, 0 to 3.</param>
        /// <exception cref="ArgumentOutOfRangeException">Outside the four rows or columns.</exception>
        [IndexerName("ElementAt")]
        public double this[int row, int column]
        {
            get => _data[At(row, column)];
            set => _data[At(row, column)] = value;
        }

        /// <summary>The matrix of the numbers as they are.</summary>
        /// <returns>The matrix.</returns>
        public Matrix3d ToMatrix3d() => new(_data);

        private static int At(int row, int column) =>
            (uint)row > 3 ? throw new ArgumentOutOfRangeException(nameof(row))
            : (uint)column > 3 ? throw new ArgumentOutOfRangeException(nameof(column))
            : (row * 4) + column;
    }

    /// <summary>
    /// AutoCAD's <c>Matrix2dInfo</c>. <see cref="Matrix2d.IsConformal"/> takes it by value and so never fills it: what a tool
    /// reads here is nought, in AutoCAD as here.
    /// </summary>
    public struct Matrix2dInfo
    {
        /// <summary>Gets the angle, nought.</summary>
        public double Angle { get; }

        /// <summary>Gets whether it reflects, false.</summary>
        public bool IsMirror { get; }

        /// <summary>Gets the scale, nought.</summary>
        public double Scale { get; }

        /// <summary>Gets the line of the reflection, the zero vector.</summary>
        public Vector2d Reflex { get; }

        /// <summary>Whether two hold the same, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(Matrix2dInfo a, Matrix2dInfo b) => a.IsEqualTo(b);

        /// <summary>Whether two hold something else.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(Matrix2dInfo a, Matrix2dInfo b) => !a.IsEqualTo(b);

        /// <summary>Whether another holds the same.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(Matrix2dInfo a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether another holds the same.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(Matrix2dInfo a, Tolerance tolerance) =>
            IsMirror == a.IsMirror
            && Math.Abs(Angle - a.Angle) <= tolerance.EqualVector
            && Math.Abs(Scale - a.Scale) <= tolerance.EqualVector
            && Reflex.IsEqualTo(a.Reflex, tolerance);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Matrix2dInfo other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Angle, IsMirror, Scale, Reflex);

        /// <summary>Writes "(Scale=0,Angle=0,IsMirror=False,Reflex=(0,0))".</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null);

        /// <summary>Writes it with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) =>
            "(Scale="
            + NumberText.Of(Scale, null, provider)
            + ",Angle="
            + NumberText.Of(Angle, null, provider)
            + ",IsMirror="
            + IsMirror
            + ",Reflex="
            + Reflex.ToString(provider)
            + ")";
    }
}
