using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What <c>--screenshot</c> leaves under the temporary folder: its settings and plugin folders, each named by the process
    /// id, go when the process ends, and so do those of runs more than a day old.
    /// </summary>
    public sealed class ScreenshotFoldersTests
    {
        private static string Kept(string kind) => Kept(Path.GetTempPath(), kind);

        private static string Kept(string temporary, string kind) => Path.Combine(temporary, "OpenCAD2D", kind);

        private static string[] Names(string temporary, string kind) =>
            Directory.Exists(Kept(temporary, kind))
                ? Directory
                    .GetDirectories(Kept(temporary, kind))
                    .Select(Path.GetFileName)
                    .OrderBy(n => n, StringComparer.Ordinal)
                    .ToArray()
                : new string[0];

        [Fact]
        public void TwoScreenshots_LeaveNoSettingsFolder_AndAtMostTheLastOnesPluginCopy_UnderTheTemporaryFolder()
        {
            using (var folder = new TestFolder())
            {
                // The runs have a temporary folder of their own: another check running at once, or the app, leaves folders in the
                // shared one, and those are not this test's to count.
                string temporary = Path.Combine(folder.FullPath, "temp");
                Directory.CreateDirectory(temporary);
                string png = Path.Combine(folder.FullPath, "plugin.png");
                string plugin = Path.Combine(folder.FullPath, "OpenCAD2D.SamplePlugin.dll");
                File.Copy(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SamplePlugin", "OpenCAD2D.SamplePlugin.dll"),
                    plugin
                );

                for (int run = 0; run < 2; run++)
                {
                    (int code, string output) = AppHostTests.RunAppIn(
                        temporary,
                        "--screenshot",
                        png,
                        "--plugin",
                        plugin
                    );
                    Assert.True(code == 0, output);
                    Assert.True(File.Exists(png));
                }

                Assert.Empty(Names(temporary, "ScreenshotSettings"));
                // The copy of a plugin a process loaded stays locked until it ends: the next screenshot removes it.
                Assert.True(Names(temporary, "ScreenshotPlugins").Length <= 1);
            }
        }

        [Fact]
        public void TheFolderOfAProcessThatRuns_IsLeftToIt_HoweverOldItsLastWriteTime()
        {
            var start = new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };

            using (Process live = Process.Start(start))
            {
                string alive = Path.Combine(Kept("ScreenshotSettings"), live.Id.ToString(CultureInfo.InvariantCulture));

                try
                {
                    Directory.CreateDirectory(alive);
                    File.WriteAllText(Path.Combine(alive, "settings.json"), "{}");
                    Directory.SetLastWriteTimeUtc(alive, DateTime.UtcNow.AddDays(-2));

                    CadAppHost.CleanScreenshotFolders();

                    Assert.True(Directory.Exists(alive), alive + " of a running process was removed.");
                }
                finally
                {
                    if (!live.HasExited)
                    {
                        live.Kill();
                    }

                    live.WaitForExit();

                    if (Directory.Exists(alive))
                    {
                        Directory.Delete(alive, true);
                    }
                }
            }
        }

        [Fact]
        public void AScreenshot_RemovesTheFoldersOfRunsOlderThanADay_AndKeepsTheRecentOnes()
        {
            string old = Path.Combine(Kept("ScreenshotSettings"), "probe-old-" + Guid.NewGuid().ToString("N"));
            string recent = Path.Combine(Kept("ScreenshotPlugins"), "probe-recent-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "settings.json"), "{}");
            Directory.CreateDirectory(recent);
            Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));

            try
            {
                using (var folder = new TestFolder())
                {
                    (int code, string output) = AppHostTests.RunApp(
                        "--screenshot",
                        Path.Combine(folder.FullPath, "home.png"),
                        "--tab",
                        "home"
                    );
                    Assert.True(code == 0, output);
                }

                Assert.False(Directory.Exists(old), old + " was kept.");
                Assert.True(Directory.Exists(recent), recent + " was removed.");
            }
            finally
            {
                foreach (string probe in new[] { old, recent })
                {
                    if (Directory.Exists(probe))
                    {
                        Directory.Delete(probe, true);
                    }
                }
            }
        }
    }
}
