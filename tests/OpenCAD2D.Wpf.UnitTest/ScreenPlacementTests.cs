using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Xml.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Where the windows of the app stand on a small or a scaled screen (the UI audit, UI-01 to UI-05): the main window at the first
    /// start, the palettes beside a maximised window or on a monitor left of the main one, the tall dialogs, the dialogs whose
    /// lists have no end, and a dialog that grows once it is shown. The placing is pure logic; no window is shown.
    /// </summary>
    public sealed class ScreenPlacementTests
    {
        private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        // ---- UI-01: the main window at the first start

        [Fact]
        public void AtTheFirstStartOn1080pAt150Percent_TheWindowOpensMaximisedAndItsRestoredRectangleLiesInTheWorkArea()
        {
            // 1 920 x 1 080 at 150 % has a work area of 1 920 x 1 040 pixels; the window is designed at 1 600 x 960 (2 400 x 1 440 px).
            var area = new CadScreenArea(0, 0, 1920, 1040, true);

            Assert.True(CadWindowFit.TryFirstRun(new[] { area }, 2400, 1440, 1440, 900, out CadFittedWindow fitted));

            Assert.True(fitted.IsMaximized);
            Assert.Equal(0, fitted.Left);
            Assert.Equal(0, fitted.Top);
            Assert.Equal(1920, fitted.Width);
            Assert.Equal(1040, fitted.Height);
        }

        [Fact]
        public void AtTheFirstStartOn1366By768At100Percent_TheRestoredRectangleIsCutToTheWorkArea()
        {
            var area = new CadScreenArea(0, 0, 1366, 728, true);

            Assert.True(CadWindowFit.TryFirstRun(new[] { area }, 1600, 960, 960, 600, out CadFittedWindow fitted));

            Assert.True(fitted.IsMaximized);
            Assert.True(fitted.Left >= area.Left && fitted.Top >= area.Top);
            Assert.True(fitted.Left + fitted.Width <= area.Right && fitted.Top + fitted.Height <= area.Bottom);
        }

        [Fact]
        public void AtTheFirstStartOnALargeScreen_TheRestoredRectangleKeepsItsDesignSizeAndIsCentred()
        {
            var area = new CadScreenArea(0, 0, 1920, 1040, true);

            Assert.True(CadWindowFit.TryFirstRun(new[] { area }, 1600, 960, 960, 600, out CadFittedWindow fitted));

            Assert.True(fitted.IsMaximized);
            Assert.Equal(new CadFittedWindow(160, 40, 1600, 960, true), fitted);
        }

        [Fact]
        public void AtTheFirstStart_TheMainMonitorIsTheOneUsed_AndAWorkAreaSmallerThanTheLeastSizeCutsIt()
        {
            var left = new CadScreenArea(-1280, 0, 1280, 1024, false);
            var main = new CadScreenArea(0, 0, 800, 500, true);
            var right = new CadScreenArea(800, 0, 1920, 1040, false);

            Assert.True(
                CadWindowFit.TryFirstRun(new[] { left, right, main }, 1600, 960, 960, 600, out CadFittedWindow fitted)
            );

            Assert.Equal(new CadFittedWindow(0, 0, 800, 500, true), fitted);
        }

        [Fact]
        public void AtTheFirstStartWithNoMonitorListed_NothingIsPlaced()
        {
            Assert.False(CadWindowFit.TryFirstRun(Array.Empty<CadScreenArea>(), 1600, 960, 960, 600, out _));
            Assert.False(CadWindowFit.TryFirstRun(null, 1600, 960, 960, 600, out _));
        }

        [Fact]
        public void TheFirstStartPlacesAWindowMaximisedInsideTheMainMonitor_AndARestoreWithNothingSavedStillPlacesNothing()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                IReadOnlyList<CadScreenArea> monitors = CadWindowPlacer.Monitors();

                if (monitors.Count == 0)
                {
                    return;
                }

                var untouched = new Window
                {
                    Width = 1600,
                    Height = 960,
                    MinWidth = 960,
                    MinHeight = 600,
                };
                Assert.False(CadWindowPlacer.Restore(untouched, null));
                Assert.True(double.IsNaN(untouched.Left));

                var window = new Window
                {
                    Width = 1600,
                    Height = 960,
                    MinWidth = 960,
                    MinHeight = 600,
                };
                Assert.True(CadWindowPlacer.FirstRun(window));

                CadScreenArea main = monitors.FirstOrDefault(m => m.IsPrimary);
                main = main.Width > 0 ? main : monitors[0];
                double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                Assert.Equal(WindowState.Maximized, window.WindowState);
                Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
                Assert.True(window.Left * scale >= main.Left - 1.0);
                Assert.True(window.Top * scale >= main.Top - 1.0);
                Assert.True((window.Left + window.Width) * scale <= main.Right + 1.0);
                Assert.True((window.Top + window.Height) * scale <= main.Bottom + 1.0);
            });
        }

        // ---- UI-02: palettes beside a maximised window or on another monitor

        [Fact]
        public void AToolPaletteBesideAWindowRestoredAt960ThenMaximised_StandsAtTheRightOfTheScreen_NotOffIt()
        {
            var workArea = new Rect(0, 0, 1920, 1040);
            var restored = new Rect(960, 0, 960, 1040);

            Rect place = CadPaletteFit.Place(
                new Size(340, 640),
                restored,
                WindowState.Maximized,
                workArea,
                true,
                24,
                96
            );

            Assert.Equal(new Rect(1556, 96, 340, 640), place);
            Assert.True(workArea.Contains(place));
        }

        [Fact]
        public void APaletteOnAMonitorLeftOfTheMainOne_KeepsItsNegativeLeft()
        {
            var workArea = new Rect(-1920, 0, 1920, 1040);

            Rect maximised = CadPaletteFit.Place(
                new Size(340, 640),
                new Rect(-1500, 100, 900, 800),
                WindowState.Maximized,
                workArea,
                true,
                24,
                96
            );
            Rect normal = CadPaletteFit.Place(
                new Size(340, 640),
                new Rect(-1800, 50, 1200, 900),
                WindowState.Normal,
                workArea,
                true,
                24,
                96
            );

            Assert.Equal(-364, maximised.Left, 6);
            Assert.Equal(-964, normal.Left, 6);
            Assert.True(workArea.Contains(maximised));
            Assert.True(workArea.Contains(normal));
        }

        [Fact]
        public void APaletteTallerThanTheWorkArea_IsCutToItAndPulledUp()
        {
            var workArea = new Rect(0, 0, 1093, 582);

            Rect place = CadPaletteFit.Place(
                new Size(340, 640),
                new Rect(100, 50, 1000, 500),
                WindowState.Normal,
                workArea,
                true,
                24,
                96
            );

            Assert.Equal(582, place.Height, 6);
            Assert.Equal(0, place.Top, 6);
            Assert.True(workArea.Contains(place));
        }

        [Fact]
        public void TheAuthoringPalettesAtTheLeftOfALowWindow_StayAboveTheBottomOfTheWorkArea()
        {
            var workArea = new Rect(0, 0, 1280, 693);

            Rect place = CadPaletteFit.Place(
                new Size(220, 420),
                new Rect(100, 100, 1000, 500),
                WindowState.Normal,
                workArea,
                false,
                40,
                200
            );

            Assert.Equal(140, place.Left, 6);
            Assert.Equal(273, place.Top, 6);
            Assert.True(workArea.Contains(place));
        }

        [Fact]
        public void APaletteOfAMinimisedOwnerThatGoesBackToNormal_UsesTheRectangleTheOwnerGoesBackTo()
        {
            var workArea = new Rect(0, 0, 1920, 1040);

            Rect place = CadPaletteFit.Place(
                new Size(340, 640),
                new Rect(200, 100, 1000, 800),
                WindowState.Minimized,
                workArea,
                true,
                24,
                96
            );

            Assert.Equal(836, place.Left, 6);
            Assert.Equal(196, place.Top, 6);
        }

        [Fact]
        public void AMinimisedOwnerThatGoesBackToMaximised_IsPlacedByAsAMaximisedOne()
        {
            var workArea = new Rect(0, 0, 1920, 1040);
            var restored = new Rect(200, 100, 1000, 800);

            WindowState state = CadPaletteFit.PlacedBy(WindowState.Minimized, true);
            Rect place = CadPaletteFit.Place(new Size(340, 640), restored, state, workArea, true, 24, 96);

            Assert.Equal(WindowState.Maximized, state);
            Assert.Equal(1556, place.Left, 6);
            Assert.Equal(WindowState.Minimized, CadPaletteFit.PlacedBy(WindowState.Minimized, false));
            Assert.Equal(WindowState.Normal, CadPaletteFit.PlacedBy(WindowState.Normal, true));
            Assert.Equal(WindowState.Maximized, CadPaletteFit.PlacedBy(WindowState.Maximized, false));
        }

        // An owner not shown has no monitor and no rectangle (its RestoreBounds is empty): the primary work area stands in for both.
        [Fact]
        public void APaletteBesideAnOwnerNotShown_FallsBackToThePrimaryWorkArea_AndStaysInsideIt()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var owner = new Window
                {
                    Left = 9000,
                    Top = -700,
                    Width = 900,
                    Height = 700,
                };
                var palette = new Window { Width = 340, Height = 640 };

                CadPaletteFit.PlaceBeside(palette, owner, true, 24, 96);

                Rect work = CadWindowPlacer.MonitorWorkArea(owner);
                Assert.True(palette.Left >= work.Left - 0.01);
                Assert.True(palette.Top >= work.Top - 0.01);
                Assert.True(palette.Left + palette.Width <= work.Right + 0.01);
                Assert.True(palette.Top + palette.Height <= work.Bottom + 0.01);
            });
        }

        [Theory]
        [InlineData("ToolPalettesWindow.xaml.cs")]
        [InlineData("ParametersPaletteWindow.xaml.cs")]
        [InlineData("AuthoringPaletteWindow.xaml.cs")]
        public void ThePalettesAreNotPlacedFromTheOwnersRestoredLeft(string fileName)
        {
            string code = File.ReadAllText(Path.Combine(DialogXaml.SourceFolder(), "Controls", fileName));

            Assert.Contains("CadPaletteFit.PlaceBeside(", code, StringComparison.Ordinal);
            Assert.DoesNotContain("owner.Left", code, StringComparison.Ordinal);
        }

        // ---- UI-03: the tall dialogs

        /// <summary>The windows a design height above 590 is allowed without the fit: the main window, and the preview that places itself.</summary>
        private static readonly string[] NotFitted = { "CadAppWindow.xaml", "PlotPreviewWindow.xaml" };

        [Fact]
        public void EveryDialogDesignedTallerThan590_FitsTheWorkArea()
        {
            var unfitted = new List<string>();

            foreach (string path in WindowFiles())
            {
                string file = Path.GetFileName(path);
                XElement root = XDocument.Load(path).Root;
                double height = Number(root, "Height");

                if (
                    Array.IndexOf(NotFitted, file) >= 0
                    || root.Attribute("SizeToContent") != null
                    || double.IsNaN(height)
                    || height <= 590.0
                )
                {
                    continue;
                }

                if (!IsFitted(root))
                {
                    unfitted.Add(file + " (" + height + ")");
                }
            }

            Assert.True(unfitted.Count == 0, "Not fitted to the work area: " + string.Join(", ", unfitted));
        }

        [Fact]
        public void NoDialogHasALeastHeightAbove560_SoEveryOneCanShrinkOnA1366By768Screen()
        {
            var tall = new List<string>();

            foreach (string path in WindowFiles())
            {
                string file = Path.GetFileName(path);
                double least = Number(XDocument.Load(path).Root, "MinHeight");

                if (file != "CadAppWindow.xaml" && !double.IsNaN(least) && least > 560.0)
                {
                    tall.Add(file + " (" + least + ")");
                }
            }

            Assert.True(tall.Count == 0, "Cannot shrink to 560: " + string.Join(", ", tall));
        }

        [Theory]
        [InlineData("TableStyleModifyWindow.xaml")]
        [InlineData("MLeaderStyleEditWindow.xaml")]
        [InlineData("GlobalSettingsWindow.xaml")]
        [InlineData("CommandAliasesWindow.xaml")]
        [InlineData("DataExtractionWindow.xaml")]
        [InlineData("ExcelDataLinkWindow.xaml")]
        [InlineData("LayerFilterPropertiesWindow.xaml")]
        [InlineData("PublishWindow.xaml")]
        [InlineData("HatchSettingsWindow.xaml")]
        [InlineData("BlockDefinitionWindow.xaml")]
        [InlineData("GroupManagerWindow.xaml")]
        [InlineData("NewViewWindow.xaml")]
        [InlineData("QuickSelectWindow.xaml")]
        [InlineData("SheetSetPublishOptionsWindow.xaml")]
        [InlineData("EditLayerStateWindow.xaml")]
        [InlineData("ViewManagerWindow.xaml")]
        [InlineData("AttachReferenceWindow.xaml")]
        public void TheTallDialogsHaveAPinnedTitleAndButtonsAndABodyThatScrolls_AsTheTenFirstOnesDo(string fileName)
        {
            XDocument doc = XDocument.Load(Path.Combine(DialogXaml.SourceFolder(), "Controls", fileName));

            Assert.True(IsFitted(doc.Root), fileName + " has no CadDialogFit.IsOn");
            Assert.Contains(doc.Descendants(), e =>
                e.Name.LocalName == "ScrollViewer" && (string)e.Attribute(Xaml + "Name") == "BodyScroll"
            );
            Assert.Contains(doc.Descendants(), e =>
                e.Attributes().Any(a => a.Name.LocalName == "CadDialogFit.MinBodyHeight")
            );
            Assert.Contains(doc.Descendants(), e =>
                e.Attributes().Any(a => a.Name.LocalName == "CadDialogFit.DividerFor")
            );
        }

        [Fact]
        public void AViewManagerGroupManagerAndNewViewDialog_KeepTheirButtonsInsideAWindowOf480AndScrollTheBody()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "plan.dxf"))
                    );

                    object shown = null;
                    model.ShowViewManager = d =>
                    {
                        shown = d;
                        return true;
                    };
                    model.Execute("VIEW");
                    var views = new ViewManagerWindow((ViewManagerViewModel)shown);
                    var newView = new NewViewWindow(new NewViewViewModel(((ViewManagerViewModel)shown).Request));
                    model.ShowGroupManager = d =>
                    {
                        shown = d;
                        return true;
                    };
                    model.Execute("CLASSICGROUP");
                    var groups = new GroupManagerWindow((GroupManagerViewModel)shown);

                    foreach (Window window in new Window[] { views, newView, groups })
                    {
                        var root = (FrameworkElement)window.Content;

                        try
                        {
                            ScrollViewer scroll = Descendants(root)
                                .OfType<ScrollViewer>()
                                .FirstOrDefault(s => s.Name == "BodyScroll");
                            Border footer = Descendants(root)
                                .OfType<Border>()
                                .First(b => b.Parent is DockPanel && DockPanel.GetDock(b) == Dock.Bottom);
                            Assert.NotNull(scroll);

                            Layout(root, window.Width, window.Height);
                            Assert.Equal(0.0, scroll.ScrollableHeight, 1);
                            Assert.Equal(Colors.Transparent, ((SolidColorBrush)footer.BorderBrush).Color);

                            Layout(root, window.Width, 480);
                            Assert.True(
                                scroll.ScrollableHeight > 0.0,
                                window.GetType().Name + " does not scroll at 480"
                            );
                            Point bottom = footer.TranslatePoint(new Point(0, footer.ActualHeight), root);
                            Assert.True(bottom.Y <= 480.5, window.GetType().Name + " footer ends at " + bottom.Y);
                            Assert.Equal(Color.FromRgb(0x3A, 0x41, 0x4C), ((SolidColorBrush)footer.BorderBrush).Color);
                        }
                        finally
                        {
                            window.Close();
                        }
                    }
                }
            });
        }

        [Theory]
        [InlineData("TableStyleModify")]
        [InlineData("MLeaderStyleEdit")]
        [InlineData("GlobalSettings")]
        [InlineData("CommandAliases")]
        [InlineData("DataExtraction")]
        [InlineData("ExcelDataLink")]
        [InlineData("LayerFilterProperties")]
        [InlineData("Publish")]
        [InlineData("HatchSettings")]
        [InlineData("BlockDefinition")]
        [InlineData("GroupManager")]
        [InlineData("NewView")]
        [InlineData("QuickSelect")]
        [InlineData("SheetSetPublishOptions")]
        [InlineData("EditLayerState")]
        [InlineData("ViewManager")]
        [InlineData("AttachReference")]
        public void EachWrappedDialog_DoesNotScrollAtItsDesignSize_AndScrollsAt480WithItsFooterInside(string name)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                Window window = WrappedDialog(name);

                try
                {
                    var root = (FrameworkElement)window.Content;
                    ScrollViewer scroll = Descendants(root).OfType<ScrollViewer>().First(s => s.Name == "BodyScroll");
                    Border footer = Descendants(root)
                        .OfType<Border>()
                        .First(b => b.Parent is DockPanel && DockPanel.GetDock(b) == Dock.Bottom);

                    Layout(root, window.Width, window.Height);
                    Assert.True(
                        scroll.ScrollableHeight <= 0.5,
                        name + " scrolls at its design size: " + scroll.ScrollableHeight
                    );

                    Layout(root, window.Width, 480);
                    Assert.True(scroll.ScrollableHeight > 0.5, name + " does not scroll at 480");
                    Point bottom = footer.TranslatePoint(new Point(0, footer.ActualHeight), root);
                    Assert.True(bottom.Y <= 480.5, name + " footer ends at " + bottom.Y);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        // Three of the dialogs are made over a real view model. The others are made over one never constructed, so that every binding
        // reads nothing: only their layout is looked at, which does not depend on what the bindings show.
        private static Window WrappedDialog(string name)
        {
            var model = new MainViewModel();
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "plan.dxf");
            model.OpenDocument(document);

            if (name == "MLeaderStyleEdit")
            {
                return new MLeaderStyleEditWindow(model.CreateMLeaderStyleManager().CreateModify());
            }

            if (name == "AttachReference")
            {
                return new AttachReferenceWindow(
                    new AttachReferenceViewModel(new CadAttachRequest(document, CadAttachKind.Xref))
                );
            }

            if (name == "Publish")
            {
                return new PublishWindow(new PublishViewModel(new CadPublishList(document)));
            }

            Type type = typeof(MainViewModel).Assembly.GetType("OpenCAD2D.Wpf." + name + "Window", true);
            Type modelType = type.GetConstructors()[0].GetParameters()[0].ParameterType;
            object bare = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(modelType);
            return (Window)Activator.CreateInstance(type, bare);
        }

        // ---- UI-04: dialogs whose lists have no end

        [Fact]
        public void TheSaveQuestionWithSixtyDrawings_StaysUnder600HighAndScrollsTheList()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var documents = new List<CadDocument>();

                for (int i = 0; i < 60; i++)
                {
                    documents.Add(CadDocument.From(CadTemplate.CreateMetric(), "plan-" + i + ".dxf"));
                }

                CadQuestionWindow question = CadQuestionWindow.ForSave(documents);
                FrameworkElement root = question.Body;

                try
                {
                    root.Measure(new Size(460, double.PositiveInfinity));
                    Assert.True(
                        root.DesiredSize.Height <= 600.0,
                        "The question is " + root.DesiredSize.Height + " high for 60 drawings"
                    );

                    Layout(root, 460, root.DesiredSize.Height);
                    ScrollViewer list = Descendants(root).OfType<ScrollViewer>().Single();
                    Assert.True(list.ScrollableHeight > 0.0);
                    Assert.True(question.YesButton.TranslatePoint(new Point(0, 0), root).Y < root.DesiredSize.Height);
                }
                finally
                {
                    question.Close();
                }
            });
        }

        [Fact]
        public void TheSaveQuestionWithTwoDrawings_IsAsHighAsItWas_AndDoesNotScroll()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadQuestionWindow question = CadQuestionWindow.ForSave(
                    new[]
                    {
                        CadDocument.From(CadTemplate.CreateMetric(), "plan-a.dxf"),
                        CadDocument.From(CadTemplate.CreateMetric(), "plan-b.dxf"),
                    }
                );
                FrameworkElement root = question.Body;

                try
                {
                    root.Measure(new Size(460, double.PositiveInfinity));
                    Layout(root, 460, root.DesiredSize.Height);
                    Assert.Equal(0.0, Descendants(root).OfType<ScrollViewer>().Single().ScrollableHeight, 1);
                    Assert.True(root.DesiredSize.Height < 250.0);
                }
                finally
                {
                    question.Close();
                }
            });
        }

        [Fact]
        public void TheXrefBindRefusalWithEightyUnloadedXrefs_StaysUnder600HighAndScrollsTheLines()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var lines = new List<string> { "Cannot bind unloaded xref(s).  Reload them first:" };

                for (int i = 0; i < 80; i++)
                {
                    lines.Add("Xref \"annex-" + i + "\" is unloaded.");
                }

                var window = new XrefBindRefusedWindow(
                    new XrefBindRefusedViewModel(lines, "Reload them, then bind again.")
                );
                FrameworkElement root = window.Body;
                object context = window.DataContext;
                window.Content = null;
                root.DataContext = context;

                try
                {
                    // The lines are made at the first passes of layout, so it is laid out a few times, with room for all of them.
                    Layout(root, 520, 3000);
                    Assert.True(
                        root.DesiredSize.Height <= 600.0,
                        "The refusal is " + root.DesiredSize.Height + " high for 80 lines"
                    );
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void APartOfADialogWithAReservedHeight_FollowsItsWindowsGreatestHeightLessThatHeight()
        {
            // An unshown window has no visual tree, so the binding is read, not run: it follows the window above the part, and
            // gives the window's greatest height less the reserve.
            TextWindowTextBoxTests.OnSta(() =>
            {
                var scroll = new ScrollViewer();

                CadDialogFit.SetReserveHeight(scroll, 100);

                Binding binding = BindingOperations.GetBinding(scroll, FrameworkElement.MaxHeightProperty);
                Assert.NotNull(binding);
                Assert.Equal("MaxHeight", binding.Path.Path);
                Assert.Equal(RelativeSourceMode.FindAncestor, binding.RelativeSource.Mode);
                Assert.Equal(typeof(Window), binding.RelativeSource.AncestorType);
                Assert.Equal(
                    482.0,
                    (double)binding.Converter.Convert(582.0, typeof(double), null, CultureInfo.InvariantCulture),
                    6
                );
                Assert.Equal(
                    double.PositiveInfinity,
                    (double)
                        binding.Converter.Convert(
                            double.PositiveInfinity,
                            typeof(double),
                            null,
                            CultureInfo.InvariantCulture
                        )
                );

                CadDialogFit.SetReserveHeight(scroll, 0);
                Assert.Null(BindingOperations.GetBinding(scroll, FrameworkElement.MaxHeightProperty));
            });
        }

        [Fact]
        public void TheCapForAScrollingPart_NeverFallsBelow80_AndIsNoneForAWindowWithNoGreatestHeight()
        {
            Assert.Equal(482, CadDialogFit.CapFor(582, 100), 6);
            Assert.Equal(80, CadDialogFit.CapFor(150, 100), 6);
            Assert.Equal(double.PositiveInfinity, CadDialogFit.CapFor(double.PositiveInfinity, 100));
            Assert.Equal(double.PositiveInfinity, CadDialogFit.CapFor(double.NaN, 100));
        }

        [Fact]
        public void ThePluginSettingsBodyScrollsInsideWhatTheWorkAreaLeaves()
        {
            XDocument doc = XDocument.Load(
                Path.Combine(DialogXaml.SourceFolder(), "Controls", "PluginSettingsWindow.xaml")
            );
            XElement scroll = doc.Descendants()
                .Single(e => e.Name.LocalName == "ScrollViewer" && (string)e.Attribute(Xaml + "Name") == "BodyScroll");

            Assert.True(IsFitted(doc.Root));
            Assert.Contains(scroll.Attributes(), a => a.Name.LocalName == "CadDialogFit.ReserveHeight");
            Assert.Contains(scroll.Descendants(), e => (string)e.Attribute(Xaml + "Name") == "SettingRows");
        }

        [Fact]
        public void ThePluginSettingsWindow_ReadsItsInternalReserveHeightFromItsXaml()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                // Over a view model never constructed: only the XAML is looked at.
                object bare = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                    typeof(PluginSettingsViewModel)
                );
                var window = new PluginSettingsWindow((PluginSettingsViewModel)bare);

                // Not closed: closing would dispose the view model that was never made.
                ScrollViewer scroll = Descendants((FrameworkElement)window.Content)
                    .OfType<ScrollViewer>()
                    .First(x => x.Name == "BodyScroll");

                Assert.Equal(100.0, CadDialogFit.GetReserveHeight(scroll));
                Assert.NotNull(BindingOperations.GetBinding(scroll, FrameworkElement.MaxHeightProperty));
            });
        }

        // ---- UI-05: a dialog that grows once it is shown

        [Fact]
        public void ADialogThatGrewAtTheBottomPastTheWorkArea_IsMovedUpByWhatItStandsOut_AndOneInsideStays()
        {
            var workArea = new Rect(0, 0, 1280, 693);

            Rect? grown = CadDialogFit.KeepInside(new Rect(390, 200, 500, 620), workArea);
            Rect? inside = CadDialogFit.KeepInside(new Rect(390, 40, 500, 600), workArea);

            Assert.NotNull(grown);
            Assert.Equal(73, grown.Value.Top, 6);
            Assert.Equal(390, grown.Value.Left, 6);
            Assert.Null(inside);
        }

        [Fact]
        public void ADialogOnASecondMonitorThatGrew_IsKeptInsideThatMonitor()
        {
            var workArea = new Rect(1920, 0, 1280, 688);

            Rect? grown = CadDialogFit.KeepInside(new Rect(3000, 300, 400, 500), workArea);

            Assert.NotNull(grown);
            Assert.Equal(2800, grown.Value.Left, 6);
            Assert.Equal(188, grown.Value.Top, 6);
        }

        [Fact]
        public void TheKeepInsideHook_ReadsTheWorkAreaOfTheWindowsOwnMonitor_AndMovesIt()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var second = new Rect(1920, 0, 1280, 688);
                var window = new Window { Left = 3000, Top = 300 };
                Window queried = null;

                CadDialogFit.KeepInside(window, new Size(400, 500), w =>
                {
                    queried = w;
                    return second;
                });

                Assert.Same(window, queried);
                Assert.Equal(2800, window.Left, 6);
                Assert.Equal(188, window.Top, 6);
            });
        }

        [Fact]
        public void OnlyAWindowThatSizesToItsContent_IsKeptInsideAsItChangesSize()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                Assert.False(CadDialogFit.GrowsByContent(new Window()));
                Assert.True(CadDialogFit.GrowsByContent(new Window { SizeToContent = SizeToContent.Height }));
                Assert.True(CadDialogFit.GrowsByContent(new Window { SizeToContent = SizeToContent.WidthAndHeight }));
            });

            foreach (string path in WindowFiles())
            {
                XElement root = XDocument.Load(path).Root;
                string name = Path.GetFileName(path);
                bool sizesToContent = root.Attribute("SizeToContent") != null;
                bool resizable =
                    (string)root.Attribute("ResizeMode") == "CanResize"
                    || (string)root.Attribute("ResizeMode") == "CanResizeWithGrip";

                // A palette or an editor the user resizes is never one that sizes to its content.
                Assert.False(sizesToContent && resizable, name + " sizes to its content and can be resized");
            }
        }

        [Theory]
        [InlineData("ToolPropertiesWindow.xaml")]
        [InlineData("PageSetupNameWindow.xaml")]
        [InlineData("PluginSettingsWindow.xaml")]
        [InlineData("XrefBindRefusedWindow.xaml")]
        [InlineData("CadQuestionWindow.xaml")]
        public void TheDialogsThatSizeToTheirContent_AreKeptInsideTheWorkArea(string fileName)
        {
            XDocument doc = XDocument.Load(Path.Combine(DialogXaml.SourceFolder(), "Controls", fileName));

            Assert.True(IsFitted(doc.Root), fileName + " has no CadDialogFit.IsOn");
        }

        private static IEnumerable<string> WindowFiles() =>
            Directory
                .GetFiles(Path.Combine(DialogXaml.SourceFolder(), "Controls"), "*Window.xaml")
                .OrderBy(f => f, StringComparer.Ordinal);

        private static bool IsFitted(XElement root) =>
            root.Attributes().Any(a => a.Name.LocalName == "CadDialogFit.IsOn" && a.Value == "True");

        private static double Number(XElement root, string name)
        {
            XAttribute attribute = root.Attribute(name);
            return
                attribute != null
                && double.TryParse(
                    attribute.Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double v
                )
                ? v
                : double.NaN;
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject d)
                {
                    yield return d;

                    foreach (DependencyObject inner in Descendants(d))
                    {
                        yield return inner;
                    }
                }
            }
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                element.Measure(new Size(width, height));
                element.Arrange(new Rect(0, 0, width, height));
                element.UpdateLayout();
            }
        }
    }
}
