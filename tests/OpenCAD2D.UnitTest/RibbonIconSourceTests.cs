using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Themes/RibbonIcons.xaml against its sources in tools/ribbon-icons, so that a run of build.py changes nothing.</summary>
    public sealed class RibbonIconSourceTests
    {
        private static string Root([CallerFilePath] string here = null) =>
            Path.Combine(Path.GetDirectoryName(here), "..", "..");

        [Fact]
        public void TheDictionary_HoldsTheIconsOfTheSources_InTheOrderBuildPyWritesThem()
        {
            string tools = Path.Combine(Root(), "tools", "ribbon-icons");
            string script = File.ReadAllText(Path.Combine(tools, "build.py"));

            // The keys build.py writes last, as its list LAST names them.
            string[] last = Regex
                .Matches(Regex.Match(script, @"^LAST = \[[^\]]*\]", RegexOptions.Multiline).Value, "\"(\\w+)\"")
                .Cast<Match>()
                .Select(m => m.Groups[1].Value)
                .ToArray();
            var written = Directory
                .GetFiles(Path.Combine(tools, "svg"), "*.svg")
                .Select(f => Regex.Replace(Path.GetFileName(f), @"-(16|32)\.svg$", string.Empty))
                .Distinct(StringComparer.Ordinal)
                .Where(k => !last.Contains(k))
                .OrderBy(k => k, StringComparer.Ordinal)
                .Concat(last);
            var held = Regex
                .Matches(
                    File.ReadAllText(Path.Combine(Root(), "src", "OpenCAD2D.Wpf", "Themes", "RibbonIcons.xaml")),
                    "local:RibbonIcon x:Key=\"(\\w+)\\.Color\""
                )
                .Cast<Match>()
                .Select(m => m.Groups[1].Value);

            Assert.Equal(written, held);
        }
    }
}
