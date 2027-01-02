using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The user's <c>acad.pgp</c>: where it is looked for, how it is read, and how the command aliases are written back to it as
    /// AutoCAD's alias editor does, leaving the rest of the file as it was: its comments, its external commands, the alias lines
    /// nobody changed, its encoding and its line endings. Reading the lines of an alias is <see cref="CadShortcuts"/>.
    /// </summary>
    internal static class CadPgpFile
    {
        private const string Header =
            "; acad.pgp: the command aliases of OpenCAD2D, one ALIAS, *COMMAND to a line, as AutoCAD's acad.pgp keeps them."; // not translated: written into acad.pgp

        private const string Section = "; ----------------  User Defined Command Aliases  ----------------"; // not translated: written into acad.pgp

        private const string SectionName = "User Defined Command Aliases"; // not translated: written into acad.pgp

        /// <summary>An alias the file gave a registry: the command it was given, and the one it had before (null for none).</summary>
        internal readonly struct Applied
        {
            internal Applied(string target, string replaced)
            {
                Target = target;
                Replaced = replaced;
            }

            internal string Target { get; }

            internal string Replaced { get; }
        }

        /// <summary>
        /// The acad.pgp files that are read, in order, the later one winning: the first <c>acad.pgp</c> of the support folders
        /// (the drawing's own folder is not looked in, so that every drawing reads the same files, as AutoCAD reads its file once for the
        /// session), then the user's own file where it is there and is another file.
        /// </summary>
        /// <param name="supportFolders">The support folders in order.</param>
        /// <param name="userPath">The user's file, or null for none.</param>
        /// <returns>The paths of the files that exist.</returns>
        internal static List<string> FilesOf(IEnumerable<string> supportFolders, string userPath)
        {
            var files = new List<string>();

            foreach (string folder in supportFolders ?? Array.Empty<string>())
            {
                try
                {
                    string path = Path.Combine(folder, "acad.pgp");

                    if (File.Exists(path))
                    {
                        files.Add(Path.GetFullPath(path));
                        break;
                    }
                }
                catch (Exception exception) when (IsFileFault(exception))
                {
                    GeometryHelperLog.Debug(
                        "CadPgpFile: " + folder + " was not looked in (" + exception.Message + ")."
                    );
                }
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(userPath) && File.Exists(userPath))
                {
                    string own = Path.GetFullPath(userPath);

                    if (!files.Contains(own, StringComparer.OrdinalIgnoreCase))
                    {
                        files.Add(own);
                    }
                }
            }
            catch (Exception exception) when (IsFileFault(exception))
            {
                GeometryHelperLog.Debug("CadPgpFile: " + userPath + " was not looked for (" + exception.Message + ").");
            }

            return files;
        }

        /// <summary>
        /// The lines of an acad.pgp, whatever its encoding (UTF-8 with or without a mark, UTF-16 with a mark, or one byte to a
        /// character as AutoCAD writes it).
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The lines.</returns>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        /// <exception cref="UnauthorizedAccessException">Thrown when the file may not be read.</exception>
        internal static List<string> ReadLines(string path) =>
            Split(Decode(File.ReadAllBytes(path), out _), out _, out _);

        /// <summary>
        /// The lines of an acad.pgp after some aliases are set and some removed. An alias line of <paramref name="set"/> keeps its
        /// place, and is written again, its trailing comment kept, only where its command differs; one of <paramref name="removed"/> is dropped;
        /// an alias of <paramref name="set"/> the lines do not have is added at the end, under User Defined Command Aliases, in
        /// alphabetical order; every other line, a comment, an external command or an alias not named, is kept as it is. A file with no
        /// line begins with a comment saying what it is.
        /// </summary>
        /// <param name="lines">The lines of the file as they are; empty for a file not there.</param>
        /// <param name="set">The aliases to set, each to a command's name.</param>
        /// <param name="removed">The aliases to take out.</param>
        /// <param name="notAdded">The aliases of <paramref name="set"/> that are not added where the lines have none (those AutoCAD's own table already gives); null for none.</param>
        /// <returns>The lines of the file.</returns>
        internal static List<string> Edit(
            IReadOnlyList<string> lines,
            IReadOnlyDictionary<string, string> set,
            ISet<string> removed,
            ISet<string> notAdded = null
        )
        {
            var result = new List<string>(lines.Count + set.Count + 3);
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
                            : Line(AliasOf(line), command) + CommentOf(line)
                    );
                }
                else if (!removed.Contains(alias))
                {
                    result.Add(line);
                }
            }

            List<KeyValuePair<string, string>> fresh = set.Where(p =>
                    !done.Contains(p.Key) && (notAdded == null || !notAdded.Contains(p.Key))
                )
                .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Key, StringComparer.Ordinal)
                .ToList();

            if (fresh.Count > 0)
            {
                if (lines.Count == 0)
                {
                    result.Add(Header);
                    result.Add(string.Empty);
                    result.Add(Section);
                }
                else if (!lines.Any(l => l.IndexOf(SectionName, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    result.Add(string.Empty);
                    result.Add(Section);
                }

                result.AddRange(fresh.Select(p => Line(p.Key.ToUpperInvariant(), p.Value)));
            }

            return result;
        }

        /// <summary>
        /// Changes the aliases of the file at <paramref name="path"/> as <see cref="Edit"/> does, making the file where it is not and
        /// leaving it alone where nothing changes. The file keeps its encoding (a mark where it had one; bytes that are no UTF-8 go
        /// back as they came) and its line endings, and is written in one piece under the lock file of the settings; the old file is as it
        /// was where the new one cannot be written.
        /// </summary>
        /// <param name="path">The acad.pgp.</param>
        /// <param name="set">The aliases to set.</param>
        /// <param name="removed">The aliases to take out.</param>
        /// <param name="notAdded">The aliases of <paramref name="set"/> that are not added where the file has no line for them; null for none.</param>
        /// <param name="changed">Whether the file was written.</param>
        /// <returns>Null where the file is as asked; else the reason it could not be read or written.</returns>
        internal static string Write(
            string path,
            IReadOnlyDictionary<string, string> set,
            ISet<string> removed,
            ISet<string> notAdded,
            out bool changed
        )
        {
            bool wrote = false;

            try
            {
                // Read, edit and write under the one lock, so that another copy of the app cannot change the file between.
                CadSettingsFile.WithLock(path, () =>
                {
                    byte[] bytes = File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>();
                    string text = Decode(bytes, out Encoding encoding);
                    List<string> before = Split(text, out string newline, out bool endsWithNewline);
                    List<string> after = Edit(before, set, removed, notAdded);

                    if (after.SequenceEqual(before))
                    {
                        return;
                    }

                    string written =
                        string.Join(newline, after) + (endsWithNewline || bytes.Length == 0 ? newline : string.Empty);
                    CadSettingsFile.Write(path, written, encoding);
                    wrote = true;
                });
                changed = wrote;
                return null;
            }
            catch (Exception exception) when (IsFileFault(exception))
            {
                GeometryHelperLog.Debug("CadPgpFile: acad.pgp could not be written: " + exception.Message);
                changed = false;
                return exception.Message;
            }
        }

        /// <summary>Gets the encoding of the bytes of a file and its text, without the mark.</summary>
        private static string Decode(byte[] bytes, out Encoding writeAs)
        {
            int mark = 0;

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                writeAs = new UTF8Encoding(true);
                mark = 3;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                writeAs = new UnicodeEncoding(false, true);
                mark = 2;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                writeAs = new UnicodeEncoding(true, true);
                mark = 2;
            }
            else
            {
                try
                {
                    string utf8 = new UTF8Encoding(false, true).GetString(bytes);
                    writeAs = new UTF8Encoding(false);
                    return utf8;
                }
                catch (DecoderFallbackException)
                {
                    // One byte to a character, as AutoCAD writes it in the code page of its system: kept byte for byte, since
                    // only the ASCII of an alias line is ever read and no character above it is changed.
                    writeAs = Encoding.GetEncoding(28591);
                    return writeAs.GetString(bytes);
                }
            }

            return writeAs.GetString(bytes, mark, bytes.Length - mark);
        }

        /// <summary>Splits a text into its lines, giving the line ending it uses (the first found; the system's where it has none) and whether it ends with one.</summary>
        private static List<string> Split(string text, out string newline, out bool endsWithNewline)
        {
            newline =
                text.Contains("\r\n") ? "\r\n"
                : text.Contains("\n") ? "\n"
                : text.Contains("\r") ? "\r"
                : Environment.NewLine;
            var lines = new List<string>(text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None));
            endsWithNewline = lines.Count > 0 && lines[lines.Count - 1].Length == 0;

            if (endsWithNewline)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            return lines;
        }

        /// <summary>The comment at the end of a line, with the blanks before its semicolon; empty where it has none.</summary>
        private static string CommentOf(string line)
        {
            int semicolon = line.IndexOf(';');

            if (semicolon < 0)
            {
                return string.Empty;
            }

            int start = semicolon;

            while (start > 0 && char.IsWhiteSpace(line[start - 1]))
            {
                start--;
            }

            return line.Substring(start);
        }

        private static bool IsFileFault(Exception exception) =>
            exception is IOException
            || exception is UnauthorizedAccessException
            || exception is ArgumentException
            || exception is NotSupportedException
            || exception is System.Security.SecurityException;

        /// <summary>The alias of an alias line as it is written, its letters as they are (a byte above ASCII in a file of one byte to a character must not change).</summary>
        private static string AliasOf(string line)
        {
            int semicolon = line.IndexOf(';');
            string code = semicolon < 0 ? line : line.Substring(0, semicolon);
            return code.Split(',')[0].Trim();
        }

        /// <summary>The aliases of the lines of an acad.pgp; null where it cannot be read.</summary>
        /// <param name="path">The file.</param>
        internal static HashSet<string> AliasesOf(string path)
        {
            try
            {
                return new HashSet<string>(
                    CadShortcuts.ReadPgp(ReadLines(path), out _).Select(p => p.Key),
                    StringComparer.OrdinalIgnoreCase
                );
            }
            catch (Exception exception) when (IsFileFault(exception))
            {
                GeometryHelperLog.Debug("CadPgpFile: acad.pgp could not be read: " + exception.Message);
                return null;
            }
        }

        private static string Line(string alias, string command) => alias + ", *" + command.ToUpperInvariant();
    }
}
