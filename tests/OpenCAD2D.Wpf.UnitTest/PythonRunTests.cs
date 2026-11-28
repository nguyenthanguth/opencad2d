using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A program run to its end for the Python tools (R12): one that takes too long is ended with everything it started, and the wait for it has a limit.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PythonRunTests
    {
        private static readonly string Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");

        [Fact]
        [Trait("Category", "Timing")]
        public void AProgramThatTakesTooLong_IsEndedWithTheProgramsItStarted_AndTheRunDoesNotWaitForThem()
        {
            // pip builds a package in a child of its own; the child holds the pipes of the run open until it ends. Ending only pip
            // left the run waiting for the child, which here lives 30 s (ping -n 30), while pip holds the preparing gate.
            var clock = Stopwatch.StartNew();

            PythonRun run = PythonRun.Start(Cmd, new[] { "/c", "ping -n 30 127.0.0.1 > nul" }, 500);

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), "The run waited " + clock.Elapsed + ".");
            Assert.Equal(-1, run.ExitCode);
        }

        [Fact]
        public void AProgramThatEnds_GivesItsExitCodeAndItsOutput()
        {
            PythonRun run = PythonRun.Start(Cmd, new[] { "/c", "echo hello& exit 3" }, 30000);

            Assert.Equal(3, run.ExitCode);
            Assert.Equal("hello\n", run.Output);
            Assert.Equal(string.Empty, run.Error);
        }
    }
}
