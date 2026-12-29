using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The field of a grip's dimensional input that has refused what was typed, as AutoCAD 2021 draws it: a frame 2 pixels
    /// thick in the red of problem texts and the text selected, until the cursor moves or the next character comes.
    /// </summary>
    public sealed class DynamicInputRefusedTests
    {
        private static MainViewModel Stretched(TestFolder folder)
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("grips.dxf", db)));
            Assert.True(model.Session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 1) }));
            Cursor(model, 160, 0);
            return model;
        }

        private static void Cursor(MainViewModel model, double x, double y)
        {
            model.Session.Cursor = new GeoPoint2(x, y);
            model.SetCursor(x, y);
        }

        private static DynamicInputDimensionViewModel Active(MainViewModel model) =>
            model.GripDimensionFields.Single(f => f.IsActive);

        [Theory]
        [InlineData("a")]
        [InlineData("-150")]
        public void ARefusedTextMarksItsFieldUntilTheCursorMoves(string typed)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Stretched(folder);
                Assert.DoesNotContain(model.GripDimensionFields, f => f.IsRefused);
                model.CommandText = typed;
                Assert.False(Active(model).IsRefused);

                model.SubmitCommand();

                Assert.True(Active(model).IsRefused);
                Assert.Equal(typed, Active(model).Text);
                Assert.Single(model.GripDimensionFields, f => f.IsRefused);

                Cursor(model, 161, 0);
                Assert.DoesNotContain(model.GripDimensionFields, f => f.IsRefused);
                Assert.Equal("61.00", Active(model).Text);
            }
        }

        [Theory]
        [InlineData("2")]
        [InlineData("a")]
        public void TheNextCharacterTakesTheTextsPlaceAndTheMarkGoes_TheSameCharacterToo(string next)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Stretched(folder);
                model.CommandText = "a";
                model.SubmitCommand();
                DynamicInputDimensionViewModel row = Active(model);
                var changed = new List<string>();
                model.PropertyChanged += (s, e) => changed.Add(e.PropertyName);

                model.AddTyped(next);

                Assert.Contains(nameof(MainViewModel.GripDimensionFields), changed);
                Assert.False(Active(model).IsRefused);
                Assert.Equal(next, Active(model).Text);
                Assert.False(row.IsRefused);
            }
        }

        [Fact]
        public void TheFieldIsDrawnWithARedFrameAndTheTextSelected_AndKeepsItsSize()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        _ = PackUriHelper.UriSchemePack;
                        MainViewModel model = Stretched(folder);
                        var workspace = new CadWorkspace { DataContext = model };
                        Lay(workspace);
                        model.CommandText = "a";
                        Lay(workspace);
                        Border typed = Field(workspace);
                        var size = new Size(typed.ActualWidth, typed.ActualHeight);

                        model.SubmitCommand();
                        Lay(workspace);

                        Border refused = Field(workspace);
                        Assert.Equal(new Thickness(2), refused.BorderThickness);
                        Assert.Equal(
                            ((SolidColorBrush)workspace.FindResource("GhProblem")).Color,
                            ((SolidColorBrush)refused.BorderBrush).Color
                        );
                        Assert.Equal(size, new Size(refused.ActualWidth, refused.ActualHeight));
                        TextBlock value = Descendants<TextBlock>(refused).Single(t => t.Name == "Value");
                        Assert.Equal(Colors.White, ((SolidColorBrush)value.Foreground).Color);
                        Assert.Equal(
                            ((SolidColorBrush)workspace.FindResource("GhAccent")).Color,
                            ((SolidColorBrush)value.Background).Color
                        );

                        model.AddTyped("2");
                        Lay(workspace);
                        Border after = Field(workspace);
                        Assert.Equal(new Thickness(1), after.BorderThickness);
                        Assert.Null(Descendants<TextBlock>(after).Single(t => t.Name == "Value").Background);
                        workspace.DrawingCanvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new InvalidOperationException("The STA thread failed.", failure);
            }
        }

        // The border of the row of the field active.
        private static Border Field(CadWorkspace workspace)
        {
            var list = workspace.GripDimensionList;
            var row = list.Items.Cast<DynamicInputDimensionViewModel>().Single(f => f.IsActive);
            var container = (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(row);
            return Descendants<Border>(container).First();
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Descendants<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        private static void Lay(CadWorkspace workspace)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                workspace.Measure(new Size(1600, 960));
                workspace.Arrange(new Rect(0, 0, 1600, 960));
                workspace.UpdateLayout();
                workspace.DrawingCanvas.RenderNow();
            }
        }
    }
}
