using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Palettes hidden, dragged, widened and left over a closing: what the reviews of the palettes found. A palette's window
    /// is given a handle and never shown.
    /// </summary>
    public sealed class PaletteLeftoverTests
    {
        private sealed class Host : IDisposable
        {
            private readonly TestFolder _folder = new TestFolder();
            private HwndSource _source;

            public Host(Action<GlobalSettings> settings = null)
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
                Workspace = new CadWorkspace { DataContext = Model };
                Workspace.ShowPaletteWindow = w =>
                {
                    new WindowInteropHelper(w).EnsureHandle();
                    Shown.Add(w);
                    w.Closed += (s, e) => Closed.Add(w);
                };
                Lay();
            }

            public MainViewModel Model { get; }

            public CadWorkspace Workspace { get; }

            public List<Window> Shown { get; } = new List<Window>();

            public List<Window> Closed { get; } = new List<Window>();

            public string Folder => _folder.FullPath;

            public void Source()
            {
                _source = new HwndSource(
                    new HwndSourceParameters("palettes")
                    {
                        // A popup without WS_VISIBLE.
                        WindowStyle = unchecked((int)0x80000000),
                        Width = 1400,
                        Height = 900,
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
                Workspace.Measure(new Size(1400, 900));
                Workspace.Arrange(new Rect(0, 0, 1400, 900));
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

            /// <summary>The window a floating palette's frame was put in.</summary>
            public Window WindowOf(string name) => Window.GetWindow(Workspace.PaletteFrame(name));

            public bool IsUp(Window window, string name) =>
                ReferenceEquals(window.Content, Workspace.PaletteFrame(name));

            public void Dispose()
            {
                ToolPalettesWindow.ClosePalette();
                DesignCenterWindow.ClosePalette();
                ExternalReferencesWindow.ClosePalette();
                SheetSetManagerWindow.ClosePalette();
                QuickCalcWindow.ClosePalette();
                Model.CloseLayerManager();
                Workspace.DataContext = null;
                Workspace.DrawingCanvas.Dispose();
                _source?.Dispose();
                _folder.Dispose();
            }
        }

        private static void With(Action<Host> test, Action<GlobalSettings> settings = null) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new Host(settings))
                {
                    test(host);
                }
            });

        [Theory]
        [InlineData("TOOLPALETTES", "ToolPalettes")]
        [InlineData("ADCENTER", "DesignCenter")]
        [InlineData("EXTERNALREFERENCES", "ExternalReferences")]
        public void AToggleAfterHidePalettes_ShowsThePaletteHidden_AndShowPalettesLeavesItOnce(
            string command,
            string name
        )
        {
            With(host =>
            {
                host.Run(command);
                host.Run("TOOLPALETTES" == command ? "ADCENTER" : "TOOLPALETTES");
                Window window = host.WindowOf(name);
                host.Run("HIDEPALETTES");
                Assert.False(host.IsUp(window, name));

                Toggle(host, name);
                host.Lay();

                Assert.NotNull(host.Workspace.PaletteFrame(name));
                Assert.True(host.IsUp(window, name), name + " was not shown.");
                string other = name == "ToolPalettes" ? "DesignCenter" : "ToolPalettes";
                Assert.NotEqual(
                    Window.GetWindow(host.Workspace.PaletteFrame(other))?.Content,
                    host.Workspace.PaletteFrame(other)
                );

                int shown = host.Shown.Count;
                host.Run("SHOWPALETTES");

                Assert.True(host.IsUp(window, name));
                Assert.Equal(shown + 1, host.Shown.Count);

                Toggle(host, name);
                host.Lay();
                Assert.Null(host.Workspace.PaletteFrame(name));
            });
        }

        [Theory]
        [InlineData("Left", false)]
        [InlineData("Float", true)]
        public void CleanScreen_HidesADockedLayerPropertiesManager_AndShowsItAgain(string dock, bool stays)
        {
            With(host =>
            {
                host.Run("LAYER");
                host.Model.SetLayerManagerDock(dock);
                host.Lay();

                host.Run("CLEANSCREENON");
                Assert.Equal(stays, host.Model.IsLayerManagerDocked || host.Model.IsLayerManagerFloating);

                host.Run("CLEANSCREENOFF");
                Assert.True(host.Model.IsLayerManagerDocked || host.Model.IsLayerManagerFloating);
                Assert.False(host.Model.IsLayerManagerHidden);
            });
        }

        // Clean Screen hides the docked palettes; a toggle then does what it does after HIDEPALETTES.
        [Theory]
        [InlineData("TOOLPALETTES", "ToolPalettes")]
        [InlineData("ADCENTER", "DesignCenter")]
        [InlineData("EXTERNALREFERENCES", "ExternalReferences")]
        public void AToggleUnderCleanScreen_ShowsThePaletteHidden(string command, string name)
        {
            With(host =>
            {
                host.Run(command);
                host.Workspace.DockPalette(name, "Right");
                host.Lay();
                host.Run("CLEANSCREENON");
                Assert.Null(host.Workspace.PaletteWhere(name));

                Toggle(host, name);
                host.Lay();
                Assert.Equal("Right", host.Workspace.PaletteWhere(name));

                Toggle(host, name);
                host.Lay();
                Assert.Null(host.Workspace.PaletteFrame(name));
            });
        }

        private static void Toggle(Host host, string name)
        {
            switch (name)
            {
                case "ToolPalettes":
                    Assert.True(host.Model.ToggleToolPalettes());
                    break;
                case "DesignCenter":
                    Assert.True(host.Model.ToggleDesignCenter());
                    break;
                default:
                    host.Model.ToggleExternalReferences();
                    break;
            }
        }

        [Fact]
        public void AToggleAfterHidePalettes_ShowsQuickCalcHidden()
        {
            With(host =>
            {
                QuickCalcWindow window = QuickCalcWindow.Open(null, host.Model, new QuickCalcViewModel(null, null), w =>
                    new WindowInteropHelper(w).EnsureHandle()
                );
                host.Model.CloseQuickCalc = QuickCalcWindow.ClosePalette;
                host.Model.NoteQuickCalcShown(true);
                host.Run("HIDEPALETTES");

                host.Model.StartButtonCommand("QUICKCALC");
                host.Lay();

                Assert.True(ReferenceEquals(QuickCalcWindow.Current, window), "QuickCalc was closed unseen.");
                Assert.Contains(window, host.Shown);
            });
        }

        [Fact]
        public void TheLayerPropertiesButtonAfterHidePalettes_ShowsTheManager()
        {
            With(host =>
            {
                host.Model.OpenLayerManager();
                host.Lay();
                host.Run("HIDEPALETTES");
                Assert.False(host.Model.IsLayerManagerFloating);

                Assert.True(host.Model.ToggleLayerManagerFromRibbon());
                host.Lay();

                Assert.True(host.Model.IsLayerManagerShown);
                Assert.True(host.Model.IsLayerManagerFloating);
                Assert.Equal(2, host.Shown.OfType<LayerManagerWindow>().Count());

                host.Run("SHOWPALETTES");
                Assert.Equal(2, host.Shown.OfType<LayerManagerWindow>().Count());
            });
        }

        [Fact]
        public void WithRememberPositionOff_TheManagerKeepsItsPlaceOverHidePalettes()
        {
            With(host =>
            {
                host.Model.LayerManagerRememberPosition = false;
                host.Model.OpenLayerManager();
                host.Lay();
                LayerManagerWindow window = host.Shown.OfType<LayerManagerWindow>().Single();

                // The window is 860 wide: a place that is whole on the 1024 by 768 screen of a hosted runner too.
                window.Left = 57.0;
                window.Top = 41.0;

                host.Run("HIDEPALETTES");
                host.Run("SHOWPALETTES");

                LayerManagerWindow again = host.Shown.OfType<LayerManagerWindow>().Last();
                Assert.NotSame(window, again);
                Assert.Equal(57.0, again.Left, 0);
                Assert.Equal(41.0, again.Top, 0);
            });
        }

        // The place kept while the manager was out of sight is for showing it again, not for where it is put afterwards.
        [Theory]
        [InlineData("dock")]
        [InlineData("workspace")]
        public void TheManagersHiddenPlace_EndsWhenItIsPutSomewhereElse(string how)
        {
            With(host =>
            {
                host.Model.OpenLayerManager();
                host.Lay();
                host.Run("HIDEPALETTES");
                Assert.NotNull(host.Model.LayerManagerHiddenPlace);

                if (how == "dock")
                {
                    host.Model.SetLayerManagerDock("Left");
                    host.Model.SetLayerManagerDock("Float");
                }
                else
                {
                    var place = new CadWindowPlacement(357, 211, 700, 400, false, 1.0);
                    host.Model.Settings.LayerManagerBounds = place;
                    var target = (ICadWorkspaceHost)host.Workspace;
                    target.BeginSwitch(host.Model.Settings);
                    target.EndSwitch();
                }

                host.Lay();
                Assert.Null(host.Model.LayerManagerHiddenPlace);
            });
        }

        [Theory]
        [InlineData("Left")]
        [InlineData("Right")]
        public void TheColumnDesignCenterLeaves_GoesBackToTheWidthItHad(string side)
        {
            With(host =>
            {
                double Width() =>
                    (side == "Left" ? host.Workspace.LeftPalettes : host.Workspace.RightPalettes).Panel.Width;

                host.Run("ADCENTER");
                host.Workspace.DockPalette("DesignCenter", side);
                host.Lay();
                // 500, or as near as leaves the drawing 400: on the left the Drawings list takes room too.
                double wide = Width();
                Assert.True(wide >= 400.0, wide + " wide");

                host.Workspace.DockPalette("DesignCenter", "Float");
                host.Lay();
                Assert.Equal(
                    312.0,
                    side == "Left" ? host.Model.Settings.PaletteColumnWidth : host.Model.Settings.PropertiesWidth
                );

                // And again when it is closed by its command, and widened when it is opened docked.
                host.Workspace.DockPalette("DesignCenter", side);
                host.Lay();
                host.Run("ADCCLOSE");
                Assert.Equal(
                    312.0,
                    side == "Left" ? host.Model.Settings.PaletteColumnWidth : host.Model.Settings.PropertiesWidth
                );

                host.Run("ADCENTER");
                Assert.Equal(wide, Width());
            });
        }

        // The user drags the edge of the column with DesignCenter in it: that width stays, closed and opened again.
        [Theory]
        [InlineData("Left")]
        [InlineData("Right")]
        public void AWidthGivenDesignCenter_IsKeptWhenItIsOpenedAgain(string side)
        {
            With(host =>
            {
                CadPaletteColumn Column() =>
                    side == "Left" ? host.Workspace.LeftPalettes : host.Workspace.RightPalettes;

                host.Run("ADCENTER");
                host.Workspace.DockPalette("DesignCenter", side);
                host.Lay();
                Column().Panel.Width = 330.0;
                Column().Edge.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                host.Lay();

                host.Run("ADCCLOSE");
                host.Run("ADCENTER");
                Assert.Equal(330.0, Column().Panel.Width);

                // And by way of floating, and in an app started again.
                host.Workspace.DockPalette("DesignCenter", "Float");
                host.Lay();
                host.Workspace.DockPalette("DesignCenter", side);
                host.Lay();
                Assert.Equal(330.0, Column().Panel.Width);

                string kept = Path.Combine(host.Folder, "again.json");
                host.Model.Settings.Save(kept);
                GlobalSettings read = GlobalSettings.Load(kept);

                using (var again = new Host(s => s.CopyArrangementFrom(read)))
                {
                    again.Run("ADCENTER");
                    again.Workspace.DockPalette("DesignCenter", side);
                    again.Lay();
                    Assert.Equal(
                        330.0,
                        (side == "Left" ? again.Workspace.LeftPalettes : again.Workspace.RightPalettes).Panel.Width
                    );
                }
            });
        }

        // Moved straight from one column to the other it is as wide as by way of floating.
        [Theory]
        [InlineData("Left", "Right")]
        [InlineData("Right", "Left")]
        public void DesignCenterMovedToTheOtherColumn_IsAsWideAsByWayOfFloating(string from, string to)
        {
            With(host =>
            {
                double Width() =>
                    (to == "Left" ? host.Workspace.LeftPalettes : host.Workspace.RightPalettes).Panel.Width;
                void Dock(string where)
                {
                    host.Workspace.DockPalette("DesignCenter", where);
                    host.Lay();
                }

                host.Run("ADCENTER");
                Dock(from);
                Dock("Float");
                Dock(to);
                double floated = Width();

                Dock(from);
                Dock(to);

                Assert.Equal(floated, Width());
            });
        }

        [Fact]
        public void AColumnResizedSinceDesignCenterWidenedIt_KeepsTheUsersWidth()
        {
            With(host =>
            {
                host.Run("ADCENTER");
                host.Workspace.DockPalette("DesignCenter", "Right");
                host.Model.KeepPaletteWidth(onRight: true, 450.0);
                host.Lay();

                host.Workspace.DockPalette("DesignCenter", "Float");
                host.Lay();

                Assert.Equal(450.0, host.Model.Settings.PropertiesWidth);
            });
        }

        [Fact]
        public void TheWideningIsUndone_AfterTheAppWasClosedAndStartedAgain()
        {
            With(host =>
            {
                host.Run("ADCENTER");
                host.Workspace.DockPalette("DesignCenter", "Right");
                host.Lay();
                // As the app writes it at quit: with the palette still open, before its window closes.
                string kept = Path.Combine(host.Folder, "again.json");
                host.Model.Settings.Save(kept);
                DesignCenterWindow.ClosePalette();
                GlobalSettings read = GlobalSettings.Load(kept);

                using (var again = new Host(s => s.CopyArrangementFrom(read)))
                {
                    again.Run("ADCENTER");
                    again.Workspace.DockPalette("DesignCenter", "Float");
                    again.Lay();

                    Assert.Equal(312.0, again.Model.Settings.PropertiesWidth);
                }
            });
        }

        [Theory]
        [InlineData(-200)]
        [InlineData(-60)]
        [InlineData(0)]
        [InlineData(60)]
        [InlineData(200)]
        public void APaletteDroppedNearTheMiddle_HasItsStripUnderThePointer(int fromMiddle)
        {
            With(host =>
            {
                host.Source();
                host.Run("TOOLPALETTES");
                host.Workspace.DockPalette("ToolPalettes", "Right");
                host.Lay();
                var area = (FrameworkElement)host.Workspace.FindName("DockArea");
                double middle = CadWindowPlacer.PointToScreenDip(area, new Point(area.ActualWidth / 2.0, 0.0)).X;
                var pointer = new Point(middle + fromMiddle, 400.0);

                host.Workspace.DockPalette("ToolPalettes", "Float", pointer);
                host.Lay();

                Window window = host.WindowOf("ToolPalettes");
                double strip =
                    host.Workspace.PaletteFrame("ToolPalettes").StripSide == "Left"
                        ? window.Left + 11.0
                        : window.Left + window.Width - 11.0;
                Assert.Equal(pointer.X, strip, 0);
            });
        }

        [Fact]
        public void AClosingCancelledByALaterHandler_LeavesThePalettesArranged()
        {
            With(host =>
            {
                host.Model.OpenLayerManager();
                host.Lay();

                var args = new CancelEventArgs();
                host.Workspace.OnHostWindowClosing(args);

                // The host's own handler, run after the workspace's.
                args.Cancel = true;
                Host.Pump();

                Assert.False(((ICadWorkspaceHost)host.Workspace).IsClosing);
                Assert.Equal(2, host.Shown.OfType<LayerManagerWindow>().Count());

                host.Run("TOOLPALETTES");
                host.Workspace.DockPalette("ToolPalettes", "Right");
                host.Lay();

                Assert.Contains(host.Workspace.PaletteFrame("ToolPalettes"), host.Workspace.RightPalettes.Frames);
            });
        }

        // The host's handler asks "Save changes?" in a dialog, whose messages run what the workspace queued, and only
        // then cancels.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AClosingCancelledAfterAQuestion_BringsThePalettesBack(bool asks)
        {
            With(host =>
            {
                host.Model.OpenLayerManager();
                host.Lay();
                var args = new CancelEventArgs();
                host.Workspace.OnHostWindowClosing(args);

                if (asks)
                {
                    Host.Pump();
                    Wait(TimeSpan.FromMilliseconds(500));
                    Assert.Single(host.Shown.OfType<LayerManagerWindow>());
                }

                args.Cancel = true;
                Wait(TimeSpan.FromMilliseconds(700));
                host.Lay();

                Assert.False(((ICadWorkspaceHost)host.Workspace).IsClosing);
                Assert.Equal(2, host.Shown.OfType<LayerManagerWindow>().Count());
            });
        }

        // The dispatcher runs for so long, as under a dialog.
        private static void Wait(TimeSpan time)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = time };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        [Fact]
        public void TheSystemVariablesWindowLeftOpen_HasItsPlaceKeptAtQuit()
        {
            With(host =>
            {
                var owner = new Window();
                new WindowInteropHelper(owner).EnsureHandle();
                SystemVariablesWindow window = SystemVariablesWindow.Open(
                    owner,
                    new SystemVariablesViewModel(host.Model),
                    w => new WindowInteropHelper(w).EnsureHandle()
                );
                window.Left = 123.0;
                window.Top = 145.0;

                owner.Close();

                Assert.Equal((int?)123, host.Model.Settings.SystemVariablesWindow?.Left);
                Assert.Equal((int?)145, host.Model.Settings.SystemVariablesWindow?.Top);
                window.Close();
            });
        }
    }
}
