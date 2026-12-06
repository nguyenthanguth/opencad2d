using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenCAD2D
{
    /// <summary>
    /// Lengths and angles written and read as AutoCAD writes and reads them in a drawing's units: LUNITS 1 scientific, 2
    /// decimal, 3 engineering, 4 architectural, 5 fractional, to LUPREC places (a denominator of 2 to the LUPREC in 4 and 5);
    /// AUNITS 0 decimal degrees, 1 degrees, minutes and seconds, 2 grads, 3 radians, 4 surveyor's units, to AUPREC places.
    /// 15.5 is 1.55E+01, 15.50, 1'-3.50", 1'-3 1/2" and 15 1/2; 45 degrees is 45.0000, 45d0'0", 50.0000g, 0.7854r and
    /// N 45d0'0" E, as the examples of -UNITS give them.
    /// </summary>
    public static class CadUnits
    {
        /// <summary>Writes a length in a drawing's units, as AutoCAD's RTOS.</summary>
        /// <param name="value">The length, in drawing units (inches where the units are of feet and inches).</param>
        /// <param name="lunits">LUNITS, 1 to 5; any other as decimal.</param>
        /// <param name="luprec">LUPREC, 0 to 8.</param>
        /// <returns>The text.</returns>
        public static string Length(double value, int lunits, int luprec)
        {
            int places = Math.Max(0, Math.Min(8, luprec));
            double size = Math.Abs(value);
            string text;

            switch (lunits)
            {
                case 1:
                    text = size.ToString(
                        (places == 0 ? "0" : "0." + new string('0', places)) + "E+00",
                        CultureInfo.InvariantCulture
                    );
                    break;
                case 3:
                    double feet3 = Math.Floor(size / 12.0);
                    double inches3 = Math.Round(size - feet3 * 12.0, places, MidpointRounding.AwayFromZero);

                    if (inches3 >= 12.0)
                    {
                        feet3++;
                        inches3 -= 12.0;
                    }

                    text =
                        Whole(feet3)
                        + "'-"
                        + inches3.ToString("F" + Whole(places), CultureInfo.InvariantCulture)
                        + "\"";
                    break;
                case 4:
                {
                    long denominator = 1L << places;
                    double scaled = Math.Round(size * denominator, MidpointRounding.AwayFromZero);

                    if (!(scaled < 9.0E18))
                    {
                        goto case 1;
                    }

                    long sixteenths = (long)scaled;
                    long feet4 = sixteenths / (12L * denominator);
                    long rest = sixteenths - feet4 * 12L * denominator;
                    text = Whole(feet4) + "'-" + Fraction(rest, denominator, true) + "\"";
                    break;
                }
                case 5:
                {
                    long parts = 1L << places;
                    double scaled = Math.Round(size * parts, MidpointRounding.AwayFromZero);

                    if (!(scaled < 9.0E18))
                    {
                        goto case 1;
                    }

                    text = Fraction((long)scaled, parts, false);
                    break;
                }
                default:
                    text = size.ToString("F" + Whole(places), CultureInfo.InvariantCulture);
                    break;
            }

            return value < 0.0 && Regex.IsMatch(text, "[1-9]") ? "-" + text : text;
        }

        /// <summary>Writes an angle in a drawing's units, as AutoCAD's ANGTOS: measured from east, counter-clockwise.</summary>
        /// <param name="radians">The angle, in radians.</param>
        /// <param name="aunits">AUNITS, 0 to 4; any other as decimal degrees.</param>
        /// <param name="auprec">AUPREC, 0 to 8.</param>
        /// <returns>The text.</returns>
        public static string Angle(double radians, int aunits, int auprec)
        {
            int places = Math.Max(0, Math.Min(8, auprec));
            double degrees = radians * 180.0 / Math.PI;

            switch (aunits)
            {
                case 1:
                    return (degrees < 0.0 ? "-" : string.Empty) + Sexagesimal(Math.Abs(degrees), places);
                case 2:
                    return (radians * 200.0 / Math.PI).ToString("F" + Whole(places), CultureInfo.InvariantCulture)
                        + "g";
                case 3:
                    return radians.ToString("F" + Whole(places), CultureInfo.InvariantCulture) + "r";
                case 4:
                {
                    double turned = degrees % 360.0;
                    turned = turned < 0.0 ? turned + 360.0 : turned;
                    int decimals = places > 4 ? places - 4 : 0;
                    double unit =
                        places == 0 ? 1.0
                        : places <= 2 ? 1.0 / 60.0
                        : 1.0 / (3600.0 * Math.Pow(10.0, decimals));
                    turned = Math.Round(turned / unit) * unit % 360.0;

                    if (Math.Abs(turned) < 0.5 * unit || Math.Abs(turned - 360.0) < 0.5 * unit)
                    {
                        return "E";
                    }

                    if (Math.Abs(turned - 90.0) < 0.5 * unit)
                    {
                        return "N";
                    }

                    if (Math.Abs(turned - 180.0) < 0.5 * unit)
                    {
                        return "W";
                    }

                    if (Math.Abs(turned - 270.0) < 0.5 * unit)
                    {
                        return "S";
                    }

                    SurveyorBearing(turned, out string ns, out string ew, out double bearing);
                    return ns + " " + Sexagesimal(bearing, places) + " " + ew;
                }
                default:
                    return degrees.ToString("F" + Whole(places), CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Wraps an angle in radians into <c>[0, 2*pi)</c>, avoiding negative drift on huge magnitudes.</summary>
        internal static double NormalizeAngle(double radians)
        {
            double turn = 2.0 * Math.PI;
            double value = radians % turn;

            if (value < 0.0)
            {
                value += turn;
            }

            return value >= turn ? 0.0 : value + 0.0;
        }

        /// <summary>Splits an east-based degree angle in <c>[0, 360)</c> into surveyor quadrant labels and bearing degrees from north/south.</summary>
        internal static void SurveyorBearing(double turned, out string ns, out string ew, out double bearing)
        {
            ns = turned < 180.0 ? "N" : "S";
            ew = turned < 90.0 || turned > 270.0 ? "E" : "W";
            bearing = ns == "N" ? Math.Abs(90.0 - turned) : Math.Abs(270.0 - turned);
        }

        /// <summary>
        /// Reads a length typed in a drawing's units: a number as ever, and in engineering and architectural units feet and
        /// inches as AutoCAD reads them, 1'3", 1'-3-1/2" or 3-1/2"; in architectural and fractional units a fraction, 15-1/2.
        /// </summary>
        /// <param name="text">The text typed.</param>
        /// <param name="lunits">LUNITS.</param>
        /// <param name="value">The length, in drawing units.</param>
        /// <returns>Whether it read.</returns>
        public static bool TryLength(string text, int lunits, out double value)
        {
            string typed = (text ?? string.Empty).Trim();

            if (
                double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value)
            )
            {
                return true;
            }

            value = 0.0;

            if (lunits == 3 || lunits == 4)
            {
                Match feet = Regex.Match(
                    typed,
                    "^(?<sign>-?)(?:(?<feet>(?:\\d+(?:\\.\\d*)?|\\.\\d+))'(?<dash>-)?)?(?:(?<inches>[0-9./ -]+)\"?)?$"
                );

                if (feet.Success)
                {
                    bool hasFeet = feet.Groups["feet"].Success;
                    string inchText = feet.Groups["inches"].Success ? feet.Groups["inches"].Value.Trim() : string.Empty;
                    bool hasInches = inchText.Length > 0;
                    bool danglingDash = feet.Groups["dash"].Success && !hasInches;

                    if (!danglingDash && (hasFeet || (hasInches && typed.EndsWith("\"", StringComparison.Ordinal))))
                    {
                        double inches = 0.0;

                        if (hasInches && !TryFraction(inchText, out inches))
                        {
                            return false;
                        }

                        double whole = hasFeet ? Digits(feet.Groups["feet"].Value) : 0.0;
                        value = (whole * 12.0 + inches) * (feet.Groups["sign"].Value == "-" ? -1.0 : 1.0);

                        if (double.IsInfinity(value))
                        {
                            value = 0.0;
                            return false;
                        }

                        return true;
                    }
                }
            }

            bool negative = typed.StartsWith("-", StringComparison.Ordinal);
            string body = negative ? typed.Substring(1) : typed;

            if ((lunits == 4 || lunits == 5) && TryFraction(body, out double fraction))
            {
                value = negative ? -fraction : fraction;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Reads an angle typed in a drawing's units, as AutoCAD reads one: a number in the units of AUNITS (degrees, grads or
        /// radians), or with its own mark, 45d30'15", 50g, 0.7854r, or a bearing, N 45d E.
        /// </summary>
        /// <param name="text">The text typed.</param>
        /// <param name="aunits">AUNITS.</param>
        /// <param name="radians">The angle, in radians, measured from east, counter-clockwise.</param>
        /// <returns>Whether it read.</returns>
        public static bool TryAngle(string text, int aunits, out double radians)
        {
            string typed = (text ?? string.Empty).Trim();
            radians = 0.0;

            if (
                double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                && !double.IsNaN(number)
                && !double.IsInfinity(number)
            )
            {
                radians =
                    aunits == 2 ? number * Math.PI / 200.0
                    : aunits == 3 ? number
                    : number * Math.PI / 180.0;

                if (double.IsNaN(radians) || double.IsInfinity(radians))
                {
                    radians = 0.0;
                    return false;
                }

                return true;
            }

            if (
                typed.Length > 1
                && (
                    typed.EndsWith("g", StringComparison.OrdinalIgnoreCase)
                    || typed.EndsWith("r", StringComparison.OrdinalIgnoreCase)
                )
                && double.TryParse(
                    typed.Substring(0, typed.Length - 1),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out number
                )
                && !double.IsNaN(number)
                && !double.IsInfinity(number)
            )
            {
                radians = char.ToLowerInvariant(typed[typed.Length - 1]) == 'g' ? number * Math.PI / 200.0 : number;

                if (double.IsNaN(radians) || double.IsInfinity(radians))
                {
                    radians = 0.0;
                    return false;
                }

                return true;
            }

            Match bearing = Regex.Match(typed, "^(?<ns>[NnSs])\\s*(?<angle>[^EeWw]*?)\\s*(?<ew>[EeWw])$");

            if (
                bearing.Success
                && TryDegrees(bearing.Groups["angle"].Value, out double off)
                && off >= -90.0
                && off <= 90.0
            )
            {
                bool north = char.ToUpperInvariant(bearing.Groups["ns"].Value[0]) == 'N';
                bool east = char.ToUpperInvariant(bearing.Groups["ew"].Value[0]) == 'E';
                double degrees = north ? (east ? 90.0 - off : 90.0 + off) : (east ? 270.0 + off : 270.0 - off);
                radians = degrees * Math.PI / 180.0;
                return true;
            }

            if (typed.Length == 1 && "NnEeSsWw".IndexOf(typed[0]) >= 0)
            {
                radians = "EeNnWwSs".IndexOf(typed[0]) / 2 * Math.PI / 2.0;
                return true;
            }

            if (TryDegrees(typed, out double read))
            {
                radians = read * Math.PI / 180.0;

                if (double.IsNaN(radians) || double.IsInfinity(radians))
                {
                    radians = 0.0;
                    return false;
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Reads a list of angles as AutoCAD's POLARADDANG takes one: up to ten angles parted by semicolons, each read as
        /// <see cref="TryAngle"/> reads one and turned into a direction from nought up to a whole turn, in the order typed;
        /// empty for none. A part left empty or with a space about it, an eleventh angle, or a comma between two is refused:
        /// "-10;400;45d" reads as 350, 40 and 45 degrees, and "10;;20", "10,20" and "15 ; 25" do not read.
        /// </summary>
        /// <param name="text">The text typed; null or empty for none.</param>
        /// <param name="aunits">AUNITS, which a number with no mark of its own is read in.</param>
        /// <param name="radians">The angles, in radians counter-clockwise from east.</param>
        /// <returns>Whether it read.</returns>
        public static bool TryAngles(string text, int aunits, out double[] radians)
        {
            radians = Array.Empty<double>();

            if (string.IsNullOrEmpty(text))
            {
                return true;
            }

            string[] parts = text.Split(';');

            if (parts.Length > 10)
            {
                return false;
            }

            var read = new double[parts.Length];

            for (int i = 0; i < parts.Length; i++)
            {
                if (
                    parts[i].Length == 0
                    || parts[i].Trim().Length != parts[i].Length
                    || !TryAngle(parts[i], aunits, out double angle)
                )
                {
                    return false;
                }

                read[i] = NormalizeAngle(angle);
            }

            radians = read;
            return true;
        }

        /// <summary>
        /// Turns an angle typed, counted as the drawing counts angles, into the direction it names: from the base direction
        /// ANGBASE, clockwise where ANGDIR is 1. With ANGBASE at north and ANGDIR clockwise, as a surveyor counts, 30 is the
        /// direction 60 degrees counter-clockwise from east.
        /// </summary>
        /// <param name="counted">The angle as typed, in radians.</param>
        /// <param name="angbase">ANGBASE: the direction of angle nought, in radians counter-clockwise from east.</param>
        /// <param name="clockwise">ANGDIR: whether angles grow clockwise.</param>
        /// <returns>The direction, in radians counter-clockwise from east.</returns>
        public static double ToDirection(double counted, double angbase, bool clockwise) =>
            angbase + (clockwise ? -counted : counted);

        /// <summary>
        /// Turns a direction into the angle the drawing counts for it, the reverse of <see cref="ToDirection"/>, as AutoCAD's
        /// ANGTOS: from ANGBASE, clockwise where ANGDIR is 1, from nought up to a whole turn. With ANGBASE at north and ANGDIR
        /// clockwise, east is 90 degrees and north is nought.
        /// </summary>
        /// <param name="direction">The direction, in radians counter-clockwise from east.</param>
        /// <param name="angbase">ANGBASE: the direction of angle nought, in radians counter-clockwise from east.</param>
        /// <param name="clockwise">ANGDIR: whether angles grow clockwise.</param>
        /// <returns>The angle counted, in radians, from nought up to a whole turn.</returns>
        public static double FromDirection(double direction, double angbase, bool clockwise)
        {
            double counted = NormalizeAngle(clockwise ? angbase - direction : direction - angbase);

            // An angle a rounding short of a whole turn is nought: north counted from north, clockwise.
            return counted > 2.0 * Math.PI - 1E-9 ? 0.0 : counted;
        }

        /// <summary>Degrees with minutes and seconds, 45d30'15", or a plain number of degrees.</summary>
        private static bool TryDegrees(string text, out double degrees)
        {
            degrees = 0.0;
            Match dms = Regex.Match(
                (text ?? string.Empty).Trim(),
                "^(?<sign>-?)(?<d>(?:\\d+(?:\\.\\d*)?|\\.\\d+))(?:[dD°](?:(?<m>(?:\\d+(?:\\.\\d*)?|\\.\\d+))')?(?:(?<s>(?:\\d+(?:\\.\\d*)?|\\.\\d+))\")?)?$"
            );

            if (!dms.Success)
            {
                return false;
            }

            degrees =
                Digits(dms.Groups["d"].Value)
                + (dms.Groups["m"].Success ? Digits(dms.Groups["m"].Value) / 60.0 : 0.0)
                + (dms.Groups["s"].Success ? Digits(dms.Groups["s"].Value) / 3600.0 : 0.0);
            degrees = dms.Groups["sign"].Value == "-" ? -degrees : degrees;

            if (double.IsInfinity(degrees))
            {
                degrees = 0.0;
                return false;
            }

            return true;
        }

        /// <summary>A number with a fraction, 3-1/2, 3 1/2, 1/2 or 3.5.</summary>
        private static bool TryFraction(string text, out double value)
        {
            value = 0.0;
            Match fraction = Regex.Match(
                text,
                "^(?:(?<whole>(?:\\d+(?:\\.\\d*)?|\\.\\d+))(?:[ -]+(?=\\d+/\\d+)|$))?(?:(?<top>\\d+)/(?<bottom>\\d+))?$"
            );

            if (!fraction.Success || (!fraction.Groups["whole"].Success && !fraction.Groups["top"].Success))
            {
                return false;
            }

            double bottom = fraction.Groups["bottom"].Success ? Digits(fraction.Groups["bottom"].Value) : 1.0;

            if (bottom == 0.0)
            {
                return false;
            }

            value =
                (fraction.Groups["whole"].Success ? Digits(fraction.Groups["whole"].Value) : 0.0)
                + (fraction.Groups["top"].Success ? Digits(fraction.Groups["top"].Value) / bottom : 0.0);

            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                value = 0.0;
                return false;
            }

            return true;
        }

        /// <summary>
        /// A run of digits the patterns above matched, with or without a point, as a number: infinity for one past the largest
        /// double, which <see cref="double.Parse(string, IFormatProvider)"/> threw on in .NET Framework.
        /// </summary>
        private static double Digits(string digits)
        {
            return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number
                : double.PositiveInfinity;
        }

        private static string Sexagesimal(double degrees, int places)
        {
            if (places == 0)
            {
                return Whole(Math.Round(degrees, MidpointRounding.AwayFromZero)) + "d";
            }

            if (places <= 2)
            {
                double minutesAll = Math.Round(degrees * 60.0, MidpointRounding.AwayFromZero);
                return Whole(Math.Floor(minutesAll / 60.0))
                    + "d"
                    + Whole(minutesAll - Math.Floor(minutesAll / 60.0) * 60.0)
                    + "'";
            }

            int decimals = places - 4 > 0 ? places - 4 : 0;
            double secondsAll = Math.Round(degrees * 3600.0, decimals, MidpointRounding.AwayFromZero);
            double whole = Math.Floor(secondsAll / 3600.0);
            double minutes = Math.Floor((secondsAll - whole * 3600.0) / 60.0);
            double seconds = secondsAll - whole * 3600.0 - minutes * 60.0;
            return Whole(whole)
                + "d"
                + Whole(minutes)
                + "'"
                + seconds.ToString("F" + Whole(decimals), CultureInfo.InvariantCulture)
                + "\"";
        }

        /// <summary>A whole number and its fraction over a power of two, reduced: 3 1/2, 1/2, or 3 where none is left.</summary>
        private static string Fraction(long parts, long denominator, bool zero)
        {
            long whole = parts / denominator;
            long top = parts % denominator;
            long bottom = denominator;

            while (top != 0 && top % 2 == 0)
            {
                top /= 2;
                bottom /= 2;
            }

            if (top == 0)
            {
                return Whole(whole);
            }

            return (whole == 0 && !zero ? string.Empty : Whole(whole) + " ") + Whole(top) + "/" + Whole(bottom);
        }

        private static string Whole(double value) => value.ToString("0", CultureInfo.InvariantCulture);
    }
}
