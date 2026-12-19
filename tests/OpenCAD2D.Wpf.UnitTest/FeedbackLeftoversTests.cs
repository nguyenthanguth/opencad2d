using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The medium rows of the feedback audit of 2026-12-13 that were still there on 2026-12-19 (fb3b): typing a decimal scale
    /// or a copy count into the Plot dialog, the .DBL lock files of the open sheet sets at exit, and the sheet set publish
    /// that leaves the floating palettes switched on. Built in code; nothing is shown, printed or written outside a
    /// temporary folder.
    /// </summary>
    public sealed class FeedbackLeftoversTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static PlotDialogViewModel Dialog(FakePlotPrinter printer)
        {
            CadDocument document = PlotPdfTests.Plan();
            return new PlotDialogViewModel(
                document,
                new CadPlotJob(document.ModelSpace, PlotPdfTests.AtOneToTwenty(), DisplayBox.Empty, null),
                false,
                new[] { printer }
            );
        }

        [Fact]
        public void ADecimalScaleCanBeTypedKeyByKey_TheBoxKeepsTheDotUntilTheNextDigit()
        {
            PlotDialogViewModel dialog = Dialog(new FakePlotPrinter("Microsoft Print to PDF"));

            // The text box sets the property at each key and reads it back when the property says it changed.
            dialog.DrawingUnitsText = "25";
            dialog.DrawingUnitsText = "25.";
            Assert.Equal("25.", dialog.DrawingUnitsText);
            Assert.Equal(25.0, dialog.Settings.DrawingUnits);
            dialog.DrawingUnitsText = "25.4";
            Assert.Equal("25.4", dialog.DrawingUnitsText);
            Assert.Equal(25.4, dialog.Settings.DrawingUnits);

            dialog.PaperUnitsText = "1.";
            Assert.Equal("1.", dialog.PaperUnitsText);
            dialog.PaperUnitsText = "1.5";
            Assert.Equal("1.5", dialog.PaperUnitsText);
            Assert.Equal(1.5, dialog.Settings.PaperUnits);
            Assert.Equal("25.4", dialog.DrawingUnitsText);
        }

        [Fact]
        public void AScaleChosenFromTheList_StillWritesTheUnitsInTheBoxes()
        {
            PlotDialogViewModel dialog = Dialog(new FakePlotPrinter("Microsoft Print to PDF"));

            dialog.DrawingUnitsText = "25.4";
            dialog.ScaleName = "1:50";

            Assert.Equal("1", dialog.PaperUnitsText);
            Assert.Equal("50", dialog.DrawingUnitsText);
        }

        [Fact]
        public void TheCopiesBoxCanBeClearedAndRetyped_TheCopiesStayWhatTheyWereUntilItHoldsANumber()
        {
            var printer = new FakePlotPrinter(@"\\print\HP LaserJet M507", true);
            PlotDialogViewModel dialog = Dialog(printer);
            dialog.Device = dialog.Devices.Single(d => d.Name == printer.Name);

            dialog.CopiesText = "3";
            dialog.CopiesText = string.Empty;
            Assert.Equal(string.Empty, dialog.CopiesText);
            Assert.Equal(3, dialog.Copies);
            dialog.CopiesText = "2";
            Assert.Equal("2", dialog.CopiesText);
            Assert.Equal(2, dialog.Copies);

            dialog.CopiesText = "two";
            Assert.Equal("two", dialog.CopiesText);
            Assert.Equal(2, dialog.Copies);

            // What is printed is what is shown afterwards.
            dialog.Print();
            Assert.Equal("2", dialog.CopiesText);
            Assert.Equal(2, printer.Jobs.Single().Copies);
        }

        [Fact]
        public void ChangingThePrinter_ShowsTheCopiesThatWillBeUsed()
        {
            var printer = new FakePlotPrinter(@"\\print\HP LaserJet M507", true);
            PlotDialogViewModel dialog = Dialog(printer);
            dialog.Device = dialog.Devices.Single(d => d.Name == printer.Name);
            dialog.CopiesText = "4";
            dialog.CopiesText = string.Empty;

            dialog.Device = dialog.Devices.Single(d => d.Name == CadPlotSettings.PdfDevice);

            Assert.Equal("1", dialog.CopiesText);
        }

        private string MadeSet(out string dst)
        {
            string folder = Path.Combine(_folder.FullPath, "set");
            Directory.CreateDirectory(folder);
            dst = Path.Combine(folder, "Tower.dst");
            CadSheetSetFile.Create(dst, "Tower", null);
            return folder;
        }

        private MainViewModel Model()
        {
            var model = new MainViewModel
            {
                SettingsPath = Path.Combine(_folder.FullPath, "settings", "settings.json"),
            };
            model.Open(_folder.Write("plain.dxf", TestFiles.Room(out _, out _)));
            return model;
        }

        [Fact]
        public void LeavingTheApp_DeletesTheLockFileOfEveryOpenSheetSet()
        {
            MadeSet(out string dst);
            MainViewModel model = Model();
            Assert.True(model.SheetSetManager.OpenSet(dst));
            Assert.True(File.Exists(CadSheetSetLock.PathOf(dst)));

            Assert.True(model.ConfirmExit());

            Assert.False(File.Exists(CadSheetSetLock.PathOf(dst)));
            Assert.True(File.Exists(dst));
        }

        [Fact]
        public void LeavingTheApp_LeavesTheLockFileOfAnotherUser()
        {
            MadeSet(out string dst);
            File.WriteAllBytes(
                CadSheetSetLock.PathOf(dst),
                System.Text.Encoding.ASCII.GetBytes("[UserInfo]\r\r\nUserName=SOMEONE\r\r\nMachine=OTHER-PC\r\r\n\r\n")
            );
            MainViewModel model = Model();
            Assert.True(model.SheetSetManager.OpenSet(dst));

            Assert.True(model.ConfirmExit());

            Assert.True(File.Exists(CadSheetSetLock.PathOf(dst)));
        }

        private static PythonEnvironments Environments(string root) =>
            new PythonEnvironments(
                Path.Combine(root, "envs"),
                Path.Combine(root, "base"),
                Path.Combine(root, "python"),
                Path.Combine(root, "wheels"),
                new[] { "--no-index" }
            );

        [Fact]
        public void EveryPythonThatRunsPipOrVenv_IsIsolatedAndKeepsUtf8()
        {
            PythonEnvironments environments = Environments(_folder.FullPath);
            var lists = new[]
            {
                PythonEnvironments.PipVersionArguments(),
                PythonEnvironments.VenvArguments("C:\\v"),
                environments.ApprovedInstallArguments("C:\\v\\python.exe", "C:\\r.txt"),
                environments.DryRunArguments("C:\\v\\python.exe", "C:\\report.json", "C:\\r.txt"),
                environments.BaseInstallArguments("C:\\base.tmp"),
            };

            foreach (string[] list in lists)
            {
                // -I drops PYTHONUTF8 (it implies -E), so UTF-8 mode is asked for on the command line.
                Assert.Equal(new[] { "-I", "-X", "utf8", "-m" }, list.Take(4).ToArray());
            }
        }

        [Fact]
        public void PipVersionRuns_FromAPythonWhoseFolderHasALetterOutsideTheAnsiPage()
        {
            // pip --version prints where pip is, and -I drops PYTHONUTF8: under the ANSI code page that print fails with a
            // UnicodeEncodeError for a path such as the profile folder of a user called Thắng, unless -X utf8 is given.
            string folder = Path.Combine(_folder.FullPath, "Th\u1EAFng");
            Directory.CreateDirectory(folder);
            string python = PythonEnvTestSupport.MachinePython.Executable;
            string venv = Path.Combine(folder, "v");
            PythonRun made = PythonRun.Start(python, new[] { "-I", "-X", "utf8", "-m", "venv", venv }, 180000, folder);
            Assert.True(made.ExitCode == 0, made.Error);

            PythonRun pip = PythonRun.Start(
                Path.Combine(venv, "Scripts", "python.exe"),
                PythonEnvironments.PipVersionArguments(),
                60000,
                folder
            );

            Assert.True(pip.ExitCode == 0, pip.Error);
            Assert.Contains("Th\u1EAFng", pip.Output);
        }

        // Sets and restores variables of the whole test process: safe only because this suite runs no tests in parallel
        // (DisableTestParallelization in TestFiles.cs).
        [Fact]
        public void APythonRun_DoesNotPassOnPythonpathHomeOrStartup()
        {
            string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            string[] names = { "PYTHONPATH", "PYTHONHOME", "PYTHONSTARTUP" };
            string[] kept = names.Select(Environment.GetEnvironmentVariable).ToArray();

            try
            {
                foreach (string name in names)
                {
                    Environment.SetEnvironmentVariable(name, "planted");
                }

                PythonRun run = PythonRun.Start(
                    cmd,
                    new[] { "/c", "echo [%PYTHONPATH%][%PYTHONHOME%][%PYTHONSTARTUP%][%PYTHONUTF8%]" },
                    30000
                );

                Assert.Equal("[%PYTHONPATH%][%PYTHONHOME%][%PYTHONSTARTUP%][1]", run.Output.Trim());
            }
            finally
            {
                for (int i = 0; i < names.Length; i++)
                {
                    Environment.SetEnvironmentVariable(names[i], kept[i]);
                }
            }
        }
    }
}
