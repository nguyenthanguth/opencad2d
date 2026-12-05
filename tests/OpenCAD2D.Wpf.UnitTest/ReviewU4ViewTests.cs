using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonWave4Harness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The faults the review of Parametric, View and Manage against AutoCAD 2021 found (U4), each tried through the control or the
    /// view model it is bound to, with no window: Restore of Model Viewports that asked for a name, the Model Viewports controls
    /// that stayed on in a layout, the UCS icon that U did not give back, New View that left the View Manager open, and Run
    /// Script that ended the command running.
    /// </summary>
    public sealed class ReviewU4ViewTests : IDisposable
    {
        private const double Wide = 3000;

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.SetCanvasSize(1000, 600);
            return model;
        }

        // ---- M1: Restore toggles between one viewport and the last configuration

        [Fact]
        public void RestoreOfModelViewports_WithThreeTilesGoesToOne_AndAgainBackToThree_AskingForNoName()
        {
            OnTab(
                m => m.ViewTab,
                Wide,
                (model, workspace, strip) =>
                {
                    RibbonPanel viewports = Panel(strip, "Model Viewports");
                    List<FrameworkElement> controls = BodyControls(viewports);
                    var configuration = (ButtonBase)controls[0];
                    var restore = (ButtonBase)controls[3];
                    Assert.Equal("Restore", NameOf(restore));

                    Pick(MenuOf(SplitArrowOf(configuration)).Single(i => Norm(i) == "Three: Right"));
                    model.Escape();
                    Assert.Equal(3, model.Document.TiledViewports.Tiles.Count);

                    Click(restore);

                    Assert.False(model.IsCommandRunning, "Restore waits at: " + model.Prompt);
                    Assert.Single(model.Document.TiledViewports.Tiles);

                    Click(restore);

                    Assert.False(model.IsCommandRunning, "Restore waits at: " + model.Prompt);
                    Assert.Equal(3, model.Document.TiledViewports.Tiles.Count);
                }
            );
        }

        // ---- M2: the Model Viewports controls are for model space only

        [Fact]
        public void TheModelViewportsControls_AreOffOnALayoutTab_AndOnAgainInModel()
        {
            OnTab(
                m => m.ViewTab,
                Wide,
                (model, workspace, strip) =>
                {
                    RibbonPanel viewports = Panel(strip, "Model Viewports");
                    List<FrameworkElement> controls = BodyControls(viewports);
                    var configuration = (ButtonBase)controls[0];
                    ButtonBase arrow = SplitArrowOf(configuration);
                    List<MenuItem> items = MenuOf(arrow);
                    Assert.All(controls, c => Assert.True(c.IsEnabled, NameOf(c) + " is off in model space."));
                    Assert.All(items, i => Assert.True(i.IsEnabled, i.Header + " is off in model space."));

                    model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));
                    Pump(workspace);

                    Assert.False(model.IsModelSpace);
                    Assert.All(controls, c => Assert.False(c.IsEnabled, NameOf(c) + " is on in a layout."));
                    Assert.False(arrow.IsEnabled);
                    Assert.All(items, i => Assert.False(i.IsEnabled, i.Header + " is on in a layout."));
                    Assert.False(model.ViewportConfigurationCommand.CanExecute("-VPORTS 2 Vertical"));
                    Assert.False(model.NamedViewportsCommand.CanExecute(null));

                    // Pressed all the same (a command run from a script or a key), nothing starts: no MVIEW prompt is left waiting.
                    model.ViewportConfigurationCommand.Execute("-VPORTS 2 Vertical");

                    Assert.False(model.IsCommandRunning, "A command waits at: " + model.Prompt);

                    model.SelectSpace(model.Document.Spaces.Single(s => s.IsModel));
                    Pump(workspace);

                    Assert.True(model.IsModelSpace);
                    Assert.All(controls, c => Assert.True(c.IsEnabled, NameOf(c) + " stayed off back in model."));
                    Assert.True(arrow.IsEnabled);
                    Assert.All(items, i => Assert.True(i.IsEnabled, i.Header + " stayed off back in model."));
                    Assert.True(model.ViewportConfigurationCommand.CanExecute("-VPORTS 2 Vertical"));
                    Assert.True(model.NamedViewportsCommand.CanExecute(null));
                }
            );
        }

        [Fact]
        public void TheModelViewportsControls_AreOffWithNoDrawingOpen()
        {
            var model = new MainViewModel();

            Assert.False(model.ViewportConfigurationCommand.CanExecute("-VPORTS 2 Vertical"));
            Assert.False(model.NamedViewportsCommand.CanExecute(null));
        }

        // ---- L1: U gives the UCS icon back

        [Fact]
        public void TheUcsIconToggle_IsUndoneByU_AndRedoneByRedo()
        {
            MainViewModel model = Opened();
            Assert.True(model.IsUcsIconOn);

            model.IsUcsIconOn = false;
            Assert.False(model.IsUcsIconOn);
            Assert.True(model.Undo());

            Assert.True(model.IsUcsIconOn);

            Assert.True(model.Redo());

            Assert.False(model.IsUcsIconOn);
        }

        [Fact]
        public void EachUcsIconToggle_IsOneUndoStep_AndUcsiconTypedIsOneToo()
        {
            MainViewModel model = Opened();

            model.IsUcsIconOn = false;
            model.IsUcsIconOn = true;
            model.Execute("UCSICON");
            model.Execute("OFF");
            Assert.False(model.IsUcsIconOn);

            Assert.True(model.Undo());
            Assert.True(model.IsUcsIconOn);
            Assert.True(model.Undo());
            Assert.False(model.IsUcsIconOn);
            Assert.True(model.Undo());
            Assert.True(model.IsUcsIconOn);
        }

        [Fact]
        public void TheUcsIconOrigin_IsUndoneByU()
        {
            MainViewModel model = Opened();
            Assert.True(model.Document.Ucs.IconAtOrigin);

            model.Execute("UCSICON");
            model.Execute("N");
            Assert.False(model.Document.Ucs.IconAtOrigin);

            Assert.True(model.Undo());

            Assert.True(model.Document.Ucs.IconAtOrigin);
        }

        [Fact]
        public void TheUcsIconStaysOff_WhenALineAfterItIsUndone()
        {
            MainViewModel model = Opened();
            model.IsUcsIconOn = false;
            model.Execute("LINE");
            model.Execute("0,0");
            model.Execute("100,0");
            model.Execute(string.Empty);
            Assert.False(model.IsCommandRunning);

            Assert.True(model.Undo());

            Assert.False(model.IsUcsIconOn);
        }

        // ---- L3: New View shows New View alone

        [Fact]
        public void NewView_OfTheRibbon_ClosesTheViewManagerAfterOk_AndTheViewIsKept()
        {
            MainViewModel model = Opened();
            int shown = 0;
            bool closes = false;
            model.ShowViewManager = dialog =>
            {
                shown++;
                Assert.True(dialog.Request.IsNewViewOpen);
                dialog.ShowNewView = view =>
                {
                    view.ViewName = "Core";
                    Assert.True(view.Ok());
                    return false;
                };
                closes = dialog.New();
                return true;
            };

            model.NewViewCommand.Execute(null);

            Assert.True(closes, "The View Manager is left open behind New View.");
            Assert.Equal(1, shown);
            Assert.False(model.IsCommandRunning);
            Assert.True(model.Document.Database.ViewTable.Has("Core"));
        }

        [Fact]
        public void NewView_OfTheRibbon_CancelledClosesTheViewManagerToo_AndSavesNothing()
        {
            MainViewModel model = Opened();
            bool closes = false;
            model.ShowViewManager = dialog =>
            {
                dialog.ShowNewView = view =>
                {
                    view.Cancel();
                    return false;
                };
                closes = dialog.New();
                return true;
            };

            model.NewViewCommand.Execute(null);

            Assert.True(closes);
            Assert.False(model.IsCommandRunning);
            Assert.False(model.Document.Database.ViewTable.Has("Core"));
        }

        [Fact]
        public void NewView_OfTheRibbonAfterItsDefineWindow_ClosesTheViewManagerAfterOk()
        {
            MainViewModel model = Opened();
            int shown = 0;
            bool closes = false;
            model.ShowViewManager = dialog =>
            {
                shown++;

                if (shown == 1)
                {
                    dialog.ShowNewView = view =>
                    {
                        view.ViewName = "Core";
                        view.Pick();
                        return true;
                    };
                    Assert.True(dialog.New());
                    return true;
                }

                Assert.True(dialog.Request.IsNewViewOpen);
                dialog.ShowNewView = view =>
                {
                    Assert.True(view.Ok());
                    return false;
                };
                closes = dialog.New();
                return true;
            };

            model.NewViewCommand.Execute(null);
            model.Execute("0,0");
            model.Execute("1000,500");

            Assert.True(closes, "The View Manager is left open after the Define window.");
            Assert.Equal(2, shown);
            Assert.False(model.IsCommandRunning);
            Assert.True(model.Document.Database.ViewTable.Has("Core"));
        }

        [Fact]
        public void NewView_OfTheViewManagersOwnButton_LeavesTheViewManagerOpen()
        {
            MainViewModel model = Opened();
            bool closes = true;
            model.ShowViewManager = dialog =>
            {
                Assert.False(dialog.Request.IsNewViewOpen);
                dialog.ShowNewView = view =>
                {
                    view.ViewName = "Core";
                    Assert.True(view.Ok());
                    return false;
                };
                closes = dialog.New();
                dialog.Cancel();
                return true;
            };

            model.Execute("VIEW");

            Assert.False(closes);
        }

        // ---- L4: Run Script is transparent

        [Fact]
        public void RunScriptPressedAtLinesNextPoint_ReadsTheScriptInsideTheLine()
        {
            MainViewModel model = Opened();
            string script = _folder.WriteText("points.scr", "1000,500\n\n");
            model.Execute("LINE");
            model.Execute("0,500");
            Assert.StartsWith("Specify next point", model.Prompt);

            model.StartCommandCommand.Execute("SCRIPT");

            Assert.True(model.IsCommandRunning);
            Assert.Contains("script file name", model.Prompt, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(model.History, l => l.Contains("*Cancel*"));

            int before = model.Document.ModelSpace.Block.OfType<DxfLine>().Count();
            model.Execute(script);

            Assert.False(model.IsCommandRunning, "The LINE waits at: " + model.Prompt);
            Assert.Equal(before + 1, model.Document.ModelSpace.Block.OfType<DxfLine>().Count());
            DxfLine line = model.Document.ModelSpace.Block.OfType<DxfLine>().Last();
            Assert.Equal(0.0, line.StartPoint.X, 6);
            Assert.Equal(500.0, line.StartPoint.Y, 6);
            Assert.Equal(1000.0, line.EndPoint.X, 6);
            Assert.Equal(500.0, line.EndPoint.Y, 6);
        }

        [Fact]
        public void RunScriptPressedAtLinesNextPoint_AnsweredEnterWithNoFile_GoesBackToTheLine()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            Assert.False(model.Document.HasFile);
            model.Execute("LINE");
            model.Execute("0,500");

            model.StartCommandCommand.Execute("SCRIPT");
            Assert.StartsWith(">>Enter script file name", model.Prompt);
            model.Execute(string.Empty);

            Assert.True(model.IsCommandRunning, "The LINE ended.");
            Assert.StartsWith("Specify next point", model.Prompt);
            Assert.DoesNotContain(model.History, l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void RunScriptPressedAtLinesNextPoint_AndEscAtTheFileName_EndsBothTheScriptAndTheLine()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,500");

            model.StartCommandCommand.Execute("SCRIPT");
            model.Escape();

            Assert.False(model.IsCommandRunning);
        }

        [Fact]
        public void RunScriptWithNoCommandRunning_AsksForTheFile_AndTheScriptIsReadAtTheCommandPrompt()
        {
            MainViewModel model = Opened();
            string script = _folder.WriteText("one.scr", "LINE\n0,0\n100,0\n\n");
            int before = model.Document.ModelSpace.Block.OfType<DxfLine>().Count();

            model.StartCommandCommand.Execute("SCRIPT");
            Assert.True(model.IsCommandRunning);
            model.Execute(script);

            Assert.False(model.IsCommandRunning);
            Assert.Equal(before + 1, model.Document.ModelSpace.Block.OfType<DxfLine>().Count());
        }

        [Fact]
        public void ScriptTypedWithAnApostropheAtLinesNextPoint_IsTransparentToo()
        {
            MainViewModel model = Opened();
            string script = _folder.WriteText("points.scr", "1000,500\n\n");
            model.Execute("LINE");
            model.Execute("0,500");

            model.Execute("'SCRIPT");
            model.Execute(script);

            Assert.False(model.IsCommandRunning, "The LINE waits at: " + model.Prompt);
        }

        // ---- A script that calls another replaces the one running, and one that calls itself stops

        private string Scr(string name) => System.IO.Path.Combine(_folder.FullPath, name);

        private static int Count<T>(MainViewModel model) => model.Document.ModelSpace.Block.OfType<T>().Count();

        [Fact]
        public void AScriptThatCallsAnother_IsReplacedByIt_AndItsOwnRestIsNotRead()
        {
            MainViewModel model = Opened();
            _folder.WriteText("b.scr", "LINE\n0,0\n10,0\n\n");
            string a = _folder.WriteText("a.scr", "SCRIPT " + Scr("b.scr") + "\nCIRCLE\n0,0\n5\n");
            int lines = Count<DxfLine>(model);
            int circles = Count<DxfCircle>(model);

            model.Execute("SCRIPT");
            model.Execute(a);

            Assert.False(model.IsCommandRunning, "A command waits at: " + model.Prompt);
            Assert.Equal(lines + 1, Count<DxfLine>(model));
            Assert.Equal(circles, Count<DxfCircle>(model));
        }

        [Fact]
        public void AScriptThatCallsItself_RunsAtMostOneHundredTimes_AndSaysItStopped()
        {
            MainViewModel model = Opened();
            string a = Scr("a.scr");
            _folder.WriteText("a.scr", "CIRCLE\n0,0\n5\nSCRIPT " + a + "\n");
            int circles = Count<DxfCircle>(model);

            model.Execute("SCRIPT");
            model.Execute(a);

            Assert.False(model.IsCommandRunning, "A command waits at: " + model.Prompt);
            Assert.Equal(circles + 100, Count<DxfCircle>(model));
            Assert.Contains(model.History, l => l.StartsWith("Script stopped: ", StringComparison.Ordinal));
        }

        [Fact]
        public void AScriptThatCallsItselfTransparently_StopsToo_AndTheLineIsStillWaiting()
        {
            MainViewModel model = Opened();
            string a = Scr("a.scr");
            _folder.WriteText("a.scr", "'SCRIPT " + a + "\n");
            model.Execute("LINE");
            model.Execute("0,500");

            model.Execute("'SCRIPT");
            model.Execute(a);

            Assert.True(model.IsCommandRunning);
            Assert.StartsWith("Specify next point", model.Prompt);
            Assert.Contains(model.History, l => l.StartsWith("Script stopped: ", StringComparison.Ordinal));
        }

        [Fact]
        public void AScriptThatCallsAnotherTransparently_ReplacesTheOneRunning()
        {
            MainViewModel model = Opened();
            _folder.WriteText("b.scr", "10,500\n\n");
            string a = _folder.WriteText("a.scr", "'SCRIPT " + Scr("b.scr") + "\n20,500\n");
            model.Execute("LINE");
            model.Execute("0,500");
            int lines = Count<DxfLine>(model);

            model.Execute("'SCRIPT");
            model.Execute(a);

            Assert.False(model.IsCommandRunning, "A command waits at: " + model.Prompt);
            Assert.Equal(lines + 1, Count<DxfLine>(model));
        }

        // ---- UCSMAN's icon boxes are one undo step

        [Fact]
        public void UcsmanWithOnlyTheIconBoxCleared_IsOneStepUndoneByU()
        {
            MainViewModel model = Opened();
            model.ShowUcsManager = dialog =>
            {
                dialog.IsSettingsTab = true;
                dialog.IconOn = false;
                Assert.True(dialog.Accept());
                return true;
            };

            model.Execute("UCSMAN");

            Assert.False(model.IsUcsIconOn);
            Assert.Equal("UCSMAN", model.Document.NextUndo.Name);
            Assert.True(model.Undo());
            Assert.True(model.IsUcsIconOn);
            Assert.True(model.Redo());
            Assert.False(model.IsUcsIconOn);
        }

        [Fact]
        public void UcsmanSettingsBoxes_SelectableSaveWithViewportAndFollow_AreOneStepUndoneByU()
        {
            MainViewModel model = Opened();
            Assert.True(model.Document.Ucs.IconSelectable);
            Assert.True(model.Document.Ucs.SaveWithViewport);
            Assert.False(model.Document.Ucs.FollowToPlan);

            model.ShowUcsManager = dialog =>
            {
                dialog.IsSettingsTab = true;
                dialog.IconSelectable = false;
                dialog.SaveWithViewport = false;
                dialog.FollowToPlan = true;
                Assert.True(dialog.Accept());
                return true;
            };

            model.Execute("UCSMAN");

            Assert.False(model.Document.Ucs.IconSelectable);
            Assert.False(model.Document.Ucs.SaveWithViewport);
            Assert.True(model.Document.Ucs.FollowToPlan);
            Assert.Equal("UCSMAN", model.Document.NextUndo.Name);

            Assert.True(model.Undo());
            Assert.True(model.Document.Ucs.IconSelectable);
            Assert.True(model.Document.Ucs.SaveWithViewport);
            Assert.False(model.Document.Ucs.FollowToPlan);

            Assert.True(model.Redo());
            Assert.False(model.Document.Ucs.IconSelectable);
            Assert.False(model.Document.Ucs.SaveWithViewport);
            Assert.True(model.Document.Ucs.FollowToPlan);
        }

        [Fact]
        public void SetvarUcsSelectModeUcsVpAndUcsFollow_UndoAsSetvarMatchingAutoCad()
        {
            MainViewModel model = Opened();

            model.Execute("SETVAR");
            model.Execute("UCSVP");
            model.Execute("0");
            Assert.False(model.Document.Ucs.SaveWithViewport);
            Assert.Equal("SETVAR", model.Document.NextUndo.Name);

            model.Execute("SETVAR");
            model.Execute("UCSFOLLOW");
            model.Execute("1");
            Assert.True(model.Document.Ucs.FollowToPlan);
            Assert.Equal("SETVAR", model.Document.NextUndo.Name);

            model.Execute("SETVAR");
            model.Execute("UCSSELECTMODE");
            model.Execute("0");
            Assert.False(model.Document.Ucs.IconSelectable);
            Assert.Equal("SETVAR", model.Document.NextUndo.Name);

            // AutoCAD 2021 probeB: three Us undo UCSSELECTMODE, then UCSFOLLOW, then UCSVP.
            model.Execute("U");
            Assert.True(model.Document.Ucs.IconSelectable);
            Assert.True(model.Document.Ucs.FollowToPlan);
            Assert.False(model.Document.Ucs.SaveWithViewport);

            model.Execute("U");
            Assert.True(model.Document.Ucs.IconSelectable);
            Assert.False(model.Document.Ucs.FollowToPlan);
            Assert.False(model.Document.Ucs.SaveWithViewport);

            model.Execute("U");
            Assert.True(model.Document.Ucs.IconSelectable);
            Assert.False(model.Document.Ucs.FollowToPlan);
            Assert.True(model.Document.Ucs.SaveWithViewport);
        }

        [Fact]
        public void TheUcsIconToggle_MarksTheDrawingModified()
        {
            MainViewModel model = Opened();
            Assert.False(model.HasUnsavedChanges);

            model.IsUcsIconOn = false;

            Assert.True(model.HasUnsavedChanges);
        }

        // ---- U34-04: Named view restore undo and box behaviour

        [Fact]
        public void PickingANamedViewInTheBox_IsUndoneByU_AndPutsTheBoxBackOnUnsavedView()
        {
            MainViewModel model = Opened();
            model.Execute("-VIEW");
            model.Execute("W");
            model.Execute("V1");
            model.Execute("0,0");
            model.Execute("100,100");
            model.Execute("ZOOM");
            model.Execute("W");
            model.Execute("0,0");
            model.Execute("10,10");
            DisplayBox before = model.View.VisibleBox;

            model.SelectedNamedView = "V1";

            Assert.Equal("V1", model.SelectedNamedView);
            Assert.True(model.View.VisibleBox.Height > before.Height * 5.0);

            Assert.True(model.Undo());

            Assert.Equal(before.Height, model.View.VisibleBox.Height, 6);
            Assert.Equal("Unsaved View", model.SelectedNamedView);
        }

        [Fact]
        public void InBlockEditor_TheNamedViewBoxListsNoViews_AndAPickRevertsToUnsavedView()
        {
            MainViewModel model = Opened();
            model.Execute("-VIEW");
            model.Execute("W");
            model.Execute("V1");
            model.Execute("0,0");
            model.Execute("100,100");
            Assert.Contains("V1", model.NamedViewItems);

            model.Execute("-BEDIT");
            model.Execute("B1");

            Assert.True(model.IsBlockEditing);
            Assert.Equal(new[] { "Unsaved View" }, model.NamedViewItems);

            model.SelectedNamedView = "V1";

            Assert.Equal("Unsaved View", model.SelectedNamedView);

            model.Execute("BCLOSE");
            model.Execute("D");

            Assert.False(model.IsBlockEditing);
            Assert.Contains("V1", model.NamedViewItems);
        }

        [Fact]
        public void PickingAnUnknownNamedView_RevertsToUnsavedView()
        {
            MainViewModel model = Opened();

            model.SelectedNamedView = "NoSuchView";

            Assert.Equal("Unsaved View", model.SelectedNamedView);
        }

        // ---- U34-03 (view model): Model Viewports commands cannot run in the Block Editor

        [Fact]
        public void InBlockEditor_ViewportConfigurationAndNamedViewports_CannotRun_AndReenableAfterBclose()
        {
            MainViewModel model = Opened();
            Assert.True(model.ViewportConfigurationCommand.CanExecute("-VPORTS 2 Vertical"));
            Assert.True(model.NamedViewportsCommand.CanExecute(null));

            model.Execute("-BEDIT");
            model.Execute("B1");

            Assert.True(model.IsBlockEditing);
            Assert.True(model.IsModelSpace);
            Assert.False(model.ViewportConfigurationCommand.CanExecute("-VPORTS 2 Vertical"));
            Assert.False(model.NamedViewportsCommand.CanExecute(null));

            // Run directly all the same, nothing starts and model space keeps its single tile.
            model.ViewportConfigurationCommand.Execute("-VPORTS 2 Vertical");

            Assert.False(model.IsCommandRunning);
            Assert.Single(model.Document.TiledViewports.Tiles);

            model.Execute("BCLOSE");
            model.Execute("D");

            Assert.False(model.IsBlockEditing);
            Assert.True(model.ViewportConfigurationCommand.CanExecute("-VPORTS 2 Vertical"));
            Assert.True(model.NamedViewportsCommand.CanExecute(null));
        }

        // ---- U34-10: UCSICON in SYSVDLG

        [Fact]
        public void SystemVariablesWindow_ListsAndSetsUcsIcon_AndFollowsUndo()
        {
            MainViewModel model = Opened();

            using (var dialog = new SystemVariablesViewModel(model))
            {
                SystemVariableRow row = dialog.Rows.Single(r => r.Name == "UCSICON");
                Assert.Equal("3", row.Value);
                Assert.Equal("Drawing", row.Kept);

                dialog.Selected = row;
                dialog.TypedText = "1";
                Assert.True(dialog.Set());
                Assert.True(model.Document.Ucs.IconOn);
                Assert.False(model.Document.Ucs.IconAtOrigin);
                Assert.Equal("1", row.Value);

                Assert.True(model.Undo());
                Assert.True(model.Document.Ucs.IconOn);
                Assert.True(model.Document.Ucs.IconAtOrigin);
                Assert.Equal("3", row.Value);
            }
        }
    }
}
