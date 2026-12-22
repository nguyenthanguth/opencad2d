using System;
using System.Diagnostics;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The presenter's own app, OpenCAD2D: its window named after it, and its screenshot mode run as a process on a
    /// room built in code, drawn with no window shown.
    /// </summary>
    public sealed class AppHostTests
    {
        [Fact]
        public void TheAppWindow_IsNamedAfterTheApp_InItsTitleAndItsWorkspace()
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string title = null;
                string workspaceName = null;
                string defaultName = null;

                OnSta(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel();
                    Assert.True(model.Open(room));
                    var window = new CadAppWindow(model, "OpenCAD2D");

                    try
                    {
                        // The bindings are let run, as they run before a window shown is drawn.
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                        title = window.Title;
                        workspaceName = window.WorkspaceView.AppName;
                        defaultName = new CadWorkspace().AppName;
                    }
                    finally
                    {
                        window.Close();
                    }
                });

                Assert.Equal("OpenCAD2D  room.dxf", title);
                Assert.Equal("OpenCAD2D", workspaceName);
                Assert.Equal("OpenCAD2D", defaultName);
            }
        }

        [Fact]
        public void TheDxfAppsScreenshot_DrawsTheRoomIntoAPng_AndRefusesADialogItDoesNotKnow()
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string png = Path.Combine(folder.FullPath, "room.png");

                (int code, string output) = RunApp("--screenshot", png, room, "--size", "1200", "800");
                Assert.Equal(0, code);
                Assert.Contains("(1200 by 800)", output);
                var frame = BitmapFrame.Create(new Uri(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert.Equal(1200, frame.PixelWidth);
                Assert.Equal(800, frame.PixelHeight);

                // A dialog of another app is not one of this app's.
                (int refused, string why) = RunApp(
                    "--screenshot",
                    Path.Combine(folder.FullPath, "update.png"),
                    "--dialog",
                    "update"
                );
                Assert.Equal(2, refused);
                Assert.Contains("--dialog update: no such dialog.", why);
                Assert.False(File.Exists(Path.Combine(folder.FullPath, "update.png")));
            }
        }

        [Fact]
        public void TheScreenshotOfASourcePlugin_KeepsItsBuildInItsOwnFolder_NeverTheUsersPluginCache()
        {
            // A name no other run has used, so that a folder of it in the user's cache can only be this test's.
            string name = "StairsShot" + Guid.NewGuid().ToString("N");
            string userCache = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "PluginCache",
                name
            );
            string source =
                "using System.Collections.Generic;\n"
                + "using OpenCAD2D;\n"
                + "using OpenCAD2D.Plugins;\n"
                + "\n"
                + "namespace Stairs\n"
                + "{\n"
                + "    public sealed class StairsCommands\n"
                + "    {\n"
                + "        [CadCommand(\"STAIRS\")]\n"
                + "        public IEnumerable<CadPrompt> Draw(CadCommandContext c)\n"
                + "        {\n"
                + "            c.Write(\"Steps: \" + (int)System.Math.Ceiling(3000.0 / 175.0));\n"
                + "            yield break;\n"
                + "        }\n"
                + "    }\n"
                + "}\n";

            try
            {
                using (var folder = new TestFolder())
                {
                    string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                    string png = Path.Combine(folder.FullPath, "stairs.png");
                    string plugin = SourceFolder(folder, name, source);

                    (int code, string output) = RunApp(
                        "--screenshot",
                        png,
                        room,
                        "--plugin",
                        plugin,
                        "--run",
                        "STAIRS"
                    );
                    Assert.True(code == 0, output);
                    Assert.True(File.Exists(png));
                    Assert.False(Directory.Exists(userCache), userCache + " was written by a screenshot.");

                    // A source that does not compile exits with 2 and the error on the output.
                    string broken = SourceFolder(
                        folder,
                        name + "b",
                        source.Replace("            c.Write(", "            x = 1;\n            c.Write(")
                    );
                    (int failed, string why) = RunApp("--screenshot", png, "--plugin", broken);
                    Assert.Equal(2, failed);
                    Assert.Contains(
                        "Stairs.cs(12,13): error CS0103: The name 'x' does not exist in the current context",
                        why
                    );
                    Assert.False(Directory.Exists(userCache + "b"), userCache + "b was written by a screenshot.");
                }
            }
            finally
            {
                foreach (string left in new[] { userCache, userCache + "b" })
                {
                    if (Directory.Exists(left))
                    {
                        Directory.Delete(left, true);
                    }
                }
            }
        }

        /// <summary>A plugin given as source: the folder <paramref name="name"/> with Stairs.csproj and Stairs.cs in it; its path.</summary>
        private static string SourceFolder(TestFolder folder, string name, string source)
        {
            string path = Path.Combine(folder.FullPath, name);
            Directory.CreateDirectory(path);
            File.WriteAllText(
                Path.Combine(path, "Stairs.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n    <PropertyGroup>\n        <TargetFramework>net8.0-windows</TargetFramework>\n    </PropertyGroup>\n</Project>\n"
            );
            File.WriteAllText(Path.Combine(path, "Stairs.cs"), source);
            return path;
        }

        [Fact]
        public void TheScreenshotOfAPlugin_KeepsWhatItRemembersInItsOwnFolder_NeverTheUsersSettings()
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string png = Path.Combine(folder.FullPath, "plugin.png");
                string plugin = Path.Combine(folder.FullPath, "OpenCAD2D.SamplePlugin.dll");
                File.Copy(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SamplePlugin", "OpenCAD2D.SamplePlugin.dll"),
                    plugin
                );

                // The screenshot makes the Application of its process and never closes it, so it runs in a domain of its own, which
                // is unloaded after it; there the file a new view model keeps its settings in stands for the user's, a file of this
                // test's own, so that nothing of the real user's is ever at risk.
                string users = Path.Combine(folder.FullPath, "users", "settings.json");
                string own = CadAppHost.ScreenshotSettingsPath;
                int code = -1;

                try
                {
                    OnSta(() =>
                    {
                        AppDomain domain = AppDomain.CreateDomain(
                            "screenshot",
                            null,
                            new AppDomainSetup
                            {
                                ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
                                ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile,
                            }
                        );

                        try
                        {
                            domain.SetData("folder", folder.FullPath);
                            domain.SetData("users", users);
                            domain.SetData("args", new[] { "--screenshot", png, room, "--plugin", plugin });
                            domain.DoCallBack(ScreenshotInThisDomain);
                            code = (int)domain.GetData("code");
                        }
                        finally
                        {
                            AppDomain.Unload(domain);
                        }
                    });

                    Assert.Equal(0, code);
                    Assert.True(File.Exists(png));
                    Assert.False(File.Exists(users), "The screenshot wrote the settings of the user: " + users);

                    // The plugin is still remembered, in the file of the run's own.
                    Assert.True(File.Exists(own), own);
                    Assert.Equal(
                        new[] { plugin },
                        GlobalSettings.Load(own).KnownApplications.Keys,
                        StringComparer.OrdinalIgnoreCase
                    );
                }
                finally
                {
                    if (Directory.Exists(Path.GetDirectoryName(own)))
                    {
                        Directory.Delete(Path.GetDirectoryName(own), true);
                    }
                }
            }
        }

        [Fact]
        public void TheScreenshotOfAPythonTool_RunsItsCommand_WithItsVenvsInTheRunsOwnFolder_NeverTheUsersPythonFolder()
        {
            // A Python on the machine, as the tool tests need one (the message says so where there is none).
            _ = PythonEnvTestSupport.MachinePython;
            string users = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "python"
            );
            string before = Listing(users);

            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string png = Path.Combine(folder.FullPath, "hello.png");

                // A temporary copy of the sample tool: a folder with requirements.txt (empty), __init__.py and plugin.json.
                string tool = Path.Combine(folder.FullPath, "HelloWorld");
                Directory.CreateDirectory(tool);

                foreach (
                    string file in Directory.GetFiles(
                        Path.Combine(PythonEnvTestSupport.Root, "examples", "Pythons", "HelloWorld")
                    )
                )
                {
                    File.Copy(file, Path.Combine(tool, Path.GetFileName(file)));
                }

                (int code, string output) = RunApp(
                    "--screenshot",
                    png,
                    room,
                    "--plugin",
                    tool,
                    "--run",
                    "PYHELLOWORLD"
                );
                Assert.True(code == 0, output);
                Assert.True(File.Exists(png));
                Assert.Contains("Hello, World!", output);
            }

            Assert.Equal(before, Listing(users));
        }

        [Fact]
        public void TheScreenshotOfAPythonTool_WhoseCommandRaises_ExitsWith2AndItsLinesOnTheErrorOutput()
        {
            _ = PythonEnvTestSupport.MachinePython;
            string users = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "python"
            );
            string before = Listing(users);

            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                string png = Path.Combine(folder.FullPath, "boom.png");
                string tool = Path.Combine(folder.FullPath, "HelloWorld");
                Directory.CreateDirectory(tool);

                foreach (
                    string file in Directory.GetFiles(
                        Path.Combine(PythonEnvTestSupport.Root, "examples", "Pythons", "HelloWorld")
                    )
                )
                {
                    File.Copy(file, Path.Combine(tool, Path.GetFileName(file)));
                }

                string source = Path.Combine(tool, "__init__.py");
                File.WriteAllText(
                    source,
                    File.ReadAllText(source).Replace("write(\"Hello, World!\")", "raise RuntimeError(\"boom\")")
                );

                (int code, string output) = RunApp(
                    "--screenshot",
                    png,
                    room,
                    "--plugin",
                    tool,
                    "--run",
                    "PYHELLOWORLD"
                );
                Assert.True(code == 2, output);
                Assert.Contains("boom", output);
            }

            Assert.Equal(before, Listing(users));
        }

        /// <summary>The names under a folder, two levels deep, as one text; empty for a folder that is not there.</summary>
        private static string Listing(string folder) =>
            Directory.Exists(folder)
                ? string.Join(
                    "\n",
                    Directory
                        .GetDirectories(folder)
                        .SelectMany(d => new[] { d }.Concat(Directory.GetDirectories(d)))
                        .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
                )
                : string.Empty;

        [Fact]
        public void OnlyTheWindowCountsAsAStart_SoAScreenshotOrARegistrationLeavesTheUsersFoldersAlone()
        {
            Assert.True(CadAppHost.ShowsWindow(null));
            Assert.True(CadAppHost.ShowsWindow(new string[0]));
            Assert.True(CadAppHost.ShowsWindow(new[] { @"D:\plans\room.dxf" }));
            Assert.False(CadAppHost.ShowsWindow(new[] { "--screenshot", "out.png" }));
            Assert.False(CadAppHost.ShowsWindow(new[] { "--SCREENSHOT", "out.png" }));
            Assert.False(CadAppHost.ShowsWindow(new[] { "--register" }));
            Assert.False(CadAppHost.ShowsWindow(new[] { "--unregister" }));
        }

        /// <summary>Runs the screenshot with the folders and the arguments the domain was given, and leaves its exit code in the domain.</summary>
        private static void ScreenshotInThisDomain()
        {
            AppDomain domain = AppDomain.CurrentDomain;
            MainViewModel.DefaultSettingsPath = (string)domain.GetData("users");
            var host = new CadAppHost("OpenCAD2D", (string)domain.GetData("folder"));
            domain.SetData("code", host.Run((string[])domain.GetData("args")));
        }

        /// <summary>Runs the app built beside this test's build, the same configuration, and gives its exit code and its output.</summary>
        internal static (int Code, string Output) RunApp(params string[] args) => RunAppIn(null, args);

        /// <summary>
        /// Runs the app as <see cref="RunApp"/> does, with <paramref name="temporaryFolder"/> as its temporary folder where one is given, so
        /// that what it leaves there is its own and no other run's, the real app's or another check's, is among it.
        /// </summary>
        internal static (int Code, string Output) RunAppIn(string temporaryFolder, params string[] args)
        {
            var bin = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            string configuration = bin.Parent.Name;
            string root = bin.Parent.Parent.Parent.Parent.Parent.FullName;
            string exe = Path.Combine(
                root,
                "src",
                "OpenCAD2D.App",
                "bin",
                configuration,
                "net8.0-windows",
                "OpenCAD2D.exe"
            );
            Assert.True(File.Exists(exe), exe);
            var start = new ProcessStartInfo(exe)
            {
                Arguments = string.Join(" ", Array.ConvertAll(args, a => "\"" + a + "\"")),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            if (temporaryFolder != null)
            {
                start.EnvironmentVariables["TEMP"] = temporaryFolder;
                start.EnvironmentVariables["TMP"] = temporaryFolder;
            }

            using (Process process = Process.Start(start))
            {
                // Both pipes are read on tasks, so that the two minutes below bind an app that never exits: reading one to its
                // end on this thread first waited for ever on an app that kept its output open.
                var error = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();

                if (!process.WaitForExit(120000))
                {
                    process.Kill();
                    throw new TimeoutException("The app did not exit in two minutes.");
                }

                Assert.True(Task.WaitAll(new Task[] { output, error }, 30000), "The app's output did not end.");
                return (process.ExitCode, output.Result + error.Result);
            }
        }

        private static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new InvalidOperationException("The STA thread failed.", failure);
            }
        }
    }
}
