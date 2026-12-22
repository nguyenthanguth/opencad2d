using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The entries of the ribbon's boxes that open something (Select Plot Style..., More colors..., Other..., New and Manage
    /// Layer States...), each box bound as the ribbon binds it: the dialog shown once, the box back on the drawing's value,
    /// and nothing shown again by a later selection, drawing or undo.
    /// </summary>
    public sealed class RibbonActionItemTests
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
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Exception("The STA test failed.", failure);
            }
        }

        [Theory]
        [InlineData("CurrentPlotStyleOptions", "CurrentPlotStyle", "Select Plot Style...", false)]
        [InlineData("CurrentPlotStyleOptions", "CurrentPlotStyle", "Select Plot Style...", true)]
        [InlineData("CurrentColorOptions", "CurrentColor", "More colors...", false)]
        [InlineData("CurrentLinetypeOptions", "CurrentLinetype", "Other...", false)]
        [InlineData("LayerStateItems", "SelectedLayerState", "New Layer State...", false)]
        [InlineData("LayerStateItems", "SelectedLayerState", "Manage Layer States...", false)]
        public void AnActionItemOfABox_OpensItsDialogOnce_AndTheBoxGoesBack(
            string items,
            string value,
            string action,
            bool ok
        )
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var db = new DxfDatabase("AC1027");
                    db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
                    var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                    db.ModelSpace.AppendEntity(line);
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("action.dxf", db)));

                    var box = new ComboBox { DataContext = model };
                    box.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(items));
                    box.SetBinding(Selector.SelectedItemProperty, new Binding(value) { Mode = BindingMode.TwoWay });
                    ColorBoxMoreColorsReopenTests.Drain();
                    object shownValue = box.SelectedItem;
                    int shown = 0;

                    // Capped, so that a dialog that comes back without end fails the count rather than hanging the run.
                    model.ShowSelectPlotStyle = dialog =>
                    {
                        if (++shown > 1 || !ok)
                        {
                            return false;
                        }

                        dialog.SelectedStyle = "Normal";
                        dialog.Accept();
                        shownValue = "Normal";
                        return true;
                    };
                    model.PickColor = dialog => ++shown < 0;
                    model.ShowLinetypeManager = manager => ++shown < 0;
                    model.ShowLayerStates = dialog => ++shown < 0;

                    box.SelectedIndex = box.Items.IndexOf(action);
                    ColorBoxMoreColorsReopenTests.Drain();

                    Assert.Equal(1, shown);
                    Assert.Equal(shownValue, box.SelectedItem);

                    foreach (string typed in new[] { "LINE", "0,50", "50,50", "" })
                    {
                        model.Execute(typed);
                        ColorBoxMoreColorsReopenTests.Drain();
                    }

                    model.Document.Selection.Set(new[] { line.Handle });
                    ColorBoxMoreColorsReopenTests.Drain();
                    model.Document.Selection.Clear();
                    ColorBoxMoreColorsReopenTests.Drain();
                    Assert.True(model.Document.Undo());
                    ColorBoxMoreColorsReopenTests.Drain();

                    Assert.Equal(1, shown);
                    Assert.NotEqual(action, box.SelectedItem);
                    Assert.Single(model.Document.Database.ModelSpace);
                }
            });
        }
    }
}
