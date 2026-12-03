using System;
using System.IO;

namespace OpenCAD2D
{
    /// <summary>The questions the core asks of two full paths.</summary>
    internal static class CadPaths
    {
        /// <summary>
        /// Whether two full paths are on one root, a drive or a server and share, the letter case ignored: <c>D:\Plans</c> and
        /// <c>d:\Plans\a\x.dwg</c> are, <c>\\serverA\share\a</c> and <c>\\serverA\shareB\a</c> are not, nor are
        /// <c>\\serverA\share</c> and <c>\\serverB\share</c>. A path is only relative to a folder within one root.
        /// </summary>
        /// <param name="a">The first full path, with or without a closing separator.</param>
        /// <param name="b">The second full path.</param>
        /// <returns>True where both have the same root.</returns>
        internal static bool SameRoot(string a, string b) =>
            string.Equals(
                Path.GetPathRoot(a.TrimEnd('\\', '/') + "\\"),
                Path.GetPathRoot(b.TrimEnd('\\', '/') + "\\"),
                StringComparison.OrdinalIgnoreCase
            );
    }
}
