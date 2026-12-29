using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace OpenCAD2D.MgdNames
{
    /// <summary>A type of the catalogue: its shape, and whether the 2D interface has it.</summary>
    /// <param name="InScope">Whether some bundle makes it.</param>
    /// <param name="Shape">Its shape, under AutoCAD's names.</param>
    public sealed record CatalogueType(bool InScope, TypeShape Shape);

    /// <summary>
    /// Compares the shapes of our public types with a catalogue of AutoCAD's, its namespaces read as ours:
    /// Autodesk.AutoCAD is OpenCAD2D and Autodesk.Windows is OpenCAD2D.UI.
    /// </summary>
    public sealed class Comparison
    {
        private readonly Dictionary<string, CatalogueType> _theirs;
        private readonly Dictionary<string, TypeShape> _ours;
        private readonly Differences _said;

        private Comparison(IEnumerable<CatalogueType> catalogue, IEnumerable<TypeShape> ours, Differences said)
        {
            _theirs = catalogue
                .Select(t => new CatalogueType(t.InScope, Renamed(t.Shape)))
                .ToDictionary(t => t.Shape.Name, StringComparer.Ordinal);
            _ours = ours.ToDictionary(t => t.Name, StringComparer.Ordinal);
            _said = said;
        }

        /// <summary>Gets what is neither made nor said in the files of Differences, and rows that name nothing, sorted.</summary>
        public List<string> Faults { get; } = new();

        /// <summary>Gets a line for each begun type: what is missing and what differs, sorted by name.</summary>
        public List<string> Begun { get; } = new();

        /// <summary>Gets the whole types' names, sorted.</summary>
        public List<string> Whole { get; } = new();

        /// <summary>Gets for each namespace how many types of the 2D scope are whole, begun and not begun.</summary>
        public SortedDictionary<string, int[]> Counts { get; } = new(StringComparer.Ordinal);

        /// <summary>Compares.</summary>
        /// <param name="catalogue">AutoCAD's types.</param>
        /// <param name="ours">The exported types of OpenCAD2D.Mgd.</param>
        /// <param name="said">The rows of the files of Differences.</param>
        /// <returns>The answer.</returns>
        public static Comparison Of(IEnumerable<CatalogueType> catalogue, IEnumerable<TypeShape> ours, Differences said)
        {
            var answer = new Comparison(catalogue, ours, said);
            answer.Run();
            return answer;
        }

        /// <summary>Writes the report.</summary>
        /// <returns>Counts, faults, begun types and whole types, with LF line endings.</returns>
        public string Report()
        {
            var text = new StringBuilder("Namespace: whole, begun, not begun\n");
            foreach ((string space, int[] count) in Counts)
            {
                text.Append(space).Append(": ").Append(count[0]).Append(", ").Append(count[1]).Append(", ");
                text.Append(count[2]).Append('\n');
            }

            text.Append("All: ").Append(Counts.Values.Sum(c => c[0])).Append(", ").Append(Counts.Values.Sum(c => c[1]));
            text.Append(", ").Append(Counts.Values.Sum(c => c[2])).Append('\n');
            foreach (
                (string title, List<string> lines) in new[] { ("Faults", Faults), ("Begun", Begun), ("Whole", Whole) }
            )
            {
                text.Append('\n').Append(title).Append(" (").Append(lines.Count).Append(")\n");
                lines.ForEach(line => text.Append(line).Append('\n'));
            }

            return text.ToString();
        }

        private static string Ours(string text) =>
            text.Replace("Autodesk.AutoCAD", "OpenCAD2D").Replace("Autodesk.Windows", "OpenCAD2D.UI");

        private static TypeShape Renamed(TypeShape shape) =>
            new()
            {
                Name = Ours(shape.Name),
                Kind = Ours(shape.Kind),
                Base = Ours(shape.Base),
                Interfaces = shape.Interfaces.Select(Ours).ToList(),
                Attributes = shape.Attributes,
                Members = shape
                    .Members.Select(m => new MemberShape
                    {
                        Name = m.Name,
                        Signature = Ours(m.Signature),
                        Outside = m.Signature.Contains("unmanagedObjPtr", StringComparison.Ordinal)
                            ? "native"
                            : m.Outside,
                    })
                    .ToList(),
            };

        private static string Short(string name) =>
            name.StartsWith("OpenCAD2D.", StringComparison.Ordinal) ? name.Substring("OpenCAD2D.".Length) : name;

        // The parents of a type, nearest first, as far as the shapes at hand know them.
        private static IEnumerable<TypeShape> Chain(TypeShape shape, Func<string, TypeShape> find)
        {
            for (TypeShape at = shape; at != null; at = at.Base.Length == 0 ? null : find(at.Base))
            {
                yield return at;
            }
        }

        private TypeShape Theirs(string name) =>
            _theirs.TryGetValue(name, out CatalogueType found) ? found.Shape : null;

        private TypeShape Mine(string name) => _ours.TryGetValue(name, out TypeShape found) ? found : null;

        private void Run()
        {
            foreach (TypeShape ours in _ours.Values.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                if (Theirs(ours.Name) == null && !_said.SaysDiffers(Short(ours.Name)))
                {
                    Faults.Add(Short(ours.Name) + ": AutoCAD has no such type, and no row under Differs says why.");
                }
            }

            foreach (CatalogueType type in _theirs.Values.OrderBy(t => t.Shape.Name, StringComparer.Ordinal))
            {
                Type(type);
            }

            foreach ((string name, bool _) in _said.Names)
            {
                if (!Names(name))
                {
                    Faults.Add(name + ": a row of Differences names no type or member.");
                }
            }

            Faults.Sort(StringComparer.Ordinal);
        }

        private bool Names(string row)
        {
            string full = "OpenCAD2D." + (row.EndsWith(".*", StringComparison.Ordinal) ? row[..^2] : row);
            if (Theirs(full) != null || Mine(full) != null)
            {
                return true;
            }

            int dot = full.LastIndexOf('.');
            string type = full.Substring(0, dot);
            string member = full.Substring(dot + 1);
            return new[] { Theirs(type), Mine(type) }.Any(t => t != null && t.Members.Any(m => m.Name == member));
        }

        private void Type(CatalogueType type)
        {
            TypeShape theirs = type.Shape;
            TypeShape ours = Mine(theirs.Name);
            if (!type.InScope && ours == null)
            {
                return;
            }

            string space = theirs.Name;
            while (_theirs.ContainsKey(space))
            {
                space = space.Substring(0, space.LastIndexOf('.'));
            }

            if (!Counts.TryGetValue(space, out int[] count))
            {
                Counts[space] = count = new int[3];
            }

            if (ours == null)
            {
                count[2]++;
                return;
            }

            string name = Short(theirs.Name);
            var missing = new List<string>();
            var differs = new List<string>();
            Heading(theirs, ours, name, missing, differs);

            List<MemberShape> have = Chain(ours, Mine).SelectMany(t => Inherited(t, ours)).ToList();
            List<MemberShape> wanted = Chain(theirs, Theirs).SelectMany(t => Inherited(t, theirs)).ToList();
            var there = have.Select(m => m.Signature).ToHashSet(StringComparer.Ordinal);
            var known = wanted.Select(m => m.Signature).ToHashSet(StringComparer.Ordinal);

            foreach (MemberShape member in theirs.Members.Where(m => m.Outside.Length == 0))
            {
                if (!there.Contains(member.Signature))
                {
                    missing.Add(member.Signature);
                    if (!_said.SaysMissing(name, member.Name))
                    {
                        Faults.Add(name + "." + member.Name + ": not there, and no row says so: " + member.Signature);
                    }
                }
            }

            foreach (MemberShape member in ours.Members)
            {
                if (!known.Contains(member.Signature))
                {
                    differs.Add(member.Signature);
                    if (!_said.SaysDiffers(name, member.Name))
                    {
                        Faults.Add(name + "." + member.Name + ": AutoCAD has no such member: " + member.Signature);
                    }
                }
            }

            // A type a bundle makes is made with the types nested in it.
            foreach (
                CatalogueType nested in _theirs
                    .Values.Where(t => t.InScope && Outer(t.Shape.Name) == theirs.Name && Mine(t.Shape.Name) == null)
                    .OrderBy(t => t.Shape.Name, StringComparer.Ordinal)
            )
            {
                string inner = nested.Shape.Name.Substring(theirs.Name.Length + 1);
                missing.Add("nested type " + inner);
                if (!_said.SaysMissing(name, inner))
                {
                    Faults.Add(name + "." + inner + ": the nested type is not there, and no row says so.");
                }
            }

            // Of two names with one number, ToString gives the one that is declared first.
            if (theirs.Kind.Contains(" enum ", StringComparison.Ordinal))
            {
                IEnumerable<string> mine = ours.Members.Where(m => known.Contains(m.Signature)).Select(m => m.Name);
                IEnumerable<string> its = theirs.Members.Where(m => there.Contains(m.Signature)).Select(m => m.Name);
                if (!mine.SequenceEqual(its, StringComparer.Ordinal))
                {
                    differs.Add("the order of the values");
                    if (!_said.SaysDiffers(name))
                    {
                        Faults.Add(name + ": the values are declared in another order than AutoCAD's.");
                    }
                }
            }

            if (missing.Count == 0 && differs.Count == 0)
            {
                count[0]++;
                Whole.Add(name);
                return;
            }

            count[1]++;
            var line = new StringBuilder(name);
            missing.ForEach(m => line.Append("\n    missing ").Append(m));
            differs.ForEach(d => line.Append("\n    differs ").Append(d));
            Begun.Add(line.ToString());
        }

        private static string Outer(string name) => name.Substring(0, Math.Max(name.LastIndexOf('.'), 0));

        // A parent's constructors are not the child's.
        private static IEnumerable<MemberShape> Inherited(TypeShape from, TypeShape into)
        {
            string self = from.Name.Substring(from.Name.LastIndexOf('.') + 1).Split('`')[0];
            return ReferenceEquals(from, into) ? from.Members : from.Members.Where(m => m.Name != self);
        }

        private void Heading(TypeShape theirs, TypeShape ours, string name, List<string> missing, List<string> differs)
        {
            void Missing(string what)
            {
                missing.Add(what);
                if (!_said.SaysMissing(name))
                {
                    Faults.Add(name + ": not there, and no row says so: " + what);
                }
            }

            void Differs(string what)
            {
                differs.Add(what);
                if (!_said.SaysDiffers(name))
                {
                    Faults.Add(name + ": " + what);
                }
            }

            if (ours.Kind != theirs.Kind)
            {
                Differs("is \"" + ours.Kind + "\", AutoCAD's \"" + theirs.Kind + "\"");
            }

            if (ours.Base != theirs.Base)
            {
                // A base further up theirs is what is still to be put between; any other is another.
                bool above = ours.Base.Length == 0 || Chain(theirs, Theirs).Any(t => t.Base == ours.Base);
                (above ? (Action<string>)Missing : Differs)("base " + theirs.Base);
            }

            foreach (string parent in theirs.Interfaces.Except(ours.Interfaces, StringComparer.Ordinal))
            {
                Missing("interface " + parent);
            }

            // C++/CLI writes IList alone, C# the two it stands on with it: to a tool they are the same.
            IEnumerable<string> implied = theirs.Interfaces.Contains("System.Collections.IList")
                ? new[] { "System.Collections.ICollection", "System.Collections.IEnumerable" }
                : Array.Empty<string>();
            foreach (string parent in ours.Interfaces.Except(theirs.Interfaces.Concat(implied), StringComparer.Ordinal))
            {
                Differs("interface " + parent + " AutoCAD has not");
            }

            foreach (string attribute in theirs.Attributes.Except(ours.Attributes, StringComparer.Ordinal))
            {
                Missing(attribute);
            }

            foreach (string attribute in ours.Attributes.Except(theirs.Attributes, StringComparer.Ordinal))
            {
                Differs(attribute + " AutoCAD has not");
            }
        }
    }
}
