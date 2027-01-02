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
    /// What is remembered lives by what it is for: a weak table of every line cost a command four times its time (40 000
    /// plain commands took 709 ms for 178). A text of <c>cmd.*</c> or <c>error.*</c>, and a <see cref="Join"/> of such, is
    /// noted in a small table of the newest; the session claims the lines of its history (<see cref="Keep"/>), and the
    /// last <see cref="LinesHeld"/> claimed are held; a prompt holds what its words came from (<see cref="SourceOf"/>). The other keys
    /// (<c>ui.*</c>, <c>prop.*</c>), and any other text the screen asks for, are in a weak table as long as the string lives.
    /// </para>
    /// <para>
    /// The instance carries the source, not the value: a copy made by <c>+</c>, <c>Replace</c> or <c>Substring</c> has none,
    /// so the screen's language is asked for before the string is cut or joined, and <see cref="Join"/> joins two.
    /// </para>
    /// </remarks>
    internal static partial class CadTexts
    {
        private const string Options = "{options}";
        private const string Default = "{default}";

        // What lives as long as its string: the texts of a window, and what the screen was shown.
        private static readonly ConditionalWeakTable<string, Source> Sources =
            new ConditionalWeakTable<string, Source>();

        // The newest texts of the command line, whether anyone holds them or not: four to a set, the set by the string's own
        // instance, the newest over the oldest of its set. One is lost only where some hundreds were made after it.
        private const int Ways = 4;
        private static readonly Source[] Newest = new Source[256 * Ways];

        // The lines claimed for a history, the last _order.Length of them: claim number n stands at n % Length. A claim is one
        // store and no more: the index by instance is brought up to date when a screen asks. No more are held than a window
        // shows twice over: what is held this long the collector moves up, and 4 096 cost a command 9 % where 1 024 cost nothing.
        private static Source[] _order = new Source[1024];
        private static long _claims;

        // The index of the claimed lines, what stands in it for each place of the ring, and the claims it has seen. Under the
        // lock of Held.
        private static readonly Dictionary<string, Source> Held = new Dictionary<string, Source>(new SameInstance());
        private static Source[] _indexed = new Source[1024];
        private static long _seen;

        // The texts of Get, one for each key, kept for ever.
        private static readonly ConcurrentDictionary<string, Source> Got = new ConcurrentDictionary<string, Source>(
            new SameInstance()
        );

        // One instance of its own for each key, so that two keys of one English text stay two.
        private static readonly ConcurrentDictionary<string, string> Fixed = new ConcurrentDictionary<string, string>(
            StringComparer.Ordinal
        );

        // The same, found by the key's own instance: comparing the characters of a long key for every prompt was a share of
        // what a command costs.
        private static readonly ConcurrentDictionary<string, string> Quick = new ConcurrentDictionary<string, string>(
            new SameInstance()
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

        // What made a string. A part of a text (an argument, a part of a Join) is the Source itself where it has one, so that
        // the sentence does not depend on its parts still being found.
        private abstract class Source
        {
            public string Text;

            // Whether the text is one a window holds for hours: any key but those of the command line.
            public bool Lasting;

            // Whether a history claimed it, and whether a holder took it (SourceOf): neither needs the weak table.
            public bool Claimed;
            public bool Owned;
        }

        private class Keyed : Source
        {
            public Keyed(string key, object[] args)
            {
                Key = key;
                Args = args;
                Lasting = !(
                    key.StartsWith("cmd.", StringComparison.Ordinal)
                    || key.StartsWith("error.", StringComparison.Ordinal)
                );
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
            public Asked(string key, object[] args, object options, object defaultValue)
                : base(key, args)
            {
                Options = options;
                Default = defaultValue;
            }

            public readonly object Options;
            public readonly object Default;
        }

        private sealed class Joined : Source
        {
            public Parts Parts;
        }

        // The parts of a Join: a string, a Keyed, or, for a part that was a Join itself, its Parts and not the Joined, so that
        // a line joined on to again and again holds no earlier copy of itself and is not walked by a call for each.
        private sealed class Parts
        {
            public Parts(object first, object second, object third)
            {
                First = first;
                Second = second;
                Third = third;
            }

            public readonly object First;
            public readonly object Second;
            public readonly object Third;
        }

        // One line of a sentence of the files that has a line break of its own.
        private sealed class LineOf : Source
        {
            public LineOf(Keyed whole, int index, int count)
            {
                Whole = whole;
                Index = index;
                Count = count;
                Lasting = whole.Lasting;
            }

            public readonly Keyed Whole;
            public readonly int Index;
            public readonly int Count;
        }

        // The English words, which every Get and Format reads.
        private static ConcurrentDictionary<string, string> _english;

        private static ConcurrentDictionary<string, string> EnglishTable => _english ?? (_english = Table("en"));

        /// <summary>Reads the words of a language, for a start to do on another thread while it makes its window.</summary>
        public static void Preload(CadLanguage language) => Table(language.Tag);

        /// <summary>Gets the English text of a key, the same instance every time.</summary>
        public static string Get(string key)
        {
            if (Quick.TryGetValue(key, out string text))
            {
                return text;
            }

            text = Fixed.GetOrAdd(key, k =>
            {
                // A copy of its own: the parser of the file may give one instance to two keys, and a literal is shared.
                string made = new string(English(k).ToCharArray());
                Got[made] = new AsItIs(k) { Text = made };
                return made;
            });

            // A key made at run time is not kept: it would never be found again.
            if (ReferenceEquals(string.IsInterned(key), key))
            {
                Quick[key] = text;
            }

            return text;
        }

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
            Made(new Asked(key, Kept(args), Part(options ?? string.Empty), Part(defaultValue ?? string.Empty)));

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
            Source a = FindPart(first);
            Source b = FindPart(second);
            Source c = FindPart(third);

            if ((a != null || b != null || c != null) && !ReferenceEquals(joined, third))
            {
                var source = new Joined
                {
                    Parts = new Parts(Inner(a, first), Inner(b, second), Inner(c, third)),
                    Lasting = a?.Lasting == true || b?.Lasting == true || c?.Lasting == true,
                };
                Remember(joined, source);
            }

            return joined;
        }

        /// <summary>
        /// Gets the lines of a text, split at "\n", each keeping where it came from: a prompt with its keywords on a line of
        /// their own, "Specify endpoint of arc or\n [Angle/CEnter]:", written as two lines of the history, is shown as the
        /// two lines of the translation. A sentence of the files that has two lines of its own and another number of them in
        /// a translation stays English.
        /// </summary>
        public static string[] SplitLines(string text)
        {
            string[] lines = text.Split('\n');
            Source source = lines.Length > 1 ? FindPart(text) : null;

            if (source == null)
            {
                return lines;
            }

            // A line is made of the parts that stand on it, never of the whole text: the last line of a routine's text is
            // joined on to and split again, and would hold every line before it.
            var line = new List<object>();
            var parts = new Stack<object>();
            parts.Push(Inner(source, text));
            int at = 0;

            while (parts.Count > 0)
            {
                object part = parts.Pop();

                if (part is Parts inner)
                {
                    parts.Push(inner.Third);
                    parts.Push(inner.Second);
                    parts.Push(inner.First);
                    continue;
                }

                Source made = part as Source;
                string[] pieces = (made != null ? made.Text : (string)part).Split('\n');

                for (int i = 0; i < pieces.Length; i++)
                {
                    if (i > 0)
                    {
                        Lined(lines[at++], line);
                        line.Clear();
                    }

                    if (pieces[i].Length == 0)
                    {
                        continue;
                    }

                    // One line of a part that has several: a sentence of the files with a line break of its own.
                    line.Add(
                        pieces.Length == 1 ? part
                        : made is Keyed keyed ? new LineOf(keyed, i, pieces.Length) { Text = pieces[i] }
                        : (object)pieces[i]
                    );
                }
            }

            Lined(lines[at], line);
            return lines;
        }

        // Remembers what a line of SplitLines was made of. The empty string is shared by all.
        private static void Lined(string text, List<object> parts)
        {
            if (text.Length == 0 || !parts.Any(p => p is Source))
            {
                return;
            }

            if (parts.Count == 1 && parts[0] is LineOf line)
            {
                Remember(text, line);
                return;
            }

            object whole = parts[0];

            for (int i = 1; i < parts.Count; i += 2)
            {
                whole = new Parts(whole, parts[i], i + 1 < parts.Count ? parts[i + 1] : string.Empty);
            }

            var joined = new Joined
            {
                Parts = whole as Parts ?? new Parts(whole, string.Empty, string.Empty),
                Lasting = parts.Any(p => p is Source part && part.Lasting),
            };
            Remember(text, joined);
        }

        private static object Inner(Source source, string text) =>
            source == null ? text
            : source is Joined joined ? joined.Parts
            : (object)source;

        // A string as the part of another text: its source where it has one.
        private static object Part(string text) => Inner(FindPart(text), text);

        // Where a part of another text came from, or null: among the newest, the texts of Get, the
        // lines claimed last (a line a routine left open is made longer) and those of a window. Not among all the lines held:
        // a word typed is found nowhere, and each would pay for the index. A space and nothing have no source.
        private static Source FindPart(string text)
        {
            if (text.Length == 0 || ReferenceEquals(text, " "))
            {
                return null;
            }

            Source source = FindNewest(text);

            if (source != null || Got.TryGetValue(text, out source))
            {
                return source;
            }

            Source[] order = _order;

            for (long n = _claims - 1; n >= 0 && n >= _claims - 8; n--)
            {
                Source claimed = order[n % order.Length];

                if (claimed != null && ReferenceEquals(claimed.Text, text))
                {
                    return claimed;
                }
            }

            return Sources.TryGetValue(text, out source) ? source : null;
        }

        // Where a string came from, or null, wherever it is remembered: what a screen asks.
        private static Source Find(string text)
        {
            Source source = FindPart(text);

            if (source != null)
            {
                return source;
            }

            lock (Held)
            {
                Index();
                return Held.TryGetValue(text, out source) ? source : null;
            }
        }

        // The claims made since the last asking go into the index, and what they pushed out of the ring goes out of it.
        private static void Index()
        {
            long claims = _claims;

            for (long n = Math.Max(_seen, claims - _order.Length); n < claims; n++)
            {
                int at = (int)(n % _order.Length);
                Source source = _order[at];

                if (_indexed[at] != null)
                {
                    Held.Remove(_indexed[at].Text);
                }

                _indexed[at] = source;

                if (source != null)
                {
                    Held[source.Text] = source;
                }
            }

            _seen = claims;
        }

        private static int Set(string text) => (RuntimeHelpers.GetHashCode(text) & (Newest.Length / Ways - 1)) * Ways;

        private static Source FindNewest(string text)
        {
            int set = Set(text);

            for (int i = set; i < set + Ways; i++)
            {
                Source newest = Newest[i];

                if (newest != null && ReferenceEquals(newest.Text, text))
                {
                    return newest;
                }
            }

            return null;
        }

        /// <summary>
        /// Claims a line written in a history: where its words came from is held while it is one of the last
        /// <see cref="LinesHeld"/> claimed, however many texts are made meanwhile. Gives the line itself back.
        /// </summary>
        public static string Keep(string line)
        {
            if (!string.IsNullOrEmpty(line))
            {
                Claim(FindNewest(line));
            }

            return line;
        }

        /// <summary>
        /// Gets what a text put together just now came from, for one that keeps the text, or puts others together from it, long
        /// after: a prompt holds it and gives it to <see cref="Recall"/>. Null where the string is not among the newest.
        /// </summary>
        public static object SourceOf(string text)
        {
            Source source = string.IsNullOrEmpty(text) ? null : FindNewest(text);

            if (source != null)
            {
                source.Owned = true;
            }

            return source;
        }

        /// <summary>Puts what <see cref="SourceOf"/> gave back among the newest, so that the string is found again.</summary>
        public static void Recall(object words)
        {
            if (words is Source source && FindNewest(source.Text) == null)
            {
                Note(source);
            }
        }

        /// <summary>
        /// Keeps where a string came from as long as the string itself, for a text of the command line held in a field or a
        /// cache. Gives the string back.
        /// </summary>
        public static string Lasting(string text)
        {
            Source source = SourceOf(text) as Source;

            if (source != null)
            {
                Sources.GetValue(text, _ => source);
            }

            return text;
        }

        // No lock, as for the newest: a race can lose a line, never mix two. Once claimed, a line is not claimed again.
        private static void Claim(Source source)
        {
            if (source != null && !source.Claimed)
            {
                source.Claimed = true;
                Source[] order = _order;
                order[_claims % order.Length] = source;
                _claims++;
            }
        }

        /// <summary>
        /// How many claimed lines are held: 1 024, and more where the window keeps more than half as many lines of history.
        /// It only grows.
        /// </summary>
        public static int LinesHeld
        {
            get => _order.Length;
            set
            {
                lock (Held)
                {
                    if (value <= _order.Length)
                    {
                        return;
                    }

                    var longer = new Source[value];
                    long first = Math.Max(0, _claims - _order.Length);

                    for (long n = first; n < _claims; n++)
                    {
                        longer[n % value] = _order[n % _order.Length];
                    }

                    // The index is made again at the next asking.
                    Held.Clear();
                    _indexed = new Source[value];
                    _seen = first;
                    _order = longer;
                }
            }
        }

        /// <summary>Tells whether the string is one these methods made from a key and whose key is still known.</summary>
        public static bool HasSource(string text) => text != null && Find(text) != null;

        /// <summary>
        /// Gets the text in a language: the sentence made again from its key, its arguments that have a source translated
        /// too; the string itself for English, and where it has no source.
        /// </summary>
        public static string In(string text, CadLanguage language)
        {
            if (text == null || language == null)
            {
                return text;
            }

            Source source = Find(text);

            if (source == null)
            {
                return text;
            }

            // What is shown may be held for hours, by a label of a view model as by a line: one that no history claimed is
            // kept as long as the string from now on, in English too.
            if (!source.Lasting)
            {
                Pin(source);
            }

            if (language == CadLanguage.English)
            {
                return text;
            }

            return source is Joined joined ? InParts(joined.Parts, language) : (string)Said(source, language);
        }

        // A line claimed is held already, and a text a prompt holds is asked of the prompt again.
        private static void Pin(Source source)
        {
            if (!source.Claimed && !source.Owned && !Got.ContainsKey(source.Text))
            {
                Sources.GetValue(source.Text, _ => source);
            }
        }

        private static string Say(Keyed keyed, CadLanguage language)
        {
            string template = Template(keyed, language);

            if (template == null)
            {
                return keyed.Text;
            }

            template = Align(keyed, template, language);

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
                return keyed.Text;
            }
        }

        // A part of a text: in English (a null language) as it was, else in the language.
        private static object Said(object part, CadLanguage language) =>
            part is Keyed keyed ? (language == null ? keyed.Text : Say(keyed, language))
            : part is LineOf line ? (language == null ? line.Text : SaidLine(line, language))
            : part is Parts parts ? InParts(parts, language)
            : part is Padded padded ? (language == null ? padded.Text : SaidPadded(padded, language))
            : part is Dated dated ? (language == null ? dated.Text : SaidDate(dated, language))
            : part;

        // One line of a text of several lines in the language: English where the translation has another number of lines.
        private static string SaidLine(LineOf line, CadLanguage language)
        {
            string[] lines = Say(line.Whole, language).Split('\n');
            return lines.Length == line.Count ? lines[line.Index] : line.Text;
        }

        // The parts of a Join in the language, left to right.
        private static string InParts(Parts whole, CadLanguage language)
        {
            var text = new StringBuilder();
            var parts = new Stack<object>();
            parts.Push(whole);

            while (parts.Count > 0)
            {
                object part = parts.Pop();

                if (part is Parts inner)
                {
                    parts.Push(inner.Third);
                    parts.Push(inner.Second);
                    parts.Push(inner.First);
                }
                else
                {
                    text.Append((string)Said(part, language));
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
            Realigned.Clear();
            Grown.Clear();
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
            string template = source is Counted ? English(source) : LineTemplate(source.Key).Template;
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
                object arg = source.Args[i];
                shared = ReferenceEquals(arg is Source part ? part.Text : arg, text);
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

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] is Source || args[i] is Parts)
                {
                    // A copy: the source keeps the sources.
                    args = ReferenceEquals(args, source.Args) ? (object[])args.Clone() : args;
                    args[i] = Said(args[i], language);
                }
            }

            // The keywords and the default of a prompt go in after the format, so that a brace in them is no placeholder.
            if (source is Asked asked)
            {
                template = template
                    .Replace(Options, "{" + args.Length + "}")
                    .Replace(Default, "{" + (args.Length + 1) + "}");
                object[] more = new object[args.Length + 2];
                args.CopyTo(more, 0);
                more[args.Length] = Said(asked.Options, language);
                more[args.Length + 1] = Said(asked.Default, language);
                args = more;
            }

            return string.Format(CultureInfo.InvariantCulture, template, args);
        }

        // The arguments as they are now: a string (its source where it has one) and a number or a value with a format stay
        // as they are; anything else may change later or hold a drawing, a struct too, and is written out at once.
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
                    arg is string text ? Part(text)
                    : arg == null || (arg is ValueType && (arg is IConvertible || arg is IFormattable)) ? arg
                    : Part(Convert.ToString(arg, CultureInfo.InvariantCulture) ?? string.Empty);
            }

            return kept;
        }

        private static void Remember(string text, Source source)
        {
            source.Text = text;

            if (source.Lasting)
            {
                Sources.Add(text, source);
                return;
            }

            Note(source);
        }

        // No lock: a slot holds one reference, and a source names its own text, so a race can lose one, never mix two.
        private static void Note(Source source)
        {
            int set = Set(source.Text);

            for (int i = set + Ways - 1; i > set; i--)
            {
                Newest[i] = Newest[i - 1];
            }

            Newest[set] = source;
        }
    }
}
