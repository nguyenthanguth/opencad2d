using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The canvas's measure of letters (<see cref="CadTrueTypeFonts.MeasureWidth"/>) is one for the process, and a picture
    /// made by <c>CadRender</c> sets it for good. A test that reaches a write of it therefore runs alone, in
    /// <see cref="ViewerSpeedCollection"/>, and puts it back: left set beside the parallel tests, MTEXT, dimension words
    /// and multileaders were measured by it and were red now and then.
    /// </summary>
    public class CanvasMeasureIsolationTests
    {
        private const BindingFlags Declared =
            BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.DeclaredOnly;

        [Fact]
        public void EveryTestThatSetsTheCanvasMeasure_RunsAloneAndPutsItBack()
        {
            MethodInfo setter = typeof(CadTrueTypeFonts).GetProperty(nameof(CadTrueTypeFonts.MeasureWidth)).SetMethod;
            Assembly tests = typeof(CanvasMeasureIsolationTests).Assembly;
            var violations = new List<string>();

            foreach (Type type in tests.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                if (!type.GetMethods(Declared).Any(m => m.IsDefined(typeof(FactAttribute), true)))
                {
                    continue;
                }

                if (!Reaches(type, setter, tests))
                {
                    continue;
                }

                bool alone = type.GetCustomAttributesData()
                    .Any(a =>
                        a.AttributeType == typeof(CollectionAttribute)
                        && (string)a.ConstructorArguments[0].Value == ViewerSpeedCollection.Name
                    );

                if (!alone)
                {
                    violations.Add(type.Name + ": sets the canvas's measure and is not in ViewerSpeedCollection");
                }

                if (!MethodsOf(type).Any(m => TimingTraitTests.CalledMethods(m).Contains(setter)))
                {
                    violations.Add(type.Name + ": sets the canvas's measure and does not put it back");
                }
            }

            Assert.Empty(violations);
        }

        // Whether a test class calls the setter, itself or by way of the tests' own helpers, CadRender or the window.
        private static bool Reaches(Type type, MethodBase setter, Assembly tests)
        {
            var seen = new HashSet<MethodBase>(MethodsOf(type));
            var queue = new Queue<MethodBase>(seen);

            while (queue.Count > 0)
            {
                foreach (MethodBase called in TimingTraitTests.CalledMethods(queue.Dequeue()))
                {
                    if (called == setter)
                    {
                        return true;
                    }

                    Assembly of = called.DeclaringType?.Assembly;

                    if (
                        (of == tests || of == typeof(CadRender).Assembly || of?.GetName().Name == "OpenCAD2D.Wpf")
                        && seen.Add(called)
                    )
                    {
                        queue.Enqueue(called);
                    }
                }
            }

            return false;
        }

        // The methods and constructors of a class and of the types nested in it, as those of its lambdas are.
        private static IEnumerable<MethodBase> MethodsOf(Type type) =>
            type.GetMethods(Declared)
                .Cast<MethodBase>()
                .Concat(type.GetConstructors(Declared))
                .Concat(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(MethodsOf));
    }
}
