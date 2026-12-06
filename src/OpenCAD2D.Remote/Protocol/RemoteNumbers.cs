using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The doubles of a message, written and read so that the double that goes in is the double that comes out on either runtime.
    /// .NET Framework's own parser is not correctly rounded (508 of 1 000 000 coordinates written by .NET 8 read a unit in the last
    /// place off) and its <c>"R"</c> text does not always read back (48 of 1 000 000 read wrong on .NET 8), so on the Framework the
    /// number is read here, by integers, and written in the first of 15, 16 and 17 digits that this reader reads back to it. On
    /// .NET Core the runtime's own parser and <c>"R"</c> are exact, and are used. The reading here is exact over the whole range of
    /// a double, the subnormals down to 5E-324 included (a number under 1E-330 is 0); only a number too large for a double, past
    /// about 1.8E308, is left to the runtime's parser.
    /// </summary>
    internal static class RemoteNumbers
    {
        private static readonly bool IsFramework = RuntimeInformation.FrameworkDescription.StartsWith(
            ".NET Framework",
            StringComparison.Ordinal
        );

        /// <summary>The most significant digits kept to read a number; a double's own decimal expansion is 767 at the most.</summary>
        private const int MostDigits = 800;

        private static readonly double[] PowersOfTen =
        {
            1E0,
            1E1,
            1E2,
            1E3,
            1E4,
            1E5,
            1E6,
            1E7,
            1E8,
            1E9,
            1E10,
            1E11,
            1E12,
            1E13,
            1E14,
            1E15,
            1E16,
            1E17,
            1E18,
            1E19,
            1E20,
            1E21,
            1E22,
        };

        /// <summary>Writes a finite double as a text that reads back to that very double, here and on the other runtime.</summary>
        /// <param name="value">The number.</param>
        /// <returns>The text.</returns>
        public static string Write(double value)
        {
            if (!IsFramework)
            {
                return value.ToString("R", CultureInfo.InvariantCulture);
            }

            string text = value.ToString("G15", CultureInfo.InvariantCulture);

            if (TryReadExact(text, out double back) && back == value)
            {
                return text;
            }

            text = value.ToString("G16", CultureInfo.InvariantCulture);

            if (TryReadExact(text, out back) && back == value)
            {
                return text;
            }

            return value.ToString("G17", CultureInfo.InvariantCulture);
        }

        /// <summary>Reads a number a message holds: as the double nearest the text, on either runtime.</summary>
        /// <param name="text">The text.</param>
        /// <param name="value">The number.</param>
        /// <returns>Whether the text is a number.</returns>
        public static bool TryRead(string text, out double value)
        {
            if (IsFramework && TryReadExact(text, out value))
            {
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }

            if (
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value)
            )
            {
                return true;
            }

            value = 0.0;
            return false;
        }

        /// <summary>
        /// Reads a plain decimal, <c>-12.5e-3</c>, as the double nearest it, a tie going to the even one, by integers. False for any
        /// other text, and for a number too large to be a double, which the runtime's parser is left to read.
        /// </summary>
        internal static bool TryReadExact(string text, out double value)
        {
            value = 0.0;
            int at = 0;
            bool negative = false;

            if (at < text.Length && (text[at] == '-' || text[at] == '+'))
            {
                negative = text[at] == '-';
                at++;
            }

            var digits = new StringBuilder();
            int fraction = 0;

            while (at < text.Length && text[at] >= '0' && text[at] <= '9')
            {
                digits.Append(text[at++]);
            }

            if (at < text.Length && text[at] == '.')
            {
                at++;

                while (at < text.Length && text[at] >= '0' && text[at] <= '9')
                {
                    digits.Append(text[at++]);
                    fraction++;
                }
            }

            if (digits.Length == 0)
            {
                return false;
            }

            long exponent = 0;

            if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
            {
                at++;
                bool minus = false;

                if (at < text.Length && (text[at] == '-' || text[at] == '+'))
                {
                    minus = text[at] == '-';
                    at++;
                }

                int start = at;

                while (at < text.Length && text[at] >= '0' && text[at] <= '9' && at - start < 6)
                {
                    exponent = exponent * 10 + (text[at++] - '0');
                }

                if (at == start)
                {
                    return false;
                }

                exponent = minus ? -exponent : exponent;
            }

            if (at != text.Length)
            {
                return false;
            }

            string significant = digits.ToString().TrimStart('0');

            if (significant.Length == 0)
            {
                value = negative ? -0.0 : 0.0;
                return true;
            }

            long power = exponent - fraction;

            // Trailing zeros are only a power of ten. What is past 800 digits cannot change the rounding but by being there: a
            // double's own decimal expansion is 767 digits at the most, so no halfway point is longer, and the rest is kept as one
            // last digit 1, which stands for "more than that, and less than one more".
            string trimmed = significant.TrimEnd('0');
            power += significant.Length - trimmed.Length;
            significant = trimmed;

            if (significant.Length > MostDigits)
            {
                power += significant.Length - MostDigits - 1;
                significant = significant.Substring(0, MostDigits) + "1";
            }
            double result;

            if (significant.Length <= 15 && Math.Abs(power) <= 22)
            {
                // At most 15 digits and a power of ten within 1E22: both are doubles exactly, and one multiplication or division
                // of two exact doubles is correctly rounded.
                double whole = long.Parse(significant, CultureInfo.InvariantCulture);
                result = power < 0 ? whole / PowersOfTen[-power] : whole * PowersOfTen[power];
            }
            else if (significant.Length + power > 310)
            {
                // Past the largest double, 1.8E308: left to the runtime, which says what it says of a number that is too large.
                return false;
            }
            else if (significant.Length + power < -330)
            {
                // Under 1E-330, far under 2.5E-324, the half way to the smallest subnormal: nought is the nearest double.
                value = negative ? -0.0 : 0.0;
                return true;
            }
            else if (!Nearest(BigInteger.Parse(significant, CultureInfo.InvariantCulture), (int)power, out result))
            {
                return false;
            }

            value = negative ? -result : result;
            return true;
        }

        /// <summary>The double nearest digits times 10 to the power, a tie going to the even one, a subnormal one included; false where it is too large for a double.</summary>
        private static bool Nearest(BigInteger digits, int power, out double result)
        {
            result = 0.0;
            BigInteger numerator = digits;
            BigInteger denominator = BigInteger.One;

            if (power >= 0)
            {
                numerator *= BigInteger.Pow(10, power);
            }
            else
            {
                denominator = BigInteger.Pow(10, -power);
            }

            // A shift that gives a quotient of 55 or 56 bits: two or three more than a double holds.
            int shift = 55 - (BitLength(numerator) - BitLength(denominator));
            BigInteger scaled = shift >= 0 ? numerator << shift : numerator;
            BigInteger divisor = shift >= 0 ? denominator : denominator << -shift;
            BigInteger quotient = BigInteger.DivRem(scaled, divisor, out BigInteger remainder);
            int extra = BitLength(quotient) - 53;
            int exponent = extra - shift;

            // A value under 2^-1022 has fewer than 53 bits: the quotient is cut at 2^-1074, the unit of the smallest subnormal.
            if (exponent < -1074)
            {
                extra += -1074 - exponent;
                exponent = -1074;
            }

            BigInteger mantissa = quotient >> extra;
            BigInteger low = quotient - (mantissa << extra);
            BigInteger half = BigInteger.One << (extra - 1);
            int order = low.CompareTo(half);

            if (order > 0 || (order == 0 && (!remainder.IsZero || !mantissa.IsEven)))
            {
                mantissa += 1;
            }

            // The value is mantissa times 2 to the exponent; a mantissa that carried over to 2^53 is 2^52 a power higher.
            if (mantissa == BigInteger.One << 53)
            {
                mantissa >>= 1;
                exponent++;
            }

            if (mantissa < BigInteger.One << 52)
            {
                // A subnormal: the mantissa is the bits (one that rounded up to 2^52 is the smallest normal, whose bits it is as well).
                result = BitConverter.Int64BitsToDouble((long)mantissa);
                return true;
            }

            long field = exponent + 52 + 1023;

            if (field < 1 || field > 2046)
            {
                return false;
            }

            long fractionBits = (long)(mantissa - (BigInteger.One << 52));
            result = BitConverter.Int64BitsToDouble((field << 52) | fractionBits);
            return true;
        }

        private static int BitLength(BigInteger value)
        {
            byte[] bytes = value.ToByteArray();
            int top = bytes.Length - 1;
            int length = top * 8;

            for (byte b = bytes[top]; b != 0; b >>= 1)
            {
                length++;
            }

            return length;
        }
    }
}
