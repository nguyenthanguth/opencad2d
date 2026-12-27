using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The start-up window: the steps the host reports, in order and with their places on the bar; the words it shows; the monitor
    /// it goes to; and its picture, drawn with no window shown.
    /// </summary>
    public sealed class StartUpWindowTests
    {
        /// <summary>Runs the steps of a start as <see cref="CadAppHost.Run"/> does, and gives what was reported as "text|percent".</summary>
        private static string[] Reported(Action<CadStartSteps> start)
        {
            var seen = new List<string>();
            start(new CadStartSteps(step => seen.Add(step.Text + "|" + step.Percent), "OpenCAD2D"));
            return seen.ToArray();
        }

        [Fact]
        public void AStartWithPythonADrawingAndRemote_ReportsEveryStep_InTheOrderTheHostDoesThem()
        {
            string[] seen = Reported(steps =>
            {
                steps.Starting();
                steps.Ribbon();
                steps.Settings();
                steps.Plugins();
                steps.Python();
                steps.Opening(@"D:\plans\room.dxf");
                steps.Remote();
                steps.Window();
                steps.Done();
            });

            Assert.Equal(
                new[]
                {
                    "Starting OpenCAD2D…|0",
                    "Building the ribbon and palettes…|5",
                    "Reading settings…|40",
                    "Loading plugins…|50",
                    "Preparing Python…|75",
                    "Opening room.dxf…|80",
                    "Starting Remote…|85",
                    "Opening the window…|95",
                    "|100",
                },
                seen
            );
        }

        [Fact]
        public void AStartThatSkipsPythonTheDrawingAndRemote_ShowsNoneOfThem_AndTheBarGoesOnToTheNextStep()
        {
            string[] seen = Reported(steps =>
            {
                steps.Starting();
                steps.Ribbon();
                steps.Settings();
                steps.Plugins();
                steps.Window();
                steps.Done();
            });

            Assert.Equal(
                new[]
                {
                    "Starting OpenCAD2D…|0",
                    "Building the ribbon and palettes…|5",
                    "Reading settings…|40",
                    "Loading plugins…|50",
                    "Opening the window…|95",
                    "|100",
                },
                seen
            );
        }

        [Fact]
        public void SeveralDrawingsOfTheCommandLine_EachNamedByItsFileNameAlone_AtTheSamePlaceOnTheBar()
        {
            string[] seen = Reported(steps =>
            {
                steps.Opening(@"D:\plans\a.dxf");
                steps.Opening(@"D:\plans\b.dwg");
            });

            Assert.Equal(new[] { "Opening a.dxf…|80", "Opening b.dwg…|80" }, seen);
        }

        [Fact]
        public void AStepThatWouldTakeTheBarBack_IsNotReported()
        {
            string[] seen = Reported(steps =>
            {
                steps.Plugins();
                steps.Ribbon();
                steps.Starting();
                steps.Remote();
                steps.Settings();
                steps.Window();
            });

            Assert.Equal(new[] { "Loading plugins…|50", "Starting Remote…|85", "Opening the window…|95" }, seen);
        }

        [Fact]
        public void AHostWithNoCallback_ReportsNothingAndDoesNotFail()
        {
            var steps = new CadStartSteps(null, "OpenCAD2D");
            steps.Opening("a|b.dxf");
            steps.Starting();
            steps.Window();
            steps.Done();
            Assert.Null(new CadAppHost("OpenCAD2D", "x").StartProgress);
        }

        [Fact]
        public void TheEndOfTheStart_IsTheOnlyStepThatClosesTheWindow()
        {
            var steps = new List<CadStartStep>();
            var reporter = new CadStartSteps(steps.Add, "OpenCAD2D");
            reporter.Starting();
            reporter.Window();
            reporter.Done();

            Assert.Equal(new[] { false, false, true }, steps.Select(s => s.IsDone).ToArray());
        }

        [Fact]
        public void TheFirstStep_IsNamedAfterTheHostsApp()
        {
            var seen = new List<string>();
            new CadStartSteps(step => seen.Add(step.Text + "|" + step.Percent), "Tekla Viewer").Starting();
            Assert.Equal(new[] { "Starting Tekla Viewer…|0" }, seen);
        }

        [Fact]
        public void TheEnd_IsReportedOnce_HoweverManyTimesTheStartAsksForIt()
        {
            string[] seen = Reported(steps =>
            {
                steps.Window();
                steps.Done();
                steps.Done();
            });

            Assert.Equal(new[] { "Opening the window…|95", "|100" }, seen);
        }

        [Fact]
        public void ADrawingWhosePathHoldsACharacterNet48CannotParse_IsNamedAnyway_AndNeverStopsTheStart()
        {
            // Path.GetFileName throws on a bar in the path on .NET Framework.
            string[] seen = Reported(steps =>
            {
                steps.Opening(@"D:\plans\a|b.dxf");
                steps.Opening(@"D:\x|y\room.dxf");
            });
            Assert.Equal(new[] { "Opening a|b.dxf…|80", "Opening room.dxf…|80" }, seen);

            // Nothing is made of the name where nothing is shown.
            var quiet = new CadStartSteps(null, "OpenCAD2D");
            quiet.Opening(@"D:\x|y\room.dxf");
        }

        [Fact]
        public void TheMainWindowPlacement_IsReadQuietly_WithNoCopyKeptOfAFileThatDoesNotRead()
        {
            using (var folder = new TestFolder())
            {
                var saved = new GlobalSettings { MainWindow = new CadWindowPlacement(100, 50, 1500, 900, true, 1.25) };
                string good = Path.Combine(folder.FullPath, "good.json");
                saved.Save(good);
                CadWindowPlacement read = GlobalSettings.PeekMainWindow(good);
                Assert.NotNull(read);
                Assert.Equal(
                    (100, 50, 1500, 900, true),
                    (read.Left, read.Top, read.Width, read.Height, read.IsMaximized)
                );
                Assert.Equal(1.25, read.DpiScale, 6);

                Assert.Null(GlobalSettings.PeekMainWindow(Path.Combine(folder.FullPath, "missing.json")));
                Assert.Null(GlobalSettings.PeekMainWindow(null));

                // A file cut short does not read: no placement, and no .bad copy, which is for Load alone to make.
                string broken = Path.Combine(folder.FullPath, "broken.json");
                File.WriteAllText(broken, "{ \"mainWindow\": { \"left\": 1");
                Assert.Null(GlobalSettings.PeekMainWindow(broken));
                Assert.Empty(Directory.GetFiles(folder.FullPath, "broken.json.bad*"));

                // A placement with a value missing is none either.
                string partial = Path.Combine(folder.FullPath, "partial.json");
                File.WriteAllText(partial, "{ \"mainWindow\": { \"left\": 1 } }");
                Assert.Null(GlobalSettings.PeekMainWindow(partial));
            }
        }

        [Fact]
        public void TheStartUpWindow_TakesAReportAfterTheEnd_AndIsDisposedTwice_WithNoFailure()
        {
            using (var folder = new TestFolder())
            {
                CadSplash splash = CadSplash.Start(Path.Combine(folder.FullPath, "none.json"), "OpenCAD2D", false);
                splash.Report(new CadStartStep("Loading plugins…", 50));
                splash.Report(new CadStartStep(string.Empty, 100));
                Assert.True(
                    splash.WaitForEnd(10000),
                    "The thread of the window did not end after the end of the start."
                );
                splash.Report(new CadStartStep("Opening the window…", 95));
                splash.Dispose();
                splash.Dispose();
                Assert.False(splash.IsRunning);
            }
        }

        [Fact]
        public void TheStartUpWindow_DisposedAtOnce_EndsItsThread_WhateverCameFirst()
        {
            using (var folder = new TestFolder())
            {
                CadSplash splash = CadSplash.Start(Path.Combine(folder.FullPath, "none.json"), "OpenCAD2D", false);
                splash.Dispose();
                Assert.False(splash.IsRunning);
            }
        }

        [Fact]
        public void TheHostsRun_ReportsEveryStepInOrder_AndTheEndAsAQuestionIsShown_ToItsOwnFilesAlone()
        {
            string settings = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "OpenCAD2D",
                "settings.json"
            );
            string crash = Path.Combine(Path.GetDirectoryName(settings), "crash.log");
            byte[] settingsBefore = File.Exists(settings) ? File.ReadAllBytes(settings) : null;
            byte[] crashBefore = File.Exists(crash) ? File.ReadAllBytes(crash) : null;
            string[] listingBefore = Listing(Path.GetDirectoryName(settings));

            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));

                // No drawing on the command line, and Remote off in the settings: those two steps are skipped.
                Assert.Equal(
                    new[]
                    {
                        "Starting OpenCAD2D…|0",
                        "Building the ribbon and palettes…|5",
                        "Reading settings…|40",
                        "Loading plugins…|50",
                        "Preparing Python…|75",
                        "Opening the window…|95",
                    },
                    RunHost(folder.FullPath, "plain", false, new string[0])
                );

                // With a drawing (its name only) and Remote on.
                Assert.Equal(
                    new[]
                    {
                        "Starting OpenCAD2D…|0",
                        "Building the ribbon and palettes…|5",
                        "Reading settings…|40",
                        "Loading plugins…|50",
                        "Preparing Python…|75",
                        "Opening room.dxf…|80",
                        "Starting Remote…|85",
                        "Opening the window…|95",
                    },
                    RunHost(folder.FullPath, "file", true, new[] { room })
                );

                // A question of the start (an untrusted plugin, the packages of a C# plugin) makes the thread modal: the end of the
                // start is reported then, as that of a question (?), so that the start-up window goes as the question is shown.
                Assert.Equal(
                    new[]
                    {
                        "Starting OpenCAD2D…|0",
                        "Building the ribbon and palettes…|5",
                        "Reading settings…|40",
                        "Loading plugins…|50",
                        "Preparing Python…|75",
                        "Opening the window…|95",
                        "|100?",
                    },
                    RunHost(folder.FullPath, "modal", false, new string[0])
                );
            }

            // The user's own files were not read or written: no settings, no copy of them, no crash log.
            Assert.Equal(settingsBefore, File.Exists(settings) ? File.ReadAllBytes(settings) : null);
            Assert.Equal(crashBefore, File.Exists(crash) ? File.ReadAllBytes(crash) : null);
            Assert.Equal(listingBefore, Listing(Path.GetDirectoryName(settings)));
        }

        /// <summary>The names in a folder with their sizes and times, as text; empty for a folder that is not there.</summary>
        private static string[] Listing(string folder) =>
            Directory.Exists(folder)
                ? Directory
                    .GetFileSystemEntries(folder)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => f + "|" + new FileInfo(f).LastWriteTimeUtc.Ticks)
                    .ToArray()
                : new string[0];

        /// <summary>
        /// Runs a host in a domain of its own, as the screenshot tests do, until its callback throws, with no window shown, and
        /// gives what it reported as "text|percent", the end of a question marked "?". The host keeps its settings and its crash log
        /// in a folder of this run's own (<paramref name="name"/> under <paramref name="folder"/>), the settings with Remote on or
        /// off as given. Without a modal run the callback stops the start at the step before the window and then makes the thread
        /// modal once more, which must report nothing; with <paramref name="name"/> "modal" the callback makes the thread modal at the
        /// step before the window (a stand-in for a question) and the start stops at the end that is reported on the spot.
        /// </summary>
        private static string[] RunHost(string folder, string name, bool remote, string[] args)
        {
            string own = Path.Combine(folder, name);
            Directory.CreateDirectory(own);
            new GlobalSettings { AllowRemoteConnections = remote }.Save(Path.Combine(own, "settings.json"));
            string steps = null;
            OnSta(() =>
            {
                AppDomain domain = AppDomain.CreateDomain(
                    "starting",
                    null,
                    new AppDomainSetup
                    {
                        ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
                        ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile,
                    }
                );

                try
                {
                    domain.SetData("folder", own);
                    domain.SetData("modal", name == "modal");
                    domain.SetData("args", args);
                    domain.DoCallBack(RunHostInThisDomain);
                    steps = (string)domain.GetData("steps");
                }
                finally
                {
                    AppDomain.Unload(domain);
                }
            });
            // The line of each plugin loading is left out: which plugins stand beside the app is the build's.
            return steps
                .Split('\n')
                .Where(l =>
                    l.Length > 0 && (!l.EndsWith("|50", StringComparison.Ordinal) || l == "Loading plugins…|50")
                )
                .ToArray();
        }

        private sealed class StopTheStart : Exception { }

        private static void RunHostInThisDomain()
        {
            AppDomain domain = AppDomain.CurrentDomain;
            string own = (string)domain.GetData("folder");
            bool modal = (bool)domain.GetData("modal");

            // The settings and the crash log are the run's own: nothing of the user's is read or written.
            MainViewModel.DefaultSettingsPath = Path.Combine(own, "settings.json");
            CadCrashLog.DefaultPath = Path.Combine(own, "crash.log");

            var seen = new List<string>();

            // A name of its own, so that no app that runs holds the launch channel the host claims.
            string name = "StartUpTest" + Guid.NewGuid().ToString("N");
            var host = new CadAppHost(name, own) { EnablePython = true };
            host.StartProgress = step =>
            {
                seen.Add(
                    step.Text.Replace(name, "OpenCAD2D") + "|" + step.Percent + (step.IsQuestion ? "?" : string.Empty)
                );

                if (step.IsDone)
                {
                    throw new StopTheStart();
                }

                if (modal && step.Percent == 95)
                {
                    // The end of the start comes through this call and throws; where it does not, the start stops here all the same.
                    System.Windows.Interop.ComponentDispatcher.PushModal();
                }

                if (step.Percent == 95)
                {
                    throw new StopTheStart();
                }
            };

            try
            {
                host.Run((string[])domain.GetData("args"));
            }
            catch (StopTheStart) { }

            // Run has ended: a thread made modal now is no question of the start and reports nothing.
            int reported = seen.Count;
            System.Windows.Interop.ComponentDispatcher.PushModal();
            System.Windows.Interop.ComponentDispatcher.PopModal();
            Assert.Equal(reported, seen.Count);

            domain.SetData("steps", string.Join("\n", seen));
        }

        [Fact]
        public void TheEndOfAQuestion_IsMarked_AndOtherEndsAreNot()
        {
            var steps = new List<CadStartStep>();
            var reporter = new CadStartSteps(steps.Add, "OpenCAD2D");
            reporter.Window();
            reporter.DoneForQuestion();
            reporter.Done();
            Assert.Equal(new[] { false, true }, steps.Select(x => x.IsQuestion).ToArray());

            steps.Clear();
            var plain = new CadStartSteps(steps.Add, "OpenCAD2D");
            plain.Done();
            plain.DoneForQuestion();
            Assert.Equal(new[] { false }, steps.Select(x => x.IsQuestion).ToArray());
        }

        [Fact]
        public void TheStartUpWindow_IsGoneWhenTheReportOfAQuestionReturns_AndOtherEndsOnlyAskItToGo()
        {
            using (var folder = new TestFolder())
            {
                string none = Path.Combine(folder.FullPath, "none.json");
                CadSplash asked = CadSplash.Start(none, "OpenCAD2D", false);
                asked.Report(new CadStartStep("Loading plugins…", 50));
                asked.Report(new CadStartStep(string.Empty, 100, true));
                Assert.True(asked.WaitForEnd(10000), "The window of a question's end did not end.");

                CadSplash drawn = CadSplash.Start(none, "OpenCAD2D", false);
                drawn.Report(new CadStartStep(string.Empty, 100));
                Assert.True(drawn.WaitForEnd(10000), "The window of the end of the start did not end.");
            }
        }

        [Fact]
        public void AStep_RefusesAPercentOffTheBar_AndNoText()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CadStartStep("x", -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CadStartStep("x", 101));
            Assert.Throws<ArgumentNullException>(() => new CadStartStep(null, 5));
        }

        [Fact]
        public void TheVersionLine_IsTheThreePartVersionOfTheAssembly_AndTheCopyrightLineItsCopyrightAndTheLicence()
        {
            Assembly app = Dynamic(new Version(2, 1, 1, 0), "Copyright © 2026 Nguyen Thang");
            Assert.Equal("Version 2.1.1", CadSplashText.VersionLine(app));
            Assert.Equal("Copyright © 2026 Nguyen Thang · MIT License", CadSplashText.CopyrightLine(app));
            Assert.Equal("MIT License", CadSplashText.CopyrightLine(Dynamic(new Version(1, 0, 0, 0), null)));
        }

        [Fact]
        public void TheBarsFill_IsTheStepsShareOfTheTrack()
        {
            Assert.Equal(0.0, CadSplashText.FillWidth(new CadStartStep("a", 0)), 6);
            Assert.Equal(29.9, CadSplashText.FillWidth(new CadStartStep("a", 5)), 6);
            Assert.Equal(299.0, CadSplashText.FillWidth(new CadStartStep("a", 50)), 6);
            Assert.Equal(568.1, CadSplashText.FillWidth(new CadStartStep("a", 95)), 6);
            Assert.Equal(598.0, CadSplashText.FillWidth(new CadStartStep("a", 100)), 6);
        }

        private static readonly CadScreenArea[] TwoMonitors =
        {
            new CadScreenArea(0, 0, 1920, 1040, true),
            new CadScreenArea(1920, 0, 2560, 1400, false),
        };

        [Fact]
        public void TheMonitor_IsTheOneTheSavedWindowStandsOn()
        {
            var onTheRight = new CadWindowPlacement(2100, 100, 1600, 900, false, 1.0);
            Assert.True(CadSplashPlacer.TryChooseArea(onTheRight, TwoMonitors, 1.0, out CadScreenArea area));
            Assert.Equal(1920, area.Left);

            var onTheLeft = new CadWindowPlacement(100, 100, 1600, 900, false, 1.0);
            Assert.True(CadSplashPlacer.TryChooseArea(onTheLeft, TwoMonitors, 1.0, out area));
            Assert.Equal(0, area.Left);
        }

        [Fact]
        public void TheMonitor_OfAWindowSavedMaximised_IsThatOfItsRestoredRectangle()
        {
            var maximised = new CadWindowPlacement(2000, 50, 1500, 800, true, 1.0);
            Assert.True(CadSplashPlacer.TryChooseArea(maximised, TwoMonitors, 1.0, out CadScreenArea area));
            Assert.Equal(1920, area.Left);
        }

        [Fact]
        public void TheMonitor_OfAWindowSavedWhereNoMonitorIsNow_IsTheMainOne_AsTheMainWindowsIs()
        {
            // The right monitor was unplugged: the window was saved at 2100 and the main monitor is the only one.
            var gone = new CadWindowPlacement(2100, 100, 1600, 900, false, 1.0);
            Assert.True(CadSplashPlacer.TryChooseArea(gone, new[] { TwoMonitors[0] }, 1.0, out CadScreenArea area));
            Assert.Equal(0, area.Left);

            // Far off every monitor, with the main one the second in the list.
            var far = new CadWindowPlacement(9000, 9000, 1600, 900, false, 1.0);
            CadScreenArea[] listed = { TwoMonitors[1], TwoMonitors[0] };
            Assert.True(CadSplashPlacer.TryChooseArea(far, listed, 1.0, out area));
            Assert.True(area.IsPrimary);
        }

        [Fact]
        public void TheMonitor_OfAMonitorLeftOfTheMainOne_HasANegativeLeftEdge()
        {
            CadScreenArea[] listed = { new CadScreenArea(-1920, 0, 1920, 1040, false), TwoMonitors[0] };
            var onTheLeft = new CadWindowPlacement(-1800, 80, 1600, 900, false, 1.0);
            Assert.True(CadSplashPlacer.TryChooseArea(onTheLeft, listed, 1.0, out CadScreenArea area));
            Assert.Equal(-1920, area.Left);
        }

        [Fact]
        public void WithNoSavedWindowOrNoMonitor_NoMonitorIsChosen_AndTheWindowIsCentredByWindowsAsTheMainOneIs()
        {
            Assert.False(CadSplashPlacer.TryChooseArea(null, TwoMonitors, 1.0, out _));
            var saved = new CadWindowPlacement(100, 100, 1600, 900, false, 1.0);
            Assert.False(CadSplashPlacer.TryChooseArea(saved, new CadScreenArea[0], 1.0, out _));
            Assert.False(CadSplashPlacer.TryChooseArea(saved, null, 1.0, out _));
        }

        [Fact]
        public void TheWindow_IsCentredInTheWorkArea_ToWholePixels_AndInDeviceIndependentUnits()
        {
            CadSplashPlacer.Centre(TwoMonitors[0], 1.0, 600.0, 340.0, out double left, out double top);
            Assert.Equal(660.0, left, 6);
            Assert.Equal(350.0, top, 6);

            // 150 per cent: the work area is 2880 by 1560 pixels at 2880 across; the window 900 by 510 pixels.
            var scaled = new CadScreenArea(2880, 0, 2880, 1560, false);
            CadSplashPlacer.Centre(scaled, 1.5, 600.0, 340.0, out left, out top);
            Assert.Equal((2880.0 + 990.0) / 1.5, left, 6);
            Assert.Equal(525.0 / 1.5, top, 6);

            // An area smaller than the window leaves it at the area's top left.
            CadSplashPlacer.Centre(new CadScreenArea(100, 50, 400, 300, true), 1.0, 600.0, 340.0, out left, out top);
            Assert.Equal(100.0, left, 6);
            Assert.Equal(50.0, top, 6);
        }

        [Fact]
        public void TheWindowDrawn_ShowsTheNameTheStepAndTheBarAtItsPlace_InTheColoursOfTheTheme()
        {
            using (var folder = new TestFolder())
            {
                string png = Path.Combine(folder.FullPath, "splash.png");
                BitmapSource picture = null;

                OnSta(() =>
                {
                    var window = new CadSplashWindow(
                        Dynamic(new Version(2, 1, 1, 0), "Copyright © 2026 Nguyen Thang"),
                        "OpenCAD2D"
                    );

                    try
                    {
                        window.Apply(new CadStartStep("Loading plugins…", 50));
                        picture = Draw(window.Body, png);
                    }
                    finally
                    {
                        window.Close();
                    }
                });

                Assert.Equal(600, picture.PixelWidth);
                Assert.Equal(340, picture.PixelHeight);
                Assert.True(File.Exists(png));

                // The background, the 1 pixel border, the bar's fill to half the track and its track beyond, the border under the bar.
                Assert.Equal(0xFF1E2228u, Pixel(picture, 300, 300));
                Assert.Equal(0xFF3A414Cu, Pixel(picture, 0, 100));
                Assert.Equal(0xFF3D9BFFu, Pixel(picture, 100, 338));
                Assert.Equal(0xFF3D9BFFu, Pixel(picture, 297, 338));
                Assert.Equal(0xFF2E343Du, Pixel(picture, 302, 338));
                Assert.Equal(0xFF2E343Du, Pixel(picture, 590, 336));
                Assert.Equal(0xFF3A414Cu, Pixel(picture, 300, 339));

                // The mark's white tile, 56 by 56 at 40 across and 48 down: a point of it between the corner and the ring of the O.
                Assert.Equal(0xFFFFFFFFu, Pixel(picture, 54, 58));
            }
        }

        /// <summary>An assembly made in memory with a version and, where one is given, a copyright.</summary>
        private static Assembly Dynamic(Version version, string copyright)
        {
            AssemblyBuilder builder = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("SplashTestApp" + Guid.NewGuid().ToString("N")) { Version = version },
                AssemblyBuilderAccess.Run
            );

            if (copyright != null)
            {
                ConstructorInfo constructor = typeof(AssemblyCopyrightAttribute).GetConstructor(
                    new[] { typeof(string) }
                );
                builder.SetCustomAttribute(new CustomAttributeBuilder(constructor, new object[] { copyright }));
            }

            return builder;
        }

        /// <summary>Lays a window's content out at 600 by 340 and draws it, with no window shown; written to a file as well.</summary>
        private static BitmapSource Draw(FrameworkElement body, string path)
        {
            body.Measure(new Size(600, 340));
            body.Arrange(new Rect(0, 0, 600, 340));
            body.UpdateLayout();
            var bitmap = new RenderTargetBitmap(600, 340, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(body);
            bitmap.Freeze();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream file = File.Create(path))
            {
                encoder.Save(file);
            }

            return bitmap;
        }

        /// <summary>The colour of a pixel as 0xAARRGGBB.</summary>
        private static uint Pixel(BitmapSource picture, int x, int y)
        {
            var bytes = new byte[4];
            picture.CopyPixels(new Int32Rect(x, y, 1, 1), bytes, 4, 0);
            return ((uint)bytes[3] << 24) | ((uint)bytes[2] << 16) | ((uint)bytes[1] << 8) | bytes[0];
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
