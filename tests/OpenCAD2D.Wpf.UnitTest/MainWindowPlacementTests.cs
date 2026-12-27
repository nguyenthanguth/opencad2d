using System;
using System.ComponentModel;
using System.IO;
using System.IO.Packaging;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The main window put back where it was closed: the placement kept in the settings file (old files read with none), and
    /// the fit of a saved rectangle to the monitors there are now (a rectangle off every monitor comes back on the main one).
    /// Pure logic, and a window made but never shown for the rectangle set and read back; the user's settings are not touched.
    /// </summary>
    public sealed class MainWindowPlacementTests : IDisposable
    {
        private static readonly CadScreenArea Main = new CadScreenArea(0, 0, 1920, 1040, true);
        private static readonly CadScreenArea Right = new CadScreenArea(1920, 0, 1280, 1024, false);
        private static readonly CadScreenArea Left = new CadScreenArea(-1280, 0, 1280, 1024, false);

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // ---- The settings file

        [Fact]
        public void ThePlacementWritten_ReadsBackTheSame()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var settings = new GlobalSettings { MainWindow = new CadWindowPlacement(-1200, 40, 1100, 900, true, 1.25) };

            settings.Save(path);
            CadWindowPlacement read = GlobalSettings.Load(path).MainWindow;

            Assert.NotNull(read);
            Assert.Equal(-1200, read.Left);
            Assert.Equal(40, read.Top);
            Assert.Equal(1100, read.Width);
            Assert.Equal(900, read.Height);
            Assert.True(read.IsMaximized);
            Assert.Equal(1.25, read.DpiScale);
        }

        [Fact]
        public void AFileWithNoPlacement_ReadsWithNone_AndASettingsFileNeverClosedWritesNone()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");

            new GlobalSettings { FileListWidth = 400.0 }.Save(path);

            Assert.DoesNotContain("mainWindow", File.ReadAllText(path));
            GlobalSettings read = GlobalSettings.Load(path);
            Assert.Null(read.MainWindow);
            Assert.Equal(400.0, read.FileListWidth);
        }

        [Fact]
        public void APlacementThatDoesNotRead_IsLeftOut_AndTheRestOfTheFileIsKept()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            string[] broken =
            {
                "{ \"left\": 10, \"top\": 10, \"width\": 0, \"height\": 600, \"maximized\": false, \"dpiScale\": 1 }",
                "{ \"left\": 10, \"top\": 10, \"width\": 800, \"height\": 600, \"maximized\": false }",
                "{ \"left\": 10.5, \"top\": 10, \"width\": 800, \"height\": 600, \"maximized\": false, \"dpiScale\": 1 }",
                "{ \"left\": 10, \"top\": 10, \"width\": 800, \"height\": 600, \"maximized\": \"yes\", \"dpiScale\": 1 }",
                "{ \"left\": 10, \"top\": 10, \"width\": 800, \"height\": 600, \"maximized\": false, \"dpiScale\": -1 }",
            };

            foreach (string group in broken)
            {
                File.WriteAllText(path, "{ \"panels\": { \"fileListWidth\": 400 }, \"mainWindow\": " + group + " }");

                GlobalSettings read = GlobalSettings.Load(path);

                Assert.Null(read.MainWindow);
                Assert.Equal(400.0, read.FileListWidth);
            }
        }

        [Fact]
        public void ThePlacementSurvivesAClone_AndAnApplyOfTheSettingsInUse()
        {
            var settings = new GlobalSettings { MainWindow = new CadWindowPlacement(10, 20, 1500, 900, false, 1.0) };

            GlobalSettings copy = settings.Clone();

            Assert.Same(settings.MainWindow, copy.MainWindow);
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(copy);
            Assert.Equal(1500, model.Settings.MainWindow.Width);
        }

        [Fact]
        public void APlacementWithNoSize_IsRefused()
        {
            Assert.Throws<ArgumentException>(() => new CadWindowPlacement(0, 0, 0, 600, false, 1.0));
            Assert.Throws<ArgumentException>(() => new CadWindowPlacement(0, 0, 800, -1, false, 1.0));
            Assert.Throws<ArgumentException>(() => new CadWindowPlacement(0, 0, 800, 600, false, 0.0));
            Assert.Throws<ArgumentException>(() => new CadWindowPlacement(0, 0, 800, 600, false, double.NaN));
        }

        // ---- The fit to the monitors

        [Fact]
        public void ARectangleOnAMonitor_IsKeptAsItWas()
        {
            Fit(new CadWindowPlacement(100, 80, 1400, 900, false, 1.0), out CadFittedWindow fitted, Main);

            Assert.Equal(100, fitted.Left);
            Assert.Equal(80, fitted.Top);
            Assert.Equal(1400, fitted.Width);
            Assert.Equal(900, fitted.Height);
            Assert.False(fitted.IsMaximized);
        }

        [Fact]
        public void AWindowClosedMaximised_OpensMaximisedWithItsRestoredRectangleKept()
        {
            Fit(new CadWindowPlacement(100, 80, 1400, 900, true, 1.0), out CadFittedWindow fitted, Main);

            Assert.True(fitted.IsMaximized);
            Assert.Equal(100, fitted.Left);
            Assert.Equal(1400, fitted.Width);
        }

        [Fact]
        public void ARectangleOnAMonitorThatIsGone_ComesBackCentredOnTheMainWorkArea()
        {
            // Closed on a second monitor at 3 000 px, which is not there now.
            Fit(new CadWindowPlacement(3000, 50, 1400, 900, false, 1.0), out CadFittedWindow fitted, Main);

            Assert.Equal(260, fitted.Left);
            Assert.Equal(70, fitted.Top);
            Assert.Equal(1400, fitted.Width);
            Assert.Equal(900, fitted.Height);
        }

        [Fact]
        public void ARectangleOffEveryMonitorToTheLeftAndAbove_ComesBackOnTheMainOne_WhichIsTheOneMarkedMain()
        {
            Fit(new CadWindowPlacement(-5000, -3000, 1000, 700, false, 1.0), out CadFittedWindow fitted, Right, Main);

            Assert.Equal(460, fitted.Left);
            Assert.Equal(170, fitted.Top);
        }

        [Fact]
        public void AWindowMaximisedOnAMonitorThatIsGone_OpensMaximisedOnTheMainOne()
        {
            Fit(new CadWindowPlacement(3000, 50, 1400, 900, true, 1.0), out CadFittedWindow fitted, Main);

            Assert.True(fitted.IsMaximized);
            Assert.Equal(260, fitted.Left);
        }

        [Fact]
        public void ARectangleHalfOffTheScreen_IsPushedInsideTheWorkArea()
        {
            Fit(new CadWindowPlacement(1700, -60, 1400, 900, false, 1.0), out CadFittedWindow fitted, Main);

            Assert.Equal(520, fitted.Left);
            Assert.Equal(0, fitted.Top);
            Assert.Equal(1400, fitted.Width);
        }

        [Fact]
        public void ARectangleBiggerThanTheWorkArea_IsCutToIt()
        {
            Fit(new CadWindowPlacement(-40, -40, 2500, 1300, false, 1.0), out CadFittedWindow fitted, Main);

            Assert.Equal(0, fitted.Left);
            Assert.Equal(0, fitted.Top);
            Assert.Equal(1920, fitted.Width);
            Assert.Equal(1040, fitted.Height);
        }

        [Fact]
        public void ARectangleWithOnlyASliverOnAMonitor_IsTakenAsOffTheScreen()
        {
            // 40 px of the window show at the right edge: its title bar could not be grabbed.
            Fit(new CadWindowPlacement(1880, 100, 1400, 900, false, 1.0), out CadFittedWindow fitted, Main);

            Assert.Equal(260, fitted.Left);
            Assert.Equal(70, fitted.Top);
        }

        [Fact]
        public void AWindowOnASecondMonitor_StaysThere_AlsoOneToTheLeftOfTheMainOne()
        {
            Fit(new CadWindowPlacement(2000, 50, 1100, 900, false, 1.0), out CadFittedWindow onRight, Main, Right);
            Fit(new CadWindowPlacement(-1200, 50, 1100, 900, false, 1.0), out CadFittedWindow onLeft, Left, Main);

            Assert.Equal(2000, onRight.Left);
            Assert.Equal(50, onRight.Top);
            Assert.Equal(-1200, onLeft.Left);
            Assert.Equal(50, onLeft.Top);
        }

        [Fact]
        public void AWindowAcrossTwoMonitors_GoesToTheOneItCoversMore_AndIsPushedInsideIt()
        {
            // 420 px of it on the main monitor, 580 on the right one.
            Fit(new CadWindowPlacement(1500, 100, 1000, 800, false, 1.0), out CadFittedWindow fitted, Main, Right);

            Assert.Equal(1920, fitted.Left);
            Assert.Equal(100, fitted.Top);
            Assert.Equal(1000, fitted.Width);
        }

        [Fact]
        public void AWindowCoveringTwoMonitorsEqually_GoesToTheMainOne_WhateverTheOrderOfTheList()
        {
            var saved = new CadWindowPlacement(1520, 100, 800, 600, false, 1.0);
            var even = new CadScreenArea(1920, 0, 1920, 1040, false);

            Fit(saved, out CadFittedWindow first, even, Main);
            Fit(saved, out CadFittedWindow second, Main, even);

            Assert.Equal(first, second);
            // Raised to the least width, 960, and pushed inside the main work area: 1 920 less 960.
            Assert.Equal(960, first.Left);
        }

        [Fact]
        public void AChangedScale_KeepsTheSizeInDeviceIndependentUnits_CutToTheWorkArea()
        {
            var big = new CadScreenArea(0, 0, 3840, 2120, true);
            var saved = new CadWindowPlacement(100, 100, 1400, 900, false, 1.0);

            Assert.True(CadWindowFit.TryFit(saved, new[] { big }, 1.5, 960, 600, out CadFittedWindow scaled));
            Fit(saved, 1.5, out CadFittedWindow cut, Main);

            Assert.Equal(2100, scaled.Width);
            Assert.Equal(1350, scaled.Height);
            Assert.Equal(1920, cut.Width);
            Assert.Equal(1040, cut.Height);
        }

        [Fact]
        public void ASmallRectangle_IsRaisedToTheWindowsLeastSize()
        {
            Fit(new CadWindowPlacement(100, 100, 300, 200, false, 1.0), out CadFittedWindow fitted, Main);

            Assert.Equal(960, fitted.Width);
            Assert.Equal(600, fitted.Height);
        }

        [Fact]
        public void WithNoMonitorListed_NothingIsFitted_AndTheWindowKeepsItsOwnPlace()
        {
            var saved = new CadWindowPlacement(100, 100, 1400, 900, false, 1.0);

            Assert.False(CadWindowFit.TryFit(saved, Array.Empty<CadScreenArea>(), 1.0, 960, 600, out _));
        }

        [Fact]
        public void WithNoMonitorMarkedMain_TheFirstByPositionIsTaken()
        {
            var a = new CadScreenArea(1920, 0, 1280, 1024, false);
            var b = new CadScreenArea(0, 0, 1920, 1040, false);

            Fit(new CadWindowPlacement(9000, 0, 1000, 700, false, 1.0), out CadFittedWindow fitted, a, b);

            Assert.Equal(460, fitted.Left);
        }

        [Fact]
        public void AFittedRectangle_IsSetOnTheWindowInDeviceIndependentUnits_AndTheWindowIsNotCentred()
        {
            OnSta(() =>
            {
                var window = new Window { MinWidth = 960, MinHeight = 600 };

                try
                {
                    double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;

                    CadWindowPlacer.Apply(window, new CadFittedWindow(120, 90, 1400, 900, false), scale);

                    Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                    Assert.Equal(120.0 / scale, window.Left, 6);
                    Assert.Equal(90.0 / scale, window.Top, 6);
                    Assert.Equal(1400.0 / scale, window.Width, 6);
                    Assert.Equal(900.0 / scale, window.Height, 6);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void AWindowRestoredMaximised_IsMaximisedKeepingItsRectangle_AndAFittedNormalOneIsNeverMinimised()
        {
            OnSta(() =>
            {
                var window = new Window
                {
                    MinWidth = 960,
                    MinHeight = 600,
                    WindowState = WindowState.Minimized,
                };

                try
                {
                    double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;

                    CadWindowPlacer.Apply(window, new CadFittedWindow(120, 90, 1400, 900, true), scale);

                    Assert.Equal(WindowState.Maximized, window.WindowState);
                    Assert.Equal(1400.0 / scale, window.Width, 6);

                    CadWindowPlacer.Apply(window, new CadFittedWindow(120, 90, 1400, 900, false), scale);
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void AWindowNotShownYet_HasNoRectangleToNote()
        {
            OnSta(() =>
            {
                var window = new Window();

                try
                {
                    Assert.Null(CadWindowPlacer.Capture(window));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void AClosingThatIsCancelled_NotesAndWritesNothing_AndOneThatIsNotKeepsThePlacementInTheSettingsFile()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var model = new MainViewModel { SettingsPath = path };
            var placement = new CadWindowPlacement(120, 90, 1400, 900, true, 1.0);
            int asked = 0;
            Func<CadWindowPlacement> capture = () =>
            {
                asked++;
                return placement;
            };

            CadWindowPlacer.OnClosing(model, new CancelEventArgs { Cancel = true }, capture);

            Assert.Equal(0, asked);
            Assert.Null(model.Settings.MainWindow);
            Assert.False(File.Exists(path));

            CadWindowPlacer.OnClosing(model, new CancelEventArgs(), capture);

            Assert.Equal(1, asked);
            Assert.Same(placement, model.Settings.MainWindow);
            CadWindowPlacement read = GlobalSettings.Load(path).MainWindow;
            Assert.NotNull(read);
            Assert.Equal(120, read.Left);
            Assert.Equal(1400, read.Width);
            Assert.True(read.IsMaximized);

            // A window with no rectangle yet (nothing to note) leaves the file as it was.
            CadWindowPlacer.OnClosing(model, new CancelEventArgs(), () => null);
            Assert.Same(placement, model.Settings.MainWindow);
        }

        [Fact]
        public void AClosing_ChangesOnlyTheWindowPlacement_SoWhatAnotherRunningCopySavedSurvives()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings { Grid = false }.Save(path);
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));

            // A second copy of the app, started after the first, saves a setting while the first keeps running.
            GlobalSettings other = GlobalSettings.Load(path);
            other.Grid = true;
            other.Save(path);

            var placement = new CadWindowPlacement(120, 90, 1400, 900, true, 1.0);
            CadWindowPlacer.OnClosing(model, new CancelEventArgs(), () => placement);

            GlobalSettings read = GlobalSettings.Load(path);
            Assert.True(read.Grid);
            Assert.NotNull(read.MainWindow);
            Assert.Equal(1400, read.MainWindow.Width);
            Assert.True(read.MainWindow.IsMaximized);
            Assert.Same(placement, model.Settings.MainWindow);
        }

        [Fact]
        public void AClosing_WithASettingsFileThatDoesNotParse_WritesTheSettingsInUse_NotTheDefaults()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings { Grid = true }.Save(path);
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));
            Assert.True(model.Settings.Grid);

            // Another program cut the file off, or a hand edit left it broken.
            File.WriteAllText(path, "{\"appearance\": {");

            var placement = new CadWindowPlacement(120, 90, 1400, 900, false, 1.0);
            CadWindowPlacer.OnClosing(model, new CancelEventArgs(), () => placement);

            GlobalSettings read = GlobalSettings.Load(path);
            Assert.True(read.Grid);
            Assert.NotNull(read.MainWindow);
            Assert.Equal(1400, read.MainWindow.Width);
        }

        [Fact]
        public void AClosing_AfterASettingsSaveFailedDuringTheSession_WritesTheWholeSettingsInUse()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings().Save(path);
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));

            // The file is held open without sharing, so the save of a change fails and is only logged.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                model.ChangeSettings(s => s.Grid = true, "a test change");
            }

            Assert.False(GlobalSettings.Load(path).Grid);

            CadWindowPlacer.OnClosing(model, new CancelEventArgs(), () =>
                new CadWindowPlacement(1, 2, 300, 200, false, 1.0)
            );

            Assert.True(GlobalSettings.Load(path).Grid);
        }

        [Fact]
        public void TheAppWindowMadeMaximisedBeforeItIsShown_KeepsItsWorkspaceTheResizeBorderInAtLoaded()
        {
            OnSta(() =>
            {
                var window = new CadAppWindow(new MainViewModel(), "OpenCAD2D");

                try
                {
                    Assert.Equal(new Thickness(0), window.WorkspaceView.Margin);
                    window.WindowState = WindowState.Maximized;
                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    double border = CadAppWindow.ResizeBorder(VisualTreeHelper.GetDpi(window));
                    Assert.InRange(border, 4.0, 16.0);
                    Assert.Equal(new Thickness(border), window.WorkspaceView.Margin);

                    window.WindowState = WindowState.Normal;
                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Assert.Equal(new Thickness(0), window.WorkspaceView.Margin);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void TheAppWindowMade_TakesTheQuestionOfSecureLoad1BeforeTheHostLoadsThePluginsOfTheStart()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                Assert.Null(model.LoadSecurity.Ask);

                var window = new CadAppWindow(model, "OpenCAD2D");

                try
                {
                    Assert.NotNull(model.LoadSecurity.Ask);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void TheAppWindowsMaximiseButton_ShowsRestoreDownWhileMaximised_AlsoWhenMadeMaximisedBeforeItIsShown()
        {
            OnSta(() =>
            {
                var window = new CadAppWindow(new MainViewModel(), "OpenCAD2D");

                try
                {
                    string maximise = Geometry.Parse(CadAppWindow.MaximiseGlyph).ToString();
                    string restore = Geometry.Parse(CadAppWindow.RestoreGlyph).ToString();

                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Assert.Equal("Maximise", window.MaximiseButton.ToolTip);
                    Assert.Equal(maximise, window.MaximiseIcon.Data.ToString());

                    // The window the app puts back maximised is made so before it is shown, with no StateChanged.
                    window.WindowState = WindowState.Maximized;
                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Assert.Equal("Restore Down", window.MaximiseButton.ToolTip);
                    Assert.Equal(restore, window.MaximiseIcon.Data.ToString());

                    window.WindowState = WindowState.Normal;
                    window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                    Assert.Equal("Maximise", window.MaximiseButton.ToolTip);
                    Assert.Equal(maximise, window.MaximiseIcon.Data.ToString());
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void TheMonitorsListed_HaveWorkAreasWithASizeAndExactlyOneMain()
        {
            System.Collections.Generic.IReadOnlyList<CadScreenArea> areas = CadWindowPlacer.Monitors();

            Assert.NotEmpty(areas);
            Assert.All(areas, a => Assert.True(a.Width > 0 && a.Height > 0));
            Assert.Single(areas, a => a.IsPrimary);
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "The test did not finish in 60 s.");
            Assert.Null(failure);
        }

        private static void Fit(CadWindowPlacement saved, out CadFittedWindow fitted, params CadScreenArea[] areas) =>
            Fit(saved, 1.0, out fitted, areas);

        private static void Fit(
            CadWindowPlacement saved,
            double scale,
            out CadFittedWindow fitted,
            params CadScreenArea[] areas
        ) => Assert.True(CadWindowFit.TryFit(saved, areas, scale, 960, 600, out fitted));
    }
}
