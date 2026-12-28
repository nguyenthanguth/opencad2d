using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenCAD2D.MgdNames
{
    /// <summary>The table of Tables/Classes.tsv: which wrapper and which RXClass an object of a drawing has.</summary>
    internal static class Classes
    {
        internal static string File(string path)
        {
            var text = new StringBuilder(Generator.Head());
            text.Append("using System;\nusing System.Collections.Generic;\nusing GeometryHelper.Dxf;\n\n");
            text.Append("namespace OpenCAD2D.DatabaseServices\n{\n");
            Generator.Summary(text, "    ", "The classes of the objects of a drawing, from Tables/Classes.tsv.");
            text.Append("    internal static partial class ObjectClasses\n    {\n");
            text.Append("        // Looked up by type and never walked.\n");
            text.Append(
                "        private static readonly Dictionary<Type, ObjectClass> ByType = new Dictionary<Type, ObjectClass>\n"
            );
            text.Append("        {\n");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int number = 0;

            foreach (string line in System.IO.File.ReadLines(path))
            {
                number++;

                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                string[] cells = line.Split('\t');

                if (cells.Length != 5 || cells.Any(c => c.Length == 0) || !seen.Add(cells[0]))
                {
                    throw new InvalidDataException(
                        Path.GetFileName(path) + " line " + number + ": not five cells of a type not yet named."
                    );
                }

                string made = cells[1] == "-" ? "null" : "(database, handle) => new " + cells[1] + "(database, handle)";
                text.Append("            [typeof(").Append(cells[0]).Append(")] = new ObjectClass(\n");
                text.Append("                ").Append(made).Append(",\n");
                text.Append("                ").Append(Quoted(cells[2])).Append(",\n");
                text.Append("                ").Append(Quoted(cells[3])).Append(",\n");
                text.Append("                ").Append(Quoted(cells[4])).Append("\n");
                text.Append("            ),\n");
            }

            text.Append("        };\n    }\n}\n");
            return text.ToString();
        }

        private static string Quoted(string cell) => cell == "-" ? "null" : "\"" + cell + "\"";
    }
}
