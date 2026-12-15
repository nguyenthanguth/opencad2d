using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenCAD2D
{
    /// <summary>
    /// AutoCAD's wild-card patterns (<c>wcmatch</c>), which -PURGE, -GROUP ?, Quick Select's * Wildcard Match and FIND with
    /// Use wildcards take: <c>*</c> any run of characters, <c>?</c> one character, <c>#</c> a digit, <c>@</c> a letter,
    /// <c>.</c> a character neither a letter nor a digit, <c>[AB]</c> one of those, <c>[~AB]</c> one not of those, a
    /// leading <c>~</c> anything the rest does not match, a comma between patterns any of them, and a back quote before a
    /// character that character itself. <c>WALL*,DOOR?</c> matches WALL-EXT and DOOR1.
    /// </summary>
    internal static class CadWildcard
    {
        /// <summary>
        /// The longest a match may run: a pattern of stars between fixed characters backtracks without end on a text that nearly
        /// matches, and a search of a drawing's names must not stall on one. No pattern a person means takes a thousandth of it.
        /// </summary>
        internal static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Gets whether a text matches a pattern as a whole; a text the pattern cannot be told to match or not within a second
        /// (see <see cref="ToRegex"/>) does not match.
        /// </summary>
        internal static bool IsMatch(string text, string pattern, bool ignoreCase)
        {
            try
            {
                return IsMatch(ToRegex(pattern, ignoreCase, true), text);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        /// <summary>
        /// Gets whether a regular expression made by <see cref="ToRegex"/> matches a text; a text it cannot be told to match or not
        /// within a second does not match, as for <see cref="IsMatch(string, string, bool)"/>.
        /// </summary>
        internal static bool IsMatch(Regex regex, string text)
        {
            try
            {
                return regex.IsMatch(text ?? string.Empty);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        /// <summary>
        /// The regular expression of a pattern: anchored at both ends for a whole text, else matching a run inside a text (a
        /// leading ~ is then taken as a letter).
        /// A run of stars is one star, and a match that runs past a second throws <see cref="RegexMatchTimeoutException"/> rather than
        /// hang (<c>*a*a*a*a*a*a*a*b</c> against sixty a's).
        /// </summary>
        internal static Regex ToRegex(string pattern, bool ignoreCase, bool whole)
        {
            var alternatives = new List<string>();
            var negated = new List<bool>();
            var part = new StringBuilder();
            string text = pattern ?? string.Empty;
            bool atStart = true;
            bool negate = false;
            bool afterStar = false;

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                bool wasStar = afterStar;
                afterStar = false;

                if (ch == '`' && i + 1 < text.Length)
                {
                    part.Append(Regex.Escape(text[++i].ToString()));
                    atStart = false;
                    continue;
                }

                if (ch == '~' && atStart && whole)
                {
                    negate = true;
                    atStart = false;
                    continue;
                }

                atStart = false;

                switch (ch)
                {
                    case ',':
                        alternatives.Add(part.ToString());
                        negated.Add(negate);
                        part.Clear();
                        negate = false;
                        atStart = true;
                        break;
                    case '*':
                        // A run of stars is one: each pair would multiply the paths a failed match walks.
                        afterStar = true;

                        if (!wasStar)
                        {
                            part.Append(".*");
                        }

                        break;
                    case '?':
                        part.Append('.');
                        break;
                    case '#':
                        part.Append("[0-9]");
                        break;
                    case '@':
                        part.Append("\\p{L}");
                        break;
                    case '.':
                        part.Append("[^\\p{L}0-9]");
                        break;
                    case '[':
                        int close = i + 2 < text.Length ? text.IndexOf(']', i + 2) : -1;

                        if (close == i + 2 && text[i + 1] == '~' && close + 1 < text.Length)
                        {
                            int next = text.IndexOf(']', close + 1);

                            if (next >= 0)
                            {
                                close = next;
                            }
                        }

                        if (close < 0)
                        {
                            part.Append("\\[");
                            break;
                        }

                        string inside = text.Substring(i + 1, close - i - 1);
                        bool not = inside.StartsWith("~", StringComparison.Ordinal);
                        part.Append(SetOf(not ? inside.Substring(1) : inside, not));
                        i = close;
                        break;
                    default:
                        part.Append(Regex.Escape(ch.ToString()));
                        break;
                }
            }

            alternatives.Add(part.ToString());
            negated.Add(negate);
            var all = new StringBuilder();

            for (int i = 0; i < alternatives.Count; i++)
            {
                if (i > 0)
                {
                    all.Append('|');
                }

                string body = whole ? "\\A(?:" + alternatives[i] + ")\\z" : "(?:" + alternatives[i] + ")";
                all.Append(negated[i] ? "\\A(?!" + body + ").*\\z" : body);
            }

            RegexOptions options =
                RegexOptions.CultureInvariant
                | RegexOptions.Singleline
                | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
            return new Regex(all.ToString(), options, MatchTimeout);
        }

        /// <summary>
        /// The regular expression of one bracket set, <paramref name="members"/> being the text between the brackets
        /// without a leading ~. A range runs from the character before a dash to the one after it; a range written back to
        /// front ([Z-A]) holds no character, and a set left with none matches no character ([Z-A]) or, negated
        /// ([~] and [~Z-A]), any one character, so that no pattern a user types is refused.
        /// </summary>
        private static string SetOf(string members, bool not)
        {
            var set = new StringBuilder();

            for (int k = 0; k < members.Length; k++)
            {
                if (k + 2 < members.Length && members[k + 1] == '-')
                {
                    if (members[k] <= members[k + 2])
                    {
                        set.Append(MemberOf(members[k])).Append('-').Append(MemberOf(members[k + 2]));
                    }

                    k += 2;
                    continue;
                }

                set.Append(MemberOf(members[k]));
            }

            if (set.Length == 0)
            {
                return not ? "." : "(?!)";
            }

            return (not ? "[^" : "[") + set + "]";
        }

        /// <summary>One character as a member of a regular expression set.</summary>
        private static string MemberOf(char member) =>
            member == '-' || member == '^' || member == ']' || member == '[' || member == '\\'
                ? "\\" + member
                : Regex.Escape(member.ToString());
    }
}
