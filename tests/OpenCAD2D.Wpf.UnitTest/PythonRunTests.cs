using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A program run to its end for the Python tools (R12): one that takes too long is ended with everything it started, and the wait for it has a limit.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PythonRunTests : IDisposable
    {
        private static readonly string Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        private static readonly string PowerShell = Path.Combine(
            Environment.SystemDirectory,
            "WindowsPowerShell",
            "v1.0",
            "powershell.exe"
        );

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "OpenCAD2D.PythonRunTests",
            Guid.NewGuid().ToString("N")
        );

        public PythonRunTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AProgramThatTakesTooLong_IsEndedWithTheProgramsItStarted_AndTheRunDoesNotWaitForThem()
        {
            // pip builds a package in a child of its own; the child holds the pipes of the run open until it ends. Ending only pip
            // left the run waiting for the child, which here lives 60 s (ping -n 60), while pip holds the preparing gate. The child's
            // process number is written to a file by the program that starts it, so the test can say that it is gone.
            string idFile = Path.Combine(_folder, "child.txt");
            string script =
                "$p = Start-Process -PassThru -NoNewWindow ping -ArgumentList '-n','60','127.0.0.1'; "
                + "$p.Id | Set-Content -Encoding ASCII '"
                + idFile
                + "'; $p.WaitForExit()";
            var clock = Stopwatch.StartNew();

            PythonRun run = PythonRun.Start(PowerShell, new[] { "-NoProfile", "-Command", script }, 8000);

            TimeSpan waited = clock.Elapsed;
            Assert.True(waited < TimeSpan.FromSeconds(30), "The run waited " + waited + ".");
            Assert.Equal(-1, run.ExitCode);
            Assert.True(File.Exists(idFile), "The child was never started: " + run.Error);
            int child = int.Parse(File.ReadAllText(idFile).Trim());
            Assert.True(Gone(child), "The child " + child + " is still running.");
        }

        [Fact]
        public void AProgramThatEnds_GivesItsExitCodeAndItsOutput()
        {
            PythonRun run = PythonRun.Start(Cmd, new[] { "/c", "echo hello& exit 3" }, 30000);

            Assert.Equal(3, run.ExitCode);
            Assert.Equal("hello\n", run.Output);
            Assert.Equal(string.Empty, run.Error);
        }

        [Fact]
        public void AProgram_RunsInTheFolderItIsGiven()
        {
            PythonRun run = PythonRun.Start(Cmd, new[] { "/c", "cd" }, 30000, _folder);

            Assert.Equal(0, run.ExitCode);
            Assert.Equal(_folder, run.Output.Trim(), ignoreCase: true);
        }

        // The process is given a moment to be taken off the system's list after it is ended.
        private static bool Gone(int id)
        {
            for (int i = 0; i < 50; i++)
            {
                try
                {
                    using (Process.GetProcessById(id)) { }
                }
                catch (ArgumentException)
                {
                    return true;
                }

                Thread.Sleep(100);
            }

            return false;
        }
    }
}
