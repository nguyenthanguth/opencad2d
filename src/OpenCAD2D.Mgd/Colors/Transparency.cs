using System;
using System.Globalization;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Colors
{
    /// <summary>
    /// A transparency, as AutoCAD's <c>Transparency</c>: the layer's, the block reference's, or an alpha of its own from 0,
    /// clear, to 255, solid. <c>default</c> is by layer. In words it is its one number: alpha 1 is "(33554433)".
    /// </summary>
    public readonly struct Transparency
    {
        // The method in the high byte, the alpha in the low one.
        private readonly int _value;

        /// <summary>Makes a transparency of a method without an alpha: by layer or by block.</summary>
        /// <param name="method">The method; <see cref="TransparencyMethod.ByAlpha"/> needs the other constructor.</param>
        public Transparency(TransparencyMethod method) =>
            _value =
                method == TransparencyMethod.ByAlpha
                    ? throw new ArgumentOutOfRangeException(nameof(method))
                    : (int)method << 24;

        /// <summary>Makes a transparency of an alpha.</summary>
        /// <param name="alpha">0 clear to 255 solid.</param>
        public Transparency(byte alpha) => _value = ((int)TransparencyMethod.ByAlpha << 24) | alpha;

        /// <summary>Gets the alpha; eInvalidKey unless the transparency is by alpha.</summary>
        public byte Alpha => IsByAlpha ? (byte)_value : throw new Exception(ErrorStatus.InvalidKey);

        /// <summary>Gets whether the transparency is an alpha of its own.</summary>
        public bool IsByAlpha => Is(TransparencyMethod.ByAlpha);

        /// <summary>Gets whether the transparency is the block reference's.</summary>
        public bool IsByBlock => Is(TransparencyMethod.ByBlock);

        /// <summary>Gets whether the transparency is the layer's.</summary>
        public bool IsByLayer => Is(TransparencyMethod.ByLayer);

        /// <summary>Gets whether the alpha is 0; eInvalidKey unless the transparency is by alpha.</summary>
        public bool IsClear => Alpha == 0;

        /// <summary>Gets whether the alpha is 255; eInvalidKey unless the transparency is by alpha.</summary>
        public bool IsSolid => Alpha == 255;

        /// <summary>Gets whether the transparency is not a valid one.</summary>
        public bool IsInvalid => Is(TransparencyMethod.ErrorValue);

        /// <summary>Gets whether two transparencies are the same.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they are the same.</returns>
        public static bool operator ==(Transparency a, Transparency b) => a._value == b._value;

        /// <summary>Gets whether two transparencies differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they differ.</returns>
        public static bool operator !=(Transparency a, Transparency b) => a._value != b._value;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Transparency other && other._value == _value;

        /// <inheritdoc/>
        public override int GetHashCode() => _value;

        /// <inheritdoc/>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>Gives the one number in brackets.</summary>
        /// <param name="provider">How the number is written.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => "(" + _value.ToString(provider) + ")";

        private bool Is(TransparencyMethod method) => _value >> 24 == (int)method;
    }
}
