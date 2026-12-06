using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenCAD2D.Lisp
{
    public sealed partial class LispInterpreter
    {
        private void RegisterStrings()
        {
            Define("STRCAT", 0, -1, Strcat);
            Define("SUBSTR", 2, 3, Substr);
            Define("STRLEN", 0, -1, Strlen);
            Define("STRCASE", 1, 2, a => Strcase(Str(a[0]), a.Length > 1 && a[1] != null));
            Define("ASCII", 1, 1, a => Ascii(Str(a[0])));
            Define("CHR", 1, 1, a => Chr(Int(a[0])));
            Define("ATOI", 1, 1, a => Atoi(Str(a[0])));
            Define("ATOF", 1, 1, a => Atof(Str(a[0])));
            Define("ITOA", 1, 1, a => Int(a[0]).ToString(CultureInfo.InvariantCulture));
            Define("VL-SYMBOL-NAME", 1, 1, a => a[0] is LispSymbol s ? s.Name : throw TypeError("symbolp", a[0]));
            Define("VL-PRINC-TO-STRING", 1, 1, a => NormalizePrincNewLines(Print(a[0], false)));
            Define("VL-PRIN1-TO-STRING", 1, 1, a => Print(a[0], true));
            Define("WCMATCH", 2, 2, a => Bool(WildcardMatch(Str(a[0]), Str(a[1]))));
            Define("SNVALID", 1, 2, SnValid);
            Define("ACAD_STRLSORT", 1, 1, StringListSort);
            Define("XSTRCASE", 1, 1, a => Str(a[0]).ToUpperInvariant());
            RegisterVlLists();
            RegisterVlStrings();
        }

        /// <summary>
        /// <c>(wcmatch text pattern)</c>: T when the text matches a pattern, which may be several separated by commas, nil when
        /// it does not. <c>#</c> is one digit, <c>@</c> one letter, <c>.</c> one character that is neither, <c>?</c> any one
        /// character, <c>*</c> any run of characters, <c>[abc]</c> and <c>[a-z]</c> one of those, <c>[~abc]</c> one that is not,
        /// a <c>~</c> at the start of a pattern means anything but it, and a reverse quote makes the next character itself.
        /// The comparison is case-sensitive.
        /// </summary>
        internal static bool WildcardMatch(string text, string patterns)
        {
            var current = new StringBuilder();

            for (int i = 0; i <= patterns.Length; i++)
            {
                bool end = i == patterns.Length;
                char c = end ? ',' : patterns[i];

                if (!end && c == '`' && i + 1 < patterns.Length)
                {
                    current.Append(c).Append(patterns[++i]);
                    continue;
                }

                if (c == ',')
                {
                    string pattern = current.ToString();
                    current.Clear();
                    bool negated = pattern.StartsWith("~", StringComparison.Ordinal);
                    bool matched = WildcardAt(text, 0, negated ? pattern.Substring(1) : pattern, 0);

                    if (matched != negated)
                    {
                        return true;
                    }
                }
                else
                {
                    current.Append(c);
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the text from <paramref name="t"/> matches the pattern from <paramref name="p"/>. Every element of a pattern but
        /// <c>*</c> takes exactly one character, so a <c>*</c> need only go back to the last one: the text is read once for each
        /// place that star can start, not once for each way the stars can split it, and a pattern of six stars on 200 characters
        /// is answered at once.
        /// </summary>
        private static bool WildcardAt(string text, int t, string pattern, int p)
        {
            int starPattern = -1;
            int starText = 0;

            while (true)
            {
                if (p < pattern.Length && pattern[p] == '*')
                {
                    while (p < pattern.Length && pattern[p] == '*')
                    {
                        p++;
                    }

                    if (p == pattern.Length)
                    {
                        return true;
                    }

                    starPattern = p;
                    starText = t;
                    continue;
                }

                if (p == pattern.Length)
                {
                    if (t == text.Length)
                    {
                        return true;
                    }
                }
                else if (t < text.Length)
                {
                    int next = p;

                    if (MatchesOne(text[t], pattern, ref next))
                    {
                        p = next;
                        t++;
                        continue;
                    }
                }

                // No match here: the last star takes one more character, or there is no star to do it.
                if (starPattern < 0 || starText >= text.Length)
                {
                    return false;
                }

                starText++;
                t = starText;
                p = starPattern;
            }
        }

        /// <summary>
        /// Whether a character is the one the element of a pattern at <paramref name="p"/> (not a <c>*</c>) stands for; on return
        /// <paramref name="p"/> is the place after the element, the whole set of a <c>[...]</c> or the quoted character of a reverse quote.
        /// </summary>
        private static bool MatchesOne(char ch, string pattern, ref int p)
        {
            char c = pattern[p];
            bool matches;

            switch (c)
            {
                case '?':
                    matches = true;
                    break;
                case '#':
                    matches = ch >= '0' && ch <= '9';
                    break;
                case '@':
                    matches = char.IsLetter(ch);
                    break;
                case '.':
                    matches = !char.IsLetterOrDigit(ch);
                    break;
                case '`':
                    if (p + 1 < pattern.Length)
                    {
                        p++;
                    }

                    matches = ch == pattern[p];
                    break;
                case '[':
                    int setStart = p + 1;

                    if (setStart < pattern.Length && pattern[setStart] == '~')
                    {
                        setStart++;
                    }

                    if (setStart < pattern.Length && pattern[setStart] == ']')
                    {
                        setStart++;
                    }

                    int close = setStart < pattern.Length ? pattern.IndexOf(']', setStart) : -1;

                    if (close < 0)
                    {
                        return false;
                    }
                    else
                    {
                        matches = InSet(ch, pattern.Substring(p + 1, close - p - 1));
                        p = close;
                    }

                    break;
                default:
                    matches = ch == c;
                    break;
            }

            p++;
            return matches;
        }

        private static bool InSet(char ch, string set)
        {
            bool negated = set.StartsWith("~", StringComparison.Ordinal);
            int i = negated ? 1 : 0;
            bool found = false;

            while (i < set.Length)
            {
                if (i + 2 < set.Length && set[i + 1] == '-')
                {
                    found |= ch >= set[i] && ch <= set[i + 2];
                    i += 3;
                }
                else
                {
                    found |= ch == set[i];
                    i++;
                }
            }

            return found != negated;
        }

        private static object Strcat(object[] arguments)
        {
            var builder = new StringBuilder();

            foreach (object argument in arguments)
            {
                builder.Append(Str(argument));
            }

            return builder.ToString();
        }

        /// <summary>
        /// <c>(substr text start [length])</c>, the start counted from 1. A start below 1 or a negative length is an error; a
        /// start past the end, or a length past it, is cut to what is there.
        /// </summary>
        private static object Substr(object[] a)
        {
            string text = Str(a[0]);
            int start = Int(a[1]);

            if (start < 1)
            {
                throw new LispException("bad argument value: positive " + Inv(start));
            }

            int length = text.Length;

            if (a.Length > 2 && a[2] != null)
            {
                length = Int(a[2]);

                if (length < 0)
                {
                    throw new LispException("bad argument value: non-negative: " + Inv(length));
                }
            }

            if (start > text.Length)
            {
                return "";
            }

            return text.Substring(start - 1, Math.Min(length, text.Length - start + 1));
        }

        /// <summary>The length of its arguments added together, as AutoCAD does: <c>(strlen "abc" "de")</c> is 5.</summary>
        private static object Strlen(object[] arguments)
        {
            int total = 0;

            foreach (object argument in arguments)
            {
                total += Str(argument).Length;
            }

            return total;
        }

        private static object Strcase(string text, bool lower) =>
            lower ? text.ToLowerInvariant() : text.ToUpperInvariant();

        private static object Ascii(string text) => text.Length == 0 ? 0 : (int)text[0];

        /// <summary>The character with a code from 1 to 65535 (a .NET character, as strings are); any other code gives the empty string.</summary>
        private static object Chr(int code) => code >= 1 && code <= char.MaxValue ? ((char)code).ToString() : "";

        /// <summary>
        /// <c>atoi</c> as C's does: leading spaces, a sign, and the digits up to the first other character. A number past 32 bits
        /// stops at the largest, 2147483647, and -2147483647.
        /// </summary>
        private static object Atoi(string text)
        {
            int i = 0;

            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            bool negative = false;

            if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            {
                negative = text[i] == '-';
                i++;
            }

            long value = 0;

            while (i < text.Length && text[i] >= '0' && text[i] <= '9')
            {
                value = Math.Min(value * 10 + (text[i] - '0'), 2147483647L);
                i++;
            }

            return (int)(negative ? -value : value);
        }

        /// <summary>
        /// <c>atof</c> as C's does: leading spaces, a sign, digits, a point and digits, an exponent when digits follow it; the
        /// text after that is ignored, and a number too large for a double is 0.0.
        /// </summary>
        private static object Atof(string text)
        {
            int i = 0;

            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            int start = i;
            bool negative = false;

            if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            {
                negative = text[i] == '-';
                i++;
            }

            if (i + 3 <= text.Length)
            {
                if (string.Compare(text, i, "inf", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return negative ? double.NegativeInfinity : double.PositiveInfinity;
                }

                if (string.Compare(text, i, "nan", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return BitConverter.Int64BitsToDouble(
                        negative ? unchecked((long)0xFFF8000000000001UL) : 0x7FF8000000000000L
                    );
                }
            }

            if (i + 2 <= text.Length && text[i] == '0' && (text[i + 1] == 'x' || text[i + 1] == 'X'))
            {
                return ParseHexReal(text, i + 2, negative);
            }

            int digits = 0;

            while (i < text.Length && text[i] >= '0' && text[i] <= '9')
            {
                i++;
                digits++;
            }

            if (i < text.Length && text[i] == '.')
            {
                i++;

                while (i < text.Length && text[i] >= '0' && text[i] <= '9')
                {
                    i++;
                    digits++;
                }
            }

            if (digits == 0)
            {
                return 0.0;
            }

            if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
            {
                int j = i + 1;

                if (j < text.Length && (text[j] == '+' || text[j] == '-'))
                {
                    j++;
                }

                int exponentStart = j;

                while (j < text.Length && text[j] >= '0' && text[j] <= '9')
                {
                    j++;
                }

                if (j > exponentStart)
                {
                    i = j;
                }
            }

            return LispReader.ParseReal(text.Substring(start, i - start));
        }

        private static double ParseHexReal(string text, int i, bool negative)
        {
            ulong mantissa = 0;
            int significant = 0;
            int extraIntDigits = 0;
            int usedFracDigits = 0;
            bool anyDigits = false;

            while (i < text.Length && TryHexDigit(text[i], out int d))
            {
                anyDigits = true;

                if (significant == 0 && d == 0) { }
                else if (significant < 15)
                {
                    mantissa = (mantissa << 4) | (uint)d;
                    significant++;
                }
                else
                {
                    extraIntDigits++;
                }

                i++;
            }

            if (i < text.Length && text[i] == '.')
            {
                i++;

                while (i < text.Length && TryHexDigit(text[i], out int d))
                {
                    anyDigits = true;

                    if (significant == 0 && d == 0)
                    {
                        usedFracDigits++;
                    }
                    else if (significant < 15)
                    {
                        mantissa = (mantissa << 4) | (uint)d;
                        significant++;
                        usedFracDigits++;
                    }

                    i++;
                }
            }

            if (!anyDigits)
            {
                return 0.0;
            }

            if (mantissa == 0)
            {
                return 0.0;
            }

            long exponent = 0;

            if (i < text.Length && (text[i] == 'p' || text[i] == 'P'))
            {
                int j = i + 1;
                bool expNegative = false;

                if (j < text.Length && (text[j] == '+' || text[j] == '-'))
                {
                    expNegative = text[j] == '-';
                    j++;
                }

                int expStart = j;
                long expValue = 0;

                while (j < text.Length && text[j] >= '0' && text[j] <= '9')
                {
                    if (expValue < 1000000L)
                    {
                        expValue = expValue * 10 + (text[j] - '0');
                    }

                    j++;
                }

                if (j > expStart)
                {
                    exponent = expNegative ? -expValue : expValue;
                }
            }

            long bitShift = exponent + (long)extraIntDigits * 4L - (long)usedFracDigits * 4L;
            double result = mantissa;

            while (bitShift > 512)
            {
                result *= Math.Pow(2.0, 512);
                bitShift -= 512;

                if (double.IsInfinity(result))
                {
                    return 0.0;
                }
            }

            while (bitShift < -512)
            {
                result *= Math.Pow(2.0, -512);
                bitShift += 512;

                if (result == 0.0)
                {
                    break;
                }
            }

            if (bitShift != 0 && result != 0.0)
            {
                result *= Math.Pow(2.0, bitShift);
            }

            if (double.IsInfinity(result))
            {
                return 0.0;
            }

            return negative ? -result : result;
        }

        private static bool TryHexDigit(char c, out int value)
        {
            if (c >= '0' && c <= '9')
            {
                value = c - '0';
                return true;
            }

            if (c >= 'a' && c <= 'f')
            {
                value = c - 'a' + 10;
                return true;
            }

            if (c >= 'A' && c <= 'F')
            {
                value = c - 'A' + 10;
                return true;
            }

            value = 0;
            return false;
        }

        /// <summary>Converts lone LF (<c>\n</c>) to CRLF (<c>\r\n</c>) without doubling existing CRLF, matching AutoCAD 2021's <c>vl-princ-to-string</c>.</summary>
        private static string NormalizePrincNewLines(string text)
        {
            if (text.IndexOf('\n') < 0)
            {
                return text;
            }

            var builder = new StringBuilder(text.Length + 8);

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (c == '\n' && (i == 0 || text[i - 1] != '\r'))
                {
                    builder.Append('\r');
                }

                builder.Append(c);
            }

            return builder.ToString();
        }

        #region Names and sorting

        // The characters AutoCAD 2021 refuses in a name (probe g3b: every code from 1 to 255 in the middle of a name): the
        // controls, the quote, * , / : ; < = > ? \ and the reverse quote, and the C1 block of the ANSI code page, which in the
        // text of the interpreter is the letters and signs Windows-1252 puts at 128 to 159.
        private const string NameRefused = "\"*,/:;<=>?\\`\u007f";
        private const string Ansi128To159 =
            "\u20ac\u201a\u0192\u201e\u2026\u2020\u2021\u02c6\u2030\u0160\u2039\u0152\u017d\u2018\u2019\u201c\u201d\u2022\u2013\u2014\u02dc\u2122\u0161\u203a\u0153\u017e\u0178";

        /// <summary>
        /// <c>(snvalid name [bar])</c>: T when the text is a name a symbol table takes: not empty, not starting or ending in a
        /// space, and with none of the characters <c>" * , / : ; &lt; = &gt; ? \ `</c>, a control character or the characters at
        /// 128 to 159 of the ANSI code page. A vertical bar is refused unless the second argument is a number other than 0, which
        /// lets it stand inside the name but not at its start or end (<c>a|b</c> is a name of an xref's layer). nil as the second
        /// argument is 0.
        /// </summary>
        private object SnValid(object[] a)
        {
            string name = Str(a[0]);
            bool bar = a.Length > 1 && a[1] != null && Int(a[1]) != 0;

            if (name.Length == 0 || name[0] == ' ' || name[name.Length - 1] == ' ')
            {
                return null;
            }

            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];

                if (c == '|')
                {
                    if (!bar || i == 0 || i == name.Length - 1)
                    {
                        return null;
                    }
                }
                else if (
                    c < ' '
                    || NameRefused.IndexOf(c) >= 0
                    || (c >= '\u0080' && c <= '\u009f')
                    || Ansi128To159.IndexOf(c) >= 0
                )
                {
                    return null;
                }
            }

            return _true;
        }

        /// <summary>
        /// <c>(acad_strlsort list)</c>: the strings of the list sorted by the characters compared as lower case, one code after
        /// the other (so <c>_</c> comes before <c>a</c> and <c>1</c> before <c>_</c>); strings that differ only in case stand in
        /// the reverse of the order they were given in (AutoCAD 2021, probe g3b: <c>("b" "a" "C" "c" "A")</c> gives
        /// <c>("A" "a" "b" "c" "C")</c>). A list holding anything but strings gives nil.
        /// </summary>
        private object StringListSort(object[] a)
        {
            if (a[0] != null && !(a[0] is LispCons))
            {
                throw TypeError("listp", a[0]);
            }

            var entries = new List<KeyValuePair<string, int>>();
            object cell = a[0];
            int index = 0;

            while (cell is LispCons cons)
            {
                if (!(cons.Car is string text))
                {
                    return null;
                }

                entries.Add(new KeyValuePair<string, int>(text, index++));
                cell = cons.Cdr;
            }

            if (cell != null)
            {
                return null;
            }

            entries.Sort(
                (x, y) =>
                {
                    int order = string.CompareOrdinal(x.Key.ToLowerInvariant(), y.Key.ToLowerInvariant());
                    return order != 0 ? order : y.Value.CompareTo(x.Value);
                }
            );

            var sorted = new List<object>();

            foreach (KeyValuePair<string, int> entry in entries)
            {
                sorted.Add(entry.Key);
            }

            return ListOf(sorted);
        }

        #endregion
    }
}
