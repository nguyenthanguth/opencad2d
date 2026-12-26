using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// A DIESEL expression, as the field of a DieselExpression evaluates it (checked in AutoCAD 2021's console):
    /// <c>$(if,$(&gt;,2,1),yes,no)</c> is <c>yes</c>, <c>$(substr,hello,2,3)</c> is <c>ell</c>, <c>$(/,7,2)</c> is 3.5. It knows
    /// the functions +, -, *, /, =, &lt;, &gt;, &lt;=, &gt;=, !=, and, or, xor, eq, if, upper, strlen, substr, fix, rtos, angtos,
    /// edtime, getvar, getenv, index and eval. Where a call cannot be worked out it writes the words AutoCAD's DIESEL writes, with
    /// a space each side: a function it does not know gives <c>$(FOO)??</c> (<c>$(foo,1)</c> and <c>$(Foo)</c> too, the name in
    /// capitals and taken as typed, spaces included); a known one that is given too few arguments, too many (<c>eq</c>, <c>eval</c>
    /// and the comparisons take an exact count), a word where it needs a number (<c>$(+,1,abc)</c>, <c>$(=,a,a)</c>, <c>$(fix,)</c>), a
    /// system variable that does not exist, a division by nought, a negative index or a date no DateTime holds gives
    /// <c>$(STRLEN,??)</c>, <c>$(+,??)</c>, <c>$(GETVAR,??)</c>, <c>$(/,??)</c>, <c>$(INDEX,??)</c> or <c>$(EDTIME,??)</c>. A number is
    /// the longest one at the start of the text (<c>1abc</c> is 1), as AutoCAD reads it. <c>upper</c> and <c>substr</c> with no
    /// argument give an empty text, as AutoCAD's do. No argument can make it throw.
    /// </summary>
    internal sealed class CadDiesel
    {
        private readonly Func<string, string> _variable;
        private readonly DateTime _now;
        private readonly CultureInfo _culture;
        private int _depth;
        private int _calls;

        /// <summary>How deep expressions may nest, an <c>eval</c> of a text that evaluates itself again counting each time; beyond it the text is empty.</summary>
        private const int MaxDepth = 256;

        /// <summary>How many calls one expression may make in all, each <c>eval</c> that evaluates a text with two calls in it counting twice over; beyond it each call is empty, so a text that doubles itself ends at once.</summary>
        private const int MaxCalls = 100000;

        /// <summary>Makes an evaluator.</summary>
        /// <param name="variable">Gives the value of a system variable as text, null where there is no such variable (the call then gives the error text).</param>
        /// <param name="now">The time <c>$(getvar,date)</c> gives.</param>
        /// <param name="culture">The culture of the names of days and months.</param>
        internal CadDiesel(Func<string, string> variable, DateTime now, CultureInfo culture)
        {
            _variable = variable ?? (name => null);
            _now = now;
            _culture = culture ?? CultureInfo.InvariantCulture;
        }

        /// <summary>Gets whether a <c>getvar</c> named a variable the lookup could not give since the evaluator was made, so that the words hold the error text for it.</summary>
        internal bool VariableMissed { get; private set; }

        /// <summary>Evaluates the functions in a text, the rest of it left as it is.</summary>
        /// <param name="text">The expression.</param>
        /// <returns>The text with each function in it worked out.</returns>
        internal string Evaluate(string text) => Evaluate(text, out _);

        private string Evaluate(string text, out bool ok)
        {
            if (_depth >= MaxDepth)
            {
                ok = true;
                return string.Empty;
            }

            if (_depth == 0)
            {
                _calls = 0;
            }

            _depth++;

            try
            {
                return Run(text, out ok);
            }
            finally
            {
                _depth--;
            }
        }

        private string Run(string text, out bool ok)
        {
            var result = new StringBuilder();
            int at = 0;
            bool inQuote = false;

            while (at < text.Length)
            {
                if (inQuote)
                {
                    if (text[at] == '"')
                    {
                        if (at + 1 < text.Length && text[at + 1] == '"')
                        {
                            result.Append('"');
                            at += 2;
                        }
                        else
                        {
                            inQuote = false;
                            at++;
                        }
                    }
                    else
                    {
                        result.Append(text[at]);
                        at++;
                    }
                }
                else if (text[at] == '"')
                {
                    inQuote = true;
                    at++;
                }
                else if (text[at] == '$' && at + 1 < text.Length && text[at + 1] == '(')
                {
                    int close = Closing(text, at + 1);

                    if (close < 0)
                    {
                        result.Append(text, at, text.Length - at);
                        break;
                    }

                    result.Append(Call(text.Substring(at + 2, close - at - 2)));
                    at = close + 1;
                }
                else
                {
                    result.Append(text[at]);
                    at++;
                }
            }

            ok = !inQuote;
            return result.ToString();
        }

        /// <summary>Where the bracket that closes the one at an index stands, skipping quoted strings; -1 where none does.</summary>
        private static int Closing(string text, int open)
        {
            int depth = 0;
            bool inQuote = false;

            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '"')
                {
                    if (inQuote && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        i++;
                    }
                    else
                    {
                        inQuote = !inQuote;
                    }
                }
                else if (!inQuote)
                {
                    if (text[i] == '(')
                    {
                        depth++;
                    }
                    else if (text[i] == ')' && --depth == 0)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        /// <summary>The arguments of a call, cut at the commas outside brackets and quoted strings, with one layer of top-level argument quotes stripped as DIESEL's parser does before evaluating each argument.</summary>
        private static List<string> Split(string call)
        {
            var parts = new List<string>();
            var current = new StringBuilder();
            int depth = 0;
            bool inQuote = false;
            bool nestedQuote = false;

            for (int i = 0; i < call.Length; i++)
            {
                char ch = call[i];

                if (depth > 0)
                {
                    if (ch == '"')
                    {
                        if (nestedQuote && i + 1 < call.Length && call[i + 1] == '"')
                        {
                            current.Append("\"\"");
                            i++;
                        }
                        else
                        {
                            nestedQuote = !nestedQuote;
                            current.Append('"');
                        }
                    }
                    else
                    {
                        if (!nestedQuote)
                        {
                            if (ch == '(')
                            {
                                depth++;
                            }
                            else if (ch == ')')
                            {
                                depth--;
                            }
                        }

                        current.Append(ch);
                    }

                    continue;
                }

                if (inQuote)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < call.Length && call[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuote = false;
                        }
                    }
                    else
                    {
                        current.Append(ch);
                    }
                }
                else if (ch == '"')
                {
                    inQuote = true;
                }
                else if (ch == '(')
                {
                    depth++;
                    current.Append(ch);
                }
                else if (ch == ',')
                {
                    parts.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(ch);
                }
            }

            parts.Add(current.ToString());
            return parts;
        }

        private string Call(string call)
        {
            if (++_calls > MaxCalls)
            {
                return string.Empty;
            }

            List<string> parts = Split(call);

            // The name is taken as it stands, spaces and all: AutoCAD does not know " strlen" or "strlen ".
            string name = parts[0].ToLowerInvariant();
            int count = parts.Count - 1;

            // A condition is worked out first and only the branch taken after it.
            if (name == "if")
            {
                if (count < 2)
                {
                    return Error(name);
                }

                string condText = Evaluate(parts[1], out bool condOk);

                if (!condOk || !Integer(condText, out int condition))
                {
                    return Error(name);
                }

                if (condition != 0)
                {
                    string taken = Evaluate(parts[2], out bool ok);
                    return ok ? taken : Error(name);
                }

                if (count > 2)
                {
                    string fallback = Evaluate(parts[3], out bool ok);
                    return ok ? fallback : Error(name);
                }

                return string.Empty;
            }

            var args = new List<string>();

            for (int i = 1; i < parts.Count; i++)
            {
                string evaluated = Evaluate(parts[i], out bool ok);

                if (!ok)
                {
                    return Error(name);
                }

                args.Add(evaluated);
            }

            switch (name)
            {
                case "+":
                case "-":
                case "*":
                case "/":
                    return Arithmetic(name, args);
                case "=":
                case "<":
                case ">":
                case "<=":
                case ">=":
                case "!=":
                    return Compare(name, args);
                case "and":
                case "or":
                case "xor":
                    return Bits(name, args);
                case "eq":
                    return args.Count == 2
                        ? (string.Equals(args[0], args[1], StringComparison.Ordinal) ? "1" : "0")
                        : Error(name);
                case "upper":
                    return args.Count > 0 ? args[0].ToUpperInvariant() : string.Empty;
                case "strlen":
                    return args.Count > 0 ? args[0].Length.ToString(CultureInfo.InvariantCulture) : Error(name);
                case "substr":
                    return args.Count == 0 ? string.Empty : Substring(args);
                case "fix":
                    return args.Count > 0 && Number(args[0], out double fixer) ? Fix(fixer) : Error(name);
                case "rtos":
                    return Rtos(args);
                case "angtos":
                    return Angtos(args);
                case "edtime":
                    return args.Count > 1 && Number(args[0], out double julian) ? EdTime(julian, args[1]) : Error(name);
                case "getvar":
                    return args.Count > 0 ? Variable(args[0].TrimStart()) ?? Error(name) : Error(name);
                case "getenv":
                    return args.Count > 0 ? string.Empty : Error(name);
                case "index":
                    return Index(args);
                case "nth":
                    return Nth(args);
                case "eval":
                    return args.Count == 1 ? Evaluate(args[0]) : Error(name);
                default:
                    return " $(" + parts[0].ToUpperInvariant() + ")?? ";
            }
        }

        /// <summary>What AutoCAD's DIESEL writes where a function cannot be worked out: <c>$(INDEX,??)</c> with a space each side, the name in capitals.</summary>
        private static string Error(string name) => " $(" + name.ToUpperInvariant() + ",??) ";

        /// <summary>
        /// A number as AutoCAD's DIESEL reads one: the longest number at the start of the text after any spaces, the rest
        /// ignored, so <c>1abc</c> is 1, <c>1e+2</c> is 100 (an exponent has two digits: <c>1e400</c> is 1e40), <c>.5</c> is 0.5 and <c>0x10</c> is 0; a text with no number at its
        /// start (<c>abc</c>, <c>-</c>, <c>nan</c>, nothing) is not one.
        /// </summary>
        private static bool Number(string text, out double value)
        {
            value = 0.0;
            int at = 0;

            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }

            int start = at;

            if (at < text.Length && (text[at] == '+' || text[at] == '-'))
            {
                at++;
            }

            int digits = Digits(text, ref at);

            if (at < text.Length && text[at] == '.')
            {
                at++;
                digits += Digits(text, ref at);
            }

            if (digits == 0)
            {
                return false;
            }

            if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
            {
                int exponent = at + 1;

                if (exponent < text.Length && (text[exponent] == '+' || text[exponent] == '-'))
                {
                    exponent++;
                }

                // AutoCAD reads two digits of an exponent: 1e400 is 1e40 there, and the 0 after is no part of the number.
                int exponentStart = exponent;

                if (Digits(text, ref exponent) > 0)
                {
                    at = Math.Min(exponent, exponentStart + 2);
                }
            }

            return double.TryParse(
                    text.Substring(start, at - start),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value
                ) && !double.IsInfinity(value);
        }

        /// <summary>Moves past the ASCII digits from a place; how many there were.</summary>
        private static int Digits(string text, ref int at)
        {
            int first = at;

            while (at < text.Length && text[at] >= '0' && text[at] <= '9')
            {
                at++;
            }

            return at - first;
        }

        /// <summary>
        /// A whole number as AutoCAD's DIESEL reads one where it works on bits and conditions: the whole number at the start of
        /// the text after any spaces, in 32 bits as C's <c>strtol</c> gives it (<c>0x10</c> is 16, <c>010</c> is 8, <c>3000000000</c>
        /// wraps to -1294967296, <c>1e3</c> is 1); a text that does not start with a digit after its sign (<c>.5</c>, <c>abc</c>, nothing) is not one.
        /// </summary>
        private static bool Integer(string text, out int value)
        {
            value = 0;
            int at = 0;

            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }

            bool negative = at < text.Length && text[at] == '-';

            if (at < text.Length && (text[at] == '+' || text[at] == '-'))
            {
                at++;
            }

            if (at >= text.Length || text[at] < '0' || text[at] > '9')
            {
                return false;
            }

            int radix = 10;

            if (text[at] == '0')
            {
                if (at + 2 < text.Length && (text[at + 1] == 'x' || text[at + 1] == 'X') && HexValue(text[at + 2]) >= 0)
                {
                    radix = 16;
                    at += 2;
                }
                else
                {
                    radix = 8;
                }
            }

            long total = 0;

            for (; at < text.Length; at++)
            {
                int digit = HexValue(text[at]);

                if (digit < 0 || digit >= radix)
                {
                    break;
                }

                total = unchecked(total * radix + digit);
            }

            value = unchecked((int)(negative ? -total : total));
            return true;
        }

        private static int HexValue(char letter) =>
            letter >= '0' && letter <= '9' ? letter - '0'
            : letter >= 'a' && letter <= 'f' ? letter - 'a' + 10
            : letter >= 'A' && letter <= 'F' ? letter - 'A' + 10
            : -1;

        /// <summary>
        /// <c>$(fix,x)</c>: the whole part of a number; a number a 32-bit whole cannot hold gives -2147483648, as AutoCAD's does.
        /// </summary>
        private static string Fix(double value)
        {
            double whole = Math.Truncate(value);
            return whole >= 2147483648.0 || whole <= -2147483649.0
                ? "-2147483648"
                : ((int)whole).ToString(CultureInfo.InvariantCulture);
        }

        private static string Arithmetic(string name, List<string> args)
        {
            if (args.Count == 0)
            {
                return name == "*" ? "1" : "0";
            }

            if (!Number(args[0], out double total))
            {
                return Error(name);
            }

            for (int i = 1; i < args.Count; i++)
            {
                if (!Number(args[i], out double next))
                {
                    return Error(name);
                }

                switch (name)
                {
                    case "+":
                        total += next;
                        break;
                    case "-":
                        total -= next;
                        break;
                    case "*":
                        total *= next;
                        break;
                    default:
                        if (next == 0.0)
                        {
                            return Error(name);
                        }

                        total /= next;
                        break;
                }
            }

            // AutoCAD's DIESEL formats arithmetic results through rtos (decimal, 8 places, trailing zeros stripped):
            // overflows give 0.00000000E+99, NaN gives 0, exponents clamp to +-99, and 9999999999999998 gives 1.00000000E+16.
            return LispUnits.Rtos(total, 2, 8, 8);
        }

        /// <summary>The comparisons work on two numbers and nothing else: a word, or a count of arguments other than two, is the error text.</summary>
        private static string Compare(string name, List<string> args)
        {
            if (args.Count != 2 || !Number(args[0], out double x) || !Number(args[1], out double y))
            {
                return Error(name);
            }

            int order = x.CompareTo(y);
            bool result;

            switch (name)
            {
                case "=":
                    result = order == 0;
                    break;
                case "<":
                    result = order < 0;
                    break;
                case ">":
                    result = order > 0;
                    break;
                case "<=":
                    result = order <= 0;
                    break;
                case ">=":
                    result = order >= 0;
                    break;
                default:
                    result = order != 0;
                    break;
            }

            return result ? "1" : "0";
        }

        /// <summary><c>and</c>, <c>or</c> and <c>xor</c> work bit by bit on 32-bit wholes: <c>$(and,6,3)</c> is 2, <c>$(or,4,1)</c> is 5, <c>$(xor,6,3)</c> is 5.</summary>
        private static string Bits(string name, List<string> args)
        {
            if (args.Count == 0)
            {
                return name == "and" ? "1" : "0";
            }

            int result = 0;

            for (int i = 0; i < args.Count; i++)
            {
                if (!Integer(args[i], out int next))
                {
                    return Error(name);
                }

                result =
                    i == 0 ? next
                    : name == "and" ? result & next
                    : name == "or" ? result | next
                    : result ^ next;
            }

            return result.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary><c>$(substr,text,from,length)</c>: the letters from the place counted from one, to the end where no length is given.</summary>
        private static string Substring(List<string> args)
        {
            int count = 0;

            if (args.Count < 2 || !Integer(args[1], out int from) || (args.Count > 2 && !Integer(args[2], out count)))
            {
                return Error("substr");
            }

            if (from <= 0 || from > args[0].Length)
            {
                return string.Empty;
            }

            int start = from - 1;
            int length = args[0].Length - start;

            if (args.Count > 2)
            {
                length = Math.Max(0, Math.Min(length, count));
            }

            return args[0].Substring(start, length);
        }

        private string Rtos(List<string> args)
        {
            if (args.Count == 0 || !Number(args[0], out double value))
            {
                return Error("rtos");
            }

            int mode;

            if (args.Count > 1)
            {
                if (!Integer(args[1], out mode))
                {
                    return Error("rtos");
                }
            }
            else
            {
                mode = Setting("lunits", 2);
            }

            int precision;

            if (args.Count > 2)
            {
                if (!Integer(args[2], out precision))
                {
                    return Error("rtos");
                }
            }
            else
            {
                precision = Setting("luprec", 4);
            }

            if (mode == 0)
            {
                return Error("rtos");
            }

            int dimzin = Setting("dimzin", 0);

            // AutoCAD 2021's DIESEL rtos passes the mode straight to acdbRToS: a negative mode disables DIMZIN and uses its
            // magnitude (-1 scientific, -2 decimal, ..., -5 fractional), any mode past 5 falls through to architectural (4),
            // and a negative precision clamps to 0.
            if (mode < 0)
            {
                dimzin = 0;
                mode = mode == int.MinValue ? 4 : -mode;
            }

            if (mode > 5)
            {
                mode = 4;
            }

            if (precision < 0)
            {
                precision = 0;
            }

            return LispUnits.Rtos(value, mode, precision, dimzin);
        }

        /// <summary>An integer system variable for DIESEL defaults without tripping <see cref="VariableMissed"/>.</summary>
        private int Setting(string name, int fallback)
        {
            string raw = _variable(name);
            return raw != null && Integer(raw, out int value) ? value : fallback;
        }

        private string Angtos(List<string> args)
        {
            if (args.Count == 0 || !Number(args[0], out double radians))
            {
                return Error("angtos");
            }

            int mode;

            if (args.Count > 1)
            {
                if (!Integer(args[1], out mode))
                {
                    return Error("angtos");
                }
            }
            else
            {
                mode = Setting("aunits", 0);
            }

            int precision;

            if (args.Count > 2)
            {
                if (!Integer(args[2], out precision))
                {
                    return Error("angtos");
                }
            }
            else
            {
                precision = Setting("auprec", 4);
            }

            mode = Math.Max(0, Math.Min(4, mode));
            precision = Math.Max(0, Math.Min(15, precision));
            return LispUnits.Angtos(radians, mode, precision, Setting("dimzin", 0));
        }

        private static string Nth(List<string> args)
        {
            if (args.Count < 2 || !Integer(args[0], out int which) || which < 0 || which >= args.Count - 1)
            {
                return Error("nth");
            }

            return args[which + 1];
        }

        /// <summary>The system variable of a name as DIESEL writes it, the date as the Julian date of the time now; null where there is no such variable.</summary>
        private string Variable(string name)
        {
            if (string.Equals(name, "date", StringComparison.OrdinalIgnoreCase))
            {
                return CadDocumentTimes.Julian(_now);
            }

            string value = name.Length == 0 ? null : _variable(name);

            // A name AutoCAD has not is a mistyped one, which shows the error words; one it has and nothing here holds is missed.
            if (value == null && CadVariableNames.Contains(name))
            {
                VariableMissed = true;
            }

            return value;
        }

        private static readonly double MinDays = (DateTime.MinValue - new DateTime(1899, 12, 30)).TotalDays;
        private static readonly double MaxDays = (DateTime.MaxValue - new DateTime(1899, 12, 30)).TotalDays;

        /// <summary>The time of a Julian date, as <see cref="CadDocumentTimes.JulianDay"/> gives one.</summary>
        internal static DateTime FromJulian(double julian) => new DateTime(1899, 12, 30).AddDays(julian - 2415019.0);

        private static string Index(List<string> args)
        {
            if (args.Count < 2 || !Number(args[0], out double at) || at < 0.0)
            {
                return Error("index");
            }

            // Compared as a double: (int)1e20 is int.MinValue, which passes a test against the length and then indexes the array.
            string[] items = args[1].Split(',');
            return at < items.Length ? items[(int)at] : string.Empty;
        }

        /// <summary>
        /// <c>$(edtime,date,picture)</c>: the picture's letters worked out from a Julian date: YYYY, YY, MONTH, MON, MO, M, DDDD,
        /// DDD, DD, D, HH, H, MM (minutes), SS, AM/PM; the rest as it stands.
        /// </summary>
        private string EdTime(double julian, string picture)
        {
            DateTime time;

            if (julian == 0.0)
            {
                // AutoCAD DIESEL convention: $(edtime,0,...) formats the current date and time.
                time = _now;
            }
            else
            {
                // A date DateTime cannot hold (AutoCAD writes year -4712 and month 00 for one) is an error here, not an exception.
                double days = julian - 2415019.0;

                if (!(days >= MinDays && days <= MaxDays))
                {
                    return Error("edtime");
                }

                try
                {
                    time = FromJulian(julian);
                }
                catch (ArgumentOutOfRangeException)
                {
                    // The limits above are doubles, which round to a day past the last one DateTime holds (and to the millisecond on
                    // .NET Framework): a date on the edge is out of range only when it is added.
                    return Error("edtime");
                }
            }

            string[] tokens =
            {
                "YYYY",
                "MONTH",
                "AM/PM",
                "DDDD",
                "MSEC",
                "A/P",
                "YY",
                "MON",
                "DDD",
                "MO",
                "DD",
                "HH",
                "SS",
                "MM",
                "M",
                "D",
                "H",
            };
            bool twelveHour = HasMeridiem(picture, tokens);
            int hour12 = time.Hour % 12;

            if (hour12 == 0)
            {
                hour12 = 12;
            }

            var text = new StringBuilder();
            int at = 0;

            while (at < picture.Length)
            {
                string matched = MatchEdTimeToken(picture, at, tokens);

                if (matched == null)
                {
                    text.Append(picture[at]);
                    at++;
                    continue;
                }

                int tokenStart = at;
                at += matched.Length;

                switch (matched)
                {
                    case "YYYY":
                        text.Append(time.Year.ToString("0000", CultureInfo.InvariantCulture));
                        break;
                    case "YY":
                        text.Append((time.Year % 100).ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case "MONTH":
                        text.Append(_culture.DateTimeFormat.GetMonthName(time.Month));
                        break;
                    case "MON":
                        text.Append(_culture.DateTimeFormat.GetAbbreviatedMonthName(time.Month));
                        break;
                    case "MO":
                        text.Append(time.Month.ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case "M":
                        text.Append(time.Month.ToString(CultureInfo.InvariantCulture));
                        break;
                    case "DDDD":
                        text.Append(_culture.DateTimeFormat.GetDayName(time.DayOfWeek));
                        break;
                    case "DDD":
                        text.Append(_culture.DateTimeFormat.GetAbbreviatedDayName(time.DayOfWeek));
                        break;
                    case "DD":
                        text.Append(time.Day.ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case "D":
                        text.Append(time.Day.ToString(CultureInfo.InvariantCulture));
                        break;
                    case "HH":
                        text.Append((twelveHour ? hour12 : time.Hour).ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case "H":
                        text.Append((twelveHour ? hour12 : time.Hour).ToString(CultureInfo.InvariantCulture));
                        break;
                    case "MM":
                        text.Append(time.Minute.ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case "SS":
                        text.Append(time.Second.ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case "MSEC":
                        text.Append(time.Millisecond.ToString("000", CultureInfo.InvariantCulture));
                        break;
                    case "A/P":
                        bool shortLower = char.IsLower(picture[tokenStart]);
                        text.Append(time.Hour < 12 ? (shortLower ? "a" : "A") : (shortLower ? "p" : "P"));
                        break;
                    default:
                        bool lower = char.IsLower(picture[tokenStart]);
                        text.Append(time.Hour < 12 ? (lower ? "am" : "AM") : (lower ? "pm" : "PM"));
                        break;
                }
            }

            return text.ToString();
        }

        private static string MatchEdTimeToken(string picture, int at, string[] tokens)
        {
            foreach (string token in tokens)
            {
                if (string.Compare(picture, at, token, 0, token.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return token;
                }
            }

            return null;
        }

        private static bool HasMeridiem(string picture, string[] tokens)
        {
            for (int at = 0; at < picture.Length; )
            {
                string matched = MatchEdTimeToken(picture, at, tokens);

                if (matched == "AM/PM" || matched == "A/P")
                {
                    return true;
                }

                at += matched == null ? 1 : matched.Length;
            }

            return false;
        }
    }
}
