using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>The compiler's messages, told apart with no names of either library at hand.</summary>
    public class ExplainerTests
    {
        private static Finding Explain(string code, string message, bool usesCad = true) =>
            new Explainer(LibraryNames.Read(new string[0]), LibraryNames.Read(new string[0])).Explain(
                code,
                message,
                usesCad
            );

        [Theory]
        [InlineData(
            "CS0234",
            "The type or namespace name 'PlottingServices' does not exist in the namespace 'OpenCAD2D' (are you missing an assembly reference?)",
            FindingKind.Missing,
            "OpenCAD2D.PlottingServices"
        )]
        [InlineData(
            "CS0234",
            "The type or namespace name 'BoundaryRepresentation' does not exist in the namespace 'OpenCAD2D'",
            FindingKind.OutsidePlan,
            "OpenCAD2D.BoundaryRepresentation"
        )]
        [InlineData(
            "CS0234",
            "The type or namespace name 'Interop' does not exist in the namespace 'Autodesk.AutoCAD'",
            FindingKind.OutsidePlan,
            "Autodesk.AutoCAD.Interop"
        )]
        [InlineData(
            "CS0234",
            "The type or namespace name 'Remoting' does not exist in the namespace 'System.Runtime'",
            FindingKind.Net8,
            "System.Runtime.Remoting"
        )]
        [InlineData(
            "CS0117",
            "'AppDomain' does not contain a definition for 'CreateDomain'",
            FindingKind.Net8,
            "AppDomain.CreateDomain"
        )]
        [InlineData(
            "CS0246",
            "The type or namespace name 'Solid3d' could not be found (are you missing a using directive or an assembly reference?)",
            FindingKind.OutsidePlan,
            "Solid3d"
        )]
        [InlineData(
            "CS0246",
            "The type or namespace name 'CommandMethodAttribute' could not be found",
            FindingKind.Missing,
            "CommandMethod"
        )]
        [InlineData("CS0103", "The name 'conter' does not exist in the current context", FindingKind.Source, "conter")]
        [InlineData(
            "CS0104",
            "'HashCode' is an ambiguous reference between 'Tool.HashCode' and 'System.HashCode'",
            FindingKind.Net8,
            "HashCode"
        )]
        [InlineData(
            "CS0234",
            "The type or namespace name 'Interop' does not exist in the namespace 'Microsoft.Office'",
            FindingKind.Setup,
            "Microsoft.Office.Interop"
        )]
        [InlineData(
            "CS0538",
            "'IExtensionApplication' in explicit interface declaration is not an interface",
            FindingKind.Missing,
            "IExtensionApplication"
        )]
        [InlineData("NU1101", "Unable to find package X.", FindingKind.Setup, null)]
        public void Each_message_says_whose_it_is(string code, string message, FindingKind kind, string name)
        {
            Finding finding = Explain(code, message);

            Assert.Equal((kind, name), (finding.Kind, finding.Name));
            Assert.False(string.IsNullOrEmpty(finding.Advice));
        }

        [Fact]
        public void A_missing_type_in_a_file_without_AutoCAD_is_the_sources_own() =>
            Assert.Equal(
                FindingKind.Source,
                Explain("CS0246", "The type or namespace name 'Foo' could not be found", false).Kind
            );

        [Fact]
        public void The_lines_of_a_build_are_read_once_each()
        {
            string output =
                "C:\\t\\a.cs(3,7): error CS0103: The name 'x' does not exist in the current context [C:\\t\\Tool.csproj]\n"
                + "C:\\t\\a.cs(3,7): error CS0103: The name 'x' does not exist in the current context [C:\\t\\Tool.csproj]\n"
                + "C:\\t\\Tool.csproj : error NU1101: Unable to find package X. [C:\\t\\Tool.sln]\n"
                + "CSC : error CS2001: Source file 'b.cs' could not be found. [C:\\t\\Tool.csproj]\n"
                + "C:\\t\\a.cs(9,1): warning CS0168: never used [C:\\t\\Tool.csproj]\n    3 Error(s)\n";

            var errors = ToolBuild.Parse(output, "C:\\t\\Tool.csproj");

            Assert.Equal(new[] { "CS0103", "NU1101", "CS2001" }, errors.ConvertAll(e => e.Code));
            Assert.Equal((3, 7, "C:\\t\\a.cs"), (errors[0].Line, errors[0].Column, errors[0].File));
        }
    }
}
