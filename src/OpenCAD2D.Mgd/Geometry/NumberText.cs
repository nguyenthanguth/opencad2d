using System;
using System.Globalization;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// Numbers written as AutoCAD 2021 writes those of its values: the text .NET Framework made, 15 digits where no format
    /// is given, and no minus before what reads as nought. The separator of the numbers is a comma in every culture, so a
    /// German (1.5, 2) is "(1,5,2)".
    /// </summary>
    internal static class NumberText
    {
        internal static string Of(double value, string format, IFormatProvider provider)
        {
            string text = Framework(value, format, provider);
            string minus = NumberFormatInfo.GetInstance(provider).NegativeSign;
            if (!double.IsFinite(value) || !text.StartsWith(minus, StringComparison.Ordinal))
            {
                return text;
            }

            foreach (char c in text)
            {
                if (c is >= '1' and <= '9')
                {
                    return text;
                }

                // Past here stands the exponent.
                if (c is 'E' or 'e')
                {
                    break;
                }
            }

            return char.IsDigit(text, minus.Length) ? text.Substring(minus.Length) : text;
        }

        // .NET Framework rounded to 15 digits first and the format's places then, halves away from nought: 2.675 by "F2"
        // is "2.68" there and "2.67" in .NET 8, which takes the number as it is held.
        private static string Framework(double value, string format, IFormatProvider provider)
        {
            if (string.IsNullOrEmpty(format))
            {
                return value.ToString("G15", provider);
            }

            if (!double.IsFinite(value))
            {
                return value.ToString(format, provider);
            }

            char letter = format[0];
            int places = -1;
            bool standard =
                char.IsAsciiLetter(letter)
                && (
                    format.Length == 1
                    || int.TryParse(format.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out places)
                );
            // 15 digits where they give the number back, else 17; "r" writes the exponent's E large, as "R" does.
            if (standard && letter is 'R' or 'r')
            {
                string short15 = value.ToString("G15", provider);
                return double.Parse(short15, provider) == value ? short15 : value.ToString("G17", provider);
            }

            // .NET Framework gave two places where none are asked; .NET 8 gives three in most cultures.
            if (standard && places < 0 && letter is 'F' or 'f' or 'N' or 'n' or 'P' or 'p')
            {
                format += "2";
            }

            if (standard && letter is 'G' or 'g')
            {
                if (places <= 0 || places == 15)
                {
                    return value.ToString(letter + "15", provider);
                }

                if (places > 15)
                {
                    return value.ToString(letter + "17", provider);
                }

                // Rounded from the 15 digits, then written by the format itself.
                string digits = "E" + (places - 1).ToString(CultureInfo.InvariantCulture);
                return Fifteen(value, "E14", out decimal held)
                    ? double.Parse(held.ToString(digits, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
                        .ToString(format, provider)
                    : value.ToString(format, provider);
            }

            // "E15" and longer show 17 digits, every other format 15.
            string precision = standard && letter is 'E' or 'e' && places > 14 ? "E16" : "E14";
            return Fifteen(value, precision, out decimal number)
                ? number.ToString(format, provider)
                : value.ToString(format, provider);
        }

        // The number of so many digits as a decimal, which rounds halves away from nought. A decimal holds what is under
        // 7.9e28, and nothing under 1e-28: what it cannot take is left to .NET 8.
        private static bool Fifteen(double value, string precision, out decimal number) =>
            decimal.TryParse(
                value.ToString(precision, CultureInfo.InvariantCulture),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out number
            ) && (number != 0m || value == 0.0);

        internal static string Pair(double x, double y, string format, IFormatProvider provider) =>
            "(" + Of(x, format, provider) + "," + Of(y, format, provider) + ")";

        internal static string Triple(double x, double y, double z, string format, IFormatProvider provider) =>
            "(" + Of(x, format, provider) + "," + Of(y, format, provider) + "," + Of(z, format, provider) + ")";
    }
}
