using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Layout tab of the ribbon, there only while a layout is current, and the Interface panel of View with Switch Windows,
    /// Layout Tabs and the FILETAB commands, as AutoCAD 2021's.
    /// </summary>
    public class RibbonLayoutTabTests
    {
        #region The tab's presence

        [Fact]
        public void TheLayoutTabIsThereOnlyInALayout_AndNeverTakesTheFocusByItself()
        {
            WithDrawings(1, (model, _) =>
            {
                Assert.False(model.LayoutTab.IsTabVisible);
                Assert.Equal("Layout", model.LayoutTab.TabHeader);

                ToLayout(model);
                Assert.True(model.LayoutTab.IsTabVisible);
                Assert.True(model.IsHomeTabSelected);

                ToModel(model);
                Assert.False(model.LayoutTab.IsTabVisible);
                Assert.True(model.IsHomeTabSelected);
            });
        }

        [Fact]
        public void ModelComingBackUnderTheLayoutTab_MakesHomeCurrent_AndAnotherTabStays()
        {
            WithDrawings(1, (model, _) =>
            {
                ToLayout(model);
                model.SelectedTab = model.LayoutTab;
                Assert.Same(model.LayoutTab, model.SelectedTab);

                model.Execute("TILEMODE");
                model.Execute("1");
                Assert.True(model.IsHomeTabSelected);
                Assert.False(model.LayoutTab.IsTabVisible);

                ToLayout(model);
                Assert.True(model.IsHomeTabSelected);

                model.SelectedTab = model.ViewTab;
                ToModel(model);
                Assert.Same(model.ViewTab, model.SelectedTab);
            });
        }

        [Fact]
        public void TheTabStaysInAFloatingViewport_AndComesBackWithUndo()
        {
            WithDrawings(1, (model, _) =>
            {
                ToLayout(model);
                model.SelectedTab = model.LayoutTab;
                model.Execute("MVIEW");
                model.Execute("F");
                model.Execute("MSPACE");
                Assert.NotNull(model.Document.ActiveViewport);
                Assert.True(model.LayoutTab.IsTabVisible);
                Assert.Same(model.LayoutTab, model.SelectedTab);

                // Back to model space, undone and done again: the tab goes and comes with the space.
                model.Execute("PSPACE");
                model.Execute("TILEMODE");
                model.Execute("1");
                Assert.False(model.LayoutTab.IsTabVisible);
                model.Execute("U");
                AssertTabMatchesSpace(model);
                Assert.True(model.LayoutTab.IsTabVisible);
                model.Execute("REDO");
                AssertTabMatchesSpace(model);
                Assert.False(model.LayoutTab.IsTabVisible);
            });
        }

        [Fact]
        public void DeletingTheCurrentLayout_AndUndoingIt_LeaveTheTabAsTheSpaceShownIs()
        {
            WithDrawings(1, (model, _) =>
            {
                ToLayout(model);
                model.SelectedTab = model.LayoutTab;
                const string name = "Sheet";

                // Renamed first: the layout that replaces the only one deleted takes the name Layout1 again.
                model.Execute("-LAYOUT");
                model.Execute("Rename");
                model.Execute(model.Document.CurrentSpace.Name);
                model.Execute(name);
                Assert.Equal(name, model.Document.CurrentSpace.Name);

                model.Execute("-LAYOUT");
                model.Execute("Delete");
                model.Execute(name);
                Assert.DoesNotContain(model.Document.Spaces, s => s.Name == name);
                AssertTabMatchesSpace(model);

                model.Execute("U");
                Assert.Contains(model.Document.Spaces, s => s.Name == name);
                AssertTabMatchesSpace(model);
            });
        }

        [Fact]
        public void CtabAndTilemodeSetFromLisp_BringAndTakeTheTab()
        {
            WithDrawings(1, (model, _) =>
            {
                string name = model.Document.Spaces.First(s => !s.IsModel).Name;

                model.Execute("CTAB");
                model.Execute(name);
                Assert.True(model.LayoutTab.IsTabVisible);
                model.Execute("CTAB");
                model.Execute("Model");
                Assert.False(model.LayoutTab.IsTabVisible);

                model.Execute("(setvar \"TILEMODE\" 0)");
                Assert.False(model.Document.CurrentSpace.IsModel);
                Assert.True(model.LayoutTab.IsTabVisible);
                model.SelectedTab = model.LayoutTab;
                model.Execute("(setvar \"TILEMODE\" 1)");
                Assert.False(model.LayoutTab.IsTabVisible);
                Assert.True(model.IsHomeTabSelected);
            });
        }

        [Fact]
        public void TheBlockEditorHasNoLayoutTab_AndClosingItBringsTheTabBack()
        {
            WithDrawings(1, (model, _) =>
            {
                ToLayout(model);
                model.SelectedTab = model.LayoutTab;

                model.Execute("-BEDIT");
                model.Execute("DOOR");
                Assert.True(model.IsBlockEditing);
                Assert.False(model.LayoutTab.IsTabVisible);
                Assert.Same(model.BlockEditorTab, model.SelectedTab);

                model.Execute("BCLOSE");
                model.Execute("Discard");
                Assert.False(model.IsBlockEditing);
                Assert.True(model.LayoutTab.IsTabVisible);
                Assert.True(model.IsHomeTabSelected);
            });
        }

        [Fact]
        public void TheTabFollowsTheDrawingShown_AndGoesWithTheLastOne()
        {
            WithDrawings(2, (model, rows) =>
            {
                ToLayout(model);
                model.SelectedTab = model.LayoutTab;
                FileRowViewModel laidOut = Current(model);
                FileRowViewModel other = Open(model).First(r => !r.IsCurrent);

                model.Activate(other);
                Assert.False(model.LayoutTab.IsTabVisible);
                Assert.True(model.IsHomeTabSelected);

                model.Activate(Open(model).Single(r => r.Path == laidOut.Path));
                Assert.True(model.LayoutTab.IsTabVisible);
                Assert.True(model.IsHomeTabSelected);

                // Showing a layout may set up its page, a change not saved, which closing asks about.
                model.AskSaveChanges = d => CadSaveChoice.DontSave;
                Assert.True(model.CloseDocument());
                Assert.True(model.CloseDocument());
                Assert.False(model.HasDocument);
                Assert.False(model.LayoutTab.IsTabVisible);
            });
        }

        #endregion

        #region The buttons of the tab

        [Fact]
        public void TheTabHoldsLayoutAndLayoutViewports_TheSecondWithALauncher()
        {
            OnLayoutTab(
                (model, workspace, strip) =>
                {
                    Assert.Equal(new[] { "Layout", "Layout Viewports" }, Panels(strip).Select(p => p.Title));
                    // AutoCAD 2021's Layout Viewports has a launcher, VPORTS's dialog; Layout has none.
                    Assert.Null(Panel(strip, "Layout").Launcher);
                    Assert.NotNull(Panel(strip, "Layout Viewports").Launcher);
                    AssertControls(
                        new[] { "New|LAYOUT", "Page Setup|PAGESETUP" },
                        BodyControls(Panel(strip, "Layout"))
                    );
                    AssertControls(
                        new[] { "Rectangular|-VPORTS", "Named|-VPORTS", "Clip|VPCLIP", "Lock|-VPORTS" },
                        BodyControls(Panel(strip, "Layout Viewports"))
                    );
                    AssertEveryButtonStartsItsCommand(model, strip);
                }
            );
        }

        [Theory]
        [InlineData("Layout", "New", "Enter new Layout name")]
        [InlineData("Layout Viewports", "Rectangular", "Specify corner of viewport")]
        [InlineData("Layout Viewports", "Named", "Enter view name to insert or")]
        [InlineData("Layout Viewports", "Clip", "Select viewport to clip")]
        [InlineData("Layout Viewports", "Lock", "Select objects")]
        public void AButtonAsksItsCommandsPrompt(string panel, string name, string prompt)
        {
            OnLayoutTab(
                (model, workspace, strip) =>
                {
                    var button = (ButtonBase)BodyControls(Panel(strip, panel)).Single(c => NameOf(c) == name);
                    Press(button);
                    Assert.StartsWith(prompt, model.Prompt);
                    model.Escape();
                }
            );
        }

        [Fact]
        public void PageSetupOpensThePageSetupManager()
        {
            OnLayoutTab(
                (model, workspace, strip) =>
                {
                    int shown = 0;
                    model.ShowPageSetupManager = manager => shown++;
                    var button = (ButtonBase)
                        BodyControls(Panel(strip, "Layout")).Single(c => Compact(NameOf(c)) == "pagesetup");
                    Press(button);
                    Assert.Equal(1, shown);
                }
            );
        }

        [Theory]
        [InlineData("New", "New Layout", "Enter new Layout name")]
        [InlineData("New", "From Template", "Enter file name")]
        [InlineData("Rectangular", "Rectangular", "Specify corner of viewport")]
        [InlineData("Rectangular", "Polygonal", "Specify start point")]
        [InlineData("Rectangular", "Object", "Select object to clip viewport")]
        [InlineData("Lock", "Lock", "Select objects")]
        [InlineData("Lock", "Unlock", "Select objects")]
        public void AnItemOfASplitAsksItsCommandsPrompt(string split, string item, string prompt)
        {
            OnLayoutTab(
                (model, workspace, strip) =>
                {
                    MenuItem picked = MenuOf(ArrowOf(strip, split)).Single(i => Norm(i) == item);
                    Pick(picked);
                    Assert.StartsWith(prompt, model.Prompt);
                    model.Escape();
                }
            );
        }

        [Fact]
        public void TheViewportItemPickedStaysOnTopOfItsSplit_AndNewStaysNew()
        {
            OnLayoutTab(
                (model, workspace, strip) =>
                {
                    ButtonBase arrow = ArrowOf(strip, "Rectangular");
                    var main = (Button)((Panel)arrow.Parent).Children[0];
                    arrow.ContextMenu.PlacementTarget = arrow;
                    Pick(MenuOf(arrow).Single(i => Norm(i) == "Polygonal"));
                    model.Escape();
                    Assert.Equal("Polygonal", main.Content);
                    Press(main);
                    Assert.StartsWith("Specify start point", model.Prompt);
                    model.Escape();

                    ButtonBase newArrow = ArrowOf(strip, "New");
                    var newMain = (Button)((Panel)newArrow.Parent).Children[0];
                    Pick(MenuOf(newArrow).Single(i => Norm(i) == "From Template"));
                    model.Escape();
                    Assert.Equal("New", newMain.Content);
                }
            );
        }

        [Theory]
        [InlineData("Lock", true)]
        [InlineData("Unlock", false)]
        public void LockAndUnlockAskForTheViewports_ThoughOneIsSelected(string item, bool locked)
        {
            OnLayoutTab(
                (model, workspace, strip) =>
                {
                    model.Execute("MVIEW");
                    model.Execute("F");
                    DxfViewport viewport = model.Space.Block.OfType<DxfViewport>().Single(v => v.Number != 1);
                    Assert.True(
                        CadPropertyEditor
                            .Set(model.Document, new[] { viewport.Handle }, "Display locked", locked ? "No" : "Yes")
                            .Succeeded
                    );
                    model.Document.Selection.Set(new[] { viewport.Handle });

                    Pick(MenuOf(ArrowOf(strip, "Lock")).Single(i => Norm(i) == item));
                    Assert.True(model.IsCommandRunning);
                    Assert.StartsWith("Select objects", model.Prompt);
                    Assert.Equal(!locked, ((DxfViewport)model.Document.FindEntity(viewport.Handle)).Locked);
                    model.Escape();
                }
            );
        }

        #endregion

        #region Switch Windows

        [Fact]
        public void SwitchWindowsListsTheOpenDrawingsInTheOrderOfTheList_TickingTheCurrentAndStarringTheChanged()
        {
            WithDrawings(3, (model, _) =>
            {
                Assert.Equal(new[] { "1 a.dxf", "2 b.dxf", "3 c.dxf" }, Headers(model));
                Assert.Equal(new[] { false, false, true }, Ticks(model));

                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("10,10");
                model.Enter();
                Assert.Equal(new[] { "1 a.dxf", "2 b.dxf", "3 c.dxf *" }, Headers(model));

                model.SwitchWindowsItems()[0].Command.Execute(null);
                Assert.Equal("a.dxf", Current(model).Label);
                Assert.Equal(new[] { true, false, false }, Ticks(model));

                model.CloseDocument();
                Assert.Equal(new[] { "1 b.dxf", "2 c.dxf *" }, Headers(model));
                Assert.Single(Ticks(model), t => t);
            });
        }

        [Fact]
        public void SwitchWindowsListsAnOpenDrawingTheSearchOfTheListHides()
        {
            WithDrawings(2, (model, _) =>
            {
                model.SearchText = "a.dxf";
                Assert.Equal(new[] { "1 a.dxf", "2 b.dxf" }, Headers(model));
            });
        }

        [Fact]
        public void SwitchWindowsTellsTwoDrawingsOfOneNameApartByTheirPaths()
        {
            using (var first = new TestFolder())
            using (var second = new TestFolder())
            {
                string a = first.Write("a.dxf", TestFiles.Room(out _, out _));
                string b = second.Write("a.dxf", TestFiles.Room(out _, out _));

                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = new MainViewModel();
                    Assert.True(model.Open(a));
                    Assert.True(model.Open(b));

                    Assert.Equal(
                        new[] { a, b }.OrderBy(p => p, StringComparer.Ordinal),
                        model
                            .SwitchWindowsItems()
                            .Select(i => (string)i.ToolTip)
                            .OrderBy(p => p, StringComparer.Ordinal)
                    );
                });
            }
        }

        [Fact]
        public void TheSwitchWindowsButtonHasItsMenuAsTheSplitArrowsHave_WhileItIsUp()
        {
            WithDrawings(2, (model, _) =>
            {
                // A collapsed panel stays open after a click on a button that has a menu; the menu is not opened here.
                var workspace = new CadWorkspace { DataContext = model };
                var button = new Button();

                ContextMenu menu = workspace.SwitchWindowsMenu(button);
                Assert.Same(menu, button.ContextMenu);
                Assert.Equal(2, menu.Items.Count);

                menu.RaiseEvent(new System.Windows.RoutedEventArgs(ContextMenu.ClosedEvent, menu));
                Assert.Null(button.ContextMenu);
            });
        }

        [Fact]
        public void SwitchWindowsOfNoDrawingIsEmpty()
        {
            PythonWindowKit.OnWindowThread(() => Assert.Empty(new MainViewModel().SwitchWindowsItems()));
        }

        [Fact]
        public void InterfaceHoldsSwitchWindowsLayoutTabsAndDrawings()
        {
            OnTab(
                m => m.ViewTab,
                Full,
                (model, workspace, strip) =>
                {
                    List<System.Windows.FrameworkElement> controls = BodyControls(Panel(strip, "Interface"));
                    AssertControls(new[] { "Switch Windows|", "File Tabs|", "Layout Tabs|", "Drawings|" }, controls);
                    // Switch Windows stands large; the three toggles are a column of small buttons, so the tab is no wider.
                    Assert.Equal(LargeHeight, controls[0].ActualHeight, 0.5);
                    Assert.All(controls.Skip(1), c => Assert.Equal(22.0, c.ActualHeight, 0.5));

                    var tabs = (ToggleButton)controls[2];
                    bool before = model.AreSpaceTabsShown;

                    try
                    {
                        model.Execute("LAYOUTTAB");
                        model.Execute("1");
                        Pump(tabs);
                        Assert.True(tabs.IsChecked);

                        RibbonWave4Harness.Click(tabs);
                        Assert.False(model.AreSpaceTabsShown);
                        Assert.Equal(0, Convert.ToInt32(model.Session.Editor.GetVariable("LAYOUTTAB")));

                        RibbonWave4Harness.Click(tabs);
                        Assert.True(model.AreSpaceTabsShown);

                        model.Execute("LAYOUTTAB");
                        model.Execute("0");
                        Pump(tabs);
                        Assert.False(tabs.IsChecked);
                    }
                    finally
                    {
                        model.Execute("LAYOUTTAB");
                        model.Execute(before ? "1" : "0");
                    }
                }
            );
        }

        #endregion

        #region FILETAB

        [Theory]
        [InlineData("FILETABCLOSE", "FILETAB")]
        [InlineData("_.filetabclose", "_filetab")]
        public void FiletabShowsTheFileTabsAndFiletabcloseHidesThem_AndFiletabstateReadsIt(string close, string open)
        {
            WithDrawings(1, (model, _) =>
            {
                model.Execute(close);
                Assert.False(model.IsFileTabsShown);
                Assert.True(model.IsFileListShown);
                Assert.Equal(0, Convert.ToInt32(model.Session.Editor.GetVariable("FILETABSTATE")));

                model.Execute(open);
                Assert.True(model.IsFileTabsShown);
                Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("FILETABSTATE")));

                CadSystemVariable variable = model.Session.Registry.FindVariable("FILETABSTATE");
                Assert.True(variable.IsReadOnly);
                Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("FILETABSTATE")));
            });
        }

        [Fact]
        public void FiletabAndFiletabcloseNeedNoDrawing()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel();
                model.Execute("FILETABCLOSE");
                Assert.False(model.IsFileTabsShown);
                model.Execute("FILETAB");
                Assert.True(model.IsFileTabsShown);
                Assert.DoesNotContain(model.History, l => l.StartsWith("No drawing", StringComparison.Ordinal));
            });
        }

        #endregion

        private static void WithDrawings(int count, Action<MainViewModel, List<string>> check)
        {
            using (var folder = new TestFolder())
            {
                List<string> files = new[] { "a.dxf", "b.dxf", "c.dxf" }
                    .Take(count)
                    .Select(n => folder.Write(n, TestFiles.Room(out _, out _)))
                    .ToList();

                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = new MainViewModel { IsFileListShown = true };
                    Assert.All(files, f => Assert.True(model.Open(f)));
                    check(model, files);
                });
            }
        }

        private static void OnLayoutTab(Action<MainViewModel, CadWorkspace, RibbonStrip> check) =>
            OnTab(
                m =>
                {
                    ToLayout(m);
                    return m.LayoutTab;
                },
                Full,
                check
            );

        private static void ToLayout(MainViewModel model) =>
            model.SelectSpace(model.Document.Spaces.First(s => !s.IsModel));

        private static void ToModel(MainViewModel model) => model.SelectSpace(model.Document.ModelSpace);

        private static void AssertTabMatchesSpace(MainViewModel model) =>
            Assert.Equal(!model.Document.CurrentSpace.IsModel, model.LayoutTab.IsTabVisible);

        private static List<FileRowViewModel> Open(MainViewModel model) =>
            model.FileRows.Where(r => !r.IsHeader && r.IsOpen).ToList();

        private static FileRowViewModel Current(MainViewModel model) => Open(model).Single(r => r.IsCurrent);

        private static IEnumerable<string> Headers(MainViewModel model) =>
            model.SwitchWindowsItems().Select(i => i.Header);

        private static IEnumerable<bool> Ticks(MainViewModel model) =>
            model.SwitchWindowsItems().Select(i => i.IsChecked);

        private static ButtonBase ArrowOf(RibbonStrip strip, string split)
        {
            var main = (ButtonBase)Panels(strip).SelectMany(BodyControls).Single(c => NameOf(c) == split);
            var panel = (Panel)System.Windows.Media.VisualTreeHelper.GetParent(main);
            return (ButtonBase)panel.Children[1];
        }
    }
}
