using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Review U6, the application menu, the quick access toolbar, the file tabs and the start screen: the drawing shown stays
    /// shown when other tabs are closed with Save, Drawing Utilities and Sheet Set in the application menu, New, Open and Save
    /// As Template ending the command running first, Redo with nothing to redo leaving a command alone, the New buttons saying
    /// QNEW, and Recent Documents keeping the order files were opened in.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ReviewU6FixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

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

        private MainViewModel FourFiles(out string[] paths)
        {
            paths = new[] { "a.dxf", "b.dxf", "c.dxf", "d.dxf" }
                .Select(name => _folder.Write(name, TestFiles.Room(out _, out _)))
                .ToArray();
            var model = new MainViewModel { IsFileListShown = true, DrawingsShowOpenOnly = false };

            foreach (string path in paths)
            {
                Assert.True(model.Open(path));
            }

            return model;
        }

        private MainViewModel Opened()
        {
            string room = _folder.Write("room-" + Guid.NewGuid().ToString("N") + ".dxf", TestFiles.Room(out _, out _));
            var model = new MainViewModel { IsFileListShown = true };
            Assert.True(model.Open(room));
            return model;
        }

        private static FileRowViewModel Row(MainViewModel model, string label) =>
            model.FileRows.Single(r => r.Label == label);

        private static void AddLine(MainViewModel model)
        {
            CadDocument document = model.Document;
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)))
                    )
                    .Succeeded
            );
        }

        private static void Run(MainViewModel model, FileRowViewModel row, string header)
        {
            CadMenuItemViewModel item = model.FileRowMenu(row).Single(i => i.Header == header);
            Assert.True(item.Command.CanExecute(null));
            item.Command.Execute(null);
        }

        /// <summary>LINE started and waiting at its next point, the first segment drawn.</summary>
        private static void LineWaiting(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("70,0");
            Assert.True(model.IsCommandRunning);
        }

        // ---- M1: the drawing shown stays shown

        [Fact]
        public void CloseSelectedDrawings_AnsweredSave_LeavesTheDrawingShownShown()
        {
            MainViewModel model = FourFiles(out _);
            model.Activate(Row(model, "b.dxf"));
            AddLine(model);
            model.Activate(Row(model, "c.dxf"));
            AddLine(model);
            model.Activate(Row(model, "d.dxf"));
            model.AskSaveAll = list => CadSaveChoice.Save;
            model.SelectFileRow(Row(model, "b.dxf"));
            model.SelectFileRow(Row(model, "c.dxf"), control: true);

            Run(model, Row(model, "c.dxf"), "Close Selected Drawings");

            Assert.Equal("d.dxf", model.Document.Title);
            Assert.False(Row(model, "b.dxf").IsOpen);
            Assert.False(Row(model, "c.dxf").IsOpen);
            Assert.True(Row(model, "a.dxf").IsOpen);
            Assert.Equal(4, CadDocument.Open(Row(model, "b.dxf").Path).EntityCount);
        }

        [Fact]
        public void CloseAllOtherDrawings_AnsweredSave_LeavesTheRowClickedShown()
        {
            MainViewModel model = FourFiles(out _);
            model.Activate(Row(model, "b.dxf"));
            AddLine(model);
            model.Activate(Row(model, "c.dxf"));
            AddLine(model);
            model.Activate(Row(model, "d.dxf"));
            model.AskSaveAll = list => CadSaveChoice.Save;

            Run(model, Row(model, "d.dxf"), "Close All Other Drawings");

            Assert.Equal("d.dxf", model.Document.Title);
            Assert.Single(model.FileRows, r => !r.IsHeader && r.IsOpen);
        }

        [Fact]
        public void CloseSelectedDrawings_WhereASaveFails_ClosesNone_AndLeavesTheDrawingShownShown()
        {
            MainViewModel model = FourFiles(out string[] paths);
            model.Activate(Row(model, "b.dxf"));
            AddLine(model);
            model.Activate(Row(model, "c.dxf"));
            AddLine(model);
            model.Activate(Row(model, "d.dxf"));
            model.AskSaveAll = list => CadSaveChoice.Save;
            model.SelectFileRow(Row(model, "b.dxf"));
            model.SelectFileRow(Row(model, "c.dxf"), control: true);
            File.SetAttributes(paths[2], FileAttributes.ReadOnly);

            try
            {
                Run(model, Row(model, "c.dxf"), "Close Selected Drawings");
            }
            finally
            {
                File.SetAttributes(paths[2], FileAttributes.Normal);
            }

            Assert.True(Row(model, "b.dxf").IsOpen);
            Assert.True(Row(model, "c.dxf").IsOpen);
            Assert.Equal("d.dxf", model.Document.Title);
        }

        // ---- M2: Drawing Utilities and Sheet Set in the application menu

        [Fact]
        public void TheAppMenu_HasDrawingUtilitiesBetweenPrintAndClose_InAutoCadsOrder()
        {
            AppMenuViewModel menu = Opened().CreateAppMenu();

            Assert.Equal(
                new[]
                {
                    "New",
                    "Open",
                    "Save",
                    "Save As",
                    "",
                    "Import",
                    "Export",
                    "Print",
                    "Drawing Utilities",
                    "",
                    "Close",
                },
                menu.Items.Select(i => i.Name)
            );
            AppMenuItemViewModel utilities = menu.Items.Single(i => i.Key == "utilities");
            Assert.Equal(
                new[]
                {
                    "Drawing Properties",
                    "Units",
                    "Audit",
                    "Status",
                    "Purge",
                    "Recover",
                    "Open the Drawing Recovery Manager",
                },
                utilities.Items.Select(i => i.Name)
            );
            Assert.All(utilities.Items, i => Assert.True(i.IsEnabled));
            Assert.All(utilities.Items, i => Assert.False(string.IsNullOrWhiteSpace(i.Description)));
            menu.ShownItem = utilities;
            Assert.Equal("Drawing utilities: properties, units, audit, status, purge and recovery", menu.ShownTitle);
        }

        [Fact]
        public void EachEntryOfDrawingUtilities_RunsItsCommand()
        {
            string[] commands = { "DWGPROPS", "UNITS", "AUDIT", "STATUS", "PURGE", "RECOVER", "DRAWINGRECOVERY" };

            for (int i = 0; i < commands.Length; i++)
            {
                MainViewModel model = Opened();
                AppMenuViewModel menu = model.CreateAppMenu();

                menu.Choose(menu.Items.Single(m => m.Key == "utilities").Items[i]);

                Assert.Contains("Command: " + commands[i], model.History);
            }
        }

        [Fact]
        public void DrawingUtilities_WithNoDrawing_LeavesRecoverAndDrawingRecoveryEnabledAndOthersGrey()
        {
            AppMenuViewModel start = new MainViewModel().CreateAppMenu();

            AppMenuItemViewModel utilities = start.Items.Single(i => i.Key == "utilities");

            Assert.True(utilities.IsEnabled);
            Assert.True(utilities.Items.Single(i => i.Name == "Recover").IsEnabled);
            Assert.True(utilities.Items.Single(i => i.Name == "Open the Drawing Recovery Manager").IsEnabled);
            foreach (string grey in new[] { "Drawing Properties", "Units", "Audit", "Status", "Purge" })
            {
                Assert.False(utilities.Items.Single(i => i.Name == grey).IsEnabled);
            }
        }

        [Fact]
        public void NewAndOpen_ListSheetSetAfterDrawing_AndRunNewSheetSetAndOpenSheetSet()
        {
            MainViewModel model = Opened();
            AppMenuViewModel menu = model.CreateAppMenu();
            AppMenuItemViewModel make = menu.Items.Single(i => i.Key == "new");
            AppMenuItemViewModel open = menu.Items.Single(i => i.Key == "open");

            Assert.Equal(new[] { "Drawing", "Sheet Set" }, make.Items.Select(i => i.Name));
            Assert.Equal(new[] { "Drawing", "Sheet Set" }, open.Items.Select(i => i.Name));
            Assert.True(make.Items[1].IsEnabled);
            Assert.True(open.Items[1].IsEnabled);

            menu.Choose(make.Items[1]);
            Assert.Contains("Command: NEWSHEETSET", model.History);

            model = Opened();
            menu = model.CreateAppMenu();
            menu.Choose(menu.Items.Single(i => i.Key == "open").Items[1]);
            Assert.Contains("Command: OPENSHEETSET", model.History);
        }

        // ---- L3: New, Open and Save As Template end the command running first

        [Fact]
        public void NewDrawing_OfTheMenu_EndsTheCommandRunningBeforeSelectTemplate()
        {
            MainViewModel model = Opened();
            LineWaiting(model);
            bool running = true;
            model.ShowSelectTemplate = dialog =>
            {
                running = model.IsCommandRunning;
                return false;
            };

            AppMenuViewModel menu = model.CreateAppMenu();
            menu.Choose(menu.Items.Single(i => i.Key == "new").Items[0]);

            Assert.False(running);
            Assert.Contains(model.History, line => line.EndsWith("*Cancel*", StringComparison.Ordinal));
        }

        [Fact]
        public void OpenCommand_OfTheMenuAndTheQuickAccessBar_EndsTheCommandRunningBeforeTheDialog()
        {
            MainViewModel model = Opened();
            bool running = true;
            model.OpenRequested += (sender, e) => running = model.IsCommandRunning;

            LineWaiting(model);
            AppMenuViewModel menu = model.CreateAppMenu();
            menu.Choose(menu.Items.Single(i => i.Key == "open").Items[0]);
            Assert.False(running);
            Assert.Contains(model.History, line => line.EndsWith("*Cancel*", StringComparison.Ordinal));

            running = true;
            LineWaiting(model);
            model.OpenCommand.Execute(null);
            Assert.False(running);
            Assert.False(model.IsCommandRunning);
        }

        [Fact]
        public void SaveAsDrawingTemplate_EndsTheCommandRunningBeforeTheDialog()
        {
            MainViewModel model = Opened();
            bool running = true;
            model.SaveAsRequested += (sender, e) => running = model.IsCommandRunning;
            LineWaiting(model);

            AppMenuViewModel menu = model.CreateAppMenu();
            menu.Choose(menu.Items.Single(i => i.Key == "saveas").Items.Single(i => i.Name == "Drawing Template"));

            Assert.False(running);
            Assert.Contains(model.History, line => line.EndsWith("*Cancel*", StringComparison.Ordinal));
        }

        // ---- L4: Redo with nothing to redo

        [Fact]
        public void RedoWithNothingToRedo_DoesNotEndTheCommandRunning()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,200");
            Assert.True(model.IsCommandRunning);

            Assert.False(model.Redo());

            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain("Nothing to redo", model.History);
        }

        [Fact]
        public void RedoWhereTheLineHasDrawnASegmentAfterAnUndo_DoesNotEndTheLine_AndTheButtonIsGrey()
        {
            MainViewModel model = Opened();
            AddLine(model);
            Assert.True(model.Undo());
            Assert.True(model.RedoCommand.CanExecute(null));
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("70,0");
            Assert.True(model.IsCommandRunning);

            // The segment drawn is in the command's open group: ending it would forget the step undone.
            Assert.False(model.RedoCommand.CanExecute(null));
            Assert.False(model.Redo());

            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History, line => line.Contains("Nothing to redo"));
            Assert.DoesNotContain(model.History, line => line.EndsWith("*Cancel*", StringComparison.Ordinal));
        }

        [Fact]
        public void RedoWhereTheLineHasDrawnNothingYetAfterAnUndo_StillEndsTheLine_AndFindsNothingToRedo()
        {
            MainViewModel model = Opened();
            AddLine(model);
            int objects = model.Document.EntityCount;
            Assert.True(model.Undo());
            model.Execute("LINE");
            Assert.True(model.IsCommandRunning);
            Assert.True(model.RedoCommand.CanExecute(null));
            Assert.False(model.Redo());
            Assert.False(model.IsCommandRunning);

            // The LINE that Redo ended is a step of no edits (AutoCAD 2021 makes one of every command, and in its console Esc and
            // MREDO 1 on one line say "Nothing to redo" after it): the step undone is forgotten.
            Assert.Equal(objects - 1, model.Document.EntityCount);
            Assert.Contains("Nothing to redo", model.History);
        }

        [Fact]
        public void UndoWhereTheLineHasDrawnNothingYet_EndsTheLine_TakesItsStepBack_AndSaysSo()
        {
            MainViewModel model = Opened();
            AddLine(model);
            int objects = model.Document.EntityCount;
            model.Execute("LINE");
            Assert.True(model.IsCommandRunning);

            // The LINE ended is a step of no edits (AutoCAD 2021 makes one of every command), and the Undo takes that one back: it
            // took a step, so it says true, though the step on top of the list is the one that was there before.
            CadUndoStep before = model.Document.NextUndo;
            Assert.True(model.Undo());
            Assert.False(model.IsCommandRunning);
            Assert.Same(before, model.Document.NextUndo);
            Assert.Equal(objects, model.Document.EntityCount);
        }

        [Fact]
        public void TheRedoButton_IsOnlyOnWhereThereIsAStepToRedo()
        {
            MainViewModel model = Opened();
            Assert.False(model.RedoCommand.CanExecute(null));
            int raised = 0;
            model.RedoCommand.CanExecuteChanged += (sender, e) => raised++;

            AddLine(model);
            Assert.False(model.RedoCommand.CanExecute(null));

            Assert.True(model.Undo());
            Assert.True(model.RedoCommand.CanExecute(null));
            Assert.True(raised > 0);

            Assert.True(model.Redo());
            Assert.False(model.RedoCommand.CanExecute(null));

            // Another drawing shown has its own list.
            model.Undo();
            Assert.True(model.RedoCommand.CanExecute(null));
            string other = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(other));
            Assert.False(model.RedoCommand.CanExecute(null));
            model.Activate(model.FileRows.Single(r => r.Label != null && r.Label.StartsWith("room-")));
            Assert.True(model.RedoCommand.CanExecute(null));
        }

        [Fact]
        public void TwoCtrlZThenTwoCtrlY_AndRedoButton_RestoreBothLinesViaMredoOne_WhileTypedRedoKeepsRule()
        {
            MainViewModel model = Opened();
            int initial = model.Document.EntityCount;

            AddLine(model);
            AddLine(model);
            Assert.Equal(initial + 2, model.Document.EntityCount);

            // Two Ctrl+Z then two Ctrl+Y restore both lines and clear HasStepsToRedo.
            Assert.True(model.RunKey("Ctrl+Z"));
            Assert.True(model.RunKey("Ctrl+Z"));
            Assert.Equal(initial, model.Document.EntityCount);
            Assert.True(model.Document.HasStepsToRedo);
            Assert.True(model.RedoCommand.CanExecute(null));

            Assert.True(model.RunKey("Ctrl+Y"));
            Assert.Equal(initial + 1, model.Document.EntityCount);
            Assert.True(model.Document.HasStepsToRedo);
            Assert.True(model.RedoCommand.CanExecute(null));

            Assert.True(model.RunKey("Ctrl+Y"));
            Assert.Equal(initial + 2, model.Document.EntityCount);
            Assert.False(model.Document.HasStepsToRedo);
            Assert.False(model.RedoCommand.CanExecute(null));

            // The Redo QAT/ribbon button uses the same MREDO 1 path.
            model.UndoCommand.Execute(null);
            model.UndoCommand.Execute(null);
            Assert.Equal(initial, model.Document.EntityCount);
            model.RedoCommand.Execute(null);
            Assert.Equal(initial + 1, model.Document.EntityCount);
            model.RedoCommand.Execute(null);
            Assert.Equal(initial + 2, model.Document.EntityCount);
            Assert.False(model.Document.HasStepsToRedo);

            // Typed REDO still follows AutoCAD's one-batch rule.
            model.Execute("U");
            model.Execute("U");
            model.Execute("REDO");
            Assert.Equal(initial + 1, model.Document.EntityCount);
            model.Execute("REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", model.History.Last());
            Assert.Equal(initial + 1, model.Document.EntityCount);
        }

        [Fact]
        public void NewFromTemplateCommand_EndsTheCommandRunningBeforeSelectTemplate()
        {
            MainViewModel model = Opened();
            LineWaiting(model);
            bool running = true;
            model.ShowSelectTemplate = dialog =>
            {
                running = model.IsCommandRunning;
                return false;
            };

            model.NewFromTemplateCommand.Execute(null);

            Assert.False(running);
        }

        [Fact]
        public void CtrlO_CtrlShiftS_AndCtrlShiftN_EndTheCommandRunningBeforeTheirDialogs()
        {
            OnSta(() =>
            {
                MainViewModel model = Opened();
                var workspace = new CadWorkspace { DataContext = model };

                using (
                    var source = new HwndSource(
                        new HwndSourceParameters("ReviewU6FixesTests")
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

                        // The workspace's own dialogs go: each request and Select Template is answered in code.
                        LetGoOfTheRequests(model);
                        bool openRunning = true;
                        bool saveAsRunning = true;
                        bool templateRunning = true;
                        model.OpenRequested += (sender, e) => openRunning = model.IsCommandRunning;
                        model.SaveAsRequested += (sender, e) => saveAsRunning = model.IsCommandRunning;
                        model.ShowSelectTemplate = dialog =>
                        {
                            templateRunning = model.IsCommandRunning;
                            return false;
                        };

                        LineWaiting(model);
                        Assert.True(Press(workspace, source, Key.O, ModifierKeys.Control));
                        Assert.False(openRunning);

                        LineWaiting(model);
                        Assert.True(Press(workspace, source, Key.S, ModifierKeys.Control | ModifierKeys.Shift));
                        Assert.False(saveAsRunning);

                        LineWaiting(model);
                        Assert.True(Press(workspace, source, Key.N, ModifierKeys.Control | ModifierKeys.Shift));
                        Assert.False(templateRunning);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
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
                state[0x11] = state[0xA2] = control;
                state[0x10] = state[0xA0] = shift;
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

        // ---- L5: the New buttons name QNEW

        [Fact]
        public void TheNewButtons_SayQnew_NotAnEmptyDrawing()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                LetGoOfTheWindow(model);
                var workspace = new CadWorkspace { DataContext = model };
                try
                {
                    Layout(workspace, 1600);
                    Pump(workspace);
                    List<ButtonBase> buttons = Descendants(workspace)
                        .OfType<ButtonBase>()
                        .Where(b => ReferenceEquals(b.Command, model.NewCommand))
                        .ToList();

                    // The quick access New and the start screen's.
                    Assert.Equal(2, buttons.Count);
                    Assert.All(buttons, b => Assert.Contains("(QNEW)", b.ToolTip.ToString()));
                    Assert.All(buttons, b => Assert.DoesNotContain("empty", b.ToolTip.ToString()));
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        // ---- L1: Recent Documents in the order opened

        [Fact]
        public void FilesOpenedAtTheSameInstant_ListTheLastOpenedFirst()
        {
            var settings = new GlobalSettings();
            DateTime instant = new DateTime(2026, 12, 1, 10, 45, 12, DateTimeKind.Utc);

            settings.NoteFileOpened(@"D:\Plans\zeta.dxf", instant);
            settings.NoteFileOpened(@"D:\Plans\alpha.dxf", instant);
            settings.NoteFileOpened(@"D:\Plans\mid.dxf", instant);

            Assert.Equal(
                new[] { @"D:\Plans\mid.dxf", @"D:\Plans\alpha.dxf", @"D:\Plans\zeta.dxf" },
                settings.RecentFiles.Select(f => f.Path)
            );
        }

        [Fact]
        public void FilesNotedWithDifferentTimes_KeepTheirDates_EvenWhereTheLaterNotedIsOlder()
        {
            var settings = new GlobalSettings();
            DateTime instant = new DateTime(2026, 12, 1, 10, 45, 12, DateTimeKind.Utc);

            // The command line of the app notes its files so: the first is the newest.
            settings.NoteFileOpened(@"D:\Plans\z.dxf", instant);
            settings.NoteFileOpened(@"D:\Plans\a.dxf", instant.AddHours(-1));

            Assert.Equal(new[] { @"D:\Plans\z.dxf", @"D:\Plans\a.dxf" }, settings.RecentFiles.Select(f => f.Path));
            Assert.Equal(instant, settings.RecentFiles[0].Opened);
            Assert.Equal(instant.AddHours(-1), settings.RecentFiles[1].Opened);
        }
    }
}
