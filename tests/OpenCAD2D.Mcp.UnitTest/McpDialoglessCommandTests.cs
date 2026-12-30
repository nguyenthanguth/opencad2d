using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The commands whose dialog is shown to the user at the screen alone, typed by a program through run_command: each ends
    /// or says what it was still asking, with words and no dialog to wait for.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class McpDialoglessCommandTests
    {
        private readonly ITestOutputHelper _output;

        public McpDialoglessCommandTests(ITestOutputHelper output) => _output = output;

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData("PURGE")]
        [InlineData("LAYER")]
        [InlineData("LINETYPE")]
        [InlineData("COLOR")]
        [InlineData("STYLE")]
        [InlineData("DIMSTYLE")]
        [InlineData("UNITS")]
        [InlineData("BLOCK")]
        [InlineData("INSERT")]
        [InlineData("WBLOCK")]
        [InlineData("RENAME")]
        [InlineData("VPORTS")]
        [InlineData("VIEW")]
        [InlineData("TABLE")]
        [InlineData("PLOT")]
        [InlineData("XATTACH")]
        [InlineData("SCALELISTEDIT")]
        [InlineData("PEDIT")]
        [InlineData("SPLINEDIT")]
        [InlineData("MLEDIT")]
        public void RunCommand_EndsOrSaysWhatItWaitsFor(string name)
        {
            // The answer is meant in well under a second; a first run that took longer is tried once more, the compiler's time
            // and a busy machine's left out.
            (string output, TimeSpan taken, bool running) = Typed(name);

            if (taken >= TimeSpan.FromSeconds(1))
            {
                (output, taken, running) = Typed(name);
            }

            _output.WriteLine(name + " " + taken.TotalMilliseconds + " ms: " + output.Replace("\n", " | "));
            string[] lines = output.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.True(lines.Length > 1 || !output.Contains("still asking"), output);
            Assert.DoesNotContain("Unknown command", output);
            Assert.False(running);
            Assert.True(taken < TimeSpan.FromSeconds(1), taken.ToString());
        }

        private static (string Output, TimeSpan Taken, bool Running) Typed(string name)
        {
            var backend = new LocalBackend(CadDocument.From(new DxfDatabase("AC1032")));
            var clock = Stopwatch.StartNew();
            string output = backend.RunCommand(name + "\n");
            clock.Stop();
            return (output, clock.Elapsed, backend.Session.IsRunning);
        }
    }
}
