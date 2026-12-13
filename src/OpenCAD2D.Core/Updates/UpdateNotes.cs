using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Updates
{
    /// <summary>How a line of the release notes is shown.</summary>
    internal enum UpdateNoteKind
    {
        /// <summary>A paragraph.</summary>
        Paragraph,

        /// <summary>A heading, shown bold.</summary>
        Heading,

        /// <summary>An item of a list, shown with a bullet.</summary>
        Bullet,
    }

    /// <summary>One line of the release notes, as plain text.</summary>
    internal sealed class UpdateNoteLine
    {
        /// <summary>Makes a line.</summary>
        /// <param name="kind">How it is shown.</param>
        /// <param name="text">Its words, with no markup.</param>
        public UpdateNoteLine(UpdateNoteKind kind, string text)
        {
            Kind = kind;
            Text = text;
        }

        /// <summary>Gets how the line is shown.</summary>
        public UpdateNoteKind Kind { get; }

        /// <summary>Gets the words of the line.</summary>
        public string Text { get; }
    }

    /// <summary>
    /// Turns the Markdown of a release's notes into plain lines: <c>#</c> headings as headings, <c>-</c>, <c>*</c>, <c>+</c> and
    /// <c>1.</c> items as bullets, a link as its text, an image dropped, HTML tags dropped and bold and code marks removed. The
    /// notes are only ever shown as these lines: nothing in them is rendered or followed. A line of text that follows another
    /// joins its paragraph; the notes are cut at 20 000 characters.
    /// </summary>
    internal static class UpdateNotes
    {
        /// <summary>The most characters of the notes that are shown.</summary>
        internal const int MostCharacters = 20000;

        private static readonly Regex Heading = new Regex(
            @"^\s{0,3}#{1,6}\s+(.*?)\s*#*\s*$",
            RegexOptions.CultureInvariant
        );
        private static readonly Regex Item = new Regex(
            @"^\s*(?:[-*+]|\d{1,9}[.)])\s+(.*)$",
            RegexOptions.CultureInvariant
        );
        private static readonly Regex Rule = new Regex(
            @"^\s{0,3}([-*_])(\s*\1){2,}\s*$",
            RegexOptions.CultureInvariant
        );
        private static readonly Regex Image = new Regex(@"!\[[^\]]*\]\([^)]*\)", RegexOptions.CultureInvariant);
        private static readonly Regex Link = new Regex(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.CultureInvariant);
        private static readonly Regex AutoLink = new Regex(@"<(https?://[^>\s]+)>", RegexOptions.CultureInvariant);
        private static readonly Regex Html = new Regex(@"<!--.*?-->|</?[A-Za-z][^>]*>", RegexOptions.CultureInvariant);

        /// <summary>Makes the lines of some notes.</summary>
        /// <param name="markdown">The notes as GitHub holds them; null or empty gives no lines.</param>
        /// <returns>The lines in order.</returns>
        public static IReadOnlyList<UpdateNoteLine> ToLines(string markdown)
        {
            var lines = new List<UpdateNoteLine>();

            if (string.IsNullOrWhiteSpace(markdown))
            {
                return lines;
            }

            string text = markdown.Length > MostCharacters ? markdown.Substring(0, MostCharacters) : markdown;
            var paragraph = new StringBuilder();

            void EndParagraph()
            {
                if (paragraph.Length > 0)
                {
                    lines.Add(new UpdateNoteLine(UpdateNoteKind.Paragraph, paragraph.ToString()));
                    paragraph.Clear();
                }
            }

            foreach (string raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string line = raw.TrimEnd();

                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || Rule.IsMatch(line))
                {
                    EndParagraph();
                    continue;
                }

                if (line.Trim().Length == 0)
                {
                    EndParagraph();
                    continue;
                }

                Match heading = Heading.Match(line);

                if (heading.Success)
                {
                    EndParagraph();
                    Add(lines, UpdateNoteKind.Heading, heading.Groups[1].Value);
                    continue;
                }

                string quoted = line.TrimStart();

                if (quoted.StartsWith(">", StringComparison.Ordinal))
                {
                    line = quoted.TrimStart('>', ' ');
                }

                Match item = Item.Match(line);

                if (item.Success)
                {
                    EndParagraph();
                    Add(lines, UpdateNoteKind.Bullet, item.Groups[1].Value);
                    continue;
                }

                string plain = Plain(line);

                if (plain.Length == 0)
                {
                    continue;
                }

                if (paragraph.Length > 0)
                {
                    paragraph.Append(' ');
                }

                paragraph.Append(plain);
            }

            EndParagraph();
            return lines;
        }

        private static void Add(List<UpdateNoteLine> lines, UpdateNoteKind kind, string markdown)
        {
            string plain = Plain(markdown);

            if (plain.Length > 0)
            {
                lines.Add(new UpdateNoteLine(kind, plain));
            }
        }

        // One line of Markdown as plain words: images and HTML dropped, a link as its text, bold, strike and code marks gone.
        private static string Plain(string markdown)
        {
            string s = Image.Replace(markdown, string.Empty);
            s = Link.Replace(s, "$1");
            s = AutoLink.Replace(s, "$1");
            s = Html.Replace(s, string.Empty);
            s = s.Replace("**", string.Empty).Replace("~~", string.Empty).Replace("`", string.Empty);
            return s.Trim();
        }
    }
}
