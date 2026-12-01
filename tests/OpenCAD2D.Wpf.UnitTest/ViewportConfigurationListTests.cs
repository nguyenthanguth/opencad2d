using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonWave4Harness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The View tab's Viewport Configuration list as the app UI design's board draws it: AutoCAD 2021's twelve items in its order,
    /// each a picture of its tiles (24 pixels, vector, tiles filled #4A5361 with a pixel edge #C9D1DB) then its name, and each
    /// running -VPORTS with the answers that make it. No window is shown: the tab is laid out offscreen.
    /// </summary>
    public sealed class ViewportConfigurationListTests
    {
        private const double Third = 16.0 / 3.0;

        /// <summary>The design's tiles, each on the 16 frame as the board draws them, and the line each item runs.</summary>
        private static readonly (string Name, string Line, double[][] Tiles)[] Design =
        {
            ("Single", "-VPORTS SI", new[] { new double[] { 0, 0, 16, 16 } }),
            (
                "Two: Vertical",
                "-VPORTS 2 Vertical",
                new[] { new double[] { 0, 0, 8, 16 }, new double[] { 8, 0, 8, 16 } }
            ),
            (
                "Two: Horizontal",
                "-VPORTS 2 Horizontal",
                new[] { new double[] { 0, 0, 16, 8 }, new double[] { 0, 8, 16, 8 } }
            ),
            (
                "Three: Right",
                "-VPORTS 3 Right",
                new[] { new double[] { 0, 0, 8, 8 }, new double[] { 0, 8, 8, 8 }, new double[] { 8, 0, 8, 16 } }
            ),
            (
                "Three: Left",
                "-VPORTS 3 Left",
                new[] { new double[] { 0, 0, 8, 16 }, new double[] { 8, 0, 8, 8 }, new double[] { 8, 8, 8, 8 } }
            ),
            (
                "Three: Above",
                "-VPORTS 3 Above",
                new[] { new double[] { 0, 0, 16, 8 }, new double[] { 0, 8, 8, 8 }, new double[] { 8, 8, 8, 8 } }
            ),
            (
                "Three: Below",
                "-VPORTS 3 Below",
                new[] { new double[] { 0, 0, 8, 8 }, new double[] { 8, 0, 8, 8 }, new double[] { 0, 8, 16, 8 } }
            ),
            (
                "Three: Vertical",
                "-VPORTS 3 Vertical",
                new[] { new[] { 0, 0, Third, 16 }, new[] { Third, 0, Third, 16 }, new[] { 2 * Third, 0, Third, 16 } }
            ),
            (
                "Three: Horizontal",
                "-VPORTS 3 Horizontal",
                new[] { new[] { 0, 0, 16, Third }, new[] { 0, Third, 16, Third }, new[] { 0, 2 * Third, 16, Third } }
            ),
            (
                "Four: Equal",
                "-VPORTS 4",
                new[]
                {
                    new double[] { 0, 0, 8, 8 },
                    new double[] { 8, 0, 8, 8 },
                    new double[] { 0, 8, 8, 8 },
                    new double[] { 8, 8, 8, 8 },
                }
            ),
            (
                "Four: Right",
                "-VPORTS 4Right",
                new[]
                {
                    new double[] { 0, 0, 11, 16 },
                    new[] { 11, 0, 5, Third },
                    new[] { 11, Third, 5, Third },
                    new[] { 11, 2 * Third, 5, Third },
                }
            ),
            (
                "Four: Left",
                "-VPORTS 4Left",
                new[]
                {
                    new[] { 0, 0, 5, Third },
                    new[] { 0, Third, 5, Third },
                    new[] { 0, 2 * Third, 5, Third },
                    new double[] { 5, 0, 11, 16 },
                }
            ),
        };

        // How many tiles each item leaves from one viewport, in the order of the list.
        private static readonly int[] TileCounts = { 1, 2, 2, 3, 3, 3, 3, 3, 3, 4, 4, 4 };

        [Fact]
        public void TheListHoldsAutoCADsTwelveItemsInItsOrder_EachWithTheTilesOfTheDesignsPicture()
        {
            Assert.Equal(Design.Select(d => d.Name), ViewportConfigurationList.Items.Select(i => i.Name));
            Assert.Equal(Design.Select(d => d.Line), ViewportConfigurationList.Items.Select(i => i.CommandLine));

            for (int i = 0; i < Design.Length; i++)
            {
                IReadOnlyList<Rect> tiles = ViewportConfigurationList.Items[i].Tiles;
                Assert.True(Design[i].Tiles.Length == tiles.Count, Design[i].Name + " has " + tiles.Count + " tiles.");

                for (int t = 0; t < tiles.Count; t++)
                {
                    double[] want = Design[i].Tiles[t];
                    Assert.Equal(want[0], tiles[t].X, 6);
                    Assert.Equal(want[1], tiles[t].Y, 6);
                    Assert.Equal(want[2], tiles[t].Width, 6);
                    Assert.Equal(want[3], tiles[t].Height, 6);
                }
            }
        }

        [Fact]
        public void EachPictureIsVectorGeometryOnA24Grid_TheTilesFromFourFilled4A5361AndEdgedC9D1DBAPixelWide()
        {
            foreach (ViewportConfigurationItem item in ViewportConfigurationList.Items)
            {
                DrawingImage picture = ViewportConfigurationList.PictureOf(item.Name);

                Assert.NotNull(picture);
                Assert.True(picture.IsFrozen);
                Assert.Same(picture, ViewportConfigurationList.PictureOf(item.Name));
                Assert.Equal(24.0, picture.Width, 6);
                Assert.Equal(24.0, picture.Height, 6);

                var group = (DrawingGroup)picture.Drawing;
                var tiles = (GeometryDrawing)group.Children.Last();
                var geometry = (GeometryGroup)tiles.Geometry;
                var shown = geometry.Children.Cast<RectangleGeometry>().Select(r => r.Rect).ToList();

                Assert.Equal(item.Tiles.Count, shown.Count);

                for (int t = 0; t < shown.Count; t++)
                {
                    Assert.Equal(4.0 + item.Tiles[t].X, shown[t].X, 6);
                    Assert.Equal(4.0 + item.Tiles[t].Y, shown[t].Y, 6);
                    Assert.Equal(item.Tiles[t].Width, shown[t].Width, 6);
                    Assert.Equal(item.Tiles[t].Height, shown[t].Height, 6);
                }

                Assert.Equal(Color.FromRgb(0x4A, 0x53, 0x61), ((SolidColorBrush)tiles.Brush).Color);
                Assert.Equal(Color.FromRgb(0xC9, 0xD1, 0xDB), ((SolidColorBrush)tiles.Pen.Brush).Color);
                Assert.Equal(1.0, tiles.Pen.Thickness, 6);
                Assert.Equal(PenLineJoin.Miter, tiles.Pen.LineJoin);
            }

            Assert.Null(ViewportConfigurationList.PictureOf("Five: Equal"));
        }

        [Fact]
        public void TheMenuOfTheViewportConfigurationSplit_ShowsThePictureBesideEachName_AndRunsTheLineOfItsItem()
        {
            OnTab(
                m => m.ViewTab,
                3000,
                (model, workspace, strip) =>
                {
                    var configuration = (ButtonBase)BodyControls(Panel(strip, "Model Viewports"))[0];
                    List<MenuItem> items = MenuOf(SplitArrowOf(configuration));

                    Assert.Equal(Design.Select(d => d.Name), items.Select(Norm));
                    Assert.Equal(Design.Select(d => d.Line), items.Select(i => (string)i.CommandParameter));

                    foreach (MenuItem item in items)
                    {
                        item.ApplyTemplate();
                        Image image = Descendants(item).OfType<Image>().Single();

                        Assert.Same(ViewportConfigurationList.PictureOf((string)item.Header), image.Source);
                        Assert.Equal(24.0, image.Width, 6);
                        Assert.Equal(24.0, image.Height, 6);
                    }
                }
            );
        }

        [Fact]
        public void EachItemOfTheMenu_MakesItsConfigurationFromOneViewport()
        {
            OnTab(
                m => m.ViewTab,
                3000,
                (model, workspace, strip) =>
                {
                    var configuration = (ButtonBase)BodyControls(Panel(strip, "Model Viewports"))[0];
                    List<MenuItem> items = MenuOf(SplitArrowOf(configuration));
                    MenuItem single = items.Single(i => Norm(i) == "Single");

                    for (int i = 0; i < items.Count; i++)
                    {
                        Pick(single);
                        model.Escape();
                        Assert.Single(model.Document.TiledViewports.Tiles);

                        Pick(items[i]);
                        model.Escape();

                        Assert.True(
                            TileCounts[i] == model.Document.TiledViewports.Tiles.Count,
                            Norm(items[i]) + " made " + model.Document.TiledViewports.Tiles.Count + " tiles."
                        );
                    }
                }
            );
        }

        [Fact]
        public void FourRightAndFourLeft_MakeTheTilesAutoCADsRibbonMakes_AndTheirPicturesShowTheLargeTileOnTheSameSide()
        {
            OnTab(
                m => m.ViewTab,
                3000,
                (model, workspace, strip) =>
                {
                    var configuration = (ButtonBase)BodyControls(Panel(strip, "Model Viewports"))[0];
                    List<MenuItem> items = MenuOf(SplitArrowOf(configuration));

                    Pick(items.Single(i => Norm(i) == "Four: Right"));
                    model.Escape();

                    Assert.Equal(
                        new[]
                        {
                            "0.7500,0.3333 1.0000,0.6667",
                            "0.7500,0.6667 1.0000,1.0000",
                            "0.0000,0.0000 0.7500,1.0000",
                            "0.7500,0.0000 1.0000,0.3333",
                        },
                        model.Document.TiledViewports.Tiles.Select(t => t.Corners)
                    );

                    Pick(items.Single(i => Norm(i) == "Four: Left"));
                    model.Escape();

                    Assert.Equal(
                        new[]
                        {
                            "0.0000,0.3333 0.2500,0.6667",
                            "0.0000,0.6667 0.2500,1.0000",
                            "0.2500,0.0000 1.0000,1.0000",
                            "0.0000,0.0000 0.2500,0.3333",
                        },
                        model.Document.TiledViewports.Tiles.Select(t => t.Corners)
                    );

                    // The picture of Four: Right has its large tile on the left, as the tiles it makes; Four: Left's on the right.
                    Rect largeRight = ViewportConfigurationList.Items.Single(i => i.Name == "Four: Right").Tiles[0];
                    Rect largeLeft = ViewportConfigurationList.Items.Single(i => i.Name == "Four: Left").Tiles[3];
                    Assert.Equal(0.0, largeRight.X, 6);
                    Assert.Equal(16.0, largeLeft.X + largeLeft.Width, 6);
                }
            );
        }

        [Fact]
        public void TheItemsRetileTheWholeDisplayAsAutoCADsRibbonDoes_AndAreOneUndoStep()
        {
            OnTab(
                m => m.ViewTab,
                3000,
                (model, workspace, strip) =>
                {
                    var configuration = (ButtonBase)BodyControls(Panel(strip, "Model Viewports"))[0];
                    List<MenuItem> items = MenuOf(SplitArrowOf(configuration));
                    MenuItem Item(string name) => items.Single(i => Norm(i) == name);

                    // From Four: Equal, Two: Vertical gives two tiles (it split the current one of the four before), and one
                    // Undo takes it back to the four.
                    Pick(Item("Four: Equal"));
                    model.Escape();
                    Assert.Equal(4, model.Document.TiledViewports.Tiles.Count);
                    string[] four = model.Document.TiledViewports.Tiles.Select(t => t.Id + " " + t.Corners).ToArray();

                    Pick(Item("Two: Vertical"));
                    model.Escape();

                    Assert.Equal(
                        new[] { "3 0.5000,0.0000 1.0000,1.0000", "2 0.0000,0.0000 0.5000,1.0000" },
                        model.Document.TiledViewports.Tiles.Select(t => t.Id + " " + t.Corners)
                    );

                    Assert.True(model.Document.Undo());
                    Assert.Equal(four, model.Document.TiledViewports.Tiles.Select(t => t.Id + " " + t.Corners));

                    // Four: Right from another configuration is the whole display too, and one step.
                    Pick(Item("Three: Left"));
                    model.Escape();
                    Pick(Item("Four: Right"));
                    model.Escape();
                    Assert.Equal(4, model.Document.TiledViewports.Tiles.Count);
                    Assert.Equal("0.7500,0.3333 1.0000,0.6667", model.Document.TiledViewports.Current.Corners);
                    Assert.True(model.Document.Undo());
                    Assert.Equal(3, model.Document.TiledViewports.Tiles.Count);
                }
            );
        }
    }
}
