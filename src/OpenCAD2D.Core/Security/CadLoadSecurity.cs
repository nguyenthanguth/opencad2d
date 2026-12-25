using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The gate in front of every file of code the presenter loads, as AutoCAD 2021's: SECURELOAD says what happens to a file
    /// outside the trusted folders, TRUSTEDPATHS lists those folders and LEGACYCODESEARCH says whether a search for a code file
    /// looks in the current and the drawing folder. AutoLISP's <c>load</c> and everything built on it asks
    /// <see cref="MayLoad(string)"/> before it reads a file, and the app's Python does the same for PYRUN and PYLOAD.
    /// </summary>
    /// <remarks>
    /// <para>
    /// SECURELOAD 0 loads from anywhere. 1, the start value, loads from a trusted folder and asks (<see cref="Ask"/>) about a
    /// file anywhere else: Always Load, Load Once or Do Not Load. 2 loads from a trusted folder only. The trusted folders are
    /// the folder of the program with every folder under it, and the entries of <see cref="TrustedPaths"/>: a folder, or a
    /// folder and every folder under it where the entry ends in <c>\...</c>. <c>D:\tools</c> trusts the files in
    /// <c>D:\tools</c> and not those in <c>D:\tools\old</c>; <c>D:\tools\...</c> trusts both.
    /// </para>
    /// <para>
    /// Folders are compared as Windows paths, in full and without regard to case. The instance can be used from any thread:
    /// the question itself is asked outside any lock, so it may show a window and wait.
    /// </para>
    /// </remarks>
    public sealed class CadLoadSecurity
    {
        private static readonly string[] CodeExtensions =
        {
            ".lsp",
            ".fas",
            ".vlx",
            ".mnl",
            ".scr",
            ".dcl",
            ".dll",
            ".arx",
            ".dvb",
            ".cuix",
            ".py",
        };

        private static readonly char[] PathSeparators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
        internal static readonly char[] InvalidPathChars = { '*', '?', '"', '<', '>', '|' };

        private static readonly string Program = FolderOf(
            CadSupportFolders.Default.ProgramFolder ?? AppDomain.CurrentDomain.BaseDirectory
        );
        private static readonly string ProgramLong = FolderOf(CadRemoteServer.LongPath(Program));

        private readonly object _lock = new object();
        private readonly HashSet<string> _once = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _secureLoad = 1;
        private string _trustedPaths = string.Empty;
        private List<Trusted> _trusted = new List<Trusted>();
        private bool _legacyCodeSearch;
        private List<AlwaysEntry> _always = new List<AlwaysEntry>();

        /// <summary>
        /// Gets or sets what happens to a file of code outside the trusted folders: 0 loads it, 1 asks (<see cref="Ask"/>), 2
        /// refuses it. Starts at 1, as AutoCAD does.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not 0, 1 or 2.</exception>
        public int SecureLoad
        {
            get
            {
                lock (_lock)
                {
                    return _secureLoad;
                }
            }
            set
            {
                if (value < 0 || value > 2)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "SECURELOAD is 0, 1 or 2.");
                }

                bool changed;

                lock (_lock)
                {
                    changed = _secureLoad != value;
                    _secureLoad = value;
                }

                RaiseChanged(changed);
            }
        }

        /// <summary>
        /// Gets or sets the folders trusted besides the program's, as AutoCAD's TRUSTEDPATHS: entries parted by <c>;</c>, an
        /// entry that ends in <c>\...</c> trusting that folder and every folder under it and any other the folder alone, so
        /// <c>D:\tools;D:\lisp\...</c> trusts <c>D:\tools</c>, <c>D:\lisp</c> and everything below <c>D:\lisp</c>. Spaces around an
        /// entry are dropped and an empty entry is skipped; a <c>%NAME%</c> is replaced by the environment variable when the value
        /// is set; an entry in quotes, with a wildcard or not starting at a drive or a share trusts nothing. Empty at the start;
        /// null is taken as empty, and any text is kept.
        /// </summary>
        public string TrustedPaths
        {
            get
            {
                lock (_lock)
                {
                    return _trustedPaths;
                }
            }
            set
            {
                string text = Environment.ExpandEnvironmentVariables(value ?? string.Empty);
                List<Trusted> parsed = Parse(text);
                bool changed;

                lock (_lock)
                {
                    changed = !string.Equals(_trustedPaths, text, StringComparison.Ordinal);
                    _trustedPaths = text;
                    _trusted = parsed;
                }

                RaiseChanged(changed);
            }
        }

        /// <summary>
        /// Gets or sets whether a search for a file of code (<c>findfile</c>, <c>load_dialog</c>, <c>load</c>) looks in the
        /// current folder and the folder of the drawing before the support folders, as AutoCAD's LEGACYCODESEARCH 1. Off at the
        /// start: a <c>.lsp</c> file lying beside the drawing is not found by its bare name.
        /// </summary>
        public bool LegacyCodeSearch
        {
            get
            {
                lock (_lock)
                {
                    return _legacyCodeSearch;
                }
            }
            set
            {
                bool changed;

                lock (_lock)
                {
                    changed = _legacyCodeSearch != value;
                    _legacyCodeSearch = value;
                }

                RaiseChanged(changed);
            }
        }

        /// <summary>
        /// Gets the folder of the program, the one the presenter's own linetypes, hatches and Python package lie in, with no
        /// closing backslash. It is trusted with every folder under it, whatever <see cref="TrustedPaths"/> says.
        /// </summary>
        public static string ProgramFolder => Program;

        /// <summary>
        /// Gets or sets the files answered Always Load, each as the SHA-256 of its bytes in lower-case hexadecimal, a bar and its
        /// full path: <c>9f86d0...0a08|C:\work\tools\label.lsp</c>. Such a file loads under SECURELOAD 1 with no question for as
        /// long as its bytes are the same, so a file edited since is asked about again. An entry that is not of this form is left
        /// out, and a second entry for one path replaces the first. Null is taken as empty.
        /// </summary>
        public IReadOnlyList<string> AlwaysLoaded
        {
            get
            {
                lock (_lock)
                {
                    return _always.Select(e => e.Hash + "|" + e.Path).ToList().AsReadOnly();
                }
            }
            set
            {
                var parsed = new List<AlwaysEntry>();

                foreach (string entry in value ?? Array.Empty<string>())
                {
                    int bar = entry == null ? -1 : entry.IndexOf('|');

                    if (bar != 64 || bar == entry.Length - 1 || !CadSettingsFile.IsHex(entry, bar))
                    {
                        continue;
                    }

                    string hash = entry.Substring(0, bar).ToLowerInvariant();
                    string plain = StripExtendedPrefix(entry.Substring(bar + 1));

                    if (!IsFullRoot(plain))
                    {
                        continue;
                    }

                    string path = Full(plain);

                    if (path == null)
                    {
                        continue;
                    }

                    string canonical = CadRemoteServer.LongPath(path);
                    parsed.RemoveAll(e => string.Equals(e.Canonical, canonical, StringComparison.OrdinalIgnoreCase));
                    parsed.Add(new AlwaysEntry(hash, path, canonical));
                }

                bool changed;

                lock (_lock)
                {
                    changed =
                        _always.Count != parsed.Count
                        || !_always.Zip(parsed, (a, b) => a.Hash == b.Hash && a.Path == b.Path).All(same => same);
                    _always = parsed;
                }

                RaiseChanged(changed);
            }
        }

        /// <summary>
        /// Gets or sets what asks about a file under SECURELOAD 1: it gets the full path and answers with one of
        /// <see cref="CadLoadAnswer"/>. The window shows AutoCAD's warning here. Null, as it is at the start, makes a library, a
        /// test or a console refuse the file, as AutoCAD's console does. An exception from it is a refusal and a line in the
        /// log.
        /// </summary>
        public Func<string, CadLoadAnswer> Ask { get; set; }

        /// <summary>
        /// Occurs when SECURELOAD, TRUSTEDPATHS, LEGACYCODESEARCH or <see cref="AlwaysLoaded"/> changes, which includes a file
        /// answered Always Load. Raised on the thread that made the change, after it; setting a value to what it is raises
        /// nothing.
        /// </summary>
        public event EventHandler Changed;

        /// <summary>
        /// Says whether a file lies in a trusted folder: the folder of the program and every folder under it, or a folder of
        /// <see cref="TrustedPaths"/>. Nothing is asked and the file need not exist.
        /// </summary>
        /// <param name="path">The file, in full or as the working folder reads it.</param>
        /// <returns>True when its folder is trusted; false too for a path that cannot be made into a full one.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public bool IsTrusted(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            string full = Full(path);
            return full != null && IsTrustedFull(full);
        }

        /// <summary>
        /// Decides whether a file of code may be loaded, in this order: SECURELOAD 0 loads it; a file in a trusted folder loads;
        /// SECURELOAD 2 refuses any other, an Always Load answer given before notwithstanding; under SECURELOAD 1 a file answered
        /// Load Once in this run, or Always Load with the same bytes, loads, and any other is asked about (<see cref="Ask"/>),
        /// and refused where nothing asks. Each refusal is one line of the log at the Debug level.
        /// </summary>
        /// <param name="path">The file, in full or as the working folder reads it.</param>
        /// <returns>True when it may be loaded.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public bool MayLoad(string path) => MayLoad(path, null);

        /// <summary>
        /// <see cref="MayLoad(string)"/> for a file that stands for a set of files, as the .csproj of a plugin given as source
        /// stands for its .cs files: one question is asked about the file, and Load Once and Always Load are kept against the
        /// bytes of the file and of every one of <paramref name="companions"/> together, so an edit to any of them is asked about
        /// again, once.
        /// </summary>
        /// <param name="path">The file asked about.</param>
        /// <param name="companions">The other files, in a fixed order; null or empty for the file alone.</param>
        /// <returns>True when it may be loaded.</returns>
        internal bool MayLoad(string path, IReadOnlyList<string> companions)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            int level = SecureLoad;

            if (level == 0)
            {
                return true;
            }

            string full = Full(path);

            if (full == null)
            {
                return Refused(path, level);
            }

            if (IsTrustedFull(full))
            {
                return true;
            }

            if (level >= 2)
            {
                return Refused(full, level);
            }

            if (Answered(full, companions))
            {
                return true;
            }

            Func<string, CadLoadAnswer> ask = Ask;

            if (ask == null)
            {
                return Refused(full, level);
            }

            CadLoadAnswer answer;

            try
            {
                answer = ask(full);
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "Load security: the question about " + full + " failed: " + exception.Message,
                    exception
                );
                return Refused(full, level);
            }

            if (answer == CadLoadAnswer.LoadOnce)
            {
                string once = OnceKey(full, companions);

                lock (_lock)
                {
                    _once.Add(once);
                }

                return true;
            }

            if (answer == CadLoadAnswer.AlwaysLoad)
            {
                Remember(full, companions);
                return true;
            }

            return Refused(full, level);
        }

        /// <summary>
        /// Forgets every file answered Always Load, which AutoCAD gives no way to do: each is asked about again under SECURELOAD
        /// 1. A file answered Load Once in this run stays answered.
        /// </summary>
        public void ForgetAlwaysLoaded()
        {
            bool changed;

            lock (_lock)
            {
                changed = _always.Count > 0;
                _always = new List<AlwaysEntry>();
            }

            RaiseChanged(changed);
        }

        /// <summary>
        /// Says whether a file is one of the kinds AutoCAD keeps out of the current and the drawing folder while
        /// LEGACYCODESEARCH is 0: <c>.lsp .fas .vlx .mnl .scr .dcl .dll .arx .dvb .cuix</c>, and <c>.py</c> for Python. Only the
        /// extension is read, without regard to case, so <c>label.LSP</c> is one and <c>notes.txt</c> and <c>acad.lin</c> are not.
        /// Trailing dots, trailing spaces and NTFS alternate data stream names (<c>:stream</c>) on the file name are stripped before
        /// reading the extension.
        /// </summary>
        /// <param name="path">A file name or path.</param>
        /// <returns>True for a file of code; false for null.</returns>
        public static bool IsCodeFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            int lastSep = path.LastIndexOfAny(PathSeparators);
            int nameStart =
                lastSep >= 0 ? lastSep + 1 : (path.Length >= 2 && IsAsciiLetter(path[0]) && path[1] == ':' ? 2 : 0);
            int colon = path.IndexOf(':', nameStart);
            string clean = (colon >= 0 ? path.Substring(0, colon) : path).TrimEnd('.', ' ');

            if (clean.Length <= nameStart)
            {
                return false;
            }

            try
            {
                return Array.IndexOf(CodeExtensions, Path.GetExtension(clean).ToLowerInvariant()) >= 0;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private bool IsTrustedFull(string full)
        {
            string canonical = CadRemoteServer.LongPath(full);
            string folder = FolderOf(Path.GetDirectoryName(canonical) ?? string.Empty);

            if (Within(folder, ProgramLong, true))
            {
                return true;
            }

            List<Trusted> trusted;

            lock (_lock)
            {
                trusted = _trusted;
            }

            return trusted.Any(t => Within(folder, t.Folder, t.Below));
        }

        // A file answered Load Once in this run, or Always Load with the bytes it has now.
        private bool Answered(string full, IReadOnlyList<string> companions)
        {
            string canonical = CadRemoteServer.LongPath(full);
            string onceKey = OnceKey(full, companions);
            bool listed;

            lock (_lock)
            {
                if (_once.Contains(onceKey))
                {
                    return true;
                }

                listed = _always.Any(e => string.Equals(e.Canonical, canonical, StringComparison.OrdinalIgnoreCase));
            }

            string hash = listed ? IdentityOf(full, companions) : null;

            lock (_lock)
            {
                return hash != null
                    && _always.Any(e =>
                        string.Equals(e.Canonical, canonical, StringComparison.OrdinalIgnoreCase) && e.Hash == hash
                    );
            }
        }

        private void Remember(string full, IReadOnlyList<string> companions)
        {
            string hash = IdentityOf(full, companions);

            // A file that cannot be read has no bytes to remember: it loads this once and is asked about again.
            if (hash == null)
            {
                return;
            }

            string canonical = CadRemoteServer.LongPath(full);

            lock (_lock)
            {
                var next = new List<AlwaysEntry>(_always);
                next.RemoveAll(e => string.Equals(e.Canonical, canonical, StringComparison.OrdinalIgnoreCase));
                next.Add(new AlwaysEntry(hash, full, canonical));
                _always = next;
            }

            RaiseChanged(true);
        }

        private static bool Refused(string path, int level)
        {
            GeometryHelperLog.Debug("Load security: refused " + path + " (SECURELOAD " + level + ")");
            return false;
        }

        private void RaiseChanged(bool changed)
        {
            if (changed)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        // The key of a Load Once answer: the file alone, or with the identity of the files it stands for, so that an edit to one
        // of them is asked about again.
        private static string OnceKey(string full, IReadOnlyList<string> companions)
        {
            string canonical = CadRemoteServer.LongPath(full);
            return companions == null || companions.Count == 0
                ? canonical
                : canonical + "|" + (IdentityOf(full, companions) ?? "?");
        }

        // What Always Load keeps: the SHA-256 of the file, or, where it stands for other files, of the lines "name|SHA-256" of the
        // file and of each of them in turn (the name as the folder of the file reads it); null where one cannot be read.
        private static string IdentityOf(string path, IReadOnlyList<string> companions)
        {
            string hash = HashOf(path);

            if (hash == null || companions == null || companions.Count == 0)
            {
                return hash;
            }

            string folder = FolderOf(Path.GetDirectoryName(Full(path)) ?? string.Empty);
            var lines = new StringBuilder();
            lines.Append('|').Append(hash).Append('\n');

            foreach (string companion in companions)
            {
                string companionHash = HashOf(companion);
                string full = Full(companion);

                if (companionHash == null || full == null)
                {
                    return null;
                }

                string name = Within(FolderOf(Path.GetDirectoryName(full) ?? string.Empty), folder, true)
                    ? full.Substring(folder.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    : full;
                lines.Append(name.ToLowerInvariant()).Append('|').Append(companionHash).Append('\n');
            }

            return CadSettingsFile.Sha256Hex(Encoding.UTF8.GetBytes(lines.ToString()));
        }

        private static string HashOf(string path)
        {
            try
            {
                return CadSettingsFile.Sha256OfFile(path);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        internal static string Full(string path)
        {
            try
            {
                return Path.GetFullPath(StripExtendedPrefix(path));
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }
        }

        internal static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        internal static bool IsSlash(char c) => c == '\\' || c == '/';

        internal static string StripExtendedPrefix(string path)
        {
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                return @"\\" + path.Substring(8);
            }

            if (
                path.StartsWith(@"\\?\", StringComparison.Ordinal)
                && path.Length >= 7
                && IsAsciiLetter(path[4])
                && path[5] == ':'
                && IsSlash(path[6])
            )
            {
                return path.Substring(4);
            }

            return path;
        }

        // True only for a fully qualified Windows drive path (X:\...) or UNC share path (\\server\share...) with no
        // wildcards, quotes or control characters; rejects drive-relative (\foo, C:foo), incomplete or blank UNC (\\, \\server\, \\ \ )
        // and device prefixes (\\.\, \\?\).
        internal static bool IsFullRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            for (int i = 0; i < path.Length; i++)
            {
                char c = path[i];

                if (c < 0x20 || Array.IndexOf(InvalidPathChars, c) >= 0)
                {
                    return false;
                }
            }

            if (path.Length >= 3 && IsAsciiLetter(path[0]) && path[1] == ':' && IsSlash(path[2]))
            {
                return path.IndexOf(':', 2) < 0;
            }

            if (path.Length >= 5 && IsSlash(path[0]) && IsSlash(path[1]) && !IsSlash(path[2]))
            {
                if (path.IndexOf(':') >= 0)
                {
                    return false;
                }

                int sep = path.IndexOfAny(PathSeparators, 2);

                if (sep < 3 || sep + 1 >= path.Length)
                {
                    return false;
                }

                string server = path.Substring(2, sep - 2).Trim();

                if (server.Length == 0 || server == "." || server == "?")
                {
                    return false;
                }

                int shareEnd = path.IndexOfAny(PathSeparators, sep + 1);
                string share = shareEnd < 0 ? path.Substring(sep + 1) : path.Substring(sep + 1, shareEnd - (sep + 1));
                return share.Trim().Length > 0;
            }

            return false;
        }

        // The full path of a folder with no closing backslash, so a drive's own folder is C: here.
        private static string FolderOf(string folder) =>
            (Full(folder) ?? folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        private static bool Within(string folder, string trusted, bool below) =>
            trusted.Length > 0
            && (
                string.Equals(folder, trusted, StringComparison.OrdinalIgnoreCase)
                || (
                    below
                    && folder.StartsWith(trusted + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                )
            );

        private static List<Trusted> Parse(string text)
        {
            var trusted = new List<Trusted>();

            foreach (string part in text.Split(';'))
            {
                string entry = part.Trim(' ');
                bool below = entry.EndsWith("\\...", StringComparison.Ordinal);

                if (below)
                {
                    entry = entry.Substring(0, entry.Length - 3);
                }

                entry = StripExtendedPrefix(entry);

                if (!IsFullRoot(entry))
                {
                    continue;
                }

                string folder = Full(entry);

                if (folder != null)
                {
                    trusted.Add(new Trusted(FolderOf(CadRemoteServer.LongPath(folder)), below));
                }
            }

            return trusted;
        }

        /// <summary>
        /// What tells one folder of TRUSTEDPATHS from another: the entry with its variables replaced, either slash as a
        /// backslash, no closing backslash and no regard to the case of letters, so <c>D:/share</c>, <c>d:\Share\</c> and
        /// <c>%DATA%</c> set to <c>D:\share</c> are one folder. The closing <c>\...</c> of subfolders is part of it; written
        /// <c>/...</c> it trusts the folder alone, and is that folder.
        /// </summary>
        /// <param name="entry">One entry.</param>
        /// <returns>The key, in capitals.</returns>
        internal static string FolderKey(string entry)
        {
            string text = Environment.ExpandEnvironmentVariables(entry ?? string.Empty).Trim();
            text = text.EndsWith("/...", StringComparison.Ordinal) ? text.Substring(0, text.Length - 4) : text;
            text = text.Replace('/', '\\');

            // "C:\" keeps its backslash, as the option page keeps it.
            return (text.Length > 3 ? text.TrimEnd('\\') : text).ToUpperInvariant();
        }

        /// <summary>
        /// The entries of <paramref name="now"/> with each folder that <paramref name="written"/> holds spelled as it is spelled
        /// there, so that a list given back with its variables replaced keeps the user's text; <paramref name="written"/> itself
        /// where both hold the same folders in the same order.
        /// </summary>
        /// <param name="written">The list as the user wrote it.</param>
        /// <param name="now">The list as it is now.</param>
        /// <returns>The list to keep.</returns>
        internal static string AsWritten(string written, string now)
        {
            List<string> old = Entries(written);
            List<string> current = Entries(now);
            List<string> keys = current.Select(FolderKey).ToList();

            // The folders of an entry: one, or several where a %NAME% of it holds a list.
            List<List<string>> held = old.Select(e =>
                    Entries(Environment.ExpandEnvironmentVariables(e)).Select(FolderKey).ToList()
                )
                .ToList();

            if (held.SelectMany(k => k).SequenceEqual(keys))
            {
                return written ?? string.Empty;
            }

            var kept = new List<string>();

            for (int i = 0; i < current.Count; )
            {
                // The first entry as written that holds the folders standing here, the most folders first.
                int found = -1;

                for (int j = 0; j < old.Count; j++)
                {
                    int count = held[j].Count;

                    if (
                        count > 0
                        && (found < 0 || count > held[found].Count)
                        && i + count <= keys.Count
                        && held[j].SequenceEqual(keys.Skip(i).Take(count))
                    )
                    {
                        found = j;
                    }
                }

                kept.Add(found < 0 ? current[i] : old[found]);
                i += found < 0 ? 1 : held[found].Count;
            }

            return string.Join(";", kept);
        }

        private static List<string> Entries(string list) =>
            (list ?? string.Empty).Split(';').Select(e => e.Trim()).Where(e => e.Length > 0).ToList();

        private readonly struct Trusted
        {
            internal Trusted(string folder, bool below)
            {
                Folder = folder;
                Below = below;
            }

            internal string Folder { get; }

            internal bool Below { get; }
        }

        private readonly struct AlwaysEntry
        {
            internal AlwaysEntry(string hash, string path, string canonical)
            {
                Hash = hash;
                Path = path;
                Canonical = canonical;
            }

            internal string Hash { get; }

            internal string Path { get; }

            internal string Canonical { get; }
        }
    }
}
