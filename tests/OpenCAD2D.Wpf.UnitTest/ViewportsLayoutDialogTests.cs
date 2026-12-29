using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// VPORTS in a layout: AutoCAD 2021's Viewports dialog of one page, then "Specify first corner or [Fit] &lt;Fit&gt;:" and the
    /// viewports picked, the view chosen for the top left tile in the top left viewport.
    /// </summary>
    public sealed class ViewportsLayoutDialogTests
    {
        private static MainViewModel Layout(TestFolder folder)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            db.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "V1",
                    CenterPoint = new GeoPoint2(40, 30),
                    Height = 50,
                    Width = 10,
                }
            );
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("vports.dxf", db)));
            model.SelectSpace(model.Document.Spaces.First(s => s.Name == "Layout1"));
            return model;
        }

        private static List<DxfViewport> Made(MainViewModel model) =>
            model
                .Document.CurrentSpace.Layout.GetViewports()
                .Where(v => v.Number != 1)
                .OrderBy(v => v.CenterPoint.X)
                .ThenBy(v => v.CenterPoint.Y)
                .ToList();

        [Fact]
        public void TheDialogHasAutoCadsElevenEntries_CurrentName_AndASpacingGreyForTheActiveConfiguration()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder);
                ViewportsViewModel asked = null;
                model.ShowViewports = dialog =>
                {
                    asked = dialog;
                    return false;
                };

                model.StartCommandCommand.Execute("VPORTS");

                Assert.NotNull(asked);
                Assert.True(asked.IsLayout);
                Assert.Equal(
                    new[] { ViewportsViewModel.ActiveConfiguration }.Concat(CadTiledViewports.StandardNames.Take(10)),
                    asked.Configurations
                );
                Assert.Equal("Four: Equal", asked.Configurations.Last());
                Assert.Equal(string.Empty, asked.CurrentName);
                Assert.False(asked.HasSpacing);
                Assert.Equal("0.00", asked.Spacing);
                asked.IsNamedTab = true;
                Assert.False(asked.IsNamedTab);

                asked.Configuration = "Three: Right";
                Assert.Equal("Three: Right", asked.CurrentName);
                Assert.True(asked.HasSpacing);
                Assert.Equal(3, asked.Preview.Count);

                // Cancelled: nothing asked, nothing made.
                Assert.False(model.IsCommandRunning);
                Assert.Empty(Made(model));
            }
        }

        [Fact]
        public void OkAsksFitOnTheCommandLine_AndTheViewPickedGoesToTheTopLeftViewport_OneUndoStep()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder);
                int tiles = model.Document.TiledViewports.Tiles.Count;
                model.ShowViewports = dialog =>
                {
                    dialog.Configuration = "Three: Right";
                    dialog.ChangeViewTo = "V1";
                    dialog.Spacing = "5";
                    return true;
                };

                model.StartCommandCommand.Execute("VPORTS");
                Assert.StartsWith("Specify first corner", model.Session.Prompt.Message);
                model.CommandText = string.Empty;
                model.SubmitCommand();

                Assert.False(model.IsCommandRunning);
                Assert.Equal(tiles, model.Document.TiledViewports.Tiles.Count);
                Assert.Equal("Layout1", model.Document.CurrentSpace.Name);
                Assert.Null(model.Document.ActiveViewport);
                List<DxfViewport> made = Made(model);
                Assert.Equal(3, made.Count);
                DisplayBox area = model.Document.CurrentSpace.PrintableBounds;

                // Two on the left, one over the other, one on the right; equally wide, 5 between them.
                DxfViewport low = made[0];
                DxfViewport high = made[1];
                DxfViewport right = made[2];
                Assert.Equal((area.Width - 5.0) / 2.0, right.Width, 9);
                Assert.Equal(right.Width, high.Width, 9);
                Assert.Equal((area.Height - 5.0) / 2.0, high.Height, 9);
                Assert.Equal(area.Height, right.Height, 9);
                Assert.Equal(area.MinX, high.CenterPoint.X - high.Width / 2.0, 9);
                Assert.Equal(area.MaxX, right.CenterPoint.X + right.Width / 2.0, 9);
                Assert.Equal(5.0, right.CenterPoint.X - right.Width / 2.0 - (high.CenterPoint.X + high.Width / 2.0), 9);
                Assert.Equal(5.0, high.CenterPoint.Y - high.Height / 2.0 - (low.CenterPoint.Y + low.Height / 2.0), 9);

                Assert.Equal(40.0, high.ViewCenter.X, 9);
                Assert.Equal(30.0, high.ViewCenter.Y, 9);
                Assert.Equal(Math.Max(50.0, 10.0 * high.Height / high.Width), high.ViewHeight, 9);
                Assert.NotEqual(40.0, right.ViewCenter.X, 6);

                Assert.True(model.Document.Undo());
                Assert.Empty(Made(model));
                Assert.True(model.Document.Redo());
                Assert.Equal(3, Made(model).Count);
            }
        }

        [Fact]
        public void TheActiveConfigurationMakesAViewportForEachTileOfModelSpace()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder);
                Assert.Null(model.Document.TiledViewports.SplitAs("Two: Vertical", true));
                model.ShowViewports = dialog => true;

                model.StartCommandCommand.Execute("VPORTS");
                model.CommandText = string.Empty;
                model.SubmitCommand();

                List<DxfViewport> made = Made(model);
                Assert.Equal(2, made.Count);
                Assert.Equal(model.Document.CurrentSpace.PrintableBounds.Width / 2.0, made[0].Width, 9);
            }
        }

        [Theory]
        [InlineData("-1")]
        [InlineData("x")]
        public void ASpacingThatIsNoneIsRefusedInTheDialog(string typed)
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder);
                var answers = new Queue<bool>(new[] { true, false });
                string said = null;
                model.ShowViewports = dialog =>
                {
                    said = dialog.Message;
                    dialog.Configuration = "Single";
                    dialog.Spacing = typed;
                    return answers.Dequeue();
                };

                model.StartCommandCommand.Execute("VPORTS");

                Assert.Equal("Viewport spacing is a number, 0 or more.", said);
                Assert.False(model.IsCommandRunning);
                Assert.Empty(Made(model));
            }
        }

        [Fact]
        public void TheWindowShowsOnePage()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Layout(folder);
                ViewportsViewModel asked = null;
                model.ShowViewports = dialog =>
                {
                    asked = dialog;
                    return false;
                };
                model.StartCommandCommand.Execute("VPORTS");
                asked.Configuration = "Two: Vertical";

                PythonWindowKit.OnWindowThread(() =>
                {
                    var window = new ViewportsWindow(asked);

                    try
                    {
                        FrameworkElement body = window.Body;
                        window.Content = null;
                        body.DataContext = asked;
                        body.Measure(new Size(760, 560));
                        body.Arrange(new Rect(0, 0, 760, 560));
                        body.UpdateLayout();
                        List<string> words = Shown(body).ToList();

                        Assert.Contains("Current name:", words);
                        Assert.Contains("Two: Vertical", words);
                        Assert.Contains("Viewport Spacing:", words);
                        Assert.DoesNotContain("New name:", words);
                        Assert.DoesNotContain("Apply to:", words);
                        Assert.DoesNotContain("Named Viewports", words);
                    }
                    finally
                    {
                        window.Close();
                    }
                });
            }
        }

        // The texts of what is not collapsed.
        private static IEnumerable<string> Shown(DependencyObject parent)
        {
            if (parent is UIElement element && element.Visibility != Visibility.Visible)
            {
                yield break;
            }

            if (parent is TextBlock text)
            {
                yield return text.Text;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                foreach (string below in Shown(VisualTreeHelper.GetChild(parent, i)))
                {
                    yield return below;
                }
            }
        }
    }
}
