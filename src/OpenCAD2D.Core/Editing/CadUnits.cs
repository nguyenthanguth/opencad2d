using System;
using System.Globalization;
using System.Text.RegularExpressions;
using OpenCAD2D.Lisp;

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

        /// <summary>
        /// Canonical angle formatter over <see cref="LispUnits.Angtos(double, int, int, int)"/>: writes a direction in
        /// the drawing's units normalized into <c>[0, 2π)</c> (measured from east, counter-clockwise). Callers needing
        /// DIMZIN or UNITMODE call the internal overload; callers formatting signed amounts turned (such as LENGTHEN
        /// delta angle or turning-prompt recent input) call <see cref="SignedAngle"/> so negative turns are not wrapped.
        /// </summary>
        /// <param name="radians">The angle, in radians.</param>
        /// <param name="aunits">AUNITS, 0 to 4; any other as decimal degrees.</param>
        /// <param name="auprec">AUPREC, 0 to 8.</param>
        /// <returns>The text.</returns>
        public static string Angle(double radians, int aunits, int auprec) =>
            Angle(radians, aunits, auprec, 0, unitmode: false);

        /// <summary>
        /// Canonical angle formatter over <see cref="LispUnits.Angtos(double, int, int, int, double, bool, bool)"/>
        /// with explicit <paramref name="dimzin"/> and <paramref name="unitmode"/>, normalizing into <c>[0, 2π)</c>.
        /// </summary>
        internal static string Angle(double radians, int aunits, int auprec, int dimzin, bool unitmode = false)
        {
            int places = Math.Max(0, Math.Min(8, auprec));
            int mode = aunits >= 0 && aunits <= 4 ? aunits : 0;
            return LispUnits.Angtos(radians, mode, places, dimzin, 0.0, false, unitmode);
        }

        /// <summary>
        /// Writes a signed angle (an amount turned or delta) in the drawing's angle units without wrapping modulo a full
        /// turn, falling back from surveyor mode (<c>AUNITS = 4</c>) to degrees/minutes/seconds as AutoCAD 2021 does.
        /// </summary>
        internal static string SignedAngle(double radians, int aunits, int auprec)
        {
            int places = Math.Max(0, Math.Min(8, auprec));
            int mode = aunits >= 0 && aunits <= 3 ? aunits : (aunits == 4 ? 1 : 0);
            return LispUnits.SignedAngle(radians, mode, places);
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
        /// Reads a length typed in a drawing's units, as AutoCAD's DISTOF and command line read one: an optional single
        /// leading <c>+</c>/<c>-</c>, a decimal or scientific number, feet and inches in engineering and architectural
        /// units (<c>1'3"</c>, <c>1'-3-1/2"</c>, <c>+1'2"</c>, <c>3-1/2"</c>), or an integer/mixed fraction in every
        /// LUNITS (<c>1/2</c>, <c>15-1/2</c>, <c>15 1/2</c>).
        /// </summary>
        /// <param name="text">The text typed.</param>
        /// <param name="lunits">LUNITS.</param>
        /// <param name="value">The length, in drawing units.</param>
        /// <returns>Whether it read.</returns>
        public static bool TryLength(string text, int lunits, out double value)
        {
            string typed = (text ?? string.Empty).Trim();
            value = 0.0;

            if (typed.Length == 0)
            {
                return false;
            }

            if (
                double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double plain)
                && !double.IsNaN(plain)
                && !double.IsInfinity(plain)
            )
            {
                value = plain;
                return true;
            }

            double sign = 1.0;
            string body = typed;

            if (body[0] == '+' || body[0] == '-')
            {
                sign = body[0] == '-' ? -1.0 : 1.0;
                body = body.Substring(1);
            }

            if (body.Length == 0)
            {
                return false;
            }

            if (lunits == 3 || lunits == 4)
            {
                int footMark = body.IndexOf('\'');
                bool hasInchMark = body[body.Length - 1] == '"';

                if (footMark >= 0 || hasInchMark)
                {
                    double feet = 0.0;
                    string rest = body;
                    bool hadDash = false;

                    if (footMark >= 0)
                    {
                        string feetText = body.Substring(0, footMark);

                        if (!TryUnsignedDecimal(feetText, out feet))
                        {
                            return false;
                        }

                        rest = body.Substring(footMark + 1);

                        if (rest.Length > 0 && rest[0] == '-')
                        {
                            hadDash = true;
                            rest = rest.Substring(1);
                        }
                    }

                    if (hasInchMark)
                    {
                        rest = rest.Substring(0, rest.Length - 1);
                    }

                    double inches = 0.0;
                    string inchText = rest.Trim();

                    if (inchText.Length == 0)
                    {
                        if (footMark < 0 || hadDash || hasInchMark)
                        {
                            return false;
                        }
                    }
                    else if (!TryUnsignedDecimal(inchText, out inches) && !TryUnsignedFraction(inchText, out inches))
                    {
                        return false;
                    }

                    double total = (feet * 12.0 + inches) * sign;

                    if (double.IsNaN(total) || double.IsInfinity(total))
                    {
                        return false;
                    }

                    value = total;
                    return true;
                }
            }

            if (TryUnsignedFraction(body, out double fraction))
            {
                double total = fraction * sign;

                if (double.IsNaN(total) || double.IsInfinity(total))
                {
                    return false;
                }

                value = total;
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

            if (bearing.Success && TryBearingOffset(bearing.Groups["angle"].Value, aunits, out double offRadians))
            {
                bool north = char.ToUpperInvariant(bearing.Groups["ns"].Value[0]) == 'N';
                bool east = char.ToUpperInvariant(bearing.Groups["ew"].Value[0]) == 'E';
                double halfPi = Math.PI / 2.0;
                double threeHalfPi = 1.5 * Math.PI;
                radians = north
                    ? (east ? halfPi - offRadians : halfPi + offRadians)
                    : (east ? threeHalfPi + offRadians : threeHalfPi - offRadians);

                if (double.IsNaN(radians) || double.IsInfinity(radians))
                {
                    radians = 0.0;
                    return false;
                }

                return true;
            }

            if (typed.Length == 1 && "NnEeSsWw".IndexOf(typed[0]) >= 0)
            {
                radians = "EeNnWwSs".IndexOf(typed[0]) / 2 * Math.PI / 2.0;
                return true;
            }

            if (TryDegrees(typed, out double read, out _, out _))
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

        /// <summary>
        /// Reads the angle inside a surveyor bearing (<c>N&lt;angle&gt;E</c>) as AutoCAD 2021 reads it: a bare number
        /// in <paramref name="aunits"/> (grads for 2, radians for 3, degrees otherwise) or DMS (signed only when no
        /// minutes or seconds are present), with no <c>g</c>/<c>r</c> suffix, at most a quarter turn
        /// (<c>&lt;= pi/2</c>, allowing negative offsets such as <c>N-45dE</c>).
        /// </summary>
        private static bool TryBearingOffset(string text, int aunits, out double offRadians)
        {
            offRadians = 0.0;
            string inner = (text ?? string.Empty).Trim();

            if (inner.Length == 0)
            {
                return false;
            }

            if (
                double.TryParse(inner, NumberStyles.Float, CultureInfo.InvariantCulture, out double plain)
                && !double.IsNaN(plain)
                && !double.IsInfinity(plain)
            )
            {
                offRadians =
                    aunits == 2 ? plain * (Math.PI / 200.0)
                    : aunits == 3 ? plain
                    : plain * (Math.PI / 180.0);
            }
            else if (
                TryDegrees(inner, out double dmsDegrees, out bool hasMinutesOrSeconds, out bool hasSign)
                && !(hasSign && hasMinutesOrSeconds)
            )
            {
                offRadians = dmsDegrees * (Math.PI / 180.0);
            }
            else
            {
                return false;
            }

            if (double.IsNaN(offRadians) || double.IsInfinity(offRadians) || offRadians > Math.PI / 2.0)
            {
                offRadians = 0.0;
                return false;
            }

            return true;
        }

        /// <summary>Degrees with minutes and seconds, 45d30'15", +45d30', or a plain number of degrees.</summary>
        private static bool TryDegrees(string text, out double degrees, out bool hasMinutesOrSeconds, out bool hasSign)
        {
            degrees = 0.0;
            hasMinutesOrSeconds = false;
            hasSign = false;
            Match dms = Regex.Match(
                (text ?? string.Empty).Trim(),
                "^(?<sign>[+-]?)(?<d>(?:\\d+(?:\\.\\d*)?|\\.\\d+))(?:[dD°](?:(?<m>(?:\\d+(?:\\.\\d*)?|\\.\\d+))')?(?:(?<s>(?:\\d+(?:\\.\\d*)?|\\.\\d+))\")?)?$"
            );

            if (!dms.Success)
            {
                return false;
            }

            hasSign = dms.Groups["sign"].Value.Length > 0;
            hasMinutesOrSeconds = dms.Groups["m"].Success || dms.Groups["s"].Success;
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

        private static bool TryUnsignedDecimal(string text, out double value)
        {
            value = 0.0;

            if (text.Length == 0 || text[0] == '+' || text[0] == '-' || char.IsWhiteSpace(text[0]))
            {
                return false;
            }

            return double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value);
        }

        private static bool TryUnsignedFraction(string text, out double value)
        {
            value = 0.0;
            int slash = text.IndexOf('/');

            if (slash <= 0 || slash == text.Length - 1 || text.IndexOf('/', slash + 1) >= 0)
            {
                return false;
            }

            string left = text.Substring(0, slash);
            string denText = text.Substring(slash + 1);

            if (!TryUnsignedDigits(denText, out double denominator) || denominator <= 0.0)
            {
                return false;
            }

            int sep = left.LastIndexOfAny(new[] { ' ', '-' });
            double whole = 0.0;
            string numText = left;

            if (sep >= 0)
            {
                string wholeRaw = left.Substring(0, sep);
                string numRaw = left.Substring(sep + 1);
                string wholeText = left[sep] == '-' ? wholeRaw : wholeRaw.TrimEnd();
                numText = left[sep] == '-' ? numRaw : numRaw.TrimStart();

                if (wholeText.Length == 0 || numText.Length == 0 || !TryUnsignedDigits(wholeText, out whole))
                {
                    return false;
                }
            }

            if (!TryUnsignedDigits(numText, out double numerator))
            {
                return false;
            }

            double total = whole + numerator / denominator;

            if (double.IsNaN(total) || double.IsInfinity(total))
            {
                return false;
            }

            value = total;
            return true;
        }

        private static bool TryUnsignedDigits(string text, out double value)
        {
            value = 0.0;

            if (text.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return double.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && !double.IsInfinity(value);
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
