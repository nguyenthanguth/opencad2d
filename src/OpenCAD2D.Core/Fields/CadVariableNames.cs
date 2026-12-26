using System;
using System.Collections.Generic;
using System.IO;

namespace OpenCAD2D
{
    /// <summary>
    /// The names of AutoCAD 2021's system variables, as its <c>SETVAR ?</c> lists them, with USERI1 to USERS5, which it leaves
    /// out: what tells a variable this app does not keep from a mistyped one.
    /// </summary>
    internal static class CadVariableNames
    {
        private static readonly Lazy<HashSet<string>> Names = new Lazy<HashSet<string>>(Read);

        /// <summary>Whether AutoCAD has a variable of this name, in either case.</summary>
        /// <param name="name">The name.</param>
        internal static bool Contains(string name) => Names.Value.Contains(name);

        private static HashSet<string> Read()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (
                Stream stream = typeof(CadVariableNames).Assembly.GetManifestResourceStream(
                    "OpenCAD2D.autocad-variables.txt"
                )
            )
            using (var reader = new StreamReader(stream))
            {
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    names.Add(line);
                }
            }

            return names;
        }
    }
}
