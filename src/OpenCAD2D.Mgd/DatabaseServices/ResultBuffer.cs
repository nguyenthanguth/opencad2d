using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A group code and its value, as AutoCAD's <c>TypedValue</c>: what a selection filter, xdata and an xrecord are made of.
    /// It keeps the value as it is given; a <see cref="ResultBuffer"/> converts it to the type of the code.
    /// </summary>
    public struct TypedValue
    {
        private readonly short _code;
        private readonly object _value;

        /// <summary>Makes a code with no value.</summary>
        /// <param name="typeCode">The group code; only its low 16 bits are kept.</param>
        public TypedValue(int typeCode)
            : this(typeCode, null) { }

        /// <summary>Makes a code with a value.</summary>
        /// <param name="typeCode">The group code; only its low 16 bits are kept.</param>
        /// <param name="value">The value.</param>
        public TypedValue(int typeCode, object value)
        {
            _code = unchecked((short)typeCode);
            _value = value;
        }

        /// <summary>Gets the group code.</summary>
        public short TypeCode => _code;

        /// <summary>Gets the value.</summary>
        public object Value => _value;

        /// <summary>
        /// Whether two have the same code and values of one type that are equal; byte arrays byte by byte. A value that is
        /// null throws <see cref="NullReferenceException"/>, as AutoCAD does.
        /// </summary>
        /// <param name="a">A value.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(TypedValue a, TypedValue b) =>
            a._code == b._code
            && a._value.GetType() == b._value.GetType()
            && (a._value is byte[] bytes ? bytes.SequenceEqual((byte[])b._value) : a._value.Equals(b._value));

        /// <summary>Whether two differ.</summary>
        /// <param name="a">A value.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(TypedValue a, TypedValue b) => !(a == b);

        /// <summary>Whether an object is an equal value.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is TypedValue other && this == other;

        /// <summary>The hash of the code, which equal values share.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => _code;

        /// <summary>The pair as <c>(40,2.5)</c>, in the culture of the thread.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The pair as <c>(40,2.5)</c>.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => Pair(_code, _value, null, provider);

        internal static string Pair(short code, object value, string format, IFormatProvider provider) =>
            "("
            + code.ToString(format, provider)
            + ","
            + (
                value is double number ? NumberText.Of(number, format, provider ?? CultureInfo.CurrentCulture)
                : value is IFormattable formatted ? formatted.ToString(format, provider)
                : value?.ToString()
            )
            + ")";
    }

    /// <summary>
    /// A list of typed values, as AutoCAD's <c>ResultBuffer</c>. Each value is converted to the .NET type of its group code
    /// as it is added: a "12" at code 70 is read back as the short 12, and code 18, which has no type, is
    /// eInvalidResultBuffer. Disposing empties it.
    /// </summary>
    public sealed class ResultBuffer : DisposableWrapper, IEnumerable, IFormattable
    {
        private readonly List<TypedValue> _values = new List<TypedValue>();

        /// <summary>Makes an empty list.</summary>
        public ResultBuffer() { }

        /// <summary>Makes a list of values.</summary>
        /// <param name="values">The values.</param>
        public ResultBuffer(params TypedValue[] values)
        {
            foreach (TypedValue value in values)
            {
                Add(value);
            }
        }

        /// <summary>Adds a value at the end, converted to the type of its code.</summary>
        /// <param name="value">The value.</param>
        public void Add(TypedValue value) =>
            _values.Add(new TypedValue(value.TypeCode, Convert(value.TypeCode, value.Value)));

        // A value read from a drawing, kept as it is: a null id among them, which AutoCAD 2021 reads and refuses from a tool.
        internal void AddRead(TypedValue value) => _values.Add(value);

        /// <summary>Adds a <see cref="TypedValue"/> given as an object; anything else throws as AutoCAD does.</summary>
        /// <param name="value">The value.</param>
        public void Add(object value) =>
            Add(
                value is TypedValue typed
                    ? typed
                    : throw new NullReferenceException("The value added is not a TypedValue.")
            );

        /// <summary>Gets the values in a new array.</summary>
        /// <returns>The values.</returns>
        public TypedValue[] AsArray() => _values.ToArray();

        /// <summary>Gets a walker of the values, which sees what is added as it walks.</summary>
        /// <returns>The walker.</returns>
        public ResultBufferEnumerator GetEnumerator() => new ResultBufferEnumerator(_values);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Whether two lists hold equal values in the same order.</summary>
        /// <param name="a">A list.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they do.</returns>
        public static bool operator ==(ResultBuffer a, ResultBuffer b) => a is null ? b is null : a.Equals((object)b);

        /// <summary>Whether two lists differ.</summary>
        /// <param name="a">A list.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(ResultBuffer a, ResultBuffer b) => !(a == b);

        /// <summary>Whether an object is a list of equal values in the same order.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) =>
            obj is ResultBuffer other
            && _values.Count == other._values.Count
            && _values.Zip(other._values).All(pair => pair.First == pair.Second);

        /// <summary>The hash of how many values there are.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => _values.Count;

        /// <summary>The values as <c>((1,a)(40,2.5))</c>, in the culture of the thread.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null, null);

        /// <summary>The values as <c>((1,a)(40,2.5))</c>.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);

        /// <summary>The values with a format for the numbers, the group codes among them: <c>(40.00,2.50)</c> by "F2".</summary>
        /// <param name="format">The format.</param>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(string format, IFormatProvider provider) =>
            "(" + string.Concat(_values.Select(v => TypedValue.Pair(v.TypeCode, v.Value, format, provider))) + ")";

        /// <summary>Empties the list; values can be added again.</summary>
        /// <param name="A_0">True when <see cref="DisposableWrapper.Dispose()"/> was called.</param>
        protected override void Dispose(bool A_0)
        {
            _values.Clear();
            base.Dispose(A_0);
        }

        // The value as the type of its group code, as AutoCAD 2021 gives it back from a buffer: by the Convert class, with
        // the invariant culture ("1,5" at code 40 is 15). Measured for every code from -6 to 5023.
        private static object Convert(short code, object value)
        {
            IFormatProvider invariant = CultureInfo.InvariantCulture;

            switch (code)
            {
                case -6:
                case -5:
                case -3:
                case 5019:
                    return null;
                case -4:
                case >= 0 and <= 9:
                case >= 100 and <= 102:
                case 105:
                case >= 300 and <= 309:
                case >= 320 and <= 329:
                case >= 410 and <= 419:
                case >= 430 and <= 439:
                case >= 470 and <= 479:
                case >= 999 and <= 1003:
                case 1005:
                case 5005:
                    string text = value is double real
                        ? NumberText.Of(real, null, invariant)
                        : System.Convert.ToString(value, invariant);
                    int end = text.IndexOf('\0');
                    return end < 0 ? text : text.Substring(0, end);
                case -2:
                case -1:
                case >= 330 and <= 369:
                case >= 390 and <= 399:
                case 5006:
                    ObjectId id = value as ObjectId? ?? throw new NullReferenceException("The code takes an ObjectId.");
                    return id.IsNull ? throw new Runtime.Exception(ErrorStatus.NullObjectId) : id;
                case >= 10 and <= 17:
                case >= 110 and <= 112:
                case >= 210 and <= 219:
                case >= 1010 and <= 1013:
                case 5009:
                    return value as Point3d? ?? throw new NullReferenceException("The code takes a Point3d.");
                case 5002:
                    return value as Point2d? ?? throw new NullReferenceException("The code takes a Point2d.");
                case >= 38 and <= 59:
                case >= 140 and <= 149:
                case >= 460 and <= 469:
                case >= 1040 and <= 1042:
                case 5001:
                case 5004:
                case 5008:
                    return System.Convert.ToDouble(value, invariant);
                case >= 60 and <= 79:
                case >= 170 and <= 179:
                case >= 270 and <= 279:
                case >= 370 and <= 389:
                case >= 400 and <= 409:
                case 1070:
                case 5003:
                    return System.Convert.ToInt16(value, invariant);
                case >= 280 and <= 299:
                    return (short)System.Convert.ToByte(value, invariant);
                case >= 90 and <= 99:
                case >= 420 and <= 429:
                case >= 440 and <= 459:
                case 1071:
                case 5010:
                    return System.Convert.ToInt32(value, invariant);
                case >= 160 and <= 169:
                    return System.Convert.ToInt64(value, invariant);
                case >= 310 and <= 319:
                case 1004:
                    byte[] bytes =
                        value == null
                            ? throw new NullReferenceException("The code takes an array of bytes.")
                            : (byte[])value;
                    return bytes.Length == 0
                        ? throw new IndexOutOfRangeException("The array of bytes is empty.")
                        : bytes.Clone();
                case 5007:
                    // A selection set, which AutoCAD's managed buffer cannot carry either.
                    throw new TargetException("A selection set is not put into a ResultBuffer.");
                case 5014:
                case >= 5016 and <= 5018:
                    return -1;
                case 5021:
                    return true;
                default:
                    throw new Runtime.Exception(ErrorStatus.InvalidResultBuffer);
            }
        }
    }

    /// <summary>
    /// Walks the values of a <see cref="ResultBuffer"/>. After the last, <see cref="MoveNext"/> says false once and then
    /// starts again from the first, as AutoCAD's does.
    /// </summary>
    public sealed class ResultBufferEnumerator : IEnumerator
    {
        private readonly List<TypedValue> _values;
        private int _at = -1;

        internal ResultBufferEnumerator(List<TypedValue> values) => _values = values;

        /// <summary>Gets the value stood at.</summary>
        /// <exception cref="InvalidOperationException">Thrown before the first and after the last.</exception>
        public TypedValue Current =>
            _at >= 0 && _at < _values.Count
                ? _values[_at]
                : throw new InvalidOperationException("The walker stands at no value.");

        object IEnumerator.Current => Current;

        /// <summary>Goes to the next value.</summary>
        /// <returns>False where there is none.</returns>
        public bool MoveNext()
        {
            if (_at + 1 < _values.Count)
            {
                _at++;
                return true;
            }

            _at = -1;
            return false;
        }

        /// <summary>Goes back before the first.</summary>
        public void Reset() => _at = -1;
    }
}
