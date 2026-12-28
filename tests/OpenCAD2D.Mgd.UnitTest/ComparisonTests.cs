using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.MgdNames;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The comparison of the names, on a catalogue of two small types made up for it.</summary>
    public sealed class ComparisonTests
    {
        private static TypeShape Type(string name, string parent, params (string Name, string Signature)[] members) =>
            new()
            {
                Name = name,
                Kind = "public class",
                Base = parent,
                Members = members.Select(m => new MemberShape { Name = m.Name, Signature = m.Signature }).ToList(),
            };

        private static readonly (string, string) Count = ("Count", "public int Count { get; }");

        private static readonly (string, string) At = ("At", "public Autodesk.AutoCAD.Geometry.Point3d At(int index)");

        private static readonly (string, string) OurAt = ("At", "public OpenCAD2D.Geometry.Point3d At(int index)");

        private static List<CatalogueType> Catalogue() =>
            new()
            {
                new(true, Type("Autodesk.AutoCAD.Sample.Base", "", Count)),
                new(true, Type("Autodesk.AutoCAD.Sample.Child", "Autodesk.AutoCAD.Sample.Base", At)),
            };

        private static Comparison Compare(IEnumerable<TypeShape> ours, params string[] rows) =>
            Comparison.Of(
                Catalogue(),
                ours,
                Differences.Read(rows.Length == 0 ? rows : new[] { "## To come" }.Concat(rows))
            );

        [Fact]
        public void ATypeWithItsMembers_IsWhole_AndItsNamespaceCountsIt()
        {
            Comparison answer = Compare(
                new[]
                {
                    Type("OpenCAD2D.Sample.Base", "", Count),
                    Type("OpenCAD2D.Sample.Child", "OpenCAD2D.Sample.Base", OurAt),
                }
            );

            Assert.Empty(answer.Faults);
            Assert.Equal(new[] { "Sample.Base", "Sample.Child" }, answer.Whole);
            Assert.Equal(new[] { 2, 0, 0 }, answer.Counts["OpenCAD2D.Sample"]);
        }

        [Fact]
        public void AMemberThatIsNotThere_IsAFaultUntilARowSaysIt()
        {
            var ours = new[] { Type("OpenCAD2D.Sample.Base", "") };

            Comparison silent = Compare(ours);
            Comparison said = Compare(ours, "| `Sample.Base` | the count | M07 |");

            Assert.Contains("Sample.Base.Count", Assert.Single(silent.Faults));
            Assert.Empty(said.Faults);
            Assert.Contains("missing public int Count", Assert.Single(said.Begun));
            Assert.Equal(new[] { 0, 1, 1 }, said.Counts["OpenCAD2D.Sample"]);
        }

        [Fact]
        public void AMemberOfAnotherShape_NeedsARowUnderDiffers()
        {
            var ours = new[] { Type("OpenCAD2D.Sample.Base", "", Count, ("Extra", "public void Extra()")) };

            Comparison silent = Compare(ours);
            Comparison toCome = Compare(ours, "| `Sample.Base` | the count | M07 |");
            Comparison said = Comparison.Of(
                Catalogue(),
                ours,
                Differences.Read(new[] { "## Differs", "| `Sample.Base.Extra` | ours alone | M03 |" })
            );

            Assert.Contains("Sample.Base.Extra", Assert.Single(silent.Faults));
            Assert.Single(toCome.Faults);
            Assert.Empty(said.Faults);
        }

        [Fact]
        public void ARowThatNamesNothing_IsAFault()
        {
            Comparison answer = Compare(new TypeShape[0], "| `Sample.Gone`, `Sample.Base.Lost` | nothing | M07 |");

            Assert.Equal(2, answer.Faults.Count);
        }

        [Fact]
        public void ARowWithoutABundle_IsRefused()
        {
            Assert.Throws<InvalidDataException>(() => Compare(new TypeShape[0], "| `Sample.Base` | the count | |"));
        }

        [Fact]
        public void DifferencesOfTheRepository_ReadAsTables()
        {
            Differences said = Differences.Read(File.ReadLines(Path.Combine(GeneratedTests.Library, "DIFFERENCES.md")));

            Assert.NotEmpty(said.Names);
        }

        [Fact]
        public void AShape_SaysWhatACompilerSees()
        {
            TypeShape shape = Surface.Describe(typeof(Sample<>));

            Assert.Equal("OpenCAD2D.Mgd.UnitTest.ComparisonTests.Sample`1", shape.Name);
            Assert.Equal("public class where T : class, new()", shape.Kind);
            Assert.Equal(
                new[]
                {
                    "protected const int Few = 3",
                    "public static bool Try(ref int at, out T found, int steps = 2, params string[] names)",
                },
                shape.Members.Where(m => m.Name != "Sample").Select(m => m.Signature).OrderBy(s => s.Length)
            );
        }

        /// <summary>A type with what a signature can have.</summary>
        public class Sample<T>
            where T : class, new()
        {
            /// <summary>A constant.</summary>
            protected const int Few = 3;

            private Sample() { }

            /// <summary>A method.</summary>
            public static bool Try(ref int at, out T found, int steps = 2, params string[] names)
            {
                found = null;
                return at == steps + Few + names.Length;
            }
        }
    }
}
