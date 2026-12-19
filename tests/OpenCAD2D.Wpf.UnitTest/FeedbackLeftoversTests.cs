using System;
using System.IO;
using System.Linq;
using System.Windows;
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

        [Fact]
        public void ThePublishProgressSwitchesOffTheWindowsGivenAndOnlyThose_AndSwitchesThemOnAgain()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var palette = new Window();
                var already = new Window { IsEnabled = false };

                var off = SheetSetPublishProgressWindow.SwitchOff(new[] { palette, already });

                Assert.False(palette.IsEnabled);
                Assert.Same(palette, Assert.Single(off));

                SheetSetPublishProgressWindow.SwitchOn(off);

                Assert.True(palette.IsEnabled);
                Assert.False(already.IsEnabled);
            });
        }
    }
}
