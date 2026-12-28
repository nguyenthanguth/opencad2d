using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D.MgdNames
{
    /// <summary>
    /// The plain wrappers: a member of ours that reads or writes one member of a <c>Dxf*</c> object, with at most one
    /// conversion and one check of what is given. All else is written by hand in another part of the class.
    /// </summary>
    internal static class Wrappers
    {
        // kind, name, type, parameters, what is under it, check, units, summary, throws
        private const int Cells = 9;

        internal static IEnumerable<(string Name, string Text)> Files(string path, string checks)
        {
            var classes = new List<Wrapper>();
            var made = new HashSet<string>(StringComparer.Ordinal);

            foreach ((string[] cells, string place) in Tables.Rows(path))
            {
                if (cells.Length != Cells)
                {
                    throw new InvalidDataException(place + " has " + cells.Length + " cells and not " + Cells + ".");
                }

                var row = new Row(cells, place);
                string wrong = Wrong(row, classes.Count > 0 ? classes[^1].Name : null, checks);
                if (wrong != null)
                {
                    throw new InvalidDataException(place + ": " + wrong);
                }

                // Two of one class with the same parameters would not build.
                string twice =
                    row.Kind == "class" ? row.Name.Substring(row.Name.LastIndexOf('.') + 1)
                    : classes.Count == 0 ? row.Name
                    : classes[^1].Name
                        + "."
                        + row.Name
                        + "("
                        + string.Join(",", row.Arguments.Select(a => a.Type))
                        + ")";
                if (!made.Add(twice))
                {
                    throw new InvalidDataException(place + ": " + row.Name + " is in the table already.");
                }

                if (row.Kind == "class")
                {
                    classes.Add(new Wrapper(row, new List<Row>()));
                }
                else if (classes.Count > 0 && (row.Kind is "ctor" or "property" or "get" or "method"))
                {
                    classes[^1].Members.Add(row);
                }
                else
                {
                    throw new InvalidDataException(place + " is not a line of the wrapper table.");
                }
            }

            foreach (IGrouping<string, Wrapper> space in classes.GroupBy(c => c.Space))
            {
                yield return ("OpenCAD2D." + space.Key + ".Wrappers.g.cs", File(space.Key, space.ToList()));
            }
        }

        // What in a line would not build, or would say something else than the line; null where the line is right. The
        // names of the library's members are left to the compiler.
        private static string Wrong(Row row, string made, string checks)
        {
            bool parameters = row
                .Parameters.Split(", ", StringSplitOptions.RemoveEmptyEntries)
                .All(p => p.Split(' ') is { Length: 2 } two && IsPassed(two[0]) && Tables.IsName(two[1]));
            if (!parameters)
            {
                return "the parameters are not \"type name, type name\".";
            }

            foreach (string prose in new[] { row.Units, row.Summary, row.Throws })
            {
                try
                {
                    XElement.Parse("<x>" + prose + "</x>");
                }
                catch (XmlException)
                {
                    return "\"" + prose + "\" is not text of an XML comment.";
                }
            }

            if (row.Summary.Length == 0 || row.Units.Length == 0 || row.Throws.Length == 0)
            {
                return "a cell that says nothing has \"-\", and a summary has words.";
            }

            if (row.Check != "-" && !Regex.IsMatch(checks, @"\bvoid " + Regex.Escape(row.Check) + @"\("))
            {
                return "Wrapping has no check named \"" + row.Check + "\".";
            }

            switch (row.Kind)
            {
                case "class":
                    return Tables.IsDotted(row.Name) && row.Name.Contains('.') && IsType(row.Type) && IsType(row.Under)
                        ? null
                        : "a class line is Namespace.Name, its base, and the Dxf type.";
                case "ctor" when made != null:
                    return row.Name == made && row.Under.StartsWith("new ", StringComparison.Ordinal)
                        ? null
                        : "a constructor has the name of its class, " + made + ", and \"new ...\" under it.";
                case "property" when made != null:
                case "get" when made != null:
                    return
                        Tables.IsName(row.Name)
                        && IsPassed(row.Type)
                        && row.Type != "void"
                        && row.Parameters.Length == 0
                        && Tables.IsName(row.Under)
                        ? null
                        : "a property has a name, a type, no parameters and one member under it.";
                case "method" when made != null:
                    return Tables.IsName(row.Name) && IsPassed(row.Type) && Tables.IsName(row.Under)
                        ? null
                        : "a method has a name, a type and one member under it.";
                default:
                    return "this is not a line of the wrapper table.";
            }
        }

        private static bool IsType(string text) => Regex.IsMatch(text, @"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*(\[\])?$");

        // A type of a member: "double", or "Ours=Theirs" for an enum that the library has under another name.
        private static bool IsPassed(string text) => text.Split('=') is { Length: <= 2 } names && names.All(IsType);

        // The name of the type in our signature.
        private static string Shown(string type) => type.Split('=')[0];

        private static string File(string space, List<Wrapper> classes)
        {
            var text = new StringBuilder(Generator.Head());
            text.Append("using GeometryHelper.Dxf;\n");
            text.Append("using GeometryHelper.Geometry;\n");
            text.Append("using Point3d = OpenCAD2D.Geometry.Point3d;\n");
            text.Append("using Vector3d = OpenCAD2D.Geometry.Vector3d;\n\n");
            text.Append("namespace OpenCAD2D.").Append(space).Append("\n{\n");

            foreach (Wrapper one in classes)
            {
                Class(text, one);
                text.Append('\n');
            }

            // What Database.Wrap asks first: the wrapper of an object of the drawing that the table knows.
            Generator.Summary(text, "    ", "The wrappers made from the table, for an object found in a drawing.");
            text.Append("    internal static class GeneratedWrappers\n    {\n");
            text.Append("        internal static DBObject Of(Database database, ulong handle, DxfDBObject found) =>\n");
            text.Append("            found switch\n            {\n");
            foreach (Wrapper one in classes)
            {
                text.Append("                ").Append(one.Head.Under).Append(" => new ").Append(one.Name);
                text.Append("(database, handle),\n");
            }

            text.Append("                _ => null,\n            };\n    }\n}\n");
            return text.ToString();
        }

        private static void Class(StringBuilder text, Wrapper one)
        {
            string name = one.Name;
            Generator.Summary(text, "    ", one.Head.Summary);
            text.Append("    public partial class ")
                .Append(name)
                .Append(" : ")
                .Append(one.Head.Type)
                .Append("\n    {\n");

            foreach (Row made in one.Members.Where(m => m.Kind == "ctor"))
            {
                Generator.Summary(text, "        ", made.Summary);
                foreach ((string type, string parameter) in made.Arguments)
                {
                    text.Append("        /// <param name=\"").Append(parameter).Append("\">");
                    text.Append("The ").Append(parameter).Append(".</param>\n");
                }

                text.Append("        public ").Append(name).Append('(').Append(made.Parameters).Append(")\n");
                text.Append("            : base(Wrapping.Made(() => ").Append(made.Under).Append(")) { }\n\n");
            }

            text.Append("        internal ").Append(name).Append("(Database database, ulong handle)\n");
            text.Append("            : base(database, handle) { }\n");
            string dxf = one.Head.Under;

            foreach (Row member in one.Members.Where(m => m.Kind != "ctor"))
            {
                text.Append('\n');
                Generator.Summary(text, "        ", member.Summary);
                if (member.Units != "-")
                {
                    Generator.Summary(text, "        ", member.Units, "remarks");
                }

                foreach ((string type, string parameter) in member.Arguments)
                {
                    text.Append("        /// <param name=\"").Append(parameter).Append("\">");
                    text.Append("The ").Append(parameter).Append(".</param>\n");
                }

                if (member.Kind == "method" && member.Type != "void")
                {
                    text.Append("        /// <returns>The answer.</returns>\n");
                }

                if (member.Throws != "-")
                {
                    text.Append("        /// <exception cref=\"Runtime.Exception\">").Append(member.Throws);
                    text.Append("</exception>\n");
                }

                string read = "((" + dxf + ")Dxf).";
                if (member.Kind == "method")
                {
                    string arguments = string.Join(", ", member.Arguments.Select(a => a.Name));
                    string passed = string.Join(", ", member.Arguments.Select(a => To(a.Type, a.Name)));
                    string shown = string.Join(", ", member.Arguments.Select(a => Shown(a.Type) + " " + a.Name));
                    text.Append("        public ").Append(Shown(member.Type)).Append(' ').Append(member.Name);
                    text.Append('(').Append(shown).Append(")\n        {\n");
                    if (member.Check != "-")
                    {
                        text.Append("            Wrapping.")
                            .Append(member.Check)
                            .Append('(')
                            .Append(arguments)
                            .Append(");\n");
                    }

                    // A method with no answer writes: through Change, as a property's setter.
                    if (member.Type == "void")
                    {
                        text.Append("            Change<" + dxf + ">(o => o." + member.Under + "(" + passed + "));");
                    }
                    else
                    {
                        text.Append("            return ")
                            .Append(From(member.Type, read + member.Under + "(" + passed + ")"))
                            .Append(';');
                    }

                    text.Append("\n        }\n");
                    continue;
                }

                if (member.Kind == "get")
                {
                    text.Append("        public ").Append(Shown(member.Type)).Append(' ').Append(member.Name);
                    text.Append(" => ").Append(From(member.Type, read + member.Under)).Append(";\n");
                    continue;
                }

                text.Append("        public ")
                    .Append(Shown(member.Type))
                    .Append(' ')
                    .Append(member.Name)
                    .Append("\n        {\n");
                text.Append("            get => ").Append(From(member.Type, read + member.Under)).Append(";\n");
                string write = "Change<" + dxf + ">(o => o." + member.Under + " = " + To(member.Type, "value") + ")";
                if (member.Check == "-")
                {
                    text.Append("            set => ").Append(write).Append(";\n        }\n");
                }
                else
                {
                    text.Append("            set\n            {\n");
                    text.Append("                Wrapping.").Append(member.Check).Append("(value);\n");
                    text.Append("                ").Append(write).Append(";\n            }\n        }\n");
                }
            }

            text.Append("    }\n");
        }

        // A point or a vector is converted and an enum of two names cast; every other type is the same on both sides.
        private static string From(string type, string value) =>
            type == "Point3d" || type == "Vector3d" ? "Wrapping.From(" + value + ")"
            : type.Contains('=') ? "(" + Shown(type) + ")" + value
            : value;

        private static string To(string type, string value) =>
            type == "Point3d" || type == "Vector3d" ? "Wrapping.To(" + value + ")"
            : type.Contains('=') ? "(" + type.Split('=')[1] + ")" + value
            : value;

        private sealed record Wrapper(Row Head, List<Row> Members)
        {
            public string Space => Head.Name.Substring(0, Head.Name.LastIndexOf('.'));

            public string Name => Head.Name.Substring(Head.Name.LastIndexOf('.') + 1);
        }

        private sealed record Row(string[] At, string Place)
        {
            public string Kind => At[0];

            public string Name => At[1];

            public string Type => At[2];

            public string Parameters => At[3] == "-" ? string.Empty : At[3];

            public string Under => At[4];

            public string Check => At[5];

            public string Units => At[6];

            public string Summary => At[7];

            public string Throws => At[8];

            public IEnumerable<(string Type, string Name)> Arguments =>
                Parameters.Length == 0
                    ? Enumerable.Empty<(string, string)>()
                    : Parameters.Split(", ").Select(p => (p.Split(' ')[0], p.Split(' ')[1]));
        }
    }
}
