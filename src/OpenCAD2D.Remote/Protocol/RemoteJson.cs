using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// A JSON object: its members in the order they were set, so that a message is written the same way every time. A
    /// member is a string, a number (<see cref="long"/> or <see cref="double"/>), a bool, null, a <see cref="JsonArray"/> or
    /// another <see cref="JsonObject"/>.
    /// </summary>
    internal sealed class JsonObject
    {
        private const int IndexThreshold = 8;
        private readonly List<KeyValuePair<string, object>> _members = new List<KeyValuePair<string, object>>();
        private Dictionary<string, int> _index;

        /// <summary>Sets a member, replacing the one of the name; returns the object, so that a message is built in one chain.</summary>
        public JsonObject Set(string name, object value)
        {
            if (_index != null && name != null)
            {
                if (_index.TryGetValue(name, out int existing))
                {
                    _members[existing] = new KeyValuePair<string, object>(name, value);
                    return this;
                }

                _index[name] = _members.Count;
                _members.Add(new KeyValuePair<string, object>(name, value));
                return this;
            }

            for (int i = 0; i < _members.Count; i++)
            {
                if (string.Equals(_members[i].Key, name, StringComparison.Ordinal))
                {
                    _members[i] = new KeyValuePair<string, object>(name, value);
                    return this;
                }
            }

            if (_index == null && _members.Count >= IndexThreshold)
            {
                _index = new Dictionary<string, int>(_members.Count + 1, StringComparer.Ordinal);

                for (int i = 0; i < _members.Count; i++)
                {
                    if (_members[i].Key != null)
                    {
                        _index[_members[i].Key] = i;
                    }
                }
            }

            if (_index != null && name != null)
            {
                _index[name] = _members.Count;
            }

            _members.Add(new KeyValuePair<string, object>(name, value));
            return this;
        }

        /// <summary>Removes a member by exact name; returns whether one was present.</summary>
        public bool Remove(string name)
        {
            if (_index != null && name != null)
            {
                if (!_index.TryGetValue(name, out int at))
                {
                    return false;
                }

                _members.RemoveAt(at);
                _index.Remove(name);

                for (int j = at; j < _members.Count; j++)
                {
                    if (_members[j].Key != null)
                    {
                        _index[_members[j].Key] = j;
                    }
                }

                return true;
            }

            for (int i = 0; i < _members.Count; i++)
            {
                if (string.Equals(_members[i].Key, name, StringComparison.Ordinal))
                {
                    _members.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Returns whether a member of the exact name exists (even when its value is null).</summary>
        public bool ContainsKey(string name)
        {
            if (_index != null && name != null)
            {
                return _index.ContainsKey(name);
            }

            for (int i = 0; i < _members.Count; i++)
            {
                if (string.Equals(_members[i].Key, name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Gets the members in the order they were set.</summary>
        public IReadOnlyList<KeyValuePair<string, object>> Members => _members;

        /// <summary>Gets a member, or null where there is none.</summary>
        public object Get(string name)
        {
            if (_index != null && name != null)
            {
                return _index.TryGetValue(name, out int at) ? _members[at].Value : null;
            }

            foreach (KeyValuePair<string, object> member in _members)
            {
                if (string.Equals(member.Key, name, StringComparison.Ordinal))
                {
                    return member.Value;
                }
            }

            return null;
        }

        /// <summary>Gets a string member; null where there is none or it is no string.</summary>
        public string GetString(string name) => Get(name) as string;

        /// <summary>Converts a JSON number value (<see cref="long"/>, <see cref="int"/> or <see cref="double"/>) to <see cref="long"/>, clamping out-of-range doubles instead of wrapping.</summary>
        internal static long ToLong(object value, long fallback = 0)
        {
            if (value is long whole)
            {
                return whole;
            }

            if (value is int small)
            {
                return small;
            }

            if (value is double real)
            {
                if (double.IsNaN(real))
                {
                    return fallback;
                }

                // (double)long.MaxValue rounds up to 2^63 (9223372036854775808.0), where (long)real wraps to long.MinValue.
                if (real >= 9223372036854775808.0)
                {
                    return long.MaxValue;
                }

                if (real <= -9223372036854775808.0)
                {
                    return long.MinValue;
                }

                return (long)real;
            }

            return fallback;
        }

        /// <summary>Clamps a <see cref="long"/> to the <see cref="int"/> range without wrapping.</summary>
        internal static int ClampInt(long value) =>
            value > int.MaxValue ? int.MaxValue
            : value < int.MinValue ? int.MinValue
            : (int)value;

        /// <summary>Gets a whole-number member; the fallback where there is none.</summary>
        public long GetLong(string name, long fallback = 0) => ToLong(Get(name), fallback);

        /// <summary>Gets a 32-bit whole-number member clamped to <see cref="int"/> bounds; the fallback where there is none.</summary>
        public int GetInt(string name, int fallback = 0) => ClampInt(ToLong(Get(name), fallback));

        /// <summary>Gets a number member, whole or not; the fallback where there is none.</summary>
        public double GetDouble(string name, double fallback = 0.0)
        {
            object value = Get(name);
            return value is double real ? real
                : value is long whole ? whole
                : value is int small ? small
                : fallback;
        }

        /// <summary>Gets a bool member; the fallback where there is none.</summary>
        public bool GetBool(string name, bool fallback = false) => Get(name) is bool flag ? flag : fallback;

        /// <summary>Gets an array member; an empty array where there is none.</summary>
        public JsonArray GetArray(string name) => Get(name) as JsonArray ?? new JsonArray();

        /// <summary>Gets an object member; null where there is none.</summary>
        public JsonObject GetObject(string name) => Get(name) as JsonObject;
    }

    /// <summary>A JSON array.</summary>
    internal sealed class JsonArray : List<object>
    {
        /// <summary>Makes an empty array.</summary>
        public JsonArray() { }

        /// <summary>Makes an array of the items.</summary>
        public JsonArray(IEnumerable<object> items)
            : base(items) { }
    }

    /// <summary>
    /// The JSON the remote channel speaks, written and read here and by nothing else: objects, arrays, strings, whole
    /// numbers and doubles, true, false and null, with no comments and no trailing commas. Written without spaces, in
    /// UTF-8; a double is written in the round-trip form, so that a coordinate comes back as it went.
    /// </summary>
    internal static class RemoteJson
    {
        /// <summary>
        /// The deepest nesting of objects and arrays <see cref="Parse"/> takes, 256: no message or file of the app nests more
        /// than about ten, and a reader that recursed without a limit would end the whole app on a stack overflow.
        /// </summary>
        public const int MaxDepth = 256;

        /// <summary>Writes a value as JSON text.</summary>
        public static string Write(object value)
        {
            var text = new StringBuilder();
            WriteValue(text, value, 0);
            return text.ToString();
        }

        /// <summary>
        /// Writes a finite double as a text that reads back to that very double on either runtime. On .NET Core that is the
        /// round-trip form <c>"R"</c>; .NET Framework's own does not always read back (48 of 1 000 000 coordinates, as
        /// 0.84551240822557006, are a unit in the last place off on .NET 8), so there the first of 15, 16 and 17 digits that
        /// reads back through <see cref="Parse"/> is written.
        /// </summary>
        /// <param name="value">The number.</param>
        /// <returns>The text, with a point and no group separator.</returns>
        public static string Number(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentException("A number in a message has to be finite.", nameof(value));
            }

            return RemoteNumbers.Write(value);
        }

        /// <summary>Reads JSON text into a value.</summary>
        /// <exception cref="FormatException">Thrown when the text is not JSON this reader takes.</exception>
        public static object Parse(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            int at = 0;
            object value = ReadValue(text, ref at, 0);
            Skip(text, ref at);

            if (at != text.Length)
            {
                throw new FormatException("Unexpected text after the JSON value, at " + at + ".");
            }

            return value;
        }

        private static void WriteValue(StringBuilder text, object value, int depth)
        {
            switch (value)
            {
                case null:
                    text.Append("null");
                    break;
                case string s:
                    WriteString(text, s);
                    break;
                case bool b:
                    text.Append(b ? "true" : "false");
                    break;
                case int i:
                    text.Append(i.ToString(CultureInfo.InvariantCulture));
                    break;
                case long l:
                    text.Append(l.ToString(CultureInfo.InvariantCulture));
                    break;
                case double d:
                    text.Append(Number(d));
                    break;
                case JsonObject o:
                    if (depth >= MaxDepth)
                    {
                        throw new InvalidOperationException(
                            "The JSON value nests deeper than " + MaxDepth + " levels."
                        );
                    }

                    text.Append('{');

                    for (int m = 0; m < o.Members.Count; m++)
                    {
                        if (m > 0)
                        {
                            text.Append(',');
                        }

                        WriteString(text, o.Members[m].Key);
                        text.Append(':');
                        WriteValue(text, o.Members[m].Value, depth + 1);
                    }

                    text.Append('}');
                    break;
                case JsonArray a:
                    if (depth >= MaxDepth)
                    {
                        throw new InvalidOperationException(
                            "The JSON value nests deeper than " + MaxDepth + " levels."
                        );
                    }

                    text.Append('[');

                    for (int n = 0; n < a.Count; n++)
                    {
                        if (n > 0)
                        {
                            text.Append(',');
                        }

                        WriteValue(text, a[n], depth + 1);
                    }

                    text.Append(']');
                    break;
                default:
                    throw new ArgumentException("A " + value.GetType().Name + " has no JSON form.");
            }
        }

        private static void WriteString(StringBuilder text, string value)
        {
            text.Append('"');

            foreach (char c in value)
            {
                switch (c)
                {
                    case '"':
                        text.Append("\\\"");
                        break;
                    case '\\':
                        text.Append("\\\\");
                        break;
                    case '\n':
                        text.Append("\\n");
                        break;
                    case '\r':
                        text.Append("\\r");
                        break;
                    case '\t':
                        text.Append("\\t");
                        break;
                    default:
                        if (c < ' ')
                        {
                            text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            text.Append(c);
                        }

                        break;
                }
            }

            text.Append('"');
        }

        private static void Skip(string text, ref int at)
        {
            while (at < text.Length && (text[at] == ' ' || text[at] == '\n' || text[at] == '\r' || text[at] == '\t'))
            {
                at++;
            }
        }

        private static object ReadValue(string text, ref int at, int depth)
        {
            Skip(text, ref at);

            if (at >= text.Length)
            {
                throw new FormatException("The JSON text ends where a value is expected.");
            }

            char c = text[at];

            if ((c == '{' || c == '[') && depth >= MaxDepth)
            {
                throw new FormatException("The JSON text nests deeper than " + MaxDepth + " levels, at " + at + ".");
            }

            if (c == '{')
            {
                at++;
                var o = new JsonObject();
                Skip(text, ref at);

                if (at < text.Length && text[at] == '}')
                {
                    at++;
                    return o;
                }

                while (true)
                {
                    Skip(text, ref at);
                    string name = ReadString(text, ref at);
                    Skip(text, ref at);
                    Expect(text, ref at, ':');
                    o.Set(name, ReadValue(text, ref at, depth + 1));
                    Skip(text, ref at);

                    if (at < text.Length && text[at] == ',')
                    {
                        at++;
                        continue;
                    }

                    Expect(text, ref at, '}');
                    return o;
                }
            }

            if (c == '[')
            {
                at++;
                var a = new JsonArray();
                Skip(text, ref at);

                if (at < text.Length && text[at] == ']')
                {
                    at++;
                    return a;
                }

                while (true)
                {
                    a.Add(ReadValue(text, ref at, depth + 1));
                    Skip(text, ref at);

                    if (at < text.Length && text[at] == ',')
                    {
                        at++;
                        continue;
                    }

                    Expect(text, ref at, ']');
                    return a;
                }
            }

            if (c == '"')
            {
                return ReadString(text, ref at);
            }

            if (Matches(text, at, "true"))
            {
                at += 4;
                return true;
            }

            if (Matches(text, at, "false"))
            {
                at += 5;
                return false;
            }

            if (Matches(text, at, "null"))
            {
                at += 4;
                return null;
            }

            return ReadNumber(text, ref at);
        }

        private static bool Matches(string text, int at, string word) =>
            string.CompareOrdinal(text, at, word, 0, word.Length) == 0;

        private static void Expect(string text, ref int at, char c)
        {
            if (at >= text.Length || text[at] != c)
            {
                throw new FormatException("Expected '" + c + "' at " + at + " of the JSON text.");
            }

            at++;
        }

        private static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

        private static object ReadNumber(string text, ref int at)
        {
            int start = at;
            bool real = false;

            if (at < text.Length && text[at] == '-')
            {
                at++;
            }

            if (at >= text.Length || !IsAsciiDigit(text[at]))
            {
                throw new FormatException("Unexpected text at " + start + " of the JSON text.");
            }

            if (text[at] == '0')
            {
                at++;

                if (at < text.Length && IsAsciiDigit(text[at]))
                {
                    throw new FormatException("Leading zero in number at " + start + " of the JSON text.");
                }
            }
            else
            {
                while (at < text.Length && IsAsciiDigit(text[at]))
                {
                    at++;
                }
            }

            if (at < text.Length && text[at] == '.')
            {
                real = true;
                at++;

                if (at >= text.Length || !IsAsciiDigit(text[at]))
                {
                    throw new FormatException("Expected digit after decimal point at " + at + " of the JSON text.");
                }

                while (at < text.Length && IsAsciiDigit(text[at]))
                {
                    at++;
                }
            }

            if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
            {
                real = true;
                at++;

                if (at < text.Length && (text[at] == '+' || text[at] == '-'))
                {
                    at++;
                }

                if (at >= text.Length || !IsAsciiDigit(text[at]))
                {
                    throw new FormatException("Expected digit in exponent at " + at + " of the JSON text.");
                }

                while (at < text.Length && IsAsciiDigit(text[at]))
                {
                    at++;
                }
            }

            string word = text.Substring(start, at - start);

            if (
                !real
                && long.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole)
            )
            {
                return whole;
            }

            if (word.Length > 0 && RemoteNumbers.TryRead(word, out double number))
            {
                return number;
            }

            throw new FormatException("Unexpected text at " + start + " of the JSON text.");
        }

        private static string ReadString(string text, ref int at)
        {
            Expect(text, ref at, '"');
            var value = new StringBuilder();

            while (at < text.Length)
            {
                char c = text[at++];

                if (c == '"')
                {
                    return value.ToString();
                }

                if (c < ' ')
                {
                    throw new FormatException(
                        "Unescaped control character in string at " + (at - 1) + " of the JSON text."
                    );
                }

                if (c != '\\')
                {
                    value.Append(c);
                    continue;
                }

                if (at >= text.Length)
                {
                    break;
                }

                char escape = text[at++];

                switch (escape)
                {
                    case '"':
                    case '\\':
                    case '/':
                        value.Append(escape);
                        break;
                    case 'n':
                        value.Append('\n');
                        break;
                    case 'r':
                        value.Append('\r');
                        break;
                    case 't':
                        value.Append('\t');
                        break;
                    case 'b':
                        value.Append('\b');
                        break;
                    case 'f':
                        value.Append('\f');
                        break;
                    case 'u':
                        if (
                            at + 4 > text.Length
                            || !int.TryParse(
                                text.Substring(at, 4),
                                NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture,
                                out int code
                            )
                        )
                        {
                            throw new FormatException("A bad \\u escape at " + at + " of the JSON text.");
                        }

                        value.Append((char)code);
                        at += 4;
                        break;
                    default:
                        throw new FormatException(
                            "A bad escape \\" + escape + " at " + (at - 1) + " of the JSON text."
                        );
                }
            }

            throw new FormatException("A string is not closed in the JSON text.");
        }
    }
}
