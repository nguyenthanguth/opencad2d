using System;
using System.Globalization;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A group code and a value, as AutoCAD's <c>TypedValue</c>, which XData, filters and result buffers are made of. The
    /// code keeps its low 16 bits; <c>(70, 5)</c> is written "(70,5)".
    /// </summary>
    public readonly struct TypedValue
    {
        private readonly short _code;

        /// <summary>Makes a code with no value.</summary>
        /// <param name="typeCode">The code.</param>
        public TypedValue(int typeCode)
            : this(typeCode, null) { }

        /// <summary>Makes a code with a value.</summary>
        /// <param name="typeCode">The code.</param>
        /// <param name="value">The value, kept as it is.</param>
        public TypedValue(int typeCode, object value)
        {
            _code = unchecked((short)typeCode);
            Value = value;
        }

        /// <summary>Gets the code.</summary>
        public short TypeCode => _code;

        /// <summary>Gets the value; null for none.</summary>
        public object Value { get; }

        /// <summary>Gets whether two have the same code and equal values.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they have.</returns>
        public static bool operator ==(TypedValue a, TypedValue b) => a.Equals(b);

        /// <summary>Gets whether two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they do.</returns>
        public static bool operator !=(TypedValue a, TypedValue b) => !a.Equals(b);

        /// <inheritdoc/>
        public override bool Equals(object obj) =>
            obj is TypedValue other && other._code == _code && Equals(other.Value, Value);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(_code, Value);

        /// <inheritdoc/>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>Writes the code and the value in brackets, a double to 15 digits.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider)
        {
            string value = Value switch
            {
                double real => real.ToString("G15", provider),
                IFormattable other => other.ToString(null, provider),
                _ => Value?.ToString(),
            };
            return "(" + _code.ToString(provider) + "," + value + ")";
        }
    }
}
