using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Where each file of the original is in the copy. The folder of the input is copied as it lies; what the projects refer
    /// to outside it goes under <c>_outside</c>. Nothing here writes to the original.
    /// </summary>
    internal sealed class ToolCopy
    {
        private static readonly HashSet<string> LeftOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bin",
            "obj",
            ".vs",
            ".git",
        };

        // The original folders that are copied, and where to: the input's first.
        private readonly List<(string From, string To)> _folders = new List<(string, string)>();
        private readonly SortedDictionary<string, string> _files = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly SortedDictionary<string, string> _originals = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );

        // Folders of which some files alone are taken, and where to.
        private readonly SortedDictionary<string, string> _flat = new SortedDictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly HashSet<string> _alone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ToolCopy(string root, string output)
        {
            Root = root;
            Output = output;
        }

        public string Root { get; }

        public string Output { get; }

        /// <summary>The original files of the copy, in the order of their paths.</summary>
        public IEnumerable<string> Files => _files.Keys;

        /// <summary>The folders that were left out or could not be entered.</summary>
        public List<string> Skipped { get; } = new List<string>();

        public static bool IsInside(string path, string folder)
        {
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            string other = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return other.Equals(full, StringComparison.OrdinalIgnoreCase)
                || other.StartsWith(
                    Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase
                );
        }

        /// <summary>The folders of the original that are copied whole.</summary>
        public IEnumerable<string> Folders => _folders.Select(f => f.From);

        /// <summary>Where a file or folder of the original lies in the copy; null for one that is not copied.</summary>
        public string Map(string original)
        {
            string full = Path.GetFullPath(original);
            if (_files.TryGetValue(full, out string file))
            {
                return file;
            }

            if (_flat.TryGetValue(Path.TrimEndingDirectorySeparator(full), out string flat))
            {
                return flat;
            }

            foreach ((string from, string to) in _folders)
            {
                if (IsInside(full, from))
                {
                    string relative = Path.GetRelativePath(from, full);
                    bool leftOut = relative.Split(Path.DirectorySeparatorChar).Any(LeftOut.Contains);
                    string mapped = relative == "." ? to : Path.Combine(to, relative);
                    if (!leftOut && (_originals.ContainsKey(mapped) || Directory.Exists(full)))
                    {
                        return mapped;
                    }
                }
            }

            return null;
        }

        /// <summary>The original of a file of the copy; null for one that has none.</summary>
        public string Original(string copy) =>
            _originals.TryGetValue(Path.GetFullPath(copy), out string original) ? original : null;

        /// <summary>Takes a folder of the original into the copy, under <c>_outside</c> where it is not the input's own.</summary>
        public void AddFolder(string folder)
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (_folders.Any(f => IsInside(folder, f.From)) || !Directory.Exists(folder))
            {
                return;
            }

            string to =
                _folders.Count == 0 && folder.Equals(Root, StringComparison.OrdinalIgnoreCase)
                    ? Output
                    : Unused(Path.Combine(Output, "_outside", Path.GetFileName(folder)));
            _folders.Add((folder, to));
            var pending = new Stack<string>();
            pending.Push(folder);
            while (pending.Count > 0)
            {
                string at = pending.Pop();
                var here = new DirectoryInfo(at);
                foreach (FileInfo file in here.GetFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                {
                    Add(file.FullName, Path.Combine(to, Path.GetRelativePath(folder, file.FullName)));
                }

                foreach (
                    DirectoryInfo sub in here.GetDirectories()
                        .OrderByDescending(d => d.Name, StringComparer.OrdinalIgnoreCase)
                )
                {
                    // A link to a folder may lead anywhere, the copy itself among it.
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        Skipped.Add(sub.FullName);
                    }
                    else if (!LeftOut.Contains(sub.Name))
                    {
                        pending.Push(sub.FullName);
                    }
                }
            }
        }

        /// <summary>Takes the files of one folder that a pattern names, and nothing else of the folder.</summary>
        public void AddFiles(string folder, string pattern)
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (!_flat.TryGetValue(folder, out string to))
            {
                to = Unused(Path.Combine(Output, "_outside", "_files", Path.GetFileName(folder)));
                _flat[folder] = to;
            }

            foreach (
                string file in Directory.GetFiles(folder, pattern).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            )
            {
                if (!_files.ContainsKey(file))
                {
                    _alone.Add(file);
                    Add(file, Path.Combine(to, Path.GetFileName(file)));
                }
            }
        }

        /// <summary>Takes one file of the original to a place of the copy that is chosen for it.</summary>
        public void AddFileAt(string file, string to)
        {
            _alone.Add(file);
            Add(file, to);
        }

        /// <summary>Whether a file was taken alone, to a place that does not lie to its neighbours as the original did.</summary>
        public bool IsAlone(string file) => _alone.Contains(file);

        /// <summary>Takes one file into the copy.</summary>
        public void AddFile(string file)
        {
            file = Path.GetFullPath(file);
            if (!File.Exists(file) || Map(file) != null)
            {
                return;
            }

            string to = IsInside(file, Root)
                ? Path.Combine(Output, Path.GetRelativePath(Root, file))
                : Unused(
                    Path.Combine(
                        Output,
                        "_outside",
                        "_files",
                        Path.GetFileName(Path.GetDirectoryName(file)),
                        Path.GetFileName(file)
                    )
                );
            if (!IsInside(file, Root))
            {
                _alone.Add(file);
            }

            Add(file, to);
        }

        private void Add(string from, string to)
        {
            if (!_files.ContainsKey(from))
            {
                _files[from] = to;
                _originals[to] = from;
            }
        }

        private string Unused(string path)
        {
            string candidate = path;
            for (
                int i = 2;
                _originals.ContainsKey(candidate)
                    || _folders.Any(f => f.To.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                    || _flat.Values.Contains(candidate, StringComparer.OrdinalIgnoreCase);
                i++
            )
            {
                candidate = Path.Combine(
                    Path.GetDirectoryName(path),
                    Path.GetFileNameWithoutExtension(path) + "-" + i + Path.GetExtension(path)
                );
            }

            return candidate;
        }

        /// <summary>Writes the files of the copy, as they are in the original.</summary>
        public void Write()
        {
            Directory.CreateDirectory(Output);
            foreach (KeyValuePair<string, string> file in _files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file.Value));
                File.Copy(file.Key, file.Value);
                File.SetAttributes(file.Value, File.GetAttributes(file.Value) & ~FileAttributes.ReadOnly);
            }
        }
    }
}
