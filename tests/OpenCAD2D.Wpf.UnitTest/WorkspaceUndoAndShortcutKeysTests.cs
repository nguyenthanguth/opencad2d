using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Workspace shell keys, QAT Undo state and disabled Plot Style tooltip (UI-08, UI-09, UI-12): QAT Undo disables when no
    /// drawing is open or there is nothing to undo and updates on edits, undo, redo, UNDO Control None, switching and close;
    /// user shortcuts win over built-in function, Ctrl and Delete keys while text boxes, the MTEXT editor and F3TogglesSnaps
    /// keep their rules; and the disabled Plot Style combo shows its tooltip.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class WorkspaceUndoAndShortcutKeysTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model() =>
            new MainViewModel
            {
                IsFileListShown = true,
                SettingsPath = Path.Combine(_folder.FullPath, "settings.json"),
            };

        private MainViewModel Opened(string name = null)
        {
            string path = _folder.Write(
                name ?? "room-" + Guid.NewGuid().ToString("N") + ".dxf",
                TestFiles.Room(out _, out _)
            );
            MainViewModel model = Model();
            Assert.True(model.Open(path));
            return model;
        }

        private static void AddLine(MainViewModel model, double x = 0, double y = 0)
        {
            model.Execute("LINE");
            model.Execute(x + "," + y);
            model.Execute((x + 50) + "," + y);
            model.Execute(string.Empty);
        }

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] keys);

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] keys);

        private static bool Press(CadWorkspace workspace, HwndSource source, Key key, ModifierKeys modifiers)
        {
            var state = new byte[256];
            Assert.True(GetKeyboardState(state));
            byte[] before = (byte[])state.Clone();

            try
            {
                byte control = (modifiers & ModifierKeys.Control) != 0 ? (byte)0x80 : (byte)0;
                byte shift = (modifiers & ModifierKeys.Shift) != 0 ? (byte)0x80 : (byte)0;
                byte alt = (modifiers & ModifierKeys.Alt) != 0 ? (byte)0x80 : (byte)0;
                state[0x11] = state[0xA2] = control;
                state[0x10] = state[0xA0] = shift;
                state[0x12] = state[0xA4] = alt;
                Assert.True(SetKeyboardState(state));
                Assert.Equal(modifiers, Keyboard.Modifiers);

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

        private static void WithWorkspace(MainViewModel model, Action<CadWorkspace, HwndSource> test)
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var workspace = new CadWorkspace { DataContext = model };
                LetGoOfTheWindow(model);
                model.CommitPendingView = () => workspace.DrawingCanvas.CommitView();
                model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                model.ShowSelectTemplate = _ => false;

                using (HwndSource source = PythonWindowKit.Host(workspace, 1600, 960))
                {
                    try
                    {
                        Pump(workspace);
                        test(workspace, source);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        // ---- UI-09: QAT Undo enabled state

        [Fact]
        public void QatUndoButton_IsGreyWithNoDrawingOrNothingToUndo_AndFollowsEditUndoRedoControlSwitchAndClose()
        {
            MainViewModel model = Model();
            Assert.False(model.UndoCommand.CanExecute(null));

            WithWorkspace(model, (workspace, source) =>
            {
                Button qatUndo = Descendants(workspace)
                    .OfType<Button>()
                    .Single(b => ReferenceEquals(b.Command, model.UndoCommand));
                int raised = 0;
                model.UndoCommand.CanExecuteChanged += (sender, e) => raised++;

                // No drawing open: grey.
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                // Fresh drawing with nothing to undo: grey.
                string first = _folder.Write("first.dxf", TestFiles.Room(out _, out _));
                Assert.True(model.Open(first));
                Pump(workspace);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                // One grouped command finished: button turns on via CanExecuteChanged.
                int beforeEdit = raised;
                AddLine(model);
                Pump(workspace);
                Assert.True(model.UndoCommand.CanExecute(null));
                Assert.True(raised > beforeEdit);
                Assert.True(qatUndo.IsEnabled);

                // Undo everything: back to grey.
                Assert.True(model.Undo());
                Pump(workspace);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                // Redo: back on.
                Assert.True(model.Redo());
                Pump(workspace);
                Assert.True(model.UndoCommand.CanExecute(null));
                Assert.True(qatUndo.IsEnabled);

                // UNDO Control None turns undo off: grey.
                model.Execute("UNDO");
                model.Execute("Control");
                model.Execute("None");
                Pump(workspace);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                // UNDO Control All + a new edit: on; switching to a fresh drawing greys it; switching back enables it.
                model.Execute("UNDO");
                model.Execute("Control");
                model.Execute("All");
                AddLine(model, 0, 20);
                Pump(workspace);
                Assert.True(model.UndoCommand.CanExecute(null));
                Assert.True(qatUndo.IsEnabled);

                string second = _folder.Write("second.dxf", TestFiles.Room(out _, out _));
                Assert.True(model.Open(second));
                Pump(workspace);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                model.Activate(
                    model.FileRows.Single(r => string.Equals(r.Path, first, StringComparison.OrdinalIgnoreCase))
                );
                Pump(workspace);
                Assert.True(model.UndoCommand.CanExecute(null));
                Assert.True(qatUndo.IsEnabled);

                // Closing every drawing back to the start screen raises CanExecuteChanged and greys Undo.
                int beforeClose = raised;
                Assert.True(model.CloseDocument());
                Assert.True(model.CloseDocument());
                Pump(workspace);
                Assert.False(model.HasDocument);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.True(raised > beforeClose);
                Assert.False(qatUndo.IsEnabled);
            });
        }

        [Fact]
        public void QatUndoButton_StaysOnDuringMidCommandLineSegment_AndExecutingTakesSegmentBack()
        {
            MainViewModel model = Opened();
            int initialCount = model.Document.EntityCount;

            WithWorkspace(model, (workspace, source) =>
            {
                Button qatUndo = Descendants(workspace)
                    .OfType<Button>()
                    .Single(b => ReferenceEquals(b.Command, model.UndoCommand));

                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                // Mid-LINE with one segment drawn (open undo group holding edits): QAT Undo stays on.
                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("50,0");
                Pump(workspace);
                Assert.True(model.IsCommandRunning);
                Assert.Equal(initialCount + 1, model.Document.EntityCount);
                Assert.True(model.UndoCommand.CanExecute(null));
                Assert.True(qatUndo.IsEnabled);

                // Executing Undo ends LINE and takes the segment back.
                model.UndoCommand.Execute(null);
                Pump(workspace);
                Assert.False(model.IsCommandRunning);
                Assert.Equal(initialCount, model.Document.EntityCount);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);

                // Under UNDO Control None, even a mid-LINE segment leaves QAT Undo grey.
                model.Execute("UNDO");
                model.Execute("Control");
                model.Execute("None");
                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("50,0");
                Pump(workspace);
                Assert.True(model.IsCommandRunning);
                Assert.False(model.UndoCommand.CanExecute(null));
                Assert.False(qatUndo.IsEnabled);
                model.Escape();
            });
        }

        // ---- UI-08: user shortcuts win over built-in F3/F7-F11/Ctrl+Z/Y/S/O/N/Delete

        [Fact]
        public void UserShortcuts_WinOverBuiltInFunctionCtrlAndDeleteKeys()
        {
            MainViewModel model = Opened();
            AddLine(model);
            int entitiesAfterAdd = model.Document.EntityCount;

            Dictionary<string, string> reassigned = model.Settings.Keys.ToDictionary(
                p => p.Key,
                p => p.Value,
                StringComparer.OrdinalIgnoreCase
            );
            reassigned["F3"] = "LINE";
            reassigned["F7"] = "CIRCLE";
            reassigned["F8"] = "ARC";
            reassigned["F9"] = "MOVE";
            reassigned["F10"] = "COPY";
            reassigned["F11"] = "ROTATE";
            reassigned["Ctrl+Z"] = "ZOOM";
            reassigned["Ctrl+Y"] = "PAN";
            reassigned["Ctrl+S"] = "STRETCH";
            reassigned["Ctrl+Shift+S"] = "SCALE";
            reassigned["Ctrl+O"] = "OFFSET";
            reassigned["Ctrl+N"] = "PLINE";
            reassigned["Ctrl+Shift+N"] = "RECTANG";
            reassigned["Delete"] = "MIRROR";
            GlobalSettings settings = model.Settings.Clone();
            settings.SetShortcuts(settings.Aliases, reassigned);
            settings.F3TogglesSnaps = true;
            model.ApplySettings(settings);

            WithWorkspace(model, (workspace, source) =>
            {
                bool openFired = false;
                bool saveAsFired = false;
                bool templateFired = false;
                model.OpenRequested += (s, e) => openFired = true;
                model.SaveAsRequested += (s, e) => saveAsFired = true;
                model.ShowSelectTemplate = _ =>
                {
                    templateFired = true;
                    return false;
                };

                Keyboard.Focus(workspace.DrawingCanvas);
                Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);

                bool osnapBefore = model.Toggles.Single(t => t.Name == "OSNAP").IsOn;
                bool gridBefore = model.Toggles.Single(t => t.Name == "GRID").IsOn;
                bool orthoBefore = model.Toggles.Single(t => t.Name == "ORTHO").IsOn;
                bool snapBefore = model.Toggles.Single(t => t.Name == "SNAP").IsOn;
                bool polarBefore = model.Toggles.Single(t => t.Name == "POLAR").IsOn;
                bool otrackBefore = model.Toggles.Single(t => t.Name == "OTRACK").IsOn;

                var cases = new[]
                {
                    (Key.F3, ModifierKeys.None, "LINE"),
                    (Key.F7, ModifierKeys.None, "CIRCLE"),
                    (Key.F8, ModifierKeys.None, "ARC"),
                    (Key.F9, ModifierKeys.None, "MOVE"),
                    (Key.F10, ModifierKeys.None, "COPY"),
                    (Key.F11, ModifierKeys.None, "ROTATE"),
                    (Key.Z, ModifierKeys.Control, "ZOOM"),
                    (Key.Y, ModifierKeys.Control, "PAN"),
                    (Key.S, ModifierKeys.Control, "STRETCH"),
                    (Key.S, ModifierKeys.Control | ModifierKeys.Shift, "SCALE"),
                    (Key.O, ModifierKeys.Control, "OFFSET"),
                    (Key.N, ModifierKeys.Control, "PLINE"),
                    (Key.N, ModifierKeys.Control | ModifierKeys.Shift, "RECTANG"),
                    (Key.Delete, ModifierKeys.None, "MIRROR"),
                };

                foreach ((Key key, ModifierKeys mods, string expected) in cases)
                {
                    model.Escape();
                    Assert.True(Press(workspace, source, key, mods), expected);
                    Assert.Equal(expected, model.Session.Current?.Name);
                }

                // None of the built-in actions ran instead of the user's shortcuts.
                Assert.Equal(osnapBefore, model.Toggles.Single(t => t.Name == "OSNAP").IsOn);
                Assert.Equal(gridBefore, model.Toggles.Single(t => t.Name == "GRID").IsOn);
                Assert.Equal(orthoBefore, model.Toggles.Single(t => t.Name == "ORTHO").IsOn);
                Assert.Equal(snapBefore, model.Toggles.Single(t => t.Name == "SNAP").IsOn);
                Assert.Equal(polarBefore, model.Toggles.Single(t => t.Name == "POLAR").IsOn);
                Assert.Equal(otrackBefore, model.Toggles.Single(t => t.Name == "OTRACK").IsOn);
                Assert.Equal(entitiesAfterAdd, model.Document.EntityCount);
                Assert.False(openFired);
                Assert.False(saveAsFired);
                Assert.False(templateFired);
            });
        }

        [Fact]
        public void BuiltInKeys_RunWhenNoUserShortcutIsSet_AndF3TogglesSnapsAndRedoGuardStillHold()
        {
            MainViewModel model = Opened();
            AddLine(model);
            int entitiesWithLine = model.Document.EntityCount;

            // Remove the default rows for F3/F7-F11/Ctrl+Z/Y/S/Delete so none is set in Shortcuts.
            var cleared = new HashSet<string>(
                new[] { "F3", "F7", "F8", "F9", "F10", "F11", "Ctrl+Z", "Ctrl+Y", "Ctrl+S", "Delete" },
                StringComparer.OrdinalIgnoreCase
            );
            GlobalSettings settings = model.Settings.Clone();
            settings.SetShortcuts(settings.Aliases, settings.Keys.Where(p => !cleared.Contains(p.Key)));
            settings.F3TogglesSnaps = false;
            model.ApplySettings(settings);

            WithWorkspace(model, (workspace, source) =>
            {
                bool openFired = false;
                bool saveAsFired = false;
                bool templateFired = false;
                model.OpenRequested += (s, e) => openFired = true;
                model.SaveAsRequested += (s, e) => saveAsFired = true;
                model.ShowSelectTemplate = _ =>
                {
                    templateFired = true;
                    return false;
                };

                Keyboard.Focus(workspace.DrawingCanvas);

                // F3TogglesSnaps = false blocks F3 toggling OSNAP when unbound and also when bound to OSNAP.
                StatusToggleViewModel osnap = model.Toggles.Single(t => t.Name == "OSNAP");
                bool osnapStart = osnap.IsOn;
                Assert.False(Press(workspace, source, Key.F3, ModifierKeys.None));
                Assert.Equal(osnapStart, osnap.IsOn);

                GlobalSettings withDefaultF3 = model.Settings.Clone();
                withDefaultF3.SetShortcuts(
                    withDefaultF3.Aliases,
                    withDefaultF3.Keys.Concat(new[] { new KeyValuePair<string, string>("F3", "OSNAP") })
                );
                withDefaultF3.F3TogglesSnaps = false;
                model.ApplySettings(withDefaultF3);
                Assert.False(Press(workspace, source, Key.F3, ModifierKeys.None));
                Assert.Equal(osnapStart, osnap.IsOn);

                // F7 built-in fallback toggles GRID when cleared.
                StatusToggleViewModel grid = model.Toggles.Single(t => t.Name == "GRID");
                bool gridStart = grid.IsOn;
                Assert.True(Press(workspace, source, Key.F7, ModifierKeys.None));
                Assert.NotEqual(gridStart, grid.IsOn);

                // Ctrl+Z undoes, Ctrl+Y redoes, and Ctrl+Y with nothing to redo leaves a running command alone.
                Assert.True(Press(workspace, source, Key.Z, ModifierKeys.Control));
                Assert.Equal(entitiesWithLine - 1, model.Document.EntityCount);

                Assert.True(Press(workspace, source, Key.Y, ModifierKeys.Control));
                Assert.Equal(entitiesWithLine, model.Document.EntityCount);

                model.Execute("LINE");
                Assert.True(model.IsCommandRunning);
                Assert.True(Press(workspace, source, Key.Y, ModifierKeys.Control));
                Assert.True(model.IsCommandRunning);
                model.Escape();

                // Ctrl+O, Ctrl+Shift+S, Ctrl+Shift+N run their built-in actions when no user shortcut is set.
                Assert.True(Press(workspace, source, Key.O, ModifierKeys.Control));
                Assert.True(openFired);

                Assert.True(Press(workspace, source, Key.S, ModifierKeys.Control | ModifierKeys.Shift));
                Assert.True(saveAsFired);

                Assert.True(Press(workspace, source, Key.N, ModifierKeys.Control | ModifierKeys.Shift));
                Assert.True(templateFired);

                // Delete with nothing selected does not start ERASE; with a selection it erases.
                model.ClearSelection();
                Assert.True(Press(workspace, source, Key.Delete, ModifierKeys.None));
                Assert.False(model.IsCommandRunning);
                Assert.Equal(entitiesWithLine, model.Document.EntityCount);

                Assert.True(model.RunKey("Ctrl+A"));
                Assert.True(model.Document.Selection.Count > 0);
                Assert.True(Press(workspace, source, Key.Delete, ModifierKeys.None));
                Assert.Equal(0, model.Document.EntityCount);
            });
        }

        [Fact]
        public void InEditorRules_KeepCtrlZCtrlYDeleteAndMTextKeysInsideEditors_EvenWhenReassigned()
        {
            MainViewModel model = Opened();
            Dictionary<string, string> reassigned = model.Settings.Keys.ToDictionary(
                p => p.Key,
                p => p.Value,
                StringComparer.OrdinalIgnoreCase
            );
            reassigned["Ctrl+Z"] = "ZOOM";
            reassigned["Ctrl+Y"] = "PAN";
            reassigned["Delete"] = "MIRROR";
            reassigned["F7"] = "CIRCLE";
            GlobalSettings settings = model.Settings.Clone();
            settings.SetShortcuts(settings.Aliases, reassigned);
            model.ApplySettings(settings);

            WithWorkspace(model, (workspace, source) =>
            {
                // A TextBox other than CommandBox (TitleSearchBox): Ctrl+Z, Ctrl+Y and Delete stay in the editor.
                var searchBox = (TextBox)workspace.FindName("TitleSearchBox");
                Assert.NotNull(searchBox);
                Keyboard.Focus(searchBox);
                Assert.Same(searchBox, Keyboard.FocusedElement);

                Assert.False(Press(workspace, source, Key.Z, ModifierKeys.Control));
                Assert.False(Press(workspace, source, Key.Y, ModifierKeys.Control));
                Assert.False(Press(workspace, source, Key.Delete, ModifierKeys.None));
                Assert.False(model.IsCommandRunning);

                // CommandBox: Delete edits the command line instead of running the Delete shortcut.
                var commandBox = (TextBox)workspace.FindName("CommandBox");
                Assert.NotNull(commandBox);
                Keyboard.Focus(commandBox);
                Assert.Same(commandBox, Keyboard.FocusedElement);

                Assert.False(Press(workspace, source, Key.Delete, ModifierKeys.None));
                Assert.False(model.IsCommandRunning);

                // CadMTextEditBox: Ctrl+Z, Ctrl+Y, Delete and F7 stay out of workspace shortcuts and toggles.
                model.Execute("MTEXT");
                model.Execute("0,0");
                model.Execute("50,20");
                Pump(workspace);
                var mtextBox = (CadMTextEditBox)workspace.FindName("MTextEditorBox");
                Assert.NotNull(mtextBox);
                Assert.Equal(Visibility.Visible, mtextBox.Visibility);
                Keyboard.Focus(mtextBox);
                Assert.Same(mtextBox, Keyboard.FocusedElement);

                bool gridBefore = model.Toggles.Single(t => t.Name == "GRID").IsOn;
                Assert.False(Press(workspace, source, Key.Z, ModifierKeys.Control));
                Assert.False(Press(workspace, source, Key.Y, ModifierKeys.Control));
                Assert.False(Press(workspace, source, Key.Delete, ModifierKeys.None));
                Assert.False(Press(workspace, source, Key.F7, ModifierKeys.None));
                Assert.Equal("MTEXT", model.Session.Current?.Name);
                Assert.Equal(gridBefore, model.Toggles.Single(t => t.Name == "GRID").IsOn);
            });
        }

        [Fact]
        public void UserShortcutThatCannotRunOnStartScreen_FallsThroughToBuiltInKey()
        {
            MainViewModel model = Model();
            Assert.False(model.HasDocument);

            Dictionary<string, string> keys = model.Settings.Keys.ToDictionary(
                p => p.Key,
                p => p.Value,
                StringComparer.OrdinalIgnoreCase
            );
            keys["Ctrl+O"] = "OPEN";
            GlobalSettings settings = model.Settings.Clone();
            settings.SetShortcuts(settings.Aliases, keys);
            model.ApplySettings(settings);

            WithWorkspace(model, (workspace, source) =>
            {
                bool openFired = false;
                model.OpenRequested += (s, e) => openFired = true;

                Assert.True(Press(workspace, source, Key.O, ModifierKeys.Control));
                Assert.True(openFired);
            });
        }

        [Fact]
        public void UserShortcutNamingURedoOrQsaveOnAnotherKey_RunsCommandAsTyped()
        {
            MainViewModel model = Opened();
            AddLine(model);
            int entitiesAfterFirstLine = model.Document.EntityCount;

            Dictionary<string, string> keys = model.Settings.Keys.ToDictionary(
                p => p.Key,
                p => p.Value,
                StringComparer.OrdinalIgnoreCase
            );
            keys["F4"] = "U";
            keys["F6"] = "REDO";
            keys["Ctrl+Shift+K"] = "QSAVE";
            GlobalSettings settings = model.Settings.Clone();
            settings.SetShortcuts(settings.Aliases, keys);
            model.ApplySettings(settings);

            WithWorkspace(model, (workspace, source) =>
            {
                int committedViews = 0;
                model.CommitPendingView = () => committedViews++;

                Keyboard.Focus(workspace.DrawingCanvas);

                // F4 = U runs U as typed (no pending-view commit from Undo()), while default Ctrl+Z = U calls Undo().
                Assert.True(Press(workspace, source, Key.F4, ModifierKeys.None));
                Assert.Equal(entitiesAfterFirstLine - 1, model.Document.EntityCount);
                Assert.Equal(0, committedViews);

                Assert.True(model.Redo());
                committedViews = 0;
                Assert.True(Press(workspace, source, Key.Z, ModifierKeys.Control));
                Assert.Equal(entitiesAfterFirstLine - 1, model.Document.EntityCount);
                Assert.Equal(1, committedViews);

                // F6 = REDO runs REDO as typed: with nothing to redo during LINE, it cancels LINE instead of hitting
                // Ctrl+Y's built-in guard.
                Assert.True(model.Redo());
                model.Execute("LINE");
                Assert.True(model.IsCommandRunning);
                Assert.True(Press(workspace, source, Key.Y, ModifierKeys.Control));
                Assert.True(model.IsCommandRunning);

                Assert.True(Press(workspace, source, Key.F6, ModifierKeys.None));
                Assert.False(model.IsCommandRunning);
                Assert.Contains(model.History, line => line == "Command: REDO");

                // Ctrl+Shift+K = QSAVE runs QSAVE as typed: on a new untitled drawing with FILEDIA 0, it starts
                // command-line Save As prompts instead of invoking Save()'s SaveAsRequested path.
                bool saveAsFired = false;
                model.SaveAsRequested += (s, e) => saveAsFired = true;
                model.NewByShortcut();
                Pump(workspace);
                Assert.False(model.Document.HasFile);
                model.Execute("FILEDIA");
                model.Execute("0");
                Keyboard.Focus(workspace.DrawingCanvas);

                Assert.True(Press(workspace, source, Key.K, ModifierKeys.Control | ModifierKeys.Shift));
                Assert.False(saveAsFired);
                Assert.True(model.IsCommandRunning);
                Assert.Contains(model.History, line => line == "Command: QSAVE");
                model.Escape();
            });
        }

        // ---- UI-12: disabled Plot Style combo shows its tooltip (regression guard; PropertyCombo already sets ShowOnDisabled)

        /// <summary>
        /// Regression guard for UI-12: verifies the disabled Plot Style combo in Home › Properties slide-out keeps its
        /// tooltip via the shared PropertyCombo style's ToolTipService.ShowOnDisabled setter.
        /// </summary>
        [Fact]
        public void PlotStyleComboInPropertiesSlideOut_ShowsTooltipWhenDisabled()
        {
            MainViewModel model = Opened();

            WithWorkspace(model, (workspace, source) =>
            {
                RibbonPanel properties = Descendants(workspace)
                    .OfType<RibbonPanel>()
                    .Single(p => p.Title == "Properties");
                OpenSlideOut(properties);

                ComboBox plotStyle = Descendants(properties.SlideOut)
                    .OfType<ComboBox>()
                    .Single(c => AutomationProperties.GetName(c) == "Plot Style");

                Assert.False(plotStyle.IsEnabled);
                Assert.False(string.IsNullOrEmpty(plotStyle.ToolTip as string));
                Assert.True(ToolTipService.GetShowOnDisabled(plotStyle));
            });
        }
    }
}
