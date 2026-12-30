using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The <c>--plugin</c> of the app's command line, which a debugger starts a tool with.</summary>
    public sealed class CommandLineToolTests
    {
        private static readonly string[] Start = { "a.dwg", "--plugin", @"bin\Tool.dll", "b.dxf", "--PLUGIN", "o.dll" };

        [Fact]
        public void ThePathAfterPlugin_IsATool_AndNoDrawing()
        {
            Assert.Equal(new[] { "a.dwg", "b.dxf" }, CadLaunchChannel.DrawingsOf(Start));
            Assert.Equal(new[] { @"bin\Tool.dll", "o.dll" }, CadLaunchChannel.PluginsOf(Start));
            Assert.Empty(CadLaunchChannel.PluginsOf(new[] { "a.dwg", "--plugin" }));
            Assert.Equal(new[] { "a.dwg" }, CadLaunchChannel.DrawingsOf(new[] { "a.dwg", "--plugin" }));
        }

        [Fact]
        public void AStartWithATool_HandsNothingToTheAppThatRuns()
        {
            string app = "OpenCAD2D-test-" + Guid.NewGuid().ToString("N");

            using CadLaunchChannel owner = CadLaunchChannel.TryClaim(CadLaunchChannel.NameFor(app), _ => { });

            Assert.NotNull(owner);
            Assert.True(CadAppHost.HandsOver(new[] { "a.dwg" }, app));
            Assert.False(CadAppHost.HandsOver(Start, app));
            Assert.Null(CadLaunchChannel.FileToForward(Start));
        }

        // F5 of a sample: the installed app, its empty drawing, and the tool just built.
        [Theory]
        [InlineData("BoltRows")]
        [InlineData("PlateJig")]
        [InlineData("DrawingSchedule")]
        public void TheLaunchProfileOfASample_StartsItsDrawingAndItsTool(string sample)
        {
            string folder = AppContext.BaseDirectory;

            while (!File.Exists(Path.Combine(folder, "OpenCAD2D.slnx")))
            {
                folder = Path.GetDirectoryName(folder.TrimEnd('\\', '/'));
            }

            folder = Path.Combine(folder, "examples", sample);
            string settings = File.ReadAllText(Path.Combine(folder, "Properties", "launchSettings.json"));

            // net48 has no reader of JSON: the three values are strings of one line each.
            string Value(string name) =>
                Regex.Unescape(Regex.Match(settings, "\"" + name + "\": \"((?:\\\\.|[^\"])*)\"").Groups[1].Value);

            string[] args = Regex
                .Matches(Value("commandLineArgs"), "\"([^\"]*)\"|(\\S+)")
                .Cast<Match>()
                .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                .ToArray();

            Assert.Equal("Executable", Value("commandName"));
            Assert.Equal(@"$(OpenCAD2DDir)\OpenCAD2D.exe", Value("executablePath"));
            Assert.Equal(new[] { "$(ProjectDir)Start.dxf" }, CadLaunchChannel.DrawingsOf(args));
            Assert.Equal(new[] { "$(TargetPath)" }, CadLaunchChannel.PluginsOf(args));
            Assert.True(File.Exists(Path.Combine(folder, "Start.dxf")));
            Assert.Contains("<OpenCAD2DDir", File.ReadAllText(Path.Combine(folder, sample + ".csproj")));
        }
    }
}
