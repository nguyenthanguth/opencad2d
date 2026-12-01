using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Two faults of the tiles of model space (VPORTS): clicking from tile to tile moved the views between them and gave the
    /// current tile the label of the canvas, and an object selected in one tile showed selected, with grips, in that tile alone.
    /// The area of the tiles is 1600 by 900, the canvas laid over the current tile as the workspace lays it.
    /// </summary>
    public class TiledViewportFaultsTests
    {
        private const double AreaWidth = 1600.0;
        private const double AreaHeight = 900.0;

        /// <summary>A line 100 long on the X axis, a rectangle round the origin and a circle at (300, 0).</summary>
        private static DxfDatabase Drawing()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(300, 0, 0), GeoVector3.ZAxis, 25));
            return db;
        }

        private static DisplayBox BoxOf(CadTiledViewport tile) =>
            new DisplayBox(tile.Left, tile.Bottom, tile.Right, tile.Top);

        /// <summary>What the workspace does after the tiles changed: the canvas takes the size of the current tile's place.</summary>
        private static void Lay(MainViewModel model)
        {
            Rect place = CadTilesView.Place(BoxOf(model.ModelTiles.Current), AreaWidth, AreaHeight, 1.0);
            model.SetCanvasSize(place.Width, place.Height);
        }

        /// <summary>The view of each tile by its number: the canvas's for the current tile, the record's for the others.</summary>
        private static SortedDictionary<int, double[]> Views(MainViewModel model)
        {
            var views = new SortedDictionary<int, double[]>();

            foreach (CadTiledViewport tile in model.ModelTiles.Tiles)
            {
                views[tile.Id] = ReferenceEquals(tile, model.ModelTiles.Current)
                    ? new[] { model.View.CenterX, model.View.CenterY, model.View.Height / model.View.PixelsPerUnit }
                    : new[] { tile.Center.X, tile.Center.Y, tile.Height };
            }

            return views;
        }

        private static void AssertSame(SortedDictionary<int, double[]> expected, SortedDictionary<int, double[]> actual)
        {
            Assert.Equal(expected.Keys, actual.Keys);

            foreach (int id in expected.Keys)
            {
                for (int i = 0; i < 3; i++)
                {
                    Assert.True(
                        Math.Abs(expected[id][i] - actual[id][i]) < 1E-6 * Math.Max(1.0, Math.Abs(expected[id][i])),
                        "tile " + id + " value " + i + ": " + expected[id][i] + " became " + actual[id][i]
                    );
                }
            }
        }

        [Fact]
        public void SwitchingTheCurrentTile_TwelveTimes_LeavesTheViewOfEveryTileAsItWas()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("tiles.dxf", Drawing())));
                model.SetCanvasSize(AreaWidth, AreaHeight);
                model.Execute("-VPORTS");
                model.Execute("3");
                model.Execute("R");
                CadTiledViewports tiles = model.ModelTiles;
                tiles.AreaAspect = AreaWidth / AreaHeight;
                Lay(model);

                // Three tiles of three shapes, each with a view of its own.
                tiles.Tiles[1].Center = new GeoPoint2(300, 0);
                tiles.Tiles[1].Height = 120;
                tiles.Tiles[2].Center = new GeoPoint2(50, 25);
                tiles.Tiles[2].Height = 700;
                model.View.ZoomToHeight(10, 20, 90);
                model.NotifyViewChangedByUser();
                SortedDictionary<int, double[]> before = Views(model);
                Assert.Equal(3, before.Count);

                for (int step = 0; step < 12; step++)
                {
                    int next = tiles.Tiles[1 + step % 2].Id;
                    Assert.True(model.ActivateTile(next));
                    Lay(model);
                    AssertSame(before, Views(model));
                }
            }
        }

        [Fact]
        public void EveryTileKeepsItsLabel_WhicheverTileIsCurrent()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("labels.dxf", Drawing())));
                model.SetCanvasSize(AreaWidth, AreaHeight);
                Assert.Equal(MainViewModel.ModelViewportLabel, model.ViewportLabel);
                model.Execute("-VPORTS");
                model.Execute("3");
                model.Execute("R");
                CadTiledViewports tiles = model.ModelTiles;

                // The tiles look down on the plan, whichever is current; the canvas says what the tile it lies on says.
                for (int step = 0; step < 6; step++)
                {
                    Assert.True(model.ActivateTile(tiles.Tiles[1 + step % 2].Id));
                    Assert.Equal(MainViewModel.TileViewportLabel, model.ViewportLabel);
                }

                Assert.Equal("[-][Top][2D Wireframe]", MainViewModel.TileViewportLabel);
            }
        }

        /// <summary>Counts the pixels of a rectangle of a picture that are within a few levels of a colour.</summary>
        private static int Pixels(BitmapSource picture, Rect rect, int rgb)
        {
            var bytes = new byte[picture.PixelWidth * picture.PixelHeight * 4];
            picture.CopyPixels(bytes, picture.PixelWidth * 4, 0);
            int found = 0;

            for (int y = (int)rect.Top; y < (int)rect.Bottom && y < picture.PixelHeight; y++)
            {
                for (int x = (int)rect.Left; x < (int)rect.Right && x < picture.PixelWidth; x++)
                {
                    int at = (y * picture.PixelWidth + x) * 4;
                    int blue = bytes[at];
                    int green = bytes[at + 1];
                    int red = bytes[at + 2];

                    if (
                        Math.Abs(red - ((rgb >> 16) & 0xFF)) < 8
                        && Math.Abs(green - ((rgb >> 8) & 0xFF)) < 8
                        && Math.Abs(blue - (rgb & 0xFF)) < 8
                    )
                    {
                        found++;
                    }
                }
            }

            return found;
        }

        [Fact]
        public void AnObjectSelected_IsDrawnSelectedWithItsGrips_InEveryTileButTheCurrentOne()
        {
            using (var folder = new TestFolder())
            {
                Exception failure = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("select.dxf", Drawing())));
                        model.SetCanvasSize(AreaWidth, AreaHeight);
                        model.Execute("-VPORTS");
                        model.Execute("3");
                        model.Execute("R");
                        model.ModelTiles.AreaAspect = AreaWidth / AreaHeight;
                        Lay(model);

                        // The selection in blue and the grips in green, so that each can be told from the white line.
                        var options = new CanvasOptions { SelectionColor = 0x0000FF, GripColor = 0x00FF00 };
                        var tilesView = new CadTilesView { GripSize = 5 };
                        tilesView.Attach(model, options);
                        var target = new RenderTargetBitmap(
                            (int)AreaWidth,
                            (int)AreaHeight,
                            96,
                            96,
                            PixelFormats.Pbgra32
                        );

                        void Draw()
                        {
                            tilesView.Refresh();
                            tilesView.Measure(new Size(AreaWidth, AreaHeight));
                            tilesView.Arrange(new Rect(0, 0, AreaWidth, AreaHeight));
                            target.Render(tilesView);
                        }

                        var others = model
                            .ModelTiles.Tiles.Skip(1)
                            .Select(t => CadTilesView.Place(BoxOf(t), AreaWidth, AreaHeight, 1.0))
                            .ToList();
                        Draw();

                        foreach (Rect rect in others)
                        {
                            Assert.Equal(0, Pixels(target, rect, 0x0000FF));
                            Assert.Equal(0, Pixels(target, rect, 0x00FF00));
                        }

                        // The first line is selected: the canvas says so in its options, as it does while it draws.
                        string handle = model.Document.ModelSpace.Block.OfType<DxfLine>().First().Handle;
                        model.Document.Selection.Set(new[] { handle });
                        options.Selected = new[] { handle };
                        Draw();

                        foreach (Rect rect in others)
                        {
                            Assert.True(Pixels(target, rect, 0x0000FF) > 20, "the line is drawn selected");
                            Assert.True(Pixels(target, rect, 0x00FF00) > 20, "its grips are drawn");
                        }

                        // While a command runs the grips are gone, as they are on the canvas; the selection stays.
                        model.Execute("LINE");
                        Draw();

                        foreach (Rect rect in others)
                        {
                            Assert.True(Pixels(target, rect, 0x0000FF) > 20);
                            Assert.Equal(0, Pixels(target, rect, 0x00FF00));
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                Assert.Null(failure);
            }
        }

        [Fact]
        public void InTheWorkspace_ASelectionOfTheCanvas_IsDrawnInTheOtherTilesToo_WithGrips()
        {
            using (var folder = new TestFolder())
            {
                Exception failure = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("workspace.dxf", Drawing())));
                        var workspace = new CadWorkspace { DataContext = model };
                        workspace.Measure(new Size(1600, 960));
                        workspace.Arrange(new Rect(0, 0, 1600, 960));
                        workspace.UpdateLayout();
                        model.Execute("-VPORTS");
                        model.Execute("3");
                        model.Execute("R");
                        workspace.UpdateLayout();
                        CadCanvas canvas = workspace.DrawingCanvas;
                        canvas.RenderNow();
                        CadTilesView tilesView = workspace.TilesView;

                        // A pass is never slow here (the first of a run takes the time of loading), so that nothing waits to settle.
                        tilesView.SlowAfter = TimeSpan.FromSeconds(30);
                        var others = model
                            .ModelTiles.Tiles.Skip(1)
                            .Select(t =>
                                CadTilesView.Place(BoxOf(t), tilesView.ActualWidth, tilesView.ActualHeight, 1.0)
                            )
                            .ToList();
                        Assert.Equal(2, others.Count);

                        // Nothing selected: no blue in the other tiles, the drawing is white on black.
                        var target = new RenderTargetBitmap(
                            (int)tilesView.ActualWidth,
                            (int)tilesView.ActualHeight,
                            96,
                            96,
                            PixelFormats.Pbgra32
                        );
                        target.Render(tilesView);

                        foreach (Rect rect in others)
                        {
                            Assert.Equal(0, Pixels(target, rect, canvas.Options.SelectionColor));
                        }

                        // A line is selected, as a click on the canvas does: the tiles take it from the canvas as it draws.
                        model.Document.Selection.Set(
                            new[] { model.Document.ModelSpace.Block.OfType<DxfLine>().First().Handle }
                        );
                        canvas.RenderNow();
                        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                        workspace.UpdateLayout();
                        target = new RenderTargetBitmap(
                            (int)tilesView.ActualWidth,
                            (int)tilesView.ActualHeight,
                            96,
                            96,
                            PixelFormats.Pbgra32
                        );
                        target.Render(tilesView);

                        foreach (Rect rect in others)
                        {
                            Assert.True(Pixels(target, rect, canvas.Options.SelectionColor) > 20);
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                Assert.Null(failure);
            }
        }
    }
}
