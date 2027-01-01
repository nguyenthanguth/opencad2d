using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The words of the app by key (app-languages.md, D1 and D3). The engine speaks English, always: <see cref="Get"/>,
    /// <see cref="Format"/> and the others give an ordinary English string, which the engine decides by and LISP, Remote and
    /// MCP read, and remember beside that very instance which key and arguments made it. The screen alone asks for it in its
    /// language (<see cref="In"/>); a string with no source, a literal or a text the user typed, is shown as it is.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The files are <c>Languages/&lt;tag&gt;.json</c>, one flat object of key to text, inside this assembly. A file that does
    /// not read, a key it lacks, a text whose placeholders do not fit the English one: the English text is shown.
    /// </para>
    /// <para>
    /// A placeholder is <c>{0}</c>, <c>{1:0.00}</c>; in a prompt also <c>{options}</c> and <c>{default}</c>, where the
    /// keywords (<c>[Close/Undo]</c>) and the default (<c>&lt;Extents&gt;</c>) stand, which no translator touches.
    /// A counted text has the keys <c>key.one</c>, <c>key.few</c>, <c>key.many</c> and <c>key.other</c>, as its language needs.
    /// </para>
    /// <para>
    /// The instance carries the source, not the value: a copy made by <c>+</c>, <c>Replace</c> or <c>Substring</c> has none,
    /// so the screen's language is asked for before the string is cut or joined, and <see cref="Join"/> joins two.
    /// </para>
    /// </remarks>
    internal static class CadTexts
    {
        private const string Options = "{options}";
        private const string Default = "{default}";

        private static readonly ConditionalWeakTable<string, Source> Sources =
            new ConditionalWeakTable<string, Source>();

        // One instance of its own for each key, so that two keys of one English text stay two.
        private static readonly ConcurrentDictionary<string, string> Fixed = new ConcurrentDictionary<string, string>(
            StringComparer.Ordinal
        );

        // Lazy, so that a file being read on another thread (Preload) is waited for and not read twice.
        private static readonly ConcurrentDictionary<string, Lazy<ConcurrentDictionary<string, string>>> Tables =
            new ConcurrentDictionary<string, Lazy<ConcurrentDictionary<string, string>>>(StringComparer.Ordinal);

        // A brace, a doubled brace or a placeholder. Used for translations alone: the start in English makes no Regex.
        private const string Token =
            @"\{\{|\}\}|\{(?<name>[0-9]{1,2}|options|default)(?<rest>(,-?[0-9]{1,3})?(:[^{}]*)?)\}|[{}]";

        // The English text of each key Line has asked for, found by the key's own instance: a key is a literal of the code,
        // and comparing its characters for every line of a listing would cost as much as a tenth of writing the line.
        private static readonly ConcurrentDictionary<string, LineText> Lines = new ConcurrentDictionary<
            string,
            LineText
        >(new SameInstance());

        private static readonly string[] Forms = { ".one", ".few", ".many", ".other" };

        private sealed class SameInstance : IEqualityComparer<string>
        {
            public bool Equals(string x, string y) => ReferenceEquals(x, y);

            public int GetHashCode(string text) => RuntimeHelpers.GetHashCode(text);
        }

        // What made a string, kept as long as the string is: one for every line written, so each kind holds its own alone.
        private abstract class Source { }

        private class Keyed : Source
        {
            public Keyed(string key, object[] args)
            {
                Key = key;
                Args = args;
            }

            public readonly string Key;
            public readonly object[] Args;
        }

        // A text of Get: nothing is put into it, so its braces stay as the files write them.
        private sealed class AsItIs : Keyed
        {
            public AsItIs(string key)
                : base(key, null) { }
        }

        private sealed class Counted : Keyed
        {
            public Counted(string key, object[] args, long count)
                : base(key, args) => Count = count;

            public readonly long Count;
        }

        private sealed class Asked : Keyed
        {
            public Asked(string key, object[] args, string options, string defaultValue)
                : base(key, args)
            {
                Options = options;
                Default = defaultValue;
            }

            public readonly string Options;
            public readonly string Default;
        }

        // The parts of a Join: a string, or, for a part that was a Join itself, its Joined, so that a line joined on to again and
        // again holds no earlier copy of itself and is not walked by a call for each.
        private sealed class Joined : Source
        {
            public Joined(object first, object second, object third)
            {
                First = first;
                Second = second;
                Third = third;
            }

            public readonly object First;
            public readonly object Second;
            public readonly object Third;
        }

        // One line of a text of several lines: the whole is what has the source.
        private sealed class LineOf : Source
        {
            public LineOf(string whole, int index, int count)
            {
                Whole = whole;
                Index = index;
                Count = count;
            }

            public readonly string Whole;
            public readonly int Index;
            public readonly int Count;
        }

        // The English words, which every Get and Format reads.
        private static ConcurrentDictionary<string, string> _english;

        private static ConcurrentDictionary<string, string> EnglishTable => _english ?? (_english = Table("en"));

        /// <summary>Reads the words of a language, for a start to do on another thread while it makes its window.</summary>
        public static void Preload(CadLanguage language) => Table(language.Tag);

        /// <summary>Gets the English text of a key, the same instance every time.</summary>
        public static string Get(string key) => Fixed.GetOrAdd(key, k =>
            {
                // A copy of its own: the parser of the file may give one instance to two keys, and a literal is shared.
                string text = new string(English(k).ToCharArray());
                Remember(text, new AsItIs(k));
                return text;
            });

        /// <summary>Gets the English text of a key with its arguments in place, numbers with a point.</summary>
        public static string Format(string key, params object[] args) => Made(new Keyed(key, Kept(args)));

        /// <summary>
        /// The language the screen is in, which <see cref="Line(string, object[])"/> asks; English until the window says another.
        /// </summary>
        public static CadLanguage Screen { get; set; } = CadLanguage.English;

        /// <summary>
        /// Gets the English text of a key with its arguments in place, as <see cref="Format"/>, for a line of a long listing
        /// (LIST, DBLIST, a table of names). Where the string came from is remembered only while <see cref="Screen"/> is
        /// not English, so that in English a line costs what <c>string.Format</c> costs: such a line stays English where
        /// the language is changed after it is written. A prompt, a message and a row of a palette take
        /// <see cref="Format"/>.
        /// </summary>
        public static string Line(string key, params object[] args)
        {
            if (Screen != CadLanguage.English)
            {
                return Format(key, args);
            }

            string template = LineTemplate(key).Template;

            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args ?? Array.Empty<object>());
            }
            catch (FormatException exception)
            {
                return NotFitting(key, template, exception);
            }
        }

        // One, two and three arguments have methods of their own, as string.Format has: an array for each line of a listing
        // would cost a tenth of writing it, and more on .NET 10.

        /// <inheritdoc cref="Line(string, object[])"/>
        public static string Line(string key, object arg0)
        {
            if (Screen != CadLanguage.English)
            {
                return Format(key, arg0);
            }

            LineText text = LineTemplate(key);

            if (text.Takes(1))
            {
                return text.Joined(arg0, null, null);
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, text.Template, arg0);
            }
            catch (FormatException exception)
            {
                return NotFitting(key, text.Template, exception);
            }
        }

        /// <inheritdoc cref="Line(string, object[])"/>
        public static string Line(string key, object arg0, object arg1)
        {
            if (Screen != CadLanguage.English)
            {
                return Format(key, arg0, arg1);
            }

            LineText text = LineTemplate(key);

            if (text.Takes(2))
            {
                return text.Joined(arg0, arg1, null);
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, text.Template, arg0, arg1);
            }
            catch (FormatException exception)
            {
                return NotFitting(key, text.Template, exception);
            }
        }

        /// <inheritdoc cref="Line(string, object[])"/>
        public static string Line(string key, object arg0, object arg1, object arg2)
        {
            if (Screen != CadLanguage.English)
            {
                return Format(key, arg0, arg1, arg2);
            }

            LineText text = LineTemplate(key);

            if (text.Takes(3))
            {
                return text.Joined(arg0, arg1, arg2);
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, text.Template, arg0, arg1, arg2);
            }
            catch (FormatException exception)
            {
                return NotFitting(key, text.Template, exception);
            }
        }

        private static LineText LineTemplate(string key)
        {
            if (!Lines.TryGetValue(key, out LineText text))
            {
                text = new LineText(English(key));

                // A key made at run time is not kept: it would never be found again.
                if (ReferenceEquals(string.IsInterned(key), key))
                {
                    Lines[key] = text;
                }
            }

            return text;
        }

        // A text for Line, parted once where every placeholder is bare ({0}): the words between the placeholders and the
        // number of each. A line is then those joined, as the code joined them before it had keys; string.Format, which
        // reads the text again for every line, made a DBLIST of 6,000 objects a seventh slower.
        private sealed class LineText
        {
            public readonly string Template;

            // One word more than there are placeholders; null where string.Format has to read the text.
            private readonly string[] _words;
            private readonly int[] _holes;
            private readonly int _needed;

            public LineText(string template)
            {
                Template = template;
                var words = new List<string>();
                var holes = new List<int>();
                int from = 0;

                for (int i = 0; i < template.Length; i++)
                {
                    char c = template[i];

                    if (c != '{' && c != '}')
                    {
                        continue;
                    }

                    // A width, a format or a doubled brace.
                    if (
                        c == '}'
                        || i + 2 >= template.Length
                        || template[i + 1] < '0'
                        || template[i + 1] > '9'
                        || template[i + 2] != '}'
                    )
                    {
                        return;
                    }

                    words.Add(template.Substring(from, i - from));
                    holes.Add(template[i + 1] - '0');
                    _needed = Math.Max(_needed, template[i + 1] - '0' + 1);
                    i += 2;
                    from = i + 1;
                }

                words.Add(template.Substring(from));
                _words = words.ToArray();
                _holes = holes.ToArray();
            }

            public bool Takes(int arguments) => _words != null && _needed <= arguments;

            public string Joined(object arg0, object arg1, object arg2)
            {
                if (_holes.Length == 1)
                {
                    return string.Concat(_words[0], Written(arg0, arg1, arg2, 0), _words[1]);
                }

                // "{0}center point, {1}", the indentation first: most lines of LIST.
                if (_holes.Length == 2 && _words[0].Length == 0 && _words[2].Length == 0)
                {
                    return string.Concat(Written(arg0, arg1, arg2, 0), _words[1], Written(arg0, arg1, arg2, 1));
                }

                var parts = new string[_holes.Length + _words.Length];

                for (int i = 0; i < _holes.Length; i++)
                {
                    parts[2 * i] = _words[i];
                    parts[2 * i + 1] = Written(arg0, arg1, arg2, i);
                }

                parts[parts.Length - 1] = _words[_holes.Length];
                return string.Concat(parts);
            }

            private string Written(object arg0, object arg1, object arg2, int hole)
            {
                object arg =
                    _holes[hole] == 0 ? arg0
                    : _holes[hole] == 1 ? arg1
                    : arg2;
                return arg as string ?? Convert.ToString(arg, CultureInfo.InvariantCulture);
            }
        }

        private static string NotFitting(string key, string template, FormatException exception)
        {
            GeometryHelperLog.Warn("CadTexts: the arguments of " + key + " do not fit its text.", exception);
            return template;
        }

        /// <summary>
        /// Gets the text of a counted key, the form chosen by the count and each language's rule: the count is <c>{0}</c> and
        /// <paramref name="args"/> follow from <c>{1}</c>.
        /// </summary>
        public static string Plural(string key, long count, params object[] args)
        {
            var all = new object[(args?.Length ?? 0) + 1];
            all[0] = count;
            args?.CopyTo(all, 1);
            return Made(new Counted(key, Kept(all), count));
        }

        /// <summary>
        /// Gets the text of a prompt: <c>{options}</c> takes the keywords as they are, brackets and all, <c>{default}</c> the
        /// default with its angle brackets.
        /// </summary>
        public static string Prompt(string key, string options, string defaultValue, params object[] args) =>
            Made(new Asked(key, Kept(args), options ?? string.Empty, defaultValue ?? string.Empty));

        /// <summary>
        /// Puts strings together, as a prompt and the answer typed at it, keeping where each came from; where none has a
        /// source, a plain string, and where all but one are empty, that one itself.
        /// </summary>
        public static string Join(string first, string second, string third = "")
        {
            first = first ?? string.Empty;
            second = second ?? string.Empty;
            third = third ?? string.Empty;

            if (second.Length + third.Length == 0)
            {
                return first;
            }

            if (first.Length + third.Length == 0)
            {
                return second;
            }

            string joined = string.Concat(first, second, third);

            bool sourced = false;
            object a = Part(first, ref sourced);
            object b = Part(second, ref sourced);
            object c = Part(third, ref sourced);

            if (sourced && !ReferenceEquals(joined, third))
            {
                Remember(joined, new Joined(a, b, c));
            }

            return joined;
        }

        /// <summary>
        /// Gets the lines of a text, split at "\n", each keeping where it came from: a prompt with its keywords on a line of
        /// their own, "Specify endpoint of arc or\n [Angle/CEnter]:", written as two lines of the history, is shown as the
        /// two lines of the translation. A translation of another number of lines leaves them English.
        /// </summary>
        public static string[] SplitLines(string text)
        {
            string[] lines = text.Split('\n');

            if (lines.Length > 1 && Sources.TryGetValue(text, out _))
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    // The empty string is shared by all.
                    if (lines[i].Length > 0)
                    {
                        Remember(lines[i], new LineOf(text, i, lines.Length));
                    }
                }
            }

            return lines;
        }

        private static object Part(string text, ref bool sourced)
        {
            if (!Sources.TryGetValue(text, out Source source))
            {
                return text;
            }

            sourced = true;
            return source is Joined joined ? joined : (object)text;
        }

        /// <summary>Tells whether the string is one these methods made from a key.</summary>
        public static bool HasSource(string text) => text != null && Sources.TryGetValue(text, out _);

        /// <summary>
        /// Gets the text in a language: the sentence made again from its key, its arguments that have a source translated
        /// too; the string itself for English, and where it has no source.
        /// </summary>
        public static string In(string text, CadLanguage language)
        {
            if (
                text == null
                || language == null
                || language == CadLanguage.English
                || !Sources.TryGetValue(text, out Source source)
            )
            {
                return text;
            }

            if (source is Joined joined)
            {
                return InParts(joined, language);
            }

            if (source is LineOf line)
            {
                string[] lines = In(line.Whole, language).Split('\n');
                return lines.Length == line.Count ? lines[line.Index] : text;
            }

            var keyed = (Keyed)source;
            string template = Template(keyed, language);

            if (template == null)
            {
                return text;
            }

            if (keyed is AsItIs)
            {
                return template;
            }

            try
            {
                return Fill(template, keyed, language);
            }
            catch (FormatException)
            {
                // A format of the translation the value does not take, as {0:Q} of a number.
                return text;
            }
        }

        // The parts of a Join in the language, left to right.
        private static string InParts(Joined joined, CadLanguage language)
        {
            var text = new StringBuilder();
            var parts = new Stack<object>();
            parts.Push(joined);

            while (parts.Count > 0)
            {
                object part = parts.Pop();

                if (part is Joined inner)
                {
                    parts.Push(inner.Third);
                    parts.Push(inner.Second);
                    parts.Push(inner.First);
                }
                else
                {
                    text.Append(In((string)part, language));
                }
            }

            return text.ToString();
        }

        /// <summary>
        /// Adds the words of a file to a language, over what it has: for the tests, and for the reading of the app's own
        /// files. English is added before the others, which are checked against it.
        /// </summary>
        public static void Add(string tag, byte[] file)
        {
            ConcurrentDictionary<string, string> table = Table(tag);
            Dictionary<string, string> english =
                tag == CadLanguage.English.Tag
                    ? null
                    : new Dictionary<string, string>(Table("en"), StringComparer.Ordinal);

            foreach (KeyValuePair<string, string> pair in ReadTable(file, english))
            {
                table[pair.Key] = pair.Value;
            }

            Lines.Clear();
        }

        /// <summary>
        /// Reads a file of words: an object of key to text, in UTF-8. Nothing of a file that is not one. A value that is no
        /// text or is empty is left out, and of a translation (<paramref name="english"/> given) every key English lacks,
        /// the plural forms of its counted keys aside, and every text whose placeholders do not fit.
        /// </summary>
        public static Dictionary<string, string> ReadTable(byte[] file, IReadOnlyDictionary<string, string> english)
        {
            var table = new Dictionary<string, string>(StringComparer.Ordinal);

            if (file == null)
            {
                return table;
            }

            JsonObject root = null;

            try
            {
                root = RemoteJson.Parse(CadSettingsFile.DecodeText(file)) as JsonObject;
            }
            catch (Exception exception) when (exception is FormatException || exception is ArgumentException)
            {
                GeometryHelperLog.Warn("CadTexts: a file of words does not read; English is shown.", exception);
            }

            foreach (KeyValuePair<string, object> member in root?.Members ?? new List<KeyValuePair<string, object>>())
            {
                if (
                    member.Value is string text
                    && text.Length > 0
                    && (english == null || Fits(member.Key, text, english))
                )
                {
                    table[member.Key] = text;
                }
            }

            return table;
        }

        // The words of a language, read from its file the first time they are asked for.
        private static ConcurrentDictionary<string, string> Table(string tag) =>
            Tables.GetOrAdd(tag, t => new Lazy<ConcurrentDictionary<string, string>>(() => Embedded(t))).Value;

        private static ConcurrentDictionary<string, string> Embedded(string tag)
        {
            byte[] file = null;
            string name = "OpenCAD2D.Languages." + tag + ".json";

            using (Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream(name))
            {
                if (stream != null)
                {
                    var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    file = bytes.ToArray();
                }
            }

            Dictionary<string, string> english =
                tag == CadLanguage.English.Tag
                    ? null
                    : new Dictionary<string, string>(Table("en"), StringComparer.Ordinal);
            // The app's own files are written one entry a line: read as such, 9 500 keys cost 7 ms of the start less than
            // through the parser of JSON, which any other file goes through.
            Dictionary<string, string> words = file == null ? null : ReadLines(Encoding.UTF8.GetString(file));
            Dictionary<string, string> table =
                words == null ? ReadTable(file, english)
                : english == null ? words
                : words
                    .Where(p => Fits(p.Key, p.Value, english))
                    .ToDictionary(p => p.Key, p => p.Value, words.Comparer);
            return new ConcurrentDictionary<string, string>(table, StringComparer.Ordinal);
        }

        /// <summary>
        /// Reads a file of words laid out as the app's own are: <c>{</c>, then <c>  "key": "text",</c> a line an entry, then
        /// <c>}</c>, LF. Null for a file laid out any other way, which <see cref="ReadTable"/> reads; a text that is empty
        /// is left out, as there.
        /// </summary>
        internal static Dictionary<string, string> ReadLines(string text)
        {
            if (!text.StartsWith("{\n", StringComparison.Ordinal) || !text.EndsWith("\n}\n", StringComparison.Ordinal))
            {
                return null;
            }

            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            int last = text.Length - 3;

            for (int at = 2; at < last; )
            {
                int end = text.IndexOf('\n', at);
                int stop = end == last ? end - 1 : end - 2;
                int colon = text.IndexOf("\": \"", at, end - at, StringComparison.Ordinal);

                // Two spaces and a quote before the key; a quote, and a comma on every line but the last, after the text.
                if (
                    colon < at + 3
                    || stop < colon + 4
                    || string.CompareOrdinal(text, at, "  \"", 0, 3) != 0
                    || text[stop] != '"'
                    || end != last && text[end - 1] != ','
                )
                {
                    return null;
                }

                string key = text.Substring(at + 3, colon - at - 3);
                string value = text.Substring(colon + 4, stop - colon - 4);

                if (key.IndexOf('\\') >= 0 || key.IndexOf('"') >= 0)
                {
                    return null;
                }

                if (value.IndexOf('\\') >= 0)
                {
                    value = Unescaped(value);
                }
                else if (value.IndexOf('"') >= 0)
                {
                    return null;
                }

                if (value == null)
                {
                    return null;
                }

                if (value.Length > 0)
                {
                    table[key] = value;
                }

                at = end + 1;
            }

            return table;
        }

        // A text with escapes, as the parser of JSON reads it; null where it does not.
        private static string Unescaped(string written)
        {
            try
            {
                var one = RemoteJson.Parse("{\"v\":\"" + written + "\"}") as JsonObject;
                return one?.Members.Count == 1 ? one.Members[0].Value as string : null;
            }
            catch (Exception exception) when (exception is FormatException || exception is ArgumentException)
            {
                return null;
            }
        }

        // The same placeholders as the English text. A form of a counted text may leave the count out ("One object found"),
        // and may name the count where the English form does not: Russian says 21 as it says 1.
        private static bool Fits(string key, string text, IReadOnlyDictionary<string, string> english)
        {
            string form = Forms.FirstOrDefault(f => key.EndsWith(f, StringComparison.Ordinal));

            if (
                form != null
                && english.TryGetValue(key.Substring(0, key.Length - form.Length) + ".other", out string other)
            )
            {
                english.TryGetValue(key.Substring(0, key.Length - form.Length) + ".one", out string one);
                HashSet<string> said = Placeholders(text);
                HashSet<string> most = Placeholders(other);

                if (said == null || most == null)
                {
                    return false;
                }

                var all = new HashSet<string>(most);
                all.UnionWith(Placeholders(one ?? string.Empty) ?? most);
                all.Add("0");
                most.Remove("0");
                return said.IsSubsetOf(all) && most.IsSubsetOf(said);
            }

            if (!english.TryGetValue(key, out string source))
            {
                return false;
            }

            // An English text with a brace of its own is one Get gives as it is.
            HashSet<string> wanted = Placeholders(source);
            return wanted == null || Placeholders(text)?.SetEquals(wanted) == true;
        }

        // The names of the placeholders of a text, or null where it has a brace that belongs to none.
        private static HashSet<string> Placeholders(string text)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);

            foreach (Match token in Regex.Matches(text, Token, RegexOptions.CultureInvariant))
            {
                if (token.Length == 1)
                {
                    return null;
                }

                if (token.Groups["name"].Success)
                {
                    names.Add(token.Groups["name"].Value);
                }
            }

            return names;
        }

        // The English text of a key; for a key the file lacks, a fault of the code a test finds, words made of its last part.
        private static string English(string key)
        {
            if (EnglishTable.TryGetValue(key, out string text))
            {
                return text;
            }

            GeometryHelperLog.Warn("CadTexts: en.json has no " + key + ".");
            string last = key.Substring(key.LastIndexOf('.') + 1).Replace('-', ' ');
            return last.Length == 0 ? "?" : char.ToUpperInvariant(last[0]) + last.Substring(1);
        }

        private static string English(Keyed source)
        {
            if (!(source is Counted counted))
            {
                return English(source.Key);
            }

            ConcurrentDictionary<string, string> table = EnglishTable;
            return
                table.TryGetValue(source.Key + "." + CadLanguage.English.PluralForm(counted.Count), out string text)
                || table.TryGetValue(source.Key + ".other", out text)
                ? text
                : English(source.Key);
        }

        // The text of a source in a language, or null where English is what there is.
        private static string Template(Keyed source, CadLanguage language)
        {
            ConcurrentDictionary<string, string> table = Table(language.Tag);
            string text;

            if (!(source is Counted counted))
            {
                return table.TryGetValue(source.Key, out text) ? text : null;
            }

            return
                table.TryGetValue(source.Key + "." + language.PluralForm(counted.Count), out text)
                || table.TryGetValue(source.Key + ".other", out text)
                ? text
                : null;
        }

        private static string Made(Keyed source)
        {
            string template = English(source);
            string text;

            try
            {
                text = Fill(template, source, null);
            }
            catch (FormatException exception)
            {
                GeometryHelperLog.Warn("CadTexts: the arguments of " + source.Key + " do not fit its text.", exception);
                text = template;
            }

            if (text.Length == 0)
            {
                return text;
            }

            // A format with nothing to put in may give the text itself back, which the table holds for every call.
            bool shared = ReferenceEquals(text, template);

            for (int i = 0; !shared && source.Args != null && i < source.Args.Length; i++)
            {
                shared = ReferenceEquals(source.Args[i], text);
            }

            if (shared)
            {
                text = new string(text.ToCharArray());
            }

            Remember(text, source);
            return text;
        }

        private static string Fill(string template, Keyed source, CadLanguage language)
        {
            object[] args = source.Args ?? Array.Empty<object>();

            if (language != null && args.Any(a => a is string s && HasSource(s)))
            {
                args = args.Select(a => a is string s ? In(s, language) : a).ToArray();
            }

            // The keywords and the default of a prompt go in after the format, so that a brace in them is no placeholder.
            if (source is Asked asked)
            {
                template = template
                    .Replace(Options, "{" + args.Length + "}")
                    .Replace(Default, "{" + (args.Length + 1) + "}");
                object[] more = new object[args.Length + 2];
                args.CopyTo(more, 0);
                more[args.Length] = language == null ? asked.Options : In(asked.Options, language);
                more[args.Length + 1] = language == null ? asked.Default : In(asked.Default, language);
                args = more;
            }

            return string.Format(CultureInfo.InvariantCulture, template, args);
        }

        // The arguments as they are now: a string and a value stay as they are; anything that may change later, or hold a
        // drawing, is written out at once.
        private static object[] Kept(object[] args)
        {
            if (args == null || args.Length == 0)
            {
                return null;
            }

            var kept = new object[args.Length];

            for (int i = 0; i < args.Length; i++)
            {
                object arg = args[i];
                kept[i] =
                    arg == null || arg is string || arg is ValueType
                        ? arg
                        : Convert.ToString(arg, CultureInfo.InvariantCulture);
            }

            return kept;
        }

        private static void Remember(string text, Source source) => Sources.Add(text, source);
    }
}
