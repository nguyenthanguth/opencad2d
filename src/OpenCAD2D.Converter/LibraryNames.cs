using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// The public names of some assemblies, read from their metadata with nothing loaded or run: the types of
    /// OpenCAD2D.Mgd, and those of AutoCAD's libraries where the tool's references lead to them on this machine. Names of
    /// AutoCAD's are given ours (<c>Autodesk.AutoCAD.DatabaseServices.Line</c> is <c>OpenCAD2D.DatabaseServices.Line</c>).
    /// </summary>
    internal sealed class LibraryNames
    {
        // Simple name of a type to its members, base classes' among them; types of one name share the set.
        private readonly Dictionary<string, HashSet<string>> _members = new Dictionary<string, HashSet<string>>(
            StringComparer.Ordinal
        );
        private readonly HashSet<string> _memberNames = new HashSet<string>(StringComparer.Ordinal);

        // The full names of the public types, and by namespace the names a "using" of it brings: types and extension methods.
        private readonly HashSet<string> _types = new HashSet<string>(StringComparer.Ordinal);
        private readonly SortedDictionary<string, SortedSet<string>> _brought = new SortedDictionary<
            string,
            SortedSet<string>
        >(StringComparer.Ordinal);

        /// <summary>Whether any assembly was read.</summary>
        public bool Any => _members.Count > 0;

        /// <summary>Whether a type of this simple name is there; an attribute may be named without its ending.</summary>
        public bool HasType(string name) => _members.ContainsKey(name) || _members.ContainsKey(name + "Attribute");

        /// <summary>Whether a type of this simple name has a member of this name, its own or inherited.</summary>
        public bool HasMember(string type, string member) =>
            _members.TryGetValue(type, out HashSet<string> members) && members.Contains(member);

        /// <summary>Whether any type has a member of this name.</summary>
        public bool HasMemberAnywhere(string member) => _memberNames.Contains(member);

        /// <summary>Whether a namespace holds a public type, directly or deeper.</summary>
        public bool HasNamespace(string name) =>
            _brought.Keys.Any(k => k == name || k.StartsWith(name + ".", StringComparison.Ordinal));

        /// <summary>Whether there is a public type of this full name, nested types with their outer type's.</summary>
        public bool HasFullType(string name) => _types.Contains(name);

        /// <summary>
        /// The names a "using" of a namespace brings: the types directly in it, "XAttribute" also as "X", and its extension
        /// methods, each with a dot before it. Empty for a namespace that is not there.
        /// </summary>
        public IEnumerable<string> Brought(string space) =>
            _brought.TryGetValue(space, out SortedSet<string> names) ? names : Enumerable.Empty<string>();

        /// <summary>The names of the types nested in a type of this full name.</summary>
        public IEnumerable<string> Nested(string type) =>
            _types
                .Where(t => t.StartsWith(type + ".", StringComparison.Ordinal))
                .Select(t => t.Substring(type.Length + 1).Split('`')[0])
                .OrderBy(t => t, StringComparer.Ordinal);

        /// <summary>The members of a type by its simple name; empty where there is none.</summary>
        public IEnumerable<string> Members(string type) =>
            _members.TryGetValue(type, out HashSet<string> members)
                ? members.OrderBy(m => m, StringComparer.Ordinal)
                : Enumerable.Empty<string>();

        public static LibraryNames Read(IEnumerable<string> paths)
        {
            var names = new LibraryNames();
            var types = new Dictionary<string, (string Base, List<string> Members)>(StringComparer.Ordinal);
            foreach (
                string path in paths
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            )
            {
                ReadOne(path, types, names._brought);
            }

            names._types.UnionWith(types.Keys);
            foreach (string full in types.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                string simple = full.Substring(full.LastIndexOf('.') + 1);
                if (!names._members.TryGetValue(simple, out HashSet<string> members))
                {
                    names._members[simple] = members = new HashSet<string>(StringComparer.Ordinal);
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (
                    string at = full;
                    at != null && seen.Add(at) && types.TryGetValue(at, out var type);
                    at = type.Base
                )
                {
                    members.UnionWith(type.Members);
                    names._memberNames.UnionWith(type.Members);
                }
            }

            return names;
        }

        private static void ReadOne(
            string path,
            Dictionary<string, (string, List<string>)> types,
            SortedDictionary<string, SortedSet<string>> brought
        )
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                using var pe = new PEReader(stream);
                if (!pe.HasMetadata)
                {
                    return;
                }

                MetadataReader reader = pe.GetMetadataReader();
                foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
                {
                    TypeDefinition type = reader.GetTypeDefinition(handle);
                    TypeAttributes visibility = type.Attributes & TypeAttributes.VisibilityMask;
                    if (visibility != TypeAttributes.Public && visibility != TypeAttributes.NestedPublic)
                    {
                        continue;
                    }

                    var members = new List<string>();
                    var extensions = new List<string>();
                    foreach (MethodDefinitionHandle method in type.GetMethods())
                    {
                        MethodDefinition definition = reader.GetMethodDefinition(method);
                        MethodAttributes access = definition.Attributes & MethodAttributes.MemberAccessMask;
                        if (access == MethodAttributes.Public || access == MethodAttributes.Family)
                        {
                            members.Add(reader.GetString(definition.Name));
                            if (IsExtension(reader, definition))
                            {
                                extensions.Add("." + reader.GetString(definition.Name));
                            }
                        }
                    }

                    members.AddRange(
                        type.GetProperties().Select(p => reader.GetString(reader.GetPropertyDefinition(p).Name))
                    );
                    members.AddRange(type.GetEvents().Select(e => reader.GetString(reader.GetEventDefinition(e).Name)));
                    members.AddRange(type.GetFields().Select(f => reader.GetString(reader.GetFieldDefinition(f).Name)));
                    types[Name(reader, handle)] = (BaseName(reader, type.BaseType), members);
                    if (visibility == TypeAttributes.Public)
                    {
                        string space = Ours(reader.GetString(type.Namespace));
                        if (!brought.TryGetValue(space, out SortedSet<string> names))
                        {
                            brought[space] = names = new SortedSet<string>(StringComparer.Ordinal);
                        }

                        string name = reader.GetString(type.Name).Split('`')[0];
                        names.Add(name);
                        if (name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > 9)
                        {
                            names.Add(name.Substring(0, name.Length - 9));
                        }

                        names.UnionWith(extensions);
                    }
                }
            }
            catch (Exception e)
                when (e is IOException || e is BadImageFormatException || e is UnauthorizedAccessException)
            {
                // A library that cannot be read only leaves its names unknown.
            }
        }

        private static bool IsExtension(MetadataReader reader, MethodDefinition method)
        {
            foreach (CustomAttributeHandle handle in method.GetCustomAttributes())
            {
                EntityHandle constructor = reader.GetCustomAttribute(handle).Constructor;
                if (
                    constructor.Kind == HandleKind.MemberReference
                    && reader.GetMemberReference((MemberReferenceHandle)constructor).Parent
                        is { Kind: HandleKind.TypeReference } parent
                    && reader.GetString(reader.GetTypeReference((TypeReferenceHandle)parent).Name)
                        == "ExtensionAttribute"
                )
                {
                    return true;
                }
            }

            return false;
        }

        private static string Ours(string space) =>
            space.StartsWith("Autodesk.AutoCAD", StringComparison.Ordinal)
                ? "OpenCAD2D" + space.Substring("Autodesk.AutoCAD".Length)
            : space == "Autodesk.Windows" ? "OpenCAD2D.UI"
            : space.StartsWith("Autodesk.Windows.", StringComparison.Ordinal)
                ? "OpenCAD2D.UI" + space.Substring("Autodesk.Windows".Length)
            : space;

        private static string Name(MetadataReader reader, TypeDefinitionHandle handle)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            string name = reader.GetString(type.Name);
            TypeDefinitionHandle outer = type.GetDeclaringType();
            return (outer.IsNil ? Ours(reader.GetString(type.Namespace)) : Name(reader, outer)) + "." + name;
        }

        private static string BaseName(MetadataReader reader, EntityHandle handle)
        {
            if (handle.IsNil)
            {
                return null;
            }

            if (handle.Kind == HandleKind.TypeDefinition)
            {
                return Name(reader, (TypeDefinitionHandle)handle);
            }

            if (handle.Kind != HandleKind.TypeReference)
            {
                return null;
            }

            TypeReference reference = reader.GetTypeReference((TypeReferenceHandle)handle);
            return Ours(reader.GetString(reference.Namespace)) + "." + reader.GetString(reference.Name);
        }

        /// <summary>The names of the assemblies a library was built against; empty for one that cannot be read.</summary>
        public static IReadOnlyList<string> References(string path)
        {
            try
            {
                using FileStream stream = File.OpenRead(path);
                using var pe = new PEReader(stream);
                if (!pe.HasMetadata)
                {
                    return Array.Empty<string>();
                }

                MetadataReader reader = pe.GetMetadataReader();
                return reader
                    .AssemblyReferences.Select(h => reader.GetString(reader.GetAssemblyReference(h).Name))
                    .ToList();
            }
            catch (Exception e)
                when (e is IOException || e is BadImageFormatException || e is UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }
    }
}
