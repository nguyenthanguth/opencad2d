using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// What the licences of the third parties ask beyond a section for each package: the notices go in the Python wheel, which
    /// ships SkiaSharp, and each script of the help pages has its own copyright line.
    /// </summary>
    public sealed class ThirdPartyNoticesWheelTests
    {
        private static string Read(params string[] path)
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                {
                    return File.ReadAllText(Path.Combine(folder.FullName, Path.Combine(path))).Replace("\r\n", "\n");
                }
            }

            throw new InvalidOperationException("The folder of OpenCAD2D.slnx is not above the tests.");
        }

        [Fact]
        public void TheWheelCarriesTheNoticesBesideItsLicence()
        {
            Assert.Contains(
                "license-files = [\"LICENSE\", \"THIRD-PARTY-NOTICES.md\"]",
                Read("src", "python", "pyproject.toml")
            );
            Assert.Contains(
                "cp \"$root/src/OpenCAD2D.Core/THIRD-PARTY-NOTICES.md\" \"$project/THIRD-PARTY-NOTICES.md\"",
                Read("tools", "python", "build-wheel.sh")
            );
            Assert.Contains("(\"THIRD-PARTY-NOTICES.md\",", Read("src", "python", "hatch_build.py"));
        }

        [Theory]
        [InlineData("Copyright (c) 2019 Federico Zivolo")]
        [InlineData("Copyright (c) 2021 Bryan Braun")]
        [InlineData("Copyright (c) 2006, Ivan Sagalaev.")]
        [InlineData(
            "DocFX 2.80.1 (https://github.com/dotnet/docfx, MIT, Copyright (c) .NET Foundation and Contributors)"
        )]
        public void TheScriptsOfTheHelpPagesHaveTheirCopyrightLines(string line)
        {
            string notices = Read("src", "OpenCAD2D.Core", "THIRD-PARTY-NOTICES.md");
            int help = notices.IndexOf("\n## Help pages", StringComparison.Ordinal);
            Assert.Contains(line, notices.Substring(help).Replace("\n  ", " ").Replace("\n", " "));
        }
    }
}
