using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace OpenCAD2D.Mcp
{
    /// <summary>One topic of the guide: a section of the MCP guide with its own heading.</summary>
    internal sealed class GuideTopic
    {
        /// <summary>Gets the id of the topic: the slug of its heading (<c>registering-it</c>), or <c>overview</c> for the text before the first heading.</summary>
        public string Id { get; set; }

        /// <summary>Gets the heading of the topic as the guide writes it, without the <c>##</c>.</summary>
        public string Heading { get; set; }

        /// <summary>Gets the Markdown of the topic: its heading line and the text down to the next heading, with no blank line at the end.</summary>
        public string Markdown { get; set; }
    }

    /// <summary>
    /// The guide to this server (<c>docs/presenter/mcp.md</c>) as the agent reads it: built into the exe at build time, so it is the guide of the
    /// installed version and needs no network, and cut into topics at its <c>##</c> headings.
    /// </summary>
    internal static class McpGuide
    {
        /// <summary>The id of the topic made of the text before the first <c>##</c> heading.</summary>
        public const string OverviewId = "overview";

        /// <summary>The URI of the whole guide as a resource; a topic's is this, a slash and its id.</summary>
        public const string ResourceUri = "opencad2d://guide";

        /// <summary>The media type of the guide and of each topic.</summary>
        public const string MimeType = "text/markdown";

        private static readonly Lazy<IReadOnlyList<GuideTopic>> Parsed = new Lazy<IReadOnlyList<GuideTopic>>(() =>
            Split(Load())
        );

        private static readonly Lazy<string> Whole = new Lazy<string>(() => Load());

        /// <summary>Gets the topics in the order of the guide: the overview first, then one for each <c>##</c> heading.</summary>
        public static IReadOnlyList<GuideTopic> Topics => Parsed.Value;

        /// <summary>Gets the whole guide as Markdown, with LF line endings.</summary>
        public static string Text => Whole.Value;

        /// <summary>Finds a topic by its id, in any case; null where there is none.</summary>
        /// <param name="id">The id, as <see cref="Topics"/> gives it.</param>
        public static GuideTopic Find(string id)
        {
            string wanted = id?.Trim();
            return string.IsNullOrEmpty(wanted)
                ? null
                : Topics.FirstOrDefault(t => string.Equals(t.Id, wanted, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Cuts a guide into topics at its <c>##</c> headings (one inside a fenced code block is not a heading).</summary>
        /// <param name="markdown">The guide.</param>
        public static IReadOnlyList<GuideTopic> Split(string markdown)
        {
            string[] lines = markdown.Replace("\r\n", "\n").Split('\n');
            var topics = new List<GuideTopic>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            var current = new List<string>();
            string heading = null;
            char fence = ' ';
            int fenceLength = 0;

            void Close()
            {
                while (current.Count > 0 && current[current.Count - 1].Trim().Length == 0)
                {
                    current.RemoveAt(current.Count - 1);
                }

                if (heading == null)
                {
                    string title = current
                        .Where(l => l.StartsWith("# ", StringComparison.Ordinal))
                        .Select(l => l.Substring(2).Trim())
                        .FirstOrDefault();
                    topics.Add(
                        new GuideTopic
                        {
                            Id = OverviewId,
                            Heading = title ?? "Overview",
                            Markdown = string.Join("\n", current),
                        }
                    );
                    used.Add(OverviewId);
                }
                else
                {
                    string slug = Slug(heading);
                    string id = slug;

                    for (int n = 1; !used.Add(id); n++)
                    {
                        id = slug + "-" + n;
                    }

                    topics.Add(
                        new GuideTopic
                        {
                            Id = id,
                            Heading = heading,
                            Markdown = string.Join("\n", current),
                        }
                    );
                }

                current.Clear();
            }

            foreach (string line in lines)
            {
                // A fence is three or more ` or ~ after at most three spaces; only the same character, as many or more, closes it.
                string indented = line.TrimStart(' ');
                char mark = indented.Length > 0 ? indented[0] : ' ';

                if (line.Length - indented.Length <= 3 && (mark == '`' || mark == '~'))
                {
                    int run = indented.TakeWhile(c => c == mark).Count();

                    if (fence == ' ' && run >= 3)
                    {
                        fence = mark;
                        fenceLength = run;
                    }
                    else if (fence == mark && run >= fenceLength && indented.Substring(run).Trim().Length == 0)
                    {
                        fence = ' ';
                    }
                }

                if (fence == ' ' && line.StartsWith("## ", StringComparison.Ordinal))
                {
                    Close();
                    heading = line.Substring(3).Trim();
                }

                current.Add(line);
            }

            Close();
            return topics;
        }

        /// <summary>
        /// The anchor docfx gives a heading: lower case, the words joined by <c>-</c>, everything that is not a letter, a digit, <c>-</c> or <c>_</c> left out
        /// (<c>Registering it</c> is <c>registering-it</c>, <c>Plans: many steps in one call</c> is <c>plans-many-steps-in-one-call</c>).
        /// </summary>
        /// <param name="heading">The heading text.</param>
        public static string Slug(string heading)
        {
            var slug = new StringBuilder();

            foreach (char c in heading.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                {
                    slug.Append(c);
                }
                else if (char.IsWhiteSpace(c))
                {
                    slug.Append('-');
                }
            }

            return slug.ToString();
        }

        private static string Load()
        {
            Assembly assembly = typeof(McpGuide).Assembly;
            using Stream stream = assembly.GetManifestResourceStream("OpenCAD2D.Mcp.mcp.md");

            if (stream == null)
            {
                throw new InvalidOperationException("The guide (mcp.md) is not built into OpenCAD2D.Mcp.exe.");
            }

            using var reader = new StreamReader(stream, new UTF8Encoding(false));
            return reader.ReadToEnd().Replace("\r\n", "\n");
        }
    }
}
