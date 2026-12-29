using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A tool references OpenCAD2D.Mgd.dll alone: no public member may name a type of OpenCAD2D.Core or GeometryHelper, or the
    /// tool would not build without them.
    /// </summary>
    public sealed class PublicSurfaceTests
    {
        private const BindingFlags Own =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;

        private static readonly Assembly Library = typeof(Runtime.ErrorStatus).Assembly;

        [Fact]
        public void NoPublicMember_NamesATypeOfTheLibrariesBeneath()
        {
            var hidden = new[] { typeof(CadDocument).Assembly, typeof(GeometryHelper.Dxf.DxfDatabase).Assembly };
            List<string> found = Library
                .GetExportedTypes()
                .SelectMany(type => Named(type).Select(named => (type, named)))
                .Where(pair => hidden.Contains(pair.named.Assembly))
                .Select(pair => pair.type.FullName + " names " + pair.named.FullName)
                .Distinct()
                .OrderBy(line => line, StringComparer.Ordinal)
                .ToList();

            Assert.Empty(found);
        }

        // Every type a tool's compiler has to know to use a type: its base, its interfaces and what its visible members are made of.
        private static IEnumerable<Type> Named(Type type)
        {
            IEnumerable<Type> members = type.GetMethods(Own)
                .Cast<MethodBase>()
                .Concat(type.GetConstructors(Own))
                .Where(m => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly)
                .SelectMany(m =>
                    m.GetParameters()
                        .Select(p => p.ParameterType)
                        .Concat(m is MethodInfo method ? new[] { method.ReturnType } : Type.EmptyTypes)
                )
                .Concat(type.GetFields(Own).Where(f => f.IsPublic || f.IsFamily).Select(f => f.FieldType));

            return members
                .Concat(type.GetInterfaces())
                .Concat(type.BaseType == null ? Type.EmptyTypes : new[] { type.BaseType })
                .SelectMany(Parts);
        }

        private static IEnumerable<Type> Parts(Type type) =>
            type.HasElementType ? Parts(type.GetElementType())
            : type.IsGenericType ? type.GetGenericArguments().SelectMany(Parts).Append(type)
            : new[] { type };
    }
}
