using System;
using System.Globalization;
using System.Text;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// What AutoLISP's rtos, angtos, distof and angtof write and read, as AutoCAD 2021 gave each text in accoreconsole.
    /// Pure functions of the value, the mode, the precision and DIMZIN; the interpreter fetches the defaults from the
    /// drawing (LUNITS, LUPREC, AUNITS, AUPREC, DIMZIN). A real is normalized with a binary table of powers of ten
    /// (1E-256 down to 1E-1) and rounded half away from zero on the scaled mantissa (1.005 to 2 places is 1.01, 2.5 to
    /// none is 3, -0.0004 to 3 places is 0.000), at most 16 significant digits are written, decimal switches to
    /// scientific once the normalized exponent reaches 16 (including 9999999999999998), engineering, architectural and
    /// fractional switch to scientific above 119999000000 or whenever the formatted text exceeds 24 characters, and
    /// scientific exponents are clamped to +-99 (1E+198 is 1.00E+99, 1E-100 is 1.00E-99).
    /// </summary>
    internal static class LispUnits
    {
        /// <summary>The most significant digits AutoCAD writes in decimal and in the angle forms.</summary>
        private const int SignificantDigits = 16;

        /// <summary>The most places after the point of a scientific mantissa.</summary>
        private const int ScientificPlaces = 15;

        /// <summary>The most places of seconds in degrees, minutes and seconds (AUNITS 1, precision 17 and above).</summary>
        private const int SecondPlaces = 13;

        /// <summary>The most places of seconds in surveyor's units (AUNITS 4, precision 13 and above).</summary>
        private const int SurveyorSecondPlaces = 9;

        /// <summary>A full turn in radians.</summary>
        private const double TwoPi = 2.0 * Math.PI;

        /// <summary>A quarter turn in radians.</summary>
        private const double HalfPi = 0.5 * Math.PI;

        /// <summary>Three quarters of a turn in radians.</summary>
        private const double ThreeHalfPi = 1.5 * Math.PI;

        /// <summary>Degrees per radian, matching AutoCAD 2021's <c>acdbAngToS</c> scale factor.</summary>
        private const double RadiansToDegrees = 180.0 / Math.PI;

        /// <summary>Grads per radian, matching AutoCAD 2021's <c>acdbAngToS</c> scale factor.</summary>
        private const double RadiansToGrads = 200.0 / Math.PI;

        /// <summary>The largest magnitude of a two-digit scientific exponent AutoCAD 2021's rtos writes.</summary>
        private const int MaxExponent = 99;

        /// <summary>
        /// Engineering, architectural and fractional lengths longer than 24 characters fall back to scientific form in
        /// AutoCAD 2021 (for example <c>-25769803775.0</c> at mode 3 precision 8 or <c>2.71828</c> at mode 4 precision 31).
        /// </summary>
        private const int MaxCompoundLength = 24;

        /// <summary>
        /// Lengths strictly above this switch straight to scientific form in engineering, architectural and fractional modes
        /// (measured in AutoCAD 2021: 119999000000 stays fractional, 119999000000.0001 switches to scientific).
        /// </summary>
        private const double CompoundScientificAbove = 119999000000.0;

        /// <summary>
        /// Extra rounding fuzz (<c>6 * DBL_EPSILON</c>) AutoCAD 2021 adds to the half-unit rounding constant when rounding
        /// to fewer than 16 significant digits.
        /// </summary>
        private const double RoundingFuzz = 6.0 * 2.220446049250313E-16;

        /// <summary>
        /// Fuzz added by AutoCAD 2021's decimal formatter when decimal places are clamped at <c>1 &lt;= exp &lt;= 15</c>
        /// (so <c>1e15 + 0.75</c> formats as <c>1000000000000001</c> while <c>1e15 + 0.625</c> stays <c>1000000000000000</c>).
        /// </summary>
        private const double DecimalClampFuzz = 2.5E-16;

        /// <summary>Exact half-unit rounding terms <c>0.5 * 10^-k</c> for <c>k = 0..15</c>.</summary>
        private static readonly double[] HalfPowers =
        {
            0.5,
            0.5E-1,
            0.5E-2,
            0.5E-3,
            0.5E-4,
            0.5E-5,
            0.5E-6,
            0.5E-7,
            0.5E-8,
            0.5E-9,
            0.5E-10,
            0.5E-11,
            0.5E-12,
            0.5E-13,
            0.5E-14,
            0.5E-15,
        };

        /// <summary>
        /// Writes a length as AutoLISP's rtos: LUNITS 1 scientific, 2 decimal, 3 engineering (inches written as feet and
        /// decimal inches), 4 architectural (feet and inches with a fraction), 5 fractional. 15.5 in mode 2 to 2 places is
        /// "15.50", in mode 1 "1.55E+01", in mode 3 "1'-3.50\"", in mode 4 "1'-3 1/2\"" and in mode 5 "15 1/2". An infinity
        /// is "0.00E+99" in every mode (to 2 places), and a NaN is "0.00E+00" in modes 1 and 4, "0.00" in mode 2,
        /// "-2147483648'" in mode 3 and "-2147483648 -1/0" in mode 5.
        /// </summary>
        /// <param name="value">The length, in drawing units (inches where the mode has feet).</param>
        /// <param name="mode">1 to 5; any other throws <see cref="ArgumentOutOfRangeException"/> saying "rtos mode: 6".</param>
        /// <param name="precision">
        /// Places after the point in modes 1 to 3, the fraction over 2 to the precision (32-bit shift wrapping at 32) in 4
        /// and 5; negative throws <see cref="ArgumentOutOfRangeException"/> saying "rtos prec: -1".
        /// </param>
        /// <param name="dimzin">
        /// DIMZIN: bit 8 drops trailing zeros of a decimal (and its point), bit 4 the leading zero of 0.5; in modes 3 and 4
        /// the low two bits tell whether a zero feet (1 and 2) and a zero inches (1 and 3) are written.
        /// </param>
        /// <returns>The text.</returns>
        public static string Rtos(double value, int mode, int precision, int dimzin) =>
            Rtos(value, mode, precision, dimzin, unitmode: false);

        /// <summary>
        /// Writes a length as AutoLISP's rtos, applying <paramref name="unitmode"/> (AutoCAD's UNITMODE): when true,
        /// compound feet-and-inches drop the hyphen after <c>'</c> and fractions join with <c>-</c> instead of a space.
        /// </summary>
        internal static string Rtos(double value, int mode, int precision, int dimzin, bool unitmode)
        {
            if (mode < 1 || mode > 5)
            {
                throw Refused("rtos mode: " + mode.ToString(CultureInfo.InvariantCulture));
            }

            if (precision < 0)
            {
                throw Refused("rtos prec: " + precision.ToString(CultureInfo.InvariantCulture));
            }

            // AutoCAD writes no number for an infinity: a zero mantissa to the 99th power in every mode.
            if (double.IsInfinity(value))
            {
                return Scientific(0.0, precision).Replace("E+00", "E+99");
            }

            if (double.IsNaN(value))
            {
                switch (mode)
                {
                    case 1:
                    case 4:
                        return Scientific(0.0, precision);
                    case 2:
                        return Zeros(Fixed(0.0, precision), dimzin);
                    case 3:
                        return Engineering(false, double.NaN, precision, dimzin, unitmode);
                    default:
                        return Fractional(false, double.NaN, precision, dimzin, false, unitmode);
                }
            }

            bool negative = value < 0.0;
            double size = Math.Abs(value);

            if (mode == 1)
            {
                return Signed(negative, Scientific(size, precision));
            }

            if (mode == 2)
            {
                string text = DecimalOrScientific(size, precision, out bool isScientific);
                return Signed(negative, isScientific ? text : Zeros(text, dimzin));
            }

            if (size > CompoundScientificAbove)
            {
                return Signed(negative, Scientific(size, precision));
            }

            return mode == 3
                ? Engineering(negative, size, precision, dimzin, unitmode)
                : Fractional(negative, size, precision, dimzin, mode == 4, unitmode);
        }

        /// <summary>
        /// Writes an angle as AutoLISP's angtos: AUNITS 0 decimal degrees, 1 degrees, minutes and seconds, 2 grads,
        /// 3 radians, 4 surveyor's units. The angle is taken from nought up to a whole turn first, so -1 radian is
        /// "302.70" degrees; half a radian is 28.6479 degrees, 28d38'52", 31.831g, 0.500r and N 61d21'8" E.
        /// </summary>
        /// <param name="radians">The angle, in radians counter-clockwise from east.</param>
        /// <param name="mode">0 to 4; any other throws <see cref="ArgumentOutOfRangeException"/> saying "angtos mode: 5".</param>
        /// <param name="precision">
        /// Places after the point in modes 0, 2 and 3; in 1 and 4 none gives degrees, 1 and 2 minutes, 3 and 4 whole
        /// seconds, and each place over 4 a place of seconds. A negative one throws
        /// <see cref="ArgumentOutOfRangeException"/> saying "angtos prec: -1".
        /// </param>
        /// <param name="dimzin">DIMZIN: the zero suppression of rtos, for the decimal forms (modes 0, 2 and 3).</param>
        /// <returns>The text.</returns>
        public static string Angtos(double radians, int mode, int precision, int dimzin) =>
            Angtos(radians, mode, precision, dimzin, 0.0, false);

        /// <summary>
        /// Writes an angle as AutoLISP's angtos, counted from <paramref name="angbase"/> and clockwise when
        /// <paramref name="angdir"/> is true (AutoCAD's ANGBASE and ANGDIR).
        /// </summary>
        /// <param name="radians">The angle, in radians counter-clockwise from east.</param>
        /// <param name="mode">0 to 4; any other throws <see cref="ArgumentOutOfRangeException"/> saying "angtos mode: 5".</param>
        /// <param name="precision">Places after the point (modes 0, 2, 3) or DMS/surveyor precision (modes 1, 4).</param>
        /// <param name="dimzin">DIMZIN: zero suppression for the decimal forms.</param>
        /// <param name="angbase">ANGBASE: direction of angle zero, in radians counter-clockwise from east.</param>
        /// <param name="angdir">ANGDIR: true when angles grow clockwise.</param>
        /// <returns>The text.</returns>
        public static string Angtos(double radians, int mode, int precision, int dimzin, double angbase, bool angdir) =>
            Angtos(radians, mode, precision, dimzin, angbase, angdir, unitmode: false);

        /// <summary>
        /// Writes an angle as AutoLISP's angtos, applying <paramref name="angbase"/>, <paramref name="angdir"/> and
        /// <paramref name="unitmode"/> (when true, surveyor bearings omit spaces around the bearing angle).
        /// </summary>
        internal static string Angtos(
            double radians,
            int mode,
            int precision,
            int dimzin,
            double angbase,
            bool angdir,
            bool unitmode
        )
        {
            if (mode < 0 || mode > 4)
            {
                throw Refused("angtos mode: " + mode.ToString(CultureInfo.InvariantCulture));
            }

            if (precision < 0)
            {
                throw Refused("angtos prec: " + precision.ToString(CultureInfo.InvariantCulture));
            }

            double raw = double.IsNaN(radians) || double.IsInfinity(radians) ? 0.0 : radians;
            double turn = angbase == 0.0 && !angdir ? Turn(raw) : Turn(CadUnits.FromDirection(raw, angbase, angdir));
            double degrees = turn * RadiansToDegrees;

            // AutoCAD 2021 caps decimal angle places at 20 (never switching decimal angtos modes to scientific).
            int anglePlaces = Math.Min(ClampPrecision(precision), 20);

            switch (mode)
            {
                case 1:
                    return Degrees(degrees, ClampPrecision(precision), SecondPlaces);
                case 4:
                    return Surveyor(turn, ClampPrecision(precision), unitmode);
                case 2:
                    return Zeros(Fixed(turn * RadiansToGrads, anglePlaces), dimzin) + "g";
                case 3:
                    return Zeros(Fixed(turn, anglePlaces), dimzin) + "r";
                default:
                    return Decimal(degrees, anglePlaces, dimzin);
            }
        }

        /// <summary>
        /// Reads a length as AutoLISP's distof: scientific and decimal as a number ("1.5", "1.5E+01", "1/2"), engineering
        /// and architectural also as feet and inches ("1'6\"", "1'-6 1/2\"", "18\""), and in every mode a fraction
        /// ("6 1/2", "6-1/2"). Feet and inches are not read in modes 1, 2 and 5: "18\"" and "1'" in mode 2 are nil.
        /// </summary>
        /// <param name="text">The text; a space around it is ignored.</param>
        /// <param name="mode">1 to 5; any other throws <see cref="ArgumentOutOfRangeException"/> saying "distof mode: 6".</param>
        /// <returns>The length, or null where the text does not read (nil).</returns>
        public static double? Distof(string text, int mode)
        {
            if (mode < 1 || mode > 5)
            {
                throw Refused("distof mode: " + mode.ToString(CultureInfo.InvariantCulture));
            }

            return TryDistof(text, mode, out double value) ? value : (double?)null;
        }

        /// <summary>
        /// Reads an angle as AutoLISP's angtof: a number in degrees, grads or radians as the mode says (45, 50g and 0.7854r
        /// carry their own mark), degrees, minutes and seconds ("45d30'15\""), or a bearing ("N45d0'E", "S45dW", "N"). The
        /// angle is taken from nought up to a whole turn: "-90" reads as 4.71239 radians. A bearing is at most 90 degrees
        /// from its north or south: "N100dE" is nil.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="mode">0 to 4; any other throws <see cref="ArgumentOutOfRangeException"/> saying "angtof mode: 5".</param>
        /// <returns>The angle in radians, or null where the text does not read (nil).</returns>
        public static double? Angtof(string text, int mode) => Angtof(text, mode, 0.0, false);

        /// <summary>
        /// Reads an angle as AutoLISP's angtof, applying <paramref name="angbase"/> and <paramref name="angdir"/>
        /// (AutoCAD's ANGBASE and ANGDIR).
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="mode">0 to 4; any other throws <see cref="ArgumentOutOfRangeException"/> saying "angtof mode: 5".</param>
        /// <param name="angbase">ANGBASE: direction of angle zero, in radians counter-clockwise from east.</param>
        /// <param name="angdir">ANGDIR: true when angles grow clockwise.</param>
        /// <returns>The angle in radians counter-clockwise from east, or null where the text does not read.</returns>
        public static double? Angtof(string text, int mode, double angbase, bool angdir)
        {
            if (mode < 0 || mode > 4)
            {
                throw Refused("angtof mode: " + mode.ToString(CultureInfo.InvariantCulture));
            }

            string typed = (text ?? string.Empty).Trim();
            string candidate = typed;

            // AutoCAD 2021 accepts a single leading '+' on DMS angles (+45d, +45d30') just as on decimal/grad/radian.
            if (candidate.Length > 1 && candidate[0] == '+' && (char.IsDigit(candidate[1]) || candidate[1] == '.'))
            {
                candidate = candidate.Substring(1);
            }

            if (!CadUnits.TryAngle(candidate, mode, out double radians))
            {
                return null;
            }

            if (typed.Length > 1 && "NnSs".IndexOf(typed[0]) >= 0 && "EeWw".IndexOf(typed[typed.Length - 1]) >= 0)
            {
                // CadUnits reads "N100dE" as -10 degrees; AutoCAD refuses a bearing past a quarter turn.
                bool north = char.ToUpperInvariant(typed[0]) == 'N';
                bool east = char.ToUpperInvariant(typed[typed.Length - 1]) == 'E';
                double from = north ? (east ? 0.0 : 90.0) : (east ? 270.0 : 180.0);
                double degrees = radians * 180.0 / Math.PI;

                if (degrees < from - 1E-9 || degrees > from + 90.0 + 1E-9)
                {
                    return null;
                }
            }

            if (angbase != 0.0 || angdir)
            {
                radians = CadUnits.ToDirection(radians, angbase, angdir);
            }

            return Turn(radians);
        }

        /// <summary>
        /// Parses a distance string for <c>distof</c> matching AutoCAD 2021: optional single leading <c>+</c>/<c>-</c>,
        /// decimal/scientific number, feet-and-inches in modes 3 and 4, or integer/mixed fraction in any mode.
        /// </summary>
        private static bool TryDistof(string text, int mode, out double value)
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

            if (mode == 3 || mode == 4)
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
                string wholeText = left.Substring(0, sep).TrimEnd();
                numText = left.Substring(sep + 1).TrimStart();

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

        /// <summary>Matches AutoCAD 2021's signed 16-bit precision clamp for decimal, scientific and angle formatting.</summary>
        private static int ClampPrecision(int precision)
        {
            short narrowed = unchecked((short)precision);
            return narrowed < 0 ? 0 : narrowed;
        }

        private static ArgumentOutOfRangeException Refused(string message) =>
            new ArgumentOutOfRangeException(null, message);

        /// <summary>
        /// An angle from nought up to a whole turn, matching AutoCAD 2021's <c>acdbAngToS</c> turn reduction
        /// (<c>|radians| / 2pi</c> modulo 1, reflected from <c>2pi</c> when negative): negative zero and a rounding up to
        /// the turn are nought.
        /// </summary>
        private static double Turn(double radians)
        {
            bool negative = radians < 0.0;
            double turns = Math.Abs(radians) / TwoPi;
            turns -= Math.Floor(turns);
            double turn = turns * TwoPi;

            if (negative && turn > 0.0)
            {
                turn = TwoPi - turn;
            }

            return turn >= TwoPi ? 0.0 : turn + 0.0;
        }

        private static string Signed(bool negative, string text) => negative && HasDigit(text) ? "-" + text : text;

        private static bool HasDigit(string text)
        {
            foreach (char c in text)
            {
                if (c >= '1' && c <= '9')
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Normalizes a positive finite double into <c>[1, 10)</c> using the same binary power-of-ten multiplication table
        /// as AutoCAD 2021's <c>acdbRToS</c>, preserving its exact 16th-digit ULP behavior (for example 9999999999999996
        /// scales to 9.999999999999998 and 9999999999999998 carries to 1.0E+16).
        /// </summary>
        private static double Normalize(double value, out int exponent)
        {
            double x = value;
            int exp = 0;

            if (x >= 1E256)
            {
                x *= 1E-256;
                exp += 256;
            }

            if (x >= 1E128)
            {
                x *= 1E-128;
                exp += 128;
            }

            if (x >= 1E64)
            {
                x *= 1E-64;
                exp += 64;
            }

            if (x >= 1E32)
            {
                x *= 1E-32;
                exp += 32;
            }

            if (x >= 1E16)
            {
                x *= 1E-16;
                exp += 16;
            }

            if (x >= 1E8)
            {
                x *= 1E-8;
                exp += 8;
            }

            if (x >= 1E4)
            {
                x *= 1E-4;
                exp += 4;
            }

            if (x >= 1E2)
            {
                x *= 1E-2;
                exp += 2;
            }

            if (x >= 1E1)
            {
                x *= 1E-1;
                exp += 1;
            }

            if (x < 1E-256)
            {
                x *= 1E256;
                exp -= 256;
            }

            if (x < 1E-128)
            {
                x *= 1E128;
                exp -= 128;
            }

            if (x < 1E-64)
            {
                x *= 1E64;
                exp -= 64;
            }

            if (x < 1E-32)
            {
                x *= 1E32;
                exp -= 32;
            }

            if (x < 1E-16)
            {
                x *= 1E16;
                exp -= 16;
            }

            if (x < 1E-8)
            {
                x *= 1E8;
                exp -= 8;
            }

            if (x < 1E-4)
            {
                x *= 1E4;
                exp -= 4;
            }

            if (x < 1E-2)
            {
                x *= 1E2;
                exp -= 2;
            }

            if (x < 1E-1)
            {
                x *= 1E1;
                exp -= 1;
            }

            if (x < 1.0)
            {
                x *= 10.0;
                exp -= 1;
            }

            if (x >= 10.0)
            {
                x *= 0.1;
                exp += 1;
            }

            exponent = exp;
            return x;
        }

        /// <summary>Extracts <paramref name="count"/> decimal digits from a mantissa in <c>[1, 10)</c> by truncation.</summary>
        private static string ExtractDigits(double mantissa, int count)
        {
            char[] digits = new char[count];
            double y = mantissa;

            for (int i = 0; i < count; i++)
            {
                int d = (int)y;

                if (d > 9)
                {
                    d = 9;
                }
                else if (d < 0)
                {
                    d = 0;
                }

                digits[i] = (char)('0' + d);
                y = (y - d) * 10.0;
            }

            return new string(digits);
        }

        /// <summary>Formats a rounded mantissa and exponent in scientific form with exponents clamped to +-99.</summary>
        private static string FormatScientific(double mantissa, int exponent, int places)
        {
            string digits = ExtractDigits(mantissa, places + 1);
            int clamped = Math.Max(-MaxExponent, Math.Min(MaxExponent, exponent));
            return digits.Substring(0, 1)
                + (places > 0 ? "." + digits.Substring(1) : string.Empty)
                + "E"
                + (clamped < 0 ? "-" : "+")
                + Math.Abs(clamped).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// A positive number to a number of places after the point, rounded half away from zero on the binary-normalized
        /// mantissa, to at most 16 significant digits (counted from the first one that is not zero): 1.5 to 20 places is
        /// 1.500000000000000, and 0.00001 to 20 places is 0.00001000000000000000. Switches to scientific once the normalized
        /// exponent reaches 16.
        /// </summary>
        private static string DecimalOrScientific(double size, int precision, out bool isScientific)
        {
            isScientific = false;
            precision = ClampPrecision(precision);

            if (size == 0.0)
            {
                int zeroPlaces = Math.Min(precision, ScientificPlaces);
                return zeroPlaces == 0 ? "0" : "0." + new string('0', zeroPlaces);
            }

            double mantissa = Normalize(size, out int exponent);

            if (exponent >= SignificantDigits)
            {
                isScientific = true;
                return Scientific(size, precision);
            }

            long k = (long)exponent + precision;

            if (k < 0)
            {
                if (precision > MaxCompoundLength - 2)
                {
                    isScientific = true;
                    return Scientific(size, precision);
                }

                if (k == -1 && mantissa + 5.0 + RoundingFuzz >= 10.0)
                {
                    return precision == 0 ? "1" : "0." + new string('0', precision - 1) + "1";
                }

                return precision == 0 ? "0" : "0." + new string('0', precision);
            }

            if (k < ScientificPlaces)
            {
                mantissa += HalfPowers[k] + RoundingFuzz;
            }
            else if (k == ScientificPlaces)
            {
                mantissa += HalfPowers[ScientificPlaces];
            }
            else if (exponent >= 1)
            {
                mantissa += DecimalClampFuzz;
            }

            if (mantissa >= 10.0)
            {
                mantissa *= 0.1;
                exponent++;
            }

            if (exponent >= SignificantDigits)
            {
                isScientific = true;
                return FormatScientific(mantissa, exponent, Math.Min(precision, ScientificPlaces));
            }

            if (exponent >= 0)
            {
                int places = Math.Min(precision, Math.Max(0, SignificantDigits - 1 - exponent));
                string digits = ExtractDigits(mantissa, exponent + 1 + places);
                return places == 0 ? digits : digits.Substring(0, exponent + 1) + "." + digits.Substring(exponent + 1);
            }

            int leadingZeros = -exponent - 1;
            int keptPlaces = Math.Min(precision, SignificantDigits + leadingZeros);

            if (keptPlaces > MaxCompoundLength - 2)
            {
                isScientific = true;
                return Scientific(size, precision);
            }

            string fractional = ExtractDigits(mantissa, keptPlaces - leadingZeros);
            return "0." + new string('0', leadingZeros) + fractional;
        }

        /// <summary>A positive number in fixed decimal form, used for engineering inches and decimal angles.</summary>
        private static string Fixed(double size, int places) =>
            DecimalOrScientific(double.IsNaN(size) ? 0.0 : size, places, out _);

        /// <summary>A positive number as a mantissa of 1 digit and PLACES after the point, then E, a sign and two digits.</summary>
        private static string Scientific(double size, int precision)
        {
            precision = ClampPrecision(precision);
            int places = Math.Min(precision, ScientificPlaces);

            if (size == 0.0)
            {
                return (places == 0 ? "0" : "0." + new string('0', places)) + "E+00";
            }

            double mantissa = Normalize(size, out int exponent);

            if (precision < ScientificPlaces)
            {
                mantissa += HalfPowers[precision] + RoundingFuzz;
            }
            else if (precision == ScientificPlaces)
            {
                mantissa += HalfPowers[ScientificPlaces];
            }

            if (mantissa >= 10.0)
            {
                mantissa *= 0.1;
                exponent++;
            }

            return FormatScientific(mantissa, exponent, places);
        }

        /// <summary>DIMZIN on a decimal: bit 8 drops the trailing zeros and the point they leave, bit 4 the 0 of 0.5.</summary>
        private static string Zeros(string text, int dimzin)
        {
            if (text.IndexOf('E') >= 0)
            {
                return text;
            }

            if ((dimzin & 8) != 0 && text.IndexOf('.') >= 0)
            {
                text = text.TrimEnd('0').TrimEnd('.');
            }

            return (dimzin & 4) != 0 && text.StartsWith("0.", StringComparison.Ordinal) ? text.Substring(1) : text;
        }

        /// <summary>
        /// Truncating double-to-int32 conversion matching x86/x64 <c>CVTTSD2SI</c>: out-of-range values and NaN return
        /// <see cref="int.MinValue"/> (-2147483648).
        /// </summary>
        private static int Int32Cast(double value) =>
            value >= -2147483648.0 && value < 2147483648.0 ? (int)value : int.MinValue;

        private static string Engineering(bool negative, double size, int places, int dimzin, bool unitmode)
        {
            int feet = Int32Cast(size / 12.0);
            double inchValue = double.IsNaN(size) ? 0.0 : size - (double)feet * 12.0;
            string inches = DecimalOrScientific(inchValue, places, out bool isScientific);

            if (isScientific)
            {
                return Signed(negative, Scientific(double.IsNaN(size) ? 0.0 : size, places));
            }

            // AutoCAD detects inches rounding up to 12" by checking the first two characters ("12").
            if (inches.Length >= 2 && inches[0] == '1' && inches[1] == '2')
            {
                feet = unchecked(feet + 1);
                inches = Fixed(0.0, places);
            }

            string text = FeetAndInches(negative, feet, Zeros(inches, dimzin), !HasDigit(inches), dimzin, unitmode);
            return text.Length > MaxCompoundLength
                ? Signed(negative, Scientific(double.IsNaN(size) ? 0.0 : size, places))
                : text;
        }

        private static string Fractional(
            bool negative,
            double size,
            int power,
            int dimzin,
            bool feetAndInches,
            bool unitmode
        )
        {
            // AutoCAD shifts a 32-bit signed int by precision (wrapping mod 32, so prec 31 gives -2147483648 and prec 32 gives 1).
            int denominator = 1 << (power & 31);
            string join = unitmode ? "-" : " ";

            if (!feetAndInches)
            {
                int whole = Int32Cast(size);
                int numerator = Int32Cast((size - whole) * denominator + 0.5);

                if (denominator > 0 && numerator >= denominator)
                {
                    whole = unchecked(whole + 1);
                    numerator = 0;
                }

                ReduceFraction(ref numerator, ref denominator);
                string fraction = FormatFraction(numerator, denominator);
                string body =
                    numerator == 0 ? whole.ToString(CultureInfo.InvariantCulture)
                    : whole == 0 ? fraction
                    : whole.ToString(CultureInfo.InvariantCulture) + join + fraction;
                string text = Signed(negative, body);
                return text.Length > MaxCompoundLength
                    ? Signed(negative, Scientific(double.IsNaN(size) ? 0.0 : size, power))
                    : text;
            }

            int feet = Int32Cast(size / 12.0);
            double remaining = size - (double)feet * 12.0;
            int inches = Int32Cast(remaining);
            int archNumerator = Int32Cast((remaining - inches) * denominator + 0.5);

            if (denominator > 0 && archNumerator >= denominator)
            {
                archNumerator = 0;
                inches = unchecked(inches + 1);

                if (inches >= 12)
                {
                    inches = 0;
                    feet = unchecked(feet + 1);
                }
            }

            ReduceFraction(ref archNumerator, ref denominator);
            string archFraction = FormatFraction(archNumerator, denominator);
            bool feetShown = feet != 0 || (dimzin & 3) == 1 || (dimzin & 3) == 2;
            string inchText =
                archNumerator == 0 ? inches.ToString(CultureInfo.InvariantCulture)
                : inches == 0 && !feetShown ? archFraction
                : inches.ToString(CultureInfo.InvariantCulture) + join + archFraction;
            string archText = FeetAndInches(
                negative,
                feet,
                inchText,
                inches == 0 && archNumerator == 0,
                dimzin,
                unitmode
            );
            return archText.Length > MaxCompoundLength
                ? Signed(negative, Scientific(double.IsNaN(size) ? 0.0 : size, power))
                : archText;
        }

        private static void ReduceFraction(ref int numerator, ref int denominator)
        {
            while (numerator != 0 && (numerator & 1) == 0)
            {
                numerator /= 2;
                denominator /= 2;
            }
        }

        private static string FormatFraction(int numerator, int denominator) =>
            numerator.ToString(CultureInfo.InvariantCulture) + "/" + denominator.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Feet and inches as 1'-3.50" (or 1'3.50" when UNITMODE is 1): a zero feet is left out unless DIMZIN has its low bits 1
        /// or 2, a zero inches unless they are 1 or 3, and a number with both left out is its inches (0.00").
        /// </summary>
        private static string FeetAndInches(
            bool negative,
            int feet,
            string inches,
            bool inchesZero,
            int dimzin,
            bool unitmode
        )
        {
            int zeros = dimzin & 3;
            bool showFeet = feet != 0 || zeros == 1 || zeros == 2;
            bool showInches = !inchesZero || zeros == 1 || zeros == 3 || !showFeet;
            var text = new StringBuilder();

            if (negative && (feet != 0 || !inchesZero))
            {
                text.Append('-');
            }

            if (showFeet)
            {
                text.Append(feet.ToString(CultureInfo.InvariantCulture)).Append('\'');
            }

            if (showFeet && showInches && !unitmode)
            {
                text.Append('-');
            }

            if (showInches)
            {
                text.Append(inches).Append('"');
            }

            return text.ToString();
        }

        /// <summary>
        /// Decimal degrees, nought where they round up to a whole turn: 359.9951 degrees is 0.00.
        /// </summary>
        private static string Decimal(double degrees, int places, int dimzin)
        {
            string text = Fixed(degrees, places);
            return Zeros(double.Parse(text, CultureInfo.InvariantCulture) >= 360.0 ? Fixed(0.0, places) : text, dimzin);
        }

        /// <summary>
        /// Degrees as 29d, 28d39' or 28d38'52.4031": precision 0 adds 0.5 degrees, precisions 1 and 2 add 0.5/60 degrees
        /// before splitting degrees and minutes, and precision 3 and above split seconds sequentially from the fractional
        /// degrees and format through <see cref="Fixed"/> (clamped at <paramref name="maxSecondPlaces"/>, 13 for mode 1 and
        /// 9 for mode 4) so that half-unit rounding, high-precision digits and carries match AutoCAD 2021.
        /// </summary>
        private static string Degrees(double degrees, int precision, int maxSecondPlaces)
        {
            if (precision == 0)
            {
                int roundedDegrees = (int)Math.Floor(degrees + 0.5) % 360;
                return roundedDegrees.ToString(CultureInfo.InvariantCulture) + "d";
            }

            if (precision <= 2)
            {
                double rounded = degrees + 0.5 / 60.0;
                int roundedDegrees = (int)rounded;
                int roundedMinutes = (int)((rounded - roundedDegrees) * 60.0);

                if (roundedMinutes >= 60)
                {
                    roundedMinutes = 0;
                    roundedDegrees++;
                }

                return (roundedDegrees % 360).ToString(CultureInfo.InvariantCulture)
                    + "d"
                    + roundedMinutes.ToString(CultureInfo.InvariantCulture)
                    + "'";
            }

            int decimals = Math.Min(Math.Max(precision - 4, 0), maxSecondPlaces);
            int wholeDegrees = (int)degrees;
            double remainingMinutes = (degrees - wholeDegrees) * 60.0;
            int wholeMinutes = (int)remainingMinutes;
            double seconds;

            if (wholeMinutes >= 60)
            {
                wholeMinutes = 0;
                wholeDegrees = (wholeDegrees + 1) % 360;
                seconds = 0.0;
            }
            else
            {
                seconds = (remainingMinutes - wholeMinutes) * 60.0;
            }

            string secondText = Fixed(seconds, decimals);

            if (double.Parse(secondText, CultureInfo.InvariantCulture) >= 60.0)
            {
                secondText = Fixed(0.0, decimals);
                wholeMinutes++;

                if (wholeMinutes >= 60)
                {
                    wholeMinutes = 0;
                    wholeDegrees = (wholeDegrees + 1) % 360;
                }
            }

            return (wholeDegrees % 360).ToString(CultureInfo.InvariantCulture)
                + "d"
                + wholeMinutes.ToString(CultureInfo.InvariantCulture)
                + "'"
                + secondText
                + "\"";
        }

        /// <summary>
        /// A bearing: N or S, degrees from it, E or W; or one letter for east, north, west or south. From precision 1 on the letter
        /// stands where the bearing, rounded to the places the precision shows, is the quarter itself, as AutoCAD 2021 writes it:
        /// 0.0001 degrees above east is <c>E</c> to the second (<c>N 89d59'59.6" E</c> from precision 5), and 0.001 degrees is
        /// <c>N 89d59'56" E</c>; 0.0087 radians at precision 2 is <c>N 89d30' E</c>. At precision 0 AutoCAD 2021 writes a letter
        /// for east or west only where the bearing from north or south is from 89d30' up to, not counting, 89d31' (the rounding up
        /// to 90 degrees that leaves no whole minute over), and never one for north or south: 0.4985 degrees (0.0087 radians) is
        /// <c>E</c>, 0.4 degrees <c>N 90d E</c>, 0.5042 degrees (0.0088 radians) <c>N 89d E</c>, and the quarters themselves
        /// 0 <c>N 90d E</c>, pi/2 <c>N 0d W</c>, pi <c>S 90d W</c> and 3 pi/2 <c>S 0d E</c>, as measured on a scan of 0 to 360 degrees.
        /// </summary>
        private static string Surveyor(double turn, int precision, bool unitmode)
        {
            // The side is the raw bearing's own, as AutoCAD's: 3.14159265358979 (a hair under pi) is N 90d W and pi is S 90d W.
            bool north = turn < Math.PI;
            bool east = turn < HalfPi || turn >= ThreeHalfPi;
            double from = (north ? Math.Abs(HalfPi - turn) : Math.Abs(ThreeHalfPi - turn)) * RadiansToDegrees;
            string nsPrefix = north ? (unitmode ? "N" : "N ") : (unitmode ? "S" : "S ");
            string ewSuffix = east ? (unitmode ? "E" : " E") : (unitmode ? "W" : " W");

            if (precision == 0)
            {
                double rounded = from + 0.5;
                int wholeDegrees = (int)rounded;
                int wholeMinutes = (int)((rounded - wholeDegrees) * 60.0);

                if (wholeDegrees == 90 && wholeMinutes == 0)
                {
                    return east ? "E" : "W";
                }

                return nsPrefix + wholeDegrees.ToString(CultureInfo.InvariantCulture) + "d" + ewSuffix;
            }

            string bearing = Degrees(from, precision, SurveyorSecondPlaces);

            if (!HasDigit(bearing))
            {
                return north ? "N" : "S";
            }

            if (bearing.StartsWith("90d", StringComparison.Ordinal) && !HasDigit(bearing.Substring(3)))
            {
                return east ? "E" : "W";
            }

            return nsPrefix + bearing + ewSuffix;
        }
    }
}
