using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The default Ctrl keys are AutoCAD 2021's (its ACAD.CUIX accelerators and its documented shortcut keys): Ctrl+2 DesignCenter,
    /// Ctrl+3 Tool Palettes, Ctrl+4 Sheet Set Manager, Ctrl+8 QuickCalc, Ctrl+L, G, B, F and U the toggles ORTHO, GRID, SNAP, OSNAP and
    /// POLAR, Ctrl+Q QUIT and Ctrl+K HYPERLINK; DRAWINGS and RIBBON have none; a key the user set wins; and a key does not
    /// fire where a text box takes it.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class AutoCadCtrlKeysTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened()
        {
            var model = new MainViewModel { IsFileListShown = true };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        [Theory]
        [InlineData("Ctrl+L", "ORTHO")]
        [InlineData("Ctrl+G", "GRID")]
        [InlineData("Ctrl+B", "SNAP")]
        [InlineData("Ctrl+F", "OSNAP")]
        [InlineData("Ctrl+U", "POLAR")]
        public void ACtrlKeyOfAToggle_TurnsItOnAndOff_AsItsFunctionKeyDoes(string key, string name)
        {
            MainViewModel model = Opened();
            StatusToggleViewModel toggle = model.Toggles.First(t => t.Name == name);
            bool was = toggle.IsOn;

            Assert.True(model.RunKey(key));
            Assert.Equal(!was, toggle.IsOn);

            Assert.True(model.RunKey(key));
            Assert.Equal(was, toggle.IsOn);
        }

        [Fact]
        public void CtrlTwoAndThree_ToggleDesignCenterAndToolPalettes_NotTheDrawingsListOrTheRibbon()
        {
            MainViewModel model = Opened();
            DesignCenterViewModel designCenter = null;
            ToolPalettesViewModel palettes = null;
            model.ShowDesignCenter = p =>
            {
                designCenter = p;
                model.NoteDesignCenterShown(true);
            };
            model.CloseDesignCenter = () => model.NoteDesignCenterShown(false);
            model.ShowToolPalettes = p =>
            {
                palettes = p;
                model.NoteToolPalettesShown(true);
            };
            model.CloseToolPalettes = () => model.NoteToolPalettesShown(false);

            Assert.True(model.RunKey("Ctrl+2"));
            Assert.NotNull(designCenter);
            Assert.True(model.IsDesignCenterShown);
            Assert.True(model.RunKey("Ctrl+2"));
            Assert.False(model.IsDesignCenterShown);

            Assert.True(model.RunKey("Ctrl+3"));
            Assert.NotNull(palettes);
            Assert.True(model.IsToolPalettesShown);
            Assert.True(model.RunKey("Ctrl+3"));
            Assert.False(model.IsToolPalettesShown);

            Assert.True(model.IsFileListShown);
            Assert.True(model.IsRibbonShown);
        }

        [Fact]
        public void CtrlEight_ShowsQuickCalc_AndCtrlFour_ShowsTheSheetSetManager_ACommandRunningGoingOn()
        {
            MainViewModel model = Opened();
            QuickCalcViewModel calc = null;
            SheetSetManagerViewModel manager = null;
            model.ShowQuickCalc = p => calc = p;
            model.ShowSheetSetManager = p => manager = p;
            model.Execute("LINE");
            Assert.True(model.IsCommandRunning);

            Assert.True(model.RunKey("Ctrl+8"));
            Assert.NotNull(calc);
            Assert.True(model.IsCommandRunning);

            Assert.True(model.RunKey("Ctrl+4"));
            Assert.NotNull(manager);
        }

        [Fact]
        public void CtrlQ_AsksTheWindowToQuit_WithADrawingOpenAndWithNone()
        {
            MainViewModel model = Opened();
            int quits = 0;
            model.QuitRequested += (s, e) => quits++;

            Assert.True(model.RunKey("Ctrl+Q"));
            Assert.Equal(1, quits);

            var none = new MainViewModel();
            none.QuitRequested += (s, e) => quits++;
            Assert.True(none.RunKey("Ctrl+Q"));
            Assert.Equal(2, quits);
        }

        [Fact]
        public void CtrlK_StartsHyperlink()
        {
            MainViewModel model = Opened();

            Assert.True(model.RunKey("Ctrl+K"));

            Assert.Equal("HYPERLINK", model.Session.Current?.Name);
        }

        [Fact]
        public void TheDrawingsListAndTheRibbon_HaveNoKeyAtFirst_AndTakeOneTheUserGivesThem()
        {
            Assert.DoesNotContain(CadShortcuts.Default.Keys, p => p.Value == "DRAWINGS" || p.Value == "RIBBON");
            var model = new MainViewModel { IsFileListShown = true };
            Assert.False(model.RunKey("Ctrl+Shift+D"));

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "DRAWINGS").Keys = "Ctrl+Shift+D";
            dialog.Shortcuts.Single(r => r.Command == "RIBBON").Keys = "Ctrl+Shift+R";
            Assert.True(dialog.Ok());

            Assert.True(model.RunKey("Ctrl+Shift+D"));
            Assert.False(model.IsFileListShown);
            Assert.True(model.RunKey("Ctrl+Shift+R"));
            Assert.False(model.IsRibbonShown);
        }

        [Fact]
        public void AKeyTheUserSet_WinsOverTheDefault_AndNoDefaultKeyClashesOnTheShortcutsPage()
        {
            var model = new MainViewModel();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            Assert.DoesNotContain(dialog.Shortcuts, r => r.HasConflict);
            Assert.Contains("Ctrl+L", dialog.Shortcuts.Single(r => r.Command == "ORTHO").Keys);

            dialog.Shortcuts.Single(r => r.Command == "ORTHO").Keys = "F8";
            dialog.Shortcuts.Single(r => r.Command == "MOVE").Keys = "Ctrl+L";
            Assert.False(dialog.HasErrors);
            Assert.True(dialog.Ok());
            model.NewDrawing();
            StatusToggleViewModel ortho = model.Toggles.First(t => t.Name == "ORTHO");
            bool was = ortho.IsOn;

            Assert.True(model.RunKey("Ctrl+L"));

            Assert.Equal(was, ortho.IsOn);
            Assert.Equal("MOVE", model.Session.Current?.Name);
        }

        // ---- the window: the keys reach the model through the workspace, and a text box keeps its own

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
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] keys);

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] keys);

        private static bool Press(CadWorkspace workspace, HwndSource source, Key key)
        {
            var state = new byte[256];
            Assert.True(GetKeyboardState(state));
            byte[] before = (byte[])state.Clone();

            try
            {
                state[0x11] = state[0xA2] = 0x80;
                state[0x10] = state[0xA0] = 0;
                Assert.True(SetKeyboardState(state));
                Assert.Equal(ModifierKeys.Control, Keyboard.Modifiers);

                var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                };
                workspace.RaiseEvent(args);
                return args.Handled;
            }
            finally
            {
                SetKeyboardState(before);
            }
        }

        [Fact]
        public void CtrlLBGFAndU_ReachTheModelThroughTheWorkspace_ButNotWhileATextBoxHasTheKeyboard()
        {
            OnSta(() =>
            {
                MainViewModel model = Opened();
                var workspace = new CadWorkspace { DataContext = model };

                using (
                    var source = new HwndSource(
                        new HwndSourceParameters("AutoCadCtrlKeysTests")
                        {
                            ParentWindow = new IntPtr(-3),
                            WindowStyle = 0,
                            Width = 1600,
                            Height = 960,
                        }
                    )
                    {
                        RootVisual = workspace,
                    }
                )
                {
                    try
                    {
                        Layout(workspace, 1600);
                        LetGoOfTheRequests(model);
                        StatusToggleViewModel grid = model.Toggles.First(t => t.Name == "GRID");
                        bool was = grid.IsOn;

                        Assert.True(Press(workspace, source, Key.G));
                        Assert.Equal(!was, grid.IsOn);

                        TextBox box = Descendants(workspace)
                            .OfType<TextBox>()
                            .First(t => t.IsVisible && t.Focusable && !ReferenceEquals(t, workspace.CommandBox));
                        box.Focus();
                        Assert.Same(box, Keyboard.FocusedElement);

                        Press(workspace, source, Key.G);

                        Assert.Equal(!was, grid.IsOn);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }
    }
}
