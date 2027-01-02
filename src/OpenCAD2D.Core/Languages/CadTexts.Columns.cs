using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenCAD2D
{
    // The columns of the listings (LIST, STATUS, TIME, the headers of the tables). The engine pads by the length of the
    // English words, so that what LISP, Remote and MCP read is the same in every language; the screen pads anew by the
    // width the words of the language have there.
    internal static partial class CadTexts
    {
        /// <summary>The indentation of LIST's lines of a hatch, which stand at their left: one instance, so that it is known.</summary>
        public static readonly string LeftIndent = new string(' ', 17);

        private static Func<string, CadLanguage, double> _width = WidthByClass;

        /// <summary>
        /// Gets or sets how wide a text is on the screen, in columns of the command line's font. The window measures with its
        /// font (a Chinese sign is 1.7 columns there, a Japanese kana 1.3); with no window a Chinese, Japanese or Korean sign
        /// counts 12 sevenths of a column.
        /// </summary>
        public static Func<string, CadLanguage, double> Width
        {
            get => _width;
            set
            {
                _width = value ?? WidthByClass;
                Realigned.Clear();
                Grown.Clear();
            }
        }

        private static double WidthByClass(string text, CadLanguage language)
        {
            double width = 0.0;

            foreach (char c in text)
            {
                UnicodeCategory kind = CharUnicodeInfo.GetUnicodeCategory(c);

                if (kind == UnicodeCategory.NonSpacingMark || kind == UnicodeCategory.EnclosingMark)
                {
                    continue;
                }

                bool wide =
                    c >= '\u1100' && c <= '\u115F'
                    || c >= '\u2E80' && c <= '\uA4CF'
                    || c >= '\uAC00' && c <= '\uD7A3'
                    || c >= '\uF900' && c <= '\uFAFF'
                    || c >= '\uFF00' && c <= '\uFF60';
                width += wide ? 12.0 / 7.0 : 1.0;
            }

            return width;
        }

        // Rows that stand under one another: where a word of the language is longer than its column, the column of all of
        // them moves by as much. A key of a sentence has its columns in its English text; a label is given its width.
        private sealed class Block
        {
            public Block(params string[] sentences)
                : this(sentences, new KeyValuePair<string, int>[0]) { }

            public Block(string[] sentences, params KeyValuePair<string, int>[] labels)
            {
                Sentences = sentences;
                Labels = labels;
            }

            public readonly string[] Sentences;
            public readonly KeyValuePair<string, int>[] Labels;
        }

        private static KeyValuePair<string, int> At(string key, int width) => new KeyValuePair<string, int>(key, width);

        /// <summary>The rows of STATUS.</summary>
        internal static readonly object StatusColumns = new Block(
            new[]
            {
                "cmd.status.model-space-limits-are",
                "cmd.status.paper-space-limits-are",
                "cmd.status.current-elevation-thickness",
            },
            At("cmd.status.model-space-uses", 23),
            At("cmd.status.paper-space-uses", 23),
            At("cmd.status.display-shows", 23),
            At("cmd.status.insertion-base-is", 23),
            At("cmd.status.snap-resolution-is", 23),
            At("cmd.status.grid-spacing-is", 23),
            At("cmd.status.current-space", 22),
            At("cmd.status.current-layout", 22),
            At("cmd.status.current-layer", 22),
            At("cmd.status.current-color", 22),
            At("cmd.status.current-linetype", 22),
            At("cmd.status.current-material", 22),
            At("cmd.status.current-lineweight", 22),
            At("cmd.status.object-snap-modes", 22)
        );

        /// <summary>The rows of TIME: the time now, and under it the indented ones, two columns narrower.</summary>
        internal static readonly object TimeColumns = new Block(
            new string[0],
            At("cmd.time.current-time", 26),
            At("cmd.time.created", 24),
            At("cmd.time.last-updated", 24),
            At("cmd.time.total-editing-time", 24),
            At("cmd.time.elapsed-timer-on", 24),
            At("cmd.time.elapsed-timer-off", 24),
            At("cmd.time.next-automatic-save-in", 24)
        );

        // The sentences whose words stand in columns: the runs of spaces of the English text, and the place of its first value.
        private static readonly Dictionary<string, Block> Sentences = SentenceColumns();

        private static Dictionary<string, Block> SentenceColumns()
        {
            var blocks = new List<Block>
            {
                (Block)StatusColumns,
                new Block(
                    "cmd.utilities.format-scientific",
                    "cmd.utilities.format-decimal",
                    "cmd.utilities.format-engineering",
                    "cmd.utilities.format-architectural",
                    "cmd.utilities.format-fractional"
                ),
                new Block(
                    "cmd.utilities.format-decimal-degrees",
                    "cmd.utilities.format-degrees-minutes-seconds",
                    "cmd.utilities.format-grads",
                    "cmd.utilities.format-radians",
                    "cmd.utilities.format-surveyors-units"
                ),
                new Block(
                    "cmd.utilities.east-3-oclock",
                    "cmd.utilities.north-12-oclock",
                    "cmd.utilities.west-9-oclock",
                    "cmd.utilities.south-6-oclock"
                ),
                new Block("cmd.utilities.report-formats-examples", "cmd.utilities.systems-of-angle-measure-examples"),
                new Block(
                    "cmd.inquiry.image-image",
                    "cmd.inquiry.image-insertion",
                    "cmd.inquiry.image-scale",
                    "cmd.inquiry.image-rotation-angle",
                    "cmd.inquiry.image-brightness",
                    "cmd.inquiry.image-contrast",
                    "cmd.inquiry.image-fade",
                    "cmd.inquiry.image-show-image",
                    "cmd.inquiry.image-show-non-ortho",
                    "cmd.inquiry.image-background-transparency",
                    "cmd.inquiry.image-clipping",
                    "cmd.inquiry.image-clip-boundary-type"
                ),
                new Block(
                    "cmd.inquiry.1st-extension-defining-point",
                    "cmd.inquiry.2nd-extension-defining-point",
                    "cmd.inquiry.1st-extension-defining-point-2",
                    "cmd.inquiry.2nd-extension-defining-point-2",
                    "cmd.inquiry.arc-center-defining-point",
                    "cmd.inquiry.center-defining-point",
                    "cmd.inquiry.center-defining-point-2",
                    "cmd.inquiry.chord-point-defining-point",
                    "cmd.inquiry.defining-point",
                    "cmd.inquiry.dimension-arc-defining-point",
                    "cmd.inquiry.dimension-line-defining-point",
                    "cmd.inquiry.feature-defining-point",
                    "cmd.inquiry.feature-ucs-defining-point",
                    "cmd.inquiry.first-line-defining-point",
                    "cmd.inquiry.second-line-defining-point",
                    "cmd.inquiry.jog-point-defining-point",
                    "cmd.inquiry.leader-defining-point",
                    "cmd.inquiry.override-center-defining-point"
                ),
                new Block(
                    "cmd.inquiry.location",
                    "cmd.inquiry.line-spacing-x",
                    "cmd.inquiry.attachment",
                    "cmd.inquiry.flow-direction",
                    "cmd.inquiry.contents",
                    "cmd.inquiry.normal",
                    "cmd.inquiry.rotation",
                    "cmd.inquiry.width",
                    "cmd.inquiry.text-height",
                    "cmd.inquiry.paper-text-height-2",
                    "cmd.inquiry.model-text-height-2"
                ),
                new Block(
                    "cmd.inquiry.leader-type",
                    "cmd.inquiry.content-type",
                    "cmd.inquiry.landing",
                    "cmd.inquiry.leader-number",
                    "cmd.inquiry.vertex-x-y-z",
                    "cmd.inquiry.multileader-style",
                    "cmd.inquiry.annotative"
                ),
                new Block("cmd.inquiry.normal-2", "cmd.inquiry.horizontal-direction", "cmd.inquiry.vertex"),
                new Block("cmd.inquiry.arrow", "cmd.inquiry.hook-line", "cmd.inquiry.path-type"),
            };

            var sentences = new Dictionary<string, Block>(StringComparer.Ordinal);

            foreach (Block block in blocks)
            {
                foreach (string key in block.Sentences)
                {
                    sentences[key] = block;
                }
            }

            // Headers of tables, whose data does not move, and rows that stand by themselves: each alone.
            foreach (
                string key in new[]
                {
                    "cmd.blocks.blocks-references-blocks-blocks",
                    "cmd.blocks.user-external-dependent-unnamed",
                    "cmd.blocks.user-unnamed",
                    "cmd.blocks.blocks-blocks",
                    "cmd.groups.defined-groups-selectable",
                    "cmd.inquiry.area-5",
                    "cmd.inquiry.origin-x-y-z",
                    "cmd.inquiry.associated-to-handle",
                    "cmd.layer-options.layer-name-state-color-linetype-lineweight",
                    "cmd.layer-options.name-description",
                    "cmd.linetype.name-description",
                    "cmd.mline.name-description",
                    "cmd.mass-properties.area",
                    "cmd.mass-properties.perimeter",
                    "cmd.mass-properties.bounding-box-x",
                    "cmd.mass-properties.centroid-x",
                    "cmd.mass-properties.moments-of-inertia-x",
                    "cmd.mass-properties.product-of-inertia-xy",
                    "cmd.mass-properties.radii-of-gyration-x",
                    "cmd.mass-properties.i-along",
                    "cmd.mass-properties.j-along",
                    "cmd.pdf.underlay-list-heading",
                    "cmd.scale-list.scale-name-paper-units-drawing-units",
                    "cmd.vector-out.size-width-height",
                    "cmd.views.view-name-space",
                    "cmd.xrefs.image-list-heading",
                    "cmd.xrefs.xref-list-heading",
                }
            )
            {
                sentences[key] = new Block(key);
            }

            return sentences;
        }

        /// <summary>Gets the keys of the sentences whose columns the screen sets anew, for the test of the translations.</summary>
        internal static IEnumerable<string> ColumnKeys => Sentences.Keys;

        // A label padded in the code, and a time written out.
        private sealed class Padded : Source
        {
            public object Label;
            public int Columns;
            public Block Block;
        }

        private sealed class Dated : Source
        {
            public DateTime Time;
        }

        /// <summary>
        /// Gets a text padded with spaces to a column, as <see cref="string.PadRight(int)"/> does, which keeps where the text
        /// came from and the column: the screen pads the words of its language to the same column by their width. The block,
        /// <see cref="StatusColumns"/> or <see cref="TimeColumns"/>, moves the column for all its rows where one word is
        /// longer.
        /// </summary>
        public static string Pad(string text, int columns, object block = null)
        {
            string padded = text.PadRight(columns);

            if (!ReferenceEquals(padded, text))
            {
                Remember(
                    padded,
                    new Padded
                    {
                        Label = Part(text),
                        Columns = columns,
                        Block = (Block)block,
                    }
                );
            }

            return padded;
        }

        /// <summary>Gets a date and time written in English, which the screen writes as its language writes one.</summary>
        public static string Date(string english, DateTime time)
        {
            Remember(english, new Dated { Time = time });
            return english;
        }

        private static string SaidPadded(Padded padded, CadLanguage language)
        {
            string label = (string)Said(padded.Label, language);
            int delta = padded.Block == null ? 0 : Growth(padded.Block, language)[0];
            int spaces = (int)Math.Round(padded.Columns + delta - Width(label, language));
            return label + new string(' ', Math.Max(spaces, label.Length == 0 ? 0 : 1));
        }

        // "dddd, d. MMMM yyyy  H:mm:ss:fff": the long date of the language with the day of the week, and a 24-hour clock.
        private static string SaidDate(Dated dated, CadLanguage language)
        {
            var culture = new CultureInfo(language.Tag, false);
            string date = culture.DateTimeFormat.LongDatePattern;

            if (date.IndexOf("dddd", StringComparison.Ordinal) < 0)
            {
                date = "dddd, " + date; // not translated: a date pattern
            }

            return dated.Time.ToString(date, culture)
                + "  "
                + dated.Time.ToString("H:mm:ss", CultureInfo.InvariantCulture)
                + ":"
                + dated.Time.Millisecond.ToString("000", CultureInfo.InvariantCulture);
        }

        // The templates set anew, and how far each block moved, by language: a DBLIST asks for the same ones on every line.
        private static readonly ConcurrentDictionary<string, string> Realigned = new ConcurrentDictionary<
            string,
            string
        >(StringComparer.Ordinal);

        private static readonly ConcurrentDictionary<KeyValuePair<Block, string>, int[]> Grown =
            new ConcurrentDictionary<KeyValuePair<Block, string>, int[]>();

        // The template of a sentence with its columns set for the language; as it is for every other sentence.
        private static string Align(Keyed keyed, string template, CadLanguage language)
        {
            bool listed = Sentences.TryGetValue(keyed.Key, out Block block);
            string indent =
                keyed.Args != null && keyed.Args.Length > 0 && template.StartsWith("{0}", StringComparison.Ordinal)
                    ? keyed.Args[0] as string
                    : null;

            if (indent != null && indent.Any(c => c != ' '))
            {
                indent = null;
            }

            bool right =
                !listed
                && indent != null
                && !ReferenceEquals(indent, LeftIndent)
                && keyed.Key.StartsWith("cmd.inquiry.", StringComparison.Ordinal);

            if (!listed && !right)
            {
                return template;
            }

            string asked =
                language.Tag
                + " "
                + keyed.Key
                + " "
                + (
                    right ? indent.Length
                    : indent == null ? -1
                    : -2
                );

            return Realigned.GetOrAdd(asked, _ =>
                right
                    ? AlignRight(keyed.Key, English(keyed.Key), template, indent.Length, language)
                    : AlignColumns(English(keyed.Key), template, indent != null, Growth(block, language), language)
            );
        }

        // LIST sets its labels to the right, against their values: "    center point, X=...", "          radius   20.0000".
        // The indentation takes what the label of the language is shorter or longer by.
        private static string AlignRight(string key, string english, string template, int indent, CadLanguage language)
        {
            string from = RightLabel(key, english);
            string to = RightLabel(key, template);

            // A translation that puts its value first has no label to set by.
            if (from == null || to == null || to.Length == 0)
            {
                return template;
            }

            int spaces = (int)Math.Round(indent + from.Length - Width(to, language));
            return new string(' ', Math.Max(0, spaces)) + template.Substring(3);
        }

        // What stands between the indentation and the value: up to the first placeholder; where the value is a word of the
        // sentence, up to the colon ("Space: Model space"); Closed and Open as a whole. Null where there is no label.
        private static string RightLabel(string key, string template)
        {
            int hole = template.IndexOf('{', 3);

            if (hole >= 0)
            {
                return template.Substring(3, hole - 3);
            }

            int colon = template.IndexOfAny(new[] { ':', '\uFF1A' }, 3);

            if (colon >= 0)
            {
                int end = colon + 1;

                while (end < template.Length && template[end] == ' ')
                {
                    end++;
                }

                return template.Substring(3, end - 3);
            }

            return
                key.StartsWith("cmd.inquiry.closed", StringComparison.Ordinal)
                || key.StartsWith("cmd.inquiry.open", StringComparison.Ordinal)
                ? template.Substring(3)
                : null;
        }

        // The words of a sentence up to its first value, parted where columns start: at runs of two spaces or more, and before
        // the value where a space or a colon stands before it.
        private static List<KeyValuePair<string, int>> Parted(string template, bool indented, out string rest)
        {
            int from = indented ? 3 : 0;
            int hole = template.IndexOf('{', from);
            string head = hole < 0 ? template.Substring(from) : template.Substring(from, hole - from);
            rest = hole < 0 ? string.Empty : template.Substring(hole);

            // Each part and the column it starts at.
            var parts = new List<KeyValuePair<string, int>>();
            int start = 0;

            for (int i = 0; i < head.Length; i++)
            {
                if (head[i] != ' ')
                {
                    continue;
                }

                int end = i;

                while (end < head.Length && head[end] == ' ')
                {
                    end++;
                }

                if (end - i > 1 || end == head.Length && hole >= 0)
                {
                    parts.Add(new KeyValuePair<string, int>(head.Substring(start, i - start), start));
                    start = end;
                }

                i = end - 1;
            }

            parts.Add(new KeyValuePair<string, int>(head.Substring(start), start));

            // "Current elevation:{0}": the value has its column with no space before it.
            if (
                hole >= 0
                && (head.EndsWith(":", StringComparison.Ordinal) || head.EndsWith("\uFF1A", StringComparison.Ordinal))
            )
            {
                parts.Add(new KeyValuePair<string, int>(string.Empty, head.Length));
            }

            return parts;
        }

        // The parts of a translation against those of its English text; where it has other columns than the English, only the
        // value's column is kept. Null where nothing can be set.
        private static List<KeyValuePair<string, int>> Matched(
            string english,
            string template,
            bool indented,
            out List<KeyValuePair<string, int>> columns,
            out string rest
        )
        {
            columns = Parted(english, indented, out string englishRest);
            List<KeyValuePair<string, int>> parts = Parted(template, indented, out rest);

            if (parts.Count == columns.Count)
            {
                return parts;
            }

            // "2. Degrees/minutes/seconds 45d0'0\"": the example stands one space behind the English words and further
            // behind others, at the column its English line has it.
            if (englishRest.Length == 0 && rest.Length == 0 && columns.Count == 1 && parts.Count == 2)
            {
                int at = columns[0].Key.LastIndexOf(' ') + 1;
                columns = new List<KeyValuePair<string, int>>
                {
                    new KeyValuePair<string, int>(columns[0].Key.Substring(0, at), 0),
                    new KeyValuePair<string, int>(columns[0].Key.Substring(at), at),
                };
                return parts;
            }

            if (englishRest.Length == 0 || rest.Length == 0)
            {
                return null;
            }

            string head = template.Substring(indented ? 3 : 0, template.Length - rest.Length - (indented ? 3 : 0));
            int last = columns[columns.Count - 1].Value;
            columns = new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>(string.Empty, 0),
                new KeyValuePair<string, int>(string.Empty, last),
            };
            return new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>(head.TrimEnd(), 0),
                new KeyValuePair<string, int>(string.Empty, last),
            };
        }

        // The spaces a column keeps before it at the least: one, none where the English has none ("elevation:{0}").
        private static int Gap(List<KeyValuePair<string, int>> columns, int i) =>
            columns[i].Value > columns[i - 1].Value + columns[i - 1].Key.Length ? 1 : 0;

        private static string AlignColumns(
            string english,
            string template,
            bool indented,
            int[] moved,
            CadLanguage language
        )
        {
            List<KeyValuePair<string, int>> parts = Matched(english, template, indented, out var columns, out var rest);

            if (parts == null)
            {
                return template;
            }

            var text = new StringBuilder(parts[0].Key);

            for (int i = 1; i < parts.Count; i++)
            {
                double at = Width(text.ToString(), language);
                int spaces = (int)Math.Round(columns[i].Value + moved[i == parts.Count - 1 ? 0 : i] - at);
                text.Append(' ', Math.Max(spaces, at > 0.0 ? Gap(columns, i) : 0)).Append(parts[i].Key);
            }

            return (indented ? "{0}" : string.Empty) + text + rest;
        }

        // How many columns a block moves in a language: what its longest word is over its column, and a space. First the last
        // column of each row, the values, which a row with a column between shares with one that has none; then the columns
        // between, each by its own: the value behind one of those stands at the least where that one ends.
        private static int[] Growth(Block block, CadLanguage language) =>
            Grown.GetOrAdd(new KeyValuePair<Block, string>(block, language.Tag), _ =>
            {
                ConcurrentDictionary<string, string> table = Table(language.Tag);
                string Word(string key) => table.TryGetValue(key, out string word) ? word : English(key);
                var rows = new List<List<KeyValuePair<string, int>>>();
                var places = new List<List<KeyValuePair<string, int>>>();

                foreach (string key in block.Sentences)
                {
                    string template = Word(key);
                    bool indented = template.StartsWith("{0}", StringComparison.Ordinal);
                    var parts = Matched(English(key), template, indented, out var columns, out string _);

                    if (parts != null)
                    {
                        rows.Add(parts);
                        places.Add(columns);
                    }
                }

                var moved = new int[rows.Select(r => r.Count).DefaultIfEmpty(1).Max()];

                // Alone, a header or a row moves its own columns by what each needs: nothing to share.
                if (block.Sentences.Length + block.Labels.Length < 2)
                {
                    return moved;
                }

                foreach (KeyValuePair<string, int> label in block.Labels)
                {
                    int end = (int)Math.Round(Width(Word(label.Key), language));
                    moved[0] = Math.Max(moved[0], end + 1 - label.Value);
                }

                // Left to right: what a column needs depends on where the one before it has come to stand.
                for (int i = 1; i < moved.Length; i++)
                {
                    for (int row = 0; row < rows.Count; row++)
                    {
                        if (i >= rows[row].Count)
                        {
                            continue;
                        }

                        double end =
                            (i == 1 ? 0 : places[row][i - 1].Value + moved[i - 1])
                            + Width(rows[row][i - 1].Key, language);
                        int needed =
                            (int)Math.Round(end) + (end > 0.0 ? Gap(places[row], i) : 0) - places[row][i].Value;
                        int column = i == rows[row].Count - 1 ? 0 : i;
                        moved[column] = Math.Max(moved[column], needed);
                    }
                }

                return moved;
            });
    }
}
