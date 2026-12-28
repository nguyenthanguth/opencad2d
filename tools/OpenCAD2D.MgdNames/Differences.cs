using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenCAD2D.MgdNames
{
    /// <summary>
    /// DIFFERENCES.md as the comparison reads it: the tables under "## To come" and "## Differs", a row of three cells each:
    /// names in backticks, what, bundle. A name is a type as written after "OpenCAD2D." (<c>EditorInput.Editor</c>), a
    /// member of it (<c>EditorInput.Editor.GetCorner</c>) or all its members (<c>EditorInput.Editor.*</c>).
    /// </summary>
    public sealed class Differences
    {
        private readonly Dictionary<string, bool> _names = new(StringComparer.Ordinal);

        /// <summary>Gets the names of the rows and whether each is under "Differs", sorted by name.</summary>
        public IEnumerable<(string Name, bool Differs)> Names =>
            _names.OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => (n.Key, n.Value));

        /// <summary>Reads the tables of the file.</summary>
        /// <param name="lines">Its lines.</param>
        /// <returns>The rows; a row with another number of cells, no name or no bundle throws.</returns>
        public static Differences Read(IEnumerable<string> lines)
        {
            if (lines == null)
            {
                throw new ArgumentNullException(nameof(lines));
            }

            var found = new Differences();
            string section = string.Empty;

            foreach (string line in lines)
            {
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    section = line.Substring(3).Trim();
                    continue;
                }

                bool differs = section == "Differs";
                if ((!differs && section != "To come") || !line.StartsWith('|'))
                {
                    continue;
                }

                // A pipe of the text is written "\|".
                string[] cells = Regex.Split(line.Trim().Trim('|'), @"(?<!\\)\|").Select(c => c.Trim()).ToArray();
                if (cells[0] == "Name" || cells[0].StartsWith("---", StringComparison.Ordinal))
                {
                    continue;
                }

                List<string> names = Regex.Matches(cells[0], "`([^`]+)`").Select(m => m.Groups[1].Value).ToList();
                if (cells.Length != 3 || names.Count == 0 || cells[1].Length == 0 || cells[2].Length == 0)
                {
                    throw new InvalidDataException("Not a row of name, what and bundle: " + line);
                }

                foreach (string name in names)
                {
                    found._names[name] = differs || (found._names.TryGetValue(name, out bool before) && before);
                }
            }

            return found;
        }

        // What is not there is said by a row of the type or of the member, in either table.
        internal bool SaysMissing(string type, string member) =>
            _names.ContainsKey(type) || _names.ContainsKey(type + ".*") || _names.ContainsKey(type + "." + member);

        // What is there and is otherwise needs a row under "Differs".
        internal bool SaysDiffers(string name) => _names.TryGetValue(name, out bool differs) && differs;

        internal bool SaysDiffers(string type, string member) =>
            SaysDiffers(type + "." + member) || SaysDiffers(type + ".*");
    }
}
