using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// Writes the command aliases back to the user's <c>acad.pgp</c>, as AutoCAD's alias editor does, leaving the rest of the file as
    /// it was: its comments, its external commands and the alias lines nobody changed. Reading it is <see cref="CadShortcuts"/>.
    /// </summary>
    internal static class CadPgpFile
    {
        private const string Header =
            "; acad.pgp: the command aliases of OpenCAD2D, one ALIAS, *COMMAND to a line, as AutoCAD's acad.pgp keeps them.";

        /// <summary>
        /// The lines of an acad.pgp after some aliases are set and some removed. An alias line of <paramref name="set"/> keeps its
        /// place and is written again only where its command differs; one of <paramref name="removed"/> is dropped; an alias of
        /// <paramref name="set"/> the lines do not have is added at the end in alphabetical order; every other line, a comment, an external
        /// command or an alias not named, is kept as it is. A file with no line begins with a comment saying what it is.
        /// </summary>
        /// <param name="lines">The lines of the file as they are; empty for a file not there.</param>
        /// <param name="set">The aliases to set, each to a command's name.</param>
        /// <param name="removed">The aliases to take out.</param>
        /// <returns>The lines of the file.</returns>
        internal static List<string> Edit(
            IReadOnlyList<string> lines,
            IReadOnlyDictionary<string, string> set,
            ISet<string> removed
        )
        {
            var result = new List<string>(lines.Count + set.Count + 1);
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string line in lines)
            {
                List<KeyValuePair<string, string>> read = CadShortcuts.ReadPgp(new[] { line }, out _);

                if (read.Count == 0)
                {
                    result.Add(line);
                    continue;
                }

                string alias = read[0].Key;

                if (set.TryGetValue(alias, out string command))
                {
                    done.Add(alias);
                    result.Add(
                        string.Equals(command, read[0].Value, StringComparison.OrdinalIgnoreCase)
                            ? line
                            : Line(alias, command)
                    );
                }
                else if (!removed.Contains(alias))
                {
                    result.Add(line);
                }
            }

            if (lines.Count == 0)
            {
                result.Add(Header);
            }

            foreach (
                KeyValuePair<string, string> pair in set.Where(p => !done.Contains(p.Key))
                    .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(p => p.Key, StringComparer.Ordinal)
            )
            {
                result.Add(Line(pair.Key, pair.Value));
            }

            return result;
        }

        /// <summary>
        /// Changes the aliases of the file at <paramref name="path"/> as <see cref="Edit"/> does, making the file where it is not
        /// and leaving it alone where nothing changes; the old file is as it was where the new one cannot be written.
        /// </summary>
        /// <param name="path">The acad.pgp.</param>
        /// <param name="set">The aliases to set.</param>
        /// <param name="removed">The aliases to take out.</param>
        /// <param name="error">The reason the file could not be read or written; null where it could.</param>
        /// <returns>Whether the file is as asked.</returns>
        internal static bool Write(
            string path,
            IReadOnlyDictionary<string, string> set,
            ISet<string> removed,
            out string error
        )
        {
            error = null;

            try
            {
                string[] before = File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
                List<string> after = Edit(before, set, removed);

                if (before.Length > 0 && after.SequenceEqual(before))
                {
                    return true;
                }

                CadSettingsFile.EnsureDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                CadSettingsFile.ReplacingText(
                    path,
                    string.Join(Environment.NewLine, after) + Environment.NewLine,
                    new UTF8Encoding(false)
                );
                return true;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is System.Security.SecurityException
                )
            {
                GeometryHelperLog.Debug("CadPgpFile: acad.pgp could not be written: " + exception.Message);
                error = exception.Message;
                return false;
            }
        }

        private static string Line(string alias, string command) =>
            alias.ToUpperInvariant() + ", *" + command.ToUpperInvariant();
    }
}
