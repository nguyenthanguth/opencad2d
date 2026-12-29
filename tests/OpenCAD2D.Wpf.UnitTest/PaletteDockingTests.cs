using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Properties and the other palettes float or dock left or right, as AutoCAD 2021's: by their menu, by their title
    /// dragged or double-clicked, two at a side sharing its height. A palette's window is given a handle and never shown.
    /// </summary>
    public sealed class PaletteDockingTests
    {
        private sealed class Host : IDisposable
        {
            private readonly TestFolder _folder = new TestFolder();

            public Host(double height = 900.0, Action<GlobalSettings> settings = null)
            {
                string path = Path.Combine(_folder.FullPath, "settings.json");

                if (settings != null)
                {
                    var kept = new GlobalSettings();
                    settings(kept);
                    kept.Save(path);
                }

                Model = new MainViewModel { SettingsPath = path };
                Model.ApplySettings(GlobalSettings.Load(path));
                Model.OpenDocument(
                    CadDocument.From(TestFiles.Room(out _, out _), Path.Combine(_folder.FullPath, "plan.dxf"))
                );
                Workspace = new CadWorkspace
                {
                    ShowPaletteWindow = w => new WindowInteropHelper(w).EnsureHandle(),
                    DataContext = Model,
                };
                Height = height;
                Lay();
            }

            public MainViewModel Model { get; }

            public CadWorkspace Workspace { get; }

            public double Height { get; set; }

            public string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

            public double Width { get; set; } = 1400.0;

            private HwndSource _source;

            /// <summary>Puts the workspace in a window never shown, so that points on the screen can be had.</summary>
            public void Source()
            {
                _source = new HwndSource(
                    new HwndSourceParameters("palettes")
                    {
                        // A popup without WS_VISIBLE.
                        WindowStyle = unchecked((int)0x80000000),
                        Width = (int)Width,
                        Height = (int)Height,
                        PositionX = 0,
                        PositionY = 0,
                    }
                )
                {
                    RootVisual = Workspace,
                };
                Lay();
            }

            public void Lay()
            {
                Workspace.Measure(new Size(Width, Height));
                Workspace.Arrange(new Rect(0, 0, Width, Height));
                Workspace.UpdateLayout();
                Pump();
                Workspace.UpdateLayout();
            }

            public static void Pump() =>
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            public void Run(string command)
            {
                Model.Execute(command);
                Lay();
            }

            public string Where(string name) => Workspace.PaletteWhere(name);

            public void Dock(string name, string dock)
            {
                Workspace.DockPalette(name, dock);
                Lay();
            }

            public double HeightOf(string name) => Workspace.PaletteFrame(name).ActualHeight;

            public void Dispose()
            {
                ToolPalettesWindow.ClosePalette();
                DesignCenterWindow.ClosePalette();
                ExternalReferencesWindow.ClosePalette();
                SheetSetManagerWindow.ClosePalette();
                BlocksPaletteWindow.ClosePalette();
                QuickCalcWindow.ClosePalette();
                Model.CloseLayerManager();
                Workspace.DataContext = null;
                Workspace.DrawingCanvas.Dispose();
                _source?.Dispose();
                _folder.Dispose();
            }
        }

        private static void With(Action<Host> test, double height = 900.0, Action<GlobalSettings> settings = null) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new Host(height, settings))
                {
                    test(host);
                }
            });

        private static IEnumerable<T> Below<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Below<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        [Fact]
        public void NothingMoved_PropertiesIsDockedRightAsBefore_AndAnOpenedPaletteFloats()
        {
            With(host =>
            {
                Assert.Equal("Right", host.Where("Properties"));
                Assert.Null(host.Workspace.PropertiesWindow);
                Assert.Equal(312.0, host.Workspace.RightPalettes.ActualWidth);
                Assert.Equal(Visibility.Collapsed, host.Workspace.LeftPalettes.Visibility);
                Assert.Null(host.Where("ToolPalettes"));

                foreach (string command in new[] { "TOOLPALETTES", "ADCENTER", "EXTERNALREFERENCES", "BLOCKSPALETTE" })
                {
                    host.Run(command);
                }

                foreach (string name in new[] { "ToolPalettes", "DesignCenter", "ExternalReferences", "Blocks" })
                {
                    Assert.Equal("Float", host.Where(name));
                    Assert.True(host.Workspace.PaletteFrame(name).IsStrip);
                }
            });
        }

        [Fact]
        public void APaletteDockedUnderProperties_SharesTheHeight_AndFloatsAgainInItsOwnWindow()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                var window = (ToolPalettesWindow)Window.GetWindow(host.Workspace.PaletteFrame("ToolPalettes"));

                host.Dock("ToolPalettes", "Right");

                Assert.Equal("Right", host.Where("ToolPalettes"));
                Assert.Null(window.Content);
                Assert.Equal(
                    new[] { "Properties", "ToolPalettes" },
                    host.Workspace.RightPalettes.Frames.Select(f =>
                        f == host.Workspace.PaletteFrame("Properties") ? "Properties" : "ToolPalettes"
                    )
                );
                Assert.Equal(host.HeightOf("Properties"), host.HeightOf("ToolPalettes"), 0);
                Assert.False(host.Workspace.PaletteFrame("ToolPalettes").IsStrip);
                Assert.Same(window.Model, window.Body.DataContext);

                host.Dock("ToolPalettes", "Float");

                Assert.Equal("Float", host.Where("ToolPalettes"));
                Assert.Same(window, Window.GetWindow(window.Body));
                Assert.True(host.Model.IsToolPalettesShown);
            });
        }

        [Fact]
        public void DockingAndFloating_DoNotApplyTheSettingsAgain_WhichWouldDrawTheDrawingAnew()
        {
            With(host =>
            {
                int applied = 0;
                host.Model.SettingsApplied += (s, e) => applied++;
                host.Run("TOOLPALETTES");
                int drawing = host.Model.DrawingRevision;

                host.Dock("ToolPalettes", "Left");
                host.Dock("Properties", "Float");
                host.Dock("Properties", "Right");

                Assert.Equal(0, applied);
                Assert.Equal(drawing, host.Model.DrawingRevision);
            });
        }

        [Fact]
        public void TheWidthEdge_SizesTheColumn_PropertiesWidthOnItsSide_AndKeptApartOnTheOther()
        {
            With(host =>
            {
                host.Model.KeepPaletteWidth(onRight: true, 400.0);
                host.Model.KeepPaletteWidth(onRight: false, 250.0);

                Assert.Equal(400.0, host.Model.Settings.PropertiesWidth);
                Assert.Equal(250.0, host.Model.Settings.PaletteColumnWidth);
            });
        }

        [Fact]
        public void TheBarBetweenTwo_Drags_NeitherUnder120_AndTheSharesAreKept()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Dock("ToolPalettes", "Right");
                double both = host.HeightOf("Properties") + host.HeightOf("ToolPalettes");

                host.Workspace.DragPaletteBar("Right", 0, 10000.0);

                // Layout rounding takes a pixel here and there.
                Assert.InRange(host.HeightOf("ToolPalettes"), 119.0, 121.0);
                Assert.InRange(host.HeightOf("Properties"), both - 121.0, both - 119.0);

                host.Workspace.KeepPaletteShares("Right");
                double share = host.Model.Settings.PaletteState("ToolPalettes").Share;

                Assert.InRange(share * both / 2.0, 119.0, 121.0);
                host.Lay();
                Assert.InRange(host.HeightOf("ToolPalettes"), 119.0, 121.0);
            });
        }

        [Fact]
        public void OneMoreThanFitsAtASide_Floats()
        {
            With(
                host =>
                {
                    int fits = CadPaletteLayout.Capacity(host.Workspace.DockArea.ActualHeight);
                    Assert.Equal(2, fits);
                    host.Run("TOOLPALETTES");
                    host.Run("EXTERNALREFERENCES");

                    host.Dock("ToolPalettes", "Right");
                    host.Dock("ExternalReferences", "Right");

                    Assert.Equal("Right", host.Where("ToolPalettes"));
                    Assert.Equal("Float", host.Where("ExternalReferences"));
                    Assert.All(host.Workspace.RightPalettes.Frames, f => Assert.True(f.ActualHeight >= 120.0));
                },
                height: 520.0
            );
        }

        [Fact]
        public void AShorterWindow_FloatsTheLast_AndATallerOneDocksItAgain()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Dock("ToolPalettes", "Right");

                host.Height = 420.0;
                host.Lay();

                Assert.Equal("Right", host.Where("Properties"));
                Assert.Equal("Float", host.Where("ToolPalettes"));
                Assert.Equal("Right", host.Model.Settings.PaletteState("ToolPalettes").Dock);

                host.Height = 900.0;
                host.Lay();

                Assert.Equal("Right", host.Where("ToolPalettes"));
            });
        }

        [Fact]
        public void Properties_KeepsABoxHalfTypedAndItsScroll_AsItFloatsAndDocks()
        {
            With(
                host =>
                {
                    host.Model.Document.Selection.Set(
                        host.Model.Document.ModelSpace.Block.Select(e => e.Handle).Take(1).ToArray()
                    );
                    host.Model.RefreshHistory();
                    host.Lay();
                    CadPaletteFrame frame = host.Workspace.PaletteFrame("Properties");
                    TextBox box = Below<TextBox>(frame)
                        .First(b =>
                            !b.IsReadOnly
                            && b.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Value"
                        );
                    ScrollViewer scroll = Below<ScrollViewer>(frame).First(s => s.ScrollableHeight > 0);
                    var binding = box.GetBindingExpression(TextBox.TextProperty);
                    box.Text = "half";
                    scroll.ScrollToVerticalOffset(20.0);
                    host.Lay();

                    host.Dock("Properties", "Float");

                    Assert.Equal("Float", host.Where("Properties"));
                    Window window = host.Workspace.PropertiesWindow;
                    Assert.Same(frame, window.Content);
                    var size = new Size(334, 600);
                    frame.Measure(size);
                    frame.Arrange(new Rect(size));
                    frame.UpdateLayout();
                    Assert.Equal("half", box.Text);
                    Assert.Same(binding, box.GetBindingExpression(TextBox.TextProperty));

                    host.Dock("Properties", "Left");

                    Assert.Equal("Left", host.Where("Properties"));
                    Assert.Null(host.Workspace.PropertiesWindow);
                    Assert.Contains(box, Below<TextBox>(frame));
                    Assert.Equal("half", box.Text);
                    Assert.Same(binding, box.GetBindingExpression(TextBox.TextProperty));
                    Assert.True(host.Model.Settings.PropertiesOnLeft);
                },
                height: 400.0
            );
        }

        [Fact]
        public void FiftyFloatsAndDocks_LeaveNoWindowAlive()
        {
            With(host =>
            {
                var windows = new List<WeakReference>();

                for (int i = 0; i < 50; i++)
                {
                    Cycle(host, windows);
                }

                for (int i = 0; i < 5; i++)
                {
                    Host.Pump();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.Equal(50, windows.Count);
                Assert.Equal(0, windows.Count(w => w.IsAlive));
            });
        }

        private static void Cycle(Host host, List<WeakReference> windows)
        {
            host.Workspace.DockPalette("Properties", "Float");
            windows.Add(new WeakReference(host.Workspace.PropertiesWindow));
            host.Workspace.DockPalette("Properties", "Right");
        }

        [Fact]
        public void TheMenu_OffersDockingAndClose_AndMoveAndSizeWhileFloating()
        {
            With(host =>
            {
                Assert.Equal(
                    new[] { "Allow Docking", "Dock Left", "Dock Right", "Float", "Close" },
                    Headers(host, "Properties")
                );
                Assert.Equal(new[] { "Allow Docking", "Dock Left", "Float", "Close" }, Enabled(host, "Properties"));

                Click(host, "Properties", "Float");

                Assert.Equal(
                    new[] { "Move", "Size", "Allow Docking", "Dock Left", "Dock Right", "Float", "Close" },
                    Headers(host, "Properties")
                );

                Click(host, "Properties", "Allow Docking");

                Assert.False(host.Model.Settings.PaletteState("Properties").AllowDocking);
                Assert.Equal(new[] { "Move", "Size", "Allow Docking", "Close" }, Enabled(host, "Properties"));
                host.Dock("Properties", "Right");
                Assert.Equal("Float", host.Where("Properties"));

                Click(host, "Properties", "Close");

                Assert.False(host.Model.IsPropertiesPanelShown);
                Assert.Null(host.Workspace.PropertiesWindow);
            });

            string[] Headers(Host host, string name) =>
                host.Workspace.BuildPaletteMenu(name).Items.OfType<MenuItem>().Select(i => (string)i.Header).ToArray();

            string[] Enabled(Host host, string name) =>
                host
                    .Workspace.BuildPaletteMenu(name)
                    .Items.OfType<MenuItem>()
                    .Where(i => i.IsEnabled)
                    .Select(i => (string)i.Header)
                    .ToArray();

            void Click(Host host, string name, string header)
            {
                MenuItem item = host
                    .Workspace.BuildPaletteMenu(name)
                    .Items.OfType<MenuItem>()
                    .Single(i => (string)i.Header == header);
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                host.Lay();
            }
        }

        [Fact]
        public void ADraggedTitle_DocksWithin40OfAnEdge_NotWithCtrlHeld_AndFloatsElsewhere()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                double width = host.Workspace.DockArea.ActualWidth;

                host.Workspace.DragPalette("ToolPalettes", new Point(10, 100), ctrlHeld: false);
                Assert.Equal(Visibility.Visible, host.Workspace.DockHint.Visibility);
                Assert.Equal(HorizontalAlignment.Left, host.Workspace.DockHint.HorizontalAlignment);

                host.Workspace.DragPalette("ToolPalettes", new Point(10, 100), ctrlHeld: true);
                Assert.Equal(Visibility.Collapsed, host.Workspace.DockHint.Visibility);

                host.Workspace.DropPalette("ToolPalettes", new Point(10, 100), ctrlHeld: true, null);
                host.Lay();
                Assert.Equal("Float", host.Where("ToolPalettes"));

                host.Workspace.DropPalette("ToolPalettes", new Point(width - 40, 100), ctrlHeld: false, null);
                host.Lay();
                Assert.Equal("Right", host.Where("ToolPalettes"));

                host.Workspace.DropPalette("ToolPalettes", new Point(width / 2, 100), ctrlHeld: false, null);
                host.Lay();
                Assert.Equal("Float", host.Where("ToolPalettes"));
            });
        }

        [Fact]
        public void ADoubleClickOnTheTitle_ChangesBetweenFloatingAndTheSideItHadLast()
        {
            With(host =>
            {
                host.Workspace.TogglePaletteDock("Properties");
                host.Lay();
                Assert.Equal("Float", host.Where("Properties"));

                host.Workspace.TogglePaletteDock("Properties");
                host.Lay();
                Assert.Equal("Right", host.Where("Properties"));

                host.Dock("Properties", "Left");
                host.Workspace.TogglePaletteDock("Properties");
                host.Workspace.TogglePaletteDock("Properties");
                host.Lay();
                Assert.Equal("Left", host.Where("Properties"));
            });
        }

        [Fact]
        public void PropertiesCommandsAndCtrl1_ActOnItFloating()
        {
            With(host =>
            {
                host.Dock("Properties", "Float");

                host.Run("PROPERTIESCLOSE");
                Assert.Null(host.Where("Properties"));
                Assert.Null(host.Workspace.PropertiesWindow);

                host.Run("PROPERTIES");
                Assert.Equal("Float", host.Where("Properties"));

                Assert.True(host.Model.RunKey("Ctrl+1"));
                host.Lay();
                Assert.Null(host.Where("Properties"));
            });
        }

        [Fact]
        public void CleanScreen_HidesTheDockedPalettes_AndLeavesTheFloatingOnes()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Run("EXTERNALREFERENCES");
                host.Dock("ToolPalettes", "Left");
                host.Dock("Properties", "Float");

                host.Run("CLEANSCREENON");

                Assert.Equal("Float", host.Where("Properties"));
                Assert.Equal("Float", host.Where("ExternalReferences"));
                Assert.Null(host.Where("ToolPalettes"));
                Assert.Equal(Visibility.Collapsed, host.Workspace.LeftPalettes.Visibility);

                host.Run("CLEANSCREENOFF");

                Assert.Equal("Left", host.Where("ToolPalettes"));
                Assert.Equal("Float", host.Where("Properties"));
            });
        }

        [Fact]
        public void HidePalettes_HidesEveryPalette_FloatingOnesToo_AndShowPalettesBringsThemBack()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Run("EXTERNALREFERENCES");
                host.Run("ADCENTER");
                host.Dock("ToolPalettes", "Right");
                host.Dock("Properties", "Float");

                host.Run("HIDEPALETTES");

                Assert.All(new[] { "Properties", "ToolPalettes", "ExternalReferences", "DesignCenter" }, name =>
                    Assert.Null(host.Where(name))
                );

                host.Run("SHOWPALETTES");

                Assert.Equal("Float", host.Where("Properties"));
                Assert.Equal("Right", host.Where("ToolPalettes"));
                Assert.Equal("Float", host.Where("ExternalReferences"));
                Assert.Equal("Float", host.Where("DesignCenter"));
            });
        }

        [Fact]
        public void ShowPalettesOnTheCleanScreen_BringsBackTheFloatingOnes_AndCleanScreenOffTheDocked()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Run("EXTERNALREFERENCES");
                host.Dock("ToolPalettes", "Left");

                host.Run("CLEANSCREENON");
                host.Run("HIDEPALETTES");
                Assert.Null(host.Where("ExternalReferences"));

                host.Run("SHOWPALETTES");
                Assert.Equal("Float", host.Where("ExternalReferences"));
                Assert.Null(host.Where("ToolPalettes"));

                host.Run("CLEANSCREENOFF");
                Assert.Equal("Left", host.Where("ToolPalettes"));
            });
        }

        [Theory]
        [InlineData("Float")]
        [InlineData("Left")]
        public void HidePalettes_HidesTheLayerManager_AndShowPalettesBringsItBack(string dock)
        {
            With(
                host =>
                {
                    var shown = new List<Window>();
                    var closed = new List<Window>();
                    host.Workspace.ShowPaletteWindow = w =>
                    {
                        new WindowInteropHelper(w).EnsureHandle();
                        shown.Add(w);
                        w.Closed += (s, e) => closed.Add(w);
                    };
                    var docked = (UIElement)host.Workspace.FindName("LayerManagerDock");
                    host.Model.OpenLayerManager();
                    host.Lay();
                    int windows = dock == "Float" ? 1 : 0;
                    Assert.Equal(windows, shown.Count);

                    host.Run("HIDEPALETTES");

                    Assert.False(host.Model.IsLayerManagerFloating);
                    Assert.False(host.Model.IsLayerManagerDocked);
                    Assert.Equal(Visibility.Collapsed, docked.Visibility);
                    Assert.Equal(windows, closed.Count);

                    host.Run("SHOWPALETTES");

                    Assert.Equal(dock == "Float", host.Model.IsLayerManagerFloating);
                    Assert.Equal(dock == "Left", host.Model.IsLayerManagerDocked);
                    Assert.Equal(dock == "Left" ? Visibility.Visible : Visibility.Collapsed, docked.Visibility);
                    Assert.Equal(2 * windows, shown.Count);
                    Assert.Equal(windows, closed.Count);
                },
                settings: s => s.LayerManagerDock = dock
            );
        }

        [Fact]
        public void HidePalettes_HidesQuickCalc_AndShowPalettesBringsItBack()
        {
            With(host =>
            {
                QuickCalcWindow window = QuickCalcWindow.Open(null, host.Model, new QuickCalcViewModel(null, null), w =>
                    new WindowInteropHelper(w).EnsureHandle()
                );
                var shown = new List<Window>();
                host.Workspace.ShowPaletteWindow = shown.Add;

                host.Run("HIDEPALETTES");

                Assert.Equal(Visibility.Hidden, window.Visibility);
                Assert.Empty(shown);

                host.Run("SHOWPALETTES");

                Assert.Same(window, Assert.Single(shown));
            });
        }

        [Fact]
        public void ASecondHidePalettes_HidesWhatWasOpenedSince_AndShowPalettesBringsAllBack()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Run("PROPERTIESCLOSE");
                host.Run("HIDEPALETTES");
                host.Run("EXTERNALREFERENCES");
                host.Run("PROPERTIES");

                host.Run("HIDEPALETTES");

                Assert.All(new[] { "Properties", "ToolPalettes", "ExternalReferences" }, name =>
                    Assert.Null(host.Where(name))
                );

                host.Run("SHOWPALETTES");

                Assert.Equal("Right", host.Where("Properties"));
                Assert.Equal("Float", host.Where("ToolPalettes"));
                Assert.Equal("Float", host.Where("ExternalReferences"));
            });
        }

        [Fact]
        public void AFloatingPropertiesNeverPlaced_OpensAtItsOwnWidth_NotTheColumns()
        {
            With(
                host =>
                {
                    host.Dock("Properties", "Float");

                    Assert.Equal(334.0, host.Workspace.PropertiesWindow.Width);
                },
                settings: s => s.PropertiesWidth = 500.0
            );
        }

        [Fact]
        public void CleanScreen_CountsAPaletteFloatingForLackOfRoomAsDocked()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Dock("ToolPalettes", "Right");
                host.Height = 420.0;
                host.Lay();
                Assert.Equal("Float", host.Where("ToolPalettes"));

                host.Run("CLEANSCREENON");
                Assert.Null(host.Where("ToolPalettes"));

                host.Run("CLEANSCREENOFF");
                Assert.Equal("Float", host.Where("ToolPalettes"));
            });
        }

        [Fact]
        public void AValueHalfTypedInTheFloatingProperties_IsSetAsItsWindowLosesTheKeyboard()
        {
            With(host =>
            {
                DxfEntity line = host.Model.Document.ModelSpace.Block.First();
                host.Model.Document.Selection.Set(new[] { line.Handle });
                host.Model.RefreshHistory();
                host.Lay();

                // Found while docked: a window never shown lays nothing out.
                TextBox box = Below<TextBox>(host.Workspace.PaletteFrame("Properties"))
                    .First(b => b.DataContext is PropertyRowViewModel row && row.Label == "Linetype scale");
                host.Dock("Properties", "Float");
                Window window = host.Workspace.PropertiesWindow;
                box.Text = "7";
                FocusManager.SetFocusedElement(window, box);

                typeof(Window)
                    .GetMethod("OnDeactivated", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(window, new object[] { EventArgs.Empty });

                Assert.Equal(7.0, line.LinetypeScale);
            });
        }

        [Fact]
        public void ADockedPaletteAskedForAgain_StaysAsItIs()
        {
            With(
                host =>
                {
                    foreach (
                        string command in new[]
                        {
                            "TOOLPALETTES",
                            "ADCENTER",
                            "EXTERNALREFERENCES",
                            "SHEETSET",
                            "BLOCKSPALETTE",
                        }
                    )
                    {
                        host.Run(command);
                        host.Run(command);
                    }

                    // A command may not ask twice: asked directly, an exception comes out here.
                    host.Model.ShowDesignCenter(new DesignCenterViewModel(host.Model));
                    host.Model.ShowExternalReferences(new ExternalReferencesViewModel(host.Model));
                    host.Model.ShowSheetSetManager(host.Model.SheetSetManager);
                    host.Model.ShowToolPalettes(new ToolPalettesViewModel(host.Model));
                    host.Model.ShowBlocksPalette(
                        (BlocksPaletteViewModel)
                            ((FrameworkElement)host.Workspace.PaletteFrame("Blocks").Body).DataContext
                    );

                    Assert.All(GlobalSettings.PaletteNames, name => Assert.NotNull(host.Where(name)));
                    Assert.Equal(5, host.Workspace.LeftPalettes.Frames.Count);
                },
                settings: s =>
                {
                    for (int i = 1; i < GlobalSettings.PaletteNames.Count; i++)
                    {
                        s.KeepPaletteState(
                            GlobalSettings.PaletteNames[i],
                            new CadPaletteState("Left", "Left", i, 1.0, true)
                        );
                    }
                }
            );
        }

        [Fact]
        public void TheHostWindowClosing_MakesNoNewPropertiesWindow()
        {
            With(host =>
            {
                host.Dock("Properties", "Float");
                host.Run("TOOLPALETTES");

                host.Workspace.OnHostWindowClosing(new CancelEventArgs());
                ToolPalettesWindow.ClosePalette();
                host.Lay();

                Assert.Null(host.Workspace.PropertiesWindow);

                // Put in a window again, the workspace arranges its palettes again.
                host.Workspace.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal("Float", host.Where("Properties"));
            });
        }

        [Theory]
        [InlineData(1300.0, 1300.0 - 334.0 + 11.0)]
        [InlineData(100.0, 100.0 - 11.0)]
        public void APaletteFloatedByAShortDrag_HasItsStripUnderThePointer(double x, double left)
        {
            With(host =>
            {
                host.Source();
                double width = host.Workspace.DockArea.ActualWidth;

                host.Workspace.DropPalette("Properties", new Point(width - 100, 60), false, new Point(x, 230));

                Window window = host.Workspace.PropertiesWindow;
                Assert.Equal(334.0, window.Width);
                Assert.Equal(left, window.Left, 0);
                Assert.Equal(170.0, window.Top, 0);
                Assert.Equal(x > 700 ? "Right" : "Left", host.Workspace.PaletteFrame("Properties").StripSide);
            });
        }

        [Fact]
        public void APaletteLeavingItsColumn_DoesNotTakeTheKeyboardWithIt()
        {
            With(host =>
            {
                CadPaletteFrame frame = host.Workspace.PaletteFrame("Properties");
                Assert.All(Below<Button>(frame.TitleArea), b => Assert.False(b.Focusable));
                FieldInfo queued = typeof(CadWorkspace).GetField(
                    "_canvasFocusQueued",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.False((bool)queued.GetValue(host.Workspace));

                host.Workspace.DockPalette("Properties", "Float");

                Assert.True((bool)queued.GetValue(host.Workspace));
            });
        }

        [Theory]
        [InlineData(1400.0, "Right", 500.0)]
        [InlineData(1400.0, "Left", 500.0)]
        [InlineData(1100.0, "Right", 412.0)]
        public void DockingDesignCenter_RaisesItsColumnTo500_TheCanvasKeeping400(
            double width,
            string side,
            double column
        )
        {
            With(host =>
            {
                host.Width = width;
                // The DRAWINGS list of 288 is what leaves a window 1 100 wide 412 for the column.
                host.Model.IsFileListShown = true;
                host.Model.IsPropertiesPanelShown = false;
                host.Run("ADCENTER");

                host.Dock("DesignCenter", side);

                CadPaletteColumn at = side == "Left" ? host.Workspace.LeftPalettes : host.Workspace.RightPalettes;
                Assert.Equal(column, at.ActualWidth, 0);
                Assert.Equal(
                    column,
                    side == "Left" ? host.Model.Settings.PaletteColumnWidth : host.Model.Settings.PropertiesWidth,
                    0
                );
            });
        }

        [Fact]
        public void ATitleIsNotMadeAgain_AsThePalettesAreArranged()
        {
            With(host =>
            {
                UIElement row = host.Workspace.PaletteFrame("Properties").TitleArea.Child;

                host.Height = 700.0;
                host.Lay();
                host.Run("TOOLPALETTES");
                host.Dock("ToolPalettes", "Right");

                Assert.Same(row, host.Workspace.PaletteFrame("Properties").TitleArea.Child);
            });
        }

        [Fact]
        public void ABarLetGo_SavesTheSettingsOnce()
        {
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Dock("ToolPalettes", "Right");
                host.Workspace.DragPaletteBar("Right", 0, 50.0);
                int saved = 0;
                host.Model.SettingsChanged += (s, e) => saved++;

                host.Workspace.KeepPaletteShares("Right");

                Assert.Equal(1, saved);
                Assert.True(host.Model.Settings.PaletteState("Properties").Share > 1.0);
                Assert.True(host.Model.Settings.PaletteState("ToolPalettes").Share < 1.0);
            });
        }

        [Fact]
        public void TheSheetSetManager_Docks_ClosesAndComesBackDocked()
        {
            With(host =>
            {
                host.Run("SHEETSET");
                Assert.Equal("Float", host.Where("SheetSetManager"));

                host.Dock("SheetSetManager", "Left");
                Assert.Equal("Left", host.Where("SheetSetManager"));

                host.Run("SHEETSETHIDE");
                Assert.Null(host.Where("SheetSetManager"));
                Assert.Equal(Visibility.Collapsed, host.Workspace.LeftPalettes.Visibility);

                host.Run("SHEETSET");
                Assert.Equal("Left", host.Where("SheetSetManager"));
            });
        }

        [Fact]
        public void TwoVastShares_StillShareTheHeight()
        {
            With(
                host =>
                {
                    host.Run("TOOLPALETTES");

                    Assert.Equal("Right", host.Where("ToolPalettes"));
                    Assert.True(host.HeightOf("Properties") >= 120.0);
                    Assert.True(host.HeightOf("ToolPalettes") >= 120.0);
                },
                settings: s =>
                {
                    s.KeepPaletteState("Properties", new CadPaletteState("Right", "Right", 0, 1e308, true));
                    s.KeepPaletteState("ToolPalettes", new CadPaletteState("Right", "Right", 1, 1e308, true));
                }
            );
        }

        [Fact]
        public void FiftyRoundsOfTheOtherPalettes_LeaveNoWindowAlive()
        {
            With(host =>
            {
                var windows = new List<WeakReference>();

                for (int i = 0; i < 50; i++)
                {
                    foreach (string name in GlobalSettings.PaletteNames.Skip(1))
                    {
                        OpenDockFloatClose(host, name, windows);
                    }
                }

                for (int i = 0; i < 5; i++)
                {
                    Host.Pump();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.Equal(250, windows.Count);
                Assert.Equal(0, windows.Count(w => w.IsAlive));
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void OpenDockFloatClose(Host host, string name, List<WeakReference> windows)
        {
            host.Model.Execute(
                name == "ToolPalettes" ? "TOOLPALETTES"
                : name == "DesignCenter" ? "ADCENTER"
                : name == "ExternalReferences" ? "EXTERNALREFERENCES"
                : name == "SheetSetManager" ? "SHEETSET"
                : "BLOCKSPALETTE"
            );
            windows.Add(new WeakReference(Window.GetWindow(host.Workspace.PaletteFrame(name))));
            host.Workspace.DockPalette(name, "Right");
            host.Workspace.DockPalette(name, "Float");
            host.Workspace.ClosePaletteByTitle(name);
            Host.Pump();
        }

        [Fact]
        public void WithNoDrawingOpen_PropertiesIsGone_AndComesBackFloating()
        {
            With(host =>
            {
                host.Dock("Properties", "Float");
                host.Model.AskSaveChanges = _ => CadSaveChoice.DontSave;

                Assert.True(host.Model.CloseDocument());
                host.Lay();
                Assert.Null(host.Workspace.PropertiesWindow);

                host.Model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "next.dxf"));
                host.Lay();
                Assert.Equal("Float", host.Where("Properties"));
            });
        }

        [Fact]
        public void TextTypedAtAFloatingPalette_GoesToTheCommandLine()
        {
            With(host =>
            {
                host.Dock("Properties", "Float");

                Assert.True(host.Workspace.TakePaletteText("L"));
                Assert.Equal("L", host.Model.CommandText);
                Assert.False(host.Workspace.TakePaletteText(" "));
            });
        }

        [Fact]
        public void ADockedPalette_ComesBackDockedInANewWindow()
        {
            With(
                host =>
                {
                    host.Run("TOOLPALETTES");

                    Assert.Equal("Left", host.Where("ToolPalettes"));

                    host.Workspace.ClosePaletteByTitle("ToolPalettes");
                    host.Lay();
                    Assert.False(host.Model.IsToolPalettesShown);
                    Assert.Equal(Visibility.Collapsed, host.Workspace.LeftPalettes.Visibility);
                },
                settings: s => s.KeepPaletteState("ToolPalettes", new CadPaletteState("Left", "Left", 0, 1.0, true))
            );
        }
    }

    /// <summary>The arithmetic of docked palettes, and what the settings keep of each.</summary>
    public sealed class PaletteSettingsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void SideAt_IsWithin40OfAnEdge_And20Outside()
        {
            var area = new Size(1400, 700);

            Assert.Equal("Left", CadPaletteLayout.SideAt(new Point(40, 0), area, true, false));
            Assert.Null(CadPaletteLayout.SideAt(new Point(41, 0), area, true, false));
            Assert.Equal("Right", CadPaletteLayout.SideAt(new Point(1360, 300), area, true, false));
            Assert.Null(CadPaletteLayout.SideAt(new Point(1359, 300), area, true, false));
            Assert.Null(CadPaletteLayout.SideAt(new Point(10, 300), area, false, false));
            Assert.Null(CadPaletteLayout.SideAt(new Point(10, 300), area, true, true));
        }

        [Fact]
        public void Capacity_IsOnePalettePer120_WithABarBetween()
        {
            Assert.Equal(2, CadPaletteLayout.Capacity(245));
            Assert.Equal(1, CadPaletteLayout.Capacity(244));
            Assert.Equal(0, CadPaletteLayout.Capacity(100));
            Assert.Equal(int.MaxValue, CadPaletteLayout.Capacity(0));
        }

        [Fact]
        public void DragBar_MovesTheTwoBesideIt_NeitherUnder120()
        {
            Assert.Equal(new[] { 300.0, 350, 150 }, CadPaletteLayout.DragBar(new[] { 300.0, 300, 200 }, 1, 50));
            Assert.Equal(new[] { 480.0, 120 }, CadPaletteLayout.DragBar(new[] { 300.0, 300 }, 0, 1000));
            Assert.Equal(new[] { 120.0, 480 }, CadPaletteLayout.DragBar(new[] { 300.0, 300 }, 0, -1000));
        }

        [Fact]
        public void TheStripStands_OnTheSideOfTheNearerEdge()
        {
            Assert.Equal("Left", CadPaletteLayout.StripSide(100, 700));
            Assert.Equal("Right", CadPaletteLayout.StripSide(1300, 700));
        }

        [Fact]
        public void CtrlA_IsAListsKey()
        {
            Assert.True(CadPaletteLayout.IsListKey(Key.A, ModifierKeys.Control));
            Assert.False(CadPaletteLayout.IsListKey(Key.A, ModifierKeys.None));
        }

        [Theory]
        [InlineData("{ \"paletteToolPalettes\": { \"dock\": \"Middle\", \"side\": 3, \"order\": -5, \"share\": -4 } }")]
        [InlineData("{ \"paletteToolPalettes\": { \"share\": \"NaN\", \"order\": 1e18, \"allowDocking\": \"x\" } }")]
        [InlineData("{ \"paletteToolPalettes\": 5, \"paletteNope\": { \"dock\": \"Left\" } }")]
        public void RubbishOfAPalette_GivesItsDefaults(string json)
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            File.WriteAllText(path, json);

            CadPaletteState read = GlobalSettings.Load(path).PaletteState("ToolPalettes");

            Assert.Equal("Float", read.Dock);
            Assert.Equal("Right", read.Side);
            Assert.Equal(0, read.Order);
            Assert.Equal(1.0, read.Share);
            Assert.True(read.AllowDocking);
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(-1.0)]
        public void AShareThatIsNone_Is1(double share) =>
            Assert.Equal(1.0, new CadPaletteState("Left", "Left", 0, share, true).Share);

        [Fact]
        public void AFileWithoutPalettes_GivesPropertiesDockedWhereItWas_AndTheOthersFloating()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            File.WriteAllText(path, "{ \"panels\": { \"propertiesOnLeft\": true, \"propertiesWidth\": 400 } }");

            GlobalSettings read = GlobalSettings.Load(path);

            Assert.Equal("Left", read.PaletteState("Properties").Dock);
            Assert.Equal(400.0, read.PaletteColumnWidth == 312.0 ? read.PropertiesWidth : 0.0);
            Assert.All(GlobalSettings.PaletteNames.Skip(1), name =>
                Assert.Equal("Float", read.PaletteState(name).Dock)
            );
        }

        [Fact]
        public void PaletteStatesAndPlaces_AreWrittenAndReadBack_AndCopiedByClone()
        {
            var settings = new GlobalSettings { PaletteColumnWidth = 260.0 };
            settings.KeepPaletteState("Properties", new CadPaletteState("Float", "Left", 2, 1.5, false));
            settings.KeepPaletteState("Blocks", new CadPaletteState("Right", "Right", 1, 0.5, true));
            settings.ToolPalettesWindow = new CadWindowPlacement(10, 20, 300, 400, false, 1.25);
            settings.PropertiesPaletteWindow = new CadWindowPlacement(50, 60, 320, 500, false, 1.5);
            string path = Path.Combine(_folder.FullPath, "settings.json");

            settings.Save(path);
            GlobalSettings read = GlobalSettings.Load(path);
            GlobalSettings copy = read.Clone();
            read.KeepPaletteState("Blocks", new CadPaletteState("Float", "Left", 0, 1.0, true));

            CadPaletteState properties = copy.PaletteState("Properties");
            Assert.Equal("Float", properties.Dock);
            Assert.Equal("Left", properties.Side);
            Assert.True(copy.PropertiesOnLeft);
            Assert.Equal(2, properties.Order);
            Assert.Equal(1.5, properties.Share);
            Assert.False(properties.AllowDocking);
            Assert.Equal("Right", copy.PaletteState("Blocks").Dock);
            Assert.Equal(0.5, copy.PaletteState("Blocks").Share);
            Assert.Equal(260.0, copy.PaletteColumnWidth);
            Assert.Equal(1.25, copy.ToolPalettesWindow.DpiScale);
            Assert.Equal(500, copy.PropertiesPaletteWindow.Height);
        }
    }
}
