using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What a tool's <c>requirements.txt</c> may hold (R12): a line is kept only where all of it is a package requirement in ASCII
    /// (a name, <c>[extras]</c>, version clauses, a <c>; marker</c>). pip reads a word that starts with <c>-</c> as an option
    /// wherever it stands, expands <c>${NAME}</c>, strips a byte order mark and takes more line breaks than the two the file has,
    /// so a deny list of option lines let <c>evil --no-binary evil</c> through (it made pip build, which runs code).
    /// </summary>
    public sealed class PythonEnvAllowListTests
    {
        private const string Options = "options are not taken";
        private const string Variable = "a ${variable} is not taken";
        private const string Ascii = "only ASCII characters are taken";
        private const string Link = "a link or a path is not taken, only the names of packages";
        private const string Shape = "not a package requirement (a name, [extras], versions and a marker)";

        private static readonly string Bom = ((char)0xFEFF).ToString();

        public static IEnumerable<object[]> Refused()
        {
            // An option after the name, wherever it stands.
            yield return new object[] { "evil --no-binary evil\n", 1, Options };
            yield return new object[] { "evil --no-binary=evil\n", 1, Options };
            yield return new object[] { "numpy\nevil[x] --no-binary evil\n", 2, Options };
            yield return new object[] { "evil ; python_version >= \"3\" --no-binary evil\n", 1, Options };
            yield return new object[] { "evil --config-settings x=y\n", 1, Options };
            yield return new object[] { "numpy>=1.26 --no-binary numpy\n", 1, Options };
            yield return new object[] { "evil\t--no-binary evil\n", 1, Options };
            yield return new object[] { "evil== -1\n", 1, Options };
            yield return new object[] { "evil --only-binary :none:\n", 1, Options };
            // A byte order mark anywhere but the first character of the file, so the leading space of the first line keeps it.
            yield return new object[] { " " + Bom + "--no-binary evil\n", 1, Ascii };
            yield return new object[] { "evil" + Bom + "\n", 1, Ascii };
            yield return new object[] { Bom + Bom + "evil\n", 1, Ascii };
            yield return new object[] { "numpy\n" + Bom + "--no-binary evil\n", 2, Ascii };
            // pip puts a variable's value in after the file is read.
            yield return new object[] { "${PKG}\n", 1, Variable };
            yield return new object[] { "evil==${V}\n", 1, Variable };
            yield return new object[] { "numpy\n$EVIL\n", 2, Variable };
            // pip takes a name that ends like an archive, extras and all, for the file.
            yield return new object[] { "evil-1.0.tar.gz[x]\n", 1, Link };
            yield return new object[] { "evil-1.0.zip[x,y]>=1\n", 1, Link };
            yield return new object[] { "evil==1.0.tar.gz\n", 1, Link };
            yield return new object[] { "evil===evil-1.0.tar.gz\n", 1, Link };
            yield return new object[] { "evil>=1.0.tar.gz\n", 1, Link };
            yield return new object[] { "evil[x]==1.whl\n", 1, Link };
            yield return new object[] { "evil==1.TAR.XZ ; python_version >= '3'\n", 1, Link };
            // Anything that is not ASCII, a space of another kind included.
            yield return new object[] { "caf\u00e9\n", 1, Ascii };
            yield return new object[] { "numpy\u00a0--no-binary evil\n", 1, Ascii };
            yield return new object[] { "numpy\u3000# a comment\n", 1, Ascii };
            // A line pip joins with the next.
            yield return new object[]
            {
                "numpy \\\n--no-binary numpy\n",
                1,
                "a line that ends in a backslash is not taken",
            };
            yield return new object[] { "# note \\\n", 1, "a line that ends in a backslash is not taken" };
            // Not the form of a requirement.
            yield return new object[] { "numpy 1.26\n", 1, Shape };
            yield return new object[] { "numpy>=\n", 1, Shape };
            yield return new object[] { "pkg[]\n", 1, Shape };
            yield return new object[] { "numpy==1.0 ; python_version >= \"3\" ; x\n", 1, Shape };
            yield return new object[] { "numpy ; os_name == `x`\n", 1, Shape };
            yield return new object[] { "numpy[a b]\n", 1, Shape };
            yield return new object[] { "numpy,scipy\n", 1, Shape };
            yield return new object[]
            {
                "numpy ; " + new string('(', 5000) + "x" + new string(')', 5000) + "\n",
                1,
                Shape,
            };
            yield return new object[] { "numpy ; " + new string('(', 33) + "x" + new string(')', 33) + "\n", 1, Shape };
            yield return new object[] { "numpy ; extra == '" + new string('a', 1001) + "'\n", 1, Shape };
        }

        [Theory]
        [MemberData(nameof(Refused))]
        public void ALineThatIsNotAPackageRequirement_IsRefused_WithItsLineNumberAndWhy(
            string text,
            int line,
            string reason
        )
        {
            IReadOnlyList<PythonRequirement> read = PythonRequirement.Read(text, out string error);

            Assert.Equal("requirements.txt line " + line + ": " + reason, error);
            Assert.Empty(read);
        }

        [Theory]
        [InlineData("zope.interface")]
        [InlineData("pkg[extra]")]
        [InlineData("pkg[a,b]>=1.0,<2")]
        [InlineData("pkg[a, b] >= 1.0 , < 2")]
        [InlineData("pkg==1.0.*")]
        [InlineData("pkg~=1.4")]
        [InlineData("pkg===1.0")]
        [InlineData("pkg==1!2.0")]
        [InlineData("pkg>=1.0+local")]
        [InlineData("Pillow")]
        [InlineData("a")]
        [InlineData("typing_extensions>=4.0")]
        [InlineData("pkg>=1.0 ; python_version >= \"3.11\" and sys_platform == \"win32\"")]
        [InlineData("pkg ; extra == 'test'")]
        [InlineData("pkg ; (os_name == 'nt' or os_name == 'posix') and not platform_machine == 'x86'")]
        [InlineData("numpy # th\u00ed vi\u1ec7t: a comment may hold any text but a break, $ {x} @ and C:\\ included")]
        public void TheFormsOfARequirementThatAreAllowed_AreKept(string line)
        {
            IReadOnlyList<PythonRequirement> read = PythonRequirement.Read(line + "\n", out string error);

            Assert.Null(error);
            Assert.Single(read);
        }

        [Fact]
        public void AMarkerAtTheLimits_IsKept()
        {
            string nested = "numpy ; " + new string('(', 32) + "x" + new string(')', 32);
            string longest = "numpy ;" + new string('a', 999);

            IReadOnlyList<PythonRequirement> read = PythonRequirement.Read(
                nested + "\n" + longest + "\n",
                out string error
            );

            Assert.Null(error);
            Assert.Equal(2, read.Count);
        }

        [Fact]
        public void AByteOrderMarkAtTheStartOfTheFile_IsDropped_OnceOnly()
        {
            IReadOnlyList<PythonRequirement> read = PythonRequirement.Read(
                Bom + "numpy>=1.26\nscipy\n",
                out string error
            );

            Assert.Null(error);
            Assert.Equal(new[] { "numpy==1.26", "scipy" }, read.Select(r => r.Text));
        }
    }
}
