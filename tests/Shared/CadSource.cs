using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenCAD2D.TextGuard
{
    /// <summary>The repository's own source files, for the guards that read them.</summary>
    internal static class CadSource
    {
        private static readonly string[] Projects = { "Core", "Wpf", "App", "Rendering" };

        public static string Root()
        {
            string root = AppContext.BaseDirectory;

            while (!File.Exists(Path.Combine(root, "OpenCAD2D.slnx")))
            {
                root = Path.GetDirectoryName(root);
            }

            return root;
        }

        /// <summary>The files of a kind in the projects whose texts a user reads, each by its path from the root and its text.</summary>
        public static List<KeyValuePair<string, string>> Files(string extension)
        {
            string root = Root();
            return Projects
                .SelectMany(p =>
                    Directory.EnumerateFiles(
                        Path.Combine(root, "src", "OpenCAD2D." + p),
                        "*" + extension,
                        SearchOption.AllDirectories
                    )
                )
                .Select(f => f.Substring(root.Length).Replace('\\', '/').TrimStart('/'))
                .Where(f =>
                    !f.Contains("/obj/") && !f.Contains("/bin/") && f.EndsWith(extension, StringComparison.Ordinal)
                )
                .OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => new KeyValuePair<string, string>(f, File.ReadAllText(Path.Combine(root, f))))
                .ToList();
        }

        public static string Shared(string name) => File.ReadAllText(Path.Combine(Root(), "tests", "Shared", name));
    }
}
