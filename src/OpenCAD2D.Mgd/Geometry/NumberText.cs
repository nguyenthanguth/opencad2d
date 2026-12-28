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
            // .NET 8 writes the sign of infinity; AutoCAD's runtime wrote the word.
            if (double.IsInfinity(value))
            {
                return value > 0.0 ? "Infinity" : "-Infinity";
            }

            if (string.IsNullOrEmpty(format) || format == "G" || format == "G0")
            {
                format = "G15";
            }
            else if (format == "g" || format == "g0")
            {
                format = "g15";
            }

            string text = value.ToString(format, provider);
            string minus = NumberFormatInfo.GetInstance(provider).NegativeSign;
            if (!text.StartsWith(minus, StringComparison.Ordinal))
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

        internal static string Pair(double x, double y, string format, IFormatProvider provider) =>
            "(" + Of(x, format, provider) + "," + Of(y, format, provider) + ")";

        internal static string Triple(double x, double y, double z, string format, IFormatProvider provider) =>
            "(" + Of(x, format, provider) + "," + Of(y, format, provider) + "," + Of(z, format, provider) + ")";
    }
}
