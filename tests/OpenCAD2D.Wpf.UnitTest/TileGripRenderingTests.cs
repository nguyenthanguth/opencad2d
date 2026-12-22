using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Grips drawn in the other tiles of model space (<see cref="CadTilesView"/>) match the canvas (<see cref="CadCanvas"/>)
    /// for every grip shape (plain square, segment-middle bar, table stretch and break triangles, MTEXT width/height/corner
    /// triangles and dynamic block custom grips) and show the hot grips of a running GRIP edit while keeping hover per tile.
    /// </summary>
    public sealed class TileGripRenderingTests
    {
        private const int TileWidth = 800;
        private const int TileHeight = 600;
        private const double AreaWidth = 1600.0;
        private const double AreaHeight = 600.0;
        private const int Grip = 0x3D9BFF;
        private const int Dynamic = 0x00BFFF;
        private const int Hot = 0xF85149;
        private const int Hover = 0xFF7F7F;
        private const int NotOffered = 0x5B6573;

        private static void OnSta(Action body)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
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

        private static int[] Render(Visual visual, int width, int height)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var pixels = new int[width * height];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        private static int Pixel(int[] pixels, int stride, Point at, double dx = 0.0, double dy = 0.0) =>
            pixels[(int)Math.Round(at.Y + dy) * stride + (int)Math.Round(at.X + dx)] & 0xFFFFFF;

        private static Point ScreenOf(CadView view, Rect rect, GeoPoint2 point)
        {
            view.DrawingToPixel(point.X, point.Y, out double px, out double py);
            return new Point(rect.X + px, rect.Y + py);
        }

        /// <summary>Builds a drawing with a polyline, MTEXT, table and dynamic block placed side by side.</summary>
        private static DxfDatabase RichDrawing(
            out string polyHandle,
            out string mtextHandle,
            out string tableHandle,
            out string blockHandle
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            if (database.TableStyleDictionary == null)
            {
                database.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            database.TableStyleDictionary.SetAt("Standard", new DxfTableStyle());

            var poly = new DxfPolyline { Closed = false };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(40, 20), 0, 0, 0);
            database.ModelSpace.AppendEntity(poly);
            polyHandle = poly.Handle;

            var mtext = new DxfMText
            {
                Contents = "Plate\\PBeam",
                Location = new GeoPoint3(60, 40, 0),
                TextHeight = 2.5,
                Width = 30.0,
                Height = 15.0,
            };
            database.ModelSpace.AppendEntity(mtext);
            mtextHandle = mtext.Handle;

            var table = new DxfTable(new GeoPoint3(110, 40, 0), 3, 2, 9.0, 25.0);
            database.ModelSpace.AppendEntity(table);
            tableHandle = table.Handle;

            var panel = new DxfBlockTableRecord { Name = "OC_TILE_PANEL", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(panel);
            DxfLine[] sides =
            {
                new DxfLine(new GeoPoint3(30, 0, 0), new GeoPoint3(30, 20, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)),
                new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(30, 20, 0)),
            };

            foreach (DxfLine side in sides)
            {
                panel.AppendEntity(side);
            }

            DxfBlockLinearParameter width = panel.AddLinearParameter(
                "Width",
                null,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(30, 0, 0),
                -10,
                DxfBlockParameterValueSet.List(new[] { 30.0, 50.0 })
            );
            panel.AddStretchAction(width, new GeoPoint2(25, -5), new GeoPoint2(35, 25), sides);
            var insert = new DxfBlockReference(new GeoPoint3(180, 10, 0), panel);
            database.ModelSpace.AppendEntity(insert);
            blockHandle = insert.Handle;

            return database;
        }

        private static void SetupTwoVerticalTiles(
            MainViewModel model,
            DxfDatabase database,
            GeoPoint2 center,
            double viewHeight,
            out CadTiledViewport otherTile,
            out Rect otherRect,
            out CadView otherView
        )
        {
            model.OpenDocument(CadDocument.From(database, "tiles.dxf"), "tiles.dxf");
            model.SetCanvasSize(AreaWidth, AreaHeight);
            model.Execute("-VPORTS");
            model.Execute("2");
            model.Execute("V");
            model.ModelTiles.AreaAspect = AreaWidth / AreaHeight;
            otherTile = model.ModelTiles.Tiles[1];
            otherTile.Center = center;
            otherTile.Height = viewHeight;
            otherRect = CadTilesView.Place(
                new DisplayBox(otherTile.Left, otherTile.Bottom, otherTile.Right, otherTile.Top),
                AreaWidth,
                AreaHeight,
                1.0
            );
            otherView = new CadView(otherRect.Width, otherRect.Height);
            otherView.ZoomToHeight(center.X, center.Y, viewHeight);
        }

        private static int[] RenderTile(
            MainViewModel model,
            CanvasOptions options,
            out CadTilesView tilesView,
            int gripSize = 5
        )
        {
            tilesView = new CadTilesView { GripSize = gripSize };
            tilesView.Attach(model, options);
            tilesView.Measure(new Size(AreaWidth, AreaHeight));
            tilesView.Arrange(new Rect(0, 0, AreaWidth, AreaHeight));
            tilesView.UpdateLayout();
            // OnRenderSizeChanged fires during the first UpdateLayout and clears _pictures; render once more so the cache is warm.
            tilesView.Refresh();
            tilesView.UpdateLayout();
            return Render(tilesView, (int)AreaWidth, (int)AreaHeight);
        }

        private static int[] RenderCanvasMatchingTile(
            MainViewModel model,
            Rect tileRect,
            GeoPoint2 center,
            double viewHeight,
            int gripSize = 5,
            int selectionColor = 0x3D9BFF
        )
        {
            int width = (int)tileRect.Width;
            int height = (int)tileRect.Height;
            var canvas = new CadCanvas
            {
                Document = model.Document,
                Space = model.Space,
                View = new CadView(width, height),
                Session = model.Session,
                Snap = model.Snap,
                GripSize = gripSize,
                ShowGrid = false,
            };
            canvas.Options.SelectionColor = selectionColor;

            try
            {
                canvas.Measure(new Size(width, height));
                canvas.Arrange(new Rect(0, 0, width, height));
                canvas.View.ZoomToHeight(center.X, center.Y, viewHeight);
                canvas.RenderNow();
                canvas.UpdateLayout();
                return Render(canvas, width, height);
            }
            finally
            {
                canvas.Dispose();
            }
        }

        /// <summary>Asserts every pixel of a grip's colour inside a square patch around the grip matches pixel-for-pixel between canvas and tile.</summary>
        private static void AssertGripMaskMatchesCanvas(
            int[] canvasPixels,
            int canvasWidth,
            Point canvasAt,
            int[] tilePixels,
            int tileStride,
            Point tileAt,
            int radius,
            int gripRgb,
            string label
        )
        {
            int cx = (int)Math.Round(canvasAt.X);
            int cy = (int)Math.Round(canvasAt.Y);
            int tx = (int)Math.Round(tileAt.X);
            int ty = (int)Math.Round(tileAt.Y);
            int matched = 0;
            int mismatches = 0;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    bool onCanvas = (canvasPixels[(cy + dy) * canvasWidth + (cx + dx)] & 0xFFFFFF) == gripRgb;
                    bool onTile = (tilePixels[(ty + dy) * tileStride + (tx + dx)] & 0xFFFFFF) == gripRgb;

                    if (onCanvas != onTile)
                    {
                        mismatches++;
                    }
                    else if (onCanvas)
                    {
                        matched++;
                    }
                }
            }

            Assert.True(matched > 20, $"{label}: expected grip pixels of 0x{gripRgb:X6}, found {matched}");
            Assert.True(mismatches == 0, $"{label}: {mismatches} grip mask pixels differ between canvas and tile");
        }

        /// <summary>Asserts every pixel inside a square patch around a grip matches between canvas and tile.</summary>
        private static void AssertGripPatchMatchesCanvas(
            int[] canvasPixels,
            int canvasWidth,
            Point canvasAt,
            int[] tilePixels,
            int tileStride,
            Point tileAt,
            int radius,
            string label
        )
        {
            int cx = (int)Math.Round(canvasAt.X);
            int cy = (int)Math.Round(canvasAt.Y);
            int tx = (int)Math.Round(tileAt.X);
            int ty = (int)Math.Round(tileAt.Y);
            int mismatches = 0;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int c = canvasPixels[(cy + dy) * canvasWidth + (cx + dx)] & 0xFFFFFF;
                    int t = tilePixels[(ty + dy) * tileStride + (tx + dx)] & 0xFFFFFF;

                    if (c != t)
                    {
                        mismatches++;
                    }
                }
            }

            Assert.True(mismatches == 0, $"{label}: {mismatches} pixels differ between canvas and tile");
        }

        [Fact]
        public void ATileDrawsATableGrip_AsTheCanvasDoes()
        {
            OnSta(() =>
            {
                DxfDatabase db = RichDrawing(out _, out _, out string tableHandle, out _);
                var model = new MainViewModel();
                var center = new GeoPoint2(135, 25);
                const double viewHeight = 80.0;
                SetupTwoVerticalTiles(model, db, center, viewHeight, out _, out Rect rect, out CadView view);
                model.Document.Selection.Set(new[] { tableHandle });
                // Distinct selection colour so the table's highlighted bottom edge cannot be confused with a blue grip.
                var options = new CanvasOptions { SelectionColor = 0x2288FF, Selected = new[] { tableHandle } };

                int[] tilePixels = RenderTile(model, options, out _);
                int[] canvasPixels = RenderCanvasMatchingTile(
                    model,
                    rect,
                    center,
                    viewHeight,
                    selectionColor: 0x2288FF
                );

                IReadOnlyList<CadGrip> grips = CadGrips.Of(model.Document.FindEntity(tableHandle));
                CadGrip widthGrip = grips.First(g => g.Kind == CadGripKind.TableWidth);
                CadGrip heightGrip = grips.First(g => g.Kind == CadGripKind.TableHeight);
                CadGrip sizeGrip = grips.First(g => g.Kind == CadGripKind.TableSize);
                CadGrip breakGrip = grips.First(g => g.Kind == CadGripKind.TableBreak);

                foreach (CadGrip stretchGrip in new[] { widthGrip, heightGrip, sizeGrip })
                {
                    Point tileAt = ScreenOf(view, rect, stretchGrip.Point);
                    Point canvasAt = ScreenOf(view, new Rect(0, 0, rect.Width, rect.Height), stretchGrip.Point);
                    AssertGripMaskMatchesCanvas(
                        canvasPixels,
                        (int)rect.Width,
                        canvasAt,
                        tilePixels,
                        (int)AreaWidth,
                        tileAt,
                        12,
                        Grip,
                        stretchGrip.Kind.ToString()
                    );
                }

                // TableWidth is a triangle pointing right, not a square: top-right corner is empty.
                Point tileWidthAt = ScreenOf(view, rect, widthGrip.Point);
                Assert.Equal(Grip, Pixel(tilePixels, (int)AreaWidth, tileWidthAt, 0, 0));
                Assert.NotEqual(Grip, Pixel(tilePixels, (int)AreaWidth, tileWidthAt, 5, -5));

                // TableBreak is the grey NotOffered triangle 8 px below the bottom edge, not a cold blue square.
                Point tileBreakAt = ScreenOf(view, rect, breakGrip.Point);
                Point canvasBreakAt = ScreenOf(view, new Rect(0, 0, rect.Width, rect.Height), breakGrip.Point);
                Assert.Equal(NotOffered, Pixel(tilePixels, (int)AreaWidth, tileBreakAt, 0, 8));
                Assert.NotEqual(Grip, Pixel(tilePixels, (int)AreaWidth, tileBreakAt, 0, 0));
                AssertGripMaskMatchesCanvas(
                    canvasPixels,
                    (int)rect.Width,
                    canvasBreakAt,
                    tilePixels,
                    (int)AreaWidth,
                    tileBreakAt,
                    16,
                    NotOffered,
                    "TableBreak"
                );
            });
        }

        [Fact]
        public void ATileDrawsAnMTextGrip_AsTheCanvasDoes()
        {
            OnSta(() =>
            {
                DxfDatabase db = RichDrawing(out _, out string mtextHandle, out _, out _);
                var model = new MainViewModel();
                var center = new GeoPoint2(75, 32);
                const double viewHeight = 45.0;
                SetupTwoVerticalTiles(model, db, center, viewHeight, out _, out Rect rect, out CadView view);
                model.Document.Selection.Set(new[] { mtextHandle });
                var options = new CanvasOptions { Selected = new[] { mtextHandle } };

                int[] tilePixels = RenderTile(model, options, out _);
                int[] canvasPixels = RenderCanvasMatchingTile(model, rect, center, viewHeight);

                IReadOnlyList<CadGrip> grips = CadGrips.Of(model.Document.FindEntity(mtextHandle));
                // Verify every MTEXT grip (base square, width triangle, height triangle, corner right-triangle) matches the canvas.
                foreach (CadGrip grip in grips)
                {
                    Point tileAt = ScreenOf(view, rect, grip.Point);
                    Point canvasAt = ScreenOf(view, new Rect(0, 0, rect.Width, rect.Height), grip.Point);
                    AssertGripPatchMatchesCanvas(
                        canvasPixels,
                        (int)rect.Width,
                        canvasAt,
                        tilePixels,
                        (int)AreaWidth,
                        tileAt,
                        12,
                        "MText " + grip.Kind + "#" + grip.Index
                    );
                }

                // Specifically check the width triangle (30 right of location) is a triangle, not a square.
                Point widthAt = ScreenOf(view, rect, new GeoPoint2(90, 40));
                Assert.Equal(Grip, Pixel(tilePixels, (int)AreaWidth, widthAt, 1, 0));
                Assert.NotEqual(Grip, Pixel(tilePixels, (int)AreaWidth, widthAt, 5, -5));
            });
        }

        [Fact]
        public void ATileDrawsADynamicCustomGrip_AsTheCanvasDoes()
        {
            OnSta(() =>
            {
                DxfDatabase db = RichDrawing(out _, out _, out _, out string blockHandle);
                var model = new MainViewModel();
                var center = new GeoPoint2(195, 10);
                const double viewHeight = 60.0;
                SetupTwoVerticalTiles(model, db, center, viewHeight, out _, out Rect rect, out CadView view);
                model.Document.Selection.Set(new[] { blockHandle });
                var options = new CanvasOptions { Selected = new[] { blockHandle } };

                int[] tilePixels = RenderTile(model, options, out _);
                int[] canvasPixels = RenderCanvasMatchingTile(model, rect, center, viewHeight);

                CadGrip customGrip = CadGrips.Of(model.Document.FindEntity(blockHandle)).First(g => g.Custom != null);
                Point tileAt = ScreenOf(view, rect, customGrip.Point);
                Point canvasAt = ScreenOf(view, new Rect(0, 0, rect.Width, rect.Height), customGrip.Point);

                Assert.Equal(Dynamic, Pixel(tilePixels, (int)AreaWidth, tileAt));
                AssertGripPatchMatchesCanvas(
                    canvasPixels,
                    (int)rect.Width,
                    canvasAt,
                    tilePixels,
                    (int)AreaWidth,
                    tileAt,
                    14,
                    "CustomLinear"
                );
            });
        }

        [Fact]
        public void ATileDrawsAHotGrip_DuringAGripEdit_AsTheCanvasDoes()
        {
            OnSta(() =>
            {
                DxfDatabase db = RichDrawing(out string polyHandle, out _, out _, out _);
                var model = new MainViewModel();
                var center = new GeoPoint2(20, 10);
                const double viewHeight = 50.0;
                SetupTwoVerticalTiles(model, db, center, viewHeight, out _, out Rect rect, out CadView view);
                model.Document.Selection.Set(new[] { polyHandle });
                var options = new CanvasOptions { Selected = new[] { polyHandle } };

                IReadOnlyList<CadGrip> grips = CadGrips.Of(model.Document.FindEntity(polyHandle));
                Point hotAt = ScreenOf(view, rect, grips[0].Point);
                Point coldAt = ScreenOf(view, rect, grips[2].Point);

                // Render cold first so the tile's Skia picture is cached.
                int[] tilePixels = RenderTile(model, options, out CadTilesView tilesView);
                Assert.Equal(Grip, Pixel(tilePixels, (int)AreaWidth, hotAt));
                int picturesBefore = tilesView.PicturesMade;
                int revBefore = model.DrawingRevision;

                // Start a GRIP edit on vertex 0: tile shows vertex 0 hot red without re-making the Skia tile picture,
                // while the other endpoint stays cold blue.
                Assert.True(model.Session.StartGripEdit(new[] { new KeyValuePair<string, int>(polyHandle, 0) }));
                tilesView.RefreshIfChanged();
                tilesView.UpdateLayout();
                tilePixels = Render(tilesView, (int)AreaWidth, (int)AreaHeight);
                int picturesAfter = tilesView.PicturesMade;
                int revAfter = model.DrawingRevision;
                int[] canvasPixels = RenderCanvasMatchingTile(model, rect, center, viewHeight);

                Assert.True(
                    picturesBefore == picturesAfter,
                    $"PicturesMade {picturesBefore}->{picturesAfter}, DrawingRevision {revBefore}->{revAfter}"
                );
                Assert.Equal(Hot, Pixel(tilePixels, (int)AreaWidth, hotAt));
                Assert.Equal(Grip, Pixel(tilePixels, (int)AreaWidth, coldAt));

                // During a GRIP edit, CadCanvas fades the moving entity behind the grip while the tile keeps it highlighted,
                // so compare the hot-grip pixel mask itself pixel-for-pixel.
                AssertGripMaskMatchesCanvas(
                    canvasPixels,
                    (int)rect.Width,
                    ScreenOf(view, new Rect(0, 0, rect.Width, rect.Height), grips[0].Point),
                    tilePixels,
                    (int)AreaWidth,
                    hotAt,
                    12,
                    Hot,
                    "HotPlainGrip"
                );

                // Ending the grip edit turns the hot grip cold again.
                model.Session.Escape();
                tilesView.RefreshIfChanged();
                tilesView.UpdateLayout();
                tilePixels = Render(tilesView, (int)AreaWidth, (int)AreaHeight);
                Assert.Equal(Grip, Pixel(tilePixels, (int)AreaWidth, hotAt));

                // Starting a grip-menu action (Add Vertex) also shows that grip hot in the tile.
                Assert.True(model.Session.StartGripAction(polyHandle, 0, CadGripAction.AddVertex));
                tilesView.RefreshIfChanged();
                tilesView.UpdateLayout();
                tilePixels = Render(tilesView, (int)AreaWidth, (int)AreaHeight);
                Assert.Equal(Hot, Pixel(tilePixels, (int)AreaWidth, hotAt));
                model.Session.Escape();
            });
        }

        [Fact]
        public void InTheWorkspace_HotGripsShowInOtherTiles_WhileHoverStaysPerTile()
        {
            OnSta(() =>
            {
                DxfDatabase db = RichDrawing(out _, out string mtextHandle, out _, out _);
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(db, "workspace.dxf"), "workspace.dxf");
                var workspace = new CadWorkspace { DataContext = model };
                workspace.Measure(new Size(1600, 960));
                workspace.Arrange(new Rect(0, 0, 1600, 960));
                workspace.UpdateLayout();

                model.Execute("-VPORTS");
                model.Execute("2");
                model.Execute("V");
                workspace.UpdateLayout();

                CadCanvas canvas = workspace.DrawingCanvas;
                CadTilesView tilesView = workspace.TilesView;
                tilesView.SlowAfter = TimeSpan.FromSeconds(30);

                var center = new GeoPoint2(75, 32);
                const double viewHeight = 45.0;
                CadTiledViewport otherTile = model.ModelTiles.Tiles[1];
                otherTile.Center = center;
                otherTile.Height = viewHeight;
                canvas.View.ZoomToHeight(center.X, center.Y, viewHeight);

                model.Document.Selection.Set(new[] { mtextHandle });
                canvas.RenderNow();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                workspace.UpdateLayout();

                Rect otherRect = CadTilesView.Place(
                    new DisplayBox(otherTile.Left, otherTile.Bottom, otherTile.Right, otherTile.Top),
                    tilesView.ActualWidth,
                    tilesView.ActualHeight,
                    1.0
                );
                var otherView = new CadView(otherRect.Width, otherRect.Height);
                otherView.ZoomToHeight(center.X, center.Y, viewHeight);

                var widthPoint = new GeoPoint2(90, 40);
                Point canvasWidthAt = CanvasMouseTests.At(canvas, widthPoint.X, widthPoint.Y);
                Point tileWidthAt = ScreenOf(otherView, otherRect, widthPoint);
                int tileStride = (int)tilesView.ActualWidth;
                int tileHeight = (int)tilesView.ActualHeight;

                // Hovering the width triangle on the canvas turns it pink on the canvas only; the other tile stays cold.
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, canvasWidthAt);
                canvas.RenderNow();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                workspace.UpdateLayout();

                int[] canvasPixels = Render(canvas, (int)canvas.ActualWidth, (int)canvas.ActualHeight);
                int[] tilePixels = Render(tilesView, tileStride, tileHeight);
                Assert.Equal(Hover, Pixel(canvasPixels, (int)canvas.ActualWidth, canvasWidthAt, 1, 0));
                Assert.Equal(Grip, Pixel(tilePixels, tileStride, tileWidthAt, 1, 0));

                // Clicking the width triangle starts a GRIP edit: hot red on BOTH the canvas and the other tile.
                CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, canvasWidthAt);
                CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, canvasWidthAt);
                canvas.RenderNow();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                workspace.UpdateLayout();

                Assert.True(model.Session.IsGripEditing);
                canvasPixels = Render(canvas, (int)canvas.ActualWidth, (int)canvas.ActualHeight);
                tilePixels = Render(tilesView, tileStride, tileHeight);
                Assert.Equal(Hot, Pixel(canvasPixels, (int)canvas.ActualWidth, canvasWidthAt, 1, 0));
                Assert.Equal(Hot, Pixel(tilePixels, tileStride, tileWidthAt, 1, 0));

                // Esc ends the GRIP edit: cold blue again in the other tile.
                canvas.Cancel();
                canvas.RenderNow();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                workspace.UpdateLayout();

                Assert.False(model.Session.IsGripEditing);
                tilePixels = Render(tilesView, tileStride, tileHeight);
                Assert.Equal(Grip, Pixel(tilePixels, tileStride, tileWidthAt, 1, 0));
            });
        }

        [Fact]
        public void TheCanvasDrawsHoverPinkHotRedAndColdBlue_AtThreeSampledPixels()
        {
            OnSta(() =>
            {
                DxfDatabase db = RichDrawing(
                    out string polyHandle,
                    out string mtextHandle,
                    out string tableHandle,
                    out string blockHandle
                );
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(db, "pin.dxf"), "pin.dxf");
                var canvas = new CadCanvas
                {
                    Document = model.Document,
                    Space = model.Space,
                    View = model.View,
                    Session = model.Session,
                    Snap = model.Snap,
                };

                try
                {
                    canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                    canvas.Measure(new Size(TileWidth, TileHeight));
                    canvas.Arrange(new Rect(0, 0, TileWidth, TileHeight));
                    canvas.RenderNow();
                    canvas.View.ZoomTo(new DisplayBox(-10, -20, 225, 65));
                    model.Document.Selection.Set(new[] { polyHandle, mtextHandle, tableHandle, blockHandle });
                    canvas.RenderNow();

                    // Click polyline vertex 0 to make it hot (GRIP edit) and hover MTEXT width grip (note: hover is active when no command runs, so capture both cold+hover and hot frames).
                    Point mtextWidth = CanvasMouseTests.At(canvas, 90, 40);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, mtextWidth);
                    canvas.RenderNow();
                    canvas.UpdateLayout();
                    int[] hoverFrame = Render(canvas, TileWidth, TileHeight);

                    Point polyStart = CanvasMouseTests.At(canvas, 0, 0);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, polyStart);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, polyStart);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, polyStart);
                    canvas.RenderNow();
                    canvas.UpdateLayout();
                    int[] hotFrame = Render(canvas, TileWidth, TileHeight);

                    Assert.Equal(Hover, Pixel(hoverFrame, TileWidth, mtextWidth, 1, 0));
                    Assert.Equal(Hot, Pixel(hotFrame, TileWidth, polyStart));
                    Assert.Equal(Grip, Pixel(hotFrame, TileWidth, mtextWidth, 1, 0));
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }
    }
}
