using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenCAD2D.MgdNames
{
    /// <summary>
    /// The table of Tables/Classes.tsv: the one RXClass of each row, and which wrapper an object of a drawing has.
    /// </summary>
    internal static class Classes
    {
        // One row; "-" is read as no value.
        private sealed record Row(
            string Type,
            string Wrapper,
            string Name,
            string DxfName,
            string Parent,
            string Version,
            string AppName,
            int Flags
        );

        /// <summary>Gets the lines of the wrappers of objects of a drawing, one for each type of the library.</summary>
        internal static string Objects(string path)
        {
            var text = new StringBuilder(Generator.Head());
            text.Append("using System;\nusing System.Collections.Generic;\nusing GeometryHelper.Dxf;\n");
            text.Append("using OpenCAD2D.Runtime;\n\nnamespace OpenCAD2D.DatabaseServices\n{\n");
            Generator.Summary(text, "    ", "The classes of the objects of a drawing, from Tables/Classes.tsv.");
            text.Append("    internal static partial class ObjectClasses\n    {\n");
            text.Append("        // Looked up by type and never walked.\n");
            text.Append(
                "        private static readonly Dictionary<Type, ObjectClass> ByType = new Dictionary<Type, ObjectClass>\n"
            );
            text.Append("        {\n");

            foreach (Row row in Read(path).Where(r => r.Type != null))
            {
                string made = Made(row) ? "(database, handle) => new " + row.Wrapper + "(database, handle)" : "null";
                text.Append("            [typeof(").Append(row.Type).Append(")] = new ObjectClass(\n");
                text.Append("                ").Append(made).Append(",\n");
                text.Append("                RXClasses.Named(").Append(Quoted(row.Name)).Append(")\n");
                text.Append("            ),\n");
            }

            text.Append("        };\n    }\n}\n");
            return text.ToString();
        }

        /// <summary>Gets the one RXClass of each row, each after the one it derives from.</summary>
        internal static string RxClasses(string path)
        {
            List<Row> rows = Read(path);
            Dictionary<string, Row> named = rows.ToDictionary(r => r.Name, StringComparer.Ordinal);
            var text = new StringBuilder(Generator.Head());
            text.Append("using System;\nusing OpenCAD2D.DatabaseServices;\n\nnamespace OpenCAD2D.Runtime\n{\n");
            Generator.Summary(text, "    ", "The classes OpenCAD2D knows, from Tables/Classes.tsv.");
            text.Append("    internal static partial class RXClasses\n    {\n");
            text.Append("        // A parent before its children, else by name.\n");
            text.Append("        private static void Declare()\n        {\n");

            foreach (Row row in rows.OrderBy(r => Depth(named, r)).ThenBy(r => r.Name, StringComparer.Ordinal))
            {
                string type = row.Wrapper == null ? "null" : "typeof(" + row.Wrapper.Trim('(', ')') + ")";
                string parent = row.Parent == null ? "null" : Quoted(row.Parent);
                text.Append("            Add(\n");
                text.Append("                ").Append(Quoted(row.Name)).Append(",\n");
                text.Append("                ").Append(Quoted(row.DxfName ?? string.Empty)).Append(",\n");
                text.Append("                ").Append(Quoted(row.AppName ?? string.Empty)).Append(",\n");
                text.Append("                ").Append(Quoted((row.Version ?? "0.0") + ".0.0")).Append(",\n");
                text.Append("                ").Append(row.Flags).Append(",\n");
                text.Append("                ").Append(parent).Append(",\n");
                text.Append("                ").Append(type).Append("\n");
                text.Append("            );\n");
            }

            // An entity of a class the library has no type of: the reader keeps it, and its DXF name says which it is.
            foreach (
                Row row in rows.Where(r => r.Type == null && r.DxfName != null && IsEntity(named, r))
                    .OrderBy(r => r.DxfName, StringComparer.Ordinal)
            )
            {
                text.Append("            ToldByDxfName.Add(")
                    .Append(Quoted(row.DxfName))
                    .Append(", Named(")
                    .Append(Quoted(row.Name))
                    .Append("));\n");
            }

            text.Append("        }\n    }\n}\n");
            return text.ToString();
        }

        private static bool Made(Row row) => row.Wrapper != null && row.Wrapper[0] != '(';

        private static int Depth(Dictionary<string, Row> named, Row row) =>
            row.Parent == null ? 0 : 1 + Depth(named, named[row.Parent]);

        private static bool IsEntity(Dictionary<string, Row> named, Row row) =>
            row.Parent != null && (row.Parent == "AcDbEntity" || IsEntity(named, named[row.Parent]));

        private static List<Row> Read(string path)
        {
            var rows = new List<Row>();
            var types = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            int number = 0;

            foreach (string line in System.IO.File.ReadLines(path))
            {
                number++;

                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                string[] cells = line.Split('\t');

                if (
                    cells.Length != 8
                    || cells.Any(c => c.Length == 0)
                    || !int.TryParse(cells[7], out int flags)
                    || (cells[0] != "-" && !types.Add(cells[0]))
                    || !names.Add(cells[2])
                )
                {
                    throw new InvalidDataException(
                        Path.GetFileName(path) + " line " + number + ": not eight cells of a class not yet named."
                    );
                }

                string Cell(int i) => cells[i] == "-" ? null : cells[i];
                rows.Add(new Row(Cell(0), Cell(1), cells[2], Cell(3), Cell(4), Cell(5), Cell(6), flags));
            }

            foreach (Row row in rows.Where(r => r.Parent != null && !names.Contains(r.Parent)))
            {
                throw new InvalidDataException(Path.GetFileName(path) + ": no row of " + row.Parent + ".");
            }

            return rows;
        }

        private static string Quoted(string cell) => "\"" + cell + "\"";
    }
}
