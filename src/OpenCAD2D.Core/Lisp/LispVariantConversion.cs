using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// How a variant changes type, and how a number is written as the text of a variant: what <c>vlax-variant-change-type</c>
    /// and <c>vlax-make-variant</c> with a type do, and what <c>vlax-safearray-fill</c> does to each item. A value here is the
    /// CLR value a variant or a safearray keeps: an int, a double, a string, a bool, or null for an empty one.
    /// </summary>
    internal static class LispVariantConversion
    {
        private const int Empty = 0;
        private const int Null = 1;
        private const int Short = 2;
        private const int Long = 3;
        private const int Single = 4;
        private const int Double = 5;
        private const int String = 8;
        private const int Object = 9;
        private const int Boolean = 11;

        /// <summary>
        /// Writes a double as OLE <c>VarBstrFromR8</c> writes a variant (AutoCAD 2021): up to 15 significant digits, fixed-point
        /// when the integer part fits in 15 digits or the decimal representation needs at most 15 fractional digits (so
        /// <c>0.00001</c> and <c>1e-15</c> stay decimal, while <c>1.5e-15</c>, <c>1e-16</c> and <c>1e15</c> use <c>E</c>).
        /// </summary>
        /// <param name="value">The number.</param>
        /// <returns>The text.</returns>
        internal static string NumberText(double value) =>
            value == 0.0 ? "0"
            : double.IsNaN(value) || double.IsInfinity(value) ? value.ToString("G15", CultureInfo.InvariantCulture)
            : FormatFloat(Math.Abs(value).ToString("E14", CultureInfo.InvariantCulture), value < 0.0, 15);

        /// <summary>
        /// Writes a single as OLE <c>VarBstrFromR4</c> writes a variant (AutoCAD 2021): up to 7 significant digits, fixed-point
        /// up to 7 integer or fractional digits (so <c>1e-7</c> is <c>0.0000001</c>, while <c>1.5e-7</c>, <c>1e-8</c> and
        /// <c>1e7</c> use <c>E</c>).
        /// </summary>
        /// <param name="value">The number.</param>
        /// <returns>The text.</returns>
        internal static string NumberText(float value) =>
            value == 0.0f ? "0"
            : float.IsNaN(value) || float.IsInfinity(value) ? value.ToString("G7", CultureInfo.InvariantCulture)
            : FormatFloat(Math.Abs(value).ToString("E6", CultureInfo.InvariantCulture), value < 0.0f, 7);

        private static string FormatFloat(string scientific, bool negative, int precision)
        {
            int mark = scientific.IndexOf('E');
            string digits = scientific.Substring(0, mark).Replace(".", "").TrimEnd('0');
            int exponent = int.Parse(
                scientific.Substring(mark + 1),
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture
            );
            string sign = negative ? "-" : "";

            if (exponent >= 0 && exponent < precision)
            {
                if (exponent + 1 >= digits.Length)
                {
                    return sign + digits + new string('0', exponent + 1 - digits.Length);
                }

                return sign + digits.Substring(0, exponent + 1) + "." + digits.Substring(exponent + 1);
            }

            if (exponent < 0 && -exponent + digits.Length - 1 <= precision)
            {
                return sign + "0." + new string('0', -exponent - 1) + digits;
            }

            string mantissa = digits.Length == 1 ? digits : digits[0] + "." + digits.Substring(1);
            string expSign = exponent < 0 ? "-" : "+";
            return sign + mantissa + "E" + expSign + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Makes a variant of a scalar type from a value that is already of that type.</summary>
        /// <param name="type">The VARTYPE: 0, 1, 2, 3, 4, 5, 8, 9 or 11.</param>
        /// <param name="value">An int for 2 and 3, a double for 4 and 5, a string, a bool, a <see cref="LispVlaObject"/>; null for 0 and 1.</param>
        /// <returns>The variant.</returns>
        internal static LispVariant Scalar(int type, object value)
        {
            switch (type)
            {
                case Short:
                case Long:
                    return new LispVariant(type, value, ((int)value).ToString(CultureInfo.InvariantCulture));
                case Single:
                    return new LispVariant(type, value, NumberText((float)(double)value));
                case Double:
                    return new LispVariant(type, value, NumberText((double)value));
                case String:
                    return new LispVariant(type, value, (string)value);
                case Boolean:
                    return new LispVariant(type, value, (bool)value ? "-1" : "0");
                case Null:
                case Object:
                    return new LispVariant(type, value, "...");
                default:
                    return new LispVariant(type, null, "");
            }
        }

        /// <summary>
        /// Changes a variant to another type as <c>vlax-variant-change-type</c> does (AutoCAD 2021, a3): a real goes to an
        /// integer type rounded half to even (1.5 gives 2, 2.5 gives 2, 3.5 gives 4), a string is parsed, a number becomes its
        /// text, a non-zero number becomes true (-1). An array or an object only keeps its own type.
        /// </summary>
        /// <param name="variant">The variant.</param>
        /// <param name="type">The VARTYPE to go to: 2, 3, 4, 5, 8 or 11.</param>
        /// <param name="result">The variant of the new type.</param>
        /// <returns>False when the value does not go into the type: a string that is no number, an integer out of range, an
        /// array to a scalar, a type that is not one of the six.</returns>
        internal static bool TryChangeType(LispVariant variant, int type, out LispVariant result)
        {
            result = null;

            if (variant.Type == type)
            {
                result = variant.Copy();
                return true;
            }

            if (variant.Type == Null || variant.Value is LispSafeArray || variant.Type >= 8192)
            {
                return false;
            }

            if (type == Empty || type == Null)
            {
                result = Scalar(type, null);
                return true;
            }

            if (variant.Value is LispVlaObject)
            {
                return false;
            }

            if (variant.Type == Single && type == String)
            {
                result = Scalar(String, NumberText((float)(double)variant.Value));
                return true;
            }

            if (!TryConvert(variant.Value, type, out object converted))
            {
                return false;
            }

            result = Scalar(type, converted);
            return true;
        }

        /// <summary>
        /// Converts a scalar value to the CLR value a scalar type keeps: an int for 2 and 3 (2 within the range of a 16-bit
        /// integer, ours), a double for 4 (as a single) and 5, a string for 8, a bool for 11.
        /// </summary>
        /// <param name="value">An int, a double, a string, a bool, or null for an empty variant.</param>
        /// <param name="type">The VARTYPE: 2, 3, 4, 5, 8 or 11.</param>
        /// <param name="result">The converted value.</param>
        /// <returns>False when it does not go.</returns>
        internal static bool TryConvert(object value, int type, out object result)
        {
            result = null;

            if (type == String)
            {
                result = TextOf(value);
                return result != null;
            }

            if (value is string rawText && TryVbRadix(rawText, out uint bits))
            {
                switch (type)
                {
                    case Short:
                        if (bits > ushort.MaxValue)
                        {
                            return false;
                        }

                        result = (int)unchecked((short)bits);
                        return true;
                    case Long:
                        result = unchecked((int)bits);
                        return true;
                    case Single:
                        result = (double)(float)unchecked((int)bits);
                        return true;
                    case Double:
                        result = (double)unchecked((int)bits);
                        return true;
                    case Boolean:
                        result = bits != 0;
                        return true;
                    default:
                        return false;
                }
            }

            if (type == Boolean)
            {
                if (value is string text && TryBoolean(text, out bool word))
                {
                    result = word;
                    return true;
                }

                if (!TryNumber(value, out double flag))
                {
                    return false;
                }

                result = flag != 0.0;
                return true;
            }

            if (!TryNumber(value, out double number))
            {
                return false;
            }

            switch (type)
            {
                case Short:
                case Long:
                    double whole = Math.Round(number, MidpointRounding.ToEven);
                    double low = type == Short ? short.MinValue : int.MinValue;
                    double high = type == Short ? short.MaxValue : int.MaxValue;

                    if (double.IsNaN(whole) || whole < low || whole > high)
                    {
                        return false;
                    }

                    result = (int)whole;
                    return true;
                case Single:
                    double narrow = (float)number;

                    if (double.IsInfinity(narrow))
                    {
                        return false;
                    }

                    result = narrow;
                    return true;
                case Double:
                    result = number;
                    return true;
                default:
                    return false;
            }
        }

        private static string TextOf(object value)
        {
            switch (value)
            {
                case null:
                    return "";
                case int i:
                    return i.ToString(CultureInfo.InvariantCulture);
                case double d:
                    return NumberText(d);
                case string s:
                    return s;
                case bool b:
                    return b ? "-1" : "0";
                default:
                    return null;
            }
        }

        private static bool TryBoolean(string text, out bool value)
        {
            if (
                string.Equals(text, "True", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "#TRUE#", StringComparison.OrdinalIgnoreCase)
            )
            {
                value = true;
                return true;
            }

            if (
                string.Equals(text, "False", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "#FALSE#", StringComparison.OrdinalIgnoreCase)
            )
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        private static bool TryNumber(object value, out double number)
        {
            switch (value)
            {
                case null:
                    number = 0.0;
                    return true;
                case int i:
                    number = i;
                    return true;
                case double d:
                    number = d;
                    return true;
                case bool b:
                    number = b ? -1.0 : 0.0;
                    return true;
                case string s:
                    return TryParseDecimal(s, out number);
                default:
                    number = 0.0;
                    return false;
            }
        }

        private static bool TryParseDecimal(string text, out double number)
        {
            string cleaned = StripGroupCommas(text);

            if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            {
                return !double.IsNaN(number) && !double.IsInfinity(number);
            }

            if (
                (cleaned.IndexOf('d') >= 0 || cleaned.IndexOf('D') >= 0)
                && cleaned.IndexOf('e') < 0
                && cleaned.IndexOf('E') < 0
            )
            {
                string withE = cleaned.Replace('d', 'E').Replace('D', 'E');

                if (double.TryParse(withE, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                {
                    return !double.IsNaN(number) && !double.IsInfinity(number);
                }
            }

            return false;
        }

        /// <summary>
        /// Drops commas following a digit, another comma or a decimal point that follows a digit, up to the exponent letter
        /// (AutoCAD 2021: <c>"1.,5"</c> is 1.5, <c>"1,e2"</c> is 100, <c>"1e1,0"</c> is refused, and so is a leading comma such
        /// as <c>",5"</c>).
        /// </summary>
        private static string StripGroupCommas(string text)
        {
            if (text.IndexOf(',') < 0)
            {
                return text;
            }

            var builder = new StringBuilder(text.Length);
            bool afterDigit = false;
            bool exponent = false;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];

                if (ch == ',' && afterDigit && !exponent)
                {
                    continue;
                }

                builder.Append(ch);
                exponent |= ch == 'e' || ch == 'E' || ch == 'd' || ch == 'D';
                afterDigit = (ch >= '0' && ch <= '9') || (ch == '.' && afterDigit);
            }

            return builder.ToString();
        }

        private static bool TryVbRadix(string text, out uint raw)
        {
            raw = 0;
            string s = text.Trim();

            if (s.Length < 3 || s[0] != '&')
            {
                return false;
            }

            int radix;

            if (s[1] == 'H' || s[1] == 'h')
            {
                radix = 16;
            }
            else if (s[1] == 'O' || s[1] == 'o')
            {
                radix = 8;
            }
            else
            {
                return false;
            }

            ulong value = 0;

            for (int i = 2; i < s.Length; i++)
            {
                char ch = s[i];
                int digit =
                    ch >= '0' && ch <= '9' ? ch - '0'
                    : ch >= 'A' && ch <= 'F' ? ch - 'A' + 10
                    : ch >= 'a' && ch <= 'f' ? ch - 'a' + 10
                    : -1;

                if (digit < 0 || digit >= radix)
                {
                    return false;
                }

                value = value * (ulong)radix + (ulong)digit;

                if (value > uint.MaxValue)
                {
                    return false;
                }
            }

            raw = (uint)value;
            return true;
        }

        /// <summary>
        /// <c>equal</c> of two variants: the same type and an equal value, and for an array the same elements, always exact
        /// (AutoCAD 2021 ignores <c>equal</c>'s fuzz argument on variants and safearrays).
        /// </summary>
        /// <param name="x">One variant.</param>
        /// <param name="y">The other.</param>
        /// <returns>True when they are equal.</returns>
        internal static bool Equal(LispVariant x, LispVariant y) => Equal(x, y, null);

        private static bool Equal(LispVariant x, LispVariant y, HashSet<ArrayPair> seen) =>
            x.Type == y.Type && ItemsEqual(x.Value, y.Value, seen);

        /// <summary><c>equal</c> of two safearrays: the same element type, bounds and elements (exact, ignoring fuzz).</summary>
        /// <param name="x">One array.</param>
        /// <param name="y">The other.</param>
        /// <returns>True when they are equal.</returns>
        internal static bool Equal(LispSafeArray x, LispSafeArray y) => Equal(x, y, null);

        private static bool Equal(LispSafeArray x, LispSafeArray y, HashSet<ArrayPair> seen)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x.ElementType != y.ElementType || x.Rank != y.Rank || x.Items.Length != y.Items.Length)
            {
                return false;
            }

            for (int d = 0; d < x.Rank; d++)
            {
                if (x.Lower[d] != y.Lower[d] || x.Upper[d] != y.Upper[d])
                {
                    return false;
                }
            }

            LispPrinter.CheckStack();

            if (seen == null && x.ElementType == 12)
            {
                seen = new HashSet<ArrayPair>();
            }

            if (seen != null && !seen.Add(new ArrayPair(x, y)))
            {
                return true;
            }

            for (int i = 0; i < x.Items.Length; i++)
            {
                if (!ItemsEqual(x.Items[i], y.Items[i], seen))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ItemsEqual(object x, object y, HashSet<ArrayPair> seen)
        {
            if (x == null || y == null)
            {
                return x == null && y == null;
            }

            if (x is bool p)
            {
                return y is bool q && p == q;
            }

            if (x is LispVariant vx && y is LispVariant vy)
            {
                LispPrinter.CheckStack();
                return Equal(vx, vy, seen);
            }

            if (x is LispSafeArray sx && y is LispSafeArray sy)
            {
                return Equal(sx, sy, seen);
            }

            return LispInterpreter.Equal(x, y, 0.0);
        }

        private readonly struct ArrayPair : IEquatable<ArrayPair>
        {
            private readonly LispSafeArray _left;
            private readonly LispSafeArray _right;

            internal ArrayPair(LispSafeArray left, LispSafeArray right)
            {
                _left = left;
                _right = right;
            }

            public bool Equals(ArrayPair other) =>
                ReferenceEquals(_left, other._left) && ReferenceEquals(_right, other._right);

            public override bool Equals(object obj) => obj is ArrayPair other && Equals(other);

            public override int GetHashCode() =>
                unchecked(RuntimeHelpers.GetHashCode(_left) * 397 ^ RuntimeHelpers.GetHashCode(_right));
        }
    }
}
