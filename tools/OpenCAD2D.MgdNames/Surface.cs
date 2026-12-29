using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace OpenCAD2D.MgdNames
{
    /// <summary>What a compiler sees of one public type: its names and shapes, nothing of its code.</summary>
    public sealed class TypeShape
    {
        /// <summary>Gets or sets the full name, a nested type after a dot: "OpenCAD2D.EditorInput.Editor".</summary>
        public string Name { get; set; }

        /// <summary>Gets or sets the namespace, that of the outer type for a nested one.</summary>
        public string Namespace { get; set; } = string.Empty;

        /// <summary>Gets or sets the kind and modifiers: "public sealed class", "public enum : int".</summary>
        public string Kind { get; set; }

        /// <summary>Gets or sets the base class; empty for object, a value type, an enum or an interface.</summary>
        public string Base { get; set; } = string.Empty;

        /// <summary>Gets or sets the interfaces, sorted by name.</summary>
        public List<string> Interfaces { get; set; } = new();

        /// <summary>Gets or sets the attributes a caller's compiler reads, as "[Flags]".</summary>
        public List<string> Attributes { get; set; } = new();

        /// <summary>Gets or sets the public and protected members the type declares, sorted by signature.</summary>
        public List<MemberShape> Members { get; set; } = new();
    }

    /// <summary>One member of a type.</summary>
    public sealed class MemberShape
    {
        /// <summary>Gets or sets the name; a constructor has the type's, an indexer "Item".</summary>
        public string Name { get; set; }

        /// <summary>Gets or sets the whole declaration on one line, without a body.</summary>
        public string Signature { get; set; }

        /// <summary>Gets or sets every type the signature names.</summary>
        public List<string> Uses { get; set; } = new();

        /// <summary>Gets or sets why no bundle makes it (a 3D or native type in its signature); empty where one does.</summary>
        public string Outside { get; set; } = string.Empty;
    }

    /// <summary>
    /// Reads the shapes of types, from a loaded assembly or through a MetadataLoadContext alike. A method taking
    /// <c>ref int</c>, say, is written "public static void Move(ref int x)".
    /// </summary>
    public static class Surface
    {
        private const BindingFlags Declared =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;

        private static readonly Dictionary<string, string> Keywords = new(StringComparer.Ordinal)
        {
            ["System.Void"] = "void",
            ["System.Object"] = "object",
            ["System.String"] = "string",
            ["System.Boolean"] = "bool",
            ["System.Char"] = "char",
            ["System.Byte"] = "byte",
            ["System.SByte"] = "sbyte",
            ["System.Int16"] = "short",
            ["System.UInt16"] = "ushort",
            ["System.Int32"] = "int",
            ["System.UInt32"] = "uint",
            ["System.Int64"] = "long",
            ["System.UInt64"] = "ulong",
            ["System.Single"] = "float",
            ["System.Double"] = "double",
            ["System.Decimal"] = "decimal",
        };

        /// <summary>Gets the full name of a type as the shapes write it, without type arguments.</summary>
        /// <param name="type">The type.</param>
        /// <returns>The name, a nested type after a dot.</returns>
        public static string NameOf(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            string name = type.Name;
            return type.IsNested && !type.IsGenericParameter ? NameOf(type.DeclaringType) + "." + name
                : string.IsNullOrEmpty(type.Namespace) ? name
                : type.Namespace + "." + name;
        }

        /// <summary>Gets the shape of a type.</summary>
        /// <param name="type">A public type.</param>
        /// <returns>Its shape, members sorted by signature.</returns>
        public static TypeShape Describe(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            var shape = new TypeShape
            {
                Name = NameOf(type),
                Namespace = type.Namespace ?? string.Empty,
                Attributes = Attributes(type),
            };
            bool isDelegate = type.BaseType != null && NameOf(type.BaseType) == "System.MulticastDelegate";
            string visibility = type.IsNested && !type.IsNestedPublic ? "protected" : "public";

            if (type.IsEnum)
            {
                shape.Kind = visibility + " enum : " + Text(type.GetEnumUnderlyingType(), null);
                foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    shape.Members.Add(
                        new MemberShape
                        {
                            Name = field.Name,
                            Signature = Prefix(field) + field.Name + " = " + Literal(field.GetRawConstantValue()),
                        }
                    );
                }
            }
            else if (isDelegate)
            {
                shape.Kind = visibility + " delegate";
                MethodInfo invoke = type.GetMethod("Invoke");
                var uses = new List<string>();
                shape.Members.Add(
                    new MemberShape
                    {
                        Name = "Invoke",
                        Signature = Text(invoke.ReturnType, uses) + " Invoke(" + Parameters(invoke, uses) + ")",
                        Uses = uses,
                    }
                );
            }
            else
            {
                string kind =
                    type.IsInterface ? "interface"
                    : type.IsValueType ? (Has(type, "IsReadOnlyAttribute") ? "readonly struct" : "struct")
                    : type.IsAbstract && type.IsSealed ? "static class"
                    : type.IsAbstract ? "abstract class"
                    : type.IsSealed ? "sealed class"
                    : "class";
                shape.Kind = visibility + " " + kind + Constraints(type.GetGenericArguments());

                if (!type.IsInterface && !type.IsValueType && type.BaseType != null)
                {
                    string parent = Text(type.BaseType, null);
                    shape.Base = parent == "object" ? string.Empty : parent;
                }

                shape.Interfaces = type.GetInterfaces()
                    .Where(i => i.IsPublic || i.IsNestedPublic)
                    .Select(i => Text(i, null))
                    .OrderBy(i => i, StringComparer.Ordinal)
                    .ToList();
                AddMembers(type, shape);
            }

            if (type.IsGenericTypeDefinition)
            {
                shape.Name = shape.Name.Split('`')[0] + "`" + type.GetGenericArguments().Length;
            }

            // An enum keeps the order of its declaration, which decides the name ToString gives a number that has two.
            if (!type.IsEnum)
            {
                shape.Members = shape
                    .Members.OrderBy(m => m.Name, StringComparer.Ordinal)
                    .ThenBy(m => m.Signature, StringComparer.Ordinal)
                    .ToList();
            }
            return shape;
        }

        /// <summary>Writes shapes as <see cref="Write"/> does, a file each namespace, so that bundles of different namespaces do not meet.</summary>
        /// <param name="shapes">The shapes.</param>
        /// <returns>The text of each file by its name, as <c>OpenCAD2D.Geometry.txt</c>.</returns>
        public static SortedDictionary<string, string> WriteByNamespace(IEnumerable<TypeShape> shapes)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);

            foreach (IGrouping<string, TypeShape> space in shapes.GroupBy(s => s.Namespace, StringComparer.Ordinal))
            {
                files[space.Key + ".txt"] = Write(space);
            }

            return files;
        }

        /// <summary>Writes shapes as text, a type per block, for a file kept under source control.</summary>
        /// <param name="shapes">The shapes.</param>
        /// <returns>The text, types in the order of their names, LF line endings.</returns>
        public static string Write(IEnumerable<TypeShape> shapes)
        {
            var text = new StringBuilder();
            foreach (TypeShape shape in shapes.OrderBy(s => s.Name, StringComparer.Ordinal))
            {
                foreach (string attribute in shape.Attributes)
                {
                    text.Append(attribute).Append('\n');
                }

                IEnumerable<string> parents = new[] { shape.Base }.Where(b => b.Length > 0).Concat(shape.Interfaces);
                // The name stands before the underlying type of an enum and the constraints of a generic type.
                int cut = shape.Kind.IndexOf(" where ", StringComparison.Ordinal);
                cut = cut < 0 ? shape.Kind.IndexOf(" : ", StringComparison.Ordinal) : cut;
                cut = cut < 0 ? shape.Kind.Length : cut;
                text.Append(shape.Kind, 0, cut).Append(' ').Append(shape.Name).Append(shape.Kind.Substring(cut));
                if (parents.Any())
                {
                    text.Append(" : ").Append(string.Join(", ", parents));
                }

                text.Append('\n');
                foreach (MemberShape member in shape.Members)
                {
                    text.Append("    ").Append(member.Signature).Append('\n');
                }
            }

            return text.ToString();
        }

        private static void AddMembers(Type type, TypeShape shape)
        {
            string self = type.Name.Split('`')[0];
            bool inInterface = type.IsInterface;

            void Add(string name, MemberInfo info, Func<List<string>, string> signature)
            {
                var uses = new List<string>();
                string line = signature(uses);
                shape.Members.Add(
                    new MemberShape
                    {
                        Name = name,
                        Signature = Prefix(info) + line,
                        Uses = uses.Distinct().OrderBy(u => u, StringComparer.Ordinal).ToList(),
                    }
                );
            }

            foreach (ConstructorInfo made in type.GetConstructors(Declared).Where(c => Seen(c) && !c.IsStatic))
            {
                Add(self, made, uses => Access(made) + " " + self + "(" + Parameters(made, uses) + ")");
            }

            foreach (MethodInfo method in type.GetMethods(Declared).Where(Seen))
            {
                // Accessors are written with their property or event; operators are methods of their own.
                bool accessor = method.IsSpecialName && !method.Name.StartsWith("op_", StringComparison.Ordinal);
                if (accessor || method.Name.StartsWith('<') || (method.Name == "Finalize" && method.IsFamily))
                {
                    continue;
                }

                Add(method.Name, method, uses =>
                    Access(method)
                    + Modifiers(method, inInterface)
                    + " "
                    + Text(method.ReturnType, uses)
                    + " "
                    + method.Name
                    + TypeArguments(method.GetGenericArguments())
                    + "("
                    + Parameters(method, uses)
                    + ")"
                    + Constraints(method.GetGenericArguments())
                );
            }

            foreach (PropertyInfo property in type.GetProperties(Declared))
            {
                MethodInfo get = property.GetGetMethod(true);
                MethodInfo set = property.GetSetMethod(true);
                get = get != null && Seen(get) ? get : null;
                set = set != null && Seen(set) ? set : null;
                MethodInfo wider = get == null || (set != null && set.IsPublic && !get.IsPublic) ? set : get;
                if (wider == null)
                {
                    continue;
                }

                string access = Access(wider);
                Add(property.Name, property, uses =>
                {
                    ParameterInfo[] index = property.GetIndexParameters();
                    string name =
                        index.Length == 0
                            ? property.Name
                            : (property.Name == "Item" ? "this" : property.Name)
                                + "["
                                + string.Join(", ", index.Select(p => Parameter(p, uses)))
                                + "]";
                    string accessors = string.Empty;
                    foreach ((MethodInfo call, string word) in new[] { (get, "get"), (set, "set") })
                    {
                        if (call != null)
                        {
                            string own = Access(call);
                            accessors += (own == access ? string.Empty : own + " ") + word + "; ";
                        }
                    }

                    return access
                        + Modifiers(wider, inInterface)
                        + " "
                        + Text(property.PropertyType, uses)
                        + " "
                        + name
                        + " { "
                        + accessors
                        + "}";
                });
            }

            foreach (EventInfo happens in type.GetEvents(Declared))
            {
                MethodInfo add = happens.GetAddMethod(true);
                if (add != null && Seen(add))
                {
                    Add(happens.Name, happens, uses =>
                        Access(add)
                        + Modifiers(add, inInterface)
                        + " event "
                        + Text(happens.EventHandlerType, uses)
                        + " "
                        + happens.Name
                    );
                }
            }

            foreach (
                FieldInfo field in type.GetFields(Declared)
                    .Where(f => (f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly) && !f.IsSpecialName)
            )
            {
                Add(field.Name, field, uses =>
                    (field.IsPublic ? "public" : "protected")
                    + (
                        field.IsLiteral
                            ? " const"
                            : (field.IsStatic ? " static" : string.Empty)
                                + (field.IsInitOnly ? " readonly" : string.Empty)
                    )
                    + " "
                    + Text(field.FieldType, uses)
                    + " "
                    + field.Name
                    + (field.IsLiteral ? " = " + Literal(field.GetRawConstantValue()) : string.Empty)
                );
            }
        }

        private static bool Seen(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;

        private static string Access(MethodBase method) => method.IsPublic ? "public" : "protected";

        private static string Modifiers(MethodInfo method, bool inInterface) =>
            inInterface ? string.Empty
            : method.IsStatic ? " static"
            : method.IsAbstract ? " abstract"
            // Nothing derives from a value: whether its override is sealed, as C++/CLI's, or not, is the same to a tool.
            : method.IsVirtual && !method.IsFinal && !method.DeclaringType.IsValueType ? " virtual"
            : string.Empty;

        private static string TypeArguments(Type[] arguments) =>
            arguments.Length == 0 ? string.Empty : "<" + string.Join(", ", arguments.Select(a => a.Name)) + ">";

        private static string Constraints(Type[] arguments)
        {
            var text = new StringBuilder();
            foreach (Type argument in arguments.Where(a => a.IsGenericParameter))
            {
                GenericParameterAttributes of = argument.GenericParameterAttributes;
                var needs = new List<string>();
                bool value = (of & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0;
                if ((of & GenericParameterAttributes.ReferenceTypeConstraint) != 0)
                {
                    needs.Add("class");
                }

                if (value)
                {
                    needs.Add("struct");
                }

                needs.AddRange(
                    argument
                        .GetGenericParameterConstraints()
                        .Select(c => Text(c, null))
                        .Where(c => c != "System.ValueType")
                        .OrderBy(c => c, StringComparer.Ordinal)
                );
                if (!value && (of & GenericParameterAttributes.DefaultConstructorConstraint) != 0)
                {
                    needs.Add("new()");
                }

                if (needs.Count > 0)
                {
                    text.Append(" where ").Append(argument.Name).Append(" : ").Append(string.Join(", ", needs));
                }
            }

            return text.ToString();
        }

        // A tool calls an extension method as one of the type it extends: without "this" its rebuild fails.
        private static string Parameters(MethodBase method, List<string> uses) =>
            (Has(method, "ExtensionAttribute") ? "this " : string.Empty)
            + string.Join(", ", method.GetParameters().Select(p => Parameter(p, uses)));

        private static string Parameter(ParameterInfo parameter, List<string> uses)
        {
            Type type = parameter.ParameterType;
            string way = string.Empty;
            if (type.IsByRef)
            {
                way =
                    parameter.IsOut && !parameter.IsIn ? "out "
                    : parameter.IsIn && !parameter.IsOut ? "in "
                    : "ref ";
                type = type.GetElementType();
            }

            string marks = parameter.GetCustomAttributesData().Any(a => a.AttributeType.Name == "ParamArrayAttribute")
                ? "params "
                : string.Empty;
            string text = marks + way + Text(type, uses) + " " + parameter.Name;
            return parameter.HasDefaultValue ? text + " = " + Literal(parameter.RawDefaultValue) : text;
        }

        private static string Literal(object value) =>
            value switch
            {
                null => "null",
                string words => "\"" + words.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"",
                bool flag => flag ? "true" : "false",
                char letter => "'\\u" + ((int)letter).ToString("x4", CultureInfo.InvariantCulture) + "'",
                IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString(),
            };

        // A type as a signature writes it; its name, and those of its arguments, go to uses.
        private static string Text(Type type, List<string> uses)
        {
            if (type.IsByRef)
            {
                return "ref " + Text(type.GetElementType(), uses);
            }

            if (type.IsArray)
            {
                return Text(type.GetElementType(), uses) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
            }

            if (type.IsPointer)
            {
                // A pointer is of the native side, which no tool's rebuild can have.
                uses?.Add("*");
                return Text(type.GetElementType(), uses) + "*";
            }

            if (type.IsGenericParameter)
            {
                return type.Name;
            }

            string name = NameOf(type);
            if (type.IsGenericType)
            {
                Type[] arguments = type.GetGenericArguments();
                uses?.Add(name);
                name = name.Split('`')[0] + "<" + string.Join(", ", arguments.Select(a => Text(a, uses))) + ">";
                return name;
            }

            uses?.Add(name);
            return Keywords.TryGetValue(name, out string keyword) ? keyword : name;
        }

        private static bool Has(MemberInfo member, string attribute) =>
            member.GetCustomAttributesData().Any(a => a.AttributeType.Name == attribute);

        // The attributes that change what a caller's compiler says or allows. An Obsolete's message is text of its writer
        // and is left out.
        private static List<string> Attributes(MemberInfo member)
        {
            var found = new List<string>();
            foreach (CustomAttributeData data in member.GetCustomAttributesData())
            {
                switch (data.AttributeType.Name)
                {
                    case "FlagsAttribute":
                        found.Add("[Flags]");
                        break;
                    case "ObsoleteAttribute":
                        bool error = data.ConstructorArguments.Count > 1 && data.ConstructorArguments[1].Value is true;
                        found.Add(error ? "[Obsolete(error)]" : "[Obsolete]");
                        break;
                    case "DefaultMemberAttribute":
                        found.Add("[DefaultMember(" + Literal(data.ConstructorArguments[0].Value) + ")]");
                        break;
                    case "AttributeUsageAttribute":
                        found.Add(
                            "[AttributeUsage("
                                + string.Join(
                                    ", ",
                                    data.ConstructorArguments.Select(a => Literal(a.Value))
                                        .Concat(
                                            data.NamedArguments.OrderBy(a => a.MemberName, StringComparer.Ordinal)
                                                .Select(a => a.MemberName + " = " + Literal(a.TypedValue.Value))
                                        )
                                )
                                + ")]"
                        );
                        break;
                }
            }

            found.Sort(StringComparer.Ordinal);
            return found;
        }

        private static string Prefix(MemberInfo member)
        {
            List<string> attributes = Attributes(member);
            return attributes.Count == 0 ? string.Empty : string.Join(" ", attributes) + " ";
        }
    }
}
