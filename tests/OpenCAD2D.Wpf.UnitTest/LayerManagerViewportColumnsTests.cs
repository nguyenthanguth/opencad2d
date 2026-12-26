using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Layer manager's VP columns with several rows chosen (all seven columns act on every chosen layer in one undo step),
    /// the right-click commands disabled with nothing chosen or no target viewport, and New VP Freeze enabled without a target
    /// viewport and settable on Model. Driven through the view models and offscreen layout; no window shown.
    /// </summary>
    public class LayerManagerViewportColumnsTests
    {
        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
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

        private static MainViewModel OpenWithLayers(
            TestFolder folder,
            out string viewport,
            bool namedPlotStyles = false
        )
        {
            DxfDatabase db = TestFiles.RoomWithViewport(folder, out _, out viewport);

            foreach (string name in new[] { "L1", "L2", "L3" })
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name, ColorIndex = 7 });
            }

            string path;

            if (namedPlotStyles)
            {
                db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
                string text = db.ToText().Replace("\r\n", "\n");
                string dictionary = db.PlotStyleNameDictionary.Handle;
                string normal = "  3\nNormal\n350\n" + db.PlotStyleNameDictionary.GetAt("Normal").Handle + "\n";
                text = text.Replace(normal, normal + "  3\nStyle 1\n350\nFF01\n");
                int end = text.LastIndexOf("  0\nENDSEC\n", StringComparison.Ordinal);
                text = text.Insert(
                    end,
                    "  0\nACDBPLACEHOLDER\n  5\nFF01\n102\n{ACAD_REACTORS\n330\n"
                        + dictionary
                        + "\n102\n}\n330\n"
                        + dictionary
                        + "\n"
                );
                path = folder.WriteText("named.dxf", text);
            }
            else
            {
                path = folder.Write("room.dxf", db);
            }

            var model = new MainViewModel();
            Assert.True(model.Open(path));
            return model;
        }

        private static CadSpace Layout1(MainViewModel model) => model.Document.Spaces.Single(s => s.Name == "Layout1");

        private static LayerRowViewModel Row(LayerManagerViewModel manager, string name) =>
            manager.Rows.Single(r => r.Name == name);

        private static void Choose(LayerManagerViewModel manager, params string[] names)
        {
            foreach (LayerRowViewModel row in manager.Rows)
            {
                row.IsChosen = names.Contains(row.Name);
            }
        }

        private static DxfLayerTableRecord Layer(MainViewModel model, string name) =>
            model.Document.Database.LayerTable[name];

        private static DxfViewport Viewport(MainViewModel model, string handle) =>
            (DxfViewport)model.Document.FindEntity(handle);

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        [Fact]
        public void VpFreeze_WithSeveralLayersChosen_FreezesAllChosenLayers_AndOneUndoThawsBoth()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out string viewport);
                    model.SelectSpace(Layout1(model));
                    model.Document.EnterViewport(viewport);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").IsVpFrozen = true;

                        Assert.True(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L1")));
                        Assert.True(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L2")));
                        Assert.False(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L3")));

                        model.Undo();

                        Assert.False(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L1")));
                        Assert.False(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L2")));

                        // A row outside the chosen ones is changed alone.
                        Choose(manager, "L1", "L2");
                        Row(manager, "L3").IsVpFrozen = true;

                        Assert.True(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L3")));
                        Assert.False(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L1")));
                        Assert.False(Viewport(model, viewport).IsLayerFrozenInViewport(Layer(model, "L2")));
                    }
                }
            });
        }

        [Fact]
        public void AllOtherVpColumns_WithSeveralLayersChosen_ChangeAllChosenLayers_AndOneUndoRevertsEach()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out string viewport);
                    model.SelectSpace(Layout1(model));
                    model.Document.EnterViewport(viewport);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        manager.PickColor = dialog =>
                        {
                            dialog.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                            return true;
                        };
                        manager.PickLinetype = dialog =>
                        {
                            dialog.SelectedRow = dialog.Rows.Single(r => r.Name == "OC_DASH");
                            return true;
                        };

                        // New VP Freeze
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").IsNewVpFrozen = true;
                        Assert.True(Layer(model, "L1").ViewportVisibilityDefault);
                        Assert.True(Layer(model, "L2").ViewportVisibilityDefault);
                        Assert.False(Layer(model, "L3").ViewportVisibilityDefault);
                        model.Undo();
                        Assert.False(Layer(model, "L1").ViewportVisibilityDefault);
                        Assert.False(Layer(model, "L2").ViewportVisibilityDefault);

                        // VP Color
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").ChooseVpColorCommand.Execute(null);
                        Assert.Equal(
                            1,
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).Color.ColorIndex
                        );
                        Assert.Equal(
                            1,
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).Color.ColorIndex
                        );
                        Assert.False(
                            Layer(model, "L3").GetViewportOverrides(Viewport(model, viewport)).IsColorOverridden
                        );
                        model.Undo();
                        Assert.False(
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).IsColorOverridden
                        );
                        Assert.False(
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).IsColorOverridden
                        );

                        // VP Linetype
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").ChooseVpLinetypeCommand.Execute(null);
                        Assert.Equal(
                            "OC_DASH",
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).Linetype
                        );
                        Assert.Equal(
                            "OC_DASH",
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).Linetype
                        );
                        Assert.False(
                            Layer(model, "L3").GetViewportOverrides(Viewport(model, viewport)).IsLinetypeOverridden
                        );
                        model.Undo();
                        Assert.False(
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).IsLinetypeOverridden
                        );
                        Assert.False(
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).IsLinetypeOverridden
                        );

                        // VP Lineweight
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").VpWeight = "0.50";
                        Assert.Equal(
                            DxfLineWeight.LineWeight050,
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).LineWeight
                        );
                        Assert.Equal(
                            DxfLineWeight.LineWeight050,
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).LineWeight
                        );
                        Assert.False(
                            Layer(model, "L3").GetViewportOverrides(Viewport(model, viewport)).IsLineWeightOverridden
                        );
                        model.Undo();
                        Assert.False(
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).IsLineWeightOverridden
                        );
                        Assert.False(
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).IsLineWeightOverridden
                        );

                        // VP Transparency
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").VpTransparency = "50";
                        Assert.Equal(
                            127,
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).Transparency.Alpha
                        );
                        Assert.Equal(
                            127,
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).Transparency.Alpha
                        );
                        Assert.False(
                            Layer(model, "L3").GetViewportOverrides(Viewport(model, viewport)).IsTransparencyOverridden
                        );
                        model.Undo();
                        Assert.False(
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).IsTransparencyOverridden
                        );
                        Assert.False(
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).IsTransparencyOverridden
                        );
                    }
                }
            });
        }

        [Fact]
        public void VpPlotStyle_WithSeveralLayersChosenInNamedPlotStyleDrawing_ChangesAllChosenLayers_AndOneUndoRevertsBoth()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out string viewport, namedPlotStyles: true);
                    model.SelectSpace(Layout1(model));
                    model.Document.EnterViewport(viewport);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        Assert.True(manager.HasNamedPlotStyles);
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").VpPlotStyle = "Style 1";

                        Assert.Equal(
                            "Style 1",
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).PlotStyleName
                        );
                        Assert.Equal(
                            "Style 1",
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).PlotStyleName
                        );
                        Assert.False(
                            Layer(model, "L3").GetViewportOverrides(Viewport(model, viewport)).IsPlotStyleOverridden
                        );

                        model.Undo();

                        Assert.False(
                            Layer(model, "L1").GetViewportOverrides(Viewport(model, viewport)).IsPlotStyleOverridden
                        );
                        Assert.False(
                            Layer(model, "L2").GetViewportOverrides(Viewport(model, viewport)).IsPlotStyleOverridden
                        );
                    }
                }
            });
        }

        [Fact]
        public void VpFreezeAllThawAllIsolateAndRemoveOverrides_DisableWhenNothingChosenOrNoTargetViewport()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out string viewport);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        // Nothing chosen on Model: selection-based commands and Current-viewport override removal are disabled.
                        Assert.False(manager.VpFreezeAllCommand.CanExecute(null));
                        Assert.False(manager.VpThawAllCommand.CanExecute(null));
                        Assert.False(manager.IsolateCommand.CanExecute(null));
                        Assert.False(manager.RemoveOverridesCommand.CanExecute("Selected,Current"));
                        Assert.False(manager.RemoveOverridesCommand.CanExecute("Selected,All"));
                        Assert.False(manager.RemoveOverridesCommand.CanExecute("All,Current"));
                        Assert.True(manager.RemoveOverridesCommand.CanExecute("All,All"));

                        int changed = 0;
                        manager.VpFreezeAllCommand.CanExecuteChanged += (s, e) => changed++;
                        manager.IsolateCommand.CanExecuteChanged += (s, e) => changed++;

                        // Choosing a row enables them and raises CanExecuteChanged; VP Freeze/Thaw in All stay meaningful on Model.
                        Row(manager, "L1").IsChosen = true;
                        Assert.True(changed >= 2);
                        Assert.True(manager.VpFreezeAllCommand.CanExecute(null));
                        Assert.True(manager.VpThawAllCommand.CanExecute(null));
                        Assert.True(manager.IsolateCommand.CanExecute(null));
                        Assert.True(manager.RemoveOverridesCommand.CanExecute("Selected,All"));
                        Assert.False(manager.RemoveOverridesCommand.CanExecute("Selected,Current"));

                        // Clearing selection disables them again.
                        manager.ClearAllCommand.Execute(null);
                        manager.SelectedRow = null;
                        Assert.False(manager.VpFreezeAllCommand.CanExecute(null));
                        Assert.False(manager.VpThawAllCommand.CanExecute(null));
                        Assert.False(manager.IsolateCommand.CanExecute(null));

                        // Focused row alone (SelectedRow fallback) enables them too.
                        manager.SelectedRow = Row(manager, "L1");
                        Assert.True(manager.VpFreezeAllCommand.CanExecute(null));
                        Assert.True(manager.IsolateCommand.CanExecute(null));
                    }

                    // In a layout with a target viewport, Current-viewport Remove Overrides enables once a layer is chosen.
                    model.SelectSpace(Layout1(model));
                    model.Document.EnterViewport(viewport);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        Assert.False(manager.RemoveOverridesCommand.CanExecute("Selected,Current"));
                        Assert.True(manager.RemoveOverridesCommand.CanExecute("All,Current"));

                        Row(manager, "L1").IsChosen = true;
                        Assert.True(manager.RemoveOverridesCommand.CanExecute("Selected,Current"));
                    }
                }
            });
        }

        [Fact]
        public void VpColumnsOfThreeChosenLayers_AreOneChangeAndOneUndoStepEach()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out string viewport);
                    model.SelectSpace(Layout1(model));
                    model.Document.EnterViewport(viewport);
                    int changes = 0;
                    model.Document.Changed += (sender, args) => changes++;

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        Choose(manager, "L1", "L2", "L3");
                        Row(manager, "L1").VpWeight = "0.5";
                        Assert.Equal(1, changes);

                        foreach (string name in new[] { "L1", "L2", "L3" })
                        {
                            Assert.Equal(
                                DxfLineWeight.LineWeight050,
                                Layer(model, name).GetViewportOverrides(Viewport(model, viewport)).LineWeight
                            );
                        }

                        changes = 0;
                        Choose(manager, "L1", "L2", "L3");
                        manager.SelectedRow = Row(manager, "L1");
                        Row(manager, "L1").VpTransparency = "50";
                        Assert.Equal(1, changes);

                        // One undo takes back the transparency of the three layers and leaves their lineweight; a second, that.
                        model.Undo();

                        foreach (string name in new[] { "L1", "L2", "L3" })
                        {
                            DxfLayerViewportProperties look = Layer(model, name)
                                .GetViewportOverrides(Viewport(model, viewport));
                            Assert.False(look.IsTransparencyOverridden);
                            Assert.True(look.IsLineWeightOverridden);
                        }

                        model.Undo();

                        foreach (string name in new[] { "L1", "L2", "L3" })
                        {
                            Assert.False(
                                Layer(model, name)
                                    .GetViewportOverrides(Viewport(model, viewport))
                                    .IsLineWeightOverridden
                            );
                        }
                    }
                }
            });
        }

        [Fact]
        public void NewVpFreeze_OnModel_IsSettableForChosenLayers_AndOneUndoRevertsBoth()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out _);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        Choose(manager, "L1", "L2");
                        Row(manager, "L1").IsNewVpFrozen = true;
                        Assert.True(Layer(model, "L1").ViewportVisibilityDefault);
                        Assert.True(Layer(model, "L2").ViewportVisibilityDefault);
                        model.Undo();
                        Assert.False(Layer(model, "L1").ViewportVisibilityDefault);
                        Assert.False(Layer(model, "L2").ViewportVisibilityDefault);
                    }
                }
            });
        }

        [Fact]
        public void NewVpFreeze_OnThePaperWithNoViewportActive_TheViewportCellsAreTheSheets()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    MainViewModel model = OpenWithLayers(folder, out _);
                    model.SelectSpace(Layout1(model));

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        Assert.True(manager.HasViewportColumns);
                        // AutoCAD 2021: in paper space the current viewport is the sheet's own (CVPORT 1), and VPLAYER Current
                        // writes on it (accoreconsole; the palette itself was not measured).
                        Assert.True(manager.HasTargetViewport);

                        var window = new LayerManagerWindow(manager);
                        FrameworkElement body = window.Body;
                        object context = window.DataContext;
                        window.Content = null;
                        body.DataContext = context;
                        body.Measure(new Size(manager.WindowWidth, manager.WindowHeight));
                        body.Arrange(new Rect(0, 0, manager.WindowWidth, manager.WindowHeight));
                        body.UpdateLayout();

                        ListBox table = Descendants(body).OfType<ListBox>().Single(l => l.Name == "Table");
                        StackPanel vpRow = Descendants(table)
                            .OfType<StackPanel>()
                            .First(s => s.Children.OfType<Border>().Count() == 7);
                        Border[] cells = vpRow.Children.OfType<Border>().ToArray();

                        Assert.True(cells[0].IsEnabled); // VP Freeze
                        Assert.True(cells[1].IsEnabled); // New VP Freeze
                        Assert.True(cells[2].IsEnabled); // VP Color
                        Assert.True(cells[3].IsEnabled); // VP Linetype
                        Assert.True(cells[4].IsEnabled); // VP Lineweight
                        Assert.True(cells[5].IsEnabled); // VP Transparency
                        Assert.True(cells[6].IsEnabled); // VP Plot Style

                        CheckBox newVpFreeze = Descendants(cells[1]).OfType<CheckBox>().Single();
                        Assert.True(newVpFreeze.IsEnabled);

                        window.Close();
                    }
                }
            });
        }
    }
}
