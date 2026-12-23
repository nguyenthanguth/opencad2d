using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the reviews of the ribbon found: the splits' last used item and their items' names, a second pick in a box, the
    /// style boxes after Cancel, and the Blocks palette's pictures after a change of a layer.
    /// </summary>
    public sealed class RibbonLeftoverTests
    {
        [Fact]
        public void ASplitOfAnotherTab_KeepsTheItemLastUsedThroughATabChange()
        {
            OnTab(
                m => m.InsertTab,
                Full,
                (model, workspace, strip) =>
                {
                    Button main = EditAttribute(strip);
                    List<MenuItem> items = MenuOf(SplitArrowOf(main));
                    Pick(items[1]);
                    model.Escape();
                    string content = (string)main.Content;

                    model.SelectedTab = model.ViewTab;
                    Layout(workspace, 1600);
                    model.SelectedTab = model.InsertTab;
                    Layout(workspace, 1600);

                    Button again = EditAttribute(StripOf(workspace, model.InsertTab.TabContent));
                    Assert.Equal("-ATTEDIT", again.CommandParameter);
                    Assert.Equal(content, again.Content);
                    Assert.Equal("Edit Attribute, Multiple (-ATTEDIT)", again.ToolTip);
                }
            );
        }

        private static Button EditAttribute(RibbonStrip strip) =>
            Descendants(strip)
                .OfType<Button>()
                .Single(b =>
                    b.ToolTip is string tip
                    && tip.StartsWith("Edit Attribute, ", StringComparison.Ordinal)
                    && SplitArrowOf(b) != null
                );

        [Theory]
        [InlineData("Home")]
        [InlineData("Insert")]
        [InlineData("Annotate")]
        [InlineData("Parametric")]
        [InlineData("View")]
        [InlineData("Manage")]
        [InlineData("Output")]
        public void EachItemOfASplitHasItsOwnNameToAScreenReader(string tab)
        {
            OnTab(
                m => Tab(m, tab),
                Full,
                (model, workspace, strip) =>
                {
                    DependencyObject body = strip;

                    if (tab == "Home")
                    {
                        model.SelectedTab = null;
                        Layout(workspace, 1600);
                        body = workspace;
                    }

                    foreach (ButtonBase arrow in Descendants(body).OfType<ButtonBase>().Where(IsArrow))
                    {
                        if (arrow.ContextMenu == null)
                        {
                            continue;
                        }

                        List<MenuItem> items = MenuOf(arrow);
                        List<string> names = items.Select(i => new MenuItemAutomationPeer(i).GetName()).ToList();

                        Assert.All(items, i =>
                            Assert.Equal(i.Header as string, new MenuItemAutomationPeer(i).GetName())
                        );
                        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
                    }
                }
            );
        }

        private static CadWorkspaceExtension Tab(MainViewModel model, string name)
        {
            switch (name)
            {
                case "Home":
                case "Insert":
                    return model.InsertTab;
                case "Annotate":
                    return model.AnnotateTab;
                case "Parametric":
                    return model.ParametricTab;
                case "View":
                    return model.ViewTab;
                case "Manage":
                    return model.ManageTab;
                default:
                    return model.OutputTab;
            }
        }

        private static void OnBoxes(Action<MainViewModel> test) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                    test(model);
                }
            });

        private static void Drain() => ColorBoxMoreColorsReopenTests.Drain();

        [Fact]
        public void ASecondPickOfAnEntry_InAnotherBox_IsNotDropped()
        {
            OnBoxes(model =>
            {
                var asked = new List<string>();
                model.PickColor = dialog =>
                {
                    asked.Add("colour");
                    return false;
                };
                model.ShowLinetypeManager = dialog =>
                {
                    asked.Add("linetype");
                    return false;
                };

                model.CurrentColor = MainViewModel.MoreColorsOption;
                model.CurrentLinetype = MainViewModel.OtherLinetypeOption;
                Drain();

                Assert.Equal(new[] { "colour", "linetype" }, asked);
            });
        }

        [Fact]
        public void AValuePickedBeforeTheDialogOfAnEntry_IsTheOneThatStands()
        {
            OnBoxes(model =>
            {
                int shown = 0;
                model.PickColor = dialog =>
                {
                    shown++;
                    dialog.PickIndex(10);
                    return true;
                };

                model.CurrentColor = MainViewModel.MoreColorsOption;
                model.CurrentColor = "Red";
                Drain();
                Assert.Equal("Red", model.CurrentColor);

                // And back to what the box showed before the entry.
                model.CurrentColor = MainViewModel.MoreColorsOption;
                model.CurrentColor = "Red";
                Drain();

                Assert.Equal(0, shown);
                Assert.Equal("Red", model.CurrentColor);
            });
        }

        [Theory]
        [InlineData("Multileader Style")]
        [InlineData("Table Style")]
        [InlineData("Text Style")]
        [InlineData("Dimension Style")]
        public void AStyleBoxOfTheRibbonShowsTheCurrentStyleAgain_AfterItsDialogIsCancelled(string name)
        {
            OnTab(
                m => m.AnnotateTab,
                Full,
                (model, workspace, strip) =>
                {
                    ComboBox box = Descendants(strip)
                        .OfType<ComboBox>()
                        .First(b => AutomationProperties.GetName(b) == name);
                    int asked = 0;
                    typeof(MainViewModel)
                        .GetField(
                            "StyleDialogRequested",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                        )
                        .SetValue(model, null);
                    model.StyleDialogRequested += (s, dialog) => asked++;
                    Drain();
                    var before = (string)box.SelectedValue;
                    Assert.NotNull(before);

                    box.SelectedItem = box.Items.OfType<StyleBoxItemViewModel>().Single(i => i.IsDialog);
                    Drain();
                    Layout(workspace, 1600);
                    Drain();

                    Assert.Equal(1, asked);
                    Assert.Equal(before, box.SelectedValue);
                    Assert.NotNull(box.SelectedItem);
                }
            );
        }

        [Fact]
        public void TheOpenBlocksPaletteDrawsItsPicturesAgain_AfterALayerChange_AndNotAfterALayerAdded()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    BlocksPaletteWindow window = null;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.ShowBlocksPalette = palette =>
                    {
                        window = BlocksPaletteWindow.Open(null, model, palette, w =>
                            new WindowInteropHelper(w).EnsureHandle()
                        );
                        return true;
                    };
                    var database = TestFiles.Room(out _, out _);
                    var block = new DxfBlockTableRecord { Name = "UNIT" };
                    database.BlockTable.Add(block);
                    block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
                    Assert.True(model.Open(folder.Write("blocks.dxf", database)));

                    try
                    {
                        model.Execute("INSERT");
                        Drain();
                        BlockTileViewModel first = window.Model.Tiles.Single(t => t.Name == "UNIT");

                        foreach (string line in new[] { "-LAYER", "New", "WALLS2", "" })
                        {
                            model.Execute(line);
                        }

                        Drain();
                        Assert.Same(first, window.Model.Tiles.Single(t => t.Name == "UNIT"));

                        foreach (string line in new[] { "-LAYER", "Color", "1", "0", "" })
                        {
                            model.Execute(line);
                        }

                        Drain();
                        Assert.NotSame(first, window.Model.Tiles.Single(t => t.Name == "UNIT"));
                    }
                    finally
                    {
                        BlocksPaletteWindow.ClosePalette();
                    }
                }
            });
        }
    }
}
