using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.PyStubs.UnitTest
{
    /// <summary>The generator on the real assemblies: GeometryHelper, OpenCAD2D and OpenCAD2D.Remote.</summary>
    public class LibraryStubsTests
    {
        private static readonly Lazy<StubRun> Run = new Lazy<StubRun>(() => StubRun.OfTheLibrary());

        [Fact]
        public void TheFourAssemblies_GiveOneModuleForEachOfTheirNineteenNamespaces()
        {
            StubReport report = Run.Value.Report;

            Assert.Equal(19, report.Modules.Count);
            Assert.Equal(
                new[] { "GeometryHelper", "OpenCAD2D.Core", "OpenCAD2D.Remote", "OpenCAD2D.Rendering" },
                report.Assemblies.Select(a => a.Name)
            );
            Assert.All(report.Assemblies, a => Assert.True(a.Types > 0 && a.Members > a.Types, a.Name));
            Assert.Equal(19, Run.Value.Files().Length);
        }

        [Fact]
        public void GeoPoint3DistanceTo_IsWrittenAsOverloads_OneForEachShape()
        {
            string geometry = Run.Value.Module("Geometry");
            string point = geometry.Substring(geometry.IndexOf("\nclass GeoPoint3(", StringComparison.Ordinal));
            point = point.Substring(0, point.IndexOf("\nclass ", 1, StringComparison.Ordinal));

            Assert.True(Regex.Matches(point, @"@overload\n    def DistanceTo\(self, ").Count >= 10);
            Assert.Contains("    def DistanceTo(self, other: GeoPoint3) -> float:", point);
            Assert.Contains("class GeoPoint3(System.ValueType):", point);
        }

        [Fact]
        public void CadApplication_IsAContextManager_AndTheKindOfAFilterTakesAPythonClass()
        {
            string remote = Run.Value.Module("OpenCAD2D/Remote");
            string application = StubRun.ClassOf(remote, "CadApplication");
            string filter = StubRun.ClassOf(remote, "CadObjectFilter");

            Assert.Contains("    def __enter__(self) -> Self: ...\n", application);
            Assert.Contains("    def __exit__(self, *args: object) -> None: ...\n", application);
            Assert.Contains("    def Kind(self) -> System.Type | None:\n", filter);
            Assert.Contains("    def Kind(self, value: System.Type | type[Any] | None) -> None: ...\n", filter);
        }

        [Fact]
        public void TheFilterAndTheLogWriter_TakeNone_AsTheirSummariesAndPythonnetSay()
        {
            string filter = StubRun.ClassOf(Run.Value.Module("OpenCAD2D/Remote"), "CadObjectFilter");
            string log = StubRun.ClassOf(Run.Value.Module(""), "GeometryHelperLog");

            Assert.Contains("    def Layer(self, value: str | None) -> None: ...\n", filter);
            Assert.Contains("    def Layout(self, value: str | None) -> None: ...\n", filter);
            Assert.Contains(
                "    Writer: ClassVar[System.Action[GeometryHelperLogLevel, str, System.Exception] | None]\n",
                log
            );
        }

        [Fact]
        public void ADeclaredNullRefusal_KeepsAPropertyFromTakingNone()
        {
            // DxfDatabase.Cmaterial is "null where the header names none" and throws ArgumentNullException when set.
            string database = StubRun.ClassOf(Run.Value.Module("Dxf"), "DxfDatabase");

            Assert.Contains("    def Cmaterial(self, value: DxfDBObject) -> None: ...\n", database);
        }

        [Fact]
        public void TheOverloadsOfTrySubtractThatTellHowItCameOut_AreReachedByNamingTheOutcome()
        {
            string solid = StubRun.ClassOf(Run.Value.Module("Geometry"), "GeoSolid3");

            Assert.Contains("    def TrySubtract(self, tool: GeoSolid3) -> tuple[bool, GeoSolid3]:\n", solid);
            Assert.Contains(
                "    def TrySubtract(self, tool: GeoSolid3, *, outcome: BooleanOutcome) -> tuple[bool, GeoSolid3, BooleanOutcome]:\n",
                solid
            );
            Assert.Contains(
                "        tolerance: Tolerance,\n        outcome: BooleanOutcome,\n    ) -> tuple[bool, GeoSolid3, BooleanOutcome]:\n",
                solid
            );
        }

        [Fact]
        public void AnEnum_CanBeMadeFromANumber()
        {
            string erase = StubRun.ClassOf(Run.Value.Module("Dxf"), "DxfEraseFlags");

            Assert.Contains("    def __init__(self, value: int) -> None: ...\n", erase);
        }

        [Fact]
        public void TheTypesWrittenAsAny_AreTheFourThatTheTableDoesNotKnow()
        {
            // System.Threading.Tasks.Task is what CadTrueTypeFonts.WarmUp returns, and the ReadOnlyCollection is the Records of
            // CadDocumentChangedEventArgs (EV-2).
            Assert.Equal(
                new[]
                {
                    "System.Collections.ObjectModel.ReadOnlyCollection`1",
                    "System.Double[,]",
                    "System.Threading.Tasks.Task",
                    "System.Xml.Linq.XDocument",
                },
                Run.Value.Report.AnyMapped
            );
        }

        [Fact]
        public void TheMembersLeftOut_AreTheOnesNamedNoneTrueOrFalse()
        {
            Assert.NotEmpty(Run.Value.Report.LeftOut);
            Assert.All(Run.Value.Report.LeftOut, item =>
                Assert.Matches(@"^keyword name: (GeometryHelper|OpenCAD2D)(\.[A-Za-z0-9]+)+\.(None|True|False)$", item)
            );
        }

        [Fact]
        public void ARerun_WritesTheSameBytes()
        {
            StubRun again = StubRun.OfTheLibrary("library-again");

            Assert.Equal(Run.Value.Files().Select(f => f.Relative), again.Files().Select(f => f.Relative));
            Assert.All(Run.Value.Files().Zip(again.Files(), (a, b) => (a, b)), pair =>
                Assert.Equal(pair.a.Bytes, pair.b.Bytes)
            );
        }

        [Fact]
        public void TheStubs_HaveLineFeedsOnlyAndNoByteOrderMark()
        {
            foreach ((string relative, byte[] bytes) in Run.Value.Files())
            {
                Assert.DoesNotContain((byte)'\r', bytes);
                Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, relative);
            }
        }

        [Fact]
        public void TheNumbersOfTheGuide_AreTheNumbersTheGeneratorReports()
        {
            string guide = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "python.md"));
            StubReport report = Run.Value.Report;
            Func<string, int> keywords = name =>
                report.LeftOut.Count(l =>
                    l.StartsWith("keyword name: ", StringComparison.Ordinal)
                    && l.EndsWith("." + name, StringComparison.Ordinal)
                );

            Match held = Regex.Match(guide, @"They hold (\d+) types and (\d+(?: \d+)*) members");
            Match modules = Regex.Match(guide, @"of the (\d+) namespaces of the two libraries");
            Match named = Regex.Match(
                guide,
                @"has (\d+) members so named: (\d+) `None`, (\d+) `True` and (\d+) `False`"
            );

            Assert.True(held.Success && modules.Success && named.Success);
            Assert.Equal(report.Assemblies.Sum(a => a.Types), int.Parse(held.Groups[1].Value));
            Assert.Equal(report.Assemblies.Sum(a => a.Members), int.Parse(held.Groups[2].Value.Replace(" ", "")));
            Assert.Equal(report.Modules.Count, int.Parse(modules.Groups[1].Value));
            Assert.Equal(
                new[]
                {
                    keywords("None") + keywords("True") + keywords("False"),
                    keywords("None"),
                    keywords("True"),
                    keywords("False"),
                },
                new[] { 1, 2, 3, 4 }.Select(i => int.Parse(named.Groups[i].Value))
            );
        }

        private static string RepositoryRoot()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                {
                    return folder.FullName;
                }
            }

            throw new InvalidOperationException(
                "The folder of OpenCAD2D.slnx is not above " + AppContext.BaseDirectory + "."
            );
        }
    }
}
